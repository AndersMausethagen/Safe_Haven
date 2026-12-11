using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// A land tile made beside a small stand-in Haven, in a scratch prototype folder: one height at the seam, the Haven's rim opened
/// where the two meet, the tile's own files in the prototype's folder (an overpass's shared underside and see-through materials
/// are the project's, made once), the Haven's tile still the main one, a ravine bridged by an overpass, a stretch of forest wall
/// that stops the player and agents, and nothing made outside a prototype.
/// </summary>
public sealed class HavenLandTileTests
{
    private const string Root = "Assets/_Project/Prototypes/__LandTileTest";
    private const float Size = 200f, Height = 150f, Bottom = -30f, Bench = 10f, RimTop = 38f;
    private const int Resolution = 129;

    private LandTileRecipe recipe;
    private string havenMistMap;
    private byte[] havenMistBytes;

    [SetUp]
    public void SetUp()
    {
        AssetDatabase.DeleteAsset(Root);
        if (!AssetDatabase.IsValidFolder("Assets/_Project/Prototypes"))
        {
            AssetDatabase.CreateFolder("Assets/_Project", "Prototypes");
        }

        AssetDatabase.CreateFolder("Assets/_Project/Prototypes", "__LandTileTest");
        TestScenes.StartClean();

        // A Haven tile over the portal: a bench at 10 m with the rim rising to 38 m over the Haven recipe's rim width.
        var havenRecipe = AssetDatabase.LoadAssetAtPath<HavenWorldRecipe>(HavenWorldGenerator.RecipePath);
        Assert.IsNotNull(havenRecipe, "the Haven's recipe gives the rim's width");
        float rimWidth = havenRecipe.rim.y;
        var data = new TerrainData { heightmapResolution = Resolution, alphamapResolution = 128 };
        data.SetDetailResolution(128, 16);
        data.size = new Vector3(Size, Height, Size);
        var heights = new float[Resolution, Resolution];
        for (int row = 0; row < Resolution; row++)
        {
            for (int column = 0; column < Resolution; column++)
            {
                float x = column / (Resolution - 1f) * Size;
                float rim = Mathf.SmoothStep(0f, 1f, (x - (Size - rimWidth)) / rimWidth);
                heights[row, column] = (Mathf.Lerp(Bench, RimTop, rim) - Bottom) / Height;
            }
        }

        data.SetHeights(0, 0, heights);
        data.terrainLayers = new[] { WorldLook.MossyForest.Rules("Dark Forest").Rules.First(rule => rule.layer != null).layer };
        AssetDatabase.CreateAsset(data, Root + "/Haven Ground.asset");
        GameObject haven = Terrain.CreateTerrainGameObject(data);
        haven.name = "Safe Haven Terrain";
        haven.transform.position = new Vector3(-Size * 0.5f, Bottom, -Size * 0.5f);
        // Not the defaults, so the tile's taking them from the Haven can be seen.
        var havenTerrain = haven.GetComponent<Terrain>();
        havenTerrain.allowAutoConnect = false;
        havenTerrain.groupingID = 7;
        var mist = haven.AddComponent<TerrainMist>();
        EditorSceneManager.SaveScene(haven.scene, Root + "/Prototype.unity");
        var pixels = new Color32[64 * 64];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color32((byte)(i % 64 * 4), (byte)(i / 64 * 4), 90, 255);
        }

        HavenWorldGenerator.WriteMistMap(mist, pixels, 64);
        havenMistMap = AssetDatabase.GetAssetPath(mist.AuthoredRegionMap);
        StringAssert.StartsWith(Root + "/", havenMistMap, "the stand-in's mist map lies in the scratch folder");
        havenMistBytes = System.IO.File.ReadAllBytes(havenMistMap);
        EditorSceneManager.SaveScene(haven.scene);

