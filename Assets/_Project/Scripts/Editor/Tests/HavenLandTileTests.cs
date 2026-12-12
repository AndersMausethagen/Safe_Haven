using System.Collections.Generic;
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

        // Every ground layer is displaced (up to the shader's sixteen), the road's too: else the road lies flat on the tile and
        // displaced on the Haven, a step at the seam.
        var masks = tile.materialTemplate.GetTexture("_DisplacementMasks") as Texture2DArray;
        Assert.IsNotNull(masks, "the tile's ground is displaced");
        Assert.AreEqual(Mathf.Min(16, tile.terrainData.terrainLayers.Length), masks.depth, "a height map for every ground layer");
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
        var colour = tile.GetComponent<GrassTerrainColour>();
        Assert.IsNotNull(colour, "its grass takes its own ground's colour");
        StringAssert.StartsWith(folder, AssetDatabase.GetAssetPath(colour.ColourMap));

        // It remembers its own felled trees and planted saplings, under an id that is the same the next time it is made.
        Assert.IsNotNull(tile.GetComponent<TerrainTreeMemory>());
        Assert.IsNotNull(tile.GetComponent<PlantedTrees>());
        Assert.AreEqual(HavenLandTile.SaveId(tile.name), tile.GetComponent<SaveableEntity>().Id);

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

        // The layer is the wall's alone (an unnamed layer can still be in use: the player's Starter Assets prefabs stand on layer 8),
        // and it stops the player and the beasts.
        string onLayer = $"m_Layer: {layer}";
        string[] prefabsOnLayer = System.IO.Directory.EnumerateFiles(Application.dataPath, "*.prefab", System.IO.SearchOption.AllDirectories)
            .Where(path => System.IO.File.ReadLines(path).Any(line => line.Trim() == onLayer)).ToArray();
        CollectionAssert.IsEmpty(prefabsOnLayer, "no prefab stands on the World Edge layer");
        var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Characters/PlayerArmature.prefab");
        Assert.IsNotNull(player, "the player's prefab");
        Assert.IsFalse(Physics.GetIgnoreLayerCollision(layer, player.layer), "the wall stops the player");
        Assert.IsFalse(Physics.GetIgnoreLayerCollision(layer, 0), "the wall stops horses and beasts (Default)");

        // The player is stopped: from the playable side to the deep forest, a walk at knee height meets the wall, all along the main
        // run, in the thicket, and across the ends' segments, which turn down to the edge.
        Physics.SyncTransforms();
        TerrainData data = tile.terrainData;
        LandTileWall.Line line = LandTileWall.For(recipe, new Vector2(tile.GetPosition().x, edge), data.size.x);
        for (float x = 145f; x <= 255f; x += 10f)
        {
            var start = new Vector3(x, Ground(x, edge + 60f) + 1f, edge + 60f);
            Assert.IsTrue(Physics.Raycast(start, Vector3.back, out RaycastHit hit, 59f, 1 << layer), $"no wall between the playable side and the deep forest at x {x}");
            Assert.Greater(hit.point.z, edge + 20f, "the wall stands near its inset, not at the edge");
            Assert.Greater(hit.point.z, line.WallZ(x) + 1f, "the stop stands in the thicket, on the playable side of the wall line");
        }

        List<Vector2> stop = line.StopPoints();
        foreach ((Vector2 low, Vector2 high, string end) in new[] { (stop[0], stop[1], "west"), (stop[stop.Count - 1], stop[stop.Count - 2], "east") })
        {
            // Across the end's segment, from 3 m out on the playable side at the ground's height there.
            Vector2 up = (high - low).normalized, outwards = end == "west" ? new Vector2(-up.y, up.x) : new Vector2(up.y, -up.x);
            for (float s = 2f; s < Vector2.Distance(low, high) - 2f; s += 4f)
            {
                Vector2 from = low + up * s + outwards * 3f;
                var start = new Vector3(from.x, Ground(from.x, from.y) + 1f, from.y);
                Assert.IsTrue(Physics.Raycast(start, new Vector3(-outwards.x, 0f, -outwards.y), 6f, 1 << layer),
                    $"no wall across the {end} end's segment {s:0} m from the edge (from {start})");
            }
        }

        // Each box reaches under the lowest ground along it and well over the highest.
        foreach (BoxCollider box in boxes)
        {
            Transform placed = box.transform;
            float bottom = placed.position.y - box.size.y * 0.5f, top = placed.position.y + box.size.y * 0.5f;
            float half = box.size.z * 0.5f - LandTileWall.WallThickness;
            for (float s = -half; s <= half; s += 0.5f)
            {
                Vector3 p = placed.position + placed.forward * s;
                float ground = Ground(p.x, Mathf.Max(edge + 0.01f, p.z));
                Assert.LessOrEqual(bottom, ground - 1.5f, $"{box.name} leaves a gap under it at {p}");
                Assert.GreaterOrEqual(top, ground + 20f, $"{box.name} can be walked over at {p}");
            }
        }

        // Every agent is stopped: baked, the NavMesh has nothing past the stop, and runs right up to it (nothing that follows the
        // player there is kept out of reach).
        int notWalkable = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");
        var volumes = wall.GetComponentsInChildren<Unity.AI.Navigation.NavMeshModifierVolume>();
        Assert.IsTrue(volumes.All(v => v.area == notWalkable));
        bool Covered(float x, float z) => volumes.Any(v =>
            new Bounds(v.transform.TransformPoint(v.center), v.size).Contains(new Vector3(x, Ground(x, z), z)));
        Assert.IsTrue(Covered(200f, edge - 20f), "the skirt past the edge is not walkable");
        float StopZ(float x)
        {
            for (int i = 1; i < stop.Count; i++)
            {
                if (x >= stop[i - 1].x && x <= stop[i].x)
                {
                    return Mathf.Lerp(stop[i - 1].y, stop[i].y, Mathf.InverseLerp(stop[i - 1].x, stop[i].x, x));
                }
            }

            return edge;
        }

        var bake = new GameObject("__Wall NavMesh");
        var surface = bake.AddComponent<Unity.AI.Navigation.NavMeshSurface>();
        try
        {
            surface.collectObjects = Unity.AI.Navigation.CollectObjects.Volume;
            surface.center = new Vector3(200f, Bottom + Height * 0.5f, edge + 45f);
            surface.size = new Vector3(220f, Height + 40f, 110f);
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            UnityEngine.AI.NavMeshTriangulation triangles = UnityEngine.AI.NavMesh.CalculateTriangulation();
            Assert.Greater(triangles.indices.Length, 300, "the NavMesh is baked");
            int past = 0;
            for (int i = 0; i < triangles.indices.Length; i += 3)
            {
                Vector3 c = (triangles.vertices[triangles.indices[i]] + triangles.vertices[triangles.indices[i + 1]] + triangles.vertices[triangles.indices[i + 2]]) / 3f;
                var at = new Vector2(c.x, c.z);
                past += line.Deep(at) || (at.y >= edge && line.Distance(at) < line.StopDepth - 2f) ? 1 : 0;
            }

            Assert.AreEqual(0, past, "no NavMesh past the stop: the thicket behind it and the deep forest");
            for (float x = 150f; x <= 250f; x += 10f)
            {
                var near = new Vector3(x, Ground(x, StopZ(x) + 2f), StopZ(x) + 2f);
                Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(near, out _, 1f, UnityEngine.AI.NavMesh.AllAreas),
                    $"the NavMesh runs up to the stop at x {x}");
            }
        }
        finally
        {
            Object.DestroyImmediate(surface.navMeshData);
            Object.DestroyImmediate(bake);
        }

        // The deep forest is dense, and the thicket's trunks lie along the wall: each log prefab's own long axis, turned as the
        // terrain turns a tree.
        Vector2 Place(TreeInstance tree) => new Vector2(tile.GetPosition().x + tree.position.x * data.size.x, edge + tree.position.z * data.size.z);
        string Name(TreeInstance tree) => data.treePrototypes[tree.prototypeIndex].prefab.name;
        int deep = data.treeInstances.Count(tree => Place(tree).x > 150f && Place(tree).x < 250f && Place(tree).y < edge + 20f && Place(tree).y > edge + 2f);
        Assert.Greater(deep, 100f * 18f / (recipe.deepSpacing * recipe.deepSpacing) * 0.6f, "the deep forest's trees");
        var logs = data.treeInstances.Where(tree => Name(tree).Contains("Fallen") || Name(tree).Contains("Log"))
            .Where(tree => Place(tree).x > 150f && Place(tree).x < 250f && Place(tree).y > edge + 20f && Place(tree).y < edge + 45f).ToList();
        Assert.Greater(logs.Count, 10, "trunks lie in the thicket");
        var axes = new Dictionary<int, Vector3>();
        Vector3 LongAxis(int prototype)
        {
            if (!axes.TryGetValue(prototype, out Vector3 axis))
            {
                var shown = (GameObject)PrefabUtility.InstantiatePrefab(data.treePrototypes[prototype].prefab);
                shown.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Bounds bounds = shown.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((all, one) => { all.Encapsulate(one); return all; });
                Object.DestroyImmediate(shown);
                axes[prototype] = axis = bounds.size.x >= bounds.size.z ? Vector3.right : Vector3.forward;
            }

            return axis;
        }

        Vector2 WallAlong(float x)
        {
            for (int i = 1; i < line.Points.Count; i++)
            {
                if (x <= line.Points[i].x)
                {
                    return (line.Points[i] - line.Points[i - 1]).normalized;
                }
            }

            return Vector2.right;
        }

        int along = logs.Count(tree =>
        {
            Vector3 axis = Quaternion.AngleAxis(tree.rotation * Mathf.Rad2Deg, Vector3.up) * LongAxis(tree.prototypeIndex);
            Vector2 wallAlong = WallAlong(Place(tree).x);
            return Mathf.Abs(axis.x * wallAlong.x + axis.z * wallAlong.y) > 0.7f;
        });
        Assert.Greater(along, logs.Count * 0.7f, $"the thicket's trunks lie along the wall ({along} of {logs.Count})");

        // The road keeps out of the wall's bands.
        foreach (var road in GameObject.Find(HavenLandTile.FeaturesName(recipe.tile)).GetComponentsInChildren<UnityEngine.Splines.SplineContainer>())
        {
            foreach (var knot in road.Spline)
            {
                Vector3 at = road.transform.TransformPoint(knot.Position);
                Assert.IsFalse(line.Bands(new Vector2(at.x, at.z), 0f), $"{road.name} enters the forest wall's bands at {at}");
            }
        }

        // The skirt: the horizon only, along the stretch, tucked under the tile's edge so the seam never opens.
        Terrain skirt = Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include).SingleOrDefault(t => t.name.EndsWith(" Skirt"));
        Assert.IsNotNull(skirt, report);
        Assert.IsTrue(WorldBuilder.NotGround(skirt), "the World Builder never takes the skirt for ground");
        Assert.IsNull(skirt.GetComponent<TerrainCollider>(), "nothing walks or lands on the skirt");
        Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, skirt.shadowCastingMode);
        Assert.IsTrue(skirt.GetComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild);
        Assert.AreEqual((StaticEditorFlags)0, GameObjectUtility.GetStaticEditorFlags(skirt.gameObject) & StaticEditorFlags.ContributeGI, "out of light bakes");
        Assert.AreEqual(1, skirt.terrainData.terrainLayers.Length, "the skirt is painted with the litter alone (a 1024² height map a layer)");
        Assert.AreEqual(line.From, skirt.GetPosition().x, 0.01f, "the skirt starts at the stretch's west end (past it the edge is open)");
        Assert.AreEqual(line.To, skirt.GetPosition().x + skirt.terrainData.size.x, 0.01f, "and ends at its east end");
        float SkirtAt(float x, float z) => skirt.SampleHeight(new Vector3(x, 0f, z)) + skirt.GetPosition().y;
        for (float x = line.From + 0.5f; x < line.To; x += 1f)
        {
            foreach (float into in new[] { 0.05f, 1f, 3f, 5f })
            {
                Assert.LessOrEqual(SkirtAt(x, edge + into), Ground(x, edge + into) + 0.01f, $"the skirt rises through the tile's ground at x {x:0}, {into} m in");
            }

            Assert.Greater(SkirtAt(x, edge - 0.05f), Ground(x, edge + 0.05f) - 3f, $"the skirt drops away under the tile's edge at x {x:0}");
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
