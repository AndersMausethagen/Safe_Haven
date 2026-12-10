using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Carries out the graphics settings. The project's own render assets are never changed: the settings go on a copy of the
/// pipeline asset made when the game starts, and what is left (ambient occlusion on the shared renderer) is put back when
/// the game ends, so playing in the Editor leaves nothing behind. The authored values are the top of each setting, so the
/// default is the game as it was made. Terrains and grass are per scene: <see cref="ApplyToScene"/> runs on every scene
/// change. Look settings (bloom and the like) are an override volume on top of the scene's own, built by OptionsSystem.
/// </summary>
public static class GraphicsOptions
{
    // Anti-Aliasing: Off, 2x, 4x, 8x MSAA, TAA (temporal, which needs MSAA off).
    private static readonly int[] MsaaSamples = { 1, 2, 4, 8, 1 };
    private const int TemporalChoice = 4;
    // Ultra goes past the pipeline asset's own 4096: the sun's 8192 map (URP's largest), for the ground's small relief shadows.
    private static readonly int[] ShadowResolution = { 1024, 2048, 4096, 8192 };
    // The atlas the fires' and lamps' shadows share (LightShadowBudget fits their resolutions to it). High and Ultra's 4096
    // holds the nearest point light at the High tier and two more at Medium; the pipeline asset's 2048 couldn't hold even one
    // at High, and URP halved them all with a warning every frame (the user, 2026-11-15). Low and Medium keep the asset's 2048.
    private static readonly int[] AdditionalShadowAtlas = { 2048, 2048, 4096, 4096 };
    private const int UltraShadows = 3;
    private static readonly float[] ShadowDistanceShare = { 0.5f, 0.7f, 1f, 1f };
    // High and Ultra keep the pipeline's own four (sharper near the player over the same distance).
    private static readonly int[] ShadowCascades = { 1, 2, 4, 4 };
    // The sun's cascades fitted to where the camera looks (Docs/LookAndFeelResearch_2026-11-18.md 3.1). The top-down view sees the
    // ground 16-30 m from the lens, so the pipeline asset's own splits (0.24 / 0.42 / 0.66 of 50 m) give that ground its own cascades;
    // a camera close to what it looks at (over the shoulder, a cinematic) takes these near splits instead, the asset's before 2026-11-18.
    private static readonly Vector3 NearSplits4 = new Vector3(0.08f, 0.22f, 0.48f);
    private static readonly Vector2 NearSplits3 = new Vector2(0.1f, 0.3f);
    private const float NearSplit2 = 0.3f;
    private static bool nearShadows;
    private static bool actionDetail;
    private static readonly float[] FogShare = { 0.5f, 0.75f, 1f };
    private static readonly float[] LodShare = { 0.6f, 0.8f, 1f };
    private static readonly int[] MipLimit = { 2, 1, 0 };
    public const int StpChoice = 2;
    public const int DlssChoice = 3;
    public const int Fsr2Choice = 4;
    public const int Fsr3Choice = 5;
    public const int Fsr4Choice = 6;
    /// <summary>The best one this card runs: DLSS, else FSR 4, else FSR 3, else STP.</summary>
    public const int AutoChoice = 7;
#if ENABLE_UPSCALER_FRAMEWORK
    // URP's upscalers by ID (the Upscaling choices in order, Auto has none); DLSS 4 and FSR 2-4 come with the NVIDIA and AMD
    // modules. URP keeps Bilinear's and FSR 1's IDs internal, so they are written out here.
    private static readonly string[] UpscalerIds =
    {
        "unity.bilinear", "amd.fsr1", STPIUpscaler.registeredId, DLSSIUpscaler.registeredId, FSR2IUpscaler.registeredId,
        FSR3IUpscaler.registeredId, FSR4IUpscaler.registeredId,
    };
    private static DLSSOptions dlssOptions;
    private static FSR2Options fsr2Options;
    private static FSR3Options fsr3Options;
    private static FSR4Options fsr4Options;
    private static bool? dlssAvailable;
    private static bool? fsr2Available;
    private static bool? fsr3Available;
    private static bool? fsr4Available;
    // Since Unity 6.7 URP picks its upscaler once, as the pipeline is made, from the asset's priority list (internal); a choice is
    // then made on the running pipeline. Null: the authored asset's own first choice. Set on each new pipeline as it first renders.
    private static string wantedUpscalerId;
    private static RenderPipeline upscalerSetOn;
#endif

    /// <summary>The upscaler the running pipeline uses, set as it first draws after an Apply (for probes: a choice this card
    /// can't run falls back to STP).</summary>
    public static string ActiveUpscaler { get; private set; } = "";

    /// <summary>True after the last Apply when a temporal upscaler runs (STP below 100%, DLSS, FSR 2, 3 or 4): it does the
    /// anti-aliasing, and MSAA is off under it.</summary>
    public static bool OwnAntiAliasing { get; internal set; }

