using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;

/// <summary>
/// The Haven prototype scene (HavenPrototypeScene, Docs/HavenWorldMapPlan_2026-12-11.md step 1.1): a copy reaches only its own copies
/// of the protected folders' files, even a reference one copy holds to another; a shared asset holding one is copied too, a prefab
/// holding such an asset as well; a NavMesh is not copied (the copy holds none and bakes its own); a copy still reaching those
/// folders is deleted with the folders made for it; a prototype is never overwritten, and nothing is made when a copy's place is
/// taken; the Haven's write targets all lie in the folders it copies; the Haven reaches no prototype file and pickers outside a
/// prototype never offer its copies; and the generator's mist map goes into the scene's own picture, never the Haven's.
/// </summary>
public class HavenPrototypeSceneTests
{
    private const string Root = "Assets/__HavenPrototypeTest";
    private const string Protected = Root + "/Haven";
    private const string Shared = Root + "/Shared";
    private const string Source = Root + "/Source.unity";
    private const string Target = Root + "/Prototype/Prototype.unity";

    private static IReadOnlyList<KeyValuePair<string, string>> Folders => new[]
    {
        new KeyValuePair<string, string>(Protected, Root + "/Prototype/Terrain"),
    };

    [SetUp]
    public void MakeSource()
    {
        AssetDatabase.DeleteAsset(Root);
        AssetDatabase.CreateFolder("Assets", "__HavenPrototypeTest");
        AssetDatabase.CreateFolder(Root, "Haven");
        AssetDatabase.CreateFolder(Root, "Shared");

        var data = new TerrainData { heightmapResolution = 33, size = new Vector3(32f, 10f, 32f) };
        AssetDatabase.CreateAsset(data, Protected + "/Ground.asset");
        var mask = new Texture2D(4, 4);
        AssetDatabase.CreateAsset(mask, Protected + "/Ground Mask.asset");
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        var ground = new Material(lit);
        ground.SetTexture("_BaseMap", mask);
        AssetDatabase.CreateAsset(ground, Protected + "/Ground.mat");
        AssetDatabase.CreateAsset(new Material(lit), Shared + "/Shared.mat");

        Scene scene = TestScenes.StartClean();
        var terrainObject = new GameObject("Terrain");
        var terrain = terrainObject.AddComponent<Terrain>();
        terrain.terrainData = data;
        terrain.materialTemplate = ground;
        terrainObject.AddComponent<TerrainCollider>().terrainData = data;
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Shared + "/Shared.mat");
        Assert.IsTrue(EditorSceneManager.SaveScene(scene, Source));
        TestScenes.StartClean();
    }

    [TearDown]
    public void Clean()
    {
        TestScenes.StartClean();
        AssetDatabase.DeleteAsset(Root);
    }

    [Test]
    public void ACopy_ReachesOnlyItsOwnCopies()
    {
        HavenPrototypeScene.Result result = HavenPrototypeScene.Make(Source, Target, Folders);

        Assert.IsTrue(result.Kept, "no leaks: " + string.Join(", ", result.Leaks));
        Assert.IsTrue(File.Exists(Target));
        string[] reached = AssetDatabase.GetDependencies(Target, true);
        Assert.IsFalse(reached.Any(path => path.StartsWith(Protected + "/")), "the copy reaches no original: " + string.Join(", ", reached));
        CollectionAssert.Contains(reached, Root + "/Prototype/Terrain/Ground.asset");
        CollectionAssert.Contains(reached, Root + "/Prototype/Terrain/Ground.mat");
        CollectionAssert.Contains(reached, Root + "/Prototype/Terrain/Ground Mask.asset", "the material's copy holds the mask's copy");
        CollectionAssert.Contains(reached, Shared + "/Shared.mat", "what lies outside the folders is shared, not copied");
        Assert.IsFalse(File.Exists(Root + "/Prototype/Terrain/Shared.mat"));

        var copiedGround = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Prototype/Terrain/Ground.mat");
        Assert.AreEqual(Root + "/Prototype/Terrain/Ground Mask.asset", AssetDatabase.GetAssetPath(copiedGround.GetTexture("_BaseMap")));
        CollectionAssert.Contains(AssetDatabase.GetDependencies(Source, true), Protected + "/Ground.asset", "the source is only read");
    }

    [Test]
    public void ASharedAssetHoldingAProtectedFile_IsCopiedToo()
    {
        var shared = AssetDatabase.LoadAssetAtPath<Material>(Shared + "/Shared.mat");
        shared.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Protected + "/Ground Mask.asset"));
        EditorUtility.SetDirty(shared);
        AssetDatabase.SaveAssetIfDirty(shared);

        HavenPrototypeScene.Result result = HavenPrototypeScene.Make(Source, Target, Folders);

        Assert.IsTrue(result.Kept, "no leaks: " + string.Join(", ", result.Leaks));
        string sharedCopy = Root + "/Prototype/Also Copied/__HavenPrototypeTest/Shared/Shared.mat";
        string[] reached = AssetDatabase.GetDependencies(Target, true);
        CollectionAssert.Contains(reached, sharedCopy);
        CollectionAssert.DoesNotContain(reached, Shared + "/Shared.mat");
        Assert.AreEqual(Root + "/Prototype/Terrain/Ground Mask.asset",
            AssetDatabase.GetAssetPath(AssetDatabase.LoadAssetAtPath<Material>(sharedCopy).GetTexture("_BaseMap")));
        Assert.AreEqual(Protected + "/Ground Mask.asset", AssetDatabase.GetAssetPath(shared.GetTexture("_BaseMap")), "the shared original keeps its mask");
    }

    [Test]
    public void ACopyStillReachingTheFolders_IsDeletedWithTheFoldersItMade()
    {
        // Copies made inside the protected folder itself are still files there: the prototype would write them.
        var intoItself = new[] { new KeyValuePair<string, string>(Protected, Protected + "/Copies/Terrain") };

        HavenPrototypeScene.Result result = HavenPrototypeScene.Make(Source, Target, intoItself);

        Assert.IsFalse(result.Kept);
        CollectionAssert.AreEquivalent(new[] { Protected + "/Copies/Terrain/Ground Mask.asset", Protected + "/Copies/Terrain/Ground.asset", Protected + "/Copies/Terrain/Ground.mat" }, result.Leaks);
        Assert.IsFalse(File.Exists(Target), "a prototype that could write the folders' files is not kept");
        Assert.IsFalse(AssetDatabase.IsValidFolder(Protected + "/Copies"), "nor the folders made for it");
        Assert.IsFalse(AssetDatabase.IsValidFolder(Root + "/Prototype"));
        Assert.IsTrue(File.Exists(Protected + "/Ground.asset"), "the originals stay");
    }

    [Test]
    public void ANavMesh_IsNotCopied_AndTheCopyHoldsNone()
    {
        Scene scene = EditorSceneManager.OpenScene(Source, OpenSceneMode.Single);
        var surface = new GameObject("NavMesh").AddComponent<Unity.AI.Navigation.NavMeshSurface>();
        surface.buildHeightMesh = true; // as the Haven's: its height mesh is what holds the terrain's data
        surface.BuildNavMesh();
        AssetDatabase.CreateAsset(surface.navMeshData, Protected + "/NavMesh.asset");
        Assert.IsTrue(EditorSceneManager.SaveScene(scene));
        TestScenes.StartClean();
        CollectionAssert.Contains(AssetDatabase.GetDependencies(Source, false), Protected + "/NavMesh.asset");
        CollectionAssert.Contains(AssetDatabase.GetDependencies(Protected + "/NavMesh.asset", false), Protected + "/Ground.asset",
            "the NavMesh holds the terrain's data, as the Haven's does, so it is a file that holds a copied one");

        HavenPrototypeScene.Result result = HavenPrototypeScene.Make(Source, Target, Folders);

        Assert.IsTrue(result.Kept, "no leaks: " + string.Join(", ", result.Leaks));
        CollectionAssert.AreEqual(new[] { Protected + "/NavMesh.asset" }, result.Cleared);
        CollectionAssert.IsEmpty(AssetDatabase.FindAssets("t:NavMeshData", new[] { Root + "/Prototype" }), "not copied under any name");
        Assert.IsFalse(AssetDatabase.GetDependencies(Target, true).Any(path => AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(NavMeshData)));
        Scene copy = EditorSceneManager.OpenScene(Target, OpenSceneMode.Single);
        var copiedSurface = copy.GetRootGameObjects().Select(root => root.GetComponentInChildren<Unity.AI.Navigation.NavMeshSurface>()).Single(found => found != null);
        Assert.IsTrue(copiedSurface.navMeshData == null, "the prototype bakes its own");
    }

    [Test]
    public void APrototype_IsNeverOverwritten()
    {
        Assert.IsTrue(HavenPrototypeScene.Make(Source, Target, Folders).Kept);
        Assert.Throws<InvalidOperationException>(() => HavenPrototypeScene.Make(Source, Target, Folders));
    }

    [Test]
    public void NothingIsMade_WhenACopysPlaceIsTaken()
    {
        // A copy left behind by an earlier run whose scene was deleted by hand: the run stops before making anything.
        AssetDatabase.CreateFolder(Root, "Prototype");
        AssetDatabase.CreateFolder(Root + "/Prototype", "Terrain");
        Assert.IsTrue(AssetDatabase.CopyAsset(Protected + "/Ground.mat", Root + "/Prototype/Terrain/Ground.mat"));

        Assert.Throws<InvalidOperationException>(() => HavenPrototypeScene.Make(Source, Target, Folders));

        Assert.IsFalse(File.Exists(Target), "no scene, so none reaching the originals");
        Assert.IsFalse(File.Exists(Root + "/Prototype/Terrain/Ground.asset"));
    }

    [Test]
    public void APrefabHoldingASharedHolder_IsCopiedToo_AndItsInstancePointsAtTheCopy()
    {
        // Two levels: the prefab holds the shared material, which holds the mask.
        var shared = AssetDatabase.LoadAssetAtPath<Material>(Shared + "/Shared.mat");
        shared.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Protected + "/Ground Mask.asset"));
        EditorUtility.SetDirty(shared);
        AssetDatabase.SaveAssetIfDirty(shared);
        GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        rock.GetComponent<MeshRenderer>().sharedMaterial = shared;
        PrefabUtility.SaveAsPrefabAsset(rock, Shared + "/Rock.prefab");
        UnityEngine.Object.DestroyImmediate(rock);
        Scene scene = EditorSceneManager.OpenScene(Source, OpenSceneMode.Single);
        PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Shared + "/Rock.prefab"), scene);
        Assert.IsTrue(EditorSceneManager.SaveScene(scene));
        TestScenes.StartClean();

        HavenPrototypeScene.Result result = HavenPrototypeScene.Make(Source, Target, Folders);

        Assert.IsTrue(result.Kept, "no leaks: " + string.Join(", ", result.Leaks));
        string prefabCopy = Root + "/Prototype/Also Copied/__HavenPrototypeTest/Shared/Rock.prefab";
        CollectionAssert.Contains(AssetDatabase.GetDependencies(Target, false), prefabCopy, "the instance's prefab is the copy");
        CollectionAssert.Contains(AssetDatabase.GetDependencies(prefabCopy, false), Root + "/Prototype/Also Copied/__HavenPrototypeTest/Shared/Shared.mat");
    }

    [Test]
    public void TheHaven_ReachesNoPrototypeFile()
    {
        CollectionAssert.IsEmpty(HavenPrototypeScene.HavenReachesPrototypes(), "a copy picked while working in the Haven");
    }

    [Test]
    public void PickersOutsideAPrototype_NeverOfferItsCopies()
    {
        Assert.IsFalse(HavenPrototypeScene.InPrototype(), "the tests run in a scratch scene");
        Assert.IsFalse(HavenPrototypeScene.Offered("Assets/_Project/Prototypes/Haven World/World Data/Haven Lake Riverbank.asset"));
        Assert.IsTrue(HavenPrototypeScene.Offered("Assets/_Project/Data/World/Safe Haven/Haven Lake Riverbank.asset"));
    }

    [Test]
    public void TheHavensWriteTargets_LieInTheFoldersItCopies()
    {
        var written = new[] { typeof(TerrainData), typeof(NavMeshData), typeof(WorldTerrainStash), typeof(TerrainSurfaceProfile) };
        string[] targets = AssetDatabase.GetDependencies(HavenPrototypeScene.HavenScenePath, true)
            .Where(path => written.Contains(AssetDatabase.GetMainAssetTypeAtPath(path)))
            .ToArray();

        Assert.GreaterOrEqual(targets.Length, 4, "at least the terrain's data, stash and surface profile and the NavMesh");
        foreach (string path in targets)
        {
            Assert.IsNotNull(HavenPrototypeScene.CopyPath(path, HavenPrototypeScene.HavenFolders), path + " would be shared with the Haven");
        }

        Assert.IsNotNull(HavenPrototypeScene.CopyPath(HavenWorldGenerator.MistMapPath, HavenPrototypeScene.HavenFolders));
    }

    [Test]
    public void TheMistMap_IsBakedIntoTheScenesOwnPicture()
    {
        var havenMist = AssetDatabase.LoadAssetAtPath<Texture2D>(HavenWorldGenerator.MistMapPath);
        Assert.IsNotNull(havenMist);
        Assert.AreEqual(HavenWorldGenerator.MistMapPath, HavenWorldGenerator.MistMapPathFor(havenMist, null));

        var data = AssetDatabase.LoadAssetAtPath<TerrainData>(Protected + "/Ground.asset");
        Assert.AreEqual(Protected + "/Ground Mist.png", HavenWorldGenerator.MistMapPathFor(null, data), "a mist with no map gets one beside its terrain");

        Assert.AreEqual(Protected + "/Ground Mist.png", HavenWorldGenerator.MistMapPathFor(havenMist, data, true),
            "a map another terrain's mist uses is never written over");
        var unsaved = new TerrainData();
        try
        {
            Assert.IsNull(HavenWorldGenerator.MistMapPathFor(null, unsaved), "no asset, no map: never the Haven's");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(unsaved);
        }
    }
}
