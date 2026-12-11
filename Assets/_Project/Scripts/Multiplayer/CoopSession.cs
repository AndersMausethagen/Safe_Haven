#if SAFEHAVEN_STEAM && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
#define STEAM_ON
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum CoopState
{
    Offline,
    Hosting,
    Joining,
    Joined,
}

/// <summary>
/// Co-op: one player hosts, up to <see cref="MultiplayerSettings.MaxPlayers"/> play together. This is the connection:
/// it owns the Netcode NetworkManager (made here, in code), picks its transport per session, lets players in, and runs the
/// parts of co-op through one life (<see cref="ICoopPart"/>): the Haven shared with visitors (<see cref="HavenShare"/>),
/// friends' questions to the host (<see cref="VisitorAccess"/>), raids together (<see cref="RaidsTogether"/>), raid
/// creatures (<see cref="CoopCreatures"/>), downed and helped up (<see cref="CoopDowned"/>), pings, shared drops and the
/// screens for all of it. A new part is one more entry in the list.
/// <list type="bullet">
/// <item>With Steam running (<see cref="SteamPlatform"/>): Steam's relay (SteamNetworkingSocketsTransport), addressed by
/// Steam id. Hosting opens a friends-only <see cref="SteamLobby"/>; friends join from an invite, "Join Game" in their
/// friends list, or a +connect_lobby launch. Nobody's IP address is shown and no ports need opening.</item>
/// <item>Without Steam: Unity Transport, joined by IP (LAN, or a forwarded port).</item>
/// </list>
/// <para>
/// While a session runs, the Escape menu no longer stops the world (<see cref="GamePause.FreezesTime"/>): one player
/// can't pause their friends. Each player keeps their own <see cref="Player"/> and save; friends appear beside them as
/// <see cref="NetworkPlayerAvatar"/>s. Netcode's own scene management is off, so the game's scene changes are untouched.
/// A Steam join asked for where there is no player yet (the main menu) waits until a game is loaded.
/// </para>
/// <para>
/// Testing in the Editor (Multiplayer Play Mode): an additional instance tagged "Host" hosts and one tagged "Guest" joins
/// 127.0.0.1 as soon as it has a player; additional instances always save to a throwaway folder.
/// </para>
/// </summary>
public sealed class CoopSession : MonoBehaviour, IGameSystem
{
    public const string HostTag = "Host";
    public const string GuestTag = "Guest";
    public const string LocalAddress = "127.0.0.1";

    private MultiplayerSettings settings;
    private SteamPlatform steam;
    private SteamLobby lobby;
    private NetworkManager network;
    private UnityTransport directTransport;
    private NetworkTransport steamTransport;
    private CoopState state;
    private string autoStart;
    private ulong pendingLobby;
    // Who asked (a Steam friend's id), for the words and the main menu's banner.
    private ulong pendingFrom;
    // A friend's lobby entered (WalkThrough) and its answer not yet come: until then, or until the join is given up (Leave).
    private bool walkingThrough;
    // Invites asked for before Steam had made the lobby (it is made a moment after hosting): sent as it is (SteamLobby.Opened). The
    // invite dialog asked for straight after hosting found no lobby and silently didn't open (the join review of 2026-11-28).
    private bool inviteDialogWaiting;
    private readonly List<ulong> invitesWaiting = new List<ulong>();
    private readonly List<ICoopPart> parts = new List<ICoopPart>();
    private HavenShare haven;
    private bool partsRunning;

    public static CoopSession Current { get; private set; }

    public CoopState State => state;
    public bool IsActive => state != CoopState.Offline;
    public bool IsHost => state == CoopState.Hosting;
    /// <summary>True when this session runs through Steam (friends are invited, not given an address).</summary>
    public bool ViaSteam { get; private set; }
    /// <summary>True when sessions can go through Steam now.</summary>
    public bool SteamReady => steam != null && steam.IsReady && (network == null || steamTransport != null);
    /// <summary>Players in the session now, you included (1 while offline).</summary>
    public int PlayerCount => IsActive ? Mathf.Max(1, NetworkPlayerAvatar.All.Count) : 1;
    /// <summary>Why the last attempt or session ended, for the menu (empty when it ended normally).</summary>
    public string LastProblem { get; private set; } = string.Empty;

