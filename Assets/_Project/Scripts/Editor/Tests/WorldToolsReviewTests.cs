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

    // From biome (2026-12-09): a rock takes the stone of the Biome Area it stands in, the one painted last where they overlap.
    private static BiomeSurfaces.Area Square(string surface, float x0, float z0, float x1, float z1)
    {
        var points = new[]
        {
            new Vector3(x0, 0f, z0), new Vector3(x1, 0f, z0), new Vector3(x1, 0f, z1), new Vector3(x0, 0f, z1), new Vector3(x0, 0f, z0),
        };
        var line = new SplineLine(points, new[] { 0f, 1f, 2f, 3f, 4f }, true, 4);
        return new BiomeSurfaces.Area(null, surface, line, Rect.MinMaxRect(x0, z0, x1, z1));
    }

    [Test]
    public void FromBiome_TakesTheStoneOfTheAreaItStandsIn_TheLaterOverTheEarlier()
    {
        var areas = new List<BiomeSurfaces.Area> { Square("Marsh", 0f, 0f, 20f, 20f), Square("Shore", 10f, 10f, 30f, 30f) };
        Assert.AreEqual("Marsh", BiomeSurfaces.At(areas, new Vector3(5f, 3f, 5f)));
        Assert.AreEqual("Shore", BiomeSurfaces.At(areas, new Vector3(15f, 3f, 15f)), "where they overlap, the one painted last");
        Assert.AreEqual(PropSurfaces.AsMade, BiomeSurfaces.At(areas, new Vector3(40f, 3f, 40f)), "outside every area: as made");
    }

    [Test]
    public void ABiomesStone_NeverRegrowsTheAreasPaintedWithIt()
    {
        var biome = ScriptableObject.CreateInstance<BiomePreset>();
        made.Add(biome);
        var go = new GameObject("Stone Area", typeof(SplineContainer));
        go.SetActive(false); // never built here
        made.Add(go);
        var area = go.AddComponent<BiomeArea>();
        var serialized = new SerializedObject(area);
        serialized.FindProperty("biome").objectReferenceValue = biome;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        string before = WorldBuilder.HashText(area);
        StringAssert.DoesNotContain("stoneSurface", before, "unset, the biome reads as it did before the field: no area in the Haven grows again");
        biome.stoneSurface = "Marsh";
        Assert.AreEqual(before, WorldBuilder.HashText(area), "nothing an area grows wears it: setting it regrows nothing (From-biome rocks see it)");
        biome.groundStrength = 0.9f;
        Assert.AreNotEqual(before, WorldBuilder.HashText(area), "the rest of the preset still regrows its areas");
    }

    [Test]
    public void AFromBiomeFeature_IsBuiltAgain_WhenTheStoneOverItChanges()
    {
        var biome = ScriptableObject.CreateInstance<BiomePreset>();
        biome.stoneSurface = "Marsh";
        made.Add(biome);
        var go = new GameObject("Marsh Area", typeof(SplineContainer));
        made.Add(go);
        var area = go.AddComponent<BiomeArea>();
        var serialized = new SerializedObject(area);
        serialized.FindProperty("biome").objectReferenceValue = biome;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Spline loop = go.GetComponent<SplineContainer>().Spline;
        loop.Clear();
        foreach (var corner in new[] { new float3(-50f, 0f, -50f), new float3(50f, 0f, -50f), new float3(50f, 0f, 50f), new float3(-50f, 0f, 50f) })
        {
            loop.Add(new BezierKnot(corner), TangentMode.Linear);
        }

        loop.Closed = true;
        PathFeature path = MakePath();
        var pathSettings = new SerializedObject(path);
        pathSettings.FindProperty("propSurface").stringValue = PropSurfaces.FromBiome;
        pathSettings.ApplyModifiedPropertiesWithoutUndo();

        string marsh = WorldBuilder.HashText(path);
        StringAssert.Contains("|biome:Marsh", marsh, "the stone over it is in its fingerprint");
        biome.stoneSurface = "Frost";
        Assert.AreNotEqual(marsh, WorldBuilder.HashText(path), "another stone there builds its rocks again");
        Assert.AreEqual(marsh.Length > 0, WorldBuilder.HashText(path, 1).IndexOf("|biome:", System.StringComparison.Ordinal) < 0,
                        "never in the old fingerprint, which no record built before it can hold");
    }

    [Test]
    public void Favourites_AreStarredAndUnstarred_AndRecentPutsTheLatestFirst()
    {
        const string favouritesKey = "SafeHaven.Place.Favourites", recentKey = "SafeHaven.Place.Recent";
        string favouritesBefore = EditorPrefs.GetString(favouritesKey, ""), recentBefore = EditorPrefs.GetString(recentKey, "");
        try
        {
            EditorPrefs.SetString(favouritesKey, "");
            EditorPrefs.SetString(recentKey, "");
            PlaceFavourites.Forget();
            var a = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/World/Props/Shard Rock/Shard Rock A.prefab");
            var b = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/World/Props/Shard Rock/Shard Rock B.prefab");
            Assert.IsFalse(PlaceFavourites.IsFavourite(a));
            PlaceFavourites.Toggle(a);
            Assert.IsTrue(PlaceFavourites.IsFavourite(a));
            PlaceFavourites.Toggle(a);
            Assert.IsFalse(PlaceFavourites.IsFavourite(a), "a second star takes it off");

            PlaceFavourites.NoteUsed(a);
            PlaceFavourites.NoteUsed(b);
            PlaceFavourites.NoteUsed(a);
            string guidA = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(a));
            string guidB = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(b));
            CollectionAssert.AreEqual(new[] { guidA, guidB }, PlaceFavourites.Shelf(PlaceFavourites.RecentShelf), "the latest first, each once");
        }
        finally
        {
            EditorPrefs.SetString(favouritesKey, favouritesBefore);
            EditorPrefs.SetString(recentKey, recentBefore);
            PlaceFavourites.Forget();
        }
    }

    // Slow spot 11: which features wait for a build costs a fingerprint each (some 50 ms in the Haven); the window asked
    // every 3 s whatever happened. Now only after a change (or every half minute).
    [Test]
    public void TheWaitingList_IsWorkedOutAgainOnlyAfterAChange()
    {
        const System.Reflection.BindingFlags Static = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        System.Type window = typeof(WorldToolsWindow);
        System.Reflection.FieldInfo at = window.GetField("pendingAt", Static), stale = window.GetField("pendingStale", Static);
        System.Reflection.MethodInfo list = window.GetMethod("ListedFeatures", Static);
        Scene scene = SceneManager.GetActiveScene();
        Assume.That(scene.path, Is.Empty, "only in the test runner's own scene (an undo here wakes the World Builder's checks)");
        list.Invoke(null, new object[] { scene }); // hooks up, settles the scene and the last build

        double fiveSecondsAgo = EditorApplication.timeSinceStartup - 5.0;
        at.SetValue(null, fiveSecondsAgo);
        stale.SetValue(null, false);
        list.Invoke(null, new object[] { scene });
        Assert.AreEqual(fiveSecondsAgo, (double)at.GetValue(null), "nothing changed: not asked again");

        Undo.IncrementCurrentGroup();
        var probe = new GameObject("Waiting List Probe");
        Undo.RegisterCreatedObjectUndo(probe, "Waiting List Probe");
        Undo.PerformUndo(); // this test's own step: any undo says something may have changed
        Assert.IsTrue((bool)stale.GetValue(null), "an undo marks it");
        list.Invoke(null, new object[] { scene });
        Assert.Greater((double)at.GetValue(null), fiveSecondsAgo, "asked again after the change");
        Assert.IsFalse((bool)stale.GetValue(null));
    }

    // Review round 3, 7: a new point near another line's knot goes onto the knot (before any line), near its line onto
    // the line, and stays where it was clicked past 12 px.
    [Test]
    public void DrawingSnaps_ToAKnotFirst_ThenToALine_AndNotFromFarAway()
    {
        var knots = new System.Collections.Generic.List<(Vector2, Vector3)> { (new Vector2(100f, 100f), new Vector3(1f, 2f, 3f)) };
        var lines = new System.Collections.Generic.List<(Vector2, Vector2, Vector3, Vector3)>
        {
            (new Vector2(0f, 105f), new Vector2(200f, 105f), new Vector3(0f, 0f, 0f), new Vector3(20f, 0f, 0f)),
        };
        float px = WorldFeatureEditor.SnapPixels;

        Assert.IsTrue(WorldFeatureEditor.Snap(new Vector2(104f, 104f), knots, lines, px, out Vector3 at, out bool onKnot));
        Assert.IsTrue(onKnot, "the knot 5.7 px off wins over the line 1 px off");
        Assert.AreEqual(new Vector3(1f, 2f, 3f), at);

        Assert.IsTrue(WorldFeatureEditor.Snap(new Vector2(150f, 110f), knots, lines, px, out at, out onKnot));
        Assert.IsFalse(onKnot);
        Assert.AreEqual(15f, at.x, 1e-4f, "onto the line under the mouse: three quarters along");

        Assert.IsFalse(WorldFeatureEditor.Snap(new Vector2(150f, 130f), knots, lines, px, out _, out _), "25 px off: no snap");
    }

    // Review round 3, 5: the Game camera overlay stands where the game's top-down camera would, looking at the ground.
    [Test]
    public void TheGameCameraOverlay_LooksAtTheGroundFromTheGamesPitchAndDistance()
    {
        var settings = AssetDatabase.LoadAssetAtPath<PlayerCameraSettings>("Assets/_Project/Data/Camera/PlayerCameraSettings.asset");
        Assume.That(settings, Is.Not.Null);
        PlayerCameraSettings.Profile profile = settings.GetProfile(GameState.Exploration);
        var ground = new Vector3(100f, 20f, 50f);
        (Vector3 position, Quaternion rotation, float fov) = GameCameraOverlay.Pose(settings, ground, 90f, 0f);
        Assert.AreEqual(profile.minDistance, Vector3.Distance(position, ground), 1e-3f, "nearest zoom: the nearest distance");
        Assert.Greater(position.y, ground.y, "above the ground");
        Assert.Less(position.x, ground.x, "facing east (yaw 90), so it stands to the west");
        Assert.AreEqual(0f, Vector3.Angle(rotation * Vector3.forward, ground - position), 0.01f, "looking at the ground");
        Assert.AreEqual(profile.pitch, Vector3.Angle(Vector3.ProjectOnPlane(ground - position, Vector3.up), ground - position), 0.01f, "at the game's pitch");
        Assert.AreEqual(profile.fieldOfView, fov);
        Assert.AreEqual(profile.maxDistance, Vector3.Distance(GameCameraOverlay.Pose(settings, ground, 0f, 1f).Position, ground), 1e-3f);
    }
}
