using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds one <see cref="WorldFeature"/> for the World Builder, in stages called in feature order: Prepare (sample the
/// spline; read the ground shaped so far), Heights, Paint, ClearDetails / ClearsTree (grass and terrain trees), then,
/// after the terrain is written, Objects (meshes and placed objects under the feature's Generated child).
/// </summary>
public abstract class FeatureBuilder
{
    protected const float SampleStep = 0.5f;

    public readonly WorldFeature Feature;
    public SplineLine Line { get; protected set; }
    protected System.Random Random;

    protected FeatureBuilder(WorldFeature feature)
    {
        Feature = feature;
    }

    public static FeatureBuilder For(WorldFeature feature) => feature switch
    {
        RiverFeature river => new RiverBuilder(river),
        PathFeature path => new PathBuilder(path),
        CliffFeature cliff => new CliffBuilder(cliff),
        RavineFeature ravine => new RavineBuilder(ravine),
        BiomeArea area => new AreaBuilder(area),
        GroundPaintArea paint => new GroundPaintBuilder(paint),
        StampFeature stamp => new StampBuilder(stamp),
        WallFeature wall => new WallBuilder(wall),
        LakeFeature lake => new LakeBuilder(lake),
        IslandFeature island => new IslandBuilder(island),
        SetPieceFeature piece => new SetPieceBuilder(piece),
        SculptLayerFeature sculpt => new SculptLayerBuilder(sculpt),
        ErosionFeature erosion => new ErosionBuilder(erosion),
        OverpassFeature overpass => new OverpassBuilder(overpass),
        _ => null,
    };

    /// <summary>Terrain layers this feature paints (the builder adds missing ones to the terrain first).</summary>
    public virtual IEnumerable<TerrainLayer> PaintLayers
    {
        get { yield break; }
    }

    /// <summary>Plant prefabs this feature grows as terrain details (the builder adds missing ones to the terrain first).</summary>
    public virtual IEnumerable<GameObject> DetailPrefabs
    {
        get { yield break; }
    }

    public virtual void Prepare(WorldSampler ground)
    {
        Line = SplineLine.Sample(Feature.Container, SampleStep);
        Random = new System.Random(Feature.Seed);
    }

    public virtual void Heights(HeightLayer layer) { }

    public virtual void Paint(PaintLayer layer) { }

    public virtual void ClearDetails(ClearLayer layer) { }

    public virtual bool ClearsTree(Vector2 xz) => false;

    public virtual void Objects(Transform root, BuildContext context) { }

    /// <summary>Distance (metres) from the feature's edge (water's edge, path edge, cliff face); 0 inside it,
    /// infinity for features that have none.</summary>
    public virtual float EdgeDistance(Vector2 xz) => float.PositiveInfinity;

    /// <summary>Runs <paramref name="cell"/> for every grid cell within <paramref name="reach"/> of the line.</summary>
    protected void ForField(TerrainGrid grid, RectInt clip, float reach, System.Action<int, int, float, int, float, int> cell)
    {
        LineField field = LineField.Build(Line, grid, reach, clip);
        int x0 = Mathf.Max(field.Rect.xMin, clip.xMin), x1 = Mathf.Min(field.Rect.xMax, clip.xMax);
        int y0 = Mathf.Max(field.Rect.yMin, clip.yMin), y1 = Mathf.Min(field.Rect.yMax, clip.yMax);
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                int i = field.IndexOf(x, y);
                float d = field.Distance[i];
                if (!float.IsPositiveInfinity(d))
                {
                    cell(x, y, d, field.Segment[i], field.Fraction[i], field.Side[i]);
                }
            }
        }
    }

    /// <summary>A moving average over <paramref name="window"/> samples each side, repeated <paramref name="passes"/> times.</summary>
    protected static float[] Smoothed(float[] values, int window, int passes)
    {
        float[] current = (float[])values.Clone();
        for (int pass = 0; pass < passes; pass++)
        {
            var next = new float[current.Length];
            for (int i = 0; i < current.Length; i++)
            {
                float sum = 0f;
                int count = 0;
                for (int k = -window; k <= window; k++)
                {
                    int j = Mathf.Clamp(i + k, 0, current.Length - 1);
                    sum += current[j];
                    count++;
                }

                next[i] = sum / count;
            }

            current = next;
        }

        return current;
    }

    /// <summary>Random palette objects scattered beside the line: <paramref name="offset"/> picks the signed distance
    /// from the line (metres) for a sample; <paramref name="accept"/> can refuse a ground point.</summary>
    protected int ScatterAlong(ScatterPalette palette, float per10m, Transform root, BuildContext context,
                               System.Func<int, float, float> offset, System.Func<Vector3, bool> accept, float extraSink = 0f)
    {
        if (palette == null || per10m <= 0f || Line.Length <= 0f)
        {
            return 0;
        }

        if (palette.rules != null && palette.rules.on)
        {
            System.Func<Vector3, bool> own = accept;
            accept = ground => (own == null || own(ground)) && BrushFilter.Accepts(palette, ground); // the palette's ground rules
        }

        if (Feature.StableSpots)
        {
            return ScatterAlongSpots(palette, per10m, root, context, offset, accept, extraSink);
        }

        int wanted = Mathf.RoundToInt(Line.Length / 10f * per10m);
        int placed = 0;
        for (int attempt = 0; attempt < wanted * 4 && placed < wanted; attempt++)
        {
            float along = (float)Random.NextDouble() * Line.Length;
            int segment = SegmentAt(along, out float f);
            Vector2 direction = Line.Directions[segment];
            Vector2 left = new Vector2(-direction.y, direction.x);
            float across = offset(segment, f);
            Vector2 xz = SplineLine.Flat(Line.PointAt(segment, f)) + left * across;
            ScatterPalette.Entry entry = palette.Pick(Random);
            // Kept clear by its own size too: a 4-6 m boulder kept only the palette's 1 m and landed in its neighbour, and one mined
            // left the other's collider standing in it (17 pairs in the Haven's ravines, 2026-11-29).
            float clear = entry != null ? Mathf.Max(palette.spacing * 0.5f, WorldScatter.Footprint(entry)) : 0f;
            if (entry == null || !context.Spacing.IsFree(xz, clear) ||
                !WorldGround.TryGround(xz, out Vector3 ground, out Vector3 normal) || (accept != null && !accept(ground)))
            {
                continue;
            }

            WorldScatter.Place(entry, ground, normal, root, Random, extraSink);
            context.Spacing.Add(xz, clear);
            placed++;
        }

        return placed;
    }

    // Stable Spots: each stage (a palette's scatter along the line) is cut into steps per knot span, and each step has its
    // own random numbers, from the seed, the stage, the span and the step. Moving one knot changes only the two spans
    // beside it; a hand edit on a step's object stays with that step (FeatureEdits).
    private Transform spotsRoot;
    private readonly Dictionary<string, int> spotStages = new Dictionary<string, int>();

    private int ScatterAlongSpots(ScatterPalette palette, float per10m, Transform root, BuildContext context,
                                  System.Func<int, float, float> offset, System.Func<Vector3, bool> accept, float extraSink)
    {
        if (root != spotsRoot)
        {
            spotsRoot = root;
            spotStages.Clear();
        }

        // The stage: the palette (by its asset id, so renaming it keeps the edits), numbered when one builder scatters the
        // same palette twice.
        string id = UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(palette, out string guid, out long _) ? guid.Substring(0, 8) : palette.name.Replace(' ', '_'); // no spaces in a key
        spotStages.TryGetValue(id, out int repeat);
        spotStages[id] = repeat + 1;
        string stage = repeat == 0 ? id : id + "#" + repeat;
        int stageHash = SpotRandom.Hash(stage);

        SampleSpans();
        float step = 10f / per10m;
        int placed = 0;
        System.Random shared = Random;
        try
        {
            for (int span = 0; span < SpanCount; span++)
            {
                float length = Length(span);
                if (length <= 0.01f)
                {
                    continue;
                }

                int steps = Mathf.Max(1, Mathf.RoundToInt(length / step));
                float each = length / steps;
                // Known by its knots' ids: a knot inserted elsewhere leaves this span's spots and their hand edits alone.
                string spanName = Feature.SpanName(span, (span + 1) % Feature.Spline.Count);
                int spanHash = int.TryParse(spanName, out int number) ? number : SpotRandom.Hash(spanName); // a numbered span: its old seed
                for (int i = 0; i < steps; i++)
                {
                    System.Random random = SpotRandom.For(Feature.Seed, stageHash, spanHash, i);
                    Random = random; // what the builder's offset and accept draw comes from the spot too
                    for (int attempt = 0; attempt < 3; attempt++) // as the shared stream tried again, a few times per step
                    {
                        float along = (i + (float)random.NextDouble()) * each;
                        Vector2 at = SplineLine.Flat(PointAt(span, along));
                        Vector2 direction = (SplineLine.Flat(PointAt(span, along + 0.25f)) - SplineLine.Flat(PointAt(span, along - 0.25f))).normalized;
                        Line.Nearest(at, out int segment, out float f); // the line's own values there (a path's width)
                        Vector2 left = new Vector2(-direction.y, direction.x);
                        Vector2 xz = at + left * offset(segment, f);
                        ScatterPalette.Entry entry = palette.Pick(random);
                        float clear = entry != null ? Mathf.Max(palette.spacing * 0.5f, WorldScatter.Footprint(entry)) : 0f;
                        if (entry == null || !context.Spacing.IsFree(xz, clear) ||
                            !WorldGround.TryGround(xz, out Vector3 ground, out Vector3 normal) || (accept != null && !accept(ground)))
                        {
                            continue;
                        }

                        // A cleared spot keeps its room: nothing else grows into the gap made by hand.
                        if (FeatureEdits.Place($"{stage}:{spanName}:{i}", entry, ground, normal, root, random, extraSink) != null)
                        {
                            placed++;
                        }

                        context.Spacing.Add(xz, clear);
                        break;
                    }
                }
            }
        }
        finally
        {
            Random = shared;
        }

        return placed;
    }

    /// <summary>How far along the line each knot is (the first at 0, the last at the length; a closed loop ends where it
    /// started).</summary>
    protected float[] KnotAlong()
    {
        int spans = Line.Closed ? Line.KnotCount : Line.KnotCount - 1;
        var along = new float[Mathf.Max(spans, 0) + 1];
        int sample = 0;
        for (int k = 1; k < along.Length; k++)
        {
            while (sample + 1 < Line.Count && Line.KnotT[sample + 1] < k)
            {
                sample++;
            }

            if (sample + 1 >= Line.Count)
            {
                along[k] = Line.Length;
                continue;
            }

            float t0 = Line.KnotT[sample], t1 = Line.KnotT[sample + 1];
            float f = t1 > t0 ? Mathf.Clamp01((k - t0) / (t1 - t0)) : 0f;
            along[k] = Mathf.Lerp(Line.Along[sample], Line.Along[sample + 1], f);
        }

        along[along.Length - 1] = Line.Length;
        return along;
    }

    // Each span between two knots sampled on its own, from exactly one knot to the next (world points and the flat
    // distance along it): a span ends exactly at its knots and stays bit for bit as it is unless its own two knots change.
    // The whole line sampled at even steps cut corners short and moved every span a little when any knot moved, which
    // was enough to tip a spot at its spacing limit to its next try a metre away.
    private readonly List<(Vector3[] Points, float[] Along)> spanLines = new List<(Vector3[], float[])>();

    /// <summary>Samples every span on its own (SpanCount, Length, PointAt after this).</summary>
    protected void SampleSpans()
    {
        spanLines.Clear();
        UnityEngine.Splines.Spline spline = Feature.Spline;
        Matrix4x4 toWorld = Feature.Container.transform.localToWorldMatrix;
        int spans = spline == null || spline.Count < 2 ? 0 : spline.Closed ? spline.Count : spline.Count - 1;
        for (int s = 0; s < spans; s++)
        {
            UnityEngine.Splines.BezierCurve curve = spline.GetCurve(s);
            float rough = Vector3.Distance(toWorld.MultiplyPoint3x4(curve.P0), toWorld.MultiplyPoint3x4(curve.P3)) +
                          Vector3.Distance(toWorld.MultiplyPoint3x4(curve.P1), toWorld.MultiplyPoint3x4(curve.P2));
            int count = Mathf.Clamp(Mathf.CeilToInt(rough / 0.1f) + 1, 2, 4000);
            var points = new Vector3[count];
            var along = new float[count];
            for (int i = 0; i < count; i++)
            {
                points[i] = toWorld.MultiplyPoint3x4((Vector3)UnityEngine.Splines.CurveUtility.EvaluatePosition(curve, i / (float)(count - 1)));
                along[i] = i == 0 ? 0f : along[i - 1] + Vector2.Distance(SplineLine.Flat(points[i - 1]), SplineLine.Flat(points[i]));
            }

            spanLines.Add((points, along));
        }
    }

    protected int SpanCount => spanLines.Count;

    protected float Length(int span) => spanLines[span].Along[spanLines[span].Along.Length - 1];

    protected Vector3 SpanStart(int span) => spanLines[span].Points[0];

    protected Vector3 SpanEnd(int span) => spanLines[span].Points[spanLines[span].Points.Length - 1];

    /// <summary>The point <paramref name="distance"/> metres (flat) along a span from its first knot; before its start or
    /// past its end the span's first or last stretch goes on straight.</summary>
    protected Vector3 PointAt(int span, float distance)
    {
        (Vector3[] points, float[] along) = spanLines[span];
        float length = along[along.Length - 1];
        if (distance < 0f || distance > length)
        {
            bool before = distance < 0f;
            Vector3 end = before ? points[0] : points[points.Length - 1];
            Vector3 inner = before ? points[Mathf.Min(1, points.Length - 1)] : points[Mathf.Max(0, points.Length - 2)];
            Vector3 outward = new Vector3(end.x - inner.x, 0f, end.z - inner.z);
            return outward.sqrMagnitude > 1e-8f ? end + outward.normalized * (before ? -distance : distance - length) : end;
        }

        int lo = 0, hi = along.Length - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (along[mid] <= distance) lo = mid; else hi = mid;
        }

        float gap = along[hi] - along[lo];
        return Vector3.Lerp(points[lo], points[hi], gap > 1e-6f ? (distance - along[lo]) / gap : 0f);
    }

    /// <summary>For a closed outline: runs <paramref name="cell"/> for every grid cell of the rectangle within
    /// <paramref name="band"/> metres of the outline (signed distance, below zero inside) and for every cell deeper inside
    /// (signed = -infinity), the inside found row by row from the outline's crossings: no distances measured there.</summary>
    protected void ForArea(TerrainGrid grid, RectInt rect, float band, System.Action<int, int, float> cell)
    {
        var near = new HashSet<int>();
        ForField(grid, rect, band, (x, y, d, s, f, side) =>
        {
            near.Add(y * grid.Resolution + x);
            cell(x, y, side > 0 ? -d : d);
        });

        List<Vector2> outline = LoopOutline(0.5f);
        var crossings = new List<float>();
        for (int y = rect.yMin; y < rect.yMax; y++)
        {
            float z = grid.World(0, y).y;
            crossings.Clear();
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
                if ((a.y <= z) != (b.y <= z))
                {
                    crossings.Add(a.x + (z - a.y) / (b.y - a.y) * (b.x - a.x));
                }
            }

            crossings.Sort();
            for (int c = 0; c + 1 < crossings.Count; c += 2)
            {
                RectInt span = grid.Cells(Rect.MinMaxRect(crossings[c], z, crossings[c + 1], z));
                for (int x = Mathf.Max(span.xMin, rect.xMin); x < Mathf.Min(span.xMax, rect.xMax); x++)
                {
                    float wx = grid.World(x, y).x;
                    if (wx >= crossings[c] && wx <= crossings[c + 1] && !near.Contains(y * grid.Resolution + x))
                    {
                        cell(x, y, float.NegativeInfinity);
                    }
                }
            }
        }
    }

    /// <summary>A closed outline as points about <paramref name="spacing"/> metres apart, against the clock seen from above.</summary>
    protected List<Vector2> LoopOutline(float spacing)
    {
        var points = new List<Vector2>();
        foreach (Vector3 p in Line.Points)
        {
            Vector2 flat = SplineLine.Flat(p);
            if (points.Count == 0 || Vector2.Distance(points[points.Count - 1], flat) >= spacing)
            {
                points.Add(flat);
            }
        }

        while (points.Count > 3 && Vector2.Distance(points[0], points[points.Count - 1]) < spacing * 0.5f)
        {
            points.RemoveAt(points.Count - 1); // the loop's end is its start
        }

        if (SignedArea(points) < 0f)
        {
            points.Reverse();
        }

        return points;
    }

    protected static float SignedArea(IList<Vector2> points)
    {
        float area = 0f;
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 a = points[i], b = points[(i + 1) % points.Count];
            area += a.x * b.y - b.x * a.y;
        }

        return area * 0.5f;
    }

    protected int SegmentAt(float along, out float fraction)
    {
        float[] a = Line.Along;
        int lo = 0, hi = a.Length - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (a[mid] <= along)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        float span = a[hi] - a[lo];
        fraction = span > 1e-6f ? Mathf.Clamp01((along - a[lo]) / span) : 0f;
        return lo;
    }
}

