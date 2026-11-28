using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Visiting a friend's Haven, the part of co-op that carries it (<see cref="HavenVisit"/> holds the rules):
/// <list type="bullet">
/// <item>A guest, once connected, asks for the Haven (<c>SafeHaven.WorldPlease</c>); the host sends its world, packed and
/// in pieces (<c>SafeHaven.World</c>, <see cref="WorldTransfer"/>), and the guest's visit begins.</item>
/// <item>Twice a second both sides send what changed in the Haven (<c>SafeHaven.Entities</c>, <see cref="HavenSync"/>);
/// the host's game has the last word. Every couple of seconds the host sends its settlement when it changed
/// (<c>SafeHaven.Settlement</c>), every five its hour and weather (<c>SafeHaven.Clock</c>).</item>
/// <item>A visit ends when the session does: straight home, or after a raid under way (<see cref="EndVisit"/>).</item>
/// </list>
/// </summary>
public sealed class HavenShare : ICoopPart, IDisposable
{
    private const string WorldMessage = "SafeHaven.World";
    private const string WorldRequest = "SafeHaven.WorldPlease";
    private const string ClockMessage = "SafeHaven.Clock";
    private const string EntitiesMessage = "SafeHaven.Entities";
    private const string SettlementMessage = "SafeHaven.Settlement";
    private const int SettlementEvery = 4;
    private const float ClockInterval = 5f;

    private readonly HavenSync sync = new HavenSync();
    private readonly WorldTransfer.Receiver worldPieces = new WorldTransfer.Receiver();
    private CoopLink link;
    private ContentDatabase content;
    private DayNightCycle clockHere;
    private int transfers;
    private int looks;
    private float nextSync;
    private float nextClock;
    private bool homeAfterRaid;

    /// <summary>The host sent its Haven to a friend (who may now hear of a raid under way).</summary>
    public event Action<ulong> WorldSent;

    /// <summary>A friend's Haven couldn't be visited: the session should end, with this reason.</summary>
    public event Action<string> VisitFailed;

    public void Begin(CoopLink session)
    {
        link = session;
        content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        sync.Reset();
        worldPieces.Reset();
        if (link.IsHost)
        {
            // Friends ask once fully connected: sent any earlier, the Haven could arrive before they listen.
            link.On(WorldRequest, (sender, _) => SendWorld(sender));
            link.On(EntitiesMessage, OnEntitiesFromGuest);
        }
        else
        {
            link.On(WorldMessage, OnWorldPiece);
            link.On(ClockMessage, OnClock);
            link.On(EntitiesMessage, OnEntitiesFromHost);
            link.On(SettlementMessage, OnSettlement);
        }
    }

    /// <summary>A guest's connection is complete: ask for the Haven.</summary>
    public void AskForHaven()
    {
        using var ask = CoopLink.Writer(4);
        link?.ToHost(WorldRequest, ask);
    }

    public void Tick()
    {
        if (link == null)
        {
            return;
        }

        if (Time.unscaledTime >= nextSync)
        {
            nextSync = Time.unscaledTime + HavenSync.Interval;
            ShareChanges();
        }

        if (link.IsHost && Time.unscaledTime >= nextClock)
        {
            nextClock = Time.unscaledTime + ClockInterval;
            ShareClock();
        }
    }

    public void FriendLeft(ulong clientId)
    {
    }

    public void End()
    {
        sync.Reset();
        link = null;
    }

    public void Dispose() => sync.Dispose();

    // ---- The world, once

    private void SendWorld(ulong clientId)
    {
        if (Player.Current == null || Player.Current.Persistence == null)
        {
            Debug.LogWarning("Co-op: no player to send a world from.");
            return;
        }

        // Packed on the main thread on purpose: it and the changes after it go out in order on one channel, and packing it
        // elsewhere would let those changes overtake it.
        SaveData world = HavenVisit.WorldOf(SaveGameService.Capture(forWorldOnly: true), HavenVisit.HostIsHome());
        byte[] packed = WorldTransfer.Pack(world);
        var pieces = WorldTransfer.Split(packed);
        int transfer = ++transfers;
        string hostName = GameSession.Appearance != null ? GameSession.Appearance.DisplayName : CharacterAppearance.DefaultName;
        for (int index = 0; index < pieces.Count; index++)
        {
            byte[] piece = pieces[index];
            using var writer = CoopLink.Writer(piece.Length + 256);
            writer.WriteNetworkSerializable(new WorldPieceMessage { Transfer = transfer, Index = index, Count = pieces.Count, HostName = hostName, Piece = piece });
            link.Send(WorldMessage, clientId, writer);
        }

        Debug.Log($"Co-op: sent the Haven to player {clientId} ({packed.Length / 1024f:0.0} KB in {pieces.Count} pieces).");
        WorldSent?.Invoke(clientId);
    }

