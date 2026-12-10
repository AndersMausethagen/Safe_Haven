using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>When a rumour can be true: some things are only out there at some hours.</summary>
public enum RumourHour
{
    Any = 0,
    /// <summary>Only when the raid rolled night or dusk.</summary>
    Dark = 1,
}

/// <summary>
/// Something the portal's briefing says is out there on this run (GDD §7.5), and it is true: the raid's event of the same
/// name stands at a place chosen for it on the map, shown on the HUD from the first moment. It gives a run its reason. A
/// rumour only comes up while it can still matter: nobody is sought who has come home, and no plans for what is already
/// known. To add one: a new asset in the raid's Raid Rumours pool, with a raid event for what is found there.
/// </summary>
[CreateAssetMenu(fileName = "RaidRumour", menuName = "Safe Haven/Raids/Raid Rumour")]
public sealed class RaidRumourDefinition : ScriptableObject
{
    [Tooltip("Stable unique identifier.")]
    [SerializeField] private string id;
    [Tooltip("The line in the briefing: \"A wounded smith was seen near the old mine.\" Says what, not where.")]
    [SerializeField, TextArea] private string briefing;
    [Tooltip("What stands there. Its site, choices and outcomes are the rumour's reward.")]
    [SerializeField] private RaidEventDefinition site;
    [Tooltip("The kind of place it wants to stand in, if the map has one. Empty: whatever is there.")]
    [SerializeField] private RaidSetPieceDefinition setPiece;
    [Tooltip("Relative chance against the other rumours that could come up.")]
    [SerializeField, Min(0f)] private float weight = 1f;
    [Tooltip("0: there from the start. 1: it appears as the raid's first danger stage begins (The Mist Stirs); 2: the second (The Hunt). " +
             "The briefing shows it with an hourglass. Rescues from the second on call out at The Mist Stirs, and some rumours come late, so " +
             "a raid's purpose isn't spent in its first third (Docs/RaidLoopResearch_2026-11-22.md #2, #9).")]
    [SerializeField, Range(0, 3)] private int appearsAtStage;

    [Header("When it comes up")]
    [SerializeField] private RumourHour hour = RumourHour.Any;
    [Tooltip("Only while this person hasn't come home.")]
    [SerializeField] private ResidentDefinition seeks;
    [Tooltip("Only once this person has come home (or fallen since): who is found next follows a designed order, each answering " +
             "the problem the last one left (Docs/RescueOrder.md).")]
    [SerializeField] private ResidentDefinition afterHome;
    [Tooltip("Only while the player doesn't yet know everything this item teaches.")]
    [SerializeField] private ItemDefinition teaches;
    [Tooltip("Only while a ward breach is waiting or close at hand.")]
    [SerializeField] private bool breachComing;
    [Tooltip("Not before this many raids have been survived.")]
    [SerializeField, Min(0)] private int afterExtractions;
    [Tooltip("Only once this building stands at home: a craftsman is sought when there is somewhere for them to work.")]
    [SerializeField] private BuildingDefinition needsBuilding;
    [Tooltip("The tier that building must stand at.")]
    [SerializeField, Min(1)] private int needsTier = 1;
    [Tooltip("Only until this boss has been beaten.")]
    [SerializeField] private BossDefinition untilBeaten;
    [Tooltip("Comes up ahead of any chosen at random, as soon as it can.")]
    [SerializeField] private bool urgent;
    [Tooltip("Only while someone lost on a raid is still out there. {0} in the briefing is their name. Comes on top of the run's " +
             "count (Raid Rumours › Recovery Takes Slots).")]
    [SerializeField] private bool seeksLost;
    [Tooltip("Only while an animal of the player's lost on a raid is still out there (LostBeast). {0} in the briefing is its name. " +
             "Comes on top of the run's count (Raid Rumours › Recovery Takes Slots).")]
    [SerializeField] private bool seeksLostBeast;
    [Tooltip("Seeks Lost Beast: which kind of animal (its words and its site are for that kind).")]
    [SerializeField] private BeastKind lostBeastKind = BeastKind.Horse;
    [Tooltip("Only while the Haven has no hound, at home or lost (a wolf den's pup).")]
    [SerializeField] private bool wantsHound;
    [Tooltip("Only while the forest is gathering to push on one of the Haven's lands (Territory). {0} in the briefing is the region.")]
    [SerializeField] private bool forestPushing;
    [Tooltip("Only while this quest is under way (started, not yet done): a rumour that leads the quest on, such as the hollow it asks " +
             "for. In co-op the host's quests decide, so friends hear the same rumours. Empty: whatever the quests.")]
    [SerializeField] private QuestDefinition whileQuest;
    [Tooltip("Only while goods the night carried off from the Haven lie out there (HavenTidings' Taken by the Night).")]
    [SerializeField] private bool takenByNight;

