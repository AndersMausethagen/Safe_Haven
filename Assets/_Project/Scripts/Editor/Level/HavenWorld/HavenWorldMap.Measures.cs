using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The measures of the Haven's world (part of HavenWorldMap, in its own file), land by land as the Haven's planner measures the
/// Haven: the share of a land's ground that can be walked to from the portal, the walks along its ways that pass nothing, the ways
/// that end at nothing and the ground with nothing near; border by border, its crossings and the metres with no cliff to read it by;
/// tile by tile, the ground layers its lands need against the 14 one pass paints and the 16 a terrain may hold. The ground is sampled
/// once onto a 5 m grid that the routes and the reach both read.
/// </summary>
public sealed partial class HavenWorldMap
{
    private const float GroundCell = 5f;
    // Higher than this between two cells 5 m apart is climbed, not walked (the Haven's planner: 3.4 m over 4 m).
    private const float WalkableRise = 3.4f;
    // Deeper than this, still water is swum or sailed, not walked.
    private const float WadeDepth = 1.1f;
    private const float WaySample = 4f;

    /// <summary>Ground with nothing within this many metres of it counts as empty.</summary>
    public const float EmptyBeyond = 45f;

    /// <summary>A land's measures.</summary>
    public sealed class LandReport
    {
        public int Land;
        /// <summary>Square kilometres of ground inside the forest wall, outside the keep mask.</summary>
        public float Area;
        public float ReachableShare = 1f;
        /// <summary>The Traces' sources in it and how many its recipe asks for; the forks of its roads, and how many are marked.</summary>
        public int Sources, SourcesAsked, Forks, MarkedForks;
        /// <summary>The longest stretch of road with no choice on it (a fork, a path that leaves, a stone), in metres.</summary>
        public float LongestWithoutChoice;
        /// <summary>The fewest ways that meet at one of its stones.</summary>
        public int FewestWaysAtStone;
        public int Stones, Places, PlacesAsked, PlacesWithoutPrefab, Glades, Zones, Nodes, Scenes;
        public float WayMetres;
        public float LongestDullWalk;
        public int DullWalks, DeadEnds;
        /// <summary>The longest walk along its ways from one thing worth stopping for to the next, in metres (WorthStopping).</summary>
        public float LongestToAFind;
        public float EmptyShare;
        /// <summary>The share of its ground inside the forest wall under its lakes, rivers and streams.</summary>
        public float WaterShare;
        public int Lakes, Fords, Bridges, Falls;
        public float RiverMetres;
        /// <summary>Metres of its ways in water too deep to wade, no ford or bridge there (there should be none).</summary>
        public float DrownedMetres;
    }

    /// <summary>A border's measures: its crossings, and the metres where its two lands meet on one level.</summary>
    public sealed class BorderReport
    {
        public int A, B;
        public int Crossings;
        public float OpenMetres;
    }

    /// <summary>A tile's ground: the lands on it and the layers they need.</summary>
    public sealed class TileReport
    {
        public Vector2Int Tile;
        /// <summary>The lands on it, the most first, with their share of its ground.</summary>
        public readonly List<(int land, float share)> Lands = new List<(int, float)>();
        public readonly List<TerrainLayer> Layers = new List<TerrainLayer>();
        /// <summary>The lands painted here with all their grounds: the one that holds most of it, and each other whose grounds all fit. The
        /// same land then looks the same on both sides of a seam; a land that does not fit shows its border grounds only.</summary>
        public readonly HashSet<int> Whole = new HashSet<int>();
        /// <summary>The ground layers that get paint (at most 14 in one pass).</summary>
        public int Painted => Layers.Count;
        /// <summary>Its slots with the kept terrain's empty ones (at most 16; empty slots are reused when one is needed).</summary>
        public int Total;
    }

