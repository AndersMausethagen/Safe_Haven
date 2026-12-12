using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The water of the Haven's world on its benches (part of HavenWorldMap, in its own file; its lines and crossings are in .Rivers). Each
/// river of the recipe runs from stop to stop over the bench graph, by the way that climbs least, through the lakes at its stops and
/// on into the Haven's lake or to its last stop. Its benches are brought down where they must be: a bench it runs over never stands
/// higher than the one before it, a lake's benches stand level, and every bench keeps within a step of its neighbours, so the river
/// lies in a valley that rises a bench at a time on both sides and falls over a cliff where it leaves one. Each land then gets its
/// meres and springs, a stream from each down to the nearest water.
/// </summary>
public sealed partial class HavenWorldMap
{
    /// <summary>Metres the water stands below its bench.</summary>
    public const float WaterBelow = 0.4f;

    // The least metres of a shared edge, either side of its middle, a river passes: less is a corner, and its valley would be a slot.
    private const float LeastGate = 11f;
    // Metres of a lake's bench left dry between its shore and the nearest cliff.
    private const float ShoreRoom = 8f;
    // A lake smaller than this, on the mean, is none.
    private const float LeastLake = 8f;
    private const float SpringRadius = 4.5f;
    // Metres from any other lake a mere keeps.
    private const float MereSpacing = 220f;

    /// <summary>A lake: its middle, its shore (world points round it, against the clock), its water's level (metres above the portal's
    /// ground) and the benches it lies on, all on one level.</summary>
    public sealed class Lake
    {
        public Vector2 Centre;
        public float Radius, Depth, Level;
        public int Land;
        /// <summary>A pool where a stream rises.</summary>
        public bool Spring;
        public readonly List<int> Benches = new List<int>();
        public List<Vector2> Shore = new List<Vector2>();

        /// <summary>Metres from the shore, below zero in the lake.</summary>
        public float Edge(Vector2 point)
        {
            float nearest = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = Shore.Count - 1; i < Shore.Count; j = i++)
            {
                Vector2 a = Shore[j], b = Shore[i], along = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(point - a, along) / Mathf.Max(1e-4f, along.sqrMagnitude));
                nearest = Mathf.Min(nearest, (a + along * t - point).sqrMagnitude);
                if (a.y > point.y != b.y > point.y && point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                {
                    inside = !inside;
                }
            }

