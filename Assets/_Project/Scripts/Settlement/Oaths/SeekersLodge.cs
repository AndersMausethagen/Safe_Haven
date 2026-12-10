using System.Collections.Generic;

/// <summary>
/// The Seekers' Lodge's oath (Docs/HavenOaths_2026-12-08.md), with the Lodge standing: when the player falls on a raid, the Haven's seekers
/// go out after them and bring part of what the death took home, into the stash (what the full chests can't take waits at the portal,
/// whole; a guest's in co-op all waits at their own Haven's portal):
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

    /// <summary>The fall settled: the seekers' finds into the stores, said in the report. Nothing without the Lodge.</summary>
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

        ItemContainer stash = GameSession.Stash != null ? GameSession.Stash.Items : null;
        string line = null;
        if (HavenVisit.IsVisiting)
        {
            // A guest (co-op) who fell on the host's raid, with a Lodge of their own: the stash here is the copy of the host's
            // (HavenVisit.Combine), so what went into it never reached the guest. Their own Haven holds it for its portal instead.
            HavenVisit.ChangeHome(own => line = BringHome(found, stash, own, guest: true));
        }
        else
        {
            line = BringHome(found, stash, GameSession.Home, guest: false);
        }

        if (line != null)
        {
            report?.AddTransportLine(line);
        }
    }

    /// <summary>
    /// The seekers' finds brought home whole (ItemDelivery.BringBack), each with its wear, inscription, quality, maker and size: into
    /// <paramref name="chests"/> as far as there is room, the rest set down at <paramref name="home"/>'s portal as it is, never lost
    /// (people-v1, 2026-12-10: it was left behind unsaid, against this oath's own word; then held as an item and a count, which made a
    /// worn, inscribed Masterwork sword come back new and plain). A <paramref name="guest"/>'s finds (co-op) never go into
    /// <paramref name="chests"/>, the host's: all of it waits at the portal of their own Haven, <paramref name="home"/>. Returns the
    /// report's line ("... found Iron Ore x4, Hunting Bow (1 set down at the portal: ...)"), or null when nothing came home.
    /// </summary>
    public static string BringHome(IReadOnlyList<ItemStack> found, ItemContainer chests, SettlementState home, bool guest)
    {
        var names = new List<string>();
        int setDown = 0;
        foreach (ItemStack stack in found ?? new List<ItemStack>())
        {
            if (stack.IsEmpty)
            {
                continue;
            }

            ItemDelivery.Delivery brought = ItemDelivery.BringBack(stack, guest ? null : chests, home);
            if (brought.Total <= 0)
            {
                continue;
            }

            setDown += brought.Ground;
            names.Add(brought.Total > 1 ? $"{stack.DisplayName} x{brought.Total}" : stack.DisplayName);
        }

        if (names.Count == 0)
        {
            return null;
        }

        string list = string.Join(", ", names);
        return guest
            ? $"The seekers went out after you and found {list}. They wait by the portal in your own Haven."
            : $"The seekers went out after you and found {list}{ItemDelivery.SetDownNote(setDown)}.";
    }
}
