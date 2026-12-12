using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The world's tiles (HavenWorldTiles, Docs/HavenWorldMapPlan_2026-12-11.md step 3.1): the ground meets the Haven tile's edge with no
/// step, eases into the map's benches and is one ground where two new tiles meet; below a Haven edge high above the benches the
/// ground falls as a flank no steeper than the seam's slope, not a wall; a rim answers with its nearest edge's value, and a
/// corner's beyond a corner; a river laid as a feature keeps its width and depth at each of its knots (a ford is shallow), and its
/// water lies to its lower bank, or at the plan's level where no terrain lies; a land's paint share is whole inside it, softened at its edge and nothing past the blur; and on the real
/// recipe, a tile paints only the layers the planner counted for it (its holder's own, a neighbour's border grounds, every tile's rock).
/// </summary>
public class HavenWorldTilesTests
{
    private const string RealRecipe = "Assets/_Project/Data/World/Lands/Haven World Map.asset";
    private static readonly Color32 HomeKey = new Color32(150, 196, 96, 255), WoodsKey = new Color32(52, 112, 78, 255);
    private readonly List<Object> made = new List<Object>();

    [TearDown]
    public void Clean()
    {
        foreach (Object thing in made)
        {
            if (thing != null && !AssetDatabase.Contains(thing))
            {
                Object.DestroyImmediate(thing);
            }
        }

        made.Clear();
    }

    // Three tiles in a row, 3 km by 1 km: home on the portal's tile, the woods east of it.
    private HavenWorldMap ThreeTiles()
    {
        var recipe = ScriptableObject.CreateInstance<HavenWorldMapRecipe>();
        recipe.tiles = new Vector2Int(3, 1);
        recipe.seed = 77;
        recipe.lands.Add(new WorldLand { name = "Home", key = HomeKey, ring = 0, firstLevel = 0, levels = 2 });
        recipe.lands.Add(new WorldLand { name = "Woods", key = WoodsKey, ring = 1, firstLevel = 3, levels = 3 });
        made.Add(recipe);
        int width = Mathf.RoundToInt(recipe.Bounds.width / 10f), height = Mathf.RoundToInt(recipe.Bounds.height / 10f);
        var pixels = new Color32[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = recipe.origin.x + (i % width + 0.5f) * 10f < 500f ? HomeKey : WoodsKey;
        }

        return HavenWorldMap.Make(recipe, pixels, width, height, null);
    }

    // The same three tiles, one land on one level with no roll: flat benches, so any slope is the seam's own.
    private HavenWorldMap FlatTiles()
    {
        var recipe = ScriptableObject.CreateInstance<HavenWorldMapRecipe>();
        recipe.tiles = new Vector2Int(3, 1);
        recipe.seed = 77;
        recipe.benchRoll = 0f;
        recipe.lands.Add(new WorldLand { name = "Home", key = HomeKey, ring = 0, firstLevel = 0, levels = 1 });
        made.Add(recipe);
        int width = Mathf.RoundToInt(recipe.Bounds.width / 10f), height = Mathf.RoundToInt(recipe.Bounds.height / 10f);
        var pixels = Enumerable.Repeat(HomeKey, width * height).ToArray();
        return HavenWorldMap.Make(recipe, pixels, width, height, null);
    }

    private static HavenWorldMap.River TestRiver(Vector2 from, params float[] levels)
    {
        var river = new HavenWorldMap.River { Name = "Test River", Depth = 1.3f };
        for (int k = 0; k < levels.Length; k++)
        {
            river.Line.Add(from + new Vector2(0f, k * 12f));
            river.Levels.Add(levels[k]);
            river.Widths.Add(4f + k);
            river.Depths.Add(k == 2 ? 0.2f : 1f);
        }

        return river;
    }

    [Test]
    public void ARiverLaidAsAFeature_KeepsItsWidthAndDepthAtEachKnot()
    {
        Assume.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        var go = new GameObject("Test River", typeof(UnityEngine.Splines.SplineContainer));
        made.Add(go);
        go.GetComponent<UnityEngine.Splines.SplineContainer>().Spline.Clear();
        var feature = go.AddComponent<RiverFeature>();
        HavenWorldMap.River river = TestRiver(Vector2.zero, 20f, 20f, 20f, 13f, 13f);
        HavenWorldTiles.ShapeRiver(feature, river, river.Levels);
        for (int k = 0; k < river.Line.Count; k++)
        {
            Assert.AreEqual(river.Widths[k], feature.Width * feature.WidthAtKnots[k], 0.001f, $"the width at knot {k}");
            Assert.AreEqual(river.Depths[k], feature.DepthAtKnots[k], 0.001f, $"the depth's share at knot {k}");
            Assert.AreEqual(river.Levels[k], feature.Spline[k].Position.y, 0.001f, $"the level at knot {k}");
        }
    }

