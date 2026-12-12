using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The Haven's own tile made anew past the keep mask (part of HavenWorldMap, in its own file; the map plan's step 5). Its outer ring is
/// split into the regions it has today, each a land of its own (<see cref="WorldLand.ofTheHaven"/>): their benches follow the ground that
/// lies there, so the mountain still stands in the north-west and the ring meets the kept ground on its own level, and no border cliff
/// parts them. Every place of today's atlas that loses its ground is stood again as near as it finds room, with its id, name and region;
/// a region's stone keeps its spot or the nearest open bench; and today's rivers, cut by the mask, run on from a new upper course.
/// Glades get the landmarks and the dressing the Haven's have, and the high ground its strewn rocks.
/// </summary>
public sealed partial class HavenWorldMap
{
    // Metres round where a place stood that it may be stood again in.
    private const float PlaceReach = 190f;
    // Two of today's places may stand this near each other, as some do now (a barrow by its watchtower).
    private const float TodaysSpacing = 55f;
    // Ground kept at least this much carries what stands on it: nothing there is moved.
    private const float KeptWhole = 0.9f;
    // Metres of wood left between two glades of the ring.
    private const float GladesApart = 22f;

    /// <summary>The places of today's Haven that stand beyond the kept ground, each with the atlas entry whose id and name it keeps.</summary>
    public readonly Dictionary<HavenWorldPlan.Poi, WorldAtlas.Place> Todays = new Dictionary<HavenWorldPlan.Poi, WorldAtlas.Place>();
    /// <summary>What of today's Haven found no new spot, in words.</summary>
    public readonly List<string> HavenProblems = new List<string>();
    /// <summary>A glade's small things: Kind indexes the Haven recipe's dressing for the glade's kind.</summary>
    public readonly List<(HavenWorldPlan.Glade glade, HavenWorldPlan.Placed prop)> GladeProps = new List<(HavenWorldPlan.Glade, HavenWorldPlan.Placed)>();
    /// <summary>Rocks strewn on the high ground: Kind indexes the Haven recipe's mountain rocks.</summary>
    public readonly List<HavenWorldPlan.Placed> Rocks = new List<HavenWorldPlan.Placed>();

    /// <summary>True when the map makes the Haven's own tile anew past the keep mask (it has lands that are parts of it).</summary>
    public bool RemakesHaven => Haven != null && Recipe.lands.Exists(land => land.ofTheHaven);

    /// <summary>True on ground of the Haven's tile that stays the Haven's own: all of it, or what the mask keeps by half where the rest is
    /// made anew.</summary>
    public bool KeepsHaven(Vector2 point) => OnHavenTile(point) && (!RemakesHaven || KeepWeight(point) >= 0.5f);

    /// <summary>True for a land that is a part of the Haven's own tile.</summary>
    public bool OfTheHaven(int land) => Land(land) != null && Land(land).ofTheHaven;

    // Two parts of the Haven lie open to each other: no cliff marks the line between them, and any path may cross it.
    private bool OpenBetween(int land, int other) => land == other || OfTheHaven(land) && OfTheHaven(other);

    // ------------------------------------------------------------------ the ground

    // Metres from the ground kept as it is (below zero in it); the new ground is whole Keep Blend metres out. Far off without a Haven.
    private float KeepOutside(Vector2 point)
    {
        if (Haven == null)
        {
            return float.MaxValue;
        }

        // Asked millions of times a plan: the circles first, and a water's shore only where it may lie nearer than what was found.
        float outside = point.magnitude - Recipe.keepRadius;
        if (Recipe.keepBog && Haven.HasBog)
        {
            outside = Mathf.Min(outside, Vector2.Distance(point, Haven.BogCentre) - Haven.Recipe.bogRadius - 5f);
        }

        foreach (Vector2 kept in Recipe.keepPoints)
        {
            outside = Mathf.Min(outside, Vector2.Distance(kept, point) - Recipe.keepStamp);
        }

        if (Recipe.keepLake)
        {
            if (Haven.Lake != null)
            {
                // The lake with its bank and the islands in it.
                outside = Shored(point, Haven.Lake, 30f, outside);
            }

            foreach (RaidLayoutPond mere in Haven.Meres)
            {
                outside = Shored(point, mere, 18f, outside);
            }
        }

        return outside;
    }

