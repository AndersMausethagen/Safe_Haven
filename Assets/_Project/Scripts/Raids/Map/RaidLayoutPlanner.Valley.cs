using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Valley shape (Troll Valley): a long valley between high walls running from one edge of the map to the opposite one, a river down
/// its middle, the start at its mouth and the main way out at its head. Clearings stand on alternating banks, so the ways up cross the
/// river, each squarely, at a ford or over a bridge, and the two banks are the two routes. Part of RaidLayoutPlanner, in its own file.
/// Each piece draws from its own random stream ("Valley", "Valley Rooms", "Crossings"), so a valley never moves another raid's map.
/// </summary>
public static partial class RaidLayoutPlanner
{
    private const float ValleyStep = 4f;
    private const float ValleyExtend = 14f;
    private const float ValleyFromWall = 3f;
    // Metres kept between the water and a clearing or a trail beside the river: a ford's banks (RaidLayoutField's RiverBank and
    // RiverFordBank) and a little more, so nothing walks along a bank's slope.
    private const float ValleyRiverBank = 6.5f;
    private const float ValleyCrossingSlack = 1.5f;
    private const float BridgesApart = 30f;

    // The valley and its river, before anything else is placed: the clearings go where it leaves room.
    private static void PlaceValley(RaidLayoutPlan plan, RaidLayoutRules rules, int attempt)
    {
        RaidValleyRule rule = rules.Valley;
        var random = new System.Random(RaidLayout.SeedFor(plan.Seed, "Valley " + attempt));
        float size = plan.Size;
        // The valley runs south to north or north to south, so its walls stand to the sides of the top-down camera, never between it
        // and the player.
        bool fromSouth = random.Next(2) == 0;
        var valley = new RaidLayoutValley
        {
            Axis = fromSouth ? Vector2.up : Vector2.down,
            Step = ValleyStep,
            Extend = ValleyExtend,
            Length = size,
            WallRun = rule.wallRun,
            Benches = Mathf.Max(1, rule.benches),
            Tilt = Range(random, rule.tilt.x, Mathf.Max(rule.tilt.x, rule.tilt.y)),
            LeftWall = Range(random, rule.wallHeight.x, Mathf.Max(rule.wallHeight.x, rule.wallHeight.y)),
            RightWall = Range(random, rule.wallHeight.x, Mathf.Max(rule.wallHeight.x, rule.wallHeight.y)),
        };
        valley.Across = new Vector2(-valley.Axis.y, valley.Axis.x);
        valley.Origin = new Vector2(size * 0.5f, fromSouth ? -ValleyExtend : size + ValleyExtend);

        float floorHalf = Range(random, rule.floorWidth.x, Mathf.Max(rule.floorWidth.x, rule.floorWidth.y)) * 0.5f * plan.Mood.valleyWidth;
        // The floor and most of each wall stay on the map, however far the valley swings.
        float swing = Mathf.Min(Range(random, rule.meander.x, Mathf.Max(rule.meander.x, rule.meander.y)),
            Mathf.Max(0f, size * 0.5f - floorHalf - rule.wallRun * 0.6f - rules.EdgeMargin * 0.5f));
        float bend = Mathf.Max(20f, Range(random, rule.bendLength.x, Mathf.Max(rule.bendLength.x, rule.bendLength.y)));
        float phase = Range(random, 0f, Mathf.PI * 2f);
        float noiseAt = Range(random, 0f, 500f);
        for (float along = -ValleyExtend; along <= size + ValleyExtend + 0.01f; along += ValleyStep)
        {
            float wander = Mathf.Sin(along / bend * Mathf.PI * 2f + phase) + (Mathf.PerlinNoise(noiseAt + along / 47f, noiseAt) - 0.5f) * 0.7f;
            valley.Line.Add(valley.Origin + valley.Axis * (along + ValleyExtend) + valley.Across * (swing * wander));
            valley.FloorHalf.Add(floorHalf * (1f + (Mathf.PerlinNoise(noiseAt, noiseAt + along / 61f) - 0.5f) * 0.3f));
        }

        plan.Valley = valley;

        // The river down its middle, from edge to edge; it runs down the valley's tilt (RaidLayoutField.BuildRivers).
        float riverHalf = Range(random, rule.riverWidth.x, Mathf.Max(rule.riverWidth.x, rule.riverWidth.y)) * 0.5f;
        var river = new RaidLayoutRiver { Depth = Range(random, rule.riverDepth.x, Mathf.Max(rule.riverDepth.x, rule.riverDepth.y)) };
        float run = 0f;
        for (int i = 0; i < valley.Line.Count; i++)
        {
            run += i > 0 ? Vector2.Distance(valley.Line[i - 1], valley.Line[i]) : 0f;
            river.Line.Add(valley.Line[i]);
            river.HalfWidths.Add(riverHalf * (1f + (Mathf.PerlinNoise(noiseAt + run / 29f, noiseAt + 7f) - 0.5f) * 0.4f));
        }

        plan.Rivers.Add(river);
    }