    public event Action<CoopState> StateChanged;

    /// <summary>A friend's invite is waiting for a game to bring into it (the main menu shows it).</summary>
    public event Action JoinPending;

    /// <summary>The friend whose invite waits (their Steam name), or null when none does.</summary>
    public string PendingInviteFrom => pendingLobby != 0 ? (pendingFrom != 0 ? SteamLobby.NameOf(pendingFrom) : "A friend") : null;

    /// <summary>Lets a waiting invite go (the main menu's "Not now").</summary>
    public void DropPendingInvite()
    {
        pendingLobby = 0;
        pendingFrom = 0;
    }

    /// <summary>
    /// Answers the waiting invite from the main menu with <paramref name="journey"/> (a character made to join at once, or one that has
    /// only visited so far, JourneyRoad): it goes into the friend's Haven without being played here first, and is what the visit goes
    /// back to (HavenVisit.Bring). False, with a reason, when no invite waits or a game is being played (it joins as before).
    /// </summary>
    public bool JoinFromMenu(SaveData journey, out string problem)
    {
        problem = Player.Current != null ? "Join from your game: an invite waits until you are home."
            : journey == null ? "There is no journey to bring."
            : pendingLobby == 0 || lobby == null ? "The invite is no longer there." : null;
        if (problem != null)
        {
            return false;
        }

        ulong id = pendingLobby;
        DropPendingInvite();
        LastProblem = string.Empty;
        HavenVisit.Bring(journey);
        // Never the friend's name: the logs are sent in.
        Note("JoinFromMenu", JourneyRoad.IsVisitingOnly(journey) ? "before the prologue" : "a journey");
        WalkThrough(id);
        return true;
    }

    /// <summary>Friends' questions to the host (building, the stash) and the answers.</summary>
    public VisitorAccess Access { get; private set; }

    /// <summary>Downed and helped up on raids together.</summary>
    public CoopDowned Downed { get; private set; }

    /// <summary>Following the host into raids, and how friends' raids ended.</summary>
    public RaidsTogether Raids { get; private set; }

    public void Initialise(MultiplayerSettings multiplayer, SteamPlatform platform)
    {
        settings = multiplayer;
        steam = platform;
        Current = this;
        BuildParts();
        NetworkPlayerAvatar.FriendArrived += OnFriendArrived;
        NetworkPlayerAvatar.FriendLeft += OnFriendLeft;
        if (steam != null && steam.IsReady)
        {
            lobby = new SteamLobby();
            lobby.JoinAsked += OnSteamJoinAsked;
            lobby.Opened += OnLobbyOpened;
            lobby.HostFound += OnSteamHostFound;
            lobby.Failed += OnSteamFailed;
            steam.ShuttingDown += DropLobby;
            // Started by Steam to join a friend: "+connect_lobby <id>" on the command line.
            if (SteamLobby.TryParseConnect(string.Join(" ", Environment.GetCommandLineArgs()), out ulong launchLobby))
            {
                pendingLobby = launchLobby;
            }
        }
#if UNITY_EDITOR
        PrepareTestInstance();
#endif
    }

    // The parts of co-op, in the order they begin and tick.
    private void BuildParts()
    {
        var creatures = new CoopCreatures(settings);
        haven = new HavenShare();
        Access = new VisitorAccess();
        Raids = new RaidsTogether(settings, creatures.FollowHost);
        Downed = new CoopDowned(settings);
        haven.WorldSent += Raids.TellOfRaidUnderWay;
        haven.VisitFailed += OnVisitFailed;
        parts.Add(haven);
        parts.Add(Access);
        parts.Add(Raids);
        parts.Add(creatures);
        parts.Add(Downed);
        parts.Add(new CoopPings());
        parts.Add(new CoopGround());
        parts.Add(new CoopKits());
        parts.Add(new CoopLessons());
        parts.Add(new CoopLands());
        parts.Add(new CoopDrops());
        parts.Add(new CoopHorses(settings));
        parts.Add(new CoopHounds());
        parts.Add(new CoopDecisions());
        parts.Add(new CoopHud());
    }

