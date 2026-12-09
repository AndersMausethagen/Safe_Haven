using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>Walls and fences laid along a line: each span filled end to end, pieces long along x turned to run along it,
/// a fence tilting with the slope and a wall standing upright without floating, a gate on its knot, and a moved knot
/// leaving the other spans as they were. On a terrain far from anything, in the test runner's own scene.</summary>
public sealed class WallBuilderTests
{
    private static readonly Vector3 Origin = new Vector3(7000f, 0f, 7000f);
    private const string Ruins = "Assets/_Project/Art/World/Ruins/Prefabs/";
    private readonly List<Object> made = new List<Object>();
    private Terrain terrain;
    private WallFeature wall;
    private WallKit kit;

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

        kit = ScriptableObject.CreateInstance<WallKit>();
        made.Add(kit);
        var go = new GameObject("Test Wall", typeof(SplineContainer));
        go.SetActive(false); // built by hand here, not by the World Builder
        go.transform.position = Origin;
        made.Add(go);
        wall = go.AddComponent<WallFeature>();
        wall.Configure(kit);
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

    private static GameObject Load(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Ruins + name + ".prefab");

    private void Knots(params Vector3[] points)
    {
        Spline spline = wall.Spline;
        spline.Clear();
        foreach (Vector3 p in points)
        {
            spline.Add(new BezierKnot(new float3(p.x, p.y, p.z)), TangentMode.Linear);
        }

        wall.EnsureKnotIds();
    }

    private void Slope(float rise) // ground rising `rise` metres per metre east
    {
        var heights = new float[129, 129];
        for (int y = 0; y < 129; y++)
        {
            for (int x = 0; x < 129; x++)
            {
                heights[y, x] = (5f + x * rise) / 40f;
            }
        }

        terrain.terrainData.SetHeights(0, 0, heights);
    }

    /// <summary>Lays the wall; its pieces by key (W:span:i, P:knot, G:knot).</summary>
    private Dictionary<string, GameObject> Build()
    {
        Transform old = wall.GeneratedRoot(false);
        if (old != null) Object.DestroyImmediate(old.gameObject);
        Transform root = wall.GeneratedRoot(true);
        WorldGround.Scope = terrain.gameObject.scene;
        try
        {
            FeatureBuilder builder = FeatureBuilder.For(wall);
            builder.Prepare(new WorldSampler(new List<HeightLayer>()));
            builder.Objects(root, new BuildContext());
        }
        finally
        {
            WorldGround.Scope = default;
        }

        return root.Cast<Transform>().ToDictionary(t => t.name.Substring(t.name.LastIndexOf(FeatureEdits.Mark) + FeatureEdits.Mark.Length), t => t.gameObject);
    }

    // The piece's first-LOD meshes' box in the world.
    private static Bounds BoundsOf(GameObject piece)
    {
        LODGroup lods = piece.GetComponentInChildren<LODGroup>();
        Renderer[] renderers = lods != null ? lods.GetLODs()[0].renderers : piece.GetComponentsInChildren<Renderer>();
        Bounds b = renderers[0].bounds;
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        return b;
    }

    [Test]
    public void EachSpanIsFilledEndToEnd()
    {
        kit.Configure(new[] { Load("Stick Fence") }, null, null, 1f, false);
        Knots(Vector3.zero, new Vector3(20f, 0f, 0f), new Vector3(20f, 0f, 15f));
        Dictionary<string, GameObject> pieces = Build();

        // The first span runs east from the start: its pieces cover 0..20 m with no gaps.
        List<Bounds> span = pieces.Where(p => p.Key.StartsWith("W:")).Select(p => BoundsOf(p.Value))
                                  .Where(b => b.center.z < Origin.z + 1f).OrderBy(b => b.center.x).ToList();
        Assert.Greater(span.Count, 3, "sections along the first span");
        Assert.AreEqual(Origin.x, span[0].min.x, 0.05f, "starts at the first knot");
        Assert.AreEqual(Origin.x + 20f, span[span.Count - 1].max.x, 0.05f, "ends at the corner");
        for (int i = 1; i < span.Count; i++)
        {
            Assert.AreEqual(span[i - 1].max.x, span[i].min.x, 0.05f, $"section {i} meets the one before");
        }

        foreach (GameObject piece in pieces.Values)
        {
            float stretch = piece.transform.localScale.z;
            Assert.That(stretch, Is.InRange(0.8f, 1.2f), $"{piece.name} stretched within the kit's limit");
        }

        Assert.IsTrue(pieces.Values.Any(p => BoundsOf(p).center.z > Origin.z + 2f), "the second span, round the corner");
    }