    // Metres from a point to the valley river's water: its distance to the river's line less the water's half width there. At a bend
    // this is less than the distance straight across the valley (OffsetOf), which is why placement checks it.
    private static float WaterClearance(RaidLayoutPlan plan, Vector2 point)
    {
        RaidLayoutRiver river = plan.Rivers[0];
        river.Nearest(point, out int segment, out float along, out float distance);
        return distance - RaidLayoutRavine.At(river.HalfWidths, segment, along);
    }

    // Moves a point out across the valley, on its bank, until it is this far from the water (or as far as the floor allows).
    private static Vector2 AwayFromWater(RaidLayoutPlan plan, Vector2 point, int bank, float keep)
    {
        RaidLayoutValley valley = plan.Valley;
        float along = valley.AlongOf(point);
        valley.CentreAt(along, out float half);
        float offset = valley.OffsetOf(point) * bank;
        for (int i = 0; i < 24 && WaterClearance(plan, point) < keep && offset < half - ValleyFromWall; i++)
        {
            offset += Mathf.Max(0.5f, keep - WaterClearance(plan, point));
            point = valley.At(along, Mathf.Min(offset, half - ValleyFromWall) * bank);
        }

        return point;
    }

    // The widest the valley's river gets, with its banks: what clearings and pockets keep clear of.
    private static float RiverClear(RaidLayoutPlan plan)
    {
        float widest = 0f;
        if (plan.Rivers.Count > 0)
        {
            foreach (float half in plan.Rivers[0].HalfWidths)
            {
                widest = Mathf.Max(widest, half);
            }
        }

        return widest + ValleyRiverBank;
    }