    public void OnSceneEntered(Scene scene)
    {
        if (Player.Current == null)
        {
            return;
        }

        // Back from a raid the session ended during: now home.
        if (haven.HeadHomeIfDue())
        {
            return;
        }

        // A Steam join asked for before there was a game to bring into it.
        if (pendingLobby != 0 && lobby != null)
        {
            ulong id = pendingLobby, from = pendingFrom;
            pendingLobby = 0;
            pendingFrom = 0;
            OnSteamJoinAsked(id, from);
        }

        // A tagged test instance starts once it has a player to bring.
        if (!string.IsNullOrEmpty(autoStart) && !IsActive)
        {
            string role = autoStart;
            autoStart = null;
            bool started = role == HostTag ? Host(out string problem) : Join(LocalAddress, out problem);
            Debug.Log(started ? $"Co-op test instance: {role} started." : $"Co-op test instance: {role} failed: {problem}");
        }
    }

    /// <summary>Opens this game to friends: through Steam when it runs, else on the LAN/IP port.</summary>
    public bool Host(out string problem)
    {
        if (!Prepare(out problem))
        {
            return false;
        }

        bool viaSteam = SteamReady;
        if (!viaSteam)
        {
            directTransport.SetConnectionData(LocalAddress, settings.Port, "0.0.0.0");
        }

        Use(viaSteam);
        network.ConnectionApprovalCallback = Approve;
        if (!network.StartHost())
        {
            problem = viaSteam ? "Couldn't open a session through Steam." : $"Couldn't open a session on port {settings.Port}.";
            return false;
        }

        BeginParts();
        SetState(CoopState.Hosting);
        if (viaSteam)
        {
            lobby.Open(settings.MaxPlayers, settings.ProtocolVersion);
            GameMessages.Post("Your Haven is open to friends. Invite them from the Escape menu or Steam.");
        }
        else
        {
            GameMessages.Post($"Your Haven is open to friends on port {settings.Port}.");
        }

        return true;
    }

    /// <summary>
    /// Opens Steam's invite dialog while hosting through Steam: now, or as soon as Steam has made the lobby. False (with
    /// <see cref="InviteProblem"/>) when it can't: not hosting through Steam, or Steam's overlay is off.
    /// </summary>
    public bool InviteFriends()
    {
        if (!IsHost || !ViaSteam || lobby == null)
        {
            return false;
        }

        if (lobby.LobbyId == 0)
        {
            inviteDialogWaiting = true;
            return true;
        }

        return lobby.Invite();
    }

    /// <summary>Why the invite dialog can't open, for the menus.</summary>
    public string InviteProblem => lobby != null && !lobby.OverlayOn ? "Steam's overlay is off in this game: invite friends from the Friends list instead."
        : "Steam's invite window isn't available yet.";

    /// <summary>The player's Steam friends, playing this game first (empty without Steam).</summary>
    public List<SteamLobby.SteamFriend> SteamFriends() => SteamReady && lobby != null ? lobby.Friends() : new List<SteamLobby.SteamFriend>();

    /// <summary>
    /// Invites one friend from the game, no overlay needed: opening this Haven to friends first when it isn't (at home, not on a raid).
    /// False with a reason when it can't be done now.
    /// </summary>
    public bool InviteFriend(ulong friend, out string problem)
    {
        problem = string.Empty;
        if (!SteamReady || lobby == null)
        {
            problem = "Friends are invited through Steam, and Steam isn't running.";
            return false;
        }

        if (IsActive && !IsHost)
        {
            problem = "You're in a friend's Haven: they invite.";
            return false;
        }

        if (!IsActive && !Host(out problem))
        {
            return false;
        }

        if (lobby.LobbyId == 0)
        {
            invitesWaiting.Add(friend);
        }
        else if (!lobby.Invite(friend))
        {
            problem = "Steam couldn't send the invite.";
            return false;
        }

        GameMessages.Post($"Invited {SteamLobby.NameOf(friend)}. They can join from their Steam invite or Friends list.", MessageKind.Info);
        return true;
    }

    // Steam made the lobby: what was asked for meanwhile goes out now.
    private void OnLobbyOpened()
    {
        if (inviteDialogWaiting)
        {
            inviteDialogWaiting = false;
            if (!lobby.Invite())
            {
                GameMessages.Post(InviteProblem, MessageKind.Warning);
            }
        }

        foreach (ulong friend in invitesWaiting)
        {
            lobby.Invite(friend);
        }

        invitesWaiting.Clear();
    }