    // The less of a distance found and that to a water's bank, some metres wide. The shore lies no nearer than its longest reach allows.
    private static float Shored(Vector2 point, RaidLayoutPond water, float bank, float found)
    {
        float least = (Vector2.Distance(point, water.Position) / water.Reach - 1f) * Mathf.Min(water.Radii.x, water.Radii.y);
        return found <= 0f || least - bank >= found ? found : Mathf.Min(found, water.Edge(point) - bank);
    }

    // True where water of the world's own would lie on ground that eases into the Haven's: within some metres of it.
    private bool NearHaven(Vector2 point, float within) =>
        Haven == null ? HavenTileDistance(point) < within : KeepOutside(point) < Recipe.keepBlend + within;

    // The level of a bench in a part of the Haven: the terrace that lies there today, within the part's own levels.
    private int TodaysLevel(Vector2 point, WorldLand rules)
    {
        var on = new Vector2(Mathf.Clamp(point.x, havenTile.xMin + 60f, havenTile.xMax - 60f), Mathf.Clamp(point.y, havenTile.yMin + 60f, havenTile.yMax - 60f));
        return Mathf.Clamp(Mathf.RoundToInt(Haven.Land(on) / Recipe.step), rules.firstLevel, rules.firstLevel + rules.levels - 1);
    }

    // ------------------------------------------------------------------ the regions' stones

    private WorldAtlas.Region RegionOf(int land) =>
        Recipe.atlas != null && Land(land) != null ? Recipe.atlas.Regions.FirstOrDefault(region => region.name == Land(land).name) : null;

    // True when a part of the Haven has its stone on kept ground: no other is stood for it.
    private bool StoneKept(int land) => RegionOf(land) is WorldAtlas.Region region && KeepWeight(region.stoneAt) >= 0.8f;

    // Where a part of the Haven has its stone: where it stands today, or the nearest open new ground of the part's own. Null: nowhere near.
    private Vector2? StoneSpot(int land)
    {
        if (!(RegionOf(land) is WorldAtlas.Region region))
        {
            return null;
        }

        Vector2? best = null;
        float least = PlaceReach * PlaceReach;
        const float step = 6f;
        int reach = Mathf.CeilToInt(PlaceReach / step);
        for (int y = -reach; y <= reach; y++)
        {
            for (int x = -reach; x <= reach; x++)
            {
                Vector2 offset = new Vector2(x, y) * step, at = region.stoneAt + offset;
                if (offset.sqrMagnitude < least && LandOf(at) == land && KeepWeight(at) <= 0f && Playable(at, 20f) && CliffDistance(at) >= 12f && WaterDistance(at) >= 14f)
                {
                    least = offset.sqrMagnitude;
                    best = at;
                }
            }
        }

        return best;
    }

    // ------------------------------------------------------------------ today's places

