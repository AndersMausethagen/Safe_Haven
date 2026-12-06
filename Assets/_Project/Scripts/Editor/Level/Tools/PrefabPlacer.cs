using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Placing prefabs in the Scene view (World Tools › Place), done the way the established placement tools do it (Prefab
/// World Builder, Polybrush, GeNa, Unreal's foliage and placement modes): a preview follows the mouse over the ground
/// (and over other objects, so a stone can sit on a rock), set down by the bottom of its meshes.
/// <list type="bullet">
/// <item>Navigation never stops placing: right-drag looks around, Alt-drag orbits, middle-drag pans, the wheel zooms.
/// Only Esc (or the Stop button) ends it.</item>
/// <item>Click places one; click and drag aims it (the drag direction turns it); Shift-drag paints a row spaced by the
/// piece's size; Ctrl-click erases a placed prop under the mouse.</item>
/// <item>Shift-wheel turns, Ctrl-wheel resizes; keys turn, resize, raise or sink, change the look, tilt with the slope,
/// face out of the slope and re-roll (<see cref="Keys"/>, shown in the Scene view and in the Place tab).</item>
/// <item>A thing with several looks (Shard Rock A to K) puts down a different look each time.</item>
/// <item>Placed objects go under "Level Props" (or, in a raid map, under its Map Content, so they turn with the map); every
/// placement and erase is one Undo step.</item>
/// <item>The preview is only drawn, never added to the scene, so looking around leaves the scene unchanged.</item>
/// </list>
/// </summary>
[InitializeOnLoad]
public static class PrefabPlacer
{
    private const string PropsRoot = "Level Props";

    /// <summary>The keys and mouse moves while placing, shown in the Scene view (H hides it) and in the Place tab.</summary>
    public static readonly (string Keys, string Does)[] Keys =
    {
        ("Click", "place one"),
        ("Click + drag", "place, turned the way you drag"),
        ("Shift + drag", "paint a row (spacing in the Place tab)"),
        ("Ctrl + click", "erase a placed prop"),
        ("Right-drag · Alt-drag · wheel", "look around, orbit, zoom (keeps placing)"),
        ("Shift + wheel  ·  R / Shift+R", "turn 15°"),
        ("Ctrl + wheel  ·  [ / ]", "smaller / larger"),
        ("Page Up / Page Down", "raise / sink 0.1 m (Shift: 0.5 m)"),
        ("V / Shift+V", "next / previous look"),
        ("Space", "new random turn, size, tilt and look"),
        ("T", "tilt with the slope on/off"),
        ("O", "face out of the slope on/off"),
        ("Backspace", "undo your turn, size and height changes"),
        ("Ctrl+Z", "undo the last placed or erased"),
        ("H", "hide / show these keys"),
        ("Esc", "stop placing"),
    };

    private readonly struct Part
    {
        public readonly Mesh Mesh;
        public readonly Material[] Materials;
        public readonly Matrix4x4 Local; // the mesh in the prefab root's space

        public Part(Mesh mesh, Material[] materials, Matrix4x4 local)
        {
            Mesh = mesh;
            Materials = materials;
            Local = local;
        }
    }

    private static GameObject prefab;
    private static List<GameObject> looks = new List<GameObject>();
    private static int look;
    private static Quaternion lean = Quaternion.identity;
    private static readonly Dictionary<GameObject, float> faceYaw = new Dictionary<GameObject, float>();
    private static readonly List<Part> parts = new List<Part>();
    private static float yaw;
    private static float scale = 1f;
    private static bool aiming;
    private static Vector3 aimPoint;
    private static Vector3 aimNormal;

    // What the user changed by hand (kept from one placement to the next until Backspace).
    internal static float ExtraYaw;
    internal static float ExtraScale = 1f;
    internal static float ExtraHeight;

    // Click and drag: pressed at a point, the drag direction turns it; Shift: painting a row.
    private static bool pressed;
    private static bool dragging;
    private static bool painting;
    private static Vector2 pressMouse;
    private static Vector3 pressPoint;
    private static Vector3 pressNormal;
    private static float? dragYaw;
    private static Vector3 lastPainted;
    private static float paintCarry;

    /// <summary>What is being placed: the first look (the Place tab's tile for it).</summary>
    public static GameObject Active => looks.Count > 0 ? looks[0] : null;

    /// <summary>The look shown now (index into the looks, and how many there are).</summary>
    internal static (int Look, int Count) Showing => (look, looks.Count);

    /// <summary>Active while placing, so its keys win over the Editor's own (R scale tool, T rect tool...); rebindable
    /// under Edit › Shortcuts › Safe Haven/Placing.</summary>
    private sealed class PlacingContext : IShortcutContext
    {
        public bool active => Active != null;
    }

    private static readonly PlacingContext context = new PlacingContext();
    private static bool contextOn;

    private static void Shortcut(KeyCode key, bool shift = false)
    {
        if (HandleKey(key, shift))
        {
            SceneView.RepaintAll();
        }
    }

    [Shortcut("Safe Haven/Placing/Turn", typeof(PlacingContext), KeyCode.R)] private static void TurnKey() => Shortcut(KeyCode.R);
    [Shortcut("Safe Haven/Placing/Turn Back", typeof(PlacingContext), KeyCode.R, ShortcutModifiers.Shift)] private static void TurnBackKey() => Shortcut(KeyCode.R, true);
    [Shortcut("Safe Haven/Placing/Smaller", typeof(PlacingContext), KeyCode.LeftBracket)] private static void SmallerKey() => Shortcut(KeyCode.LeftBracket);
    [Shortcut("Safe Haven/Placing/Larger", typeof(PlacingContext), KeyCode.RightBracket)] private static void LargerKey() => Shortcut(KeyCode.RightBracket);
    [Shortcut("Safe Haven/Placing/Raise", typeof(PlacingContext), KeyCode.PageUp)] private static void RaiseKey() => Shortcut(KeyCode.PageUp);
    [Shortcut("Safe Haven/Placing/Raise More", typeof(PlacingContext), KeyCode.PageUp, ShortcutModifiers.Shift)] private static void RaiseMoreKey() => Shortcut(KeyCode.PageUp, true);
    [Shortcut("Safe Haven/Placing/Sink", typeof(PlacingContext), KeyCode.PageDown)] private static void SinkKey() => Shortcut(KeyCode.PageDown);
    [Shortcut("Safe Haven/Placing/Sink More", typeof(PlacingContext), KeyCode.PageDown, ShortcutModifiers.Shift)] private static void SinkMoreKey() => Shortcut(KeyCode.PageDown, true);
    [Shortcut("Safe Haven/Placing/Next Look", typeof(PlacingContext), KeyCode.V)] private static void NextLookKey() => Shortcut(KeyCode.V);
    [Shortcut("Safe Haven/Placing/Previous Look", typeof(PlacingContext), KeyCode.V, ShortcutModifiers.Shift)] private static void PreviousLookKey() => Shortcut(KeyCode.V, true);
    [Shortcut("Safe Haven/Placing/Re-roll", typeof(PlacingContext), KeyCode.Space)] private static void RerollKey() => Shortcut(KeyCode.Space);
    [Shortcut("Safe Haven/Placing/Tilt With Slope", typeof(PlacingContext), KeyCode.T)] private static void TiltKey() => Shortcut(KeyCode.T);
    [Shortcut("Safe Haven/Placing/Face Out of Slope", typeof(PlacingContext), KeyCode.O)] private static void FaceOutKey() => Shortcut(KeyCode.O);
    [Shortcut("Safe Haven/Placing/Reset Changes", typeof(PlacingContext), KeyCode.Backspace)] private static void ResetKey() => Shortcut(KeyCode.Backspace);
    [Shortcut("Safe Haven/Placing/Show Keys", typeof(PlacingContext), KeyCode.H)] private static void KeysKey() => Shortcut(KeyCode.H);
    [Shortcut("Safe Haven/Placing/Stop", typeof(PlacingContext), KeyCode.Escape)] private static void StopKey() => Stop();

    static PrefabPlacer()
    {
        SceneView.duringSceneGui += OnSceneGui;
        EditorApplication.playModeStateChanged += _ => Stop();
    }

    public static void Start(GameObject toPlace) => Start(new List<GameObject> { toPlace });

    /// <summary>Places these looks of one thing, a random one each time.</summary>
    public static void Start(IReadOnlyList<GameObject> toPlace)
    {
        looks = toPlace.Where(p => p != null).ToList();
        if (looks.Count == 0)
        {
            Stop();
            return;
        }

        ResetExtras();
        Reroll();
        if (!contextOn)
        {
            ShortcutManager.RegisterContext(context);
            contextOn = true;
        }

        SceneView.lastActiveSceneView?.Focus();
        SceneView.RepaintAll();
    }

    public static void Stop()
    {
        prefab = null;
        looks = new List<GameObject>();
        parts.Clear();
        pressed = dragging = painting = false;
        dragYaw = null;
        if (contextOn)
        {
            ShortcutManager.UnregisterContext(context);
            contextOn = false;
        }

        SceneView.RepaintAll();
    }

    internal static void ResetExtras()
    {
        ExtraYaw = 0f;
        ExtraScale = 1f;
        ExtraHeight = 0f;
    }

    private static void Reroll()
    {
        if (looks.Count > 0)
        {
            ShowLook(Random.Range(0, looks.Count));
        }

        yaw = PlacementSettings.RandomTurn ? Random.Range(0f, 360f) : 0f;
        Vector2 range = PlacementSettings.ScaleRange;
        scale = Random.Range(range.x, range.y);
        float tilt = PlacementSettings.RandomTilt;
        lean = tilt > 0f ? Quaternion.Euler(Random.Range(-tilt, tilt), 0f, Random.Range(-tilt, tilt)) : Quaternion.identity;
    }

    internal static void ShowLook(int index)
    {
        if (looks.Count == 0)
        {
            return;
        }

        look = (index % looks.Count + looks.Count) % looks.Count;
        prefab = looks[look];
        CollectParts();
    }

    /// <summary>A key while placing; true when it was one of ours (<see cref="Keys"/>). Esc is handled by the caller.</summary>
    internal static bool HandleKey(KeyCode key, bool shift)
    {
        switch (key)
        {
            case KeyCode.R:
                ExtraYaw += shift ? -15f : 15f;
                return true;
            case KeyCode.LeftBracket:
            case KeyCode.RightBracket:
                ExtraScale = Mathf.Clamp(ExtraScale * (key == KeyCode.RightBracket ? 1.1f : 1f / 1.1f), 0.2f, 5f);
                return true;
            case KeyCode.PageUp:
            case KeyCode.PageDown:
                ExtraHeight += (key == KeyCode.PageUp ? 1f : -1f) * (shift ? 0.5f : 0.1f);
                return true;
            case KeyCode.V:
                ShowLook(look + (shift ? -1 : 1));
                return true;
            case KeyCode.Space:
                Reroll();
                return true;
            case KeyCode.T:
                PlacementSettings.AlignToSlope = !PlacementSettings.AlignToSlope;
                return true;
            case KeyCode.O:
                PlacementSettings.FaceOutOfSlope = !PlacementSettings.FaceOutOfSlope;
                return true;
            case KeyCode.Backspace:
                ResetExtras();
                return true;
            case KeyCode.H:
                PlacementSettings.ShowKeys = !PlacementSettings.ShowKeys;
                return true;
        }

        return false;
    }

    /// <summary>Shift-wheel turns, Ctrl-wheel resizes; true when the wheel was ours (a plain wheel zooms the view).</summary>
    internal static bool HandleWheel(float delta, bool shift, bool control)
    {
        if (delta == 0f || !(shift || control))
        {
            return false;
        }

        float steps = Mathf.Sign(delta);
        if (control)
        {
            ExtraScale = Mathf.Clamp(ExtraScale * Mathf.Pow(1.05f, -steps), 0.2f, 5f);
        }
        else
        {
            ExtraYaw += 15f * steps;
        }

        return true;
    }

    /// <summary>Where a painted row puts pieces between two mouse positions on the ground: every `spacing` metres along
    /// it, carrying what is left over to the next move (so a slow drag spaces them as evenly as a fast one).</summary>
    internal static List<Vector3> StrokePoints(Vector3 from, Vector3 to, float spacing, ref float carried)
    {
        var points = new List<Vector3>();
        spacing = Mathf.Max(spacing, 0.1f);
        float length = Vector3.Distance(from, to);
        float travelled = spacing - carried;
        while (travelled <= length)
        {
            points.Add(Vector3.Lerp(from, to, travelled / Mathf.Max(length, 1e-5f)));
            travelled += spacing;
        }

        carried = length - (travelled - spacing);
        return points;
    }

    /// <summary>Which way (degrees from the prefab's +Z) its finished side faces, from its mesh (as a Cliff Kit
    /// measures its pieces); 0 for a closed rock, which faces nowhere in particular.</summary>
    private static float FaceYaw(GameObject piece)
    {
        if (!faceYaw.TryGetValue(piece, out float found))
        {
            found = WorldAssets.Measure(new CliffKit.Piece { prefab = piece }).faceYaw;
            faceYaw[piece] = found;
        }

        return found;
    }

    /// <summary>The prefab's visible meshes (the most detailed level of a LOD Group only).</summary>
    private static void CollectParts()
    {
        parts.Clear();
        var skip = new HashSet<Renderer>();
        foreach (LODGroup group in prefab.GetComponentsInChildren<LODGroup>(true))
        {
            LOD[] lods = group.GetLODs();
            for (int i = 1; i < lods.Length; i++)
            {
                skip.UnionWith(lods[i].renderers.Where(r => r != null));
            }
        }

        Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;
        foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
        {
            var filter = renderer.GetComponent<MeshFilter>();
            if (skip.Contains(renderer) || filter == null || filter.sharedMesh == null || !renderer.enabled)
            {
                continue;
            }

            parts.Add(new Part(filter.sharedMesh, renderer.sharedMaterials, toRoot * renderer.transform.localToWorldMatrix));
        }
    }

    /// <summary>The piece's widest side on the ground at its current size (metres): a painted row's spacing.</summary>
    private static float Footprint()
    {
        float widest = 0.5f;
        foreach (Part part in parts)
        {
            Vector3 size = part.Local.MultiplyVector(part.Mesh.bounds.size);
            widest = Mathf.Max(widest, Mathf.Abs(size.x), Mathf.Abs(size.z));
        }

        return widest * scale * ExtraScale * prefab.transform.localScale.x;
    }

    private static void OnSceneGui(SceneView view)
    {
        if (prefab == null)
        {
            return;
        }

        Event e = Event.current;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(id);
        }

        DrawKeys();

        // The keys are shortcuts of the placing context (above): the Shortcut Manager sees them before the Scene view.

        if (e.type == EventType.ScrollWheel && HandleWheel(e.delta.y != 0f ? e.delta.y : e.delta.x, e.shift, e.control))
        {
            e.Use();
            view.Repaint();
        }

        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag || e.type == EventType.Layout)
        {
            aiming = Aim(e.mousePosition, out aimPoint, out aimNormal);
            if (e.type != EventType.Layout)
            {
                view.Repaint();
            }
        }

        // The mouse: only the left button is ours, and not with Alt (orbit); right and middle stay the camera's.
        EventType type = e.GetTypeForControl(id);
        if (type == EventType.MouseDown && e.button == 0 && !e.alt && aiming)
        {
            GUIUtility.hotControl = id;
            if (e.control)
            {
                Erase(e.mousePosition);
                GUIUtility.hotControl = 0;
            }
            else
            {
                pressed = true;
                painting = e.shift;
                dragging = false;
                dragYaw = null;
                pressMouse = e.mousePosition;
                pressPoint = aimPoint;
                pressNormal = aimNormal;
                if (painting)
                {
                    Place(Pose(aimPoint, aimNormal));
                    lastPainted = aimPoint;
                    paintCarry = 0f;
                }
            }

            e.Use();
        }
        else if (type == EventType.MouseDrag && pressed && GUIUtility.hotControl == id)
        {
            if (painting)
            {
                if (aiming)
                {
                    foreach (Vector3 point in StrokePoints(lastPainted, aimPoint, Footprint() * PlacementSettings.PaintSpacing, ref paintCarry))
                    {
                        if (Aim(HandleUtility.WorldToGUIPoint(point), out Vector3 ground, out Vector3 normal))
                        {
                            Place(Pose(ground, normal));
                        }
                    }

                    lastPainted = aimPoint;
                }
            }
            else if ((e.mousePosition - pressMouse).magnitude > 6f && aiming)
            {
                // Aiming: it stays where it was pressed and turns to face the way the mouse went.
                dragging = true;
                Vector3 toward = aimPoint - pressPoint;
                toward.y = 0f;
                if (toward.sqrMagnitude > 1e-4f)
                {
                    dragYaw = Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg;
                }
            }

            e.Use();
            view.Repaint();
        }
        else if (type == EventType.MouseUp && e.button == 0 && GUIUtility.hotControl == id)
        {
            if (pressed && !painting)
            {
                Place(dragging ? Pose(pressPoint, pressNormal) : Pose(aimPoint, aimNormal));
            }

            pressed = dragging = painting = false;
            dragYaw = null;
            GUIUtility.hotControl = 0;
            e.Use();
        }

        if (e.type == EventType.Repaint && aiming && !e.control)
        {
            Vector3 at = dragging ? pressPoint : aimPoint;
            Vector3 up = dragging ? pressNormal : aimNormal;
            Matrix4x4 pose = Pose(at, up);
            foreach (Part part in parts)
            {
                for (int sub = 0; sub < part.Mesh.subMeshCount && sub < part.Materials.Length; sub++)
                {
                    if (part.Materials[sub] != null)
                    {
                        Graphics.DrawMesh(part.Mesh, pose * part.Local, part.Materials[sub], 0, view.camera, sub);
                    }
                }
            }

            Handles.color = new Color(1f, 1f, 1f, 0.6f);
            Handles.DrawWireDisc(at, up, painting ? Footprint() * PlacementSettings.PaintSpacing * 0.5f : 0.4f);
            if (dragging)
            {
                Handles.DrawLine(pressPoint, aimPoint);
            }
        }
        else if (e.type == EventType.Repaint && aiming && e.control)
        {
            Handles.color = new Color(1f, 0.35f, 0.3f, 0.9f); // erasing
            Handles.DrawWireDisc(aimPoint, aimNormal, 0.6f);
        }
    }

    /// <summary>The keys in the Scene view's corner, with what is set now (H hides them, leaving one line).</summary>
    private static void DrawKeys()
    {
        Handles.BeginGUI();
        string which = looks.Count > 1 ? $" · look {look + 1}/{looks.Count}" : "";
        string state = $"Placing {prefab.name}{which} · turn {Mathf.DeltaAngle(0f, ExtraYaw):+0;-0;0}° · size ×{ExtraScale:0.00} · " +
                       $"height {ExtraHeight:+0.0;-0.0;0} m · slope tilt {(PlacementSettings.AlignToSlope ? "on" : "off")} · " +
                       $"face out {(PlacementSettings.FaceOutOfSlope ? "on" : "off")}";
        GUIStyle box = EditorStyles.helpBox;
        if (!PlacementSettings.ShowKeys)
        {
            GUI.Label(new Rect(10, 10, 820, 22), state + "  ·  H: keys  ·  Esc: stop", box);
            Handles.EndGUI();
            return;
        }

        const float lineHeight = 16f;
        float height = 26f + Keys.Length * lineHeight;
        GUI.Box(new Rect(10, 10, 420, height), GUIContent.none, box);
        GUI.Label(new Rect(16, 12, 410, 20), state, EditorStyles.miniBoldLabel);
        for (int i = 0; i < Keys.Length; i++)
        {
            float y = 30 + i * lineHeight;
            GUI.Label(new Rect(16, y, 190, lineHeight), Keys[i].Keys, EditorStyles.miniBoldLabel);
            GUI.Label(new Rect(206, y, 220, lineHeight), Keys[i].Does, EditorStyles.miniLabel);
        }

        Handles.EndGUI();
    }

    /// <summary>The surface under the mouse: the nearest collider, else nothing.</summary>
    private static bool Aim(Vector2 mouse, out Vector3 point, out Vector3 normal)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
        if (Physics.Raycast(ray, out RaycastHit hit, 5000f, ~0, QueryTriggerInteraction.Ignore))
        {
            point = hit.point;
            normal = hit.normal;
            return true;
        }

        point = normal = Vector3.zero;
        return false;
    }

    /// <summary>Where the prefab's root goes: turned (by the drag while aiming), sized, tilted with the slope if wanted,
    /// and lifted so the bottom of its meshes sits on the point (minus the sink, plus the hand-set height).</summary>
    private static Matrix4x4 Pose(Vector3 point, Vector3 normal)
    {
        Quaternion tilt = PlacementSettings.AlignToSlope ? Quaternion.FromToRotation(Vector3.up, normal) : Quaternion.identity;
        float turn = yaw + ExtraYaw;
        var downhill = new Vector3(normal.x, 0f, normal.z);
        if (dragYaw.HasValue)
        {
            turn = dragYaw.Value + ExtraYaw;
        }
        else if (PlacementSettings.FaceOutOfSlope && downhill.sqrMagnitude > 1e-4f)
        {
            // The finished side downhill; Random Turn only varies it by up to 20 degrees either way.
            float jitter = PlacementSettings.RandomTurn ? Mathf.DeltaAngle(0f, yaw) / 180f * 20f : 0f;
            turn = Mathf.Atan2(downhill.x, downhill.z) * Mathf.Rad2Deg - FaceYaw(prefab) + jitter + ExtraYaw;
        }

        Quaternion rotation = tilt * Quaternion.Euler(0f, turn, 0f) * lean;
        Vector3 size = prefab.transform.localScale * (scale * ExtraScale);
        Matrix4x4 shape = Matrix4x4.TRS(Vector3.zero, rotation, size);
        float bottom = float.MaxValue;
        foreach (Part part in parts)
        {
            Bounds b = part.Mesh.bounds;
            for (int c = 0; c < 8; c++)
            {
                var corner = new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                bottom = Mathf.Min(bottom, (shape * part.Local).MultiplyPoint3x4(corner).y);
            }
        }

        float lift = bottom == float.MaxValue ? 0f : -bottom;
        return Matrix4x4.TRS(point + Vector3.up * (lift - PlacementSettings.Sink + ExtraHeight), rotation, size);
    }

    private static void Place(Matrix4x4 pose)
    {
        GroundStick.Suspend();
        Scene scene = SceneManager.GetActiveScene();
        var placed = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        Undo.RegisterCreatedObjectUndo(placed, "Place " + prefab.name);
        Transform parent = ParentFor(scene, true);
        if (parent != null)
        {
            placed.transform.SetParent(parent, true);
        }

        placed.transform.SetPositionAndRotation(pose.GetColumn(3), pose.rotation);
        placed.transform.localScale = pose.lossyScale;
        if (placed.transform.parent != null)
        {
            placed.transform.localScale = new Vector3(
                pose.lossyScale.x / placed.transform.parent.lossyScale.x, pose.lossyScale.y / placed.transform.parent.lossyScale.y,
                pose.lossyScale.z / placed.transform.parent.lossyScale.z);
        }

        if (placed.GetComponentInChildren<SaveableEntity>(true) != null)
        {
            SaveableEntityTools.AssignSceneIds(scene);
        }

        Reroll();
    }

    /// <summary>Ctrl-click: the placed prop under the mouse removed (one Undo step). Only what lives under the props
    /// folder this tool places into, so the terrain, buildings and the World Builder's objects are safe.</summary>
    private static void Erase(Vector2 mouse)
    {
        Transform props = ParentFor(SceneManager.GetActiveScene(), false);
        Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
        if (props == null || !Physics.Raycast(ray, out RaycastHit hit, 5000f, ~0, QueryTriggerInteraction.Ignore))
        {
            return;
        }

        Transform t = hit.collider.transform;
        while (t != null && t.parent != props)
        {
            t = t.parent;
        }

        if (t != null)
        {
            Undo.DestroyObjectImmediate(t.gameObject);
        }
    }

    /// <summary>"Level Props" at the scene root, or Map Content › Props in a raid map (so it turns with the map); made
    /// when asked to and missing.</summary>
    private static Transform ParentFor(Scene scene, bool create)
    {
        RaidMap map = Object.FindAnyObjectByType<RaidMap>();
        Transform root = map != null && map.gameObject.scene == scene && map.Content != null ? map.Content : null;
        Transform props = root != null ? root.Find("Props") : SceneFolders.Find(scene, PropsRoot)?.transform;
        if (props != null || !create)
        {
            return props;
        }

        var created = new GameObject(root != null ? "Props" : PropsRoot);
        Undo.RegisterCreatedObjectUndo(created, "Place " + prefab.name);
        SceneManager.MoveGameObjectToScene(created, scene);
        if (root != null)
        {
            created.transform.SetParent(root, false);
        }
        else
        {
            SceneFolders.Place(created);
        }

        return created.transform;
    }
}
