using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// One place for building the world (Safe Haven › World Tools, or the Scene view's "Safe Haven World" overlay):
/// <list type="bullet">
/// <item>Place: every level prefab (rocks, trees, forest floor, resources, buildings, raid pieces, creatures) as a
/// picture, searchable; click one and click in the Scene view to place it on the ground, or drag it in.</item>
/// <item>Build: the World Builder, by look (the Haven's Forest Lake or the raids' Mossy Forest): draw rivers, paths,
/// cliffs, ravines, forests and ground paint; the look's biomes (draw an area or brush them on); build; every feature in
/// the scene.</item>
/// <item>Ground: sculpting, the terrain's look, auto-paint and ground layers to paint with, relief, NavMesh.</item>
/// <item>Water and Plants, Sky and Weather: the water, grass, moss, day/night, weather and fog tools.</item>
/// <item>Scene: make the scene playable as a home or a raid, and what is missing.</item>
/// </list>
/// The buttons run the same menu items as the Safe Haven › World and Safe Haven › Scene menus.
/// </summary>
public sealed class WorldToolsWindow : EditorWindow
{
    public enum Tab
    {
        Place = 0,
        Build = 1,
        Ground = 2,
        WaterAndPlants = 3,
        SkyAndWeather = 4,
        Scene = 5,
    }

    private static readonly string[] TabNames = { "Place", "Build", "Ground", "Water & Plants", "Sky", "Scene" };

    /// <summary>Every menu item a button here runs (checked by WorldToolsTests, so a renamed menu is caught).</summary>
    public static readonly string[] MenuPaths =
    {
        "Safe Haven/World/Place/Scatter Brush", "Safe Haven/World/Place/Drop Selection to Ground _END",
        "Safe Haven/World/Place/Drop and Align to Slope #_END", "Safe Haven/World/Place/Drop with Physics %_END",
        "Safe Haven/World/Terrain/Add Gentle Relief...", "Safe Haven/World/Terrain/Add Moss to Selected Terrain",
        "Safe Haven/World/Haven World Planner", "Safe Haven/World/Generate Haven World",
        "Safe Haven/World/Build Now", "Safe Haven/World/Rebuild Everything", "Safe Haven/World/Give Hand Paint Back to Features",
        "Safe Haven/World/Terrain Surface", "Safe Haven/World/Mesh Surface",
        "Safe Haven/World/Water/Create Pond", "Safe Haven/World/Water/Create River Section", "Safe Haven/World/Water/Create Waterfall...",
        "Safe Haven/World/Water/Make Selected Still Water", "Safe Haven/World/Water/Make Selected Flowing Water",
        "Safe Haven/World/Water/Make Selected Disturb Water", "Safe Haven/World/Water/Carve Terrain Under Selected Water...",
        "Safe Haven/World/Grass and Plants/Add Grass and Bushes to Selected Terrain", "Safe Haven/World/Grass and Plants/Fill Selected Terrain With Grass...",
        "Safe Haven/World/Grass and Plants/Clear Grass Under Water",
        "Safe Haven/World/Grass and Plants/Make Selected Push Grass",
        "Safe Haven/World/Sky and Weather/Sky Controller", "Safe Haven/World/Sky and Weather/Add Day, Night and Weather to Scene",
        "Safe Haven/World/Sky and Weather/Add Shared Moss Wind", "Safe Haven/World/Sky and Weather/Fog/Set Up Open Scene",
        "Safe Haven/World/Sky and Weather/Fog/Set Up Fog",
        "Safe Haven/World/Sky and Weather/Fog/Set Up Light Shafts",
        "Safe Haven/World/Sky and Weather/Fog/Add Drifting Mist to Selected Terrain",
        "Safe Haven/World/Sky and Weather/Fog/Apply Preset/Clear (no fog)", "Safe Haven/World/Sky and Weather/Fog/Apply Preset/Morning Mist",
        "Safe Haven/World/Sky and Weather/Fog/Apply Preset/Ground Blanket", "Safe Haven/World/Sky and Weather/Fog/Apply Preset/Misty Woods",
        "Safe Haven/World/Sky and Weather/Fog/Apply Preset/Marsh", "GameObject/Safe Haven/World/Fog Area",
        "Safe Haven/Scene/Level Check", "Safe Haven/Scene/Assign Missing Save Ids", "Safe Haven/Scene/Tidy Hierarchy",
        "Safe Haven/Scene/Play Haven (Isolated Saves)", "Safe Haven/Scene/Play Prologue (Isolated Saves)",
    };

    private Tab tab;
    private string search = "";
    private string category = "All";
    private string set = "All";
    private static string groundSet = "Forest Lake";
    private static Vector2 groundScroll;
    private Vector2 scroll;
    private ScenePlayability.Kind kind;
    private List<ScenePlayability.Issue> issues;
    private string sceneReport = "";
    private Editor fogEditor;
    private Editor mistEditor;
    private AtmosphericFog atmosphereTarget;
    private bool showFogSettings;
    private bool showMistSettings;

    [MenuItem("Safe Haven/World Tools", false, 0)]
    private static void OpenMenu() => Open(Tab.Place);

    public static WorldToolsWindow Open(Tab tab)
    {
        // The first time, docked as a tab beside the Inspector (a side column, not a floating window); after that
        // wherever the user put it.
        System.Type inspector = System.Type.GetType("UnityEditor.InspectorWindow,UnityEditor");
        var window = HasOpenInstances<WorldToolsWindow>() || inspector == null
            ? GetWindow<WorldToolsWindow>("World Tools")
            : GetWindow<WorldToolsWindow>("World Tools", true, inspector);
        window.minSize = new Vector2(240f, 200f);
        window.tab = tab;
        if (tab == Tab.Scene)
        {
            window.RunCheck();
        }

        window.Show();
        return window;
    }

    private void OnEnable()
    {
        tileSize = EditorPrefs.GetFloat("SafeHaven.Place.TileSize", 72f);
        SceneKeys.WindowOpened(); // the placer's keys work here right after a tile is clicked
        kind = ScenePlayability.Detect(SceneManager.GetActiveScene()) ?? ScenePlayability.Kind.SafeHaven;
        EditorApplication.projectChanged += PrefabCatalog.Refresh;
        EditorApplication.projectChanged += ForgetBiomes;
        EditorApplication.projectChanged += FeaturePresets.Forget;
    }

    private void OnSelectionChange() => Repaint(); // the selection decides what several tabs offer

    private void OnDisable()
    {
        EditorApplication.projectChanged -= PrefabCatalog.Refresh;
        EditorApplication.projectChanged -= ForgetBiomes;
        EditorApplication.projectChanged -= FeaturePresets.Forget;
        if (fogEditor != null) DestroyImmediate(fogEditor);
        if (mistEditor != null) DestroyImmediate(mistEditor);
    }

    // The illustrated guide in the repo (Docs/WorldToolsGuide), one section per tab: the "?" beside the tabs opens it there.
    internal const string GuidePath = "Docs/WorldToolsGuide/index.html";
    internal static readonly string[] GuideSections = { "place", "build", "ground", "water", "sky", "scene" };

