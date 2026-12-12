using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The renderer feature behind AtmosphericFog and FogOfWar (on PC_Renderer). Two passes before post-processing: a ray
/// march at half resolution gathers the fog's light and transmittance plus separate colour-preserving shafts along each view ray (sun or moon through its
/// shadow cascades, the nearest AtmosphereLights, thinned around VisibilitySources), then a full-resolution composite
/// lays the fog over the scene and adds the fog of war: unexplored ground (ExplorationMap) and, at night, the grey
/// veil beyond every visibility source. Game cameras only, so the Scene view stays clear for editing, and not cameras
/// that render into a texture (portraits, icons).
/// Shader: Shaders/Atmosphere.shader ("Hidden/Safe Haven/Atmosphere").
/// </summary>
public sealed class AtmosphereFeature : ScriptableRendererFeature
{
    /// <summary>Fog lights shaded per frame, nearest to the camera first.</summary>
    public const int MaxLights = 8;
    /// <summary>Visibility sources (sight, torches, the ward) per frame, nearest to the camera first.</summary>
    public const int MaxSources = 16;
    /// <summary>Fog areas per frame, nearest to the camera first.</summary>
    public const int MaxAreas = 8;
    public const int MaxMists = 4;
    // Metres a mist's edge counts as away where the next tile's mist goes on: past any Edge Fade.
    private const float JoinedEdge = 1000f;
    public const int MaxMistVolumes = 4;
    /// <summary>Haze landmarks per frame, nearest to the camera first.</summary>
    public const int MaxHazeLandmarks = 8;

    [SerializeField] private Shader shader;
    [Tooltip("Gathers the fog at this share of the screen's resolution.")]
    [SerializeField, Range(0.25f, 1f)] private float fogResolution = 0.5f;
    [Tooltip("Share of last frame's fog kept each frame (temporal accumulation): the march's grain turns every frame and " +
             "averages away. 0 switches it off.")]
    [SerializeField, Range(0f, 0.95f)] private float historyWeight = 0.85f;

    /// <summary>Share of Fog Resolution the fog is drawn at: the player's Volumetric Fog setting. 1 is as authored.</summary>
    public static float QualityScale { get; set; } = 1f;

    /// <summary>How much of the fog of war is drawn, 0..1: an in-game cinematic (CinematicView) fades it out while its
    /// camera is away from the player, where the veil laid on the player's ground would show as black bands.</summary>
    public static float WarScale { get; set; } = 1f;

    /// <summary>How far the player camera is in the action view, 0 top-down .. 1 over the shoulder (PlayerCameraController, eased
    /// as the style turns). The action view has the distance haze (DistanceHaze) and no fog of war at all, neither the night veil
    /// nor unexplored ground (the user, 2026-11-29: "remove the FOW rendering completely from the camera during action mode");
    /// the minimap keeps its own.</summary>
    public static float ActionView { get; set; }

    // The share of the fog of war drawn: a cinematic's fade (WarScale), and none over the shoulder. Gone by half way through the
    // turn, where the shader starts reading the land from the eye instead of the plane of the feet (no pop as it switches).
    private static float WarShown => Mathf.Clamp01(WarScale) * (1f - Mathf.Clamp01(ActionView * 2f));

    private Material material;
    private AtmospherePass pass;
    private HazePass hazePass;
    private GodRaysPass godRaysPass;