    /// <summary>Friends in an open session of this game (through Steam) that this player could visit: empty without Steam.</summary>
    public System.Collections.Generic.IReadOnlyList<SteamLobby.FriendHaven> FriendsHosting() =>
        SteamReady && lobby != null ? lobby.FriendsHosting() : new System.Collections.Generic.List<SteamLobby.FriendHaven>();

    /// <summary>Goes to a friend's session (their Haven) through Steam, as their invite would: leaving any session first.</summary>
    public void Visit(ulong lobbyId)
    {
        if (lobby != null)
        {
            OnSteamJoinAsked(lobbyId);
        }
    }

    /// <summary>Joins the session at <paramref name="address"/> (an IP, optionally with ":port"), without Steam.</summary>
    public bool Join(string address, out string problem)
    {
        if (!TryParseAddress(address, settings.Port, out string ip, out ushort port))
        {
            problem = $"'{address}' isn't an address to join.";
            return false;
        }

        if (!Prepare(out problem))
        {
            return false;
        }

        directTransport.SetConnectionData(ip, port);
        Use(false);
        return StartClient($"Couldn't reach {ip}:{port}.", out problem);
    }

    /// <summary>
    /// Ends the session (hosting: for everyone). A guest goes home to their own Haven with what their character gained,
    /// unless <paramref name="headHome"/> is false (the game is going to the main menu).
    /// </summary>
    public void Leave(bool headHome = true)
    {
        if (network != null && (network.IsListening || network.IsClient || network.IsServer))
        {
            network.Shutdown();
        }

        // A lobby still answering is no longer waited for (WalkThrough).
        walkingThrough = false;
        lobby?.Close();
        if (IsActive)
        {
            GameMessages.Post(IsHost ? "Your Haven is closed to friends." : "You left the session.");
        }

        SetState(CoopState.Offline);
        haven.EndVisit(headHome);
    }

    /// <summary>Splits "host:port" (port optional).</summary>
    public static bool TryParseAddress(string address, ushort defaultPort, out string ip, out ushort port)
    {
        ip = null;
        port = defaultPort;
        if (string.IsNullOrWhiteSpace(address))
        {
            return false;
        }

        string text = address.Trim();
        int colon = text.LastIndexOf(':');
        if (colon > 0)
        {
            if (!ushort.TryParse(text.Substring(colon + 1), out port) || port == 0)
            {
                return false;
            }

            text = text.Substring(0, colon);
        }

        if (!System.Net.IPAddress.TryParse(text, out System.Net.IPAddress parsed) ||
            parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return false;
        }

        ip = text;
        return true;
    }

