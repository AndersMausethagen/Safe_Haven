using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// World: Select (World Tools research item 5, after Unreal's Foliage Select / Lasso / Reapply / Replace and Prefab World
/// Builder's Selection and Replacer): fix painted and placed props where they stand instead of erasing and repainting.
/// <list type="bullet">
/// <item>Drag a brush over them to select (Shift + drag deselects; Shift + wheel or [ ] resize the brush). "Only one kind"
/// keeps the brush to the kind of the first one it touches.</item>
/// <item>Only world props: what the placer put down (Level Props, a raid map's Props) and what the Scatter and Biome
/// Brushes painted (Level Scatter); the terrain, buildings and the World Builder's own objects are never touched.</item>
/// <item>The selection is Unity's own, so the Inspector, the Delete key and the Move tool work on it too.</item>
/// <item>Then: Reapply the Place settings (a new turn, size, lean, sink, slope), Replace with another prefab (or its
/// looks), Drop to the ground, Thin out a share, Delete; or select all of the same kinds, or the floating ones. Each is one
/// Undo step.</item>
/// </list>
/// </summary>
public static class WorldSelect
{
    public static float Radius = 4f;
    public static bool OneKind;
    public static float ThinShare = 0.3f;
    public static GameObject ReplaceWith;

    // Reapply changes only what is ticked (Unreal's per-property Reapply): a hand-turned cliff face keeps its turn.
    public static bool ReapplySize = true;
    public static bool ReapplyTurn;
    public static bool ReapplyLean = true;
    public static bool ReapplyGround = true;

    /// <summary>Above this many, the selection is the tool's own only (drawn in the Scene view), not Unity's: the
    /// Inspector editing thousands of objects at once stalls the Editor.</summary>
    public const int MostInUnitySelection = 300;

    private static readonly HashSet<GameObject> picked = new HashSet<GameObject>();
    private static bool pushing;

    private static GameObject kind;              // "Only one kind": the source prefab of the first one brushed
    private static readonly List<GameObject> candidates = new List<GameObject>();
    private static bool candidatesStale = true;
    private static bool stroking;
    private static bool strokeRemoves;
    private static readonly System.Random random = new System.Random();

    static WorldSelect()
    {
        EditorApplication.hierarchyChanged += () => candidatesStale = true;
        // Picked in the Hierarchy or the Scene view by other means: the tool's selection follows (only world props).
        Selection.selectionChanged += () =>
        {
            if (!pushing && WorldMode.IsActive<SelectTool>() && Selection.objects.Length <= MostInUnitySelection)
            {
                var props = new HashSet<GameObject>(Candidates());
                picked.Clear();
                picked.UnionWith(Selection.gameObjects.Where(props.Contains));
            }
        };
    }

    /// <summary>Makes these the selection: the tool's own, and Unity's too while there are few enough.</summary>
    public static void Pick(IEnumerable<GameObject> props)
    {
        picked.Clear();
        picked.UnionWith(props.Where(p => p != null));
        pushing = true;
        try
        {
            Selection.objects = picked.Count <= MostInUnitySelection ? picked.ToArray<Object>() : new Object[0];
        }
        finally
        {
            pushing = false;
        }
    }

    /// <summary>The world props of the scene: the children of the placer's props folder and of each Level Scatter palette
    /// folder (what the tools put there).</summary>
    public static List<GameObject> Props(Scene scene)
    {
        var found = new List<GameObject>();
        Transform placed = PrefabPlacer.PropsFolder(scene);
        if (placed != null)
        {
            found.AddRange(placed.Cast<Transform>().Select(t => t.gameObject));
        }

        GameObject scatter = SceneFolders.Find(scene, ScatterBrush.RootName);
        if (scatter != null)
        {
            foreach (Transform palette in scatter.transform)
            {
                found.AddRange(palette.Cast<Transform>().Select(t => t.gameObject));
            }
        }

        return found;
    }

    private static List<GameObject> Candidates()
    {
        if (candidatesStale)
        {
            candidates.Clear();
            candidates.AddRange(Props(SceneManager.GetActiveScene()));
            candidatesStale = false;
        }

        candidates.RemoveAll(c => c == null);
        return candidates;
    }

