using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One per player in a co-op session (the Network Player prefab, spawned by Netcode for each connection). On its owner's
/// machine it watches the local <see cref="Player"/> and tells the others how they look (<see cref="PlayerLookState"/>,
/// a network variable), where they are and what they are doing (<see cref="PoseSnapshot"/>s, a few each second,
/// unreliable) and their fishing line when one is out (<see cref="FishingLineState"/>, a network variable, so friends see
/// the float: <see cref="RemoteFishing"/>), and the companion they brought on a raid (<see cref="CompanionLookState"/>, with
/// its own poses beside theirs; drawn by <see cref="RemoteCompanion"/>, which a friend can help up). Everywhere else it draws them as a <see cref="RemotePlayerBody"/>, a little in the past so movement is
/// smooth, and only while they are in the same place as you.
/// <para>
/// The player you control stays the ordinary single-player <see cref="Player"/>, run entirely on your machine: co-op adds
/// friends beside it rather than changing it. Lives across scene changes (Netcode's scene management is off; each game
/// changes scene on its own).
/// </para>
/// </summary>
[DisallowMultipleComponent]
public sealed class NetworkPlayerAvatar : NetworkBehaviour
{
    private const float LookCheckInterval = 0.5f;
    private static readonly List<NetworkPlayerAvatar> all = new List<NetworkPlayerAvatar>();

    private readonly NetworkVariable<PlayerLookState> look =
        new NetworkVariable<PlayerLookState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    private readonly NetworkVariable<FishingLineState> fishing =
        new NetworkVariable<FishingLineState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    private readonly NetworkVariable<CompanionLookState> companionLook =
        new NetworkVariable<CompanionLookState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    private readonly PoseBuffer poses = new PoseBuffer();
    private readonly PoseBuffer companionPoses = new PoseBuffer();
    private MultiplayerSettings settings;
    private RemotePlayerBody body;
    private FriendRevive revive;
    private FriendHitbox hitbox;
    private int shownState = -1;
    private AnimatorMirror ownMirror;
    private Animator ownAnimator;
    private PoseSnapshot outgoing;
    private float nextPose;
    private float nextLookCheck;
    private bool announced;
    private RemoteFishing remoteFishing;
    private RemoteCompanion remoteCompanion;
    // The owner's own companion on a raid, and the mirror of its animation.
    private Companion ownCompanion;
    private AnimatorMirror companionMirror;
    private PoseSnapshot companionOutgoing;
    private const float LonelyPoseInterval = 1f;
    private float nextLonelyPose;
    // The owner's last cast, and the server time it left the rod (worked out once per cast, so clock drift doesn't resend it).
    private float castLandsAt = float.NaN;
    private double castAt;

    /// <summary>Every player in the session, you included.</summary>
    public static IReadOnlyList<NetworkPlayerAvatar> All => all;

    /// <summary>
    /// Whether a friend counts: <see cref="FriendState.Here"/> only shares your place; the others are also drawn here, and
    /// <see cref="FriendState.Alive"/> has health left, <see cref="FriendState.UpOrWaiting"/> stands or is down waiting for help,
    /// <see cref="FriendState.Up"/> is neither down nor out.
    /// </summary>
    public bool Is(FriendState state)
    {
        if (look.Value.Place.Length == 0 || !look.Value.Place.Equals(CoopPlace.Key))
        {
            return false;
        }

        PlayerLookState shown = look.Value;
        switch (state)
        {
            case FriendState.Here: return true;
            case FriendState.Shown: return IsVisible;
            case FriendState.Alive: return IsVisible && shown.Health > 0;
            case FriendState.UpOrWaiting: return IsVisible && (shown.Health > 0 || shown.Downed);
            default: return IsVisible && !shown.Downed && shown.Health > 0;
        }
    }

    /// <summary>
    /// The friends in your place who are <paramref name="state"/>, into <paramref name="into"/> (cleared first; null to only count).
    /// The one question "a friend here, and how" asks (tenth round: seven copies of it disagreed on downed, drawn and dead).
    /// </summary>
    public static int Friends(FriendState state, List<NetworkPlayerAvatar> into = null)
    {
        into?.Clear();
        int count = 0;
        foreach (NetworkPlayerAvatar avatar in all)
        {
            // Friends: everyone but you.
            if (avatar != null && !avatar.IsOwner && avatar.Is(state))
            {
                count++;
                into?.Add(avatar);
            }
        }

        return count;
    }

