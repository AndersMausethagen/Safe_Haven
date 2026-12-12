using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The lines of the world's rivers and streams (part of HavenWorldMap, in its own file; their benches and lakes are in .Water, where
/// they are crossed in .Fords). A line runs through the middles of the edges between its benches, swinging from side to side on the
/// flat and straight over each cliff, where it falls; it starts and ends inside the lakes it joins. The distance to water lies on the
/// ground grid for the routes, the places and the reach to read.
/// </summary>
public sealed partial class HavenWorldMap
{
    private const float StreamDepth = 0.5f;
    // Metres between a river's knots, and either side of a fall's lip where its level holds.
    private const float KnotSpacing = 14f;
    private const float FallNear = 1.4f, FallFar = 7f; // near enough that the sheet stands steeper than 65 degrees and runs white (Water.shader)
    // The farthest the grid knows its distance to water.
    private const float WaterKnown = 60f;

    /// <summary>A river or stream: its line of knots from source to mouth, the water's level (metres above the portal's ground), its
    /// width and how much of its depth it has at each (a ford's knot is broad and shallow).</summary>
    public sealed class River
    {
        public string Name;
        public bool Stream;
        public float Depth;
        /// <summary>It ends in the Haven's lake.</summary>
        public bool IntoHaven;
        public List<Vector2> Line = new List<Vector2>();
        public List<float> Levels = new List<float>();
        public List<float> Widths = new List<float>();
        public List<float> Depths = new List<float>();

        /// <summary>Too deep to wade but at its fords (DeepWater: creatures and people who do not swim keep out of it).</summary>
        public bool Deep => Depth > DeepWater.Depth;
        public float Length => LengthOf(Line);
    }

    public readonly List<River> Rivers = new List<River>();
    /// <summary>The lip of each fall.</summary>
    public readonly List<Vector2> Falls = new List<Vector2>();

    private float[] groundLake, groundRiver;
    private bool[] groundDeep;

    // Once the levels stand: the cliffs the water falls over keep no scramble, then each run's line, the rivers' before the streams that
    // join them.
    private void DrawRivers()
    {
        foreach (Run run in runs)
        {
            for (int i = 0; i + 1 < run.Benches.Count; i++)
            {
                if (Benches[run.Benches[i]].Level != Benches[run.Benches[i + 1]].Level)
                {
                    EdgeBetween(run.Benches[i], run.Benches[i + 1]).Closed = true;
                }
            }
        }

        ShapeLakes();
        foreach (Run run in runs)
        {
            List<Vector2> line = Trimmed(Course(run), run);
            if (line.Count < 2)
            {
                WaterProblems.Add($"{run.Name}: no room for a line from {BenchMiddle(run.Benches[0])}");
                continue;
            }

            run.River = new River { Name = run.Name, Stream = run.Stream, Depth = run.Depth, IntoHaven = run.IntoHaven };
            Rivers.Add(run.River);
            PlaceKnots(run, line);
        }

        // A course's width grows from where it rises to where it ends, through all its stretches.
        foreach (IGrouping<int, Run> course in runs.Where(run => run.River != null).GroupBy(run => run.Course))
        {
            float total = course.Sum(run => run.River.Length), passed = 0f;
            foreach (Run run in course)
            {
                List<Vector2> line = run.River.Line;
                for (int i = 0; i < line.Count; i++)
                {
                    passed += i > 0 ? Vector2.Distance(line[i - 1], line[i]) : 0f;
                    run.River.Widths.Add(Mathf.Lerp(run.Width.x, run.Width.y, passed / Mathf.Max(1f, total)));
                    run.River.Depths.Add(1f);
                }
            }
        }
    }

    private Edge EdgeBetween(int a, int b) => Benches[a].Edges.Find(edge => edge.Other(a) == b);

