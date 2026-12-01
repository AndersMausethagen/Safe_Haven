using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Raids together, the part of co-op between the portal and the way home:
/// <list type="bullet">
/// <item>The host going through the portal sends visiting friends the run (<c>SafeHaven.RaidOpen</c>, a
/// <see cref="RaidInvite"/>); a friend who joins later hears of it after the Haven (<see cref="TellOfRaidUnderWay"/>).
/// The portal offers to follow while a minute or more is left (<see cref="RaidToFollow"/>, <see cref="FollowIntoRaid"/>);
/// the run's end closes it (<c>RaidClosed</c>), and so does the host sealing a boss encounter's gate (<see cref="CloseFollowing"/>).</item>
/// <item>Each player's raid ending is news for the others (<c>RaidNews</c>, passed on by the host): who got out, who fell.
/// Getting out beside a friend, or within the minute after them, pays experience.</item>
/// </list>
/// </summary>
public sealed class RaidsTogether : ICoopPart, IDisposable
{
    private const string OpenMessage = "SafeHaven.RaidOpen";
    private const string ClosedMessage = "SafeHaven.RaidClosed";
    private const string NewsMessage = "SafeHaven.RaidNews";
    private const string ClockMessage = "SafeHaven.RaidClock";
    private const string TimeAskMessage = "SafeHaven.RaidTimeAsk";
    // The host's clock to its guests this often: what events add or take shows everywhere within it.
    private const float ClockEvery = 2f;
    private float nextClock;
    // When the host's clock for the run this guest follows last came (AskHostForTime).
    private float hostClockAt = float.NegativeInfinity;

    /// <summary>Seconds a host's raid must still have for friends to follow.</summary>
    private const float FollowUntilSecondsLeft = 60f;
    private const float TogetherSeconds = 60f;
    private const float TogetherReach = 25f;
    private const float NewsLasts = 300f;

    private readonly MultiplayerSettings settings;
    private readonly Action followed;
    // By client id, not the name shown: two players called "Wanderer" took each other's news and counted once together.
    private readonly Dictionary<ulong, (RaidOutcome outcome, string raid, float at, string who)> news = new Dictionary<ulong, (RaidOutcome, string, float, string)>();
    private CoopLink link;
    private RaidInvite openRaid;
    private float openRaidSince;
    private RaidInvite hostRaid;

    /// <param name="onFollowed">Called once this player has set off after the host (the creatures then come from the host).</param>
    public RaidsTogether(MultiplayerSettings multiplayer, Action onFollowed)
    {
        settings = multiplayer;
        followed = onFollowed;
        RaidLauncher.Launched += OnRaidLaunched;
        GameEvents.Raised += OnGameEvent;
    }

    public void Dispose()
    {
        RaidLauncher.Launched -= OnRaidLaunched;
        GameEvents.Raised -= OnGameEvent;
    }

    public void Begin(CoopLink session)
    {
        link = session;
        openRaid = null;
        link.On(NewsMessage, OnNews);
        if (!link.IsHost)
        {
            link.On(OpenMessage, OnRaidOpen);
            link.On(ClosedMessage, (sender, _) => openRaid = null);
            link.On(ClockMessage, OnClock);
        }
        else
        {
            link.On(TimeAskMessage, OnTimeAsk);
        }
    }

    // ---- The run's clock: the host's (tenth round: a "+2:00" taken by one player changed only their own game's clock, and one was
    // pulled out two minutes before the other)

    public void Tick()
    {
        RaidSession run = GameSession.ActiveRaid;
        if (link == null || !link.IsHost || run == null || run.IsOver || Time.unscaledTime < nextClock || link.Guests().Count == 0)
        {
            return;
        }

        nextClock = Time.unscaledTime + ClockEvery;
        using var writer = CoopLink.Writer(32);
        writer.WriteNetworkSerializable(new RaidClockMessage { Seed = run.Seed, Total = run.TotalSeconds, Elapsed = run.Elapsed, Overtime = run.Overtime });
        link.ToGuests(ClockMessage, writer);
    }