    public override void Create()
    {
        if (shader == null)
        {
            shader = Shader.Find("Hidden/Safe Haven/Atmosphere");
        }

        if (shader == null)
        {
            return;
        }

        // Create runs again on every change to the renderer (OnValidate): the material is made once (EngineHazardTests).
        if (material == null || material.shader != shader)
        {
            CoreUtils.Destroy(material);
            material = CoreUtils.CreateEngineMaterial(shader);
        }

        pass?.ReleaseHistory(); // the old pass's history targets go with it
        pass = new AtmospherePass(material) { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        // The haze lies over the opaque world and the sky, under anything transparent (flames, smoke, spells near the player).
        hazePass = new HazePass(material) { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (pass == null || material == null)
        {
            return;
        }

        CameraType type = renderingData.cameraData.cameraType;
        // Cameras that render into a texture (the dialogue portrait, icons) are close-ups without fog; the march's
        // buffers are sized for the screen, so on them it would leave a dark band.
        if (type != CameraType.Game || renderingData.cameraData.camera.targetTexture != null)
        {
            return;
        }

        VolumeStack stack = VolumeManager.instance.stack;
        var fog = stack.GetComponent<AtmosphericFog>();
        var fogOfWar = stack.GetComponent<FogOfWar>();
        // Fog areas show even in a scene without base fog.
        bool fogOn = fog != null && fog.active && (fog.IsActive() || FogArea.Active.Count > 0
            || TerrainMist.Active.Count > 0 || MistVolume.Active.Count > 0);
        bool warOn = fogOfWar != null && fogOfWar.IsActive() && WarShown > 0.001f;
        var haze = stack.GetComponent<DistanceHaze>();
        // Thinned like every fog drawn (the scene's own share, Options › Fog Amount): at none, no pass at all.
        bool hazeOn = haze != null && haze.IsActive() && ActionView > 0.001f && AtmosphereConditions.SceneFogScale * GameOptions.FogShown > 0f;
        if (hazeOn)
        {
            hazePass.Setup(haze);
            hazePass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(hazePass);
        }

        // The Haven's lands keep their colours in a view without fog or fog of war (the action view drops the fog of war).
        HavenLand land = HavenLand.Current;
        bool landOn = land != null && land.LookTexture != null;
        if (!fogOn && !warOn && !landOn)
        {
            AtmosphereConditions.FogDensity = 0f;
        }
        else
        {
            pass.Setup(fog, fogOn, fogOfWar, warOn, Mathf.Max(0.25f, fogResolution * QualityScale), historyWeight);
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(pass);
        }

        // The raid's god rays over the mist, after the fog is laid (same event, queued after it), on the main view only.
        if (SiteLight.All.Count > 0 && renderingData.cameraData.renderType == CameraRenderType.Base)
        {
            godRaysPass ??= new GodRaysPass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
            renderer.EnqueuePass(godRaysPass);
        }
    }

    // A raid's god rays (SiteLight's beams), drawn after the fog so they shine over the mist, not lie under it; tested against the
    // depth, so trees in front still hide them.
    private sealed class GodRaysPass : ScriptableRenderPass
    {
        private readonly List<SiteLight> shown = new List<SiteLight>();

        public GodRaysPass()
        {
            profilingSampler = new ProfilingSampler("Safe Haven God Rays");
            // Drawn into the camera's own colour, never straight to the screen (it would be skipped there).
            requiresIntermediateTexture = true;
        }

        private class PassData
        {
            public List<SiteLight> lights;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer)
            {
                return;
            }

            shown.Clear();
            IReadOnlyList<SiteLight> all = SiteLight.All;
            for (int i = 0; i < all.Count; i++)
            {
                SiteLight light = all[i];
                if (light != null && light.BeamShown && light.BeamShape != null && light.BeamMaterial != null)
                {
                    shown.Add(light);
                }
            }

            if (shown.Count == 0)
            {
                return;
            }

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("God Rays", out var data, profilingSampler))
            {
                data.lights = shown;
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                builder.SetRenderFunc(static (PassData d, RasterGraphContext context) =>
                {
                    foreach (SiteLight light in d.lights)
                    {
                        context.cmd.DrawMesh(light.BeamShape, light.BeamMatrix, light.BeamMaterial, 0, 0, light.BeamLook);
                    }
                });
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        pass?.ReleaseHistory();
        CoreUtils.Destroy(material);
        material = null;
        pass = null;
        hazePass = null;
        godRaysPass = null;
    }

    // The action view's distance haze over the opaque world and the sky (Haze pass of Shaders/Atmosphere.shader), before
    // anything transparent is drawn.
    private sealed class HazePass : ScriptableRenderPass
    {
        private static readonly int HazeParams0 = Shader.PropertyToID("_HazeParams0");
        private static readonly int HazeParams1 = Shader.PropertyToID("_HazeParams1");
        private static readonly int HazeColor = Shader.PropertyToID("_HazeColor");
        private static readonly int HazeSun = Shader.PropertyToID("_HazeSun");
        private static readonly int HazeSunColor = Shader.PropertyToID("_HazeSunColor");
        private static readonly int HazeFarColor = Shader.PropertyToID("_HazeFarColor");
        private static readonly int HazeLandmarkCount = Shader.PropertyToID("_HazeLandmarkCount");
        private static readonly int HazeLandmarks = Shader.PropertyToID("_HazeLandmarks");
        private static readonly int HazeLandmarkClarity = Shader.PropertyToID("_HazeLandmarkClarity");
        private const int ShaderPass = 3;

        private readonly Material material;
        private readonly List<HazeLandmark> landmarkOrder = new List<HazeLandmark>();
        private readonly ByLandmarkDistance landmarkDistance = new ByLandmarkDistance();

        private sealed class ByLandmarkDistance : IComparer<HazeLandmark>
        {
            public Vector3 From;

            public int Compare(HazeLandmark a, HazeLandmark b) => (a.Centre - From).sqrMagnitude.CompareTo((b.Centre - From).sqrMagnitude);
        }
        private readonly Vector4[] landmarks = new Vector4[MaxHazeLandmarks];
        private readonly Vector4[] landmarkClarity = new Vector4[MaxHazeLandmarks];
        private DistanceHaze haze;

        public HazePass(Material material)
        {
            this.material = material;
            profilingSampler = new ProfilingSampler("Safe Haven Distance Haze");
        }

        public void Setup(DistanceHaze settings) => haze = settings;

        private class PassData
        {
            public Material material;
            public TextureHandle source;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var camera = frameData.Get<UniversalCameraData>();
            if (resources.isActiveTargetBackBuffer || haze == null)
            {
                return;
            }

            Upload(camera.camera.transform.position);
            TextureHandle color = resources.activeColorTexture;
            TextureDesc targetDesc = renderGraph.GetTextureDesc(color);
            targetDesc.name = "_CameraColorHaze";
            targetDesc.clearBuffer = false;
            TextureHandle target = renderGraph.CreateTexture(targetDesc);
            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Distance Haze", out var data, profilingSampler))
            {
                data.material = material;
                data.source = color;
                builder.UseTexture(color);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(target, 0, AccessFlags.Write);
                builder.SetRenderFunc(static (PassData d, RasterGraphContext context) =>
                    Blitter.BlitTexture(context.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, ShaderPass));
            }

            resources.cameraColor = target;
        }

        // Faded in with the camera (its most cover × ActionView), thinned by the scene's own fog share and Options › Fog Amount
        // like every fog drawn, in the hour's and weather's fog colour, lit by the sun or moon.
        private void Upload(Vector3 cameraPosition)
        {
            float shown = Mathf.Clamp01(ActionView);
            // Bad weather closes the view: thicker, and covering more of the farthest land (DistanceHaze › Weather).
            (float weatherDensity, float most) = haze.InWeather(AtmosphereConditions.WeatherFog, AtmosphereConditions.WeatherMist);
            float density = weatherDensity * AtmosphereConditions.SceneFogScale * GameOptions.FogShown;
            float feet = Player.Current != null ? Player.Current.transform.position.y : cameraPosition.y - 2f;
            material.SetVector(HazeParams0, new Vector4(density, haze.startDistance.value, haze.heightFalloff.value, most * shown));
            material.SetVector(HazeParams1, new Vector4(feet + haze.baseOffset.value, haze.sunGlowExponent.value, haze.skyDistance.value,
                haze.detailSoftening.value));
            Color color = RenderSettings.fogColor.linear * haze.tint.value;
            // The farthest air turns toward Far Color's hue at the near air's brightness (aerial perspective).
            Color far = haze.FarAt(color);
            far.a = haze.farColorBlend.value;
            material.SetColor(HazeFarColor, far);
            color.a = haze.skyBlend.value;
            material.SetColor(HazeColor, color);

            // Landmarks the haze thins over, nearest first.
            landmarkOrder.Clear();
            foreach (HazeLandmark landmark in HazeLandmark.Active)
            {
                if (landmark != null)
                {
                    landmarkOrder.Add(landmark);
                }
            }

            if (landmarkOrder.Count > MaxHazeLandmarks)
            {
                landmarkDistance.From = cameraPosition;
                landmarkOrder.Sort(landmarkDistance); // no new closure each frame (more landmarks than places is common with the raids' god rays)
            }

            int count = Mathf.Min(MaxHazeLandmarks, landmarkOrder.Count);
            for (int i = 0; i < count; i++)
            {
                Vector3 centre = landmarkOrder[i].Centre;
                landmarks[i] = new Vector4(centre.x, centre.y, centre.z, landmarkOrder[i].Radius);
                landmarkClarity[i] = new Vector4(landmarkOrder[i].Clarity, 0f, 0f, 0f);
            }

            material.SetFloat(HazeLandmarkCount, count);
            material.SetVectorArray(HazeLandmarks, landmarks);
            material.SetVectorArray(HazeLandmarkClarity, landmarkClarity);

            Light sun = RenderSettings.sun;
            if (sun != null && sun.isActiveAndEnabled)
            {
                Vector3 towards = -sun.transform.forward;
                material.SetVector(HazeSun, new Vector4(towards.x, towards.y, towards.z, 0f));
                // Capped: a bright noon sun would bleach the whole sky side of the haze.
                material.SetColor(HazeSunColor, sun.color.linear * (Mathf.Min(sun.intensity, 2f) * haze.sunGlow.value));
            }
            else
            {
                material.SetColor(HazeSunColor, Color.black);
            }
        }
    }

    private sealed class AtmospherePass : ScriptableRenderPass
    {
        private static readonly int FogTextureId = Shader.PropertyToID("_AtmosphereFog");
        private static readonly int ShaftTextureId = Shader.PropertyToID("_AtmosphereShafts");
        private static readonly int FogParams0 = Shader.PropertyToID("_FogParams0");
        private static readonly int FogParams1 = Shader.PropertyToID("_FogParams1");
        private static readonly int FogParams2 = Shader.PropertyToID("_FogParams2");
        private static readonly int FogAlbedo = Shader.PropertyToID("_FogAlbedo");
        private static readonly int FogAmbient = Shader.PropertyToID("_FogAmbient");
        private static readonly int FogWind = Shader.PropertyToID("_FogWind");
        private static readonly int LightCount = Shader.PropertyToID("_FogLightCount");
        private static readonly int LightPositions = Shader.PropertyToID("_FogLightPositions");
        private static readonly int LightColors = Shader.PropertyToID("_FogLightColors");
        private static readonly int LightCones = Shader.PropertyToID("_FogLightCones");
        private static readonly int LightDirections = Shader.PropertyToID("_FogLightDirections");
        private static readonly int LightClearings = Shader.PropertyToID("_FogLightClearings");
        private static readonly int FogViewClear = Shader.PropertyToID("_FogViewClear");
        private static readonly int FogViewClearRadius = Shader.PropertyToID("_FogViewClearRadius");
        private static readonly int SourceCount = Shader.PropertyToID("_SourceCount");
        private static readonly int Sources = Shader.PropertyToID("_Sources");
        private static readonly int WarParams = Shader.PropertyToID("_WarParams");
        private static readonly int UnexploredColor = Shader.PropertyToID("_UnexploredColor");
        private static readonly int VeilColor = Shader.PropertyToID("_VeilColor");
        private static readonly int ExploreTexture = Shader.PropertyToID("_ExploreTex");
        private static readonly int ExploreRect = Shader.PropertyToID("_ExploreRect");
        private static readonly int WarGround = Shader.PropertyToID("_WarGround");
        private static readonly int WarActionView = Shader.PropertyToID("_WarActionView");
        private static readonly int LandParams = Shader.PropertyToID("_LandParams");
        private static readonly int LandTexture = Shader.PropertyToID("_LandTex");
        private static readonly int LandRect = Shader.PropertyToID("_LandRect");
        private static readonly int ForgottenColor = Shader.PropertyToID("_ForgottenColor");
        private static readonly int FogParams3 = Shader.PropertyToID("_FogParams3");
        private static readonly int GroundTexture = Shader.PropertyToID("_GroundTex");
        private static readonly int GroundRect = Shader.PropertyToID("_GroundRect");
        private static readonly int GroundRange = Shader.PropertyToID("_GroundRange");
        private static readonly int AreaCount = Shader.PropertyToID("_FogAreaCount");
        private static readonly int Areas = Shader.PropertyToID("_FogAreas");
        private static readonly int AreaShapes = Shader.PropertyToID("_FogAreaShapes");
        private static readonly int ShaftParams = Shader.PropertyToID("_ShaftParams");
        private static readonly int ShaftColor = Shader.PropertyToID("_ShaftColor");
        private static readonly int MistCount = Shader.PropertyToID("_TerrainMistCount");
        private static readonly int MistRects = Shader.PropertyToID("_TerrainMistRects");
        private static readonly int MistShapes = Shader.PropertyToID("_TerrainMistShapes");
        private static readonly int MistClouds = Shader.PropertyToID("_TerrainMistClouds");
        private static readonly int MistWinds = Shader.PropertyToID("_TerrainMistWinds");
        private static readonly int MistTints = Shader.PropertyToID("_TerrainMistTints");
        private static readonly int ShadowCascades = Shader.PropertyToID("_AtmosphereShadowCascades");

        private readonly Material material;
        private readonly Vector4[] lightPositions = new Vector4[MaxLights];
        private readonly Vector4[] lightColors = new Vector4[MaxLights];
        private readonly Vector4[] lightClearings = new Vector4[MaxLights];
        // Spot lights' shafts (SiteLight's god rays): cone (cos inner, cos outer, falloff, 1) and the way each shines.
        private readonly Vector4[] lightCones = new Vector4[MaxLights];
        private readonly Vector4[] lightDirections = new Vector4[MaxLights];
        private readonly Vector4[] sources = new Vector4[MaxSources];
        private readonly Vector4[] areas = new Vector4[MaxAreas];
        private readonly Vector4[] areaShapes = new Vector4[MaxAreas];
        private readonly List<FogArea> areaOrder = new List<FogArea>();
        private readonly List<AtmosphereLight> lightOrder = new List<AtmosphereLight>();
        private readonly List<VisibilitySource> sourceOrder = new List<VisibilitySource>();
        private readonly List<TerrainMist> mistOrder = new List<TerrainMist>();
        private readonly Vector4[] mistRects = new Vector4[MaxMists];
        private readonly Vector4[] mistJoins = new Vector4[MaxMists];
        private readonly Vector4[] mistRegions = new Vector4[MaxMists];
        private static readonly int[] MistRegionTextures =
        {
            Shader.PropertyToID("_TerrainMistRegionTex0"), Shader.PropertyToID("_TerrainMistRegionTex1"),
            Shader.PropertyToID("_TerrainMistRegionTex2"), Shader.PropertyToID("_TerrainMistRegionTex3"),
        };
        private readonly Vector4[] mistShapes = new Vector4[MaxMists];
        private readonly Vector4[] mistClouds = new Vector4[MaxMists];
        private readonly Vector4[] mistWinds = new Vector4[MaxMists];
        private readonly Vector4[] mistTints = new Vector4[MaxMists];
        private readonly Vector4[] mistWaves = new Vector4[MaxMists];
        private readonly Vector4[] mistPooling = new Vector4[MaxMists];
        private readonly Vector4[] mistClumps = new Vector4[MaxMists];
        private readonly Vector4[] volumeClumps = new Vector4[MaxMistVolumes];
        private readonly Vector4[] mistBillows = new Vector4[MaxMists];
        private readonly Vector4[] volumeBillows = new Vector4[MaxMistVolumes];
        private readonly List<MistVolume> volumeOrder = new List<MistVolume>();
        private readonly ByDistance byDistance = new ByDistance();
        private readonly Matrix4x4[] volumeTransforms = new Matrix4x4[MaxMistVolumes];
        private readonly Vector4[] volumeSizes = new Vector4[MaxMistVolumes];
        private readonly Vector4[] volumeShapes = new Vector4[MaxMistVolumes];
        private readonly Vector4[] volumeClouds = new Vector4[MaxMistVolumes];
        private readonly Vector4[] volumeWinds = new Vector4[MaxMistVolumes];
        private readonly Vector4[] volumeTints = new Vector4[MaxMistVolumes];
        private readonly Vector4[] volumeWaves = new Vector4[MaxMistVolumes];
        private AtmosphericFog fog;
        private FogOfWar fogOfWar;
        private bool fogOn;
        private bool warOn;
        private float resolution;
        private float extraWindTime;
        private float lastWindTime;

        public AtmospherePass(Material material)
        {
            this.material = material;
            lastWindTime = Time.time;
            profilingSampler = new ProfilingSampler("Safe Haven Atmosphere");
        }

        public void Setup(AtmosphericFog fogSettings, bool fogActive, FogOfWar war, bool warActive, float fogResolution, float history)
        {
            keepHistory = history;
            fog = fogSettings;
            fogOn = fogActive;
            fogOfWar = war;
            warOn = warActive;
            resolution = fogResolution;
        }

        private class PassData
        {
            public Material material;
            public TextureHandle source;
            public int pass;
            public TextureHandle fogHistory;
            public TextureHandle shaftHistory;
        }

        // Last frame's resolved fog and shafts for one camera, in two pairs used in turn.
        private sealed class History
        {
            public readonly RTHandle[] Fog = new RTHandle[2];
            public readonly RTHandle[] Shafts = new RTHandle[2];
            public int Read;
            public bool Valid;
            public Matrix4x4 ViewProjection;
            public int Width, Height;
        }

        private static readonly int FogHistoryId = Shader.PropertyToID("_AtmosphereFogHistory");
        private static readonly int ShaftHistoryId = Shader.PropertyToID("_AtmosphereShaftsHistory");
        private static readonly int PrevViewProjId = Shader.PropertyToID("_AtmospherePrevViewProj");
        private static readonly int HistoryWeightId = Shader.PropertyToID("_AtmosphereHistoryWeight");
        private static readonly int FrameId = Shader.PropertyToID("_AtmosphereFrame");
        private static readonly int FogTexelId = Shader.PropertyToID("_AtmosphereFogTexel");
        private readonly Dictionary<Camera, History> histories = new Dictionary<Camera, History>();
        private float keepHistory;

        public void ReleaseHistory()
        {
            foreach (History history in histories.Values)
            {
                Release(history);
            }

            histories.Clear();
        }

        private static void Release(History history)
        {
            for (int i = 0; i < 2; i++)
            {
                history.Fog[i]?.Release();
                history.Shafts[i]?.Release();
                history.Fog[i] = null;
                history.Shafts[i] = null;
            }
        }

        private History HistoryFor(Camera camera, int width, int height)
        {
            if (!histories.TryGetValue(camera, out History history))
            {
                // A camera new to the fog: the ones that are gone (every scene has its own main camera) let go of their history
                // here, not only past four of them, which kept three or four dead cameras' textures (tens of MB each) alive.
                foreach (Camera gone in new List<Camera>(histories.Keys))
                {
                    if (gone == null)
                    {
                        Release(histories[gone]);
                        histories.Remove(gone);
                    }
                }

                history = new History();
                histories[camera] = history;
            }

            if (history.Fog[0] == null || history.Width != width || history.Height != height)
            {
                Release(history);
                for (int i = 0; i < 2; i++)
                {
                    history.Fog[i] = RTHandles.Alloc(width, height, colorFormat: GraphicsFormat.R16G16B16A16_SFloat,
                        filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp, name: "_AtmosphereFogHistory" + i);
                    history.Shafts[i] = RTHandles.Alloc(width, height, colorFormat: GraphicsFormat.R16G16B16A16_SFloat,
                        filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp, name: "_AtmosphereShaftsHistory" + i);
                }

                history.Width = width;
                history.Height = height;
                history.Valid = false;
            }

            return history;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var camera = frameData.Get<UniversalCameraData>();
            if (resources.isActiveTargetBackBuffer)
            {
                return;
            }

            UploadParameters(camera.camera.transform.position);
            material.SetFloat(FrameId, keepHistory > 0f ? Time.frameCount % 64 : 0f);
            var pipeline = UniversalRenderPipeline.asset;
            material.SetFloat(ShadowCascades, pipeline != null ? pipeline.shadowCascadeCount : 1);

            TextureHandle color = resources.activeColorTexture;
            TextureDesc fogDesc = renderGraph.GetTextureDesc(color);
            fogDesc.name = "_AtmosphereFog";
            fogDesc.width = Mathf.Max(1, Mathf.RoundToInt(fogDesc.width * resolution));
            fogDesc.height = Mathf.Max(1, Mathf.RoundToInt(fogDesc.height * resolution));
            fogDesc.colorFormat = GraphicsFormat.R16G16B16A16_SFloat;
            fogDesc.depthBufferBits = DepthBits.None;
            fogDesc.msaaSamples = MSAASamples.None;
            fogDesc.clearBuffer = true;
            fogDesc.clearColor = new Color(0f, 0f, 0f, 1f);
            fogDesc.filterMode = FilterMode.Bilinear;
            TextureHandle fogTexture = renderGraph.CreateTexture(fogDesc);
            TextureDesc shaftDesc = fogDesc;
            shaftDesc.name = "_AtmosphereShafts";
            shaftDesc.clearColor = Color.clear;
            TextureHandle shaftTexture = renderGraph.CreateTexture(shaftDesc);

            // Without fog the composite still needs a transmittance of 1: the cleared texture is it.
            if (fogOn)
            {
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("Atmosphere March", out var data, profilingSampler))
                {
                    data.material = material;
                    data.pass = 0;
                    builder.UseTexture(resources.cameraDepthTexture);
                    if (resources.mainShadowsTexture.IsValid())
                    {
                        builder.UseTexture(resources.mainShadowsTexture);
                    }
                    builder.UseAllGlobalTextures(true);
                    builder.SetRenderAttachment(fogTexture, 0, AccessFlags.Write);
                    builder.SetRenderAttachment(shaftTexture, 1, AccessFlags.Write);
                    builder.SetGlobalTextureAfterPass(fogTexture, FogTextureId);
                    builder.SetGlobalTextureAfterPass(shaftTexture, ShaftTextureId);
                    builder.SetRenderFunc(static (PassData d, RasterGraphContext context) =>
                        Blitter.BlitTexture(context.cmd, new Vector4(1f, 1f, 0f, 0f), d.material, d.pass));
                }

                Resolve(renderGraph, resources, camera.camera, fogDesc, fogTexture, shaftTexture);
            }
            else
            {
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("Atmosphere Clear", out var data, profilingSampler))
                {
                    builder.SetRenderAttachment(fogTexture, 0, AccessFlags.Write);
                    builder.SetRenderAttachment(shaftTexture, 1, AccessFlags.Write);
                    builder.SetGlobalTextureAfterPass(fogTexture, FogTextureId);
                    builder.SetGlobalTextureAfterPass(shaftTexture, ShaftTextureId);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc(static (PassData d, RasterGraphContext context) => { });
                }
            }

            TextureDesc targetDesc = renderGraph.GetTextureDesc(color);
            targetDesc.name = "_CameraColorAtmosphere";
            targetDesc.clearBuffer = false;
            TextureHandle target = renderGraph.CreateTexture(targetDesc);
            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Atmosphere Composite", out var data, profilingSampler))
            {
                data.material = material;
                data.source = color;
                data.pass = 1;
                builder.UseTexture(color);
                builder.UseTexture(fogTexture);
                builder.UseTexture(shaftTexture);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(target, 0, AccessFlags.Write);
                builder.SetRenderFunc(static (PassData d, RasterGraphContext context) =>
                    Blitter.BlitTexture(context.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, d.pass));
            }

            resources.cameraColor = target;
        }

        // Blends this frame's march with last frame's (Resolve pass), writing into the history pair not read this frame;
        // the composite reads the blend.
        private void Resolve(RenderGraph renderGraph, UniversalResourceData resources, Camera camera, TextureDesc fogDesc,
            TextureHandle fogTexture, TextureHandle shaftTexture)
        {
            History history = HistoryFor(camera, fogDesc.width, fogDesc.height);
            Matrix4x4 viewProjection = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix;
            material.SetMatrix(PrevViewProjId, history.Valid ? history.ViewProjection : viewProjection);
            material.SetFloat(HistoryWeightId, history.Valid ? keepHistory : 0f);
            material.SetVector(FogTexelId, new Vector4(1f / fogDesc.width, 1f / fogDesc.height, fogDesc.width, fogDesc.height));
            int write = 1 - history.Read;
            TextureHandle fogOut = renderGraph.ImportTexture(history.Fog[write]);
            TextureHandle shaftOut = renderGraph.ImportTexture(history.Shafts[write]);
            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Atmosphere Resolve", out var data, profilingSampler))
            {
                data.material = material;
                data.pass = 2;
                data.fogHistory = renderGraph.ImportTexture(history.Fog[history.Read]);
                data.shaftHistory = renderGraph.ImportTexture(history.Shafts[history.Read]);
                builder.UseTexture(fogTexture);
                builder.UseTexture(shaftTexture);
                builder.UseTexture(data.fogHistory);
                builder.UseTexture(data.shaftHistory);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(fogOut, 0, AccessFlags.Write);
                builder.SetRenderAttachment(shaftOut, 1, AccessFlags.Write);
                builder.SetGlobalTextureAfterPass(fogOut, FogTextureId);
                builder.SetGlobalTextureAfterPass(shaftOut, ShaftTextureId);
                builder.SetRenderFunc(static (PassData d, RasterGraphContext context) =>
                {
                    d.material.SetTexture(FogHistoryId, d.fogHistory);
                    d.material.SetTexture(ShaftHistoryId, d.shaftHistory);
                    Blitter.BlitTexture(context.cmd, new Vector4(1f, 1f, 0f, 0f), d.material, d.pass);
                });
            }

            history.Read = write;
            history.ViewProjection = viewProjection;
            history.Valid = keepHistory > 0f;
        }

        private void UploadParameters(Vector3 cameraPosition)
        {
            float now = Time.time;
            if (now < lastWindTime)
                extraWindTime = 0f;
            extraWindTime += Mathf.Max(0f, now - lastWindTime) * (AtmosphereConditions.WeatherWind - 1f);
            lastWindTime = now;
            // The scene's own share (SceneFog) goes in with the weather's, so fog areas and mists thin with it too.
            float weather = fogOn ? AtmosphereConditions.FogMultiplier(fog.weatherInfluence.value) * AtmosphereConditions.SceneFogScale : 1f;
            AtmosphereConditions.FogDensity = fogOn ? fog.density.value * weather : 0f;
            // Options › Fog Amount thins what is drawn only: monsters' sight keeps the authored fog (AtmosphereConditions above).
            float drawn = GameOptions.FogShown;
            if (fogOn)
            {
                material.SetVector(FogParams0, new Vector4(fog.density.value * weather * drawn, fog.baseHeight.value, fog.heightFalloff.value, fog.anisotropy.value));
                material.SetVector(FogParams1, new Vector4(fog.mainLight.value, fog.localLights.value, 1f / fog.noiseSize.value, fog.noiseStrength.value));
                material.SetVector(FogParams2, new Vector4(fog.maxDistance.value, fog.steps.value, fog.clearing.value, 0f));
                // The column from the camera down to the player, thinned (its chest, so the head and shoulders are clear).
                Player viewed = Player.Current;
                material.SetVector(FogViewClear, viewed != null
                    ? new Vector4(viewed.transform.position.x, viewed.transform.position.y + 1.2f, viewed.transform.position.z, fog.viewClearing.value)
                    : Vector4.zero);
                material.SetFloat(FogViewClearRadius, fog.viewClearingRadius.value);
                material.SetColor(FogAlbedo, fog.albedo.value.linear);
                material.SetColor(FogAmbient, fog.ambient.value.linear);
                Vector3 wind = fog.wind.value;
                material.SetVector(FogWind, new Vector4(wind.x, wind.y, wind.z, extraWindTime * fog.weatherWindInfluence.value));
                material.SetFloat("_FogDriftSpeed", fog.driftSpeed.value);
                material.SetVector(ShaftParams, new Vector4(fog.shaftDensity.value, fog.shaftIntensity.value, fog.shaftHeight.value, fog.shaftGlow.value));
                material.SetColor(ShaftColor, fog.shaftColor.value.linear);

                FogGround ground = FogGround.Current;
                bool hasGround = ground != null && ground.Texture != null;
                material.SetVector(FogParams3, new Vector4(hasGround ? fog.followTerrain.value : 0f, 1f / fog.bankSize.value,
                    fog.bankStrength.value, fog.bankSpeed.value));
                material.SetFloat("_HasFogGround", hasGround ? 1f : 0f);
                material.SetFloat("_HasMistHabitat", hasGround ? 1f : 0f);
                if (hasGround)
                {
                    Rect area = ground.Area;
                    material.SetTexture(GroundTexture, ground.Texture);
                    material.SetVector(GroundRect, new Vector4(area.xMin, area.yMin, 1f / area.width, 1f / area.height));
                    material.SetVector(GroundRange, ground.HeightRange);
                }

                mistOrder.Clear();
                foreach (TerrainMist mist in TerrainMist.Active)
                {
                    if (mist != null && mist.Density > 0f && mist.Terrain != null && mist.Terrain.terrainData != null)
                    {
                        mistOrder.Add(mist);
                    }
                }

                byDistance.From = cameraPosition;
                mistOrder.Sort(byDistance);
                int mists = hasGround ? Mathf.Min(MaxMists, mistOrder.Count) : 0;
                // One terrain's map of the paths its mist lies thinner over (a raid's, RaidMap).
                int pathIndex = -1;
                for (int i = 0; i < mists; i++)
                {
                    TerrainMist mist = mistOrder[i];
                    if (pathIndex < 0 && mist.PathThinning > 0f)
                    {
                        pathIndex = i;
                        material.SetTexture("_TerrainMistPathTex", mist.PathMask);
                        material.SetFloat("_TerrainMistPathThin", mist.PathThinning);
                    }

                    // Its map of where mist always lies, each tile of a world its own.
                    float always = mist.RegionDensity;
                    mistRegions[i] = new Vector4(always * AtmosphereConditions.SceneFogScale, mist.RegionTinted ? 1f : 0f, 0f, 0f);
                    material.SetTexture(MistRegionTextures[i], always > 0f ? mist.RegionMap : Texture2D.blackTexture);
                    mistJoins[i] = mist.Joins() * JoinedEdge;
                    Vector3 origin = mist.Terrain.transform.position;
                    Vector3 size = mist.Terrain.terrainData.size;
                    mistRects[i] = new Vector4(origin.x, origin.z, size.x, size.z);
                    mistShapes[i] = new Vector4(mist.EffectiveDensity * AtmosphereConditions.SceneFogScale * drawn, mist.Bottom, mist.Thickness, mist.EdgeFade);
                    mistClouds[i] = new Vector4(1f / mist.CloudSize, mist.Coverage, mist.Erosion, mist.FlowStretch);
                    mistWinds[i] = new Vector4(mist.Wind.x, mist.Wind.y, extraWindTime * mist.WeatherWindInfluence,
                        Mathf.Max(0f, AtmosphereConditions.WeatherWind - 0.4f) * mist.WeatherWindInfluence);
                    Color tint = mist.Tint;
                    mistTints[i] = new Vector4(tint.r, tint.g, tint.b, mist.SkyLight);
                    mistWaves[i] = mist.Waves;
                    mistPooling[i] = mist.Pooling;
                    mistClumps[i] = mist.Clumps;
                    mistBillows[i] = mist.Billows;
                }

                material.SetInt(MistCount, mists);
                material.SetVectorArray("_TerrainMistRegions", mistRegions);
                material.SetVectorArray("_TerrainMistJoins", mistJoins);
                material.SetInt("_TerrainMistPathIndex", pathIndex);
                if (pathIndex < 0)
                {
                    material.SetTexture("_TerrainMistPathTex", Texture2D.blackTexture);
                }
                material.SetVectorArray(MistRects, mistRects);
                material.SetVectorArray(MistShapes, mistShapes);
                material.SetVectorArray(MistClouds, mistClouds);
                material.SetVectorArray(MistWinds, mistWinds);
                material.SetVectorArray(MistTints, mistTints);
                material.SetVectorArray("_TerrainMistWaves", mistWaves);
                material.SetVectorArray("_TerrainMistPooling", mistPooling);
                material.SetVectorArray("_TerrainMistClumps", mistClumps);
                material.SetVectorArray("_TerrainMistBillows", mistBillows);

                volumeOrder.Clear();
                foreach (MistVolume volume in MistVolume.Active)
                {
                    if (volume == null)
                        continue;
                    Vector3 scale = volume.transform.lossyScale;
                    if (volume.EffectiveDensity > 0f && Mathf.Abs(scale.x * scale.y * scale.z) > 1e-6f)
                        volumeOrder.Add(volume);
                }
                byDistance.From = cameraPosition;
                volumeOrder.Sort(byDistance);
                int volumes = Mathf.Min(MaxMistVolumes, volumeOrder.Count);
                for (int i = 0; i < volumes; i++)
                {
                    MistVolume volume = volumeOrder[i];
                    Vector3 size = volume.Size;
                    volumeTransforms[i] = volume.transform.worldToLocalMatrix;
                    volumeSizes[i] = new Vector4(size.x, size.y, size.z, 0f);
                    volumeShapes[i] = new Vector4(volume.EffectiveDensity * AtmosphereConditions.SceneFogScale * drawn, 0f, size.y, volume.EdgeFade);
                    volumeClouds[i] = new Vector4(1f / volume.CloudSize, volume.Coverage, volume.Erosion, volume.FlowStretch);
                    volumeWinds[i] = new Vector4(volume.Wind.x, volume.Wind.y,
                        extraWindTime * volume.WeatherWindInfluence,
                        Mathf.Max(0f, AtmosphereConditions.WeatherWind - 0.4f) * volume.WeatherWindInfluence);
                    Color tint = volume.Tint;
                    volumeTints[i] = new Vector4(tint.r, tint.g, tint.b, volume.SkyLight);
                    volumeWaves[i] = volume.Waves;
                    volumeClumps[i] = volume.Clumps;
                    volumeBillows[i] = volume.Billows;
                }
                material.SetInt("_MistVolumeCount", volumes);
                material.SetMatrixArray("_MistVolumeWorldToLocal", volumeTransforms);
                material.SetVectorArray("_MistVolumeSizes", volumeSizes);
                material.SetVectorArray("_MistVolumeShapes", volumeShapes);
                material.SetVectorArray("_MistVolumeClouds", volumeClouds);
                material.SetVectorArray("_MistVolumeWinds", volumeWinds);
                material.SetVectorArray("_MistVolumeTints", volumeTints);
                material.SetVectorArray("_MistVolumeWaves", volumeWaves);
                material.SetVectorArray("_MistVolumeClumps", volumeClumps);
                material.SetVectorArray("_MistVolumeBillows", volumeBillows);

                int areaCount = Nearest(FogArea.Active, areaOrder, cameraPosition, MaxAreas);
                for (int i = 0; i < areaCount; i++)
                {
                    FogArea fogArea = areaOrder[i];
                    Vector3 p = fogArea.transform.position;
                    float areaWeather = fogArea.FollowsWeather ? weather : AtmosphereConditions.SceneFogScale;
                    areas[i] = new Vector4(p.x, p.y, p.z, fogArea.Density * areaWeather * drawn);
                    areaShapes[i] = new Vector4(1f / fogArea.Radius, 1f / fogArea.Height, fogArea.Softness, 0f);
                }

                material.SetFloat(AreaCount, areaCount);
                material.SetVectorArray(Areas, areas);
                material.SetVectorArray(AreaShapes, areaShapes);
            }

            int lights = NearestLights(lightOrder, cameraPosition);
            for (int i = 0; i < lights; i++)
            {
                AtmosphereLight light = lightOrder[i];
                Vector3 p = light.transform.position;
                lightPositions[i] = new Vector4(p.x, p.y, p.z, Mathf.Max(0.01f, light.Range));
                Color c = light.FogColor;
                lightColors[i] = new Vector4(c.r, c.g, c.b, 0f);
                lightClearings[i] = new Vector4(light.ClearingRadius, light.ClearingStrength, light.ClearingSoftness, light.ClearingDepth);
                lightCones[i] = light.Cone;
                Vector3 d = light.Direction;
                lightDirections[i] = new Vector4(d.x, d.y, d.z, light.ShaftReach);
            }

            material.SetFloat(LightCount, lights);
            material.SetVectorArray(LightCones, lightCones);
            material.SetVectorArray(LightDirections, lightDirections);
            material.SetVectorArray(LightPositions, lightPositions);
            material.SetVectorArray(LightColors, lightColors);
            material.SetVectorArray(LightClearings, lightClearings);

            int count = Nearest(VisibilitySource.Active, sourceOrder, cameraPosition, MaxSources);
            for (int i = 0; i < count; i++)
            {
                VisibilitySource source = sourceOrder[i];
                Vector3 p = source.transform.position;
                sources[i] = new Vector4(p.x, p.z, source.Radius, source.Softness);
            }

            material.SetFloat(SourceCount, count);
            material.SetVectorArray(Sources, sources);

            ExplorationMap map = ExplorationMap.Current;
            bool explore = warOn && map != null && map.Texture != null;
            if (explore)
            {
                Rect area = map.Grid.Area;
                material.SetTexture(ExploreTexture, map.Texture);
                material.SetVector(ExploreRect, new Vector4(area.xMin, area.yMin, 1f / area.width, 1f / area.height));
            }

            // The fog of war is laid on the ground the player stands on (or well below the camera without a player).
            material.SetFloat(WarGround, Player.Current != null ? Player.Current.transform.position.y : cameraPosition.y - 20f);
            // Over the shoulder the land is read where the eye meets it, not on the plane of the player's feet (a black band).
            material.SetFloat(WarActionView, ActionView);
            float war = WarShown;
            float unexplored = explore ? fogOfWar.unexplored.value * war : 0f;
            float veil = warOn ? fogOfWar.nightVeil.value * war : 0f;
            material.SetVector(WarParams, new Vector4(unexplored, veil,
                warOn ? fogOfWar.veilDesaturation.value * war : 0f, warOn ? fogOfWar.veilDarkening.value * war : 0f));
            if (warOn)
            {
                material.SetColor(UnexploredColor, fogOfWar.unexploredColor.value.linear);
                Color veilColor = fogOfWar.veilColor.value.linear;
                veilColor.a = fogOfWar.veilHaze.value;
                material.SetColor(VeilColor, veilColor);
            }

            // The Haven's lands: their own colours, and forgotten land grey (HavenLand; off everywhere else).
            HavenLand land = HavenLand.Current;
            bool landOn = land != null && land.LookTexture != null;
            material.SetVector(LandParams, landOn ? land.LookParams : Vector4.zero);
            if (landOn)
            {
                material.SetTexture(LandTexture, land.LookTexture);
                material.SetVector(LandRect, land.LookRect);
                material.SetColor(ForgottenColor, land.ForgottenColor);
            }
        }

        // Fills `order` with the nearest `max` items to the camera and returns how many.
        private static int Nearest<T>(IReadOnlyList<T> items, List<T> order, Vector3 from, int max) where T : Component
        {
            order.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null)
                {
                    order.Add(items[i]);
                }
            }

