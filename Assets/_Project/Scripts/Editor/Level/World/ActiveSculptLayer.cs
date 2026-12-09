using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// The active sculpt layer (Unreal's active edit layer): chosen once, after which sculpting on the terrain goes into it
/// without Sculpt here or Keep. Selecting a terrain under it opens a <see cref="SculptSession"/>; selecting anything else
/// keeps the strokes and builds, and the session opens again when the terrain is selected next (after that build).
/// Builds wait while the terrain is selected (sculpting is not a hand edit to fold into the ground). Strokes outside the
/// layer's outline stay in the ground as hand edits, as in a session started by hand.
/// </summary>
[InitializeOnLoad]
public static class ActiveSculptLayer
{
    private const string Key = "SafeHaven.ActiveSculptLayer";

    private static SculptLayerFeature layer;
    private static bool resolved;
    private static bool follow = true;
    private static Object failedFor; // the terrain no session could open on (not under the layer): not tried every frame

    static ActiveSculptLayer()
    {
        Selection.selectionChanged += OnSelectionChanged;
        ToolManager.activeToolChanged += OnSelectionChanged; // a World tool's brush (Biome, Scatter) needs builds to run
        EditorSceneManager.sceneOpened += (scene, mode) => resolved = false; // the layer's scene may be back
        Undo.undoRedoPerformed += () =>
        {
            if (layer == null) resolved = false; // a deleted layer brought back by undo is active again
        };
        SculptSession.Ended += () => follow = true; // kept by a build, a save or Keep: open again once that is done
        EditorApplication.update += Update;
        SceneView.duringSceneGui += DrawLabel;
    }

    /// <summary>The active layer (null: none). Lasts the editor session, through reloads.</summary>
    public static SculptLayerFeature Layer
    {
        get
        {
            if (!resolved || (object)layer != null && layer == null) // deleted since: looked up again (once; none is cached as none)
            {
                resolved = true;
                string id = SessionState.GetString(Key, "");
                layer = !string.IsNullOrEmpty(id) && GlobalObjectId.TryParse(id, out GlobalObjectId parsed)
                    ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) as SculptLayerFeature
                    : null;
            }

            return layer != null ? layer : null; // a deleted layer reads as none
        }
        set
        {
            if (value == Layer)
            {
                return;
            }

            if (SculptSession.Automatic) SculptSession.Keep(); // the old layer's strokes are its own
            layer = value;
            resolved = true;
            SessionState.SetString(Key, value != null ? GlobalObjectId.GetGlobalObjectIdSlow(value).ToString() : "");
            follow = true;
        }
    }

    /// <summary>The selected terrain, when the active layer lies over it (the one strokes there would go into). None while
    /// one of the World tools is in use: their brushes need builds, which a session holds back.</summary>
    public static Terrain SelectedTerrain()
    {
        SculptLayerFeature active = Layer;
        GameObject selected = Selection.activeGameObject;
        if (active == null || ToolManager.activeToolType != null && ToolManager.activeToolType.Assembly == typeof(ActiveSculptLayer).Assembly || selected == null || !selected.TryGetComponent(out Terrain terrain) || terrain.terrainData == null ||
            terrain.gameObject.scene != active.gameObject.scene || !active.isActiveAndEnabled)
        {
            return null;
        }

        Bounds b = active.WorldBounds();
        return WorldBuilder.FlatRect(terrain).Overlaps(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z)) ? terrain : null;
    }

    internal static void OnSelectionChanged()
    {
        // Leaving the terrain keeps at once (and builds); coming to it opens on the next update, once no build waits.
        if (SculptSession.Automatic && SelectedTerrain() == null)
        {
            SculptSession.Keep();
        }

        failedFor = null;
        follow = true;
    }

    private static void Update()
    {
        if (!follow || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || WorldBuilder.Building ||
            WorldBuilder.BuildDue && !WorldBuilder.Paused)
        {
            return; // a build waits: opening now would pause it (its strokes would land on unbuilt ground)
        }

        follow = false;
        Open();
    }

    /// <summary>Opens a session on the active layer when a terrain under it is selected and none is open (this one or
    /// one by hand). True when it opened.</summary>
    internal static bool Open()
    {
        Terrain terrain = SelectedTerrain();
        if (terrain == null || SculptSession.Active != null || terrain == failedFor)
        {
            return false;
        }

        if (!SculptSession.Start(Layer, automatic: true))
        {
            failedFor = terrain; // not under the layer after all, or the layer too weak: tried again on the next selection
            return false;
        }

        return true;
    }

    private static void DrawLabel(SceneView view)
    {
        if (!SculptSession.Automatic || SculptSession.Active == null)
        {
            return;
        }

        Handles.BeginGUI();
        var area = new Rect(10f, view.position.height - 78f, 330f, 46f);
        GUILayout.BeginArea(area, EditorStyles.helpBox);
        GUILayout.Label($"Sculpting into {SculptSession.Active.name}: kept when you select something else", EditorStyles.miniLabel);
        using (new GUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Keep now", "Keep the strokes in the layer and build; sculpting goes on after"), EditorStyles.miniButton))
            {
                SculptSession.Keep();
            }

            if (GUILayout.Button(new GUIContent("Stop", "No active layer: strokes become hand edits again (these are kept first)"), EditorStyles.miniButton))
            {
                Layer = null;
            }
        }

        GUILayout.EndArea();
        Handles.EndGUI();
    }
}
