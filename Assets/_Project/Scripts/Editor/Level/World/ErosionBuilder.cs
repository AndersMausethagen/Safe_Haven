using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds an <see cref="ErosionFeature"/>: the ground under its footprint, as the features before it left it, is worn by
/// <see cref="TerrainErosion"/> once per build (on its first Heights, so a build that only prepares it for keep-away
/// distances costs nothing), and the change is laid on every terrain under it, so it runs across terrain seams. The result
/// is kept per feature by what went in: a build elsewhere on the same terrain, which feeds it the same ground, reuses it.
/// <para>The grid spans exactly the footprint (never sampling past it, where the built terrain already holds the last
/// wear), with one step on the ground both ways, so a stretched footprint wears at the ground's true slopes.</para>
/// </summary>
public sealed class ErosionBuilder : FeatureBuilder
{
    private const int MostRemembered = 32;

    private sealed class Run
    {
        public ulong Key;
        public float[] Change; // metres, at strength and faded at the edge
        public int Columns, Rows;
        public float StepX, StepY; // the feature's own units
    }

    // Per feature: what went in, and the change it gave.
    private static readonly Dictionary<EntityId, Run> lastRun = new Dictionary<EntityId, Run>();

    private readonly ErosionFeature erosion;
    private WorldSampler ground;
    private Run run; // null until worked out this build
    private Vector2 origin, scale;
    private Quaternion toLocal, toWorld;

    public ErosionBuilder(ErosionFeature erosion) : base(erosion)
    {
        this.erosion = erosion;
    }

    /// <summary>How long the last erosion that really ran took (ms), and whether the last one asked for was reused.</summary>
    public static long LastMilliseconds { get; private set; }
    public static bool LastReused { get; private set; }

    /// <summary>Lay the last worked-out wear, never work it out again (a stamp drag's preview: seconds of rain per frame,
    /// on ground the preview only partly shapes).</summary>
    public bool ReuseOnly { get; set; }

    public override IEnumerable<TerrainLayer> PaintLayers
    {
        get
        {
            if (erosion.Sediment != null) yield return erosion.Sediment;
            if (erosion.Worn != null) yield return erosion.Worn;
        }
    }

    public override void Prepare(WorldSampler ground)
    {
        base.Prepare(ground);
        this.ground = ground;
        run = null;
        // Read once per build: the transform is a native call, and every cell asks.
        Transform t = erosion.transform;
        origin = new Vector2(t.position.x, t.position.z);
        Vector3 s = t.lossyScale;
        scale = new Vector2(Mathf.Max(0.01f, Mathf.Abs(s.x)), Mathf.Max(0.01f, Mathf.Abs(s.z)));
        toWorld = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
        toLocal = Quaternion.Inverse(toWorld);
    }

    public override void Heights(HeightLayer layer)
    {
        if (erosion.Strength <= 0f || ground == null)
        {
            return;
        }

        if (run == null)
        {
            if (ReuseOnly)
            {
                if (!lastRun.TryGetValue(erosion.GetEntityId(), out run)) return;
            }
            else
            {
                WorkOut();
            }
        }

        ForEachCell(layer.Grid, layer.Rect, (x, y, metres) => layer.Set(x, y, layer.Get(x, y) + metres));
    }

    public override void Paint(PaintLayer layer)
    {
        if (run == null)
        {
            return; // not worked out this build (its heights weren't built): nothing to paint from
        }

        int sediment = layer.LayerIndex(erosion.Sediment), worn = layer.LayerIndex(erosion.Worn);
        if (sediment < 0 && worn < 0)
        {
            return;
        }

        ForEachCell(layer.Grid, layer.Rect, (x, y, metres) =>
        {
            if (metres > 0f) layer.Paint(x, y, sediment, metres / erosion.SedimentDepth);
            else layer.Paint(x, y, worn, -metres / erosion.WornDepth);
        });
    }

    private Vector2 ToLocal(Vector2 world)
    {
        Vector3 offset = toLocal * new Vector3(world.x - origin.x, 0f, world.y - origin.y);
        return new Vector2(offset.x / scale.x, offset.z / scale.y);
    }

    private Vector2 ToWorld(Vector2 local)
    {
        Vector3 w = toWorld * new Vector3(local.x * scale.x, 0f, local.y * scale.y);
        return new Vector2(origin.x + w.x, origin.y + w.z);
    }

