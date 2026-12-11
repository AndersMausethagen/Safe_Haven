using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The rules of Traces (Docs/WorldAndRaidsResearch_2026-12-11.md §4.1): which raid asks for one, which Trace in the bag opens a tier,
/// what the launch refuses without one, and a land kill's drop with its pity counter. Plain C# over the scene's
/// <see cref="RaidTraceRules"/>, so the rules are testable.
/// </summary>
public static class RaidTraces
{
    /// <summary>Whether <paramref name="raid"/> opens only with a Trace now: the scene's rules list it, it is no boss's encounter (which
    /// has its own door), and requirements aren't turned off (Cheats).</summary>
    public static bool Asked(RaidDefinition raid) => Asked(raid, RaidTraceRules.Current, Cheats.NoRequirements);

    public static bool Asked(RaidDefinition raid, RaidTraceRules rules, bool noRequirements) =>
        raid != null && !raid.IsEncounter && !noRequirements && rules != null && rules.Asks(raid);

    /// <summary>The kinds of Trace in <paramref name="bag"/> that open <paramref name="raid"/> at <paramref name="tier"/>, each once, in
    /// the bag's order.</summary>
    public static List<ItemDefinition> InBag(ItemContainer bag, RaidDefinition raid, int tier)
    {
        var found = new List<ItemDefinition>();
        for (int i = 0; bag != null && i < bag.SlotCount; i++)
        {
            ItemStack stack = bag.GetSlot(i);
            if (!stack.IsEmpty && stack.Item.IsRaidTrace && stack.Item.RaidTrace.Opens(raid, tier) && !found.Contains(stack.Item))
            {
                found.Add(stack.Item);
            }
        }

        return found;
    }

    /// <summary>
    /// The Trace a launch uses: <paramref name="wanted"/> when it opens the tier and is in the bag; else a plain one first, so a Trace
    /// with a tale is spent only when chosen; else the first. Null when the bag holds none for the tier.
    /// </summary>
    public static ItemDefinition Pick(ItemContainer bag, RaidDefinition raid, RaidDifficulty difficulty, ItemDefinition wanted)
    {
        if (difficulty == null)
        {
            return null;
        }

        List<ItemDefinition> found = InBag(bag, raid, difficulty.tier);
        if (wanted != null && found.Contains(wanted))
        {
            return wanted;
        }

        foreach (ItemDefinition trace in found)
        {
            if (trace.RaidTrace.IsPlain)
            {
                return trace;
            }
        }

        return found.Count > 0 ? found[0] : null;
    }

    /// <summary>Why the tier can't be opened for want of a Trace, in words for the player, or null when it can (or none is asked).</summary>
    public static string Check(RaidDefinition raid, RaidDifficulty difficulty, GameObject player)
    {
        if (!Asked(raid) || difficulty == null)
        {
            return null;
        }

        ItemInventory inventory = player != null ? player.GetComponent<ItemInventory>() : null;
        return inventory != null && InBag(inventory.Container, raid, difficulty.tier).Count > 0
            ? null
            : Missing(raid, difficulty, RaidTraceRules.Current != null ? RaidTraceRules.Current.WhereToLook(raid) : null);
    }

    /// <summary>The refusal without a Trace, with where to look when the rules say.</summary>
    public static string Missing(RaidDefinition raid, RaidDifficulty difficulty, string whereToLook) =>
        $"The portal can't find tier {Tiers.ToRoman(difficulty.tier)} of {raid.DisplayName} without a Trace: something of the place for it " +
        "to follow." + (string.IsNullOrWhiteSpace(whereToLook) ? "" : " " + whereToLook.Trim());

    /// <summary>The pity counter's key for a raid's Trace at a tier (CharacterProgress' plain runs).</summary>
    public static string PityKey(ItemDefinition trace) =>
        trace != null && trace.IsRaidTrace ? $"trace:{trace.RaidTrace.Raid.Id}:{trace.RaidTrace.Tier}" : null;

    /// <summary>
    /// Whether an elite's kill gives its Trace: by <paramref name="chance"/> (<paramref name="roll"/> in [0, 1)), or for sure once
    /// <paramref name="sureAfter"/> - 1 kills in a row gave none. The counter is kept in <paramref name="progress"/>: it starts again
    /// when one drops.
    /// </summary>
    public static bool RollWithPity(CharacterProgress progress, string key, float chance, int sureAfter, float roll)
    {
        if (progress == null || string.IsNullOrEmpty(key))
        {
            return roll < chance;
        }

        bool drops = roll < chance || progress.PlainRunOf(key) >= Mathf.Max(1, sureAfter) - 1;
        progress.NoteMade(key, plain: !drops);
        return drops;
    }
}
