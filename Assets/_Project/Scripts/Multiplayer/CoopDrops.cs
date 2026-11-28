using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Handing things over on a raid together: what a player drops (<see cref="DroppedItem.DroppedByPlayer"/>) lies on the
/// ground in every friend's game on the same run too (<c>SafeHaven.Drop</c>). Whoever picks it up first gets it: a pickup
/// asks the host (<c>DropClaim</c>), the host lets one player at a time take it (<c>DropGranted</c>/<c>DropDenied</c>), and
/// what is left (or that it is gone) goes to everyone (<c>DropResult</c>, <c>DropUpdate</c>). So nothing is taken twice.
/// Raid loot itself stays personal. Plain C#: <see cref="CoopSession"/> owns the connection.
/// </summary>
public sealed class CoopDrops : ICoopPart, IDisposable
{
    private const string DropMessage = "SafeHaven.Drop";
    private const string ClaimMessage = "SafeHaven.DropClaim";
    private const string GrantedMessage = "SafeHaven.DropGranted";
    private const string DeniedMessage = "SafeHaven.DropDenied";
    private const string ResultMessage = "SafeHaven.DropResult";
    private const string UpdateMessage = "SafeHaven.DropUpdate";

    private readonly Dictionary<string, DroppedItem> drops = new Dictionary<string, DroppedItem>();
    private readonly Dictionary<string, ulong> claimedBy = new Dictionary<string, ulong>();
    // Drops picked up to the last item: a late claim for one is never granted.
    private readonly HashSet<string> gone = new HashSet<string>();
    // The host's record of every shared drop on the run, wherever it lies (tenth round): a friend arriving in a place later, or still
    // loading as it fell, is told of what lies there, as CreatureHost tells of creatures. Only while a raid runs.
    private readonly Dictionary<string, SharedDropMessage> known = new Dictionary<string, SharedDropMessage>();
    private readonly Dictionary<ulong, FixedString128Bytes> friendPlaces = new Dictionary<ulong, FixedString128Bytes>();
    private CoopLink link;

    private NetworkManager network => link?.Network;
    private UnityEngine.SceneManagement.Scene scene;

    /// <summary>The session's, while one runs.</summary>
    public static CoopDrops Current { get; private set; }

    public CoopDrops()
    {
        DroppedItem.DroppedByPlayer += OnDroppedHere;
    }

    public void Dispose()
    {
        DroppedItem.DroppedByPlayer -= OnDroppedHere;
        if (Current == this)
        {
            Current = null;
        }
    }

    public void Begin(CoopLink session)
    {
        link = session;
        Current = this;
        Clear();
        link.On(DropMessage, OnDrop);
        link.On(UpdateMessage, OnUpdate);
        if (link.IsHost)
        {
            link.On(ClaimMessage, OnClaim);
            link.On(ResultMessage, OnResult);
        }
        else
        {
            link.On(GrantedMessage, OnGranted);
            link.On(DeniedMessage, (sender, _) => GameMessages.Post("Someone else is picking that up.", MessageKind.Warning));
        }
    }

    public void Tick()
    {
        if (link == null || !link.IsHost)
        {
            return;
        }

        if (GameSession.ActiveRaid == null)
        {
            known.Clear();
            friendPlaces.Clear();
            return;
        }

        // A friend newly in a place hears of every drop lying there.
        foreach (NetworkPlayerAvatar friend in NetworkPlayerAvatar.All)
        {
            if (friend == null || friend.IsOwner || friend.Look.Place.Length == 0)
            {
                continue;
            }

            FixedString128Bytes place = friend.Look.Place;
            if (friendPlaces.TryGetValue(friend.OwnerClientId, out FixedString128Bytes was) && was.Equals(place))
            {
                continue;
            }

            friendPlaces[friend.OwnerClientId] = place;
            foreach (SharedDropMessage drop in known.Values)
            {
                if (drop.Place.Equals(place))
                {
                    SendDrop(drop.Id, drop.State, drop.At, drop.Facing, drop.Place, link.Only(friend.OwnerClientId));
                }
            }
        }
    }

    // The host's record of a drop: kept, updated with what is left, forgotten when it is all taken.
    private void Remember(string id, string state, Vector3 at, Quaternion facing, FixedString128Bytes place)
    {
        if (link != null && link.IsHost && !string.IsNullOrEmpty(id))
        {
            known[id] = new SharedDropMessage { Place = place, Id = id, State = state, At = at, Facing = facing };
        }
    }

    private void RememberLeft(string id, string left)
    {
        if (!known.TryGetValue(id, out SharedDropMessage drop))
        {
            return;
        }

        if (string.IsNullOrEmpty(left))
        {
            known.Remove(id);
        }
        else
        {
            drop.State = left;
            known[id] = drop;
        }
    }

