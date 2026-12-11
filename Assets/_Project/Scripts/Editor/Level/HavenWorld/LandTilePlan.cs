using UnityEngine;

/// <summary>
/// The ground of one land tile beside the Haven's (Docs/HavenWorldMapPlan_2026-12-11.md, step 1.2), from a <see cref="LandTileRecipe"/>.
/// Benches are the cells of a jittered grid (Voronoi): each stands flat on one of a few levels a terrace step apart, its level from
/// a broad noise so the land climbs in stairs, and no two neighbours more than one step apart. Where two benches of different levels
/// meet, the ground rises in a cliff a few metres across along the line between them ("height is a line, never a slope"), crumbling
/// into a walkable scramble about the middle of their shared edge. Along the edge it shares with the Haven's tile the land eases into
/// the Haven's own heights, so the seam has no step. Heights are metres above the portal's ground. Plain C#, the same for a seed.
/// </summary>
public sealed class LandTilePlan
{
    // Sites past each side of the tile, so a bench at the edge has its neighbours.
    private const int Margin = 2;

    public readonly LandTileRecipe Recipe;
    /// <summary>World x and z of the tile's south-west corner.</summary>
    public readonly Vector2 Origin;
    public readonly float Size;

    // The edge two neighbouring benches share: its middle, the way it runs and half its length.
    private struct Edge
    {
        public int Other;
        public Vector2 Middle, Along;
        public float HalfLength;
    }

    private readonly float[] westEdge;
    private readonly int sitesPerSide;
    private readonly Vector2[] sites;
    private readonly int[] levels;
    private readonly bool[] glades;
    private readonly System.Collections.Generic.List<Edge>[] edges;
    private readonly Vector2 noise;

    /// <param name="westEdge">The neighbour's heights along the shared west edge, evenly from the south corner to the north (metres
    /// above the portal's ground), or null for none.</param>
    public LandTilePlan(LandTileRecipe recipe, Vector2 origin, float size, float[] westEdge = null)
    {
        Recipe = recipe;
        Origin = origin;
        Size = size;
        this.westEdge = westEdge;
        sitesPerSide = Mathf.CeilToInt(size / recipe.cellSpacing) + 2 * Margin;
        int count = sitesPerSide * sitesPerSide;
        sites = new Vector2[count];
        levels = new int[count];
        glades = new bool[count];

        var random = new System.Random(recipe.seed);
        noise = new Vector2((float)random.NextDouble() * 1000f, (float)random.NextDouble() * 1000f);
        for (int j = 0; j < sitesPerSide; j++)
        {
            for (int i = 0; i < sitesPerSide; i++)
            {
                float jx = ((float)random.NextDouble() * 2f - 1f) * recipe.cellJitter;
                float jz = ((float)random.NextDouble() * 2f - 1f) * recipe.cellJitter;
                Vector2 site = origin + new Vector2(i - Margin + 0.5f + jx, j - Margin + 0.5f + jz) * recipe.cellSpacing;
                int k = j * sitesPerSide + i;
                sites[k] = site;
                float rise = Mathf.InverseLerp(0.25f, 0.75f, Mathf.PerlinNoise(site.x / recipe.levelScale + noise.x, site.y / recipe.levelScale + noise.y));
                levels[k] = Mathf.Clamp(Mathf.FloorToInt(rise * recipe.levels), 0, recipe.levels - 1);
                glades[k] = random.NextDouble() < recipe.gladeShare;
            }
        }

        edges = new System.Collections.Generic.List<Edge>[count];
        for (int k = 0; k < count; k++)
        {
            edges[k] = new System.Collections.Generic.List<Edge>();
        }

        FindEdges();
        KeepNeighboursOneStepApart();
    }

    /// <summary>The ground at a world point, in metres above the portal's ground.</summary>
    public float Height(Vector2 point)
    {
        float height = Bench(Wandered(point), out _, out _);
        height += (Mathf.PerlinNoise(point.x / 41f + noise.y, point.y / 41f + noise.x) - 0.5f) * 2f * Recipe.benchRoll;
        if (westEdge != null)
        {
            float fromSeam = point.x - Origin.x;
            if (fromSeam < Recipe.seamBlend)
            {
                height = Mathf.Lerp(WestEdge(point.y), height, Smooth(fromSeam / Recipe.seamBlend));
            }
        }

        return height;
    }

    /// <summary>The level (0 lowest) of the bench a point lies on.</summary>
    public int Level(Vector2 point) => levels[Nearest(Wandered(point))];

    /// <summary>True on a bench that is a glade, open of trees.</summary>
    public bool InGlade(Vector2 point) => glades[Nearest(Wandered(point) + Ragged(point))];

