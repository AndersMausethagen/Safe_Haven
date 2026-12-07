using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Builds a <see cref="WallFeature"/>: posts or gates at its knots, and each span between them filled exactly with the
/// kit's sections end to end (stretched within the kit's limit, as Unreal's spline meshes fit a spline), every piece set
/// on the ground under its two ends (tilted with the slope as far as the kit says, the rest sunk). Shapes no ground; clears
/// the grass and trees under the line.
/// </summary>
public sealed class WallBuilder : FeatureBuilder
{
    private readonly WallFeature wall;
    private float halfDepth = 0.5f;

    public WallBuilder(WallFeature wall) : base(wall)
    {
        this.wall = wall;
    }

    /// <summary>A piece measured in the line's frame (turned to run along +z): where it starts and ends along the line,
    /// its middle across it, its bottom and depth. Metres at the prefab's own scale.</summary>
    public readonly struct Run
    {
        public readonly Quaternion Turn;
        public readonly float Start, End, Across, Bottom, Depth;
        public readonly int LengthAxis; // the prefab's own axis it is long along (0 x, 2 z)

        public Run(Quaternion turn, float start, float end, float across, float bottom, float depth, int lengthAxis)
        {
            Turn = turn;
            Start = start;
            End = end;
            Across = across;
            Bottom = bottom;
            Depth = depth;
            LengthAxis = lengthAxis;
        }

        public float Length => End - Start;
        public bool Valid => Length > 0.01f;
    }

    private static readonly Dictionary<(GameObject, float), Run> runs = new Dictionary<(GameObject, float), Run>();

    /// <summary>Measures a piece from its meshes (the first LOD only): which way it is long, and its extent turned to run
    /// along +z, then turned by <paramref name="turn"/> degrees more.</summary>
    public static Run Measure(GameObject prefab, float turn)
    {
        if (prefab == null)
        {
            return default;
        }

        if (runs.TryGetValue((prefab, turn), out Run known))
        {
            return known;
        }

        var points = new List<Vector3>();
        Matrix4x4 toRoot = Matrix4x4.Scale(prefab.transform.localScale) * prefab.transform.worldToLocalMatrix;
        LODGroup lods = prefab.GetComponentInChildren<LODGroup>(true);
        IEnumerable<Renderer> renderers = lods != null && lods.GetLODs().Length > 0
            ? lods.GetLODs()[0].renderers
            : prefab.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
            {
                continue;
            }

            Bounds b = filter.sharedMesh.bounds;
            Matrix4x4 m = toRoot * renderer.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                points.Add(m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            }
        }

        if (points.Count == 0)
        {
            return runs[(prefab, turn)] = default;
        }