    public readonly List<LandReport> LandReports = new List<LandReport>();
    public readonly List<BorderReport> BorderReports = new List<BorderReport>();
    public readonly List<TileReport> TileReports = new List<TileReport>();
    public readonly List<(Vector2 from, Vector2 to, float length, int land)> DullWalks = new List<(Vector2, Vector2, float, int)>();
    public readonly List<Vector2> DeadEnds = new List<Vector2>();
    public readonly List<Vector2> EmptyGround = new List<Vector2>();

    /// <summary>The most ground layers painted on a tile: what one pass of the terrain shader reads.</summary>
    public const int PaintedMost = 14;

    private int groundColumns, groundRows;
    private float[] groundHeights, groundRoom, groundKeep, groundKeepDepth;
    private bool[] groundOnLand, groundBorderCliff, reachable;

    // ------------------------------------------------------------------ the ground grid

    // Heights, the room inside the forest wall, the keep mask (and how deep in it), and the borders' cliffs on a 5 m grid of the world,
    // points on its corners.
    private void SampleGround()
    {
        groundColumns = Mathf.CeilToInt(Bounds.width / GroundCell) + 1;
        groundRows = Mathf.CeilToInt(Bounds.height / GroundCell) + 1;
        int count = groundColumns * groundRows;
        groundHeights = new float[count];
        groundRoom = new float[count];
        groundKeep = new float[count];
        groundOnLand = new bool[count];
        groundBorderCliff = new bool[count];
        Parallel.For(0, groundRows, j =>
        {
            for (int i = 0; i < groundColumns; i++)
            {
                Vector2 point = GroundPoint(i, j);
                int k = j * groundColumns + i;
                groundHeights[k] = Height(point);
                groundRoom[k] = EdgeDistance(point) - WallInset(point);
                groundKeep[k] = KeepWeight(point);
                groundOnLand[k] = groundKeep[k] >= 0.5f || SiteLand(point) >= 0;
                groundBorderCliff[k] = groundKeep[k] <= 0f && OnBorderCliff(point);
            }
        });

        // Metres from each point whole in the keep mask to the nearest point that is not (along the grid, so never less than the truth).
        groundKeepDepth = new float[count];
        var queue = new Queue<int>();
        for (int k = 0; k < count; k++)
        {
            groundKeepDepth[k] = groundKeep[k] >= 0.999f ? float.MaxValue : 0f;
            if (groundKeepDepth[k] == 0f)
            {
                queue.Enqueue(k);
            }
        }

        while (queue.Count > 0)
        {
            int cell = queue.Dequeue();
            int x = cell % groundColumns, y = cell / groundColumns;
            for (int n = 0; n < 4; n++)
            {
                int nx = x + (n == 0 ? 1 : n == 1 ? -1 : 0), ny = y + (n == 2 ? 1 : n == 3 ? -1 : 0);
                int other = ny * groundColumns + nx;
                if (nx >= 0 && ny >= 0 && nx < groundColumns && ny < groundRows && groundKeepDepth[other] == float.MaxValue)
                {
                    groundKeepDepth[other] = groundKeepDepth[cell] + GroundCell;
                    queue.Enqueue(other);
                }
            }
        }
    }

    private Vector2 GroundPoint(int i, int j) => new Vector2(Mathf.Min(Bounds.xMin + i * GroundCell, Bounds.xMax), Mathf.Min(Bounds.yMin + j * GroundCell, Bounds.yMax));

    private int GroundIndex(Vector2 point)
    {
        int i = Mathf.Clamp(Mathf.RoundToInt((point.x - Bounds.xMin) / GroundCell), 0, groundColumns - 1);
        int j = Mathf.Clamp(Mathf.RoundToInt((point.y - Bounds.yMin) / GroundCell), 0, groundRows - 1);
        return j * groundColumns + i;
    }