    private static void PlaceValleyRooms(RaidLayoutPlan plan, RaidLayoutRules rules, out List<int> spine)
    {
        RaidLayoutValley valley = plan.Valley;
        var random = new System.Random(RaidLayout.SeedFor(plan.Seed, "Valley Rooms"));
        float size = plan.Size;
        float margin = rules.EdgeMargin + rules.RoomRadius.y * 0.5f;
        float clear = RiverClear(plan);
        spine = new List<int>();

        // A clearing on a bank at a place along the valley: at least clear of the river, at most a few metres from the wall's foot, and
        // no larger than that bank leaves room for (a gorge's banks are narrow).
        Vector2 OnBank(float along, int bank, ref float radius, float lean)
        {
            valley.CentreAt(along, out float half);
            radius = Mathf.Min(radius, Mathf.Max(3f, (half - clear - ValleyFromWall - 1f) * 0.5f));
            float nearest = clear + radius + 1f;
            float farthest = Mathf.Max(nearest, half - radius - ValleyFromWall);
            Vector2 spot = AwayFromWater(plan, valley.At(along, bank * Mathf.Lerp(nearest, farthest, lean)), bank, radius + ValleyRiverBank);
            // At a sharp bend the floor may not leave room for the whole clearing: it shrinks to what its bank allows.
            radius = Mathf.Max(3f, Mathf.Min(radius, WaterClearance(plan, spot) - ValleyRiverBank, -valley.FloorEdge(spot) - ValleyFromWall));
            return spot;
        }

        int startBank = random.Next(2) == 0 ? 1 : -1;
        float startRadius = rules.RoomRadius.x;
        Vector2 start = OnBank(margin, startBank, ref startRadius, Range(random, 0.2f, 0.6f));
        AddRoom(plan, start, startRadius, RaidRoomRole.Start);

        // The ways out: the main one at the head (the middle of the exits, as EnsureRoutes looks for it), the others high up the valley
        // at the feet of its walls, on alternating sides.
        int exits = Mathf.Max(1, rules.ExitRooms);
        int main = exits / 2;
        int sideCount = 0;
        for (int i = 0; i < exits; i++)
        {
            Vector2 spot;
            float radius = rules.RoomRadius.x;
            if (i == main)
            {
                spot = OnBank(size - margin, random.Next(2) == 0 ? 1 : -1, ref radius, Range(random, 0.1f, 0.5f));
            }
            else
            {
                float along = size * Range(random, 0.6f, 0.82f);
                spot = OnBank(along, sideCount % 2 == 0 ? 1 : -1, ref radius, 1f);
                sideCount++;
            }

            AddRoom(plan, spot, radius, RaidRoomRole.Exit);
        }

        // The stops up the valley, each on the other bank from the one before, evenly spread with a little give.
        int wanted = random.Next(rules.Rooms.x, rules.Rooms.y + 1);
        float first = margin + rules.RoomSeparation * 0.7f;
        float last = size - margin - rules.RoomSeparation * 0.7f;
        int bank = -startBank;
        spine.Add(0);
        for (int i = 0; i < wanted; i++)
        {
            float along = Mathf.Lerp(first, last, wanted > 1 ? i / (wanted - 1f) : 0.5f) + Range(random, -0.2f, 0.2f) * (last - first) / Mathf.Max(1, wanted);
            float size0 = RoomSize(rules, plan.Mood, random);
            float lean = Range(random, 0f, 1f);
            // A few tries across the bank and a little along it before the stop is given up (an exit may stand near).
            for (int tries = 0; tries < 6; tries++)
            {
                float radius = size0;
                Vector2 spot = OnBank(along + (tries % 2 == 0 ? 1f : -1f) * tries * 4f, bank, ref radius, (lean + tries * 0.37f) % 1f);
                if (IsFree(plan, spot, rules.RoomSeparation * 0.7f))
                {
                    spine.Add(plan.Rooms.Count);
                    AddRoom(plan, spot, radius, RaidRoomRole.Plain);
                    bank = -bank;
                    break;
                }
            }
        }

        spine.Add(1 + main);

        // The greatest danger waits farthest up the valley.
        RaidLayoutRoom farthest = null;
        float far = -1f;
        foreach (RaidLayoutRoom room in plan.Rooms)
        {
            float up = valley.ShareOf(room.Position);
            if (room.Role == RaidRoomRole.Plain && up > far)
            {
                far = up;
                farthest = room;
            }
        }

        if (farthest != null)
        {
            // Larger, as on any map, as far as its bank allows: clear of the river and off the wall.
            float room = Mathf.Min(WaterClearance(plan, farthest.Position) - ValleyRiverBank, -valley.FloorEdge(farthest.Position) - 0.5f);
            farthest.Role = RaidRoomRole.Apex;
            farthest.Radius = Mathf.Max(farthest.Radius, Mathf.Min(rules.RoomRadius.y * 1.2f * plan.Mood.rooms, room));
        }
    }

    // Every trail stays on its own bank except where it crosses, and crosses once, straight across: two points either side of the
    // river, square to it. Each crossing is recorded; some carry a bridge (the short way's first), the rest are fords.
    private static void ShapeCrossings(RaidLayoutPlan plan, RaidLayoutRules rules, int attempt)
    {
        RaidLayoutValley valley = plan.Valley;
        if (valley == null || plan.Rivers.Count == 0)
        {
            return;
        }

        RaidLayoutRiver river = plan.Rivers[0];
        float clear = RiverClear(plan);
        for (int t = 0; t < plan.Trails.Count; t++)
        {
            List<Vector2> trail = plan.Trails[t];
            int fromBank = valley.BankOf(trail[0]);
            int toBank = valley.BankOf(trail[trail.Count - 1]);
            if (fromBank == toBank)
            {
                for (int i = 1; i + 1 < trail.Count; i++)
                {
                    trail[i] = KeepOnBank(plan, trail[i], fromBank, clear);
                }

                continue;
            }

            // Where it first reaches the river's line; everything before it on the near bank, after it on the far one.
            int at = 0;
            for (int i = 0; i + 1 < trail.Count; i++)
            {
                if (valley.BankOf(trail[i + 1]) != fromBank)
                {
                    at = i;
                    break;
                }
            }

            float before = valley.OffsetOf(trail[at]);
            float after = valley.OffsetOf(trail[at + 1]);
            Vector2 crossing = Vector2.Lerp(trail[at], trail[at + 1], Mathf.Clamp01(before / Mathf.Max(0.0001f, before - after)));
            float along = valley.AlongOf(crossing);
            Vector2 tangent = (valley.CentreAt(along + 2f, out _) - valley.CentreAt(along - 2f, out _)).normalized;
            var square = new Vector2(-tangent.y, tangent.x);
            if (Vector2.Dot(square, valley.Across) < 0f)
            {
                square = -square;
            }

            Vector2 direction = square * toBank;
            river.Nearest(crossing, out int segment, out float share, out _);
            float reach = RaidLayoutRavine.At(river.HalfWidths, segment, share) + ValleyRiverBank + ValleyCrossingSlack;
            var shaped = new List<Vector2> { trail[0] };
            for (int i = 1; i <= at; i++)
            {
                if (Vector2.Distance(trail[i], crossing) > reach + 2f)
                {
                    shaped.Add(KeepOnBank(plan, trail[i], fromBank, clear));
                }
            }

            shaped.Add(crossing - direction * reach);
            shaped.Add(crossing + direction * reach);
            for (int i = at + 1; i < trail.Count - 1; i++)
            {
                if (Vector2.Distance(trail[i], crossing) > reach + 2f)
                {
                    shaped.Add(KeepOnBank(plan, trail[i], toBank, clear));
                }
            }

            shaped.Add(trail[trail.Count - 1]);
            plan.Trails[t] = shaped;
            plan.Crossings.Add(new RaidLayoutCrossing { Position = crossing, Direction = direction, Reach = reach, Trail = t });
        }

        CapCrossings(plan, rules, attempt);
        ChooseBridges(plan, rules.Valley, attempt);
    }

