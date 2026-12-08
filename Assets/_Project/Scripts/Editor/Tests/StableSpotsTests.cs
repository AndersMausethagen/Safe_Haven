using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>Stable Spots: a feature's objects come from spots of their own, so moving one knot leaves the objects of the
/// other spans exactly as they were, and hand edits (a spot cleared, an object moved) are kept through a rebuild. On a
/// flat terrain far from anything, in the test runner's own scene.</summary>
public sealed class StableSpotsTests
{
    private static readonly Vector3 Origin = new Vector3(6000f, 0f, 6000f);
    private const string Rock = "Assets/_Project/Art/World/Props/Shard Rock/Shard Rock A.prefab";
    private readonly List<Object> made = new List<Object>();
    private PathFeature path;
    private ScatterPalette palette;

    [SetUp]
    public void SetUp()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        var data = new TerrainData { heightmapResolution = 33 };
        data.size = new Vector3(200f, 10f, 200f);
        GameObject terrain = Terrain.CreateTerrainGameObject(data);
        terrain.transform.position = Origin - new Vector3(100f, 0f, 100f);
        made.Add(terrain);
        made.Add(data);

        palette = ScriptableObject.CreateInstance<ScatterPalette>();
        palette.name = "Test Edge Stones";
        palette.spacing = 0.5f;
        palette.entries.Add(new ScatterPalette.Entry { prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Rock), scale = new Vector2(0.4f, 0.5f) });
        made.Add(palette);

        var go = new GameObject("Test Path", typeof(SplineContainer));
        go.SetActive(false); // built by hand here, not by the World Builder
        go.transform.position = Origin;
        made.Add(go);
        path = go.AddComponent<PathFeature>();
        var serialized = new SerializedObject(path);
        serialized.FindProperty("stableSpots").boolValue = true;
        serialized.FindProperty("edgeScatter").objectReferenceValue = palette;
        serialized.FindProperty("edgeScatterPer10m").floatValue = 8f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Spline spline = go.GetComponent<SplineContainer>().Spline;
        spline.Clear();
        foreach (float x in new[] { -40f, 0f, 40f })
        {
            spline.Add(new BezierKnot(new float3(x, 0f, 0f)), TangentMode.Linear);
        }

        path.EnsureKnotIds(); // as Stable Spots gives its knots ids

        Physics.SyncTransforms();
    }

    [TearDown]
    public void TearDown()
    {
        // The edits are recorded for Undo: their records go before the objects do (an Undo record left pointing at a
        // destroyed object crashed the Editor when the test runner reverted it).
        foreach (Object o in made)
        {
            if (o is GameObject go && go != null)
            {
                foreach (Component c in go.GetComponentsInChildren<Component>(true))
                {
                    Undo.ClearUndo(c);
                }

                foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                {
                    Undo.ClearUndo(t.gameObject);
                }
            }
            else if (o != null)
            {
                Undo.ClearUndo(o);
            }
        }

        foreach (Object o in made)
        {
            if (o != null)
            {
                Object.DestroyImmediate(o);
            }
        }

        made.Clear();
    }

    private static void Near(Vector3 expected, Vector3 actual, string message) =>
        Assert.Less(Vector3.Distance(expected, actual), 0.01f, $"{message}: {expected} vs {actual}"); // resampling the line moves points by float noise (mm at 6 km)

    /// <summary>Builds the path's objects into a fresh Generated root (the old one removed), as a rebuild does.</summary>
    private Dictionary<string, Transform> Build()
    {
        Transform old = path.GeneratedRoot(false);
        if (old != null)
        {
            foreach (Transform t in old.GetComponentsInChildren<Transform>(true))
            {
                Undo.ClearUndo(t.gameObject);
                Undo.ClearUndo(t);
            }

            Object.DestroyImmediate(old.gameObject);
        }

        Transform root = path.GeneratedRoot(true);
        FeatureBuilder builder = FeatureBuilder.For(path);
        builder.Prepare(new WorldSampler(new List<HeightLayer>()));
        var context = new BuildContext();
        context.Builders.Add(builder);
        FeatureEdits.BeginBuild(path);
        try
        {
            builder.Objects(root, context);
        }
        finally
        {
            FeatureEdits.EndBuild();
        }

        return root.GetComponentsInChildren<Transform>().Where(t => t.parent == root)
            .ToDictionary(t => FeatureEdits.Owner(t.gameObject).Key ?? t.name, t => t);
    }

    // A spot of the span from knot `span` to the next (spans are named by their knots' ids).
    private bool InSpan(string key, int span) => key.Split(':')[1] == path.SpanName(span, span + 1);

    [Test]
    public void MovingOneKnotLeavesTheOtherSpansObjectsAsTheyWere()
    {
        // Over many seeds (a new feature gets a random one): a spot at its spacing limit must not tip to its next try when
        // another span changes (the whole line resampled moved every span a little, and now and then that tipped one).
        for (int seed = 1; seed <= 12; seed++)
        {
            var serialized = new SerializedObject(path);
            serialized.FindProperty("seed").intValue = seed;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Spline spline = path.Spline;
            BezierKnot last = spline[2];
            last.Position = new float3(40f, 0f, 0f);
            spline[2] = last;

            Dictionary<string, Transform> before = Build();
            var firstSpan = before.Where(p => InSpan(p.Key, 0)).ToDictionary(p => p.Key, p => p.Value.position);
            Assert.Greater(firstSpan.Count, 3, "stones along the first span");

            last.Position = new float3(40f, 0f, 25f); // the end swings away
            spline[2] = last;
            Dictionary<string, Transform> after = Build();

            foreach (KeyValuePair<string, Vector3> spot in firstSpan)
            {
                Assert.IsTrue(after.ContainsKey(spot.Key), $"seed {seed}: {spot.Key} is still made");
                Near(spot.Value, after[spot.Key].position, $"seed {seed}: {spot.Key} did not move");
            }
        }
    }

    [Test]
    public void ASurfaceChosenByHand_IsKeptThroughARebuild_AndTheFeaturesOwnCoversTheRest()
    {
        string[] choices = PropSurfaces.Choices(new[] { AssetDatabase.LoadAssetAtPath<GameObject>(Rock) });
        Assume.That(choices.Length, Is.GreaterThan(1), "the rock has another surface to wear");
        string surface = choices[1];
        Dictionary<string, Transform> first = Build();
        string key = first.Keys.First(k => InSpan(k, 0));
        GameObject stone = first[key].gameObject;
        Assert.Greater(PropSurfaces.Apply(stone, surface), 0);
        Assert.IsTrue(FeatureEdits.Surfaced(stone, surface), "kept as the spot's hand edit");

        Dictionary<string, Transform> after = Build();
        Assert.AreEqual(surface, PropSurfaces.Current(after[key].gameObject), "made again in it (it used to come back as made)");
        string other = after.Keys.First(k => k != key);
        Assert.AreEqual(PropSurfaces.AsMade, PropSurfaces.Current(after[other].gameObject), "the others as made");

        // The feature's own surface: every object in it, but the one a hand chose otherwise.
        Assert.Greater(PropSurfaces.Apply(after[key].gameObject, PropSurfaces.AsMade), -1);
        FeatureEdits.Surfaced(after[key].gameObject, PropSurfaces.AsMade);
        var serialized = new SerializedObject(path);
        serialized.FindProperty("propSurface").stringValue = surface;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Dictionary<string, Transform> covered = Build();
        FeatureEdits.ApplyFeatureSurface(path, path.GeneratedRoot(false));
        Assert.AreEqual(surface, PropSurfaces.Current(covered[other].gameObject), "the feature's surface on its stones");
    }

    [Test]
    public void HandEditsAreKeptThroughARebuild()
    {
        Dictionary<string, Transform> first = Build();
        string[] keys = first.Keys.Where(k => InSpan(k, 0)).Take(2).ToArray();
        GameObject cleared = first[keys[0]].gameObject, moved = first[keys[1]].gameObject;
        Vector3 builtAt = moved.transform.position;

        Assert.IsTrue(FeatureEdits.Exclude(cleared));
        Undo.ClearUndo(cleared);
        Object.DestroyImmediate(cleared);
        Matrix4x4 before = moved.transform.localToWorldMatrix;
        moved.transform.position += new Vector3(1f, 0f, 0f);
        Assert.IsTrue(FeatureEdits.Moved(moved, before));

        Dictionary<string, Transform> second = Build();
        Assert.IsFalse(second.ContainsKey(keys[0]), "the cleared spot stays clear");
        Near(builtAt + new Vector3(1f, 0f, 0f), second[keys[1]].position, "the moved one keeps its move");
        Assert.AreEqual((2, 0), FeatureEdits.Count(path), "both edits found their spots");
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator DeletingOneWithTheDeleteKeyClearsItsSpot()
    {
        Dictionary<string, Transform> first = Build();
        string key = first.Keys.First(k => InSpan(k, 0));
        Object[] selectionBefore = Selection.objects;
        Selection.activeGameObject = first[key].gameObject; // the Delete key and the Hierarchy delete what is selected
        yield return null;
        Undo.DestroyObjectImmediate(first[key].gameObject); // as they do
        Selection.objects = selectionBefore;
        yield return null; // Unity reports the change after the frame
        yield return null;
        GeneratedEdits edits = path.GetComponent<GeneratedEdits>();
        Assert.IsNotNull(edits, "the deletion was recorded");
        Assert.IsTrue(edits.Edits.Any(e => e.key == key && e.excluded), "as a cleared spot");
        Assert.IsFalse(Build().ContainsKey(key), "which the rebuild keeps clear");
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator AStaleRecordNeverClearsSpotsOnAGuess()
    {
        Dictionary<string, Transform> first = Build();
        string[] keys = first.Keys.Where(k => InSpan(k, 0)).Take(4).ToArray();
        // Three go without Unity hearing of it (as an undone build's objects can): the record still lists them.
        for (int i = 0; i < 3; i++)
        {
            Undo.ClearUndo(first[keys[i]].gameObject);
            Object.DestroyImmediate(first[keys[i]].gameObject);
        }

        Undo.DestroyObjectImmediate(first[keys[3]].gameObject); // one deleted by hand
        yield return null;
        yield return null;
        GeneratedEdits edits = path.GetComponent<GeneratedEdits>();
        Assert.IsTrue(edits == null || edits.Edits.Count(e => e.excluded) == 0,
            "four spots missing for one deletion: the record is stale, so none is cleared on a guess");
    }

    [Test]
    public void ASpotsRandomNumbersAreItsOwn()
    {
        Assert.AreEqual(SpotRandom.For(7, 1, 2, 3).Next(), SpotRandom.For(7, 1, 2, 3).Next(), "the same spot, the same numbers");
        Assert.AreNotEqual(SpotRandom.For(7, 1, 2, 3).Next(), SpotRandom.For(7, 1, 2, 4).Next(), "the next spot, others");
        Assert.AreNotEqual(SpotRandom.For(7, 1, 2, 3).Next(), SpotRandom.For(8, 1, 2, 3).Next(), "another seed, others");
        Assert.AreEqual(SpotRandom.Hash("River Stones"), SpotRandom.Hash("River Stones"));
    }

    [Test]
    public void AKnotInsertedInOneSpanLeavesTheOtherSpansSpotsAndKeys()
    {
        Dictionary<string, Transform> before = Build();
        // Beyond a stone's reach of the shared knot (x 0): right beside it the new span's stones may take a spot's room.
        var second = before.Where(p => InSpan(p.Key, 1) && p.Value.position.x > Origin.x + 5f).ToDictionary(p => p.Key, p => p.Value.position);
        Assert.Greater(second.Count, 3, "stones along the second span");

        path.Spline.Insert(1, new BezierKnot(new float3(-20f, 0f, 6f)), TangentMode.Linear); // into the first span
        foreach (KnotValues values in path.AllPerKnot) values.Insert(1, path.Spline.Count, path.NewKnotValue(values)); // as WorldBuilder does
        Dictionary<string, Transform> after = Build();
        foreach (KeyValuePair<string, Vector3> spot in second)
        {
            Assert.IsTrue(after.ContainsKey(spot.Key), $"{spot.Key} keeps its key");
            Near(spot.Value, after[spot.Key].position, $"{spot.Key} did not move");
        }
    }

    [Test]
    public void GivingTheKnotsIdsKeepsEverySpotAsItWas()
    {
        var serialized = new SerializedObject(path);
        serialized.FindProperty("knotIds").FindPropertyRelative("values").ClearArray(); // a line from before ids
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var before = Build().ToDictionary(p => p.Key, p => p.Value.position);

        path.EnsureKnotIds(); // as the first edit of its spline gives them
        Dictionary<string, Transform> after = Build();
        CollectionAssert.AreEquivalent(before.Keys, after.Keys, "the same spot names: their hand edits still find them");
        foreach (KeyValuePair<string, Vector3> spot in before)
        {
            Near(spot.Value, after[spot.Key].position, $"{spot.Key} where it was");
        }
    }

    [Test]
    public void ATwoKnotLoopsSpansHaveNamesOfTheirOwn()
    {
        Spline spline = path.Spline;
        spline.RemoveAt(2);
        spline.Closed = true;
        var serialized = new SerializedObject(path);
        serialized.FindProperty("knotIds").FindPropertyRelative("values").ClearArray();
        serialized.ApplyModifiedPropertiesWithoutUndo();
        path.EnsureKnotIds();
        Assert.AreNotEqual(path.SpanName(0, 1), path.SpanName(1, 0), "there and back are two spans");
    }
}
