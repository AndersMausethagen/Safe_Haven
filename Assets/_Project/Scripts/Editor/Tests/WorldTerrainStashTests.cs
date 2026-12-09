using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>The ground stash after an undo: its lists come back as they were, and its lookups (made from the lists, not
/// saved) must follow them. A build that lets no cell go keeps its lookups, so without this an undo left them pointing past
/// the lists' end and the next build (one starts right after an undo) threw or read another cell's ground.</summary>
public sealed class WorldTerrainStashTests
{
    [Test]
    public void AfterAnUndo_ACellKeptSinceReadsAsNotKept_AndTheOneBeforeStillReads()
    {
        var stash = ScriptableObject.CreateInstance<WorldTerrainStash>();
        try
        {
            stash.Prepare(65, 64, 2, 64);
            stash.SetHeight(10, 0.25f, 0.5f);
            Assert.IsTrue(stash.TryGetHeight(10, out _, out _), "the lookup is made");

            Undo.IncrementCurrentGroup();
            Undo.RegisterCompleteObjectUndo(stash, "Test Stash");
            stash.SetHeight(20, 0.3f, 0.6f);
            stash.SetAlpha(5, new[] { 1f, 0f }, new[] { 0f, 1f });
            stash.SetDetail(7, 3, 4);
            Assert.IsTrue(stash.TryGetHeight(20, out _, out _));
            Assert.IsTrue(stash.TryGetAlpha(5, new float[2], new float[2]));
            Assert.IsTrue(stash.TryGetDetail(7, out _, out _));

            Undo.PerformUndo();

            Assert.AreEqual(1, stash.HeightCount, "the undo put the lists back");
            Assert.IsFalse(stash.TryGetHeight(20, out _, out _), "kept after the undo's record: gone");
            Assert.IsFalse(stash.TryGetAlpha(5, new float[2], new float[2]));
            Assert.IsFalse(stash.TryGetDetail(7, out _, out _));
            Assert.IsTrue(stash.TryGetHeight(10, out float baseHeight, out float last), "kept before it: still there");
            Assert.AreEqual(0.25f, baseHeight, 1e-6f);
            Assert.AreEqual(0.5f, last, 1e-6f);
        }
        finally
        {
            Undo.ClearUndo(stash);
            Object.DestroyImmediate(stash);
        }
    }
}
