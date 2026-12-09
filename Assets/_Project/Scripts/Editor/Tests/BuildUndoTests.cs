using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>Ctrl+Z after a build: the ground, its paint and the World Builder's stash come back exactly as they were before
/// that build, and Ctrl+Y gives the build back. On a saved terrain (the builder records only saved assets), in the test
/// runner's own scene, far from anything.</summary>
public sealed class BuildUndoTests
{
    private const string Folder = "Assets/__WorldBuildUndoTest";
    private GameObject terrainObject, pathObject;
    private TerrainData data;
    private PathFeature path;

    [SetUp]
    public void SetUp()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        AssetDatabase.CreateFolder("Assets", "__WorldBuildUndoTest");
        data = new TerrainData { heightmapResolution = 65, alphamapResolution = 64 };
        data.size = new Vector3(64f, 50f, 64f);
        AssetDatabase.CreateAsset(data, Folder + "/Ground.asset");
        var grass = new TerrainLayer { name = "Grass" };
        var tread = new TerrainLayer { name = "Tread" };
        AssetDatabase.CreateAsset(grass, Folder + "/Grass.terrainlayer");
        AssetDatabase.CreateAsset(tread, Folder + "/Tread.terrainlayer");
        data.terrainLayers = new[] { grass, tread }; // all grass to begin with
        data.SetHeights(0, 0, Flat(65, 0.2f));

        terrainObject = Terrain.CreateTerrainGameObject(data);
        terrainObject.transform.position = new Vector3(8000f, 0f, 8000f);
        terrainObject.AddComponent<WorldTerrain>();

        pathObject = new GameObject("Undo Test Path", typeof(SplineContainer));
        path = pathObject.AddComponent<PathFeature>();
        var serialized = new SerializedObject(path);
        serialized.FindProperty("layer").objectReferenceValue = tread;
        serialized.FindProperty("sink").floatValue = 0.4f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Spline spline = pathObject.GetComponent<SplineContainer>().Spline;
        spline.Clear();
        foreach (float z in new[] { 8010f, 8032f, 8054f })
        {
            spline.Add(new BezierKnot(new float3(8032f, 10f, z)), TangentMode.Linear);
        }

