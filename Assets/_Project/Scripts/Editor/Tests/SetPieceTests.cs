using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>Set pieces: the footprint measured from the prefab and kept as the outline, the pad levelled to the middle of
/// the ground under it and blended back (turned with the object), the land beyond left alone, and the props stood on
/// the ground. On a sloped terrain far from anything, in the test runner's own scene.</summary>
public sealed class SetPieceTests
{
    private static readonly Vector3 Origin = new Vector3(4000f, 0f, 4000f);
    private const string Camp = "Assets/_Project/Prefabs/World/Haven Places/Charcoal Camp Scene.prefab";
    private readonly List<Object> made = new List<Object>();
    private Terrain terrain;
    private SetPieceFeature piece;

    [SetUp]
    public void SetUp()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        var data = new TerrainData { heightmapResolution = 129 };
        data.size = new Vector3(128f, 40f, 128f);
        var heights = new float[129, 129];
        for (int y = 0; y < 129; y++)
        {
            for (int x = 0; x < 129; x++)
            {
                heights[y, x] = (5f + x * 0.1f) / 40f; // rising 0.1 m per metre east
            }
        }

        data.SetHeights(0, 0, heights);
        GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
        terrainObject.transform.position = Origin - new Vector3(64f, 0f, 64f);
        terrain = terrainObject.GetComponent<Terrain>();
        made.Add(terrainObject);
        made.Add(data);
        var go = new GameObject("Test Set Piece", typeof(SplineContainer));
        go.SetActive(false); // built by hand here, not by the World Builder
        go.transform.position = Origin + Vector3.up * (5f + 64f * 0.1f);
        made.Add(go);
        piece = go.AddComponent<SetPieceFeature>();
        GameObject camp = AssetDatabase.LoadAssetAtPath<GameObject>(Camp);
        Assume.That(camp, Is.Not.Null);
        piece.Configure(camp);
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

    private (HeightLayer Layer, SetPieceBuilder Builder) Build()
    {
        var layer = new HeightLayer(terrain, new RectInt(0, 0, 129, 129));
        for (int y = 0; y < 129; y++)
        {
            for (int x = 0; x < 129; x++)
            {
                int i = layer.IndexOf(x, y);
                layer.Base[i] = layer.Values[i] = layer.Original[i] = 5f + x * 0.1f;
            }
        }

        var builder = (SetPieceBuilder)FeatureBuilder.For(piece);
        builder.Prepare(new WorldSampler(new List<HeightLayer> { layer }));
        builder.Heights(layer);
        return (layer, builder);
    }

    private static float At(HeightLayer layer, float x, float z) => layer.Get(Mathf.RoundToInt(x + 64f), Mathf.RoundToInt(z + 64f));

    [Test]
    public void ItsOutlineIsThePropsFootprintWithItsPadding()
    {
        Rect pad = piece.Pad;
        Rect own = SetPieceFeature.Measure(piece.Prefab);
        Assert.Greater(own.width, 2f, "the camp's props measured");
        Assert.AreEqual(own.xMin - piece.Padding, pad.xMin, 1e-3f);
        Assert.AreEqual(4, piece.Spline.Count);
        Assert.IsTrue(piece.Spline.Closed);
        Assert.AreEqual(pad.xMax, piece.Spline[1].Position.x, 1e-3f, "a corner of the outline on the pad's");
    }

    [Test]
    public void ThePadIsLevelledToTheMiddleOfTheGroundAndBlendsBack()
    {
        (HeightLayer layer, SetPieceBuilder builder) = Build();
        Assert.AreEqual(5f + 64f * 0.1f, builder.Target, 0.3f, "the middle height of the slope under it");
        Rect pad = piece.Pad;
        Assert.AreEqual(builder.Target, At(layer, pad.xMin + 0.5f, pad.center.y), 0.05f, "level at its west edge");
        Assert.AreEqual(builder.Target, At(layer, pad.xMax - 0.5f, pad.center.y), 0.05f, "and its east");
        float beyond = pad.xMax + piece.Blend + 2f;
        Assert.AreEqual(5f + (64f + beyond) * 0.1f, At(layer, beyond, pad.center.y), 0.11f, "the slope beyond the blend as it was");
    }

    [Test]
    public void TurnedItLevelsTheGroundItsPadTurnedTo()
    {
        piece.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
        Rect pad = piece.Pad;
        var builder = (SetPieceBuilder)FeatureBuilder.For(piece);
        // Its local +x now points south (-z in the world): a point that far south is on the pad, as far east is not
        // (when the pad is longer one way than the other).
        float reach = pad.xMax - 0.3f;
        Assert.AreEqual(1f, builder.Weight(new Vector2(Origin.x + pad.center.y, Origin.z - reach)), 1e-3f, "on the pad");
        float across = Mathf.Max(pad.yMax, -pad.yMin);
        if (reach > across + piece.Blend)
        {
            Assert.AreEqual(0f, builder.Weight(new Vector2(Origin.x + reach, Origin.z)), 1e-3f, "off it the other way");
        }
    }