    // Each place of the atlas beyond the kept ground stands again at the nearest spot with room for it: a high place on the highest bench
    // near, the others on a bench like their own.
    private void StandTodaysPlaces()
    {
        if (Haven == null || Recipe.atlas == null)
        {
            return;
        }

        foreach (WorldAtlas.Place today in Recipe.atlas.Places)
        {
            if (!havenTile.Contains(today.at) || KeepWeight(today.at) >= KeptWhole)
            {
                continue;
            }

            HavenWorldPlan.Poi planned = Haven.Pois.Find(poi => (poi.At - today.at).sqrMagnitude < 4f);
            HavenPointOfInterest rule = planned?.Rule ?? new HavenPointOfInterest
            {
                name = today.name, distance = Vector2.zero, clearing = Mathf.Max(8f, today.clearing), high = today.kind == "Lookout Cairn",
            };
            int level = Mathf.RoundToInt(Haven.Land(today.at) / Recipe.step);
            Vector2 best = default;
            float least = float.MaxValue;
            const float step = 8f;
            int reach = Mathf.FloorToInt(PlaceReach / step);
            for (int y = -reach; y <= reach; y++)
            {
                for (int x = -reach; x <= reach; x++)
                {
                    Vector2 at = today.at + new Vector2(x, y) * step;
                    float away = Vector2.Distance(at, today.at);
                    if (away > PlaceReach || !Bounds.Contains(at))
                    {
                        continue;
                    }

                    int on = Level(at);
                    float cost = away + (rule.high ? -40f * on : 10f * Mathf.Abs(on - level));
                    if (cost < least && OfTheHaven(LandOf(at)) && PlaceFits(rule, LandOf(at), at, TodaysSpacing, true))
                    {
                        least = cost;
                        best = at;
                    }
                }
            }

            if (least == float.MaxValue)
            {
                HavenProblems.Add($"{today.name} ({today.id}): no room within {PlaceReach:0} m of {today.at}");
                continue;
            }

            var place = new HavenWorldPlan.Poi { Rule = rule, At = best, Turn = planned?.Turn ?? 0f, Land = Height(best) };
            Places.Add(place);
            PlaceLands.Add(LandOf(best));
            Todays[place] = today;
        }
    }

    // A path to each place and stone that stands on kept ground and lost its own with the ground round it.
    private void LinkKept()
    {
        if (Haven == null || Recipe.atlas == null)
        {
            return;
        }

        foreach ((Vector2 at, float clearing) in Recipe.atlas.Places.Select(place => (place.at, Mathf.Max(8f, place.clearing)))
                     .Concat(Recipe.atlas.Regions.Where(region => region.stoneAt != Vector2.zero).Select(region => (region.stoneAt, 8f))).ToList())
        {
            // Not what is only reached by boat.
            if (havenTile.Contains(at) && KeepWeight(at) >= KeptWhole && !Haven.OnIsland(at) && !NearWays(at, clearing + 12f))
            {
                Link(at, WayKind.Spur);
            }
        }
    }

    // The glades a part of the Haven lacks of its share: the kept ground and today's places leave few of its benches whole, so the rest
    // take the openest spots left between them.
    private void FillTheGlades()
    {
        if (Haven == null)
        {
            return;
        }

        // Every open spot with the room round it, then the roomiest of each part's until it has its share.
        const float step = 10f;
        var open = new Dictionary<int, List<(Vector2 at, float room)>>();
        for (float y = havenTile.yMin + step; y < havenTile.yMax; y += step)
        {
            for (float x = havenTile.xMin + step; x < havenTile.xMax; x += step)
            {
                var at = new Vector2(x, y);
                int land = LandOf(at);
                if (!OfTheHaven(land) || KeepWeight(at) > 0f)
                {
                    continue;
                }

                float room = Mathf.Min(Recipe.gladeRadius.y, Mathf.Min(CliffDistance(at) * 0.9f, WaterDistance(at) - 3f));
                foreach (HavenWorldPlan.Poi place in Places)
                {
                    room = Mathf.Min(room, Vector2.Distance(place.At, at) - place.Rule.clearing - 12f);
                }

                foreach ((int _, Vector2 stone) in Stones)
                {
                    room = Mathf.Min(room, Vector2.Distance(stone, at) - 12f);
                }

                if (room > Recipe.gladeRadius.x * 0.7f && Playable(at, room + 8f) && Reachable(at))
                {
                    if (!open.TryGetValue(land, out List<(Vector2, float)> spots))
                    {
                        open[land] = spots = new List<(Vector2, float)>();
                    }

                    spots.Add((at, room));
                }
            }
        }

        foreach (KeyValuePair<int, List<(Vector2 at, float room)>> part in open.OrderBy(part => part.Key))
        {
            int asked = Mathf.CeilToInt(Recipe.lands[part.Key].gladeShare * BenchesOf(part.Key).Count);
            for (int held = Glades.Count(glade => LandOf(glade.Centre) == part.Key); held < asked; held++)
            {
                Vector2 best = default;
                float most = Recipe.gladeRadius.x * 0.7f;
                foreach ((Vector2 at, float room) in part.Value)
                {
                    float left = room;
                    for (int g = 0; g < Glades.Count && left > most; g++)
                    {
                        left = Mathf.Min(left, Vector2.Distance(Glades[g].Centre, at) - Glades[g].Radius - GladesApart);
                    }

                    if (left > most)
                    {
                        most = left;
                        best = at;
                    }
                }

                if (best == default)
                {
                    break;
                }

                Glades.Add(NewGlade(best, Mathf.Min(most, Range(Recipe.gladeRadius.x, Recipe.gladeRadius.y))));
            }
        }
    }

