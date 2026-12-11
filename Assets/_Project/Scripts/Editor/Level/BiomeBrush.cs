using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Paints a whole biome at once in the Scene view (Safe Haven › World › Paint › Biome Brush): pick a preset (BiomePreset:
/// the Haven's meadow, the Misty Woods' floor, a riverbank...), press Paint and drag. One stroke lays the biome's ground,
/// grows its plants as terrain details (each with its own density, slopes and patches) and scatters its props, all kept
/// off steep slopes, out of the water, and, for bank biomes, close to it. Shift-drag erases the biome's plants and props
/// (the ground stays). [ and ] resize the brush; Esc stops. Each stroke is one undo. Missing ground layers and plants are
/// added to the terrain. Ground painted here counts as hand paint, which the World Builder keeps.
/// </summary>
public sealed class BiomeBrush : EditorWindow
{
    public const string Folder = "Assets/_Project/Data/Level/Biomes";

    // Kept through a script reload (and the last biome painted with between sessions: LastKey), so the brush starts at once.
    [SerializeField] private BiomePreset preset;
    [SerializeField] private float radius = 6f;
    [SerializeField] private float strength = 0.7f;
    [SerializeField] private bool paintGround = true;
    [SerializeField] private bool paintPlants = true;
    [SerializeField] private bool paintProps = true;
    private const string LastKey = "SafeHaven.BiomeBrush.Preset";
    private bool painting;
    private bool stroking;
    private bool strokeErases; // decided when the stroke starts (Shift then), not by Shift on each move
    private int strokeControl; // the control holding the mouse during a stroke
    private readonly HashSet<Terrain> strokeTerrains = new HashSet<Terrain>(); // each tile the stroke reached, in its undo
    private readonly Dictionary<Terrain, BiomeStrokeUndo> strokeKept = new Dictionary<Terrain, BiomeStrokeUndo>(); // kept by rectangle
    private int strokeGroup;
    private Vector3 lastDab;
    private readonly System.Random random = new System.Random();
    private List<BiomePreset> presets;
    private Vector2 scroll;
    // Plants and props switched off for this session (the preset itself is left as it is).
    private readonly HashSet<Object> switchedOff = new HashSet<Object>();

    [MenuItem("Safe Haven/World/Paint/Biome Brush")]
    public static void Open()
    {
        Instance();
        WorldToolsWindow.ShowFoliage(WorldToolsWindow.FoliageKind.Biome);
    }

    /// <summary>Opens the brush on a preset, ready to paint.</summary>
    public static void Open(BiomePreset biome)
    {
        BiomeBrush brush = Instance();
        brush.preset = biome;
        brush.SetPainting(biome != null);
        WorldToolsWindow.ShowFoliage(WorldToolsWindow.FoliageKind.Biome);
    }

    /// <summary>The brush (one): drawn in World Tools › Foliage, as Unreal's Foliage mode holds its brush, not a window of
    /// its own (the user, 12-09: too many windows and buttons).</summary>
    internal static BiomeBrush Instance()
    {
        if (current != null) return current;
        BiomeBrush[] made = Resources.FindObjectsOfTypeAll<BiomeBrush>();
        if (made.Length > 0) return current = made[0];
        var brush = CreateInstance<BiomeBrush>();
        brush.hideFlags = HideFlags.DontSave;
        return current = brush;
    }

    // The open brush window (one at a time, like Unity's own windows opened with GetWindow).
    private static BiomeBrush current;

    /// <summary>Painting now (the World: Biome Brush tool holds the tool slot meanwhile).</summary>
    public static bool IsPainting => current != null && current.painting && current.preset != null;

    /// <summary>Starts painting with the biome picked in the brush window; false when none is picked (then, with
    /// openWindow, the window opens to pick one).</summary>
    public static bool StartPainting(bool openWindow)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return false; // for editing only
        }

        if (current == null && openWindow)
        {
            Open();
        }

        if (current != null && current.preset == null)
        {
            current.preset = Remembered(); // one step to start (World Tools review round 3): the last biome, or the first
        }

        if (current == null || current.preset == null)
        {
            current?.Focus();
            return false;
        }

        current.SetPainting(true);
        return true;
    }

    // The biome last painted with (an asset), else the first there is.
    private static BiomePreset Remembered()
    {
        string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(LastKey, ""));
        var last = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<BiomePreset>(path);
        return last != null ? last : FindPresets().FirstOrDefault();
    }

    public static void StopPainting() => current?.SetPainting(false);

    private void OnEnable()
    {
        current = this;
        EditorApplication.projectChanged += OnProjectChange;
    }

    private void OnDisable()
    {
        EditorApplication.projectChanged -= OnProjectChange;
        SetPainting(false, false); // the tool hands its slot back itself (also after a script reload)
        if (current == this) current = null;
    }

    private void OnProjectChange() => presets = null;

    private void Remember()
    {
        if (preset != null && EditorUtility.IsPersistent(preset))
        {
            EditorPrefs.SetString(LastKey, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(preset)));
        }
    }

    private void SetPainting(bool on, bool switchTool = true)
    {
        if (!on && stroking) EndStroke();
        painting = on && preset != null && !EditorApplication.isPlayingOrWillChangePlaymode;
        if (painting)
        {
            Remember();
        }

        SceneView.duringSceneGui -= OnScene;
        SceneKeys.Release(OnKey);
        if (painting)
        {
            SceneView.duringSceneGui += OnScene;
            SceneKeys.Listen(OnKey);
            if (switchTool) WorldMode.Enter<BiomeTool>();
        }
        else if (switchTool)
        {
            WorldMode.Leave<BiomeTool>();
        }

        SceneView.RepaintAll();
        Repaint();
        WorldToolsWindow.RepaintOpen();
    }

    // Esc stops; [ and ] resize (through SceneKeys, which gets them before UI Toolkit's navigation).
    private bool OnKey(KeyCode key, bool shift)
    {
        if (!painting) return false;
        if (key == KeyCode.Escape)
        {
            SetPainting(false);
            return true;
        }

        if (WorldKeys.Is(key, WorldKeys.Action.BrushSmaller) || WorldKeys.Is(key, WorldKeys.Action.BrushLarger))
        {
            radius = ScatterBrush.Resize(radius, WorldKeys.Is(key, WorldKeys.Action.BrushLarger) ? 1f : -1f, 1f);
            Repaint();
            return true;
        }

        return false;
    }

    /// <summary>The brush's settings in the Scene view's World tool panel.</summary>
    public static void DrawQuickSettings()
    {
        if (current == null) return;
        current.presets ??= FindPresets();
        using (new EditorGUILayout.HorizontalScope())
        {
            int index = current.presets.IndexOf(current.preset);
            int picked = EditorGUILayout.Popup(index, current.presets.Select(p => p.name).ToArray());
            if (picked != index && picked >= 0) current.preset = current.presets[picked];
            if (GUILayout.Button(new GUIContent("Stop", "Esc"), GUILayout.Width(44f)))
            {
                current.SetPainting(false);
                return;
            }
        }

        current.radius = EditorGUILayout.Slider(new GUIContent("Radius", "[ ]  or  Shift + wheel"), current.radius, 1f, 40f);
        current.strength = EditorGUILayout.Slider(new GUIContent("Strength", "How much of the biome each dab lays down"), current.strength, 0.05f, 1f);
        using (new EditorGUILayout.HorizontalScope())
        {
            current.paintGround = GUILayout.Toggle(current.paintGround, "Ground", EditorStyles.miniButtonLeft);
            current.paintPlants = GUILayout.Toggle(current.paintPlants, "Plants", EditorStyles.miniButtonMid);
            current.paintProps = GUILayout.Toggle(current.paintProps, "Props", EditorStyles.miniButtonRight);
        }

        BrushFilter.Draw();
        ScatterBrush.DrawPaintsOn();
        EditorGUILayout.LabelField("Drag: paint · Shift + drag: erase plants and props · Esc: stop", EditorStyles.miniLabel);
    }

    private static List<BiomePreset> FindPresets() => AssetDatabase.FindAssets("t:" + nameof(BiomePreset))
        .Select(AssetDatabase.GUIDToAssetPath).Where(HavenPrototypeScene.Offered)
        .Select(AssetDatabase.LoadAssetAtPath<BiomePreset>).Where(p => p != null).OrderBy(p => p.name).ToList();

    private void OnGUI() => DrawPanel();

    /// <summary>The brush's panel (World Tools › Foliage › Biome).</summary>
    internal void DrawPanel()
    {
        presets ??= FindPresets();
        if (preset == null && Event.current.type == EventType.Layout) preset = Remembered(); // never an empty brush: the last biome, or the first
        using (new EditorGUILayout.HorizontalScope())
        {
            preset = (BiomePreset)EditorGUILayout.ObjectField(preset, typeof(BiomePreset), false);
            if (GUILayout.Button("New", GUILayout.Width(50))) preset = CreatePreset("New Biome");
        }

        radius = EditorGUILayout.Slider(new GUIContent("Brush size (radius)", "[ and ], or Shift + wheel, in the Scene view"), radius, 1f, 40f);
        strength = EditorGUILayout.Slider(new GUIContent("Density (strength)", "How much of the biome each dab lays down: its plants' share of the ground and its props' tries. Ctrl + wheel in the Scene view"), strength, 0.05f, 1f);
        using (new EditorGUILayout.HorizontalScope())
        {
            paintGround = GUILayout.Toggle(paintGround, "Ground", EditorStyles.miniButtonLeft);
            paintPlants = GUILayout.Toggle(paintPlants, "Plants", EditorStyles.miniButtonMid);
            paintProps = GUILayout.Toggle(paintProps, "Props", EditorStyles.miniButtonRight);
        }

        BrushFilter.Draw();
        using (new EditorGUI.DisabledScope(preset == null))
        {
            bool paint = GUILayout.Toggle(painting, painting ? "Painting: drag in the Scene view (Shift erases, Esc stops)" : "Paint", "Button", GUILayout.Height(28));
            if (paint != painting) SetPainting(paint);
        }

        // Biomes as picture tiles in a grid that wraps, grouped by their look, each showing what it scatters first.
        foreach (IGrouping<string, BiomePreset> group in presets.GroupBy(b => string.IsNullOrEmpty(b.look) ? "Any look" : b.look).OrderBy(g => g.Key == "Any look").ThenBy(g => g.Key))
        {
            FoliageTiles.Header(group.Key);
            BiomePreset clicked = FoliageTiles.Grid(group.ToList(), Picture, b => b.name, null, Summary, 56f, b => b == preset);
            if (clicked != null)
            {
                preset = clicked; // clicked (the picked one too): painting with it, as Scatter's palettes do
                SetPainting(true);
                GUIUtility.ExitGUI(); // what is shown below changes: drawn again from the next layout
            }
        }

        if (preset == null)
        {
            return;
        }

        EditorGUILayout.Space();
        if (!string.IsNullOrWhiteSpace(preset.description)) EditorGUILayout.HelpBox(preset.description, MessageType.None);
        // What it paints, as pictures (click one to leave it out of this brush; the biome is not changed).
        if (preset.ground != null)
        {
            FoliageTiles.Header("Ground");
            FoliageTiles.Grid(new[] { preset.ground }, l => l, l => l.name, _ => paintGround, l => $"{l.name}, painted at {Mathf.RoundToInt(preset.groundStrength * 100f)}% (the Ground button above turns it off)", 52f);
        }

        List<BiomePreset.Detail> plants = preset.details.Where(d => d.prefab != null).ToList();
        if (plants.Count > 0)
        {
            FoliageTiles.Header("Plants (terrain grass and flowers)");
            BiomePreset.Detail plant = FoliageTiles.Grid(plants, d => d.prefab, d => d.prefab.name, d => paintPlants && !switchedOff.Contains(d.prefab),
                d => $"{d.prefab.name}: grows in {Mathf.RoundToInt(d.density * 100f)}% of the ground, up to {d.slope.y:0}°", 52f);
            if (plant != null) Flip(plant.prefab);
        }

        foreach (BiomePreset.Props props in preset.props.Where(p => p.palette != null))
        {
            bool on = paintProps && !switchedOff.Contains(props.palette);
            using (new EditorGUILayout.HorizontalScope())
            {
                FoliageTiles.Header($"{props.palette.name} ({props.tries} per dab)");
                if (GUILayout.Button(on ? "Leave out" : "Put back", EditorStyles.miniButton, GUILayout.Width(70f))) Flip(props.palette);
            }

            List<GameObject> looks = props.palette.entries.Where(e => e.prefab != null).Select(e => e.prefab).Distinct().ToList();
            if (FoliageTiles.Grid(looks, g => g, g => g.name, _ => on, null, 44f) != null) Flip(props.palette);
        }

        EditorGUILayout.Space();
        // The biome's own settings fold away (as Unreal's foliage type details): the brush is what is used most.
        bool open = SessionState.GetBool("SafeHaven.BiomeBrush.Settings", false);
        bool now = EditorGUILayout.Foldout(open, $"{preset.name}'s settings", true, EditorStyles.foldoutHeader);
        if (now != open) SessionState.SetBool("SafeHaven.BiomeBrush.Settings", now);
        if (!now)
        {
            return;
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);
        var serialized = new SerializedObject(preset);
        SerializedProperty property = serialized.GetIterator();
        property.NextVisible(true);
        while (property.NextVisible(false))
        {
            EditorGUILayout.PropertyField(property, true);
        }

        serialized.ApplyModifiedProperties();
        EditorGUILayout.EndScrollView();
    }

    private void Flip(Object part)
    {
        if (!switchedOff.Remove(part)) switchedOff.Add(part);
        GUIUtility.ExitGUI(); // tiles turn grey: drawn again from the next layout
    }

    // A biome's tile: the first thing it scatters, else its first plant, else its ground.
    private static Object Picture(BiomePreset biome)
    {
        GameObject prop = biome.props.Where(p => p.palette != null).SelectMany(p => p.palette.entries).FirstOrDefault(e => e.prefab != null)?.prefab;
        if (prop != null) return prop;
        GameObject plant = biome.details.FirstOrDefault(d => d.prefab != null)?.prefab;
        return plant != null ? plant : biome.ground;
    }

    private static string Summary(BiomePreset biome)
    {
        IEnumerable<string> parts = biome.details.Where(d => d.prefab != null).Select(d => d.prefab.name)
            .Concat(biome.props.Where(p => p.palette != null).Select(p => p.palette.name));
        return $"{biome.name}: {(biome.ground != null ? biome.ground.name + "; " : "")}{string.Join(", ", parts)}";
    }

    /// <summary>A new empty preset in the biomes folder.</summary>
    public static BiomePreset CreatePreset(string name)
    {
        Directory.CreateDirectory(Folder);
        var made = CreateInstance<BiomePreset>();
        AssetDatabase.CreateAsset(made, AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{name}.asset"));
        return made;
    }

    private void OnScene(SceneView view)
    {
        if (!painting || preset == null)
        {
            return;
        }

        Event e = Event.current;
        int control = GUIUtility.GetControlID(FocusType.Passive);
        HandleUtility.AddDefaultControl(control);
        if (e.type == EventType.KeyDown)
        {
            if (e.keyCode == KeyCode.Escape)
            {
                SetPainting(false);
                e.Use();
                return;
            }

            if (WorldKeys.Is(e.keyCode, WorldKeys.Action.BrushSmaller) || WorldKeys.Is(e.keyCode, WorldKeys.Action.BrushLarger))
            {
                radius = ScatterBrush.Resize(radius, WorldKeys.Is(e.keyCode, WorldKeys.Action.BrushLarger) ? 1f : -1f, 1f);
                Repaint();
                e.Use();
            }
        }

        // Shift + wheel resizes the brush (as it resizes a piece while placing); the plain wheel still zooms.
        // Ctrl + wheel: denser or sparser, as in the Props brush.
        if (e.type == EventType.ScrollWheel && e.control && !e.shift && !e.alt)
        {
            float delta = e.delta.y != 0f ? e.delta.y : e.delta.x;
            if (delta != 0f)
            {
                strength = Mathf.Clamp(strength * Mathf.Pow(1.2f, -Mathf.Sign(delta)), 0.05f, 1f);
                Repaint();
                WorldToolsWindow.RepaintOpen();
                view.Repaint();
                e.Use();
            }
        }

        if (e.type == EventType.ScrollWheel && e.shift && !e.control && !e.alt)
        {
            float delta = e.delta.y != 0f ? e.delta.y : e.delta.x;
            if (delta != 0f)
            {
                radius = ScatterBrush.Resize(radius, -delta, 1f);
                Repaint();
                view.Repaint();
                e.Use();
            }
        }

        // The release first, before anything that may return (the mouse let go over the sky or off the terrain):
        // otherwise the stroke never ends and the Scene view keeps holding the mouse.
        if (e.rawType == EventType.MouseUp && e.button == 0 && stroking) // whatever control id: the stroke is ours
        {
            EndStroke();
            e.Use();
            return;
        }

        if (!MouseTerrain(e.mousePosition, out Terrain terrain, out Vector3 point, out Vector3 normal))
        {
            return;
        }

        bool erase = e.shift;
        Handles.color = erase ? new Color(1f, 0.4f, 0.3f, 0.9f) : new Color(0.55f, 0.9f, 1f, 0.9f);
        Handles.DrawWireDisc(point, normal, radius);
        Handles.color = new Color(Handles.color.r, Handles.color.g, Handles.color.b, 0.08f);
        Handles.DrawSolidDisc(point, normal, radius);
        Handles.Label(point + Vector3.up * 0.5f, erase ? "Erase " + preset.name : Preview(), EditorStyles.whiteMiniLabel);
        // The stroke holds the mouse (hotControl) from press to release, so letting go outside the Scene view still
        // ends it (the undo step named, the terrain marked changed).
        EventType type = e.GetTypeForControl(control);
        if (e.alt || e.button != 0)
        {
            return;
        }

        if (type == EventType.MouseDown)
        {
            if (stroking) EndStroke(); // a stroke whose mouse-up never came (focus lost mid-drag) is recorded, not dropped
            GUIUtility.hotControl = strokeControl = control;
            Undo.IncrementCurrentGroup();
            strokeGroup = Undo.GetCurrentGroup();
            stroking = true;
            strokeErases = erase;
            Remember(); // the one painted with last, also when picked from the panel while painting
            strokeTerrains.Clear();
            strokeKept.Clear();
            Reach(terrain);
            Dab(terrain, point, strokeErases);
            lastDab = point;
            e.Use();
        }
        else if (type == EventType.MouseDrag && stroking && GUIUtility.hotControl == control)
        {
            if (Vector3.Distance(point, lastDab) > radius * 0.35f)
            {
                Reach(terrain); // a stroke crossing onto the next tile: that tile joins the same undo step
                Dab(terrain, point, strokeErases);
                lastDab = point;
            }

            e.Use();
        }

        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag) view.Repaint();
    }

    private void EndStroke()
    {
        stroking = false;
        if (strokeControl != 0 && GUIUtility.hotControl == strokeControl) GUIUtility.hotControl = 0;
        strokeControl = 0;
        string name = strokeErases ? "Biome Erase" : "Biome Paint: " + (preset != null ? preset.name : "biome");
        foreach (KeyValuePair<Terrain, BiomeStrokeUndo> kept in strokeKept)
        {
            if (kept.Key != null) kept.Value.Record(name);
        }

        Undo.FlushUndoRecordObjects(); // the paint step's record made now, before the group is closed round it
        Undo.SetCurrentGroupName(name);
        Undo.CollapseUndoOperations(strokeGroup); // the props, the paint and the plants: one Ctrl+Z
        foreach (Terrain reached in strokeTerrains)
        {
            if (reached != null) EditorUtility.SetDirty(reached.terrainData);
        }

        strokeTerrains.Clear();
        strokeKept.Clear();
    }

    /// <summary>The stroke's first dab on this tile: its ground and plants go into the stroke's undo step, as the rectangle
    /// the stroke changes (BiomeStrokeUndo). Only when the terrain still lacks the biome's ground layer or one of its plants
    /// (the stroke adds them) is the whole terrain recorded, as every stroke was before (some 20 MB each in the Haven).</summary>
    private void Reach(Terrain terrain)
    {
        if (!strokeTerrains.Add(terrain)) return;
        TerrainData data = terrain.terrainData;
        BiomePreset active = ActivePreset();
        try
        {
            bool groundThere = strokeErases || !paintGround || active.ground == null || active.groundStrength <= 0f
                               || System.Array.IndexOf(data.terrainLayers, active.ground) >= 0;
            var plants = new List<int>();
            bool plantsThere = true;
            if (paintPlants)
            {
                foreach (BiomePreset.Detail detail in active.details)
                {
                    if (detail.prefab == null) continue;
                    int index = System.Array.FindIndex(data.detailPrototypes, p => p.prototype == detail.prefab);
                    if (index >= 0) plants.Add(index);
                    else plantsThere &= strokeErases; // erasing never adds a plant
                }
            }

            if (groundThere && plantsThere)
            {
                strokeKept[terrain] = new BiomeStrokeUndo(data, plants.ToArray());
            }
            else
            {
                Undo.RegisterCompleteObjectUndo(new Object[] { data }.Concat(data.alphamapTextures).ToArray(), "Biome Paint");
            }
        }
        finally
        {
            if (active != preset) DestroyImmediate(active);
        }
    }

    // What a dab lays here, for the label under the brush: each plant switched on, with its share at this strength.
    private string Preview()
    {
        var lines = new System.Text.StringBuilder(preset.name);
        foreach (BiomePreset.Detail detail in preset.details)
        {
            if (detail.prefab != null && !switchedOff.Contains(detail.prefab))
                lines.AppendLine().Append($"  {detail.prefab.name} {Mathf.RoundToInt(detail.density * strength * 100f)}%");
        }

        return lines.ToString();
    }

    private void Dab(Terrain terrain, Vector3 point, bool erase)
    {
        if (strokeKept.TryGetValue(terrain, out BiomeStrokeUndo kept))
        {
            TerrainData data = terrain.terrainData;
            CellRect(terrain, point, radius, data.alphamapResolution, out RectInt paintCells);
            CellRect(terrain, point, radius, data.detailResolution, out RectInt plantCells);
            kept.Touch(erase || !paintGround ? default : paintCells, paintPlants ? plantCells : default);
        }

        BiomePreset active = ActivePreset();
        // The brush filters (slope, height, water, ground layer) hold for all three, painting and erasing, as in Scatter.
        System.Func<Vector3, bool> filter = BrushFilter.On ? BrushFilter.Accepts : (System.Func<Vector3, bool>)null;
        try
        {
            if (paintPlants) PaintPlants(terrain, active, point, radius, erase ? 0f : strength, erase, random, filter);
            if (erase)
            {
                if (paintProps) foreach (BiomePreset.Props props in active.props) if (props.palette != null) ScatterBrush.Erase(ScatterBrush.Folder(props.palette, false), props.palette, point, radius, filter);
                return;
            }

            if (paintGround)
            {
                PaintGround(terrain, active, point, radius, strength, filter);
                GrassSetup.GroundRepainted(terrain);
            }

            if (paintProps) PaintProps(terrain, active, point, radius, strength, random, filter);
        }
        finally
        {
            if (active != preset) DestroyImmediate(active); // the dab's own copy, not left behind in memory
        }
    }

    // The preset with the switched-off plants and props left out (a copy kept in memory for the stroke).
    private BiomePreset ActivePreset()
    {
        if (switchedOff.Count == 0) return preset;
        BiomePreset copy = Instantiate(preset);
        copy.hideFlags = HideFlags.DontSave;
        copy.details.RemoveAll(d => d.prefab != null && switchedOff.Contains(d.prefab));
        copy.props.RemoveAll(p => p.palette != null && switchedOff.Contains(p.palette));
        return copy;
    }

    // ------------------------------------------------------------------ painting (also used by tests)

    /// <summary>Lays the biome's ground under a dab: blended in towards the middle, with a little noise, off steep slopes.</summary>
    public static void PaintGround(Terrain terrain, BiomePreset biome, Vector3 centre, float radius, float strength,
                                   System.Func<Vector3, bool> filter = null)
    {
        if (biome.ground == null || biome.groundStrength <= 0f) return;
        TerrainData data = terrain.terrainData;
        int layer = EnsureLayer(data, biome.ground);
        if (layer < 0) return;
        int res = data.alphamapResolution;
        if (!CellRect(terrain, centre, radius, res, out RectInt rect)) return;
        float[,,] maps = data.GetAlphamaps(rect.x, rect.y, rect.width, rect.height);
        int layers = data.alphamapLayers;
        for (int y = 0; y < rect.height; y++)
        {
            for (int x = 0; x < rect.width; x++)
            {
                Vector3 world = CellWorld(terrain, rect.x + x, rect.y + y, res);
                float fall = Falloff(world, centre, radius);
                if (fall <= 0f || !Allowed(terrain, world, biome.groundSlope, biome.nearWater) || filter != null && !filter(world)) continue;
                float noise = 0.65f + 0.35f * Mathf.PerlinNoise(world.x * 0.35f, world.z * 0.35f);
                float add = Mathf.Clamp01(strength * biome.groundStrength * fall * noise);
                for (int l = 0; l < layers; l++)
                {
                    maps[y, x, l] = l == layer ? maps[y, x, l] + add * (1f - maps[y, x, l]) : maps[y, x, l] * (1f - add);
                }
            }
        }

        data.SetAlphamaps(rect.x, rect.y, maps);
    }

    /// <summary>Grows (or with <paramref name="erase"/> clears) the biome's plants under a dab.</summary>
    public static void PaintPlants(Terrain terrain, BiomePreset biome, Vector3 centre, float radius, float strength, bool erase, System.Random random,
                                   System.Func<Vector3, bool> filter = null)
    {
        TerrainData data = terrain.terrainData;
        int res = data.detailResolution;
        if (res <= 0 || !CellRect(terrain, centre, radius, res, out RectInt rect)) return;
        var water = Object.FindObjectsByType<WaterSurface>(FindObjectsInactive.Exclude);
        foreach (BiomePreset.Detail detail in biome.details)
        {
            if (detail.prefab == null) continue;
            // Erasing takes away only what is there: a plant the terrain lacks is not added to be cleared.
            int index = erase ? System.Array.FindIndex(data.detailPrototypes, p => p.prototype == detail.prefab) : EnsureDetail(data, detail.prefab);
            if (index < 0) continue;
            int[,] cells = data.GetDetailLayer(rect.x, rect.y, rect.width, rect.height, index);
            int most = GrassSetup.MaxPerCell(detail.prefab.name);
            float seed = (detail.prefab.name.GetHashCode() & 0xffff) * 0.013f;
            for (int y = 0; y < rect.height; y++)
            {
                for (int x = 0; x < rect.width; x++)
                {
                    Vector3 world = CellWorld(terrain, rect.x + x, rect.y + y, res);
                    float fall = Falloff(world, centre, radius);
                    if (fall <= 0f || filter != null && !filter(world)) continue;
                    if (erase)
                    {
                        cells[y, x] = 0;
                        continue;
                    }

                    if (!Allowed(terrain, world, detail.slope, biome.nearWater) || GrassSetup.UnderWater(terrain, world, water)) continue;
                    float patch = Mathf.PerlinNoise(world.x / detail.patchSize + seed, world.z / detail.patchSize + seed);
                    float grows = detail.density * strength * fall * Mathf.Lerp(1f, Mathf.Clamp01(patch * 2f - 0.5f), detail.patchiness);
                    if (random.NextDouble() < grows) cells[y, x] = Mathf.Max(cells[y, x], most);
                }
            }

            data.SetDetailLayer(rect.x, rect.y, index, cells);
        }
    }

    /// <summary>Scatters the biome's props under a dab: not on too steep a slope or away from water (for a bank biome), and
    /// only where the palette's own ground rules and the brush filters allow (the rules hold "wherever it is used", as in
    /// the Scatter brush and in Biome Areas; the brush skipped them before World Tools review round 3).</summary>
    public static List<GameObject> PaintProps(Terrain terrain, BiomePreset biome, Vector3 centre, float radius, float strength, System.Random random,
                                              System.Func<Vector3, bool> filter = null)
    {
        var kept = new List<GameObject>();
        foreach (BiomePreset.Props props in biome.props)
        {
            if (props.palette == null || props.tries <= 0) continue;
            int tries = Mathf.Max(1, Mathf.RoundToInt(props.tries * strength));
            ScatterPalette palette = props.palette;
            Vector2 slope = props.slope;
            System.Func<Vector3, bool> paintsOn = ScatterBrush.PaintsOn(); // Ground only, Off paths: as the Scatter brush
            System.Func<Vector3, bool> accept = p => Allowed(terrain, p, slope, biome.nearWater) && BrushFilter.Accepts(palette, p)
                                                     && (filter == null || filter(p)) && (paintsOn == null || paintsOn(p));
            kept.AddRange(ScatterBrush.Paint(palette, centre, radius, tries, ScatterBrush.Folder(palette, true), random, accept));
        }

        return kept;
    }

    // ------------------------------------------------------------------ helpers

    private static bool Allowed(Terrain terrain, Vector3 world, Vector2 slope, float nearWater)
    {
        TerrainData data = terrain.terrainData;
        Vector3 local = world - terrain.transform.position;
        float steep = data.GetSteepness(Mathf.Clamp01(local.x / data.size.x), Mathf.Clamp01(local.z / data.size.z));
        if (steep < slope.x || steep > slope.y) return false;
        return nearWater <= 0f || NearWater(world, nearWater);
    }

    // Across the ground from the water's edge (it was the height above the water: Riverbank grew nothing by streams).
    private static bool NearWater(Vector3 world, float reach) => WaterSurface.IsNear(world, reach);

    private static float Falloff(Vector3 world, Vector3 centre, float radius)
    {
        float d = new Vector2(world.x - centre.x, world.z - centre.z).magnitude / radius;
        return d >= 1f ? 0f : Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.5f, 1f, d));
    }

    internal static bool CellRect(Terrain terrain, Vector3 centre, float radius, int res, out RectInt rect)
    {
        TerrainData data = terrain.terrainData;
        Vector3 local = centre - terrain.transform.position;
        int x0 = Mathf.Clamp(Mathf.FloorToInt((local.x - radius) / data.size.x * res), 0, res - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt((local.x + radius) / data.size.x * res), 0, res - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt((local.z - radius) / data.size.z * res), 0, res - 1);
        int z1 = Mathf.Clamp(Mathf.CeilToInt((local.z + radius) / data.size.z * res), 0, res - 1);
        rect = new RectInt(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
        return rect.width > 0 && rect.height > 0;
    }

    private static Vector3 CellWorld(Terrain terrain, int x, int z, int res)
    {
        TerrainData data = terrain.terrainData;
        Vector3 o = terrain.transform.position;
        var world = new Vector3(o.x + (x + 0.5f) / res * data.size.x, 0f, o.z + (z + 0.5f) / res * data.size.z);
        world.y = o.y + terrain.SampleHeight(world);
        return world;
    }

    private static TerrainData refusedData; // the last ground a full terrain refused, and until when (EnsureLayer)
    private static TerrainLayer refusedGround;
    private static double refusedUntil;

    /// <summary>The ground layer's index on the terrain, added when missing (-1 when the terrain is full).</summary>
    public static int EnsureLayer(TerrainData data, TerrainLayer ground)
    {
        int index = System.Array.IndexOf(data.terrainLayers, ground);
        if (index >= 0) return index;
        // Called every dab: a refusal is remembered for a few seconds, so a stroke doesn't re-read every control map each dab.
        if (refusedData == data && refusedGround == ground && EditorApplication.timeSinceStartup < refusedUntil) return -1;
        index = TerrainLayerSlots.Slot(data, ground); // on a full terrain, an unpainted layer's slot
        if (index < 0)
        {
            Debug.LogWarning($"Biome Brush: the terrain already paints all {TerrainLayerSlots.Max} of its ground layers; {ground.name} can't be added.");
            (refusedData, refusedGround, refusedUntil) = (data, ground, EditorApplication.timeSinceStartup + 3.0);
            return -1;
        }

        Undo.RegisterCompleteObjectUndo(data, "Add Ground Layer");
        TerrainLayerSlots.Put(data, ground, index);
        EditorUtility.SetDirty(data);
        return index;
    }

    /// <summary>The plant's detail index on the terrain, added when missing.</summary>
    public static int EnsureDetail(TerrainData data, GameObject prefab)
    {
        DetailPrototype[] prototypes = data.detailPrototypes;
        for (int i = 0; i < prototypes.Length; i++)
        {
            if (prototypes[i].prototype == prefab) return i;
        }

        DetailPrototype added = GroundLayerPainter.Detail(prefab);
        if (!added.Validate(out string error))
        {
            Debug.LogWarning($"Biome Brush: {prefab.name} can't be a terrain detail: {error}", prefab);
            return -1;
        }

        Undo.RegisterCompleteObjectUndo(data, "Add Plant");
        data.detailPrototypes = prototypes.Append(added).ToArray();
        GrassSetup.UseInstanceCounts(data);
        data.RefreshPrototypes();
        EditorUtility.SetDirty(data);
        return data.detailPrototypes.Length - 1;
    }

    private static bool MouseTerrain(Vector2 mouse, out Terrain terrain, out Vector3 point, out Vector3 normal)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
        foreach (RaycastHit hit in Physics.RaycastAll(ray, 5000f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            if (hit.collider is TerrainCollider && hit.collider.TryGetComponent(out terrain))
            {
                point = hit.point;
                normal = hit.normal;
                return true;
            }
        }

        terrain = null;
        point = Vector3.zero;
        normal = Vector3.up;
        return false;
    }
}