    // A run's line in world points about 2 m apart: in on a bench at the middle of the edge it shares with the last (square over it), past
    // its middle and out again, the corners rounded, then swinging from side to side where the bench has room.
    private List<Vector2> Course(Run run)
    {
        List<int> benches = run.Benches;
        var line = new List<Vector2>();
        if (run.From != null)
        {
            line.Add(Wandered(run.From.Centre));
        }

        if (run.From == null || Vector2.Distance(line[0], Benches[benches[0]].Site) > 15f)
        {
            line.Add(Benches[benches[0]].Site);
        }

        Vector2 entered = line[line.Count - 1];
        for (int i = 0; i + 1 < benches.Count; i++)
        {
            Edge edge = EdgeBetween(benches[i], benches[i + 1]);
            Vector2 site = Benches[benches[i]].Site, over = (Benches[benches[i + 1]].Site - site).normalized;
            Vector2 gate = edge.Middle + edge.Along * (WaterRange(-0.3f, 0.3f) * Mathf.Max(0f, edge.HalfLength - LeastGate));
            if (i > 0)
            {
                // Between the two gates, drawn towards the bench's middle: inside the bench, which is convex.
                line.Add(Vector2.Lerp((entered + gate) * 0.5f, site, 0.35f));
            }

            line.Add(gate - over * 10f);
            line.Add(gate);
            line.Add(gate + over * 10f);
            entered = gate;
        }

        int last = benches[benches.Count - 1];
        if (run.To != null)
        {
            line.Add(Vector2.Lerp(entered, Benches[last].Site, 0.6f));
            line.Add(Wandered(run.To.Centre));
        }
        else
        {
            line.Add(run.Stream ? Wandered(Joins(last, entered)) : Benches[last].Site);
        }

        line = Rounded(Rounded(Rounded(line)));
        List<Vector2> course = Swing(Even(line, 4f), run.Stream ? 5f : 10f, run.Stream ? 42f : 75f).ConvertAll(Unwandered);
        if (run.IntoHaven)
        {
            // Over the Haven's own ground: nearly straight down to the lake, a bend either way.
            Vector2 over = havenMouth - havenGate, side = Vector2.Perpendicular(over.normalized);
            float swing = waterRandom.Next(2) == 0 ? 7f : -7f;
            for (float d = 0f; d < over.magnitude; d += 4f)
            {
                float t = d / over.magnitude;
                course.Add(havenGate + over * t + side * (swing * Mathf.Sin(t * Mathf.PI * 2f) * Smooth(t / 0.2f) * Smooth((1f - t) / 0.2f)));
            }

            course.Add(havenMouth);
        }

        return Even(course, 2f);
    }

    // The point of the rivers' lines on a bench a stream runs into, nearest where it comes in (the bench's middle when none runs there).
    private Vector2 Joins(int bench, Vector2 enteredMapped)
    {
        Vector2 entered = Unwandered(enteredMapped), best = BenchMiddle(bench);
        float closest = float.MaxValue;
        foreach (River river in Rivers)
        {
            foreach (Vector2 on in Even(river.Line, 3f))
            {
                float squared = (on - entered).sqrMagnitude;
                if (squared < closest && Nearest(Wandered(on)) == bench && CliffDistance(on) > 5f)
                {
                    closest = squared;
                    best = on;
                }
            }
        }

        return best;
    }

    // The line from a few metres inside the lake it leaves to a few metres inside the one it ends in.
    private static List<Vector2> Trimmed(List<Vector2> line, Run run)
    {
        const int inside = 3; // points 2 m apart
        int first = 0, last = line.Count - 1;
        if (run.From != null)
        {
            first = Mathf.Max(0, line.FindLastIndex(point => run.From.Edge(point) < 0f) - inside);
        }

        if (run.To != null)
        {
            int shore = line.FindIndex(Mathf.Min(last, first + inside + 1), point => run.To.Edge(point) < 0f);
            last = shore < 0 ? last : Mathf.Min(last, shore + inside);
        }

        return last - first < 5 ? new List<Vector2>() : line.GetRange(first, last - first + 1);
    }

