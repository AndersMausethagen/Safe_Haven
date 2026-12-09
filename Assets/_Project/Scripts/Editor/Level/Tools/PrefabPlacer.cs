using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Placing prefabs in the Scene view (World Tools › Place), done the way the established placement tools do it (Prefab
/// World Builder, Polybrush, GeNa, Unreal's foliage and placement modes): a preview follows the mouse over the ground
/// (and over other objects, so a stone can sit on a rock), set down by the bottom of its meshes.
/// <list type="bullet">
/// <item>Navigation never stops placing: right-drag looks around, Alt-drag orbits, middle-drag pans, the wheel zooms.
/// Only Esc (or the Stop button) ends it.</item>
/// <item>Click places one; click and drag aims it (the drag direction turns it); Ctrl-drag paints a row spaced by the
/// piece's size; Shift + click erases a placed prop under the mouse (Shift erases in every World brush, as in Unreal's
/// Foliage mode).</item>
/// <item>Shift-wheel resizes, Ctrl-wheel turns, Alt-wheel raises or sinks; a few keys Unity leaves free change the look, raise,
/// re-roll and reset (<see cref="Keys"/>, shown in the Scene view and in the Place tab).</item>
/// <item>A thing with several looks (Shard Rock A to K): Tab picks the look; a new one each time only with New look each
/// time on.</item>
/// <item>Placed objects go under "Level Props" (or, in a raid map, under its Map Content, so they turn with the map); every
/// placement and erase is one Undo step.</item>
/// <item>The preview is only drawn, never added to the scene, so looking around leaves the scene unchanged.</item>
/// </list>
/// </summary>
[InitializeOnLoad]
public static class PrefabPlacer
{
    private const string PropsRoot = "Level Props";

    /// <summary>The keys and mouse moves while placing, shown in the Scene view (Place tab › Show the keys) and in the
    /// Place tab.</summary>
    /// <summary>The placer's keys as they are bound now (WorldKeys: the user can change the single keys).</summary>
    public static (string Keys, string Does)[] Keys => new[]
    {
        ("Click", "place one"),
        ("Click + drag", "place, turned the way you drag"),
        ("Ctrl + drag", "paint a row (spacing in the Place tab)"),
        ("Shift + click", "erase a placed prop"),
        ("Right-drag · Alt-drag · wheel", "look around, orbit, zoom (keeps placing)"),
        ("Shift + wheel", "smaller / larger"),
        ("Ctrl + wheel", "turn 15°"),
        ($"Alt + wheel  ·  {WorldKeys.Name(WorldKeys.Action.Raise)} / {WorldKeys.Name(WorldKeys.Action.Lower)}", "raise / sink 0.1 m (Shift: 0.5 m)"),
        ($"{WorldKeys.Name(WorldKeys.Action.NextLook)} / Shift+{WorldKeys.Name(WorldKeys.Action.NextLook)}", "next / previous look"),
        (WorldKeys.Name(WorldKeys.Action.Reroll), "new random turn and size"),
        (WorldKeys.Name(WorldKeys.Action.ResetChanges), "undo your size, turn and height changes"),
        ("Ctrl+Z", "undo the last placed or erased"),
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
    private static string surface = PropSurfaces.AsMade; // this placement's (PlacementSettings.Surface; Mixed rolls one)
    private static bool aiming;
    private static Vector3 aimPoint;
    private static Vector3 aimNormal;

    // What the user changed by hand (kept from one placement to the next until Backspace).
    internal static float ExtraYaw;
    internal static float ExtraScale = 1f;
    internal static float ExtraHeight;

    // Shift erases (Shift + click), but Shift also resizes (wheel) and steps back through looks and heights (keys): once a
    // Shift hold has done one of those, it is that hold's, so the piece stays shown and a click with Shift still down
    // places it, never erasing what was set against (the review of the Shift change). Let go of Shift to erase again.
    private static bool shiftUsed;

    /// <summary>Whether a click with Shift held erases now (false once this Shift hold resized or changed the look).</summary>
    internal static bool ShiftErases(bool shift)
    {
        if (!shift)
        {
            shiftUsed = false; // a new hold starts clean
        }

        return shift && !shiftUsed;
    }

    // Click and drag: pressed at a point, the drag direction turns it; Ctrl: painting a row.
    private static bool pressed;
    private static int heldControl; // the control holding the mouse during a press or drag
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

    /// <summary>The last thing picked to place, kept after placing stops (World: Select's Replace offers it).</summary>
    public static GameObject LastPicked { get; private set; }

    /// <summary>The look shown now (index into the looks, and how many there are).</summary>
    internal static (int Look, int Count) Showing => (look, looks.Count);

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
        if (looks.Count == 0 || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Stop();
            return;
        }

        LastPicked = looks[0];
        PlaceFavourites.NoteUsed(looks[0]); // from a picture, the shortcut, a drag-in or the Content Editor alike
        ResetExtras();
        Reroll();
        SceneKeys.Listen(OnPlacerKey);
        WorldMode.Enter<PlaceTool>(); // the Move handles go away; picking another tool stops placing
        // After the click on the tile has finished: focused during it, the window took the focus back on mouse up.
        EditorApplication.delayCall += () =>
        {
            if (prefab != null)
            {
                SceneView.lastActiveSceneView?.Focus();
            }
        };
        SceneView.RepaintAll();
    }

    public static void Stop()
    {
        // Stopped mid-drag (Esc during a painted row, another tool picked): let go of the mouse, or the Scene view keeps
        // holding it (no clicks, and the World Builder waits for it before rebuilding).
        if (heldControl != 0 && GUIUtility.hotControl == heldControl)
        {
            GUIUtility.hotControl = 0;
        }

        heldControl = 0;
        prefab = null;
        looks = new List<GameObject>();
        parts.Clear();
        pressed = dragging = painting = false;
        dragYaw = null;
        SceneKeys.Release(OnPlacerKey);
        WorldMode.Leave<PlaceTool>(); // back to the tool used before
        SceneView.RepaintAll();
    }

    internal static void ResetExtras()
    {
        ExtraYaw = 0f;
        ExtraScale = 1f;
        ExtraHeight = 0f;
    }

    /// <summary>A new random turn, size and lean; and a new look when newLook (Start, and after each placement when
    /// New look each time is on).</summary>
    private static void Reroll(bool newLook = true)
    {
        surface = PropSurfaces.Pick(PlacementSettings.Surface, PropSurfaces.Choices(looks), PlacementSettings.MixedSurfaces);
        if (looks.Count > 0 && (newLook || prefab == null))
        {
            ShowLook(Random.Range(0, looks.Count));
        }

        yaw = PlacementSettings.RandomTurn ? Random.Range(0f, 360f) : 0f;
        Vector2 range = PlacementSettings.ScaleRange;
        scale = Random.Range(range.x, range.y);
        float tilt = PlacementSettings.RandomTilt;
        lean = tilt > 0f ? Quaternion.Euler(Random.Range(-tilt, tilt), 0f, Random.Range(-tilt, tilt)) : Quaternion.identity;
        if (!newLook && prefab != null)
        {
            CollectParts(); // the look stayed, the surface may not have
        }
    }

    private static string biomeHere = PropSurfaces.AsMade; // From biome: the stone where the preview stands

    /// <summary>The surface the preview wears: the chosen one, or From biome's stone under the mouse.</summary>
    private static string Shown => surface == PropSurfaces.FromBiome ? biomeHere : surface;

    /// <summary>From biome: the preview takes the stone of the Biome Area under it as it moves.</summary>
    private static void FollowBiome(Vector3 point)
    {
        if (surface != PropSurfaces.FromBiome || prefab == null)
        {
            return;
        }

        string here = BiomeSurfaces.At(SceneManager.GetActiveScene(), point);
        if (here != biomeHere)
        {
            biomeHere = here;
            CollectParts();
        }
    }

    /// <summary>The surfaces what is being placed can wear (As made only for most things).</summary>
    internal static string[] SurfaceChoices => PropSurfaces.Choices(looks);

    /// <summary>What As made is for what is being placed ("As made (Grey Stone)"), for the Surface popup.</summary>
    internal static string AsMadeLabel => PropSurfaces.AsMadeLabel(looks);

    /// <summary>The Place tab's Surface changed: the preview wears it now.</summary>
    internal static void SurfaceChanged()
    {
        surface = PropSurfaces.Pick(PlacementSettings.Surface, PropSurfaces.Choices(looks), PlacementSettings.MixedSurfaces);
        if (prefab != null)
        {
            CollectParts();
            SceneView.RepaintAll();
        }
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
        // The keys are the user's to change (World Tools › Keys while placing: WorldKeys).
        if (WorldKeys.Is(key, WorldKeys.Action.NextLook))
        {
            ShowLook(look + (shift ? -1 : 1));
            shiftUsed |= shift;
            return true;
        }

        if (WorldKeys.Is(key, WorldKeys.Action.Raise) || WorldKeys.Is(key, WorldKeys.Action.Lower))
        {
            ExtraHeight += (WorldKeys.Is(key, WorldKeys.Action.Raise) ? 1f : -1f) * (shift ? 0.5f : 0.1f);
            shiftUsed |= shift;
            return true;
        }

        if (WorldKeys.Is(key, WorldKeys.Action.ResetChanges))
        {
            ResetExtras();
            return true;
        }

        if (WorldKeys.Is(key, WorldKeys.Action.Reroll))
        {
            Reroll(false);
            return true;
        }

        return false;
    }

    /// <summary>Shift-wheel resizes, Ctrl-wheel turns, Alt-wheel raises or sinks; true when the wheel was ours (a plain
    /// wheel zooms the view). A wheel never erases: erasing takes a click (Shift + click).</summary>
    internal static bool HandleWheel(float delta, bool shift, bool control, bool alt = false)
    {
        if (delta == 0f || !(shift || control || alt))
        {
            return false;
        }

        shiftUsed |= shift && !alt && !control;
        float steps = Mathf.Sign(delta);
        if (alt)
        {
            ExtraHeight -= 0.1f * steps;
        }
        else if (shift)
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

            Material[] materials = renderer.sharedMaterials.Select(m => PropSurfaces.Swap(m, Shown)).ToArray();
            parts.Add(new Part(filter.sharedMesh, materials, toRoot * renderer.transform.localToWorldMatrix));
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

    /// <summary>A key in the Scene view while placing: Esc stops, ours (<see cref="HandleKey"/>) act; true when used.</summary>
    internal static bool OnKey(KeyCode key, bool shift, bool control, bool alt)
    {
        if (prefab == null || control || alt || Tools.viewTool == ViewTool.FPS)
        {
            return false; // right-drag flies with WASD/QE; Ctrl and Alt keys stay the Editor's
        }

        return OnPlacerKey(key, shift);
    }

    // The keys reach it through SceneKeys (a listener on the Scene views' and World Tools' panels, which gets them
    // before UI Toolkit's navigation takes Esc and Tab).
    private static bool OnPlacerKey(KeyCode key, bool shift)
    {
        if (prefab == null)
        {
            return false;
        }

        if (key == KeyCode.Escape)
        {
            Stop();
            return true;
        }

        if (HandleKey(key, shift))
        {
            SceneView.RepaintAll();
            return true;
        }

        return false;
    }

    private static void OnSceneGui(SceneView view)
    {
        if (prefab == null)
        {
            return;
        }

        SceneKeys.Hook(); // a Scene view opened while placing
        Event e = Event.current;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(id);
        }

        DrawKeys(view);
        bool shiftErases = ShiftErases(e.shift);

        // Keys: only ones Unity's own shortcuts leave free in the Scene view (Esc, Tab, Page Up/Down, Home, B; R, T, V, H,
        // Space, [ ] and Backspace are its tools, snapping, visibility, playback, terrain brush and ProBuilder). Not while
        // the right mouse flies the camera: its keys are WASD/QE then.
        // (The root's key listener gets them first; this is for a key that reaches the IMGUI directly.)
        if (e.type == EventType.KeyDown && OnKey(e.keyCode, e.shift, e.control || e.command, e.alt))
        {
            e.Use();
            if (prefab == null)
            {
                return; // Esc stopped placing
            }
        }

        if (e.type == EventType.ScrollWheel && HandleWheel(e.delta.y != 0f ? e.delta.y : e.delta.x, e.shift, e.control, e.alt))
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
            GUIUtility.hotControl = heldControl = id;
            if (shiftErases)
            {
                Erase(e.mousePosition);
                GUIUtility.hotControl = 0;
            }
            else
            {
                pressed = true;
                painting = EditorGUI.actionKey; // Ctrl (Cmd on a Mac)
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

        bool erasing = shiftErases && !shiftUsed && !pressed; // (a wheel this event may have just used the Shift hold)
        if (e.type == EventType.Repaint && aiming && !erasing)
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
        else if (e.type == EventType.Repaint && aiming && erasing)
        {
            Handles.color = new Color(1f, 0.35f, 0.3f, 0.9f); // erasing
            Handles.DrawWireDisc(aimPoint, aimNormal, 0.6f);
        }
    }

    /// <summary>The keys in the Scene view's bottom-left corner (clear of the Tools overlay at the top), with what is
    /// set now (Show the keys off: that one line).</summary>
    private static void DrawKeys(SceneView view)
    {
        Handles.BeginGUI();
        float bottom = view.camera.pixelRect.height / EditorGUIUtility.pixelsPerPoint - 10f;
        string which = looks.Count > 1 ? $" · look {look + 1}/{looks.Count}" : "";
        string state = $"Placing {prefab.name}{which} · turn {Mathf.DeltaAngle(0f, ExtraYaw):+0;-0;0}° · size ×{ExtraScale:0.00} · " +
                       $"height {ExtraHeight:+0.0;-0.0;0} m · slope tilt {(PlacementSettings.AlignToSlope ? "on" : "off")} · " +
                       $"face out {(PlacementSettings.FaceOutOfSlope ? "on" : "off")}";
        GUIStyle box = EditorStyles.helpBox;
        if (!PlacementSettings.ShowKeys)
        {
            GUI.Label(new Rect(10, bottom - 22, 820, 22), state + "  ·  Esc: stop", box);
            Handles.EndGUI();
            return;
        }

        const float lineHeight = 16f;
        float height = 26f + Keys.Length * lineHeight;
        float top = bottom - height;
        GUI.Box(new Rect(10, top, 420, height), GUIContent.none, box);
        GUI.Label(new Rect(16, top + 2, 410, 20), state, EditorStyles.miniBoldLabel);
        for (int i = 0; i < Keys.Length; i++)
        {
            float y = top + 20 + i * lineHeight;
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
        FollowBiome(point);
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

        PropSurfaces.Apply(placed, surface == PropSurfaces.FromBiome ? BiomeSurfaces.At(scene, pose.GetColumn(3)) : surface);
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

        Reroll(PlacementSettings.NewLookEachTime);
    }

    /// <summary>Shift + click: the placed prop under the mouse removed (one Undo step). Only what lives under the props
    /// folder this tool places into, so the terrain, buildings and the World Builder's objects are safe.</summary>
    private static void Erase(Vector2 mouse)
    {
        Transform props = ParentFor(SceneManager.GetActiveScene(), false);
        Transform placed = props != null ? PlacedUnder(mouse, props) : null;
        if (placed == null)
        {
            // Said, not silent (review round 3): the click was on ground, or on something Place didn't put down.
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.ShowNotification(new GUIContent("Nothing placed with Place here to erase"), 1.5);
            }

            return;
        }

        Undo.DestroyObjectImmediate(placed.gameObject);
    }

    /// <summary>The placed prop Shift + click takes: the one drawn under the mouse (one without a collider too), else the
    /// nearest placed prop along the ray in front of anything else (one behind a scattered tree's collider, never one
    /// behind a hill or inside a house). The first hit alone missed both.</summary>
    private static Transform PlacedUnder(Vector2 mouse, Transform props)
    {
        GameObject drawn = HandleUtility.PickGameObject(mouse, false);
        Transform found = drawn != null ? PropOf(drawn.transform, props) : null;
        if (found != null)
        {
            return found;
        }

        Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
        Transform scattered = ScatterBrush.Root(false);
        foreach (RaycastHit hit in Physics.RaycastAll(ray, 5000f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            found = PropOf(hit.collider.transform, props);
            if (found != null)
            {
                return found;
            }

            if (scattered == null || !hit.collider.transform.IsChildOf(scattered))
            {
                return null; // the ground, a wall: what is behind it is out of sight
            }
        }

        return null;
    }

    // The placed prop (a child of the props folder) this object is part of, or null.
    private static Transform PropOf(Transform part, Transform props)
    {
        while (part != null && part.parent != props)
        {
            part = part.parent;
        }

        return part;
    }

    /// <summary>Where the placer puts props in this scene (null when nothing was placed yet).</summary>
    public static Transform PropsFolder(Scene scene, bool create = false) => ParentFor(scene, create);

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
        Undo.RegisterCreatedObjectUndo(created, prefab != null ? "Place " + prefab.name : "Level Props");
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
