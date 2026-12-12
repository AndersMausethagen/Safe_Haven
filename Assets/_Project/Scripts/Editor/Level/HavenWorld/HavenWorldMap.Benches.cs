using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// The benches of the Haven's world (part of HavenWorldMap, in its own file): the cells of a jittered grid over the whole world
/// (Voronoi), each flat on a level a terrace step apart, its land read off the land map at its middle. A land's levels come from a
/// broad noise within its own range, so it climbs in stairs; no two neighbours stand more than a step apart (a two-step jump would be
/// a 14 m wall), so where two lands of different heights meet the benches stair between them. Where two benches of different levels
/// meet the ground rises in a cliff a few metres across ("height is a line, never a slope"), crumbling into a scramble about the
/// middle of their shared edge. Between two lands the cliff runs on unbroken except at a few crossings, so each land reads as its own.
/// The same model as the prototype's land tile (LandTilePlan), laid over the world.
/// </summary>
public sealed partial class HavenWorldMap
{
    // Sites past each side of the world, so a bench at the edge has its neighbours.
    private const int Margin = 2;

    /// <summary>A bench: its middle on the bench map (see <see cref="BenchMiddle"/> for the world point), its level (terrace steps
    /// above the portal's ground), its land (-1 none) and whether it holds a glade.</summary>
    public sealed class Bench
    {
        public Vector2 Site;
        public int Level;
        public int Land;
        public bool Glade;
        public readonly List<Edge> Edges = new List<Edge>();
    }

    /// <summary>The line two neighbouring benches share.</summary>
    public sealed class Edge
    {
        public int A, B;
        public Vector2 Middle, Along;
        public float HalfLength;
        /// <summary>A land border where the cliff runs on unbroken: no scramble here.</summary>
        public bool Closed;

        public int Other(int bench) => bench == A ? B : A;
    }

    public Bench[] Benches { get; private set; }
    public readonly List<Edge> Edges = new List<Edge>();
    /// <summary>The middle of each scramble: a way up a cliff without a path.</summary>
    public readonly List<Vector2> Scrambles = new List<Vector2>();
    /// <summary>Where a land's border cliff can be climbed, and the two lands it joins.</summary>
    public readonly List<(Vector2 at, int a, int b)> Crossings = new List<(Vector2, int, int)>();

    private int columns, rows;

    /// <summary>The level (terrace steps above the portal's ground) of the bench a point lies on.</summary>
    public int Level(Vector2 point) => Benches[Nearest(Wandered(point))].Level;

    /// <summary>Metres from a point to the nearest cliff (not a scramble), above or below it; 0 on the cliff itself.</summary>
    public float CliffDistance(Vector2 point)
    {
        BenchGround(Wandered(point), out float cliff, out _);
        return cliff;
    }

    /// <summary>The world point at a bench's middle.</summary>
    public Vector2 BenchMiddle(int bench) => Unwandered(Benches[bench].Site);

    private int SiteLand(Vector2 point) => Benches[Nearest(Wandered(point))].Land;

    private float BenchHeight(Vector2 point) =>
        BenchGround(Wandered(point), out _, out _) + (Mathf.PerlinNoise(point.x / 41f + noise.y, point.y / 41f + noise.x) - 0.5f) * 2f * Recipe.benchRoll;

