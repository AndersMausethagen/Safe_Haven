using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>The ground follows a dragged stamp: the preview raises it under the stamp, takes it back down where the stamp
/// was, and Restore puts every height back exactly as it was before the drag (for the real build to read). On a small flat
/// terrain far from anything, in the test runner's own scene.</summary>
public sealed class StampDragPreviewTests
{
    private GameObject terrainObject;
    private TerrainData data;
    private StampFeature stamp;
    private Terrain terrain;

    [SetUp]
    public void SetUp()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        data = new TerrainData { heightmapResolution = 65 };
        data.size = new Vector3(64f, 50f, 64f);
        terrainObject = Terrain.CreateTerrainGameObject(data);
        terrainObject.transform.position = new Vector3(8000f, 0f, 8000f);
        terrainObject.AddComponent<WorldTerrain>();
        terrain = terrainObject.GetComponent<Terrain>();

        var go = new GameObject("Test Drag Stamp", typeof(SplineContainer));
        go.transform.position = new Vector3(8024f, 0f, 8032f);
        stamp = go.AddComponent<StampFeature>();
        stamp.Configure(StampFeature.Shape.Hill, new Vector2(16f, 16f), 8f, StampFeature.Blend.Add);
        StampDragPreview.Restore();
        StampDragPreview.Update(false); // no handle held, no preview left from before
    }

    [TearDown]
    public void TearDown()
    {
        StampDragPreview.Restore();
        Object.DestroyImmediate(stamp.gameObject);
        Object.DestroyImmediate(terrainObject);
        Object.DestroyImmediate(data);
    }

    private float HeightAt(float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z));

    [Test]
    public void TheGroundFollowsTheStampAndGoesBackOnRestore()
    {
        float[,] start = data.GetHeights(0, 0, 65, 65);
        Assert.AreEqual(1, StampDragPreview.Preview(new[] { stamp }), "one terrain previewed");
        Assert.AreEqual(8f, HeightAt(8024f, 8032f), 0.1f, "the hill's top under the stamp");
        Assert.AreEqual(0f, HeightAt(8002f, 8002f), 1e-3f, "a corner outside it untouched");
        Assert.IsTrue(StampDragPreview.Active);
        Assert.IsFalse(StampDragPreview.Writing);

        stamp.transform.position += new Vector3(16f, 0f, 0f); // dragged 16 m east
        StampDragPreview.Preview(new[] { stamp });
        Assert.AreEqual(8f, HeightAt(8040f, 8032f), 0.1f, "the top follows");
        Assert.AreEqual(0f, HeightAt(8024f, 8032f), 0.05f, "where it stood is flat again");

        AssertBackAsBefore(start);
    }

    [Test]
    public void OnlyAHeldStampThatMovedFromItsRestIsPreviewed()
    {
        float[,] start = data.GetHeights(0, 0, 65, 65);
        Object[] selectionBefore = UnityEditor.Selection.objects;
        try
        {
            UnityEditor.Selection.activeGameObject = stamp.gameObject;
            StampDragPreview.Update(false);
            StampDragPreview.Update(true); // a handle taken: where it rests is noted
            StampDragPreview.Update(true);
            Assert.IsFalse(StampDragPreview.Active, "held but not moved: no preview");

            stamp.transform.position += new Vector3(4f, 0f, 0f);
            StampDragPreview.Update(true);
            Assert.IsTrue(StampDragPreview.Active, "held and moved: previewed");
            Assert.AreEqual(8f, HeightAt(8028f, 8032f), 0.1f, "under its new place");
        }
        finally
        {
            UnityEditor.Selection.objects = selectionBefore;
        }

        AssertBackAsBefore(start);
    }

    /// <summary>The features' heights over the whole terrain from flat ground at <paramref name="ground"/> metres, as a
    /// build works them out (in order, sampling the worked ground).</summary>
    private HeightLayer FullBuild(float ground, params WorldFeature[] features)
    {
        var layer = new HeightLayer(terrain, new RectInt(0, 0, 65, 65));
        for (int i = 0; i < layer.Values.Length; i++)
        {
            layer.Base[i] = layer.Values[i] = layer.Original[i] = ground;
        }

        var sampler = new WorldSampler(new System.Collections.Generic.List<HeightLayer> { layer });
        foreach (WorldFeature feature in features)
        {
            FeatureBuilder builder = FeatureBuilder.For(feature);
            builder.Prepare(sampler);
            builder.Heights(layer);
        }

        return layer;
    }

    [Test]
    public void ThePreviewMatchesTheBuildWhereARiverCrossesTheStamp()
    {
        const float ground = 10f;
        var riverObject = new GameObject("Test Preview River", typeof(SplineContainer));
        var stash = ScriptableObject.CreateInstance<WorldTerrainStash>();
        try
        {
            riverObject.transform.position = new Vector3(8032f, ground, 8032f);
            var river = riverObject.AddComponent<RiverFeature>();
            river.Configure(null, null, null, null, null);
            Spline spline = riverObject.GetComponent<SplineContainer>().Spline;
            spline.Clear();
            spline.Add(new BezierKnot(new Unity.Mathematics.float3(-30f, 0f, -6f)), TangentMode.Linear); // longer than the stamp's area
            spline.Add(new BezierKnot(new Unity.Mathematics.float3(30f, 0f, 6f)), TangentMode.Linear);
            stamp.transform.position = new Vector3(8020f, ground, 8032f);

            // Built as it stands: the hill and the river carved through it, the ground under them kept in the stash.
            HeightLayer built = FullBuild(ground, stamp, river);
            stash.Prepare(65, data.alphamapResolution, 0, data.detailResolution);
            var heights = new float[65, 65];
            for (int y = 0; y < 65; y++)
            {
                for (int x = 0; x < 65; x++)
                {
                    int i = built.IndexOf(x, y);
                    heights[y, x] = built.Values[i] / 50f;
                    if (built.Touched[i]) stash.SetHeight(y * 65 + x, ground / 50f, built.Values[i] / 50f);
                }
            }

            data.SetHeights(0, 0, heights);
            terrainObject.GetComponent<WorldTerrain>().Stash = stash;

            // Dragged 10 m east: the preview against the build there.
            stamp.transform.position += new Vector3(10f, 0f, 0f);
            HeightLayer expected = FullBuild(ground, stamp, river);
            StampDragPreview.Preview(new[] { stamp });
            float[,] previewed = data.GetHeights(0, 0, 65, 65);
            RectInt area = TerrainGrid.Heights(terrain).Cells(WorldBuilder.FlatRect(stamp.WorldBounds()));
            int compared = 0;
            for (int y = area.yMin; y < area.yMax; y++)
            {
                for (int x = area.xMin; x < area.xMax; x++)
                {
                    Assert.AreEqual(expected.Get(x, y), previewed[y, x] * 50f, 0.05f, $"cell {x},{y}: the preview is what the build makes");
                    compared++;
                }
            }

            Assert.Greater(compared, 100);
        }
        finally
        {
            StampDragPreview.Restore();
            terrainObject.GetComponent<WorldTerrain>().Stash = null;
            Object.DestroyImmediate(riverObject);
            Object.DestroyImmediate(stash);
        }
    }

    private void AssertBackAsBefore(float[,] start)
    {
        StampDragPreview.Restore();
        Assert.IsFalse(StampDragPreview.Active);
        float[,] end = data.GetHeights(0, 0, 65, 65);
        for (int y = 0; y < 65; y++)
        {
            for (int x = 0; x < 65; x++)
            {
                Assert.AreEqual(start[y, x], end[y, x], 1e-6f, $"height {x},{y} back as before the drag");
            }
        }
    }
}
