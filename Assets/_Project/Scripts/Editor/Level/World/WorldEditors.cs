using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Splines;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>Inspector and Scene view tools for world features: Draw (click points on the ground), the per-knot handles
/// (river and path width beside each knot, cliff height above it), an outline of the footprint, and buttons to edit
/// the knots with Unity's spline tools, reverse the direction, close the loop and build.</summary>
[CustomEditor(typeof(WorldFeature), true)]
public sealed class WorldFeatureEditor : Editor
{
    private static WorldFeature drawingFeature;

    // Drawing runs from the Scene view itself (as the Biome Brush does), not from the Inspector's OnSceneGUI: that one
    // did not get the click before Unity's own picking, so clicking the ground selected the terrain instead.
    private static WorldFeature drawing
    {
        get => drawingFeature;
        set
        {
            drawingFeature = value;
            SceneView.duringSceneGui -= DuringSceneGui;
            SceneKeys.Release(OnDrawKey);
            if (value != null)
            {
                SceneView.duringSceneGui += DuringSceneGui;
                SceneKeys.Listen(OnDrawKey);
                WorldMode.Enter<DrawTool>(); // no Move handle under the first click, and the World tool working stops
            }
            else
            {
                WorldMode.Leave<DrawTool>();
            }

            SceneView.RepaintAll();
        }
    }

    /// <summary>A feature is being drawn: the World Builder waits until it is finished (Enter), so nothing is built
    /// point by point.</summary>
    public static bool IsDrawing => drawingFeature != null;

    private static void DuringSceneGui(SceneView view)
    {
        WorldFeature feature = drawingFeature;
        if (feature == null || feature.Spline == null)
        {
            drawing = null;
            return;
        }

        // Selecting something else finishes the drawing (an area closes its loop) instead of leaving it open.
        if (Selection.activeGameObject != feature.gameObject)
        {
            Finish(feature);
            return;
        }

        DrawMode(feature);
        if (Event.current.type == EventType.Repaint)
        {
            DrawOutline(feature);
        }

        if (feature.IsArea && feature.Spline.Count >= 3)
        {
            Vector3 first = feature.transform.TransformPoint((Vector3)feature.Spline[0].Position);
            Handles.color = new Color(0.5f, 1f, 0.5f, 0.9f);
            Handles.DrawSolidDisc(first, Vector3.up, HandleUtility.GetHandleSize(first) * 0.08f); // click it to close
        }
    }

    /// <summary>The feature being drawn (null when none).</summary>
    public static WorldFeature Drawing => drawingFeature;

    /// <summary>Ends drawing the way Enter does (an area closes its loop; it builds).</summary>
    public static void FinishDrawing()
    {
        if (drawingFeature != null)
        {
            Finish(drawingFeature);
        }
    }

    /// <summary>Esc: a feature with too few points for a shape is removed (nothing was drawn yet); one with a shape is
    /// finished as it is.</summary>
    public static void CancelDrawing()
    {
        WorldFeature feature = drawingFeature;
        if (feature == null)
        {
            return;
        }

        if (feature.Spline != null && feature.Spline.Count >= (feature.IsArea ? 3 : 2))
        {
            Finish(feature);
            return;
        }

        drawing = null;
        Undo.DestroyObjectImmediate(feature.gameObject);
    }

    // Enter finishes, Esc cancels, Backspace takes the last point away (through SceneKeys: before UI Toolkit's
    // navigation takes Esc, and whichever of the Scene view or World Tools has the keys).
    private static bool OnDrawKey(KeyCode key, bool shift)
    {
        WorldFeature feature = drawingFeature;
        if (feature == null)
        {
            return false;
        }

        switch (key)
        {
            case KeyCode.Return:
            case KeyCode.KeypadEnter:
                Finish(feature);
                return true;
            case KeyCode.Escape:
                CancelDrawing();
                return true;
            case KeyCode.Backspace when feature.Spline != null && feature.Spline.Count > 0:
                Undo.RecordObject(feature.Container, "Remove Point");
                feature.Spline.RemoveAt(feature.Spline.Count - 1);
                return true;
        }

        return false;
    }

    public static void StartDrawing(WorldFeature feature)
    {
        if (drawingFeature != null && drawingFeature != feature)
        {
            WorldBuilder.FinishPending(); // the one being drawn is finished and built first, in its own step
        }

        drawing = feature;
        Selection.activeGameObject = feature.gameObject;
        SceneView.lastActiveSceneView?.Focus();
    }

    public override void OnInspectorGUI()
    {
        var feature = (WorldFeature)target;
        EditorGUILayout.HelpBox(HowTo(feature), MessageType.None);
        using (new EditorGUILayout.HorizontalScope())
        {
            bool isDrawing = drawing == feature;
            if (GUILayout.Button(isDrawing ? "Stop Drawing" : "Draw"))
            {
                drawing = isDrawing ? null : feature;
                SceneView.RepaintAll();
            }

            if (GUILayout.Button("Edit Knots"))
            {
                drawing = null;
                Selection.activeGameObject = feature.gameObject;
                ToolManager.SetActiveContext<SplineToolContext>();
            }

            if (!feature.IsArea && GUILayout.Button(new GUIContent("Reverse", "Swap the start and end (a river runs from the first knot to the last; a cliff's high side swaps)")))
            {
                Undo.RecordObjects(new Object[] { feature.Container, feature }, "Reverse Spline");
                foreach (KnotValues values in feature.AllPerKnot)
                {
                    values.Reverse();
                }

                SplineUtility.ReverseFlow(feature.Spline);
            }

            if (feature is CliffFeature && GUILayout.Button(feature.Spline.Closed ? "Open Loop" : "Close Loop"))
            {
                Undo.RecordObject(feature.Container, "Close Spline");
                feature.Spline.Closed = !feature.Spline.Closed;
            }
        }

        if (GUILayout.Button("Build Now"))
        {
            WorldBuilder.BuildNow();
        }

        if (feature.Spline != null && feature.Spline.Count < (feature.IsArea ? 3 : 2))
        {
            EditorGUILayout.HelpBox("Press Draw and click points on the ground (at least " + (feature.IsArea ? 3 : 2) +
                                    ") to give it a shape.", MessageType.Info);
        }

        EditorGUILayout.Space();
        serializedObject.Update();
        DrawPropertiesExcluding(serializedObject, "m_Script", "knotKinds"); // Prop Surface: SurfaceNameDrawer
        serializedObject.ApplyModifiedProperties();

        if (feature is WallFeature wall)
        {
            DrawWallKnots(wall);
        }

        if (feature is LakeFeature lake)
        {
            DrawLake(lake);
        }

        if (feature is SetPieceFeature piece)
        {
            DrawSetPiece(piece);
        }

        if (feature is IslandFeature island && island.Spline != null && island.Spline.Count >= 3)
        {
            Vector3 middle = island.WorldBounds().center;
            bool inLake = Object.FindObjectsByType<LakeFeature>(FindObjectsInactive.Exclude).Any(lake =>
                lake.gameObject.scene == island.gameObject.scene && WorldBuilder.FlatRect(lake.WorldBounds()).Contains(new Vector2(middle.x, middle.z)));
            if (!inLake)
            {
                EditorGUILayout.HelpBox("Not in a lake: it rises as a hill from the lowest ground on its outline.", MessageType.Info);
            }
        }

        if (feature is SculptLayerFeature sculpt)
        {
            DrawSculptLayer(sculpt);
        }

        if (feature is ErosionFeature && ErosionBuilder.LastMilliseconds > 0)
        {
            EditorGUILayout.HelpBox($"The last erosion worked out took {ErosionBuilder.LastMilliseconds} ms (a build that feeds it the same ground " +
                                    "reuses it). Lower Detail or Rain if builds here feel slow.", MessageType.None);
        }

        DrawHandEdits(feature);
        if (feature is StampFeature textured && textured.Kind == StampFeature.Shape.Texture)
        {
            DrawHeightMapCheck(textured);
        }

        if (feature is StampFeature capturing && GUILayout.Button(new GUIContent("Capture the ground here",
                "Bake the ground under the footprint into a 16-bit height map (Data/World/Stamps) and make this stamp that shape: " +
                "a copy of a hill, a hollow or a ledge to move elsewhere. The ground under it stays as it is.")))
        {
            if (StampBuilder.Capture(capturing) == null)
            {
                EditorUtility.DisplayDialog("Capture the ground", "Part of the footprint is off the terrain: move the stamp over the ground first.", "OK");
            }

            WorldBuilder.Schedule(0.05);
        }

        if (feature is CliffFeature cliff && cliff.Kit == null)
        {
            EditorGUILayout.HelpBox("No rock pieces: the face is the shaped terrain in its Rock Layer (Cliff Rock, tessellated), rubble at its foot. Set a Kit (the looks' Crags, Rock Faces in Data/World) to stand pieces along it.", MessageType.None);
        }
    }