        WorldBuilder.BuildNow(); // the first build: the terrain gets its stash and paint
        Assume.That(terrainObject.GetComponent<WorldTerrain>().Stash, Is.Not.Null, "built once");
    }

    [TearDown]
    public void TearDown()
    {
        // Only this test's undo steps go (never the user's history).
        if (data != null)
        {
            PaintUndoStep.Forget(data);
            foreach (Texture2D texture in data.alphamapTextures) Undo.ClearUndo(texture);
            Undo.ClearUndo(data);
        }

        if (terrainObject != null)
        {
            WorldTerrain world = terrainObject.GetComponent<WorldTerrain>();
            if (world.Stash != null) Undo.ClearUndo(world.Stash);
            Undo.ClearUndo(world);
            Undo.ClearUndo(terrainObject.transform);
            Object.DestroyImmediate(terrainObject);
        }

        if (pathObject != null)
        {
            Undo.ClearUndo(pathObject.GetComponent<SplineContainer>());
            Object.DestroyImmediate(pathObject);
        }

        AssetDatabase.DeleteAsset(Folder);
    }

    private static float[,] Flat(int resolution, float height)
    {
        var heights = new float[resolution, resolution];
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++) heights[y, x] = height;
        }

        return heights;
    }

    // How many values differ (a message that lists two whole maps helps nobody).
    private static int Differences(System.Array a, System.Array b)
    {
        int count = 0;
        var x = a.GetEnumerator();
        var y = b.GetEnumerator();
        while (x.MoveNext() && y.MoveNext())
        {
            if (!x.Current.Equals(y.Current)) count++;
        }

        return count;
    }

    private (float[,] Heights, float[,,] Paint, string Stash) Now() =>
        (data.GetHeights(0, 0, 65, 65), data.GetAlphamaps(0, 0, 64, 64),
         EditorJsonUtility.ToJson(terrainObject.GetComponent<WorldTerrain>().Stash));

    [Test]
    public void UndoingABuild_PutsTheGroundPaintAndStashBack_AndRedoGivesTheBuildBack()
    {
        var before = Now();
        Undo.IncrementCurrentGroup();
        Undo.RecordObject(pathObject.GetComponent<SplineContainer>(), "Move Knot");
        Spline spline = pathObject.GetComponent<SplineContainer>().Spline;
        BezierKnot knot = spline[1];
        knot.Position += new float3(8f, 0f, 0f); // the path bends 8 m east
        spline[1] = knot;
        EditorUtility.SetDirty(pathObject.GetComponent<SplineContainer>());
        Assert.AreEqual(1, WorldBuilder.BuildNow(), "the bent path is built");
        var built = Now();
        Assert.Greater(Differences(before.Heights, built.Heights), 0, "the build moved the ground");
        Assert.Greater(Differences(before.Paint, built.Paint), 0, "and the paint");
        Assert.AreNotEqual(before.Stash, built.Stash, "and what the stash keeps");

        Undo.PerformUndo(); // the build's own step
        var undone = Now();
        Assert.AreEqual(0, Differences(before.Heights, undone.Heights), "the ground as before the build");
        Assert.AreEqual(0, Differences(before.Paint, undone.Paint), "the paint as before the build");
        Assert.AreEqual(before.Stash, undone.Stash, "the stash as before the build");

        Undo.PerformRedo();
        var redone = Now();
        Assert.AreEqual(0, Differences(built.Heights, redone.Heights), "the build's ground back");
        Assert.AreEqual(0, Differences(built.Paint, redone.Paint), "the build's paint back");
        Assert.AreEqual(built.Stash, redone.Stash, "the build's stash back");
    }

    private void BendPath(float east)
    {
        Undo.IncrementCurrentGroup();
        Undo.RecordObject(pathObject.GetComponent<SplineContainer>(), "Move Knot");
        Spline spline = pathObject.GetComponent<SplineContainer>().Spline;
        BezierKnot knot = spline[1];
        knot.Position += new float3(east, 0f, 0f);
        spline[1] = knot;
        EditorUtility.SetDirty(pathObject.GetComponent<SplineContainer>());
    }

    private void AssertSame((float[,] Heights, float[,,] Paint, string Stash) expected, string when)
    {
        var now = Now();
        Assert.AreEqual(0, Differences(expected.Heights, now.Heights), "the ground " + when);
        Assert.AreEqual(0, Differences(expected.Paint, now.Paint), "the paint " + when);
        Assert.AreEqual(expected.Stash, now.Stash, "the stash " + when);
    }

    [Test]
    public void TwoBuildsUndoneInARow_GiveTheGroundBeforeBoth()
    {
        var start = Now();
        BendPath(8f);
        Assert.AreEqual(1, WorldBuilder.BuildNow());
        var first = Now();
        Assert.Greater(PaintUndoStep.KeptCount, 0, "the paint kept as a changed rectangle (what this test is about)");
        BendPath(-14f); // across the first bend's paint
        Assert.AreEqual(1, WorldBuilder.BuildNow());
        var second = Now();

        Undo.PerformUndo(); // the second build
        AssertSame(first, "after the first build");
        Undo.PerformUndo(); // the second bend
        Undo.PerformUndo(); // the first build
        AssertSame(start, "before both builds");

        Undo.PerformRedo();
        AssertSame(first, "the first build's, redone");
        Undo.PerformRedo();
        Undo.PerformRedo();
        AssertSame(second, "the second build's, redone");
    }

    [Test]
    public void UndoingABuildThatAddedAGroundLayer_PutsThePaintBack()
    {
        var start = Now();
        var mud = new TerrainLayer { name = "Mud" };
        AssetDatabase.CreateAsset(mud, Folder + "/Mud.terrainlayer");
        Undo.IncrementCurrentGroup();
        var serialized = new SerializedObject(path);
        serialized.FindProperty("layer").objectReferenceValue = mud; // a layer the terrain doesn't have yet
        serialized.ApplyModifiedProperties();
        Assert.AreEqual(1, WorldBuilder.BuildNow(), "the path built in mud");
        Assert.AreEqual(3, data.alphamapLayers, "the build added the layer");

        Undo.PerformUndo(); // the build
        Assert.AreEqual(2, data.alphamapLayers, "the layer gone again");
        AssertSame(start, "as before the build");
    }

    [Test]
    public void ABuildPastTheUndoCap_IsRecordedWholeFromThere_AndUndoneExactly()
    {
        // Trees along the path (a bend clears some): the heights are recorded by their changes, then the trees take the
        // build past the cap and the rest is recorded whole.
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(cube, Folder + "/Tree.prefab");
        Object.DestroyImmediate(cube);
        data.treePrototypes = new[] { new TreePrototype { prefab = prefab } };
        var trees = new System.Collections.Generic.List<TreeInstance>();
        for (float z = 0.1f; z < 0.95f; z += 0.05f)
        {
            for (float x = 0.3f; x < 0.95f; x += 0.05f)
            {
                trees.Add(new TreeInstance { position = new Vector3(x, 0.2f, z), widthScale = 1f, heightScale = 1f, color = Color.white, lightmapColor = Color.white });
            }
        }

        data.SetTreeInstances(trees.ToArray(), true);
        var start = Now();
        TreeInstance[] treesAtStart = data.treeInstances;

        // How many heights the bend changes: built once to count, then taken back.
        BendPath(8f);
        WorldBuilder.BuildNow();
        int heights = Differences(start.Heights, Now().Heights);
        int cleared = treesAtStart.Length - data.treeInstanceCount;
        Assume.That(heights, Is.GreaterThan(0));
        Assume.That(cleared, Is.Not.EqualTo(0), "the bend clears or gives back trees");
        Undo.PerformUndo();
        Undo.PerformUndo();
        AssertSame(start, "with the bend taken back");

        int cap = WorldBuilder.MostChangesByDiff;
        try
        {
            WorldBuilder.MostChangesByDiff = heights; // the heights fit, the trees don't
            BendPath(8f);
            Assert.AreEqual(1, WorldBuilder.BuildNow());
            var built = Now();
            TreeInstance[] treesBuilt = data.treeInstances;
            Undo.PerformUndo();
            AssertSame(start, "before the build");
            Assert.AreEqual(treesAtStart.Length, data.treeInstanceCount, "every tree back");
            Assert.AreEqual(0, Differences(treesAtStart.Select(t => t.position).ToArray(), data.treeInstances.Select(t => t.position).ToArray()), "in their places");
            Undo.PerformRedo();
            AssertSame(built, "the build's, redone");
            Assert.AreEqual(0, Differences(treesBuilt.Select(t => t.position).ToArray(), data.treeInstances.Select(t => t.position).ToArray()), "the build's trees");
        }
        finally
        {
            WorldBuilder.MostChangesByDiff = cap;
        }
    }
}
