using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Paints prefabs on the ground in the Scene view (Safe Haven > World > Place > Scatter Brush): pick a palette, press Paint,
/// then drag in the Scene view. Shift-drag erases what this palette painted, [ and ] resize the brush, Esc stops.
/// Objects keep the palette's spacing, sit on the ground by the bottom of their meshes, get a random turn and size,
/// and go under a "Level Scatter / &lt;palette&gt;" folder object; each stroke is one undo. Painted gameplay objects
/// (resource nodes) get save ids. The Content Editor's Prefab Browser opens it with a single prefab.
/// </summary>
public sealed class ScatterBrush : EditorWindow
{
    public const string PaletteFolder = "Assets/_Project/Data/Level/Palettes";
    public const string RootName = "Level Scatter";

    // Kept through a script reload (and the last palette painted with between sessions: LastKey), so the brush starts at once.
    [SerializeField] private ScatterPalette palette;
    [SerializeField] private float radius = 5f;
    [SerializeField, Range(1, 20)] private int density = 4;
    private const string LastKey = "SafeHaven.ScatterBrush.Palette";
    private bool painting;
    private Vector3 lastDab;
    private bool stroking;
    private bool strokeErases; // decided when the stroke starts (Shift then), not by Shift on each move
    private int strokeControl; // the control holding the mouse during a stroke
    private bool placedSaveable;
    private System.Random random = new System.Random();
    private List<ScatterPalette> palettes;
    // Unreal Foliage mode's ways (World Tools review 2026-12-09, UX 3): fill to a density per area rather than a number of
    // tries per dab, paint only the ticked entries, and erase everything painted, not only this palette's.
    [SerializeField] private bool byArea = true;
    [SerializeField] private float perHundred = 3f;
    private const float MinPerHundred = 0.1f, MaxPerHundred = 400f;
    private readonly Dictionary<ScatterPalette, HashSet<GameObject>> skipped = new Dictionary<ScatterPalette, HashSet<GameObject>>();

    private static bool EraseEverything
    {
        get => EditorPrefs.GetBool("SafeHaven.ScatterBrush.EraseEverything", false);
        set => EditorPrefs.SetBool("SafeHaven.ScatterBrush.EraseEverything", value);
    }
    private Vector2 scroll;

    // The brush's preview (Unreal's Foliage mode marks what an erase takes): what a dab here would do, worked out when the
    // brush moves, drawn on each repaint. Erasing: a ring on each object it would take. Painting with filters or the
    // palette's ground rules: a dot on the ground, green where something may go, red where the filters say no.
    private const int MostPreviewMarks = 300;
    private Vector3 previewAt = new Vector3(float.NaN, 0f, 0f);
    private int previewKey;
    private float previewRadius;
    private bool previewErase;
    private int previewHere;
    private readonly List<Vector3> previewYes = new List<Vector3>(), previewNo = new List<Vector3>();
    private readonly List<Transform> previewDoomed = new List<Transform>();

    [MenuItem("Safe Haven/World/Place/Scatter Brush")]
    public static void Open()
    {
        Instance();
        WorldToolsWindow.ShowFoliage(WorldToolsWindow.FoliageKind.Props);
    }

    /// <summary>The brush (one): drawn in World Tools › Foliage, as Unreal's Foliage mode holds its brush, not a window of
    /// its own (the user, 12-09: too many windows and buttons).</summary>
    internal static ScatterBrush Instance()
    {
        if (current != null) return current;
        ScatterBrush[] made = Resources.FindObjectsOfTypeAll<ScatterBrush>();
        if (made.Length > 0) return current = made[0];
        var brush = CreateInstance<ScatterBrush>();
        brush.hideFlags = HideFlags.DontSave;
        return current = brush;
    }

    /// <summary>Opens the brush painting only <paramref name="prefab"/> (a palette kept in memory, not saved).</summary>
    public static void OpenWith(GameObject prefab) => OpenWith(new[] { prefab });

    /// <summary>Opens the brush painting these (a rock's looks, Shard Rock A to K, each as likely), in a palette kept in
    /// memory and named after the first: World Tools › Place › right-click › Scatter this.</summary>
    public static void OpenWith(IReadOnlyList<GameObject> prefabs)
    {
        GameObject prefab = prefabs.First(p => p != null);
        var temporary = CreateInstance<ScatterPalette>();
        temporary.name = prefab.name + " (just this)";
        temporary.hideFlags = HideFlags.DontSave;
        foreach (GameObject each in prefabs.Where(p => p != null).Distinct())
        {
            temporary.entries.Add(new ScatterPalette.Entry { prefab = each });
        }

        float size = Mathf.Max(1f, prefabs.Where(p => p != null).Max(PrefabFootprint));
        temporary.spacing = size * 1.2f;
        ScatterBrush window = Instance();
        if (window.palette != null && (window.palette.hideFlags & HideFlags.DontSave) != 0)
        {
            DestroyImmediate(window.palette); // the last "just this" palette, kept only in memory
        }

        window.palette = temporary;
        window.SetPainting(true);
        WorldToolsWindow.ShowFoliage(WorldToolsWindow.FoliageKind.Props);
    }

    // The open brush window (one at a time, like Unity's own windows opened with GetWindow).
    private static ScatterBrush current;

    /// <summary>Painting now (the World: Scatter Brush tool holds the tool slot meanwhile).</summary>
    public static bool IsPainting => current != null && current.painting && current.palette != null;

    /// <summary>The palette the open brush paints with (null when none is open).</summary>
    internal static ScatterPalette PaintingWith => current != null ? current.palette : null;

    /// <summary>Starts painting with the palette picked in the brush window; false when none is picked (then, with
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

        if (current != null && current.palette == null)
        {
            current.palette = Remembered(); // one step to start (World Tools review round 3): the last palette, or the first
        }

        if (current == null || current.palette == null)
        {
            current?.Focus();
            return false;
        }