    /// <summary>
    /// At most <paramref name="most"/> crossings (RaidValleyRule.maxCrossings, G8; 0: no limit, as before): with a crossing every few
    /// clearings the river stops being an edge and a toll stops mattering. The stops stand on alternating banks, so nearly every trail
    /// crosses and none could go without cutting the map apart: first each bank's clearings are chained along the bank, in order up the
    /// valley, by trails that keep to it; then the crossings kept are spread along the valley (one near the mouth, one near the head),
    /// the rest dropped where every clearing still joins the start, and the short and long ways are found again on what is left. Own
    /// stream ("Crossing Cap"), so the bridges' stream is unchanged.
    /// </summary>
    private static void CapCrossings(RaidLayoutPlan plan, RaidLayoutRules rules, int attempt)
    {
        int most = rules.Valley.maxCrossings;
        if (most <= 0 || plan.Crossings.Count <= most)
        {
            return;
        }

        ChainBanks(plan, rules, attempt);

        // The kept crossings spread along the valley: for each of `most` evenly spaced places, the nearest crossing not yet kept.
        var keep = new HashSet<int>();
        for (int k = 0; k < most; k++)
        {
            float wanted = (k + 0.5f) / most;
            int best = -1;
            float nearest = float.MaxValue;
            for (int i = 0; i < plan.Crossings.Count; i++)
            {
                float off = Mathf.Abs(plan.Valley.ShareOf(plan.Crossings[i].Position) - wanted);
                if (!keep.Contains(i) && off < nearest)
                {
                    nearest = off;
                    best = i;
                }
            }

            if (best >= 0)
            {
                keep.Add(best);
            }
        }

        var dropped = new HashSet<int>();
        for (int i = 0; i < plan.Crossings.Count; i++)
        {
            int trail = plan.Crossings[i].Trail;
            if (!keep.Contains(i) && StillJoined(plan, dropped, trail))
            {
                dropped.Add(trail);
            }
        }

        if (dropped.Count == 0)
        {
            return;
        }

        DropLinks(plan, dropped);

        // The routes ran over trails that may be gone: the short way and a long one are found again (no bypass: a new trail here would
        // cross the river unshaped).
        plan.ShortRoute.Clear();
        plan.LongRoute.Clear();
        if (plan.MainExit < 0)
        {
            return;
        }

        List<int> shortest = ShortestPath(plan, 0, plan.MainExit, null);
        if (shortest == null)
        {
            return;
        }

        plan.ShortRoute.UnionWith(shortest);
        List<int> other = AlternativePath(plan, plan.MainExit, shortest);
        if (other != null)
        {
            plan.LongRoute.UnionWith(other);
        }
    }

