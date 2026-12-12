using System;
using System.Collections.Generic;

/// <summary>One piece of deployed equipment kept after a failed raid, and how worn it was before and after.</summary>
public readonly struct EquipmentWear
{
    public readonly ItemDefinition Item;
    public readonly float Before;
    public readonly float After;

    public EquipmentWear(ItemDefinition item, float before, float after)
    {
        Item = item;
        Before = before;
        After = after;
    }
}

/// <summary>What one skill learned on a raid: its level before and after, the experience kept, and the raid's bonus, which
/// came home only on extraction.</summary>
public readonly struct SkillLesson
{
    public readonly ProficiencyDefinition Skill;
    public readonly int LevelBefore;
    public readonly int LevelAfter;
    public readonly int Experience;
    public readonly int Bonus;
    public readonly bool BonusKept;

    public SkillLesson(ProficiencyDefinition skill, int levelBefore, int levelAfter, int experience, int bonus, bool bonusKept)
    {
        Skill = skill;
        LevelBefore = levelBefore;
        LevelAfter = levelAfter;
        Experience = experience;
        Bonus = bonus;
        BonusKept = bonusKept;
    }
}

/// <summary>
/// How a raid went, for the summary shown back in Safe Haven: the outcome, how long it lasted, the modifiers used, what
/// the player came home with or lost compared with what they carried in, and – after a failed raid – the deployed
/// equipment that was kept but damaged (shown separately from losses, GDD §8.3).
/// </summary>
public sealed class RaidReport
{
    private readonly List<ItemAmount> itemsGained = new List<ItemAmount>();
    private readonly List<ItemAmount> itemsLost = new List<ItemAmount>();
    private readonly List<ResourceAmount> resourcesGained = new List<ResourceAmount>();
    private readonly List<ResourceAmount> resourcesLost = new List<ResourceAmount>();
    private readonly List<EquipmentWear> equipmentDamaged = new List<EquipmentWear>();

    private RaidReport(RaidSession session)
    {
        Definition = session.Definition;
        RaidName = session.Definition.DisplayName;
        Tier = session.Tier;
        Outcome = session.Outcome;
        TimeSpent = session.Elapsed;
        Modifiers = session.Modifiers;
        SparksUsed = session.SparksUsed;
        ReturnScene = session.ReturnScene;
        Gathering = session.Gathering;
        Events = session.EventLog;
        ItemsLeftBehind = new List<ItemAmount>(session.ItemsLeftBehind);
        ResourcesLeftBehind = new List<ResourceAmount>(session.ResourcesLeftBehind);
    }

    /// <summary>What the bag couldn't take and stayed out there (RaidSession.RecordLeftBehind).</summary>
    public IReadOnlyList<ItemAmount> ItemsLeftBehind { get; }
    public IReadOnlyList<ResourceAmount> ResourcesLeftBehind { get; }

    /// <summary>The weight of the items left behind, in the bag's units (kg).</summary>
    public float WeightLeftBehind
    {
        get
        {
            float total = 0f;
            foreach (ItemAmount entry in ItemsLeftBehind)
            {
                total += entry.Item != null ? entry.Item.Weight * entry.Amount : 0f;
            }

            return total;
        }
    }

    /// <summary>Finds brought home that nobody at home can use yet, and who could (HavenAnswers.Fill).</summary>
    public List<UnusedFind> NoUseYet { get; } = new List<UnusedFind>();
    /// <summary>What would have carried the load left behind, and who knows how to make it. Null when nothing was left.</summary>
    public HavenAnswer Carrier { get; set; }
    /// <summary>Who would mend the worn gear for less, while nobody at home does. Null otherwise.</summary>
    public HavenAnswer Mender { get; set; }

    public RaidDefinition Definition { get; }
    /// <summary>How the player gathered: swings, criticals and the forest's peak annoyance.</summary>
    public GatheringStats Gathering { get; }
    /// <summary>The raid events met and the choices made, in order.</summary>
    public IReadOnlyList<string> Events { get; }
    public string RaidName { get; }
    /// <summary>The tier it was run at (I = 1).</summary>
    public int Tier { get; }
    /// <summary>The scene the player goes back to after reading the report.</summary>
    public string ReturnScene { get; }
    public RaidOutcome Outcome { get; }
    public float TimeSpent { get; }
    public IReadOnlyList<RaidModifierDefinition> Modifiers { get; }
    public int SparksUsed { get; }
    public bool Extracted => Outcome == RaidOutcome.Extracted;
    /// <summary>What became of a cart in the raid, in a sentence. Empty when there was none.</summary>
    /// <summary>What killed the player, when something did.</summary>
    public string BroughtDownBy { get; set; }

