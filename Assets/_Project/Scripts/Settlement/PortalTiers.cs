using System.Collections.Generic;

/// <summary>
/// The portal's tier: the one ladder the Haven shows its progress on (decision 8.3 of the design review, 2026-11-14, after
/// the spec's §4.3). It is made of what already exists: 0 Dormant (not repaired), 1 Awakened (repaired), then one per
/// ward level: 2 Stabilized, 3 Restored, 4 Reclaimed. Raising it costs the ward level's materials and asks one or two
/// more things (a building at a tier, a resident at home, a boss beaten: SettlementSettings.WardLevel). The other ladders
/// (renown, building tiers, gear) stay, shown as what the next tier needs. Names and lines are data (SettlementSettings).
/// </summary>
public static class PortalTiers
{
    /// <summary>What raising to <paramref name="level"/> costs, in words: its things, then its essence.</summary>
    public static string CostText(SettlementSettings.WardLevel level) =>
        level == null ? "" : AmountText.Describe(level.items) + (level.items.Count > 0 && level.cost.Count > 0 ? ", " : "") + AmountText.Describe(level.cost);

    /// <summary>The portal's tier now.</summary>
    public static int Current => Of(GameSession.Here);

    /// <summary>The tier a settlement's portal stands at.</summary>
    public static int Of(IHavenView settlement) => settlement == null || !settlement.PortalRepaired ? 0 : 1 + settlement.WardLevel;

    /// <summary>The highest tier there is.</summary>
    public static int Most => 1 + SettlementSettings.Current.WardLevels.Count;

    public static string Name(int tier) => SettlementSettings.Current.PortalTierName(tier);

    /// <summary>"Tier II · Stabilized".</summary>
    public static string Title(int tier) => $"Tier {Tiers.ToRoman(tier)} · {Name(tier)}";

    public static string Line(int tier) => SettlementSettings.Current.PortalTierLine(tier);

    /// <summary>What raising to <paramref name="level"/> opens, in words: its raids, or where the lands' ways answer for those (RaidTraceRules
    /// › Ways Replace The Ward) the time it gives every raid. Empty when it says nothing.</summary>
    public static string Opens(SettlementSettings.WardLevel level)
    {
        bool byWays = RaidTraceRules.Current != null && RaidTraceRules.Current.WaysReplaceTheWard;
        return level == null ? "" : !byWays ? level.opens ?? ""
            : level.raidSeconds > 0f ? $"Every raid lasts {RaidStats.FormatTime(level.raidSeconds)} longer." : "";
    }

    /// <summary>The ward level that raises the portal past this tier, or null (not repaired yet, or the last tier).</summary>
    public static SettlementSettings.WardLevel Next(IHavenView settlement)
    {
        IReadOnlyList<SettlementSettings.WardLevel> levels = SettlementSettings.Current.WardLevels;
        return settlement != null && settlement.PortalRepaired && settlement.WardLevel < levels.Count ? levels[settlement.WardLevel] : null;
    }

    /// <summary>
    /// True when the portal's next tier could be raised now: nothing it waits for is missing and <paramref name="player"/> has its
    /// materials at hand (the bag, and the stash at home), as the portal's own Raise entry asks. A rank reached then waits for the raise,
    /// so the two share one ceremony (HavenMilestones.MarkRank).
    /// </summary>
    public static bool WithinReach(IHavenView settlement, UnityEngine.GameObject player)
    {
        SettlementSettings.WardLevel next = Next(settlement);
        return next != null && player != null && Missing(next, settlement).Length == 0 && MaterialPool.For(player).CanAfford(next.cost, next.items);
    }

    /// <summary>What still has to happen before a ward level can be raised, beyond its materials, for the player:
    /// "Needs a Smithy at Tier II and Yrsa living here." Empty when nothing is missing.</summary>
    /// <summary>
    /// True once the portal has said what this tier means: its Introduced By quest is done, or under way with its first step done
    /// (the user, 2026-11-22: the first raise was a button that did something nobody had told them of). Always on a friend's Haven
    /// (the host's quests decide there) and with no quest set.
    /// </summary>
    public static bool Introduced(SettlementSettings.WardLevel level)
    {
        if (level == null || level.introducedBy == null || HavenVisit.IsVisiting || Cheats.NoRequirements)
        {
            return true;
        }

        QuestStatus status = GameSession.Quests.StatusOf(level.introducedBy);
        return status == QuestStatus.Completed || (status == QuestStatus.Active && !GameSession.Quests.Get(level.introducedBy).IsObjectiveOpen(0));
    }

    public static string Missing(SettlementSettings.WardLevel level, IHavenView settlement)
    {
        if (level == null || Cheats.NoRequirements)
        {
            return "";
        }

        var missing = new List<string>();
        // Not raised before the portal has said what raising it means (WardLevel › Introduced By: Steady the Door's first step).
        if (!Introduced(level))
        {
            missing.Add("you to hear the portal out first");
        }

        foreach (BuildingRequirement requirement in level.requires)
        {
            if (requirement.building != null && BuildingUnlocks.HighestTier(requirement.building) < requirement.tier)
            {
                missing.Add(BuildingUnlocks.Describe(requirement));
            }
        }

        foreach (ResidentDefinition resident in level.residents)
        {
            if (resident != null && settlement.Find(resident) == null)
            {
                missing.Add($"{resident.DisplayName} living here");
            }
        }

        int beaten = settlement.DefeatedBosses.Count;
        if (beaten < level.bossesBeaten)
        {
            missing.Add(level.bossesBeaten - beaten == 1 ? "a great foe of the woods beaten" : $"{level.bossesBeaten - beaten} more great foes beaten");
        }

        return missing.Count > 0 ? $"Needs {string.Join(" and ", missing)}." : "";
    }
}
