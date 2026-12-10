using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Field kits on a raid together (the user, 2026-12-10, answer 24): a kit a player sets down (<see cref="FieldKits.SetHere"/>) is set
/// down in every friend's game in the same place too (<c>SafeHaven.KitSet</c>, passed on by the host, as pings are). Each game has its
/// own: a friend sees the camp and heals in it (FieldCamp heals that game's player), and may leave by the shard's way home, each on their
/// own game (their own RaidDirector ends their own raid; loot stays personal). The host's copy of a friend's camp is what keeps the host's
/// creatures out (FieldCamp.Shelters), and its copy of a friend's way home is the host's to use as well. The host keeps what was set down
/// on the run, so a friend arriving in the place later hears of it, a camp with its time already burnt (as CoopDrops does for drops).
/// Plain C#: <see cref="CoopSession"/> ticks it and owns the connection.
/// </summary>
public sealed class CoopKits : ICoopPart
{
    private const string KitSetMessage = "SafeHaven.KitSet";

    // The host's record of the kits set down on the run, by their id: told to a friend newly in their place. Only while a raid runs.
    private readonly Dictionary<string, KitSetMessageData> known = new Dictionary<string, KitSetMessageData>();
    private readonly Dictionary<ulong, FixedString128Bytes> friendPlaces = new Dictionary<ulong, FixedString128Bytes>();
    // Kits made in this game's scene (set down here or heard of), by id: each is made once, however often it is told.
    private readonly HashSet<string> made = new HashSet<string>();
    private UnityEngine.SceneManagement.Scene scene;
    private CoopLink link;
    private ContentDatabase content;

    public void Begin(CoopLink session)
    {
        link = session;
        content = ContentDatabase.Current;
        known.Clear();
        friendPlaces.Clear();
        made.Clear();
        link.On(KitSetMessage, OnKitSet);
        FieldKits.SetHere += OnSetHere;
    }

    public void Tick()
    {
        if (link == null || !link.IsHost)
        {
            return;
        }

        if (GameSession.ActiveRaid == null)
        {
            if (known.Count > 0 || friendPlaces.Count > 0)
            {
                known.Clear();
                friendPlaces.Clear();
            }

            return;
        }

        // A friend newly in a place hears of every kit standing there.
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
            foreach (KitSetMessageData set in known.Values)
            {
                if (set.Place.Equals(place) && FieldKits.StillStands(Find(set.Item), Age(set)))
                {
                    Send(set, link.Only(friend.OwnerClientId));
                }
            }
        }
    }

    public void FriendLeft(ulong clientId)
    {
        friendPlaces.Remove(clientId);
    }

    public void End()
    {
        FieldKits.SetHere -= OnSetHere;
        link = null;
        known.Clear();
        friendPlaces.Clear();
        made.Clear();
    }

    // This player set a kit down: the others in the same place get it too.
    private void OnSetHere(ItemDefinition kit, Vector3 at, Quaternion facing)
    {
        if (link == null || link.Network == null || kit == null || GameSession.ActiveRaid == null)
        {
            return;
        }

        var set = new KitSetMessageData
        {
            Place = CoopPlace.Key,
            Id = Guid.NewGuid().ToString("N"),
            Item = kit.Id,
            Who = GameSession.Appearance != null ? GameSession.Appearance.DisplayName : CharacterAppearance.DefaultName,
            At = at,
            Facing = facing,
            SetAt = link.Now,
        };

        KeepToThisScene();
        made.Add(set.Id);
        Remember(set);
        Send(set, link.IsHost ? link.Guests() : link.Only(NetworkManager.ServerClientId));
    }

    private void OnKitSet(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out KitSetMessageData set);
        if (link == null)
        {
            return;
        }

        // The host passes a guest's on to the others, and keeps it for those who come later.
        if (link.IsHost)
        {
            Remember(set);
            Send(set, link.Guests(sender));
        }

        Make(set);
    }

    // A friend's kit, made in this game when this player stands in the same place.
    private void Make(KitSetMessageData set)
    {
        KeepToThisScene();
        if (!set.Place.Equals(CoopPlace.Key) || string.IsNullOrEmpty(set.Id) || made.Contains(set.Id))
        {
            return;
        }

        ItemDefinition kit = Find(set.Item);
        // The same rules as setting it down here: a way home never on a boss's ground.
        if (kit == null || FieldKits.RefusalHere(kit) != null)
        {
            return;
        }

        made.Add(set.Id);
        if (FieldKits.Make(kit, set.At, set.Facing, Age(set)) != null)
        {
            GameMessages.Post($"{set.Who} set down the {kit.DisplayName}.", MessageKind.Info);
        }
    }

    private ItemDefinition Find(string id) => content != null && !string.IsNullOrEmpty(id) ? content.FindItem(id) : null;

    // Seconds since it was set down, on the session's shared clock.
    private float Age(KitSetMessageData set) => link != null ? Mathf.Max(0f, (float)(link.Now - set.SetAt)) : 0f;

    private void Remember(KitSetMessageData set)
    {
        if (link != null && link.IsHost && !string.IsNullOrEmpty(set.Id))
        {
            known[set.Id] = set;
        }
    }

    // Kits belong to one raid: a new scene starts the list again.
    private void KeepToThisScene()
    {
        UnityEngine.SceneManagement.Scene now = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (now != scene)
        {
            scene = now;
            made.Clear();
        }
    }

    private void Send(KitSetMessageData set, IReadOnlyList<ulong> to)
    {
        if (to == null || to.Count == 0)
        {
            return;
        }

        using FastBufferWriter writer = CoopLink.Writer(512, 4096);
        writer.WriteNetworkSerializable(set);
        link.Send(KitSetMessage, to, writer);
    }
}

/// <summary>
/// <c>KitSet</c>: where (CoopPlace.Key), this setting-down's own id (so each game makes it once), which kit (by item id), who set it
/// down, where and facing, and when on the session's clock (a friend arriving later gets a camp that has burnt that long).
/// </summary>
public struct KitSetMessageData : INetworkSerializable
{
    public FixedString128Bytes Place;
    public string Id;
    public string Item;
    public string Who;
    public Vector3 At;
    public Quaternion Facing;
    public double SetAt;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Place);
        serializer.SerializeValue(ref Id);
        serializer.SerializeValue(ref Item);
        serializer.SerializeValue(ref Who);
        serializer.SerializeValue(ref At);
        serializer.SerializeValue(ref Facing);
        serializer.SerializeValue(ref SetAt);
    }
}