    /// <summary>Whether a joining player may come in: same version, and room for them.</summary>
    public static bool MayJoin(string theirVersion, string ourVersion, int playersNow, int maxPlayers, out string reason)
    {
        if (theirVersion != ourVersion)
        {
            reason = "The host is playing a different version of Safe Haven.";
            return false;
        }

        if (playersNow >= maxPlayers)
        {
            reason = $"The session is full ({maxPlayers} players).";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    // ---- The parts

    // The session's messages, kept so what a guest said before being let in is sent as it is (CoopLink.Flush).
    private CoopLink link;

    // Each guest's journey id, from their connection (the host's game): whose horses and carts are whose.
    private readonly System.Collections.Generic.Dictionary<ulong, string> journeys = new System.Collections.Generic.Dictionary<ulong, string>();

    /// <summary>The journey id a connected guest gave as they joined (the host's game), or "".</summary>
    public static string PlayerIdOf(ulong clientId) =>
        Current != null && Current.journeys.TryGetValue(clientId, out string id) ? id ?? "" : "";

    private void BeginParts()
    {
        link = new CoopLink(network);
        foreach (ICoopPart part in parts)
        {
            part.Begin(link);
        }

        partsRunning = true;
    }

    private void EndParts()
    {
        if (!partsRunning)
        {
            return;
        }

        partsRunning = false;
        foreach (ICoopPart part in parts)
        {
            try
            {
                part.End();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }
    }

    private void Update()
    {
        // Watching friends after a fall goes on (and ends) whatever the session does.
        CoopSpectate.Update();
        // Hosting friends, this game's time runs the creatures they fight: no hit-stop may slow it.
        GamePause.TimeIsShared = state == CoopState.Hosting && NetworkPlayerAvatar.All.Count > 1;
        if (network == null || (state != CoopState.Hosting && state != CoopState.Joined))
        {
            return;
        }

        // One part failing must not stop the others.
        foreach (ICoopPart part in parts)
        {
            try
            {
                part.Tick();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }
    }

    // ---- Steam

    /// <summary>
    /// A friend's invite or "Join Game": join them once there is a game to bring and it can go (the join review of 2026-11-28: it
    /// left a session at once, sending friends home, even when the join was bound to fail; the main menu said nothing). Without a game
    /// (the main menu) it waits, and the menu offers to continue into it. On a raid or the walk to the Haven it waits until home. Hosting
    /// friends, it never sends them home on its own: the player closes the Haven first.
    /// </summary>
    private void OnSteamJoinAsked(ulong lobbyId, ulong from)
    {
        string who = from != 0 ? SteamLobby.NameOf(from) : "your friend";
        if (Player.Current == null)
        {
            pendingLobby = lobbyId;
            pendingFrom = from;
            JoinPending?.Invoke();
            return;
        }

        if (Place.OnRaid || PrologueDirector.Current != null)
        {
            pendingLobby = lobbyId;
            pendingFrom = from;
            GameMessages.Post($"{Capitalised(who)} asked you over. You'll walk through to them once you're home.", MessageKind.Info);
            return;
        }

        if (IsHost && NetworkPlayerAvatar.All.Count > 1)
        {
            GameMessages.Post($"{Capitalised(who)} asked you over, but friends are in your Haven. Close it to friends (Escape), then accept again.",
                MessageKind.Warning);
            return;
        }

        // A journey that has only visited (JourneyRoad) brings nothing into the next friend's Haven once it has left this one: its visit
        // ends at the main menu (or on its road), and the join found no game there and failed without a word. The invite waits there
        // instead: the menu's banner joins with the saved journey, and on the road it waits until home, as for anyone.
        if (HavenVisit.IsVisiting && JourneyRoad.HoldsQuests)
        {
            GameMessages.Post(HavenVisit.EndsAtTheMenu ? $"Off to the main menu: join {who} from there."
                : $"{Capitalised(who)} asked you over. You'll walk through to them once you're home.", MessageKind.Info);
            Leave();
            pendingLobby = lobbyId;
            pendingFrom = from;
            return;
        }

        if (IsActive)
        {
            Leave();
        }

        GameMessages.Post($"Walking through to {who}...");
        WalkThrough(lobbyId);
    }

    // Into a friend's lobby, whose answer (HostFound) is then waited for. An answer that comes after the join was given up (Leave: the
    // menu's Cancel, or its patience run out) is let go: it connected late and took whatever game was being played by then.
    private void WalkThrough(ulong lobbyId)
    {
        walkingThrough = true;
        lobby.Enter(lobbyId);
    }

    private static string Capitalised(string text) => string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);

    /// <summary>Goes to a friend's session through Steam, as their invite would.</summary>
    private void OnSteamJoinAsked(ulong lobbyId) => OnSteamJoinAsked(lobbyId, 0);

    private void OnSteamHostFound(ulong hostId, string hostVersion)
    {
        // The join was given up before its lobby answered (WalkThrough).
        if (!walkingThrough)
        {
            Note("HostFound", "after the join was given up");
            lobby.Close();
            return;
        }

        walkingThrough = false;
        if (!MayJoin(settings.ProtocolVersion, hostVersion ?? string.Empty, 0, 1, out string reason))
        {
            LastProblem = reason;
            GameMessages.Post(reason, MessageKind.Warning);
            lobby.Close();
            return;
        }

        if (!JoinSteam(hostId, out string problem))
        {
            LastProblem = problem;
            GameMessages.Post(problem, MessageKind.Warning);
            lobby.Close();
        }
    }

    // Leaves the lobby and drops its Steam callbacks while Steam still runs (whichever of us goes first).
    private void DropLobby()
    {
        if (lobby == null)
        {
            return;
        }

        if (steam != null && steam.IsReady)
        {
            lobby.Dispose();
        }

        lobby = null;
    }

    private void OnSteamFailed(string problem)
    {
        // A lobby that couldn't be entered ends the walk through to it.
        walkingThrough = false;
        LastProblem = problem;
        GameMessages.Post(problem, MessageKind.Warning);
    }

    private bool JoinSteam(ulong hostId, out string problem)
    {
        if (!Prepare(out problem))
        {
            return false;
        }

        if (!SteamReady)
        {
            problem = "Steam isn't running.";
            return false;
        }

#if STEAM_ON
        ((Netcode.Transports.SteamNetworkingSocketsTransport)steamTransport).ConnectToSteamID = hostId;
#endif
        Use(true);
        return StartClient("Couldn't reach your friend through Steam.", out problem);
    }

    // ---- Netcode

    private bool StartClient(string failure, out string problem)
    {
        // The version, and who this is (their journey's id): the host knows whose things are whose from the first moment, with no
        // message of its own that could arrive before the connection (tenth round: a horse's hello was dropped that way).
        string journey = GameSession.Playtest != null ? GameSession.Playtest.Id ?? "" : "";
        network.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(settings.ProtocolVersion + "\n" + journey);
        if (!network.StartClient())
        {
            problem = failure;
            return false;
        }

        problem = string.Empty;
        // Every part listens from the start, so nothing the host sends on connecting is missed.
        BeginParts();
        SetState(CoopState.Joining);
        return true;
    }

    private void Use(bool viaSteam)
    {
        ViaSteam = viaSteam;
        network.NetworkConfig.NetworkTransport = viaSteam ? steamTransport : directTransport;
    }

    private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        // The host's own connection is always let in.
        if (request.ClientNetworkId == NetworkManager.ServerClientId)
        {
            response.Approved = true;
            response.CreatePlayerObject = true;
            return;
        }

        string payload = request.Payload != null ? Encoding.UTF8.GetString(request.Payload) : string.Empty;
        int split = payload.IndexOf('\n');
        string theirs = split >= 0 ? payload.Substring(0, split) : payload;
        response.Approved = MayJoin(theirs, settings.ProtocolVersion, network.ConnectedClientsIds.Count, settings.MaxPlayers, out string reason);
        if (response.Approved)
        {
            journeys[request.ClientNetworkId] = split >= 0 ? payload.Substring(split + 1) : "";
        }
        else
        {
            // Theirs and ours: a version apart is the usual cause, and the log is where a tester's report shows it.
            Note("Refused", $"{reason} (theirs {theirs}, ours {settings.ProtocolVersion})");
        }

        response.CreatePlayerObject = response.Approved;
        response.Reason = reason;
    }

    private bool Prepare(out string problem)
    {
        problem = string.Empty;
        LastProblem = string.Empty;
        if (IsActive)
        {
            problem = "Already in a session.";
            return false;
        }

        if (GameSession.ActiveRaid != null)
        {
            problem = "Finish your raid first.";
            return false;
        }

        // The prologue is a story walked alone, before there is a Haven to show friends.
        if (PrologueDirector.Current != null)
        {
            problem = "Reach your Haven first: the way there is walked alone.";
            return false;
        }

        if (settings.PlayerPrefab == null)
        {
            problem = "Multiplayer Settings has no Network Player prefab.";
            return false;
        }

        if (network != null && network.ShutdownInProgress)
        {
            problem = "The last session is still closing. Try again in a moment.";
            return false;
        }

        if (network == null)
        {
            CreateNetwork();
        }

        return true;
    }

    // Built inactive so Netcode's Awake finds its configuration in place. Both transports live on it; each session uses one.
    private void CreateNetwork()
    {
        var holder = new GameObject("Coop Network");
        holder.SetActive(false);
        DontDestroyOnLoad(holder);
        directTransport = holder.AddComponent<UnityTransport>();
#if STEAM_ON
        if (steam != null && steam.IsReady)
        {
            steamTransport = holder.AddComponent<Netcode.Transports.SteamNetworkingSocketsTransport>();
        }
#endif
        network = holder.AddComponent<NetworkManager>();
        network.NetworkConfig = new NetworkConfig
        {
            NetworkTransport = directTransport,
            PlayerPrefab = settings.PlayerPrefab.gameObject,
            EnableSceneManagement = false,
            ConnectionApproval = true,
            TickRate = 30,
        };
        network.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = settings.PlayerPrefab.gameObject });
        network.RunInBackground = true;
        holder.SetActive(true);
        network.OnClientConnectedCallback += OnClientConnected;
        network.OnClientDisconnectCallback += OnClientDisconnected;
        network.OnTransportFailure += OnTransportFailure;
    }