    private void OnWorldPiece(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out WorldPieceMessage piece);
        byte[] packed = worldPieces.Add(piece.Transfer, piece.Index, piece.Count, piece.Piece);
        if (packed == null)
        {
            return;
        }

        SaveData world;
        try
        {
            world = WorldTransfer.Unpack(packed);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            VisitFailed?.Invoke("Your friend's Haven didn't arrive whole.");
            return;
        }

        if (!HavenVisit.Begin(world, piece.HostName, content, out string problem))
        {
            VisitFailed?.Invoke(problem);
        }
    }

    // ---- What changes in it (HavenSync)

    // The host shares what changed in its Haven with every guest; a visiting guest shares what changed in their copy.
    private void ShareChanges()
    {
        if (link.IsHost)
        {
            if (link.Guests().Count == 0)
            {
                return;
            }

            foreach (byte[] packet in sync.Collect(true))
            {
                SendPacket(EntitiesMessage, packet, CoopLink.NoOne);
            }

            byte[] settlement = ++looks % SettlementEvery == 0 ? sync.CollectSettlement() : null;
            if (settlement != null)
            {
                SendPacket(SettlementMessage, settlement, CoopLink.NoOne);
            }
        }
        else if (HavenVisit.IsVisiting)
        {
            foreach (byte[] packet in sync.Collect(false))
            {
                using var writer = CoopLink.Writer(packet.Length + 16);
                writer.WriteNetworkSerializable(new HavenPacketMessage { Packet = packet });
                link.ToHost(EntitiesMessage, writer);
            }
        }
    }

    // Host to guests (all but the one it came from).
    private void SendPacket(string message, byte[] packet, ulong except)
    {
        using var writer = CoopLink.Writer(packet.Length + 16);
        writer.WriteNetworkSerializable(new HavenPacketMessage { Packet = packet });
        link.ToGuests(message, writer, except);
    }

    // A guest's change: taken on here and passed to the other guests; never sent back to the guest it came from.
    private void OnEntitiesFromGuest(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out HavenPacketMessage changes);
        try
        {
            // Noted as seen: the host's next look must not send the guest its own change back, half a second old (tenth round: a
            // pulled cart jumped back, cargo put in twice in a row lost the second).
            sync.Apply(changes.Packet, true, noteMarks: true);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            return;
        }

        SendPacket(EntitiesMessage, changes.Packet, sender);
    }

    private void OnEntitiesFromHost(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out HavenPacketMessage changes);
        if (!HavenVisit.IsVisiting)
        {
            return;
        }

        try
        {
            sync.Apply(changes.Packet, false);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    private void OnSettlement(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out HavenPacketMessage settlement);
        if (!HavenVisit.IsVisiting)
        {
            return;
        }

        try
        {
            HavenSync.ApplySettlement(settlement.Packet, content);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    // ---- The hour

    // The host's time of day and weather while at home, to the guests: a visit shares the sky.
    private void ShareClock()
    {
        DayNightCycle clock = HavenVisit.HostIsHome() ? ClockHere() : null;
        if (clock == null || link.Guests().Count == 0)
        {
            return;
        }

        WeatherSystem weather = WeatherSystem.Active;
        string weatherName = weather != null && weather.Weather != null ? weather.Weather.name : string.Empty;
        using var writer = CoopLink.Writer(16 + weatherName.Length * 2);
        writer.WriteNetworkSerializable(new HavenClockMessage { Hour = clock.Hour, Weather = weatherName });
        link.ToGuests(ClockMessage, writer, CoopLink.NoOne, NetworkDelivery.Reliable);
    }

    private void OnClock(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out HavenClockMessage told);
        float hour = told.Hour;
        string weatherName = told.Weather;
        // A raid keeps its own hour and weather (from its seed), wherever the host is.
        DayNightCycle clock = Place.InFriendsHaven ? ClockHere() : null;
        if (clock == null)
        {
            return;
        }

        clock.Hour = hour;
        // The host's weather too: this game's climate stops choosing its own while here.
        WeatherSystem weather = WeatherSystem.Active;
        if (weather != null && !string.IsNullOrEmpty(weatherName))
        {
            weather.ChangesByItself = false;
            if (weather.Weather == null || weather.Weather.name != weatherName)
            {
                WeatherDefinition hosts = weather.FindWeather(weatherName);
                if (hosts != null)
                {
                    weather.SetWeather(hosts);
                }
            }
        }
    }

    // The scene's clock, found once per scene.
    private DayNightCycle ClockHere()
    {
        if (clockHere == null || clockHere.gameObject.scene != SceneManager.GetActiveScene())
        {
            clockHere = UnityEngine.Object.FindAnyObjectByType<DayNightCycle>();
        }

        return clockHere;
    }

    // ---- The visit's end

    /// <summary>
    /// The session is over: a guest goes home with what their character gained (when <paramref name="travel"/>), or, on a
    /// raid, once back from it, so a friend leaving or the host going doesn't cut a run short.
    /// </summary>
    public void EndVisit(bool travel)
    {
        // A raid decided but not yet left (the few seconds before the results) counts as under way: the character then still
        // stands with the whole bag, not with what the raid let them keep, and going home from there undid a fall.
        if (travel && Place.FollowingAHost)
        {
            homeAfterRaid = true;
            GameMessages.Post("You'll head home once this raid is over.");
            return;
        }

        // No character in this scene to take home (the raid's results, a scene still loading): ended here, the visit sent home the
        // character as it was when the visit began (the haul, the learning, the quests gone), and the save once home wrote that
        // over the raid's end. Gone home from the next scene with a player in it (HeadHomeIfDue).
        if (travel && HavenVisit.IsVisiting && Player.Current == null)
        {
            homeAfterRaid = true;
            GameMessages.Post("You'll head home as soon as you are back on your feet.");
            return;
        }

        // Leaving without the trip home (to the main menu) mid-raid: the raid ends first, as a quit does, and is written as this
        // player's own journey while the visit still knows it; ended afterwards, its save wrote the host's Haven over theirs.
        if (!travel && HavenVisit.IsVisiting && RaidDirector.Current != null)
        {
            RaidDirector.Current.Abandon();
        }

        homeAfterRaid = false;
        HavenVisit.End(content != null ? content : Resources.Load<ContentDatabase>(ContentDatabase.ResourceName), travel);
    }

    /// <summary>A scene with a player in it: back from the raid a session ended during, now home. True when it left for home.</summary>
    public bool HeadHomeIfDue()
    {
        if (!homeAfterRaid || Place.OnRaid)
        {
            return false;
        }

        homeAfterRaid = false;
        HavenVisit.End(content != null ? content : Resources.Load<ContentDatabase>(ContentDatabase.ResourceName));
        return true;
    }

    // One piece of the host's world (WorldTransfer.Split): which transfer, which piece of how many, the host's name, the bytes.
    private struct WorldPieceMessage : INetworkSerializable
    {
        public int Transfer;
        public int Index;
        public int Count;
        public string HostName;
        public byte[] Piece;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Transfer);
            serializer.SerializeValue(ref Index);
            serializer.SerializeValue(ref Count);
            serializer.SerializeValue(ref HostName);
            serializer.SerializeValue(ref Piece);
        }
    }

    // What changed in the Haven (Entities) or the host's settlement (Settlement), packed by HavenSync.
    private struct HavenPacketMessage : INetworkSerializable
    {
        public byte[] Packet;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter => serializer.SerializeValue(ref Packet);
    }

    // The host's hour and weather (by name, or empty).
    private struct HavenClockMessage : INetworkSerializable
    {
        public float Hour;
        public string Weather;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Hour);
            serializer.SerializeValue(ref Weather);
        }
    }
}