            if (order.Count > max)
            {
                SortByDistance(order, from);
            }

            return Mathf.Min(max, order.Count);
        }

        // The fog lights that do something (lit, or clearing), nearest the camera first: a shaft by where it lands, not by its light
        // high above (SiteLight's god rays lost their place to torches nearer the camera, and their shafts went out).
        private int NearestLights(List<AtmosphereLight> order, Vector3 from)
        {
            order.Clear();
            IReadOnlyList<AtmosphereLight> all = AtmosphereLight.Active;
            for (int i = 0; i < all.Count; i++)
            {
                AtmosphereLight light = all[i];
                if (light != null && (light.FogColor.maxColorComponent > 0f || light.ClearingStrength > 0f))
                {
                    order.Add(light);
                }
            }

            if (order.Count > MaxLights)
            {
                lightDistance.From = from;
                order.Sort(lightDistance);
            }

            return Mathf.Min(MaxLights, order.Count);
        }

        private readonly ByLightDistance lightDistance = new ByLightDistance();

        private sealed class ByLightDistance : IComparer<AtmosphereLight>
        {
            public Vector3 From;

            public int Compare(AtmosphereLight a, AtmosphereLight b) =>
                (a.RankPosition - From).sqrMagnitude.CompareTo((b.RankPosition - From).sqrMagnitude);
        }

        // Apart from Nearest: a lambda there captured `from`, which made a new closure on every call, sorted or not.
        private static void SortByDistance<T>(List<T> order, Vector3 from) where T : Component =>
            order.Sort((a, b) => (a.transform.position - from).sqrMagnitude.CompareTo((b.transform.position - from).sqrMagnitude));

        // Nearest first, with no new closure (and its capture of the camera) every frame for every camera.
        private sealed class ByDistance : IComparer<TerrainMist>, IComparer<MistVolume>
        {
            public Vector3 From;

            public int Compare(TerrainMist a, TerrainMist b) => a.DistanceSquared(From).CompareTo(b.DistanceSquared(From));

            public int Compare(MistVolume a, MistVolume b) => a.DistanceSquared(From).CompareTo(b.DistanceSquared(From));
        }
    }

    // Entering Play doesn't reload scripts in this project: what a session left in the statics goes (EngineHazardTests).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        QualityScale = 1f;
        WarScale = 1f;
        ActionView = 0f;
    }
}