    // ------------------------------------------------------------------ what dresses the ring

    // The glades' landmarks and dressing and the high ground's rocks, as the Haven's recipe asks for its own. From a random row of its own.
    private void DressTheRing()
    {
        if (Haven == null)
        {
            return;
        }

        HavenWorldRecipe own = Haven.Recipe;
        var dressing = new System.Random(Seed * 31 + 29);
        float Roll(float min, float max) => min + (float)dressing.NextDouble() * (max - min);
        foreach (HavenWorldPlan.Glade glade in Glades.Where(glade => OfTheHaven(LandOf(glade.Centre))))
        {
            glade.Landmark = own.gladeLandmarks.Count > 0 && glade.Kind != HavenWorldPlan.GladeKind.Wet && Roll(0f, 1f) < own.gladeLandmarkChance;
            glade.LandmarkKind = own.gladeLandmarks.Count > 0 ? dressing.Next(own.gladeLandmarks.Count) : 0;
            List<GameObject> kit = Haven.DressingFor(glade.Kind);
            int count = kit.Count > 0 ? dressing.Next(own.dressingPerGlade.x, own.dressingPerGlade.y + 1) : 0, placed = 0;
            for (int k = 0; k < count * 3 && placed < count; k++)
            {
                Vector2 at = glade.Centre + HavenWorldPlan.Dir(Roll(0f, 360f)) * glade.Radius * Mathf.Sqrt(Roll(0.15f, 0.8f));
                if (glade.Open(at) < 0.6f || WaterDistance(at) < 2f || NearWays(at, 2.5f) || (glade.Landmark && Vector2.Distance(at, glade.Centre) < 5f)
                    || Nodes.Exists(node => (node.At - at).sqrMagnitude < 9f) || GladeProps.Exists(other => (other.prop.At - at).sqrMagnitude < 9f))
                {
                    continue;
                }

                GladeProps.Add((glade, new HavenWorldPlan.Placed { Kind = dressing.Next(kit.Count), At = at, Turn = Roll(0f, 360f), Scale = Roll(0.85f, 1.2f) }));
                placed++;
            }
        }

        for (int land = 0; land < Recipe.lands.Count && own.mountainRocks.Count > 0; land++)
        {
            int asked = OfTheHaven(land) ? Recipe.lands[land].rocks : 0;
            List<int> benches = asked > 0 ? BenchesOf(land) : new List<int>();
            for (int placed = 0, tries = 0; benches.Count > 0 && placed < asked && tries < asked * 60; tries++)
            {
                Vector2 at = BenchMiddle(benches[dressing.Next(benches.Count)]) + HavenWorldPlan.Dir(Roll(0f, 360f)) * (Mathf.Sqrt(Roll(0f, 1f)) * Recipe.cellSpacing * 0.5f);
                if (RockFits(at, land))
                {
                    Rocks.Add(new HavenWorldPlan.Placed
                    {
                        Kind = dressing.Next(own.mountainRocks.Count), Set = land, At = at, Turn = Roll(-25f, 25f), Scale = Roll(own.mountainRockScale.x, own.mountainRockScale.y),
                    });
                    placed++;
                }
            }
        }
    }

