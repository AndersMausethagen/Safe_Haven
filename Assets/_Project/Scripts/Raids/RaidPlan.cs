using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A raid being planned at the portal: where to (one of the portal's destinations), the run's seed, the difficulty tier,
/// Portal Sparks for extra time, a large map or the usual one, who goes along and which raid modifier runes are used. It
/// keeps the choices and their rules (the defaults, the limits, what stops the launch, the rules the run will have) and
/// launches the run through RaidLauncher. RaidPreparationWindow shows it and turns clicks into its methods. Plain C#.
/// </summary>
public sealed class RaidPlan
{
    private readonly HashSet<ItemDefinition> picked = new HashSet<ItemDefinition>();
    // The Omens taken on (RaidOmens): free, and not for a boss encounter.
    private readonly HashSet<RaidModifierDefinition> omens = new HashSet<RaidModifierDefinition>();
    // Following a host: the run's runes and Omens, theirs (RaidInvite.ModifiersFrom, what the launch applies), so the window's numbers are
    // the run's (bug round 16: a follower saw the elites and Enemy Power without the host's Omen).
    private readonly List<RaidModifierDefinition> hostsRules = new List<RaidModifierDefinition>();
    private readonly List<ResidentDefinition> companions = new List<ResidentDefinition>();
    // The Trace chosen (RaidTraces.Pick falls back to a plain one), and a followed host's tales.
    private ItemDefinition chosenTrace;
    private IReadOnlyList<string> hostsTales = System.Array.Empty<string>();
    private readonly System.Action<RaidDefinition, int, bool> layOutAhead;
    // The portal's destinations as planning began (RaidPortal.Destinations builds a new list on every read).
    private IReadOnlyList<RaidDefinition> destinations = System.Array.Empty<RaidDefinition>();
    private int destinationIndex;

    /// <param name="layOutAhead">Lays a run out ahead (raid, seed, large), so entering is quick and the briefing can tell
    /// of its routes: RaidLayoutPrefetch.Prepare unless given another (tests).</param>
    public RaidPlan(System.Action<RaidDefinition, int, bool> layOutAhead = null)
    {
        this.layOutAhead = layOutAhead ?? RaidLayoutPrefetch.Prepare;
    }

    public RaidPortal Portal { get; private set; }

    public GameObject Player { get; private set; }

    /// <summary>
    /// True while a visiting friend (co-op) gets ready to follow the host (<see cref="BeginFollowing"/>): the host's run, seed, tier and
    /// size are fixed, nothing is paid and no one comes along; the kit and Ready pages are theirs, and entering follows the host.
    /// </summary>
    public bool Following { get; private set; }

    /// <summary>The run's seed, rolled when planning starts, so the briefing shows the hour and layout the raid will really have.</summary>
    public int Seed { get; private set; }

    /// <summary>The tier picked, or (after <see cref="Settle"/>) the highest the player's gear is ready for.</summary>
    public RaidDifficulty Difficulty { get; private set; }

    public int Sparks { get; private set; }

    public bool Large { get; private set; }

    /// <summary>Who goes along, or null for going alone.</summary>
    public ResidentDefinition Companion { get; private set; }

    /// <summary>The residents who could go along (refreshed by <see cref="Settle"/>).</summary>
    public IReadOnlyList<ResidentDefinition> Companions => companions;

    public IReadOnlyCollection<ItemDefinition> Picked => picked;

    /// <summary>Which of the portal's destinations is planned for (clamped to them).</summary>
    /// <summary>The portal's destinations, the first one first.</summary>
    public IReadOnlyList<RaidDefinition> Destinations => destinations;

    public int DestinationIndex => Mathf.Clamp(destinationIndex, 0, Mathf.Max(0, destinations.Count - 1));

    public RaidDefinition Destination => destinations.Count > 0 ? destinations[DestinationIndex] : null;

    /// <summary>A locked place: it can be read about but not planned for (unless the cheat menu lifts requirements).</summary>
    public bool IsClosed => Destination != null && Destination.IsLocked && !Cheats.NoRequirements;

    /// <summary>Portal Sparks can buy time on this run (never in a boss encounter: it has no raid clock to extend).</summary>
    public bool SparksUsable => Destination != null && !IsClosed && SparksOffered && !Destination.IsEncounter;

    /// <summary>
    /// The destinations the planner shows: a boss encounter only once the story has opened it (the research: "its tab is hidden
    /// until it is open"), unless the cheat menu lifts requirements.
    /// </summary>
    public static IReadOnlyList<RaidDefinition> Shown(IReadOnlyList<RaidDefinition> all)
    {
        var shown = new List<RaidDefinition>();
        foreach (RaidDefinition raid in all)
        {
            if (raid != null && (!raid.IsEncounter || !raid.IsLocked || Cheats.NoRequirements))
            {
                shown.Add(raid);
            }
        }

        return shown;
    }

    /// <summary>True when the destination is a boss encounter whose boss has fallen here: rematches, at any of its tiers.</summary>
    public bool IsRematch => Destination != null && Destination.IsEncounter && Destination.Encounter.IsBeatenIn(GameSession.Here);

    private static bool SparksOffered => SettlementSettings.Current.PortalSpark != null && SettlementSettings.Current.MaxSparksPerRaid > 0;

    /// <summary>Starts a fresh plan at <paramref name="portal"/> for <paramref name="player"/>, settled (<see cref="Settle"/>:
    /// a tier, who could come along), and lays its first run out ahead.</summary>
    public void Begin(RaidPortal portal, GameObject player)
    {
        Portal = portal;
        Player = player;
        Following = false;
        destinations = Shown(portal != null ? portal.Destinations : System.Array.Empty<RaidDefinition>());
        picked.Clear();
        omens.Clear();
        hostsRules.Clear();
        chosenTrace = null;
        hostsTales = System.Array.Empty<string>();
        destinationIndex = 0;
        Difficulty = null;
        Sparks = 0;
        Companion = null;
        Large = false;
        WaitForDark = false;
        Seed = PinnedSeed(Destination, false);
        Large = LargeByDefault(Destination);
        Settle();
        layOutAhead(Destination, Seed, Large);
    }

    /// <summary>
    /// Gets ready to follow the host into <paramref name="raid"/> (their run: <paramref name="invite"/>), at <paramref name="portal"/>.
    /// The run's choices are the host's and can't be changed here.
    /// </summary>
    public void BeginFollowing(RaidPortal portal, GameObject player, RaidInvite invite, RaidDefinition raid)
    {
        Portal = portal;
        Player = player;
        Following = invite != null && raid != null;
        destinations = raid != null ? new[] { raid } : System.Array.Empty<RaidDefinition>();
        picked.Clear();
        omens.Clear();
        hostsRules.Clear();
        chosenTrace = null;
        hostsTales = System.Array.Empty<string>();
        if (Following)
        {
            hostsRules.AddRange(invite.ModifiersFrom(ContentDatabase.Current));
            hostsTales = invite.tales ?? new List<string>();
        }

        destinationIndex = 0;
        Companion = null;
        Sparks = invite != null ? invite.sparks : 0;
        WaitForDark = false;
        Seed = invite != null ? invite.seed : 0;
        Difficulty = invite != null && raid != null ? invite.DifficultyIn(raid) : null;
        Large = invite != null && invite.large && raid != null && raid.CanBeLarge;
        companions.Clear();
        if (raid != null)
        {
            layOutAhead(raid, Seed, Large);
        }
    }

    public void End()
    {
        Portal = null;
        Player = null;
        Following = false;
        destinations = System.Array.Empty<RaidDefinition>();
    }

    /// <summary>Another destination: its own default tier and size.</summary>
    public void PickDestination(int index)
    {
        if (Following)
        {
            return;
        }

        destinationIndex = index;
        Difficulty = null;
        chosenTrace = null;
        // Its own seed: every other destination planned, briefed and launched on the first one's.
        WaitForDark = false;
        Seed = PinnedSeed(Destination, false);
        Large = LargeByDefault(Destination);
        layOutAhead(Destination, Seed, Large);
    }

    public void PickTier(RaidDifficulty tier)
    {
        if (!Following)
        {
            Difficulty = tier;
        }
    }

    public void ToggleSize()
    {
        if (Following)
        {
            return;
        }

        Large = !Large;
        layOutAhead(Destination, Seed, Large);
    }

    /// <summary>True while the run waits for dusk (<see cref="ToggleWaitForDark"/>).</summary>
    public bool WaitForDark { get; private set; }

    /// <summary>Who or what is sought here and only seen after dark, whatever this run's hour is; null when nothing is.</summary>
    public RaidRumourDefinition SoughtInTheDark => Following || IsClosed ? null : RaidRumours.WaitsForDark(Destination, GameSession.Here);

    /// <summary>The run can be put off until dusk: it would go by daylight, and something sought shows only after dark.</summary>
    public bool CanWaitForDark => WaitForDark || (TimeOfDay != null && !TimeOfDay.IsDark && SoughtInTheDark != null);

    /// <summary>Waits for dusk, or goes at the run's own hour after all: another run, pinned to the turn like the first.</summary>
    public void ToggleWaitForDark()
    {
        if (Following || !CanWaitForDark)
        {
            return;
        }

        WaitForDark = !WaitForDark;
        Seed = PinnedSeed(Destination, WaitForDark);
        Large = LargeByDefault(Destination);
        layOutAhead(Destination, Seed, Large);
    }

    public void StepSparks(int step)
    {
        if (!Following)
        {
            Sparks = Mathf.Clamp(Sparks + step, 0, SettlementSettings.Current.MaxSparksPerRaid);
        }
    }

    /// <summary>The next or previous companion; going alone is one of the places in the list.</summary>
    public void StepCompanion(int step)
    {
        if (Following || companions.Count == 0)
        {
            return;
        }

        int at = companions.IndexOf(Companion);
        int count = companions.Count + 1;
        at = (at + 1 + step + count) % count;
        Companion = at == 0 ? null : companions[at - 1];
    }

    public IReadOnlyCollection<RaidModifierDefinition> Omens => omens;

    /// <summary>Takes an Omen on, or lets it go (RaidOmens); or one of the Norns' Well's fates, at most one (NornsWell). Not while
    /// following a friend: the host's raid has the host's.</summary>
    public void ToggleOmen(RaidModifierDefinition omen)
    {
        bool fate = NornsWell.IsOffered(omen);
        if (Following || omen == null || (!RaidOmens.IsOmen(omen) && !fate))
        {
            return;
        }

        if (!omens.Remove(omen))
        {
            if (fate)
            {
                omens.RemoveWhere(NornsWell.IsFate);
            }

            omens.Add(omen);
        }
    }

    public bool HasOmen(RaidModifierDefinition omen) => omen != null && omens.Contains(omen);

    /// <summary>Uses a rune kind, or stops using it. Each kind at most once.</summary>
    public void Toggle(ItemDefinition item)
    {
        if (Following)
        {
            return;
        }

        if (!picked.Remove(item))
        {
            picked.Add(item);
        }
    }

    public bool IsPicked(ItemDefinition item) => item != null && picked.Contains(item);

    /// <summary>Where the lands find the ways (RaidTraceRules), the Trace the launch will use for the tier: the one chosen, else a plain
    /// one (RaidTraces.Pick), from the bag or the chests. Null when none is asked, or none is held for the tier but one with a tale
    /// nobody has chosen.</summary>
    public ItemDefinition Trace => !Following && RaidTraces.Asked(Destination)
        ? RaidTraces.Pick(RaidTraces.StoresOf(Player), Destination, Difficulty, chosenTrace) : null;

    /// <summary>The way the portal remembers to the tier, when it is what the launch will follow (no Trace is spent); else null.</summary>
    public RaidTraceRules.Imprint Remembered => !Following && Trace == null ? RaidTraces.Remembered(Destination, Difficulty) : null;

    /// <summary>The open tier nearest <paramref name="from"/>: the nearest below it first, then the nearest above. Null when none is
    /// open.</summary>
    public RaidDifficulty NearestOpen(RaidDefinition raid, RaidDifficulty from)
    {
        IReadOnlyList<RaidDifficulty> tiers = raid.Difficulties;
        int at = -1;
        for (int i = 0; i < tiers.Count; i++)
        {
            if (tiers[i] == from)
            {
                at = i;
                break;
            }
        }

        for (int i = (at < 0 ? tiers.Count : at) - 1; i >= 0; i--)
        {
            if (tiers[i] != null && RaidLauncher.TierOpen(raid, tiers[i], Player))
            {
                return tiers[i];
            }
        }

        for (int i = at + 1; i < tiers.Count && at >= 0; i++)
        {
            if (tiers[i] != null && RaidLauncher.TierOpen(raid, tiers[i], Player))
            {
                return tiers[i];
            }
        }

        return null;
    }

    /// <summary>Whether the briefing offers this Trace: one of the destination's, where it asks for one (any tier: choosing it picks its
    /// tier).</summary>
    public bool OffersTrace(ItemDefinition item) =>
        !Following && item != null && item.IsRaidTrace && item.RaidTrace.Raid == Destination && RaidTraces.Asked(Destination);

    /// <summary>Chooses this Trace for the run, and its tier with it.</summary>
    public void ChooseTrace(ItemDefinition item)
    {
        if (!OffersTrace(item))
        {
            return;
        }

        chosenTrace = item;
        foreach (RaidDifficulty tier in Destination.Difficulties)
        {
            if (tier != null && tier.tier == item.RaidTrace.Tier)
            {
                Difficulty = tier;
                break;
            }
        }
    }

    /// <summary>The ids of the rumours the run's Trace brings (RaidTrace.Tale), for the briefing: the host's when following.</summary>
    public IReadOnlyList<string> Tales
    {
        get
        {
            if (Following)
            {
                return hostsTales;
            }

            ItemDefinition trace = Trace;
            return trace != null && trace.RaidTrace.Tale != null ? new[] { trace.RaidTrace.Tale.Id } : System.Array.Empty<string>();
        }
    }

    /// <summary>Forgets runes no longer in the bag (used up or put away while planning).</summary>
    public void ForgetMissing(ICollection<ItemDefinition> inBag) => picked.RemoveWhere(item => !inBag.Contains(item));

    /// <summary>
    /// Fits the choices to what is on offer now: the highest tier the player's gear is ready for when none is picked
    /// (refused tiers stay on offer and say why), no Sparks where they can't be used, no large map where there is none,
    /// and no companion who can no longer go along.
    /// </summary>
    public void Settle()
    {
        // The host's run as they set it out; and the Haven's residents are the host's, not this friend's to take along.
        if (Following)
        {
            return;
        }

        RaidDefinition raid = Destination;
        if (raid != null && Difficulty == null)
        {
            Difficulty = raid.DifficultyFor(GearScore.Of(Player));
            // Where the lands find the ways: when the bag holds no Trace for the gear's tier, the nearest open tier below it, else
            // the nearest above (a Trace for tier III should not send gear made for tier II there unasked).
            if (RaidTraces.Asked(raid) && RaidLauncher.CheckTrace(raid, Difficulty, Player) != null)
            {
                Difficulty = NearestOpen(raid, Difficulty) ?? Difficulty;
            }
        }

        // A boss encounter's first fight is at its own tier, whatever is picked.
        if (raid != null && raid.IsEncounter)
        {
            Difficulty = raid.Encounter.DifficultyFor(raid, IsRematch, Difficulty);
        }

        if (!SparksUsable)
        {
            Sparks = 0;
        }

        if (raid != null && !raid.CanBeLarge)
        {
            Large = false;
        }

        companions.Clear();
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            if (RaidLauncher.CanGoAlong(record.Resident))
            {
                companions.Add(record.Resident);
            }
        }

        if (!companions.Contains(Companion))
        {
            Companion = null;
        }
    }

    /// <summary>What stops the launch, or null: the place, the ward, the gear, the Sparks.</summary>
    public string Problem()
    {
        if (Following)
        {
            // The host paid the way and set the run; what can still stop a friend is the way closing and their gear.
            return (CoopSession.Current != null && CoopSession.Current.Raids.RaidToFollow(destinations, out _) != null ? null
                    : $"The way after {HavenVisit.HostName} has closed.")
                ?? RaidLauncher.CheckGear(Difficulty, Player);
        }

        return RaidLauncher.CheckLaunch(Destination)
            ?? RaidLauncher.CheckWard(Destination, Difficulty)
            ?? GearProblem()
            ?? RaidLauncher.CheckTrace(Destination, Difficulty, Player)
            ?? RaidTraces.Undecided(Destination, Difficulty, Player, chosenTrace)
            ?? RaidLauncher.CheckSparks(Player, Sparks);
    }

    // What the gear lacks, and the nearest way to it (GearAdvice): "needs 15, yours is 14" alone sent nobody anywhere.
    private string GearProblem()
    {
        string problem = RaidLauncher.CheckGear(Difficulty, Player);
        string advice = problem != null ? GearAdvice.For(Player, Difficulty.minimumGearScore) : null;
        return string.IsNullOrEmpty(advice) ? problem : $"{problem} {advice}";
    }

    /// <summary>The hour the run will have.</summary>
    public RaidTimeOfDay TimeOfDay => RaidTimeOfDay.For(Destination, Seed);

    /// <summary>The rules the run will have with these choices.</summary>
    public RaidParameters Rules(RaidTimeOfDay timeOfDay)
    {
        RaidDefinition raid = Destination;
        var modifiers = new List<RaidModifierDefinition>();
        foreach (ItemDefinition item in picked)
        {
            modifiers.Add(item.RaidModifier);
        }

        if (raid != null && !raid.IsEncounter)
        {
            modifiers.AddRange(omens);
        }

        // The Trace the launch will take brings its darkness along (RaidLauncher.TryLaunch), so the briefing shows it.
        ItemDefinition trace = Following ? null : Trace;
        RaidModifierDefinition darkness = trace != null ? trace.RaidTrace.Darkness : null;
        if (darkness != null && !modifiers.Contains(darkness))
        {
            modifiers.Add(darkness);
        }

        if (Following)
        {
            modifiers.AddRange(hostsRules);
        }

        float extraSeconds = RaidLauncher.ExtraSeconds(Sparks) + (Large && raid.CanBeLarge ? raid.LargeRaid.extraSeconds : 0f);
        return RaidParameters.Calculate(raid, modifiers, extraSeconds, timeOfDay, Difficulty, RaidLauncher.ExtractionCut);
    }

    /// <summary>Launches the planned run, or says why it can't go.</summary>
    public bool TryLaunch(out string problem)
    {
        if (Following)
        {
            problem = Problem();
            if (problem != null)
            {
                return false;
            }

            // Says itself why, if the way shut meanwhile.
            return CoopSession.Current.Raids.FollowIntoRaid(Destination, Player);
        }

        if (Portal == null)
        {
            problem = null;
            return false;
        }

        return RaidLauncher.TryLaunch(Destination, Player, picked, out problem, Sparks, Seed, Difficulty, Companion, Large, omens, Trace);
    }

    // The briefing is pinned to the turn (Docs/SystemDesignReview_2026-11-17.md K2): reopening the planner showed a new seed each time,
    // so the hour (night pays more), the rumours and the foretold events could be fished for. A destination keeps its seed until the
    // territory's turn moves on (at a dawn or a raid's end).
    private static readonly Dictionary<string, (int turn, int seed)> Pinned = new Dictionary<string, (int turn, int seed)>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPinned() => Pinned.Clear();

    private static int PinnedSeed(RaidDefinition raid, bool atDusk)
    {
        if (raid == null)
        {
            return FreshSeed(null, false);
        }

        int turn = Territory.TurnNow;
        string key = atDusk ? raid.Id + ":dusk" : raid.Id;
        if (Pinned.TryGetValue(key, out (int turn, int seed) pinned) && pinned.turn == turn)
        {
            return pinned.seed;
        }

        int seed = FreshSeed(raid, atDusk);
        Pinned[key] = (turn, seed);
        return seed;
    }

    // At any hour, or one that goes at dusk.
    private static int NewSeed(RaidDefinition raid, bool atDusk)
    {
        int seed = RaidSession.NewSeed();
        RaidTimeOfDay dusk = atDusk ? RaidTimeOfDay.DuskOf(raid) : null;
        for (int tries = 0; dusk != null && RaidTimeOfDay.For(raid, seed) != dusk && tries < 2000; tries++)
        {
            seed = RaidSession.NewSeed();
        }

        return seed;
    }

    // A run unlike the last one: a different mood or shape, where the raid has more than one.
    private static int FreshSeed(RaidDefinition raid, bool atDusk)
    {
        int seed = NewSeed(raid, atDusk);
        if (raid == null || raid.LayoutRules == null || RaidLauncher.LastRun.raid != raid.Id)
        {
            return seed;
        }

        for (int tries = 0; tries < 20; tries++)
        {
            (RaidShapeRule shape, RaidMapMood mood) = RaidLayoutPlanner.Choose(raid.LayoutRules, seed);
            if (mood.name != RaidLauncher.LastRun.mood || shape.shape != RaidLauncher.LastRun.shape)
            {
                return seed;
            }

            seed = NewSeed(raid, atDusk);
        }

        return seed;
    }

    // A run whose mood is made for a large map (the ravine country) is offered large first; the player can still pick Normal.
    private bool LargeByDefault(RaidDefinition raid)
    {
        if (raid == null || !raid.CanBeLarge || raid.LayoutRules == null)
        {
            return false;
        }

        (RaidShapeRule _, RaidMapMood mood) = RaidLayoutPlanner.Choose(raid.LayoutRules, Seed);
        return mood != null && mood.largeByDefault;
    }
}