    public void FriendLeft(ulong clientId)
    {
        Forget(clientId);
        friendPlaces.Remove(clientId);
    }

    public void End()
    {
        link = null;
        if (Current == this)
        {
            Current = null;
        }

        Clear();
        known.Clear();
        friendPlaces.Clear();
    }

    /// <summary>A friend left: what they were picking up is free again.</summary>
    public void Forget(ulong clientId)
    {
        var freed = new List<string>();
        foreach (KeyValuePair<string, ulong> pair in claimedBy)
        {
            if (pair.Value == clientId)
            {
                freed.Add(pair.Key);
            }
        }

        foreach (string id in freed)
        {
            claimedBy.Remove(id);
        }
    }

    // Drops belong to one raid: a new scene starts the list again.
    private void KeepToThisScene()
    {
        UnityEngine.SceneManagement.Scene now = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (now != scene)
        {
            scene = now;
            Clear();
        }
    }

    private void Clear()
    {
        drops.Clear();
        claimedBy.Clear();
        gone.Clear();
    }

    /// <summary>
    /// A player here picks up a shared drop: true when the pickup now waits for the host's word (it happens on
    /// <c>DropGranted</c>), false when it isn't shared and is picked up as usual.
    /// </summary>
    public bool Claim(DroppedItem item, GameObject user)
    {
        KeepToThisScene();
        if (network == null || item == null || string.IsNullOrEmpty(item.ShareId) || !drops.ContainsKey(item.ShareId))
        {
            return false;
        }

        if (network.IsServer)
        {
            if (claimedBy.ContainsKey(item.ShareId))
            {
                GameMessages.Post("Someone else is picking that up.", MessageKind.Warning);
                return true;
            }

            item.PickUp(user);
            Settle(item.ShareId, NetworkManager.ServerClientId);
            return true;
        }

        using var writer = new FastBufferWriter(128, Allocator.Temp);
        writer.WriteNetworkSerializable(new DropIdMessage { Id = item.ShareId });
        link.Send(ClaimMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
        return true;
    }

    // ---- Dropping

    private void OnDroppedHere(DroppedItem item)
    {
        if (network == null || item == null || GameSession.ActiveRaid == null || (!network.IsServer && !network.IsConnectedClient))
        {
            return;
        }

        KeepToThisScene();
        item.ShareId = Guid.NewGuid().ToString("N");
        drops[item.ShareId] = item;
        Remember(item.ShareId, ((ISaveable)item).CaptureState(), item.transform.position, item.transform.rotation, CoopPlace.Key);
        SendDrop(item.ShareId, ((ISaveable)item).CaptureState(), item.transform.position, item.transform.rotation, CoopPlace.Key,
            link.IsHost ? link.Guests() : link.Only(NetworkManager.ServerClientId));
    }

    private void SendDrop(string id, string state, Vector3 at, Quaternion facing, FixedString128Bytes place, IReadOnlyList<ulong> to)
    {
        if (to.Count == 0)
        {
            return;
        }

        using var writer = new FastBufferWriter(1024, Allocator.Temp, 64 * 1024);
        writer.WriteNetworkSerializable(new SharedDropMessage { Place = place, Id = id, State = state, At = at, Facing = facing });
        link.Send(DropMessage, to, writer, NetworkDelivery.ReliableFragmentedSequenced);
    }

    private void OnDrop(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out SharedDropMessage drop);
        if (network.IsServer)
        {
            Remember(drop.Id, drop.State, drop.At, drop.Facing, drop.Place);
            SendDrop(drop.Id, drop.State, drop.At, drop.Facing, drop.Place, link.Guests(sender));
        }

        KeepToThisScene();
        if (!drop.Place.Equals(CoopPlace.Key) || drops.ContainsKey(drop.Id))
        {
            return;
        }

        DroppedItem item = DroppedItem.PlaceAt(drop.State, drop.At, drop.Facing);
        if (item != null)
        {
            item.ShareId = drop.Id;
            drops[drop.Id] = item;
        }
    }

    // ---- Picking up (the host decides who)

    private void OnClaim(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out DropIdMessage claim);
        string id = claim.Id;
        KeepToThisScene();
        // A drop the host doesn't know lies where the host isn't (it left the raid first, or never came that way): the first claim
        // takes it. Denied, as before, it could never be picked up.
        bool known = drops.TryGetValue(id, out DroppedItem item);
        bool free = !claimedBy.ContainsKey(id) && !gone.Contains(id) && (!known || item != null);
        using var writer = new FastBufferWriter(128, Allocator.Temp);
        writer.WriteNetworkSerializable(new DropIdMessage { Id = id });
        if (free)
        {
            claimedBy[id] = sender;
        }