    /// <summary>The URP upscaler ID an Upscaling choice asks for ("" for Auto, which picks one of the others).</summary>
    public static string UpscalerIdOf(int choice) =>
#if ENABLE_UPSCALER_FRAMEWORK
        choice >= 0 && choice < UpscalerIds.Length ? UpscalerIds[choice] : "";
#else
        "";
#endif

    /// <summary>True for an upscaler that resolves the picture over several frames (STP, DLSS, FSR 2, 3 and 4): it smooths
    /// edges itself, and since Unity 6.7 URP skips it under MSAA ("MSAA is not compatible with temporal upscaler"), so the
    /// frame is only stretched. Under DLSS and FSR 2 MSAA drew the world black (11-19).</summary>
    public static bool AntiAliasesItself(string upscalerId) =>
#if ENABLE_UPSCALER_FRAMEWORK
        upscalerId == UpscalerIds[StpChoice] || upscalerId == UpscalerIds[DlssChoice] || upscalerId == UpscalerIds[Fsr2Choice]
        || upscalerId == UpscalerIds[Fsr3Choice] || upscalerId == UpscalerIds[Fsr4Choice];
#else
        false;
#endif

    /// <summary>The MSAA samples for an Anti-Aliasing choice: none under an upscaler that does its own anti-aliasing.</summary>
    public static int MsaaSamplesFor(int antiAliasingChoice, bool upscalerAntiAliases) =>
        upscalerAntiAliases ? 1 : MsaaSamples[Mathf.Clamp(antiAliasingChoice, 0, MsaaSamples.Length - 1)];

    private static readonly int SoftLeafEdges = Shader.PropertyToID("_SafeHavenSoftLeafEdges");
    private static readonly Dictionary<Camera, AntialiasingMode> AuthoredCameras = new Dictionary<Camera, AntialiasingMode>();
    private static readonly Dictionary<Terrain, (float density, float distance)> AuthoredTerrains = new Dictionary<Terrain, (float, float)>();

    private static RenderPipelineAsset authoredForQuality;
    private static UniversalRenderPipelineAsset authored;
    private static UniversalRenderPipelineAsset runtime;
    private static ScriptableRendererFeature occlusion;
    private static bool occlusionWasOn;
    private static float authoredLodBias;
    private static int authoredMipLimit;
    private static bool started;

    // Surface Cache GI, URP 17.7's ray-traced indirect light (Docs/Unity67UpgradePlan_2026-12-10.md, phase 3). Its feature is found by
    // its type's name, as ambient occlusion's is: the class exists only where URP compiles it (SURFACE_CACHE_SUPPORTED, the Editor).
    private const string RayTracedLightFeature = "SurfaceCacheGIRendererFeature";
    // The ray-tracing shaders' resource set, which URP strips from a build made with the feature off (RayTracingResourcesStripper).
    // Its assembly isn't one this one references, so it is found by name too.
    private const string RayTracingResources = "UnityEngine.Rendering.UnifiedRayTracing.RayTracingRenderPipelineResources, Unity.UnifiedRayTracing.Runtime";
    private const string RayTracingContextType = "UnityEngine.Rendering.UnifiedRayTracing.RayTracingContext, Unity.UnifiedRayTracing.Runtime";
    private const string RayTracedLightArgument = "-sh-scgi";
    private const string RayTracedLightDampArgument = "-sh-scgi-damp";
    private static readonly int RayTracedLightDampId = Shader.PropertyToID("_RayTracedLightDamp");
    private static ScriptableRendererFeature rayTracedLight;
    private static ScriptableRendererData rayTracedLightRenderer;
    private static bool rayTracedLightWasOn;
    private static bool rayTracingResourcesKept;
    private static bool hardwareRayQueries;
    private static Vector4 rayTracedLightDamp;

    /// <summary>This player kept Surface Cache GI: its renderer feature was active when built and its ray-tracing resources
    /// survived stripping.</summary>
    public static bool RayTracedLightBuilt { get; private set; }

    /// <summary>The feature runs now.</summary>
    public static bool RayTracedLightOn { get; private set; }

    /// <summary>One line for logs: graphics API, SystemInfo.supportsRayTracing, inline ray tracing, built, on/off and why.</summary>
    public static string RayTracedLightReport { get; private set; } = "";

    /// <summary>The damping used when SCGI is switched on (x 1, y 1, z 0.6, w 0).</summary>
    public static readonly Vector4 DefaultRayTracedLightDamp = new Vector4(1f, 1f, 0.6f, 0f);

    /// <summary>How much the game's own indirect-light tricks give way while SCGI runs (shader global _RayTracedLightDamp: x relief
    /// and the night's lift, y ground bounce, z canopy shade on the ground's indirect light, w sky cover). Acts only while SCGI's
    /// keyword is on, so DX11 and SCGI-off pictures never change.</summary>
    public static Vector4 RayTracedLightDamp
    {
        get => rayTracedLightDamp;
        set
        {
            rayTracedLightDamp = value;
            Shader.SetGlobalVector(RayTracedLightDampId, value);
        }
    }