    /// <summary>How to face what brought the player down (its journal advice), shown under it on the death screen. Not saved.</summary>
    public string KillerAdvice { get; set; }

    /// <summary>The last blows that mattered before the player fell (RecentBlows), oldest first; empty when they didn't. Not saved.</summary>
    public System.Collections.Generic.List<string> LastBlows { get; set; } = new System.Collections.Generic.List<string>();
    public string TransportLine { get; set; } = "";

    /// <summary>Adds a sentence to what the report says of carts, horses and the player's animals.</summary>
    public void AddTransportLine(string line)
    {
        if (!string.IsNullOrEmpty(line))
        {
            TransportLine = string.IsNullOrEmpty(TransportLine) ? line : TransportLine + " " + line;
        }
    }
    public bool TransportHome { get; set; }
    /// <summary>Who went along, or null.</summary>
    public ResidentDefinition Companion { get; set; }
    public bool CompanionLost { get; set; }
    /// <summary>The bond they reached on this raid, or null when it didn't change.</summary>
    public string CompanionNewRank { get; set; }
    /// <summary>What the raid made of them (Docs/PeopleSystemReview_2026-11-23.md §2.3): their fighting skill before and after.</summary>
    public ProficiencyDefinition CompanionSkill { get; set; }
    public int CompanionLevelBefore { get; set; }
    public int CompanionLevelAfter { get; set; }
    /// <summary>Marks the raid left on them (or turned into).</summary>
    public List<MarkDefinition> CompanionMarks { get; } = new List<MarkDefinition>();
    /// <summary>Their kit's weapon as it came home (empty with none).</summary>
    public ItemStack CompanionWeapon { get; set; }
    /// <summary>Their signature and stand called this raid, by hand and by itself (CompanionSignatureCaster).</summary>
    public int CompanionCalls { get; set; }
    /// <summary>Creatures they came to know better on this raid, as "Wolf II" (creature lore).</summary>
    public List<string> CompanionLore { get; } = new List<string>();
    /// <summary>What their knack did this raid, in words ("" when nothing worth saying: CompanionSignatureCaster.KnackWords).</summary>
    public string CompanionKnack { get; set; } = "";
    /// <summary>A raid calling's pick waits for the player (a bond rank reached that asks one).</summary>
    public bool CompanionPickWaits { get; set; }
    /// <summary>How far to Oathbound once their oath is sworn (CompanionCallings.OathWords), or empty.</summary>
    public string CompanionOath { get; set; } = "";
    /// <summary>The results screen showed what the raid made of them as cards (so the words leave it out).</summary>
    public bool CompanionShownAsCards { get; set; }
    /// <summary>Someone lost before, brought home by this raid. They don't know the player.</summary>
    public ResidentDefinition FoundAgain { get; set; }
    /// <summary>Someone lost before, found on this raid and left out there again.</summary>
    public ResidentDefinition LeftBehind { get; set; }
    /// <summary>Residents brought home by this raid.</summary>
    public List<ResidentDefinition> Rescued { get; } = new List<ResidentDefinition>();
    /// <summary>What each skill learned (ExperienceTracker.SettleRaid).</summary>
    public List<SkillLesson> Lessons { get; } = new List<SkillLesson>();

    /// <summary>Gear that came home worn, with its durability before and after: every deployed piece after a failed raid,
    /// what wore on the way (glancing blows) after an extraction.</summary>
    public IReadOnlyList<EquipmentWear> EquipmentDamaged => equipmentDamaged;

    /// <summary>Items the player has more of than they carried in: loot.</summary>
    public IReadOnlyList<ItemAmount> ItemsGained => itemsGained;
    /// <summary>Items the player has fewer of: used up, or everything carried after a failed raid.</summary>
    public IReadOnlyList<ItemAmount> ItemsLost => itemsLost;
    public IReadOnlyList<ResourceAmount> ResourcesGained => resourcesGained;
    public IReadOnlyList<ResourceAmount> ResourcesLost => resourcesLost;

