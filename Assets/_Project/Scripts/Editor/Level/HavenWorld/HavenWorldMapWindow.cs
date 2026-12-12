using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Safe Haven › World › Haven World Map Planner (Docs/HavenWorldMapPlan_2026-12-11.md, step 2): the whole world's recipe on the left,
/// the world it plans drawn on the right (HavenWorldMapPreview), each land, border and tile measured underneath. The lands are painted
/// straight onto the map with Paint Lands (the land map picture is saved on each stroke), and a change replans in a few seconds, so
/// the world is laid out by eye before anything is generated. Point at the map to read a spot. Nothing here touches the scene, except
/// Take From The Haven Scene, which only reads it.
/// </summary>
public sealed class HavenWorldMapWindow : EditorWindow
{
    public const string RecipePath = "Assets/_Project/Data/World/Lands/Haven World Map.asset";
    private const int PictureWidth = 1152;
    private const float PanelWidth = 400f;

    // The story and quest objects whose ground is kept where it is (a stamp round each).
    private static readonly HashSet<string> StoryKinds = new HashSet<string>
    {
        "BoundaryStone", "CarvedStone", "KeptPlace", "PurificationAltar", "QuestGate", "QuestGiver", "QuestMarker", "QuestWaypoint", "StoryScript",
    };

    private HavenWorldMapRecipe recipe;
    private Editor recipeEditor;
    private HavenWorldMap map;
    // The Haven's plan and what it was made from. Not kept over a script reload (the plan itself cannot be), so it is made again.
    [System.NonSerialized] private HavenWorldPlan havenPlan;
    [System.NonSerialized] private HavenWorldRecipe havenPlanned;
    [System.NonSerialized] private int havenDirty = -1, havenSeed;
    private Texture2D picture;
    private string stats = "";
    private int seed;
    private HavenWorldMapPreview.Layers layers = HavenWorldMapPreview.Layers.All;
    private Vector2 scroll, statsScroll;
    private double replanAt = -1.0;
    private long lastMilliseconds;

    private bool painting;
    private int paintLand;
    private float brush = 60f;
    private Color32[] landPixels, undoPixels;
    // The land map file the undo belongs to: it is put back only into that file, at its size.
    private string undoPath;
    private int landWidth, landHeight;
    private bool stroking;
    private Vector2 lastStamp;
    private readonly List<Vector2> stroke = new List<Vector2>();

    [MenuItem("Safe Haven/World/Haven World Map Planner")]
    public static void Open() => GetWindow<HavenWorldMapWindow>("Haven World Map").minSize = new Vector2(1000f, 600f);