/// <summary>What the object stage of a build shares: spacing between everything placed, the other builders (for
/// keep-away distances) and the terrains' paint for ground rules.</summary>
public sealed class BuildContext
{
    public readonly WorldScatter.Spacing Spacing = new WorldScatter.Spacing();
    public readonly List<FeatureBuilder> Builders = new List<FeatureBuilder>();
    private readonly Dictionary<Terrain, float[,,]> alphamaps = new Dictionary<Terrain, float[,,]>();

    /// <summary>Weight of the given layers on the ground at a point (0-1).</summary>
    public float GroundWeight(Vector2 xz, TerrainLayer[] layers)
    {
        Terrain terrain = WorldGround.TerrainAt(xz);
        if (terrain == null || layers == null || layers.Length == 0)
        {
            return 1f;
        }

        TerrainData data = terrain.terrainData;
        if (!alphamaps.TryGetValue(terrain, out float[,,] maps))
        {
            maps = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
            alphamaps[terrain] = maps;
        }

        Vector2 g = TerrainGrid.Alphas(terrain).GridPosition(xz);
        int x = Mathf.Clamp(Mathf.RoundToInt(g.x), 0, data.alphamapWidth - 1);
        int y = Mathf.Clamp(Mathf.RoundToInt(g.y), 0, data.alphamapHeight - 1);
        float weight = 0f;
        TerrainLayer[] terrainLayers = data.terrainLayers;
        for (int l = 0; l < terrainLayers.Length; l++)
        {
            if (System.Array.IndexOf(layers, terrainLayers[l]) >= 0)
            {
                weight += maps[y, x, l];
            }
        }

        return weight;
    }

    public float DistanceTo<T>(Vector2 xz) where T : FeatureBuilder
    {
        float best = float.PositiveInfinity;
        foreach (FeatureBuilder builder in Builders)
        {
            if (builder is T)
            {
                best = Mathf.Min(best, builder.EdgeDistance(xz));
            }
        }

        return best;
    }
}
