using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The hound in co-op (Docs/TamingResearch_2026-12-05.md §5.2): <b>the host's game runs the Haven's hound; friends' games draw it.</b>
/// Only the host's hound is about in a session (a friend's stays in their own Haven, as their horse does): it follows the host at home and
/// on the host's raids, and fights there, where the host's game runs the creatures. Its pose (where, which way, how fast, down or not,
/// how grown, its name) goes out a few times a second (<c>SafeHaven.HoundPose</c>, unreliable); a friend's game makes a puppet of it
/// in the same place (Hound.Puppet) and lets it go when the host's word stops or says it is gone. Plain C#: CoopSession ticks it.
/// </summary>
public sealed class CoopHounds : ICoopPart
{
    private const string PoseMessage = "SafeHaven.HoundPose";
    public const float PoseSeconds = 0.1f;
    private const float LetGoSeconds = 3f;

    private CoopLink link;
    private float nextPose;
    private bool sentGone = true;
    private Hound puppet;
    private float lastHeard;

    public void Begin(CoopLink session)
    {
        link = session;
        link.On(PoseMessage, OnPose);
    }

    public void FriendLeft(ulong clientId)
    {
    }

    public void End()
    {
        LetGo();
        link = null;
    }

    public void Tick()
    {
        if (link == null)
        {
            return;
        }

        if (link.IsHost)
        {
            SendPose();
        }
        else if (puppet != null && Time.unscaledTime - lastHeard > LetGoSeconds)
        {
            LetGo();
        }
    }

    // The host: the hound's pose while there is one, and once that it is gone.
    private void SendPose()
    {
        Hound hound = PlayerHound.Body;
        if (Time.unscaledTime < nextPose || (hound == null && sentGone))
        {
            return;
        }

        nextPose = Time.unscaledTime + PoseSeconds;
        HoundPose pose = hound != null ? HoundPose.Of(hound) : HoundPose.Gone;
        sentGone = hound == null;
        using var writer = new FastBufferWriter(160, Allocator.Temp);
        writer.WriteNetworkSerializable(pose);
        link.ToGuests(PoseMessage, writer, CoopLink.NoOne, NetworkDelivery.UnreliableSequenced);
    }

    // A friend: the host's hound drawn here while it is in the same place.
    private void OnPose(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out HoundPose pose);
        if (link == null || link.IsHost)
        {
            return;
        }

        lastHeard = Time.unscaledTime;
        if (pose.IsGone || !pose.Place.Equals(CoopPlace.Key))
        {
            LetGo();
            return;
        }

        Hound prefab = BeastSettings.Current.HoundPrefab;
        if (puppet == null && prefab != null)
        {
            puppet = Object.Instantiate(prefab, pose.Position, Quaternion.Euler(0f, pose.Yaw, 0f));
            puppet.BecomePuppet();
        }

        if (puppet != null)
        {
            puppet.Puppet(pose.Position, pose.Yaw, pose.Speed, pose.Down, pose.Growth, pose.Name.ToString());
        }
    }

    private void LetGo()
    {
        if (puppet != null)
        {
            Object.Destroy(puppet.gameObject);
        }

        puppet = null;
    }
}

/// <summary>The host's hound as a friend's game draws it (CoopHounds).</summary>
public struct HoundPose : INetworkSerializable
{
    public FixedString128Bytes Place;
    public Vector3 Position;
    public float Yaw;
    public float Speed;
    public float Growth;
    public bool Down;
    public bool IsGone;
    public FixedString32Bytes Name;

    public static HoundPose Gone => new HoundPose { Place = CoopPlace.Key, IsGone = true };

    public static HoundPose Of(Hound hound) => new HoundPose
    {
        Place = CoopPlace.Key,
        Position = hound.transform.position,
        Yaw = hound.transform.eulerAngles.y,
        Speed = hound.MoveSpeed,
        Growth = hound.Record != null ? hound.Record.growth : 1f,
        Down = hound.IsDown,
        Name = new FixedString32Bytes(ClipName(hound.Name)),
    };

    /// <summary>The name cut to what the message holds, by its UTF-8 bytes (æøå take two, a rune more), never split inside a letter.</summary>
    public static string ClipName(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return "";
        }

        while (System.Text.Encoding.UTF8.GetByteCount(name) > FixedString32Bytes.UTF8MaxLengthInBytes)
        {
            name = name.Substring(0, name.Length - (name.Length > 1 && char.IsLowSurrogate(name[name.Length - 1]) ? 2 : 1));
        }

        return name;
    }

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Place);
        serializer.SerializeValue(ref Position);
        serializer.SerializeValue(ref Yaw);
        serializer.SerializeValue(ref Speed);
        serializer.SerializeValue(ref Growth);
        serializer.SerializeValue(ref Down);
        serializer.SerializeValue(ref IsGone);
        serializer.SerializeValue(ref Name);
    }
}