    /// <summary>One player's avatar (yours too, when asked for) if it is <paramref name="state"/> in your place, else null.</summary>
    public static NetworkPlayerAvatar Friend(ulong clientId, FriendState state)
    {
        foreach (NetworkPlayerAvatar avatar in all)
        {
            if (avatar != null && avatar.OwnerClientId == clientId && avatar.Is(state))
            {
                return avatar;
            }
        }

        return null;
    }

    /// <summary>The name a player goes by in the session, or "A friend" before their avatar has arrived.</summary>
    public static string NameOf(ulong clientId)
    {
        foreach (NetworkPlayerAvatar avatar in all)
        {
            if (avatar != null && avatar.OwnerClientId == clientId && !string.IsNullOrEmpty(avatar.DisplayName))
            {
                return avatar.DisplayName;
            }
        }

        return "A friend";
    }

    /// <summary>Raised when a friend arrives or leaves (with their name), for messages and lists.</summary>
    public static event Action<NetworkPlayerAvatar> FriendArrived;
    public static event Action<NetworkPlayerAvatar> FriendLeft;

    public PlayerLookState Look => look.Value;
    public string DisplayName => look.Value.DisplayName;
    /// <summary>True when a friend is in the same place as you and drawn there.</summary>
    public bool IsVisible => body != null && body.gameObject.activeSelf;
    public RemotePlayerBody Body => body;

    public override void OnNetworkSpawn()
    {
        settings = MultiplayerSettings.Current;
        DontDestroyOnLoad(gameObject);
        all.Add(this);
        name = IsOwner ? "Network Player (you)" : $"Network Player {OwnerClientId}";
        if (IsOwner)
        {
            PublishLook();
            return;
        }

        look.OnValueChanged += OnLookChanged;
        if (look.Value.Name.Length > 0)
        {
            Announce();
        }
    }

    public override void OnNetworkDespawn()
    {
        FollowOwnPlayer(null);
        all.Remove(this);
        look.OnValueChanged -= OnLookChanged;
        if (!IsOwner && announced)
        {
            FriendLeft?.Invoke(this);
        }

        poses.Clear();
        companionPoses.Clear();
        remoteFishing?.Destroy();
        remoteFishing = null;
        remoteCompanion?.Destroy();
        remoteCompanion = null;
        if (body != null)
        {
            Destroy(body.gameObject);
            body = null;
        }
    }

    private void Update()
    {
        if (!IsSpawned)
        {
            return;
        }

        if (IsOwner)
        {
            UpdateOwn();
        }
        else
        {
            UpdateFriend();
        }
    }

    // ---- On the owner's machine: tell the others.

    private void UpdateOwn()
    {
        Player player = Player.Current;
        FollowOwnPlayer(player);
        // Going down (or getting up) is told at once: friends need the "Help up" straight away.
        // Going down (or getting up) and starting or stopping to sneak are told at once; the rest twice a second.
        if (Time.unscaledTime >= nextLookCheck || look.Value.Downed != CoopDowned.IsDown
            || Mathf.Abs(look.Value.Visibility - PlayerLookState.VisibilityByte(Player.Current)) > 40
            // Mistborn's mist wrapping them or lifting (a visibility of nothing) is told at once too.
            || (look.Value.Visibility == 0) != (PlayerLookState.VisibilityByte(Player.Current) == 0)
            || look.Value.Drawing != PlayerLookState.DrawingOf(Player.Current))
        {
            nextLookCheck = Time.unscaledTime + LookCheckInterval;
            PublishLook();
        }

        PublishFishing();
        PublishCompanion();
        if (player == null || Time.unscaledTime < nextPose)
        {
            return;
        }

        // On the beat, not a beat after the frame that sent: waiting a whole interval from a late frame sent 15 a second, not 20.
        nextPose += settings.PoseInterval;
        if (nextPose <= Time.unscaledTime)
        {
            nextPose = Time.unscaledTime + settings.PoseInterval; // after a hitch: from now, not a burst to catch up
        }
        // Nobody shares this place (friends elsewhere, or none drawn here yet): nobody draws these poses, so one a second keeps the
        // others' buffers fresh for an arrival, not twenty (tenth round: about 245 bytes a pose, to every player, all the time).
        if (Friends(FriendState.Here) == 0)
        {
            if (Time.unscaledTime < nextLonelyPose)
            {
                return;
            }

            nextLonelyPose = Time.unscaledTime + LonelyPoseInterval;
        }

        Animator animator = player.GetComponent<Animator>();
        if (animator != ownAnimator)
        {
            ownAnimator = animator;
            ownMirror = animator != null ? new AnimatorMirror(animator) : null;
        }

        Transform at = player.transform;
        transform.SetPositionAndRotation(at.position, at.rotation);
        outgoing.Time = NetworkManager.ServerTime.Time;
        outgoing.Position = at.position;
        outgoing.Yaw = at.eulerAngles.y;
        ownMirror?.Capture(ref outgoing.Animation);
        PoseRpc(outgoing);
        if (ownCompanion != null && companionLook.Value.IsOut)
        {
            Transform companion = ownCompanion.transform;
            companionOutgoing.Time = outgoing.Time;
            companionOutgoing.Position = companion.position;
            companionOutgoing.Yaw = companion.eulerAngles.y;
            companionMirror?.Capture(ref companionOutgoing.Animation);
            CompanionPoseRpc(companionOutgoing);
        }
    }