    [Test]
    public void ARiversWater_LiesToItsLowerBank_AndAtThePlansLevelWhereNoTerrainLies()
    {
        Assume.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        HavenWorldMap map = ThreeTiles();
        // A tile that falls to the east, a rise of 0.1 in 1: 10 m up at the river's line, 0.6 m lower at its far bank.
        var data = new TerrainData { heightmapResolution = 33, size = new Vector3(200f, 40f, 200f) };
        made.Add(data);
        var heights = new float[33, 33];
        for (int y = 0; y < 33; y++)
        {
            for (int x = 0; x < 33; x++)
            {
                heights[y, x] = (20f - x * 6.25f * 0.1f) / 40f;
            }
        }

        data.SetHeights(0, 0, heights);
        GameObject ground = Terrain.CreateTerrainGameObject(data);
        made.Add(ground);
        var terrain = ground.GetComponent<Terrain>();
        HavenWorldMap.River river = TestRiver(new Vector2(100f, 150f), 30f, 29f, 28f, 27f, 8f, 7f, 6f);
        List<float> levels = HavenWorldTiles.LevelsOnGround(map, river, terrain);
        for (int k = 0; k < river.Line.Count; k++)
        {
            float bank = 10f - (river.Widths[k] * 0.5f + 3f) * 0.1f;
            if (terrain.terrainData.bounds.Contains(new Vector3(river.Line[k].x, 5f, river.Line[k].y)))
            {
                Assert.Less(levels[k], bank, $"knot {k}: under its lower bank");
                Assert.Greater(levels[k], bank - 1f, $"knot {k}: not in a gorge");
            }
            else
            {
                Assert.AreEqual(river.Levels[k], levels[k], 0.001f, $"knot {k}: no terrain there, so the plan's level");
            }
        }

        Assert.AreEqual(6f, levels[levels.Count - 1], 0.001f, "the last knots lie past the tile");

        // On a new tile (the Haven's is another) the plan's level holds where the ground has room for it, else the lower bank's; at a
        // fall only the ground under its middle counts.
        var home = new TerrainData { heightmapResolution = 33, size = new Vector3(200f, 40f, 200f) };
        made.Add(home);
        GameObject haven = Terrain.CreateTerrainGameObject(home);
        made.Add(haven);
        haven.transform.position = new Vector3(-5000f, 0f, 0f);
        river = TestRiver(new Vector2(100f, 120f), 30f, 30f, 9f, 9f);
        map.Falls.Add(river.Line[0]);
        levels = HavenWorldTiles.LevelsOnGround(map, river, haven.GetComponent<Terrain>());
        Assert.AreEqual(9.9f, levels[0], 0.02f, "at the fall");
        Assert.AreEqual(10f - (river.Widths[1] * 0.5f + 3f) * 0.1f - 0.1f, levels[1], 0.02f, "a little under the lower bank");
        Assert.AreEqual(9f, levels[2], 0.001f, "the plan's level");
    }

