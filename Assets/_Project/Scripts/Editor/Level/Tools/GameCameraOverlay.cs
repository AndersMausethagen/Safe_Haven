using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The world as the game's top-down camera frames it, in a corner of the Scene view (World Tools review round 3, 5: the
/// rule is to judge terrain from the top-down camera, and that meant entering Play). Off by default: World Tools ›
/// Overlays › Game camera, or the Scene view's Overlays menu. A hidden camera renders the Exploration profile of
/// PlayerCameraSettings (its pitch, field of view and the distance at a zoom, the start zoom unless changed here),
/// looking at the ground under the Scene view's pivot the way the Scene view faces; it copies the scene's main camera
/// (post-processing, volumes) when there is one. The Scene view's own camera is only read, never moved.
/// </summary>
[Overlay(typeof(SceneView), Id, "Game Camera", defaultDisplay = false)]
public sealed class GameCameraOverlay : IMGUIOverlay
{
    public const string Id = "safe-haven-game-camera";
    private const string SettingsPath = "Assets/_Project/Data/Camera/PlayerCameraSettings.asset";
    private const string ZoomKey = "SafeHaven.GameCamera.Zoom";
    private const int Width = 384, Height = 216;
    private const double MostEvery = 0.1, AtLeastEvery = 1.0; // re-rendered when the view moves, and each second for edits

    private Camera preview;
    private RenderTexture target;
    private PlayerCameraSettings settings;
    private Vector3 lastPivot = new Vector3(float.NaN, 0f, 0f);
    private float lastYaw, lastZoom = -1f;
    private double renderedAt;

    /// <summary>Where it shows the game's zoom between nearest (0) and farthest (1); the start zoom when never set.</summary>
    internal static float Zoom(PlayerCameraSettings settings) => EditorPrefs.GetFloat(ZoomKey, settings != null ? settings.InitialZoom : 0.5f);

    /// <summary>The game camera's pose looking at <paramref name="ground"/> from the Exploration profile at a zoom, facing
    /// <paramref name="yaw"/> (degrees about up).</summary>
    internal static (Vector3 Position, Quaternion Rotation, float FieldOfView) Pose(PlayerCameraSettings settings, Vector3 ground, float yaw, float zoom)
    {
        PlayerCameraSettings.Profile profile = settings.GetProfile(GameState.Exploration);
        float distance = Mathf.Lerp(profile.minDistance, profile.maxDistance, Mathf.Clamp01(zoom));
        Quaternion rotation = Quaternion.Euler(profile.pitch, yaw, 0f);
        return (ground - rotation * Vector3.forward * distance, rotation, profile.fieldOfView);
    }

    public override void OnCreated() => EditorApplication.update += Tick;

    public override void OnWillBeDestroyed()
    {
        EditorApplication.update -= Tick;
        Release();
    }

    private void Release()
    {
        if (preview != null) Object.DestroyImmediate(preview.gameObject);
        if (target != null)
        {
            target.Release();
            Object.DestroyImmediate(target);
        }

        preview = null;
        target = null;
    }

    // Rendered outside the GUI pass, when shown and the view moved (at most ten times a second), or each second.
    private void Tick()
    {
        if (!displayed || !(containerWindow is SceneView view) || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            if (preview != null && !displayed) Release();
            return;
        }

        settings ??= AssetDatabase.LoadAssetAtPath<PlayerCameraSettings>(SettingsPath);
        if (settings == null) return;
        double now = EditorApplication.timeSinceStartup;
        float yaw = view.rotation.eulerAngles.y, zoom = Zoom(settings);
        bool moved = view.pivot != lastPivot || !Mathf.Approximately(yaw, lastYaw) || !Mathf.Approximately(zoom, lastZoom);
        if (!(moved && now - renderedAt >= MostEvery) && now - renderedAt < AtLeastEvery) return;
        lastPivot = view.pivot;
        lastYaw = yaw;
        lastZoom = zoom;
        renderedAt = now;
        Render(view, yaw, zoom);
        view.Repaint();
    }