    private void OnClientConnected(ulong clientId)
    {
        if (state == CoopState.Joining && clientId == network.LocalClientId)
        {
            SetState(CoopState.Joined);
            link?.Flush();
            GameMessages.Post("Through. Your friend's Haven is on its way...", MessageKind.Info);
            haven.AskForHaven();
        }
    }

    private void OnVisitFailed(string problem)
    {
        LastProblem = problem;
        GameMessages.Post(problem, MessageKind.Warning);
        Leave(false);
    }

    private void OnClientDisconnected(ulong clientId)
    {
        // A friend left the host's session: every part lets go of what was theirs.
        if (network != null && network.IsServer && clientId != network.LocalClientId)
        {
            foreach (ICoopPart part in parts)
            {
                part.FriendLeft(clientId);
            }

            // What was theirs in this Haven went home with them: let go of here, loaded or kept (FriendBelongings).
            FriendBelongings.LetGo(PlayerIdOf(clientId));
            journeys.Remove(clientId);
            return;
        }

        // Only our own connection ending ends our session (the host sees friends leave through their avatars).
        if (network == null || network.IsServer || (clientId != network.LocalClientId && state != CoopState.Joining))
        {
            return;
        }

        string reason = network.DisconnectReason;
        LastProblem = !string.IsNullOrEmpty(reason) ? reason : state == CoopState.Joining ? "Couldn't reach the host." : "The host closed the session.";
        GameMessages.Post(LastProblem, MessageKind.Warning);
        network.Shutdown();
        lobby?.Close();
        SetState(CoopState.Offline);
        haven.EndVisit(true);
    }