    private void OnEnable()
    {
        recipe = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RecipePath);
        seed = recipe != null ? recipe.seed : 1;
        Replan();
    }

    private void OnDisable()
    {
        DestroyImmediate(picture);
        DestroyImmediate(recipeEditor);
    }

    private void Update()
    {
        // Never in a stroke: a replan reads the land map file again, which does not hold the stroke yet.
        if (!stroking && replanAt > 0.0 && EditorApplication.timeSinceStartup >= replanAt)
        {
            Replan();
            Repaint();
        }
    }

    private void Replan()
    {
        replanAt = -1.0;
        if (recipe == null)
        {
            map = null;
            stats = "No recipe.";
            return;
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        // The Haven's plan takes about a second: made again only when its recipe changes.
        int dirty = recipe.haven != null ? EditorUtility.GetDirtyCount(recipe.haven) : -1;
        if (recipe.haven != havenPlanned || dirty != havenDirty || (recipe.haven != null && (havenPlan == null || recipe.haven.seed != havenSeed)))
        {
            havenPlan = recipe.haven != null ? HavenWorldPlan.Make(recipe.haven) : null;
            havenPlanned = recipe.haven;
            havenDirty = dirty;
            havenSeed = recipe.haven != null ? recipe.haven.seed : 0;
        }

        HavenWorldMap.ReadLandMap(recipe, out landPixels, out landWidth, out landHeight);
        map = HavenWorldMap.Make(recipe, landPixels, landWidth, landHeight, havenPlan, seed);
        long planned = clock.ElapsedMilliseconds;
        DestroyImmediate(picture);
        picture = HavenWorldMapPreview.Texture(map, PictureWidth, layers);
        stats = HavenWorldMapPreview.Stats(map);
        lastMilliseconds = clock.ElapsedMilliseconds;
        stats += $"\n\nPlanned in {planned} ms, drawn in {lastMilliseconds - planned} ms.";
    }

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(PanelWidth)))
            {
                DrawPanel();
            }

            DrawMap(GUILayoutUtility.GetRect(100f, 4000f, 100f, 4000f));
        }
    }

    private void DrawPanel()
    {
        EditorGUI.BeginChangeCheck();
        recipe = (HavenWorldMapRecipe)EditorGUILayout.ObjectField("Recipe", recipe, typeof(HavenWorldMapRecipe), false);
        if (EditorGUI.EndChangeCheck())
        {
            DestroyImmediate(recipeEditor);
            seed = recipe != null ? recipe.seed : seed;
            undoPixels = null;
            stroking = false;
            Replan();
        }

        if (recipe == null)
        {
            EditorGUILayout.HelpBox($"Pick a Haven World Map recipe (the world's own is at {RecipePath}).", MessageType.Info);
            return;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUI.BeginChangeCheck();
            seed = EditorGUILayout.DelayedIntField(new GUIContent("Seed", "The same recipe, land map and seed always plan the same world"), seed);
            if (GUILayout.Button(new GUIContent("Roll", "Another world from the same recipe"), GUILayout.Width(44f)))
            {
                seed = Random.Range(1, 100000);
                GUI.changed = true;
            }

            if (EditorGUI.EndChangeCheck())
            {
                Replan();
            }

            using (new EditorGUI.DisabledScope(seed == recipe.seed))
            {
                if (GUILayout.Button(new GUIContent("Keep This Seed", "Write this seed to the recipe"), GUILayout.Width(110f)))
                {
                    Undo.RecordObject(recipe, "Keep Haven World Map Seed");
                    recipe.seed = seed;
                    EditorUtility.SetDirty(recipe);
                }
            }
        }

        EditorGUI.BeginChangeCheck();
        layers = (HavenWorldMapPreview.Layers)EditorGUILayout.EnumFlagsField(new GUIContent("Show", "Problems: ground nothing climbs to (red hatching), walks that pass " +
                                                                                                 "nothing (red lines), ways that end at nothing (red crosses), empty ground (pink dots)"), layers);
        if (EditorGUI.EndChangeCheck() && map != null)
        {
            DestroyImmediate(picture);
            picture = HavenWorldMapPreview.Texture(map, PictureWidth, layers);
        }

        DrawPaintTools();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Replan"))
            {
                Replan();
            }

            if (GUILayout.Button(new GUIContent("Save Picture…", "The map as a PNG, to share or compare")))
            {
                string path = EditorUtility.SaveFilePanel("Save the world's picture", "", $"Haven World Map seed {seed}.png", "png");
                if (!string.IsNullOrEmpty(path) && picture != null)
                {
                    File.WriteAllBytes(path, picture.EncodeToPNG());
                }
            }

            if (GUILayout.Button(new GUIContent("Take From The Haven Scene", "Fill Keep Points with the story and quest objects of the open Haven scene " +
                                                                               "beyond the keep radius (boundary and carved stones, quest waypoints and gates...)")))
            {
                TakeKeepPoints();
            }
        }

        statsScroll = EditorGUILayout.BeginScrollView(statsScroll, GUILayout.Height(230f));
        EditorGUILayout.HelpBox(stats, MessageType.None);
        EditorGUILayout.EndScrollView();

        scroll = EditorGUILayout.BeginScrollView(scroll);
        if (recipeEditor == null || recipeEditor.target != recipe)
        {
            DestroyImmediate(recipeEditor);
            recipeEditor = Editor.CreateEditor(recipe);
        }

        EditorGUI.BeginChangeCheck();
        recipeEditor.OnInspectorGUI();
        if (EditorGUI.EndChangeCheck())
        {
            // Once the typing or dragging has stopped for a moment.
            replanAt = EditorApplication.timeSinceStartup + 0.8;
        }

        EditorGUILayout.EndScrollView();
    }

    private void DrawPaintTools()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(!CanPaint()))
            {
                painting = GUILayout.Toggle(painting && CanPaint(), new GUIContent("Paint Lands", "Drag over the map to paint the chosen land onto the " +
                                                                                                   "land map (a PNG); the picture is saved and the world replanned when the stroke ends"), "Button", GUILayout.Width(90f));
            }

            string[] names = recipe.lands.Select((land, i) => $"{i + 1}. {land.name}").ToArray();
            if (names.Length > 0)
            {
                paintLand = EditorGUILayout.Popup(Mathf.Clamp(paintLand, 0, names.Length - 1), names);
            }

            bool undoFits = undoPixels != null && undoPath == LandMapPath() && undoPixels.Length == landWidth * landHeight;
            using (new EditorGUI.DisabledScope(!undoFits))
            {
                if (GUILayout.Button(new GUIContent("Undo Stroke", "Put the land map back as it was before the last stroke"), GUILayout.Width(86f)))
                {
                    SaveLandMap(undoPixels);
                    undoPixels = null;
                    Replan();
                }
            }
        }

        if (recipe.landMap == null)
        {
            EditorGUILayout.HelpBox("The recipe has no land map yet.", MessageType.Warning);
        }
        else if (!CanPaint())
        {
            EditorGUILayout.HelpBox("Paint Lands saves the land map as a PNG: it paints only a .png land map.", MessageType.Info);
        }
        else if (painting)
        {
            brush = EditorGUILayout.Slider(new GUIContent("Brush (m)", "The brush's radius, in metres"), brush, recipe.metresPerPixel, 400f);
        }
    }

    private string LandMapPath() => recipe != null && recipe.landMap != null ? AssetDatabase.GetAssetPath(recipe.landMap) : "";

    // A land map the planner can paint and save: a PNG file, read at the size the plan was made from.
    private bool CanPaint() => LandMapPath().EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) && landPixels != null
                               && landPixels.Length == landWidth * landHeight && landWidth > 1;

    private void DrawMap(Rect area)
    {
        if (picture == null || map == null)
        {
            return;
        }

        float aspect = map.Bounds.width / map.Bounds.height;
        float width = Mathf.Min(area.width, area.height * aspect), height = width / aspect;
        var rect = new Rect(area.x + (area.width - width) * 0.5f, area.y + (area.height - height) * 0.5f, width, height);
        GUI.DrawTexture(rect, picture, ScaleMode.StretchToFill, false);
        DrawLabels(rect);
        Event current = Event.current;
        if (painting && CanPaint())
        {
            Paint(rect, current);
        }

        if (!rect.Contains(current.mousePosition))
        {
            return;
        }

        // North is up: the picture's rows run south to north, the window's top to bottom.
        Vector2 point = ToWorld(rect, current.mousePosition);
        if (painting)
        {
            float radius = brush / map.Bounds.width * rect.width;
            Handles.color = Color.white;
            Handles.DrawWireDisc(current.mousePosition, Vector3.forward, radius);
        }

        Vector2Int tile = map.TileOf(point);
        int land = map.LandOf(point);
        string text = $"{point.x:0}, {point.y:0}   tile {tile.x},{tile.y}   {point.magnitude:0} m from the portal\n" +
                      $"{map.LandName(land)}" + (map.KeepWeight(point) >= 0.5f ? " (the Haven, kept)" : $", bench {map.Level(point)}") +
                      $", {map.Height(point):0.0} m" + (!map.Playable(point) ? ", past the forest wall" : !map.Reachable(point) ? ", cannot be walked to" : "");
        string what = What(point);
        if (what.Length > 0)
        {
            text += "\n" + what;
        }

        Vector2 box = EditorStyles.helpBox.CalcSize(new GUIContent(text));
        var label = new Rect(Mathf.Min(current.mousePosition.x + 14f, rect.xMax - box.x - 4f), Mathf.Min(current.mousePosition.y + 14f, rect.yMax - box.y - 4f), box.x + 4f, box.y);
        EditorGUI.DrawRect(label, new Color(0f, 0f, 0f, 0.75f));
        GUI.Label(label, text, EditorStyles.whiteLabel);
        if (current.type == EventType.MouseMove)
        {
            Repaint();
        }

        wantsMouseMove = true;
    }

    // Each tile's name in its corner, and each boundary stone's land.
    private void DrawLabels(Rect rect)
    {
        foreach (HavenWorldMap.TileReport tile in map.TileReports)
        {
            Rect world = map.TileRect(tile.Tile);
            Vector2 corner = ToScreen(rect, new Vector2(world.xMin, world.yMax));
            string over = tile.Painted > 14 || tile.Total > 16 ? " !" : "";
            Label(new Vector2(corner.x + 4f, corner.y + 2f), $"{tile.Tile.x},{tile.Tile.y}  {tile.Painted} layers{over}");
        }

        foreach ((int land, Vector2 at) in map.Stones)
        {
            // Beside the stone, or on its other side where the name would run off the map.
            Vector2 screen = ToScreen(rect, at);
            float width = EditorStyles.whiteMiniLabel.CalcSize(new GUIContent(map.LandName(land))).x;
            Label(new Vector2(screen.x + 8f + width > rect.xMax ? screen.x - 8f - width : screen.x + 8f, screen.y - 8f), map.LandName(land));
        }
    }

    // A small white label on a dark backing, readable on the snow's white as on the woods' green.
    private static void Label(Vector2 at, string text)
    {
        var content = new GUIContent(text);
        Vector2 size = EditorStyles.whiteMiniLabel.CalcSize(content);
        var rect = new Rect(at.x, at.y, size.x, size.y);
        EditorGUI.DrawRect(new Rect(rect.x - 2f, rect.y + 1f, rect.width + 4f, rect.height - 2f), new Color(0f, 0f, 0f, 0.45f));
        GUI.Label(rect, content, EditorStyles.whiteMiniLabel);
    }

    private Vector2 ToWorld(Rect rect, Vector2 mouse) =>
        new Vector2(map.Bounds.xMin + (mouse.x - rect.x) / rect.width * map.Bounds.width, map.Bounds.yMin + (1f - (mouse.y - rect.y) / rect.height) * map.Bounds.height);

    private Vector2 ToScreen(Rect rect, Vector2 world) =>
        new Vector2(rect.x + (world.x - map.Bounds.xMin) / map.Bounds.width * rect.width, rect.y + (1f - (world.y - map.Bounds.yMin) / map.Bounds.height) * rect.height);

    // A stroke paints the chosen land onto the land map in memory; when it ends the picture is saved and the world replanned. The
    // stroke holds the mouse (hot control), so a release outside the window still ends it.
    private void Paint(Rect rect, Event current)
    {
        int control = GUIUtility.GetControlID(FocusType.Passive);
        EventType type = current.GetTypeForControl(control);
        if (type == EventType.MouseDown && current.button == 0 && rect.Contains(current.mousePosition) && paintLand < recipe.lands.Count)
        {
            GUIUtility.hotControl = control;
            stroking = true;
            undoPixels = (Color32[])landPixels.Clone();
            undoPath = LandMapPath();
            stroke.Clear();
            lastStamp = ToWorld(rect, current.mousePosition);
            Stamp(lastStamp);
            current.Use();
        }
        else if (stroking && type == EventType.MouseDrag && GUIUtility.hotControl == control)
        {
            // Stamps every half brush along the drag, so a fast stroke leaves no gaps.
            Vector2 world = ToWorld(rect, current.mousePosition);
            float spacing = Mathf.Max(brush * 0.5f, recipe.metresPerPixel), length = Vector2.Distance(lastStamp, world);
            for (float d = spacing; d < length; d += spacing)
            {
                Stamp(Vector2.Lerp(lastStamp, world, d / length));
            }

            Stamp(world);
            lastStamp = world;
            current.Use();
        }
        else if (stroking && type == EventType.MouseUp && GUIUtility.hotControl == control)
        {
            GUIUtility.hotControl = 0;
            stroking = false;
            SaveLandMap(landPixels);
            Replan();
            current.Use();
        }

        if (stroking)
        {
            Color colour = recipe.lands[paintLand].key;
            colour.a = 0.45f;
            float radius = brush / map.Bounds.width * rect.width;
            foreach (Vector2 at in stroke)
            {
                Vector2 screen = ToScreen(rect, at);
                EditorGUI.DrawRect(new Rect(screen.x - radius * 0.7f, screen.y - radius * 0.7f, radius * 1.4f, radius * 1.4f), colour);
            }
        }
    }

    private void Stamp(Vector2 world)
    {
        stroke.Add(world);
        Color32 key = recipe.lands[paintLand].key;
        key.a = 255;
        float metresX = map.Bounds.width / landWidth, metresY = map.Bounds.height / landHeight;
        float cx = (world.x - map.Bounds.xMin) / metresX, cy = (world.y - map.Bounds.yMin) / metresY;
        float rx = brush / metresX, ry = brush / metresY;
        for (int y = Mathf.Max(0, Mathf.FloorToInt(cy - ry)); y <= Mathf.Min(landHeight - 1, Mathf.CeilToInt(cy + ry)); y++)
        {
            for (int x = Mathf.Max(0, Mathf.FloorToInt(cx - rx)); x <= Mathf.Min(landWidth - 1, Mathf.CeilToInt(cx + rx)); x++)
            {
                float u = (x + 0.5f - cx) / rx, v = (y + 0.5f - cy) / ry;
                if (u * u + v * v <= 1f)
                {
                    landPixels[y * landWidth + x] = key;
                }
            }
        }

        Repaint();
    }

    private void SaveLandMap(Color32[] pixels)
    {
        string path = AssetDatabase.GetAssetPath(recipe.landMap);
        var texture = new Texture2D(landWidth, landHeight, TextureFormat.RGBA32, false);
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        File.WriteAllBytes(path, texture.EncodeToPNG());
        DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path);
        landPixels = (Color32[])pixels.Clone();
    }

    // The open Haven scene's story and quest objects beyond the keep radius, on the Haven's tile.
    private void TakeKeepPoints()
    {
        var points = new List<Vector2>();
        for (int s = 0; s < UnityEngine.SceneManagement.SceneManager.sceneCount; s++)
        {
            UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(s);
            if (!scene.isLoaded || scene.name != "SafeHaven")
            {
                continue;
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (behaviour == null || !StoryKinds.Contains(behaviour.GetType().Name))
                    {
                        continue;
                    }

                    Vector3 position = behaviour.transform.position;
                    var at = new Vector2(position.x, position.z);
                    if (at.magnitude > recipe.keepRadius - recipe.keepStamp && map != null && map.OnHavenTile(at) && !points.Exists(p => (p - at).sqrMagnitude < 15f * 15f))
                    {
                        points.Add(at);
                    }
                }
            }
        }

        if (points.Count == 0 && !EditorUtility.DisplayDialog("Haven World Map", "No story or quest objects were found beyond the keep radius " +
                                                                                 "(is the SafeHaven scene open?). Clear the Keep Points?", "Clear", "Keep Them"))
        {
            return;
        }

        // Points set by hand (Old Quarry, the Tarn Shrine: places, not story objects) stay beside those the scene gives.
        points.AddRange(points.Count > 0 ? recipe.keepPoints.Where(kept => !points.Exists(p => (p - kept).sqrMagnitude < 15f * 15f)).ToList() : new List<Vector2>());
        Undo.RecordObject(recipe, "Take Keep Points From The Haven Scene");
        recipe.keepPoints = points.OrderBy(p => p.x).ThenBy(p => p.y).ToList();
        EditorUtility.SetDirty(recipe);
        Replan();
    }

    // What stands at a point, in words.
    private string What(Vector2 point)
    {
        foreach ((int land, Vector2 at) in map.Stones)
        {
            if (Vector2.Distance(at, point) < 25f)
            {
                return $"Boundary stone of {map.LandName(land)}";
            }
        }

        foreach (HavenWorldMap.Source source in map.Sources)
        {
            if (Vector2.Distance(source.At, point) < 12f)
            {
                return $"{source.Rule.name}: {source.Rule.trace.DisplayName}";
            }
        }

        foreach (HavenWorldPlan.Poi place in map.Places)
        {
            if (Vector2.Distance(place.At, point) < place.Rule.clearing + 6f)
            {
                return place.Rule.name + (place.Rule.prefab == null ? " (no prefab yet)" : "");
            }
        }

        foreach ((Vector2 at, int a, int b) in map.Crossings)
        {
            if (Vector2.Distance(at, point) < 20f)
            {
                return $"Crossing between {map.LandName(a)} and {map.LandName(b)}";
            }
        }

        foreach (HavenWorldPlan.Zone zone in map.Zones)
        {
            if (Vector2.Distance(zone.At, point) < zone.Radius)
            {
                return (zone.Band.peaceful ? "Game: " : "Creatures: ") + zone.Band.name;
            }
        }

        foreach (HavenWorldPlan.Glade glade in map.Glades)
        {
            if (glade.Open(point) > 0.3f)
            {
                return glade.Kind + " glade";
            }
        }

        return "";
    }
}
