using NUnit.Framework;
using UnityEngine;

/// <summary>The brush filters (Scatter and World: Select): slope and height ranges on a flat terrain far from anything,
/// and a ground layer it does not have.</summary>
public sealed class BrushFilterTests
{
    private static readonly Vector3 Origin = new Vector3(7000f, 0f, 7000f);
    private GameObject terrainObject;
    private TerrainData data;

    [SetUp]
    public void SetUp()
    {
        data = new TerrainData { heightmapResolution = 33 };
        data.size = new Vector3(100f, 10f, 100f);
        terrainObject = Terrain.CreateTerrainGameObject(data);
        terrainObject.transform.position = Origin;
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(terrainObject);
        Object.DestroyImmediate(data);
    }

    [Test]
    public void FlatGroundPassesAGentleSlopeRangeOnly()
    {
        Vector3 here = Origin + new Vector3(50f, 0f, 50f);
        Assert.IsTrue(BrushFilter.Passes(here, new Vector2(0f, 30f), null, BrushFilter.Water.Anywhere, 6f, null), "flat is within 0-30°");
        Assert.IsFalse(BrushFilter.Passes(here, new Vector2(20f, 90f), null, BrushFilter.Water.Anywhere, 6f, null), "flat is not a steep slope");
    }

    [Test]
    public void HeightAndLayerKeepTheBrushOut()
    {
        Vector3 here = Origin + new Vector3(50f, 0f, 50f);
        var any = new Vector2(0f, 90f);
        Assert.IsTrue(BrushFilter.Passes(here, any, new Vector2(-5f, 5f), BrushFilter.Water.Anywhere, 6f, null));
        Assert.IsFalse(BrushFilter.Passes(here, any, new Vector2(10f, 50f), BrushFilter.Water.Anywhere, 6f, null), "below the height range");
        var missing = new TerrainLayer();
        try
        {
            Assert.IsFalse(BrushFilter.Passes(here, any, null, BrushFilter.Water.Anywhere, 6f, missing), "a layer the terrain does not have");
        }
        finally
        {
            Object.DestroyImmediate(missing);
        }
    }
}