    // Joins each bank's clearings in order up the valley, where no trail joins them yet, with trails kept on that bank: then the river
    // can be crossed at a few places only and every clearing still be reached.
    private static void ChainBanks(RaidLayoutPlan plan, RaidLayoutRules rules, int attempt)
    {
        RaidLayoutValley valley = plan.Valley;
        var random = new System.Random(RaidLayout.SeedFor(plan.Seed, "Crossing Cap " + attempt));
        float clear = RiverClear(plan);
        foreach (int bank in new[] { -1, 1 })
        {
            var rooms = new List<int>();
            for (int i = 0; i < plan.Rooms.Count; i++)
            {
                if (valley.BankOf(plan.Rooms[i].Position) == bank)
                {
                    rooms.Add(i);
                }
            }

            rooms.Sort((a, b) =>
            {
                int up = valley.ShareOf(plan.Rooms[a].Position).CompareTo(valley.ShareOf(plan.Rooms[b].Position));
                return up != 0 ? up : a.CompareTo(b);
            });

            for (int i = 0; i + 1 < rooms.Count; i++)
            {
                int a = rooms[i], b = rooms[i + 1];
                if (plan.Links.Contains((a, b)) || plan.Links.Contains((b, a)))
                {
                    continue;
                }

                List<Vector2> trail = Wander(plan.Rooms[a].Position, plan.Rooms[b].Position, rules, plan.Size, random);
                for (int k = 1; k + 1 < trail.Count; k++)
                {
                    trail[k] = KeepOnBank(plan, trail[k], bank, clear);
                }

                plan.Links.Add((a, b));
                plan.Trails.Add(trail);
                plan.Rooms[a].Links++;
                plan.Rooms[b].Links++;
            }
        }
    }

    // True when every clearing still joins the start along the trails without the dropped ones and this one.
    private static bool StillJoined(RaidLayoutPlan plan, HashSet<int> dropped, int without)
    {
        var reached = new bool[plan.Rooms.Count];
        var open = new Queue<int>();
        reached[0] = true;
        open.Enqueue(0);
        int count = 1;
        while (open.Count > 0)
        {
            int room = open.Dequeue();
            for (int link = 0; link < plan.Links.Count; link++)
            {
                if (link == without || dropped.Contains(link))
                {
                    continue;
                }

                (int a, int b) = plan.Links[link];
                int other = a == room ? b : b == room ? a : -1;
                if (other >= 0 && !reached[other])
                {
                    reached[other] = true;
                    count++;
                    open.Enqueue(other);
                }
            }
        }

        return count == plan.Rooms.Count;
    }

    // Takes trails off the map, keeping every list indexed by link (trails, the routes, the crossings) in step.
    private static void DropLinks(RaidLayoutPlan plan, HashSet<int> dropped)
    {
        var newIndex = new int[plan.Links.Count];
        var links = new List<(int a, int b)>(plan.Links.Count);
        var trails = new List<List<Vector2>>(plan.Trails.Count);
        for (int link = 0; link < plan.Links.Count; link++)
        {
            if (dropped.Contains(link))
            {
                newIndex[link] = -1;
                plan.Rooms[plan.Links[link].a].Links--;
                plan.Rooms[plan.Links[link].b].Links--;
                continue;
            }

            newIndex[link] = links.Count;
            links.Add(plan.Links[link]);
            trails.Add(plan.Trails[link]);
        }

        plan.Links.Clear();
        plan.Links.AddRange(links);
        plan.Trails.Clear();
        plan.Trails.AddRange(trails);
        foreach (HashSet<int> route in new[] { plan.ShortRoute, plan.LongRoute })
        {
            var kept = new List<int>(route);
            route.Clear();
            foreach (int link in kept)
            {
                if (newIndex[link] >= 0)
                {
                    route.Add(newIndex[link]);
                }
            }
        }

        plan.Crossings.RemoveAll(crossing => newIndex[crossing.Trail] < 0);
        foreach (RaidLayoutCrossing crossing in plan.Crossings)
        {
            crossing.Trail = newIndex[crossing.Trail];
        }
    }

    private static Vector2 KeepOnBank(RaidLayoutPlan plan, Vector2 point, int bank, float clear)
    {
        RaidLayoutValley valley = plan.Valley;
        float along = valley.AlongOf(point);
        float offset = valley.OffsetOf(point);
        valley.CentreAt(along, out float half);
        float wanted = Mathf.Clamp(offset * bank, clear, Mathf.Max(clear, half - ValleyFromWall)) * bank;
        Vector2 kept = Mathf.Approximately(wanted, offset) ? point : valley.At(along, wanted);
        return AwayFromWater(plan, kept, bank, ValleyRiverBank);
    }