    /// <summary>
    /// Metres from a point to the nearest cliff (the steep part of a rise between two benches, not a scramble), above or below it;
    /// 0 on the cliff itself.
    /// </summary>
    public float CliffDistance(Vector2 point)
    {
        Bench(Wandered(point), out float cliff, out _);
        return cliff;
    }

    /// <summary>The middle of the scramble up each edge shared by two benches of different levels.</summary>
    public System.Collections.Generic.IEnumerable<Vector2> Scrambles()
    {
        for (int k = 0; k < sites.Length; k++)
        {
            foreach (Edge edge in edges[k])
            {
                if (edge.Other > k && levels[edge.Other] != levels[k] && HoldsScramble(edge))
                {
                    yield return Unwandered(edge.Middle);
                }
            }
        }
    }

    // The benches are laid out on a wandering map of the land: a world point is looked up where its wander takes it, so the straight
    // edges between benches bend into cliff lines that wander a few metres either way (gently: their slopes change by a fifth at most).
    private Vector2 Wandered(Vector2 point)
    {
        if (Recipe.edgeWander <= 0f)
        {
            return point;
        }

        // Broad bends, and smaller ones on them a third the size. Never more than 0.15 of a bend's length: past that the map folds
        // over itself (a cliff crossing its own line) and a scramble's slope changes by more than a fifth.
        float scale = Recipe.edgeWanderScale, small = scale / 3.2f, wander = Mathf.Min(Recipe.edgeWander, 0.15f * scale);
        return point + new Vector2(Mathf.PerlinNoise(point.x / scale + noise.x * 0.37f, point.y / scale + 11.3f) - 0.5f,
                                   Mathf.PerlinNoise(point.x / scale + 23.9f, point.y / scale + noise.y * 0.37f) - 0.5f) * (2f * wander)
                     + new Vector2(Mathf.PerlinNoise(point.x / small + 5.7f, point.y / small + noise.y * 0.21f) - 0.5f,
                                   Mathf.PerlinNoise(point.x / small + noise.x * 0.21f, point.y / small + 41.1f) - 0.5f) * (0.5f * wander);
    }

    // A glade's edge in the woods is ragged, never a bench's straight side: its trees stand a few metres in or out.
    private Vector2 Ragged(Vector2 point) =>
        new Vector2(Mathf.PerlinNoise(point.x / 28f + 71.3f, point.y / 28f + noise.x * 0.13f) - 0.5f,
                    Mathf.PerlinNoise(point.x / 28f + noise.y * 0.13f, point.y / 28f + 17.9f) - 0.5f) * (2f * Recipe.edgeWander);

    // The world point a point of the bench map comes from (the wander undone, a few steps of it).
    private Vector2 Unwandered(Vector2 mapped)
    {
        Vector2 point = mapped;
        for (int i = 0; i < 6; i++)
        {
            point += mapped - Wandered(point);
        }

        return point;
    }

    private bool HoldsScramble(Edge edge) => edge.HalfLength >= Recipe.scrambleLength;

    // A bench's flat level, with the rises to and from its neighbours of other levels near their shared edges.
    private float Bench(Vector2 point, out float cliffDistance, out int nearest)
    {
        nearest = Nearest(point);
        Vector2 a = sites[nearest];
        int level = levels[nearest];
        float up = 0f, down = 0f;
        cliffDistance = float.MaxValue;
        foreach (Edge edge in edges[nearest])
        {
            if (levels[edge.Other] == level)
            {
                continue;
            }

            Vector2 b = sites[edge.Other];
            float length = (b - a).magnitude;
            // How far the point lies inside its own bench from the line it shares with this one (0 on the line).
            float inside = ((point - b).sqrMagnitude - (point - a).sqrMagnitude) / (2f * length);
            // The scramble holds the middle of the shared edge and fades before its ends, where a third bench meets the two; an edge
            // too short to hold one away from them stays cliff (the benches meet along their other edges too).
            float along = Mathf.Abs(Vector2.Dot(point - edge.Middle, edge.Along));
            float scramble = HoldsScramble(edge)
                ? 1f - Smooth((along - Recipe.scrambleLength * 0.5f) / Mathf.Min(Recipe.scrambleLength, edge.HalfLength - Recipe.scrambleLength * 0.5f))
                : 0f;
            float width = Mathf.Lerp(Recipe.riserWidth, Recipe.scrambleWidth, scramble);
            // Half the rise on each side of the line: the cliff's middle is the line, its foot and lip half a width out.
            float rise = (levels[edge.Other] - level) * Recipe.step * (1f - Mathf.Clamp01(0.5f + inside / width));
            if (rise > 0f)
            {
                up = Mathf.Max(up, rise);
            }
            else
            {
                down = Mathf.Min(down, rise);
            }

            if (scramble < 0.5f)
            {
                cliffDistance = Mathf.Min(cliffDistance, Mathf.Max(0f, inside - width * 0.5f));
            }
        }

        return Recipe.baseLevel + level * Recipe.step + up + down;
    }

