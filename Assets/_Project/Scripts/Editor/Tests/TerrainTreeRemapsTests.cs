using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Saves keep felled trees and gathered rocks by their index among a terrain's trees (TerrainTreeMemory). When the Haven's woods
/// were edited (2026-12-04), a remap carries old saves over (TerrainTreeRemaps): these check its matching and the shipped remap.
/// </summary>
public sealed class TerrainTreeRemapsTests
{
    private static TreeInstance Tree(int prototype, float x, float z) =>
        new TreeInstance { prototypeIndex = prototype, position = new Vector3(x, 0.1f, z), widthScale = 1f, heightScale = 1f };

    [Test]
    public void AnEdit_KeepsEachTreesNewPlace_AndMarksTheRemovedOnes()
    {
        var before = new[] { Tree(0, 0.1f, 0.1f), Tree(3, 0.2f, 0.2f), Tree(0, 0.3f, 0.3f), Tree(1, 0.4f, 0.4f) };
        // The second removed, two new ones added at the end.
        var after = new[] { Tree(0, 0.1f, 0.1f), Tree(0, 0.3f, 0.3f), Tree(1, 0.4f, 0.4f), Tree(5, 0.5f, 0.5f), Tree(6, 0.6f, 0.6f) };
        CollectionAssert.AreEqual(new[] { 0, -1, 1, 2 }, TerrainTreeRemaps.Build(before, after));
    }

    [Test]
    public void ARebuild_ThatMovesTreesInTheList_KeepsEachTree()
    {
        // A World Builder rebuild restores the trees under a feature out of order, one sinks with reshaped ground, one goes.
        var before = new[] { Tree(0, 0.1f, 0.1f), Tree(3, 0.2f, 0.2f), Tree(0, 0.3f, 0.3f), Tree(1, 0.4f, 0.4f), Tree(2, 0.5f, 0.5f) };
        var sunk = Tree(1, 0.4f, 0.4f); sunk.position = new Vector3(0.4f, 0.05f, 0.4f);
        var after = new[] { Tree(2, 0.5f, 0.5f), Tree(0, 0.3f, 0.3f), sunk, Tree(0, 0.1f, 0.1f) };
        int[] map = TerrainTreeRemaps.Build(before, after);
        Assert.IsNotNull(map);
        Assert.AreEqual(new[] { 3, -1, 1, 2, 0 }, map);
    }

    [Test]
    public void ARegeneratedWorld_GetsNoRemap()
    {
        var before = new[] { Tree(0, 0.1f, 0.1f), Tree(1, 0.2f, 0.2f), Tree(2, 0.3f, 0.3f), Tree(3, 0.4f, 0.4f) };
        var after = new[] { Tree(0, 0.7f, 0.1f), Tree(1, 0.2f, 0.9f), Tree(2, 0.35f, 0.3f), Tree(3, 0.4f, 0.45f) };
        Assert.IsNull(TerrainTreeRemaps.Build(before, after));
    }

    [Test]
    public void TheHavensRemap_TakesOldSavesToTheWoodsAsTheyStand()
    {
        var remaps = Resources.Load<TerrainTreeRemaps>(TerrainTreeRemaps.ResourcePath);
        var haven = AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/_Project/Art/Terrain/SafeHaven/Haven World Terrain.asset");
        Assert.IsNotNull(remaps);
        int checkedRemaps = 0;
        foreach (TerrainTreeRemaps.Remap remap in remaps.Remaps)
        {
            if (remap.terrain != haven) continue;
            checkedRemaps++;
            Assert.AreEqual(remap.fromCount, remap.newIndexOf.Length);
            // Kept trees keep their order and land inside the woods as they stand now.
            int last = -1;
            foreach (int index in remap.newIndexOf)
            {
                if (index < 0) continue;
                Assert.Greater(index, last);
                Assert.Less(index, remap.toCount);
                last = index;
            }

            Assert.AreSame(remap.newIndexOf, TerrainTreeRemaps.Find(haven, remap.fromCount, remap.toCount));
        }

        Assert.Greater(checkedRemaps, 0, "The Haven's woods were edited on 2026-12-04: saves from before need a remap.");
    }

    // A save is restored into the runtime copy of the woods (RuntimeTerrain.Own), never the asset: the remap must know the copy as its own.
    [Test]
    public void ARemap_FindsTheRuntimeCopyOfItsWoods()
    {
        var asset = new TerrainData { name = "Woods" };
        var copy = new TerrainData { name = "Woods" + RuntimeTerrain.Suffix };
        var other = new TerrainData { name = "Other" + RuntimeTerrain.Suffix };
        try
        {
            Assert.IsTrue(TerrainTreeRemaps.IsFor(asset, asset));
            Assert.IsTrue(TerrainTreeRemaps.IsFor(asset, copy), "the copy play draws from");
            Assert.IsFalse(TerrainTreeRemaps.IsFor(asset, other), "another terrain's copy");
            Assert.IsFalse(TerrainTreeRemaps.IsFor(null, copy));
        }
        finally
        {
            Object.DestroyImmediate(asset);
            Object.DestroyImmediate(copy);
            Object.DestroyImmediate(other);
        }
    }
}