            nearest = Mathf.Sqrt(nearest);
            return inside ? -nearest : nearest;
        }
    }

    /// <summary>The ground a lake's shore is painted with: its land's own, else the rivers' banks'.</summary>
    public TerrainLayer BankOf(Lake lake)
    {
        WorldLand land = Land(lake.Land);
        return land != null && land.lakeBank != null ? land.lakeBank : Recipe.riverBank;
    }

    // Bends a way out round the lakes, no nearer their shores than some metres.
    private void KeepOffLakes(List<Vector2> way, float clear)
    {
        foreach (Lake lake in Lakes)
        {
            KeepOff(way, lake, clear);
        }
    }

    /// <summary>
    /// Bends a way out round a lake: its points first, then new ones between them wherever a step still passes nearer the shore than
    /// <paramref name="clear"/> metres (a route's points are averaged and far apart, and cut the corners of a bay). Its ends stay. A
    /// step is halved a few times at most, so a way whose end lies in the water is left there (CheckShores reports it).
    /// </summary>
    internal static void KeepOff(List<Vector2> way, Lake lake, float clear)
    {
        for (int i = 1; i + 1 < way.Count; i++)
        {
            if (Vector2.Distance(way[i], lake.Centre) < lake.Radius * 1.6f + clear)
            {
                way[i] = Off(lake, way[i], clear);
            }
        }

        for (int halving = 0; halving < 4; halving++)
        {
            for (int i = way.Count - 2; i >= 0; i--)
            {
                Vector2 a = way[i], b = way[i + 1];
                if (Vector2.Distance(a, b) > 6f && Nearest(lake, a, b, clear) < clear)
                {
                    Vector2 middle = Off(lake, (a + b) * 0.5f, clear);
                    if (Vector2.Distance(middle, a) > 2f && Vector2.Distance(middle, b) > 2f)
                    {
                        way.Insert(i + 1, middle);
                    }
                }
            }
        }
    }

    // The least metres from a step of a way to a lake's shore (below zero in it), looked at every 2 m; far off, only that it is farther.
    private static float Nearest(Lake lake, Vector2 a, Vector2 b, float farther)
    {
        if (HavenLandTile.DistanceToSegment(lake.Centre, a, b) > lake.Radius * 1.6f + farther)
        {
            return farther + 1f;
        }

        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 2f));
        float nearest = float.MaxValue;
        for (int s = 0; s <= steps; s++)
        {
            nearest = Mathf.Min(nearest, lake.Edge(Vector2.Lerp(a, b, s / (float)steps)));
        }

        return nearest;
    }

    // Reports each way of the world's own that still runs in a lake.
    private void CheckShores()
    {
        for (int w = 0; w < Ways.Count; w++)
        {
            for (int l = 0; l < Lakes.Count && WayKinds[w] != WayKind.Kept; l++)
            {
                for (int i = 0; i + 1 < Ways[w].Count; i++)
                {
                    if (Nearest(Lakes[l], Ways[w][i], Ways[w][i + 1], 0f) < 0f)
                    {
                        WaterProblems.Add($"a {WayKinds[w].ToString().ToLowerInvariant()} runs through the lake at {Lakes[l].Centre}, by {Ways[w][i]}");
                        break;
                    }
                }
            }
        }
    }

    private static Vector2 Off(Lake lake, Vector2 point, float clear)
    {
        for (int step = 0; step < 4 && lake.Edge(point) < clear - 0.05f; step++)
        {
            var slope = new Vector2(lake.Edge(point + Vector2.right * 0.5f) - lake.Edge(point - Vector2.right * 0.5f),
                                    lake.Edge(point + Vector2.up * 0.5f) - lake.Edge(point - Vector2.up * 0.5f));
            if (slope.sqrMagnitude < 1e-4f)
            {
                break;
            }

            point += slope.normalized * (clear - lake.Edge(point));
        }

        return point;
    }

    // A stretch of water over the benches, from where it rises (a lake or a bench) to where it ends (a lake, the Haven's lake, the river
    // it joins or a bench).
    private sealed class Run
    {
        public string Name;
        public readonly List<int> Benches = new List<int>();
        public Lake From, To;
        public bool IntoHaven, Stream;
        // Into the Haven: the line from the last bench over its ground to its lake or river, and the level of the water met there.
        public List<Vector2> Tail;
        public float TailLevel;
        // The course it is a part of (a river's stretches between its lakes), for its width along the way.
        public int Course;
        public Vector2 Width;
        public float Depth;
        public River River;
    }

    public readonly List<Lake> Lakes = new List<Lake>();
    /// <summary>What the recipe asked of the water and did not get.</summary>
    public readonly List<string> WaterProblems = new List<string>();

    private readonly List<Run> runs = new List<Run>();
    // Benches water runs over or stands on: their level is the water's, so nothing raises or lowers them after.
    private bool[] wet;
    private System.Random waterRandom;

    private float WaterRange(float min, float max) => min + (float)waterRandom.NextDouble() * (max - min);

    private bool HasWater => Recipe.rivers.Exists(river => river != null && river.stops.Count > 0) || Recipe.lands.Exists(land => land.meres > 0 || land.springs > 0);

    // The courses, the lakes' benches and the levels: before the borders are raised, which keep off the water's benches.
    private void RunWater()
    {
        wet = new bool[Benches.Length];
        waterRandom = new System.Random(Seed * 31 + 7); // its own, so the same seed places the rest of the world alike
        if (!HasWater)
        {
            return;
        }

        foreach (WorldRiver river in Recipe.rivers)
        {
            if (river != null && river.stops.Count > 0)
            {
                RunRiver(river);
                SettleLevels();
            }
        }

        for (int land = 0; land < Recipe.lands.Count; land++)
        {
            PlaceMeres(land);
            PlaceSprings(land);
        }
    }

    // A bench water may lie on: in a land, inside the forest wall, off the kept ground and what eases into it.
    private bool HoldsWater(int bench)
    {
        if (Benches[bench].Land < 0)
        {
            return false;
        }

        Vector2 middle = BenchMiddle(bench);
        return !NearHaven(middle, Haven == null ? 40f : 8f) && Playable(middle, 25f);
    }

    /// <summary>Metres from a point to the Haven's tile (0 on it).</summary>
    private float HavenTileDistance(Vector2 point)
    {
        float dx = Mathf.Max(0f, Mathf.Max(havenTile.xMin - point.x, point.x - havenTile.xMax));
        float dy = Mathf.Max(0f, Mathf.Max(havenTile.yMin - point.y, point.y - havenTile.yMax));
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    private void RunRiver(WorldRiver rule)
    {
        int course = runs.Count > 0 ? runs.Max(run => run.Course) + 1 : 0;
        bool upper = rule.havenRiver > 0 && Haven != null && rule.havenRiver <= Haven.Rivers.Count;
        float lower = upper ? Haven.RiverWidths[rule.havenRiver - 1] : rule.width.y, depth = upper ? Haven.RiverDepths[rule.havenRiver - 1] : rule.depth;
        Run Start(Lake from) => new Run { Name = rule.name, From = from, Course = course, Width = new Vector2(Mathf.Min(rule.width.x, lower), lower), Depth = depth };
        Run current = null;
        Lake lake = null;
        int last = -1;
        foreach (WorldRiverStop stop in rule.stops)
        {
            int bench = NearestBench(stop.at, k => HoldsWater(k) && !wet[k]);
            if (bench < 0 || Vector2.Distance(BenchMiddle(bench), stop.at) > Recipe.cellSpacing * 1.5f)
            {
                WaterProblems.Add($"{rule.name}: no bench water can lie on near its stop at {stop.at}" +
                                  (bench < 0 ? "" : $" (the nearest is {Vector2.Distance(BenchMiddle(bench), stop.at):F0} m away)"));
                continue;
            }

            if (stop.lakeRadius > 0f && NearHaven(BenchMiddle(bench), Haven == null ? 250f : stop.lakeRadius))
            {
                WaterProblems.Add($"{rule.name}: its lake at {stop.at} lies on the slope to the Haven's ground");
            }

            Lake here = stop.lakeRadius > 0f ? LakeOn(bench, stop.lakeRadius, stop.lakeDepth) : null;
            List<int> ends = here != null ? here.Benches : new List<int> { bench };
            if (last < 0 && lake == null)
            {
                current = Start(here);
                if (here == null)
                {
                    current.Benches.Add(bench);
                }
            }
            else
            {
                List<int> from = current.Benches.Count > 0 ? new List<int> { last } : lake.Benches;
                List<int> way = BenchWay(from, ends.Contains, k => HoldsWater(k) && !wet[k], float.MaxValue);
                if (way == null)
                {
                    WaterProblems.Add($"{rule.name}: no way over the benches to its stop at {stop.at}");
                    continue;
                }

                current.Benches.AddRange(current.Benches.Count > 0 ? way.Skip(1) : way);
                if (here != null)
                {
                    current.To = here;
                    Keep(current);
                    current = Start(here);
                }
            }

            foreach (int k in ends)
            {
                wet[k] = true;
            }

            foreach (int k in current.Benches)
            {
                wet[k] = true;
            }

            if (here != null)
            {
                Lakes.Add(here);
                lake = here;
            }

            last = ends[0];
        }

        if (current == null)
        {
            return;
        }

        bool into = false;
        int gate = -1;
        if (rule.intoHavenLake && FindHavenGate(out gate, out int level, out Vector2 entry, out Vector2 mouth))
        {
            into = true;
            current.Tail = TailOver(entry, mouth);
            current.TailLevel = Haven.Lake.Level;
            Benches[gate].Level = Mathf.Min(Benches[gate].Level, level);
        }
        else if (rule.intoHavenLake)
        {
            WaterProblems.Add($"{rule.name}: the Haven's lake is not kept, or its tile has no open side");
        }
        else if (rule.havenRiver > 0)
        {
            into = FindRiverGate(rule.havenRiver - 1, out gate, out current.Tail, out current.TailLevel);
            if (!into)
            {
                WaterProblems.Add($"{rule.name}: no open bench by the Haven's river {rule.havenRiver} to come into it from");
            }
        }

        if (into)
        {
            int goal = gate;
            List<int> from = current.Benches.Count > 0 ? new List<int> { last } : lake.Benches;
            List<int> way = BenchWay(from, k => k == goal, k => (HoldsWater(k) || k == goal) && !wet[k], float.MaxValue);
            if (way != null)
            {
                current.Benches.AddRange(current.Benches.Count > 0 ? way.Skip(1) : way);
                current.IntoHaven = true;
            }
            else
            {
                WaterProblems.Add($"{rule.name}: no way over the benches to the Haven's {(rule.intoHavenLake ? "lake" : "river")}");
            }
        }

        if (current.Benches.Count > 1 || current.IntoHaven)
        {
            Keep(current);
        }
        else if (current.Benches.Count == 1)
        {
            WaterProblems.Add($"{rule.name}: nowhere to run to from its stop at {BenchMiddle(current.Benches[0])}");
        }
    }

    private void Keep(Run run)
    {
        runs.Add(run);
        foreach (int k in run.Benches)
        {
            wet[k] = true;
        }
    }

    // A lake about a bench: the benches whose middles its circle holds and that hang together with the first.
    private Lake LakeOn(int bench, float radius, float depth)
    {
        Vector2 middle = BenchMiddle(bench);
        var lake = new Lake { Radius = radius, Depth = depth, Land = Benches[bench].Land };
        var queue = new Queue<int>();
        lake.Benches.Add(bench);
        queue.Enqueue(bench);
        while (queue.Count > 0)
        {
            int k = queue.Dequeue();
            foreach (Edge edge in Benches[k].Edges)
            {
                int other = edge.Other(k);
                if (!lake.Benches.Contains(other) && !wet[other] && HoldsWater(other) && Vector2.Distance(BenchMiddle(other), middle) < radius * 1.05f)
                {
                    lake.Benches.Add(other);
                    queue.Enqueue(other);
                }
            }
        }

        foreach (int k in lake.Benches)
        {
            lake.Centre += BenchMiddle(k) / lake.Benches.Count;
        }

        return lake;
    }

    private int NearestBench(Vector2 at, Func<int, bool> fits)
    {
        int best = -1;
        float closest = float.MaxValue;
        for (int k = 0; k < Benches.Length; k++)
        {
            float squared = (BenchMiddle(k) - at).sqrMagnitude;
            if (squared < closest && fits(k))
            {
                closest = squared;
                best = k;
            }
        }

        return best;
    }

    // Where a river comes onto the Haven's tile: of the benches beside its open sides, the one from whose edge the Haven's lake is nearest
    // over low ground. The level is the highest the bench may stand for the water to run on down from it.
    private bool FindHavenGate(out int bench, out int level, out Vector2 gate, out Vector2 mouth)
    {
        bench = -1;
        level = 0;
        gate = mouth = default;
        if (Haven == null || Haven.Lake == null || !Recipe.keepLake)
        {
            return false;
        }

        // Inside the Haven's rim, the ground the tiles' seam carries on (HavenLandTile.OpenRim spreads it out to the edge).
        float rim = Haven.Recipe.rim.y + 10f, least = float.MaxValue;
        for (int k = 0; k < Benches.Length; k++)
        {
            Vector2 middle = BenchMiddle(k);
            if (wet[k] || Benches[k].Land < 0 || !Playable(middle, 25f) || HavenTileDistance(middle) <= 15f || HavenTileDistance(middle) > 110f)
            {
                continue;
            }

            var edge = new Vector2(Mathf.Clamp(middle.x, havenTile.xMin, havenTile.xMax), Mathf.Clamp(middle.y, havenTile.yMin, havenTile.yMax));
            Vector2 inward = (edge - middle).normalized;
            float ground = Haven.Height(edge + inward * rim);
            Vector2 shore = Haven.Lake.Shore(edge);
            float cost = Vector2.Distance(shore, edge) + 12f * Mathf.Max(0f, ground - Haven.Lake.Level) + 40f * Benches[k].Level;
            if (cost < least)
            {
                least = cost;
                bench = k;
                level = Mathf.FloorToInt((ground + 1.5f) / Recipe.step);
                gate = edge;
                mouth = shore + (Haven.Lake.Position - shore).normalized * 8f;
            }
        }

        return bench >= 0;
    }

    // Over the Haven's own ground: nearly straight down to the lake, a bend either way.
    private List<Vector2> TailOver(Vector2 gate, Vector2 mouth)
    {
        var tail = new List<Vector2>();
        Vector2 over = mouth - gate, side = Vector2.Perpendicular(over.normalized);
        float swing = waterRandom.Next(2) == 0 ? 7f : -7f;
        for (float d = 0f; d < over.magnitude; d += 4f)
        {
            float t = d / over.magnitude;
            tail.Add(gate + over * t + side * (swing * Mathf.Sin(t * Mathf.PI * 2f) * Smooth(t / 0.2f) * Smooth((1f - t) / 0.2f)));
        }

        tail.Add(mouth);
        return tail;
    }

    // The way water takes over the benches from any of some to the first that fits: short, and dear where it climbs (the benches after a
    // climb must come down to it). Null when there is none, or only one longer than the most metres.
    private List<int> BenchWay(IReadOnlyList<int> from, Func<int, bool> goal, Func<int, bool> open, float most)
    {
        const float climb = 400f;
        var cost = new float[Benches.Length];
        var run = new float[Benches.Length];
        var came = new int[Benches.Length];
        for (int k = 0; k < cost.Length; k++)
        {
            cost[k] = float.MaxValue;
            came[k] = -1;
        }

        var queue = new SortedSet<(float, int)>();
        foreach (int k in from)
        {
            cost[k] = 0f;
            queue.Add((0f, k));
        }

        while (queue.Count > 0)
        {
            (float _, int current) = queue.Min;
            queue.Remove(queue.Min);
            if (goal(current))
            {
                var way = new List<int>();
                for (int k = current; k >= 0; k = came[k])
                {
                    way.Add(k);
                }

                way.Reverse();
                return way;
            }

            foreach (Edge edge in Benches[current].Edges)
            {
                int next = edge.Other(current);
                if (edge.HalfLength < LeastGate || (!goal(next) && !open(next)))
                {
                    continue;
                }

                float metres = Vector2.Distance(Benches[current].Site, Benches[next].Site);
                float total = cost[current] + metres + climb * Mathf.Max(0, Benches[next].Level - Benches[current].Level);
                if (total >= cost[next] || run[current] + metres > most)
                {
                    continue;
                }

                queue.Remove((cost[next], next));
                cost[next] = total;
                run[next] = run[current] + metres;
                came[next] = current;
                queue.Add((total, next));
            }
        }

        return null;
    }

    // Brings benches down, never up, until the water runs: no bench more than a step above a neighbour, none of a run above the one
    // before it, a lake's all level. Each rule only lowers, so it ends, and at the end all three hold.
    private void SettleLevels()
    {
        bool changed = true;
        bool Lower(int bench, int to)
        {
            if (Benches[bench].Level <= to)
            {
                return false;
            }

            Benches[bench].Level = to;
            return true;
        }

        while (changed)
        {
            changed = false;
            foreach (Edge edge in Edges)
            {
                changed |= Lower(edge.A, Benches[edge.B].Level + 1) | Lower(edge.B, Benches[edge.A].Level + 1);
            }

            foreach (Run run in runs)
            {
                for (int i = 0; i + 1 < run.Benches.Count; i++)
                {
                    changed |= Lower(run.Benches[i + 1], Benches[run.Benches[i]].Level);
                }
            }

            foreach (Lake lake in Lakes)
            {
                int low = lake.Benches.Min(k => Benches[k].Level);
                foreach (int k in lake.Benches)
                {
                    changed |= Lower(k, low);
                }
            }
        }
    }

    // ------------------------------------------------------------------ meres and springs

    // How far a bench's middle lies from its nearest edge.
    private float BenchRoom(int bench)
    {
        float room = float.MaxValue;
        foreach (Edge edge in Benches[bench].Edges)
        {
            room = Mathf.Min(room, Vector2.Distance(Benches[bench].Site, Benches[edge.Other(bench)].Site) * 0.5f);
        }

        return room;
    }

    // Dry, with no water on the benches round it.
    private bool FarFromWater(int bench) => !wet[bench] && Benches[bench].Edges.TrueForAll(edge => !wet[edge.Other(bench)]);

    private void PlaceMeres(int land)
    {
        WorldLand rules = Recipe.lands[land];
        if (rules.meres <= 0)
        {
            return;
        }

        List<int> benches = Shuffled(Enumerable.Range(0, Benches.Length).Where(k => Benches[k].Land == land && HoldsWater(k)));
        int placed = 0;
        foreach (int k in benches)
        {
            if (placed >= rules.meres)
            {
                break;
            }

            Vector2 middle = BenchMiddle(k);
            float radius = Mathf.Min(WaterRange(rules.mereRadius.x, rules.mereRadius.y), BenchRoom(k) - ShoreRoom);
            if (radius < rules.mereRadius.x || !FarFromWater(k) || NearHaven(middle, Haven == null ? 250f : radius + 10f)
                || Lakes.Exists(lake => Vector2.Distance(lake.Centre, middle) < MereSpacing + lake.Radius))
            {
                continue;
            }

            var mere = new Lake { Centre = middle, Radius = radius, Depth = rules.mereDepth, Land = land };
            mere.Benches.Add(k);
            Lakes.Add(mere);
            wet[k] = true;
            StreamFrom(mere, 0f);
            SettleLevels();
            placed++;
        }

        if (placed < rules.meres)
        {
            WaterProblems.Add($"{rules.name}: room for {placed} of its {rules.meres} meres");
        }
    }

    private void PlaceSprings(int land)
    {
        WorldLand rules = Recipe.lands[land];
        if (rules.springs <= 0)
        {
            return;
        }

        // The higher benches first: water rises at the foot of the next rise, and has somewhere to run.
        int placed = 0;
        foreach (int k in Shuffled(Enumerable.Range(0, Benches.Length).Where(k => Benches[k].Land == land && HoldsWater(k))).OrderByDescending(k => Benches[k].Level))
        {
            if (placed >= rules.springs)
            {
                break;
            }

            Vector2 middle = BenchMiddle(k);
            if (!FarFromWater(k) || NearHaven(middle, Haven == null ? 250f : 25f) || BenchRoom(k) < SpringRadius + ShoreRoom + 10f
                || Lakes.Exists(lake => Vector2.Distance(lake.Centre, middle) < MereSpacing * 0.7f + lake.Radius))
            {
                continue;
            }

            // Up the bench from its middle, so most of it stays open.
            var pool = new Lake { Centre = middle + HavenWorldPlan.Dir(WaterRange(0f, 360f)) * 12f, Radius = SpringRadius, Depth = 0.8f, Land = land, Spring = true };
            pool.Benches.Add(k);
            Lakes.Add(pool);
            wet[k] = true;
            if (!StreamFrom(pool, 120f))
            {
                Lakes.Remove(pool);
                wet[k] = false;
                continue;
            }

            SettleLevels();
            placed++;
        }

        if (placed < rules.springs)
        {
            WaterProblems.Add($"{rules.name}: room for {placed} of its {rules.springs} springs");
        }
    }

    // A stream from a mere or a spring over the benches to the nearest water, where one is near enough and no climb stands between.
    private bool StreamFrom(Lake lake, float shortest)
    {
        List<int> way = BenchWay(lake.Benches, k => wet[k] && !lake.Benches.Contains(k), k => HoldsWater(k) && !wet[k], Recipe.longestStream);
        if (way == null || way.Count < 2)
        {
            return false;
        }

        float metres = 0f;
        for (int i = 0; i + 1 < way.Count; i++)
        {
            metres += Vector2.Distance(Benches[way[i]].Site, Benches[way[i + 1]].Site);
            if (Benches[way[i + 1]].Level > Benches[way[i]].Level)
            {
                return false;
            }
        }

        if (metres < shortest)
        {
            return false;
        }

        float width = WaterRange(Recipe.streamWidth.x, Recipe.streamWidth.y);
        var run = new Run
        {
            Name = "Stream", From = lake, Stream = true, Course = runs.Count > 0 ? runs.Max(other => other.Course) + 1 : 0,
            Width = new Vector2(width, width), Depth = StreamDepth, To = Lakes.Find(other => other.Benches.Contains(way[way.Count - 1])),
        };
        run.Benches.AddRange(way);
        Keep(run);
        return true;
    }

    private List<int> Shuffled(IEnumerable<int> items)
    {
        List<int> list = items.ToList();
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = waterRandom.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return list;
    }

    // ------------------------------------------------------------------ the lakes' shores

    // Each lake's shore, marched out from its middle over its own level ground until a cliff, a scramble's foot or another level is
    // near, or its size is reached; a lake with no room is dropped, its stream rising at its bench instead.
    private void ShapeLakes()
    {
        const int points = 48;
        for (int n = Lakes.Count - 1; n >= 0; n--)
        {
            Lake lake = Lakes[n];
            int level = Benches[lake.Benches[0]].Level;
            lake.Level = level * Recipe.step - WaterBelow;
            float salt = WaterRange(0f, 500f), room = lake.Spring ? 4f : ShoreRoom;
            var open = new float[points];
            for (int i = 0; i < points; i++)
            {
                Vector2 way = HavenWorldPlan.Dir(i * 360f / points);
                // Its own outline: broad bays and points with smaller ones on them, none on a pool.
                float wobble = lake.Spring ? 1f : 0.55f + 0.65f * Mathf.PerlinNoise(salt + way.x * 1.2f, salt + way.y * 1.2f)
                                                         + 0.3f * Mathf.PerlinNoise(salt + way.x * 3.1f, salt - way.y * 3.1f);
                float most = lake.Radius * wobble, reach = 0f;
                while (reach < most + room && FlatAt(lake.Centre + way * (reach + 2f), level))
                {
                    reach += 2f;
                }

                open[i] = Mathf.Clamp(reach - room, 0f, most);
            }

            // No spit or inlet sharper than a shore: a point lies at most this much farther out than the one beside it.
            float step = Mathf.Max(1.5f, lake.Radius * 0.1f);
            for (int pass = 0; pass < points; pass++)
            {
                for (int i = 0; i < points; i++)
                {
                    open[i] = Mathf.Min(open[i], Mathf.Min(open[(i + 1) % points], open[(i + points - 1) % points]) + step);
                }
            }

            if (open.Average() < (lake.Spring ? SpringRadius * 0.6f : LeastLake) || open.Min() < 2f)
            {
                WaterProblems.Add($"{LandName(lake.Land)}: no room for a lake at {lake.Centre}");
                foreach (Run run in runs)
                {
                    run.From = run.From == lake ? null : run.From;
                    run.To = run.To == lake ? null : run.To;
                }

                Lakes.RemoveAt(n);
                continue;
            }

            for (int i = 0; i < points; i++)
            {
                float smooth = (open[(i + points - 1) % points] + open[i] * 2f + open[(i + 1) % points]) * 0.25f;
                // Clockwise bearings, laid out against the clock as the World Builder's lakes are.
                lake.Shore.Insert(0, lake.Centre + HavenWorldPlan.Dir(i * 360f / points) * Mathf.Min(open[i] + 1f, smooth));
            }
        }
    }

    // True on a bench of this level, clear of the rises to its neighbours.
    private bool FlatAt(Vector2 point, int level)
    {
        Vector2 mapped = Wandered(point);
        float ground = BenchGround(mapped, out float _, out int nearest);
        return Benches[nearest].Level == level && Mathf.Abs(ground - level * Recipe.step) < 0.3f && EdgeDistance(point) - WallInset(point) > 12f;
    }
}
