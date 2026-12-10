using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>
/// The World Tools rework after the user's 12-09 hand test ("a nightmare"): each test is one of the things that went wrong,
/// done the way the user did it. A sculpt stroke builds nothing and what stands there follows the ground, in one undo step;
/// drawing a second feature leaves the first built in a step of its own (Ctrl+Z took a river with a cliff); riverbank
/// plants are near the water across the ground; a cliff drawn on flat ground is a ledge, not a thin wall; picking a brush or
/// a ground turns Unity's brush on. On a saved terrain in the test runner's own scene, far from anything.
/// </summary>
public sealed class WorldToolsReworkTests
{
    private const string Folder = "Assets/__WorldToolsReworkTest";
    private const BindingFlags Statics = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private GameObject terrainObject, pathObject;
    private TerrainData data;
    private PathFeature path;
    private TerrainLayer tread;
    private readonly System.Collections.Generic.List<GameObject> made = new System.Collections.Generic.List<GameObject>();

    [SetUp]
    public void SetUp()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        AssetDatabase.CreateFolder("Assets", "__WorldToolsReworkTest");
        data = new TerrainData { heightmapResolution = 65, alphamapResolution = 64 };
        data.size = new Vector3(64f, 50f, 64f);
        AssetDatabase.CreateAsset(data, Folder + "/Ground.asset");
        var grass = new TerrainLayer { name = "Grass" };
        tread = new TerrainLayer { name = "Tread" };
        AssetDatabase.CreateAsset(grass, Folder + "/Grass.terrainlayer");
        AssetDatabase.CreateAsset(tread, Folder + "/Tread.terrainlayer");
        data.terrainLayers = new[] { grass, tread };
        data.SetHeights(0, 0, Flat(65, 0.2f)); // 10 m

        terrainObject = Terrain.CreateTerrainGameObject(data);
        terrainObject.transform.position = new Vector3(8000f, 0f, 8000f);
        terrainObject.AddComponent<WorldTerrain>();

        pathObject = new GameObject("Rework Test Path", typeof(SplineContainer));
        path = pathObject.AddComponent<PathFeature>();
        var serialized = new SerializedObject(path);
        serialized.FindProperty("layer").objectReferenceValue = tread;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Spline spline = pathObject.GetComponent<SplineContainer>().Spline;
        spline.Clear();
        foreach (float z in new[] { 8010f, 8032f, 8054f })
        {
            spline.Add(new BezierKnot(new float3(8050f, 10f, z)), TangentMode.Linear);
        }