    [Test]
    public void APieceLongAlongXIsTurnedToRunAlongTheLine()
    {
        GameObject skigard = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Raids/Compounds/Wall - Skigard.prefab");
        Assume.That(skigard, Is.Not.Null);
        kit.Configure(new[] { skigard }, null, null, 1f, false);
        Knots(Vector3.zero, new Vector3(0f, 0f, 16f)); // north
        foreach (GameObject piece in Build().Values)
        {
            Bounds b = BoundsOf(piece);
            Assert.Greater(b.size.z, 3f, $"{piece.name} long along the line");
            Assert.Less(b.size.x, 1f, $"{piece.name} thin across it");
            Assert.AreEqual(Origin.x, b.center.x, 0.3f, $"{piece.name} on the line");
        }
    }

    [Test]
    public void AFenceTiltsWithTheSlopeAndAWallStaysUprightWithoutFloating()
    {
        Slope(0.2f);
        Knots(new Vector3(-10f, 0f, 0f), new Vector3(10f, 0f, 0f));
        kit.Configure(new[] { Load("Stick Fence") }, null, null, 1f, false);
        foreach (GameObject piece in Build().Values)
        {
            float pitch = Vector3.Angle(piece.transform.up, Vector3.up);
            Assert.AreEqual(Mathf.Atan(0.2f) * Mathf.Rad2Deg, pitch, 1f, $"{piece.name} tilts with the ground");
        }

        kit.Configure(new[] { Load("Dry Stone Wall B") }, null, null, 0f, false);
        foreach (GameObject piece in Build().Values)
        {
            Assert.AreEqual(0f, Vector3.Angle(piece.transform.up, Vector3.up), 0.1f, $"{piece.name} upright");
            Bounds b = BoundsOf(piece);
            float lowEnd = terrain.SampleHeight(new Vector3(b.min.x, 0f, b.center.z)) + terrain.transform.position.y;
            Assert.LessOrEqual(b.min.y, lowEnd + 0.01f, $"{piece.name}: its low end on the ground, not above it");
        }
    }

    [Test]
    public void AGateStandsOnItsKnotAndTheSectionsStopShortOfIt()
    {
        kit.Configure(new[] { Load("Stick Fence") }, null, Load("Stick Fence Gate"), 1f, false);
        Knots(Vector3.zero, new Vector3(12f, 0f, 0f), new Vector3(24f, 0f, 0f));
        wall.KnotKinds.Resize(3);
        wall.KnotKinds[1] = (int)WallFeature.Knot.Gate;
        Dictionary<string, GameObject> pieces = Build();
        GameObject gatePiece = pieces.FirstOrDefault(p => p.Key.StartsWith("G:")).Value;
        Assert.IsNotNull(gatePiece, "a gate at the middle knot");
        Bounds gate = BoundsOf(gatePiece);
        Assert.AreEqual(Origin.x + 12f, gate.center.x, 0.3f, "centred on it");
        foreach (KeyValuePair<string, GameObject> section in pieces.Where(p => p.Key.StartsWith("W:")))
        {
            Bounds b = BoundsOf(section.Value);
            Assert.IsTrue(b.max.x <= gate.min.x + 0.1f || b.min.x >= gate.max.x - 0.1f, $"{section.Key} clear of the gate");
        }
    }

    [Test]
    public void MovingTheLastKnotLeavesTheFirstSpanAsItWas()
    {
        kit.Configure(new[] { Load("Stick Fence"), Load("Wattle Fence") }, null, null, 1f, true);
        Knots(Vector3.zero, new Vector3(20f, 0f, 0f), new Vector3(30f, 0f, 10f));
        var first = Build().Where(p => BoundsOf(p.Value).center.z < Origin.z + 1f && BoundsOf(p.Value).max.x < Origin.x + 20.5f)
                           .ToDictionary(p => p.Key, p => (p.Value.transform.position, p.Value.name)); // the first span's, west of the corner
        Assert.Greater(first.Count, 3);

        BezierKnot last = wall.Spline[2];
        last.Position = new float3(28f, 0f, 18f);
        wall.Spline[2] = last;
        Dictionary<string, GameObject> after = Build();
        foreach (var spot in first)
        {
            Assert.IsTrue(after.ContainsKey(spot.Key), $"{spot.Key} still laid");
            Assert.AreEqual(spot.Value.name, after[spot.Key].name, $"{spot.Key} the same piece");
            Assert.Less(Vector3.Distance(spot.Value.position, after[spot.Key].transform.position), 0.01f, $"{spot.Key} where it was");
        }
    }

