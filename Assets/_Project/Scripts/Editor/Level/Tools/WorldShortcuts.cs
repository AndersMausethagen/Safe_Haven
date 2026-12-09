using System.Linq;
using UnityEditor;
using UnityEditor.ShortcutManagement;

/// <summary>Keys for the four World tools in the Scene view (World Tools review 2026-12-09, UX 7): Alt+Shift+P Place (the
/// last picked picture), Alt+Shift+S Scatter, Alt+Shift+B Biome, Alt+Shift+E Select; again to stop. Alt+1-4 were the Scene
/// view's render modes. Changed in Edit › Shortcuts › Safe Haven.</summary>
public static class WorldShortcuts
{
    [Shortcut("Safe Haven/World: Place", typeof(SceneView), UnityEngine.KeyCode.P, ShortcutModifiers.Alt | ShortcutModifiers.Shift)]
    private static void Place()
    {
        if (WorldMode.IsActive<PlaceTool>())
        {
            PrefabPlacer.Stop();
            return;
        }

        StartPlacing();
    }

    /// <summary>Places the last picked picture again (the key and the World panel's Place button alike); opens World Tools ›
    /// Place to pick one when nothing was picked yet.</summary>
    internal static void StartPlacing()
    {
        UnityEngine.GameObject last = PrefabPlacer.LastPicked;
        PrefabCatalog.Entry entry = last != null ? PrefabCatalog.All.FirstOrDefault(e => e.Prefab == last || e.Looks.Contains(last)) : null;
        if (entry != null)
        {
            PrefabPlacer.Start(entry.Looks.Count > 0 ? entry.Looks : new System.Collections.Generic.List<UnityEngine.GameObject> { entry.Prefab });
        }
        else if (last != null)
        {
            PrefabPlacer.Start(last);
        }
        else
        {
            WorldToolsWindow.Open(WorldToolsWindow.Tab.Place); // nothing picked yet: pick one there
        }
    }

    [Shortcut("Safe Haven/World: Scatter", typeof(SceneView), UnityEngine.KeyCode.S, ShortcutModifiers.Alt | ShortcutModifiers.Shift)]
    private static void Scatter()
    {
        if (WorldMode.IsActive<ScatterTool>()) ScatterBrush.StopPainting();
        else ScatterBrush.StartPainting(true);
    }

    [Shortcut("Safe Haven/World: Biome", typeof(SceneView), UnityEngine.KeyCode.B, ShortcutModifiers.Alt | ShortcutModifiers.Shift)]
    private static void Biome()
    {
        if (WorldMode.IsActive<BiomeTool>()) BiomeBrush.StopPainting();
        else BiomeBrush.StartPainting(true);
    }

    [Shortcut("Safe Haven/World: Select", typeof(SceneView), UnityEngine.KeyCode.E, ShortcutModifiers.Alt | ShortcutModifiers.Shift)]
    private static void Select()
    {
        if (WorldMode.IsActive<SelectTool>()) WorldMode.Leave<SelectTool>();
        else WorldMode.Enter<SelectTool>();
    }
}