    /// <summary>
    /// The clearing a raid comes to a crossing from: of the two its trail joins, the shorter walk from the start along the trails (the
    /// way up the valley), so that end of the crossing is the one met first. If both are as far, the one nearer the valley's mouth.
    /// </summary>
    public static int ArrivalRoom(RaidLayoutPlan plan, RaidLayoutCrossing crossing)
    {
        (int a, int b) = plan.Links[crossing.Trail];
        // The start is the first clearing (RaidLayoutPlan.Start).
        float toA = WalkBetween(plan, 0, a);
        float toB = WalkBetween(plan, 0, b);
        if (!Mathf.Approximately(toA, toB))
        {
            return toA < toB ? a : b;
        }

        return plan.Valley == null || plan.Valley.ShareOf(plan.Rooms[a].Position) <= plan.Valley.ShareOf(plan.Rooms[b].Position) ? a : b;
    }

    // Metres of trail on the shortest walk between two clearings; float.MaxValue when no trail leads there.
    private static float WalkBetween(RaidLayoutPlan plan, int from, int to)
    {
        if (from == to)
        {
            return 0f;
        }

        List<int> links = ShortestPath(plan, from, to, null);
        if (links == null)
        {
            return float.MaxValue;
        }

        float metres = 0f;
        foreach (int link in links)
        {
            metres += Length(plan.Trails[link]);
        }

        return metres;
    }

    // The short way's crossings get the bridges first (a guard stands on each: the quick way is the watched one), then any, never two
    // close together.
    private static void ChooseBridges(RaidLayoutPlan plan, RaidValleyRule rule, int attempt)
    {
        var random = new System.Random(RaidLayout.SeedFor(plan.Seed, "Crossings " + attempt));
        int wanted = random.Next(rule.bridges.x, Mathf.Max(rule.bridges.x, rule.bridges.y) + 1);
        List<int> order = RaidLayout.PickIndices(random, plan.Crossings.Count, plan.Crossings.Count);
        order.Sort((a, b) => (plan.ShortRoute.Contains(plan.Crossings[b].Trail) ? 1 : 0).CompareTo(plan.ShortRoute.Contains(plan.Crossings[a].Trail) ? 1 : 0));
        int made = 0;
        foreach (int index in order)
        {
            if (made >= wanted)
            {
                break;
            }

            RaidLayoutCrossing crossing = plan.Crossings[index];
            // Water too wide for the bridge to reach dry bank at both ends: a ford there (RaidBridgeFit.Spans).
            plan.Rivers[0].Nearest(crossing.Position, out int segment, out float share, out _);
            // (Not Unity's ==: the planner runs on a worker thread.)
            if (!ReferenceEquals(rule.bridgePrefab, null) && !RaidBridgeFit.Spans(rule, RaidLayoutRavine.At(plan.Rivers[0].HalfWidths, segment, share)))
            {
                continue;
            }

            bool tooClose = false;
            foreach (RaidLayoutCrossing other in plan.Crossings)
            {
                tooClose |= other.Bridge && Vector2.Distance(other.Position, crossing.Position) < BridgesApart;
            }

            if (!tooClose)
            {
                crossing.Bridge = true;
                made++;
            }
        }
    }

    // Set pieces in the walls (2026-12-02): metres they keep from clearings and sites, from each other, and from the map's ends; a ledge
    // route's lookout cache's clearing.
    private const float FeatureFromRooms = 3f;
    private const float FallFromRooms = 6f;
    private const float FeatureFromSites = 6f;
    private const float FeaturesApart = 14f;
    private const float LookoutClearing = 2.5f;
    // A ledge route needs some 30 m of wall clear of clearings, which stand near the walls: plenty of tries (plain arithmetic, cheap).
    private const int FeatureTries = 60;