    private void PlaceBenches()
    {
        float spacing = Recipe.cellSpacing;
        columns = Mathf.CeilToInt(Bounds.width / spacing) + 2 * Margin;
        rows = Mathf.CeilToInt(Bounds.height / spacing) + 2 * Margin;
        Benches = new Bench[columns * rows];
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                float jx = Range(-1f, 1f) * Recipe.cellJitter, jz = Range(-1f, 1f) * Recipe.cellJitter;
                Vector2 site = Bounds.min + new Vector2(i - Margin + 0.5f + jx, j - Margin + 0.5f + jz) * spacing;
                int land = PictureLand(Unwandered(site));
                WorldLand rules = Land(land);
                var bench = new Bench { Site = site, Land = land };
                if (rules != null && rules.ofTheHaven && Haven != null)
                {
                    bench.Level = TodaysLevel(Unwandered(site), rules);
                }
                else if (rules != null)
                {
                    float rise = Mathf.InverseLerp(0.25f, 0.75f, Mathf.PerlinNoise(site.x / rules.levelScale + noise.x * 0.01f + land * 17.3f,
                                                                                   site.y / rules.levelScale + noise.y * 0.01f));
                    bench.Level = rules.firstLevel + Mathf.Clamp(Mathf.FloorToInt(rise * rules.levels), 0, rules.levels - 1);
                }

                bench.Glade = Range(0f, 1f) < (rules != null ? rules.gladeShare : 0f);
                Benches[j * columns + i] = bench;
            }
        }

        FindEdges();
        KeepNeighboursOneStepApart();
        RunWater();
        RaiseBorders();
        DrawRivers();
        ListScrambles();
    }

    // The benches that share an edge, and where it lies: along the line between two sites, the stretch no third site is nearer to.
    private void FindEdges()
    {
        var found = new List<Edge>[Benches.Length];
        float reach = 1.6f * Recipe.cellSpacing;
        Parallel.For(0, Benches.Length, k =>
        {
            var list = new List<Edge>();
            foreach (int n in Neighbours(k))
            {
                if (n < k)
                {
                    continue;
                }

                Vector2 a = Benches[k].Site, b = Benches[n].Site;
                Vector2 middle = (a + b) * 0.5f;
                Vector2 across = (b - a).normalized;
                var along = new Vector2(-across.y, across.x);
                // How far along the line a third site comes nearer: each cuts it off at one point.
                float first = -reach, last = reach;
                foreach (int other in Around(middle))
                {
                    if (other == k || other == n)
                    {
                        continue;
                    }

                    Vector2 to = Benches[other].Site - a;
                    float slope = 2f * Vector2.Dot(along, to), room = to.sqrMagnitude - 2f * Vector2.Dot(middle - a, to);
                    if (slope > 1e-4f)
                    {
                        last = Mathf.Min(last, room / slope);
                    }
                    else if (slope < -1e-4f)
                    {
                        first = Mathf.Max(first, room / slope);
                    }
                    else if (room < 0f)
                    {
                        last = float.MinValue;
                    }
                }

                if (last - first >= 1f)
                {
                    list.Add(new Edge { A = k, B = n, Middle = middle + along * ((first + last) * 0.5f), Along = along, HalfLength = (last - first) * 0.5f });
                }
            }

            found[k] = list;
        });

        foreach (List<Edge> list in found)
        {
            foreach (Edge edge in list)
            {
                Edges.Add(edge);
                Benches[edge.A].Edges.Add(edge);
                Benches[edge.B].Edges.Add(edge);
            }
        }
    }

    // A two-step jump would be a 14 m wall: such a bench takes the level between its neighbours. Lands far apart in height take
    // several passes to stair between them.
    private void KeepNeighboursOneStepApart()
    {
        for (int pass = 0; pass < 64; pass++)
        {
            bool changed = false;
            for (int k = 0; k < Benches.Length; k++)
            {
                int low = int.MaxValue, high = int.MinValue;
                foreach (Edge edge in Benches[k].Edges)
                {
                    int level = Benches[edge.Other(k)].Level;
                    low = Mathf.Min(low, level);
                    high = Mathf.Max(high, level);
                }

                if (low == int.MaxValue)
                {
                    continue;
                }

                int fitted = Mathf.Clamp(Benches[k].Level, high - 1, low + 1);
                if (high - low > 2)
                {
                    fitted = (low + high) / 2;
                }

                if (fitted != Benches[k].Level)
                {
                    Benches[k].Level = fitted;
                    changed = true;
                }
            }

            if (!changed)
            {
                return;
            }
        }
    }

    // Where two lands meet on one level there is no cliff to read the border by: the bench of the higher land steps up, or else the
    // lower land's steps down, where that keeps it within a step of every neighbour and no water lies on it. A step can open another such
    // stretch beside it, so it goes round a few times.
    private void RaiseBorders()
    {
        for (int pass = 0; pass < 6; pass++)
        {
            bool changed = false;
            foreach (Edge edge in Edges)
            {
                Bench a = Benches[edge.A], b = Benches[edge.B];
                if (a.Land < 0 || b.Land < 0 || OpenBetween(a.Land, b.Land) || a.Level != b.Level)
                {
                    continue;
                }

                int high = Loftier(a.Land, b.Land) ? edge.A : edge.B, low = edge.Other(high);
                if (!wet[high] && CanStep(high, 1))
                {
                    Benches[high].Level++;
                    changed = true;
                }
                else if (!wet[low] && CanStep(low, -1))
                {
                    Benches[low].Level--;
                    changed = true;
                }
            }

            if (!changed)
            {
                return;
            }
        }
    }

    // True when a bench moved a step up or down stays within a step of every neighbour.
    private bool CanStep(int bench, int by)
    {
        int level = Benches[bench].Level + by;
        return Benches[bench].Edges.TrueForAll(edge => Mathf.Abs(Benches[edge.Other(bench)].Level - level) <= 1);
    }

    // The land that stands higher, by the middle of its levels (the later one on a tie).
    private bool Loftier(int land, int other)
    {
        float mine = Land(land).firstLevel + Land(land).levels * 0.5f, theirs = Land(other).firstLevel + Land(other).levels * 0.5f;
        return Mathf.Approximately(mine, theirs) ? land > other : mine > theirs;
    }

    /// <summary>The two lands a land's border runs between, as a key with the lower index first.</summary>
    public static (int, int) Pair(int a, int b) => a < b ? (a, b) : (b, a);

    /// <summary>Metres of border between two lands on one level (no cliff to read it by), by the pair of lands.</summary>
    public readonly Dictionary<(int, int), float> OpenBorder = new Dictionary<(int, int), float>();

    // Once the trunk roads are laid: a border's ways up are where the roads cross it and a few more spread along it, the rest of its
    // scrambles closed, so the cliff between two lands runs on unbroken.
    private void CloseBorders()
    {
        var candidates = new SortedDictionary<(int, int), List<Edge>>();
        foreach (Edge edge in Edges)
        {
            Bench a = Benches[edge.A], b = Benches[edge.B];
            if (a.Land < 0 || b.Land < 0 || OpenBetween(a.Land, b.Land))
            {
                continue;
            }

            Vector2 middle = Unwandered(edge.Middle);
            if (KeepWeight(middle) > 0f)
            {
                continue;
            }

            (int, int) pair = Pair(a.Land, b.Land);
            if (a.Level == b.Level)
            {
                OpenBorder[pair] = (OpenBorder.TryGetValue(pair, out float open) ? open : 0f) + edge.HalfLength * 2f;
                continue;
            }

            if (!HoldsScramble(edge))
            {
                continue;
            }

            if (!Playable(middle, 10f))
            {
                edge.Closed = true;
                continue;
            }

            if (!candidates.TryGetValue(pair, out List<Edge> list))
            {
                candidates[pair] = list = new List<Edge>();
            }

            list.Add(edge);
        }

        var chosen = new Dictionary<(int, int), List<Edge>>();
        var roadCrossings = new List<(Vector2 at, int a, int b)>();
        for (int w = 0; w < Ways.Count; w++)
        {
            if (WayKinds[w] != WayKind.Road)
            {
                continue;
            }

            foreach ((Vector2 at, int from, int to, bool climbs) in BorderCrossingsOf(Ways[w]))
            {
                (int, int) pair = Pair(from, to);
                Edge nearest = candidates.TryGetValue(pair, out List<Edge> list)
                    ? list.OrderBy(edge => (Unwandered(edge.Middle) - at).sqrMagnitude).First()
                    : null;
                float away = nearest != null ? Vector2.Distance(Unwandered(nearest.Middle), at) : float.MaxValue;
                // Where the road climbs the cliff off a scramble, it goes up by its own ramp, and that is a crossing of the border too.
                if (climbs && away > Recipe.scrambleLength * 1.5f)
                {
                    roadCrossings.Add((at, pair.Item1, pair.Item2));
                }

                if (away >= 60f)
                {
                    continue;
                }

                if (!chosen.TryGetValue(pair, out List<Edge> picked))
                {
                    chosen[pair] = picked = new List<Edge>();
                }

                if (!picked.Contains(nearest))
                {
                    picked.Add(nearest);
                }
            }
        }

        foreach (KeyValuePair<(int, int), List<Edge>> border in candidates)
        {
            if (!chosen.TryGetValue(border.Key, out List<Edge> picked))
            {
                chosen[border.Key] = picked = new List<Edge>();
            }

            int target = random.Next(Recipe.crossings.x, Mathf.Max(Recipe.crossings.x, Recipe.crossings.y) + 1);
            if (picked.Count == 0 && target > 0)
            {
                picked.Add(border.Value[random.Next(border.Value.Count)]);
            }

            // Spread along the border: each next crossing the candidate farthest from those already chosen.
            while (picked.Count < target)
            {
                Edge best = null;
                float farthest = 0f;
                foreach (Edge edge in border.Value)
                {
                    float nearest = picked.Min(other => Vector2.Distance(Unwandered(other.Middle), Unwandered(edge.Middle)));
                    if (nearest > farthest)
                    {
                        farthest = nearest;
                        best = edge;
                    }
                }

                if (best == null || farthest < Recipe.crossingSpacing)
                {
                    break;
                }

                picked.Add(best);
            }

            foreach (Edge edge in border.Value)
            {
                edge.Closed = !picked.Contains(edge);
            }

            foreach (Edge edge in picked)
            {
                Crossings.Add((Unwandered(edge.Middle), border.Key.Item1, border.Key.Item2));
            }
        }

        Crossings.AddRange(roadCrossings);
        ListScrambles();
    }

    // Where a line passes from one land into another (on the benches, outside the keep mask): the point, the two lands, and whether it
    // climbs there (the benches either side on different levels).
    private IEnumerable<(Vector2 at, int from, int to, bool climbs)> BorderCrossingsOf(List<Vector2> line)
    {
        int last = -2;
        Vector2 previous = line[0];
        for (int i = 0; i + 1 < line.Count; i++)
        {
            float length = Vector2.Distance(line[i], line[i + 1]);
            for (float d = 0f; d < length; d += 5f)
            {
                Vector2 on = Vector2.Lerp(line[i], line[i + 1], d / Mathf.Max(length, 0.001f));
                int land = KeepWeight(on) > 0f ? -2 : SiteLand(on);
                if (last >= 0 && land >= 0 && !OpenBetween(land, last))
                {
                    yield return ((previous + on) * 0.5f, last, land, Level(previous) != Level(on));
                }

                last = land;
                previous = on;
            }
        }
    }

    private void ListScrambles()
    {
        Scrambles.Clear();
        foreach (Edge edge in Edges)
        {
            if (Benches[edge.A].Level != Benches[edge.B].Level && HoldsScramble(edge))
            {
                Scrambles.Add(Unwandered(edge.Middle));
            }
        }
    }

    private bool HoldsScramble(Edge edge) => !edge.Closed && edge.HalfLength >= Recipe.scrambleLength;

    // How much of a scramble a point of the bench map is on, along an edge: 1 about its middle, easing to 0 (a cliff) past its length.
    private float ScrambleShare(Edge edge, Vector2 mapped)
    {
        if (!HoldsScramble(edge))
        {
            return 0f;
        }

        float along = Mathf.Abs(Vector2.Dot(mapped - edge.Middle, edge.Along));
        return 1f - Smooth((along - Recipe.scrambleLength * 0.5f) / Mathf.Min(Recipe.scrambleLength, edge.HalfLength - Recipe.scrambleLength * 0.5f));
    }

    // Metres either side of a border's cliff line where a spur or trail may not go: wider than a diagonal step of the 5 m grid, so no
    // route steps over it.
    private const float BorderCliffBand = 4.5f;

    // True on the cliff between two lands, near its line and away from its scrambles (only its crossings have one, once the borders are
    // closed): a spur or trail never climbs it, so a land is entered only where the plan says.
    private bool OnBorderCliff(Vector2 point)
    {
        Vector2 mapped = Wandered(point);
        int nearest = Nearest(mapped);
        Bench bench = Benches[nearest];
        if (bench.Land < 0)
        {
            return false;
        }

        foreach (Edge edge in bench.Edges)
        {
            Bench other = Benches[edge.Other(nearest)];
            if (other.Land < 0 || OpenBetween(other.Land, bench.Land) || other.Level == bench.Level)
            {
                continue;
            }

            float length = (other.Site - bench.Site).magnitude;
            float inside = ((mapped - other.Site).sqrMagnitude - (mapped - bench.Site).sqrMagnitude) / (2f * length);
            if (inside <= BorderCliffBand && ScrambleShare(edge, mapped) < 0.5f)
            {
                return true;
            }
        }

        return false;
    }

    // The benches are laid out on a wandering map of the land: a world point is looked up where its wander takes it, so the straight
    // edges between benches bend into cliff lines that wander a few metres either way (never more than 0.15 of a bend's length: past
    // that the map folds over itself).
    private Vector2 Wandered(Vector2 point)
    {
        if (Recipe.edgeWander <= 0f)
        {
            return point;
        }

        float scale = Recipe.edgeWanderScale, small = scale / 3.2f, wander = Mathf.Min(Recipe.edgeWander, 0.15f * scale);
        return point + new Vector2(Mathf.PerlinNoise(point.x / scale + noise.x * 0.0037f, point.y / scale + 11.3f) - 0.5f,
                                   Mathf.PerlinNoise(point.x / scale + 23.9f, point.y / scale + noise.y * 0.0037f) - 0.5f) * (2f * wander)
                     + new Vector2(Mathf.PerlinNoise(point.x / small + 5.7f, point.y / small + noise.y * 0.0021f) - 0.5f,
                                   Mathf.PerlinNoise(point.x / small + noise.x * 0.0021f, point.y / small + 41.1f) - 0.5f) * (0.5f * wander);
    }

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

    // A bench's flat level, with the rises to and from its neighbours of other levels near their shared edges, in metres.
    private float BenchGround(Vector2 point, out float cliffDistance, out int nearest)
    {
        nearest = Nearest(point);
        Vector2 a = Benches[nearest].Site;
        int level = Benches[nearest].Level;
        float up = 0f, down = 0f;
        cliffDistance = float.MaxValue;
        foreach (Edge edge in Benches[nearest].Edges)
        {
            int other = edge.Other(nearest);
            if (Benches[other].Level == level)
            {
                continue;
            }

            Vector2 b = Benches[other].Site;
            float length = (b - a).magnitude;
            // How far the point lies inside its own bench from the line it shares with this one (0 on the line).
            float inside = ((point - b).sqrMagnitude - (point - a).sqrMagnitude) / (2f * length);
            float scramble = ScrambleShare(edge, point);
            float width = Mathf.Lerp(Recipe.riserWidth, Recipe.scrambleWidth, scramble);
            float rise = (Benches[other].Level - level) * Recipe.step * (1f - Mathf.Clamp01(0.5f + inside / width));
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

        return level * Recipe.step + up + down;
    }

    private int Nearest(Vector2 point)
    {
        int best = 0;
        float bestDistance = float.MaxValue;
        int ci = Mathf.FloorToInt((point.x - Bounds.xMin) / Recipe.cellSpacing) + Margin;
        int cj = Mathf.FloorToInt((point.y - Bounds.yMin) / Recipe.cellSpacing) + Margin;
        for (int j = Mathf.Max(0, cj - 2); j <= Mathf.Min(rows - 1, cj + 2); j++)
        {
            for (int i = Mathf.Max(0, ci - 2); i <= Mathf.Min(columns - 1, ci + 2); i++)
            {
                float distance = (Benches[j * columns + i].Site - point).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = j * columns + i;
                }
            }
        }

        return best;
    }

    // The sites in the 5 x 5 grid cells round a point: with the jitter under half a cell, its bench and every bench touching it.
    private IEnumerable<int> Around(Vector2 point)
    {
        int ci = Mathf.FloorToInt((point.x - Bounds.xMin) / Recipe.cellSpacing) + Margin;
        int cj = Mathf.FloorToInt((point.y - Bounds.yMin) / Recipe.cellSpacing) + Margin;
        for (int j = Mathf.Max(0, cj - 2); j <= Mathf.Min(rows - 1, cj + 2); j++)
        {
            for (int i = Mathf.Max(0, ci - 2); i <= Mathf.Min(columns - 1, ci + 2); i++)
            {
                yield return j * columns + i;
            }
        }
    }

    private IEnumerable<int> Neighbours(int k)
    {
        int i = k % columns, j = k / columns;
        for (int y = Mathf.Max(0, j - 1); y <= Mathf.Min(rows - 1, j + 1); y++)
        {
            for (int x = Mathf.Max(0, i - 1); x <= Mathf.Min(columns - 1, i + 1); x++)
            {
                if (x != i || y != j)
                {
                    yield return y * columns + x;
                }
            }
        }
    }
}