    [TestCase(4.6f, 1)] // 1.3 pieces: one stretched rather than two squeezed to 65 %
    [TestCase(5.3f, 2)] // 1.5 pieces: two squeezed to 75 %
    public void AShortSpanIsFilledExactlyAndNothingRunsPastItsKnot(float length, int count)
    {
        kit.Configure(new[] { Load("Stick Fence") }, null, null, 1f, false);
        Knots(Vector3.zero, new Vector3(length, 0f, 0f));
        List<Bounds> pieces = Build().Values.Select(BoundsOf).OrderBy(b => b.center.x).ToList();
        Assert.AreEqual(count, pieces.Count);
        Assert.AreEqual(Origin.x, pieces[0].min.x, 0.05f, "from the first knot");
        Assert.AreEqual(Origin.x + length, pieces[pieces.Count - 1].max.x, 0.05f, "to the last, not past it");
    }

    [Test]
    public void SectionsShareTheirEndPostThroughABareKnot()
    {
        kit.Configure(new[] { Load("Stick Fence") }, null, null, 1f, false, -0.59f);
        Knots(Vector3.zero, new Vector3(14f, 0f, 0f), new Vector3(14f, 0f, 10f));
        List<Bounds> pieces = Build().Values.Select(BoundsOf).ToList();
        Bounds east = pieces.Where(b => b.center.z < Origin.z + 1f).OrderBy(b => b.max.x).Last();
        Bounds north = pieces.Where(b => b.center.x > Origin.x + 13f).OrderBy(b => b.min.z).First();
        Assert.AreEqual(Origin.x + 14f + 0.295f, east.max.x, 0.1f, "the first span reaches past the corner by half the overlap");
        Assert.AreEqual(Origin.z - 0.295f, north.min.z, 0.1f, "and the second starts as far before it");
        Assert.AreEqual(Origin.x, pieces.Min(b => b.min.x), 0.05f, "the line's own end is not overreached");
    }

    [Test]
    public void AKnotInsertedElsewhereLeavesTheOtherSpansAlone()
    {
        kit.Configure(new[] { Load("Stick Fence"), Load("Wattle Fence") }, null, null, 1f, true);
        Knots(Vector3.zero, new Vector3(20f, 0f, 0f), new Vector3(30f, 0f, 10f));
        var far = Build().Where(p => BoundsOf(p.Value).center.x > Origin.x + 21f)
                         .ToDictionary(p => p.Key, p => (p.Value.transform.position, p.Value.name));
        Assert.Greater(far.Count, 1, "pieces on the last span");

        wall.Spline.Insert(1, new BezierKnot(new float3(10f, 0f, 2f)), TangentMode.Linear); // a knot in the first span
        foreach (KnotValues values in wall.AllPerKnot) values.Insert(1, wall.Spline.Count, wall.NewKnotValue(values)); // as WorldBuilder.OnSplineChanged does
        Dictionary<string, GameObject> after = Build();
        foreach (var spot in far)
        {
            Assert.IsTrue(after.ContainsKey(spot.Key), $"{spot.Key} keeps its spot");
            Assert.AreEqual(spot.Value.name, after[spot.Key].name, $"{spot.Key} the same piece");
            Assert.Less(Vector3.Distance(spot.Value.position, after[spot.Key].transform.position), 0.01f, $"{spot.Key} where it was");
        }
    }

    [Test]
    public void EditingTheKitChangesTheWallsFingerprint()
    {
        kit.Configure(new[] { Load("Stick Fence") }, null, null, 1f, false);
        Knots(Vector3.zero, new Vector3(10f, 0f, 0f));
        string before = WorldBuilder.Hash(wall);
        kit.Configure(new[] { Load("Stick Fence") }, null, null, 0.5f, false);
        Assert.AreNotEqual(before, WorldBuilder.Hash(wall), "a changed kit lays the wall again");
    }