    /// <summary>
    /// A guest on the host's run asks the host for time an event gave or took (ChangeTimeOutcome): the host's clock is the run's. True
    /// when asked (the change then comes back with the clock); false when this game keeps its own clock.
    /// </summary>
    public bool AskHostForTime(float seconds)
    {
        // The host's clock still running (it is sent every ClockEvery while their run is on): once they are out or fallen it stops, the
        // host's game drops the ask, and this game's clock is the one that counts (a guest's "+1:00" after the host got out changed
        // nothing, 2026-12-01).
        if (link == null || link.IsHost || !Place.FollowingAHost || GameSession.ActiveRaid == null
            || Time.unscaledTime - hostClockAt > ClockEvery * 3f)
        {
            return false;
        }

        using var writer = CoopLink.Writer(16);
        writer.WriteNetworkSerializable(new RaidTimeAskMessage { Seed = GameSession.ActiveRaid.Seed, Seconds = seconds });
        link.ToHost(TimeAskMessage, writer);
        return true;
    }

    private void OnTimeAsk(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out RaidTimeAskMessage ask);
        RaidSession run = GameSession.ActiveRaid;
        if (run == null || run.IsOver || run.Seed != ask.Seed)
        {
            return;
        }

        float changed = run.AddTime(ask.Seconds);
        if (Mathf.Abs(changed) > 0.5f)
        {
            GameMessages.Post($"{NetworkPlayerAvatar.NameOf(sender)}: {(changed > 0f ? "+" : "-")}{RaidStats.FormatTime(Mathf.Abs(changed))} on the clock.",
                changed > 0f ? MessageKind.Gain : MessageKind.Warning);
        }

