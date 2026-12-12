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

    /// <summary>Where a player's Traces are looked for: the bag, and the chests at home (a Trace put away was no way in).</summary>
    public static List<ItemContainer> StoresOf(GameObject player)
    {
        var stores = new List<ItemContainer>();
        if (player != null && player.TryGetComponent(out ItemInventory inventory) && inventory.Container != null)
        {
            stores.Add(inventory.Container);
        }

        // Where the way is paid from too (MaterialPool.For): one's own chests.
        if (Place.AtHome && GameSession.Stash != null)
        {
            stores.Add(GameSession.Stash.Items);
        }

        return stores;
    }

    /// <summary>The kinds of Trace in <paramref name="stores"/> that open <paramref name="raid"/> at <paramref name="tier"/>, each once, in
    /// the stores' order.</summary>
    public static List<ItemDefinition> Held(IEnumerable<ItemContainer> stores, RaidDefinition raid, int tier)
    {
        var found = new List<ItemDefinition>();
        foreach (ItemContainer store in stores)
        {
            for (int i = 0; store != null && i < store.SlotCount; i++)
            {
                ItemStack stack = store.GetSlot(i);
                if (!stack.IsEmpty && stack.Item.IsRaidTrace && stack.Item.RaidTrace.Opens(raid, tier) && !found.Contains(stack.Item))
                {
                    found.Add(stack.Item);
                }
            }
        }

        return found;
    }

    /// <summary>Whether <paramref name="stores"/> hold a plain Trace for the raid's tier.</summary>
    public static bool HoldsPlain(IEnumerable<ItemContainer> stores, RaidDefinition raid, int tier) =>
        Held(stores, raid, tier).Exists(trace => trace.RaidTrace.IsPlain);

    /// <summary>
    /// The Trace a launch uses: <paramref name="wanted"/> when it opens the tier and is held; else a plain one. Null when there is neither:
    /// a Trace with a tale is spent only when chosen, never because it was the last one left (<see cref="Undecided"/> says so).
    /// </summary>
    public static ItemDefinition Pick(IEnumerable<ItemContainer> stores, RaidDefinition raid, RaidDifficulty difficulty, ItemDefinition wanted)
    {
        if (difficulty == null)
        {
            return null;
        }

        List<ItemDefinition> found = Held(stores, raid, difficulty.tier);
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

        return null;
    }

    // ----- The way the portal remembers -----

    /// <summary>Kept once a Trace has been followed to a raid's tier (among the character's used stones).</summary>
    private static string FollowedKey(RaidDefinition raid, int tier) => $"trace:followed:{raid.Id}:{tier}";

    public static bool HasFollowed(CharacterProgress progress, RaidDefinition raid, int tier) =>
        progress != null && raid != null && progress.HasUsedStone(FollowedKey(raid, tier));

    public static void NoteFollowed(CharacterProgress progress, RaidDefinition raid, int tier)
    {
        if (progress != null && raid != null)
        {
            progress.MarkStoneUsed(FollowedKey(raid, tier));
        }
    }

    /// <summary>The way never opened (a launch that failed, its Trace given back).</summary>
    public static void ForgetFollowed(CharacterProgress progress, RaidDefinition raid, int tier)
    {
        if (progress != null && raid != null)
        {
            progress.UnmarkStone(FollowedKey(raid, tier));
        }
    }

    /// <summary>The way the portal remembers to this tier by itself now (RaidTraceRules.Imprint), or null.</summary>
    public static RaidTraceRules.Imprint Remembered(RaidDefinition raid, RaidDifficulty difficulty) =>
        difficulty != null && Asked(raid) ? RaidTraceRules.Current.ImprintOf(raid, difficulty.tier, GameSession.Progress, GameSession.Quests) : null;

    /// <summary>Why a run that could set out waits for a choice, or null: only Traces with a tale are held for the tier, none is
    /// <paramref name="wanted"/> and the portal remembers no way there.</summary>
    public static string Undecided(RaidDefinition raid, RaidDifficulty difficulty, GameObject player, ItemDefinition wanted)
    {
        if (!Asked(raid) || difficulty == null || Remembered(raid, difficulty) != null)
        {
            return null;
        }

        List<ItemContainer> stores = StoresOf(player);
        List<ItemDefinition> found = Held(stores, raid, difficulty.tier);
        return found.Count == 0 || Pick(stores, raid, difficulty, wanted) != null ? null
            : found.Count == 1 ? $"{found[0].DisplayName} leads to a tale of its own. Choose it to follow it, or find a plain Trace."
            : "These Traces each lead to a tale of their own. Choose the one to follow, or find a plain Trace.";
    }

    /// <summary>Why the tier can't be opened for want of a Trace, in words for the player, or null when it can (or none is asked).</summary>
    public static string Check(RaidDefinition raid, RaidDifficulty difficulty, GameObject player)
    {
        if (!Asked(raid) || difficulty == null)
        {
            return null;
        }

        return Held(StoresOf(player), raid, difficulty.tier).Count > 0 || Remembered(raid, difficulty) != null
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