        link.Send(free ? GrantedMessage : DeniedMessage, sender, writer, NetworkDelivery.ReliableFragmentedSequenced);
    }

    private void OnGranted(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out DropIdMessage granted);
        string id = granted.Id;
        string left = string.Empty;
        // Granted but no longer here to take (the scene changed, the player gone): declined, so the host only frees the claim. Answered
        // as "all taken" it vanished for everyone (tenth round).
        bool declined = !(drops.TryGetValue(id, out DroppedItem item) && item != null && Player.Current != null);
        if (!declined)
        {
            item.PickUp(Player.Current.gameObject);
            left = item != null && !item.Stack.IsEmpty ? ((ISaveable)item).CaptureState() : string.Empty;
        }

        using var writer = new FastBufferWriter(1024, Allocator.Temp, 64 * 1024);
        writer.WriteNetworkSerializable(new DropLeftMessage { Id = id, Left = left, Declined = declined });
        link.Send(ResultMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
    }

    private void OnResult(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out DropLeftMessage result);
        string id = result.Id;
        string left = result.Left;
        if (!claimedBy.TryGetValue(id, out ulong claimer) || claimer != sender)
        {
            return;
        }

        if (result.Declined)
        {
            claimedBy.Remove(id);
            return;
        }

        RememberLeft(id, left);

        if (drops.TryGetValue(id, out DroppedItem item))
        {
            Apply(item, id, left);
        }

        if (string.IsNullOrEmpty(left))
        {
            gone.Add(id);
        }

        claimedBy.Remove(id);
        Broadcast(id, left, sender);
    }

    // The host picked up a shared drop itself: everyone hears what is left.
    private void Settle(string id, ulong except)
    {
        string left = drops.TryGetValue(id, out DroppedItem item) && item != null && !item.Stack.IsEmpty ? ((ISaveable)item).CaptureState() : string.Empty;
        RememberLeft(id, left);
        if (string.IsNullOrEmpty(left))
        {
            drops.Remove(id);
            gone.Add(id);
        }

        Broadcast(id, left, except);
    }

    private void Broadcast(string id, string left, ulong except)
    {
        IReadOnlyList<ulong> to = link.Guests(except);
        if (to.Count == 0)
        {
            return;
        }

        using var writer = new FastBufferWriter(1024, Allocator.Temp, 64 * 1024);
        writer.WriteNetworkSerializable(new DropLeftMessage { Id = id, Left = left });
        link.Send(UpdateMessage, to, writer, NetworkDelivery.ReliableFragmentedSequenced);
    }

    private void OnUpdate(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out DropLeftMessage update);
        if (drops.TryGetValue(update.Id, out DroppedItem item))
        {
            Apply(item, update.Id, update.Left);
        }
    }

    // What is left of a drop here: the rest of the stack, or nothing (it goes).
    private void Apply(DroppedItem item, string id, string left)
    {
        if (string.IsNullOrEmpty(left))
        {
            drops.Remove(id);
            if (item != null)
            {
                item.Vanish();
            }

            return;
        }

        if (item != null)
        {
            ((ISaveable)item).RestoreState(left);
        }
    }

    // Entering Play doesn't reload scripts in this project: statics carry over from the last session unless cleared.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Current = null;
    }

    // A drop: where (CoopPlace.Key), its share id, its saved state, and how it lies.
    private struct SharedDropMessage : INetworkSerializable
    {
        public FixedString128Bytes Place;
        public string Id;
        public string State;
        public Vector3 At;
        public Quaternion Facing;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Place);
            serializer.SerializeValue(ref Id);
            serializer.SerializeValue(ref State);
            serializer.SerializeValue(ref At);
            serializer.SerializeValue(ref Facing);
        }
    }

    // A drop by its share id: a claim, and the host's yes (DropGranted) or no (DropDenied).
    private struct DropIdMessage : INetworkSerializable
    {
        public string Id;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter => serializer.SerializeValue(ref Id);
    }

    // What is left of a drop after a pickup (its saved state, or empty when it is gone): DropResult, DropUpdate.
    private struct DropLeftMessage : INetworkSerializable
    {
        public string Id;
        public string Left;
        /// <summary>The grant couldn't be used (the claimer no longer there): the drop stays, only the claim is freed.</summary>
        public bool Declined;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Id);
            serializer.SerializeValue(ref Left);
            serializer.SerializeValue(ref Declined);
        }
    }
}
