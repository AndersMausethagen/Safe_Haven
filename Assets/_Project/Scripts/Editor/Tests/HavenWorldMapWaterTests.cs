using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The water of the world's plan (HavenWorldMap.Water, .Rivers and .Fords; Docs/HavenWorldMapPlan_2026-12-11.md step 3.2). On a small
/// world of two lands, over a few seeds: a river never climbs, its water lies in its own bench and not over it, it joins the lakes it
/// runs between, and the benches round it still stand a step apart; a lake's shore lies level and clear of the cliffs, with no place
/// or way in it; a way over deep water runs over a ford or a bridge, not beside it, the fords are shallow, and the land behind the
/// river is walked to; a seed gives the same water; a stop out of reach is reported; a tile with water counts its grounds. On the real recipe: the river reaches the Haven's lake and the world is still walked.
/// </summary>
public class HavenWorldMapWaterTests
{
    private const string RealRecipe = "Assets/_Project/Data/World/Lands/Haven World Map.asset";
    private static readonly Color32 HomeKey = new Color32(150, 196, 96, 255), WoodsKey = new Color32(52, 112, 78, 255);
    private static readonly int[] Seeds = { 77, 78, 79 };
    private readonly List<Object> made = new List<Object>();

    [TearDown]
    public void Clean()
    {
        foreach (Object thing in made)
        {
            Object.DestroyImmediate(thing);
        }

        made.Clear();
    }

    // Three tiles in a row: home on the portal's, the woods east of it climbing five levels, a deep river from a high lake through a
    // broad one to a third, and a mere and a spring besides.
    private HavenWorldMapRecipe Recipe()
    {
        var recipe = ScriptableObject.CreateInstance<HavenWorldMapRecipe>();
        recipe.tiles = new Vector2Int(3, 1);
        recipe.lands.Add(new WorldLand { name = "Home", key = HomeKey, ring = 0, firstLevel = 0, levels = 2, gladeShare = 0.2f });
        recipe.lands.Add(new WorldLand { name = "Woods", key = WoodsKey, ring = 1, firstLevel = 2, levels = 5, gladeShare = 0.2f, meres = 1, springs = 1 });
        recipe.lands[1].places.Add(new HavenPointOfInterest { name = "Ruin", count = 5, clearing = 10f, distance = Vector2.zero });
        recipe.rivers.Add(new WorldRiver
        {
            name = "Test Water", width = new Vector2(5f, 8f), depth = 1.3f,
            stops = new List<WorldRiverStop>
            {
                new WorldRiverStop { at = new Vector2(2250f, 250f), lakeRadius = 28f },
                new WorldRiverStop { at = new Vector2(1600f, -50f), lakeRadius = 80f, lakeDepth = 4f },
                new WorldRiverStop { at = new Vector2(800f, 150f), lakeRadius = 40f },
            },
        });
        made.Add(recipe);
        return recipe;
    }

    private static HavenWorldMap Make(HavenWorldMapRecipe recipe, int seed)
    {
        int width = Mathf.RoundToInt(recipe.Bounds.width / 10f), height = Mathf.RoundToInt(recipe.Bounds.height / 10f);
        var pixels = new Color32[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = recipe.origin.x + (i % width + 0.5f) * 10f < 500f ? HomeKey : WoodsKey;
        }

        return HavenWorldMap.Make(recipe, pixels, width, height, null, seed);
    }

