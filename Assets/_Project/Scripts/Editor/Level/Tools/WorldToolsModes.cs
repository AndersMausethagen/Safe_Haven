using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

/// <summary>
/// World Tools' Landscape and Foliage tabs, laid out as Unreal's Landscape and Foliage modes: a few tools in a row, the one
/// in use lit, its settings under it. Landscape: Sculpt (Unity's terrain brushes), Paint (a ground picked is the ground
/// painted), Manage (the terrain's look, relief, generating, walking). Foliage: Biome, Props and Grass brushes in one
/// place. Strokes are final as in Unreal: rocks and props there follow the ground, nothing rebuilds (HandEdits).
/// </summary>
public sealed partial class WorldToolsWindow
{
    public enum LandscapeMode
    {
        Sculpt = 0,
        Paint = 1,
        Manage = 2,
    }

    public enum FoliageKind
    {
        Biome = 0,
        Props = 1,
        Grass = 2,
    }

    private static readonly string[] LandscapeModeNames = { "Sculpt", "Paint", "Manage" };
    private static readonly string[] FoliageKindNames = { "Biome", "Props", "Grass" };
    private const string LandscapeModeKey = "SafeHaven.WorldTools.LandscapeMode";
    private const string FoliageKindKey = "SafeHaven.WorldTools.FoliageKind";
    private static bool showMoreBrushes;
    private static bool showOverlaySettings;

    public static LandscapeMode Landscape
    {
        get => (LandscapeMode)Mathf.Clamp(EditorPrefs.GetInt(LandscapeModeKey, 0), 0, 2);
        set => EditorPrefs.SetInt(LandscapeModeKey, (int)value);
    }

    public static FoliageKind Foliage
    {
        get => (FoliageKind)Mathf.Clamp(EditorPrefs.GetInt(FoliageKindKey, 0), 0, 2);
        set
        {
            // One brush at a time: showing another kind stops the brushes that are not it.
            if (value != FoliageKind.Biome) BiomeBrush.StopPainting();
            if (value != FoliageKind.Props) ScatterBrush.StopPainting();
            EditorPrefs.SetInt(FoliageKindKey, (int)value);
        }
    }

    /// <summary>Opens World Tools on Foliage with this brush showing.</summary>
    public static void ShowFoliage(FoliageKind kind)
    {
        Foliage = kind;
        Open(Tab.Foliage);
    }

    /// <summary>Opens World Tools on Landscape in this mode.</summary>
    public static void ShowLandscape(LandscapeMode mode)
    {
        Landscape = mode;
        Open(Tab.Landscape);
    }

    internal static void RepaintOpen()
    {
        foreach (WorldToolsWindow window in Resources.FindObjectsOfTypeAll<WorldToolsWindow>())
        {
            window.Repaint();
        }
    }

    // ------------------------------------------------------------------ Landscape

    private void DrawLandscape()
    {
        Terrain terrain = FocusTerrain();
        WorldLook current = DrawLookTabs(terrain);
        EditorGUILayout.LabelField(terrain != null ? $"Terrain in view: {terrain.name}" : "No terrain in view", EditorStyles.miniLabel);
        LandscapeMode mode = (LandscapeMode)GUILayout.Toolbar((int)Landscape, LandscapeModeNames, GUILayout.Height(24f));
        if (mode != Landscape)
        {
            Landscape = mode;
        }

        switch (mode)
        {
            case LandscapeMode.Sculpt:
                DrawSculpt(terrain);
                break;
            case LandscapeMode.Paint:
                DrawPaint(terrain, current);
                break;
            default:
                DrawManage(terrain, current);
                break;
        }
    }

    private static void DrawSculpt(Terrain terrain)
    {
        EditorGUILayout.LabelField("Pick a brush and drag on the ground. Size and strength: the brush overlay in the Scene view. " +
                                   "Each stroke is one Ctrl+Z; rocks and props there follow the ground.", EditorStyles.wordWrappedMiniLabel);
        using (new EditorGUI.DisabledScope(terrain == null))
        {
            BrushGrid(TerrainBrushes.Sculpt, terrain);
            showMoreBrushes = EditorGUILayout.Foldout(showMoreBrushes, "More brushes", true);
            if (showMoreBrushes)
            {
                BrushGrid(TerrainBrushes.More, terrain);
            }
        }

        Section("Layers", "Sculpting kept apart from the ground (Unreal's edit layers)");
        EditorGUILayout.LabelField("A Sculpt Layer holds its sculpting apart: switch it off, weaken it, move it, or bake it in. " +
                                   "An Erosion area wears its ground again with every build.", EditorStyles.wordWrappedMiniLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            DrawButton("Sculpt Layer", "Draw its outline, then sculpt into it (it lights while sculpting goes in)", () => WorldMenus.MakeSculptLayer());
            DrawButton("Erosion Area", "Rain wears the ground under it: gullies down the slopes, fans at their feet", () => WorldMenus.MakeErosion());
        }

        if (ToolManager.activeToolType != null && TerrainBrushes.Sculpt.Concat(TerrainBrushes.More).Any(b => b.IsOn) &&
            GUILayout.Button(new GUIContent("Stop sculpting", "Back to the Move tool (Esc in the Scene view does too)")))
        {
            Tools.current = Tool.Move;
        }
    }

