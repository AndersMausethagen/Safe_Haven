using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// How the Keeper's view looks as it zooms (the user, 2026-12-01):
/// <list type="bullet">
/// <item><b>Tilt-shift.</b> A subtle depth of field tied to the zoom: URP's Gaussian far blur starting past the middle of the view, so
/// the middle is always sharp and only the far top edge softens (GameOptions › Keeper's View Depth of Field, on by default). The
/// view's own lines (rings, posts, orders, overlays: KeeperRings on <see cref="LineLayer"/>) are drawn by an overlay camera after the
/// blur, so they stay sharp; the chips are screen-space UI and never touched. Not under TAA or an upscaler that resolves over frames
/// (STP below 100%, DLSS, FSR 2-4): a stacked camera takes the main camera's jitter away, so there the main camera draws the lines
/// itself and they soften with the far band.</item>
/// <item><b>The strategic step.</b> Past KeeperViewSettings › Strategic From the view becomes a map: buildings show as icons and the
/// chips grow (KeeperHud), and the detail is lowered on purpose at that height: no sun shadows on the view's camera, no grass, trees at
/// a lower LOD. All put back as the view comes down or closes.</item>
/// </list>
/// A plain helper KeeperView owns; it changes only the main camera's own data and the terrains in the scene (never the pipeline asset).
/// </summary>
public sealed class KeeperLook
{
    /// <summary>The layer the view's lines are drawn on (KeeperRings), by the overlay camera while the blur is on. 31 is PortraitStage's.</summary>
    public const int LineLayer = 30;

    private Volume volume;
    private VolumeProfile profile;
    private DepthOfField depth;
    private Camera linesCamera;
    private Camera stackedOn;
    // The view's camera drew the lines' layer before the overlay took it. Not a saved mask: -1 is "Everything", the game camera's
    // own, and as a "none saved" mark it kept the layer from ever coming back (found 12-10).
    private bool tookLinesLayer;

    private bool strategic;
    private Camera shadowsOffOn;
    private bool shadowsBefore;
    private readonly List<(Terrain terrain, float grass, float treeBias)> terrainsBefore = new List<(Terrain, float, float)>();

    /// <summary>True while the view is at the strategic step (the map).</summary>
    public bool IsStrategic => strategic;

    /// <summary>Benchmarks only: the strategic step's lower detail kept off, to weigh what it saves.</summary>
    public static bool FullDetailAtHeight { get; set; }

    /// <summary>Benchmarks only: the tilt-shift off whatever the option says (the option is the player's, never written by a benchmark).</summary>
    public static bool BlurOff { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        FullDetailAtHeight = false;
        BlurOff = false;
    }

    /// <summary>
    /// Each frame while the view is (or was) open: <paramref name="weight"/> how far the camera has risen into the view (0 down at the
    /// player), <paramref name="distance"/> metres from the camera to the middle of the view.
    /// </summary>
    public void Update(Transform owner, Camera camera, float weight, float distance, KeeperViewSettings settings)
    {
        bool blur = camera != null && weight > 0.001f && GameOptions.KeeperDepthOfField.On && !BlurOff;
        Blur(owner, camera, blur ? weight : 0f, distance, settings);
        // The overlay camera only while the blur is up: without it the lines are drawn with the rest, as before. Not under a
        // temporal resolver either (TAA, or STP/DLSS/FSR, which run without MSAA): URP gives a camera with a stack no jitter, so
        // the whole view lost its smoothing (the 12-10 review). The lines then soften in the far band like everything else.
        Lines(owner, blur && !SmoothedOverTime(camera) ? camera : null);

        // The step with some room either side, so a zoom resting on the line doesn't flicker between the two.
        bool want = camera != null && weight > 0.5f && distance >= settings.StrategicFrom + (strategic ? -2f : 2f);
        if (want != strategic)
        {
            strategic = want;
            if (strategic)
            {
                LowerDetail(camera, settings);
            }
            else
            {
                PutDetailBack();
            }
        }
    }

    // TAA chosen for the camera, or an upscaler that resolves over frames (GraphicsOptions turns MSAA off under it).
    private static bool SmoothedOverTime(Camera camera) =>
        GraphicsOptions.OwnAntiAliasing
        || (camera.TryGetComponent(out UniversalAdditionalCameraData data) && data.antialiasing == AntialiasingMode.TemporalAntiAliasing);

    /// <summary>Everything put back: the blur's weight, the overlay camera, the detail (the view closing, the scene going).</summary>
    public void Release()
    {
        if (volume != null)
        {
            volume.weight = 0f;
            volume.enabled = false;
        }

        Lines(null, null);
        if (strategic)
        {
            strategic = false;
            PutDetailBack();
        }
    }

    // ----- The tilt-shift -----

    private void Blur(Transform owner, Camera camera, float weight, float distance, KeeperViewSettings settings)
    {
        if (weight <= 0f)
        {
            if (volume != null)
            {
                volume.weight = 0f;
                volume.enabled = false;
            }

            return;
        }

        if (volume == null)
        {
            var holder = new GameObject("Keeper Tilt-Shift");
            holder.transform.SetParent(owner, false);
            volume = holder.AddComponent<Volume>();
            volume.isGlobal = true;
            // Over the scene's and the options' looks (the options' look volume carries no depth of field to fight with).
            volume.priority = 45f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.hideFlags = HideFlags.DontSave;
            depth = profile.Add<DepthOfField>(true);
            depth.mode.Override(DepthOfFieldMode.Gaussian);
            depth.highQualitySampling.Override(false);
            volume.sharedProfile = profile;
        }

        // Sharp up to Tilt From of the way up the screen, softest at Tilt Full: the depths of those screen rows, from the camera's own
        // tilt and lens, so the band is the same on the screen at every zoom (a fixed depth share barely showed on a steep view).
        float pitch = camera.transform.eulerAngles.x;
        float start = DepthAtRow(distance, pitch, camera.fieldOfView, settings.TiltFrom);
        float end = Mathf.Max(start + 1f, DepthAtRow(distance, pitch, camera.fieldOfView, settings.TiltFull));
        depth.gaussianStart.Override(start);
        depth.gaussianEnd.Override(end);
        depth.gaussianMaxRadius.Override(settings.TiltRadius);
        volume.enabled = true;
        volume.weight = Mathf.Clamp01(weight);
    }

