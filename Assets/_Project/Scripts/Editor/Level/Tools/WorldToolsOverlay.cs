using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The "Safe Haven World" panel in the Scene view (shown by default; hide or dock it from the Scene view's
/// overlay menu, the ⋮ or the ` key): World mode (Place, Scatter, Biome, Select), the World Tools, Stick to Ground, dropping the
/// selection on the ground, sculpting, building the world and checking the scene, without leaving the Scene view. The
/// working tool's settings show in the "World tool" panel (<see cref="WorldToolSettingsOverlay"/>).</summary>
[Overlay(typeof(SceneView), Id, "Safe Haven World", true)]
public sealed class WorldToolsOverlay : Overlay
{
    private const string Id = "safe-haven-world-tools";

    public override VisualElement CreatePanelContent()
    {
        var root = new VisualElement { style = { width = 220f } };
        var gui = new IMGUIContainer(OnGUI);
        root.Add(gui);
        // The World mode buttons light up as soon as a tool starts or stops (not only when the mouse moves over them).
        System.Action repaint = gui.MarkDirtyRepaint;
        gui.RegisterCallback<AttachToPanelEvent>(_ => UnityEditor.EditorTools.ToolManager.activeToolChanged += repaint);
        gui.RegisterCallback<DetachFromPanelEvent>(_ => UnityEditor.EditorTools.ToolManager.activeToolChanged -= repaint);
        return root;
    }

    private static void OnGUI()
    {
        // World mode: the three tools that work in the Scene view, lit while working (Esc or W/E/R ends them).
        using (new EditorGUILayout.HorizontalScope())
        {
            bool placing = WorldMode.IsActive<PlaceTool>();
            if (GUILayout.Toggle(placing, new GUIContent("Place", "Place one at a time: the last picked prefab again (pick another in World Tools › Place), then click in the Scene view"), EditorStyles.miniButtonLeft) != placing)
            {
                if (placing) PrefabPlacer.Stop();
                else WorldShortcuts.StartPlacing(); // the last picked picture, as Alt+Shift+P; the Place tab when none
            }

            bool scattering = WorldMode.IsActive<ScatterTool>();
            if (GUILayout.Toggle(scattering, new GUIContent("Scatter", "Paint many from a palette (trees, rocks, nodes): drag in the Scene view"), EditorStyles.miniButtonMid) != scattering)
            {
                if (scattering) ScatterBrush.StopPainting();
                else ScatterBrush.StartPainting(true);
            }

            bool biome = WorldMode.IsActive<BiomeTool>();
            if (GUILayout.Toggle(biome, new GUIContent("Biome", "Paint a biome's ground, plants and props at once (meadow, forest floor, riverbank)"), EditorStyles.miniButtonMid) != biome)
            {
                if (biome) BiomeBrush.StopPainting();
                else BiomeBrush.StartPainting(true);
            }

            bool selecting = WorldMode.IsActive<SelectTool>();
            if (GUILayout.Toggle(selecting, new GUIContent("Select", "Brush over placed and painted props to select them, then Reapply, Replace, Drop, Thin out or Delete; or pick the floating ones"), EditorStyles.miniButtonRight) != selecting)
            {
                if (selecting) WorldMode.Leave<SelectTool>();
                else WorldMode.Enter<SelectTool>();
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Tools…", "All the world tools: place, landscape, foliage, splines, areas, sky, scene")))
            {
                WorldToolsWindow.Open(WorldToolsWindow.Tab.Splines);
            }

            // As Unreal's Landscape mode button: the Sculpt brush on the terrain in view, the Landscape tab beside it.
            bool sculpting = System.Array.Exists(TerrainBrushes.Sculpt, b => b.IsOn) || System.Array.Exists(TerrainBrushes.More, b => b.IsOn);
            if (GUILayout.Toggle(sculpting, new GUIContent("Sculpt", "Sculpt the terrain in view: drag in the Scene view (Landscape tab for the other brushes)"), "Button") != sculpting)
            {
                if (sculpting)
                {
                    UnityEditor.Tools.current = Tool.Move;
                }
                else
                {
                    WorldToolsWindow.ShowLandscape(WorldToolsWindow.LandscapeMode.Sculpt);
                    TerrainBrushes.Use(TerrainBrushes.Sculpt[0]);
                }
            }
        }

        if (PrefabPlacer.Active != null && GUILayout.Button($"Stop placing {PrefabPlacer.Active.name}"))
        {
            PrefabPlacer.Stop();
        }

        PlacementSettings.StickToGround = EditorGUILayout.ToggleLeft(
            new GUIContent("Stick to ground", "Dragged-in, duplicated and moved objects settle on the ground"), PlacementSettings.StickToGround);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Drop", "Set the selected objects on the ground (End)")))
            {
                EditorApplication.ExecuteMenuItem("Safe Haven/World/Place/Drop Selection to Ground _END");
            }

            if (GUILayout.Button(new GUIContent("Drop + Align", "...tilted with the slope (Shift+End)")))
            {
                EditorApplication.ExecuteMenuItem("Safe Haven/World/Place/Drop and Align to Slope #_END");
            }

            if (GUILayout.Button(new GUIContent("Physics", "Let them fall and settle naturally, then remove the physics (Ctrl+End; Ctrl+Shift+End keeps them upright). A selected folder drops everything in it")))
            {
                EditorApplication.ExecuteMenuItem("Safe Haven/World/Place/Drop with Physics %_END");
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Build World", "Rebuild the rivers, paths, cliffs and forests that changed")))
            {
                WorldBuilder.BuildNow();
            }

            if (GUILayout.Button(new GUIContent("Check Scene", "Make it playable as a home or a raid, and see what is missing")))
            {
                WorldToolsWindow.Open(WorldToolsWindow.Tab.Scene);
            }
        }
    }
}
