using System.Collections.Generic;
using UnityEngine;

/// <summary>How much a milestone is made of: the ceremony is scaled to the effort behind it.</summary>
public enum MilestoneSize
{
    /// <summary>A building raised or upgraded: the card of what it opened, when it opened anything.</summary>
    Minor,
    /// <summary>A Haven rank, a breach won: the banner, the people gathering at the portal, the card.</summary>
    Major,
    /// <summary>The portal woken or raised a tier: the portal flares, the banner, the gathering, the card.</summary>
    Great,
}

/// <summary>
/// Every milestone of the Haven goes through here (Docs/BaseProgressionReview_2026-12-08.md R1, R3, R4, R5), so its growth lands as
/// something earned rather than a line in the feed: a ceremony scaled to the milestone (<see cref="MilestoneSize"/>), one card of what it
/// opened (HavenUnlocks: what is open now against the last milestone), an entry in the saved chronicle (SettlementState.Chronicle), and
/// something for the people to say of it the first time the player passes them (<see cref="RemarkFor"/>). The biggest moments had been
/// the quietest: a portal tier was a line of text.
/// <para>Only in one's own Haven, in Play: a friend's Haven celebrates in their game. Callers say what happened; this decides how it shows.</para>
/// <para>A rank and a portal tier coming in the same homecoming share one ceremony (the user's answer 6, 2026-12-10; in play Hamlet and
/// tier II came a minute and a half apart, two banners and two gatherings): see <see cref="MarkRank"/> and <see cref="MarkTier"/>.</para>
/// </summary>
public static class HavenMilestones
{
    private const int MostShown = 8;
    // How often a waiting rank asks whether the portal's next tier is still within reach (the stash's count isn't free).
    private const float ReachCheckSeconds = 1f;