    /// <summary>
    /// Whether Surface Cache GI may run here: only built into this player, on Direct3D 12, with hardware ray queries (inline ray
    /// tracing) that this build's ray tracing can use, and asked for (now `-sh-scgi on`; later the Auto/Off option). Anywhere else
    /// URP falls back to its compute ray tracing by itself, about +46 ms a frame on DirectX 11 (the 12-10 prototype).
    /// <paramref name="why"/> says which held it back, or why it runs.
    /// </summary>
    public static bool RayTracedLightDecision(bool built, GraphicsDeviceType api, bool supportsRayTracing, bool supportsInlineRayTracing,
        bool hardwareBackend, bool asked, out string why)
    {
        if (!built)
        {
            why = "not built in (its renderer feature was off when this was built, or its ray-tracing resources were stripped)";
        }
        else if (api != GraphicsDeviceType.Direct3D12)
        {
            why = $"{api}: only Direct3D 12 runs it on hardware ray tracing (elsewhere URP falls back to compute, about +46 ms a frame)";
        }
        else if (!supportsRayTracing)
        {
            why = "no hardware ray tracing on this card or driver";
        }
        else if (!supportsInlineRayTracing)
        {
            why = "no inline ray tracing (ray queries) on this card or driver, which URP's hardware backend needs";
        }
        else if (!hardwareBackend)
        {
            why = "this player's ray tracing has no hardware backend, so it would run on compute";
        }
        else if (!asked)
        {
            why = "not asked for (" + RayTracedLightArgument + " on)";
        }
        else
        {
            why = "asked for, on Direct3D 12 with hardware ray queries";
            return true;
        }

        return false;
    }

    /// <summary>Switches it at run time (benchmark pictures; later the Auto/Off option). Rebuilds the renderer (a one-off hitch).
    /// Does nothing when not built, and never switches it on where <see cref="RayTracedLightDecision"/> would refuse it whatever was
    /// asked (DirectX 11, no hardware ray queries).</summary>
    public static void SetRayTracedLight(bool on)
    {
        if (!Start() || !RayTracedLightBuilt || rayTracedLight == null)
        {
            return;
        }

        if (rayTracedLight.isActive == on)
        {
            RayTracedLightOn = on; // already so (a benchmark's own toggle of every active feature puts it back as it found it)
            return;
        }

        string why = "switched off at run time";
        if (on && !RayTracedLightDecision(RayTracedLightBuilt, SystemInfo.graphicsDeviceType, SystemInfo.supportsRayTracing,
                SystemInfo.supportsInlineRayTracing, hardwareRayQueries, true, out why))
        {
            RayTracedLightReport = DescribeRayTracedLight("off, not switched on at run time: " + why);
            return;
        }

        rayTracedLight.SetActive(on);
        // A renderer made again (every feature's Dispose, then Create), so its ray-traced world and caches start afresh instead of
        // being picked up stale from before it was off.
        rayTracedLightRenderer.SetDirty();
        RayTracedLightOn = on;
        RayTracedLightReport = DescribeRayTracedLight((on ? "on, switched on at run time: " : "off, ") + why);
    }