    [Test]
    public void ItsPropsStandOnTheGroundWhereItIsNotLevelled()
    {
        var serialized = new SerializedObject(piece);
        serialized.FindProperty("level").floatValue = 0f; // the slope left as it is: the props must follow it
        serialized.ApplyModifiedPropertiesWithoutUndo();
        (HeightLayer _, SetPieceBuilder builder) = Build();
        Transform root = piece.GeneratedRoot(true);
        WorldGround.Scope = terrain.gameObject.scene;
        try
        {
            builder.Objects(root, new BuildContext());
        }
        finally
        {
            WorldGround.Scope = default;
        }

        Assert.AreEqual(1, root.childCount, "the camp, as one");
        int settled = 0;
        foreach (Transform prop in root.GetChild(0))
        {
            if (prop.GetComponentInChildren<Renderer>() == null) continue;
            float bottom = prop.position.y - GroundPlacement.BottomOffset(prop.gameObject);
            float ground = terrain.SampleHeight(prop.position) + terrain.transform.position.y;
            if (Mathf.Abs(bottom - ground) < 0.35f) settled++;
        }

        Assert.Greater(settled, 2, "props stood on the slope under them");
    }

    [Test]
    public void ARebuildKeepsThePropsAsTheyWereDressed()
    {
        (HeightLayer _, SetPieceBuilder builder) = Build();
        Transform first = piece.GeneratedRoot(true);
        WorldGround.Scope = terrain.gameObject.scene;
        try
        {
            builder.Objects(first, new BuildContext());
            GameObject camp = first.GetChild(0).gameObject;
            Transform dressed = camp.transform.GetChild(0);
            dressed.position += new Vector3(0.7f, 0f, 0f); // moved by hand
            Vector3 handPlaced = dressed.position;

            // A rebuild as the World Builder makes one: the old root set aside, the objects made into a fresh one.
            first.name = WorldFeature.GeneratedName + " (previous)";
            first.gameObject.SetActive(false);
            Transform fresh = piece.GeneratedRoot(true);
            ((SetPieceBuilder)FeatureBuilder.For(piece)).Prepare(new WorldSampler(new List<HeightLayer>()));
            builder.Objects(fresh, new BuildContext());
            Assert.AreEqual(1, fresh.childCount);
            Assert.AreSame(camp, fresh.GetChild(0).gameObject, "the same camp, not a new one (its save ids stay)");
            Assert.Less(Vector3.Distance(handPlaced, dressed.position), 1e-3f, "the hand-moved prop where it was put");
        }
        finally
        {
            WorldGround.Scope = default;
        }
    }

    [Test]
    public void ThePadsBankIsNoSteeperThanItMustBe()
    {
        (HeightLayer _, SetPieceBuilder builder) = Build();
        float high = builder.Target + 2f; // ground 2 m above the pad: 35° reaches it within the blend
        for (float d = 0.5f; d < piece.Blend; d += 0.5f)
        {
            float rise = builder.Bank(d, high) - builder.Bank(d - 0.5f, high);
            Assert.LessOrEqual(rise, 0.5f * Mathf.Tan(35f * Mathf.Deg2Rad) + 1e-3f, $"{d} m off the pad");
        }

        float cliff = builder.Target + 10f; // 10 m above: as steep as it must be to meet it at the blend's edge, no more
        Assert.AreEqual(cliff, builder.Bank(piece.Blend, cliff), 1e-3f);
        Assert.LessOrEqual(builder.Bank(1f, cliff) - builder.Target, 10f / piece.Blend * 1f + 1e-3f);
    }

    [Test]
    public void HiddenObjectsAndCoarseLodsDoNotWidenTheFootprint()
    {
        var root = new GameObject("Test Props");
        made.Add(root);
        GameObject shown = GameObject.CreatePrimitive(PrimitiveType.Cube);
        shown.transform.SetParent(root.transform, false);
        GameObject hidden = GameObject.CreatePrimitive(PrimitiveType.Cube);
        hidden.transform.SetParent(root.transform, false);
        hidden.transform.localPosition = new Vector3(40f, 0f, 0f);
        hidden.SetActive(false);
        GameObject coarse = GameObject.CreatePrimitive(PrimitiveType.Cube);
        coarse.transform.SetParent(root.transform, false);
        coarse.transform.localPosition = new Vector3(0f, 0f, 30f);
        var group = root.AddComponent<LODGroup>();
        group.SetLODs(new[] { new LOD(0.5f, new[] { shown.GetComponent<Renderer>() }), new LOD(0.1f, new[] { coarse.GetComponent<Renderer>() }) });
        Rect footprint = SetPieceFeature.Measure(root);
        Assert.AreEqual(1f, footprint.width, 1e-3f, "only the shown cube across");
        Assert.AreEqual(1f, footprint.height, 1e-3f, "and deep");
    }

    [Test]
    public void ReRollShowsAnotherLookAndNothingElseSwapsIt()
    {
        GameObject camp = piece.Prefab;
        GameObject other = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/World/Haven Places/Burnt Farmstead Scene.prefab");
        Assume.That(other, Is.Not.Null);
        var serialized = new SerializedObject(piece);
        SerializedProperty variants = serialized.FindProperty("variants");
        variants.arraySize = 1;
        variants.GetArrayElementAtIndex(0).objectReferenceValue = other;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Assert.AreSame(camp, piece.Prefab, "a variant added: the look it shows stays");

        Assert.IsTrue(piece.Reroll(new System.Random(3)));
        Assert.AreSame(other, piece.Prefab, "re-rolled: the other look");
        Rect own = SetPieceFeature.Measure(other);
        Assert.AreEqual(own.xMin - piece.Padding, piece.Pad.xMin, 1e-3f, "its footprint");

        serialized.Update();
        serialized.FindProperty("seed").intValue += 7;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Assert.AreSame(other, piece.Prefab, "a new seed does not swap it");
    }
}
