using System.Collections.Generic;

/// <summary>
/// The Seekers' Lodge's oath (Docs/HavenOaths_2026-12-08.md), with the Lodge standing: when the player falls on a raid, the Haven's seekers
/// go out after them and bring part of what the death took home, into the stash (what the full chests can't take waits at the portal):
/// a share of each lost stack (OathSettings › Seekers Share By Tier), but nothing one of the Lost carries off: that is theirs to win back.
/// Settled as the raid ends, after the Lost take theirs (RaidDirector.Finish); the report says what they found.
/// </summary>
public static class SeekersLodge
{
    /// <summary>What the seekers bring back of <paramref name="lost"/> at <paramref name="share"/>: each stack's count times the share,
    /// rounded by <paramref name="roll"/> (0 to 1), leaving out what <paramref name="carriedOff"/> holds. Pure, for tests.</summary>
    public static List<ItemStack> Recover(IReadOnlyList<ItemStack> lost, float share, System.Func<float> roll, ICollection<ItemDefinition> carriedOff = null)
    {
        var found = new List<ItemStack>();
        if (lost == null || lost.Count == 0 || share <= 0f)
        {
            return found;
        }

        for (int i = 0; i < lost.Count; i++)
        {
            ItemStack stack = lost[i];
            if (stack.IsEmpty || (carriedOff != null && carriedOff.Contains(stack.Item)))
            {
                continue;
            }

            int count = (int)System.Math.Floor(stack.Count * share + roll());
            if (count > 0)
            {
                found.Add(stack.WithCount(System.Math.Min(count, stack.Count)));
            }
        }

        return found;
    }

    /// <summary>The fall settled: the seekers' finds into the stores, said in the report. Nothing without the Lodge.</summary>
    /// <summary>What the Lost walking now carry, by item and count (taken before a death is settled, and again after).</summary>
    public static Dictionary<ItemDefinition, int> CarriedByTheLost()
    {
        var carried = new Dictionary<ItemDefinition, int>();
        foreach (LostOneRecord record in GameSession.Progress.LostOnes.All)
        {
            if (record == null || record.Status == LostOneStatus.LaidToRest)
            {
                continue;
            }

            foreach (ItemStack held in record.Carried)
            {
                if (!held.IsEmpty)
                {
                    carried[held.Item] = (carried.TryGetValue(held.Item, out int had) ? had : 0) + held.Count;
                }
            }
        }

        return carried;
    }

    /// <summary>What the Lost carry now beyond <paramref name="before"/>: what one of them took from this death. Pure, for tests.</summary>
    public static HashSet<ItemDefinition> TakenSince(IReadOnlyDictionary<ItemDefinition, int> before, IReadOnlyDictionary<ItemDefinition, int> now)
    {
        var taken = new HashSet<ItemDefinition>();
        foreach (KeyValuePair<ItemDefinition, int> held in now)
        {
            if (held.Value > (before != null && before.TryGetValue(held.Key, out int had) ? had : 0))
            {
                taken.Add(held.Key);
            }
        }

        return taken;
    }

    public static void AfterFall(PlayerSnapshot final, PlayerSnapshot keeps, RaidReport report, Dictionary<ItemDefinition, int> carriedBefore)
    {
        float share = OathSettings.Current.SeekersShareAt(HavenOaths.OwnTier(OathSettings.SeekersLodge));
        if (share <= 0f || final == null)
        {
            return;
        }

        // What one of the Lost just took from this death stays theirs to win back.
        HashSet<ItemDefinition> carriedOff = TakenSince(carriedBefore, CarriedByTheLost());
        List<ItemStack> found = Recover(LostOneRules.TakenStacks(final, keeps), share, () => UnityEngine.Random.value, carriedOff);
        if (found.Count == 0)
        {
            return;
        }

        var names = new List<string>();
        foreach (ItemStack stack in found)
        {
            // Whole stacks, with their condition, as far as the stash has room: what it can't take, the seekers couldn't carry.
            int kept = GameSession.Stash != null ? GameSession.Stash.Items.AddStack(stack) : 0;
            if (kept <= 0)
            {
                continue;
            }

            names.Add(kept > 1 ? $"{stack.DisplayName} x{kept}" : stack.DisplayName);
        }

        if (names.Count == 0)
        {
            return;
        }

        report?.AddTransportLine($"The seekers went out after you and found {string.Join(", ", names)}.");
    }
}