        nextClock = 0f;
    }

    private void OnClock(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out RaidClockMessage clock);
        RaidSession run = GameSession.ActiveRaid;
        if (run != null && run.Seed == clock.Seed && Place.FollowingAHost)
        {
            run.FollowClock(clock.Total, clock.Elapsed, clock.Overtime);
            hostClockAt = Time.unscaledTime;
        }

        // At home still: the follow window counts down from the host's clock, not the launch's guess.
        if (openRaid != null && openRaid.seed == clock.Seed)
        {
            openRaid.totalSeconds = clock.Total;
            openRaidSince = Time.unscaledTime - clock.Elapsed;
        }
    }

    public void FriendLeft(ulong clientId)
    {
    }

    public void End()
    {
        openRaid = null;
        hostClockAt = float.NegativeInfinity;
        news.Clear();
        link = null;
    }

    // ---- Following the host

    /// <summary>The raid a visiting guest can follow the host into now, among a portal's destinations (null when none), with the seconds left.</summary>
    public RaidDefinition RaidToFollow(IEnumerable<RaidDefinition> destinations, out float secondsLeft)
    {
        secondsLeft = 0f;
        if (openRaid == null || link == null || link.IsHost || !Place.InFriendsHaven)
        {
            return null;
        }

        secondsLeft = openRaid.totalSeconds - (Time.unscaledTime - openRaidSince);
        return secondsLeft >= FollowUntilSecondsLeft ? openRaid.FindRaid(destinations) : null;
    }

    /// <summary>The host's run a visiting guest can follow now (null when none): what the planner shows when they get ready to follow.</summary>
    public RaidInvite OpenRaid => link != null && !link.IsHost ? openRaid : null;

    /// <summary>Follows the host into their raid (see <see cref="RaidLauncher.TryFollow"/>). False, and says why, when it can't.</summary>
    public bool FollowIntoRaid(RaidDefinition raid, GameObject player)
    {
        RaidInvite invite = openRaid;
        float elapsed = invite != null ? Time.unscaledTime - openRaidSince : 0f;
        var content = ContentDatabase.Current;
        if (RaidLauncher.TryFollow(invite, raid, player, content, elapsed, out string problem))
        {
            followed?.Invoke();
            return true;
        }

        GameMessages.Post(problem, MessageKind.Warning);
        return false;
    }

    // The host went through: a choice put before the friend at once (the user, 2026-11-29: a line in the messages was easy to miss, and
    // following meant walking to the portal), to get ready in the planner first (kit, food, tonics) or to go now. "Not now" leaves the
    // portal's own "Follow" for later.
    private void OfferToFollow()
    {
        Player player = Player.Current;
        RaidPortal portal = RaidPortal.InScene();
        RaidDefinition raid = portal != null ? RaidToFollow(portal.Destinations, out _) : null;
        if (player == null || raid == null || ActionMenuWindow.Current == null)
        {
            return;
        }

        GameObject user = player.gameObject;
        ActionMenuWindow.Current.Open(() =>
        {
            var page = new MenuPage { Title = $"{HavenVisit.HostName} set out for {raid.DisplayName}" };
            RaidDefinition still = RaidToFollow(portal.Destinations, out float left);
            page.Body = still != null
                ? $"Join them? {Mathf.FloorToInt(left / 60f)}:{Mathf.FloorToInt(left % 60f):00} left of their raid. You bring only what you carry."
                : "The way after them has closed.";
            page.Add(new MenuAction("Get ready, then join", "The raid planner: your kit, food and tonics, then Join", still != null,
                () => portal.OpenFollowPlanner(user), closesMenu: true) { Icon = "Bags" });
            page.Add(new MenuAction("Join now", "Through the portal as you are", still != null, () => FollowIntoRaid(raid, user), closesMenu: true) { Icon = "Lead" });
            page.Add(new MenuAction("Not now", "Follow later from the portal", true, null, closesMenu: true) { Icon = "Cross" });
            return page;
        }, user, user.transform, 9999f);
    }

    private void OnRaidLaunched(RaidInvite invite)
    {
        // Kept while the run lasts, for friends who join while the host is out.
        hostRaid = invite;
        if (link == null || !link.IsHost)
        {
            return;
        }

        using var writer = Packed(invite);
        link.ToGuests(OpenMessage, writer);
    }

    /// <summary>A friend who joined while the host is on a raid hears of it after the Haven, and can still follow.</summary>
    public void TellOfRaidUnderWay(ulong clientId)
    {
        RaidSession run = GameSession.ActiveRaid;
        if (link == null || hostRaid == null || run == null || run.Seed != hostRaid.seed || run.IsOver)
        {
            return;
        }

        hostRaid.elapsed = run.Elapsed;
        using var writer = Packed(hostRaid);
        link.Send(OpenMessage, clientId, writer);
    }

    private static FastBufferWriter Packed(RaidInvite invite)
    {
        byte[] packet = WorldTransfer.Pack(invite);
        var writer = CoopLink.Writer(packet.Length + 16);
        writer.WriteNetworkSerializable(new RaidOpenMessage { Packet = packet });
        return writer;
    }

    private void OnRaidOpen(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out RaidOpenMessage open);
        if (!HavenVisit.IsVisiting)
        {
            return;
        }

        openRaid = WorldTransfer.Unpack<RaidInvite>(open.Packet);
        openRaidSince = Time.unscaledTime - Mathf.Max(0f, openRaid.elapsed);
        GameMessages.Post($"{HavenVisit.HostName} went through the portal. Use the portal to follow them.");
        // A friend joining while the host is out hears of it as the Haven loads: asked once it stands.
        if (SceneTransition.IsBusy)
        {
            SceneTransition.WhenReady(OfferToFollow);
        }
        else
        {
            OfferToFollow();
        }
    }

    /// <summary>
    /// The host has stepped through a boss encounter's gate (EncounterArena): friends can no longer follow (the research: "following
    /// is offered until the gate seals"), and one who joins later isn't told of the run. Those already in it stay.
    /// </summary>
    public void CloseFollowing()
    {
        hostRaid = null;
        if (link != null && link.IsHost)
        {
            using var writer = CoopLink.Writer(4);
            link.ToGuests(ClosedMessage, writer);
        }
    }

    // ---- How raids ended

    // This player's raid is over: the host's closes the way for friends; everyone hears how it ended.
    private void OnGameEvent(GameEvent gameEvent)
    {
        if (gameEvent.Kind != GameEventKind.RaidFinished)
        {
            return;
        }

        hostRaid = null;
        if (link == null)
        {
            return;
        }

        TellNews(gameEvent);
        if (link.IsHost)
        {
            using var writer = CoopLink.Writer(4);
            link.ToGuests(ClosedMessage, writer);
        }
    }

    /// <summary>How a friend's last raid ended, if word came in the last few minutes (the party panel).</summary>
    public bool TryNews(ulong friend, out RaidOutcome outcome)
    {
        outcome = RaidOutcome.InProgress;
        if (!news.TryGetValue(friend, out var heard) || Time.unscaledTime - heard.at > NewsLasts)
        {
            return false;
        }

        outcome = heard.outcome;
        return true;
    }

    private void TellNews(GameEvent gameEvent)
    {
        string raid = gameEvent.Subject is RaidDefinition definition ? definition.DisplayName : "the raid";
        string me = GameSession.Appearance != null ? GameSession.Appearance.DisplayName : CharacterAppearance.DefaultName;
        if (gameEvent.Outcome == RaidOutcome.Extracted)
        {
            RewardTogether(raid);
        }

        using var writer = News(new RaidNewsMessage { Who = me, WhoId = link.LocalId, Outcome = (byte)gameEvent.Outcome, Raid = raid });
        link.ToOthers(NewsMessage, writer);
    }

    private static FastBufferWriter News(in RaidNewsMessage told)
    {
        var writer = CoopLink.Writer(256);
        writer.WriteNetworkSerializable(told);
        return writer;
    }

    private void OnNews(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out RaidNewsMessage told);
        // The host passes a guest's news on to the others.
        if (link.IsHost)
        {
            using var writer = News(told);
            link.ToGuests(NewsMessage, writer, sender);
        }

        news[told.WhoId] = ((RaidOutcome)told.Outcome, told.Raid, Time.unscaledTime, told.Who);
        switch ((RaidOutcome)told.Outcome)
        {
            case RaidOutcome.Extracted:
                GameMessages.Post($"{told.Who} got out of {told.Raid} with their haul.", MessageKind.Gain);
                break;
            case RaidOutcome.Died:
                GameMessages.Post($"{told.Who} fell in {told.Raid}.", MessageKind.Warning);
                break;
            case RaidOutcome.TimeExpired:
                GameMessages.Post($"{told.Who} was caught as {told.Raid} closed.", MessageKind.Warning);
                break;
        }
    }

    // The host's run, packed (WorldTransfer.Pack of a RaidInvite).
    // The host's run clock: which run, its length, what has run, and overtime.
    private struct RaidClockMessage : INetworkSerializable
    {
        public int Seed;
        public float Total;
        public float Elapsed;
        public float Overtime;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Seed);
            serializer.SerializeValue(ref Total);
            serializer.SerializeValue(ref Elapsed);
            serializer.SerializeValue(ref Overtime);
        }
    }

    // A guest's ask for time an event gave or took, on this run.
    private struct RaidTimeAskMessage : INetworkSerializable
    {
        public int Seed;
        public float Seconds;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Seed);
            serializer.SerializeValue(ref Seconds);
        }
    }

    private struct RaidOpenMessage : INetworkSerializable
    {
        public byte[] Packet;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter => serializer.SerializeValue(ref Packet);
    }

    // How a player's raid ended: who (by name and client id), the RaidOutcome, and the raid's name.
    private struct RaidNewsMessage : INetworkSerializable
    {
        public string Who;
        public ulong WhoId;
        public byte Outcome;
        public string Raid;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Who);
            serializer.SerializeValue(ref WhoId);
            serializer.SerializeValue(ref Outcome);
            serializer.SerializeValue(ref Raid);
        }
    }

    // Getting out together pays: friends beside this player as they extract, or who got out of the same raid within the minute.
    private void RewardTogether(string raid)
    {
        var together = new HashSet<ulong>();
        foreach (NetworkPlayerAvatar friend in NetworkPlayerAvatar.All)
        {
            if (friend != null && !friend.IsOwner && friend.Is(FriendState.Alive) && Player.Current != null
                && Vector3.Distance(friend.Body.transform.position, Player.Current.transform.position) <= TogetherReach)
            {
                together.Add(friend.OwnerClientId);
            }
        }

        foreach (KeyValuePair<ulong, (RaidOutcome outcome, string raid, float at, string who)> heard in news)
        {
            if (heard.Value.outcome == RaidOutcome.Extracted && heard.Value.raid == raid && Time.unscaledTime - heard.Value.at <= TogetherSeconds)
            {
                together.Add(heard.Key);
            }
        }

        int friends = Mathf.Min(3, together.Count);
        if (friends > 0 && settings != null && settings.TogetherExperience > 0)
        {
            // By name (kept by client id since two "Wanderer"s counted once, and then the message said "1, 2").
            var names = new List<string>();
            foreach (ulong id in together)
            {
                names.Add(news.TryGetValue(id, out var heard) && !string.IsNullOrEmpty(heard.who) ? heard.who : NetworkPlayerAvatar.NameOf(id));
            }

            ExperienceTracker.GrantInsight(settings.TogetherExperience * friends);
            GameMessages.Post($"Out together with {string.Join(", ", names)}: +{settings.TogetherExperience * friends} experience.", MessageKind.Gain);
        }
    }
}
