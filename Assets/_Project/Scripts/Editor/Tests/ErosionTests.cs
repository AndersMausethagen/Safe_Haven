using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>Erosion: the droplet and slump model on plain grids (the same ground, settings and seed give the same wear;
/// rain cuts runnels into an even slope and lays soil lower down; a step too steep slumps), and the Erosion feature's
/// builder on a terrain in the test runner's own scene (wear only inside its footprint, none at its edge, the work
/// reused when the ground under it is the same).</summary>
public sealed class ErosionTests
{
    private const int Size = 64;

    // An even slope falling 0.5 m a metre along y (1 m cells), with a hair of unevenness so drops don't all run straight.
    private static float[] Slope()
    {
        var cells = new float[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                cells[y * Size + x] = (Size - y) * 0.5f + Mathf.PerlinNoise(x * 0.37f, y * 0.37f) * 0.05f;
        return cells;
    }

    private static float RowSpread(float[] cells, int y)
    {
        float mean = 0f;
        for (int x = 8; x < Size - 8; x++) mean += cells[y * Size + x];
        mean /= Size - 16;
        float spread = 0f;
        for (int x = 8; x < Size - 8; x++) spread += (cells[y * Size + x] - mean) * (cells[y * Size + x] - mean);
        return Mathf.Sqrt(spread / (Size - 16));
    }

    [Test]
    public void TheSameGroundSettingsAndSeed_GiveTheSameWear()
    {
        float[] a = Slope(), b = Slope();
        var settings = new ErosionSettings();
        TerrainErosion.Erode(a, Size, Size, 1f, settings, 7);
        TerrainErosion.Erode(b, Size, Size, 1f, settings, 7);
        CollectionAssert.AreEqual(a, b);

        float[] c = Slope();
        TerrainErosion.Erode(c, Size, Size, 1f, settings, 8);
        CollectionAssert.AreNotEqual(a, c, "another seed, another wear");
    }

    [Test]
    public void RainCutsRunnelsIntoAnEvenSlope_AndLaysSoilLowerDown()
    {
        float[] before = Slope(), after = Slope();
        var settings = new ErosionSettings { rain = 2f, slumpPasses = 0 };
        int drops = TerrainErosion.Erode(after, Size, Size, 1f, settings, 3);
        Assert.Greater(drops, 1000);

        int mid = Size / 2;
        Assert.Greater(RowSpread(after, mid), RowSpread(before, mid) * 3f + 0.02f, "runnels across the slope");

        float upper = 0f, lower = 0f;
        for (int y = 4; y < 20; y++) for (int x = 0; x < Size; x++) upper += after[y * Size + x] - before[y * Size + x];
        for (int y = Size - 20; y < Size - 4; y++) for (int x = 0; x < Size; x++) lower += after[y * Size + x] - before[y * Size + x];
        Assert.Less(upper, 0f, "worn away up the slope");
        Assert.Greater(lower - upper, 0f, "more laid down (or less taken) lower down than up the slope");
        foreach (float h in after) Assert.IsFalse(float.IsNaN(h) || float.IsInfinity(h));
    }

    [Test]
    public void AStepTooSteepToStand_Slumps()
    {
        var cells = new float[Size * Size];
        for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++) cells[y * Size + x] = x < Size / 2 ? 10f : 0f;
        var settings = new ErosionSettings { rain = 0f, slump = 40f, slumpPasses = 12 }; // slumping alone
        float total = 0f;
        foreach (float h in cells) total += h;
        TerrainErosion.Erode(cells, Size, Size, 1f, settings, 1);

        int row = Size / 2 * Size;
        float step = cells[row + Size / 2 - 1] - cells[row + Size / 2];
        Assert.Less(step, 9f, "the 10 m step slumped");
        float after = 0f;
        foreach (float h in cells) after += h;
        Assert.AreEqual(total, after, total * 1e-4f, "slumping moves ground, it doesn't make or lose it");
    }

    // ------------------------------------------------------------------ the feature's builder

    private static readonly Vector3 Origin = new Vector3(3000f, 0f, 3000f);
    private readonly List<Object> made = new List<Object>();

    private (Terrain Terrain, ErosionFeature Erosion) MakeHill()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        var data = new TerrainData { heightmapResolution = 129 };
        data.size = new Vector3(128f, 60f, 128f);
        var heights = new float[129, 129];
        for (int y = 0; y < 129; y++)
            for (int x = 0; x < 129; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(64f, 64f));
                heights[y, x] = (10f + Mathf.Max(0f, 25f - d * 0.6f) + Mathf.PerlinNoise(x * 0.2f, y * 0.2f) * 0.3f) / 60f;
            }

        data.SetHeights(0, 0, heights);
        GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
        terrainObject.transform.position = Origin - new Vector3(64f, 0f, 64f);
        made.Add(terrainObject);
        made.Add(data);
        var go = new GameObject("Test Erosion", typeof(SplineContainer));
        go.SetActive(false); // built by hand here, not by the World Builder
        go.transform.position = Origin;
        made.Add(go);
        var erosion = go.AddComponent<ErosionFeature>();
        erosion.Configure(new Vector2(80f, 80f));
        return (terrainObject.GetComponent<Terrain>(), erosion);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (Object o in made)
        {
            if (o != null) Object.DestroyImmediate(o);
        }

        made.Clear();
    }

    private static HeightLayer Build(Terrain terrain, ErosionFeature erosion, bool reuseOnly = false)
    {
        var layer = new HeightLayer(terrain, new RectInt(0, 0, 129, 129));
        float[,] heights = terrain.terrainData.GetHeights(0, 0, 129, 129);
        for (int y = 0; y < 129; y++)
            for (int x = 0; x < 129; x++)
                layer.Base[layer.IndexOf(x, y)] = layer.Values[layer.IndexOf(x, y)] = layer.Original[layer.IndexOf(x, y)] = heights[y, x] * 60f;
        FeatureBuilder builder = FeatureBuilder.For(erosion);
        builder.Prepare(new WorldSampler(new List<HeightLayer> { layer }));
        ((ErosionBuilder)builder).ReuseOnly = reuseOnly;
        builder.Heights(layer);
        return layer;
    }

    [Test]
    public void ATurnedStretchedFootprint_WearsNothingOutsideIt()
    {
        (Terrain terrain, ErosionFeature erosion) = MakeHill();
        erosion.Configure(new Vector2(50f, 50f));
        erosion.transform.rotation = Quaternion.Euler(0f, 30f, 0f);
        erosion.transform.localScale = new Vector3(1.5f, 1f, 0.8f);
        HeightLayer layer = Build(terrain, erosion);
        TerrainGrid grid = TerrainGrid.Heights(terrain);
        float inside = 0f;
        for (int y = 0; y < 129; y++)
        {
            for (int x = 0; x < 129; x++)
            {
                int i = layer.IndexOf(x, y);
                float worn = Mathf.Abs(layer.Values[i] - layer.Base[i]);
                Vector2 local = erosion.ToLocal(grid.World(x, y));
                if (Mathf.Abs(local.x) > 25.01f || Mathf.Abs(local.y) > 25.01f) Assert.AreEqual(0f, worn, 1e-5f, $"outside at {x},{y}");
                else inside = Mathf.Max(inside, worn);
            }
        }

        Assert.Greater(inside, 0.05f, "worn inside");
    }

    [Test]
    public void AStampDragsPreview_LaysTheLastWear_AndNeverRainsAgain()
    {
        (Terrain terrain, ErosionFeature erosion) = MakeHill();
        HeightLayer none = Build(terrain, erosion, reuseOnly: true);
        CollectionAssert.AreEqual(none.Base, none.Values, "nothing worked out yet: nothing laid");
        HeightLayer built = Build(terrain, erosion);
        HeightLayer preview = Build(terrain, erosion, reuseOnly: true);
        CollectionAssert.AreEqual(built.Values, preview.Values);
    }

    [Test]
    public void TheFeatureWearsOnlyInsideItsFootprint_AndNothingAtItsEdge()
    {
        (Terrain terrain, ErosionFeature erosion) = MakeHill();
        HeightLayer layer = Build(terrain, erosion);
        float inside = 0f, edge = 0f, outside = 0f;
        for (int y = 0; y < 129; y++)
        {
            for (int x = 0; x < 129; x++)
            {
                int i = layer.IndexOf(x, y);
                float worn = Mathf.Abs(layer.Values[i] - layer.Base[i]);
                int fromMiddle = Mathf.Max(Mathf.Abs(x - 64), Mathf.Abs(y - 64));
                if (fromMiddle > 40) outside = Mathf.Max(outside, worn);
                else if (fromMiddle >= 38) edge = Mathf.Max(edge, worn);
                else if (fromMiddle < 25) inside = Mathf.Max(inside, worn);
            }
        }

        Assert.Greater(inside, 0.05f, "the hill is worn");
        Assert.AreEqual(0f, outside, 1e-5f, "nothing outside the footprint");
        Assert.Less(edge, inside * 0.2f, "faded out at the edge");
    }

    [Test]
    public void TheSameGroundUnderIt_ReusesTheWear_AndANewSeedDoesNot()
    {
        (Terrain terrain, ErosionFeature erosion) = MakeHill();
        HeightLayer first = Build(terrain, erosion);
        HeightLayer again = Build(terrain, erosion);
        Assert.IsTrue(ErosionBuilder.LastReused, "the same ground and settings: the wear reused");
        CollectionAssert.AreEqual(first.Values, again.Values);

        var serialized = new UnityEditor.SerializedObject(erosion);
        serialized.FindProperty("seed").intValue = erosion.Seed + 1;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Build(terrain, erosion);
        Assert.IsFalse(ErosionBuilder.LastReused, "another seed: worked out again");
    }
}
