using NUnit.Framework;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>Terrain stamps: their shapes, how they blend with the ground, and a height pass over a small flat terrain
/// (raised in the middle, untouched outside the footprint, following the object when it moves).</summary>
public sealed class StampFeatureTests
{
    private GameObject go;
    private StampFeature stamp;

    [SetUp]
    public void SetUp()
    {
        go = new GameObject("Test Stamp", typeof(SplineContainer));
        go.SetActive(false); // never built by the World Builder while the test runs
        stamp = go.AddComponent<StampFeature>();
        stamp.Configure(StampFeature.Shape.Hill, new Vector2(20f, 20f), 8f, StampFeature.Blend.Add);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(go);

    [Test]
    public void AHillIsHighestInTheMiddleAndNothingOutsideItsFootprint()
    {
        (float middle, float inside) = stamp.Sample(0f, 0f);
        Assert.AreEqual(1f, middle, 1e-3f);
        Assert.AreEqual(1f, inside, 1e-3f);
        Assert.Less(stamp.Sample(0.7f, 0f).Share, middle, "lower towards the edge");
        Assert.AreEqual((0f, 0f), stamp.Sample(1.05f, 0f), "nothing outside");
        Assert.AreEqual(16, stamp.Spline.Count, "its outline is its footprint");
        Assert.IsTrue(stamp.Spline.Closed);
    }

    [Test]
    public void EachBlendMeetsTheGroundItsOwnWay()
    {
        go.transform.position = new Vector3(0f, 10f, 0f);
        Assert.AreEqual(25f, StampBuilder.Blend(stamp, 17f, 1f, 1f), 1e-3f, "Add: on top of the ground");
        stamp.Configure(StampFeature.Shape.Hill, new Vector2(20f, 20f), 8f, StampFeature.Blend.Raise);
        Assert.AreEqual(30f, StampBuilder.Blend(stamp, 30f, 1f, 1f), 1e-3f, "Raise: higher ground stays");
        Assert.AreEqual(18f, StampBuilder.Blend(stamp, 12f, 1f, 1f), 1e-3f, "Raise: lower ground comes up to it");
        stamp.Configure(StampFeature.Shape.FlatPad, new Vector2(20f, 20f), 0f, StampFeature.Blend.Add);
        Assert.AreEqual(StampFeature.Blend.Set, stamp.Mode, "a flat pad levels");
        Assert.AreEqual(10f, StampBuilder.Blend(stamp, 13f, 0f, 1f), 1e-3f, "to its own height");
        Assert.AreEqual(11.5f, StampBuilder.Blend(stamp, 13f, 0f, 0.5f), 1e-3f, "half way at half weight");
        stamp.Configure(StampFeature.Shape.Crater, new Vector2(20f, 20f), 4f, StampFeature.Blend.Add);
        Assert.Less(StampBuilder.Blend(stamp, 10f, stamp.Sample(0f, 0f).Share, 1f), 10f, "a crater digs");
    }

    [Test]
    public void ACapturedLandformComesBackWhereItWasTaken()
    {
        var data = new TerrainData { heightmapResolution = 65 };
        data.size = new Vector3(64f, 50f, 64f);
        var heights = new float[65, 65];
        for (int y = 0; y < 65; y++)
        {
            for (int x = 0; x < 65; x++)
            {
                heights[y, x] = Mathf.Max(0f, 10f - Vector2.Distance(new Vector2(x, y), new Vector2(32f, 32f))) / 50f; // a 10 m cone
            }
        }

        data.SetHeights(0, 0, heights);
        GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
        string captured = null;
        try
        {
            terrainObject.transform.position = new Vector3(9500f, 0f, 9500f);
            go.transform.position = new Vector3(9532f, 0f, 9532f);
            Texture2D map = StampBuilder.Capture(stamp, 65);
            Assert.IsNotNull(map, "captured");
            captured = UnityEditor.AssetDatabase.GetAssetPath(map);
            Assert.AreEqual(StampFeature.Shape.Texture, stamp.Kind);
            Assert.AreEqual(StampFeature.Blend.Set, stamp.Mode);
            Assert.AreEqual(10f, stamp.Height, 0.2f, "its rise: the cone's 10 m");

            var layer = new HeightLayer(terrainObject.GetComponent<Terrain>(), new RectInt(0, 0, 65, 65));
            new StampBuilder(stamp).Heights(layer);
            Assert.AreEqual(10f, layer.Get(32, 32), 0.3f, "the top comes back where it was");
            Assert.AreEqual(5f, layer.Get(37, 32), 0.6f, "and its slope");
        }
        finally
        {
            if (!string.IsNullOrEmpty(captured))
            {
                UnityEditor.AssetDatabase.DeleteAsset(captured);
                if (UnityEditor.AssetDatabase.FindAssets("", new[] { StampBuilder.CaptureFolder }).Length == 0)
                {
                    UnityEditor.AssetDatabase.DeleteAsset(StampBuilder.CaptureFolder); // the folder it made for it, too
                }
            }

            Object.DestroyImmediate(terrainObject);
            Object.DestroyImmediate(data);
        }
    }

    [Test]
    public void TheHeightPassRaisesTheMiddleAndLeavesTheRestAndFollowsTheObject()
    {
        var data = new TerrainData { heightmapResolution = 65 };
        data.size = new Vector3(64f, 50f, 64f);
        GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
        try
        {
            terrainObject.transform.position = new Vector3(9000f, 0f, 9000f);
            Terrain terrain = terrainObject.GetComponent<Terrain>();
            go.transform.position = new Vector3(9032f, 0f, 9032f);
            var layer = new HeightLayer(terrain, new RectInt(0, 0, 65, 65));
            var builder = new StampBuilder(stamp);
            builder.Heights(layer);

            Assert.AreEqual(8f, layer.Get(32, 32), 0.05f, "the middle: the hill's full height");
            Assert.IsFalse(layer.Touched[layer.IndexOf(2, 2)], "a corner of the terrain, outside the footprint");

            // Moved 16 m east: the top follows.
            go.transform.position += new Vector3(16f, 0f, 0f);
            var moved = new HeightLayer(terrain, new RectInt(0, 0, 65, 65));
            new StampBuilder(stamp).Heights(moved);
            Assert.AreEqual(8f, moved.Get(48, 32), 0.05f, "the top under its new place");
            Assert.Less(moved.Get(32, 32), 8f, "lower where the top was");
        }
        finally
        {
            Object.DestroyImmediate(terrainObject);
            Object.DestroyImmediate(data);
        }
    }
}
