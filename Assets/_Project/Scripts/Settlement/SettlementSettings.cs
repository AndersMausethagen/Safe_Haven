using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tuning for Safe Haven as a place (GDD §6, §7.3, §13.5): repairing the portal, Portal Spark time extensions, the Heart
/// Tree's ward and its upgrades, and the Purification Altar. Read by RaidPortal, RaidPreparationWindow, HomePortal,
/// BuildPlacer and SettlementSystem. Edit it on the Settlement page of the Systems Editor.
/// </summary>
[CreateAssetMenu(fileName = "SettlementSettings", menuName = "Safe Haven/Settings/Settlement Settings")]
public sealed class SettlementSettings : GameSettings<SettlementSettings>
{
    [System.Serializable]
    public sealed class WardLevel
    {
        [Tooltip("What strengthening the ward to this level costs.")]
        public List<ResourceAmount> cost = new List<ResourceAmount>();
        [Tooltip("Things it costs as well (Life Orbs: items since 2026-11-28).")]
        public List<ItemAmount> items = new List<ItemAmount>();
        [Tooltip("Meters added to the buildable radius at this level.")]
        [Min(0f)] public float extraRadius = 6f;
        [Tooltip("Seconds added to every raid: a stronger Portal holds the way home open for longer.")]
        [Min(0f)] public float raidSeconds = 90f;
        [Tooltip("What it opens, for the player: \"Opens tier II raids.\" Which tier a level opens is set on the raid's difficulties.")]
        public string opens;
        [Tooltip("Buildings that must stand first, at a tier (the spec §4.3: a portal tier asks more than materials; " +
                 "decision 8.4: one or two such things per tier, not a checklist).")]
        public List<BuildingRequirement> requires = new List<BuildingRequirement>();
        [Tooltip("Residents who must live in the Haven first.")]
        public List<ResidentDefinition> residents = new List<ResidentDefinition>();
        [Tooltip("Bosses that must have been beaten first (any of them; 0 = none).")]
        [Min(0)] public int bossesBeaten;
        [Tooltip("Offered at the portal only once this quest's first step is done, or the quest is: the portal tells what raising it means " +
                 "first (Steady the Door for tier II). Empty: offered as soon as it is next.")]
        public QuestDefinition introducedBy;
    }

    /// <summary>One improvement of the portal: what it does for the moment things go wrong out there.</summary>
    [System.Serializable]
    public sealed class PortalLevel
    {
        public string title = "Steadied";
        [TextArea(1, 3)] public string description;
        public List<ResourceAmount> cost = new List<ResourceAmount>();
        public List<ItemAmount> items = new List<ItemAmount>();
        [Tooltip("More slots in the safe pocket, whose contents survive a lost raid.")]
        [Min(0)] public int extraPocketSlots;
        [Tooltip("Share off the time an extraction takes. Levels add up.")]
        [Range(0f, 0.9f)] public float extractionCut;
    }

    /// <summary>How good a worker has become at their job, by the crafts they have made.</summary>
    [System.Serializable]
    public struct WorkerRank
    {
        public string name;
        [Tooltip("The level of their job's skill that reaches it (ResidentTalents).")]
        [Min(1)] public int level;
        [Tooltip("Crafts that reached it before talents: an old save's rank becomes its level once, as it loads.")]
        [Min(0)] public int crafts;
        [Tooltip("Before talents: how much faster their station worked (kept for reference; the speed is now their job skill's, People Settings).")]
        [Min(0.1f)] public float speed;
        [Tooltip("Before talents: the chance of one more (now their job skill's, People Settings).")]
        [Range(0f, 1f)] public float extraChance;

        public WorkerRank(string name, int crafts, float speed, float extraChance, int level = 1)
        {
            this.name = name;
            this.level = level;
            this.crafts = crafts;
            this.speed = speed;
            this.extraChance = extraChance;
        }
    }

    [Header("Workers learn")]
    [Tooltip("Lowest first. A worker reaches each by the crafts they make at their workplace.")]
    [SerializeField] private List<WorkerRank> workerRanks = new List<WorkerRank>
    {
        new WorkerRank("Novice", 0, 1f, 0f, 1), new WorkerRank("Apprentice", 10, 1.1f, 0.03f, 15), new WorkerRank("Journeyman", 30, 1.2f, 0.06f, 20),
        new WorkerRank("Expert", 70, 1.3f, 0.09f, 28), new WorkerRank("Master", 150, 1.4f, 0.12f, 36),
    };
    [Tooltip("A lesson from a resident, in the tier experience of their rank (or their workplace's tier, if higher).")]
    [SerializeField, Min(0f)] private float lessonWork = 6f;

