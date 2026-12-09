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
    public static void Open() => GetWindow<BiomeBrush>("Biome Brush");

    /// <summary>Opens the brush on a preset, ready to paint.</summary>
    public static void Open(BiomePreset biome)
    {
        BiomeBrush brush = GetWindow<BiomeBrush>("Biome Brush");
        brush.preset = biome;
        brush.SetPainting(biome != null);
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

    private void OnEnable() => current = this;

    private void OnDisable()
    {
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
        .Select(g => AssetDatabase.LoadAssetAtPath<BiomePreset>(AssetDatabase.GUIDToAssetPath(g))).Where(p => p != null).OrderBy(p => p.name).ToList();

    private void OnGUI()
    {
        presets ??= FindPresets();
        EditorGUILayout.LabelField("Biome", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            foreach (BiomePreset option in presets)
            {
                bool was = option == preset;
                if (GUILayout.Toggle(was, option.name, EditorStyles.miniButton) != was)
                {
                    preset = option; // clicked (the picked one too): painting with it, as Scatter's palettes do
                    SetPainting(true);
                }
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            preset = (BiomePreset)EditorGUILayout.ObjectField(preset, typeof(BiomePreset), false);
            if (GUILayout.Button("New", GUILayout.Width(50))) preset = CreatePreset("New Biome");
        }

        radius = EditorGUILayout.Slider(new GUIContent("Brush radius", "[ and ], or Shift + wheel, in the Scene view"), radius, 1f, 40f);
        strength = EditorGUILayout.Slider(new GUIContent("Strength", "How much of the biome each dab lays down"), strength, 0.05f, 1f);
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

        if (preset == null)
        {
            return;
        }

        EditorGUILayout.Space();
        if (!string.IsNullOrWhiteSpace(preset.description)) EditorGUILayout.HelpBox(preset.description, MessageType.None);
        EditorGUILayout.LabelField("Paint with", EditorStyles.boldLabel);
        foreach (BiomePreset.Detail detail in preset.details)
        {
            if (detail.prefab != null) Toggle(detail.prefab, $"{detail.prefab.name}  ({Mathf.RoundToInt(detail.density * 100f)}%, up to {detail.slope.y:0}°)");
        }

        foreach (BiomePreset.Props props in preset.props)
        {
            if (props.palette != null) Toggle(props.palette, $"{props.palette.name}  (props, {props.tries} per dab)");
        }

        EditorGUILayout.Space();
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

    private void Toggle(Object part, string label)
    {
        bool on = !switchedOff.Contains(part);
        bool now = EditorGUILayout.ToggleLeft(label, on);
        if (now != on)
        {
            if (now) switchedOff.Remove(part);
            else switchedOff.Add(part);
        }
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
        if (e.type == EventType.Repaint && !erase && !stroking)
        {
            UpdateDots(terrain, point);
            DrawDots();
        }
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

    // Where a dab would lay the biome's ground (World Tools review round 3, 4: the Scatter brush showed it, this brush only
    // a label): about 100 points on a grid fixed in the world, red where its slopes, water or the brush filters say no,
    // green beside them; no dots when nothing under the brush is refused. Worked out again when the brush moves or a
    // setting changes, not on every repaint.
    private readonly List<Vector3> dotsYes = new List<Vector3>(), dotsNo = new List<Vector3>();
    private Vector3 dotsAt = new Vector3(float.NaN, 0f, 0f);
    private int dotsKey;

    /// <summary>For tests: the biome and size the brush works with.</summary>
    internal void Use(BiomePreset with, float size)
    {
        preset = with;
        radius = size;
        dotsAt.x = float.NaN;
    }

    internal int DotsAllowed => dotsYes.Count;
    internal int DotsRefused => dotsNo.Count;

    internal void UpdateDots(Terrain terrain, Vector3 point)
    {
        float step = Mathf.Max(radius / 5f, 0.25f);
        int key;
        unchecked
        {
            key = preset.GetHashCode() * 31 + EditorUtility.GetDirtyCount(preset);
            key = key * 31 + radius.GetHashCode() + (BrushFilter.On ? BrushFilter.Signature : 0) * 7 + terrain.GetHashCode() * 13;
        }

        if (key == dotsKey && (point - dotsAt).sqrMagnitude < step * step * 0.25f) return;
        dotsKey = key;
        dotsAt = point;
        dotsYes.Clear();
        dotsNo.Clear();
        var water = Object.FindObjectsByType<WaterSurface>(FindObjectsInactive.Exclude);
        Vector3 corner = terrain.transform.position, size = terrain.terrainData.size;
        float x0 = Mathf.Ceil((point.x - radius) / step) * step, z0 = Mathf.Ceil((point.z - radius) / step) * step;
        for (float z = z0; z <= point.z + radius; z += step)
        {
            for (float x = x0; x <= point.x + radius; x += step)
            {
                float dx = x - point.x, dz = z - point.z;
                if (dx * dx + dz * dz > radius * radius || x < corner.x || z < corner.z || x > corner.x + size.x || z > corner.z + size.z) continue;
                var at = new Vector3(x, 0f, z);
                at.y = terrain.SampleHeight(at) + corner.y;
                bool ok = Allowed(terrain, at, preset.groundSlope, preset.nearWater) && !GrassSetup.UnderWater(terrain, at, water)
                          && BrushFilter.Accepts(at);
                (ok ? dotsYes : dotsNo).Add(at);
            }
        }

        if (dotsNo.Count == 0) dotsYes.Clear(); // nothing refused here: no dots needed
    }

    private void DrawDots()
    {
        Color was = Handles.color;
        Handles.color = new Color(0.35f, 0.95f, 0.45f, 0.9f);
        foreach (Vector3 p in dotsYes) Handles.DrawSolidDisc(p + Vector3.up * 0.05f, Vector3.up, HandleUtility.GetHandleSize(p) * 0.025f);
        Handles.color = new Color(1f, 0.3f, 0.25f, 0.9f);
        foreach (Vector3 p in dotsNo) Handles.DrawSolidDisc(p + Vector3.up * 0.05f, Vector3.up, HandleUtility.GetHandleSize(p) * 0.025f);
        Handles.color = was;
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

    private static bool NearWater(Vector3 world, float reach)
    {
        foreach (WaterSurface surface in WaterSurface.Surfaces)
        {
            if (surface != null && surface.Contains(world, reach, out _)) return true;
        }

        return false;
    }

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

    /// <summary>The ground layer's index on the terrain, added when missing (-1 when the terrain is full).</summary>
    public static int EnsureLayer(TerrainData data, TerrainLayer ground)
    {
        int index = System.Array.IndexOf(data.terrainLayers, ground);
        if (index >= 0) return index;
        if (data.terrainLayers.Length >= 16)
        {
            Debug.LogWarning($"Biome Brush: the terrain already has 16 ground layers; {ground.name} can't be added.");
            return -1;
        }

        Undo.RegisterCompleteObjectUndo(data, "Add Ground Layer");
        data.terrainLayers = data.terrainLayers.Append(ground).ToArray();
        EditorUtility.SetDirty(data);
        return data.terrainLayers.Length - 1;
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