    /// <summary>Makes the working copy of the pipeline asset, once. False without URP.</summary>
    private static bool Start()
    {
        if (started)
        {
            return runtime != null;
        }

        started = true;
        authoredForQuality = QualitySettings.renderPipeline;
        authored = (authoredForQuality != null ? authoredForQuality : GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
        if (authored == null)
        {
            Debug.LogWarning("Graphics options need a Universal Render Pipeline asset; they are off.");
            return false;
        }

        authoredLodBias = QualitySettings.lodBias;
        authoredMipLimit = QualitySettings.globalTextureMipmapLimit;
        runtime = Object.Instantiate(authored);
        runtime.name = authored.name + " (Options)";
        runtime.hideFlags = HideFlags.HideAndDontSave;
#if ENABLE_UPSCALER_FRAMEWORK
        // The pipeline takes its upscalers' options from the asset as it is made, so the working copy gets its own first.
        UseOwnUpscalerOptions();
        RenderPipelineManager.beginContextRendering -= SetUpscalerOnNewPipeline;
        RenderPipelineManager.beginContextRendering += SetUpscalerOnNewPipeline;
#endif
        // Before the working copy goes in: no renderer has been made from it yet, so a feature switched off here never allocates.
        GateRayTracedLight();
        QualitySettings.renderPipeline = runtime;
        foreach (ScriptableRendererData renderer in authored.rendererDataList)
        {
            if (renderer == null)
            {
                continue;
            }

            foreach (ScriptableRendererFeature feature in renderer.rendererFeatures)
            {
                // Its class is internal to URP.
                if (feature != null && feature.GetType().Name == "ScreenSpaceAmbientOcclusion")
                {
                    occlusion = feature;
                    occlusionWasOn = feature.isActive;
                }
            }
        }

        Application.quitting += Restore;
        RenderPipelineManager.beginCameraRendering += SoftLeafEdgesFor;
        return true;
    }

    // URP primes depth per camera, from that camera's own MSAA (a portrait camera's render texture has none while the screen has
    // 4x), so Tree Wind's leaf cut follows each camera too (review 2026-11-30).
    private static void SoftLeafEdgesFor(ScriptableRenderContext context, Camera camera)
    {
        int samples = !camera.allowMSAA ? 1 : camera.targetTexture != null ? camera.targetTexture.antiAliasing : runtime != null ? runtime.msaaSampleCount : 1;
        Shader.SetGlobalFloat(SoftLeafEdges, samples <= 1 ? 1f : 0f);
    }

    // Surface Cache GI is decided once, as the game starts. The feature is switched itself: the volume's own off switch (enabled or
    // intensity) binds a black irradiance texture instead, which leaves every opaque surface without ambient light. A build that
    // kept it carries it active, so on DirectX 11 it must go off here, before any renderer is made from it.
    private static void GateRayTracedLight()
    {
        foreach (ScriptableRendererData renderer in authored.rendererDataList)
        {
            if (renderer == null || rayTracedLight != null)
            {
                continue;
            }

            foreach (ScriptableRendererFeature feature in renderer.rendererFeatures)
            {
                if (feature != null && feature.GetType().Name == RayTracedLightFeature)
                {
                    rayTracedLight = feature;
                    rayTracedLightRenderer = renderer;
                    rayTracedLightWasOn = feature.isActive;
                    break;
                }
            }
        }

        rayTracingResourcesKept = RayTracingResourcesKept();
        hardwareRayQueries = HardwareRayQueries();
        RayTracedLightBuilt = rayTracedLight != null && rayTracedLightWasOn && rayTracingResourcesKept;
        bool on = RayTracedLightDecision(RayTracedLightBuilt, SystemInfo.graphicsDeviceType, SystemInfo.supportsRayTracing,
            SystemInfo.supportsInlineRayTracing, hardwareRayQueries, ArgumentValue(RayTracedLightArgument) == "on", out string why);
        if (RayTracedLightBuilt)
        {
            // It acts only while the light's keyword is on, so it is set whether or not the light starts on: switched on later
            // (SetRayTracedLight) it finds the damping ready.
            RayTracedLightDamp = ArgumentValue(RayTracedLightDampArgument) == "off" ? Vector4.zero : DefaultRayTracedLightDamp;
        }

        if (rayTracedLight != null && rayTracedLight.isActive != on)
        {
            rayTracedLight.SetActive(on);
            rayTracedLightRenderer.SetDirty();
        }

        RayTracedLightOn = on;
        RayTracedLightReport = DescribeRayTracedLight((on ? "on, " : "off, ") + why);
        Debug.Log("[GraphicsOptions] ray-traced light: " + RayTracedLightReport);
    }

    // Whether URP's ray-tracing resources survived the build's stripping, among the pipeline's graphics settings. Asked through
    // GraphicsSettings.TryGetRenderPipelineSettings<T> by name (GraphicsSettings.ForEach is Editor-only: it broke the player build).
    // Never in the way of the rest of Start: a question it can't answer is a no.
    private static bool RayTracingResourcesKept()
    {
        try
        {
            System.Type resources = System.Type.GetType(RayTracingResources);
            if (resources == null)
            {
                return false;
            }

            foreach (System.Reflection.MethodInfo method in typeof(GraphicsSettings).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (method.Name == "TryGetRenderPipelineSettings" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1)
                {
                    var found = new object[1];
                    return (bool)method.MakeGenericMethod(resources).Invoke(null, found) && found[0] != null;
                }
            }
        }
        catch (System.Exception)
        {
            // falls through: no
        }

        return false;
    }

    // What URP's feature asks before it picks hardware ray tracing over compute (SurfaceCacheGIRendererFeature.
    // TryGetSupportedRayTracingBackend): RayTracingContext's own answer, which also knows whether this player was built with the
    // hardware backend at all. Asked by name, as its assembly isn't referenced here; false when it can't be asked.
    private static bool HardwareRayQueries()
    {
        try
        {
            System.Type context = System.Type.GetType(RayTracingContextType);
            System.Reflection.MethodInfo capabilities = context != null
                ? context.GetMethod("GetCapabilities", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                : null;
            if (capabilities == null)
            {
                return false;
            }

            object hardware = System.Enum.Parse(capabilities.GetParameters()[0].ParameterType, "Hardware");
            var mask = (System.Enum)capabilities.Invoke(null, new[] { hardware });
            return mask.HasFlag((System.Enum)System.Enum.Parse(mask.GetType(), "InlineRayTracing"));
        }
        catch (System.Exception)
        {
            return false;
        }
    }

    // The word after a command-line switch in lower case ("-sh-scgi on"), "" without it.
    private static string ArgumentValue(string name)
    {
        string[] args = System.Environment.GetCommandLineArgs();
        int at = System.Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1].ToLowerInvariant() : "";
    }

    private static string DescribeRayTracedLight(string state) =>
        $"{SystemInfo.graphicsDeviceType}, supportsRayTracing {SystemInfo.supportsRayTracing}, inline ray tracing " +
        $"{SystemInfo.supportsInlineRayTracing}, hardware backend {hardwareRayQueries}, built {RayTracedLightBuilt} (feature " +
        $"{(rayTracedLight == null ? "missing" : rayTracedLightWasOn ? "active" : "inactive")} as built, ray-tracing resources " +
        $"{(rayTracingResourcesKept ? "kept" : "stripped")}): {state}; damp {RayTracedLightDamp}";

    /// <summary>Carries out everything that isn't per scene.</summary>
    public static void Apply()
    {
        if (!Start())
        {
            return;
        }

        runtime.renderScale = Mathf.Min(GameOptions.RenderScale.Value, authored.renderScale);
        ApplyUpscaler();
        // The temporal upscalers smooth edges themselves and can't run under MSAA: DLSS and FSR 2 drew nothing at all (the
        // world went black, only the UI left; the user's build, 2026-11-19), and since 6.7 URP skips STP and FSR 3/4.
        runtime.msaaSampleCount = MsaaSamplesFor(GameOptions.AntiAliasing.Index, OwnAntiAliasing);
        // Without MSAA the renderer primes depth (PC_Renderer: Auto), so Tree Wind's depth passes cut leaves as its colour
        // pass draws them (Docs/PerformanceResearch_2026-11-30.md: -2 to -2.7 ms GPU in the woods, the same picture).
        Shader.SetGlobalFloat(SoftLeafEdges, runtime.msaaSampleCount <= 1 ? 1f : 0f);

        int shadows = GameOptions.Shadows.Index;
        runtime.mainLightShadowmapResolution = shadows >= UltraShadows
            ? ShadowResolution[UltraShadows]
            : Mathf.Min(ShadowResolution[shadows], authored.mainLightShadowmapResolution);
        runtime.shadowDistance = authored.shadowDistance * ShadowDistanceShare[shadows];
        runtime.shadowCascadeCount = Mathf.Min(ShadowCascades[shadows], authored.shadowCascadeCount);
        ApplySplits();
        runtime.additionalLightsShadowmapResolution = AdditionalShadowAtlas[shadows];

        if (occlusion != null)
        {
            occlusion.SetActive(occlusionWasOn && GameOptions.AmbientOcclusion.On);
        }

        AtmosphereFeature.QualityScale = FogShare[GameOptions.VolumetricFog.Index];
        ApplyLodBias();
        QualitySettings.globalTextureMipmapLimit = Mathf.Max(authoredMipLimit, MipLimit[GameOptions.TextureQuality.Index]);
        ApplyToScene();
    }

    /// <summary>
    /// Shadow cascades for a camera close to what it shows (true: over the shoulder, a cinematic) or for the top-down view (false, the
    /// pipeline asset's own splits). Called by the camera as its style changes; cheap to call every frame.
    /// </summary>
    public static void UseNearShadows(bool near)
    {
        if (near == nearShadows)
        {
            return;
        }

        nearShadows = near;
        if (Start())
        {
            ApplySplits();
        }
    }

    /// <summary>
    /// Simpler models sooner over the shoulder (true), where the distance haze (DistanceHaze) hides far detail anyway: measured in the
    /// Haven 2026-11-29, 0.6 of the LOD bias took the GPU from 15.7 to 14.1 ms and the render thread from 9.2 to 8.1 ms with no change
    /// to be seen. Called by the camera as its style changes; cheap to call every frame.
    /// </summary>
    public static void UseActionDetail(bool action)
    {
        if (action == actionDetail)
        {
            return;
        }

        actionDetail = action;
        if (Start())
        {
            ApplyLodBias();
        }
    }

    private const float ActionLodShare = 0.6f;

    private static void ApplyLodBias() =>
        QualitySettings.lodBias = authoredLodBias * LodShare[GameOptions.ViewDistance.Index] * (actionDetail ? ActionLodShare : 1f);

    private static void ApplySplits()
    {
        runtime.cascade2Split = nearShadows ? NearSplit2 : authored.cascade2Split;
        runtime.cascade3Split = nearShadows ? NearSplits3 : authored.cascade3Split;
        runtime.cascade4Split = nearShadows ? NearSplits4 : authored.cascade4Split;
    }

    // Below 100% Render Scale the chosen upscaler brings the picture up. DLSS and FSR 2 rebuild it from several frames, and
    // the Render Scale picks their quality mode (they set the resolution themselves): 100% is DLAA for DLSS (native, only
    // its anti-aliasing) and Quality for FSR 2, 75% Quality, 60% Balanced, 50% Performance, below that Ultra Performance.
    // On a card or graphics API that can't run them they fall back to STP. FSR 3 and 4 have a native mode at 100%, as DLAA.
    private static void ApplyUpscaler()
    {
        int choice = Mathf.Clamp(GameOptions.Upscaling.Index, 0, AutoChoice);
        bool scaled = GameOptions.RenderScale.Value < 0.999f;
#if ENABLE_UPSCALER_FRAMEWORK
        float scale = GameOptions.RenderScale.Value;
        if (choice == AutoChoice)
        {
            choice = DlssAvailable() ? DlssChoice : Fsr4Available() ? Fsr4Choice : Fsr3Available() ? Fsr3Choice : StpChoice;
        }

        if (choice == DlssChoice && DlssAvailable())
        {
            dlssOptions.dlssQualityMode = scale >= 0.999f ? UnityEngine.NVIDIA.DLSSQuality.DLAA
                : scale >= 0.7f ? UnityEngine.NVIDIA.DLSSQuality.MaximumQuality
                : scale >= 0.55f ? UnityEngine.NVIDIA.DLSSQuality.Balanced
                : scale >= 0.45f ? UnityEngine.NVIDIA.DLSSQuality.MaximumPerformance
                : UnityEngine.NVIDIA.DLSSQuality.UltraPerformance;
            runtime.renderScale = 1f;
            wantedUpscalerId = UpscalerIds[DlssChoice];
        }
        else if (choice == Fsr2Choice && Fsr2Available())
        {
            fsr2Options.fsr2QualityMode = scale >= 0.7f ? UnityEngine.AMD.FSR2Quality.Quality
                : scale >= 0.55f ? UnityEngine.AMD.FSR2Quality.Balanced
                : scale >= 0.45f ? UnityEngine.AMD.FSR2Quality.Performance
                : UnityEngine.AMD.FSR2Quality.UltraPerformance;
            runtime.renderScale = 1f;
            wantedUpscalerId = UpscalerIds[Fsr2Choice];
        }
        else if (choice == Fsr3Choice && Fsr3Available())
        {
            fsr3Options.fsr3QualityMode = scale >= 0.999f ? UnityEngine.AMD.FSR3Quality.NativeAA
                : scale >= 0.7f ? UnityEngine.AMD.FSR3Quality.Quality
                : scale >= 0.55f ? UnityEngine.AMD.FSR3Quality.Balanced
                : scale >= 0.45f ? UnityEngine.AMD.FSR3Quality.Performance
                : UnityEngine.AMD.FSR3Quality.UltraPerformance;
            runtime.renderScale = 1f;
            wantedUpscalerId = UpscalerIds[Fsr3Choice];
        }
        else if (choice == Fsr4Choice && Fsr4Available())
        {
            fsr4Options.fsr4QualityMode = scale >= 0.999f ? UnityEngine.AMD.FSR4Quality.NativeAA
                : scale >= 0.7f ? UnityEngine.AMD.FSR4Quality.Quality
                : scale >= 0.55f ? UnityEngine.AMD.FSR4Quality.Balanced
                : scale >= 0.45f ? UnityEngine.AMD.FSR4Quality.Performance
                : UnityEngine.AMD.FSR4Quality.UltraPerformance;
            runtime.renderScale = 1f;
            wantedUpscalerId = UpscalerIds[Fsr4Choice];
        }
        else
        {
            string wanted = choice >= DlssChoice ? STPIUpscaler.registeredId : UpscalerIds[choice];
            wantedUpscalerId = scaled ? wanted : null;
        }

        upscalerSetOn = null;
        SetUpscalerOnNewPipeline(default, null);
        // From the upscaler actually set, the authored one included. STP works only on a scaled frame (at 100% URP runs no
        // upscaler pass), so there MSAA stays; DLSS and FSR 3/4 also run at 100%, as DLAA and Native AA.
        string id = wantedUpscalerId ?? AuthoredUpscalerId();
        OwnAntiAliasing = AntiAliasesItself(id) && (scaled || id != UpscalerIds[StpChoice]);
#else
#pragma warning disable 618 // Only without the upscaler framework, which every supported Unity has.
        UpscalingFilterSelection[] upscalers =
            { UpscalingFilterSelection.Linear, UpscalingFilterSelection.FSR, UpscalingFilterSelection.STP, UpscalingFilterSelection.STP,
              UpscalingFilterSelection.STP, UpscalingFilterSelection.STP, UpscalingFilterSelection.STP, UpscalingFilterSelection.STP };
        runtime.upscalingFilter = scaled ? upscalers[choice] : authored.upscalingFilter;
#pragma warning restore 618
        ActiveUpscaler = runtime.upscalingFilter.ToString();
        OwnAntiAliasing = false;
#endif
    }

#if ENABLE_UPSCALER_FRAMEWORK
    // The working copy's own options: the pipeline asset's sub-assets are shared with the project and must not change. URP
    // finds an upscaler's options by their type and keeps the objects, so the quality mode set on them later takes effect.
    private static void UseOwnUpscalerOptions()
    {
        if (DlssAvailable())
        {
            dlssOptions = Use(dlssOptions);
        }

        if (Fsr2Available())
        {
            fsr2Options = Use(fsr2Options);
        }

        if (Fsr3Available())
        {
            fsr3Options = Use(fsr3Options);
        }

        if (Fsr4Available())
        {
            fsr4Options = Use(fsr4Options);
        }
    }

    private static T Use<T>(T options) where T : UpscalerOptions
    {
        if (options == null)
        {
            options = ScriptableObject.CreateInstance<T>();
            options.hideFlags = HideFlags.HideAndDontSave;
        }

        List<UpscalerOptions> list = runtime.upscalerOptions;
        list.RemoveAll(o => o == null || o.GetType() == typeof(T));
        list.Add(options);
        return options;
    }

    // Each pipeline URP makes (the working copy's first, and again whenever it is remade) picks from the asset's list; the
    // chosen upscaler goes on it before it draws.
    private static void SetUpscalerOnNewPipeline(ScriptableRenderContext context, List<Camera> cameras)
    {
        if (!(RenderPipelineManager.currentPipeline is UniversalRenderPipeline pipeline) || pipeline == upscalerSetOn)
        {
            return;
        }

        // An ID this build doesn't have (a later URP renaming one) would leave the pipeline with no upscaler at all: say so once,
        // and use the authored asset's own. It isn't tried again each frame.
        string id = wantedUpscalerId ?? AuthoredUpscalerId();
        if (!pipeline.SetUpscaler(id))
        {
            Debug.LogWarning($"Graphics options: URP has no upscaler \"{id}\"; using the pipeline asset's own.");
            pipeline.SetUpscaler(AuthoredUpscalerId());
        }

        upscalerSetOn = pipeline;
        ActiveUpscaler = pipeline.activeUpscalerName;
    }

    // The authored asset's first choice, by the name it still gives (its ID is internal to URP).
    private static string AuthoredUpscalerId()
    {
#pragma warning disable 618
        string name = authored != null ? authored.upscalerName : "";
#pragma warning restore 618
        foreach (KeyValuePair<string, (System.Type UpscalerType, System.Type OptionsType, string DisplayName)> upscaler in UpscalerRegistry.s_RegisteredUpscalers)
        {
            if (upscaler.Value.DisplayName == name)
            {
                return upscaler.Key;
            }
        }

        return "unity.auto";
    }

    /// <summary>True when this card and graphics API can run DLSS (an NVIDIA RTX card).</summary>
    public static bool DlssAvailable() => dlssAvailable ??= Check(typeof(DLSSIUpscaler), "CheckDLSSFeatureAvailable");

    /// <summary>True when the AMD plugin runs here: most cards, but only on DirectX 12 or Vulkan. On DirectX 11 URP's own
    /// check says yes, and the plugin then throws inside ffxFsr2GetRenderResolutionFromQualityMode and takes the whole
    /// game down (it crashed the Editor, 2026-11-12).</summary>
    public static bool Fsr2Available() => fsr2Available ??=
        (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12 || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Vulkan)
        && Check(typeof(FSR2IUpscaler), "CheckFSR2FeatureAvailable");

    /// <summary>True when this card runs FSR 3: Unity 6.7's own check, which (unlike FSR 2's) says no on DirectX 11.</summary>
    public static bool Fsr3Available() =>
        fsr3Available ??= AmdFeature(UnityEngine.AMD.GraphicsDeviceFeature.FSRUpscale3) && Check(typeof(FSR3IUpscaler), "CheckFeatureAvailable");

    /// <summary>True when this card runs FSR 4 (AMD Radeon RX 9000, DirectX 12).</summary>
    public static bool Fsr4Available() =>
        fsr4Available ??= AmdFeature(UnityEngine.AMD.GraphicsDeviceFeature.FSRUpscale4) && Check(typeof(FSR4IUpscaler), "CheckFeatureAvailable");

    // Asked first, quietly: URP's own check warns "FSR3 is not available on this device" on every card without it, into the
    // player's log.
    private static bool AmdFeature(UnityEngine.AMD.GraphicsDeviceFeature feature) =>
        FSRUtils.CheckPluginAvailable() && UnityEngine.AMD.GraphicsDevice.device != null
        && UnityEngine.AMD.GraphicsDevice.device.IsFeatureAvailable(feature);

    // URP's own check for each, which is private to it.
    private static bool Check(System.Type upscaler, string method)
    {
        System.Reflection.MethodInfo check = upscaler.GetMethod(method, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        try
        {
            return check != null && (bool)check.Invoke(null, null);
        }
        catch (System.Exception)
        {
            return false;
        }
    }
#else
    public static bool DlssAvailable() => false;
    public static bool Fsr2Available() => false;
    public static bool Fsr3Available() => false;
    public static bool Fsr4Available() => false;
#endif

    /// <summary>The terrains of the loaded scene: their surface detail, grass and small plants.</summary>
    public static void ApplyToScene()
    {
        bool temporal = GameOptions.AntiAliasing.Index == TemporalChoice;
        var goneCameras = new List<Camera>();
        foreach (Camera camera in AuthoredCameras.Keys)
        {
            if (camera == null)
            {
                goneCameras.Add(camera);
            }
        }

        foreach (Camera camera in goneCameras)
        {
            AuthoredCameras.Remove(camera);
        }

        foreach (Camera camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            if (!camera.CompareTag("MainCamera") || !camera.TryGetComponent(out UniversalAdditionalCameraData data))
            {
                continue;
            }

            if (!AuthoredCameras.ContainsKey(camera))
            {
                AuthoredCameras[camera] = data.antialiasing;
            }

            data.antialiasing = temporal ? AntialiasingMode.TemporalAntiAliasing : AuthoredCameras[camera];
            if (temporal)
            {
                data.taaSettings.quality = TemporalAAQuality.High;
            }
        }

        var detail = (TerrainSurface.DetailQuality)GameOptions.TerrainDetail.Index;
        foreach (TerrainSurface surface in Object.FindObjectsByType<TerrainSurface>(FindObjectsInactive.Include))
        {
            surface.SetQuality(detail);
        }

        float grass = GameOptions.GrassDensity.Value;
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (!AuthoredTerrains.TryGetValue(terrain, out (float density, float distance) authoredGrass))
            {
                authoredGrass = (terrain.detailObjectDensity, terrain.detailObjectDistance);
                AuthoredTerrains[terrain] = authoredGrass;
            }

            terrain.detailObjectDensity = authoredGrass.density * grass;
            // Up at the Keeper's view's map the grass is off on purpose (KeeperLook): it comes back with these options on the way down.
            if (KeeperView.Current == null || !KeeperView.Current.IsStrategic)
            {
                terrain.detailObjectDistance = authoredGrass.distance * Mathf.Lerp(0.6f, 1f, grass);
            }
        }
    }

    /// <summary>Terrains of a scene that has gone are forgotten.</summary>
    public static void ForgetUnloadedTerrains()
    {
        var gone = new List<Terrain>();
        foreach (Terrain terrain in AuthoredTerrains.Keys)
        {
            if (terrain == null)
            {
                gone.Add(terrain);
            }
        }

        foreach (Terrain terrain in gone)
        {
            AuthoredTerrains.Remove(terrain);
        }
    }

    // Playing in the Editor must leave the project as it found it.
    private static void Restore()
    {
        Application.quitting -= Restore;
        RenderPipelineManager.beginCameraRendering -= SoftLeafEdgesFor;
#if ENABLE_UPSCALER_FRAMEWORK
        RenderPipelineManager.beginContextRendering -= SetUpscalerOnNewPipeline;
        upscalerSetOn = null;
#endif
        Shader.SetGlobalFloat(SoftLeafEdges, 0f);
        if (occlusion != null)
        {
            occlusion.SetActive(occlusionWasOn);
        }

        if (rayTracedLight != null && rayTracedLight.isActive != rayTracedLightWasOn)
        {
            rayTracedLight.SetActive(rayTracedLightWasOn);
            rayTracedLightRenderer.SetDirty();
        }

        RayTracedLightOn = false;
        RayTracedLightDamp = Vector4.zero;
        if (runtime != null)
        {
            QualitySettings.renderPipeline = authoredForQuality;
            Object.Destroy(runtime);
        }

        QualitySettings.lodBias = authoredLodBias;
        QualitySettings.globalTextureMipmapLimit = authoredMipLimit;
        AtmosphereFeature.QualityScale = 1f;
        OwnAntiAliasing = false; // the runtime pipeline that ran the upscaler is gone
    }

    // Entering play mode doesn't reload scripts in this project (Enter Play Mode Options), so statics are reset here.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        started = false;
        runtime = null;
        authored = null;
        authoredForQuality = null;
        occlusion = null;
        AuthoredTerrains.Clear();
        AuthoredCameras.Clear();
        ActiveUpscaler = "";
        OwnAntiAliasing = false;
#if ENABLE_UPSCALER_FRAMEWORK
        wantedUpscalerId = null;
        upscalerSetOn = null;
#endif
        authoredLodBias = 0f;
        authoredMipLimit = 0;
        nearShadows = false;
        actionDetail = false;
        occlusionWasOn = false;
        rayTracedLight = null;
        rayTracedLightRenderer = null;
        rayTracedLightWasOn = false;
        rayTracingResourcesKept = false;
        hardwareRayQueries = false;
        rayTracedLightDamp = Vector4.zero;
        RayTracedLightBuilt = false;
        RayTracedLightOn = false;
        RayTracedLightReport = "";
    }
}