    /// <summary>The total value (ItemDefinition.Value) of the items gained: the haul.</summary>
    public int ValueGained => ValueOf(itemsGained);
    /// <summary>The total value of the items lost or used up.</summary>
    public int ValueLost => ValueOf(itemsLost);

    public static int ValueOf(IEnumerable<ItemAmount> items)
    {
        int total = 0;
        foreach (ItemAmount entry in items)
        {
            if (entry.Item != null)
            {
                total += entry.Item.Value * entry.Amount;
            }
        }

        return total;
    }

    /// <param name="before">What the player carried into the raid. Null counts as nothing.</param>
    /// <param name="after">What the player comes home with: everything after an extraction, what is kept after a failure.</param>
    /// <param name="final">
    /// What the player held when the raid ended. Loot found during a failed raid shows as lost only when this is given.
    /// Null counts as the same as after.
    /// </param>
    /// <param name="damaged">Gear that came home worn: kept after a failed raid, or chipped on the way.</param>
    public static RaidReport Create(RaidSession session, PlayerSnapshot before, PlayerSnapshot after, PlayerSnapshot final = null,
        IEnumerable<EquipmentWear> damaged = null)
    {
        if (session == null)
        {
            throw new ArgumentNullException(nameof(session));
        }

        var report = new RaidReport(session);
        if (damaged != null)
        {
            report.equipmentDamaged.AddRange(damaged);
        }

        Fill(Count(before, s => s.CountItems()), Count(after, s => s.CountItems()), Count(final ?? after, s => s.CountItems()),
            (item, amount) => report.itemsGained.Add(new ItemAmount(item, amount)),
            (item, amount) => report.itemsLost.Add(new ItemAmount(item, amount)));
        Fill(Count(before, s => s.CountResources()), Count(after, s => s.CountResources()), Count(final ?? after, s => s.CountResources()),
            (resource, amount) => report.resourcesGained.Add(new ResourceAmount(resource, amount)),
            (resource, amount) => report.resourcesLost.Add(new ResourceAmount(resource, amount)));

        // Rarest first, so the best finds lead the summary.
        Comparison<ItemAmount> byRarityThenName = (a, b) =>
        {
            int rarity = b.Item.Rarity.CompareTo(a.Item.Rarity);
            return rarity != 0 ? rarity : string.Compare(a.Item.DisplayName, b.Item.DisplayName, StringComparison.OrdinalIgnoreCase);
        };
        Comparison<ResourceAmount> byResourceName = (a, b) => string.Compare(a.Resource.DisplayName, b.Resource.DisplayName, StringComparison.OrdinalIgnoreCase);
        report.itemsGained.Sort(byRarityThenName);
        report.itemsLost.Sort(byRarityThenName);
        report.resourcesGained.Sort(byResourceName);
        report.resourcesLost.Sort(byResourceName);
        return report;
    }

    private static Dictionary<T, int> Count<T>(PlayerSnapshot snapshot, Func<PlayerSnapshot, Dictionary<T, int>> counter)
    {
        return snapshot != null ? counter(snapshot) : new Dictionary<T, int>();
    }

    // Gained: what comes home beyond what went in. Lost: the most the player ever held of something (carried in, or held
    // at the end) minus what comes home, so loot found and then lost in a failed raid is listed too.
    private static void Fill<T>(Dictionary<T, int> before, Dictionary<T, int> after, Dictionary<T, int> final, Action<T, int> gained, Action<T, int> lost)
    {
        foreach (KeyValuePair<T, int> entry in after)
        {
            before.TryGetValue(entry.Key, out int had);
            if (entry.Value > had)
            {
                gained(entry.Key, entry.Value - had);
            }
        }

        var peak = new Dictionary<T, int>(before);
        foreach (KeyValuePair<T, int> entry in final)
        {
            peak.TryGetValue(entry.Key, out int had);
            peak[entry.Key] = Math.Max(had, entry.Value);
        }

        foreach (KeyValuePair<T, int> entry in peak)
        {
            after.TryGetValue(entry.Key, out int has);
            if (has < entry.Value)
            {
                lost(entry.Key, entry.Value - has);
            }
        }
    }
}