    private float GridHeight(Vector2 point)
    {
        float x = Mathf.Clamp((point.x - Bounds.xMin) / GroundCell, 0f, groundColumns - 1.001f), y = Mathf.Clamp((point.y - Bounds.yMin) / GroundCell, 0f, groundRows - 1.001f);
        int x0 = (int)x, y0 = (int)y;
        float tx = x - x0, ty = y - y0;
        return Mathf.Lerp(Mathf.Lerp(groundHeights[y0 * groundColumns + x0], groundHeights[y0 * groundColumns + x0 + 1], tx),
                          Mathf.Lerp(groundHeights[(y0 + 1) * groundColumns + x0], groundHeights[(y0 + 1) * groundColumns + x0 + 1], tx), ty);
    }

    private bool GridPlayable(Vector2 point, float margin)
    {
        int k = GroundIndex(point);
        return groundOnLand[k] && groundRoom[k] > margin;
    }

    private float GridKeep(Vector2 point) => groundKeep[GroundIndex(point)];

    private float GridKeepDepth(Vector2 point) => groundKeepDepth[GroundIndex(point)];

    private bool GridBorderCliff(Vector2 point) => groundBorderCliff[GroundIndex(point)];

    // ------------------------------------------------------------------ what can be walked to

    /// <summary>True where the ground can be walked to from the portal (always true before the plan has worked it out).</summary>
    public bool Reachable(Vector2 point) => reachable == null || reachable[GroundIndex(point)];

    // From the portal over the grid, from each point to its neighbours where the ground rises no faster than can be walked, the water
    // is shallow enough to wade and the forest wall is not passed. A way always passes: where it climbs a cliff it gets a ramp.
    private void FindReachable()
    {
        int count = groundColumns * groundRows;
        var deep = (bool[])groundDeep.Clone();
        if (Haven != null)
        {
            Parallel.For(0, groundRows, j =>
            {
                for (int i = 0; i < groundColumns; i++)
                {
                    int k = j * groundColumns + i;
                    if (groundKeep[k] < 0.5f)
                    {
                        continue;
                    }

                    Vector2 point = GroundPoint(i, j);
                    deep[k] |= Haven.Lake != null && Haven.Lake.Edge(point) < 0f && Haven.Lake.Level - groundHeights[k] > WadeDepth
                              || Haven.Meres.Exists(mere => mere.Edge(point) < 0f && mere.Level - groundHeights[k] > WadeDepth);
                }
            });
        }

        var onWay = new bool[count];
        for (int w = 0; w < Ways.Count; w++)
        {
            float reach = (WayKinds[w] == WayKind.Road ? Recipe.roadWidth : Recipe.trailWidth) * 0.5f + 2.5f;
            List<Vector2> line = Ways[w];
            for (int i = 0; i + 1 < line.Count; i++)
            {
                float length = Vector2.Distance(line[i], line[i + 1]);
                for (float d = 0f; d <= length; d += GroundCell * 0.5f)
                {
                    Vector2 on = Vector2.Lerp(line[i], line[i + 1], d / Mathf.Max(length, 0.001f));
                    for (float dy = -reach; dy <= reach; dy += GroundCell)
                    {
                        for (float dx = -reach; dx <= reach; dx += GroundCell)
                        {
                            onWay[GroundIndex(on + new Vector2(dx, dy))] = true;
                        }
                    }
                }
            }
        }

        var found = new bool[count];
        var queue = new Queue<int>();
        int start = GroundIndex(Vector2.zero);
        found[start] = true;
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            int cell = queue.Dequeue();
            int x = cell % groundColumns, y = cell / groundColumns;
            for (int n = 0; n < 4; n++)
            {
                int nx = x + (n == 0 ? 1 : n == 1 ? -1 : 0), ny = y + (n == 2 ? 1 : n == 3 ? -1 : 0);
                if (nx < 0 || ny < 0 || nx >= groundColumns || ny >= groundRows)
                {
                    continue;
                }

                int other = ny * groundColumns + nx;
                if (found[other] || deep[other] || !groundOnLand[other] || groundRoom[other] <= 0f)
                {
                    continue;
                }

                if (Mathf.Abs(groundHeights[other] - groundHeights[cell]) <= WalkableRise || (onWay[other] && onWay[cell]))
                {
                    found[other] = true;
                    queue.Enqueue(other);
                }
            }
        }