    /// <summary>A sculpt layer: Sculpt here / Keep / Cancel, and Clear.</summary>
    private static void DrawSculptLayer(SculptLayerFeature sculpt)
    {
        // Baking puts the sculpting under every feature: a stamp that only raises or lowers (not adds) may then hide it.
        Rect footprint = WorldBuilder.FlatRect(sculpt.WorldBounds());
        if (sculpt.Data != null && !sculpt.Data.IsEmpty && Object.FindObjectsByType<StampFeature>(FindObjectsInactive.Exclude)
                .Any(stamp => (stamp.Mode == StampFeature.Blend.Raise || stamp.Mode == StampFeature.Blend.Lower || stamp.Mode == StampFeature.Blend.Set) &&
                              WorldBuilder.FlatRect(stamp.WorldBounds()).Overlaps(footprint)))
        {
            EditorGUILayout.HelpBox("A Raise, Lower or Set stamp overlaps this layer: baked in, the sculpting lies under that stamp, which may hide it.", MessageType.Info);
        }

        EditorGUILayout.Space();
        DrawActiveLayer(sculpt);
        if (SculptSession.Active == sculpt && SculptSession.Automatic)
        {
            EditorGUILayout.HelpBox("Sculpting into this layer with the terrain selected: selecting anything else keeps the strokes and builds.", MessageType.Info);
            if (GUILayout.Button(new GUIContent("Keep now", "Keep the strokes in the layer and build; sculpting goes on after")))
            {
                SculptSession.Keep();
            }

            return;
        }

        if (SculptSession.Active == sculpt)
        {
            EditorGUILayout.HelpBox("Sculpting into this layer: use the Terrain tools (Raise or Lower, Smooth, Set Height, Paint Texture...) inside " +
                                    "its outline, then Keep. Automatic builds wait meanwhile. It fades out over the outline's last tenth; " +
                                    "strokes outside it stay in the ground as hand edits. A save, a compile, Play or another scene keeps it " +
                                    "for you.", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Keep", "Keep the sculpting in this layer (added to what it kept before)")))
                {
                    SculptSession.Keep();
                }

                if (GUILayout.Button(new GUIContent("Cancel", "Put the ground back as it was; keep nothing")))
                {
                    SculptSession.Cancel();
                }
            }

            return;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            bool weak = sculpt.Strength < SculptSession.WeakestToSculpt;
            using (new EditorGUI.DisabledScope(SculptSession.Active != null || weak))
            {
                if (GUILayout.Button(new GUIContent("Sculpt here", weak ? "Raise its Strength first: at almost none the strokes would be kept many times over"
                                                                        : "Sculpt into this layer with Unity's terrain tools; Keep when done")) &&
                    !SculptSession.Start(sculpt))
                {
                    EditorUtility.DisplayDialog("Sculpt here", "There is no terrain under this layer: move it over the ground first.", "OK");
                }
            }

            using (new EditorGUI.DisabledScope(sculpt.Data == null || sculpt.Data.IsEmpty))
            {
                if (GUILayout.Button(new GUIContent("Bake into ground", "Put this layer's sculpting into the ground for good and empty the layer (undo brings it back)")))
                {
                    SculptSession.Bake(sculpt);
                }

                if (GUILayout.Button(new GUIContent("Clear", "Forget this layer's sculpting (undo brings it back)")))
                {
                    Undo.RecordObject(sculpt.Data, "Clear Sculpting");
                    sculpt.Data.Clear();
                    EditorUtility.SetDirty(sculpt.Data);
                    WorldBuilder.Schedule(0.05);
                }
            }
        }

        if (SculptSession.Active != null && SculptSession.Active != sculpt)
        {
            EditorGUILayout.HelpBox($"Sculpting into {SculptSession.Active.name}: Keep or Cancel there first.", MessageType.None);
        }
    }

    // The active layer (Unreal's): sculpting with the terrain selected goes into it, no Sculpt here or Keep.
    private static void DrawActiveLayer(SculptLayerFeature sculpt)
    {
        bool active = ActiveSculptLayer.Layer == sculpt;
        bool weak = sculpt.Strength < SculptSession.WeakestToSculpt;
        using (new EditorGUI.DisabledScope(weak && !active))
        {
            bool want = EditorGUILayout.ToggleLeft(new GUIContent("Active layer: sculpt into it with the terrain selected",
                    weak ? "Raise its Strength first: at almost none the strokes would be kept many times over"
                         : "Select the terrain and use its tools (Raise or Lower, Smooth, Paint Texture, Terrain Tools' erosion...): " +
                           "the strokes inside this outline go into this layer; selecting anything else keeps them and builds. " +
                           "One layer is active at a time."), active);
            if (want != active)
            {
                ActiveSculptLayer.Layer = want ? sculpt : null;
            }
        }

        if (!active && ActiveSculptLayer.Layer != null)
        {
            EditorGUILayout.LabelField($"Active layer: {ActiveSculptLayer.Layer.name}", EditorStyles.miniLabel);
        }
    }

    /// <summary>A set piece: a warning when a lake, river or path built after it crosses its pad (it would dig or
    /// regrade the levelled ground under the props), and that only its turn about up counts.</summary>
    private static void DrawSetPiece(SetPieceFeature piece)
    {
        Rect pad = WorldBuilder.FlatRect(piece.WorldBounds());
        var later = Object.FindObjectsByType<WorldFeature>(FindObjectsInactive.Exclude)
            .Where(f => f != piece && f.ShapesTerrain && f.AffectsHeights && f.Order > piece.Order && !(f is BiomeArea) &&
                        f.gameObject.scene == piece.gameObject.scene && WorldBuilder.FlatRect(f.WorldBounds()).Overlaps(pad))
            .Select(f => f.name).Take(4).ToList();
        if (later.Count > 0)
        {
            EditorGUILayout.HelpBox($"Built after it and reaching its pad: {string.Join(", ", later)}. They shape the ground there after " +
                                    "it is levelled (a lake digs, a road regrades). Move one off the pad, or give this set piece a higher Order.", MessageType.Warning);
        }

        if (piece.Variants.Count > 0 && GUILayout.Button(new GUIContent("Re-roll look", "Show another of its looks (the prefab or a variant): its props are made again")))
        {
            Undo.RecordObject(piece, "Re-roll Set Piece");
            piece.Reroll(new System.Random());
            EditorUtility.SetDirty(piece);
            WorldBuilder.Schedule(0.05);
        }

        Vector3 euler = piece.transform.eulerAngles;
        if (Mathf.Abs(Mathf.DeltaAngle(euler.x, 0f)) > 0.1f || Mathf.Abs(Mathf.DeltaAngle(euler.z, 0f)) > 0.1f)
        {
            EditorGUILayout.HelpBox("Only its turn about up counts: the props stand upright on the levelled ground.", MessageType.Info);
        }
    }