    [Test]
    public void ARiver_NeverClimbs_LiesInItsOwnBenches_AndJoinsItsLakes()
    {
        HavenWorldMapRecipe recipe = Recipe();
        int falls = 0;
        foreach (int seed in Seeds)
        {
            HavenWorldMap map = Make(recipe, seed);
            CollectionAssert.IsEmpty(map.WaterProblems, $"seed {seed}");
            Assert.AreEqual(2, map.Rivers.Count(river => !river.Stream), $"seed {seed}: two stretches between three lakes");
            falls += map.Falls.Count;
            foreach (HavenWorldMap.River river in map.Rivers)
            {
                string name = $"seed {seed}, {river.Name}";
                Assert.AreEqual(river.Line.Count, river.Levels.Count, name);
                Assert.AreEqual(river.Line.Count, river.Widths.Count, name);
                for (int k = 0; k < river.Line.Count; k++)
                {
                    Vector2 at = river.Line[k];
                    Assert.IsTrue(k == 0 || river.Levels[k] <= river.Levels[k - 1], $"{name} runs up at {at}");
                    if (!map.Falls.Any(fall => Vector2.Distance(fall, at) < 9f))
                    {
                        Assert.AreEqual(map.Level(at) * recipe.step - HavenWorldMap.WaterBelow, river.Levels[k], 0.01f,
                            $"{name} at {at}: the water a little under its own bench, neither over it nor in a gorge");
                    }
                }

                if (!river.Stream)
                {
                    foreach (Vector2 end in new[] { river.Line[0], river.Line[river.Line.Count - 1] })
                    {
                        Assert.IsTrue(map.Lakes.Any(lake => lake.Edge(end) < 0f), $"{name} ends in a lake at {end}");
                    }
                }
            }

            foreach (HavenWorldMap.Edge edge in map.Edges)
            {
                Assert.LessOrEqual(Mathf.Abs(map.Benches[edge.A].Level - map.Benches[edge.B].Level), 1, $"seed {seed}: the benches beside the water");
            }
        }

        Assert.Greater(falls, 3, "and it comes down its cliffs in falls");
    }

    [Test]
    public void ALake_LiesLevel_ClearOfTheCliffs_WithNoPlaceOrWayInIt()
    {
        HavenWorldMapRecipe recipe = Recipe();
        foreach (int seed in Seeds)
        {
            HavenWorldMap map = Make(recipe, seed);
            Assert.GreaterOrEqual(map.Lakes.Count(lake => !lake.Spring), 4, $"seed {seed}: the river's three and the mere");
            foreach (HavenWorldMap.Lake lake in map.Lakes)
            {
                foreach (Vector2 shore in lake.Shore)
                {
                    Assert.AreEqual(lake.Level + HavenWorldMap.WaterBelow, map.Height(shore), recipe.benchRoll + 0.05f, $"seed {seed}: the shore at {shore}");
                    Assert.Greater(map.CliffDistance(shore), 2f, $"seed {seed}: a cliff in the water at {shore}");
                }

                Assert.Less(lake.Edge(lake.Centre), 0f, "its middle lies in it");
                for (int w = 0; w < map.Ways.Count; w++)
                {
                    float half = HavenWorldTiles.Width(map, w) * 0.5f;
                    foreach (Vector2 point in Along(map.Ways[w], 1f).Where(point => Vector2.Distance(point, lake.Centre) < lake.Radius * 2f + 5f))
                    {
                        Assert.Greater(lake.Edge(point), half, $"seed {seed}: a {map.WayKinds[w]} in the water of the lake at {lake.Centre}, at {point}");
                    }
                }

                Assert.IsFalse(map.Places.Any(place => lake.Edge(place.At) < place.Rule.clearing), $"seed {seed}: a place in the lake at {lake.Centre}");
            }
        }
    }

    [Test]
    public void DeepWater_IsCrossedAtFordsAndBridges_AndTheLandBehindItIsWalkedTo()
    {
        var real = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RealRecipe);
        HavenWorldMapRecipe recipe = Recipe();
        recipe.bridgeRules = real.bridgeRules;
        Assert.IsNotNull(recipe.bridgeRules, "the real world has a bridge for its roads");
        int byWays = 0;
        foreach (int seed in Seeds)
        {
            HavenWorldMap map = Make(recipe, seed);
            Assert.Greater(map.WaterCrossings.Count, 4, $"seed {seed}");
            byWays += map.WaterCrossings.Count(crossing => crossing.Way >= 0);
            foreach (HavenWorldMap.LandReport land in map.LandReports)
            {
                Assert.AreEqual(0f, land.DrownedMetres, $"seed {seed}: ways of {map.LandName(land.Land)} through deep water");
                Assert.Greater(land.ReachableShare, 0.95f, $"seed {seed}: {map.LandName(land.Land)} is walked to");
            }

            foreach (HavenWorldMap.WaterCrossing crossing in map.WaterCrossings)
            {
                HavenWorldMap.River river = map.Rivers[crossing.River];
                if (crossing.Kind == HavenWorldMap.CrossingKind.Ford)
                {
                    // As wide along the river as a road with a step beside it.
                    foreach (float off in new[] { -3f, 0f, 3f })
                    {
                        Assert.Less(DepthAt(river, crossing.At, off), DeepWater.Depth, $"seed {seed}: the ford at {crossing.At} is waded, {off} m along the river");
                    }
                }
            }
        }