    private bool RockFits(Vector2 at, int land) =>
        LandOf(at) == land && KeepWeight(at) <= 0f && Playable(at, 6f) && WaterDistance(at) >= 5f && !NearWays(at, 5f)
        && !Glades.Exists(glade => glade.Open(at) > 0.05f) && !Places.Exists(place => Vector2.Distance(place.At, at) < place.Rule.clearing + 5f)
        && !Scenes.Exists(scene => (scene.At - at).sqrMagnitude < 49f) && !Nodes.Exists(node => (node.At - at).sqrMagnitude < 16f)
        && !Stones.Exists(stone => (stone.at - at).sqrMagnitude < 100f) && !Signs.Exists(sign => (sign.At - at).sqrMagnitude < 36f)
        && !Sources.Exists(source => (source.At - at).sqrMagnitude < 64f) && !Rocks.Exists(rock => (rock.At - at).sqrMagnitude < 81f);

    // ------------------------------------------------------------------ today's rivers

    private readonly Dictionary<int, int> joinedAt = new Dictionary<int, int>();

    /// <summary>The first knot of a river of today's Haven that still runs as it did: those before it lie past the kept ground, or where
    /// its new upper course comes in.</summary>
    public int KeptFrom(int river)
    {
        List<Vector2> line = Haven.Rivers[river];
        int from = joinedAt.TryGetValue(river, out int joined) ? joined : 0;
        return Mathf.Max(from, Mathf.Min(line.Count - 1, line.FindLastIndex(point => KeepWeight(point) < 0.5f) + 1));
    }

    // Two waters that meet in a bend show a gap at its outer side.
    private static bool Bends(List<Vector2> line, int knot) =>
        knot > 0 && knot + 1 < line.Count && Vector2.Angle(line[knot] - line[knot - 1], line[knot + 1] - line[knot]) > 25f;

    // Where a new upper course comes into one of today's rivers: the open bench nearest where that river leaves the kept ground, and the
    // line from there on, down today's own valley to the first knot on ground that is wholly today's (or the blend would hold the new
    // water metres over the old) and whose water lies no higher than the new one's.
    private bool FindRiverGate(int river, out int bench, out List<Vector2> tail, out float level)
    {
        bench = -1;
        tail = null;
        level = 0f;
        if (Haven == null || river < 0 || river >= Haven.Rivers.Count)
        {
            return false;
        }

        List<Vector2> line = Haven.Rivers[river];
        int outer = Mathf.Max(0, line.FindLastIndex(point => KeepWeight(point) <= 0f));
        bench = NearestBench(line[outer], k => !wet[k] && Benches[k].Land >= 0 && KeepWeight(BenchMiddle(k)) <= 0f && Playable(BenchMiddle(k), 25f));
        if (bench < 0 || Vector2.Distance(BenchMiddle(bench), line[outer]) > Recipe.cellSpacing * 1.5f)
        {
            return false;
        }

        float water = Benches[bench].Level * Recipe.step - WaterBelow;
        int knot = KeptFrom(river);
        while (knot + 1 < line.Count && (Haven.RiverLevel(river, knot) - HavenWorldGenerator.RiverBelow > water || KeepWeight(line[knot]) < 0.99f || Bends(line, knot)))
        {
            knot++;
        }

        joinedAt[river] = knot;
        level = Haven.RiverLevel(river, knot) - HavenWorldGenerator.RiverBelow;
        tail = line.GetRange(outer, knot - outer + 1);
        return true;
    }

    // ------------------------------------------------------------------ the pace of finding