    /// <summary>A lake's water level as built (and a Fixed Level started from it, not from 0), and a warning when its
    /// shore crosses itself.</summary>
    private static void DrawLake(LakeFeature lake)
    {
        Transform root = lake.GeneratedRoot(false);
        Transform water = root != null ? root.Find("Water") : null;
        if (water != null)
        {
            EditorGUILayout.LabelField("Water level", $"{water.position.y:0.00} m" + (lake.FixedLevel ? "" : " (from its lowest shore)"));
            if (lake.FixedLevel && Mathf.Approximately(lake.Level, 0f) && Mathf.Abs(water.position.y) > 0.01f)
            {
                var serialized = new SerializedObject(lake);
                serialized.FindProperty("level").floatValue = water.position.y; // where the water stands now: no flood, no dig
                serialized.ApplyModifiedProperties();
            }
        }

        if (lake.Spline != null && lake.Spline.Count >= 3)
        {
            var points = new System.Collections.Generic.List<Vector2>();
            for (int k = 0; k < lake.Spline.Count; k++)
            {
                Vector3 p = lake.transform.TransformPoint((Vector3)lake.Spline[k].Position);
                points.Add(new Vector2(p.x, p.z));
            }

            if (LakeBuilder.SelfCrossing(points))
            {
                EditorGUILayout.HelpBox("The shore crosses itself: move its knots so the outline does not cross. No water is made until then.", MessageType.Warning);
            }
        }
    }

    /// <summary>A wall's knots: what stands at each (nothing, a post, a gate), and a note when its kit lacks the piece.</summary>
    private static void DrawWallKnots(WallFeature wall)
    {
        if (wall.Kit == null)
        {
            EditorGUILayout.HelpBox("Set a Kit (Data/World/Wall Kits) for its pieces.", MessageType.Warning);
            return;
        }

        int knots = wall.Spline != null ? wall.Spline.Count : 0;
        if (knots == 0)
        {
            return;
        }

        EditorGUILayout.LabelField(new GUIContent("At the knots", "What stands at each knot: nothing, a post or a gate"), EditorStyles.boldLabel);
        using (new EditorGUI.IndentLevelScope())
        {
            for (int k = 0; k < knots; k++)
            {
                WallFeature.Knot now = wall.KindAt(k);
                var chosen = (WallFeature.Knot)EditorGUILayout.EnumPopup(k == 0 ? "Start" : k == knots - 1 && !wall.Spline.Closed ? "End" : $"Knot {k}", now);
                if (chosen != now)
                {
                    Undo.RecordObject(wall, "Wall Knot");
                    wall.KnotKinds.Resize(knots);
                    wall.KnotKinds[k] = (int)chosen;
                    EditorUtility.SetDirty(wall);
                    WorldBuilder.Schedule(0.05);
                }
            }
        }

        bool wantsPosts = Enumerable.Range(0, knots).Any(k => wall.KindAt(k) == WallFeature.Knot.Post);
        bool wantsGates = Enumerable.Range(0, knots).Any(k => wall.KindAt(k) == WallFeature.Knot.Gate);
        if (wantsGates && wall.Kit.Gates.Count == 0)
        {
            EditorGUILayout.HelpBox($"{wall.Kit.name} has no gate piece: Gate knots are left open ({wall.OpeningWidth:0.#} m).", MessageType.Info);
        }

        if (wantsPosts && wall.Kit.Posts.Count == 0)
        {
            EditorGUILayout.HelpBox($"{wall.Kit.name} has no post piece: its sections meet at those knots" +
                                    (wall.Kit.Gap < 0f ? " and share their end posts." : "."), MessageType.None);
        }
    }

    /// <summary>Stable Spots: how many of its objects were edited by hand (kept through rebuilds), and how many of those
    /// edits the last build found no spot for (the shape changed there).</summary>
    private static void DrawHandEdits(WorldFeature feature)
    {
        if (!feature.StableSpots)
        {
            EditorGUILayout.HelpBox("Objects removed, replaced or moved by hand are made again by the next rebuild. Turn on " +
                                    "Stable Spots to keep such hand edits (the objects are laid out anew once).", MessageType.None);
            return;
        }

        (int count, int unmatched) = FeatureEdits.Count(feature);
        if (count == 0)
        {
            EditorGUILayout.HelpBox("No hand edits. Remove, replace or move its objects (World: Select, or the Move tool) " +
                                    "and they stay that way through rebuilds.", MessageType.None);
            return;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            string text = unmatched > 0 ? $"{count} hand edit(s); {unmatched} no longer apply (the shape changed there)"
                : unmatched < 0 ? $"{count} hand edit(s) (build to check they still apply)" : $"{count} hand edit(s), all applied";
            EditorGUILayout.LabelField(text, EditorStyles.miniLabel);
            if (unmatched > 0 && GUILayout.Button(new GUIContent("Clear those", "Forget the edits whose spots are no longer made"), EditorStyles.miniButtonLeft, GUILayout.Width(80f)))
            {
                FeatureEdits.Clear(feature, true);
            }

            if (GUILayout.Button(new GUIContent("Clear all", "Forget every hand edit: the next build makes everything as the builder would"),
                                 unmatched > 0 ? EditorStyles.miniButtonRight : EditorStyles.miniButton, GUILayout.Width(64f)))
            {
                FeatureEdits.Clear(feature, false);
                WorldBuilder.Rebuild(feature); // its hand edits are not in its fingerprint: nothing else would build it again
            }
        }
    }

    /// <summary>A texture stamp's height map, checked: readable, linear, and smooth enough.</summary>
    private static void DrawHeightMapCheck(StampFeature stamp)
    {
        Texture2D map = stamp.HeightMap;
        if (map == null)
        {
            EditorGUILayout.HelpBox("Set a Height Map (white high, black low): the stamp is flat without one.", MessageType.Warning);
            return;
        }

        var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(map)) as TextureImporter;
        if (!map.isReadable)
        {
            EditorGUILayout.HelpBox("The height map is not readable: the stamp stays flat. Turn on Read/Write in its import settings.", MessageType.Error);
        }

        if (importer != null && importer.sRGBTexture)
        {
            EditorGUILayout.HelpBox("The height map is imported as sRGB colour: its heights are bent. Turn sRGB off.", MessageType.Warning);
        }

