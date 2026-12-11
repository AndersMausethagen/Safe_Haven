using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Painting part of a terrain by rules: only the cells asked for change, a rect hanging over the map's edge is cut (not moved),
/// a cell given none of the paint keeps its own, and a cell given half gets half.
/// </summary>
public sealed class WorldPaintTests
{
    private const int Resolution = 32; // 2 m paint cells on a 64 m terrain

    private TerrainData data;
    private Terrain terrain;
    private TerrainLayer moss, rock;
    private TerrainPaintRules rules;

    [SetUp]
    public void SetUp()
    {
        TestScenes.StartClean();
        moss = new TerrainLayer { name = "Moss" };
        rock = new TerrainLayer { name = "Rock" };
        data = new TerrainData { heightmapResolution = 33, alphamapResolution = Resolution, size = new Vector3(64f, 10f, 64f) };
        data.terrainLayers = new[] { moss };
        var full = new float[Resolution, Resolution, 1];
        for (int y = 0; y < Resolution; y++)
        {
            for (int x = 0; x < Resolution; x++)
            {
                full[y, x, 0] = 1f;
            }
        }

        data.SetAlphamaps(0, 0, full);
        terrain = Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();
        rules = ScriptableObject.CreateInstance<TerrainPaintRules>();
        rules.Rules.Clear();
        rules.Rules.Add(new TerrainPaintRules.Rule { layer = rock, strength = 1f, patchiness = 0f });
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(terrain.gameObject);
        Object.DestroyImmediate(data);
        Object.DestroyImmediate(rules);
        Object.DestroyImmediate(moss);
        Object.DestroyImmediate(rock);
    }

    [Test]
    public void TheWholeTerrain_IsPaintedByItsRules()
    {
        WorldPaint.Apply(terrain, rules);
        Assert.AreEqual(2, data.alphamapLayers, "the rules' layer is added");
        Assert.Greater(Rock(3, 3), 0.95f);
        Assert.Greater(Rock(Resolution - 1, Resolution - 1), 0.95f);
    }

    [Test]
    public void OnlyTheCellsAskedFor_ArePainted_ByTheirShare()
    {
        // Cells -8..15 asked for, so 0..15 inside the map; none of the paint west of x = 8 m (cells 0-3), half east of it.
        WorldPaint.Apply(terrain, rules, new RectInt(-8, -8, 24, 24), point => point.x < 8f ? 0f : 0.5f);

        Assert.AreEqual(0f, Rock(2, 2), 1e-4f, "a cell given none of the paint keeps its own");
        Assert.AreEqual(0.5f, Rock(10, 10), 0.05f, "a cell given half gets half");
        Assert.AreEqual(1f, Rock(10, 10) + Moss(10, 10), 0.01f, "the layers still add up to one (each kept in 8 bits)");
        Assert.AreEqual(0f, Rock(20, 10), 1e-4f, "east of the rect, nothing (a rect over the edge is cut, not moved)");
        Assert.AreEqual(0f, Rock(10, 20), 1e-4f, "north of the rect, nothing");
    }

    private float Rock(int x, int y) => data.alphamapLayers < 2 ? 0f : data.GetAlphamaps(x, y, 1, 1)[0, 0, 1];

    private float Moss(int x, int y) => data.GetAlphamaps(x, y, 1, 1)[0, 0, 0];
}