    /// <summary>The prefab a prop was made from (itself when it is no prefab instance).</summary>
    public static Object KindOf(GameObject go) => PrefabUtility.GetCorrespondingObjectFromSource(go) ?? (Object)go;

    /// <summary>The props inside the circle (on the ground plane), of <paramref name="only"/>'s kind when given.</summary>
    public static List<GameObject> InCircle(IEnumerable<GameObject> props, Vector3 centre, float radius, Object only = null)
    {
        float r2 = radius * radius;
        return props.Where(p => p != null)
            .Where(p => new Vector2(p.transform.position.x - centre.x, p.transform.position.z - centre.z).sqrMagnitude <= r2)
            .Where(p => only == null || KindOf(p) == only)
            .ToList();
    }

    // ------------------------------------------------------------------ the brush (World: Select's Scene view GUI)

    internal static void OnSceneGui(SceneView view)
    {
        Event e = Event.current;
        int control = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(control);
        }

        if (e.type == EventType.ScrollWheel && e.shift && !e.control && !e.alt)
        {
            float delta = e.delta.y != 0f ? e.delta.y : e.delta.x;
            if (delta != 0f)
            {
                Radius = ScatterBrush.Resize(Radius, -delta, 0.5f);
                e.Use();
            }
        }

        // The release first, before anything that may return (let go over the sky): otherwise the Scene view keeps
        // holding the mouse.
        if (e.GetTypeForControl(control) == EventType.MouseUp && stroking && GUIUtility.hotControl == control)
        {
            stroking = false;
            GUIUtility.hotControl = 0;
            e.Use();
            return;
        }

        DrawSelected();
        if (!Ground(e.mousePosition, out Vector3 point, out Vector3 normal))
        {
            return;
        }

        bool removing = stroking ? strokeRemoves : e.shift;
        Handles.color = removing ? new Color(1f, 0.45f, 0.35f, 0.9f) : new Color(0.45f, 0.75f, 1f, 0.9f);
        Handles.DrawWireDisc(point, normal, Radius);
        string label = removing ? "Deselect" : OneKind && kind != null ? "Select: " + kind.name : "Select";
        Handles.Label(point + Vector3.up * 0.5f, $"{label}  ·  {Selected().Count} selected", EditorStyles.whiteMiniLabel);