        bool eightBit = map.format == TextureFormat.RGBA32 || map.format == TextureFormat.RGB24 || map.format == TextureFormat.R8
                        || map.format == TextureFormat.Alpha8 || map.format == TextureFormat.ARGB32 || map.format == TextureFormat.BGRA32;
        float step = Mathf.Abs(stamp.Height) / 255f;
        if (eightBit && step > 0.05f)
        {
            EditorGUILayout.HelpBox($"8-bit height map: steps of {step * 100f:0} cm show as terraces. Use a 16-bit (R16) map for this height.", MessageType.Warning);
        }
    }

    /// <summary>
    /// The stamp's shape over its footprint as a wire mesh, drawn as it is moved, turned or sized (the ground follows on the
    /// build after the drag): its rise above its own position (its base).
    /// </summary>
    private static void PreviewStamp(StampFeature stamp)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        const int n = 24;
        var builder = new StampBuilder(stamp);
        var points = new Vector3[n + 1, n + 1];
        for (int j = 0; j <= n; j++)
        {
            for (int i = 0; i <= n; i++)
            {
                var local = new Vector3((i / (float)n - 0.5f) * stamp.Size.x, 0f, (j / (float)n - 0.5f) * stamp.Size.y);
                Vector3 world = stamp.transform.TransformPoint(local);
                (float share, float weight) = builder.At(new Vector2(world.x, world.z));
                // The shape from its base (its object's height): the ground under it already holds its last build.
                float rise = stamp.Height * stamp.transform.lossyScale.y * share * weight;
                points[i, j] = new Vector3(world.x, weight > 0f ? stamp.transform.position.y + rise + 0.05f : float.NaN, world.z);
            }
        }

        Handles.color = new Color(1f, 0.8f, 0.35f, 0.55f);
        for (int j = 0; j <= n; j++)
        {
            for (int i = 0; i <= n; i++)
            {
                if (float.IsNaN(points[i, j].y)) continue;
                if (i < n && !float.IsNaN(points[i + 1, j].y)) Handles.DrawLine(points[i, j], points[i + 1, j]);
                if (j < n && !float.IsNaN(points[i, j + 1].y)) Handles.DrawLine(points[i, j], points[i, j + 1]);
            }
        }
    }

    private static string HowTo(WorldFeature feature) => feature switch
    {
        StampFeature _ => "Move, turn and size it with the Move, Rotate and Scale tools (or Size below): the ground follows. " +
                          "Add puts the shape on the ground as it is; Raise and Lower only raise or lower it; Set levels it to the shape.",
        RiverFeature _ => "Draw from the source to the mouth: the water runs from the first knot to the last and never uphill. " +
                          "Drag the white dots beside the knots to make it wider or narrower.",
        PathFeature _ => "Draw along the path. Drag the white dots beside the knots to vary its width.",
        CliffFeature _ => "Draw where the face should stand; the high side is on the left of the drawing direction (inside, " +
                          "for a closed loop). Drag the white dots above the knots to vary the height.",
        BiomeArea area when area.Biome != null => $"Draw a loop around the area. It is painted with {area.Biome.name} (ground, plants and props) " +
                          "and fills with the layers below, regrowing when a river or path moves through it.",
        BiomeArea _ => "Draw a loop around the area. It fills with the layers below, regrowing when a river or path moves through it. " +
                       "Give it a Biome to paint its ground and grow its plants too.",
        RavineFeature _ => "Draw along the floor of the ravine: it is cut the depth below the ground, with walls on both sides.",
        OverpassFeature _ => "Draw from one bank to the other, across the valley: a deck of the bank's ground is laid at the banks' height " +
                             "over the line, with rock under it. The valley under it is left as it is.",
        GroundPaintArea _ => "Draw a loop around the ground to paint: its rules paint it by steepness, height and hollows.",
        _ => "",
    };

    private void OnSceneGUI()
    {
        var feature = (WorldFeature)target;
        if (feature.Spline == null)
        {
            return;
        }

        if (feature is StampFeature stamp)
        {
            PreviewStamp(stamp); // its outline is its footprint: moved with the Move tool, not by its knots
            return;
        }

        if (feature is SetPieceFeature || feature is SculptLayerFeature)
        {
            DrawOutline(feature); // an outline it keeps itself (its footprint): no knots to drag
            return;
        }

        if (drawing != feature)
        {
            DrawOutline(feature); // while drawing, the Scene view hook draws it
            KnotHandles(feature);
            KnotEditing(feature);
        }

        if (feature is LakeFeature lake && drawing != feature)
        {
            LevelHandle(lake);
        }
    }

    // A lake's water level, dragged up or down in the Scene view (it then stays where it is put: Fixed Level).
    private static void LevelHandle(LakeFeature lake)
    {
        Transform root = lake.GeneratedRoot(false);
        Transform water = root != null ? root.Find("Water") : null;
        if (water == null)
        {
            return;
        }

        Vector3 at = water.position;
        float size = HandleUtility.GetHandleSize(at);
        Handles.color = new Color(0.35f, 0.7f, 1f, 0.95f);
        EditorGUI.BeginChangeCheck();
        Vector3 moved = Handles.Slider(at, Vector3.up, size * 0.9f, Handles.ArrowHandleCap, 0.05f);
        Handles.Label(at + Vector3.up * size * 1.05f, $"water {moved.y:0.00} m" + (lake.FixedLevel ? " (fixed)" : ""), EditorStyles.whiteMiniLabel);
        if (EditorGUI.EndChangeCheck())
        {
            var serialized = new SerializedObject(lake);
            serialized.FindProperty("fixedLevel").boolValue = true;
            serialized.FindProperty("level").floatValue = moved.y;
            serialized.ApplyModifiedProperties(); // the World Builder waits for the handle's release, then builds
            Undo.RecordObject(water, "Lake Level");
            water.position = moved; // the sheet follows at once; the basin on release
        }
    }

    // ------------------------------------------------------------------ drawing

    private static void DrawMode(WorldFeature feature)
    {
        Event e = Event.current;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        HandleUtility.AddDefaultControl(id);
        Handles.BeginGUI();
        GUI.Label(new Rect(10, 10, 640, 22), feature.IsArea
            ? "Click to add points · click the first point (or Enter) to close the loop and build · Backspace removes the last · near another line it snaps (Ctrl: don't)"
            : "Click to add points · Backspace removes the last · Enter builds it · near another line's point or line it snaps (Ctrl: don't)",
            EditorStyles.helpBox);
        Handles.EndGUI();

        // Where the next point would go: a line from the last point to the ground under the mouse.
        Spline spline = feature.Spline;
        Vector3 hover = default;
        bool hovering = e.type == EventType.Repaint && MouseGround(e.mousePosition, feature.gameObject.scene, out hover);
        if (hovering)
        {
            if (SnapPoint(feature, e.mousePosition, hover, out Vector3 snapped, out bool onKnot))
            {
                // Where the point will go: a ring on the other line's knot (filled) or on its line.
                hover = snapped;
                float ring = HandleUtility.GetHandleSize(hover) * 0.12f;
                Handles.color = onKnot ? new Color(1f, 0.85f, 0.2f, 0.95f) : new Color(0.4f, 0.9f, 1f, 0.95f);
                Handles.DrawWireDisc(hover + Vector3.up * 0.3f, Vector3.up, ring, 2.5f);
                if (onKnot) Handles.DrawSolidDisc(hover + Vector3.up * 0.3f, Vector3.up, ring * 0.45f);
            }
        }

        if (spline.Count > 0 && hovering)
        {
            Vector3 last = feature.transform.TransformPoint((Vector3)spline[spline.Count - 1].Position);
            Handles.color = new Color(1f, 1f, 1f, 0.8f);
            Handles.DrawDottedLine(last + Vector3.up * 0.3f, hover + Vector3.up * 0.3f, 4f);
            if (feature.IsArea && spline.Count >= 2)
            {
                Vector3 first = feature.transform.TransformPoint((Vector3)spline[0].Position);
                Handles.DrawDottedLine(hover + Vector3.up * 0.3f, first + Vector3.up * 0.3f, 2f);
            }
        }

        if (e.type == EventType.MouseMove || (e.type == EventType.KeyDown || e.type == EventType.KeyUp) && e.keyCode is
                KeyCode.LeftControl or KeyCode.RightControl or KeyCode.LeftCommand or KeyCode.RightCommand)
        {
            SceneView.RepaintAll(); // and Ctrl pressed or let go: the snap ring shows or goes at once
        }

        if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
        {
            if (e.keyCode == KeyCode.Escape) CancelDrawing(); else Finish(feature);
            e.Use();
            return;
        }

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Backspace && feature.Spline.Count > 0)
        {
            Undo.RecordObject(feature.Container, "Remove Point");
            feature.Spline.RemoveAt(feature.Spline.Count - 1);
            e.Use();
            return;
        }

        if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && MouseGround(e.mousePosition, feature.gameObject.scene, out Vector3 point))
        {
            // Clicking the first point of an area closes its loop.
            if (feature.IsArea && feature.Spline.Count >= 3)
            {
                Vector3 first = feature.transform.TransformPoint((Vector3)feature.Spline[0].Position);
                if (HandleUtility.DistanceToCircle(first, HandleUtility.GetHandleSize(first) * 0.15f) <= 0f)
                {
                    Finish(feature);
                    e.Use();
                    return;
                }
            }

            if (SnapPoint(feature, e.mousePosition, point, out Vector3 snapped, out _))
            {
                point = snapped; // a fork or a ford meets the other line exactly
            }

            Undo.RecordObject(feature.Container, "Add Point");
            Vector3 local = feature.transform.InverseTransformPoint(point);
            feature.Spline.Add(new BezierKnot(new float3(local.x, local.y, local.z)), TangentMode.AutoSmooth);
            e.Use();
        }
    }

    // ------------------------------------------------------------------ snapping while drawing

    /// <summary>How near, on screen, a new point must be to another line's knot or line to go onto it.</summary>
    internal const float SnapPixels = 12f;

    private static System.Collections.Generic.List<WorldFeature> snapTargets;
    private static double snapTargetsAt;

    /// <summary>World Tools review round 3: a new point near another feature's knot goes onto that knot, else near its line
    /// onto the line (as Unreal's landscape splines join an existing control point), so the Haven's forks and fords meet
    /// exactly instead of by eye. Ctrl places it freely. Only the line kinds (paths, rivers, walls, ravines, cliffs, lake and
    /// island shores) in the same scene, not biome or paint areas or the rectangles of stamps and set pieces (the code
    /// review: a path pulled onto an unseen area edge); the one drawn is left out. The point stays on the ground: only
    /// its place is taken from the other line, not that line's knot height.</summary>
    private static bool SnapPoint(WorldFeature drawing, Vector2 mouse, Vector3 ground, out Vector3 snapped, out bool onKnot)
    {
        snapped = ground;
        onKnot = false;
        if (EditorGUI.actionKey)
        {
            return false;
        }

        if (snapTargets == null || EditorApplication.timeSinceStartup - snapTargetsAt > 2.0)
        {
            snapTargets = WorldBuilder.LiveFeatures();
            snapTargetsAt = EditorApplication.timeSinceStartup;
        }

        Camera camera = Camera.current;
        // A cheap first cut in metres, well past 12 px here: wider as the view grazes the ground (a point Δ along the view
        // moves only Δ·sin(angle) on screen), plus a little for knots above or below today's ground.
        float grazing = camera != null ? Mathf.Abs(Vector3.Dot(camera.transform.forward, Vector3.up)) : 1f;
        float near = HandleUtility.GetHandleSize(ground) * 1.5f / Mathf.Max(grazing, 0.05f) + 3f;
        var knots = new System.Collections.Generic.List<(Vector2 Screen, Vector3 World)>();
        var segments = new System.Collections.Generic.List<(Vector2 A, Vector2 B, Vector3 WorldA, Vector3 WorldB)>();
        foreach (WorldFeature other in snapTargets)
        {
            if (other == null || other == drawing || other.gameObject.scene != drawing.gameObject.scene || !SnapsTo(other))
            {
                continue;
            }

            Spline spline = other.Spline;
            for (int i = 0; i < spline.Count; i++)
            {
                Vector3 world = other.transform.TransformPoint((Vector3)spline[i].Position);
                if (Flat(world - ground) <= near && InFront(camera, world))
                {
                    knots.Add((HandleUtility.WorldToGUIPoint(world), world));
                }
            }

            Vector3[] points = SampledOutline(other).Line.Points;
            for (int i = 1; i < points.Length; i++)
            {
                Vector3 a = points[i - 1], b = points[i];
                if (Mathf.Min(Flat(a - ground), Flat(b - ground)) <= near + Flat(b - a) && InFront(camera, a) && InFront(camera, b))
                {
                    segments.Add((HandleUtility.WorldToGUIPoint(a), HandleUtility.WorldToGUIPoint(b), a, b));
                }
            }
        }

        if (!Snap(mouse, knots, segments, SnapPixels, out snapped, out onKnot))
        {
            return false;
        }

        snapped.y = GroundHeight(drawing.gameObject.scene, snapped, snapped.y);
        return true;
    }

    /// <summary>The line kinds a new point may snap onto.</summary>
    internal static bool SnapsTo(WorldFeature feature) =>
        feature is PathFeature or RiverFeature or WallFeature or RavineFeature or CliffFeature or LakeFeature or IslandFeature;

    // The terrain's height at a point's place in this scene (as it is now), else the height given.
    private static float GroundHeight(UnityEngine.SceneManagement.Scene scene, Vector3 at, float otherwise)
    {
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (terrain.terrainData == null || WorldBuilder.NotGround(terrain))
            {
                continue; // the ground, not an overpass's deck over it
            }

            Vector3 corner = terrain.transform.position, size = terrain.terrainData.size;
            if (terrain.gameObject.scene == scene && at.x >= corner.x && at.z >= corner.z && at.x <= corner.x + size.x && at.z <= corner.z + size.z)
            {
                return terrain.SampleHeight(at) + corner.y;
            }
        }

        return otherwise;
    }

    private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

    private static bool InFront(Camera camera, Vector3 world) => camera == null || camera.WorldToViewportPoint(world).z > 0f;

    /// <summary>The snapping rule itself, on screen points: the nearest knot within <paramref name="pixels"/> wins over any
    /// line; else the nearest point on a line within it. False when nothing is that near.</summary>
    internal static bool Snap(Vector2 mouse, System.Collections.Generic.IReadOnlyList<(Vector2 Screen, Vector3 World)> knots,
                              System.Collections.Generic.IReadOnlyList<(Vector2 A, Vector2 B, Vector3 WorldA, Vector3 WorldB)> segments,
                              float pixels, out Vector3 snapped, out bool onKnot)
    {
        snapped = default;
        onKnot = false;
        float best = pixels;
        foreach ((Vector2 screen, Vector3 world) in knots)
        {
            float d = (screen - mouse).magnitude;
            if (d <= best)
            {
                best = d;
                snapped = world;
                onKnot = true;
            }
        }

        if (onKnot)
        {
            return true;
        }

        bool found = false;
        foreach ((Vector2 a, Vector2 b, Vector3 worldA, Vector3 worldB) in segments)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(mouse - a, ab) / ab.sqrMagnitude) : 0f;
            float d = (a + ab * t - mouse).magnitude;
            if (d <= best)
            {
                best = d;
                snapped = Vector3.Lerp(worldA, worldB, t);
                found = true;
            }
        }

        return found;
    }

    private static void Finish(WorldFeature feature)
    {
        drawing = null;
        if (feature.IsArea && feature.Spline.Count >= 3 && !feature.Spline.Closed)
        {
            Undo.RecordObject(feature.Container, "Close Area");
            feature.Spline.Closed = true;
        }

        WorldBuilder.Schedule(0.05);
    }

    // ------------------------------------------------------------------ shape previews

    // The side a sample's "left" points to, flat (left of the direction of travel).
    private static Vector3 LeftOf(SplineLine line, int i)
    {
        Vector2 d = line.Directions[i];
        return new Vector3(-d.y, 0f, d.x);
    }

    /// <summary>The cliff before (and after) it is built: its face as a see-through wall at its height along the line,
    /// and the edge of its plateau on the high side (raised) or the foot of the cut on the low side.</summary>
    private static void PreviewCliff(CliffFeature cliff, SplineLine line, Color colour)
    {
        int n = line.Count;
        var foot = new Vector3[n];
        var top = new Vector3[n];
        var far = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 high = LeftOf(line, i) * (cliff.High == CliffFeature.HighSide.Left ? 1f : -1f);
            float h = cliff.Height * cliff.HeightAtKnots.Evaluate(line.KnotT[i], line.KnotCount, line.Closed);
            Vector3 p = line.Points[i];
            if (cliff.Shape == CliffFeature.Shaping.Raise)
            {
                foot[i] = p - high * cliff.FaceDepth * 0.5f;
                top[i] = p + high * cliff.FaceDepth * 0.5f + Vector3.up * h;
                // Its top runs back to the plateau's edge; with a back slope the ground falls away to its level by BackReach.
                far[i] = cliff.BackSlope > 0f ? top[i] + high * cliff.BackReach(h) - Vector3.up * h : top[i] + high * cliff.Plateau;
            }
            else
            {
                top[i] = p + high * cliff.FaceDepth * 0.5f;
                foot[i] = p - high * cliff.FaceDepth * 0.5f - Vector3.up * h;
                far[i] = foot[i] - high * 4f;
            }
        }

        Wall(foot, top, colour);
        Handles.color = new Color(colour.r, colour.g, colour.b, 0.55f);
        Handles.DrawDottedLines(Pairs(top, far, 4), 3f);
        Handles.DrawAAPolyLine(2f, far);
        Label(top, $"{cliff.Height:0.#} m {(cliff.Shape == CliffFeature.Shaping.Raise ? "high" : "deep")}");
    }

    /// <summary>The ravine before (and after) it is built: both walls as see-through faces from the ground down to its
    /// floor, and the floor's edges, at the depth and widths it is set to.</summary>
    private static void PreviewRavine(RavineFeature ravine, SplineLine line, Color colour)
    {
        int n = line.Count;
        var floorL = new Vector3[n];
        var floorR = new Vector3[n];
        var rimL = new Vector3[n];
        var rimR = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 left = LeftOf(line, i);
            float half = 0.5f * ravine.FloorWidth * ravine.WidthAtKnots.Evaluate(line.KnotT[i], line.KnotCount, line.Closed);
            float depth = ravine.Depth * ravine.DepthAtKnots.Evaluate(line.KnotT[i], line.KnotCount, line.Closed);
            Vector3 p = line.Points[i];
            floorL[i] = p + left * half - Vector3.up * depth;
            floorR[i] = p - left * half - Vector3.up * depth;
            rimL[i] = p + left * (half + ravine.WallRun);
            rimR[i] = p - left * (half + ravine.WallRun);
        }

        Wall(floorL, rimL, colour);
        Wall(floorR, rimR, colour);
        Handles.color = new Color(colour.r, colour.g, colour.b, 0.8f);
        Handles.DrawAAPolyLine(2f, floorL);
        Handles.DrawAAPolyLine(2f, floorR);
        Label(floorL, $"{ravine.Depth:0.#} m deep, floor {ravine.FloorWidth:0.#} m");
    }

    // A see-through face between two lines, with its edges and a few uprights.
    private static void Wall(Vector3[] lower, Vector3[] upper, Color colour)
    {
        Handles.color = new Color(colour.r, colour.g, colour.b, 0.18f);
        for (int i = 0; i + 1 < lower.Length; i++)
        {
            Handles.DrawAAConvexPolygon(lower[i], lower[i + 1], upper[i + 1], upper[i]);
        }

        Handles.color = new Color(colour.r, colour.g, colour.b, 0.9f);
        Handles.DrawAAPolyLine(2.5f, upper);
        Handles.DrawAAPolyLine(1.5f, lower);
        Handles.color = new Color(colour.r, colour.g, colour.b, 0.5f);
        Handles.DrawLines(Pairs(lower, upper, 4));
    }

    // Line pairs from a to b at every step-th sample (and the last), for Handles.DrawLines.
    private static Vector3[] Pairs(Vector3[] a, Vector3[] b, int step)
    {
        var pairs = new System.Collections.Generic.List<Vector3>();
        for (int i = 0; i < a.Length; i += step)
        {
            pairs.Add(a[i]);
            pairs.Add(b[i]);
        }

        pairs.Add(a[a.Length - 1]);
        pairs.Add(b[b.Length - 1]);
        return pairs.ToArray();
    }

    private static void Label(Vector3[] along, string text)
    {
        Handles.Label(along[along.Length / 2] + Vector3.up * 0.5f, text, EditorStyles.whiteMiniLabel);
    }

    /// <summary>The colour a feature is outlined in (and marked with in World Tools' list).</summary>
    public static Color ColourOf(WorldFeature feature) => feature switch
    {
        RiverFeature _ => new Color(0.3f, 0.7f, 1f),
        PathFeature _ => new Color(0.95f, 0.8f, 0.45f),
        CliffFeature _ => new Color(1f, 0.55f, 0.35f),
        RavineFeature _ => new Color(0.85f, 0.45f, 0.3f),
        OverpassFeature _ => new Color(0.75f, 0.9f, 1f),
        GroundPaintArea _ => new Color(0.8f, 0.7f, 1f),
        _ => new Color(0.5f, 1f, 0.5f),
    };

    /// <summary>The ground under the mouse on the feature's own scene's terrains (another open scene can lie on the same
    /// coordinates: the Haven and the prologue do), through an overpass's deck: features are drawn on the ground.</summary>
    private static bool MouseGround(Vector2 mouse, UnityEngine.SceneManagement.Scene scene, out Vector3 point)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
        float best = float.MaxValue;
        point = Vector3.zero;
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (terrain.gameObject.scene != scene || WorldBuilder.NotGround(terrain))
            {
                continue;
            }

            var collider = terrain.GetComponent<TerrainCollider>();
            if (collider != null && collider.Raycast(ray, out RaycastHit hit, 5000f) && hit.distance < best)
            {
                best = hit.distance;
                point = hit.point;
            }
        }

        return best < float.MaxValue;
    }

    // ------------------------------------------------------------------ outline and handles

    private static readonly System.Collections.Generic.Dictionary<WorldFeature, (int Version, SplineLine Line, Vector3[] Drawn)> outlines =
        new System.Collections.Generic.Dictionary<WorldFeature, (int, SplineLine, Vector3[])>();

    private static (SplineLine Line, Vector3[] Drawn) SampledOutline(WorldFeature feature)
    {
        // A cheap fingerprint of what the outline is drawn from: its knots and the feature's place.
        int version = feature.transform.localToWorldMatrix.GetHashCode();
        Spline spline = feature.Spline;
        version = version * 31 + spline.Count + (spline.Closed ? 7 : 0);
        for (int i = 0; i < spline.Count; i++)
        {
            BezierKnot knot = spline[i];
            version = version * 31 + knot.Position.GetHashCode();
            version = version * 31 + knot.TangentOut.GetHashCode() + knot.Rotation.GetHashCode();
        }

        if (outlines.TryGetValue(feature, out var known) && known.Version == version)
        {
            return (known.Line, known.Drawn);
        }

        if (outlines.Count > 512)
        {
            outlines.Clear();
        }

        SplineLine line = SplineLine.Sample(feature.Container, 1.5f);
        Vector3[] drawn = line.Points.Select(p => p + Vector3.up * 0.3f).ToArray();
        outlines[feature] = (version, line, drawn);
        return (line, drawn);
    }

    /// <summary>A river's or path's widths at its knots (it may be wider at some); null for a feature that is one width all along,
    /// as an overpass is. (An overpass was taken for a path here: it threw on every Scene view repaint while drawn or selected, 12-11.)</summary>
    internal static KnotValues WidthsAtKnots(WorldFeature feature) => feature switch
    {
        RiverFeature river => river.WidthAtKnots,
        PathFeature path => path.WidthAtKnots,
        _ => null,
    };

    private static void DrawOutline(WorldFeature feature)
    {
        if (feature.Spline.Count < 2)
        {
            return;
        }

        // Sampled again only when the line or its place changed, not on every Scene view event (the review's A9).
        (SplineLine line, Vector3[] drawn) = SampledOutline(feature);
        Color colour = ColourOf(feature);
        Handles.color = colour;
        Handles.DrawAAPolyLine(3f, drawn);
        switch (feature)
        {
            case CliffFeature cliff:
                PreviewCliff(cliff, line, colour);
                return;
            case RavineFeature ravine:
                PreviewRavine(ravine, line, colour);
                return;
        }
        float half = feature switch
        {
            RiverFeature river => river.Width * 0.5f,
            PathFeature path => path.Width * 0.5f,
            OverpassFeature overpass => overpass.Width * 0.5f,
            _ => 0f,
        };
        if (half <= 0f)
        {
            return;
        }

        KnotValues widths = WidthsAtKnots(feature);
        var left = new Vector3[line.Count];
        var right = new Vector3[line.Count];
        for (int i = 0; i < line.Count; i++)
        {
            Vector2 d = line.Directions[i];
            float scale = widths != null ? widths.Evaluate(line.KnotT[i], line.KnotCount, line.Closed) : 1f;
            Vector3 side = new Vector3(-d.y, 0f, d.x) * (half * scale);
            left[i] = line.Points[i] + side + Vector3.up * 0.3f;
            right[i] = line.Points[i] - side + Vector3.up * 0.3f;
        }

        Handles.color = new Color(colour.r, colour.g, colour.b, 0.6f);
        Handles.DrawAAPolyLine(2f, left);
        Handles.DrawAAPolyLine(2f, right);
    }

    private static void KnotHandles(WorldFeature feature)
    {
        Spline spline = feature.Spline;
        Transform t = feature.transform;
        // No Resize here: filling a generated path's empty list with 1s as it was looked at changed its fingerprint and rebuilt
        // the Haven (the review's A2). A missing value already counts as 1; adding or removing a knot keeps them in step.
        for (int i = 0; i < spline.Count; i++)
        {
            Vector3 position = t.TransformPoint((Vector3)spline[i].Position);
            float normalised = spline.Count > 1 ? spline.ConvertIndexUnit(i, PathIndexUnit.Knot, PathIndexUnit.Normalized) : 0f;
            Vector3 tangent = t.TransformDirection((Vector3)spline.EvaluateTangent(normalised));
            Vector3 flat = new Vector3(tangent.x, 0f, tangent.z);
            Vector3 left = flat.sqrMagnitude > 1e-6f ? Vector3.Cross(Vector3.up, flat.normalized) * -1f : Vector3.left;
            float size = HandleUtility.GetHandleSize(position) * 0.09f;
            Handles.color = Color.white;
            switch (feature)
            {
                case RiverFeature river:
                    Slide(feature, river.WidthAtKnots, i, position, left, river.Width * 0.5f, size, "Change River Width");
                    break;
                case PathFeature path:
                    Slide(feature, path.WidthAtKnots, i, position, left, path.Width * 0.5f, size, "Change Path Width");
                    break;
                case CliffFeature cliff:
                    Slide(feature, cliff.HeightAtKnots, i, position, Vector3.up, cliff.Height, size, "Change Cliff Height");
                    break;
                case RavineFeature ravine:
                    Slide(feature, ravine.WidthAtKnots, i, position, left, ravine.FloorWidth * 0.5f + ravine.WallRun, size, "Change Ravine Width");
                    Slide(feature, ravine.DepthAtKnots, i, position, Vector3.down, ravine.Depth, size, "Change Ravine Depth");
                    break;
            }
        }
    }

    // The knot picked for Delete (World mode's own knot editing: the review's B4), and its feature.
    private static WorldFeature pickedFeature;
    private static int pickedKnot = -1;

    /// <summary>Knots edited in World mode, without switching to the Splines tools: drag a knot (it stays on the ground), click
    /// one to pick it and press Delete to take it out, Ctrl-click the line to put a knot in there.</summary>
    private static void KnotEditing(WorldFeature feature)
    {
        Spline spline = feature.Spline;
        SplineContainer container = feature.Container;
        // The Splines tools (Edit Knots) draw their own: not both.
        if (spline == null || container == null || ToolManager.activeContextType == typeof(SplineToolContext))
        {
            return;
        }

        Transform t = feature.transform;
        Event e = Event.current;
        for (int i = 0; i < spline.Count; i++)
        {
            Vector3 position = t.TransformPoint((Vector3)spline[i].Position);
            float size = HandleUtility.GetHandleSize(position) * 0.07f;
            bool picked = pickedFeature == feature && pickedKnot == i;
            Handles.color = picked ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 1f, 1f, 0.85f);
            EditorGUI.BeginChangeCheck();
            var moved = Handles.FreeMoveHandle(position, size, Vector3.zero, Handles.SphereHandleCap);
            if (EditorGUI.EndChangeCheck())
            {
                pickedFeature = feature;
                pickedKnot = i;
                // Onto the ground under where it was dragged (a knot in the air would lift the path off the terrain).
                Vector3 onGround = WorldGround.TryGround(new Vector2(moved.x, moved.z), out Vector3 ground, out _) ? ground : moved;
                Undo.RecordObject(container, "Move Knot");
                BezierKnot knot = spline[i];
                knot.Position = t.InverseTransformPoint(onGround);
                spline[i] = knot;
                EditorUtility.SetDirty(container);
            }

            if (e.type == EventType.MouseDown && e.button == 0 && HandleUtility.nearestControl != 0
                && Vector2.Distance(HandleUtility.WorldToGUIPoint(position), e.mousePosition) < 10f)
            {
                pickedFeature = feature;
                pickedKnot = i;
            }
        }

        // Delete takes the picked knot out (a line keeps two, an area three).
        int least = feature.IsArea ? 3 : 2;
        if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) && pickedFeature == feature
            && pickedKnot >= 0 && pickedKnot < spline.Count && spline.Count > least)
        {
            Undo.RecordObject(container, "Delete Knot");
            spline.RemoveAt(pickedKnot);
            EditorUtility.SetDirty(container);
            pickedKnot = -1;
            e.Use();
        }

        // Ctrl-click on the line puts a knot in there, its tangents fitted so the line keeps its shape.
        if (e.type == EventType.MouseDown && e.button == 0 && (e.control || e.command) && !e.alt && spline.Count >= 2)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            Ray local = new Ray(t.InverseTransformPoint(ray.origin), t.InverseTransformDirection(ray.direction));
            float distance = SplineUtility.GetNearestPoint(spline, local, out Unity.Mathematics.float3 nearest, out float along);
            Vector3 world = t.TransformPoint((Vector3)nearest);
            if (Vector2.Distance(HandleUtility.WorldToGUIPoint(world), e.mousePosition) < 14f && distance < float.MaxValue)
            {
                Undo.RecordObject(container, "Insert Knot");
                int curve = spline.SplineToCurveT(along, out _);
                float3 forward = spline.EvaluateTangent(along);
                var knot = new BezierKnot(nearest, float3.zero, float3.zero,
                    math.lengthsq(forward) > 1e-8f ? quaternion.LookRotationSafe(math.normalize(forward), math.up()) : quaternion.identity);
                int index = Mathf.Clamp(curve + 1, 0, spline.Count);
                spline.Insert(index, knot, TangentMode.AutoSmooth); // its values (width, height...) join in step (WorldBuilder)
                EditorUtility.SetDirty(container);
                pickedFeature = feature;
                pickedKnot = index;
                e.Use();
            }
        }
    }

    private static void Slide(WorldFeature feature, KnotValues values, int knot, Vector3 origin, Vector3 axis, float unit, float size, string undo)
    {
        Vector3 handle = origin + axis * (unit * values[knot]);
        Handles.DrawDottedLine(origin, handle, 3f);
        EditorGUI.BeginChangeCheck();
        Vector3 moved = Handles.Slider(handle, axis, size, Handles.DotHandleCap, 0f);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(feature, undo);
            values[knot] = Mathf.Max(0.1f, Vector3.Dot(moved - origin, axis) / Mathf.Max(unit, 0.01f));
            EditorUtility.SetDirty(feature);
            WorldBuilder.Schedule(0.35);
        }
    }
}

