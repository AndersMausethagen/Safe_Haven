using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>World: Select works on the tools' own props only, keeps to one kind when asked, finds the floating ones
/// (Unreal's Select Invalid), and its Reapply, Replace and Thin out change only what they should. In the test runner's
/// own untitled scene (or, when a saved scene is active, one opened beside it); everything made is removed after.</summary>
public sealed class WorldSelectTests
{
    private const string RockA = "Assets/_Project/Art/World/Props/Shard Rock/Shard Rock A.prefab";
    private const string RockB = "Assets/_Project/Art/World/Props/Shard Rock/Shard Rock B.prefab";
    private Scene scene;
    private Scene before;
    private bool opened;
    private readonly List<GameObject> made = new List<GameObject>();
    private GameObject rockA;
    private GameObject rockB;
    private bool sizeBefore, turnBefore, leanBefore, groundBefore;

    [SetUp]
    public void OpenScene()
    {
        before = SceneManager.GetActiveScene();
        opened = !string.IsNullOrEmpty(before.path); // never put test objects into a saved scene
        scene = opened ? EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive) : before;
        SceneManager.SetActiveScene(scene);
        Assert.IsNull(PrefabPlacer.PropsFolder(scene), "the test scene starts without placed props");
        rockA = AssetDatabase.LoadAssetAtPath<GameObject>(RockA);
        rockB = AssetDatabase.LoadAssetAtPath<GameObject>(RockB);
        Assert.IsNotNull(rockA, RockA);
        Assert.IsNotNull(rockB, RockB);
        (sizeBefore, turnBefore, leanBefore, groundBefore) = (WorldSelect.ReapplySize, WorldSelect.ReapplyTurn, WorldSelect.ReapplyLean, WorldSelect.ReapplyGround);