    // The change at each cell of the grid inside the footprint (skipping where it is next to nothing).
    private void ForEachCell(TerrainGrid grid, RectInt clip, System.Action<int, int, float> cell)
    {
        Bounds b = Feature.WorldBounds();
        RectInt cells = grid.Cells(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z));
        for (int y = Mathf.Max(cells.yMin, clip.yMin); y < Mathf.Min(cells.yMax, clip.yMax); y++)
        {
            for (int x = Mathf.Max(cells.xMin, clip.xMin); x < Mathf.Min(cells.xMax, clip.xMax); x++)
            {
                float metres = ChangeAt(ToLocal(grid.World(x, y)));
                if (Mathf.Abs(metres) > 1e-4f)
                {
                    cell(x, y, metres);
                }
            }
        }
    }

    private float ChangeAt(Vector2 local)
    {
        Vector2 size = erosion.Size;
        float gx = (local.x + size.x * 0.5f) / run.StepX, gy = (local.y + size.y * 0.5f) / run.StepY;
        if (gx < 0f || gy < 0f || gx > run.Columns - 1 || gy > run.Rows - 1)
        {
            return 0f; // outside the footprint: never worn
        }

        int x0 = Mathf.Min((int)gx, run.Columns - 2), y0 = Mathf.Min((int)gy, run.Rows - 2);
        float fx = gx - x0, fy = gy - y0;
        int i = y0 * run.Columns + x0;
        float[] c = run.Change;
        return Mathf.Lerp(Mathf.Lerp(c[i], c[i + 1], fx), Mathf.Lerp(c[i + run.Columns], c[i + run.Columns + 1], fx), fy);
    }

    // The finest heightmap spacing of the terrains under the footprint (in its scene).
    private float TerrainSpacing()
    {
        Bounds b = Feature.WorldBounds();
        Rect area = Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
        float finest = float.MaxValue;
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            // Not an overpass's deck: its fine tile would change the grid, and so the valley's erosion, with the deck (12-11 review's 2).
            if (terrain != null && terrain.terrainData != null && terrain.gameObject.scene == Feature.gameObject.scene &&
                !WorldBuilder.NotGround(terrain) && WorldBuilder.FlatRect(terrain).Overlaps(area))
            {
                finest = Mathf.Min(finest, terrain.terrainData.heightmapScale.x);
            }
        }

        return finest < float.MaxValue ? finest : 1f;
    }

    // Samples the ground under the footprint, erodes it, and keeps the change, faded out over the edge's share and at the
    // feature's strength.
    private void WorkOut()
    {
        Vector2 size = erosion.Size;
        Vector2 onGround = new Vector2(size.x * scale.x, size.y * scale.y);
        float wanted = Mathf.Max(TerrainSpacing(), Mathf.Max(onGround.x, onGround.y) / Mathf.Max(16, erosion.Detail));
        int columns = Mathf.Max(4, Mathf.CeilToInt(onGround.x / wanted) + 1), rows = Mathf.Max(4, Mathf.CeilToInt(onGround.y / wanted) + 1);
        // Exactly across the footprint: the last column and row on its far edges, not a step past them.
        float stepX = size.x / (columns - 1), stepY = size.y / (rows - 1);
        float spacing = 0.5f * (stepX * scale.x + stepY * scale.y); // on the ground; both ways within a cell's rounding

        var heights = new float[columns * rows];
        var found = new bool[heights.Length];
        int missing = 0;
        Vector2 corner = -size * 0.5f;
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                int k = j * columns + i;
                found[k] = ground.TryHeight(ToWorld(corner + new Vector2(i * stepX, j * stepY)), out heights[k]);
                if (!found[k]) missing++;
            }
        }

        if (missing == heights.Length)
        {
            run = null;
            return; // no ground under it at all
        }

        if (missing > 0)
        {
            FillMissing(heights, found, columns, rows); // off the world's edge: no cliff for the rain to pour over
        }

        ulong key = Key(heights, columns, rows, stepX, stepY);
        EntityId id = erosion.GetEntityId();
        if (lastRun.TryGetValue(id, out Run last) && last.Key == key)
        {
            run = last;
            LastReused = true;
            return;
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var worn = (float[])heights.Clone();
        TerrainErosion.Erode(worn, columns, rows, spacing, erosion.Settings, Feature.Seed);
        float strength = Mathf.Clamp01(erosion.Strength), falloff = Mathf.Max(0.01f, erosion.Falloff);
        var change = new float[heights.Length];
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                int k = j * columns + i;
                if (!found[k]) continue; // no terrain there to wear
                float edge = Mathf.Min(Mathf.Min(i, columns - 1 - i) / (float)(columns - 1), Mathf.Min(j, rows - 1 - j) / (float)(rows - 1));
                change[k] = (worn[k] - heights[k]) * strength * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / falloff));
            }
        }

        if (lastRun.Count >= MostRemembered) lastRun.Clear(); // deleted features' results don't pile up
        run = new Run { Key = key, Change = change, Columns = columns, Rows = rows, StepX = stepX, StepY = stepY };
        lastRun[id] = run;
        LastMilliseconds = clock.ElapsedMilliseconds;
        LastReused = false;
    }

    // Each sample with no ground takes the mean of its neighbours that have some, spreading in from the ground's edge.
    private static void FillMissing(float[] heights, bool[] found, int columns, int rows)
    {
        var known = (bool[])found.Clone();
        bool any = true;
        for (int pass = 0; any && pass < columns + rows; pass++)
        {
            any = false;
            var next = (bool[])known.Clone();
            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < columns; i++)
                {
                    int k = j * columns + i;
                    if (known[k]) continue;
                    float sum = 0f;
                    int n = 0;
                    if (i > 0 && known[k - 1]) { sum += heights[k - 1]; n++; }
                    if (i < columns - 1 && known[k + 1]) { sum += heights[k + 1]; n++; }
                    if (j > 0 && known[k - columns]) { sum += heights[k - columns]; n++; }
                    if (j < rows - 1 && known[k + columns]) { sum += heights[k + columns]; n++; }
                    if (n == 0) { any = true; continue; }
                    heights[k] = sum / n;
                    next[k] = true;
                }
            }

            known = next;
        }
    }

    // FNV-1a over the ground (to the millimetre), the grid and everything that shapes the wear.
    private ulong Key(float[] heights, int columns, int rows, float stepX, float stepY)
    {
        ulong hash = 14695981039346656037UL;
        void Add(long value)
        {
            for (int b = 0; b < 8; b++)
            {
                hash ^= (ulong)((value >> (b * 8)) & 0xFF);
                hash *= 1099511628211UL;
            }
        }

        foreach (float h in heights) Add((long)Mathf.Round(h * 1000f));
        Add(columns);
        Add(rows);
        Add((long)Mathf.Round(stepX * scale.x * 1000f));
        Add((long)Mathf.Round(stepY * scale.y * 1000f));
        Add(Feature.Seed);
        Add((long)Mathf.Round(erosion.Strength * 1000f));
        Add((long)Mathf.Round(erosion.Falloff * 1000f));
        foreach (char c in erosion.Settings.Key()) Add(c);
        return hash;
    }
}