/// <summary>The World Terrain Inspector: build now, rebuild everything, auto-paint from rules, the world terrain
/// material, NavMesh, and what the last build did.</summary>
[CustomEditor(typeof(WorldTerrain))]
public sealed class WorldTerrainEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var world = (WorldTerrain)target;
        var terrain = world.GetComponent<Terrain>();
        DrawDefaultInspector();
        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Build Now", "Build whatever changed")))
            {
                WorldBuilder.BuildNow();
            }

            if (GUILayout.Button(new GUIContent("Rebuild Everything", "Every terrain, feature and area from scratch")))
            {
                WorldBuilder.RebuildActiveScene(true);
            }
        }

        using (new EditorGUI.DisabledScope(world.PaintRules == null))
        {
            if (GUILayout.Button(new GUIContent("Auto-Paint with Rules", "Paint the whole terrain by its shape, then let the features paint over it")))
            {
                WorldPaint.Apply(terrain, world.PaintRules);
                WorldBuilder.RebuildTerrain(terrain);
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Dark Forest Look", "The Mossy Forest: tessellated terrain material with its rock, its grounds and paint rules")))
            {
                UseLook(world, terrain, false);
            }

            if (GUILayout.Button(new GUIContent("Haven Look", "The Forest Lake: tessellated terrain material with its rock, its grounds and meadow paint rules")))
            {
                UseLook(world, terrain, true);
            }
        }

        if (GUILayout.Button("Rebake NavMesh"))
        {
            Debug.Log("World Builder: " + WorldBuilder.RebakeNavMesh());
        }

        if (world.Stash != null)
        {
            EditorGUILayout.HelpBox($"Ground kept under features: {world.Stash.HeightCount} height, {world.Stash.AlphaCount} paint and " +
                                    $"{world.Stash.DetailCount} grass cells, {world.Stash.Trees.Count} trees.\n" +
                                    $"Features built here: {world.BuiltFeatures.Count}.\nLast build: {WorldBuilder.LastReport}", MessageType.None);
        }
    }

    /// <summary>The look's terrain material (tessellated, with its rock on steep ground), its ground layers and its paint
    /// rules: the Mossy Forest of the raids, or the Haven's Forest Lake.</summary>
    public static void UseLook(WorldTerrain world, Terrain terrain, bool haven) =>
        UseLook(world, terrain, haven ? WorldLook.ForestLake : WorldLook.MossyForest);

    public static void UseLook(WorldTerrain world, Terrain terrain, WorldLook look)
    {
        WorldAssets.EnsureAll();
        TerrainData data = terrain.terrainData;
        Undo.RecordObjects(new Object[] { world, terrain, data }, "World Terrain Look");
        TerrainPaintRules rules = look.Rules(look.PaintLooks[0]);
        world.PaintRules = rules;
        if (rules != null)
        {
            // The rules' grounds join the terrain's layers, so the rules (and the brush) can paint them.
            var wanted = new System.Collections.Generic.HashSet<TerrainLayer>(rules.Rules.Select(rule => rule.layer).Where(layer => layer != null));
            foreach (TerrainLayer layer in wanted)
            {
                if (TerrainLayerSlots.Ensure(data, layer, wanted) < 0) // at most 16; a full terrain gives an unpainted slot or none
                {
                    Debug.LogWarning($"World Terrain Look: {terrain.name} already paints {TerrainLayerSlots.Max} ground layers, the most a " +
                                     $"terrain holds; {layer.name} is left out, so its rule paints nothing.", terrain);
                }
            }
        }

        terrain.basemapDistance = Mathf.Max(terrain.basemapDistance, 1000f);
        Material template = look.TerrainTemplate;
        if (template != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(data)))
        {
            // The terrain gets its own tessellated material from the look (TerrainDisplacementEditor copies it in).
            terrain.materialTemplate = template;
            TerrainDisplacementEditor.Apply(terrain);
            Debug.Log($"{terrain.name}: {look.Name} look; rock: {TerrainRock.PaintSteepGround(terrain, look)}.", terrain);
        }
        else
        {
            terrain.materialTemplate = WorldAssets.TerrainMaterial(look == WorldLook.ForestLake);
            Debug.LogWarning("World Terrain: save the terrain's TerrainData as an asset to give it tessellation.", terrain);
        }

        EditorUtility.SetDirty(terrain);
    }
}

/// <summary>Cliff Kit Inspector: Measure Pieces works out each piece's facing and size from its mesh.</summary>
[CustomEditor(typeof(CliffKit))]
public sealed class CliffKitEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        if (GUILayout.Button(new GUIContent("Measure Pieces", "Find each piece's finished side and its size from the mesh")))
        {
            var kit = (CliffKit)target;
            Undo.RecordObject(kit, "Measure Pieces");
            foreach (CliffKit.Piece piece in kit.Pieces)
            {
                WorldAssets.Measure(piece);
            }

            EditorUtility.SetDirty(kit);
        }
    }
}