    // A river's knots along its line with the water's level at each: one every so often, and four about each cliff it comes down (level to
    // its lip, down within 5 m). It never rises: over a bench that stands higher it runs on at the level it has.
    private void PlaceKnots(Run run, List<Vector2> line)
    {
        var knots = new List<Vector2> { line[0] };
        int lowest = Level(line[0]);
        float walked = 0f, since = 0f, total = LengthOf(line);
        var lastFall = new Vector2(float.MaxValue, float.MaxValue);
        for (int i = 1; i < line.Count; i++)
        {
            Vector2 on = line[i];
            float step = Vector2.Distance(line[i - 1], on);
            walked += step;
            since += step;
            bool haven = OnHavenTile(on);
            int level = haven ? lowest : Level(on);
            if (level < lowest)
            {
                lowest = level;
                if (walked > FallFar && total - walked > FallFar)
                {
                    Vector2 along = (line[Mathf.Min(line.Count - 1, i + 2)] - line[Mathf.Max(0, i - 3)]).normalized;
                    Vector2 lip = (line[i - 1] + on) * 0.5f;
                    while (knots.Count > 1 && Vector2.Distance(knots[knots.Count - 1], lip) < FallFar + 2f)
                    {
                        knots.RemoveAt(knots.Count - 1);
                    }

                    knots.Add(lip - along * FallFar);
                    knots.Add(lip - along * FallNear);
                    knots.Add(lip + along * FallNear);
                    knots.Add(lip + along * FallFar);
                    Falls.Add(lip);
                    lastFall = lip;
                    since = -FallFar;
                }
            }
            else if (since >= (haven ? 6f : KnotSpacing) && total - walked > KnotSpacing * 0.5f && Vector2.Distance(on, lastFall) > FallFar + 4f)
            {
                knots.Add(on);
                since = 0f;
            }
        }

        knots.Add(line[line.Count - 1]);
        float water = float.MaxValue;
        foreach (Vector2 knot in knots)
        {
            water = Mathf.Min(water, (OnHavenTile(knot) ? Height(knot) : Level(knot) * Recipe.step) - WaterBelow);
            run.River.Levels.Add(run.IntoHaven ? Mathf.Max(water, Haven.Lake.Level) : water);
        }

        run.River.Line = knots;
    }

    // ------------------------------------------------------------------ lines' shapes

    private static float LengthOf(List<Vector2> line)
    {
        float length = 0f;
        for (int i = 1; i < line.Count; i++)
        {
            length += Vector2.Distance(line[i - 1], line[i]);
        }

        return length;
    }

    // Each corner cut a quarter of the way along both its sides.
    private static List<Vector2> Rounded(List<Vector2> line)
    {
        var round = new List<Vector2>();
        for (int i = 0; i + 1 < line.Count; i++)
        {
            round.Add(Vector2.Lerp(line[i], line[i + 1], i == 0 ? 0f : 0.25f));
            round.Add(Vector2.Lerp(line[i], line[i + 1], i + 2 == line.Count ? 1f : 0.75f));
        }

        return round;
    }

    // Points a fixed distance apart along a line, its ends kept.
    private static List<Vector2> Even(List<Vector2> line, float spacing)
    {
        var even = new List<Vector2> { line[0] };
        float next = spacing;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            float length = Vector2.Distance(line[i], line[i + 1]);
            for (; next <= length; next += spacing)
            {
                even.Add(Vector2.Lerp(line[i], line[i + 1], next / length));
            }

            next -= length;
        }

        if (even.Count > 1 && Vector2.Distance(even[even.Count - 1], line[line.Count - 1]) < spacing * 0.5f)
        {
            even.RemoveAt(even.Count - 1);
        }