    public string Id => string.IsNullOrWhiteSpace(id) ? name : id;
    public bool TakenByNight => takenByNight;
    public QuestDefinition WhileQuest => whileQuest;
    /// <summary>0: there from the start; else the danger stage (1 the first) whose start it appears at.</summary>
    public int AppearsAtStage => appearsAtStage;

    /// <summary>When it appears in <paramref name="raid"/>, for the briefing ("when The Mist Stirs begins"), or null from the start.</summary>
    public string AppearsWhen(RaidDefinition raid)
    {
        if (appearsAtStage <= 0 || raid == null || raid.Stages.Count == 0)
        {
            return null;
        }

        RaidStage stage = raid.Stages[Mathf.Min(appearsAtStage, raid.Stages.Count) - 1];
        return stage != null ? $"when {stage.DisplayName} begins" : null;
    }
    public string Briefing => briefing;
    public bool SeeksLost => seeksLost;
    public bool SeeksLostBeast => seeksLostBeast;

    /// <summary>
    /// It leads to someone or an animal of the player's lost on a raid (Seeks Lost, Seeks Lost Beast). Such a rumour comes on top of a
    /// run's count and never takes one of its places (the user, 2026-12-10, answer 21; RaidRumoursSystem › Recovery Takes Slots).
    /// </summary>
    public bool Recovers => seeksLost || seeksLostBeast;
    public BeastKind LostBeastKind => lostBeastKind;
    public bool WantsHound => wantsHound;
    public bool ForestPushing => forestPushing;

    /// <summary>The line in the briefing as this game has it: the name of whoever it leads to.</summary>
    public string BriefingFor(IHavenView settlement)
    {
        FallenRecord lost = seeksLost ? settlement.LostToFind : null;
        if (lost != null)
        {
            return string.Format(briefing, lost.Resident.DisplayName);
        }

        LostBeast beast = seeksLostBeast ? settlement.LostBeastOf(lostBeastKind) : null;
        if (beast != null)
        {
            return string.Format(briefing, beast.name);
        }

        TerritoryState.Push push = forestPushing ? settlement.Territory.Incursion : null;
        return push != null ? string.Format(briefing, push.Region) : briefing;
    }
    public RaidEventDefinition Site => site;
    public RaidSetPieceDefinition SetPiece => setPiece;
    public float Weight => weight;
    public bool Urgent => urgent;
    public ResidentDefinition Seeks => seeks;
    public ResidentDefinition AfterHome => afterHome;

    /// <summary>
    /// Whether it can come up for this hour and this state of the game. <paramref name="questsUnderWay"/> are the ids of the quests under
    /// way (<see cref="RaidRumours.QuestsUnderWay"/>); null: none is, so a rumour that waits on a quest doesn't come up.
    /// </summary>
    public bool CanComeUp(RaidTimeOfDay timeOfDay, IHavenView settlement, PlayerCrafting crafting, IReadOnlyList<string> questsUnderWay = null)
    {
        if (site == null || weight <= 0f || settlement.SuccessfulExtractions < afterExtractions)
        {
            return false;
        }

        if (whileQuest != null && !RaidRumours.Contains(questsUnderWay, whileQuest.Id))
        {
            return false;
        }

        if (hour == RumourHour.Dark && (timeOfDay == null || !timeOfDay.IsDark))
        {
            return false;
        }

        if (seeksLost && settlement.LostToFind == null)
        {
            return false;
        }

        if (seeksLostBeast && settlement.LostBeastOf(lostBeastKind) == null)
        {
            return false;
        }

        if (wantsHound && settlement.HasHound)
        {
            return false;
        }

        if (forestPushing && settlement.Territory.Incursion == null)
        {
            return false;
        }

        if (takenByNight && settlement.TakenByNight.Count == 0)
        {
            return false;
        }

        if (seeks != null && settlement.HasResident(seeks))
        {
            return false;
        }

        if (afterHome != null && !settlement.HasResident(afterHome))
        {
            return false;
        }

        if (untilBeaten != null && settlement.IsBossDefeated(untilBeaten.Id))
        {
            return false;
        }

        if (needsBuilding != null && settlement.BuiltTier(needsBuilding) < needsTier)
        {
            return false;
        }

        return (teaches == null || crafting == null || !crafting.KnowsAll(teaches)) && (!breachComing || settlement.BreachIsNear);
    }
}