        reachable = found;
        reachDeep = deep;
    }

    private bool[] reachDeep;

    // ------------------------------------------------------------------ along the ways

    /// <summary>True when a walker on a way here has something to come across: the Haven, a stone, a glade, a place, a scene, something
    /// to fight, hunt or gather, a cliff beside the way or its way up, water, a crossing, or a fork.</summary>
    public bool Interesting(Vector2 point, int way = -1)
    {
        if (KeepWeight(point) > 0.3f || CliffDistance(point) < 5f || WaterDistance(point) < 10f
            || Stones.Exists(stone => (stone.at - point).sqrMagnitude < 25f * 25f)
            || Glades.Exists(glade => glade.Open(point) > 0.15f)
            || Places.Exists(place => (place.At - point).sqrMagnitude < (place.Rule.clearing + 14f) * (place.Rule.clearing + 14f))
            || Scenes.Exists(scene => (scene.At - point).sqrMagnitude < 13f * 13f)
            || Sources.Exists(source => (source.At - point).sqrMagnitude < 18f * 18f)
            || Signs.Exists(sign => (sign.At - point).sqrMagnitude < 11f * 11f)
            || Zones.Exists(zone => (zone.At - point).sqrMagnitude < (zone.Radius + 10f) * (zone.Radius + 10f))
            || Nodes.Exists(node => (node.At - point).sqrMagnitude < 9f * 9f)
            || Scrambles.Exists(scramble => (scramble - point).sqrMagnitude < 18f * 18f)
            || Crossings.Exists(crossing => (crossing.at - point).sqrMagnitude < 25f * 25f))
        {
            return true;
        }

        // A fork: another way leaves or joins within a few metres.
        for (int other = 0; other < Ways.Count; other++)
        {
            List<Vector2> line = Ways[other];
            if (other != way && ((line[0] - point).sqrMagnitude < 49f || (line[line.Count - 1] - point).sqrMagnitude < 49f))
            {
                return true;
            }
        }

        return false;
    }

    private bool LeadsSomewhere(int way, Vector2 end)
    {
        if (KeepWeight(end) > 0.5f || Stones.Exists(stone => (stone.at - end).sqrMagnitude < 100f) || Glades.Exists(glade => glade.Open(end) > 0.15f)
            || Places.Exists(place => Vector2.Distance(place.At, end) < place.Rule.clearing + 10f)
            || Sources.Exists(source => (source.At - end).sqrMagnitude < 144f))
        {
            return true;
        }

        for (int other = 0; other < Ways.Count; other++)
        {
            if (other != way && HavenWorldPlan.NearLine(Ways[other], end, 3f))
            {
                return true;
            }
        }

        return false;
    }

    // ------------------------------------------------------------------ the measures

    private void Measure()
    {
        for (int land = 0; land < Recipe.lands.Count; land++)
        {
            LandReports.Add(new LandReport
            {
                Land = land,
                Sources = Sources.Count(source => source.Land == land),
                SourcesAsked = Recipe.lands[land].sources.Count(source => source != null && source.trace != null),
                Forks = Forks.Count(fork => fork.Land == land),
                MarkedForks = Forks.Count(fork => fork.Land == land && fork.Marked),
                FewestWaysAtStone = Stones.Where(stone => stone.land == land).Select(stone => WaysAt(stone.at)).DefaultIfEmpty(0).Min(),
                Stones = Stones.Count(stone => stone.land == land),
                Places = PlaceLands.Count(l => l == land),
                PlacesAsked = Recipe.lands[land].places.Where(rule => rule != null).Sum(rule => rule.count) +
                              Places.Where((place, i) => PlaceLands[i] == land && Todays.ContainsKey(place)).Count(),
                PlacesWithoutPrefab = Places.Where((place, i) => PlaceLands[i] == land && place.Rule.prefab == null && !Todays.ContainsKey(place)).Count(),
                Glades = Glades.Count(glade => LandOf(glade.Centre) == land),
                Zones = Zones.Count(zone => LandOf(zone.At) == land),
                Nodes = Nodes.Count(node => LandOf(node.At) == land),
                Scenes = Scenes.Count(scene => scene.Set == land),
                Lakes = Lakes.Count(lake => lake.Land == land && !lake.Spring),
                Fords = WaterCrossings.Count(crossing => crossing.Kind == CrossingKind.Ford && LandOf(crossing.At) == land),
                Bridges = WaterCrossings.Count(crossing => crossing.Kind == CrossingKind.Bridge && LandOf(crossing.At) == land),
                Falls = Falls.Count(fall => LandOf(fall) == land),
            });
        }

        MeasureGround();
        MeasureWays();
        MeasureFinds();
        MeasureChoices();
        MeasureRivers();
        MeasureBorders();
        MeasureTiles();
    }

    // Each land's area, the share of it that can be walked to and its empty ground (nothing within EmptyBeyond metres).
    private void MeasureGround()
    {
        int lands = Recipe.lands.Count;
        var dry = new int[lands];
        var walked = new int[lands];
        var ground = new int[lands];
        var water = new int[lands];
        for (int j = 0; j < groundRows; j++)
        {
            for (int i = 0; i < groundColumns; i++)
            {
                int k = j * groundColumns + i;
                if (groundKeep[k] > 0f || !groundOnLand[k] || groundRoom[k] <= 0f)
                {
                    continue;
                }

                int land = SiteLand(GroundPoint(i, j));
                if (land < 0)
                {
                    continue;
                }

                ground[land]++;
                water[land] += Mathf.Min(groundLake[k], groundRiver[k]) < 0f ? 1 : 0;
                if (reachDeep[k])
                {
                    continue;
                }

                dry[land]++;
                walked[land] += reachable[k] ? 1 : 0;
            }
        }

        const float cell = 16f;
        var points = new List<Vector2>();
        for (float y = Bounds.yMin + cell * 0.5f; y < Bounds.yMax; y += cell)
        {
            for (float x = Bounds.xMin + cell * 0.5f; x < Bounds.xMax; x += cell)
            {
                var point = new Vector2(x, y);
                if (KeepWeight(point) <= 0f && Playable(point) && Reachable(point))
                {
                    points.Add(point);
                }
            }
        }

        var empty = new bool[points.Count];
        var landOf = new int[points.Count];
        Parallel.For(0, points.Count, p =>
        {
            landOf[p] = SiteLand(points[p]);
            empty[p] = !SomethingNear(points[p], EmptyBeyond);
        });

        var counted = new int[lands];
        var emptyCount = new int[lands];
        for (int p = 0; p < points.Count; p++)
        {
            if (landOf[p] < 0)
            {
                continue;
            }

            counted[landOf[p]]++;
            if (empty[p])
            {
                emptyCount[landOf[p]]++;
                EmptyGround.Add(points[p]);
            }
        }

        foreach (LandReport report in LandReports)
        {
            report.Area = dry[report.Land] * GroundCell * GroundCell / 1e6f;
            report.WaterShare = ground[report.Land] > 0 ? water[report.Land] / (float)ground[report.Land] : 0f;
            report.ReachableShare = dry[report.Land] > 0 ? walked[report.Land] / (float)dry[report.Land] : 1f;
            report.EmptyShare = counted[report.Land] > 0 ? emptyCount[report.Land] / (float)counted[report.Land] : 0f;
        }
    }

    private bool SomethingNear(Vector2 point, float within) =>
        CliffDistance(point) < within * 0.5f || WaterDistance(point) < within * 0.5f
        || Stones.Exists(stone => (stone.at - point).sqrMagnitude < within * within)
        || Glades.Exists(glade => Vector2.Distance(glade.Centre, point) < glade.Radius + within)
        || Places.Exists(place => Vector2.Distance(place.At, point) < place.Rule.clearing + within)
        || Scenes.Exists(scene => (scene.At - point).sqrMagnitude < within * within)
        || Sources.Exists(source => (source.At - point).sqrMagnitude < within * within)
        || Zones.Exists(zone => Vector2.Distance(zone.At, point) < zone.Radius + within)
        || Nodes.Exists(node => (node.At - point).sqrMagnitude < within * within);

    // The longest walk on each land's ways that passes nothing, and every way end that leads to nothing.
    private void MeasureWays()
    {
        for (int w = 0; w < Ways.Count; w++)
        {
            if (WayKinds[w] == WayKind.Kept)
            {
                continue;
            }

            List<Vector2> line = Ways[w];
            float dull = 0f;
            Vector2 from = line[0];
            for (int i = 0; i + 1 < line.Count; i++)
            {
                float length = Vector2.Distance(line[i], line[i + 1]);
                Vector2 along = (line[i + 1] - line[i]) / Mathf.Max(length, 0.001f);
                for (float d = 0f; d < length; d += WaySample)
                {
                    Vector2 on = line[i] + along * d;
                    LandReport report = ReportAt(on);
                    if (report != null)
                    {
                        report.WayMetres += Mathf.Min(WaySample, length - d);
                        report.DrownedMetres += DeepAt(on) && WaterDistance(on) < 0f ? Mathf.Min(WaySample, length - d) : 0f;
                    }

                    if (Interesting(on, w))
                    {
                        CloseWalk(from, on, dull);
                        dull = 0f;
                        from = on;
                        continue;
                    }

                    dull += WaySample;
                }
            }

            CloseWalk(from, line[line.Count - 1], dull);
            foreach (Vector2 end in new[] { line[0], line[line.Count - 1] })
            {
                if (!LeadsSomewhere(w, end))
                {
                    DeadEnds.Add(end);
                    LandReport report = ReportAt(end);
                    if (report != null)
                    {
                        report.DeadEnds++;
                    }
                }
            }
        }
    }

    private void MeasureRivers()
    {
        foreach (River river in Rivers)
        {
            for (int i = 0; i + 1 < river.Line.Count; i++)
            {
                LandReport report = ReportAt((river.Line[i] + river.Line[i + 1]) * 0.5f);
                if (report != null)
                {
                    report.RiverMetres += Vector2.Distance(river.Line[i], river.Line[i + 1]);
                }
            }
        }
    }

    // The beds and banks of the world's own water on a tile.
    private IEnumerable<TerrainLayer> WaterGrounds(Rect rect)
    {
        var wide = new Rect(rect.x - 10f, rect.y - 10f, rect.width + 20f, rect.height + 20f);
        List<TerrainLayer> grounds = Lakes.Where(lake => lake.Shore.Exists(wide.Contains)).Select(BankOf).ToList();
        bool rivers = Rivers.Exists(river => river.Line.Exists(wide.Contains));
        if (rivers)
        {
            grounds.Add(Recipe.riverBank);
        }

        if (rivers || grounds.Count > 0)
        {
            grounds.Add(Recipe.riverBed);
        }

        return grounds.Where(layer => layer != null);
    }

    private LandReport ReportAt(Vector2 point)
    {
        int land = KeepWeight(point) > 0f ? -1 : SiteLand(point);
        return land >= 0 && land < LandReports.Count ? LandReports[land] : null;
    }

    private void CloseWalk(Vector2 from, Vector2 to, float length)
    {
        LandReport report = ReportAt((from + to) * 0.5f);
        if (report == null)
        {
            return;
        }

        report.LongestDullWalk = Mathf.Max(report.LongestDullWalk, length);
        if (length > Recipe.longestDullWalk)
        {
            report.DullWalks++;
            DullWalks.Add((from, to, length, report.Land));
        }
    }

    private void MeasureBorders()
    {
        var pairs = new SortedSet<(int, int)>(OpenBorder.Keys.Concat(Crossings.Select(crossing => Pair(crossing.a, crossing.b))));
        foreach (Edge edge in Edges)
        {
            int a = Benches[edge.A].Land, b = Benches[edge.B].Land;
            if (a >= 0 && b >= 0 && !OpenBetween(a, b) && KeepWeight(Unwandered(edge.Middle)) <= 0f)
            {
                pairs.Add(Pair(a, b));
            }
        }

        foreach ((int a, int b) in pairs)
        {
            BorderReports.Add(new BorderReport
            {
                A = a,
                B = b,
                Crossings = Crossings.Count(crossing => Pair(crossing.a, crossing.b) == (a, b)),
                OpenMetres = OpenBorder.TryGetValue((a, b), out float open) ? open : 0f,
            });
        }
    }

    /// <summary>Metres over which two lands' paint meet.</summary>
    public const float LandBlend = 6f;

    // Each tile's lands (over its whole ground, the deep forest too: it is painted as well) and the layers they need: the land that
    // holds most of it all of its own, the others only their border layers. On the Haven's tile the home land is the Haven's own
    // terrain, whose painted layers it keeps; its empty slots count towards the 16 until something takes them.
    private void MeasureTiles()
    {
        List<TerrainLayer> havenLayers = PaintedLayers(Recipe.havenTerrain, out List<TerrainLayer> havenSlots);
        const float cell = 20f;
        for (int ty = 0; ty < Recipe.tiles.y; ty++)
        {
            for (int tx = 0; tx < Recipe.tiles.x; tx++)
            {
                var tile = new Vector2Int(tx, ty);
                Rect rect = TileRect(tile);
                var counts = new Dictionary<int, int>();
                bool kept = false;
                int samples = 0;
                for (float y = rect.yMin + cell * 0.5f; y < rect.yMax; y += cell)
                {
                    for (float x = rect.xMin + cell * 0.5f; x < rect.xMax; x += cell)
                    {
                        var point = new Vector2(x, y);
                        samples++;
                        if (KeepWeight(point) >= 0.999f)
                        {
                            kept = true;
                            continue;
                        }

                        kept |= KeepWeight(point) > 0f;
                        int land = SiteLand(point);
                        counts[land] = (counts.TryGetValue(land, out int n) ? n : 0) + 1;
                    }
                }

                // A land that lies just past a seam, or in a sliver along it, is eased in over the seam from the tile beyond: it is
                // painted here too, or the ease would end in a line.
                if (!kept || RemakesHaven)
                {
                    for (float along = 0f; along <= rect.width; along += 2f)
                    {
                        for (float off = -LandBlend; off <= LandBlend; off += 3f)
                        {
                            Meets(new Vector2(rect.xMin + along, rect.yMin + off));
                            Meets(new Vector2(rect.xMin + along, rect.yMax + off));
                            Meets(new Vector2(rect.xMin + off, rect.yMin + along));
                            Meets(new Vector2(rect.xMax + off, rect.yMin + along));
                        }
                    }

                    void Meets(Vector2 point)
                    {
                        if (Bounds.Contains(point) && PaintLandOf(point) is int land && land >= 0)
                        {
                            counts.TryAdd(land, 0);
                        }
                    }
                }

                var report = new TileReport { Tile = tile };
                foreach (KeyValuePair<int, int> pair in counts.Where(pair => pair.Key >= 0).OrderByDescending(pair => pair.Value))
                {
                    report.Lands.Add((pair.Key, pair.Value / (float)samples));
                }

                var layers = new HashSet<TerrainLayer>(Recipe.everyTile.Where(layer => layer != null));
                if (kept)
                {
                    layers.UnionWith(havenLayers);
                }

                int holder = report.Lands.Count > 0 ? report.Lands[0].land : -1;
                // On the Haven's tile the home land is painted again past the mask, by the rules today's Haven is painted with: a layer the
                // Haven terrain already holds is painted or folded as today (TerrainLayerSlots.Fit keeps it at 14), so only a layer it does
                // not hold yet adds to the count.
                foreach ((int land, float _) in report.Lands)
                {
                    IEnumerable<TerrainLayer> own = land == holder ? LayersOf(Recipe.lands[land]) : BorderLayersOf(Recipe.lands[land]);
                    layers.UnionWith(kept && (land == HomeLand || OfTheHaven(land)) ? own.Where(layer => !havenSlots.Contains(layer)) : own);
                }

                if (Recipe.roadGround != null && Ways.Where((way, w) => WayKinds[w] != WayKind.Kept).Any(way => way.Exists(point => rect.Contains(point))))
                {
                    layers.Add(Recipe.roadGround);
                }

                layers.UnionWith(WaterGrounds(rect));

                // Then what room is left goes to the other lands' own grounds, the one that holds most first, each land whole or not at all.
                // Not on the Haven's tile, whose paint is its own.
                if (holder >= 0)
                {
                    report.Whole.Add(holder);
                }

                foreach ((int land, float _) in report.Lands.Where(pair => pair.land != holder && !kept))
                {
                    List<TerrainLayer> all = LayersOf(Recipe.lands[land]).ToList();
                    if (layers.Union(all).Count() <= PaintedMost)
                    {
                        layers.UnionWith(all);
                        report.Whole.Add(land);
                    }
                }

                report.Layers.AddRange(layers.OrderBy(layer => layer.name));
                report.Total = kept ? layers.Union(havenSlots).Count() : report.Painted;
                TileReports.Add(report);
            }
        }
    }

    /// <summary>The ground layers a land paints: its rules' and its own.</summary>
    public static IEnumerable<TerrainLayer> LayersOf(WorldLand land) =>
        land.paint.Where(rules => rules != null).SelectMany(rules => rules.Rules).Select(rule => rule.layer)
            .Concat(land.grounds).Where(layer => layer != null).Distinct();

    /// <summary>The layers a land is painted with on a tile another land holds most of: its Border Grounds, else all of its own.</summary>
    public static IEnumerable<TerrainLayer> BorderLayersOf(WorldLand land) =>
        land.borderGrounds.Any(layer => layer != null) ? land.borderGrounds.Where(layer => layer != null).Distinct() : LayersOf(land);

    private static readonly Dictionary<TerrainData, (int dirty, List<TerrainLayer> painted, List<TerrainLayer> slots)> paintedCache =
        new Dictionary<TerrainData, (int, List<TerrainLayer>, List<TerrainLayer>)>();

    // A terrain's painted layers, and every layer it holds (painted or not); read once per change of the terrain.
    private static List<TerrainLayer> PaintedLayers(TerrainData data, out List<TerrainLayer> slots)
    {
        if (data == null)
        {
            slots = new List<TerrainLayer>();
            return new List<TerrainLayer>();
        }

        int dirty = EditorUtility.GetDirtyCount(data);
        if (!paintedCache.TryGetValue(data, out (int dirty, List<TerrainLayer> painted, List<TerrainLayer> slots) cached) || cached.dirty != dirty)
        {
            bool[] painted = TerrainLayerSlots.Painted(data);
            TerrainLayer[] all = data.terrainLayers;
            var layers = new List<TerrainLayer>();
            for (int i = 0; i < all.Length; i++)
            {
                if (painted[i] && all[i] != null)
                {
                    layers.Add(all[i]);
                }
            }

            cached = (dirty, layers, all.Where(layer => layer != null).ToList());
            paintedCache[data] = cached;
        }

        slots = cached.slots;
        return cached.painted;
    }
}