    /// <summary>The most metres of a walk before there is something worth stopping for: forty seconds at five metres a second (The Witcher
    /// 3's rule; the map plan's step 5).</summary>
    public const float LongestToAFind = 200f;

    /// <summary>True where a walker comes by something worth stopping for: a place, a glade, a stone, a source, something to hunt, fight or
    /// gather, a fall or a crossing. A scene, a sign, a fork or a cliff breaks up a walk, but is no find.</summary>
    public bool WorthStopping(Vector2 point) =>
        KeepWeight(point) > 0.3f || Stones.Exists(stone => (stone.at - point).sqrMagnitude < 25f * 25f)
        || Glades.Exists(glade => glade.Open(point) > 0.15f)
        || Places.Exists(place => (place.At - point).sqrMagnitude < (place.Rule.clearing + 20f) * (place.Rule.clearing + 20f))
        || Sources.Exists(source => (source.At - point).sqrMagnitude < 18f * 18f)
        || Zones.Exists(zone => (zone.At - point).sqrMagnitude < (zone.Radius + 14f) * (zone.Radius + 14f))
        || Nodes.Exists(node => (node.At - point).sqrMagnitude < 12f * 12f)
        || Falls.Exists(fall => (fall - point).sqrMagnitude < 25f * 25f)
        || WaterCrossings.Exists(crossing => (crossing.At - point).sqrMagnitude < 15f * 15f);

    // The stretches of a way with no find on them: the samples they run from and to.
    private IEnumerable<(int from, int to)> Between(List<Vector2> line)
    {
        int from = 0;
        for (int i = 0; i < line.Count; i++)
        {
            if (i == line.Count - 1 || WorthStopping(line[i]))
            {
                yield return (from, i);
                from = i;
            }
        }
    }

    // Wherever a walk would go too long without a find, something of the land's own to gather beside the path, about half way.
    private void KeepThePace()
    {
        for (int w = 0; w < Ways.Count; w++)
        {
            if (WayKinds[w] == WayKind.Kept)
            {
                continue;
            }

            List<Vector2> line = Even(Ways[w], WaySample);
            for (bool more = true; more;)
            {
                more = false;
                foreach ((int from, int to) in Between(line).ToList())
                {
                    more |= (to - from) * WaySample > LongestToAFind * 0.9f && GatherBetween(line, from, to);
                }
            }
        }
    }

    // A cluster beside a way, as near the middle of a stretch as one fits (never by its ends, where it would shorten nothing).
    private bool GatherBetween(List<Vector2> line, int from, int to)
    {
        int middle = (from + to) / 2, reach = (to - from) / 3;
        for (int off = 0; off <= reach; off++)
        {
            foreach (int i in new[] { middle + off, middle - off })
            {
                int land = LandOf(line[i]);
                List<HavenResourceBand> bands = Land(land)?.resources.Where(band => band != null && !band.bogOnly && !band.mountainOnly && InBand(band.distance, line[i])).ToList();
                if (bands == null || bands.Count == 0 || WorthStopping(line[i]))
                {
                    continue;
                }

                Vector2 side = Vector2.Perpendicular((line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)]).normalized);
                foreach (float turn in new[] { 1f, -1f })
                {
                    Vector2 at = line[i] + side * (turn * 8f);
                    if (NodeFits(at, land, Vector2.zero))
                    {
                        AddCluster(bands[random.Next(bands.Count)], at, land);
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // The longest stretch along each way between two finds, by the land its middle lies in.
    private void MeasureFinds()
    {
        for (int w = 0; w < Ways.Count; w++)
        {
            if (WayKinds[w] == WayKind.Kept)
            {
                continue;
            }

            List<Vector2> line = Even(Ways[w], WaySample);
            foreach ((int from, int to) in Between(line))
            {
                LandReport report = ReportAt(line[(from + to) / 2]);
                if (report != null)
                {
                    report.LongestToAFind = Mathf.Max(report.LongestToAFind, (to - from) * WaySample);
                }
            }
        }
    }
}