    public float LessonWork => lessonWork;

    /// <summary>The worker ranks, lowest first.</summary>
    public IReadOnlyList<WorkerRank> WorkerRanks => workerRanks;

    /// <summary>The rank a worker with this many crafts behind them has reached, and its place in the list.</summary>
    public WorkerRank RankFor(int crafts) => workerRanks.Count > 0 ? workerRanks[RankIndex(crafts)] : new WorkerRank("", 0, 1f, 0f);

    public int RankIndex(int crafts)
    {
        int index = 0;
        for (int i = 0; i < workerRanks.Count; i++)
        {
            if (crafts >= workerRanks[i].crafts)
            {
                index = i;
            }
        }

        return index;
    }

    [Header("Coming home")]
    [Tooltip("A rescued person takes up their own trade by themselves (the first of their Jobs), once, as their quest line starts at home, " +
             "if nobody holds it (ArrivalTrade; Docs/DeepDive2_FirstTwoHours_2026-12-10.md §7.2). Off: nobody does; the player gives all " +
             "work, as before.")]
    [SerializeField] private bool ownTradeOnArrival = true;
    [Tooltip("Who waits to be given their work by hand all the same, whenever they come home (Ingrid: her The Alchemist asks it, so the " +
             "player learns where work is given). By who they are, not by how many came home before them: in co-op a friend's raid can " +
             "bring anyone home first.")]
    [SerializeField] private List<ResidentDefinition> givenWorkByHand = new List<ResidentDefinition>();
    [Tooltip("Said in the message feed when someone takes up their own trade on coming home. {0} is their name, {1} the work's. Empty: nothing is said.")]
    [SerializeField] private string ownTradeLine = "{0} takes up the {1}'s work.";

    /// <summary>Whether a rescued person takes up their own trade by themselves on coming home (false: all work is given by hand).</summary>
    public bool OwnTradeOnArrival => ownTradeOnArrival;

    /// <summary>Who waits to be given their work by hand whenever they come home (Ingrid).</summary>
    public IReadOnlyList<ResidentDefinition> GivenWorkByHand => givenWorkByHand;

    /// <summary>Whether <paramref name="who"/> takes up their own trade by themselves on coming home: on, and not one given work by hand.</summary>
    public bool TakesOwnTradeOnArrival(ResidentDefinition who) => ownTradeOnArrival && who != null && !givenWorkByHand.Contains(who);

    /// <summary>The feed's line for <paramref name="who"/> taking up <paramref name="job"/> on coming home ("Tor takes up the Carpenter's work.").</summary>
    public string OwnTradeLineFor(ResidentDefinition who, JobDefinition job) => string.IsNullOrWhiteSpace(ownTradeLine) || who == null || job == null
        ? ""
        : ownTradeLine.Replace("{0}", who.DisplayName).Replace("{1}", job.DisplayName);

    [Header("Daily Life")]
    [Tooltip("The hour residents get up.")]
    [SerializeField, Range(0f, 24f)] private float residentWakeHour = 6.5f;
    [Tooltip("The hour they go to their workplace. Before that, and with no workplace, they are at the fire.")]
    [SerializeField, Range(0f, 24f)] private float residentWorkFromHour = 8f;
    [SerializeField, Range(0f, 24f)] private float residentMealFromHour = 12f;
    [SerializeField, Range(0f, 24f)] private float residentMealUntilHour = 13f;
    [SerializeField, Range(0f, 24f)] private float residentWorkUntilHour = 18f;
    [Tooltip("The hour they go to their own spot to sleep.")]
    [SerializeField, Range(0f, 24f)] private float residentSleepFromHour = 22f;
    [Tooltip("Where they eat and sit of an evening. Without one built: the portal.")]
    [SerializeField] private BuildingDefinition residentGatheringPlace;
    [SerializeField, Min(0.1f)] private float residentWalkSpeed = 1.6f;
    [Tooltip("Their speed when they run for the portal.")]
    [SerializeField, Min(0.1f)] private float residentRunSpeed = 3.8f;
    [Tooltip("They run for the portal when something hunting is this close, in metres, or while a breach is on.")]
    [SerializeField, Min(0f)] private float residentDangerRadius = 9f;
    [SerializeField] private EmoteDefinition residentMealGesture;
    [SerializeField] private EmoteDefinition residentSleepGesture;
    [Tooltip("What they do at the fire, one after another at random.")]
    [SerializeField] private EmoteDefinition[] residentFireGestures = new EmoteDefinition[0];
    [Tooltip("Where a resident's right hand holds a work tool, in the hand's own space.")]
    [SerializeField] private Vector3 residentToolGripPosition;
    [SerializeField] private Vector3 residentToolGripRotation;