        current.SetPainting(true);
        return true;
    }

    // The palette last painted with (an asset), else the first there is.
    private static ScatterPalette Remembered()
    {
        string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(LastKey, ""));
        var last = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<ScatterPalette>(path);
        return last != null ? last : FindPalettes().OrderBy(p => p.name).FirstOrDefault();
    }

    public static void StopPainting() => current?.SetPainting(false);

    private void OnEnable()
    {
        Undo.undoRedoPerformed += StalePreview;
        EditorApplication.hierarchyChanged += StalePreview;
        EditorApplication.projectChanged += OnProjectChange; // drawn in World Tools: no window to be told
        current = this;
        palettes = null;
        EnsureDefaultPalettes();
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= StalePreview;
        EditorApplication.hierarchyChanged -= StalePreview;
        EditorApplication.projectChanged -= OnProjectChange;
        SetPainting(false, false); // the tool hands its slot back itself (also after a script reload)
        if (current == this)
        {
            current = null;
        }
    }

    private void OnProjectChange() => palettes = null;

    private void Remember()
    {
        if (palette != null && EditorUtility.IsPersistent(palette))
        {
            EditorPrefs.SetString(LastKey, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(palette)));
        }
    }

    private void SetPainting(bool on, bool switchTool = true)
    {
        if (!on && stroking)
        {
            EndStroke();
        }

        painting = on && palette != null && !EditorApplication.isPlayingOrWillChangePlaymode;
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
            if (switchTool)
            {
                WorldMode.Enter<ScatterTool>();
            }
        }
        else if (switchTool)
        {
            WorldMode.Leave<ScatterTool>();
        }

        SceneView.RepaintAll();
        Repaint();
        WorldToolsWindow.RepaintOpen();
    }

    // Esc stops; [ and ] resize (through SceneKeys, which gets them before UI Toolkit's navigation).
    private bool OnKey(KeyCode key, bool shift)
    {
        if (!painting)
        {
            return false;
        }

        if (key == KeyCode.Escape)
        {
            SetPainting(false);
            return true;
        }

        if (WorldKeys.Is(key, WorldKeys.Action.BrushSmaller) || WorldKeys.Is(key, WorldKeys.Action.BrushLarger))
        {
            radius = Resize(radius, WorldKeys.Is(key, WorldKeys.Action.BrushLarger) ? 1f : -1f, 0.5f);
            Repaint();
            return true;
        }

        return false;
    }

    /// <summary>A brush radius one step larger (+1) or smaller (-1): [ ] and Shift + wheel.</summary>
    internal static float Resize(float radius, float step, float min) => Mathf.Clamp(radius * Mathf.Pow(1.2f, Mathf.Sign(step)), min, 40f);

    /// <summary>The brush's settings in the Scene view's World tool panel.</summary>
    public static void DrawQuickSettings()
    {
        if (current == null)
        {
            return;
        }

        current.palettes ??= FindPalettes();
        using (new EditorGUILayout.HorizontalScope())
        {
            int index = current.palettes.IndexOf(current.palette);
            int picked = EditorGUILayout.Popup(index, current.palettes.Select(p => p.name).ToArray());
            if (picked != index && picked >= 0)
            {
                current.palette = current.palettes[picked];
            }

            if (GUILayout.Button(new GUIContent("Stop", "Esc"), GUILayout.Width(44f)))
            {
                current.SetPainting(false);
                return;
            }
        }

        current.radius = EditorGUILayout.Slider(new GUIContent("Radius", "[ ]  or  Shift + wheel"), current.radius, 0.5f, 40f);
        current.DrawAmount();
        current.DrawEntries();
        EraseEverything = EditorGUILayout.ToggleLeft(new GUIContent("Shift erases every palette's", "Off: Shift-drag erases only this palette's objects"), EraseEverything);
        DrawPaintsOn();
        BrushFilter.Draw();
        EditorGUILayout.LabelField("Drag: paint · Shift + drag: erase · Esc: stop", EditorStyles.miniLabel);
    }

    /// <summary>How much a dab paints: a density per 100 m² it fills up to (as Unreal's foliage density), or a number of
    /// tries each time.</summary>
    private void DrawAmount()
    {
        if (byArea)
        {
            perHundred = FoliageTiles.LogSlider(new GUIContent("Density (per 100 m²)", "How many stand in each 100 m² once filled, counting what is there (Unreal's Paint Density). Ctrl + wheel in the Scene view"), perHundred, MinPerHundred, MaxPerHundred);
            DrawSpacing();
        }
        else
        {
            density = EditorGUILayout.IntSlider(new GUIContent("Tries per dab", "More fills the brush faster (spacing still applies). Ctrl + wheel in the Scene view"), density, 1, 20);
        }

        byArea = !EditorGUILayout.ToggleLeft(new GUIContent("A number of tries per dab instead", "Off: each dab fills the brush up to the density, as Unreal's foliage density"), !byArea, EditorStyles.miniLabel);
    }

    // The palette's spacing caps how dense it can be (random packing holds about 0.7 / spacing² per m²): shown beside the
    // density, so dense river plants are one slider away (the user had typed 0.1 into the palette for that).
    private void DrawSpacing()
    {
        if (palette == null)
        {
            return;
        }

        float most = 70f / Mathf.Max(0.0001f, palette.spacing * palette.spacing);
        float spacing = EditorGUILayout.Slider(new GUIContent("Spacing (m)", $"No two of {palette.name}'s objects closer than this: it holds at most about {most:0} per 100 m². Saved in the palette"),
                                               palette.spacing, 0.1f, 12f);
        if (!Mathf.Approximately(spacing, palette.spacing))
        {
            Undo.RecordObject(palette, "Palette Spacing");
            palette.spacing = spacing;
            EditorUtility.SetDirty(palette);
            previewKey = 0;
        }

        if (perHundred > most * 1.05f)
        {
            EditorGUILayout.LabelField($"The spacing holds about {most:0} per 100 m²: lower it for denser.", EditorStyles.wordWrappedMiniLabel);
        }
    }

    /// <summary>One step denser (+1) or sparser (-1): Ctrl + wheel.</summary>
    private void Densify(float step)
    {
        if (byArea)
        {
            perHundred = Mathf.Clamp(perHundred * Mathf.Pow(1.25f, Mathf.Sign(step)), MinPerHundred, MaxPerHundred);
        }
        else
        {
            density = Mathf.Clamp(density + (int)Mathf.Sign(step), 1, 20);
        }

        previewKey = 0;
    }

    /// <summary>The palette's entries it paints: all, or only those ticked.</summary>
    private void DrawEntries()
    {
        if (palette == null || palette.entries.Count < 2)
        {
            return;
        }

        List<ScatterPalette.Entry> entries = palette.entries.Where(e => e.prefab != null).Take(32).ToList();
        HashSet<GameObject> off = Skipped(palette);
        int mask = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            mask |= off.Contains(entries[i].prefab) ? 0 : 1 << i;
        }

        int ticked = EditorGUILayout.MaskField(new GUIContent("Paints", "The palette's entries this brush paints (as ticking foliage types in Unreal); the palette is not changed"),
                                               mask, entries.Select(e => e.prefab.name).ToArray());
        if (mask == 0)
        {
            EditorGUILayout.HelpBox("Nothing ticked: the brush paints nothing.", MessageType.Warning);
        }
        if (ticked != mask)
        {
            off.Clear();
            for (int i = 0; i < entries.Count; i++)
            {
                if ((ticked & (1 << i)) == 0)
                {
                    off.Add(entries[i].prefab);
                }
            }
        }
    }

    private HashSet<GameObject> Skipped(ScatterPalette of)
    {
        if (!skipped.TryGetValue(of, out HashSet<GameObject> off))
        {
            skipped[of] = off = new HashSet<GameObject>();
        }

        return off;
    }

    private static List<ScatterPalette> FindPalettes() => AssetDatabase.FindAssets("t:" + nameof(ScatterPalette))
        .Select(AssetDatabase.GUIDToAssetPath).Where(HavenPrototypeScene.Offered)
        .Select(AssetDatabase.LoadAssetAtPath<ScatterPalette>).Where(p => p != null).ToList();

    private void OnGUI() => DrawPanel();

    /// <summary>The brush's panel (World Tools › Foliage › Props).</summary>
    internal void DrawPanel()
    {
        palettes ??= FindPalettes();
        if (palette == null && Event.current.type == EventType.Layout) palette = Remembered(); // never an empty brush: the last palette, or the first
        // Palettes as picture tiles in a grid that wraps, grouped by the look they belong to (Unreal's foliage types),
        // each showing its first entry: clicking one paints with it.
        palette = (ScatterPalette)EditorGUILayout.ObjectField("Palette", palette, typeof(ScatterPalette), false);
        using (new EditorGUI.DisabledScope(palette == null))
        {
            bool paint = GUILayout.Toggle(painting, painting ? "Painting: drag in the Scene view (Shift erases, Esc stops)" : "Paint", "Button", GUILayout.Height(28));
            if (paint != painting)
            {
                SetPainting(paint);
            }
        }

        // Size and density first, as Unreal's Brush Size and Paint Density, both with keys in the Scene view.
        radius = EditorGUILayout.Slider(new GUIContent("Brush size (radius)", "[ and ], or Shift + wheel, in the Scene view"), radius, 0.5f, 40f);
        DrawAmount();
        EditorGUILayout.LabelField("Scene view: [ ] or Shift + wheel size, Ctrl + wheel density", EditorStyles.centeredGreyMiniLabel);
        foreach (IGrouping<string, ScatterPalette> group in palettes.GroupBy(Group).OrderBy(g => g.Key == GeneralGroup).ThenBy(g => g.Key))
        {
            FoliageTiles.Header(group.Key);
            List<ScatterPalette> members = group.ToList();
            string shared = SharedWords(members.Select(p => p.name).ToList()); // "Haven Lake ": the header says where they belong
            ScatterPalette clicked = FoliageTiles.Grid(members, p => p.entries.FirstOrDefault(e => e.prefab != null)?.prefab,
                p => p.name.Length > shared.Length ? p.name.Substring(shared.Length) : p.name, null,
                p => $"{p.name}: {string.Join(", ", p.entries.Where(e => e.prefab != null).Select(e => e.prefab.name).Distinct())}", 56f, p => p == palette);
            if (clicked != null)
            {
                palette = clicked; // clicked (the picked one too): painting with it, as picking a foliage type in Unreal
                SetPainting(true);
                GUIUtility.ExitGUI(); // what is shown below changes: drawn again from the next layout
            }
        }

        DrawEntryTiles();
        EraseEverything = EditorGUILayout.ToggleLeft(new GUIContent("Shift erases every palette's objects", "Off: Shift-drag erases only this palette's objects"), EraseEverything);
        DrawPaintsOn();
        BrushFilter.Draw();

        if (palette != null)
        {
            EditorGUILayout.Space();
            bool open = SessionState.GetBool("SafeHaven.ScatterBrush.Details", false);
            bool now = EditorGUILayout.Foldout(open, $"{palette.name}'s entries (sizes, weights, sinking)", true, EditorStyles.foldoutHeader);
            if (now != open) SessionState.SetBool("SafeHaven.ScatterBrush.Details", now);
            if (now)
            {
                scroll = EditorGUILayout.BeginScrollView(scroll);
                var serialized = new SerializedObject(palette);
                EditorGUILayout.PropertyField(serialized.FindProperty("spacing"));
                EditorGUILayout.PropertyField(serialized.FindProperty("entries"), true);
                serialized.ApplyModifiedProperties();
                EditorGUILayout.EndScrollView();
            }
        }
    }

    // The words every name starts with (with the space after them), when there are two or more names.
    internal static string SharedWords(IReadOnlyList<string> names)
    {
        if (names.Count < 2) return "";
        string[] first = names[0].Split(' ');
        int words = 0;
        while (words < first.Length - 1 && names.All(n => n.Split(' ').Length > words + 1 && n.Split(' ')[words] == first[words])) words++;
        return words == 0 ? "" : string.Join(" ", first.Take(words)) + " ";
    }

    private const string GeneralGroup = "General";

    // The look a palette belongs to, by its folder: Data/World/<look>/..., else General (Data/Level/Palettes).
    internal static string Group(ScatterPalette of)
    {
        string path = AssetDatabase.GetAssetPath(of);
        const string world = "Assets/_Project/Data/World/";
        if (path.StartsWith(world))
        {
            string rest = path.Substring(world.Length);
            int slash = rest.IndexOf('/');
            if (slash > 0) return rest.Substring(0, slash);
        }

        return GeneralGroup;
    }

    /// <summary>The palette's entries as pictures (what it paints, seen before painting); a click turns one off or on for
    /// this brush (the palette is not changed), as ticking foliage types in Unreal.</summary>
    private void DrawEntryTiles()
    {
        if (palette == null)
        {
            return;
        }

        List<ScatterPalette.Entry> entries = palette.entries.Where(e => e.prefab != null).GroupBy(e => e.prefab).Select(g => g.First()).ToList();
        HashSet<GameObject> off = Skipped(palette);
        FoliageTiles.Header($"{palette.name} paints (click to leave one out)");
        float total = Mathf.Max(0.0001f, entries.Sum(e => Mathf.Max(0f, e.weight)));
        ScatterPalette.Entry clicked = FoliageTiles.Grid(entries, e => e.prefab, e => e.prefab.name, e => !off.Contains(e.prefab),
            e => $"{e.prefab.name}: {Mathf.RoundToInt(100f * Mathf.Max(0f, e.weight) / total)}% of what it paints, {e.scale.x:0.##}-{e.scale.y:0.##}× size", 52f);
        if (clicked != null)
        {
            if (!off.Remove(clicked.prefab)) off.Add(clicked.prefab);
            previewKey = 0;
            GUIUtility.ExitGUI();
        }

        if (entries.Count > 0 && entries.All(e => off.Contains(e.prefab)))
        {
            EditorGUILayout.HelpBox("Every entry is off: the brush paints nothing.", MessageType.Warning);
        }
    }

    private void OnScene(SceneView view)
    {
        if (!painting || palette == null)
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
                radius = Resize(radius, WorldKeys.Is(e.keyCode, WorldKeys.Action.BrushLarger) ? 1f : -1f, 0.5f);
                Repaint();
                e.Use();
            }
        }

        // Ctrl + wheel: denser or sparser (Shift + wheel is the size); the plain wheel still zooms.
        if (e.type == EventType.ScrollWheel && e.control && !e.shift && !e.alt)
        {
            float delta = e.delta.y != 0f ? e.delta.y : e.delta.x;
            if (delta != 0f)
            {
                Densify(-delta);
                Repaint();
                WorldToolsWindow.RepaintOpen();
                view.Repaint();
                e.Use();
            }
        }

        // Shift + wheel resizes the brush (as it resizes a piece while placing); the plain wheel still zooms.
        if (e.type == EventType.ScrollWheel && e.shift && !e.control && !e.alt)
        {
            float delta = e.delta.y != 0f ? e.delta.y : e.delta.x;
            if (delta != 0f)
            {
                radius = Resize(radius, -delta, 0.5f);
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

        if (!MouseGround(e.mousePosition, out Vector3 point, out Vector3 normal))
        {
            return;
        }

        bool erase = e.shift;
        Handles.color = erase ? new Color(1f, 0.4f, 0.3f, 0.9f) : new Color(0.4f, 1f, 0.5f, 0.9f);
        Handles.DrawWireDisc(point, normal, radius);
        Handles.color = new Color(Handles.color.r, Handles.color.g, Handles.color.b, 0.08f);
        Handles.DrawSolidDisc(point, normal, radius);
        if (e.type == EventType.Repaint)
        {
            UpdatePreview(point, erase && !stroking || stroking && strokeErases);
            DrawPreview(point);
        }

        // The stroke holds the mouse (hotControl) from press to release, so letting go outside the Scene view still
        // ends it: the undo step is named and painted nodes get their save ids.
        EventType type = e.GetTypeForControl(control);
        if (e.alt || e.button != 0)
        {
            return;
        }

        if (type == EventType.MouseDown)
        {
            GUIUtility.hotControl = strokeControl = control;
            Undo.IncrementCurrentGroup();
            stroking = true;
            strokeErases = erase;
            Remember(); // the one painted with last, also when picked from the panel while painting
            placedSaveable = false;
            Dab(point, strokeErases);
            lastDab = point;
            e.Use();
        }
        else if (type == EventType.MouseDrag && stroking && GUIUtility.hotControl == control)
        {
            if (Vector3.Distance(point, lastDab) > radius * 0.4f)
            {
                Dab(point, strokeErases);
                lastDab = point;
            }

            e.Use();
        }

        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag)
        {
            view.Repaint();
        }
    }

    private void EndStroke()
    {
        stroking = false;
        if (strokeControl != 0 && GUIUtility.hotControl == strokeControl)
        {
            GUIUtility.hotControl = 0;
        }

        strokeControl = 0;
        Undo.SetCurrentGroupName(strokeErases ? "Scatter Erase" : "Scatter Paint");
        if (placedSaveable)
        {
            SaveableEntityTools.AssignSceneIds(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            placedSaveable = false;
        }
    }

    // Where a dab may place: the brush's filters, the palette's own ground rules and what it paints on (null: anywhere).
    private System.Func<Vector3, bool> PaintAccept()
    {
        ScatterPalette painting = palette;
        bool rules = painting != null && painting.rules != null && painting.rules.on;
        System.Func<Vector3, bool> on = PaintsOn();
        if (!BrushFilter.On && !rules) return on;
        return p => (!BrushFilter.On || BrushFilter.Accepts(p)) && BrushFilter.Accepts(painting, p) && (on == null || on(p));
    }

    // What the brushes paint on (Unreal's foliage "paint on" surfaces; World Tools review round 3, 1): the terrain only, not
    // a roof, a boulder or a cliff piece the ray met first, and off the World Builder's paths, as Biome Areas keep off them.
    private const string GroundOnlyKey = "SafeHaven.ScatterBrush.GroundOnly", OffPathsKey = "SafeHaven.ScatterBrush.OffPaths";

    internal static bool GroundOnly
    {
        get => EditorPrefs.GetBool(GroundOnlyKey, true);
        set => EditorPrefs.SetBool(GroundOnlyKey, value);
    }

    internal static bool OffPaths
    {
        get => EditorPrefs.GetBool(OffPathsKey, true);
        set => EditorPrefs.SetBool(OffPathsKey, value);
    }

    /// <summary>Ground only and Off paths as one test of a ground point (null when both are off); the Biome brush's props
    /// keep it too.</summary>
    internal static System.Func<Vector3, bool> PaintsOn()
    {
        bool ground = GroundOnly, paths = OffPaths;
        if (!ground && !paths) return null;
        List<PathLine> lines = paths ? PathLines() : null;
        return p => (!ground || OnTerrain(p)) && (!paths || !OnAPath(p, lines));
    }

    // On a terrain's own surface, not on something standing on it. Any terrain there counts (another open scene's can lie
    // on the same ground). The collider's two triangles a cell and SampleHeight can part on a crease, more the steeper the
    // cell: the tolerance grows with the slope (a roof or a rock top stands well above that).
    internal static bool OnTerrain(Vector3 p)
    {
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            TerrainData data = terrain.terrainData;
            if (data == null) continue;
            Vector3 corner = terrain.transform.position, size = data.size;
            if (p.x < corner.x || p.z < corner.z || p.x > corner.x + size.x || p.z > corner.z + size.z) continue;
            float cell = size.x / Mathf.Max(1, data.heightmapResolution - 1);
            float steep = data.GetSteepness((p.x - corner.x) / size.x, (p.z - corner.z) / size.z);
            float tolerance = Mathf.Min(0.1f + 0.5f * cell * Mathf.Tan(Mathf.Min(steep, 75f) * Mathf.Deg2Rad), 1f);
            if (Mathf.Abs(terrain.SampleHeight(p) + corner.y - p.y) < tolerance) return true;
        }

        return false;
    }

    [InitializeOnLoadMethod]
    private static void ForgetPathsOnChange()
    {
        // The paths are read again after an undo (a path moved back without a build) and when scenes open or close.
        Undo.undoRedoPerformed -= ForgetPaths;
        Undo.undoRedoPerformed += ForgetPaths;
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened -= ForgetPaths;
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += ForgetPaths;
        UnityEditor.SceneManagement.EditorSceneManager.sceneClosed -= ForgetPaths;
        UnityEditor.SceneManagement.EditorSceneManager.sceneClosed += ForgetPaths;
    }

    private static void ForgetPaths() => pathLines = null;
    private static void ForgetPaths(Scene scene, UnityEditor.SceneManagement.OpenSceneMode mode) => pathLines = null;
    private static void ForgetPaths(Scene scene) => pathLines = null;

    private static List<PathLine> pathLines;
    private static int pathLinesVersion = -1;

    // A path of the scene painted into: a box round its knots and tangent handles (a Bézier curve stays inside them),
    // sampled only when a point falls in that box. Sampling all the Haven's paths up front took 0.45 s, after every build.
    private sealed class PathLine
    {
        public PathFeature Path;
        public Bounds Box;
        public (Vector3[] Points, float[] Half, Bounds Box)? Sampled;
    }

    // The scene's paths, kept until the World Builder's records change (and after an undo or a scene opened or closed).
    private static List<PathLine> PathLines()
    {
        if (pathLines != null && pathLinesVersion == WorldBuilder.RecordsVersion) return pathLines;
        pathLines = new List<PathLine>();
        pathLinesVersion = WorldBuilder.RecordsVersion;
        Transform root = Root(false);
        Scene scene = root != null ? root.gameObject.scene : SceneManager.GetActiveScene(); // the scene painted into
        foreach (PathFeature path in Object.FindObjectsByType<PathFeature>())
        {
            UnityEngine.Splines.Spline spline = path.Spline;
            if (!path.isActiveAndEnabled || path.gameObject.scene != scene || spline == null || spline.Count < 2) continue;
            Transform t = path.transform;
            var box = new Bounds(t.TransformPoint((Vector3)spline[0].Position), Vector3.zero);
            float widest = 1f;
            for (int i = 0; i < spline.Count; i++)
            {
                UnityEngine.Splines.BezierKnot knot = spline[i];
                Vector3 at = knot.Position;
                Quaternion turn = knot.Rotation;
                box.Encapsulate(t.TransformPoint(at));
                box.Encapsulate(t.TransformPoint(at + turn * (Vector3)knot.TangentIn));
                box.Encapsulate(t.TransformPoint(at + turn * (Vector3)knot.TangentOut));
                widest = Mathf.Max(widest, path.WidthAtKnots[i]);
            }

            box.Expand(new Vector3(path.Width * widest + 2f, 2000f, path.Width * widest + 2f));
            pathLines.Add(new PathLine { Path = path, Box = box });
        }

        return pathLines;
    }

    private static bool OnAPath(Vector3 p, List<PathLine> lines)
    {
        foreach (PathLine line in lines)
        {
            if (line.Path == null || !line.Box.Contains(p)) continue;
            line.Sampled ??= Sample(line.Path);
            if (OnAPath(p, new List<(Vector3[] Points, float[] Half, Bounds Box)> { line.Sampled.Value })) return true;
        }

        return false;
    }

    // A path's sampled line and painted half-width at each sample (plus half a metre).
    private static (Vector3[] Points, float[] Half, Bounds Box) Sample(PathFeature path)
    {
        SplineLine line = SplineLine.Sample(path.Container, 1.5f);
        var half = new float[line.Count];
        var box = new Bounds(line.Points[0], Vector3.zero);
        for (int i = 0; i < line.Count; i++)
        {
            half[i] = path.Width * 0.5f * path.WidthAtKnots.Evaluate(line.KnotT[i], line.KnotCount, line.Closed) + 0.5f;
            box.Encapsulate(line.Points[i]);
        }

        box.Expand(new Vector3(2f, 1000f, 2f) * half.Max());
        return (line.Points, half, box);
    }

    internal static bool OnAPath(Vector3 p, List<(Vector3[] Points, float[] Half, Bounds Box)> lines)
    {
        var flat = new Vector2(p.x, p.z);
        foreach ((Vector3[] points, float[] half, Bounds box) in lines)
        {
            if (!box.Contains(p)) continue;
            for (int i = 1; i < points.Length; i++)
            {
                Vector2 a = new Vector2(points[i - 1].x, points[i - 1].z), b = new Vector2(points[i].x, points[i].z), ab = b - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(flat - a, ab) / ab.sqrMagnitude) : 0f;
                float reach = Mathf.Lerp(half[i - 1], half[i], t);
                if ((a + ab * t - flat).sqrMagnitude < reach * reach) return true;
            }
        }

        return false;
    }

    // The two "paint on" switches as one row of the brush panels.
    internal static void DrawPaintsOn()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PrefixLabel(new GUIContent("Paint on", "What the brush puts things on (Scatter, and the Biome brush's props)"));
            GroundOnly = GUILayout.Toggle(GroundOnly, new GUIContent("Ground only", "Only on the terrain, never on a roof, a rock or a cliff piece in the way"), EditorStyles.miniButtonLeft);
            OffPaths = GUILayout.Toggle(OffPaths, new GUIContent("Off paths", "Keep off the World Builder's paths (their painted width and half a metre)"), EditorStyles.miniButtonRight);
        }
    }

    // What an erase may take: only the brush's own filters (the palette's rules must not keep objects it no longer allows
    // from being erased).
    private static System.Func<Vector3, bool> EraseAccept() => BrushFilter.On ? BrushFilter.Accepts : (System.Func<Vector3, bool>)null;

    // The folders an erase reaches: this palette's, or every palette's (only their folders, bare objects: something else
    // left under the root is not erased into, and a prefab instance's parts can't be destroyed one by one).
    private static List<Transform> EraseFolders(Transform folder, Transform root)
    {
        if (EraseEverything && root != null)
        {
            return root.Cast<Transform>()
                .Where(each => !PrefabUtility.IsPartOfPrefabInstance(each) && each.GetComponents<Component>().Length == 1).ToList();
        }

        return folder != null ? new List<Transform> { folder } : new List<Transform>();
    }

    internal void Dab(Vector3 point, bool erase)
    {
        if (erase)
        {
            // Nothing is made to erase from: an erase where nothing was painted leaves the scene as it was.
            System.Func<Vector3, bool> erasing = EraseAccept();
            foreach (Transform each in EraseFolders(Folder(palette, false), Root(false)))
            {
                Erase(each, palette, point, radius, erasing);
            }

            previewAt.x = float.NaN; // what it took is gone: work the marks out again
            return;
        }

        Transform folder = Folder(palette, true);
        System.Func<Vector3, bool> accept = PaintAccept();

        HashSet<GameObject> off = Skipped(palette);
        System.Func<ScatterPalette.Entry, bool> allowed = off.Count > 0 ? e => !off.Contains(e.prefab) : null;
        int tries = density, most = int.MaxValue;
        if (byArea)
        {
            // Rounded at random (a small brush at a low density still fills, over a few dabs, as Unreal's does), and never
            // more than the spacing can hold (random packing stops near 0.7 / spacing²): asking for more ran 400 tries a dab.
            float exact = FillExact(perHundred, radius, palette.spacing);
            int target = Mathf.FloorToInt(exact) + (random.NextDouble() < exact - Mathf.Floor(exact) ? 1 : 0);
            most = Mathf.Max(0, target - CountWithin(folder, point, radius));
            tries = Mathf.Min(most * 4, 200);
        }

        foreach (GameObject placed in Paint(palette, point, radius, tries, folder, random, accept, allowed, most))
        {
            placedSaveable |= placed.GetComponentInChildren<SaveableEntity>() != null;
        }

        previewAt.x = float.NaN; // the count under the brush changed
    }

    /// <summary>For tests: the palette and size the brush works with.</summary>
    internal void Use(ScatterPalette with, float size)
    {
        palette = with;
        radius = size;
        previewAt.x = float.NaN;
    }

    private void StalePreview() => previewAt.x = float.NaN;

    // What the preview was worked out with besides the brush's place and size.
    private int PreviewKey()
    {
        unchecked
        {
            int key = palette != null ? palette.GetHashCode() * 31 + EditorUtility.GetDirtyCount(palette) : 0;
            key = key * 31 + (EraseEverything ? 1 : 0);
            key = key * 31 + (BrushFilter.On ? BrushFilter.Signature : 0);
            key = key * 31 + (GroundOnly ? 1 : 0) + (OffPaths ? 2 : 0) + WorldBuilder.RecordsVersion * 5;
            key = key * 31 + (byArea ? 1 : 0) + perHundred.GetHashCode() * 7;
            return key;
        }
    }

    internal int PreviewErases => previewDoomed.Count;
    internal int PreviewAllowed => previewYes.Count;
    internal int PreviewRefused => previewNo.Count;

    internal void UpdatePreview(Vector3 point, bool erase)
    {
        // Worked out again when anything it shows may have changed: the palette or its rules, the filters, which folders an
        // erase reaches, the scene (an undo, objects moved or deleted: previewAt is reset then), or the brush moved on (an
        // erase's rings by a twentieth of the radius; the dots, on a grid fixed in the world, by half a step).
        float step = Mathf.Max(0.25f, radius / 5.5f);
        float moved = erase ? radius * 0.05f : step * 0.5f;
        int key = PreviewKey();
        if (!float.IsNaN(previewAt.x) && erase == previewErase && Mathf.Approximately(radius, previewRadius) && key == previewKey
            && (point - previewAt).sqrMagnitude < moved * moved)
        {
            return;
        }

        previewKey = key;
        previewAt = point;
        previewRadius = radius;
        previewErase = erase;
        previewYes.Clear();
        previewNo.Clear();
        previewDoomed.Clear();
        Transform folder = Folder(palette, false);
        Transform root = Root(false); // there before this palette's folder is (a first dab makes it)
        previewHere = CountWithin(folder, point, radius);
        if (erase)
        {
            System.Func<Vector3, bool> erasing = EraseAccept();
            foreach (Transform each in EraseFolders(folder, root))
            {
                foreach (Transform child in each)
                {
                    Vector3 at = child.position;
                    if (previewDoomed.Count < MostPreviewMarks && new Vector2(at.x - point.x, at.z - point.z).sqrMagnitude < radius * radius
                        && (erasing == null || erasing(at)))
                    {
                        previewDoomed.Add(child);
                    }
                }
            }

            return;
        }

        System.Func<Vector3, bool> accept = PaintAccept();
        if (accept == null)
        {
            return; // no filters: everywhere in the circle may take one, no dots needed
        }

        // About 100 samples across the circle, whatever its size, on a grid fixed in the world (the dots don't swim as it moves).
        float x0 = Mathf.Ceil((point.x - radius) / step) * step, z0 = Mathf.Ceil((point.z - radius) / step) * step;
        for (float z = z0; z <= point.z + radius; z += step)
        {
            for (float x = x0; x <= point.x + radius; x += step)
            {
                float dx = x - point.x, dz = z - point.z;
                if (dx * dx + dz * dz > radius * radius) continue;
                if (!GroundPlacement.TryGround(new Vector3(x, point.y, z), out Vector3 ground, out _, root)) continue;
                (accept(ground) ? previewYes : previewNo).Add(ground);
            }
        }

        if (previewNo.Count == 0 && !BrushFilter.On && (palette == null || palette.rules == null || !palette.rules.on))
        {
            previewYes.Clear(); // only Paint on, and it refuses nothing here: no dots needed
        }
    }

    private void DrawPreview(Vector3 point)
    {
        Color was = Handles.color;
        foreach (Transform doomed in previewDoomed)
        {
            if (doomed == null) continue;
            Handles.color = new Color(1f, 0.35f, 0.25f, 0.95f);
            Handles.DrawWireDisc(doomed.position, Vector3.up, Mathf.Max(0.3f, HandleUtility.GetHandleSize(doomed.position) * 0.08f), 2f);
        }

        void Dots(List<Vector3> points, Color colour)
        {
            Handles.color = colour;
            foreach (Vector3 p in points)
            {
                Handles.DrawSolidDisc(p + Vector3.up * 0.05f, Vector3.up, HandleUtility.GetHandleSize(p) * 0.025f);
            }
        }

        Dots(previewYes, new Color(0.45f, 1f, 0.5f, 0.85f));
        Dots(previewNo, new Color(1f, 0.3f, 0.25f, 0.85f));
        Handles.color = was;

        string text = previewErase
            ? $"Erase: {previewDoomed.Count}{(previewDoomed.Count >= MostPreviewMarks ? "+" : "")}"
            : byArea ? $"{palette.name}: {previewHere} of {Mathf.RoundToInt(FillExact(perHundred, radius, palette.spacing))}" : $"{palette.name}: {previewHere} here";
        if (!previewErase && previewYes.Count + previewNo.Count > 0 && previewYes.Count == 0)
        {
            text += " (the filters allow none here)";
        }

        if (!previewErase)
        {
            text += byArea ? $"  ·  {radius:0.#} m, {perHundred:0.#} per 100 m²" : $"  ·  {radius:0.#} m, {density} tries";
        }

        Handles.Label(point + Vector3.up * 0.5f, text, EditorStyles.whiteMiniLabel);
    }

    private static bool MouseGround(Vector2 mouse, out Vector3 point, out Vector3 normal)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
        foreach (RaycastHit hit in Physics.RaycastAll(ray, 5000f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            if (hit.collider is TerrainCollider || !SceneFolders.IsUnder(hit.transform, RootName))
            {
                point = hit.point;
                normal = hit.normal;
                return true;
            }
        }

        point = Vector3.zero;
        normal = Vector3.up;
        return false;
    }

    /// <summary>The scene folder painted objects of <paramref name="palette"/> go under.</summary>
    public static Transform Folder(ScatterPalette palette, bool create)
    {
        Transform root = Root(create);
        if (root == null)
        {
            return null;
        }

        Transform folder = root.Find(palette.name);
        if (folder == null && create)
        {
            folder = new GameObject(palette.name).transform;
            Undo.RegisterCreatedObjectUndo(folder.gameObject, "Scatter Paint");
            Undo.SetTransformParent(folder, root, "Scatter Paint");
        }

        return folder;
    }

    /// <summary>"Level Scatter" in the active scene, else in another loaded one, hidden or not, at the root or in a scene
    /// folder (as Place finds its folder); a new one is made in the active scene. GameObject.Find saw only an active one in any loaded scene: hiding it to look at the ground made a second
    /// root on the next dab, whose spacing, erase and preview missed everything painted before.</summary>
    internal static Transform Root(bool create)
    {
        Scene scene = SceneManager.GetActiveScene();
        GameObject root = SceneFolders.Find(scene, RootName);
        for (int i = 0; root == null && i < SceneManager.sceneCount; i++)
        {
            Scene loaded = SceneManager.GetSceneAt(i);
            if (loaded.isLoaded) root = SceneFolders.Find(loaded, RootName); // the Haven open beside another, active scene
        }

        if (root == null && create)
        {
            root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, "Scatter Paint");
            SceneFolders.Place(root);
        }

        return root != null ? root.transform : null;
    }

    /// <summary>Places up to <paramref name="tries"/> objects at random points in the circle, keeping the palette's
    /// spacing from everything already in <paramref name="folder"/> (undoable). Returns what was placed.</summary>
    public static List<GameObject> Paint(ScatterPalette palette, Vector3 centre, float radius, int tries, Transform folder, System.Random random,
                                         System.Func<Vector3, bool> accept = null, System.Func<ScatterPalette.Entry, bool> allowed = null,
                                         int most = int.MaxValue)
    {
        var placed = new List<GameObject>();
        var taken = new List<Vector3>();
        float reach = (radius + palette.spacing) * (radius + palette.spacing);
        foreach (Transform child in folder)
        {
            Vector3 at = child.position;
            if (new Vector2(at.x - centre.x, at.z - centre.z).sqrMagnitude <= reach)
            {
                taken.Add(at); // only those near enough to matter: the folder holds the whole scene's
            }
        }

        int crowded = 0;
        for (int i = 0; i < tries && placed.Count < most; i++)
        {
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            float distance = Mathf.Sqrt((float)random.NextDouble()) * radius;
            Vector3 point = centre + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
            if (taken.Any(t => new Vector2(t.x - point.x, t.z - point.z).sqrMagnitude < palette.spacing * palette.spacing))
            {
                if (most != int.MaxValue && ++crowded >= 30)
                {
                    break; // filling and the brush is full
                }

                continue;
            }

            crowded = 0;

            ScatterPalette.Entry entry = palette.Pick(random, allowed);
            // Rays pass through what was scattered (Level Scatter), not through everything beside it in a scene folder (the
            // Haven's "04 World" holds its buildings: a tree went under a roof).
            Transform scattered = folder.parent != null ? folder.parent : folder;
            if (entry == null || !GroundPlacement.TryGround(point, out Vector3 ground, out Vector3 normal, scattered)
                || (accept != null && !accept(ground)))
            {
                continue; // no ground there, or the brush's filters (slope, height, water, layer) say no
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(entry.prefab, folder.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(instance, "Scatter Paint");
            instance.transform.SetParent(folder, true);
            float yaw = entry.randomYaw ? (float)random.NextDouble() * 360f : 0f;
            Quaternion tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, normal), entry.alignToSlope);
            float scale = Mathf.Lerp(entry.scale.x, entry.scale.y, (float)random.NextDouble());
            instance.transform.SetPositionAndRotation(ground, tilt * Quaternion.Euler(0f, yaw, 0f));
            instance.transform.localScale = entry.prefab.transform.localScale * scale;
            instance.transform.position = ground + Vector3.up * (GroundPlacement.BottomOffset(instance) - entry.sink);
            taken.Add(ground);
            placed.Add(instance);
        }

        return placed;
    }

    /// <summary>How many a brush of this radius holds once filled to <paramref name="perHundred"/> per 100 m².</summary>
    public static int FillTarget(float perHundred, float radius) => Mathf.RoundToInt(perHundred * Mathf.PI * radius * radius / 100f);

    /// <summary>How many a dab fills the circle to: the density asked for, never more than the spacing can hold (random
    /// packing stops near 0.7 / spacing²).</summary>
    internal static float FillExact(float perHundred, float radius, float spacing)
    {
        float area = Mathf.PI * radius * radius;
        return Mathf.Min(perHundred * area / 100f, 0.7f * area / Mathf.Max(0.01f, spacing * spacing));
    }

    /// <summary>The folder's objects inside the circle (on the ground plane).</summary>
    public static int CountWithin(Transform folder, Vector3 centre, float radius) =>
        folder == null ? 0 : folder.Cast<Transform>().Count(t => new Vector2(t.position.x - centre.x, t.position.z - centre.z).sqrMagnitude < radius * radius);

    /// <summary>Removes this palette's painted objects inside the circle (undoable); returns how many.</summary>
    public static int Erase(Transform folder, ScatterPalette palette, Vector3 centre, float radius, System.Func<Vector3, bool> accept = null)
    {
        if (folder == null)
        {
            return 0;
        }

        List<GameObject> doomed = folder.Cast<Transform>()
            .Where(t => new Vector2(t.position.x - centre.x, t.position.z - centre.z).sqrMagnitude < radius * radius)
            .Where(t => accept == null || accept(t.position))
            .Select(t => t.gameObject).ToList();
        foreach (GameObject go in doomed)
        {
            Undo.DestroyObjectImmediate(go);
        }

        return doomed.Count;
    }

    private static float PrefabFootprint(GameObject prefab)
    {
        Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return 1f;
        Bounds b = renderers[0].bounds;
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        return Mathf.Max(b.size.x, b.size.z);
    }

    // ---------------------------------------------------------------- default palettes

    [MenuItem("Safe Haven/Setup/World/Create Default Scatter Palettes", false, 200)]
    private static void CreateDefaultsMenu() => Debug.Log($"Level: {EnsureDefaultPalettes()} scatter palette(s) created in {PaletteFolder}.");

    /// <summary>Forest trees, rocks and logs, wood and stone nodes and forage, from the project's own prefabs. Existing
    /// palettes are kept. Returns how many were created.</summary>
    public static int EnsureDefaultPalettes()
    {
        Directory.CreateDirectory(PaletteFolder);
        // The art the game spawns (2026-12-10: these had the first low-poly forest and a generated oak).
        const string trees = "Assets/_Project/Art/Vegetation/Misty Woods/Trees/";
        const string wood = "Assets/_Project/Art/Vegetation/Misty Woods/Rocks and Logs/";
        const string rocks = "Assets/_Project/Art/Vegetation/Safe Haven/Rocks/";
        const string nodes = "Assets/_Project/Prefabs/Resources/";
        int created = 0;
        created += Palette("Forest Trees", 4f, (trees + "Cedar A.prefab", 1f, 0.05f), (trees + "Cedar B.prefab", 1f, 0.05f),
                           (trees + "Cedar C.prefab", 0.8f, 0.05f), (trees + "Cedar D.prefab", 0.8f, 0.05f), (trees + "Cedar Tall A.prefab", 0.7f, 0.05f),
                           (trees + "Cedar Tall B.prefab", 0.7f, 0.05f), (trees + "Cedar Slender.prefab", 1f, 0.05f), (trees + "Cedar Spire.prefab", 0.7f, 0.05f),
                           (trees + "Dead Cedar.prefab", 0.25f, 0.05f), (trees + "Cedar Giant A.prefab", 0.15f, 0.05f));
        created += Palette("Rocks and Logs", 3f, (rocks + "Lake Boulder A.prefab", 1f, 0.6f), (rocks + "Lake Boulder B.prefab", 1f, 0.6f),
                           (rocks + "Lake Boulder C.prefab", 0.8f, 0.6f), (rocks + "Lake Boulder D.prefab", 0.8f, 0.6f),
                           (rocks + "Haven Mossy Boulder.prefab", 0.6f, 0.6f), (wood + "Fallen Cedar A.prefab", 0.3f, 0.95f),
                           (wood + "Fallen Cedar B.prefab", 0.3f, 0.95f), (wood + "Mossy Log.prefab", 0.4f, 0.95f), (wood + "Rotten Log A.prefab", 0.4f, 0.95f));
        created += Palette("Wood and Stone Nodes", 5f, (nodes + "OakWoodNode.prefab", 1f, 0.1f), (nodes + "GreyStoneNode.prefab", 1f, 0.4f),
                           (nodes + "HardwoodNode.prefab", 0.3f, 0.1f), (nodes + "GraniteNode.prefab", 0.3f, 0.4f));
        created += Palette("Forage", 3f, (nodes + "BerriesNode.prefab", 1f, 0.3f), (nodes + "HealingHerbNode.prefab", 0.6f, 0.3f),
                           (nodes + "FlaxNode.prefab", 0.6f, 0.3f), (nodes + "NettleFiberNode.prefab", 0.6f, 0.3f));
        if (created > 0)
        {
            AssetDatabase.SaveAssets();
        }

        return created;
    }

    private static int Palette(string name, float spacing, params (string Path, float Weight, float Align)[] prefabs)
    {
        string path = $"{PaletteFolder}/{name}.asset";
        if (AssetDatabase.LoadAssetAtPath<ScatterPalette>(path) != null)
        {
            return 0;
        }

        var palette = CreateInstance<ScatterPalette>();
        palette.spacing = spacing;
        foreach (var (prefabPath, weight, align) in prefabs)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab != null)
            {
                palette.entries.Add(new ScatterPalette.Entry { prefab = prefab, weight = weight, alignToSlope = align });
            }
        }

        if (palette.entries.Count == 0)
        {
            Object.DestroyImmediate(palette);
            return 0;
        }

        AssetDatabase.CreateAsset(palette, path);
        return 1;
    }
}
