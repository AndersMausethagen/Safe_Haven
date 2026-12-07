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

        float[] knotAlong = KnotAlong();
        float step = 10f / per10m;
        int placed = 0;
        System.Random shared = Random;
        try
        {
            for (int span = 0; span + 1 < knotAlong.Length; span++)
            {
                float from = knotAlong[span], length = knotAlong[span + 1] - from;
                if (length <= 0.01f)
                {
                    continue;
                }

                int steps = Mathf.Max(1, Mathf.RoundToInt(length / step));
                float each = length / steps;
                for (int i = 0; i < steps; i++)
                {
                    System.Random random = SpotRandom.For(Feature.Seed, stageHash, span, i);
                    Random = random; // what the builder's offset and accept draw comes from the spot too
                    for (int attempt = 0; attempt < 3; attempt++) // as the shared stream tried again, a few times per step
                    {
                        float along = from + (i + (float)random.NextDouble()) * each;
                        int segment = SegmentAt(along, out float f);
                        Vector2 direction = Line.Directions[segment];
                        Vector2 left = new Vector2(-direction.y, direction.x);
                        Vector2 xz = SplineLine.Flat(Line.PointAt(segment, f)) + left * offset(segment, f);
                        ScatterPalette.Entry entry = palette.Pick(random);
                        float clear = entry != null ? Mathf.Max(palette.spacing * 0.5f, WorldScatter.Footprint(entry)) : 0f;
                        if (entry == null || !context.Spacing.IsFree(xz, clear) ||
                            !WorldGround.TryGround(xz, out Vector3 ground, out Vector3 normal) || (accept != null && !accept(ground)))
                        {
                            continue;
                        }

                        // A cleared spot keeps its room: nothing else grows into the gap made by hand.
                        if (FeatureEdits.Place($"{stage}:{span}:{i}", entry, ground, normal, root, random, extraSink) != null)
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
