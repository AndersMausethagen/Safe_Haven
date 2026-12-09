using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>
/// The World Tools review's fixes (Docs/WorldToolsReview_2026-12-08.md): a feature's fingerprint doesn't change for what
/// changes nothing (per-knot values filled with 1s, a knot tangent's last digits), it does for what does (a value, the seed);
/// and the tools' own keys can be changed, with a clash said.
/// </summary>
public sealed class WorldToolsReviewTests
{
    private readonly List<Object> made = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object o in made)
        {
            if (o != null)
            {
                Object.DestroyImmediate(o);
            }
        }

        made.Clear();
        foreach (WorldKeys.Action action in System.Enum.GetValues(typeof(WorldKeys.Action)))
        {
            EditorPrefs.DeleteKey("SafeHaven.WorldKeys." + action); // back to the defaults the user may have had: none in a test run
        }
    }

    private PathFeature MakePath()
    {
        var go = new GameObject("Fingerprint Path", typeof(SplineContainer));
        go.SetActive(false); // never built here
        made.Add(go);
        var path = go.AddComponent<PathFeature>();
        Spline spline = go.GetComponent<SplineContainer>().Spline;
        spline.Clear();
        foreach (float x in new[] { -20f, 0f, 20f })
        {
            spline.Add(new BezierKnot(new float3(x, 0f, 0f)), TangentMode.Linear);
        }

        return path;
    }

    private static void SetWidths(PathFeature path, params float[] values)
    {
        var serialized = new SerializedObject(path);
        SerializedProperty list = serialized.FindProperty("widthAtKnots.values");
        list.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            list.GetArrayElementAtIndex(i).floatValue = values[i];
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [Test]
    public void PerKnotValuesFilledWithOnes_KeepTheFingerprint_AndARealValueChangesIt()
    {
        PathFeature path = MakePath();
        string empty = WorldBuilder.Hash(path), oldEmpty = WorldBuilder.HashV1(path);
        SetWidths(path, 1f, 1f, 1f);
        Assert.AreEqual(empty, WorldBuilder.Hash(path), "a list of 1s is what an empty list means: selecting a path filled it, and the Haven rebuilt");
        Assert.AreNotEqual(oldEmpty, WorldBuilder.HashV1(path), "the old fingerprint did see it");
        SetWidths(path, 1f, 1.5f, 1f);
        Assert.AreNotEqual(empty, WorldBuilder.Hash(path), "a knot made wider builds again");
    }

    [Test]
    public void TheSeed_IsAlwaysInTheFingerprint()
    {
        PathFeature path = MakePath();
        var serialized = new SerializedObject(path);
        serialized.FindProperty("seed").intValue = 3;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        string three = WorldBuilder.Hash(path);
        serialized.FindProperty("seed").intValue = 4;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Assert.AreNotEqual(three, WorldBuilder.Hash(path));
        StringAssert.Contains("seed=", WorldBuilder.HashText(path), "the seed is written whatever the defaults instance drew");
    }

    [Test]
    public void TangentNoise_DoesNotChangeTheFingerprint()
    {
        PathFeature path = MakePath();
        string before = WorldBuilder.Hash(path);
        Spline spline = path.Spline;
        BezierKnot knot = spline[1];
        knot.Position += new float3(0.00004f, 0f, -0.00003f); // the last digits a scene load works out differently
        spline[1] = knot;
        Assert.AreEqual(before, WorldBuilder.Hash(path));
        knot.Position += new float3(0.5f, 0f, 0f);
        spline[1] = knot;
        Assert.AreNotEqual(before, WorldBuilder.Hash(path), "a knot moved half a metre builds again");
    }

    [Test]
    public void AWallKitsCornerSettings_LeaveItsWallsFingerprints_UntilUsed()
    {
        var kit = ScriptableObject.CreateInstance<WallKit>();
        made.Add(kit);
        StringAssert.DoesNotContain("corner", WorldBuilder.KitText(kit), "as they came, they are not read: every wall kept its fingerprint");
        var serialized = new SerializedObject(kit);
        serialized.FindProperty("cornerAngle").floatValue = 50f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        StringAssert.Contains("cornerAngle", WorldBuilder.KitText(kit), "changed, the walls of it are laid again");
    }

    [Test]
    public void TheToolsKeys_CanBeChanged_AndAClashIsSaid()
    {
        Assert.IsEmpty(WorldKeys.Clashes(), "the defaults clash with nothing");
        Assert.IsTrue(WorldKeys.Is(KeyCode.Tab, WorldKeys.Action.NextLook));
        WorldKeys.Set(WorldKeys.Action.NextLook, KeyCode.N);
        Assert.IsTrue(WorldKeys.Is(KeyCode.N, WorldKeys.Action.NextLook));
        Assert.IsFalse(WorldKeys.Is(KeyCode.Tab, WorldKeys.Action.NextLook));
        WorldKeys.Set(WorldKeys.Action.Reroll, KeyCode.N);
        Assert.IsNotEmpty(WorldKeys.Clashes(), "two on one key");
        WorldKeys.Set(WorldKeys.Action.Reroll, KeyCode.W);
        StringAssert.Contains("Scene view", string.Join("|", WorldKeys.Clashes()), "W is the Move tool's");
    }

    // The 12-09 review: a world's terrain is written with its scene only (another tool's SaveAssets wrote it ahead of an
    // unsaved scene), and clearing a feature's hand edits builds it again.
    [Test]
    public void ATerrainWithUnsavedScene_IsHeldBackFromAnotherSave_AndOtherAssetsAreNot()
    {
        const string folder = "Assets/__WorldSaveGuardTest";
        Scene scene = SceneManager.GetActiveScene();
        Assume.That(scene.path, Is.Empty, "runs in the test runner's untitled scene: a real scene is never marked unsaved here");
        GameObject go = null;
        try
        {
            AssetDatabase.CreateFolder("Assets", "__WorldSaveGuardTest");
            var data = new TerrainData();
            AssetDatabase.CreateAsset(data, folder + "/Ground.asset");
            go = new GameObject("Guarded Terrain");
            go.AddComponent<Terrain>().terrainData = data;
            go.AddComponent<WorldTerrain>();
            EditorSceneManager.MarkSceneDirty(scene);

            string[] kept = WorldBuilder.HoldBackTerrains(new[] { folder + "/Ground.asset", "Assets/Other.mat" });
            CollectionAssert.AreEqual(new[] { "Assets/Other.mat" }, kept, "the terrain waits for its scene; the rest is saved");
        }
        finally
        {
            if (go != null)
            {
                Object.DestroyImmediate(go);
            }

            AssetDatabase.DeleteAsset(folder);
        }
    }

    [Test]
    public void Rebuild_MakesOnlyThatFeatureCountAsChanged()
    {
        PathFeature cleared = MakePath(), other = MakePath();
        var go = new GameObject("Rebuild Terrain", typeof(Terrain));
        go.SetActive(true);
        made.Add(go);
        var world = go.AddComponent<WorldTerrain>();
        world.BuiltFeatures.Add(new WorldTerrain.Built { feature = cleared, hash = WorldBuilder.Hash(cleared) });
        world.BuiltFeatures.Add(new WorldTerrain.Built { feature = other, hash = WorldBuilder.Hash(other) });

        WorldBuilder.Rebuild(cleared, false); // no build scheduled: it would run on the open scene after the test
        Assert.AreNotEqual(WorldBuilder.Hash(cleared), world.BuiltFeatures[0].hash, "its record no longer matches: the next build makes it again");
        Assert.AreEqual(WorldBuilder.Hash(other), world.BuiltFeatures[1].hash, "the others are left as built");
    }

    [Test]
    public void ATerrainLeftUnsavedWithItsScene_IsReadAgainFromDisk_WhenTheSceneCloses()
    {
        const string folder = "Assets/__WorldCloseGuardTest";
        Scene scene = SceneManager.GetActiveScene();
        Assume.That(scene.path, Is.Empty, "runs in the test runner's untitled scene: a real scene is never marked unsaved here");
        GameObject go = null;
        try
        {
            AssetDatabase.CreateFolder("Assets", "__WorldCloseGuardTest");
            var data = new TerrainData { size = new Vector3(10f, 10f, 10f) };
            AssetDatabase.CreateAsset(data, folder + "/Ground.asset");
            AssetDatabase.SaveAssets();
            go = new GameObject("Closing Terrain");
            go.AddComponent<Terrain>().terrainData = data;
            go.AddComponent<WorldTerrain>();
            data.size = new Vector3(20f, 10f, 20f); // built while the scene stayed unsaved
            EditorUtility.SetDirty(data);
            EditorSceneManager.MarkSceneDirty(scene);

            WorldBuilder.NoteUnsavedTerrains(scene, true); // closed with Don't Save
            Object.DestroyImmediate(go);
            go = null;
            WorldBuilder.ForgetUnsavedTerrains(scene);

            var again = AssetDatabase.LoadAssetAtPath<TerrainData>(folder + "/Ground.asset");
            Assert.AreEqual(10f, again.size.x, 0.001f, "the terrain is as saved, not as built for the scene that was let go");
        }
        finally
        {
            if (go != null)
            {
                Object.DestroyImmediate(go);
            }

            AssetDatabase.DeleteAsset(folder);
        }
    }
}