        even.Add(line[line.Count - 1]);
        return even;
    }

    // A line on the bench map swung from side to side, less near its ends and by the cliffs and never off its bench's level.
    private List<Vector2> Swing(List<Vector2> line, float swing, float wavelength)
    {
        float phase = WaterRange(0f, Mathf.PI * 2f), salt = WaterRange(0f, 500f), along = 0f, total = LengthOf(line);
        var swung = new List<Vector2>(line);
        for (int i = 1; i + 1 < line.Count; i++)
        {
            along += Vector2.Distance(line[i - 1], line[i]);
            Vector2 side = Vector2.Perpendicular((line[i + 1] - line[i - 1]).normalized);
            float wave = Mathf.Sin(along / wavelength * Mathf.PI * 2f + phase) * 0.65f + (Mathf.PerlinNoise(along / (wavelength * 1.7f), salt) - 0.5f) * 1.4f;
            BenchGround(line[i], out float cliff, out int bench);
            float most = swing * wave * Smooth(Mathf.Min(along, total - along) / 25f) * Smooth((cliff - 6f) / 14f);
            for (int halve = 0; halve < 4 && Mathf.Abs(most) > 0.5f; halve++, most *= 0.5f)
            {
                Vector2 to = line[i] + side * most;
                BenchGround(to, out float near, out int on);
                if (Benches[on].Level == Benches[bench].Level && near >= Mathf.Min(cliff, 8f))
                {
                    swung[i] = to;
                    break;
                }
            }
        }

        // The halved swings leave small kinks.
        for (int pass = 0; pass < 3; pass++)
        {
            var even = new List<Vector2>(swung);
            for (int i = 1; i + 1 < swung.Count; i++)
            {
                even[i] = (swung[i - 1] + swung[i] * 2f + swung[i + 1]) * 0.25f;
            }

            swung = even;
        }

        return swung;
    }

    // ------------------------------------------------------------------ the distance to water

    // Metres to the nearest lake's shore and the nearest river's edge on the ground grid (below zero in the water), and where the water is
    // too deep to wade: a lake past its shallows, a river but at its crossings.
    private void SampleWater()
    {
        int count = groundColumns * groundRows;
        groundLake = new float[count];
        groundRiver = new float[count];
        groundDeep = new bool[count];
        for (int k = 0; k < count; k++)
        {
            groundLake[k] = groundRiver[k] = WaterKnown;
        }

        foreach (Lake lake in Lakes)
        {
            ForGround(lake.Centre, lake.Centre, lake.Shore.Max(point => Vector2.Distance(point, lake.Centre)) + WaterKnown, (k, point) =>
            {
                float edge = lake.Edge(point);
                groundLake[k] = Mathf.Min(groundLake[k], edge);
                groundDeep[k] |= lake.Depth > DeepWater.Depth && edge < -2.5f;
            });
        }

        foreach (River river in Rivers)
        {
            for (int i = 0; i + 1 < river.Line.Count; i++)
            {
                Vector2 a = river.Line[i], along = river.Line[i + 1] - a;
                float from = river.Widths[i], to = river.Widths[i + 1];
                ForGround(a, river.Line[i + 1], WaterKnown, (k, point) =>
                {
                    float t = Mathf.Clamp01(Vector2.Dot(point - a, along) / Mathf.Max(1e-4f, along.sqrMagnitude));
                    float middle = Vector2.Distance(a + along * t, point), half = Mathf.Lerp(from, to, t) * 0.5f;
                    groundRiver[k] = Mathf.Min(groundRiver[k], middle - half);
                    // At least half a cell either side, so no walk over the grid slips between two of its points.
                    groundDeep[k] |= river.Deep && middle < Mathf.Max(half, GroundCell * 0.52f);
                });
            }
        }

        OpenCrossings(0);
    }

    private void ForGround(Vector2 a, Vector2 b, float reach, System.Action<int, Vector2> cell)
    {
        int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach - Bounds.xMin) / GroundCell));
        int x1 = Mathf.Min(groundColumns - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach - Bounds.xMin) / GroundCell));
        int y0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - reach - Bounds.yMin) / GroundCell));
        int y1 = Mathf.Min(groundRows - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + reach - Bounds.yMin) / GroundCell));
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                cell(y * groundColumns + x, GroundPoint(x, y));
            }
        }
    }

    /// <summary>Metres from a point to the edge of the nearest lake, river or stream of the world's own (below zero in it), up to 60; the
    /// Haven's own water is not counted.</summary>
    public float WaterDistance(Vector2 point)
    {
        if (groundLake == null)
        {
            return WaterKnown;
        }

        float x = Mathf.Clamp((point.x - Bounds.xMin) / GroundCell, 0f, groundColumns - 1.001f), y = Mathf.Clamp((point.y - Bounds.yMin) / GroundCell, 0f, groundRows - 1.001f);
        int k = (int)y * groundColumns + (int)x;
        float tx = x - (int)x, ty = y - (int)y;
        float At(int cell) => Mathf.Min(groundLake[cell], groundRiver[cell]);
        return Mathf.Lerp(Mathf.Lerp(At(k), At(k + 1), tx), Mathf.Lerp(At(k + groundColumns), At(k + groundColumns + 1), tx), ty);
    }

    /// <summary>True where the world's own water is too deep to wade.</summary>
    public bool DeepAt(Vector2 point) => groundDeep != null && groundDeep[GroundIndex(point)];

    private bool InLake(Vector2 point) => groundLake[GroundIndex(point)] < 4f;

    // How much dearer a way is through or by the water: across a river what sends it a good way round to a crossing, its banks a little,
    // a fall a great deal.
    private float WaterCost(Vector2 point, float cell)
    {
        float river = groundRiver[GroundIndex(point)];
        if (river > 12f)
        {
            return 1f;
        }

        if (Falls.Exists(fall => (fall - point).sqrMagnitude < 20f * 20f))
        {
            return 12f;
        }

        if (WaterCrossings.Exists(crossing => (crossing.At - point).sqrMagnitude < 10f * 10f))
        {
            return 1.2f;
        }

        return river < cell * 0.5f ? 7f : river < 6f ? 2f : 1f;
    }
}