        recipe = ScriptableObject.CreateInstance<LandTileRecipe>();
        recipe.cellSpacing = 40f;
        recipe.levelScale = 120f;
        recipe.seamBlend = 30f;
        recipe.woods = null;
        // A road from the Haven's bench, over the seam, into the tile.
        recipe.roadFrom = new Vector2(60f, -10f);
        recipe.roadTo = new Vector2(260f, 30f);
        recipe.overpassAt = 0f; // the overpass has a test of its own
        recipe.wallLength = 0f; // and so has the forest wall
    }

    [TearDown]
    public void TearDown()
    {
        TestScenes.StartClean();
        Object.DestroyImmediate(recipe);
        AssetDatabase.DeleteAsset(Root);
    }

    [Test]
    public void AMadeTile_MeetsTheHavenAtOneHeight_AndLiesInThePrototype()
    {
        Terrain haven = HavenLandTile.HavenTile(EditorSceneManager.GetActiveScene());
        Assert.IsNotNull(haven, "the stand-in Haven is found over the portal");
        string report = HavenLandTile.Make(recipe);

        Terrain tile = Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include).Single(t => t.name == HavenLandTile.TileName(recipe.tile));
        Assert.AreEqual(new Vector3(Size * 0.5f, Bottom, -Size * 0.5f), tile.GetPosition(), report);
        Assert.AreEqual(haven.terrainData.size, tile.terrainData.size);
        Assert.AreEqual(haven.terrainData.heightmapResolution, tile.terrainData.heightmapResolution);

        // One height at the seam, the road's included.
        AssertOneSeam(haven, tile, "first make");
        StringAssert.Contains("road", report);
        Assert.IsNotNull(GameObject.Find(HavenLandTile.FeaturesName(recipe.tile)), "the road is built: " + report);

        // The rim is opened: the ground at the Haven's edge is the bench's, not the rim's top (away from the road, which may ramp
        // up the bench towards the tile's higher ground).
        var road = GameObject.Find(HavenLandTile.FeaturesName(recipe.tile)).GetComponentInChildren<UnityEngine.Splines.SplineContainer>();
        Assert.IsNotNull(road, "the road has a line: " + report);
        var line = road.Spline.Select(knot => (Vector3)road.transform.TransformPoint(knot.Position)).Select(p => new Vector2(p.x, p.z)).ToList();
        float[,] heights = haven.terrainData.GetHeights(0, 0, Resolution, Resolution);
        float highest = 0f;
        Vector2 where = default;
        int checkedCells = 0;
        for (int row = 0; row < Resolution; row++)
        {
            for (int column = Resolution / 2; column < Resolution; column++)
            {
                var point = new Vector2(-Size * 0.5f + column / (Resolution - 1f) * Size, -Size * 0.5f + row / (Resolution - 1f) * Size);
                if (DistanceToLine(point, line) < 15f)
                {
                    continue;
                }

                checkedCells++;
                float height = heights[row, column] * Height + Bottom;
                if (height > highest)
                {
                    highest = height;
                    where = point;
                }
            }
        }

        Assert.Greater(checkedCells, Resolution * Resolution / 4, "most of the rim lies away from the road");
        Assert.Less(highest, Bench + 0.5f, $"the Haven's rim still stands at the seam, at {where}: " + report);

        // The land climbs onto its benches away from the seam.
        float far = tile.SampleHeight(tile.GetPosition() + new Vector3(Size * 0.75f, 0f, Size * 0.5f)) + Bottom;
        Assert.GreaterOrEqual(far, recipe.baseLevel - 2f, "the tile's benches start at its base level");

        // Every file made lies in the prototype's folder, and the Haven keeps its own.
        string folder = Root + "/Lands/" + HavenLandTile.TileName(recipe.tile) + "/";
        StringAssert.StartsWith(folder, AssetDatabase.GetAssetPath(tile.terrainData));
        StringAssert.StartsWith(folder, AssetDatabase.GetAssetPath(tile.materialTemplate));
        var mist = tile.GetComponent<TerrainMist>();
        Assert.IsNotNull(mist, "the tile has the Haven's mist");
        StringAssert.StartsWith(folder, AssetDatabase.GetAssetPath(mist.AuthoredRegionMap), "the tile's mist has a map of its own");
        Assert.AreEqual(havenMistMap, AssetDatabase.GetAssetPath(haven.GetComponent<TerrainMist>().AuthoredRegionMap), "the Haven keeps its mist map");
        CollectionAssert.AreEqual(havenMistBytes, System.IO.File.ReadAllBytes(havenMistMap), "the Haven's mist map is read, never written");
        Assert.IsNull(tile.GetComponent<GrassTerrainColour>(), "one grass colour map at a time: the Haven keeps it");

        // The Haven's tile stays the scene's main terrain, and the two are neighbours.
        Assert.Less(haven.transform.GetSiblingIndex(), tile.transform.GetSiblingIndex());
        Assert.AreEqual(7, tile.groupingID);
        Assert.IsTrue(haven.allowAutoConnect && tile.allowAutoConnect);

        // A second make replaces the first, leaves the opened rim as it is, and still meets the Haven at one height.
        float[,] opened = haven.terrainData.GetHeights(0, 0, Resolution, Resolution);
        string again = HavenLandTile.Make(recipe);
        StringAssert.Contains("rim already open", again);
        Assert.AreEqual(1, Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include).Count(t => t.name == HavenLandTile.TileName(recipe.tile)));
        Assert.AreEqual(1, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Count(t => t.name == HavenLandTile.FeaturesName(recipe.tile)));
        Assert.AreEqual(1, AssetDatabase.FindAssets("t:TerrainData", new[] { folder.TrimEnd('/') }).Length);
        tile = Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include).Single(t => t.name == HavenLandTile.TileName(recipe.tile));
        AssertOneSeam(haven, tile, "second make");
        float[,] after = haven.terrainData.GetHeights(0, 0, Resolution, Resolution);
        for (int row = 0; row < Resolution; row++)
        {
            for (int column = Resolution / 2; column < Resolution; column++)
            {
                // Only the road (built again on the same line) may touch the opened ground.
                if (Mathf.Abs(after[row, column] - opened[row, column]) * Height > 0.6f)
                {
                    Assert.Fail($"the opened rim changed by {(after[row, column] - opened[row, column]) * Height:F2} m at row {row}, column {column}");
                }
            }
        }
    }

    [Test]
    public void ARavineCrossingTheRoad_IsBridgedByAnOverpass()
    {
        recipe.overpassAt = 0.5f;
        recipe.cellSpacing = 400f; // one bench over the small tile: no cliff line for the ravine to keep clear of
        recipe.ravineReach = 25f;
        recipe.ravineDepth = 6f;
        string report = HavenLandTile.Make(recipe);

        GameObject features = GameObject.Find(HavenLandTile.FeaturesName(recipe.tile));
        Assert.IsNotNull(features, report);
        Assert.AreEqual(1, features.GetComponentsInChildren<RavineFeature>().Length, "one ravine: " + report);
        OverpassFeature overpass = features.GetComponentInChildren<OverpassFeature>();
        Assert.IsNotNull(overpass, "the ravine has an overpass: " + report);
        Assert.AreEqual(2, features.GetComponentsInChildren<PathFeature>().Length, "the road stops at both banks: " + report);
        Terrain deck = overpass.GetComponentsInChildren<Terrain>().SingleOrDefault(OverpassDeck.Is);
        Assert.IsNotNull(deck, "the overpass has a deck: " + report);
        StringAssert.StartsWith(Root + "/Lands/" + HavenLandTile.TileName(recipe.tile) + "/", AssetDatabase.GetAssetPath(deck.terrainData),
            "the deck's data lies in the tile's folder, so a new make takes it away");

        // The ravine lies under the deck: the ground at its middle well below the line between its ends.
        var line = overpass.GetComponent<UnityEngine.Splines.SplineContainer>();
        Vector3 from = line.transform.TransformPoint(line.Spline[0].Position), to = line.transform.TransformPoint(line.Spline[line.Spline.Count - 1].Position);
        Vector3 middle = (from + to) * 0.5f;
        Terrain tile = Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include).Single(t => t.name == HavenLandTile.TileName(recipe.tile));
        float ground = tile.SampleHeight(middle) + tile.GetPosition().y;
        Assert.Less(ground, Mathf.Min(from.y, to.y) - 3f, $"the ground under the overpass's middle ({middle}): " + report);

        // The road stays out of the ravine: no knot of either part over it or down in it.
        Vector2 a = new Vector2(from.x, from.z), b = new Vector2(to.x, to.z);
        foreach (PathFeature road in features.GetComponentsInChildren<PathFeature>())
        {
            var spline = road.GetComponent<UnityEngine.Splines.SplineContainer>();
            foreach (UnityEngine.Splines.BezierKnot knot in spline.Spline)
            {
                Vector3 p = spline.transform.TransformPoint(knot.Position);
                var flat = new Vector2(p.x, p.z);
                float along = Vector2.Dot(flat - a, b - a) / (b - a).sqrMagnitude;
                float off = Vector2.Distance(flat, a + (b - a) * Mathf.Clamp01(along));
                Assert.IsFalse(along > 0.05f && along < 0.95f && off < 4f, $"a road knot at {p} lies over the ravine: " + report);
                if (off < 15f)
                {
                    // Near the deck a knot more than half the ravine's depth under its ends is on the ravine's floor (the road may
                    // still be ramping up from the Haven's bench by a metre or two).
                    float under = tile.SampleHeight(p) + tile.GetPosition().y;
                    Assert.Greater(under, Mathf.Min(from.y, to.y) - recipe.ravineDepth * 0.5f, $"a road knot at {p} lies down in the ravine: " + report);
                }
            }
        }

        AssertOneSeam(HavenLandTile.HavenTile(EditorSceneManager.GetActiveScene()), tile, "with an overpass");

        // A second make leaves one ravine, one overpass and one deck's data.
        HavenLandTile.Make(recipe);
        features = GameObject.Find(HavenLandTile.FeaturesName(recipe.tile));
        Assert.AreEqual(1, Object.FindObjectsByType<OverpassFeature>(FindObjectsInactive.Include).Length);
        Assert.AreEqual(1, Object.FindObjectsByType<RavineFeature>(FindObjectsInactive.Include).Length);
        string decks = Root + "/Lands/" + HavenLandTile.TileName(recipe.tile) + "/Overpasses";
        Assert.AreEqual(1, AssetDatabase.FindAssets("t:TerrainData", new[] { decks }).Length, "one deck's data after a second make");
    }

    [Test]
    public void AForestWall_StopsThePlayerAndAgents_AndClosesTheDeepForest()
    {
        recipe.cellSpacing = 400f; // one bench: open ground for the wall
        recipe.woods = AssetDatabase.LoadAssetAtPath<RaidMapDefinition>("Assets/_Project/Data/Raids/Maps/MistyWoods Map.asset");
        Assert.IsNotNull(recipe.woods, "the Misty Woods map gives the wall its trees");
        recipe.wallFrom = 120f;
        recipe.wallLength = 160f;
        recipe.wallInset = 30f;
        recipe.wallWander = 5f;
        recipe.thicketDepth = 6f;
        recipe.fringeDepth = 8f;
        recipe.deepSpacing = 4f;
        recipe.skirtDepth = 40f;
        string report = HavenLandTile.Make(recipe);
        StringAssert.Contains("forest wall", report);

        Terrain tile = Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include).Single(t => t.name == HavenLandTile.TileName(recipe.tile));
        float edge = tile.GetPosition().z;
        float Ground(float x, float z) => tile.SampleHeight(new Vector3(x, 0f, z)) + tile.GetPosition().y;
        GameObject wall = GameObject.Find(LandTileWall.WallName);
        Assert.IsNotNull(wall, report);
        int layer = LayerMask.NameToLayer(LandTileWall.LayerName);
        Assert.GreaterOrEqual(layer, 0, "the World Edge layer is named");
        BoxCollider[] boxes = wall.GetComponentsInChildren<BoxCollider>();
        Assert.Greater(boxes.Length, 10);
        Assert.IsTrue(boxes.All(box => box.gameObject.layer == layer), "every box of the wall is on the World Edge layer");

        // The player is stopped: from the playable side to the deep forest, a walk at knee height meets the wall, all along it.
        Physics.SyncTransforms();
        for (float x = 145f; x <= 255f; x += 10f) // the main run (the ends turn down to the edge over their last 20 m)
        {
            var start = new Vector3(x, Ground(x, edge + 60f) + 1f, edge + 60f);
            Assert.IsTrue(Physics.Raycast(start, Vector3.back, out RaycastHit hit, 59f, 1 << layer), $"no wall between the playable side and the deep forest at x {x}");
            Assert.Greater(hit.point.z, edge + 20f, "the wall stands near its inset, not at the edge");
        }

        // Agents are stopped: the deep forest and the thicket lie in Not-Walkable volumes, the fringe beyond does not.
        int notWalkable = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");
        var volumes = wall.GetComponentsInChildren<Unity.AI.Navigation.NavMeshModifierVolume>();
        Assert.IsTrue(volumes.All(v => v.area == notWalkable));
        bool Covered(float x, float z) => volumes.Any(v =>
            new Bounds(v.transform.TransformPoint(v.center), v.size).Contains(new Vector3(x, Ground(x, z), z)));
        Assert.IsTrue(Covered(200f, edge + 5f), "the deep forest is not walkable");
        Assert.IsTrue(Covered(200f, edge - 20f), "nor the skirt past the edge");
        float line = Mathf.Max(edge + 25f, LineZ(boxes, 200f));
        Assert.IsTrue(Covered(200f, line + 3f), "nor the thicket");
        Assert.IsFalse(Covered(200f, line + recipe.thicketDepth + 6f), "the fringe past the thicket is walkable");

        // The deep forest is dense, and the thicket's trunks lie along the wall.
        TerrainData data = tile.terrainData;
        Vector2 Place(TreeInstance tree) => new Vector2(tile.GetPosition().x + tree.position.x * data.size.x, edge + tree.position.z * data.size.z);
        string Name(TreeInstance tree) => data.treePrototypes[tree.prototypeIndex].prefab.name;
        int deep = data.treeInstances.Count(tree => Place(tree).x > 150f && Place(tree).x < 250f && Place(tree).y < edge + 20f && Place(tree).y > edge + 2f);
        Assert.Greater(deep, 100f * 18f / (recipe.deepSpacing * recipe.deepSpacing) * 0.6f, "the deep forest's trees");
        var logs = data.treeInstances.Where(tree => Name(tree).Contains("Fallen") || Name(tree).Contains("Log"))
            .Where(tree => Place(tree).x > 150f && Place(tree).x < 250f && Place(tree).y > edge + 20f && Place(tree).y < edge + 45f).ToList();
        Assert.Greater(logs.Count, 10, "trunks lie in the thicket");
        int along = logs.Count(tree => Mathf.Abs(Mathf.Cos(tree.rotation)) > 0.7f); // a log's own x turned to (cos, -sin): along the wall
        Assert.Greater(along, logs.Count * 0.7f, $"the thicket's trunks lie along the wall ({along} of {logs.Count})");

        // The skirt: the horizon only, meeting the tile's edge.
        Terrain skirt = Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include).SingleOrDefault(t => t.name.EndsWith(" Skirt"));
        Assert.IsNotNull(skirt, report);
        Assert.IsNull(skirt.GetComponent<TerrainCollider>(), "nothing walks or lands on the skirt");
        Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, skirt.shadowCastingMode);
        Assert.IsTrue(skirt.GetComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild);
        for (float x = 130f; x <= 270f; x += 35f)
        {
            float skirtEdge = skirt.SampleHeight(new Vector3(x, 0f, edge - 0.01f)) + skirt.GetPosition().y;
            Assert.AreEqual(Ground(x, edge + 0.01f), skirtEdge, 0.3f, $"the skirt meets the tile's edge at x {x}");
        }

        // The mist is thick in the deep forest.
        Texture2D mist = tile.GetComponent<TerrainMist>().AuthoredRegionMap;
        string path = AssetDatabase.GetAssetPath(mist);
        var readable = new Texture2D(2, 2);
        readable.LoadImage(System.IO.File.ReadAllBytes(path));
        float deepMist = readable.GetPixelBilinear((200f - tile.GetPosition().x) / data.size.x, 5f / data.size.z).r;
        Object.DestroyImmediate(readable);
        Assert.GreaterOrEqual(deepMist, 0.68f, "the mist in the deep forest");

        AssertOneSeam(HavenLandTile.HavenTile(EditorSceneManager.GetActiveScene()), tile, "with a forest wall");
    }

    // The wall line's z near x: the middle of the box nearest x.
    private static float LineZ(BoxCollider[] boxes, float x) => boxes.OrderBy(box => Mathf.Abs(box.bounds.center.x - x)).First().bounds.center.z;

    [Test]
    public void ATileWithNoHavenToItsWest_IsRefused_AndNothingIsMade()
    {
        recipe.tile = new Vector2Int(2, 0);
        Assert.Throws<System.ArgumentException>(() => HavenLandTile.Make(recipe));
        Assert.AreEqual(1, Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include).Length);
        Assert.IsFalse(AssetDatabase.IsValidFolder(Root + "/Lands"), "no folder is made for a refused tile");
    }

    private static float DistanceToLine(Vector2 point, System.Collections.Generic.IList<Vector2> line)
    {
        float nearest = float.MaxValue;
        for (int i = 1; i < line.Count; i++)
        {
            Vector2 a = line[i - 1], ab = line[i] - a;
            float along = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
            nearest = Mathf.Min(nearest, Vector2.Distance(point, a + ab * along));
        }

        return nearest;
    }

    private static void AssertOneSeam(Terrain haven, Terrain tile, string when)
    {
        float[,] east = haven.terrainData.GetHeights(Resolution - 1, 0, 1, Resolution), west = tile.terrainData.GetHeights(0, 0, 1, Resolution);
        for (int row = 0; row < Resolution; row++)
        {
            Assert.AreEqual(east[row, 0] * Height, west[row, 0] * Height, 1e-3f, $"{when}: seam row {row}");
        }
    }

    [Test]
    public void OutsideAPrototype_NothingIsMade()
    {
        TestScenes.StartClean();
        Terrain.CreateTerrainGameObject(new TerrainData { size = new Vector3(Size, Height, Size) }).transform.position = new Vector3(-Size * 0.5f, Bottom, -Size * 0.5f);
        Assert.IsNotNull(HavenLandTile.Refusal());
        Assert.Throws<System.InvalidOperationException>(() => HavenLandTile.Make(recipe));
        Assert.AreEqual(1, Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include).Length);
    }
}