    public ResidentHours ResidentHours => new ResidentHours(residentWakeHour, residentWorkFromHour, residentMealFromHour, residentMealUntilHour, residentWorkUntilHour, residentSleepFromHour);
    public BuildingDefinition ResidentGatheringPlace => residentGatheringPlace;
    public float ResidentWalkSpeed => residentWalkSpeed;
    public float ResidentRunSpeed => residentRunSpeed;
    public float ResidentDangerRadius => residentDangerRadius;
    public Companion RaidCompanionPrefab => raidCompanionPrefab;
    public FallenCairn FallenCairn => fallenCairn;
    public string[] GriefLines => griefLines;
    public int GriefRaids => griefRaids;
    public int KeepHouseRaids => keepHouseRaids;
    public IReadOnlyList<BossDefinition> Bosses => bosses;
    public IReadOnlyList<CompanionBondRank> BondRanks => bondRanks;
    public IReadOnlyList<CompanionMemoryLines> MemoryLines => memoryLines;
    public int MemoryReturnsEvery => memoryReturnsEvery;
    public float FoundComesHomeWithin => foundComesHomeWithin;
    public string LostReportLine => lostReportLine;
    public string FoundFollowLine => foundFollowLine;
    public string FoundReportLine => foundReportLine;
    public string LeftBehindLine => leftBehindLine;
    public string[] StrangerLines => strangerLines;
    public string[] HomecomingAsides => homecomingAsides;
    public float AsideEvery => asideEvery;

    /// <summary>The everyday lines for an hour of the day.</summary>
    public string[] AsidesAt(float hour) => hour < 11f ? morningAsides : hour < 18f ? dayAsides : eveningAsides;

    /// <summary>Sets the words said in passing (BuildLivingWorld).</summary>
    public void ConfigureAsides(string[] homecoming, string[] morning, string[] day, string[] evening)
    {
        homecomingAsides = homecoming;
        morningAsides = morning;
        dayAsides = day;
        eveningAsides = evening;
    }
    public IReadOnlyList<CompanionMemoryLines> ReturningLines => returningLines;
    public string AllBackLine => allBackLine;
    public EmoteDefinition ResidentMealGesture => residentMealGesture;
    public EmoteDefinition ResidentSleepGesture => residentSleepGesture;
    public EmoteDefinition[] ResidentFireGestures => residentFireGestures;
    public Pose ResidentToolGrip => new Pose(residentToolGripPosition, Quaternion.Euler(residentToolGripRotation));

    [Header("Going Along on Raids")]
    [Tooltip("The body of someone who goes along on a raid: collider, agent, Combatant, Damageable, Companion and Talkable. Their model and how they fight come from their ResidentDefinition.")]
    [SerializeField] private Companion raidCompanionPrefab;
    [Tooltip("Raised near the portal for each person who didn't come home.")]
    [SerializeField] private FallenCairn fallenCairn;
    [Tooltip("What those at home say about someone lost, with {0} for the name. One is kept per person, so they stay in character.")]
    [SerializeField, TextArea] private string[] griefLines = new string[0];
    [Tooltip("For how many raids after a loss they still speak of it.")]
    [SerializeField, Min(0)] private int griefRaids = 2;
    [Tooltip("For how many raids after a loss their house is kept for them, dark and empty (EmptyHouses); then their bed goes to whoever needs one.")]
    [SerializeField, Min(0)] private int keepHouseRaids = 10;
    [Tooltip("The bosses of the game, for what stands at home and what is said of them.")]
    [SerializeField] private List<BossDefinition> bosses = new List<BossDefinition>();
    [Tooltip("How a bond grows with raids together, lowest first.")]
    [SerializeField] private List<CompanionBondRank> bondRanks = new List<CompanionBondRank>();
    [Tooltip("What anyone says of a raid just gone, unless they have their own line for it.")]
    [SerializeField] private List<CompanionMemoryLines> memoryLines = new List<CompanionMemoryLines>();