    [Test]
    public void TheWorldsGround_MeetsTheHavensEdge_EasesIntoTheBenches_AndIsOneGroundAtANewSeam()
    {
        HavenWorldMap map = ThreeTiles();
        // The Haven tile's edge, made up: about 60 m up, far above the benches beside it, so a seam without easing would be a cliff.
        const int resolution = 513;
        var edge = new float[resolution, resolution];
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                edge[y, x] = 60f + 4f * Mathf.Sin(y * 0.05f);
            }
        }

        var rim = new HavenWorldTiles.Rim(map.TileRect(Vector2Int.zero), edge);
        var seam = new HavenWorldTiles.Seam(map, rim);
        var data = new TerrainData { heightmapResolution = resolution };
        data.size = new Vector3(1000f, 150f, 1000f);
        made.Add(data);
        var first = new Vector3(500f, -30f, -500f);
        var second = new Vector3(1500f, -30f, -500f);
        float[,] near = HavenWorldTiles.Heights(map, seam, data, first, out int clampedNear);
        float[,] far = HavenWorldTiles.Heights(map, seam, data, second, out int clampedFar);
        Assert.AreEqual(0, clampedNear + clampedFar, "every height within the terrain's");
        float cell = 1000f / (resolution - 1);
        float Metres(float value) => value * data.size.y + first.y;
        float steepestBeside = 0f;
        for (int row = 0; row < resolution; row++)
        {
            float z = first.z + row * cell;
            Assert.AreEqual(rim.At(new Vector2(500f, z)), Metres(near[row, 0]), 0.001f, $"the Haven's edge at z {z}");
            steepestBeside = Mathf.Max(steepestBeside, Mathf.Abs(Metres(near[row, 1]) - Metres(near[row, 0])));
            Assert.AreEqual(near[row, resolution - 1], far[row, 0], $"one ground at the new tiles' seam, z {z}");
            float ease = seam.Ease.At(new Vector2(500f, z));
            Assert.That(ease, Is.InRange(HavenWorldTiles.SeamBlend, HavenWorldTiles.MostSeamEase), $"the ease's width at z {z}");
            for (int column = Mathf.CeilToInt(ease / cell); column < resolution; column += 37)
            {
                var point = new Vector2(first.x + column * cell, z);
                Assert.AreEqual(map.Height(point), Metres(near[row, column]), 0.001f, $"the benches' own ground past the easing at {point}");
            }
        }

        Assert.Less(steepestBeside, 0.5f, "no step beside the Haven's edge (the benches lie tens of metres below it)");
    }

    [Test]
    public void AHavenEdgeHighAboveTheBenches_MeetsThemByAFlank_NoSteeperThanTheSeamSlope()
    {
        HavenWorldMap map = FlatTiles();
        // The Haven's mountain at its edge: 70 m above flat benches, rising and falling a little along it.
        const int resolution = 257;
        var edge = new float[resolution, resolution];
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                edge[y, x] = 70f + 3f * Mathf.Sin(y * 0.1f);
            }
        }

        var seam = new HavenWorldTiles.Seam(map, new HavenWorldTiles.Rim(map.TileRect(Vector2Int.zero), edge));
        float Ground(float x, float z) => HavenWorldTiles.WorldHeight(map, seam, new Vector2(x, z));
        float Bench(float x, float z) => map.Height(new Vector2(x, z));
        float steepest = 0f, benchSteepest = 0f;
        for (float z = -400f; z <= 400f; z += 4f)
        {
            Assert.AreEqual(seam.Edge.At(new Vector2(500f, z)), Ground(500f, z), 0.001f, $"the Haven's edge at z {z}");
            Assert.AreEqual(Bench(500f + HavenWorldTiles.MostSeamEase, z), Ground(500f + HavenWorldTiles.MostSeamEase, z), 0.001f,
                $"the benches past the widest ease at z {z}");
            for (float x = 501f; x <= 500f + HavenWorldTiles.MostSeamEase; x += 2f)
            {
                float across = (Ground(x + 1f, z) - Ground(x - 1f, z)) / 2f, along = (Ground(x, z + 1f) - Ground(x, z - 1f)) / 2f;
                steepest = Mathf.Max(steepest, Mathf.Sqrt(across * across + along * along));
                benchSteepest = Mathf.Max(benchSteepest, Mathf.Abs(Bench(x + 1f, z) - Bench(x - 1f, z)) / 2f);
            }
        }

        Assert.Less(benchSteepest, 0.05f, "the benches here are flat, so the slope measured is the seam's");
        float degrees = Mathf.Atan(steepest) * Mathf.Rad2Deg;
        Assert.LessOrEqual(degrees, HavenWorldTiles.SeamSlope + 1.5f,
            "the ground below a high Haven edge falls as a flank (a 60 m ease of 70 m was a wall of about 60 degrees)");
        Assert.Greater(degrees, HavenWorldTiles.SeamSlope - 6f, "and the flank is no wider than it must be");
    }

    [Test]
    public void ARim_GivesItsNearestEdgesValue_AndACornersBeyondIt()
    {
        var values = new float[3, 3];
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 3; x++)
            {
                values[y, x] = 10f * y + x;
            }
        }

        var rim = new HavenWorldTiles.Rim(new Rect(0f, 0f, 100f, 100f), values);
        Assert.AreEqual(12f, rim.At(new Vector2(150f, 50f)), 1e-4f, "east of it: the east edge");
        Assert.AreEqual(10f, rim.At(new Vector2(-10f, 50f)), 1e-4f, "west of it: the west edge");
        Assert.AreEqual(1f, rim.At(new Vector2(50f, -20f)), 1e-4f, "south of it: the south edge");
        Assert.AreEqual(22f, rim.At(new Vector2(150f, 150f)), 1e-4f, "beyond the north-east corner: the corner");
        Assert.AreEqual(17f, rim.At(new Vector2(130f, 75f)), 1e-4f, "between two samples: between their values");
        Assert.AreEqual(21f, rim.At(new Vector2(50f, 90f)), 1e-4f, "inside: the nearest edge");
        Assert.AreEqual(Mathf.Sqrt(50f * 50f * 2f), rim.Distance(new Vector2(150f, 150f)), 1e-3f);
        Assert.AreEqual(0f, rim.Distance(new Vector2(50f, 50f)));
    }

    [Test]
    public void ASpreadRim_HasOneValueAtACorner_WhateverItsTwoEdgesAsked()
    {
        // North asks for a wide ease, the other edges for none, as at the Haven's north-west corner: nothing lies west of the world.
        var rim = new HavenWorldTiles.Rim(new Rect(0f, 0f, 1000f, 1000f), new float[101, 101]);
        HavenWorldTiles.Rim spread = rim.Along((_, outward, __) => outward == Vector2.up ? 250f : outward == Vector2.down ? 120f : 60f, 80f);
        foreach (Vector2 beyond in new[] { new Vector2(0f, 1060f), new Vector2(1000f, 1060f), new Vector2(0f, -60f), new Vector2(1000f, -60f) })
        {
            float inward = beyond.x > 500f ? -1f : 1f;
            Assert.AreEqual(spread.At(beyond), spread.At(beyond + new Vector2(inward * 0.01f, 0f)), 0.05f, $"no step beside the corner at {beyond}");
            float step = Mathf.Abs(spread.At(beyond) - spread.At(beyond + new Vector2(inward * 10f, 0f)));
            Assert.Less(step, 15f, $"and it eases along the edge at {beyond}");
        }

        for (float t = 0f; t <= 1000f; t += 50f)
        {
            Assert.GreaterOrEqual(spread.At(new Vector2(t, 1001f)), 250f - 0.01f, $"north keeps at least its own at {t}");
            Assert.GreaterOrEqual(spread.At(new Vector2(t, -1f)), 120f - 0.01f, $"south keeps at least its own at {t}");
        }

        Assert.AreEqual(60f, spread.At(new Vector2(-1f, 500f)), 0.01f, "far from the wide edges the west keeps its own");
    }

    [Test]
    public void ALandsShare_IsWholeInside_SoftAtItsEdge_AndNothingPastTheBlur()
    {
        const int resolution = 64;
        var lands = new int[resolution * resolution];
        for (int i = 0; i < lands.Length; i++)
        {
            lands[i] = i % resolution < 32 ? 0 : 1;
        }

        float[] share = HavenWorldTiles.Share(lands, resolution, 1, 4, out RectInt within);
        int row = 10 * resolution;
        Assert.AreEqual(1f, share[row + 50], 1e-5f, "inside");
        Assert.AreEqual(0f, share[row + 20], 1e-5f, "past the blur");
        Assert.AreEqual(4f / 9f, share[row + 31], 1e-4f, "just outside its edge");
        Assert.AreEqual(5f / 9f, share[row + 32], 1e-4f, "just inside its edge");
        Assert.AreEqual(new RectInt(28, 0, 36, 64), within, "the cells it reaches");
        HavenWorldTiles.Share(lands, resolution, 2, 4, out RectInt none);
        Assert.AreEqual(0, none.width, "a land not on the tile reaches nothing");
    }

    private TerrainPaintRules Rules(params (TerrainLayer layer, Vector2 slope)[] grounds)
    {
        var rules = ScriptableObject.CreateInstance<TerrainPaintRules>();
        made.Add(rules);
        rules.Rules.Clear();
        rules.Rules.AddRange(grounds.Select(ground => new TerrainPaintRules.Rule
        {
            layer = ground.layer, strength = 1f, slope = ground.slope, softness = 1f, patchiness = 0f, patchSize = 8f,
        }));
        return rules;
    }

    // Three lands half and half and a quarter over a terrain whose east half is a cliff: the first has a rock of its own there.
    // The mix is the lands' shares of their own paint, whoever comes first: painted over each other, the first land's rock covered the
    // others' ground, and the last one painted always had the most, so two tiles that meet showed a line.
    [Test]
    public void LandsThatMeet_AreMixedByTheirShares_InWhateverOrderTheyCome()
    {
        var layers = Enumerable.Range(0, 4).Select(_ => new TerrainLayer()).ToArray();
        made.AddRange(layers);
        TerrainLayer moss = layers[0], rock = layers[1], grass = layers[2], snow = layers[3];
        float[,,] Painted(params int[] order)
        {
            var data = new TerrainData { heightmapResolution = 33, alphamapResolution = 32, baseMapResolution = 16 };
            made.Add(data);
            data.size = new Vector3(64f, 100f, 64f);
            var heights = new float[33, 33];
            for (int y = 0; y < 33; y++)
            {
                for (int x = 0; x < 33; x++)
                {
                    heights[y, x] = Mathf.Max(0, x - 16) * 0.06f;
                }
            }

            data.SetHeights(0, 0, heights);
            data.terrainLayers = layers;
            GameObject terrain = Terrain.CreateTerrainGameObject(data);
            made.Add(terrain);
            var flat = new Vector2(0f, 90f);
            HavenWorldTiles.LandPaint Land(float share, TerrainPaintRules rules) => new HavenWorldTiles.LandPaint
            {
                Within = new RectInt(0, 0, 32, 32), Share = _ => share,
                Sets = new List<(TerrainPaintRules, System.Func<Vector2, float>)> { (rules, null) },
            };
            var lands = new[] { Land(0.5f, Rules((moss, flat), (rock, new Vector2(40f, 90f)))), Land(0.5f, Rules((grass, flat))), Land(0.25f, Rules((snow, flat))) };
            HavenWorldTiles.PaintMixed(terrain.GetComponent<Terrain>(), new RectInt(0, 0, 32, 32), order.Select(i => lands[i]).ToList(), null);
            return data.GetAlphamaps(0, 0, 32, 32);
        }

        float[,,] one = Painted(0, 1, 2), other = Painted(2, 1, 0);
        foreach ((int x, float[] want, string where) in new[] { (5, new[] { 0.4f, 0f, 0.4f, 0.2f }, "level ground"), (26, new[] { 0f, 0.4f, 0.4f, 0.2f }, "the cliff") })
        {
            for (int l = 0; l < 4; l++)
            {
                Assert.AreEqual(want[l], one[10, x, l], 0.01f, $"{where}, ground {l}");
                Assert.AreEqual(want[l], other[10, x, l], 0.01f, $"{where}, ground {l}, the other way round");
            }
        }
    }

    [Test]
    public void OnTheRealRecipe_ATilePaintsOnlyTheLayersThePlannerCounted()
    {
        var recipe = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RealRecipe);
        Assert.NotNull(recipe, RealRecipe);
        var every = new HashSet<TerrainLayer>(recipe.everyTile.Where(layer => layer != null));
        int borders = 0;
        foreach (WorldLand land in recipe.lands)
        {
            var own = new HashSet<TerrainLayer>(HavenWorldMap.LayersOf(land).Concat(every));
            var border = new HashSet<TerrainLayer>(HavenWorldMap.BorderLayersOf(land).Concat(every));
            TerrainPaintRules main = HavenWorldTiles.MainRules(land, recipe), edge = HavenWorldTiles.BorderRules(land, recipe);
            made.Add(main);
            made.Add(edge);
            Assert.NotNull(main, $"{land.name} is painted where it holds a tile");
            Assert.IsTrue(main.Rules[0].strength >= 0.99f && main.Rules[0].slope.x <= 0f && main.Rules[0].slope.y >= 89f && main.Rules[0].patchiness <= 0.01f,
                $"{land.name} in full lies on a floor of its own: each land is painted by itself, so nothing else is under it");
            Assert.IsTrue(main.Rules.All(rule => own.Contains(rule.layer)), $"{land.name} in full: its own layers and every tile's");
            Assert.IsTrue(land.paint.Where(rules => rules != null).SelectMany(rules => rules.Rules).All(rule => rule.layer == null || own.Contains(rule.layer)),
                $"{land.name}'s other rules: its own layers");
            if (edge == null)
            {
                Assert.AreEqual(0, HavenWorldMap.BorderLayersOf(land).Count(), $"{land.name} has border grounds, so rules for them");
                continue;
            }

            borders++;
            Assert.IsTrue(edge.Rules.All(rule => border.Contains(rule.layer)), $"{land.name} at a border: only its border grounds " +
                $"({string.Join(", ", edge.Rules.Select(rule => rule.layer.name))})");
            TerrainPaintRules.Rule floor = edge.Rules[0];
            Assert.IsTrue(floor.strength >= 0.99f && floor.slope.x <= 0f && floor.slope.y >= 89f && floor.patchiness <= 0.01f,
                $"{land.name} at a border lies on a floor of its own, not on the holder's ground showing through");
        }

        Assert.GreaterOrEqual(borders, 3, "the meadows, the woods and the valley paint at their borders");
    }
}
