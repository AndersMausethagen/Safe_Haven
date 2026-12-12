using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// When a terrain's woods are edited after games were saved (the Haven's middle zone, 2026-12-04: saplings thinned, groves and
/// rocks added), TerrainTreeMemory's saved indices no longer point at the same trees and the save's tree count no longer matches.
/// A remap says, for a save made with <see cref="Remap.fromCount"/> trees, where each of its trees stands now (-1: gone), so felled
/// trees stay felled and gathered rocks stay gathered. Loaded from Resources ("Terrain Tree Remaps"), so no scene changes.
/// Made by AgentScripts/HavenLook/BuildTreeRemap.cs from the TerrainData before and after.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/World/Terrain Tree Remaps")]
public sealed class TerrainTreeRemaps : ScriptableObject
{
    [Serializable]
    public sealed class Remap
    {
        public TerrainData terrain;
        public int fromCount;
        public int toCount;
        /// <summary>For each tree a save of <see cref="fromCount"/> trees knew, its index now; -1 where it was removed.</summary>
        public int[] newIndexOf = Array.Empty<int>();
    }

    public const string ResourcePath = "Terrain Tree Remaps";
    [SerializeField] private List<Remap> remaps = new List<Remap>();

    public List<Remap> Remaps => remaps;

    /// <summary>The remap from a save of <paramref name="savedCount"/> trees to the terrain as it is, or null.</summary>
    public static int[] Find(TerrainData terrain, int savedCount, int currentCount)
    {
        TerrainTreeRemaps all = HavenStandIn.Trees != null ? HavenStandIn.Trees : Resources.Load<TerrainTreeRemaps>(ResourcePath);
        if (all == null || terrain == null)
        {
            return null;
        }

        foreach (Remap remap in all.remaps)
        {
            if (IsFor(remap.terrain, terrain) && remap.fromCount == savedCount && remap.toCount == currentCount && remap.newIndexOf.Length == savedCount)
            {
                return remap.newIndexOf;
            }
        }

        return null;
    }

    /// <summary>
    /// True when <paramref name="terrain"/> is <paramref name="asset"/> or the runtime copy play draws from (RuntimeTerrain.Own, named
    /// after it). By the time a save is restored the Haven's terrain is already that copy (felling's colliders take it on scene load):
    /// matched by the asset alone, no old save's felled trees were ever found (bug round 16). Pure, for tests.
    /// </summary>
    public static bool IsFor(TerrainData asset, TerrainData terrain) =>
        asset != null && terrain != null && (asset == terrain || terrain.name == asset.name + RuntimeTerrain.Suffix);

    /// <summary>
    /// Matches the trees before and after an edit: each old tree is the new one of the same prototype and size standing where it
    /// stood (its height may follow reshaped ground), wherever it now lies in the list, or gone. A World Builder rebuild restores the
    /// trees under a changed feature out of order (the outcrops' rebuild, 2026-12-04, moved some 50,000 of the Haven's in the list):
    /// matching in order lost them all. Returns null when fewer than <paramref name="least"/> of them are found (half: a regenerated world
    /// keeps next to none), so nothing wrong is restored.
    /// </summary>
    public static int[] Build(IReadOnlyList<TreeInstance> before, IReadOnlyList<TreeInstance> after, float least = 0.5f)
    {
        var standing = new Dictionary<(int, int, int, int), Queue<int>>(after.Count);
        for (int i = 0; i < after.Count; i++)
        {
            var key = Key(after[i]);
            if (!standing.TryGetValue(key, out Queue<int> at))
            {
                standing[key] = at = new Queue<int>(1);
            }

            at.Enqueue(i);
        }

        var map = new int[before.Count];
        int found = 0;
        for (int i = 0; i < before.Count; i++)
        {
            map[i] = standing.TryGetValue(Key(before[i]), out Queue<int> at) && at.Count > 0 ? at.Dequeue() : -1;
            if (map[i] >= 0) found++;
        }

        // An edit keeps most trees; a regenerated world keeps next to none: no remap, rather than a wrong one.
        return found >= before.Count * least ? map : null;
    }

    // Prototype, place on the ground (to a millionth of the terrain, a millimetre on the Haven's) and size: not its height.
    private static (int, int, int, int) Key(TreeInstance tree) =>
        (tree.prototypeIndex, Mathf.RoundToInt(tree.position.x * 1e6f), Mathf.RoundToInt(tree.position.z * 1e6f), Mathf.RoundToInt(tree.widthScale * 1000f));
}