    /// <summary>
    /// The depth (along the camera's forward, as URP's depth of field reads it) of the flat ground seen at screen row
    /// <paramref name="row"/> (0.5 the middle, 1 the top edge), for a camera <paramref name="distance"/> metres from the middle of the
    /// view, tilted <paramref name="pitch"/> degrees down, with a vertical field of view of <paramref name="fieldOfView"/> degrees.
    /// A row at or above the horizon reads far.
    /// </summary>
    public static float DepthAtRow(float distance, float pitch, float fieldOfView, float row)
    {
        float height = distance * Mathf.Sin(pitch * Mathf.Deg2Rad);
        float tan = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad);
        // The row's angle above the middle of the view.
        float off = Mathf.Atan((row - 0.5f) * 2f * tan) * Mathf.Rad2Deg;
        float down = pitch - off;
        if (down <= 1f)
        {
            return distance * 50f;
        }

        return height / Mathf.Sin(down * Mathf.Deg2Rad) * Mathf.Cos(off * Mathf.Deg2Rad);
    }

    // ----- The lines over the blur: an overlay camera stacked on the view's own, drawing only LineLayer, no post-processing -----

    private void Lines(Transform owner, Camera camera)
    {
        if (camera == null || camera != stackedOn)
        {
            Unstack();
        }

        if (camera == null)
        {
            if (linesCamera != null)
            {
                linesCamera.enabled = false;
            }

            return;
        }

        if (linesCamera == null)
        {
            var holder = new GameObject("Keeper Lines Camera");
            holder.transform.SetParent(owner, false);
            linesCamera = holder.AddComponent<Camera>();
            UniversalAdditionalCameraData data = linesCamera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Overlay;
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.requiresDepthTexture = false;
            data.requiresColorTexture = false;
            // The main camera's depth kept: the lines stay behind buildings, trees and hills as they were without the blur. URP shows
            // Clear Depth on the camera but gives no setter for it.
            System.Reflection.FieldInfo clearDepth = typeof(UniversalAdditionalCameraData).GetField("m_ClearDepth",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            clearDepth?.SetValue(data, false);
            linesCamera.cullingMask = 1 << LineLayer;
            linesCamera.clearFlags = CameraClearFlags.Nothing;
        }

        // The same lens, every frame (the view's camera glides and zooms).
        linesCamera.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
        linesCamera.fieldOfView = camera.fieldOfView;
        linesCamera.nearClipPlane = camera.nearClipPlane;
        linesCamera.farClipPlane = camera.farClipPlane;
        linesCamera.enabled = true;
        if (stackedOn != camera)
        {
            UniversalAdditionalCameraData main = camera.GetUniversalAdditionalCameraData();
            if (main != null && main.renderType == CameraRenderType.Base)
            {
                if (!main.cameraStack.Contains(linesCamera))
                {
                    main.cameraStack.Add(linesCamera);
                }

                tookLinesLayer = (camera.cullingMask & (1 << LineLayer)) != 0;
                camera.cullingMask &= ~(1 << LineLayer);
                stackedOn = camera;
            }
        }
    }

    private void Unstack()
    {
        if (stackedOn != null)
        {
            UniversalAdditionalCameraData main = stackedOn.GetUniversalAdditionalCameraData();
            if (main != null && linesCamera != null)
            {
                main.cameraStack.Remove(linesCamera);
            }

            // Only the lines' layer given back: anything else changed meanwhile is left as it is.
            if (tookLinesLayer)
            {
                stackedOn.cullingMask |= 1 << LineLayer;
            }
        }

        stackedOn = null;
        tookLinesLayer = false;
    }

    // ----- The strategic step's lower detail -----

    private void LowerDetail(Camera camera, KeeperViewSettings settings)
    {
        if (FullDetailAtHeight)
        {
            return;
        }

        UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
        if (data != null)
        {
            shadowsOffOn = camera;
            shadowsBefore = data.renderShadows;
            data.renderShadows = false;
        }

        terrainsBefore.Clear();
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (terrain == null)
            {
                continue;
            }

            terrainsBefore.Add((terrain, terrain.detailObjectDistance, terrain.treeLODBiasMultiplier));
            terrain.detailObjectDistance = 0f;
            terrain.treeLODBiasMultiplier = terrain.treeLODBiasMultiplier * settings.StrategicTreeLod;
        }
    }

    private void PutDetailBack()
    {
        if (shadowsOffOn != null)
        {
            UniversalAdditionalCameraData data = shadowsOffOn.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderShadows = shadowsBefore;
            }
        }

        shadowsOffOn = null;
        foreach ((Terrain terrain, float grass, float treeBias) in terrainsBefore)
        {
            if (terrain != null)
            {
                terrain.detailObjectDistance = grass;
                terrain.treeLODBiasMultiplier = treeBias;
            }
        }

        terrainsBefore.Clear();
        // The grass as the options say now (one changed at the map is the player's: the review of 2026-12-01).
        GraphicsOptions.ApplyToScene();
    }

    /// <summary>The view's helper destroyed: its volume profile with it.</summary>
    public void Destroy()
    {
        Release();
        if (profile != null)
        {
            Object.Destroy(profile);
        }
    }
}