        Assert.Greater(byWays, 2, "ways cross the water");
    }

    [Test]
    public void ATrunkRoadOverANarrowRiver_GoesOnABridge_SquareOverIt_WithTheRiverDeepBelow()
    {
        // The river runs north to south between home and the woods, so the road out must cross it.
        HavenWorldMapRecipe recipe = Recipe();
        recipe.bridgeRules = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RealRecipe).bridgeRules;
        recipe.rivers[0].width = new Vector2(4f, 4.5f);
        recipe.rivers[0].stops = new List<WorldRiverStop> { new WorldRiverStop { at = new Vector2(800f, 350f) }, new WorldRiverStop { at = new Vector2(800f, -350f) } };
        int bridges = 0;
        foreach (int seed in Seeds)
        {
            HavenWorldMap map = Make(recipe, seed);
            foreach (HavenWorldMap.WaterCrossing crossing in map.WaterCrossings.Where(crossing => crossing.Kind == HavenWorldMap.CrossingKind.Bridge))
            {
                bridges++;
                HavenWorldMap.River river = map.Rivers[crossing.River];
                Assert.AreEqual(HavenWorldMap.WayKind.Road, map.WayKinds[crossing.Way], "bridges carry the trunk roads");
                Assert.AreEqual(river.Depth, DepthAt(river, crossing.At, 0f), 0.01f, $"seed {seed}: no shallows under the bridge at {crossing.At}");
                // The road runs down the middle of the deck from landing to landing.
                RaidValleyRule rule = map.BridgeRule;
                float landing = RaidBridgeFit.Landing(rule, RaidBridgeFit.Scale(rule, crossing.Width * 0.5f));
                foreach (float off in new[] { -landing, 0f, landing })
                {
                    float beside = Along(map.Ways[crossing.Way], 0.5f).Min(point => Vector2.Distance(point, crossing.At + crossing.Over * off));
                    Assert.Less(beside, 1f, $"seed {seed}: the road at {off:F1} m over the bridge at {crossing.At}");
                }

                Assert.AreEqual(map.Height(crossing.At - crossing.Over * landing), map.Height(crossing.At + crossing.Over * landing), 0.6f, $"seed {seed}: its landings level");
            }
        }

        Assert.Greater(bridges, 0, "a trunk road crosses on a bridge");
    }

    [Test]
    public void AWayOverDeepWater_RunsOverItsCrossing_NeverBesideIt()
    {
        HavenWorldMapRecipe recipe = Recipe();
        recipe.bridgeRules = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RealRecipe).bridgeRules;
        int met = 0;
        foreach (int seed in Seeds)
        {
            HavenWorldMap map = Make(recipe, seed);
            for (int r = 0; r < map.Rivers.Count; r++)
            {
                List<Vector2> line = map.Rivers[r].Line;
                foreach (List<Vector2> way in map.Rivers[r].Deep ? map.Ways : new List<List<Vector2>>())
                {
                    for (int i = 0; i + 1 < way.Count; i++)
                    {
                        for (int k = 0; k + 1 < line.Count; k++)
                        {
                            if (HavenWorldPlan.Intersect(way[i], way[i + 1], line[k], line[k + 1], out Vector2 at))
                            {
                                HavenWorldMap.WaterCrossing over = map.WaterCrossings.Where(crossing => crossing.River == r).OrderBy(crossing => Vector2.Distance(crossing.At, at)).First();
                                Assert.Less(Vector2.Distance(over.At, at), over.Kind == HavenWorldMap.CrossingKind.Bridge ? 1f : 4f, $"seed {seed}: a way over {map.Rivers[r].Name} at {at}, its {over.Kind} at {over.At}");
                                met++;
                            }
                        }
                    }
                }
            }
        }

        Assert.Greater(met, 2, "ways cross the rivers");
    }

    [Test]
    public void AWayPastALake_IsBentRoundIt_AndOneEndingInIt_Ends()
    {
        // A round lake, 20 m from middle to shore, and one with an arm 8 m wide running east.
        HavenWorldMap.Lake Shored(params Vector2[] shore)
        {
            var lake = new HavenWorldMap.Lake { Radius = shore.Max(point => point.magnitude) };
            lake.Shore.AddRange(shore);
            return lake;
        }

        HavenWorldMap.Lake round = Shored(Enumerable.Range(0, 48).Select(i => new Vector2(Mathf.Cos(i * Mathf.PI / 24f), Mathf.Sin(i * Mathf.PI / 24f)) * 20f).ToArray());
        HavenWorldMap.Lake arm = Shored(new Vector2(-15f, -15f), new Vector2(0f, -15f), new Vector2(0f, -4f), new Vector2(30f, -4f), new Vector2(30f, 4f), new Vector2(0f, 4f), new Vector2(0f, 15f), new Vector2(-15f, 15f));
        var past = new List<Vector2> { new Vector2(-60f, 12f), new Vector2(-20f, 12f), new Vector2(20f, 12f), new Vector2(60f, 12f) };
        HavenWorldMap.KeepOff(past, round, 4f);
        Assert.Greater(Along(past, 0.5f).Min(round.Edge), 3f, "round the lake, between its points too");
        Assert.AreEqual(new Vector2(-60f, 12f), past[0]);
        Assert.AreEqual(new Vector2(60f, 12f), past[past.Count - 1]);

        // These never ended: an end in the water, and one just across the arm, pushed back to where the way came from.
        foreach ((HavenWorldMap.Lake lake, Vector2 end) in new[] { (round, new Vector2(0f, 16f)), (round, new Vector2(0f, 2f)), (arm, new Vector2(20f, 7f)), (arm, new Vector2(20f, 0f)) })
        {
            var into = new List<Vector2> { new Vector2(20f, -40f), new Vector2(20f, -12f), end };
            HavenWorldMap.KeepOff(into, lake, 4f);
            Assert.AreEqual(end, into[into.Count - 1], "its end stays");
            Assert.Less(into.Count, 40, $"a way to {end} is no endless one");
        }
    }

    [Test]
    public void ASeed_GivesTheSameWater()
    {
        HavenWorldMapRecipe recipe = Recipe();
        HavenWorldMap first = Make(recipe, 78), second = Make(recipe, 78), other = Make(recipe, 79);
        CollectionAssert.AreEqual(first.Rivers.SelectMany(river => river.Line).ToList(), second.Rivers.SelectMany(river => river.Line).ToList());
        CollectionAssert.AreEqual(first.Rivers.SelectMany(river => river.Depths).ToList(), second.Rivers.SelectMany(river => river.Depths).ToList());
        CollectionAssert.AreEqual(first.Lakes.SelectMany(lake => lake.Shore).ToList(), second.Lakes.SelectMany(lake => lake.Shore).ToList());
        CollectionAssert.AreNotEqual(first.Rivers.SelectMany(river => river.Line).ToList(), other.Rivers.SelectMany(river => river.Line).ToList());
    }

    [Test]
    public void AStopWaterCannotReach_IsReported_NotMovedAway()
    {
        HavenWorldMapRecipe recipe = Recipe();
        recipe.rivers[0].stops[0].at = new Vector2(9000f, 250f);
        HavenWorldMap map = Make(recipe, 77);
        Assert.IsTrue(map.WaterProblems.Any(problem => problem.Contains("near its stop at (9000")), string.Join("; ", map.WaterProblems));
        Assert.AreEqual(1, map.Rivers.Count(river => !river.Stream), "the river still runs between its other stops");
    }

    // Points along a line, some metres apart.
    private static IEnumerable<Vector2> Along(List<Vector2> line, float apart)
    {
        for (int i = 0; i + 1 < line.Count; i++)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(line[i], line[i + 1]) / apart));
            for (int s = 0; s <= steps; s++)
            {
                yield return Vector2.Lerp(line[i], line[i + 1], s / (float)steps);
            }
        }
    }

    // A river's depth some metres down its line from the point of it nearest another, between its knots as the World Builder has it.
    private static float DepthAt(HavenWorldMap.River river, Vector2 point, float off)
    {
        float along = 0f, nearest = float.MaxValue, at = 0f;
        for (int k = 0; k + 1 < river.Line.Count; k++)
        {
            Vector2 a = river.Line[k], step = river.Line[k + 1] - a;
            float t = Mathf.Clamp01(Vector2.Dot(point - a, step) / step.sqrMagnitude), distance = Vector2.Distance(a + step * t, point);
            if (distance < nearest)
            {
                nearest = distance;
                at = along + step.magnitude * t;
            }

            along += step.magnitude;
        }

        at = Mathf.Clamp(at + off, 0f, along);
        for (int k = 0; k + 1 < river.Line.Count; k++)
        {
            float length = Vector2.Distance(river.Line[k], river.Line[k + 1]);
            if (at <= length || k + 2 == river.Line.Count)
            {
                return river.Depth * Mathf.Lerp(river.Depths[k], river.Depths[k + 1], at / length);
            }

            at -= length;
        }

        return river.Depth;
    }

    [Test]
    public void ATileWithWater_CountsItsGrounds()
    {
        HavenWorldMapRecipe recipe = Recipe();
        recipe.riverBed = new TerrainLayer { name = "Bed" };
        recipe.riverBank = new TerrainLayer { name = "Bank" };
        made.Add(recipe.riverBed);
        made.Add(recipe.riverBank);
        HavenWorldMap map = Make(recipe, 77);
        CollectionAssert.Contains(map.TileReports.Single(tile => tile.Tile == new Vector2Int(2, 0)).Layers, recipe.riverBed);
        CollectionAssert.Contains(map.TileReports.Single(tile => tile.Tile == new Vector2Int(2, 0)).Layers, recipe.riverBank);
        CollectionAssert.DoesNotContain(map.TileReports.Single(tile => tile.Tile == new Vector2Int(0, 0)).Layers, recipe.riverBed, "no water on home's tile");
    }

    [Test]
    public void TheRealWorldsRiver_RunsIntoTheHavensLake_AndEveryLandIsStillWalkedTo()
    {
        var recipe = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RealRecipe);
        HavenWorldPlan haven = HavenWorldPlan.Make(recipe.haven);
        HavenWorldMap map = HavenWorldMap.Make(recipe, haven);
        CollectionAssert.IsEmpty(map.WaterProblems);
        HavenWorldMap.River last = map.Rivers.Single(river => river.IntoHaven && haven.Lake.Edge(river.Line[river.Line.Count - 1]) < 0f);
        Assert.AreEqual(haven.Lake.Level, last.Levels[last.Levels.Count - 1], 0.05f, "at the lake's level");
        foreach (HavenWorldMap.LandReport land in map.LandReports)
        {
            Assert.AreEqual(0f, land.DrownedMetres, $"ways of {map.LandName(land.Land)} through deep water");
            Assert.Greater(land.ReachableShare, 0.97f, $"{map.LandName(land.Land)} is walked to");
            Assert.IsTrue(land.Land == map.HomeLand || map.OfTheHaven(land.Land) || land.Lakes > 0 && land.RiverMetres > 300f, $"{map.LandName(land.Land)} has its water");
        }

        // Today's rivers of the Haven that rise past the kept ground run on from a new upper course, into the knot it is kept from.
        foreach (WorldRiver joined in recipe.rivers.Where(river => river.havenRiver > 0))
        {
            int own = joined.havenRiver - 1;
            HavenWorldMap.River upper = map.Rivers.Single(river => river.Name == joined.name && river.IntoHaven);
            Vector2 mouth = upper.Line[upper.Line.Count - 1], knot = haven.Rivers[own][map.KeptFrom(own)];
            Assert.Less(Vector2.Distance(mouth, knot), 1f, $"{joined.name} ends where today's river {own + 1} is kept from");
            Assert.AreEqual(haven.RiverLevel(own, map.KeptFrom(own)) - HavenWorldGenerator.RiverBelow, upper.Levels[upper.Levels.Count - 1], 0.05f, $"{joined.name} comes in at its level");
            Assert.Greater(map.KeepWeight(knot), 0.49f, $"{joined.name} joins it on kept ground");
            for (int k = 1; k < upper.Levels.Count; k++)
            {
                Assert.LessOrEqual(upper.Levels[k], upper.Levels[k - 1], $"{joined.name} never climbs");
            }
        }
    }
}
