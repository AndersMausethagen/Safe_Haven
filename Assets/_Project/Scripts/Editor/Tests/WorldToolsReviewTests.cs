using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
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
}