    private void Render(SceneView view, float yaw, float zoom)
    {
        if (target == null)
        {
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.DefaultHDR) { name = "Game Camera Preview", hideFlags = HideFlags.HideAndDontSave };
            target.Create();
        }

        if (preview == null)
        {
            GameObject holder = EditorUtility.CreateGameObjectWithHideFlags("Game Camera Preview", HideFlags.HideAndDontSave, typeof(Camera));
            preview = holder.GetComponent<Camera>();
            preview.enabled = false;
            Camera main = Camera.main;
            if (main != null)
            {
                preview.CopyFrom(main);
                UniversalAdditionalCameraData from = main.GetUniversalAdditionalCameraData(), to = preview.GetUniversalAdditionalCameraData();
                to.renderPostProcessing = from.renderPostProcessing;
                to.antialiasing = from.antialiasing;
                to.volumeLayerMask = from.volumeLayerMask;
                to.renderShadows = from.renderShadows;
            }
            else
            {
                preview.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            }

            preview.enabled = false;
            preview.cameraType = CameraType.Game;
        }

        Vector3 ground = Ground(view.pivot);
        (Vector3 position, Quaternion rotation, float fieldOfView) = Pose(settings, ground, yaw, zoom);
        preview.transform.SetPositionAndRotation(position, rotation);
        preview.fieldOfView = fieldOfView;
        preview.aspect = (float)Width / Height;
        var request = new RenderPipeline.StandardRequest { destination = target };
        if (RenderPipeline.SupportsRenderRequest(preview, request))
        {
            RenderPipeline.SubmitRenderRequest(preview, request);
        }
        else
        {
            preview.targetTexture = target;
            preview.Render();
            preview.targetTexture = null;
        }
    }

    // The ground under a point (the Scene view's pivot can float above it), else the point.
    private static Vector3 Ground(Vector3 at)
    {
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            TerrainData data = terrain.terrainData;
            if (data == null) continue;
            Vector3 corner = terrain.transform.position, size = data.size;
            if (at.x >= corner.x && at.z >= corner.z && at.x <= corner.x + size.x && at.z <= corner.z + size.z)
            {
                return new Vector3(at.x, terrain.SampleHeight(at) + corner.y, at.z);
            }
        }

        return at;
    }

    public override void OnGUI()
    {
        if (settings == null)
        {
            settings = AssetDatabase.LoadAssetAtPath<PlayerCameraSettings>(SettingsPath);
            if (settings == null)
            {
                EditorGUILayout.LabelField("No PlayerCameraSettings at " + SettingsPath, EditorStyles.miniLabel);
                return;
            }
        }

        Rect area = GUILayoutUtility.GetRect(Width, Height, GUILayout.Width(Width), GUILayout.Height(Height));
        if (target != null && Event.current.type == EventType.Repaint)
        {
            GUI.DrawTexture(area, target, ScaleMode.ScaleToFit, false);
        }

        float zoom = Zoom(settings);
        float now = EditorGUILayout.Slider(new GUIContent("Zoom", "The game's zoom it shows: 0 nearest, 1 farthest (the game starts at " + settings.InitialZoom.ToString("0.00") + ")"), zoom, 0f, 1f);
        if (!Mathf.Approximately(now, zoom)) EditorPrefs.SetFloat(ZoomKey, now);
    }

    /// <summary>The World Tools Overlays row: shows or hides this in the last active Scene view.</summary>
    public static void DrawControl()
    {
        SceneView view = SceneView.lastActiveSceneView;
        if (view == null || !view.TryGetOverlay(Id, out Overlay overlay)) return;
        bool shown = EditorGUILayout.ToggleLeft(new GUIContent("Game camera", "The world as the game's top-down camera frames it, at the Scene view's middle, in a corner of the Scene view"), overlay.displayed);
        if (shown != overlay.displayed) overlay.displayed = shown;
    }
}