        WorldBuilder.BuildNow();
        Assume.That(terrainObject.GetComponent<WorldTerrain>().BuiltHeights, Is.Not.Empty, "built once");
    }

    [TearDown]
    public void TearDown()
    {
        CancelPendingBuild();
        foreach (GameObject go in made.Where(g => g != null))
        {
            foreach (Component c in go.GetComponentsInChildren<Component>(true)) if (c != null) Undo.ClearUndo(c);
            Undo.ClearUndo(go);
            Object.DestroyImmediate(go);
        }

        made.Clear();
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
            Undo.ClearUndo(terrainObject);
            Object.DestroyImmediate(terrainObject);
        }

        if (pathObject != null)
        {
            foreach (Transform t in pathObject.GetComponentsInChildren<Transform>(true)) Undo.ClearUndo(t);
            Undo.ClearUndo(pathObject.GetComponent<SplineContainer>());
            Object.DestroyImmediate(pathObject);
        }

        HandEdits.Forget();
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

    // The builder ignores terrain changes for a moment after its own writes (they come in late); a test strokes at once.
    private static void QuietTimeOver() =>
        typeof(WorldBuilder).GetField("ignoreTerrainUntil", Statics).SetValue(null, 0d);

    // Nothing of a test's may build after it (the next build would be in the user's scene).
    private static void CancelPendingBuild()
    {
        typeof(WorldBuilder).GetField("dueAt", Statics).SetValue(null, -1d);
        typeof(WorldBuilder).GetField("triggerGroup", Statics).SetValue(null, -1);
    }

    private GameObject Cube(Transform parent, Vector3 at)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.transform.SetParent(parent, true);
        cube.transform.position = at;
        return cube;
    }

    // ------------------------------------------------------------------ sculpting

    [Test]
    public void AStroke_BuildsNothing_WhatStandsThereFollowsTheGround_AndOneUndoTakesItAllBack()
    {
        Terrain terrain = terrainObject.GetComponent<Terrain>();
        WorldTerrain world = terrainObject.GetComponent<WorldTerrain>();
        Transform root = path.GeneratedRoot(true);
        GameObject near = Cube(root, new Vector3(8020f, 10f, 8020f));
        GameObject far = Cube(root, new Vector3(8040f, 10f, 8040f));
        string builtBefore = world.BuiltHeights;
        HandEdits.See(terrain);
        QuietTimeOver();
        CancelPendingBuild();

        // A brush stroke as Unity's terrain tools make one: the heights recorded, then written (2 m up round 8020, 8020).
        Undo.IncrementCurrentGroup();
        Undo.RegisterCompleteObjectUndo(data, "Raise Height");
        var raised = new float[9, 9];
        for (int y = 0; y < 9; y++) for (int x = 0; x < 9; x++) raised[y, x] = 0.24f;
        data.SetHeights(16, 16, raised);

        Assert.IsFalse(WorldBuilder.BuildDue, "a stroke by hand builds nothing (it rebuilt the whole terrain, 2-6 s a stroke)");
        HandEdits.FinishAll();
        Assert.AreEqual(12f, near.transform.position.y, 0.05f, "the rock on the raised ground went up with it");
        Assert.AreEqual(10f, far.transform.position.y, 0.001f, "one off the stroke stayed");
        Assert.AreEqual(WorldBuilder.HeightsFingerprint(terrain), world.BuiltHeights, "the stroke is no builder output to rebuild on an undo");
        Assert.AreNotEqual(builtBefore, world.BuiltHeights);

        Undo.PerformUndo();
        Assert.AreEqual(0.2f, data.GetHeight(20, 20) / 50f, 0.001f, "the ground back");
        Assert.AreEqual(10f, near.transform.position.y, 0.05f, "the rock back down, in the same step");
        Assert.AreEqual(builtBefore, world.BuiltHeights, "the fingerprint back with them");
        Undo.ClearUndo(near.transform);
        Undo.ClearUndo(far.transform);
    }

    [Test]
    public void ABrushOnTheGPU_IsFinishedOnlyOnceItsHeightsAreSynced_AndWhatStandsThereFollows()
    {
        // Unity's brushes paint the heightmap on the GPU (told of as not synced) and sync it to the CPU at the end: the stroke
        // must wait for that sync, or it reads the ground as it was and nothing follows.
        Terrain terrain = terrainObject.GetComponent<Terrain>();
        WorldTerrain world = terrainObject.GetComponent<WorldTerrain>();
        GameObject rock = Cube(path.GeneratedRoot(true), new Vector3(8020f, 10f, 8020f));
        HandEdits.See(terrain);
        QuietTimeOver();
        CancelPendingBuild();

        Undo.IncrementCurrentGroup();
        Undo.RegisterCompleteObjectUndo(data, "Raise Height");
        UnityEngine.TerrainTools.PaintContext paint = UnityEngine.TerrainTools.TerrainPaintUtility.BeginPaintHeightmap(terrain, new Rect(16f, 16f, 8f, 8f));
        RenderTexture before = RenderTexture.active;
        RenderTexture.active = paint.destinationRenderTexture;
        GL.Clear(false, true, new Color(0.24f * 0.5f, 0f, 0f, 0f)); // 12 m: a height texture holds the heightmap at half scale
        RenderTexture.active = before;
        UnityEngine.TerrainTools.TerrainPaintUtility.EndPaintHeightmap(paint, "Raise Height");

        Assert.IsTrue(HandEdits.Stroking(terrain), "the GPU stroke is noted");
        typeof(HandEdits).GetMethod("Update", Statics).Invoke(null, null);
        Assert.IsTrue(HandEdits.Stroking(terrain), "and not finished before its heights reach the CPU");

        UnityEngine.TerrainTools.PaintContext.ApplyDelayedActions(); // the sync, as on mouse-up
        Assert.IsFalse(WorldBuilder.BuildDue, "a stroke builds nothing");
        HandEdits.FinishAll();
        Assert.AreEqual(12f, rock.transform.position.y, 0.1f, "the rock went up with the ground");
        Assert.AreEqual(WorldBuilder.HeightsFingerprint(terrain), world.BuiltHeights, "the stroke taken as built");

        Undo.PerformUndo();
        Assert.AreEqual(10f, rock.transform.position.y, 0.05f, "one Ctrl+Z takes the ground and the rock back");
        Undo.ClearUndo(rock.transform);
    }

    [Test]
    public void AWholeTerrainWrite_IsTheUsers_SoALaterUndoOfSomethingElseNeverBuildsItAway()
    {
        // Gentle Relief, Flatten All or an import write the whole heightmap from a button. Taken for a terrain loading, it was
        // left out of the built fingerprint, and the next undo of anything rebuilt the ground from its base: relief gone.
        Terrain terrain = terrainObject.GetComponent<Terrain>();
        WorldTerrain world = terrainObject.GetComponent<WorldTerrain>();
        QuietTimeOver();
        CancelPendingBuild();

        Undo.IncrementCurrentGroup();
        Undo.RegisterCompleteObjectUndo(data, "Add Gentle Relief");
        data.SetHeights(0, 0, Flat(65, 0.22f));
        HandEdits.FinishAll();
        Assert.AreEqual(WorldBuilder.HeightsFingerprint(terrain), world.BuiltHeights, "the relief taken as the user's ground");

        var lamp = new GameObject("Rework Test Lamp"); // nothing of the World Builder's
        made.Add(lamp);
        Undo.IncrementCurrentGroup();
        Undo.RecordObject(lamp, "Rename");
        lamp.name = "Renamed Lamp";
        Undo.PerformUndo();
        Assert.AreEqual("Rework Test Lamp", lamp.name, "the rename undone");
        typeof(WorldBuilder).GetMethod("CheckGroundAfterUndo", Statics).Invoke(null, null);
        Assert.IsFalse(WorldBuilder.BuildDue, "undoing the rename builds nothing (it rebuilt the ground from its base)");
        Assert.AreEqual(11f, data.GetHeight(5, 5), 0.01f, "the relief stays");
    }

    // ------------------------------------------------------------------ builds only where something changed

    [Test]
    public void AnEditBuildsItsOwnPlace_AndPaintsTheGroundExactlyAsAFullRebuildWould()
    {
        // A second path far from the first: moving it repaints only round it (the paint and grass passes once went over the
        // whole terrain on every build, some 1.5 s in the Haven), and the ground comes out as a rebuild from scratch paints it.
        var secondObject = new GameObject("Rework Test Second Path", typeof(SplineContainer));
        made.Add(secondObject);
        var second = secondObject.AddComponent<PathFeature>();
        var serialized = new SerializedObject(second);
        serialized.FindProperty("layer").objectReferenceValue = tread;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Spline spline = secondObject.GetComponent<SplineContainer>().Spline;
        spline.Clear();
        foreach (float z in new[] { 8010f, 8030f }) spline.Add(new BezierKnot(new float3(8012f, 10f, z)), TangentMode.Linear);
        WorldBuilder.BuildNow();

        // Moved away whole: where it was must be repainted too (its old place is outside where it is now).
        spline.SetKnot(0, new BezierKnot(new float3(8045f, 10f, 8010f)));
        spline.SetKnot(1, new BezierKnot(new float3(8052f, 10f, 8030f)));
        try
        {
        WorldBuilder.BuildNow();
        float[,,] edited = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);

        WorldBuilder.RebuildActiveScene(false);
        float[,,] rebuilt = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
        int differ = 0, trodden = 0;
        for (int y = 0; y < data.alphamapHeight; y++)
        {
            for (int x = 0; x < data.alphamapWidth; x++)
            {
                if (edited[y, x, 1] > 0.5f) trodden++;
                for (int l = 0; l < data.alphamapLayers; l++)
                {
                    if (Mathf.Abs(edited[y, x, l] - rebuilt[y, x, l]) > 1e-4f) differ++;
                }
            }
        }

        Assert.Greater(trodden, 0, "the paths are painted");
        Assert.AreEqual(0, differ, "the edit's build painted the ground as a rebuild from scratch does");
        }
        finally
        {
            CancelPendingBuild();
        }
    }

    // ------------------------------------------------------------------ one action, one undo step

    [Test]
    public void DrawingASecondFeature_BuildsTheFirstInAStepOfItsOwn_SoCtrlZTakesOnlyTheSecond()
    {
        WorldFeature first = WorldMenus.Create(typeof(PathFeature), "Rework First Path");
        made.Add(first.transform.parent != null ? first.transform.parent.gameObject : first.gameObject);
        first.transform.position = Vector3.zero;
        Undo.RecordObject(first.Container, "Add Point");
        foreach (float z in new[] { 8012f, 8030f })
        {
            first.Spline.Add(new BezierKnot(new float3(8015f, 10f, z)), TangentMode.Linear);
        }

        Assume.That(WorldFeatureEditor.IsDrawing, "the first is still being drawn (no Enter)");
        WorldFeature second = WorldMenus.Create(typeof(PathFeature), "Rework Second Path");
        WorldTerrain world = terrainObject.GetComponent<WorldTerrain>();
        Assert.IsTrue(world.BuiltFeatures.Any(b => b.feature == first), "the first was finished and built before the second began");

        Undo.PerformUndo();
        Assert.IsTrue(second == null, "Ctrl+Z took the second back");
        Assert.IsTrue(first != null, "and left the first (it took a river with a cliff)");
        Assert.IsTrue(world.BuiltFeatures.Any(b => b.feature == first), "built as it was");
        WorldFeatureEditor.FinishDrawing();
        CancelPendingBuild();
    }

    // ------------------------------------------------------------------ riverbank plants

    [Test]
    public void NearWater_IsMeasuredAcrossTheGround_FromTheRiversBank()
    {
        var stream = new GameObject("Rework Test Stream", typeof(MeshFilter));
        made.Add(stream);
        stream.transform.position = new Vector3(9000f, 5f, 9000f);
        var mesh = new Mesh { vertices = new[] { new Vector3(-3, 0, 0), new Vector3(3, 0, 0), new Vector3(-3, 0, 100), new Vector3(3, 0, 100) } };
        mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        mesh.RecalculateBounds();
        stream.GetComponent<MeshFilter>().sharedMesh = mesh;
        WaterSurface water = stream.AddComponent<WaterSurface>();
        water.SetCentreline(new[] { new Vector4(0f, 0f, 0f, 3f), new Vector4(0f, 0f, 100f, 3f) });

        Vector3 bank = new Vector3(9006f, 5.6f, 9050f); // 3 m from the water's edge, a little above it
        Assert.AreEqual(3f, water.EdgeDistance(bank, 8f), 0.01f);
        Assert.Less(water.EdgeDistance(new Vector3(9001f, 5f, 9050f), 8f), 0f, "in the water");
        Assert.IsTrue(float.IsPositiveInfinity(water.EdgeDistance(new Vector3(9014f, 5f, 9050f), 8f)), "11 m off: out of reach");
        Assert.IsTrue(WaterSurface.IsNear(bank, 8f), "Riverbank's within 8 m of the water");
        Assert.IsFalse(WaterSurface.IsNear(new Vector3(9006f, 20f, 9050f), 8f), "a cliff top 15 m over the stream is not beside it");

        // Each brush asks the same (it asked for the height above the water: Riverbank grew nothing beside a stream).
        foreach (System.Type type in new[] { typeof(BiomeBrush), typeof(AreaBuilder) })
        {
            MethodInfo near = type.GetMethod("NearWater", Statics);
            Assert.IsTrue((bool)near.Invoke(null, new object[] { bank, 8f }), type.Name + ": 3 m from the bank is near the water");
            Assert.IsFalse((bool)near.Invoke(null, new object[] { new Vector3(9014f, 5f, 9050f), 8f }), type.Name + ": 11 m is not");
        }
    }

    // ------------------------------------------------------------------ cliffs

    [Test]
    public void ANewCliffOnFlatGround_IsALedgeWithASlopeBehind_NotAThinWall()
    {
        var go = new GameObject("Rework Test Cliff", typeof(SplineContainer));
        made.Add(go);
        var cliff = (CliffFeature)Undo.AddComponent(go, typeof(CliffFeature));
        Assert.AreEqual(0f, cliff.BackSlope, "a bare component keeps the old shape, so cliffs built before keep their fingerprint");
        StringAssert.DoesNotContain("backSlope", WorldBuilder.HashText(cliff), "the old shape is the fingerprint's default");
        StringAssert.DoesNotContain("plateau", WorldBuilder.HashText(cliff));

        CliffFeature drawn = WorldMenus.MakeCliff(WorldLook.ForestLake);
        float backSlope = drawn.BackSlope;
        WorldFeatureEditor.CancelDrawing();
        if (drawn != null) made.Add(drawn.transform.parent != null ? drawn.transform.parent.gameObject : drawn.gameObject);
        Assert.AreEqual(30f, backSlope, "a cliff drawn from World Tools falls back no steeper than 30°");

        float Steepest(float height, float plateau, float backSlope)
        {
            float most = 0f, last = CliffBuilder.Shape(0f, 10f, 10f, height, 2.5f, plateau, CliffFeature.Shaping.Raise, backSlope: backSlope);
            for (float u = 0.25f; u < 80f; u += 0.25f)
            {
                float h = CliffBuilder.Shape(u, 10f, 10f, height, 2.5f, plateau, CliffFeature.Shaping.Raise, backSlope: backSlope);
                if (float.IsNaN(h)) h = 10f; // past its reach: the ground as it was
                most = Mathf.Max(most, Mathf.Atan(Mathf.Abs(h - last) / 0.25f) * Mathf.Rad2Deg);
                last = h;
            }

            return most;
        }

        Assert.LessOrEqual(Steepest(14f, 16f, 30f), 31f, "Haven Tall Cliff's 14 m on flat ground: a slope behind, not a wall");
        Assert.Greater(Steepest(14f, 10f, 0f), 60f, "as it was (back slope 0, the cliffs made before): the back as steep as a wall");
        Undo.ClearUndo(go);
    }

    // ------------------------------------------------------------------ brushes

    [Test]
    public void PickingABrushOrAGround_TurnsUnitysBrushOnWithIt()
    {
        TerrainBrushes.Brush smooth = TerrainBrushes.Sculpt.First(b => b.Name == "Smooth");
        Assume.That(smooth.Type, Is.Not.Null, "Unity's terrain brushes");
        Object selected = Selection.activeObject;
        try
        {
            Selection.activeGameObject = terrainObject;
            Assert.IsTrue(TerrainBrushes.Use(smooth));
            Assert.AreEqual(smooth.Type, ToolManager.activeToolType, "Smooth is on");
            Assert.IsTrue(smooth.IsOn);

            Assert.IsTrue(TerrainBrushes.Paint(terrainObject.GetComponent<Terrain>(), tread));
            Assert.AreEqual(TerrainBrushes.PaintGround.Type, ToolManager.activeToolType, "the Paint brush is on");
            Assert.IsTrue(TerrainBrushes.Choose(tread), "with the ground picked");
        }
        finally
        {
            Tools.current = Tool.Move;
            Selection.activeObject = selected;
        }
    }
}