/// <summary>Picks which rumours a run has. The briefing and the raid ask with the same seed, so they always agree.</summary>
public static class RaidRumours
{
    /// <summary>
    /// The rumours of a run: as many as the raid's Raid Rumours system asks for, plus what home adds, then on top of those every rumour
    /// that leads to someone or an animal lost on a raid (<see cref="RaidRumourDefinition.Recovers"/>). Empty for a raid without one.
    /// <paramref name="fromBuildings"/> is everything home adds (RaidSession.ExtraRumours: buildings, residents' jobs and tidings,
    /// counted at launch, the host's in co-op); left out, the buildings and jobs of <paramref name="settlement"/> now.
    /// <paramref name="questsUnderWay"/> are the ids of the quests under way that a rumour may wait on (RaidSession.QuestsUnderWay: the
    /// host's, in co-op, so a friend's game picks the same); left out, this player's own, now.
    /// </summary>
    public static List<RaidRumourDefinition> For(RaidDefinition raid, int seed, IHavenView settlement, PlayerCrafting crafting, float rumourScale = 1f,
        int? fromBuildings = null, IReadOnlyList<string> questsUnderWay = null)
    {
        var picked = new List<RaidRumourDefinition>();
        RaidRumoursSystem system = raid != null ? raid.GetSystem<RaidRumoursSystem>() : null;
        if (system == null || !system.Enabled)
        {
            return picked;
        }

        RaidTimeOfDay hour = RaidTimeOfDay.For(raid, seed);
        questsUnderWay ??= QuestsUnderWay(GameSession.Quests);
        var candidates = new List<RaidRumourDefinition>();
        var weights = new List<float>();
        // Those that lead to someone or an animal lost on a raid come on top of the run's count, never in one of its places (the user,
        // 2026-12-10, answer 21: urgent, they took the places first, so one failed raid that lost a horse and a hound pushed the next
        // rescue out of the briefing). Kept out of the draw, they leave the run's own picks as they would be with nobody lost, in a
        // friend's game too, whose lost ones are its own. Recovery Takes Slots: the old way.
        bool onTop = !system.RecoveryTakesSlots;
        var recovering = new List<RaidRumourDefinition>();
        foreach (RaidRumourDefinition rumour in system.Pool)
        {
            if (rumour == null || !rumour.CanComeUp(hour, settlement, crafting, questsUnderWay))
            {
                continue;
            }

            if (onTop && rumour.Recovers)
            {
                recovering.Add(rumour);
                continue;
            }

            candidates.Add(rumour);
            weights.Add(rumour.Weight);
        }

        var random = new System.Random(RaidLayout.SeedFor(seed, "Rumours"));
        // A run's own count is the whole of what home adds (buildings, jobs, tidings), counted once at launch and the host's in co-op
        // (review 2026-12-01: a friend counted their own Haven's jobs and none of the host's tidings, and heard other rumours).
        int extra = fromBuildings ?? HavenReadiness.ExtraRumours + settlement.JobBonus(job => job.ExtraRumours);
        int wanted = Mathf.RoundToInt(system.Count * rumourScale) + extra;
        for (int i = candidates.Count - 1; i >= 0 && picked.Count < wanted; i--)
        {
            if (candidates[i].Urgent)
            {
                picked.Add(candidates[i]);
                candidates.RemoveAt(i);
                weights.RemoveAt(i);
            }
        }

        while (picked.Count < wanted && candidates.Count > 0)
        {
            int index = RaidLayout.PickWeighted(random, weights);
            if (index < 0)
            {
                break;
            }

            picked.Add(candidates[index]);
            candidates.RemoveAt(index);
            weights.RemoveAt(index);
        }

        picked.AddRange(recovering);
        return picked;
    }