    // Who came along and whether they are down, when that changes; where they are goes with the poses.
    private void PublishCompanion()
    {
        Companion companion = RaidDirector.Current != null && RaidDirector.Current.Companions != null ? RaidDirector.Current.Companions.Companion : null;
        if (companion != ownCompanion)
        {
            ownCompanion = companion;
            Animator animator = companion != null ? companion.GetComponentInChildren<Animator>() : null;
            companionMirror = animator != null ? new AnimatorMirror(animator) : null;
        }

        CompanionLookState now = CompanionLookState.Of(companion);
        if (!now.Equals(companionLook.Value))
        {
            companionLook.Value = now;
        }
    }

    [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Unreliable)]
    private void CompanionPoseRpc(PoseSnapshot pose)
    {
        companionPoses.Add(pose);
    }

    // A friend helped this player's companion up in their game: they get up here, where they really are.
    [Rpc(SendTo.Owner)]
    private void HelpCompanionUpRpc()
    {
        if (ownCompanion != null && ownCompanion.IsDowned && !ownCompanion.IsLost)
        {
            ownCompanion.Revive();
        }
    }

    private void PublishLook()
    {
        // In a raid the place is the run, not only its scene: friends see each other only on the same map.
        PlayerLookState now = PlayerLookState.Of(Player.Current, CoopPlace.Here);
        if (!now.Equals(look.Value))
        {
            look.Value = now;
        }
    }

    // Sent when the line goes out, changes phase or reels in a step; nothing while it waits in the water.
    private void PublishFishing()
    {
        PlayerFishing rod = PlayerFishing.Current;
        FishingLineState now = default;
        if (rod != null && rod.LineOut)
        {
            FishingCast cast = rod.LastCast;
            if (cast.LandsAt != castLandsAt)
            {
                castLandsAt = cast.LandsAt;
                castAt = FishingLineState.CastTime(cast.LandsAt, NetworkManager.ServerTime.Time, Time.time);
            }

            now = FishingLineState.Of(rod.State, cast, rod.ReelCatch, castAt);
        }

        if (!now.Equals(fishing.Value))
        {
            fishing.Value = now;
        }
    }

    // ---- Ranged and stealth in co-op (Docs/RangedStealthResearch.md §3.9): the owner's sounds go to the host's creatures, which never heard
    // a friend before; their arrows and bolts are drawn in the others' games (each game still judges its own blows).

    // Sounds under this are left out (a sneaking step), and no more than this many a second go.
    private const float SentNoiseFrom = 3f;
    private const int NoisesPerSecond = 5;
    private Player followed;
    private float noiseWindowAt;
    private int noisesInWindow;

    private void FollowOwnPlayer(Player player)
    {
        if (followed == player)
        {
            return;
        }

        if (followed != null)
        {
            if (followed.Noise != null) followed.Noise.Made -= OnOwnNoise;
            if (followed.TryGetComponent(out PlayerArchery oldBow)) oldBow.Shot -= OnOwnShot;
            if (followed.TryGetComponent(out PlayerCombat oldCombat)) oldCombat.CastLoosed -= OnOwnCast;
        }

        followed = player;
        if (followed != null)
        {
            if (followed.Noise != null) followed.Noise.Made += OnOwnNoise;
            if (followed.TryGetComponent(out PlayerArchery bow)) bow.Shot += OnOwnShot;
            if (followed.TryGetComponent(out PlayerCombat combat)) combat.CastLoosed += OnOwnCast;
        }
    }

    // The world's sounds for the creatures are one-offs (a beacon lit, a wrath's hunt): a quota of their own, so the player's footsteps
    // and swings never use it up.
    private const int WorldNoisesPerSecond = 10;
    private float worldNoiseWindowAt;
    private int worldNoisesInWindow;

    /// <summary>
    /// A sound of the world this player's game made for the creatures (a lit beacon's call, the forest's hunt: CreaturePuppets.Hear),
    /// sent to the host's creatures, heard only in the same place (<see cref="WorldNoiseRpc"/>). Reliably and on a quota of its own: a
    /// one-off that went the player's own sounds' way (unreliable, five a second shared with every step) could be lost, and the call
    /// with it. Not through PlayerNoise, which would fill the player's stealth meter. Only on the owner's avatar, and not the host's.
    /// </summary>
    public void SendNoise(Vector3 position, float radius)
    {
        if (!IsOwner || !IsSpawned || IsServer || radius < SentNoiseFrom)
        {
            return;
        }

        if (Time.unscaledTime >= worldNoiseWindowAt)
        {
            worldNoiseWindowAt = Time.unscaledTime + 1f;
            worldNoisesInWindow = 0;
        }

        if (++worldNoisesInWindow <= WorldNoisesPerSecond)
        {
            WorldNoiseRpc(position, radius);
        }
    }

    private void OnOwnNoise(Vector3 position, float radius)
    {
        if (IsServer || radius < SentNoiseFrom)
        {
            return;
        }

        if (Time.unscaledTime >= noiseWindowAt)
        {
            noiseWindowAt = Time.unscaledTime + 1f;
            noisesInWindow = 0;
        }

        if (++noisesInWindow <= NoisesPerSecond)
        {
            NoiseRpc(position, radius);
        }
    }

    // In the host's game: a friend's sound, heard by the host's creatures if they stand in the same place.
    [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
    private void NoiseRpc(Vector3 position, float radius) => HearFriendsNoise(position, radius);

    // In the host's game: a sound of a friend's world (a beacon's call, a wrath's hunt), sent reliably: the same hearing.
    [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable)]
    private void WorldNoiseRpc(Vector3 position, float radius) => HearFriendsNoise(position, radius);

    private void HearFriendsNoise(Vector3 position, float radius)
    {
        if (!IsOwner && look.Value.Place.Length > 0 && look.Value.Place.Equals(CoopPlace.Key))
        {
            WorldNoise.Emit(position, radius);
        }
    }

    private void OnOwnShot(ArrowShot shot)
    {
        if (shot.Arrow != null)
        {
            ShotRpc(shot.Origin, shot.Velocity, shot.Arrow.Id);
        }
    }

    [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Unreliable)]
    private void ShotRpc(Vector3 origin, Vector3 velocity, FixedString64Bytes arrowId)
    {
        ItemDefinition arrowItem = HereToSee() ? Content()?.FindItem(arrowId.ToString()) : null;
        if (arrowItem == null || arrowItem.Arrow == null || arrowItem.Arrow.Projectile == null)
        {
            return;
        }

        ArrowProjectile flight = PrefabPool.Spawn(arrowItem.Arrow.Projectile, origin, Quaternion.LookRotation(velocity.sqrMagnitude > 1e-4f ? velocity : Vector3.forward));
        flight.Launch(null, null, arrowItem, 0f, velocity, visualOnly: true);
    }

    private void OnOwnCast(AttackDefinition attack, Vector3 from, Vector3 aim)
    {
        if (attack != null)
        {
            CastRpc(from, aim, attack.name);
        }
    }

    // The staff it came from is the one their look says they hold.
    [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Unreliable)]
    private void CastRpc(Vector3 from, Vector3 aim, FixedString64Bytes attackName)
    {
        ItemDefinition item = HereToSee() && look.Value.Held.Length > 0 ? Content()?.FindItem(look.Value.Held.ToString()) : null;
        AttackDefinition attack = item != null && item.Weapon != null ? item.Weapon.FindAttack(attackName.ToString()) : null;
        if (attack == null || attack.CastProjectile == null)
        {
            return;
        }

        var bolt = new MonsterAttack { attack = attack, projectileSpeed = attack.CastSpeed, projectileRadius = attack.CastRadius, maximumRange = attack.CastRange };
        int count = Mathf.Max(1, attack.CastCount);
        for (int i = 0; i < count; i++)
        {
            Vector3 way = Quaternion.Euler(0f, (i - (count - 1) * 0.5f) * attack.CastSpread, 0f) * aim;
            GameObject flight = PrefabPool.Spawn(attack.CastProjectile, from, Quaternion.LookRotation(way.sqrMagnitude > 1e-4f ? way : Vector3.forward));
            if (flight.TryGetComponent(out MonsterProjectile projectile))
            {
                projectile.Initialize(null, bolt, way, null, visual: true);
            }
            else
            {
                PrefabPool.Release(flight);
            }
        }
    }

    // This friend stands where this game's player is, so what they loose can be seen.
    private bool HereToSee() => Is(FriendState.Here);

    [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Unreliable)]
    private void PoseRpc(PoseSnapshot pose)
    {
        poses.Add(pose, NetworkManager.ServerTime.Time);
    }

    // ---- On everyone else's machine: draw them.

    private void UpdateFriend()
    {
        bool here = poses.Count > 0 && look.Value.Place.Length > 0 && look.Value.Place.Equals(CoopPlace.Key);
        if (!here)
        {
            if (body != null && body.gameObject.activeSelf)
            {
                body.gameObject.SetActive(false);
            }

            remoteFishing?.Hide();
            remoteCompanion?.Hide();
            return;
        }

        if (body == null)
        {
            body = RemotePlayerBody.Create(transform, settings);
            body.Dress(look.Value, Content());
            // The host's creatures go for friends too (CoopCreatures sends them the blows).
            if (IsServer)
            {
                hitbox = FriendHitbox.Attach(body.gameObject, OwnerClientId);
            }

            revive = FriendRevive.Create(body.transform, look.Value.DisplayName, OwnerClientId, settings.HelpUpSeconds);
        }
        else if (!body.gameObject.activeSelf)
        {
            body.gameObject.SetActive(true);
        }

        // Down in a shared raid: friends can help them up, and creatures leave them be.
        revive.Show(look.Value.Downed, look.Value.DisplayName);
        bool fallen = look.Value.Health == 0 && GameSession.ActiveRaid != null;
        int state = (look.Value.Downed ? 1 : 0) | (fallen ? 2 : 0);
        if (state != shownState)
        {
            shownState = state;
            body.ShowState(look.Value.DisplayName, look.Value.Downed, fallen);
        }
        if (hitbox != null)
        {
            // Up as FriendState.Up says it, the one answer (tenth round: this read "fallen" only on a raid, so a friend lying dead at home
            // was still struck and hunted while every other part said they were down).
            hitbox.IsDown = !Is(FriendState.Up);
            hitbox.Visibility = look.Value.Visibility / 255f;
            hitbox.IsDrawing = look.Value.Drawing;
        }

        // Wrapped in Mistborn's mist: friends still see a faint shape of them, in the mist.
        MistShroud.Set(body.gameObject, look.Value.Visibility == 0);

        // Their companion's poses go with theirs, stamped alike: drawn at the same moment.
        double renderTime = poses.DrawTime(NetworkManager.ServerTime.Time, settings.InterpolationDelay, settings.PoseInterval, Time.unscaledDeltaTime);
        if (poses.Sample(renderTime, settings.TeleportDistance, out Vector3 position, out float yaw, out AnimatorFrame animation))
        {
            body.Place(position, yaw);
            body.Mirror.Apply(animation, settings.AnimationBlend);
        }

        // In the saddle of a horse drawn here (CoopHorses): on its seat, as their own game sits them, so the two never part.
        Horse mount = CoopHorses.SeatOf(OwnerClientId);
        if (mount != null)
        {
            body.transform.SetPositionAndRotation(mount.Seat.TransformPoint(mount.SeatOffset), mount.Seat.rotation);
        }

        remoteFishing ??= new RemoteFishing(body.transform);
        remoteFishing.Show(fishing.Value, NetworkManager.ServerTime.Time, Time.time, Time.deltaTime);

        remoteCompanion ??= new RemoteCompanion(null, HelpCompanionUpRpc, settings.HelpUpSeconds);
        remoteCompanion.Show(companionLook.Value, Content());
        if (companionLook.Value.IsOut && companionPoses.Sample(renderTime, settings.TeleportDistance, out Vector3 standing, out float facing, out AnimatorFrame moving))
        {
            remoteCompanion.Place(standing, facing, moving, settings.AnimationBlend);
        }
    }

    private void OnLookChanged(PlayerLookState before, PlayerLookState now)
    {
        if (!announced && now.Name.Length > 0)
        {
            Announce();
        }

        if (!before.Place.Equals(now.Place))
        {
            // A new place: what was received before was somewhere else.
            poses.Clear();
            companionPoses.Clear();
        }

        if (body != null && !before.DressesLike(now))
        {
            body.Dress(now, Content());
        }
    }

    private void Announce()
    {
        announced = true;
        FriendArrived?.Invoke(this);
    }

    private static ContentDatabase content;

    private static IContentLookup Content() => content != null ? content : content = ContentDatabase.Current;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        all.Clear();
        FriendArrived = null;
        FriendLeft = null;
    }
}