        Bounds own = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 p in points) own.Encapsulate(p);
        int axis = own.size.x > own.size.z ? 0 : 2;
        // Long along x: turned a quarter so x runs along +z.
        Quaternion rotation = Quaternion.Euler(0f, turn, 0f) * (axis == 0 ? Quaternion.Euler(0f, -90f, 0f) : Quaternion.identity);
        Bounds line = new Bounds(rotation * points[0], Vector3.zero);
        foreach (Vector3 p in points) line.Encapsulate(rotation * p);
        return runs[(prefab, turn)] = new Run(rotation, line.min.z, line.max.z, line.center.x, line.min.y, line.size.x, axis);
    }

    /// <summary>Forgets the measured pieces (a prefab was edited).</summary>
    public static void ForgetMeasures() => runs.Clear();

    // Each span between two knots sampled on its own, from exactly one knot to the next (world points and the distance
    // along it): a span ends exactly at its knots, and stays as it is unless its own knots change (the whole line sampled
    // at even steps cut corners short and moved every span a little when any knot moved).
    private readonly List<(Vector3[] Points, float[] Along)> spanLines = new List<(Vector3[], float[])>();

    public override void Prepare(WorldSampler ground)
    {
        base.Prepare(ground);
        spanLines.Clear();
        Spline spline = Feature.Spline;
        Matrix4x4 toWorld = Feature.Container.transform.localToWorldMatrix;
        int spans = spline == null || spline.Count < 2 ? 0 : spline.Closed ? spline.Count : spline.Count - 1;
        for (int s = 0; s < spans; s++)
        {
            BezierCurve curve = spline.GetCurve(s);
            float rough = Vector3.Distance(toWorld.MultiplyPoint3x4(curve.P0), toWorld.MultiplyPoint3x4(curve.P3)) +
                          Vector3.Distance(toWorld.MultiplyPoint3x4(curve.P1), toWorld.MultiplyPoint3x4(curve.P2));
            int count = Mathf.Clamp(Mathf.CeilToInt(rough / 0.1f) + 1, 2, 4000);
            var points = new Vector3[count];
            var along = new float[count];
            for (int i = 0; i < count; i++)
            {
                points[i] = toWorld.MultiplyPoint3x4((Vector3)CurveUtility.EvaluatePosition(curve, i / (float)(count - 1)));
                along[i] = i == 0 ? 0f : along[i - 1] + Vector3.Distance(Flat(points[i - 1]), Flat(points[i]));
            }

            spanLines.Add((points, along));
        }

        halfDepth = 0.5f;
        if (wall.Kit == null)
        {
            return;
        }

        foreach (List<WallKit.Piece> list in new[] { wall.Kit.Sections, wall.Kit.Posts, wall.Kit.Gates })
        {
            foreach (WallKit.Piece piece in list)
            {
                Run run = Measure(piece.prefab, piece.turn);
                if (run.Valid) halfDepth = Mathf.Max(halfDepth, run.Depth * 0.5f);
            }
        }
    }

    public override void ClearDetails(ClearLayer layer)
    {
        if (!wall.ClearGrass || wall.Kit == null)
        {
            return;
        }

        ForField(layer.Grid, layer.Rect, halfDepth + 0.6f, (x, y, d, s, f, side) =>
        {
            if (d < halfDepth + 0.3f)
            {
                layer.Clear[layer.IndexOf(x, y)] = true;
            }
        });
    }

    public override bool ClearsTree(Vector2 xz) => wall.RemoveTrees && wall.Kit != null && Line.Nearest(xz, out _, out _) < halfDepth + 1f;

    public override float EdgeDistance(Vector2 xz) =>
        wall.Kit == null ? float.PositiveInfinity : Mathf.Max(0f, Line.Nearest(xz, out _, out _) - halfDepth);

    public override void Objects(Transform root, BuildContext context)
    {
        WallKit kit = wall.Kit;
        int spans = spanLines.Count;
        if (kit == null || spans == 0)
        {
            return;
        }

        int knots = Feature.Spline.Count;
        bool closed = Feature.Spline.Closed;
        // What stands at each knot, and how much of the line it takes (half each side).
        var halfAt = new float[knots];
        for (int k = 0; k < knots; k++)
        {
            WallFeature.Knot kind = wall.KindAt(k);
            List<WallKit.Piece> list = kind == WallFeature.Knot.Gate ? kit.Gates : kind == WallFeature.Knot.Post ? kit.Posts : null;
            if (list == null || list.Count == 0)
            {
                continue;
            }

            System.Random random = SpotRandom.For(Feature.Seed, 1000 + k, 0, 0);
            WallKit.Piece piece = WallKit.Pick(list, random);
            Run run = piece != null ? Measure(piece.prefab, piece.turn) : default;
            if (!run.Valid)
            {
                continue;
            }

            halfAt[k] = run.Length * 0.5f;
            // Centred on its knot, facing the way the line runs through it (from a little before it to a little after), upright.
            float reach = Mathf.Max(halfAt[k], 0.25f);
            int before = k > 0 ? k - 1 : closed ? spans - 1 : -1;
            int after = k < spans ? k : -1;
            Vector3 middle = after >= 0 ? spanLines[after].Points[0] : spanLines[before].Points[spanLines[before].Points.Length - 1];
            Vector3 a = before >= 0 ? PointAt(before, Length(before) - reach) : middle;
            Vector3 b = after >= 0 ? PointAt(after, reach) : middle;
            Vector3 way = new Vector3(b.x - a.x, 0f, b.z - a.z).normalized;
            Lay((kind == WallFeature.Knot.Gate ? "G:" : "P:") + k, piece.prefab, run,
                middle - way * halfAt[k], middle + way * halfAt[k], 0f, kit.Sink, root);
        }

        for (int span = 0; span < spans; span++)
        {
            int next = (span + 1) % knots;
            // Beside a post or gate the gap is kept but never an overlap (that is for sections sharing their own posts).
            float beside = Mathf.Max(0f, kit.Gap);
            float from = halfAt[span] + (halfAt[span] > 0f ? beside : 0f);
            float to = Length(span) - halfAt[next] - (halfAt[next] > 0f ? beside : 0f);
            Fill(span, from, to, kit, root);
        }
    }

    // Sections end to end from `from` to `to` (metres along the line), stretched alike to fill it exactly.
    private void Fill(int span, float from, float to, WallKit kit, Transform root)
    {
        float room = to - from;
        if (room < 0.2f || kit.Sections.Count == 0)
        {
            return;
        }

        System.Random random = SpotRandom.For(Feature.Seed, span, 0, 0);
        var chosen = new List<(WallKit.Piece Piece, Run Run)>();
        float total = 0f;
        for (int guard = 0; guard < 500 && total + kit.Gap * chosen.Count < room; guard++)
        {
            WallKit.Piece piece = WallKit.Pick(kit.Sections, random);
            if (piece == null) return;
            bool flip = kit.FlipSome && random.NextDouble() < 0.5;
            Run run = Measure(piece.prefab, piece.turn + (flip ? 180f : 0f));
            if (!run.Valid) return;
            chosen.Add((piece, run));
            total += run.Length;
        }

        // The last piece in or out, whichever stretches the rest less.
        float Stretch(int count, float length) => (room - kit.Gap * (count - 1)) / length;
        if (chosen.Count > 1)
        {
            float last = chosen[chosen.Count - 1].Run.Length;
            float with = Stretch(chosen.Count, total), without = Stretch(chosen.Count - 1, total - last);
            if (Mathf.Abs(Mathf.Log(without)) < Mathf.Abs(Mathf.Log(with)))
            {
                chosen.RemoveAt(chosen.Count - 1);
                total -= last;
            }
        }

        float stretch = Stretch(chosen.Count, total);
        if (stretch < 1f - kit.MaxStretch && chosen.Count == 1 && stretch < 0.5f)
        {
            return; // a gap too short for even a squeezed piece: left open
        }

        if (chosen.Count > 1)
        {
            stretch = Mathf.Clamp(stretch, 1f - kit.MaxStretch, 1f + kit.MaxStretch);
        }

        float at = from;
        for (int i = 0; i < chosen.Count; i++)
        {
            float length = chosen[i].Run.Length * stretch;
            Lay($"W:{span}:{i}", chosen[i].Piece.prefab, chosen[i].Run, PointAt(span, at), PointAt(span, at + length), kit.FollowSlope, kit.Sink, root, stretch);
            at += length + kit.Gap;
        }
    }

    /// <summary>
    /// Lays one piece from <paramref name="begin"/> to <paramref name="end"/> (points on the line; the ground height is
    /// read under each): turned to face along it, tilted with the slope between its ends by <paramref name="follow"/>, the
    /// rest sunk so neither end floats, stretched along its length by <paramref name="stretch"/>.
    /// </summary>
    private static GameObject Lay(string key, GameObject prefab, Run run, Vector3 begin, Vector3 end, float follow, float sink,
                                  Transform root, float stretch = 1f)
    {
        Vector3 flat = new Vector3(end.x - begin.x, 0f, end.z - begin.z);
        float across = flat.magnitude;
        if (across < 1e-3f)
        {
            return null;
        }

        float h0 = GroundAt(begin), h1 = GroundAt(end);
        float pitch = Mathf.Atan2(h1 - h0, across) * Mathf.Rad2Deg * follow;
        // The far end's bottom as tilted: everything goes down by any height it would float above the ground there.
        float drop = Mathf.Max(0f, h0 + Mathf.Tan(pitch * Mathf.Deg2Rad) * across - h1);
        Quaternion frame = Quaternion.LookRotation(flat / across, Vector3.up) * Quaternion.Euler(-pitch, 0f, 0f);
        Vector3 anchor = new Vector3(begin.x, h0 - drop - sink, begin.z);
        Vector3 position = anchor - frame * new Vector3(run.Across, run.Bottom, run.Start * stretch);
        Vector3 scale = prefab.transform.localScale;
        scale[run.LengthAxis] *= stretch;
        return FeatureEdits.PlaceAt(key, prefab, position, frame * run.Turn, scale, root);
    }

    private float Length(int span) => spanLines[span].Along[spanLines[span].Along.Length - 1];

    /// <summary>The point <paramref name="distance"/> metres (flat) along a span from its first knot.</summary>
    private Vector3 PointAt(int span, float distance)
    {
        (Vector3[] points, float[] along) = spanLines[span];
        distance = Mathf.Clamp(distance, 0f, along[along.Length - 1]);
        int lo = 0, hi = along.Length - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (along[mid] <= distance) lo = mid; else hi = mid;
        }

        float gap = along[hi] - along[lo];
        return Vector3.Lerp(points[lo], points[hi], gap > 1e-6f ? (distance - along[lo]) / gap : 0f);
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    private static float GroundAt(Vector3 point) =>
        WorldGround.TryGround(new Vector2(point.x, point.z), out Vector3 ground, out _) ? ground.y : point.y;
}