    /// <summary>
    /// The order a run's rumours take the map's spots (RaidRumourDirector): those that ask for a kind of place first; with
    /// <paramref name="onTopLast"/>, those on top of the run's count (<see cref="RaidRumourDefinition.Recovers"/>) after all the rest, so
    /// they take what is left and the run's own rumours stand where they would without them. Otherwise in the list's order.
    /// </summary>
    public static List<RaidRumourDefinition> PlacingOrder(IReadOnlyList<RaidRumourDefinition> rumours, bool onTopLast)
    {
        var order = new List<RaidRumourDefinition>(rumours.Count);
        // Four passes, each in the list's order: own with a place asked for, own, then on top with a place, on top.
        for (int pass = 0; pass < 4; pass++)
        {
            bool late = pass >= 2;
            bool asksForPlace = pass % 2 == 0;
            foreach (RaidRumourDefinition rumour in rumours)
            {
                if (rumour != null && (onTopLast && rumour.Recovers) == late && (rumour.SetPiece != null) == asksForPlace)
                {
                    order.Add(rumour);
                }
            }
        }

        return order;
    }

    /// <summary>
    /// The ids of the quests under way in <paramref name="quests"/> (started, not yet done or handed in), in id order so a co-op invite
    /// carries the same list for the same quests. Empty without a log.
    /// </summary>
    public static List<string> QuestsUnderWay(QuestLog quests)
    {
        var ids = new List<string>();
        if (quests == null)
        {
            return ids;
        }

        foreach (QuestLog.Entry entry in quests.Entries)
        {
            if (entry?.Quest != null && entry.Status == QuestStatus.Active)
            {
                ids.Add(entry.Quest.Id);
            }
        }

        ids.Sort(StringComparer.Ordinal);
        return ids;
    }

    /// <summary>True when <paramref name="ids"/> holds <paramref name="id"/>; false for none.</summary>
    public static bool Contains(IReadOnlyList<string> ids, string id)
    {
        if (ids == null || string.IsNullOrEmpty(id))
        {
            return false;
        }

        for (int i = 0; i < ids.Count; i++)
        {
            if (string.Equals(ids[i], id, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>A raid's rumours: what the briefing can promise, and how many a run has.</summary>
[Serializable]
public sealed class RaidRumoursSystem : RaidSystem
{
    [SerializeField] private List<RaidRumourDefinition> pool = new List<RaidRumourDefinition>();
    [Tooltip("How many rumours a run has, before a Tracker's help.")]
    [SerializeField, Min(0)] private int count = 2;
    [Tooltip("Off (the user's rule, 2026-12-10): a rumour that leads to someone or an animal lost on a raid (Seeks Lost, Seeks Lost Beast) " +
             "comes on top of Count, never in one of its places. On: the old way, it takes one of Count's places, ahead of the rest when urgent.")]
    [SerializeField] private bool recoveryTakesSlots;

    public IReadOnlyList<RaidRumourDefinition> Pool => pool;
    public int Count => count;
    /// <summary>The old way: a rumour that recovers one lost takes one of the run's places (see the field's tooltip).</summary>
    public bool RecoveryTakesSlots => recoveryTakesSlots;
    public override string DisplayName => "Raid Rumours";
    public override string Description => "What the briefing says is out there this run, each standing at its own place on the map.";

    public override void Install(RaidDirector director)
    {
        if (!director.TryGetComponent(out RaidEventDirector _))
        {
            director.gameObject.AddComponent<RaidEventDirector>();
        }

        if (!director.TryGetComponent(out RaidRumourDirector _))
        {
            director.gameObject.AddComponent<RaidRumourDirector>();
        }
    }

#if UNITY_EDITOR
    /// <summary>Fills in the pool (builders and tests).</summary>
    public void Configure(IEnumerable<RaidRumourDefinition> rumours, int perRun, bool recoveryTakesSlots = false)
    {
        pool = new List<RaidRumourDefinition>(rumours);
        count = perRun;
        this.recoveryTakesSlots = recoveryTakesSlots;
    }
#endif
}
