using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Troll Valley's Valley shape (Docs/TrollValleyPlan.md step 3), on plans and height fields only (no terrain): a valley from edge to edge
/// with a river down it, the start at its mouth and the main way out at its head, everything that stands on the map on the floor and out
/// of the water, every trail crossing the river at most once and squarely, walls high on both sides, walkable trails, and the same seed
/// giving the same valley. The Misty Woods' maps are pinned by RaidLayoutGoldenTests.
/// </summary>
public sealed class RaidValleyTests
{
    private const string ValleyRules = "Assets/_Project/Data/Raids/Maps/TrollValley Layout.asset";
    private const string WoodsRules = "Assets/_Project/Data/Raids/Maps/MistyWoods Layout.asset";
    private const float Size = 200f;
    private const float SteepestTrail = 30f;
    private static readonly int[] Seeds = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };

    private static RaidLayoutRules Rules => AssetDatabase.LoadAssetAtPath<RaidLayoutRules>(ValleyRules);

    private static IEnumerable<(int seed, RaidLayoutPlan plan)> Plans()
    {
        foreach (int seed in Seeds)
        {
            yield return (seed, RaidLayoutPlanner.Plan(Rules, Size, seed));
        }
    }

    [Test]
    public void TrollValley_IsAlwaysAValley_AndTheWoodsNever()
    {
        foreach (RaidShapeRule shape in Rules.Shapes)
        {
            Assert.AreEqual(RaidLayoutShape.Valley, shape.shape);
        }

        foreach (RaidShapeRule shape in AssetDatabase.LoadAssetAtPath<RaidLayoutRules>(WoodsRules).Shapes)
        {
            Assert.AreNotEqual(RaidLayoutShape.Valley, shape.shape);
        }

        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            Assert.IsNotNull(plan.Valley, $"seed {seed}");
            Assert.AreEqual(1, plan.Rivers.Count, $"seed {seed}: one river, the valley's");
        }
    }

    [Test]
    public void TheRiver_RunsFromEdgeToEdge_AndOnlyDownhill()
    {
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            RaidLayoutField field = RaidLayoutField.Build(plan, Rules);
            RaidLayoutRiver river = plan.Rivers[0];
            Assert.IsFalse(Inside(river.Line[0]), $"seed {seed}: the river comes in from beyond the map");
            Assert.IsFalse(Inside(river.Line[river.Line.Count - 1]), $"seed {seed}: and leaves it");
            for (int i = 1; i < river.Level.Length; i++)
            {
                Assert.LessOrEqual(river.Level[i], river.Level[i - 1] + 1e-4f, $"seed {seed}: the river never flows uphill");
            }

            Assert.Greater(river.Level[0] - river.Level[river.Level.Length - 1], 2f, $"seed {seed}: it falls down the valley's tilt");
            Assert.IsNotNull(field);
        }
    }

    [Test]
    public void TheStart_IsAtTheMouth_AndTheMainExit_AtTheHead()
    {
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            Assert.Less(plan.Valley.ShareOf(plan.Start.Position), 0.2f, $"seed {seed}");
            Assert.GreaterOrEqual(plan.MainExit, 0, $"seed {seed}");
            Assert.Greater(plan.Valley.ShareOf(plan.Rooms[plan.MainExit].Position), 0.8f, $"seed {seed}");
            RaidLayoutRoom apex = plan.Rooms.Find(room => room.Role == RaidRoomRole.Apex);
            Assert.IsNotNull(apex, $"seed {seed}");
            Assert.Greater(plan.Valley.ShareOf(apex.Position), 0.5f, $"seed {seed}: the danger waits up the valley");
        }
    }

    [Test]
    public void EveryClearingAndSite_StandsOnTheFloor_OutOfTheWater()
    {
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            foreach (RaidLayoutRoom room in plan.Rooms)
            {
                Assert.IsTrue(plan.Valley.Holds(room.Position, room.Radius), $"seed {seed}: a {room.Role} clearing reaches up a wall");
                Assert.IsFalse(plan.InRiver(room.Position, room.Radius), $"seed {seed}: a {room.Role} clearing is in the river");
            }

            foreach (RaidSite site in plan.Sites)
            {
                Vector2 spot = site.Position * Size;
                // A ledge route's cache stands on its lookout, up the wall by design (2026-12-02): on its path, never above the ledge.
                RaidValleyFeature ledge = plan.Valley.Features.Find(feature => feature.Kind == RaidValleyFeatureKind.LedgeRoute
                    && feature.Bank == plan.Valley.BankOf(spot) && plan.Valley.AlongOf(spot) >= feature.From && plan.Valley.AlongOf(spot) <= feature.To);
                if (site.Kind == RaidSiteKind.SupplyCache && ledge != null)
                {
                    Assert.LessOrEqual(plan.Valley.FloorEdge(spot), plan.Valley.FirstLedgeEnd, $"seed {seed}: a lookout cache beyond its ledge");
                    continue;
                }

                Assert.LessOrEqual(plan.Valley.FloorEdge(spot), 0f, $"seed {seed}: a {site.Kind} up a wall");
                Assert.IsFalse(plan.InRiver(spot, 1f), $"seed {seed}: a {site.Kind} in the river");
            }

            foreach (RaidLayoutPiece piece in plan.Pieces)
            {
                Assert.IsFalse(plan.InRiver(piece.Position, piece.Definition.Radius), $"seed {seed}: a set piece in the river");
            }
        }
    }

    [Test]
    public void EveryTrail_CrossesTheRiverAtMostOnce_Squarely()
    {
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            RaidLayoutValley valley = plan.Valley;
            for (int t = 0; t < plan.Trails.Count; t++)
            {
                List<Vector2> trail = plan.Trails[t];
                int changes = 0;
                for (int i = 0; i + 1 < trail.Count; i++)
                {
                    changes += valley.BankOf(trail[i]) != valley.BankOf(trail[i + 1]) ? 1 : 0;
                }

                bool crosses = valley.BankOf(trail[0]) != valley.BankOf(trail[trail.Count - 1]);
                Assert.AreEqual(crosses ? 1 : 0, changes, $"seed {seed}: trail {t} crosses the river {changes} times");
                Assert.AreEqual(crosses ? 1 : 0, plan.Crossings.FindAll(c => c.Trail == t).Count, $"seed {seed}: trail {t}'s crossing is recorded");
            }

            foreach (RaidLayoutCrossing crossing in plan.Crossings)
            {
                float along = valley.AlongOf(crossing.Position);
                Vector2 tangent = (valley.CentreAt(along + 2f, out _) - valley.CentreAt(along - 2f, out _)).normalized;
                Assert.Less(Mathf.Abs(Vector2.Dot(tangent, crossing.Direction)), 0.05f, $"seed {seed}: a crossing goes square over the river");
                Assert.Greater(crossing.Reach, plan.Rivers[0].HalfWidths[0], $"seed {seed}: a crossing spans the water and its banks");
            }
        }
    }

    [Test]
    public void TheWalls_RiseHighOnBothSides()
    {
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            RaidLayoutField field = RaidLayoutField.Build(plan, Rules);
            RaidLayoutValley valley = plan.Valley;
            foreach (float share in new[] { 0.3f, 0.5f, 0.7f })
            {
                float along = Size * share;
                Vector2 centre = valley.CentreAt(along, out float half);
                float floor = Height(field, centre + valley.Across * (half * 0.5f));
                foreach (int side in new[] { 1, -1 })
                {
                    Vector2 top = centre + valley.Across * side * (half + valley.WallRun + 2f);
                    if (!Inside(top))
                    {
                        continue;
                    }

                    Assert.Greater(Height(field, top) - floor, 12f, $"seed {seed}: the {(side > 0 ? "left" : "right")} wall at {share:0.0} of the way up");
                }
            }
        }
    }

    [Test]
    public void Trails_StayWalkable()
    {
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            RaidLayoutField field = RaidLayoutField.Build(plan, Rules);
            float steepest = 0f;
            foreach (List<Vector2> trail in plan.Trails)
            {
                for (int i = 0; i + 1 < trail.Count; i++)
                {
                    float length = Vector2.Distance(trail[i], trail[i + 1]);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(length / 2f));
                    for (int k = 0; k < steps; k++)
                    {
                        Vector2 a = Vector2.Lerp(trail[i], trail[i + 1], k / (float)steps);
                        Vector2 b = Vector2.Lerp(trail[i], trail[i + 1], (k + 1) / (float)steps);
                        if (plan.InRiver(a, 6.5f) || plan.InRiver(b, 6.5f))
                        {
                            continue; // a ford's banks slope down into the water by design (6 m: RiverBank and RiverFordBank)
                        }

                        float rise = Mathf.Abs(Height(field, b) - Height(field, a));
                        steepest = Mathf.Max(steepest, Mathf.Atan2(rise, Vector2.Distance(a, b)) * Mathf.Rad2Deg);
                    }
                }
            }

            Assert.Less(steepest, SteepestTrail, $"seed {seed}: the steepest trail");
        }
    }

    [Test]
    public void EveryValley_HasTollBridges_AndTheBrukamHasLeftForHisOwnBridge()
    {
        // The Brukam fights in his own encounter now (Brukam's Bridge, 2026-11-17): every valley bridge asks its toll, and the head's
        // set piece is only his old camp (The Toll's place), with no one guarding it.
        Assert.IsTrue(Rules.Valley.bossBridge == null || Rules.Valley.bossBridge.Guards.Count == 0, "the Brukam is back on a valley bridge");
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            int bridged = plan.Crossings.FindAll(c => c.Bridge).Count;
            Assert.GreaterOrEqual(bridged, 1, $"seed {seed}: no bridge, so no toll");
            if (plan.Crossings.Count >= 2)
            {
                Assert.GreaterOrEqual(bridged, 2, $"seed {seed}: two toll bridges");
            }
        }
    }

    [Test]
    public void EveryToll_SitsOnTheBankTheWayUpComesFrom()
    {
        // The valley's bend chose the bank (review 2026-11-17, R4): on some stretches the player crossed the whole bridge before the toll.
        // Walking the short way from the start to the main way out, each toll bridge on it is met on the bank the walk comes from.
        int met = 0;
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            List<int> way = plan.MainExit >= 0 ? RaidLayoutPlanner.ShortestPath(plan, 0, plan.MainExit, null) : null;
            if (way == null)
            {
                continue;
            }

            int room = 0;
            foreach (int link in way)
            {
                (int a, int b) = plan.Links[link];
                int next = a == room ? b : a;
                RaidLayoutCrossing bridge = plan.Crossings.Find(c => c.Bridge && c.Trail == link);
                if (bridge != null)
                {
                    met++;
                    Assert.AreEqual(room, RaidLayoutPlanner.ArrivalRoom(plan, bridge), $"seed {seed}: the walk comes to the bridge from clearing {room}");
                    Vector2 toll = RaidMapGenerator.TollSpot(plan, bridge, 6f);
                    Assert.AreEqual(plan.Valley.BankOf(plan.Rooms[room].Position), plan.Valley.BankOf(toll), $"seed {seed}: the toll waits on the near bank");
                    Assert.AreNotEqual(plan.Valley.BankOf(plan.Rooms[next].Position), plan.Valley.BankOf(toll), $"seed {seed}: not across the river");
                    Assert.AreEqual(6f + 2.5f, Vector2.Distance(toll, bridge.Position), 0.01f, $"seed {seed}: just past the bridge's end");
                }

                room = next;
            }
        }

        Assert.Greater(met, 0, "some short way crosses a toll bridge");
    }

    [Test]
    public void TheBridgeRule_MatchesTheBridgesOwnDeck()
    {
        // The landing the ground is levelled to must be where the prefab's deck really is, or the bridge floats or sinks again.
        RaidValleyRule rule = Rules.Valley;
        var bridge = (GameObject)PrefabUtility.InstantiatePrefab(rule.bridgePrefab);
        try
        {
            bridge.transform.position = new Vector3(0f, -500f, 0f);
            Physics.SyncTransforms();
            MeshCollider deck = bridge.GetComponentInChildren<MeshCollider>();
            Assert.AreEqual(rule.bridgeLength, deck.sharedMesh.bounds.size.z, 0.2f, "the deck's length");
            float TopAt(float x, float z)
            {
                // A miss is a failure, not a NaN that every tolerance lets through.
                Assert.IsTrue(deck.Raycast(new Ray(new Vector3(x, -480f, z), Vector3.down), out RaycastHit hit, 50f), $"no deck at x {x:0.0}, z {z:0.0}");
                return hit.point.y + 500f;
            }

            float landing = rule.bridgeLength * 0.5f - rule.bridgeLanding.x;
            Assert.AreEqual(rule.bridgeLanding.y, TopAt(0f, -landing), 0.15f, "the deck's height at the near landing");
            Assert.AreEqual(rule.bridgeLanding.y, TopAt(0f, landing), 0.15f, "the deck's height at the far landing");
            Assert.AreEqual(rule.bridgeDeck, TopAt(0f, 0f), 0.15f, "the deck's top at the middle");
            // Walkable across the width it says (the deck, not its parapets), and parapet just beyond.
            float half = rule.bridgeWidth * 0.5f;
            foreach (float z in new[] { -landing + 0.5f, 0f, landing - 0.5f })
            {
                foreach (float x in new[] { -half, half })
                {
                    Assert.AreEqual(TopAt(0f, z), TopAt(x * 0.9f, z), 0.15f, $"deck at x {x * 0.9f:0.0}, z {z:0.0}");
                    Assert.Greater(TopAt(x * 1.3f, z), TopAt(0f, z) + 0.3f, $"parapet at x {x * 1.3f:0.0}, z {z:0.0}");
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(bridge);
        }
    }

    [Test]
    public void EveryBridge_MeetsLevelBanks_AndNothingRisesThroughIt()
    {
        // The user, 2026-12-02: bridges ended in a cliff or could not be walked onto. The ground fits the bridge now (RaidLayoutField.Bridges).
        RaidValleyRule rule = Rules.Valley;
        int checkedBridges = 0;
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            RaidLayoutField field = RaidLayoutField.Build(plan, Rules);
            RaidLayoutRiver river = plan.Rivers[0];
            foreach (RaidLayoutCrossing crossing in plan.Crossings)
            {
                if (!crossing.Bridge)
                {
                    Assert.IsTrue(float.IsNaN(crossing.Landing), $"seed {seed}: a ford has no landing");
                    continue;
                }

                checkedBridges++;
                river.Nearest(crossing.Position, out int segment, out float share, out _);
                float water = RaidLayoutRavine.At(river.HalfWidths, segment, share);
                Assert.IsTrue(RaidBridgeFit.Spans(rule, water), $"seed {seed}: a bridge over water it can't span");
                float scale = RaidBridgeFit.Scale(rule, water);
                float landing = RaidBridgeFit.Landing(rule, scale), end = RaidBridgeFit.HalfLength(rule, scale);
                Vector2 along = crossing.Direction.normalized, across = new Vector2(-along.y, along.x);
                float deckHalf = RaidBridgeFit.DeckHalfWidth(rule, scale);
                foreach (float side in new[] { -1f, 1f })
                {
                    // Level where the deck meets the bank, over its sunk end and the pad, across the deck's width.
                    // (Just past the landing line: on it, rounding may read the river's cut bank under the deck's end, as it should be.)
                    foreach (float out_ in new[] { 0.05f, end - landing, end - landing + 1.4f })
                    {
                        foreach (float wide in new[] { -deckHalf, 0f, deckHalf })
                        {
                            Vector2 at = crossing.Position + along * (side * (landing + out_)) + across * wide;
                            Assert.AreEqual(crossing.Landing, Height(field, at), 0.12f, $"seed {seed}: the bank at {out_:0.0} m past the landing, {wide:0.0} m aside");
                        }
                    }

                    // Across the landing line, by the deck and beside it: no step (review 2026-12-02: the line had been a cliff up to 1.5 m
                    // high beside the deck, and under it on the lower bank). A steep bank down to the water is allowed; a step is not.
                    foreach (float wide in new[] { 0f, deckHalf + 0.5f, deckHalf + 2f, deckHalf + 4f })
                    {
                        // (Right at the line: further in, the ground falls to the water's bank, steeply where the water is near.)
                        for (float t = -0.2f; t < 0.2f; t += 0.1f)
                        {
                            Vector2 a = crossing.Position + along * (side * (landing + t)) + across * wide;
                            Vector2 b = crossing.Position + along * (side * (landing + t + 0.1f)) + across * wide;
                            Assert.Less(Mathf.Abs(Height(field, b) - Height(field, a)), 0.25f, $"seed {seed}: a step at the landing line {t:0.0} m, {wide:0.0} m aside");
                        }
                    }

                    // The way off the bridge: no step and nothing steeper than a trail allows, over the pad and its first ramp (further
                    // out the trail has turned away from the bridge's line: Trails_StayWalkable walks it).
                    for (float out_ = 0.05f; out_ < 10f; out_ += 1f)
                    {
                        Vector2 a = crossing.Position + along * (side * (landing + out_)), b = crossing.Position + along * (side * (landing + out_ + 1f));
                        float slope = Mathf.Atan(Mathf.Abs(Height(field, b) - Height(field, a))) * Mathf.Rad2Deg;
                        Assert.Less(slope, SteepestTrail, $"seed {seed}: walking off the bridge {out_:0} m past its landing");
                    }
                }

                // The river beside the bridge keeps its bed: the levelled banks never reach into the water (at a bend it lies beside the pads).
                for (float aside = deckHalf + 2f; aside <= 16f; aside += 2f)
                {
                    foreach (float sign in new[] { -1f, 1f })
                    {
                        for (float t = -landing; t <= landing; t += 1f)
                        {
                            Vector2 at = crossing.Position + across * (sign * aside) + along * t;
                            // A metre into the water at least: its very edge is bank, eased as a bank is.
                            // (Measured against the water's own surface there: the river falls along the valley, so upstream it lies
                            // higher than this bridge's landing.)
                            if (plan.InRiver(at, -1f) && field.WaterNear(at, 2f, out float surface, out _))
                            {
                                Assert.Less(Height(field, at), surface, $"seed {seed}: the river's bed {aside:0} m beside the bridge stays under its water");
                            }
                        }
                    }
                }

                // Under the deck, between the landings: never above it (the deck climbs from its landings; the ground sinks away from
                // them over a metre, so there is no step).
                for (float t = -landing + 0.25f; t <= landing - 0.25f; t += 0.25f)
                {
                    bool fullyIn = Mathf.Abs(t) <= landing - 1f;
                    foreach (float wide in new[] { -deckHalf, 0f, deckHalf })
                    {
                        Assert.LessOrEqual(Height(field, crossing.Position + along * t + across * wide), crossing.Landing - (fullyIn ? 0.2f : -0.01f),
                            $"seed {seed}: ground under the deck {t:0.0} m from its middle");
                    }
                }
            }
        }

        Assert.Greater(checkedBridges, 12, "the seeds' bridges were checked");
    }

    [Test]
    public void TheWalls_HoldWaterfallsAndLedgeRoutes_ThatWork()
    {
        // The user, 2026-12-02: waterfalls down the walls, and the ledges used (a ramp up to a lookout with a cache).
        int falls = 0, ledges = 0;
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            RaidLayoutField field = RaidLayoutField.Build(plan, Rules);
            RaidLayoutValley valley = plan.Valley;
            foreach (RaidValleyFeature feature in valley.Features)
            {
                if (feature.Kind == RaidValleyFeatureKind.Waterfall)
                {
                    falls++;
                    // A drop from the ledge into the pool sunk at the back wall's foot, the alcove's floor in front of it higher than its water.
                    Vector2 lip = RaidLayoutPlanner.FeaturePoint(valley, feature.Centre, feature.Bank, valley.FallBackWall + 0.8f);
                    Vector2 front = RaidLayoutPlanner.FeaturePoint(valley, feature.Centre, feature.Bank, valley.FallPoolMiddle - RaidLayoutValley.FallPoolRadii.y - 0.6f);
                    Vector2 pool = RaidLayoutPlanner.FeaturePoint(valley, feature.Centre, feature.Bank, valley.FallPoolMiddle);
                    Assert.Greater(Height(field, lip) - Height(field, front), 4f, $"seed {seed}: the waterfall's drop");
                    Assert.Less(Height(field, pool), Height(field, front) - 0.3f, $"seed {seed}: the pool is sunk below the alcove's floor");
                    continue;
                }

                ledges++;
                // Up the path from the floor to the ledge no steeper than a trail, ending on the level lookout at the ledge's height.
                float middle = valley.FirstLedgeEnd - RaidLayoutValley.LedgePathWidth * 0.5f;
                float length = feature.To - feature.From;
                float steepest = 0f;
                for (float up = 0f; up + 1f <= length; up += 1f)
                {
                    Vector2 a = RaidLayoutPlanner.FeaturePoint(valley, feature.Start + feature.Direction * up, feature.Bank, middle);
                    Vector2 b = RaidLayoutPlanner.FeaturePoint(valley, feature.Start + feature.Direction * (up + 1f), feature.Bank, middle);
                    steepest = Mathf.Max(steepest, Mathf.Atan(Mathf.Abs(Height(field, b) - Height(field, a)) / Vector2.Distance(a, b)) * Mathf.Rad2Deg);
                }

                Assert.Less(steepest, SteepestTrail, $"seed {seed}: the ledge route's ramp");
                Vector2 foot = RaidLayoutPlanner.FeaturePoint(valley, feature.Start, feature.Bank, middle);
                Vector2 floor = RaidLayoutPlanner.FeaturePoint(valley, feature.Start, feature.Bank, -3f);
                // Walked onto from the floor: no steeper than a trail from the floor beside the wall to the path's foot.
                float onto = Mathf.Atan(Mathf.Abs(Height(field, foot) - Height(field, floor)) / Vector2.Distance(foot, floor)) * Mathf.Rad2Deg;
                Assert.Less(onto, SteepestTrail, $"seed {seed}: the ramp starts on the floor");
                // (Climbed from the ramp's foot along its own path: the open floor beside it rolls with the wild ground's ridges.)
                Vector2 lookout = RaidLayoutPlanner.FeaturePoint(valley, feature.Start + feature.Direction * (length - 2f), feature.Bank, middle);
                // (The floor near a wall rolls with the wild ground's ridges, so the wall's first ledge stands 3 to 7 m over it: the lookout
                // joins that ledge, and stands well over the floor beside it.)
                Vector2 below = RaidLayoutPlanner.FeaturePoint(valley, feature.Start + feature.Direction * (length - 2f), feature.Bank, -3f);
                Assert.Greater(Height(field, lookout) - Height(field, below), 2f, $"seed {seed}: the lookout is up on the ledge");
                Vector2 bench = RaidLayoutPlanner.FeaturePoint(valley, feature.Start + feature.Direction * (length - 2f), feature.Bank, valley.FirstLedgeEnd - 0.3f);
                Assert.AreEqual(Height(field, bench), Height(field, lookout), 1f, $"seed {seed}: the lookout meets the ledge");
                Assert.IsTrue(plan.Sites.Exists(site => site.Kind == RaidSiteKind.SupplyCache && Vector2.Distance(site.Position * Size, lookout) < length),
                    $"seed {seed}: the lookout's cache");
            }
        }

        Assert.GreaterOrEqual(falls, Seeds.Length, "waterfalls in the valleys");
        Assert.GreaterOrEqual(ledges, Seeds.Length * 2 / 3, "ledge routes in the valleys");
    }

    [Test]
    public void TheRiver_FallsBelowTheHeadBridge_AndStillOnlyRunsDownhill()
    {
        int found = 0;
        foreach ((int seed, RaidLayoutPlan plan) in Plans())
        {
            RaidLayoutField.Build(plan, Rules);
            RaidLayoutRiver river = plan.Rivers[0];
            for (int i = 1; i < river.Level.Length; i++)
            {
                Assert.LessOrEqual(river.Level[i], river.Level[i - 1] + 1e-4f, $"seed {seed}: the river runs uphill at {i}");
            }

            if (river.FallAt < 0)
            {
                continue;
            }

            found++;
            // Never more than the rule gathers from the river's own descent (a natural step there may add to it), and enough to see.
            Assert.GreaterOrEqual(river.FallDrop, 0.3f, $"seed {seed}: the head falls' drop");
            Assert.LessOrEqual(river.FallDrop, Rules.Valley.headFall + 1f, $"seed {seed}: the head falls' drop");
            RaidLayoutCrossing head = plan.Crossings.FindAll(c => c.Bridge).OrderByDescending(c => plan.Valley.ShareOf(c.Position)).First();
            Assert.Less(Vector2.Distance(river.Line[river.FallAt], head.Position), 12f, $"seed {seed}: the falls are just below the head bridge");
        }

        Assert.Greater(found, Seeds.Length / 2, "most valleys have their head falls");
    }

    [Test]
    public void TheSameSeed_MakesTheSameValley()
    {
        foreach (int seed in new[] { 3, 9 })
        {
            Assert.AreEqual(RaidLayoutGoldenTests.Fingerprint(Rules, Size, seed), RaidLayoutGoldenTests.Fingerprint(Rules, Size, seed));
        }

        Assert.AreNotEqual(RaidLayoutGoldenTests.Fingerprint(Rules, Size, 3), RaidLayoutGoldenTests.Fingerprint(Rules, Size, 9));
    }

    private static bool Inside(Vector2 point) => point.x >= 0f && point.y >= 0f && point.x <= Size && point.y <= Size;

    private static float Height(RaidLayoutField field, Vector2 point) => field.HeightAt(point.x / Size, point.y / Size);
}
