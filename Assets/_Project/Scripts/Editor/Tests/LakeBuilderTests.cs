using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>Lakes: the basin dug to its depth inside the shore, the bank sealed just above the water outside it (on a
/// slope too, where the water stands below the lowest shore), the ground beyond left alone, and the water sheet at its
/// level facing up over any outline (concave too). On a terrain far from anything, in the test runner's own scene.</summary>
public sealed class LakeBuilderTests
{
    private static readonly Vector3 Origin = new Vector3(5000f, 0f, 5000f);
    private readonly List<Object> made = new List<Object>();
    private Terrain terrain;
    private LakeFeature lake;

    [SetUp]
    public void SetUp()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        var data = new TerrainData { heightmapResolution = 129 };
        data.size = new Vector3(128f, 40f, 128f);
        GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
        terrainObject.transform.position = Origin - new Vector3(64f, 0f, 64f);
        terrain = terrainObject.GetComponent<Terrain>();
        made.Add(terrainObject);
        made.Add(data);
        var go = new GameObject("Test Lake", typeof(SplineContainer));
        go.SetActive(false); // built by hand here, not by the World Builder
        go.transform.position = Origin;
        made.Add(go);
        lake = go.AddComponent<LakeFeature>();
        Spline spline = go.GetComponent<SplineContainer>().Spline;
        spline.Clear();
        foreach (Vector2 p in new[] { new Vector2(-15f, -15f), new Vector2(15f, -15f), new Vector2(15f, 15f), new Vector2(-15f, 15f) })
        {
            spline.Add(new BezierKnot(new float3(p.x, 0f, p.y)), TangentMode.Linear);
        }

        spline.Closed = true;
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

    // Ground at `base` metres rising `rise` per metre east; the lake's heights worked out over the whole terrain.
    private (HeightLayer Layer, LakeBuilder Builder) Build(float ground, float rise = 0f)
    {
        var layer = new HeightLayer(terrain, new RectInt(0, 0, 129, 129));
        for (int y = 0; y < 129; y++)
        {
            for (int x = 0; x < 129; x++)
            {
                int i = layer.IndexOf(x, y);
                layer.Base[i] = layer.Values[i] = layer.Original[i] = ground + x * rise;
            }
        }

        var builder = (LakeBuilder)FeatureBuilder.For(lake);
        builder.Prepare(new WorldSampler(new List<HeightLayer> { layer }));
        builder.Heights(layer);
        return (layer, builder);
    }

    private static float At(HeightLayer layer, float x, float z) => layer.Get(Mathf.RoundToInt(x + 64f), Mathf.RoundToInt(z + 64f));

    [Test]
    public void TheBasinIsDugToItsDepthAndTheShoreSealedOnFlatGround()
    {
        (HeightLayer layer, LakeBuilder builder) = Build(10f);
        Assert.AreEqual(10f - lake.BelowShore, builder.WaterLevel, 1e-3f, "the water just below the shore");
        Assert.AreEqual(builder.WaterLevel - lake.Depth, At(layer, 0f, 0f), 0.05f, "the middle at full depth");
        Assert.Less(At(layer, 14f, 0f), builder.WaterLevel, "just inside the shore: under water");
        Assert.Greater(At(layer, 17f, 0f), builder.WaterLevel, "just outside it: dry");
        Assert.AreEqual(10f, At(layer, 40f, 0f), 1e-3f, "beyond the bank: as it was");
    }

    [Test]
    public void OnASlopeTheWaterStandsBelowTheLowShoreAndTheBankHoldsIt()
    {
        (HeightLayer layer, LakeBuilder builder) = Build(10f, 0.15f); // 4.5 m higher on the east shore than the west
        float westShore = 10f + (64f - 15f) * 0.15f;
        Assert.AreEqual(westShore - lake.BelowShore, builder.WaterLevel, 0.1f, "the level from the lowest shore");
        for (float z = -14f; z <= 14f; z += 2f)
        {
            Assert.Greater(At(layer, -17f, z), builder.WaterLevel + 0.1f, $"the low west bank at z {z} holds the water");
        }

        Assert.Less(At(layer, 13f, 0f), builder.WaterLevel, "the high east side is dug below the water inside the shore");
    }

    [Test]
    public void TheWaterSheetLiesAtItsLevelFacingUp()
    {
        (HeightLayer _, LakeBuilder builder) = Build(10f);
        Transform root = lake.GeneratedRoot(true);
        builder.Objects(root, new BuildContext());
        Transform water = root.Find("Water");
        Assert.IsNotNull(water, "a water sheet");
        Assert.AreEqual(builder.WaterLevel, water.position.y, 1e-3f);
        Mesh mesh = water.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] v = mesh.vertices;
        int[] t = mesh.triangles;
        for (int i = 0; i < t.Length; i += 3)
        {
            Assert.Greater(Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).y, 0f, $"triangle {i / 3} faces up");
        }

        var surface = water.GetComponent<WaterSurface>();
        Assert.IsTrue(surface.IsStill && surface.HasShoreline);
        Assert.Less(surface.ShorelineDistance(Origin.x, Origin.z), 0f, "the middle is in the water");
        Assert.Greater(surface.ShorelineDistance(Origin.x + 18f, Origin.z), 0f, "past the shore is not");
    }

    [Test]
    public void AConcaveShoreIsCutIntoTrianglesThatCoverItExactly()
    {
        // A "C": a square with a notch cut into its east side.
        var c = new List<Vector2>
        {
            new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 3), new Vector2(4, 3), new Vector2(4, 7),
            new Vector2(10, 7), new Vector2(10, 10), new Vector2(0, 10),
        };
        List<(int A, int B, int C)> triangles = LakeBuilder.EarClip(c);
        Assert.AreEqual(c.Count - 2, triangles.Count);
        float area = triangles.Sum(tri => Mathf.Abs((c[tri.B].x - c[tri.A].x) * (c[tri.C].y - c[tri.A].y) -
                                                   (c[tri.B].y - c[tri.A].y) * (c[tri.C].x - c[tri.A].x)) * 0.5f);
        Assert.AreEqual(100f - 24f, area, 1e-3f, "the notch left out, nothing overlapping");
    }

    [Test]
    public void ARiverRunningInMeetsTheLakesLevelAndARebuildKeepsIt()
    {
        var riverObject = new GameObject("Test Inflow", typeof(SplineContainer));
        riverObject.SetActive(false);
        made.Add(riverObject);
        riverObject.transform.position = Origin;
        var river = riverObject.AddComponent<RiverFeature>();
        river.Configure(null, null, null, null, null);
        Spline spline = riverObject.GetComponent<SplineContainer>().Spline;
        spline.Clear();
        spline.Add(new BezierKnot(new float3(-45f, 0f, 0f)), TangentMode.Linear);
        spline.Add(new BezierKnot(new float3(-5f, 0f, 0f)), TangentMode.Linear); // ends in the lake
        lake.gameObject.SetActive(true);
        riverObject.SetActive(true);
        try
        {
            float FirstThenAgain(out float mouthBank, out float riverEnd)
            {
                // A build's order: the lake (15), then the river (20), on the same ground every time.
                var layer = new HeightLayer(terrain, new RectInt(0, 0, 129, 129));
                for (int i = 0; i < layer.Values.Length; i++) layer.Base[i] = layer.Values[i] = layer.Original[i] = 10f;
                var sampler = new WorldSampler(new List<HeightLayer> { layer });
                LakeBuilder.ThisBuild.Clear();
                var lakeBuilder = (LakeBuilder)FeatureBuilder.For(lake);
                lakeBuilder.Prepare(sampler);
                lakeBuilder.Heights(layer);
                var riverBuilder = (RiverBuilder)FeatureBuilder.For(river);
                riverBuilder.Prepare(sampler);
                riverBuilder.Heights(layer);
                mouthBank = At(layer, -16f, 0f); // the bank where the river crosses the shore
                riverEnd = riverBuilder.Surface[riverBuilder.Surface.Length - 1];
                Transform root = lake.GeneratedRoot(true);
                foreach (Transform old in root.Cast<Transform>().ToList()) Object.DestroyImmediate(old.gameObject);
                lakeBuilder.Objects(root, new BuildContext()); // its water, which the next build's river also sees
                return lakeBuilder.WaterLevel;
            }

            float first = FirstThenAgain(out float bank, out float end);
            Assert.AreEqual(first, end, 0.05f, "the river's water meets the lake's on the first build");
            Assert.Less(bank, first, "the river cuts through the bank to the water");
            float second = FirstThenAgain(out _, out _);
            Assert.AreEqual(first, second, 1e-3f, "a rebuild leaves the lake where it was");
        }
        finally
        {
            LakeBuilder.ThisBuild.Clear();
            lake.gameObject.SetActive(false);
        }
    }

    [Test]
    public void AShoreThatCrossesItselfMakesNoWater()
    {
        Spline spline = lake.Spline;
        spline.Clear();
        foreach (Vector2 p in new[] { new Vector2(-15f, -15f), new Vector2(15f, 15f), new Vector2(15f, -15f), new Vector2(-15f, 15f) }) // a bow tie
        {
            spline.Add(new BezierKnot(new float3(p.x, 0f, p.y)), TangentMode.Linear);
        }

        (HeightLayer layer, LakeBuilder builder) = Build(10f);
        Assert.IsTrue(builder.Crosses);
        Assert.AreEqual(10f, At(layer, 10f, 0f), 1e-3f, "nothing dug");
        Transform root = lake.GeneratedRoot(true);
        UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("crosses itself"));
        builder.Objects(root, new BuildContext());
        Assert.IsNull(root.Find("Water"), "no water over an unclear inside");
    }

    [Test]
    public void TheBankIsNoSteeperThanItMustBe()
    {
        (HeightLayer layer, LakeBuilder builder) = Build(10f, 0.15f);
        // The least slope that meets the ground by the bank's edge: from just above the water at the beach (1.5 m out)
        // to the ground at the edge; where the bank meets rising ground that ground's own slope (0.15) comes on top. The
        // review's render had 65°.
        float edge = 15f + lake.BankWidth;
        float needed = Mathf.Max(Mathf.Tan(35f * Mathf.Deg2Rad), (10f + (64f + edge) * 0.15f - (builder.WaterLevel + 0.25f)) / (lake.BankWidth - 1.5f));
        for (float x = 17f; x < edge; x += 1f)
        {
            float rise = At(layer, x + 1f, 0f) - At(layer, x, 0f);
            Assert.LessOrEqual(rise, needed + 0.15f + 0.01f, $"the east bank {x - 15f:0} m out: no steeper than it must be");
        }
    }

    [Test]
    public void AnIslandRisesFromTheLakesWaterAndKeepsItsTrees()
    {
        var islandObject = new GameObject("Test Island", typeof(SplineContainer));
        islandObject.SetActive(false);
        made.Add(islandObject);
        islandObject.transform.position = Origin;
        var island = islandObject.AddComponent<IslandFeature>();
        Spline spline = islandObject.GetComponent<SplineContainer>().Spline;
        spline.Clear();
        foreach (Vector2 p in new[] { new Vector2(-5f, -5f), new Vector2(5f, -5f), new Vector2(5f, 5f), new Vector2(-5f, 5f) })
        {
            spline.Add(new BezierKnot(new float3(p.x, 0f, p.y)), TangentMode.Linear);
        }

        spline.Closed = true;
        try
        {
            LakeBuilder.ThisBuild.Clear();
            IslandBuilder.ThisBuild.Clear();
            (HeightLayer layer, LakeBuilder lakeBuilder) = Build(10f); // the lake first, as a build orders them
            var islandBuilder = (IslandBuilder)FeatureBuilder.For(island);
            islandBuilder.Prepare(new WorldSampler(new List<HeightLayer> { layer }));
            islandBuilder.Heights(layer);

            float water = lakeBuilder.WaterLevel;
            Assert.AreEqual(water, islandBuilder.Level, 1e-3f, "this build's lake level");
            Assert.AreEqual(water + island.Height, At(layer, 0f, 0f), 0.05f, "its top above the water");
            Assert.Greater(At(layer, 4.5f, 0f), water, "its shore dry");
            Assert.Less(At(layer, 8f, 0f), water, "and under water a little way out");
            Assert.IsFalse(lakeBuilder.ClearsTree(new Vector2(Origin.x, Origin.z)), "the lake leaves its trees");
            Assert.Greater(lakeBuilder.EdgeDistance(new Vector2(Origin.x, Origin.z)), 3f, "forests may grow on it");
            Assert.IsTrue(lakeBuilder.ClearsTree(new Vector2(Origin.x + 10f, Origin.z)), "the open water stays clear");
        }
        finally
        {
            LakeBuilder.ThisBuild.Clear();
            IslandBuilder.ThisBuild.Clear();
        }
    }
}