    [Test]
    public void NewKnotsGetAPostAndAGateWithoutAPieceIsLeftOpen()
    {
        KnotValues kinds = wall.KnotKinds;
        kinds.Resize(2);
        kinds[1] = (int)WallFeature.Knot.Gate;
        kinds.Insert(2, 3, wall.NewKnotValue(kinds)); // added after the gate end (as WorldBuilder.OnSplineChanged does)
        kinds.Insert(1, 4, wall.NewKnotValue(kinds)); // and between
        Assert.AreEqual(1f, kinds[3], "an end knot after a gate is a post");
        Assert.AreEqual(1f, kinds[1], "a knot inserted between is a post");

        kit.Configure(new[] { Load("Stick Fence") }, null, null, 1f, false); // no gate piece
        Knots(Vector3.zero, new Vector3(12f, 0f, 0f), new Vector3(24f, 0f, 0f));
        kinds.Resize(0);
        kinds.Resize(3);
        kinds[1] = (int)WallFeature.Knot.Gate;
        List<Bounds> pieces = Build().Values.Select(BoundsOf).ToList();
        float half = wall.OpeningWidth * 0.5f;
        Assert.IsTrue(pieces.All(b => b.max.x <= Origin.x + 12f - half + 0.05f || b.min.x >= Origin.x + 12f + half - 0.05f),
            "an opening at the gate knot");
    }

    [Test]
    public void MovingAKnotALittleOrTheWholeWallKeepsEveryPiecesSpot()
    {
        kit.Configure(new[] { Load("Stick Fence"), Load("Wattle Fence") }, null, null, 1f, true);
        Knots(Vector3.zero, new Vector3(20f, 0f, 0f), new Vector3(30f, 0f, 10f));
        var before = Build().ToDictionary(p => p.Key, p => p.Value.name);

        BezierKnot middle = wall.Spline[1];
        middle.Position += new float3(0.03f, 0f, 0.03f); // nudged
        wall.Spline[1] = middle;
        wall.transform.position += new Vector3(3f, 0f, 0f); // and the whole wall moved
        Dictionary<string, GameObject> after = Build();
        CollectionAssert.AreEquivalent(before.Keys, after.Keys, "the same spots");
        foreach (var spot in before)
        {
            Assert.AreEqual(spot.Value, after[spot.Key].name, $"{spot.Key} the same piece");
        }
    }

    // The bend itself (BendAlongLine), on a 4 m long box: a bow 1 m across at its middle moves the middle's vertices across
    // and leaves its ends; taking the bend off gives its own mesh back; a straight bend makes no copy.
    [Test]
    public void ABend_MovesTheMiddleAcross_LeavesTheEnds_AndGivesItsMeshBack()
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        made.Add(box);
        box.transform.position = Origin;
        box.transform.localScale = new Vector3(0.4f, 1f, 4f);
        Mesh own = box.GetComponent<MeshFilter>().sharedMesh;
        BendAlongLine bend = box.AddComponent<BendAlongLine>();

        bend.Set(Quaternion.identity, new Vector3[5]);
        Assert.IsFalse(bend.IsBent, "a straight bend makes no copy");
        Assert.AreSame(own, box.GetComponent<MeshFilter>().sharedMesh);

        bend.Set(Quaternion.identity, new[] { Vector3.zero, new Vector3(0.75f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0.75f, 0f, 0f), Vector3.zero });
        Assert.IsTrue(bend.IsBent);
        Mesh bent = box.GetComponent<MeshFilter>().sharedMesh;
        Assert.AreNotSame(own, bent);
        Assert.AreSame(bent, box.GetComponent<MeshCollider>() != null ? box.GetComponent<MeshCollider>().sharedMesh : bent, "its collider bent alike");
        Matrix4x4 toWorld = box.transform.localToWorldMatrix;
        Vector3[] before = own.vertices, after = bent.vertices;
        for (int v = 0; v < before.Length; v++)
        {
            Vector3 a = toWorld.MultiplyPoint3x4(before[v]), b = toWorld.MultiplyPoint3x4(after[v]);
            float alongFromMiddle = Mathf.Abs(a.z - Origin.z);
            if (alongFromMiddle > 1.99f)
            {
                Assert.AreEqual(a.x, b.x, 0.01f, "an end stays put");
            }
            else if (alongFromMiddle < 0.01f)
            {
                Assert.AreEqual(a.x + 1f, b.x, 0.01f, "the middle moves 1 m across");
            }
        }

