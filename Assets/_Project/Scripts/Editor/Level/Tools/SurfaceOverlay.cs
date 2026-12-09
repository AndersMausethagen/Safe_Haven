using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// World Tools › Overlays › Prop surfaces (the World Tools review's UX 9): every prop round the view's middle that can wear
/// other surfaces (a generated rock: Grey Stone, Shore, Heavy Moss, Frost...) gets a disc on top in its surface's colour,
/// read from the top-down camera, and a legend in the Scene view's corner counts them; clicking a row selects those props
/// (World: Select › Same surface does it scene-wide). Placed, scattered and World Builder props alike. Drawn only.
/// </summary>
[InitializeOnLoad]
public static class SurfaceOverlay
{
    private const string Key = "SafeHaven.Overlay.Surfaces";
    private const float Radius = 120f;
    private const int MostMarks = 3000;

    internal struct Mark
    {
        public GameObject Prop;
        public Vector3 Top;
        public float Size;
        public string Surface;
    }

    private static readonly List<Mark> marks = new List<Mark>();
    private static readonly SortedDictionary<string, int> counts = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
    private static Vector3 markedAt = Vector3.positiveInfinity;
    private static double markedTime;
    private static bool stale = true;
    private static bool capped;

    // Every prop of the scene, found again only when the hierarchy changes (an edit, a drag, switches surfaces and moves
    // props: the marks are worked out again from this list then, not the scene walked again).
    private static readonly List<GameObject> props = new List<GameObject>();
    private static Scene propsScene;
    private static bool propsStale = true;

    public static bool On
    {
        get => EditorPrefs.GetBool(Key, false);
        set
        {
            if (value == On) return;
            EditorPrefs.SetBool(Key, value);
            stale = true;
            SceneView.RepaintAll();
        }
    }