    [Header("The lost")]
    [Tooltip("After being found again, one forgotten memory comes back for every this many raids together.")]
    [SerializeField, Min(1)] private int memoryReturnsEvery = 2;
    [Tooltip("Not read since 2026-11-16: someone found comes home with the player however far behind, alive and following, as a rescued traveller does (RaidCompanions.SettleTheLost). Kept for the asset.")]
    [SerializeField, Min(1f)] private float foundComesHomeWithin = 20f;
    [Tooltip("Under a companion's last words in the raid report, when the forest has them.")]
    [SerializeField, TextArea] private string lostReportLine;
    [Tooltip("When the player finds someone lost and they follow. {0} is their name.")]
    [SerializeField, TextArea] private string foundFollowLine;
    [Tooltip("In the raid report when they make it home. {0} is their name.")]
    [SerializeField, TextArea] private string foundReportLine;
    [Tooltip("In the raid report when they were found and didn't make it. {0} is their name.")]
    [SerializeField, TextArea] private string leftBehindLine;
    [Tooltip("What someone found again says the first time they are spoken to. Each person keeps to one.")]
    [SerializeField, TextArea] private string[] strangerLines = new string[0];
    [Tooltip("What others say in passing while someone found again doesn't know them yet. {0} is that person's name.")]
    [SerializeField, TextArea] private string[] homecomingAsides = new string[0];

    [Header("In passing")]
    [Tooltip("What residents say as the player walks by with nothing else to tell: morning (before 11), day, evening (from 18).")]
    [SerializeField, TextArea] private string[] morningAsides = new string[0];
    [SerializeField, TextArea] private string[] dayAsides = new string[0];
    [SerializeField, TextArea] private string[] eveningAsides = new string[0];
    [Tooltip("Seconds between one resident's words in passing (news is said once per homecoming).")]
    [SerializeField, Min(10f)] private float asideEvery = 240f;
    [Tooltip("What anyone says when a forgotten memory comes back, unless they have their own line for it.")]
    [SerializeField] private List<CompanionMemoryLines> returningLines = new List<CompanionMemoryLines>();
    [Tooltip("Added to the last memory to come back.")]
    [SerializeField, TextArea] private string allBackLine;

    [Header("Portal")]
    [Tooltip("What repairing the ruined portal costs (GDD §14.3: Life Orbs from the clearing).")]
    [SerializeField] private List<ResourceAmount> portalRepairCost = new List<ResourceAmount>();
    [Tooltip("Things repairing the portal costs as well (Life Orbs: items since 2026-11-28).")]
    [SerializeField] private List<ItemAmount> portalRepairItems = new List<ItemAmount>();
    [Tooltip("What is spent to extend a raid (GDD §7.3): an item since 2026-11-28 (the user: \"under essences only Cursed and " +
             "Purified Essence; the rest items kept in slots, with some weight\").")]
    [SerializeField] private ItemDefinition portalSpark;
    [Tooltip("Seconds each Portal Spark adds to a raid.")]
    [SerializeField, Min(0f)] private float secondsPerSpark = 180f;
    [Tooltip("Most Portal Sparks one raid can use.")]
    [SerializeField, Min(0)] private int maxSparksPerRaid = 2;

    [Tooltip("Improvements made at the portal, in order.")]
    [SerializeField] private List<PortalLevel> portalLevels = new List<PortalLevel>();

    [Header("Portal ward")]
    [Tooltip("Radius around the portal, in meters, where the player may build before any upgrade.")]
    [SerializeField, Min(1f)] private float baseWardRadius = 16f;
    [Tooltip("Upgrades bought at the portal, in order. Each grows the sheltered area and is the next portal tier (PortalTiers).")]
    [SerializeField] private List<WardLevel> wardLevels = new List<WardLevel>();
    [Tooltip("The portal's tiers by name (decision 8.3, 2026-11-14: the one ladder the Haven's progress is shown on): " +
             "0 not yet repaired, 1 repaired, then one per ward level.")]
    [SerializeField] private List<string> portalTierNames = new List<string> { "Dormant", "Awakened", "Stabilized", "Restored", "Reclaimed" };
    [Tooltip("How the portal looks at each tier from Awakened on (the first entry is tier 1): its lights' brightness and reach and its " +
             "motes, times as made (PortalTierLook). The Haven's heart grows with its tier, as Enshrouded's flame and V Rising's castle heart do.")]
    [SerializeField] private List<PortalLook> portalLooks = new List<PortalLook>
    {
        new PortalLook(1f, 1f, 1f),
        new PortalLook(1.3f, 1.15f, 1.8f),
        new PortalLook(1.65f, 1.3f, 2.8f),
        new PortalLook(2f, 1.5f, 4f),
        new PortalLook(2.4f, 1.7f, 5.5f),
    };
    [Tooltip("How the sleeping portal looks (tier 0), as the looks above: dimmer than awake, so waking it is seen.")]
    [SerializeField] private PortalLook dormantLook = new PortalLook(0.45f, 0.8f, 0.3f);
    [Tooltip("What each tier means, for the player, in the same order.")]
    [SerializeField] private List<string> portalTierLines = new List<string>
    {
        "The portal sleeps, cracked and dark.",
        "The portal is awake: the way to the raids stands open.",
        "The ward holds steady around the clearing.",
        "The portal's light reaches the edge of the meadows.",
        "The clearing is the forest's no longer: it is yours.",
    };