        EventType type = e.GetTypeForControl(control);
        if (type == EventType.MouseDown && e.button == 0 && !e.alt)
        {
            GUIUtility.hotControl = control;
            stroking = true;
            strokeRemoves = e.shift;
            if (!strokeRemoves && !e.control)
            {
                kind = null; // a new stroke without Ctrl starts a new selection's kind
            }

            Brush(point, strokeRemoves);
            e.Use();
        }
        else if (type == EventType.MouseDrag && stroking && GUIUtility.hotControl == control)
        {
            Brush(point, strokeRemoves);
            e.Use();
        }

        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag)
        {
            view.Repaint();
        }
    }

    private static void Brush(Vector3 point, bool remove)
    {
        List<GameObject> props = Candidates();
        if (OneKind && kind == null && !remove)
        {
            GameObject first = InCircle(props, point, Radius).OrderBy(p => (p.transform.position - point).sqrMagnitude).FirstOrDefault();
            kind = first != null ? KindOf(first) as GameObject ?? first : null;
        }

        List<GameObject> touched = InCircle(props, point, Radius, OneKind ? KindOf(kind) : null);
        if (touched.Count == 0)
        {
            return;
        }

        var selected = new HashSet<GameObject>(Selected());
        int before = selected.Count;
        if (remove)
        {
            selected.ExceptWith(touched);
        }
        else
        {
            selected.UnionWith(touched);
        }

        if (selected.Count != before)
        {
            Pick(selected);
        }
    }

    private static void DrawSelected()
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        Handles.color = new Color(1f, 0.85f, 0.3f, 0.9f);
        foreach (GameObject go in picked)
        {
            if (go == null)
            {
                continue;
            }

            Vector3 at = go.transform.position;
            Handles.DrawWireDisc(at, Vector3.up, Mathf.Max(0.3f, HandleUtility.GetHandleSize(at) * 0.08f));
        }
    }

    private static bool Ground(Vector2 mouse, out Vector3 point, out Vector3 normal)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
        foreach (RaycastHit hit in Physics.RaycastAll(ray, 5000f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            if (hit.collider is TerrainCollider || !Candidates().Contains(SceneFolders.TopOf(hit.transform).gameObject))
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

    internal static bool OnKey(KeyCode key, bool shift)
    {
        switch (key)
        {
            case KeyCode.Escape:
                WorldMode.Leave<SelectTool>();
                return true;
            case KeyCode.LeftBracket:
            case KeyCode.RightBracket:
                Radius = ScatterBrush.Resize(Radius, key == KeyCode.RightBracket ? 1f : -1f, 0.5f);
                return true;
        }

        return false;
    }

    // ------------------------------------------------------------------ what can be done with them (also used by tests)

    /// <summary>The selected world props.</summary>
    public static List<GameObject> Selected()
    {
        picked.RemoveWhere(p => p == null);
        return picked.ToList();
    }

    /// <summary>Every world prop of the same kinds as these.</summary>
    public static List<GameObject> AllLike(IEnumerable<GameObject> these, IEnumerable<GameObject> props)
    {
        var kinds = new HashSet<Object>(these.Select(KindOf));
        return props.Where(p => p != null && kinds.Contains(KindOf(p))).ToList();
    }

    /// <summary>Unreal's "Select Invalid": props floating more than <paramref name="tolerance"/> metres above the ground
    /// (a terrain edit or a World Builder rebuild left them in the air), or with no ground under them at all.</summary>
    public static List<GameObject> Invalid(IEnumerable<GameObject> props, float tolerance = 0.15f) =>
        props.Where(p => p != null && (!GroundPlacement.TryGround(p.transform.position, out _, out _, p.transform)
                                       || GroundPlacement.TryRestingGap(p.transform, out float gap) && gap > tolerance)).ToList();

    /// <summary>A new size, turn and lean from the Place settings (each only when ticked), then set down on the ground
    /// with its sink and slope (when Ground is ticked).</summary>
    public static void Reapply(IEnumerable<GameObject> props)
    {
        GroundStick.Suspend();
        Undo.IncrementCurrentGroup();
        foreach (GameObject prop in props.Where(p => p != null))
        {
            Transform t = prop.transform;
            Undo.RecordObject(t, "Reapply");
            var source = KindOf(prop) as GameObject;
            Vector3 baseScale = source != null ? source.transform.localScale : Vector3.one;
            Vector2 range = PlacementSettings.ScaleRange;
            float size = Mathf.Lerp(range.x, range.y, (float)random.NextDouble());
            float yaw = ReapplyTurn && PlacementSettings.RandomTurn ? (float)random.NextDouble() * 360f : t.eulerAngles.y;
            if (ReapplyTurn || ReapplyLean)
            {
                float tilt = PlacementSettings.RandomTilt;
                Quaternion lean = tilt > 0f ? Quaternion.Euler(Lerp(-tilt, tilt), 0f, Lerp(-tilt, tilt)) : Quaternion.identity;
                Quaternion slope = Quaternion.identity;
                if (PlacementSettings.AlignToSlope && GroundPlacement.TryGround(t.position, out _, out Vector3 normal, t))
                {
                    slope = Quaternion.FromToRotation(Vector3.up, normal);
                }

                // Without Lean ticked the turn changes and the piece stands as it did (no new lean or slope).
                Quaternion keepLean = Quaternion.Inverse(Quaternion.Euler(0f, t.eulerAngles.y, 0f)) * t.rotation;
                t.rotation = ReapplyLean ? slope * Quaternion.Euler(0f, yaw, 0f) * lean : Quaternion.Euler(0f, yaw, 0f) * keepLean;
            }

            if (ReapplySize)
            {
                t.localScale = Divide(baseScale * size, t.parent);
            }

            if (ReapplyGround)
            {
                GroundPlacement.Drop(t, false, PlacementSettings.Sink);
            }
        }

        Undo.SetCurrentGroupName("Reapply placement");
    }

    /// <summary>Each replaced by <paramref name="with"/> (a random one of its looks when it has several): same place, turn
    /// and size relative to its prefab, set on the ground. Returns the new ones.</summary>
    public static List<GameObject> Replace(IEnumerable<GameObject> props, IReadOnlyList<GameObject> with)
    {
        var made = new List<GameObject>();
        if (with == null || with.Count == 0)
        {
            return made;
        }

        GroundStick.Suspend();
        Undo.IncrementCurrentGroup();
        bool saveable = false;
        foreach (GameObject old in props.Where(p => p != null).ToList())
        {
            GameObject look = with[random.Next(with.Count)];
            var source = KindOf(old) as GameObject;
            Vector3 oldBase = source != null ? source.transform.localScale : Vector3.one;
            float size = old.transform.lossyScale.x / Mathf.Max(1e-4f, oldBase.x);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(look, old.scene);
            Undo.RegisterCreatedObjectUndo(instance, "Replace");
            instance.transform.SetParent(old.transform.parent, false);
            instance.transform.SetSiblingIndex(old.transform.GetSiblingIndex());
            instance.transform.SetPositionAndRotation(old.transform.position, old.transform.rotation);
            instance.transform.localScale = Divide(look.transform.localScale * size, instance.transform.parent);
            GroundPlacement.Drop(instance.transform, false, PlacementSettings.Sink);
            saveable |= instance.GetComponentInChildren<SaveableEntity>(true) != null;
            Undo.DestroyObjectImmediate(old);
            made.Add(instance);
        }

        if (saveable && made.Count > 0)
        {
            SaveableEntityTools.AssignSceneIds(made[0].scene); // replaced resource nodes get save ids of their own
        }

        Undo.SetCurrentGroupName($"Replace with {with[0].name}");
        return made;
    }

    /// <summary>Each set down on the ground (keeping its turn; tilted with the slope when Align to slope is on).</summary>
    public static void Drop(IEnumerable<GameObject> props)
    {
        GroundStick.Suspend();
        Undo.IncrementCurrentGroup();
        foreach (GameObject prop in props.Where(p => p != null))
        {
            GroundPlacement.Drop(prop.transform, PlacementSettings.AlignToSlope, PlacementSettings.Sink);
        }

        Undo.SetCurrentGroupName("Drop to ground");
    }

    /// <summary>Removes about <paramref name="share"/> of them, picked at random; returns the ones left.</summary>
    public static List<GameObject> Thin(IEnumerable<GameObject> props, float share, System.Random by = null)
    {
        by ??= random;
        List<GameObject> all = props.Where(p => p != null).ToList();
        int remove = Mathf.RoundToInt(all.Count * Mathf.Clamp01(share));
        List<GameObject> doomed = all.OrderBy(_ => by.Next()).Take(remove).ToList();
        Undo.IncrementCurrentGroup();
        foreach (GameObject go in doomed)
        {
            Undo.DestroyObjectImmediate(go);
        }

        Undo.SetCurrentGroupName($"Thin out {doomed.Count}");
        return all.Except(doomed).ToList();
    }

    public static void Delete(IEnumerable<GameObject> props)
    {
        Undo.IncrementCurrentGroup();
        foreach (GameObject go in props.Where(p => p != null).ToList())
        {
            Undo.DestroyObjectImmediate(go);
        }

        Undo.SetCurrentGroupName("Delete props");
    }

    private static float Lerp(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

    private static Vector3 Divide(Vector3 world, Transform parent)
    {
        if (parent == null)
        {
            return world;
        }

        Vector3 p = parent.lossyScale;
        return new Vector3(world.x / p.x, world.y / p.y, world.z / p.z);
    }

    // ------------------------------------------------------------------ the World tool panel

    public static void DrawQuickSettings()
    {
        List<GameObject> selected = Selected();
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label(selected.Count > MostInUnitySelection ? $"{selected.Count} selected (too many for the Inspector)" : $"{selected.Count} prop(s) selected", EditorStyles.boldLabel);
            if (GUILayout.Button(new GUIContent("Done", "Esc"), GUILayout.Width(44f)))
            {
                WorldMode.Leave<SelectTool>();
                return;
            }
        }

        Radius = EditorGUILayout.Slider(new GUIContent("Radius", "[ ]  or  Shift + wheel"), Radius, 0.5f, 40f);
        OneKind = EditorGUILayout.ToggleLeft(new GUIContent("Only one kind", "The brush keeps to the kind of the first prop it touches (hold Ctrl when starting a stroke to keep the kind from before)"), OneKind);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("All like these", "Every prop of the same kinds as the selected ones")))
            {
                Pick(AllLike(selected, Candidates()));
            }

            if (GUILayout.Button(new GUIContent("Invalid", "Props left floating (after a terrain edit or a rebuild) or with no ground under them: Unreal's Select Invalid. Then Drop or Delete")))
            {
                Pick(Invalid(Candidates()));
            }

            if (GUILayout.Button("None"))
            {
                Pick(new GameObject[0]);
            }
        }

        using (new EditorGUI.DisabledScope(selected.Count == 0))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                ReapplySize = GUILayout.Toggle(ReapplySize, new GUIContent("Size", "Reapply: a new random size (Place settings › Size)"), EditorStyles.miniButtonLeft);
                ReapplyTurn = GUILayout.Toggle(ReapplyTurn, new GUIContent("Turn", "Reapply: a new random turn (off keeps hand-turned cliff faces as they are)"), EditorStyles.miniButtonMid);
                ReapplyLean = GUILayout.Toggle(ReapplyLean, new GUIContent("Lean", "Reapply: a new random tilt, and Align to slope"), EditorStyles.miniButtonMid);
                ReapplyGround = GUILayout.Toggle(ReapplyGround, new GUIContent("Ground", "Reapply: set down on the ground with the Place settings' Sink"), EditorStyles.miniButtonRight);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Reapply", "What is ticked above, from the Place settings")))
                {
                    Reapply(selected);
                }

                if (GUILayout.Button(new GUIContent("Drop", "Set them down on the ground")))
                {
                    Drop(selected);
                }

                if (GUILayout.Button(new GUIContent("Delete", "Remove them (Undo brings them back)")))
                {
                    Delete(selected);
                    Pick(new GameObject[0]);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                ThinShare = EditorGUILayout.Slider(ThinShare, 0.05f, 0.95f);
                if (GUILayout.Button(new GUIContent("Thin out", "Remove this share of them at random"), GUILayout.Width(70f)))
                {
                    Pick(Thin(selected, ThinShare));
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                ReplaceWith = (GameObject)EditorGUILayout.ObjectField(ReplaceWith ?? PrefabPlacer.Active, typeof(GameObject), false);
                using (new EditorGUI.DisabledScope(ReplaceWith == null && PrefabPlacer.Active == null))
                {
                    if (GUILayout.Button(new GUIContent("Replace", "With this prefab (or its looks, for a rock with several); the last picked Place tile by default"), GUILayout.Width(70f)))
                    {
                        Pick(Replace(selected, LooksOf(ReplaceWith ?? PrefabPlacer.Active)));
                    }
                }
            }
        }

        EditorGUILayout.LabelField("Drag: select · Shift + drag: deselect · Esc: done", EditorStyles.miniLabel);
    }

    /// <summary>The looks of a catalogue entry (Shard Rock A to K), or just the prefab.</summary>
    public static IReadOnlyList<GameObject> LooksOf(GameObject prefab)
    {
        if (prefab == null)
        {
            return new List<GameObject>();
        }

        PrefabCatalog.Entry entry = PrefabCatalog.All.FirstOrDefault(e => e.Prefab == prefab || e.Looks.Contains(prefab));
        return entry != null && entry.Looks.Count > 0 ? entry.Looks : new List<GameObject> { prefab };
    }
}

[EditorTool("World: Select")]
public sealed class SelectTool : EditorTool
{
    public override GUIContent toolbarIcon => EditorGUIUtility.TrIconContent("d_Selectable Icon", "World: Select (brush over placed and painted props, then Reapply, Replace, Thin...)");

    public override void OnActivated()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            WorldMode.LeaveIfIdle<SelectTool>(false);
            return;
        }

        SceneKeys.Listen(WorldSelect.OnKey);
        WorldSelect.Pick(WorldSelect.Props(UnityEngine.SceneManagement.SceneManager.GetActiveScene()).Intersect(Selection.gameObjects));
    }

    public override void OnWillBeDeactivated() => SceneKeys.Release(WorldSelect.OnKey);

    public override void OnToolGUI(EditorWindow window)
    {
        if (window is SceneView view)
        {
            SceneKeys.Hook();
            WorldSelect.OnSceneGui(view);
        }
    }
}