        // Flat ground far from anything, at y = 0.
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        made.Add(ground);
        ground.name = "Ground";
        ground.transform.position = new Vector3(8000f, -0.5f, 8000f);
        ground.transform.localScale = new Vector3(200f, 1f, 200f);
        Physics.SyncTransforms();
    }

    [TearDown]
    public void CloseScene()
    {
        (WorldSelect.ReapplySize, WorldSelect.ReapplyTurn, WorldSelect.ReapplyLean, WorldSelect.ReapplyGround) = (sizeBefore, turnBefore, leanBefore, groundBefore);
        foreach (GameObject go in made)
        {
            if (go != null)
            {
                Object.DestroyImmediate(go);
            }
        }

        made.Clear();
        if (opened)
        {
            SceneManager.SetActiveScene(before);
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private GameObject Put(GameObject prefab, Transform parent, Vector3 offset)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        if (parent == null)
        {
            made.Add(instance);
        }

        instance.transform.SetParent(parent, false);
        instance.transform.position = new Vector3(8000f, 0f, 8000f) + offset;
        GroundPlacement.Drop(instance.transform, false, 0f);
        Physics.SyncTransforms();
        return instance;
    }

    private (Transform Placed, Transform Painted) Folders()
    {
        var placed = new GameObject("Level Props");
        SceneManager.MoveGameObjectToScene(placed, scene);
        var scatter = new GameObject(ScatterBrush.RootName);
        SceneManager.MoveGameObjectToScene(scatter, scene);
        made.Add(placed);
        made.Add(scatter);
        var palette = new GameObject("Rocks and Logs");
        palette.transform.SetParent(scatter.transform, false);
        return (placed.transform, palette.transform);
    }

    [Test]
    public void OnlyTheToolsPropsCanBeSelected()
    {
        (Transform placed, Transform painted) = Folders();
        GameObject a = Put(rockA, placed, Vector3.zero);
        GameObject b = Put(rockB, painted, new Vector3(3f, 0f, 0f));
        GameObject loose = Put(rockA, null, new Vector3(1f, 0f, 1f)); // not put there by a tool

        List<GameObject> props = WorldSelect.Props(scene);
        CollectionAssert.AreEquivalent(new[] { a, b }, props);
        CollectionAssert.DoesNotContain(WorldSelect.InCircle(props, a.transform.position, 10f), loose);
    }

    [Test]
    public void TheBrushCanKeepToOneKind()
    {
        (Transform placed, Transform painted) = Folders();
        GameObject a1 = Put(rockA, placed, Vector3.zero);
        GameObject a2 = Put(rockA, painted, new Vector3(2f, 0f, 0f));
        Put(rockB, painted, new Vector3(-2f, 0f, 0f));
        Put(rockA, placed, new Vector3(30f, 0f, 0f)); // outside the circle

        List<GameObject> props = WorldSelect.Props(scene);
        Assert.AreEqual(3, WorldSelect.InCircle(props, a1.transform.position, 5f).Count);
        CollectionAssert.AreEquivalent(new[] { a1, a2 }, WorldSelect.InCircle(props, a1.transform.position, 5f, WorldSelect.KindOf(a1)),
            "a placed and a painted Shard Rock A are one kind");
        Assert.AreEqual(3, WorldSelect.AllLike(new[] { a1 }, props).Count, "every Shard Rock A in the scene");
    }

    [Test]
    public void FloatingPropsAreInvalidUntilDropped()
    {
        (Transform placed, _) = Folders();
        GameObject resting = Put(rockA, placed, Vector3.zero);
        GameObject floating = Put(rockB, placed, new Vector3(5f, 0f, 0f));
        floating.transform.position += Vector3.up * 2f;
        Physics.SyncTransforms();

        CollectionAssert.AreEqual(new[] { floating }, WorldSelect.Invalid(WorldSelect.Props(scene)));
        WorldSelect.Drop(new[] { floating });
        Physics.SyncTransforms();
        CollectionAssert.IsEmpty(WorldSelect.Invalid(WorldSelect.Props(scene)), "dropped back on the ground");
        Assert.IsNotNull(resting);
    }

    [Test]
    public void ReapplyChangesOnlyWhatIsTicked()
    {
        (Transform placed, _) = Folders();
        GameObject rock = Put(rockA, placed, Vector3.zero);
        rock.transform.rotation = Quaternion.Euler(0f, 73f, 0f); // turned by hand
        Vector3 where = rock.transform.position;
        (WorldSelect.ReapplySize, WorldSelect.ReapplyTurn, WorldSelect.ReapplyLean, WorldSelect.ReapplyGround) = (true, false, false, false);
        Vector2 range = PlacementSettings.ScaleRange;

        WorldSelect.Reapply(new[] { rock });
        Assert.AreEqual(73f, rock.transform.eulerAngles.y, 0.01f, "the hand-set turn is kept");
        Assert.AreEqual(where, rock.transform.position, "not moved");
        float size = rock.transform.localScale.x / rockA.transform.localScale.x;
        Assert.That(size, Is.InRange(range.x - 1e-3f, range.y + 1e-3f), "a size from the Place settings");
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator ABigSelectionIsKeptPastUnitysCap()
    {
        (Transform placed, _) = Folders();
        var many = new List<GameObject>();
        for (int i = 0; i < WorldSelect.MostInUnitySelection + 1; i++)
        {
            var go = new GameObject("Prop " + i);
            go.transform.SetParent(placed, false);
            many.Add(go);
        }

        Tool toolBefore = Tools.current;
        Object[] selectionBefore = Selection.objects;
        WorldMode.Enter<SelectTool>(); // its selection follows Unity's only while it works
        try
        {
            WorldSelect.Pick(many);
            Assert.AreEqual(0, Selection.objects.Length, "too many for the Inspector");
            yield return null; // Unity reports the selection change a frame later
            yield return null;
            Assert.AreEqual(many.Count, WorldSelect.Selected().Count, "the tool's own selection was not emptied by it");
        }
        finally
        {
            WorldSelect.Pick(new GameObject[0]);
            Tools.current = toolBefore == Tool.None || toolBefore == Tool.Custom ? Tool.Move : toolBefore;
            Selection.objects = selectionBefore;
        }
    }

    [Test]
    public void ReplaceKeepsThePlaceAndThinOutRemovesAShare()
    {
        (Transform placed, _) = Folders();
        var rocks = new List<GameObject>();
        for (int i = 0; i < 10; i++)
        {
            rocks.Add(Put(rockA, placed, new Vector3(i * 4f, 0f, 0f)));
        }

        Vector3 third = rocks[2].transform.position;
        List<GameObject> replaced = WorldSelect.Replace(rocks, new[] { rockB });
        Assert.AreEqual(10, replaced.Count);
        Assert.IsTrue(replaced.All(r => WorldSelect.KindOf(r) == rockB), "all Shard Rock B now");
        Assert.IsTrue(replaced.All(r => r.transform.parent == placed), "in the same folder");
        Assert.AreEqual(third.x, replaced[2].transform.position.x, 1e-3f);
        Assert.AreEqual(third.z, replaced[2].transform.position.z, 1e-3f);
        Assert.AreEqual(10, placed.childCount, "the old ones are gone");

        List<GameObject> left = WorldSelect.Thin(replaced, 0.3f, new System.Random(1));
        Assert.AreEqual(7, left.Count);
        Assert.AreEqual(7, placed.childCount);
    }

    [Test]
    public void SameSurface_PicksThePropsInTheSelectedOnesSurface_AndLeavesOutPropsWithoutSurfaces()
    {
        Assume.That(PropSurfaces.Choices(new[] { rockA }), Does.Contain("Marsh"), "the rock has the Marsh surface");
        GameObject Rock(string surface)
        {
            var rock = (GameObject)PrefabUtility.InstantiatePrefab(rockA, scene);
            made.Add(rock);
            PropSurfaces.Apply(rock, surface);
            return rock;
        }

        GameObject marsh = Rock("Marsh"), otherMarsh = Rock("Marsh"), plain = Rock(PropSurfaces.AsMade);
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube); // no surfaces: "as made" too, never picked by surface
        made.Add(cube);
        var all = new[] { marsh, otherMarsh, plain, cube };
        CollectionAssert.AreEquivalent(new[] { marsh, otherMarsh }, WorldSelect.AllInSurface(new[] { marsh }, all));
        CollectionAssert.AreEquivalent(new[] { plain }, WorldSelect.AllInSurface(new[] { plain }, all), "as made: only props that could wear another");
    }
}