    static SurfaceOverlay()
    {
        SceneView.duringSceneGui += Draw;
        EditorApplication.hierarchyChanged += () =>
        {
            propsStale = true;
            stale = true;
        };
        Undo.undoRedoPerformed += Stale;
        EditorApplication.projectChanged += () =>
        {
            wearsOthers.Clear();
            stale = true;
        };
        ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream _) => stale = true; // a surface switched
    }

    private static void Stale() => stale = true;

    // Whether a prefab's props can wear other surfaces, asked once a prefab (a gather near cliffs asked each of hundreds of
    // cliff pieces: 60-125 ms); again when assets change.
    private static readonly Dictionary<GameObject, bool> wearsOthers = new Dictionary<GameObject, bool>();

    private static bool CanWearOthers(GameObject prop)
    {
        GameObject prefab = PrefabUtility.GetCorrespondingObjectFromSource(prop); // the nearest: a variant may wear other materials
        if (prefab == null) return PropSurfaces.Choices(new[] { prop }).Length > 1;
        if (!wearsOthers.TryGetValue(prefab, out bool can))
        {
            can = PropSurfaces.Choices(new[] { prefab }).Length > 1;
            wearsOthers[prefab] = can;
        }

        return can;
    }

    /// <summary>The switch (World Tools › Overlays).</summary>
    public static void DrawControl()
    {
        On = EditorGUILayout.ToggleLeft(new GUIContent("Prop surfaces", "A disc on each rock in its surface's colour (Grey Stone, Shore, Heavy Moss...), and a legend: click a row to select those"), On);
    }

    internal static IReadOnlyList<Mark> Marks => marks;
    internal static IReadOnlyDictionary<string, int> Counts => counts;
    internal static bool Capped => capped;

    /// <summary>Finds the props with surfaces within <paramref name="radius"/> metres of <paramref name="middle"/>
    /// (the scene's props looked up again first when <paramref name="findProps"/>, as hierarchy changes are told a frame late).</summary>
    internal static void Gather(Scene scene, Vector3 middle, float radius = Radius, bool findProps = true)
    {
        marks.Clear();
        counts.Clear();
        markedAt = middle;
        markedTime = EditorApplication.timeSinceStartup;
        stale = false;
        if (findProps || propsStale || propsScene != scene)
        {
            props.Clear();
            props.AddRange(WorldSelect.Props(scene).Concat(BuilderProps(scene)).Distinct());
            propsScene = scene;
            propsStale = false;
        }

        // Nearest first, so a cap keeps the ones round the middle.
        var near = new List<(GameObject Prop, float Distance)>();
        foreach (GameObject prop in props)
        {
            if (prop == null) continue;
            Vector3 at = prop.transform.position;
            float distance = new Vector2(at.x - middle.x, at.z - middle.z).sqrMagnitude;
            if (distance <= radius * radius && CanWearOthers(prop)) near.Add((prop, distance)); // else nothing to tell
        }

        near.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        capped = near.Count > MostMarks;
        foreach ((GameObject prop, float _) in near.Take(MostMarks))
        {
            Bounds bounds = BoundsOf(prop);
            string surface = PropSurfaces.Current(prop);
            marks.Add(new Mark
            {
                Prop = prop,
                Top = new Vector3(bounds.center.x, bounds.max.y + 0.05f, bounds.center.z),
                Size = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z) * 0.6f, 0.4f, 6f),
                Surface = surface,
            });
            counts.TryGetValue(surface, out int count);
            counts[surface] = count + 1;
        }
    }

    private static string[] known;

    // Every prop the World Builder put down in this scene (cliff kits' rocks above all), not only Stable Spots features'.
    private static IEnumerable<GameObject> BuilderProps(Scene scene)
    {
        var stack = new Stack<Transform>();
        foreach (WorldFeature feature in Object.FindObjectsByType<WorldFeature>(FindObjectsInactive.Exclude))
        {
            Transform root = feature.gameObject.scene == scene ? feature.GeneratedRoot(false) : null;
            if (root == null) continue;
            stack.Push(root);
            while (stack.Count > 0)
            {
                foreach (Transform child in stack.Pop())
                {
                    if (PrefabUtility.IsOutermostPrefabInstanceRoot(child.gameObject)) yield return child.gameObject;
                    else stack.Push(child);
                }
            }
        }
    }

    /// <summary>A surface's colour: grey for As made; the surfaces there are spread evenly round the colour wheel (named
    /// hues collided: Realistic Brown and Frost came out 6° apart); a surface not known yet by its name.</summary>
    internal static Color ColourOf(string surface)
    {
        if (surface == PropSurfaces.AsMade) return new Color(0.75f, 0.75f, 0.75f);
        known ??= new[] { PropSurfaces.OriginalSurface, PropSurfaces.StoneSurface }
            .Concat(PropStoneVariants.Variants.Select(v => v.Surface)).Distinct().ToArray();
        int index = System.Array.IndexOf(known, surface);
        if (index >= 0) return Color.HSVToRGB((float)index / known.Length, 0.75f, 1f);
        uint hash = 2166136261;
        foreach (char c in surface)
        {
            hash = (hash ^ c) * 16777619;
        }

        return Color.HSVToRGB((hash % 360) / 360f, 0.4f, 1f); // paler: not one of the known ones
    }

    private static Bounds BoundsOf(GameObject prop)
    {
        Renderer[] renderers = prop.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(prop.transform.position, Vector3.one);
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static void Draw(SceneView view)
    {
        if (!On) return;
        Scene scene = SceneManager.GetActiveScene();
        Vector3 middle = view.pivot;
        // Again when something changed or the view moved on, at most a few times a second (all of a scene's props are walked).
        // One view leads (the last used): two views at two places worked them out by turns for each other. Only at Layout,
        // so a legend row can't move under a click.
        bool leading = view == SceneView.lastActiveSceneView;
        if (leading && Event.current.type == EventType.Layout && (stale || (middle - markedAt).sqrMagnitude > 15f * 15f)
            && EditorApplication.timeSinceStartup - markedTime > 0.3)
        {
            Gather(scene, middle, Radius, false);
        }

        if (Event.current.type == EventType.Repaint)
        {
            Color was = Handles.color;
            foreach (Mark mark in marks)
            {
                if (mark.Prop == null) continue;
                Color colour = ColourOf(mark.Surface);
                Handles.color = new Color(colour.r, colour.g, colour.b, 0.55f);
                Handles.DrawSolidDisc(mark.Top, Vector3.up, mark.Size);
                Handles.color = new Color(colour.r * 0.5f, colour.g * 0.5f, colour.b * 0.5f, 0.9f);
                Handles.DrawWireDisc(mark.Top, Vector3.up, mark.Size, 2f);
            }

            Handles.color = was;
        }

        if (leading) DrawLegend(view);
    }

    private static void DrawLegend(SceneView view)
    {
        const float row = 18f, width = 190f;
        float height = row * (counts.Count + 1) + 8f;
        var area = new Rect(10f, view.position.height - height - 34f, width, height);
        Handles.BeginGUI();
        GUI.Box(area, GUIContent.none, EditorStyles.helpBox);
        GUI.Label(new Rect(area.x + 6f, area.y + 4f, width - 12f, row),
                  counts.Count == 0 ? "No props with surfaces here" : $"Prop surfaces within {Radius:0} m{(capped ? $" (nearest {MostMarks})" : "")}", EditorStyles.miniBoldLabel);
        float y = area.y + 4f + row;
        foreach (KeyValuePair<string, int> surface in counts)
        {
            EditorGUI.DrawRect(new Rect(area.x + 8f, y + 4f, 10f, 10f), ColourOf(surface.Key));
            if (GUI.Button(new Rect(area.x + 24f, y, width - 30f, row), new GUIContent($"{surface.Key}  {surface.Value}", "Select these"), EditorStyles.miniLabel))
            {
                Selection.objects = marks.Where(m => m.Prop != null && m.Surface == surface.Key).Select(m => (Object)m.Prop).ToArray();
            }

            y += row;
        }

        Handles.EndGUI();
    }
}