    [Header("Purification (GDD §13.5)")]
    [SerializeField] private ResourceDefinition cursedEssence;
    [SerializeField] private ResourceDefinition purifiedEssence;
    [Tooltip("Cursed Essence used per batch.")]
    [SerializeField, Min(1)] private int cursedPerBatch = 2;
    [Tooltip("Purified Essence made per batch.")]
    [SerializeField, Min(1)] private int purifiedPerBatch = 1;
    [Tooltip("Seconds one batch takes.")]
    [SerializeField, Min(0.1f)] private float secondsPerBatch = 20f;
    [Tooltip("Batches that can wait in the altar's queue.")]
    [SerializeField, Min(1)] private int maxQueuedBatches = 50;
    [Tooltip("The job a resident must hold for the altar to work.")]
    [SerializeField] private JobDefinition purifierJob;

    public IReadOnlyList<ResourceAmount> PortalRepairCost => portalRepairCost;
    public IReadOnlyList<ItemAmount> PortalRepairItems => portalRepairItems;
    public ItemDefinition PortalSpark => portalSpark;
    public float SecondsPerSpark => secondsPerSpark;
    public int MaxSparksPerRaid => maxSparksPerRaid;
    public float BaseWardRadius => baseWardRadius;
    public IReadOnlyList<WardLevel> WardLevels => wardLevels;
    public string PortalTierName(int tier) => tier >= 0 && tier < portalTierNames.Count ? portalTierNames[tier] : $"Tier {tier}";
    /// <summary>How the portal looks at <paramref name="tier"/> (PortalTierLook): the dormant look below tier 1, the last look above the list.</summary>
    public PortalLook PortalLookAt(int tier) =>
        tier < 1 ? dormantLook : portalLooks.Count == 0 ? new PortalLook(1f, 1f, 1f) : portalLooks[Mathf.Min(tier, portalLooks.Count) - 1];

    /// <summary>One portal tier's look, as multiples of the portal as made.</summary>
    [System.Serializable]
    public struct PortalLook
    {
        [Tooltip("Brightness of its lights.")]
        public float light;
        [Tooltip("How far its lights reach.")]
        public float reach;
        [Tooltip("How many motes rise from it.")]
        public float motes;

        public PortalLook(float light, float reach, float motes)
        {
            this.light = light;
            this.reach = reach;
            this.motes = motes;
        }
    }

    public string PortalTierLine(int tier) => tier >= 0 && tier < portalTierLines.Count ? portalTierLines[tier] : "";
    public IReadOnlyList<PortalLevel> PortalLevels => portalLevels;

    /// <summary>Safe pocket slots the portal's improvements add, at a level.</summary>
    public int ExtraPocketSlotsAt(int level)
    {
        int slots = 0;
        for (int i = 0; i < level && i < portalLevels.Count; i++)
        {
            slots += portalLevels[i].extraPocketSlots;
        }

        return slots;
    }

    /// <summary>Share off the extraction time the portal's improvements add up to, at a level.</summary>
    public float ExtractionCutAt(int level)
    {
        float cut = 0f;
        for (int i = 0; i < level && i < portalLevels.Count; i++)
        {
            cut += portalLevels[i].extractionCut;
        }

        return cut;
    }
    public ResourceDefinition CursedEssence => cursedEssence;
    public ResourceDefinition PurifiedEssence => purifiedEssence;
    public int CursedPerBatch => cursedPerBatch;
    public int PurifiedPerBatch => purifiedPerBatch;
    public float SecondsPerBatch => secondsPerBatch;
    public int MaxQueuedBatches => maxQueuedBatches;
    public JobDefinition PurifierJob => purifierJob;

    /// <summary>The buildable radius at a ward level (0 = not upgraded).</summary>
    public float WardRadiusAt(int level)
    {
        float radius = baseWardRadius;
        for (int i = 0; i < level && i < wardLevels.Count; i++)
        {
            radius += wardLevels[i].extraRadius;
        }

        return radius;
    }
}