    /// <summary>
    /// Waterfalls off the walls' first ledges and ledge routes up to them (Valley › Waterfalls, Ledge Routes; the user, 2026-12-02). Each
    /// stands where the wall is clear of clearings, sites and the others. A waterfall's pool is its alcove's own (its water laid by the
    /// map); a ledge route gets a supply cache on its lookout and a side trail from the nearest trail on its bank up
    /// the ramp, so it reads as a way, keeps trees and rocks off and stays smooth. Own stream ("Valley Features"): nothing else moves.
    /// </summary>
    private static void PlaceValleyFeatures(RaidLayoutPlan plan, RaidLayoutRules rules, int attempt)
    {
        RaidLayoutValley valley = plan.Valley;
        RaidValleyRule rule = rules.Valley;
        if (valley == null)
        {
            return;
        }

        var random = new System.Random(RaidLayout.SeedFor(plan.Seed, "Valley Features " + attempt));
        int ledges = rule.ledgeRoutes.y > 0 ? random.Next(rule.ledgeRoutes.x, Mathf.Max(rule.ledgeRoutes.x, rule.ledgeRoutes.y) + 1) : 0;
        int falls = rule.waterfalls.y > 0 ? random.Next(rule.waterfalls.x, Mathf.Max(rule.waterfalls.x, rule.waterfalls.y) + 1) : 0;
        float low = rules.EdgeMargin, high = valley.Length - rules.EdgeMargin;
        for (int i = 0; i < ledges; i++)
        {
            for (int tries = 0; tries < FeatureTries; tries++)
            {
                int bank = random.Next(2) == 0 ? 1 : -1;
                int direction = random.Next(2) == 0 ? 1 : -1;
                // Long enough for the ledge's rise and the most the field may lift its top by (LiftLedges).
                float ramp = (valley.FirstLedgeRise(bank) + LedgeLiftAllowance(plan, rules)) / Mathf.Tan(rule.ledgeRampSlope * Mathf.Deg2Rad);
                float length = ramp + rule.ledgeLookout;
                if (high - low < length)
                {
                    break;
                }

                float start = direction > 0 ? Range(random, low, high - length) : Range(random, low + length, high);
                var ledge = new RaidValleyFeature
                {
                    Kind = RaidValleyFeatureKind.LedgeRoute, Bank = bank, Start = start, Direction = direction, Ramp = ramp,
                    From = Mathf.Min(start, start + direction * length), To = Mathf.Max(start, start + direction * length),
                };
                if (FeatureFits(plan, rules, ledge))
                {
                    valley.Features.Add(ledge);
                    LeadUpTheLedge(plan, ledge);
                    break;
                }
            }
        }

        for (int i = 0; i < falls; i++)
        {
            for (int tries = 0; tries < FeatureTries; tries++)
            {
                int bank = random.Next(2) == 0 ? 1 : -1;
                float centre = Range(random, low + RaidLayoutValley.FallHalfWidth, high - RaidLayoutValley.FallHalfWidth);
                var fall = new RaidValleyFeature
                {
                    Kind = RaidValleyFeatureKind.Waterfall, Bank = bank,
                    From = centre - RaidLayoutValley.FallHalfWidth, To = centre + RaidLayoutValley.FallHalfWidth,
                };
                // Its pool is the alcove's own (RaidLayoutValley.ShapeFeatures): a pond's banks would drag the back wall down to it. The alcove
                // is open ground (a pocket), so the wild ground's ridges and roughness keep out of its floor and pool, and trees out of it.
                if (FeatureFits(plan, rules, fall))
                {
                    valley.Features.Add(fall);
                    plan.Pockets.Add((FeaturePoint(valley, centre, bank, valley.FallPoolMiddle - 0.5f), RaidLayoutValley.FallHalfWidth + 1f));
                    break;
                }
            }
        }
    }

    /// <summary>The most a ledge route's top may be lifted to meet its ledge's ridge (RaidLayoutField.LiftLedges): most of the mood's ridge.</summary>
    public static float LedgeLiftAllowance(RaidLayoutPlan plan, RaidLayoutRules rules) =>
        rules.RidgeHeight * (plan.Mood != null ? plan.Mood.ridges : 0f) * 0.75f;

    /// <summary>The point at <paramref name="along"/> metres along the valley, <paramref name="beyond"/> metres beyond the floor's edge on a bank.</summary>
    public static Vector2 FeaturePoint(RaidLayoutValley valley, float along, int bank, float beyond)
    {
        valley.CentreAt(along, out float half);
        return valley.At(along, bank * (half + beyond));
    }