        bend.Unbend();
        Assert.AreSame(own, box.GetComponent<MeshFilter>().sharedMesh, "its own mesh back");
        Assert.IsTrue(bent == null, "the bent copy gone");
    }

    // A wall along a curving line: its sections bend onto the line (their middles on it), where straight ones cut across.
    [Test]
    public void ACurvingWall_BendsItsSectionsOntoTheLine()
    {
        kit.Configure(new[] { Load("Stick Fence") }, null, null, 1f, false);
        Spline spline = wall.Spline;
        spline.Clear();
        // A quarter circle of 12 m radius, its middle knot smooth.
        foreach (Vector3 p in new[] { new Vector3(0f, 0f, 0f), new Vector3(12f * (1f - Mathf.Cos(Mathf.PI / 4f)), 0f, 12f * Mathf.Sin(Mathf.PI / 4f)), new Vector3(12f, 0f, 12f) })
        {
            spline.Add(new BezierKnot(new float3(p.x, p.y, p.z)), TangentMode.AutoSmooth);
        }

        wall.EnsureKnotIds();
        float Error(Dictionary<string, GameObject> pieces)
        {
            float worst = 0f;
            WallBuilder.Run run = WallBuilder.Measure(Load("Stick Fence"), 0f);
            foreach (GameObject piece in pieces.Where(p => p.Key.StartsWith("W:")).Select(p => p.Value))
            {
                LODGroup lods = piece.GetComponentInChildren<LODGroup>();
                MeshFilter filter = (lods != null ? lods.GetLODs()[0].renderers[0] : piece.GetComponentInChildren<Renderer>()).GetComponent<MeshFilter>();
                Matrix4x4 toRoot = piece.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Vector3[] vertices = filter.sharedMesh.vertices;
                float[] along = vertices.Select(v => (run.Turn * Vector3.Scale(piece.transform.localScale, toRoot.MultiplyPoint3x4(v))).z).ToArray();
                float lo = along.Min(), hi = along.Max(), mid = (lo + hi) * 0.5f;
                Vector3 sum = Vector3.zero;
                int count = 0;
                for (int v = 0; v < vertices.Length; v++)
                {
                    if (Mathf.Abs(along[v] - mid) > (hi - lo) * 0.1f) continue;
                    sum += filter.transform.TransformPoint(vertices[v]);
                    count++;
                }

                Vector3 middle = sum / Mathf.Max(1, count) - Origin;
                SplineUtility.GetNearestPoint(spline, new float3(middle.x, 0f, middle.z), out float3 nearest, out float _);
                worst = Mathf.Max(worst, Vector2.Distance(new Vector2(middle.x, middle.z), new Vector2(nearest.x, nearest.z)));
            }

            return worst;
        }

        Dictionary<string, GameObject> bent = Build();
        Assert.IsTrue(bent.Where(p => p.Key.StartsWith("W:")).All(p => p.Value.GetComponent<BendAlongLine>() != null), "every section bends");
        float bentError = Error(bent);

        var straightKit = new SerializedObject(kit);
        straightKit.FindProperty("bend").floatValue = 0f;
        straightKit.ApplyModifiedPropertiesWithoutUndo();
        Dictionary<string, GameObject> straight = Build();
        Assert.IsTrue(straight.Values.All(p => p.GetComponent<BendAlongLine>() == null), "a kit that does not bend adds nothing");
        float straightError = Error(straight);

        Assert.Less(bentError, 0.08f, "bent sections' middles on the line");
        Assert.Less(bentError, straightError * 0.5f, $"bent {bentError:0.000} m off the line, straight {straightError:0.000} m");
    }

    // A kit that bends copies its sections' meshes in the built game, where only a model with Read/Write on can be copied:
    // without it a wall would bend in the Editor and stand straight in the game.
    [Test]
    public void EveryBendingKit_HasItsSectionsModelsReadable()
    {
        int checkedModels = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:WallKit"))
        {
            var bendingKit = AssetDatabase.LoadAssetAtPath<WallKit>(AssetDatabase.GUIDToAssetPath(guid));
            if (!bendingKit.Bends) continue;
            foreach (WallKit.Piece piece in bendingKit.Sections.Where(p => p.prefab != null))
            {
                foreach (MeshFilter filter in piece.prefab.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null))
                {
                    Assert.IsTrue(filter.sharedMesh.isReadable, $"{bendingKit.name}: {AssetDatabase.GetAssetPath(filter.sharedMesh)} needs Read/Write on");
                    checkedModels++;
                }
            }
        }

        Assert.Greater(checkedModels, 0, "bending kits' models found");
    }
}