    /// <summary>A section's page beside the guide (go/&lt;section&gt;.html), which sends the browser to that section: Windows
    /// drops a "#section" from a file URL it opens.</summary>
    internal static string GuideSectionPath(Tab of) =>
        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(GuidePath), "go", GuideSections[(int)of] + ".html").Replace('\\', '/');

    /// <summary>The guide's address for a tab: its section's page as a file URL, or null when the guide is missing.</summary>
    internal static string GuideUrl(Tab of)
    {
        string path = System.IO.Path.GetFullPath(GuideSectionPath(of));
        return System.IO.File.Exists(path) ? new Uri(path).AbsoluteUri : null;
    }

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            tab = (Tab)GUILayout.SelectionGrid((int)tab, TabNames, position.width < 420f ? 3 : TabNames.Length, EditorStyles.miniButton);
            string guide = GuideUrl(tab);
            using (new EditorGUI.DisabledScope(guide == null))
            {
                if (GUILayout.Button(new GUIContent("?", $"How to use the {TabNames[(int)tab]} tab: the illustrated World Tools guide"), EditorStyles.miniButton, GUILayout.Width(22f)))
                {
                    Application.OpenURL(guide);
                }
            }
        }

        EditorGUILayout.Space(4f);
        switch (tab)
        {
            case Tab.Place:
                DrawPlace();
                break;
            case Tab.Build:
                scroll = EditorGUILayout.BeginScrollView(scroll);
                DrawBuild();
                EditorGUILayout.EndScrollView();
                break;
            case Tab.Ground:
                scroll = EditorGUILayout.BeginScrollView(scroll);
                DrawGround();
                EditorGUILayout.EndScrollView();
                break;
            case Tab.WaterAndPlants:
                scroll = EditorGUILayout.BeginScrollView(scroll);
                DrawWaterAndPlants();
                EditorGUILayout.EndScrollView();
                break;
            case Tab.SkyAndWeather:
                scroll = EditorGUILayout.BeginScrollView(scroll);
                DrawSky();
                EditorGUILayout.EndScrollView();
                break;
            case Tab.Scene:
                scroll = EditorGUILayout.BeginScrollView(scroll);
                DrawScene();
                EditorGUILayout.EndScrollView();
                break;
        }
    }

    // ------------------------------------------------------------------ Place

    private void DrawPlace()
    {
        bool wasOpen = EditorPrefs.GetBool("SafeHaven.Place.SettingsOpen", true);
        bool settingsOpen = EditorGUILayout.Foldout(wasOpen, "Placement settings", true);
        if (settingsOpen != wasOpen)
        {
            EditorPrefs.SetBool("SafeHaven.Place.SettingsOpen", settingsOpen);
        }

        if (settingsOpen)
        {
            using (new EditorGUI.IndentLevelScope())
            {
                DrawPlacementSettings();
            }
        }

        EditorGUILayout.Space(2f);
        using (new EditorGUILayout.HorizontalScope())
        {
            search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
            if (GUILayout.Button(new GUIContent("↻", "Look for new prefabs"), GUILayout.Width(24f)))
            {
                PrefabCatalog.Refresh();
            }
        }

        string[] categories = new[] { "All", PlaceFavourites.FavouritesShelf, PlaceFavourites.RecentShelf }.Concat(PrefabCatalog.Categories).ToArray();
        int index = Mathf.Max(0, Array.IndexOf(categories, category));
        index = GUILayout.SelectionGrid(index, categories, position.width < 330f ? 2 : 3, EditorStyles.miniButton);
        category = categories[index];
        string[] sets = new[] { "All" }.Concat(PrefabCatalog.Sets).ToArray();
        int setIndex = Mathf.Max(0, Array.IndexOf(sets, set));
        setIndex = GUILayout.Toolbar(setIndex, sets, EditorStyles.miniButton);
        set = sets[setIndex];

        List<PrefabCatalog.Entry> shown = PrefabCatalog.All
            .Where(e => category == "All" || PlaceFavourites.IsShelf(category) || e.Category == category)
            .Where(e => set == "All" || e.Set == set)
            .Where(e => string.IsNullOrWhiteSpace(search) || e.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();
        if (PlaceFavourites.IsShelf(category))
        {
            // The shelf's own order (Recent: the latest first); right-click a picture to star it.
            List<string> shelf = PlaceFavourites.Shelf(category);
            var order = new Dictionary<string, int>();
            for (int i = 0; i < shelf.Count; i++)
            {
                order[shelf[i]] = i;
            }

            shown = shown.Select(e => (e, at: order.TryGetValue(AssetDatabase.AssetPathToGUID(e.Path), out int at) ? at : -1))
                         .Where(x => x.at >= 0).OrderBy(x => x.at).Select(x => x.e).ToList();
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField(new GUIContent($"{shown.Count} · click one, then in the Scene view", "Click a picture, then click in the Scene view to place it (the keys are under Placement settings). Or drag it in."), EditorStyles.miniLabel);
            float size = GUILayout.HorizontalSlider(tileSize, 48f, 112f, GUILayout.Width(70f));
            if (!Mathf.Approximately(size, tileSize))
            {
                tileSize = size;
                EditorPrefs.SetFloat("SafeHaven.Place.TileSize", tileSize);
            }
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);
        float tile = tileSize;
        float rowHeight = tile + 22f; // the picture and its name
        int columns = Mathf.Max(1, Mathf.FloorToInt((position.width - 24f) / (tile + 6f)));
        bool loading = false;
        for (int i = 0, row = 0; i < shown.Count; i += columns, row++)
        {
            // Only the rows in view ask for their pictures: each preview takes Unity seconds to make, and asking for all
            // of them at once held the Editor up for minutes ("Hold on... WorldToolsWindow.Repaint").
            float top = row * rowHeight;
            if (top + rowHeight < scroll.y - rowHeight || top > scroll.y + position.height + rowHeight)
            {
                GUILayoutUtility.GetRect(1f, rowHeight);
                continue;
            }

            using (new EditorGUILayout.HorizontalScope(GUILayout.Height(rowHeight)))
            {
                for (int c = 0; c < columns && i + c < shown.Count; c++)
                {
                    loading |= DrawTile(shown[i + c], tile);
                }
            }
        }

        EditorGUILayout.EndScrollView();
        EditorGUILayout.Space(4f);
        using (new EditorGUILayout.HorizontalScope())
        {
            MenuButton("Scatter Brush", "Safe Haven/World/Place/Scatter Brush", "Paint many objects from a palette");
            MenuButton("Drop Selection", "Safe Haven/World/Place/Drop Selection to Ground _END", "Set the selected objects on the ground (End)");
            MenuButton("Drop + Align", "Safe Haven/World/Place/Drop and Align to Slope #_END", "...and tilt them with the slope (Shift+End)");
            MenuButton("Physics Drop", "Safe Haven/World/Place/Drop with Physics %_END", "Let them fall and settle naturally (Ctrl+End). A selected folder drops everything in it");
        }

        if (loading)
        {
            Repaint(); // previews are still being rendered
        }
    }

    /// <summary>Draws one prefab; returns true while its picture is still loading.</summary>
    private static bool DrawTile(PrefabCatalog.Entry entry, float size)
    {
        Texture preview = AssetPreview.GetAssetPreview(entry.Prefab);
        bool loading = preview == null && AssetPreview.IsLoadingAssetPreview(entry.Prefab.GetEntityId());
        preview ??= AssetPreview.GetMiniThumbnail(entry.Prefab);
        using (new EditorGUILayout.VerticalScope(GUILayout.Width(size)))
        {
            Rect rect = GUILayoutUtility.GetRect(size, size);
            bool active = PrefabPlacer.Active == entry.Prefab;
            if (active)
            {
                EditorGUI.DrawRect(rect, new Color(0.25f, 0.55f, 0.95f, 0.6f));
            }

            GUI.DrawTexture(new Rect(rect.x + 2, rect.y + 2, rect.width - 4, rect.height - 4), preview, ScaleMode.ScaleToFit);
            if (PlaceFavourites.IsFavouritePath(entry.Path))
            {
                GUI.Label(new Rect(rect.x + 3, rect.y + 1, 16, 16), "★", EditorStyles.boldLabel);
            }

            Event e = Event.current;
            if (rect.Contains(e.mousePosition))
            {
                if (e.type == EventType.MouseDown && e.button == 0)
                {
                    tilePressedAt = e.mousePosition;
                    if (active)
                    {
                        PrefabPlacer.Stop();
                    }
                    else
                    {
                        PrefabPlacer.Start(entry.Looks.Count > 0 ? entry.Looks : new List<GameObject> { entry.Prefab });
                    }

                    e.Use();
                }
                else if (e.type == EventType.ContextClick || (e.type == EventType.MouseDown && e.button == 1))
                {
                    // One catalogue, both ways (TODO: two prefab browsers): place it from here, edit it in the Content Editor.
                    GameObject prefab = entry.Prefab;
                    var menu = new GenericMenu();
                    bool favourite = PlaceFavourites.IsFavourite(prefab);
                    menu.AddItem(new GUIContent(favourite ? "Remove from Favourites" : "Add to Favourites"), false, () => PlaceFavourites.Toggle(prefab));
                    // Many at once with the Scatter brush (as dropping a mesh into Unreal's Foliage palette): every look of it.
                    List<GameObject> looks = entry.Looks.Count > 0 ? entry.Looks : new List<GameObject> { prefab };
                    menu.AddItem(new GUIContent("Scatter this"), false, () => ScatterBrush.OpenWith(looks));
                    menu.AddSeparator("");
                    menu.AddItem(new GUIContent("Edit in Content Editor"), false, () => ContentEditorWindow.OpenOn(typeof(PrefabBrowserSection), prefab));
                    menu.AddItem(new GUIContent("Open Prefab"), false, () => AssetDatabase.OpenAsset(prefab));
                    menu.AddItem(new GUIContent("Show in Project"), false, () => EditorGUIUtility.PingObject(prefab));
                    menu.ShowAsContext();
                    e.Use();
                }
                else if (e.type == EventType.MouseDrag && (e.mousePosition - tilePressedAt).sqrMagnitude > 64f)
                {
                    // Drag into the Scene view like from the Project window (Stick to Ground sets it down). Only past a
                    // few pixels: a click with a shaky hand places, it does not also start a drag.
                    PrefabPlacer.Stop();
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.objectReferences = new UnityEngine.Object[] { entry.Prefab };
                    DragAndDrop.StartDrag(entry.Name);
                    e.Use();
                }
            }

            string tip = entry.LookPaths.Count > 1 ? $"{entry.LookPaths.Count} looks (Tab: next look; Placement settings, New look each time: a new one each click):\n" + string.Join("\n", entry.LookPaths) : entry.Path;
            GUILayout.Label(new GUIContent(entry.Name, tip), EditorStyles.centeredGreyMiniLabel, GUILayout.Width(size));
        }

        return loading;
    }

    private static bool showKeys;
    private static Vector2 tilePressedAt;
    private float tileSize = 72f;

    /// <summary>How pieces are put down. inSceneView: the Scene view's World tool panel, which shows only what placing
    /// uses (Stick to ground is the Move tool's; the keys are in the Scene view's corner).</summary>
    public static void DrawPlacementSettings(bool inSceneView = false)
    {
        if (!inSceneView)
        {
            PlacementSettings.StickToGround = EditorGUILayout.ToggleLeft(
                new GUIContent("Stick to ground", "Objects dragged in, duplicated or moved with the Move tool settle on the ground"),
                PlacementSettings.StickToGround);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            PlacementSettings.AlignToSlope = EditorGUILayout.ToggleLeft(new GUIContent("Align to slope", "Tilt with the ground"),
                                                                        PlacementSettings.AlignToSlope, GUILayout.Width(140f));
            PlacementSettings.RandomTurn = EditorGUILayout.ToggleLeft(new GUIContent("Random turn", "Each placed object faces a new way"),
                                                                      PlacementSettings.RandomTurn, GUILayout.Width(110f));
        }

        Vector2 scale = PlacementSettings.ScaleRange;
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField(new GUIContent("Size", "Random size of each placed object"), GUILayout.Width(36f));
            EditorGUILayout.MinMaxSlider(ref scale.x, ref scale.y, 0.3f, 2f);
            EditorGUILayout.LabelField($"{scale.x:0.00}–{scale.y:0.00}", GUILayout.Width(70f));
        }

        PlacementSettings.ScaleRange = scale;
        PlacementSettings.RandomTilt = EditorGUILayout.Slider(
            new GUIContent("Random tilt", "Up to this many degrees of lean each way, new for each one placed: rocks that don't all stand straight"),
            PlacementSettings.RandomTilt, 0f, 30f);
        PlacementSettings.Sink = EditorGUILayout.Slider(
            new GUIContent("Sink", "Metres sunk into the ground: a little for small things, a metre or more sets a big rock in"),
            PlacementSettings.Sink, 0f, 3f);
        PlacementSettings.FaceOutOfSlope = EditorGUILayout.ToggleLeft(
            new GUIContent("Face out of slope", "Cliff faces, ledges and buttresses: the finished side turned downhill, out of the slope they are set into"),
            PlacementSettings.FaceOutOfSlope);
        PlacementSettings.NewLookEachTime = EditorGUILayout.ToggleLeft(
            new GUIContent("New look each time", "A rock with several looks (Shard Rock A to K) puts down a new random one after each placement. Off: the look stays; Tab changes it"),
            PlacementSettings.NewLookEachTime);
        string[] surfaces = PrefabPlacer.SurfaceChoices;
        if (surfaces.Length > 1)
        {
            // A generated prop with other surfaces beside its own (PropSurfaces): Crag Chunk in the grey Cliff Rock stone it
            // wears, or its Original texture. The same prefab either way; only the material is overridden.
            string[] options = surfaces.Append(PropSurfaces.Mixed).Append(PropSurfaces.FromBiome).ToArray();
            int current = Mathf.Max(0, Array.IndexOf(options, PlacementSettings.Surface));
            string asMade = PrefabPlacer.AsMadeLabel;
            string[] labels = surfaces.Select(o => o == PropSurfaces.AsMade ? asMade : o).ToArray();
            int picked = EditorGUILayout.Popup(new GUIContent("Surface", "The material it is put down in: as its prefab has it, another of its surfaces, Mixed (a random one each time), or From biome (the stone of the Biome Area it is put in). World: Select switches placed ones"), current,
                                               labels.Append(PropSurfaces.Mixed).Append(PropSurfaces.FromBiome).ToArray());
            if (picked != current)
            {
                PlacementSettings.Surface = options[picked];
                PrefabPlacer.SurfaceChanged();
            }

            if (PlacementSettings.Surface == PropSurfaces.Mixed)
            {
                // Mixed draws from the ticked ones only (all of them mixed Frost, Scorched and Shore in one run).
                HashSet<string> mix = PlacementSettings.MixedSurfaces;
                int mask = 0;
                for (int i = 0; i < surfaces.Length && i < 32; i++)
                {
                    mask |= mix.Contains(surfaces[i]) ? 1 << i : 0;
                }

                int ticked = EditorGUILayout.MaskField(new GUIContent("Mixed from", "The surfaces Mixed picks among: the plain stones until others are ticked"), mask, labels);
                if (ticked != mask)
                {
                    var now = new HashSet<string>(mix.Where(name => Array.IndexOf(surfaces, name) < 0)); // ones these props lack stay ticked
                    for (int i = 0; i < surfaces.Length && i < 32; i++)
                    {
                        if ((ticked & (1 << i)) != 0)
                        {
                            now.Add(surfaces[i]);
                        }
                    }

                    PlacementSettings.MixedSurfaces = now;
                    PrefabPlacer.SurfaceChanged();
                }
            }
        }

        PlacementSettings.PaintSpacing = EditorGUILayout.Slider(
            new GUIContent("Paint spacing", "Ctrl-drag paints a row: one piece every this many of its own widths (1 = edge to edge)"),
            PlacementSettings.PaintSpacing, 0.3f, 5f);
        PlacementSettings.ShowKeys = EditorGUILayout.ToggleLeft(
            new GUIContent("Show the keys in the Scene view", "The keys below in the Scene view's corner while placing"),
            PlacementSettings.ShowKeys);
        if (inSceneView)
        {
            return;
        }

        showKeys = EditorGUILayout.Foldout(showKeys, "Keys while placing", true);
        if (showKeys)
        {
            foreach ((string keys, string does) in PrefabPlacer.Keys)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(keys, EditorStyles.miniBoldLabel, GUILayout.Width(190f));
                    EditorGUILayout.LabelField(does, EditorStyles.miniLabel);
                }
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Change a key: click it, then press the new one", EditorStyles.miniBoldLabel);
            WorldKeys.DrawRebinding();
        }
    }

    // ------------------------------------------------------------------ the look tabs (Build and Ground)

    // The look the Build and Ground tabs work in; first the look of the terrain in view.
    private static WorldLook look;
    private static readonly Dictionary<WorldLook, List<BiomePreset>> Biomes = new Dictionary<WorldLook, List<BiomePreset>>();
    private static bool showFeatures = true;
    private static bool showReport;
    private static Vector2 featureScroll;

    private static void ForgetBiomes() => Biomes.Clear();

    private static WorldLook DrawLookTabs(Terrain terrain)
    {
        IReadOnlyList<WorldLook> looks = WorldLook.All;
        look ??= WorldLook.Of(terrain);
        int index = 0;
        for (int i = 0; i < looks.Count; i++)
        {
            if (looks[i] == look) index = i;
        }

        index = GUILayout.Toolbar(index, looks.Select(l => new GUIContent(LookLabel(l), LookTip(l))).ToArray(), GUILayout.Height(24f));
        look = looks[index];
        return look;
    }

    private static string LookLabel(WorldLook l) =>
        l == WorldLook.ForestLake ? "Haven  ·  Forest Lake" : l == WorldLook.MossyForest ? "Dark Forest  ·  Mossy Forest" : l.Name;

    private static string LookTip(WorldLook l) =>
        l == WorldLook.ForestLake ? "The light, green Haven: lake crags, maples, meadows, trodden tracks"
        : l == WorldLook.MossyForest ? "The raids' dark forest: cedars, moss, cliff boulders, bare soil paths" : l.Name;

    // ------------------------------------------------------------------ Build

    private void DrawBuild()
    {
        Terrain terrain = FocusTerrain();
        WorldLook current = DrawLookTabs(terrain);
        bool haven = current == WorldLook.ForestLake;

        Section("Draw", "Click points on the ground, Enter to finish; it builds as you edit (drag knots, widths, heights)");
        using (new EditorGUILayout.HorizontalScope())
        {
            DrawButton("River", haven ? "Rocky bed, banks, lake stones and ferns" : "Rocky bed, earthy banks, mossy stones and ferns", () => WorldMenus.MakeRiver(current));
            DrawButton("Path", haven ? "A trodden Forest Lake track" : "A Mossy Forest path of bare soil", () => WorldMenus.MakePath(current));
            DrawButton("Cliff", haven ? "A face of lake crags (tessellated)" : "A face of cliff boulders, slabs and outcrops (tessellated)", () => WorldMenus.MakeCliff(current));
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            DrawButton("Ravine", "A cut with steep walls on both sides, ledges, moss on the shaded wall, rubble on the floor", () => WorldMenus.MakeRavine(current));
            DrawButton(haven ? "Grove" : "Forest", haven
                ? "A Biome Area: open groves of sugar maples, saplings, logs, lake boulders, ferns by the water"
                : "A Biome Area: dense cedars, young cedars, mossy logs and stumps, ferns, boulders, on the Misty Woods floor", () => WorldMenus.MakeForest(current));
            if (GUILayout.Button(new GUIContent("Stamp ▾", "A hill, mound, crater, mesa, ridge or flat pad you move, turn and size with the normal tools; the ground follows"), GUILayout.Height(24f)))
            {
                var stamps = new GenericMenu();
                foreach (StampFeature.Shape shape in new[] { StampFeature.Shape.Hill, StampFeature.Shape.Mound, StampFeature.Shape.Crater,
                                                             StampFeature.Shape.Mesa, StampFeature.Shape.Ridge, StampFeature.Shape.FlatPad })
                {
                    stamps.AddItem(new GUIContent(ObjectNames.NicifyVariableName(shape.ToString())), false, () => WorldMenus.MakeStamp(shape));
                }

                stamps.ShowAsContext();
            }

            if (GUILayout.Button(new GUIContent("Ground Paint ▾", "A loop painted by a set of paint rules (steepness, height, hollows)"), GUILayout.Height(24f)))
            {
                var menu = new GenericMenu();
                foreach (string rules in current.PaintLooks)
                {
                    menu.AddItem(new GUIContent(rules), false, () => WorldMenus.MakeGroundPaint(current, rules));
                }

                menu.ShowAsContext();
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            DrawButton("Lake", "Draw its shore round: a dug basin, a sealed bank and still water at the lowest shore's level", () => WorldMenus.MakeLake(current));
            DrawButton("Island", "Draw its shore round inside a lake: ground rising out of the water", () => WorldMenus.MakeIsland(current));
            if (GUILayout.Button(new GUIContent("Wall ▾", "A fence, wall or hedge of a kit, drawn as a line: posts and gates at its knots"), GUILayout.Height(24f)))
            {
                var walls = new GenericMenu();
                foreach (WallKits.Default kit in WallKits.Defaults)
                {
                    string name = kit.Name;
                    walls.AddItem(new GUIContent(name), false, () => WorldMenus.MakeWall(WallKits.Named(name)));
                }

                walls.ShowAsContext();
            }

            if (GUILayout.Button(new GUIContent("Set Piece ▾", "A prefab of props placed as one, on levelled ground: the Haven's dressed places, or the prefab selected in the Project window"), GUILayout.Height(24f)))
            {
                var pieces = new GenericMenu();
                if (Selection.activeObject is GameObject chosen && EditorUtility.IsPersistent(chosen))
                {
                    pieces.AddItem(new GUIContent("Selected: " + chosen.name), false, () => WorldMenus.MakeSetPiece(chosen));
                    pieces.AddSeparator("");
                }

                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/World/Haven Places" }))
                {
                    GameObject place = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                    if (place != null)
                    {
                        pieces.AddItem(new GUIContent("Haven places/" + place.name), false, () => WorldMenus.MakeSetPiece(place));
                    }
                }

                pieces.ShowAsContext();
            }

            DrawButton("Sculpt Layer", "Hand sculpting kept apart from the ground: switch it off, weaken it, move it, or bake it in", () => WorldMenus.MakeSculptLayer());
            DrawButton("Erosion", "Rain wears the ground under it: gullies down the slopes, fans at their feet; built again with the rest", () => WorldMenus.MakeErosion());
        }

        DrawPresets(current);
        DrawBiomes(current);
        DrawBuildControls(terrain);
        DrawFeatureList();
        EditorGUILayout.Space(6f);
        showOverlays = EditorGUILayout.Foldout(showOverlays, "Overlays (Scene view)", true, EditorStyles.foldoutHeader);
        if (showOverlays)
        {
            WorldOverlays.DrawControls();
        }
    }

    /// <summary>Feature presets as one-click tiles (a creek, a wide ford, a low crag...): click, draw, Enter. The feature
    /// selected in the scene can be saved as a new one. Right-click a tile to find or delete it.</summary>
    private void DrawPresets(WorldLook current)
    {
        Section("Presets", "Features with their settings ready: click one, then draw it in the Scene view (Enter finishes)");
        List<FeaturePresets.Preset> presets = FeaturePresets.For(current);
        if (presets.Count == 0)
        {
            if (GUILayout.Button(new GUIContent("Make the ready-made presets", "Creeks, fords, trails, crags and cliffs for both looks, in Data/World/Feature Presets")))
            {
                FeaturePresets.EnsureDefaults();
                GUIUtility.ExitGUI();
            }
        }

        int columns = Mathf.Max(1, Mathf.FloorToInt((position.width - 12f) / 110f));
        for (int i = 0; i < presets.Count; i += columns)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                for (int j = i; j < Mathf.Min(i + columns, presets.Count); j++)
                {
                    FeaturePresets.Preset preset = presets[j];
                    var content = new GUIContent(preset.Name, $"{preset.Kind}: {preset.Description}");
                    Rect rect = GUILayoutUtility.GetRect(content, GUI.skin.button, GUILayout.Height(24f), GUILayout.MinWidth(60f));
                    Event e = Event.current;
                    if (e.type == EventType.ContextClick && rect.Contains(e.mousePosition))
                    {
                        var menu = new GenericMenu();
                        menu.AddItem(new GUIContent("Show in Project"), false, () => EditorGUIUtility.PingObject(preset.Prefab));
                        menu.AddItem(new GUIContent("Delete preset"), false, () =>
                        {
                            if (EditorUtility.DisplayDialog("Delete preset", $"Delete the preset {preset.Name}? Features already drawn with it stay.", "Delete", "Keep"))
                            {
                                AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(preset.Prefab));
                                FeaturePresets.Forget();
                            }
                        });
                        menu.ShowAsContext();
                        e.Use();
                    }
                    else if (GUI.Button(rect, content))
                    {
                        FeaturePresets.Use(preset);
                        GUIUtility.ExitGUI(); // the selection changed under this layout
                    }
                }
            }
        }

        WorldFeature selected = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<WorldFeature>() : null;
        if (selected != null && GUILayout.Button(new GUIContent($"Save {selected.name} as a preset",
                "Its settings (sizes, ground, palettes, kits; not its shape) as a new tile here, named after it (rename the prefab in Data/World/Feature Presets)")))
        {
            FeaturePresets.Save(selected, selected.name);
            GUIUtility.ExitGUI();
        }
    }

    private static void DrawButton(string label, string tooltip, Func<WorldFeature> create)
    {
        if (GUILayout.Button(new GUIContent(label, tooltip), GUILayout.Height(24f)))
        {
            create();
            GUIUtility.ExitGUI(); // the selection changed under this layout
        }
    }

    /// <summary>The look's biomes: each paints its ground, plants and props over a drawn loop, or by hand with the brush.</summary>
    private static void DrawBiomes(WorldLook current)
    {
        Section("Biomes", "Ground, plants and props that belong together (Data/Level/Biomes)");
        if (!Biomes.TryGetValue(current, out List<BiomePreset> biomes) || biomes.Any(b => b == null))
        {
            Biomes[current] = biomes = WorldMenus.BiomesFor(current);
        }

        foreach (BiomePreset biome in biomes)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent(biome.name, biome.description), EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(new GUIContent("Draw Area", "Draw a loop: the World Builder paints it with this biome and keeps it painted as you edit"),
                                         EditorStyles.miniButtonLeft, GUILayout.Width(70f)))
                    {
                        WorldMenus.MakeBiomeArea(biome);
                        GUIUtility.ExitGUI();
                    }

                    if (GUILayout.Button(new GUIContent("Brush", "Paint it by hand in the Scene view (Shift erases)"), EditorStyles.miniButtonMid, GUILayout.Width(48f)))
                    {
                        BiomeBrush.Open(biome);
                    }

                    if (GUILayout.Button(new GUIContent("Edit", "Its ground, plants and props (areas painted with it rebuild)"), EditorStyles.miniButtonRight, GUILayout.Width(38f)))
                    {
                        Selection.activeObject = biome;
                    }
                }

                if (!string.IsNullOrWhiteSpace(biome.description))
                {
                    GUILayout.Label(biome.description, EditorStyles.wordWrappedMiniLabel);
                }
            }
        }

        if (GUILayout.Button(new GUIContent("New Biome…", $"A new biome preset for the {current.Name} look, to fill in")))
        {
            BiomePreset made = BiomeBrush.CreatePreset("New " + current.Name + " Biome");
            made.look = current.Name;
            EditorUtility.SetDirty(made);
            AssetDatabase.SaveAssetIfDirty(made);
            Biomes.Clear();
            Selection.activeObject = made;
        }
    }

    private static bool showWhy;
    private static bool showOverlays;

    private static void DrawBuildControls(Terrain terrain)
    {
        Section("Build");
        // Paused, by hand or because many features looked changed with nobody editing (a fingerprint drift): what to do now.
        if (WorldBuilder.Paused)
        {
            bool drift = !string.IsNullOrEmpty(WorldBuilder.StormReport);
            EditorGUILayout.HelpBox(drift
                ? "Automatic builds are paused: many features look changed though nothing was edited (a load, a script or package change). " +
                  "Build them, take them as built (nothing changes on the ground), or read why."
                : "Automatic builds are paused. Build Now still builds.", drift ? MessageType.Warning : MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Build them", "Build what changed, then build as you edit again")))
                {
                    WorldBuilder.BuildAndResume();
                }

                if (drift && GUILayout.Button(new GUIContent("Take as built", "Record them as built without building (Settle): for a drift that changed nothing real")))
                {
                    WorldBuilder.SettleAndResume();
                }

                if (!drift && GUILayout.Button("Resume"))
                {
                    WorldBuilder.Paused = false;
                }

                if (drift)
                {
                    showWhy = GUILayout.Toggle(showWhy, "Why?", EditorStyles.miniButton, GUILayout.Width(48f));
                }
            }

            if (drift && showWhy)
            {
                EditorGUILayout.SelectableLabel(WorldBuilder.StormReport, EditorStyles.wordWrappedMiniLabel, GUILayout.MinHeight(80f));
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            MenuButton("Build Now", "Safe Haven/World/Build Now", "Build whatever changed");
            MenuButton("Rebuild Everything", "Safe Haven/World/Rebuild Everything", "Every terrain, feature and area of this scene from scratch (asks first)");
        }

        if (WorldBuilder.LastBuildMilliseconds > 0)
        {
            EditorGUILayout.LabelField($"Last build: {WorldBuilder.LastBuildMilliseconds / 1000f:0.00} s", EditorStyles.miniLabel);
        }

        WorldTerrain world = terrain != null ? terrain.GetComponent<WorldTerrain>() : null;
        if (world != null)
        {
            var serialized = new SerializedObject(world);
            SerializedProperty automatic = serialized.FindProperty("buildAutomatically");
            if (automatic != null)
            {
                automatic.boolValue = EditorGUILayout.ToggleLeft(new GUIContent($"Build {terrain.name} as I edit",
                    "Off: features on this terrain wait for Build Now (for very large terrains)"), automatic.boolValue);
                serialized.ApplyModifiedProperties();
            }

            int hand = world.Stash != null ? world.Stash.HandPaintedCount + world.Stash.HandKeptDetailCount : 0;
            if (hand > 0)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(new GUIContent($"{hand} cell(s) painted by hand win over the features",
                        "Ground painted and grass grown or cleared by hand where a feature paints stay as they are through every build"), EditorStyles.miniLabel);
                    MenuButton("Give Back", "Safe Haven/World/Give Hand Paint Back to Features",
                        "Let the features paint them again: under the selected features, or everywhere", 80f);
                }
            }
        }

        if (!string.IsNullOrEmpty(WorldBuilder.LastReport))
        {
            showReport = EditorGUILayout.Foldout(showReport, "Last build", true);
            if (showReport)
            {
                EditorGUILayout.LabelField(WorldBuilder.LastReport, EditorStyles.wordWrappedMiniLabel);
            }
        }
    }

    // The feature list, found once and again when the hierarchy changes (not on every repaint: the review's A9), and which of
    // them wait for a build: a fingerprint each (some 50 ms in the Haven), so asked again only after something changed
    // (an edit, an undo, an asset, a build), at most every few seconds, and every half minute in any case.
    private static List<WorldFeature> listed;
    private static Scene listedScene;
    private static HashSet<WorldFeature> pending = new HashSet<WorldFeature>();
    private static double pendingAt = -10;
    private static bool pendingStale = true;
    private static int pendingRecords = -1;
    private static string featureSearch = "";
    private static int featureKind;
    private static bool listHooked;

    private static List<WorldFeature> ListedFeatures(Scene scene)
    {
        if (!listHooked)
        {
            listHooked = true;
            EditorApplication.hierarchyChanged += () =>
            {
                listed = null;
                pendingStale = true;
            };
            ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream _) => pendingStale = true;
            Undo.undoRedoPerformed += () => pendingStale = true;
            EditorApplication.projectChanged += () => pendingStale = true;
        }

        if (listed == null || listedScene != scene || listed.Any(f => f == null))
        {
            pendingStale |= listedScene != scene;
            listedScene = scene;
            listed = Object.FindObjectsByType<WorldFeature>(FindObjectsInactive.Include).Where(f => f.gameObject.scene == scene).ToList();
        }

        if (pendingRecords != WorldBuilder.RecordsVersion)
        {
            pendingRecords = WorldBuilder.RecordsVersion; // a build, Take as built or Rebuild changed the records
            pendingStale = true;
        }

        double since = EditorApplication.timeSinceStartup - pendingAt;
        if (!WorldBuilder.Building && (pendingStale && since > 3.0 || since > 30.0))
        {
            pendingAt = EditorApplication.timeSinceStartup;
            pendingStale = false;
            pending = WorldBuilder.Pending(scene);
        }

        return listed;
    }

    /// <summary>Every World Builder feature in the active scene, in build order: its kind (in its outline colour), on or off,
    /// waiting for a build or not, shown or hidden in the Scene view (no rebuild), moved earlier or later, selected. Like
    /// Unreal's Landmass brush manager.</summary>
    private static void DrawFeatureList()
    {
        Scene scene = SceneManager.GetActiveScene();
        List<WorldFeature> all = ListedFeatures(scene).OrderBy(f => f.Order).ThenBy(f => f.name).ToList();
        EditorGUILayout.Space(6f);
        int waiting = all.Count(pending.Contains);
        showFeatures = EditorGUILayout.Foldout(showFeatures, $"Features in {scene.name} ({all.Count}{(waiting > 0 ? $", {waiting} to build" : "")})",
                                               true, EditorStyles.foldoutHeader);
        if (!showFeatures)
        {
            return;
        }

        string[] kinds = new[] { "All" }.Concat(all.Select(KindOf).Distinct().OrderBy(k => k)).ToArray();
        using (new EditorGUILayout.HorizontalScope())
        {
            featureSearch = EditorGUILayout.TextField(featureSearch, EditorStyles.toolbarSearchField);
            featureKind = Mathf.Clamp(EditorGUILayout.Popup(featureKind, kinds, GUILayout.Width(110f)), 0, kinds.Length - 1);
        }

        string kindFilter = featureKind > 0 ? kinds[featureKind] : null;
        List<WorldFeature> features = all.Where(f => (kindFilter == null || KindOf(f) == kindFilter)
            && (string.IsNullOrEmpty(featureSearch) || f.name.IndexOf(featureSearch, System.StringComparison.OrdinalIgnoreCase) >= 0)).ToList();

        if (features.Count == 0)
        {
            EditorGUILayout.LabelField("None yet: draw one above.", EditorStyles.miniLabel);
            return;
        }

        featureScroll = EditorGUILayout.BeginScrollView(featureScroll, GUILayout.MaxHeight(240f));
        foreach (WorldFeature feature in features)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect swatch = GUILayoutUtility.GetRect(10f, 18f, GUILayout.Width(10f));
                EditorGUI.DrawRect(new Rect(swatch.x + 1f, swatch.y + 4f, 7f, 10f), WorldFeatureEditor.ColourOf(feature));
                bool on = feature.gameObject.activeSelf && feature.enabled;
                bool now = EditorGUILayout.Toggle(GUIContent.none, on, GUILayout.Width(16f));
                if (now != on)
                {
                    Undo.RecordObject(feature.gameObject, now ? "Turn Feature On" : "Turn Feature Off");
                    feature.gameObject.SetActive(now);
                    if (now && !feature.enabled)
                    {
                        Undo.RecordObject(feature, "Turn Feature On");
                        feature.enabled = true;
                    }

                    WorldBuilder.Schedule(0.1);
                }

                // Shown or hidden in the Scene view only: nothing is built or saved (unlike turning it off).
                bool hidden = SceneVisibilityManager.instance.IsHidden(feature.gameObject, true);
                if (GUILayout.Button(new GUIContent(hidden ? "◌" : "●", hidden ? "Hidden in the Scene view: show it" : "Hide it and its objects in the Scene view (no rebuild); Alt-click: show only this"),
                                     EditorStyles.miniLabel, GUILayout.Width(14f)))
                {
                    if (Event.current.alt)
                    {
                        SceneVisibilityManager.instance.Hide(all.Where(f => f != feature).Select(f => f.gameObject).ToArray(), true);
                        SceneVisibilityManager.instance.Show(feature.gameObject, true);
                    }
                    else
                    {
                        SceneVisibilityManager.instance.ToggleVisibility(feature.gameObject, true);
                    }
                }

                bool selected = Selection.activeGameObject == feature.gameObject;
                string detail = KindOf(feature) + (feature is BiomeArea area && area.Biome != null ? " · " + area.Biome.name : "");
                bool shapeless = feature.Spline == null || feature.Spline.Count < (feature.IsArea ? 3 : 2);
                GUILayout.Label(new GUIContent(feature.name, detail + (shapeless ? " (no shape yet: select it and press Draw)" : "")),
                                selected ? EditorStyles.boldLabel : EditorStyles.label, GUILayout.MinWidth(60f));
                GUILayout.FlexibleSpace();
                if (pending.Contains(feature))
                {
                    GUILayout.Label(new GUIContent("to build", "Changed since its last build (or never built): Build Now, or it builds as you edit"), EditorStyles.miniBoldLabel);
                }

                GUILayout.Label(shapeless ? "no shape" : detail, EditorStyles.miniLabel);
                // Build order: later features shape the ground over earlier ones.
                if (GUILayout.Button(new GUIContent("▲", $"Build earlier (order {feature.Order})"), EditorStyles.miniButtonLeft, GUILayout.Width(20f)))
                {
                    SetOrder(feature, feature.Order - 1);
                }

                if (GUILayout.Button(new GUIContent("▼", $"Build later (order {feature.Order})"), EditorStyles.miniButtonRight, GUILayout.Width(20f)))
                {
                    SetOrder(feature, feature.Order + 1);
                }

                if (GUILayout.Button(new GUIContent("Select", "Select it and frame it in the Scene view"), EditorStyles.miniButton, GUILayout.Width(48f)))
                {
                    Selection.activeGameObject = feature.gameObject;
                    SceneView.lastActiveSceneView?.FrameSelected();
                }
            }
        }

        EditorGUILayout.EndScrollView();
    }

    private static void SetOrder(WorldFeature feature, int order)
    {
        var serialized = new SerializedObject(feature);
        SerializedProperty property = serialized.FindProperty("order");
        if (property == null)
        {
            return;
        }

        property.intValue = Mathf.Max(0, order);
        serialized.ApplyModifiedProperties(); // with Undo; the builder sees the feature changed and builds it in its new place
    }

    private static string KindOf(WorldFeature feature) => feature switch
    {
        LakeFeature _ => "Lake",
        IslandFeature _ => "Island",
        WallFeature _ => "Wall",
        StampFeature _ => "Stamp",
        SetPieceFeature _ => "Set piece",
        SculptLayerFeature _ => "Sculpt layer",
        ErosionFeature _ => "Erosion",
        RiverFeature _ => "River",
        PathFeature _ => "Path",
        CliffFeature _ => "Cliff",
        RavineFeature _ => "Ravine",
        GroundPaintArea _ => "Ground paint",
        BiomeArea _ => "Biome area", // one name for it everywhere (it was Grove, Forest, Biome and Area by turns)
        _ => feature.GetType().Name,
    };

    // ------------------------------------------------------------------ Ground

    private static void DrawGround()
    {
        Terrain terrain = FocusTerrain();
        WorldLook current = DrawLookTabs(terrain);
        EditorGUILayout.LabelField(terrain != null ? $"Terrain in view: {terrain.name} ({WorldLook.Of(terrain).Name} grounds)" : "No terrain in view",
                                   EditorStyles.miniLabel);

        Section("Shape");
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Sculpt & Paint", "Select the terrain under the Scene view: its Inspector has Unity's sculpt and paint brushes")))
            {
                SelectTerrain();
            }

            if (GUILayout.Button(new GUIContent("Terrain Toolbox", "Unity's Terrain Tools: noise, erosion, stamps, more brushes")))
            {
                if (!EditorApplication.ExecuteMenuItem("Window/Terrain/Terrain Toolbox"))
                {
                    // It said nothing when the Terrain Tools package is missing (World Tools review 2026-12-09).
                    EditorUtility.DisplayDialog("Terrain Toolbox", "Unity's Terrain Tools package isn't installed, so there is no " +
                                                "Terrain Toolbox. Add com.unity.terrain-tools in the Package Manager to use it.", "OK");
                }
            }

            MenuButton("Gentle Relief…", "Safe Haven/World/Terrain/Add Gentle Relief...", "Soft rises and dips on flat ground");
        }

        Section("Whole World");
        using (new EditorGUILayout.HorizontalScope())
        {
            MenuButton("Haven World Planner", "Safe Haven/World/Haven World Planner", "The Haven world's recipe drawn as a map and counted, before anything is generated");
            MenuButton("Generate Haven World…", "Safe Haven/World/Generate Haven World", "Turns the recipe into the Haven's world (asks first)");
        }

        Section("Look");
        using (new EditorGUI.DisabledScope(terrain == null))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent($"Use the {current.Name} Look", "Tessellated terrain material with the look's rock on steep ground, its grounds and paint rules")))
                {
                    WorldTerrainEditor.UseLook(WorldTerrainOf(terrain), terrain, current);
                }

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
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Rock on Steep Ground", "Paint the look's rocky ground on steep slopes and Cliff Rock on the steepest drops " +
                                                                          "(over what is there; paint any ground over them to change them)")))
                {
                    Debug.Log($"{terrain.name}: {TerrainRock.PaintSteepGround(terrain, WorldLook.Of(terrain))}.", terrain);
                }

                MenuButton("Add Moss", "Safe Haven/World/Terrain/Add Moss to Selected Terrain", "Live moss on the terrain's moss layer");
            }
        }

        DrawGroundPainting(terrain, current);
        DrawRelief(terrain);

        Section("Walking");
        if (GUILayout.Button(new GUIContent("Rebake NavMesh", "Monsters and residents walk the ground as it is now")))
        {
            Debug.Log("World Tools: " + WorldBuilder.RebakeNavMesh());
        }
    }

    /// <summary>Every ground layer of a set as a picture: click one to add it to the terrain (tessellated) and paint with it.</summary>
    private static void DrawGroundPainting(Terrain terrain, WorldLook current)
    {
        Section("Paint ground (tessellated)");
        string[] sets = { current.Name, GroundLayerPainter.OriginalSet };
        int setIndex = groundSet == GroundLayerPainter.OriginalSet ? 1 : 0;
        setIndex = GUILayout.Toolbar(setIndex, new[] { current.Name + " grounds", "Other grounds" }, EditorStyles.miniButton);
        groundSet = sets[setIndex];
        EditorGUILayout.LabelField("Click a ground: it joins the terrain if missing (with its relief) and the Paint Texture brush opens on it.",
                                   EditorStyles.wordWrappedMiniLabel);
        List<TerrainLayer> layers = GroundLayerPainter.Layers(groundSet).ToList();
        const float tile = 64f;
        int columns = Mathf.Max(1, Mathf.FloorToInt((EditorGUIUtility.currentViewWidth - 30f) / (tile + 6f)));
        groundScroll = EditorGUILayout.BeginScrollView(groundScroll, GUILayout.Height(Mathf.Min(2, Mathf.CeilToInt(layers.Count / (float)columns)) * (tile + 22f) + 6f));
        using (new EditorGUI.DisabledScope(terrain == null))
        {
            for (int i = 0; i < layers.Count; i += columns)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int c = 0; c < columns && i + c < layers.Count; c++)
                    {
                        TerrainLayer layer = layers[i + c];
                        bool onTerrain = terrain != null && terrain.terrainData.terrainLayers.Contains(layer);
                        using (new EditorGUILayout.VerticalScope(GUILayout.Width(tile)))
                        {
                            Texture picture = layer.diffuseTexture != null ? layer.diffuseTexture : AssetPreview.GetMiniThumbnail(layer);
                            string tip = layer.name + (onTerrain ? " (on this terrain)" : " (click to add it and paint)");
                            if (GUILayout.Button(new GUIContent(picture, tip), GUILayout.Width(tile), GUILayout.Height(tile)))
                            {
                                GroundLayerPainter.PaintWith(terrain, layer);
                            }

                            GUILayout.Label(new GUIContent((onTerrain ? "• " : "") + layer.name, tip), EditorStyles.centeredGreyMiniLabel, GUILayout.Width(tile));
                        }
                    }
                }
            }
        }

        EditorGUILayout.EndScrollView();
        using (new EditorGUI.DisabledScope(terrain == null))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Refresh Relief", "Rebuild the terrain's displacement from its ground layers (done by itself when layers change)")))
            {
                Debug.Log(GroundLayerPainter.RefreshDisplacement(terrain)
                    ? $"{terrain.name}: displacement rebuilt for {terrain.terrainData.terrainLayers.Length} ground layer(s)."
                    : $"{terrain.name}: not a tessellated world terrain; use a Look first.");
            }

            if (GUILayout.Button(new GUIContent("Layer Palettes", "Make Terrain Tools layer palettes for each look (Paint Texture › Layer Palette)")))
            {
                int made = GroundLayerPainter.EnsureLayerPalettes();
                Debug.Log($"World Tools: {made} layer palette(s) made, in each look's Data/World folder.");
            }
        }
    }

    /// <summary>One live slider for how deep every ground and the steep rock are on the terrain in view.</summary>
    private static void DrawRelief(Terrain terrain)
    {
        Section("Ground relief (tessellated)");
        Material material = terrain != null ? terrain.materialTemplate : null;
        if (material == null || material.shader.name != TerrainDisplacementEditor.ShaderName)
        {
            EditorGUILayout.LabelField("The terrain in view has no tessellated ground (use a Look first).", EditorStyles.miniLabel);
            return;
        }

        float scale = GroundRelief.Scale(material);
        EditorGUI.BeginChangeCheck();
        scale = EditorGUILayout.Slider(new GUIContent("Relief ×", "Deepens every ground and the steep rock together, live. " +
                                                                 "×1: moss 2 cm, soil 3 cm, rock 6 cm, cliffs 8 cm"), scale, 0f, 10f);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(material, "Ground Relief");
            GroundRelief.SetScale(material, scale);
            SceneView.RepaintAll();
        }

        EditorGUILayout.LabelField($"Moss {GroundRelief.SoftRelief * scale * 100:0.#} cm · soil {GroundRelief.SoilRelief * scale * 100:0.#} cm · " +
                                   $"rock {GroundRelief.RockRelief * scale * 100:0.#} cm · cliffs {GroundRelief.CliffRelief * scale * 100:0.#} cm", EditorStyles.miniLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Recalibrate Grounds", "After adding grounds or changing height maps: puts every ground back in proportion (keeps Relief ×)")))
            {
                Debug.Log("Ground relief: " + GroundRelief.CalibrateAll());
            }

            MenuButton("Per Ground…", "Safe Haven/World/Terrain Surface", "Each ground layer's relief, tiling and wetness on this terrain (Terrain Surface)");
            MenuButton("Meshes…", "Safe Haven/World/Mesh Surface", "Tessellated relief on a selected rock or mesh (Mesh Surface)");
        }
    }

    // ------------------------------------------------------------------ Water and plants, sky and weather

    private static void DrawWaterAndPlants()
    {
        Section("Water", "Winding rivers are World Builder features: Build › River");
        using (new EditorGUILayout.HorizontalScope())
        {
            MenuButton("Pond", "Safe Haven/World/Water/Create Pond", "A still pond at the middle of the Scene view");
            MenuButton("Straight River", "Safe Haven/World/Water/Create River Section", "A straight piece of flowing water");
            MenuButton("Waterfall…", "Safe Haven/World/Water/Create Waterfall...", "A falling sheet with plunge pool, mist and spray");
        }

        // What works on the selection, only when something is selected.
        GameObject selected = Selection.activeGameObject != null && !EditorUtility.IsPersistent(Selection.activeGameObject) ? Selection.activeGameObject : null;
        Section(selected != null ? $"Selected: {selected.name}" : "Selected object", "Tools that change the selected object");
        if (selected == null)
        {
            EditorGUILayout.LabelField("Select a mesh to make it water, or a moving object to make it ripple water and bend grass.", EditorStyles.wordWrappedMiniLabel);
        }
        else
        {
            bool mesh = selected.GetComponentInChildren<MeshFilter>() != null;
            using (new EditorGUI.DisabledScope(!mesh))
            using (new EditorGUILayout.HorizontalScope())
            {
                MenuButton("Still Water", "Safe Haven/World/Water/Make Selected Still Water", "Turn the selected mesh into still water");
                MenuButton("Flowing Water", "Safe Haven/World/Water/Make Selected Flowing Water", "Turn the selected mesh into flowing water");
                MenuButton("Carve Bed…", "Safe Haven/World/Water/Carve Terrain Under Selected Water...", "Dig a bed with banks under the selected water");
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                MenuButton("Ripples Water", "Safe Haven/World/Water/Make Selected Disturb Water", "The selected object makes ripples and splashes as it moves through water");
                MenuButton("Bends Grass", "Safe Haven/World/Grass and Plants/Make Selected Push Grass", "The selected object bends grass as it moves");
            }
        }

        Terrain terrain = FocusTerrain();
        Section(terrain != null ? $"Plants on {terrain.name}" : "Plants", "Grass and small plants are terrain details");
        using (new EditorGUI.DisabledScope(terrain == null))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Add Plants ▾", "Give the terrain a look's grass, moss, ferns and flowers to paint with (Paint Details, the Biome Brush)")))
            {
                var menu = new GenericMenu();
                foreach (WorldLook look in WorldLook.All)
                {
                    WorldLook chosen = look;
                    menu.AddItem(new GUIContent($"{look.Name} plants"), false,
                                 () => Debug.Log($"{terrain.name}: {GroundLayerPainter.AddDetails(terrain, chosen)} {chosen.Name} plant kind(s) added."));
                }

                menu.AddItem(new GUIContent("Grass and bushes (the original set)"), false,
                             () => EditorApplication.ExecuteMenuItem("Safe Haven/World/Grass and Plants/Add Grass and Bushes to Selected Terrain"));
                menu.ShowAsContext();
            }

            MenuButton("Fill With Grass…", "Safe Haven/World/Grass and Plants/Fill Selected Terrain With Grass...", "Grow grass and plants over the whole terrain, by ground layer");
            MenuButton("Clear Under Water", "Safe Haven/World/Grass and Plants/Clear Grass Under Water", "No grass growing in water");
        }

        EditorGUILayout.LabelField("Paint plants with a biome (Build › Biomes › Brush) or the terrain's Paint Details brush. Grass takes the ground's colour by itself.",
                                   EditorStyles.wordWrappedMiniLabel);
    }

    private void DrawSky()
    {
        Section("Time and weather");
        if (GUILayout.Button(new GUIContent("Open Sky Controller", "Drag the hour, jump to dawn, noon or night, switch weather, strike lightning; " +
                                                                    "previews in edit mode without saving"), GUILayout.Height(26f)))
        {
            EditorApplication.ExecuteMenuItem("Safe Haven/World/Sky and Weather/Sky Controller");
        }

        Section("Fog", "Presets apply to the scene's atmosphere; a Fog Area thickens or thins it in one place");
        DrawFogPresets();
        DrawAtmosphere();
        DrawSkySetup();
    }

    private static bool showSkySetup;

    /// <summary>The scene's atmosphere volumes (pick one to edit its fog and light shafts) and the selected terrain's mist.</summary>
    private void DrawAtmosphere()
    {
        Scene scene = SceneManager.GetActiveScene();
        var volumes = Object.FindObjectsByType<Volume>(FindObjectsInactive.Include)
            .Where(v => v.gameObject.scene == scene && v.sharedProfile != null && v.sharedProfile.Has<AtmosphericFog>()).ToArray();
        foreach (Volume volume in volumes)
        {
            volume.sharedProfile.TryGet(out AtmosphericFog fog);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent(volume.name + " / " + volume.sharedProfile.name, "An atmosphere volume in this scene"), EditorStyles.miniLabel);
                if (GUILayout.Button("Edit", EditorStyles.miniButtonLeft, GUILayout.Width(44f)))
                {
                    atmosphereTarget = fog;
                    showFogSettings = true;
                }

                if (GUILayout.Button("Profile", EditorStyles.miniButtonRight, GUILayout.Width(52f)))
                    Selection.activeObject = volume.sharedProfile;
            }
        }

        if (atmosphereTarget == null || !volumes.Any(v => v.sharedProfile.components.Contains(atmosphereTarget)))
            atmosphereTarget = volumes.Length > 0 ? volumes[0].sharedProfile.components.OfType<AtmosphericFog>().First() : null;
        if (atmosphereTarget != null)
        {
            showFogSettings = EditorGUILayout.Foldout(showFogSettings, new GUIContent("Fog and light shaft settings",
                "The authored volume profile: shared profiles change every scene that uses them, and higher-priority volumes may override it"), true);
            if (showFogSettings)
            {
                Editor.CreateCachedEditor(atmosphereTarget, null, ref fogEditor);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                    fogEditor.OnInspectorGUI();
                if (!AssetDatabase.Contains(atmosphereTarget))
                    EditorGUILayout.HelpBox("Save the scene once to store its private atmosphere profile.", MessageType.Info);
                using (new EditorGUI.DisabledScope(!AssetDatabase.Contains(atmosphereTarget)))
                if (GUILayout.Button("Save This Fog Profile"))
                {
                    AssetDatabase.SaveAssetIfDirty(atmosphereTarget);
                    foreach (Volume volume in volumes.Where(v => v.sharedProfile.components.Contains(atmosphereTarget)))
                        AssetDatabase.SaveAssetIfDirty(volume.sharedProfile);
                }
            }
        }

        Terrain terrain = Selection.activeGameObject != null && !EditorUtility.IsPersistent(Selection.activeGameObject)
            ? Selection.activeGameObject.GetComponent<Terrain>() : null;
        TerrainMist mist = terrain != null ? terrain.GetComponent<TerrainMist>() : null;
        if (mist != null)
        {
            showMistSettings = EditorGUILayout.Foldout(showMistSettings, $"Mist on {terrain.name}", true);
            if (showMistSettings)
            {
                Editor.CreateCachedEditor(mist, null, ref mistEditor);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                    mistEditor.OnInspectorGUI();
            }
        }
        else
        {
            EditorGUILayout.LabelField("Select a terrain to tune its ground mist.", EditorStyles.miniLabel);
        }
    }

    /// <summary>What a scene needs once (weather, fog, light shafts, wind, fog of war) and what is missing, folded away;
    /// its title says how many problems there are.</summary>
    private static void DrawSkySetup()
    {
        Scene scene = SceneManager.GetActiveScene();
        var problems = new List<string>();
        if (!Object.FindObjectsByType<Volume>(FindObjectsInactive.Include).Any(v => v.gameObject.scene == scene && v.sharedProfile != null && v.sharedProfile.Has<AtmosphericFog>()))
            problems.Add("No atmosphere volume: press Complete Scene Environment.");
        if (!Object.FindObjectsByType<Terrain>().Any(t => t.gameObject.scene == scene))
            problems.Add("No active terrain: ground-following mist needs one.");
        if (!Object.FindObjectsByType<FogGround>().Any(g => g.gameObject.scene == scene))
            problems.Add("Fog Ground is missing: press Complete Scene Environment.");
        Light sun = RenderSettings.sun;
        if (sun == null || sun.gameObject.scene != scene)
            sun = Object.FindObjectsByType<Light>().FirstOrDefault(l => l.gameObject.scene == scene && l.type == LightType.Directional && l.enabled);
        if (sun == null || !sun.isActiveAndEnabled || sun.type != LightType.Directional)
            problems.Add("Light shafts need an enabled directional sun/moon.");
        else if (sun.shadows == LightShadows.None)
            problems.Add("Turn on the sun/moon's shadows (branches cast the shafts).");
        else if (sun.intensity <= 0f)
            problems.Add("The sun/moon's intensity is zero: shafts need direct light.");
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline == null || !pipeline.supportsMainLightShadows || pipeline.shadowDistance <= 0f)
            problems.Add("The URP pipeline needs main-light shadows and a shadow distance above zero.");

        EditorGUILayout.Space(6f);
        string title = problems.Count == 0 ? "Scene setup" : $"Scene setup  ⚠ {problems.Count} problem{(problems.Count == 1 ? "" : "s")}";
        showSkySetup = EditorGUILayout.Foldout(showSkySetup, title, true, EditorStyles.foldoutHeader);
        if (!showSkySetup)
        {
            return;
        }

        foreach (string problem in problems)
        {
            EditorGUILayout.HelpBox(problem, MessageType.Warning);
        }

        EditorGUILayout.LabelField("New scenes get weather, mist and sun/moon shafts by themselves; these bring an older scene up to date.",
                                   EditorStyles.wordWrappedMiniLabel);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                MenuButton("Complete Scene Environment", "Safe Haven/World/Sky and Weather/Add Day, Night and Weather to Scene",
                           "Weather, day and night, weather-driven terrain mist and volumetric sun/moon support");
                MenuButton("Shared Wind", "Safe Haven/World/Sky and Weather/Add Shared Moss Wind", "One wind for moss, trees and particles");
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                MenuButton("Continuous Fog", "Safe Haven/World/Sky and Weather/Fog/Set Up Fog", "Fog that is always there (not only in Fog and Mist weather)");
                MenuButton("Light Shafts", "Safe Haven/World/Sky and Weather/Fog/Set Up Light Shafts", "Sun and moon shafts without continuous fog");
                MenuButton("Fog of War", "Safe Haven/World/Sky and Weather/Fog/Set Up Open Scene", "Gameplay: the map remembers what the player has explored");
            }

            Terrain terrain = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<Terrain>() : null;
            if (terrain != null && terrain.GetComponent<TerrainMist>() == null)
            {
                MenuButton($"Add Mist to {terrain.name}", "Safe Haven/World/Sky and Weather/Fog/Add Drifting Mist to Selected Terrain",
                           "For a terrain without mist (terrains in weather scenes get it by themselves)");
            }
        }

        EditorGUILayout.LabelField("Local lights: add Atmosphere Light to a Point Light for glow and fog clearing.", EditorStyles.wordWrappedMiniLabel);
    }

    private static void DrawFogPresets()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            MenuButton("Clear", "Safe Haven/World/Sky and Weather/Fog/Apply Preset/Clear (no fog)", "No fog");
            MenuButton("Morning Mist", "Safe Haven/World/Sky and Weather/Fog/Apply Preset/Morning Mist", "Thin mist (the Haven)");
            MenuButton("Ground Blanket", "Safe Haven/World/Sky and Weather/Fog/Apply Preset/Ground Blanket", "Low fog on the ground");
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            MenuButton("Misty Woods", "Safe Haven/World/Sky and Weather/Fog/Apply Preset/Misty Woods", "Thick, drifting forest mist (raids)");
            MenuButton("Marsh", "Safe Haven/World/Sky and Weather/Fog/Apply Preset/Marsh", "Heavy fog gathering in hollows");
            MenuButton("+ Fog Area", "GameObject/Safe Haven/World/Fog Area", "Thicker or thinner fog in one place (a hollow, a marsh)");
        }
    }

    // ------------------------------------------------------------------ Scene

    private void DrawScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        Section("Make this scene playable");
        EditorGUILayout.LabelField(string.IsNullOrEmpty(scene.path) ? "Unsaved scene" : scene.path, EditorStyles.miniLabel);
        kind = (ScenePlayability.Kind)GUILayout.Toolbar((int)kind, new[] { "As Safe Haven (home)", "As a Raid" });
        if (GUILayout.Button(new GUIContent($"Make Playable as {(kind == ScenePlayability.Kind.Raid ? "Raid" : "Safe Haven")}",
                                            "Copy the player, cameras, HUD, sky and the rest from the real scene of this kind, stand the player on the ground, bake the NavMesh"),
                             GUILayout.Height(28f)))
        {
            sceneReport = ScenePlayability.MakePlayable(scene, kind);
            RunCheck();
        }

        if (!string.IsNullOrEmpty(sceneReport))
        {
            EditorGUILayout.HelpBox(sceneReport, MessageType.None);
        }

        Section("What is missing");
        if (GUILayout.Button("Check Again"))
        {
            RunCheck();
        }

        if (issues == null)
        {
            RunCheck();
        }

        if (issues.Count == 0)
        {
            EditorGUILayout.HelpBox("Nothing missing: press Play.", MessageType.Info);
        }

        foreach (ScenePlayability.Issue issue in issues)
        {
            MessageType type = issue.Severity == ScenePlayability.Severity.Error ? MessageType.Error
                : issue.Severity == ScenePlayability.Severity.Warning ? MessageType.Warning : MessageType.Info;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.HelpBox(issue.Message, type);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(120f)))
                {
                    if (issue.Target != null && GUILayout.Button("Select"))
                    {
                        Selection.activeGameObject = issue.Target;
                        SceneView.lastActiveSceneView?.FrameSelected();
                    }

                    if (issue.Fix != null && GUILayout.Button(issue.FixLabel))
                    {
                        issue.Fix();
                        RunCheck();
                        GUIUtility.ExitGUI();
                    }
                }
            }
        }

        Section("More");
        using (new EditorGUILayout.HorizontalScope())
        {
            MenuButton("Level Check", "Safe Haven/Scene/Level Check", "Floating, buried, unreachable objects, save ids, leftovers");
            MenuButton("Assign Save Ids", "Safe Haven/Scene/Assign Missing Save Ids", "Give every saveable object an id");
            MenuButton("Tidy Hierarchy", "Safe Haven/Scene/Tidy Hierarchy", "Sort the scene's objects into its numbered folders");
        }

        Section("Play", "Plays with a separate test save, so your real save is never touched");
        using (new EditorGUILayout.HorizontalScope())
        {
            MenuButton("Play the Haven", "Safe Haven/Scene/Play Haven (Isolated Saves)", "Play the Haven from a fresh test save");
            MenuButton("Play the Prologue", "Safe Haven/Scene/Play Prologue (Isolated Saves)", "Play the prologue from the start, with a test save");
        }
    }

    private void RunCheck() => issues = ScenePlayability.Check(SceneManager.GetActiveScene(), kind);

    // ------------------------------------------------------------------ helpers

    private static void Section(string title, string tooltip = null)
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField(new GUIContent(title, tooltip), EditorStyles.boldLabel);
    }

    private static void MenuButton(string label, string menu, string tooltip, float width = 0f)
    {
        if (GUILayout.Button(new GUIContent(label, tooltip), width > 0f ? new[] { GUILayout.Width(width) } : Array.Empty<GUILayoutOption>()) &&
            !EditorApplication.ExecuteMenuItem(menu))
        {
            Debug.LogWarning($"World Tools: '{menu}' is not available here (select what it works on first).");
        }
    }

    /// <summary>The selected terrain, else the one under the middle of the Scene view, else the active one.</summary>
    public static Terrain FocusTerrain()
    {
        if (Selection.activeGameObject != null && Selection.activeGameObject.GetComponent<Terrain>() is Terrain selected)
        {
            return selected;
        }

        SceneView view = SceneView.lastActiveSceneView;
        Terrain under = view != null ? WorldGround.TerrainAt(new Vector2(view.pivot.x, view.pivot.z)) : null;
        return under != null ? under : Terrain.activeTerrain;
    }

    /// <summary>Selects the terrain in view so its Inspector shows Unity's sculpt and paint tools.</summary>
    public static void SelectTerrain()
    {
        Terrain terrain = FocusTerrain();
        if (terrain == null)
        {
            Debug.LogWarning("World Tools: no terrain in the scene.");
            return;
        }

        Selection.activeGameObject = terrain.gameObject;
        EditorGUIUtility.PingObject(terrain.gameObject);
    }

    private static WorldTerrain WorldTerrainOf(Terrain terrain)
    {
        var world = terrain.GetComponent<WorldTerrain>();
        return world != null ? world : Undo.AddComponent<WorldTerrain>(terrain.gameObject);
    }
}