    // Clear of clearings and sites, of the other features on its wall, and on the map, along its whole span from the floor to its ledge.
    private static bool FeatureFits(RaidLayoutPlan plan, RaidLayoutRules rules, RaidValleyFeature feature)
    {
        RaidLayoutValley valley = plan.Valley;
        foreach (RaidValleyFeature other in valley.Features)
        {
            if (other.Bank == feature.Bank && feature.From < other.To + FeaturesApart && other.From < feature.To + FeaturesApart)
            {
                return false;
            }
        }

        // A ledge route only cuts into the wall from its foot, so a clearing may come up to the foot beside it; a waterfall's alcove and
        // pool reach out onto the floor, where a clearing's own level would fill the pool (seed 9), so it keeps further off.
        bool fall = feature.Kind == RaidValleyFeatureKind.Waterfall;
        float fromRooms = fall ? FallFromRooms : FeatureFromRooms;
        float nearest = fall ? -1.5f : 0.5f;
        for (float along = feature.From; along <= feature.To + 0.01f; along += 3f)
        {
            foreach (float beyond in new[] { nearest, valley.FirstLedgeEnd * 0.5f, valley.FirstLedgeEnd + 1f })
            {
                Vector2 point = FeaturePoint(valley, along, feature.Bank, beyond);
                if (point.x < rules.EdgeMargin * 0.5f || point.y < rules.EdgeMargin * 0.5f || point.x > plan.Size - rules.EdgeMargin * 0.5f
                    || point.y > plan.Size - rules.EdgeMargin * 0.5f)
                {
                    return false;
                }

                foreach (RaidLayoutRoom room in plan.Rooms)
                {
                    if (Vector2.Distance(point, room.Position) < room.Radius + fromRooms)
                    {
                        return false;
                    }
                }

                foreach (RaidSite site in plan.Sites)
                {
                    if (Vector2.Distance(point, site.Position * plan.Size) < FeatureFromSites)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    // A ledge route's way: a side trail from the nearest point of a trail on its bank to the foot of the ramp, then up the middle of its
    // path to the end of the lookout; its supply cache on the lookout.
    private static void LeadUpTheLedge(RaidLayoutPlan plan, RaidValleyFeature ledge)
    {
        RaidLayoutValley valley = plan.Valley;
        float pathMiddle = valley.FirstLedgeEnd - RaidLayoutValley.LedgePathWidth * 0.5f;
        float end = ledge.Start + ledge.Direction * (ledge.To - ledge.From);
        Vector2 foot = FeaturePoint(valley, ledge.Start - ledge.Direction * 2f, ledge.Bank, -1f);
        Vector2? nearest = null;
        float best = float.MaxValue;
        foreach (List<Vector2> trail in plan.Trails)
        {
            for (int i = 0; i + 1 < trail.Count; i++)
            {
                Vector2 a = trail[i], b = trail[i + 1];
                Vector2 step = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(foot - a, step) / Mathf.Max(0.0001f, step.sqrMagnitude));
                Vector2 point = a + step * t;
                float distance = Vector2.Distance(point, foot);
                if (distance < best && valley.BankOf(point) == ledge.Bank)
                {
                    best = distance;
                    nearest = point;
                }
            }
        }

        var way = new List<Vector2>();
        if (nearest.HasValue)
        {
            way.Add(nearest.Value);
        }

        way.Add(foot);
        // Into the ramp's cut mouth along the floor's edge first: straight from the foot to the path's middle crossed the uncut face.
        way.Add(FeaturePoint(valley, ledge.Start + ledge.Direction * 2f, ledge.Bank, -1f));
        for (float up = 4f; up < ledge.To - ledge.From; up += 4f)
        {
            way.Add(FeaturePoint(valley, ledge.Start + ledge.Direction * up, ledge.Bank, pathMiddle));
        }

        way.Add(FeaturePoint(valley, end, ledge.Bank, pathMiddle));
        plan.Spurs.Add(way);
        Vector2 lookout = FeaturePoint(valley, ledge.Start + ledge.Direction * (ledge.Ramp + (ledge.To - ledge.From - ledge.Ramp) * 0.5f), ledge.Bank, pathMiddle);
        plan.Sites.Add(new RaidSite(RaidSiteKind.SupplyCache, lookout / plan.Size));
        plan.Pockets.Add((lookout, LookoutClearing));
    }

    // On a Valley map a pocket stands on the floor, clear of the river.
    private static bool ValleyHolds(RaidLayoutPlan plan, Vector2 spot, float radius)
    {
        RaidLayoutValley valley = plan.Valley;
        return valley.Holds(spot, radius + 1f) && WaterClearance(plan, spot) >= radius + ValleyRiverBank;
    }
}