    private void OnTransportFailure()
    {
        LastProblem = "The connection failed.";
        GameMessages.Post(LastProblem, MessageKind.Warning);
        lobby?.Close();
        SetState(CoopState.Offline);
        haven.EndVisit(true);
    }

    private void OnFriendArrived(NetworkPlayerAvatar friend)
    {
        GameMessages.Post($"{friend.DisplayName} is here.");
        Note("FriendArrived", UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    }

    private void OnFriendLeft(NetworkPlayerAvatar friend)
    {
        GameMessages.Post($"{friend.DisplayName} left.");
        Note("FriendLeft", UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    }

    private void SetState(CoopState next)
    {
        if (state == next)
        {
            return;
        }

        state = next;
        if (state == CoopState.Offline)
        {
            EndParts();
        }

        // Online, the Escape menu still opens but the world keeps running.
        GamePause.FreezesTime = state == CoopState.Offline;
        Note(state.ToString(), state == CoopState.Offline ? LastProblem ?? "" : "");
        StateChanged?.Invoke(state);
    }

    // A row in the playtest log for each turn of a session (third co-op pass, 2026-11-29: none of the testers' logs said anything about
    // co-op, so a session that went wrong couldn't be read back). Counts and reasons only, never a friend's name: the logs are sent in.
    private void Note(string what, string detail) =>
        PlaytestLogger.Note("Coop", what, network != null && network.IsServer ? network.ConnectedClientsIds.Count : 0, detail);

    private void OnDestroy()
    {
        NetworkPlayerAvatar.FriendArrived -= OnFriendArrived;
        NetworkPlayerAvatar.FriendLeft -= OnFriendLeft;
        EndParts();
        foreach (ICoopPart part in parts)
        {
            (part as IDisposable)?.Dispose();
        }

        DropLobby();
        if (Current == this)
        {
            Current = null;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

#if UNITY_EDITOR
    // Multiplayer Play Mode: additional Editor instances never touch the real saves, and start by their tag.
    private void PrepareTestInstance()
    {
        if (!Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor)
        {
            SaveGameService.Storage = new SaveStorage(Path.Combine(Application.temporaryCachePath, "Coop Test Instance"));
            Application.runInBackground = true;
        }

        foreach (string tag in Unity.Multiplayer.PlayMode.CurrentPlayer.Tags)
        {
            if (tag == HostTag || tag == GuestTag)
            {
                autoStart = tag;
            }
        }
    }
#endif
}