    private static readonly HashSet<ResidentDefinition> Told = new HashSet<ResidentDefinition>();
    private static readonly RankHold Held = new RankHold();
    private static HavenUnlocks known;
    private static string remark;
    private static int remarkSerial;
    private static bool tierReachable;
    private static float nextReachCheck;
    // A rank's wait ended (its own ceremony, the raise's shared one, or its quiet card) since HavenProgress last asked (Tick): its oath next.
    private static bool waitEnded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Told.Clear();
        known = null;
        remark = null;
        remarkSerial = 0;
        ForgetGame();
    }

    /// <summary>Another game begins (GameSession.Reset): a rank still waiting for that game's portal isn't this one's.</summary>
    public static void ForgetGame()
    {
        Held.Forget();
        tierReachable = false;
        nextReachCheck = 0f;
        waitEnded = false;
    }

    /// <summary>True while a rank's ceremony waits for the portal's raise (<see cref="MarkRank"/>): its oath card waits with it.</summary>
    public static bool RankWaiting => Held.Holding;

    /// <summary>The Haven was loaded: what is open is read again at the next <see cref="Settle"/>, so what opened away from it (a raid, a
    /// rescue) isn't put on the next milestone's card.</summary>
    public static void Forget() => known = null;

    /// <summary>Reads what is open now, once after the Haven loads (HavenProgress, once the player is there).</summary>
    public static void Settle()
    {
        if (known == null && Player.Current != null && Place.AtHome && !HavenVisit.IsVisiting)
        {
            known = HavenUnlocks.Take(Player.Current.gameObject);
        }
    }

    /// <summary>
    /// A milestone: <paramref name="kicker"/> above the title on the banner ("THE PORTAL GROWS STRONGER"), <paramref name="title"/> and
    /// <paramref name="line"/> as the banner and the chronicle show them, <paramref name="said"/> what people say of it ("A Smithy of our own",
    /// null for nothing), <paramref name="picture"/> its chronicle picture (<see cref="PictureOf"/>), <paramref name="extra"/> what it
    /// opened that the unlocks can't see (the ward's reach), shown first, and <paramref name="key"/> what it is the first of: a key already
    /// in the chronicle marks nothing (a kind raised again, a second house reaching a tier). It is written into the home log too
    /// (HavenLog.LineOf), unless the caller <paramref name="logged"/> its own line there (a building raised, an oath sworn).
    /// </summary>
    public static void Mark(MilestoneSize size, string kicker, string title, string line, string said, string picture,
        IEnumerable<HavenUnlocks.Opened> extra = null, string key = null, bool logged = false)
    {
        if (!Records(title, line, picture, key, logged))
        {
            return;
        }

        // A rank waiting for the portal goes ahead of any other banner (a breach won meanwhile): never after what it brought.
        if (size != MilestoneSize.Minor)
        {
            End(Held.Take());
        }

        List<HavenUnlocks.Opened> opened = Opened(extra);
        NoteSaid(said);
        Celebrate(size, kicker, title, line, opened);
    }

    /// <summary>
    /// A Haven rank (HavenProgress), shown as <see cref="Mark"/> shows a major milestone, with one ceremony for a rank and a portal tier
    /// coming in the same homecoming (HavenSettings › One Ceremony For Rank And Tier): it joins a tier's ceremony that is up or waiting;
    /// or, while the portal's next tier is within reach (<see cref="PortalTiers.WithinReach"/>), it waits for the raise to carry it
    /// (<see cref="MarkTier"/>), at most Rank Waits For Tier Seconds, and has its own if the raise doesn't come (<see cref="Tick"/>), or
    /// when the player goes out instead (<see cref="EndWait"/>).
    /// </summary>
    public static void MarkRank(string name, string line, string said, IEnumerable<HavenUnlocks.Opened> extra, string key)
    {
        if (!Records(name, line, "rank", key))
        {
            return;
        }

        // One rank waits at a time: one still waiting (a second rank so soon is rare) has its own first.
        End(Held.Take());
        // What the rank opened, counted now, not when its ceremony shows: a milestone marked while it waits (the builders' first Smithy)
        // would put its unlocks on that card, and a load meanwhile (Forget) would count them as known and never show them.
        List<HavenUnlocks.Opened> things = Opened(extra);
        HavenSettings settings = HavenSettings.Current;
        if (settings.OneCeremonyForRankAndTier && HavenHud.Current != null
            && HavenHud.Current.JoinTier(tierLine => RankWithTier(settings.RankWithTierLine, name, tierLine), things))
        {
            return;
        }

        bool reachable = Player.Current != null && PortalTiers.WithinReach(GameSession.Home, Player.Current.gameObject);
        var rank = new RankHold.Entry(name, line, said, things, Homecoming.Homecomings, Time.time);
        if (Held.TryHold(rank, settings.OneCeremonyForRankAndTier, settings.RankWaitsForTierSeconds, reachable))
        {
            tierReachable = true;
            nextReachCheck = Time.time + ReachCheckSeconds;
            return;
        }

        End(rank);
    }

    /// <summary>
    /// The portal woken or raised a tier (RaidPortal, HomePortalMenu): a great milestone, as <see cref="Mark"/> shows one. A rank waiting
    /// for it in this homecoming rides on the same banner and card (Rank With Tier Line), so the two are one ceremony.
    /// </summary>
    public static void MarkTier(string kicker, string title, string line, string said, IEnumerable<HavenUnlocks.Opened> extra, string key)
    {
        if (!Records(title, line, "portal", key))
        {
            return;
        }

        // A rank from an earlier homecoming, not yet shown (the raise came before the first frame home): its quiet card first.
        End(Held.Due(Time.time, HavenSettings.Current.RankWaitsForTierSeconds, Homecoming.Homecomings, tierReachable));
        RankHold.Entry rank = Held.Take();
        List<HavenUnlocks.Opened> opened = Opened(extra);
        string shown = line;
        if (rank != null)
        {
            // The rank's pictures, counted when it was reached, ahead of the tier's; the ward's reach the raise's, the wider.
            shown = RankWithTier(HavenSettings.Current.RankWithTierLine, rank.Name, line);
            opened = SharedCard(rank.Things, opened, tierCountedLast: true);
            waitEnded = true;
        }

        NoteSaid(said);
        Celebrate(MilestoneSize.Great, kicker, title, shown, opened, tier: true);
    }

    /// <summary>
    /// Each frame at home (HavenProgress): a rank waiting for the portal has its own ceremony once its wait is over, the tier is no longer
    /// within reach (its materials spent) or a new homecoming has begun (then only its quiet card). True when a rank's wait has ended since
    /// the last call (here, with the raise, or as the player went out), so its oath may be offered after it.
    /// </summary>
    public static bool Tick()
    {
        if (Held.Holding && Application.isPlaying && Place.AtHome && !HavenVisit.IsVisiting)
        {
            if (Time.time >= nextReachCheck)
            {
                nextReachCheck = Time.time + ReachCheckSeconds;
                tierReachable = Player.Current != null && PortalTiers.WithinReach(GameSession.Home, Player.Current.gameObject);
            }

            End(Held.Due(Time.time, HavenSettings.Current.RankWaitsForTierSeconds, Homecoming.Homecomings, tierReachable));
        }

        bool ended = waitEnded;
        waitEnded = false;
        return ended;
    }

    /// <summary>
    /// The player sets out instead of raising the portal (RaidPortal's Plan a raid): a rank waiting for the raise has its own ceremony now,
    /// at home, and its oath card follows it (HavenProgress) as at any rank, before the raid rather than a raid late (the review of answer
    /// 6). True when one did: the banner, the gathering and the oath have their moment, and the planner is opened again after them.
    /// </summary>
    public static bool EndWait()
    {
        if (!Held.Holding || !Application.isPlaying || !Place.AtHome || HavenVisit.IsVisiting)
        {
            return false;
        }

        return End(Held.Take());
    }

    /// <summary>The banner's line when a rank and a portal tier share one ceremony: <paramref name="format"/> (HavenSettings › Rank With
    /// Tier Line) with the rank's name and the tier's line; the tier's line alone when no format is set. Pure, for tests.</summary>
    public static string RankWithTier(string format, string rank, string tierLine) =>
        string.IsNullOrEmpty(format) ? tierLine : string.Format(format, rank, tierLine);

    // In one's own Haven, in Play, and the first of its key: recorded in the chronicle at once, and in the home log unless the caller
    // logged its own line there (a building raised, an oath sworn). False: nothing to mark.
    private static bool Records(string title, string line, string picture, string key, bool logged = false)
    {
        if (!Application.isPlaying || !Place.AtHome || HavenVisit.IsVisiting || GameSession.Home.HasMoment(key))
        {
            return false;
        }

        var moment = new HavenMoment { Day = GameSession.Home.DaysPassed, Title = title, Line = line, Picture = picture, Key = key };
        GameSession.Home.RecordMoment(moment);
        if (!logged)
        {
            HavenLog.Note(HavenLog.LineOf(moment), HavenLog.MilestoneIcon, ownHaven: true);
        }

        return true;
    }

    /// <summary>
    /// The card of a rank and a portal tier sharing one ceremony: the rank's pictures first, then the tier's, with one ward's reach (rank
    /// -1), the one counted last (<paramref name="tierCountedLast"/>: the raise came after the rank), which is the wider. Pure, for tests.
    /// </summary>
    public static List<HavenUnlocks.Opened> SharedCard(IReadOnlyList<HavenUnlocks.Opened> rank, IReadOnlyList<HavenUnlocks.Opened> tier,
        bool tierCountedLast)
    {
        rank ??= new List<HavenUnlocks.Opened>();
        tier ??= new List<HavenUnlocks.Opened>();
        bool rankReachOlder = tierCountedLast && HasReach(tier);
        bool tierReachOlder = !tierCountedLast && HasReach(rank);
        var card = new List<HavenUnlocks.Opened>(rank.Count + tier.Count);
        foreach (HavenUnlocks.Opened thing in rank)
        {
            if (!(rankReachOlder && thing.Rank < 0))
            {
                card.Add(thing);
            }
        }

        foreach (HavenUnlocks.Opened thing in tier)
        {
            if (!(tierReachOlder && thing.Rank < 0))
            {
                card.Add(thing);
            }
        }

        return card;
    }

    private static bool HasReach(IReadOnlyList<HavenUnlocks.Opened> things)
    {
        for (int i = 0; i < things.Count; i++)
        {
            if (things[i].Rank < 0)
            {
                return true;
            }
        }

        return false;
    }

    // A waiting rank's wait over (none, when null): its own ceremony, the banner, its sound and gathering, and the card of what it opened
    // when it was reached. One from an earlier homecoming (the player went out another way than the planner) has only that card, quietly:
    // no banner and gathering a raid late. True when one ended.
    private static bool End(RankHold.Entry rank)
    {
        if (rank == null)
        {
            return false;
        }

        waitEnded = true;
        NoteSaid(rank.Said);
        if (RankHold.Stale(rank, Homecoming.Homecomings))
        {
            Celebrate(MilestoneSize.Minor, null, rank.Said, rank.Line, rank.Things);
        }
        else
        {
            Celebrate(MilestoneSize.Major, null, rank.Name, rank.Line, rank.Things);
        }

        return true;
    }

    // What opened since the last milestone, with what the caller knows of first, at most MostShown (the card says how many more).
    private static List<HavenUnlocks.Opened> Opened(IEnumerable<HavenUnlocks.Opened> extra)
    {
        var opened = new List<HavenUnlocks.Opened>();
        if (extra != null)
        {
            opened.AddRange(extra);
        }

        if (Player.Current != null)
        {
            HavenUnlocks now = HavenUnlocks.Take(Player.Current.gameObject);
            if (known != null)
            {
                opened.AddRange(now.NewSince(known));
                // Everything ever open, not only what is open now: a station broken in a breach and mended, or a kind at its cap and
                // then not, isn't announced again (the review of 2026-12-08).
                known.Add(now);
            }
            else
            {
                known = now;
            }
        }

        return opened;
    }

    private static void Celebrate(MilestoneSize size, string kicker, string title, string line, List<HavenUnlocks.Opened> opened, bool tier = false)
    {
        // The sound, the flare and the gathering go with the banner: one waiting behind another card keeps its fanfare until it shows.
        void Fanfare() => Herald(size);
        if (HavenHud.Current != null && (size != MilestoneSize.Minor || opened.Count > 0))
        {
            HavenHud.Current.ShowMilestone(size, kicker, title, line, opened, MostShown, Fanfare, tier);
        }
        else
        {
            Fanfare();
        }
    }

    private static void Herald(MilestoneSize size)
    {
        HavenSettings settings = HavenSettings.Current;
        HomePortal portal = HomePortal.Current;
        Vector3 at = portal != null ? portal.transform.position : Player.Current != null ? Player.Current.transform.position : Vector3.zero;
        if (size == MilestoneSize.Great)
        {
            if (portal != null && portal.TryGetComponent(out PortalTierLook look))
            {
                look.Flare();
            }

            AudioManager.Play(settings.PortalRaisedSound, at);
            CameraShake.Add(0.25f);
        }
        else if (size == MilestoneSize.Major)
        {
            AudioManager.Play(settings.RankSound, at);
            CameraShake.Add(0.15f);
        }

        // The people gather where the portal stands, unless something hunts at home (they keep to their danger rules).
        if (size != MilestoneSize.Minor && portal != null && !MonsterAI.AnyHuntingPlayerSide())
        {
            HavenCelebration.Begin(portal.transform.position, settings.CelebrationSeconds);
        }
    }

    /// <summary>What the people say of the latest milestone from now on (<see cref="Mark"/> sets it): each of them once. Empty: no change.</summary>
    public static void NoteSaid(string said)
    {
        if (string.IsNullOrEmpty(said))
        {
            return;
        }

        remark = said;
        remarkSerial++;
        Told.Clear();
    }

    /// <summary>
    /// What <paramref name="who"/> says of the latest milestone, once each after it (ResidentAsides' news, the first time the player passes
    /// them), or null. A line of Haven Settings › Milestone Remarks, picked by who they are, so they don't all say the same.
    /// </summary>
    public static string RemarkFor(ResidentDefinition who)
    {
        IReadOnlyList<string> lines = HavenSettings.Current.MilestoneRemarks;
        if (remark == null || who == null || lines.Count == 0 || !Told.Add(who))
        {
            return null;
        }

        int pick = CompanionBond.StableIndex(who.Id + remarkSerial, lines.Count);
        return string.Format(lines[pick], remark);
    }

    /// <summary>A chronicle picture key's sprite: "building:&lt;asset name&gt;" (its icon), "portal", "rank" and "breach" (the kit's marks);
    /// null for none.</summary>
    public static Sprite PictureOf(string key, PlayerCrafting crafting)
    {
        UIStyle style = UIStyle.Current;
        if (string.IsNullOrEmpty(key) || style == null)
        {
            return null;
        }

        if (key.StartsWith("building:", System.StringComparison.Ordinal) && crafting != null)
        {
            string name = key.Substring("building:".Length);
            foreach (BuildingDefinition building in crafting.Buildings)
            {
                if (building != null && building.name == name)
                {
                    return building.Icon;
                }
            }

            return style.Icon("House");
        }

        switch (key)
        {
            case "portal":
            case "rank":
                return style.Hearthmark;
            case "breach":
                return style.Icon("Sword");
            default:
                return style.Icon(key);
        }
    }

    /// <summary>The chronicle key of a building's picture.</summary>
    public static string BuildingPicture(BuildingDefinition building) => building != null ? "building:" + building.name : "House";

    /// <summary>
    /// A rank's ceremony waiting for the portal's raise, so a rank and a tier in the same homecoming are one ceremony (the user's answer 6,
    /// 2026-12-10). One at a time. Plain, so its rule is tested without Play (HavenMilestoneTests); <see cref="HavenMilestones"/> keeps the
    /// one in use and asks it with the clock, the homecoming and the portal's reach.
    /// </summary>
    public sealed class RankHold
    {
        /// <summary>
        /// A rank reached: what its own banner would say, the card of what it opened (counted when it was reached, so nothing marked
        /// while it waits takes it), and when and in which homecoming it began to wait.
        /// </summary>
        public sealed class Entry
        {
            public readonly string Name;
            public readonly string Line;
            public readonly string Said;
            public readonly List<HavenUnlocks.Opened> Things;
            public readonly int Homecoming;
            public readonly float Since;

            public Entry(string name, string line, string said, IEnumerable<HavenUnlocks.Opened> things, int homecoming, float since)
            {
                Name = name;
                Line = line;
                Said = said;
                Things = things != null ? new List<HavenUnlocks.Opened>(things) : new List<HavenUnlocks.Opened>();
                Homecoming = homecoming;
                Since = since;
            }
        }

        /// <summary>True when <paramref name="rank"/> began to wait in an earlier homecoming than <paramref name="homecoming"/>: the player
        /// went out while it waited, so its banner would come a raid late (only its card shows).</summary>
        public static bool Stale(Entry rank, int homecoming) => rank != null && rank.Homecoming != homecoming;

        private Entry held;

        /// <summary>True while a rank waits.</summary>
        public bool Holding => held != null;

        /// <summary>
        /// Holds <paramref name="rank"/> for the portal's raise when the two may share a ceremony: <paramref name="oneCeremony"/> on, a
        /// wait set, the next tier <paramref name="tierWithinReach"/> and no rank waiting already. False: it has its own ceremony now.
        /// </summary>
        public bool TryHold(Entry rank, bool oneCeremony, float waitSeconds, bool tierWithinReach)
        {
            if (rank == null || held != null || !oneCeremony || waitSeconds <= 0f || !tierWithinReach)
            {
                return false;
            }

            held = rank;
            return true;
        }

        /// <summary>The rank waiting, taken (the tier has come to carry it, or another banner goes after it); null when none waits.</summary>
        public Entry Take()
        {
            Entry rank = held;
            held = null;
            return rank;
        }

        /// <summary>
        /// The rank waiting, taken when its own ceremony is due at <paramref name="now"/>: its wait is over, a new homecoming has begun or
        /// the tier is no longer <paramref name="tierWithinReach"/>. Null while it may wait on.
        /// </summary>
        public Entry Due(float now, float waitSeconds, int homecoming, bool tierWithinReach) =>
            held != null && (now - held.Since >= waitSeconds || homecoming != held.Homecoming || !tierWithinReach) ? Take() : null;

        /// <summary>Drops the rank waiting, unshown (another game begins).</summary>
        public void Forget() => held = null;
    }
}
