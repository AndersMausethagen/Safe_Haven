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

/// <summary>How a rumour finds its place on the map (RaidRumours.WhereTheyStand).</summary>
public enum RumourPlaceKind
{
    /// <summary>At one of the map's places for rumours.</summary>
    AtSpot = 0,
    /// <summary>A few steps beside one of them: the rumours of the lost, standing together.</summary>
    BesideSpot = 1,
    /// <summary>Somewhere out of sight, far enough from where the player arrives: a painted map, or no place left.</summary>
    Anywhere = 2,
    /// <summary>A few steps beside wherever the first of the lost stood (a map with no places for rumours).</summary>
    BesideTheLost = 3,
}

/// <summary>Where one rumour stands: how, and the map's place it stands at or beside (-1 for none).</summary>
public readonly struct RumourPlace
{
    public RumourPlace(RumourPlaceKind kind, int spot)
    {
        Kind = kind;
        Spot = spot;
    }

    public RumourPlaceKind Kind { get; }
    /// <summary>An index into the map's places for rumours (RaidMap.RumourSpots); -1 for Anywhere and Beside The Lost.</summary>
    public int Spot { get; }

    public override string ToString() => $"{Kind} {Spot}";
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
    /// <summary>It is only there at dusk or by night (Hour).</summary>
    public bool OnlyInTheDark => hour == RumourHour.Dark;
    public ResidentDefinition Seeks => seeks;
    public ResidentDefinition AfterHome => afterHome;

    /// <summary>
    /// Whether it can come up for this hour and this state of the game. <paramref name="questsUnderWay"/> are the ids of the quests under
    /// way (<see cref="RaidRumours.QuestsUnderWay"/>); null: none is, so a rumour that waits on a quest doesn't come up.
    /// <paramref name="asTale"/>: brought by a Trace (RaidTrace.Tale), which is the run's reason, so the hour, the extractions and the
    /// building it waits for don't hold it back; what makes it pointless still does (the one sought home, the plans known, a hound kept).
    /// </summary>
    public bool CanComeUp(RaidTimeOfDay timeOfDay, IHavenView settlement, PlayerCrafting crafting, IReadOnlyList<string> questsUnderWay = null,
        bool asTale = false)
    {
        if (site == null || (!asTale && (weight <= 0f || settlement.SuccessfulExtractions < afterExtractions)))
        {
            return false;
        }

        if (whileQuest != null && !RaidRumours.Contains(questsUnderWay, whileQuest.Id))
        {
            return false;
        }

        if (!asTale && hour == RumourHour.Dark && (timeOfDay == null || !timeOfDay.IsDark))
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

        if (!asTale && needsBuilding != null && settlement.BuiltTier(needsBuilding) < needsTier)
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
    /// host's, in co-op, so a friend's game picks the same); left out, this player's own, now. <paramref name="tales"/> are the ids of the
    /// rumours the run's Trace brings (RaidSession.Tales): from the raid's pool, on top of the run's own, so the run's picks stay as they
    /// would be without them.
    /// </summary>
    public static List<RaidRumourDefinition> For(RaidDefinition raid, int seed, IHavenView settlement, PlayerCrafting crafting, float rumourScale = 1f,
        int? fromBuildings = null, IReadOnlyList<string> questsUnderWay = null, IReadOnlyList<string> tales = null)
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
        // Whoever is to be brought home comes before every other, then the urgent, then the rest. The urgent ones took the places in
        // the pool's order, so two side quests under way kept the next person off every raid until they were done, and one quest's
        // rumour kept another's away (2026-12-12). Now they draw for the places too, so each comes up in turn.
        // With Recovery Takes Slots those lost are among the candidates, ahead of everyone, as they were.
        Draw(random, candidates, weights, picked, wanted, rumour => rumour.Urgent && rumour.Recovers);
        Draw(random, candidates, weights, picked, wanted, rumour => rumour.Urgent && rumour.Seeks != null);
        Draw(random, candidates, weights, picked, wanted, rumour => rumour.Urgent);
        Draw(random, candidates, weights, picked, wanted, _ => true);

        // A Trace's tale, on top (the run's own picks are drawn without it, so every game on the run draws the same).
        if (tales != null && tales.Count > 0)
        {
            foreach (RaidRumourDefinition rumour in system.Pool)
            {
                if (rumour != null && Contains(tales, rumour.Id) && !picked.Contains(rumour) && !recovering.Contains(rumour)
                    && rumour.CanComeUp(hour, settlement, crafting, questsUnderWay, asTale: true))
                {
                    picked.Add(rumour);
                }
            }
        }

        picked.AddRange(recovering);
        return picked;
    }

    // Moves candidates `which` allows into `picked`, drawn by their weights, until the run has its count.
    private static void Draw(System.Random random, List<RaidRumourDefinition> candidates, List<float> weights, List<RaidRumourDefinition> picked,
        int wanted, Predicate<RaidRumourDefinition> which)
    {
        var chances = new List<float>(weights.Count);
        for (int i = 0; i < candidates.Count; i++)
        {
            chances.Add(which(candidates[i]) ? weights[i] : 0f);
        }

        while (picked.Count < wanted)
        {
            int index = RaidLayout.PickWeighted(random, chances);
            if (index < 0)
            {
                return;
            }

            picked.Add(candidates[index]);
            candidates.RemoveAt(index);
            weights.RemoveAt(index);
            chances.RemoveAt(index);
        }
    }

    /// <summary>
    /// The urgent rumour of <paramref name="raid"/> that could come up now but for the light: whoever is sought, or a quest's, seen only
    /// after dark (Runa's marks). Null when none waits for the dark, or the raid has no dark hour. The planner offers to wait for dusk
    /// then (RaidPlan.WaitForDark): fewer than half the runs are dark, so the next person could stay away for many (2026-12-12).
    /// </summary>
    public static RaidRumourDefinition WaitsForDark(RaidDefinition raid, IHavenView settlement, IReadOnlyList<string> questsUnderWay = null)
    {
        RaidRumoursSystem system = raid != null ? raid.GetSystem<RaidRumoursSystem>() : null;
        RaidTimeOfDay dusk = RaidTimeOfDay.DuskOf(raid);
        if (system == null || !system.Enabled || dusk == null)
        {
            return null;
        }

        questsUnderWay ??= QuestsUnderWay(GameSession.Quests);
        RaidRumourDefinition waiting = null;
        foreach (RaidRumourDefinition rumour in system.Pool)
        {
            if (rumour != null && rumour.Urgent && rumour.OnlyInTheDark && rumour.CanComeUp(dusk, settlement, null, questsUnderWay)
                && (waiting == null || (waiting.Seeks == null && rumour.Seeks != null)))
            {
                waiting = rumour;
            }
        }

        return waiting;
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
    /// Where each of <paramref name="rumours"/> stands, one entry for each, in the same order (RaidRumourDirector works the spots out on
    /// the ground). <paramref name="spots"/> are the map's places for rumours (RaidMap.RumourSpots; none on a painted map) and
    /// <paramref name="piecesAt"/> the kind of place at each (null where none). The run's own rumours take the spots first, in the list's
    /// order (give <see cref="PlacingOrder"/>'s), each the spot with the kind of place it asks for, else the first left; with no spot left,
    /// anywhere far off. With <paramref name="onTop"/>, every rumour of the lost (<see cref="RaidRumourDefinition.Recovers"/>) stands at
    /// one place they share (the user, 2026-12-10, answer 21; finding companions-2: their own place, or all the lost at one site): the
    /// first takes a spot the run's own rumours left, the others stand beside it; with none left, all stand beside the run's own spot
    /// farthest from <paramref name="arrival"/>. So the lost never take a spot from the run's own, never stand near where the player
    /// arrives while the map has places for rumours, and none is left out. Without, the old way: they take the spots as any rumour does.
    /// Pure, for tests.
    /// </summary>
    public static List<RumourPlace> WhereTheyStand(IReadOnlyList<RaidRumourDefinition> rumours, IReadOnlyList<Vector3> spots,
        IReadOnlyList<RaidSetPieceDefinition> piecesAt, Vector3 arrival, bool onTop)
    {
        var places = new RumourPlace[rumours.Count];
        int spotCount = spots != null ? spots.Count : 0;
        var free = new List<int>(spotCount);
        for (int i = 0; i < spotCount; i++)
        {
            free.Add(i);
        }

        // The run's own first, whatever the list's order, so the lost never take a spot one of them would have had.
        var own = new List<int>();
        for (int i = 0; i < rumours.Count; i++)
        {
            if (onTop && rumours[i] != null && rumours[i].Recovers)
            {
                continue;
            }

            if (free.Count == 0)
            {
                places[i] = new RumourPlace(RumourPlaceKind.Anywhere, -1);
                continue;
            }

            int spot = TakeSpot(free, rumours[i] != null ? rumours[i].SetPiece : null, piecesAt);
            own.Add(spot);
            places[i] = new RumourPlace(RumourPlaceKind.AtSpot, spot);
        }

        // Then the lost, all at one place.
        int shared = -1;
        bool first = true;
        for (int i = 0; i < rumours.Count; i++)
        {
            if (!onTop || rumours[i] == null || !rumours[i].Recovers)
            {
                continue;
            }

            if (!first)
            {
                places[i] = shared >= 0 ? new RumourPlace(RumourPlaceKind.BesideSpot, shared) : new RumourPlace(RumourPlaceKind.BesideTheLost, -1);
                continue;
            }

            first = false;
            if (free.Count > 0)
            {
                shared = TakeSpot(free, rumours[i].SetPiece, piecesAt);
                places[i] = new RumourPlace(RumourPlaceKind.AtSpot, shared);
            }
            else if (own.Count > 0)
            {
                shared = FarthestFrom(spots, own, arrival);
                places[i] = new RumourPlace(RumourPlaceKind.BesideSpot, shared);
            }
            else
            {
                places[i] = new RumourPlace(RumourPlaceKind.Anywhere, -1);
            }
        }

        return new List<RumourPlace>(places);
    }

    // The free spot with the kind of place asked for, else the first left, taken off the free list (as the director always took them).
    private static int TakeSpot(List<int> free, RaidSetPieceDefinition wanted, IReadOnlyList<RaidSetPieceDefinition> piecesAt)
    {
        int chosen = 0;
        for (int i = 0; wanted != null && piecesAt != null && i < free.Count; i++)
        {
            if (free[i] < piecesAt.Count && piecesAt[free[i]] == wanted)
            {
                chosen = i;
                break;
            }
        }

        int spot = free[chosen];
        free.RemoveAt(chosen);
        return spot;
    }

    // Measured flat, as the other distances to a rumour's place are.
    private static int FarthestFrom(IReadOnlyList<Vector3> spots, List<int> among, Vector3 from)
    {
        int farthest = among[0];
        float most = -1f;
        foreach (int index in among)
        {
            Vector3 flat = spots[index] - from;
            flat.y = 0f;
            if (flat.sqrMagnitude > most)
            {
                most = flat.sqrMagnitude;
                farthest = index;
            }
        }

        return farthest;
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

    /// <summary>
    /// True when someone waits to be rescued out there (the portal's home line, PortalHomeVoice): a rumour that seeks a person can come
    /// up now on a run of one of <paramref name="raids"/>, at an hour that raid is played at. Open raids only, never a boss encounter.
    /// </summary>
    public static bool RescueWaits(IEnumerable<RaidDefinition> raids, IHavenView settlement, PlayerCrafting crafting, IReadOnlyList<string> questsUnderWay)
    {
        if (raids == null || settlement == null)
        {
            return false;
        }

        foreach (RaidDefinition raid in raids)
        {
            if (raid == null || raid.IsEncounter || raid.IsLocked)
            {
                continue;
            }

            RaidRumoursSystem system = raid.GetSystem<RaidRumoursSystem>();
            if (system == null || !system.Enabled)
            {
                continue;
            }

            foreach (RaidRumourDefinition rumour in system.Pool)
            {
                if (rumour != null && rumour.Seeks != null && AtSomeHour(rumour, raid, settlement, crafting, questsUnderWay))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // A rumour of the dark (Runa's) waits for a night run as much as any other waits for the next.
    private static bool AtSomeHour(RaidRumourDefinition rumour, RaidDefinition raid, IHavenView settlement, PlayerCrafting crafting, IReadOnlyList<string> questsUnderWay)
    {
        IReadOnlyList<RaidTimeOfDay> hours = raid.TimesOfDay;
        if (hours == null || hours.Count == 0)
        {
            return rumour.CanComeUp(null, settlement, crafting, questsUnderWay);
        }

        foreach (RaidTimeOfDay hour in hours)
        {
            if (hour != null && hour.chance > 0f && rumour.CanComeUp(hour, settlement, crafting, questsUnderWay))
            {
                return true;
            }
        }

        return false;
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
