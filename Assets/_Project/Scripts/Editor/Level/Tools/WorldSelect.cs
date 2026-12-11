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

    /// <summary>The objects of World Builder features with Stable Spots on (their trees, rubble, bank stones) can be
    /// selected too; what is done to them is kept through rebuilds (FeatureEdits).</summary>
    public static bool IncludeWorldBuilder = true;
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
    private static readonly HashSet<GameObject> pushed = new HashSet<GameObject>(); // what the tool last gave Unity's selection

    private static Object kind;                  // "Only one kind": the source prefab of the first one brushed
    private static readonly List<GameObject> candidates = new List<GameObject>();
    private static readonly HashSet<GameObject> candidateSet = new HashSet<GameObject>();
    private static bool candidatesStale = true;
    private static bool pressed;
    private static bool stroking;                // pressed and dragged past a few pixels: brushing
    private static bool strokeRemoves;
    private static Vector2 pressedAt;
    private static readonly System.Random random = new System.Random();

    static WorldSelect()
    {
        EditorApplication.hierarchyChanged += () => candidatesStale = true;
        EditorApplication.projectChanged += palettes.Clear; // a palette made or renamed
        // Picked in the Hierarchy or the Scene view by other means: the tool's selection follows (only world props). Not
        // when the change is the tool's own (Unity reports it a frame later), and never emptied while the tool holds more
        // than Unity's selection shows.
        Selection.selectionChanged += () =>
        {
            if (!WorldMode.IsActive<SelectTool>() || pushed.SetEquals(Selection.gameObjects))
            {
                return;
            }

            if (Selection.objects.Length <= MostInUnitySelection)
            {
                picked.Clear();
                picked.UnionWith(Selection.gameObjects.Where(CandidateSet().Contains));
                pushed.Clear();
                pushed.UnionWith(Selection.gameObjects);
            }
        };
    }

    /// <summary>Makes these the selection: the tool's own, and Unity's too while there are few enough.</summary>
    public static void Pick(IEnumerable<GameObject> props)
    {
        picked.Clear();
        picked.UnionWith(props.Where(p => p != null));
        PushToUnity();
    }

    private static void PushToUnity()
    {
        pushed.Clear();
        if (picked.Count <= MostInUnitySelection)
        {
            pushed.UnionWith(picked);
        }

        Selection.objects = pushed.ToArray<Object>();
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
            if (IncludeWorldBuilder)
            {
                candidates.AddRange(FeatureEdits.Editable(SceneManager.GetActiveScene()));
            }
            candidateSet.Clear();
            candidateSet.UnionWith(candidates);
            candidatesStale = false;
        }

        candidates.RemoveAll(c => c == null);
        return candidates;
    }

    private static HashSet<GameObject> CandidateSet()
    {
        Candidates();
        return candidateSet;
    }

    /// <summary>The world prop a collider belongs to (null when it is no prop: the ground, a building).</summary>
    private static GameObject PropOf(Transform t)
    {
        HashSet<GameObject> set = CandidateSet();
        for (; t != null; t = t.parent)
        {
            if (set.Contains(t.gameObject))
            {
                return t.gameObject;
            }
        }

        return null;
    }

    /// <summary>The prefab a prop was made from (itself when it is no prefab instance).</summary>
    public static Object KindOf(GameObject go)
    {
        if (go == null)
        {
            return null;
        }

        GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(go);
        return source != null ? source : go; // explicit: ?? would let a destroyed (fake-null) prefab through
    }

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

        // The release first, before anything that may return (let go over the sky), whatever control id it carries:
        // otherwise the Scene view keeps holding the mouse.
        if (e.rawType == EventType.MouseUp && e.button == 0 && pressed)
        {
            if (!stroking)
            {
                Click(e.mousePosition, e.shift, e.control || e.command);
            }

            pressed = stroking = false;
            if (GUIUtility.hotControl == control)
            {
                GUIUtility.hotControl = 0;
            }

            PushToUnity(); // the stroke changed only the tool's own set: Unity's selection (and the Inspector) once, now
            e.Use();
            return;
        }

        DrawSelected();
        if (!Ground(e.mousePosition, out Vector3 point, out Vector3 normal))
        {
            return;
        }

        bool removing = pressed ? strokeRemoves : e.shift;
        Handles.color = removing ? new Color(1f, 0.45f, 0.35f, 0.9f) : new Color(0.45f, 0.75f, 1f, 0.9f);
        Handles.DrawWireDisc(point, normal, Radius);
        string label = removing ? "Deselect" : OneKind && kind != null ? "Select: " + kind.name : "Select";
        Handles.Label(point + Vector3.up * 0.5f, $"{label}  ·  {picked.Count} selected", EditorStyles.whiteMiniLabel);

        EventType type = e.GetTypeForControl(control);
        if (type == EventType.MouseDown && e.button == 0 && !e.alt)
        {
            // A click picks the one prop under the mouse (Ctrl adds, Shift removes); a drag brushes.
            GUIUtility.hotControl = control;
            pressed = true;
            stroking = false;
            pressedAt = e.mousePosition;
            strokeRemoves = e.shift;
            if (!strokeRemoves && !e.control)
            {
                kind = null; // a new stroke without Ctrl starts a new selection's kind
            }

            e.Use();
        }
        else if (type == EventType.MouseDrag && pressed && GUIUtility.hotControl == control)
        {
            if (!stroking && (e.mousePosition - pressedAt).sqrMagnitude > 16f)
            {
                stroking = true;
                if (!strokeRemoves && !e.control)
                {
                    picked.Clear(); // a plain stroke starts a new selection, as a plain click does
                }
            }

            if (stroking)
            {
                Brush(point, strokeRemoves);
            }

            e.Use();
        }

        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag)
        {
            view.Repaint();
        }
    }

    /// <summary>A click: the prop under the mouse becomes the selection (Ctrl: added, Shift: removed); on bare ground, a
    /// plain click clears it.</summary>
    private static void Click(Vector2 mouse, bool remove, bool add)
    {
        GameObject hit = HandleUtility.PickGameObject(mouse, false);
        GameObject prop = hit != null ? PropOf(hit.transform) : null;
        if (remove)
        {
            if (prop != null) picked.Remove(prop);
            return;
        }

        if (!add)
        {
            picked.Clear();
        }

        if (prop != null)
        {
            picked.Add(prop);
        }
    }

    /// <summary>The brush over the ground: the props inside it join the tool's own selection (or leave it).</summary>
    private static void Brush(Vector3 point, bool remove)
    {
        List<GameObject> props = Candidates();
        if (OneKind && kind == null && !remove)
        {
            GameObject first = InCircle(props, point, Radius).OrderBy(p => (p.transform.position - point).sqrMagnitude).FirstOrDefault();
            kind = KindOf(first); // the source prefab once: compared as it is (a variant stays the variant)
            if (kind == null)
            {
                return; // nothing under the brush yet to take the kind from
            }
        }

        List<GameObject> touched = InCircle(props, point, Radius, OneKind ? kind : null);
        if (BrushFilter.On)
        {
            touched.RemoveAll(p => !BrushFilter.Accepts(p.transform.position)); // only where the ground fits the filters
        }
        if (remove)
        {
            picked.ExceptWith(touched);
        }
        else
        {
            picked.UnionWith(touched);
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
            if (hit.collider is TerrainCollider || PropOf(hit.transform) == null) // the brush lies on the ground, not on props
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
        }

        if (WorldKeys.Is(key, WorldKeys.Action.BrushLarger) || WorldKeys.Is(key, WorldKeys.Action.BrushSmaller))
        {
            Radius = ScatterBrush.Resize(Radius, WorldKeys.Is(key, WorldKeys.Action.BrushLarger) ? 1f : -1f, 0.5f);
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

    /// <summary>Every world prop with surfaces wearing one the selected ones wear: what a biome's stone, Mixed or a hand
    /// switch put where (World Tools review 2026-12-09, 9). Props with no other surfaces are left out.</summary>
    public static List<GameObject> AllInSurface(IEnumerable<GameObject> these, IEnumerable<GameObject> props)
    {
        var surfaces = new HashSet<string>(these.Where(p => p != null).Select(PropSurfaces.Current));
        return props.Where(p => p != null && surfaces.Contains(PropSurfaces.Current(p)) && PropSurfaces.Choices(new[] { p }).Length > 1).ToList();
    }

    /// <summary>Unreal's "Select Invalid": props floating more than <paramref name="tolerance"/> metres above the ground
    /// (a terrain edit or a World Builder rebuild left them in the air), buried under it (the ground raised over them),
    /// or with no ground under them at all.</summary>
    public static List<GameObject> Invalid(IEnumerable<GameObject> props, float tolerance = 0.15f) =>
        props.Where(p => p != null && (!GroundPlacement.TryGround(p.transform.position, out _, out _, p.transform)
                                       || GroundPlacement.TryRestingGap(p.transform, out float gap) && gap > tolerance
                                       || Buried(p))).ToList();

    /// <summary>Its whole mesh is below the terrain under it (the terrain itself: a cliff overhang, a ledge or a bridge
    /// over a rock does not bury it).</summary>
    private static bool Buried(GameObject prop)
    {
        Renderer[] renderers = prop.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return false;
        }

        Bounds bounds = renderers[0].bounds;
        foreach (Renderer r in renderers)
        {
            bounds.Encapsulate(r.bounds);
        }

        Terrain terrain = WorldGround.TerrainAt(new Vector2(bounds.center.x, bounds.center.z));
        if (terrain == null)
        {
            return false;
        }

        float ground = terrain.transform.position.y + terrain.SampleHeight(bounds.center);
        return ground > bounds.max.y + 0.05f;
    }

    /// <summary>How a prop was put down, for Reapply: a painted one by its palette's entry (its own size range, turn,
    /// slope and sink, as Unreal re-applies each instance's own Foliage Type); a placed one by the Place settings.</summary>
    internal static (Vector2 Scale, bool RandomTurn, float Align, float Sink) RulesFor(GameObject prop)
    {
        Transform folder = prop.transform.parent;
        if (folder != null && folder.parent != null && folder.parent.name == ScatterBrush.RootName)
        {
            ScatterPalette palette = PaletteNamed(folder.name);
            Object source = KindOf(prop);
            ScatterPalette.Entry entry = palette != null ? palette.entries.FirstOrDefault(e => e.prefab != null && e.prefab == source) : null;
            if (entry != null)
            {
                return (entry.scale, entry.randomYaw, entry.alignToSlope, entry.sink);
            }
        }

        return (PlacementSettings.ScaleRange, PlacementSettings.RandomTurn, PlacementSettings.AlignToSlope ? 1f : 0f, PlacementSettings.Sink);
    }

    private static readonly Dictionary<string, ScatterPalette> palettes = new Dictionary<string, ScatterPalette>();

    private static ScatterPalette PaletteNamed(string name)
    {
        // A miss is remembered too (a "just this" or renamed palette): Reapply over many props searched again for each.
        if (!palettes.TryGetValue(name, out ScatterPalette palette))
        {
            palette = AssetDatabase.FindAssets("t:" + nameof(ScatterPalette))
                .Select(AssetDatabase.GUIDToAssetPath).Where(HavenPrototypeScene.Offered)
                .Select(AssetDatabase.LoadAssetAtPath<ScatterPalette>)
                .FirstOrDefault(p => p != null && p.name == name);
            palettes[name] = palette;
        }

        return palette;
    }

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
            Matrix4x4 before = t.localToWorldMatrix;
            var source = KindOf(prop) as GameObject;
            Vector3 baseScale = source != null ? source.transform.localScale : Vector3.one;
            (Vector2 range, bool randomTurn, float align, float sink) = RulesFor(prop);
            float size = Mathf.Lerp(range.x, range.y, (float)random.NextDouble());
            // Its heading: where its front points on the ground (eulerAngles.y is not that once a piece leans).
            Vector3 front = Vector3.ProjectOnPlane(t.forward, Vector3.up);
            float heading = front.sqrMagnitude > 1e-6f ? Mathf.Atan2(front.x, front.z) * Mathf.Rad2Deg : t.eulerAngles.y;
            float yaw = ReapplyTurn && randomTurn ? (float)random.NextDouble() * 360f : heading;
            if (ReapplyTurn || ReapplyLean)
            {
                float tilt = PlacementSettings.RandomTilt;
                Quaternion lean = tilt > 0f ? Quaternion.Euler(Lerp(-tilt, tilt), 0f, Lerp(-tilt, tilt)) : Quaternion.identity;
                Quaternion slope = Quaternion.identity;
                if (align > 0f && GroundPlacement.TryGround(t.position, out _, out Vector3 normal, t))
                {
                    slope = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, normal), align);
                }

                // Without Lean ticked the turn changes and the piece stands as it did (no new lean or slope).
                Quaternion keepLean = Quaternion.Inverse(Quaternion.Euler(0f, heading, 0f)) * t.rotation;
                t.rotation = ReapplyLean ? slope * Quaternion.Euler(0f, yaw, 0f) * lean : Quaternion.Euler(0f, yaw, 0f) * keepLean;
            }

            if (ReapplySize)
            {
                t.localScale = Divide(baseScale * size, t.parent);
            }

            if (ReapplyGround)
            {
                GroundPlacement.Drop(t, false, sink);
            }

            FeatureEdits.Moved(prop, before); // a World Builder object keeps it through rebuilds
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
            FeatureEdits.Replaced(old, instance); // a World Builder object's spot makes the new prefab through rebuilds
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
            (_, _, float align, float sink) = RulesFor(prop); // a painted one by its palette's slope and sink
            Matrix4x4 before = prop.transform.localToWorldMatrix;
            GroundPlacement.Drop(prop.transform, align > 0.5f, sink);
            FeatureEdits.Moved(prop, before); // a World Builder object keeps it through rebuilds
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
            FeatureEdits.Exclude(go); // a World Builder object's spot stays clear through rebuilds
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
            FeatureEdits.Exclude(go); // a World Builder object's spot stays clear through rebuilds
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
        bool include = EditorGUILayout.ToggleLeft(new GUIContent("World Builder objects too", "Trees, rubble and bank stones of features with Stable Spots on: what you do to them is kept through rebuilds"), IncludeWorldBuilder);
        if (include != IncludeWorldBuilder)
        {
            IncludeWorldBuilder = include;
            candidatesStale = true;
        }

        OneKind = EditorGUILayout.ToggleLeft(new GUIContent("Only one kind", "The brush keeps to the kind of the first prop it touches (hold Ctrl when starting a stroke to keep the kind from before)"), OneKind);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("All like these", "Every prop of the same kinds as the selected ones")))
            {
                Pick(AllLike(selected, Candidates()));
            }

            using (new EditorGUI.DisabledScope(selected.Count == 0))
            {
                if (GUILayout.Button(new GUIContent("Same surface", "Every prop wearing a surface the selected ones wear (Marsh, Frost, As made...): to see where a stone went, or switch them all")))
                {
                    Pick(AllInSurface(selected, Candidates()));
                }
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

            // Generated props with other surfaces (PropSurfaces): the selected ones switched to one, the material overridden
            // on the placed instance only. The first few hundred decide what is offered, so a big selection stays quick.
            string[] surfaces = SurfaceChoices(selected);
            if (surfaces.Length > 1)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    // A popup and Apply: one button per surface (twelve and more now) was squeezed off the panel.
                    GUILayout.Label(new GUIContent("Surface", "The material the selected props wear; As made follows their prefab"), GUILayout.Width(52f));
                    int current = Mathf.Max(0, System.Array.IndexOf(surfaces, surfacePicked));
                    surfacePicked = surfaces[EditorGUILayout.Popup(current, surfaceLabels)];
                    if (GUILayout.Button(new GUIContent("Apply", "Put the selected props in this surface"), GUILayout.Width(52f)))
                    {
                        SetSurface(selected, surfacePicked);
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                // The default follows the last tile picked in World Tools › Place until something is set here.
                GameObject shown = ReplaceWith != null ? ReplaceWith : PrefabPlacer.LastPicked;
                var chosen = (GameObject)EditorGUILayout.ObjectField(shown, typeof(GameObject), false);
                if (chosen != shown)
                {
                    ReplaceWith = chosen;
                }

                using (new EditorGUI.DisabledScope(shown == null))
                {
                    if (GUILayout.Button(new GUIContent("Replace", "With this prefab (or its looks, for a rock with several); the last picked Place tile by default"), GUILayout.Width(70f)))
                    {
                        Pick(Replace(selected, LooksOf(shown)));
                    }
                }
            }
        }

        BrushFilter.Draw();
        EditorGUILayout.LabelField("Click: one · Drag: select · Shift: deselect · Ctrl: add · Esc: done", EditorStyles.miniLabel);
    }

    private static string[] surfaceChoices = { PropSurfaces.AsMade };
    private static string[] surfaceLabels = { PropSurfaces.AsMade }; // As made named for this selection (AsMadeLabel)
    private static string surfacePicked = PropSurfaces.AsMade;
    private static int surfaceKey;

    /// <summary>The surfaces the selection can wear, worked out again only when the selection changes (the panel redraws on
    /// every mouse move).</summary>
    private static string[] SurfaceChoices(List<GameObject> selected)
    {
        int key = selected.Count;
        foreach (GameObject prop in selected)
        {
            key = key * 31 + (prop != null ? prop.GetHashCode() : 0);
        }

        if (key != surfaceKey)
        {
            surfaceKey = key;
            surfaceChoices = PropSurfaces.Choices(selected.Take(300));
            string asMade = PropSurfaces.AsMadeLabel(selected); // all of them: Apply switches all of them
            surfaceLabels = surfaceChoices.Select(s => s == PropSurfaces.AsMade ? asMade : s).ToArray();
        }

        return surfaceChoices;
    }

    /// <summary>The selected props in this surface (one Undo step); returns how many changed.</summary>
    public static int SetSurface(IReadOnlyList<GameObject> selected, string surface)
    {
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        int changed = 0;
        foreach (GameObject prop in selected)
        {
            if (prop != null && PropSurfaces.Apply(prop, surface) > 0)
            {
                changed++;
                FeatureEdits.Surfaced(prop, surface); // a World Builder object keeps it through rebuilds
            }
        }

        Undo.SetCurrentGroupName($"Surface: {surface}");
        Undo.CollapseUndoOperations(group);
        return changed;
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