    // The brushes as a grid of toggles, the one in use lit.
    private static void BrushGrid(IReadOnlyList<TerrainBrushes.Brush> brushes, Terrain terrain)
    {
        const int columns = 4;
        for (int i = 0; i < brushes.Count; i += columns)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                for (int c = i; c < Mathf.Min(i + columns, brushes.Count); c++)
                {
                    TerrainBrushes.Brush brush = brushes[c];
                    using (new EditorGUI.DisabledScope(brush.Type == null))
                    {
                        bool on = brush.IsOn;
                        if (GUILayout.Toggle(on, new GUIContent(brush.Name, brush.Type == null ? brush.Tip + " (needs Unity's Terrain Tools package)" : brush.Tip),
                                             "Button", GUILayout.Height(26f)) && !on)
                        {
                            TerrainBrushes.Use(brush, terrain);
                        }
                    }
                }
            }
        }
    }

    private static void DrawPaint(Terrain terrain, WorldLook current)
    {
        DrawGroundPainting(terrain, current);

        Section("Paint the whole terrain", "Over everything at once (Ctrl+Z takes it back)");
        using (new EditorGUI.DisabledScope(terrain == null))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Auto-Paint", "Paint the terrain by its shape with its paint rules, then let the features paint over")))
                {
                    WorldTerrain world = WorldTerrainOf(terrain);
                    if (world.PaintRules == null)
                    {
                        WorldTerrainEditor.UseLook(world, terrain, current);
                    }

                    WorldPaint.Apply(terrain, world.PaintRules);
                    WorldBuilder.RebuildTerrain(terrain);
                }

                if (GUILayout.Button(new GUIContent("Rock on Steep Ground", "Paint the look's rocky ground on steep slopes and Cliff Rock on the steepest drops " +
                                                                          "(over what is there; paint any ground over them to change them)")))
                {
                    Debug.Log($"{terrain.name}: {TerrainRock.PaintSteepGround(terrain, WorldLook.Of(terrain))}.", terrain);
                }

                MenuButton("Add Moss", "Safe Haven/World/Terrain/Add Moss to Selected Terrain", "Live moss on the terrain's moss layer");
            }
        }

        EditorGUILayout.LabelField("A ground for a whole area by rules (steepness, height, hollows): Areas › Ground Paint.", EditorStyles.wordWrappedMiniLabel);
    }

    private static void DrawManage(Terrain terrain, WorldLook current)
    {
        Section("Terrain");
        using (new EditorGUI.DisabledScope(terrain == null))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent($"Use the {current.Name} Look", "Tessellated terrain material with the look's rock on steep ground, its grounds and paint rules")))
            {
                WorldTerrainEditor.UseLook(WorldTerrainOf(terrain), terrain, current);
            }

            MenuButton("Gentle Relief…", "Safe Haven/World/Terrain/Add Gentle Relief...", "Soft rises and dips on flat ground");
            if (GUILayout.Button(new GUIContent("Terrain Toolbox", "Unity's Terrain Tools: new terrains, heightmap import and export, splat maps")))
            {
                if (!EditorApplication.ExecuteMenuItem("Window/Terrain/Terrain Toolbox"))
                {
                    EditorUtility.DisplayDialog("Terrain Toolbox", "Unity's Terrain Tools package isn't installed, so there is no " +
                                                "Terrain Toolbox. Add com.unity.terrain-tools in the Package Manager to use it.", "OK");
                }
            }
        }

        Section("Whole world");
        using (new EditorGUILayout.HorizontalScope())
        {
            MenuButton("Haven World Planner", "Safe Haven/World/Haven World Planner", "The Haven world's recipe drawn as a map and counted, before anything is generated");
            MenuButton("Generate Haven World…", "Safe Haven/World/Generate Haven World", "Turns the recipe into the Haven's world (asks first)");
        }

        DrawRelief(terrain);
        using (new EditorGUI.DisabledScope(terrain == null))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Refresh Relief", "Rebuild the terrain's displacement from its ground layers (done by itself when layers change)")))
            {
                Debug.Log(GroundLayerPainter.RefreshDisplacement(terrain)
                    ? $"{terrain.name}: displacement rebuilt for {terrain.terrainData.terrainLayers.Length} ground layer(s)."
                    : $"{terrain.name}: not a tessellated world terrain; use a Look first.");
            }

            if (GUILayout.Button(new GUIContent("Layer Palettes", "Make Terrain Tools layer palettes for each look (Paint › the brush's Layer Palette)")))
            {
                Debug.Log($"World Tools: {GroundLayerPainter.EnsureLayerPalettes()} layer palette(s) made, in each look's Data/World folder.");
            }
        }

        Section("Walking");
        if (GUILayout.Button(new GUIContent("Rebake NavMesh", "Monsters and residents walk the ground as it is now")))
        {
            Debug.Log("World Tools: " + WorldBuilder.RebakeNavMesh());
        }

        EditorGUILayout.Space(6f);
        showOverlaySettings = EditorGUILayout.Foldout(showOverlaySettings, "Overlays (Scene view)", true, EditorStyles.foldoutHeader);
        if (showOverlaySettings)
        {
            WorldOverlays.DrawControls();
        }
    }

    // ------------------------------------------------------------------ Foliage

    private void DrawFoliage()
    {
        FoliageKind kind = (FoliageKind)GUILayout.Toolbar((int)Foliage, FoliageKindNames, GUILayout.Height(24f));
        if (kind != Foliage)
        {
            Foliage = kind;
        }

        EditorGUILayout.LabelField(kind == FoliageKind.Grass
                ? "Grass and small plants are the terrain's own: pick one in the brush's panel in the Scene view and drag."
                : "Drag in the Scene view to paint, Shift + drag erases, [ and ] size the brush, Esc stops. World: Select picks what is painted.",
            EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(2f);
        switch (kind)
        {
            case FoliageKind.Biome:
                BiomeBrush.Instance().DrawPanel();
                break;
            case FoliageKind.Props:
                ScatterBrush.Instance().DrawPanel();
                break;
            default:
                DrawGrass();
                break;
        }
    }

    private static void DrawGrass()
    {
        Terrain terrain = FocusTerrain();
        using (new EditorGUI.DisabledScope(terrain == null))
        {
            bool on = TerrainBrushes.PaintPlants.IsOn;
            if (GUILayout.Toggle(on, new GUIContent(on ? "Painting grass: drag in the Scene view" : "Paint Grass", TerrainBrushes.PaintPlants.Tip), "Button", GUILayout.Height(28f)) && !on)
            {
                TerrainBrushes.Use(TerrainBrushes.PaintPlants, terrain);
            }

            Section(terrain != null ? $"Plants on {terrain.name}" : "Plants", "The kinds the terrain can grow");
            if (terrain != null)
            {
                string kinds = string.Join(", ", terrain.terrainData.detailPrototypes.Where(p => p.prototype != null).Select(p => p.prototype.name).Distinct().Take(30));
                EditorGUILayout.LabelField(kinds.Length > 0 ? kinds : "None yet: add a look's plants below.", EditorStyles.wordWrappedMiniLabel);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Add a look's plants ▾", "Give the terrain a look's grass, moss, ferns and flowers to paint with")))
                {
                    var menu = new GenericMenu();
                    foreach (WorldLook look in WorldLook.All)
                    {
                        WorldLook chosen = look;
                        menu.AddItem(new GUIContent($"{look.Name} plants"), false, () =>
                        {
                            int added = GroundLayerPainter.AddDetails(terrain, chosen);
                            SceneView.lastActiveSceneView?.ShowNotification(new GUIContent(added > 0 ? $"{added} {chosen.Name} plant kind(s) added" : $"The terrain has the {chosen.Name} plants already"), 2.0);
                        });
                    }

                    menu.AddItem(new GUIContent("Grass and bushes (the original set)"), false,
                                 () => EditorApplication.ExecuteMenuItem("Safe Haven/World/Grass and Plants/Add Grass and Bushes to Selected Terrain"));
                    menu.ShowAsContext();
                }

                MenuButton("Fill With Grass…", "Safe Haven/World/Grass and Plants/Fill Selected Terrain With Grass...", "Grow grass and plants over the whole terrain, by ground layer");
                MenuButton("Clear Under Water", "Safe Haven/World/Grass and Plants/Clear Grass Under Water", "No grass growing in water");
            }
        }

        EditorGUILayout.LabelField("Plants by the water, in a meadow or a forest together with their ground and props: the Biome brush.",
                                   EditorStyles.wordWrappedMiniLabel);
    }
}
