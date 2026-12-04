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
        TerrainTreeRemaps all = Resources.Load<TerrainTreeRemaps>(ResourcePath);
        if (all == null || terrain == null)
        {
            return null;
        }

        foreach (Remap remap in all.remaps)
        {
            if (remap.terrain == terrain && remap.fromCount == savedCount && remap.toCount == currentCount && remap.newIndexOf.Length == savedCount)
            {
                return remap.newIndexOf;
            }
        }

        return null;
    }

    /// <summary>
    /// Matches the trees before and after an edit that only removed trees and added new ones at the end (the order of those kept is
    /// unchanged): each old tree is the next new one with the same prototype and position, or gone. Returns null when the new list
    /// doesn't keep that order (a regenerated world), so nothing wrong is restored.
    /// </summary>
    public static int[] Build(IReadOnlyList<TreeInstance> before, IReadOnlyList<TreeInstance> after)
    {
        var map = new int[before.Count];
        int next = 0;
        for (int i = 0; i < before.Count; i++)
        {
            if (next < after.Count && Same(before[i], after[next]))
            {
                map[i] = next++;
            }
            else
            {
                map[i] = -1;
            }
        }

        // An edit keeps most trees; a regenerated world keeps next to none in order: no remap, rather than a wrong one.
        return next >= before.Count / 2 ? map : null;
    }

    private static bool Same(TreeInstance a, TreeInstance b) =>
        a.prototypeIndex == b.prototypeIndex && a.position == b.position && Mathf.Approximately(a.widthScale, b.widthScale);
}