    private int Nearest(Vector2 point)
    {
        int best = 0;
        float bestDistance = float.MaxValue;
        foreach (int k in Around(point))
        {
            float distance = (sites[k] - point).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = k;
            }
        }

        return best;
    }

    // The sites in the 5 x 5 grid cells round a point: with the jitter under half a cell, its bench and every bench touching it.
    private System.Collections.Generic.IEnumerable<int> Around(Vector2 point)
    {
        int ci = Mathf.FloorToInt((point.x - Origin.x) / Recipe.cellSpacing) + Margin;
        int cj = Mathf.FloorToInt((point.y - Origin.y) / Recipe.cellSpacing) + Margin;
        for (int j = Mathf.Max(0, cj - 2); j <= Mathf.Min(sitesPerSide - 1, cj + 2); j++)
        {
            for (int i = Mathf.Max(0, ci - 2); i <= Mathf.Min(sitesPerSide - 1, ci + 2); i++)
            {
                yield return j * sitesPerSide + i;
            }
        }
    }

    private System.Collections.Generic.IEnumerable<int> Neighbours(int k)
    {
        int i = k % sitesPerSide, j = k / sitesPerSide;
        for (int y = Mathf.Max(0, j - 1); y <= Mathf.Min(sitesPerSide - 1, j + 1); y++)
        {
            for (int x = Mathf.Max(0, i - 1); x <= Mathf.Min(sitesPerSide - 1, i + 1); x++)
            {
                if (x != i || y != j)
                {
                    yield return y * sitesPerSide + x;
                }
            }
        }
    }

    // The benches that share an edge, and where it lies: along the line between two sites, the stretch no third site is nearer to.
    private void FindEdges()
    {
        for (int k = 0; k < sites.Length; k++)
        {
            foreach (int n in Neighbours(k))
            {
                if (n < k)
                {
                    continue;
                }

                Vector2 a = sites[k], b = sites[n];
                Vector2 middle = (a + b) * 0.5f;
                Vector2 across = (b - a).normalized;
                var along = new Vector2(-across.y, across.x);
                float first = float.NaN, last = float.NaN;
                for (float t = -2f * Recipe.cellSpacing; t <= 2f * Recipe.cellSpacing; t += 0.5f)
                {
                    Vector2 point = middle + along * t;
                    float toA = (point - a).sqrMagnitude;
                    bool shared = true;
                    foreach (int other in Around(point))
                    {
                        if (other != k && other != n && (point - sites[other]).sqrMagnitude < toA - 1e-3f)
                        {
                            shared = false;
                            break;
                        }
                    }

                    if (shared)
                    {
                        first = float.IsNaN(first) ? t : first;
                        last = t;
                    }
                }

                if (!float.IsNaN(first) && last - first >= 1f)
                {
                    Vector2 centre = middle + along * ((first + last) * 0.5f);
                    float half = (last - first) * 0.5f;
                    edges[k].Add(new Edge { Other = n, Middle = centre, Along = along, HalfLength = half });
                    edges[n].Add(new Edge { Other = k, Middle = centre, Along = along, HalfLength = half });
                }
            }
        }
    }

    // A two-step jump would be a 14 m wall; such a bench takes the level between its neighbours.
    private void KeepNeighboursOneStepApart()
    {
        for (int pass = 0; pass < 4; pass++)
        {
            bool changed = false;
            for (int k = 0; k < sites.Length; k++)
            {
                int low = int.MaxValue, high = int.MinValue;
                foreach (Edge edge in edges[k])
                {
                    low = Mathf.Min(low, levels[edge.Other]);
                    high = Mathf.Max(high, levels[edge.Other]);
                }

                if (low == int.MaxValue)
                {
                    continue;
                }

                int fitted = Mathf.Clamp(levels[k], high - 1, low + 1);
                if (high - low > 2)
                {
                    fitted = (low + high) / 2;
                }

                if (fitted != levels[k])
                {
                    levels[k] = fitted;
                    changed = true;
                }
            }

            if (!changed)
            {
                return;
            }
        }
    }

    private float WestEdge(float z)
    {
        float at = Mathf.Clamp01((z - Origin.y) / Size) * (westEdge.Length - 1);
        int below = Mathf.Min((int)at, westEdge.Length - 2);
        return Mathf.Lerp(westEdge[below], westEdge[below + 1], at - below);
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
