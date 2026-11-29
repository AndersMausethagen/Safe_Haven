using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>What a visiting friend may do in the host's Haven once the host says yes.</summary>
public enum VisitorRight : byte
{
    Build = 1,
    Stash = 2,
    /// <summary>Crafting at the host's stations with their own materials (allowed until the host says no: the user, 2026-11-29).</summary>
    Craft = 3,
}

/// <summary>A friend's question waiting for the host's answer.</summary>
public readonly struct FriendAsk
{
    public FriendAsk(ulong clientId, string name, VisitorRight right)
    {
        ClientId = clientId;
        Name = name;
        Right = right;
    }

    public ulong ClientId { get; }
    public string Name { get; }
    public VisitorRight Right { get; }

    public string Question => Right == VisitorRight.Build ? $"{Name} asks to build in your Haven."
        : Right == VisitorRight.Craft ? $"{Name} asks to craft at your stations." : $"{Name} asks to use your stash.";
}

/// <summary>
/// The host's say over their Haven in co-op. A visiting guest asks (<see cref="Ask"/>) to build, or to use the stash; the
/// host is told and answers from the Escape menu (<see cref="Asks"/>, <see cref="Answer"/>). A yes lasts while the guest
/// stays. Building needs nothing more: what a guest builds reaches the host through <see cref="HavenSync"/>. The stash
/// goes through <see cref="StashShare"/>: the host sends it to those allowed, and they send back what they put in or take.
/// Plain C#: registers its own messages on the session's NetworkManager.
/// </summary>
public sealed class VisitorAccess : ICoopPart
{
    private const string AskMessage = "SafeHaven.Ask";
    private const string AnswerMessage = "SafeHaven.Answer";
    private const string StashMessage = "SafeHaven.Stash";
    private const string StashChangeMessage = "SafeHaven.StashChange";

    private readonly List<FriendAsk> asks = new List<FriendAsk>();
    private readonly Dictionary<ulong, HashSet<VisitorRight>> allowed = new Dictionary<ulong, HashSet<VisitorRight>>();
    private readonly Dictionary<ulong, int> stashApplied = new Dictionary<ulong, int>();
    private readonly HashSet<VisitorRight> waiting = new HashSet<VisitorRight>();
    // Friends the host said no to crafting for: it is allowed until then.
    private readonly HashSet<ulong> craftRefused = new HashSet<ulong>();
    private readonly StashShare stash = new StashShare();
    private readonly List<ulong> stashUsers = new List<ulong>();
    private readonly HashSet<ulong> closingStash = new HashSet<ulong>();
    private const float LookSeconds = 0.5f;
    private CoopLink link;
    private bool isHost;
    private float nextLook;

    private NetworkManager network => link?.Network;

    /// <summary>Questions waiting for the host's answer, oldest first.</summary>
    public IReadOnlyList<FriendAsk> Asks => asks;

    /// <summary>Raised when a question arrives or is answered.</summary>
    public event Action AsksChanged;

    public void Begin(CoopLink session)
    {
        link = session;
        isHost = link.IsHost;
        Reset();
        if (isHost)
        {
            link.On(AskMessage, OnAsk);
            link.On(StashChangeMessage, OnStashChange);
        }
        else
        {
            link.On(AnswerMessage, OnAnswer);
            link.On(StashMessage, OnStash);
        }
    }

    public void FriendLeft(ulong clientId) => Forget(clientId);

    public void End()
    {
        Reset();
        link = null;
    }

    /// <summary>Every frame; looks at the stash twice a second.</summary>
    public void Tick()
    {
        if (link == null || Time.unscaledTime < nextLook)
        {
            return;
        }

        nextLook = Time.unscaledTime + LookSeconds;
        Look(isHost);
    }

    public void Reset()
    {
        bool hadAsks = asks.Count > 0;
        asks.Clear();
        allowed.Clear();
        stashApplied.Clear();
        closingStash.Clear();
        craftRefused.Clear();
        waiting.Clear();
        stash.Reset();
        if (hadAsks)
        {
            AsksChanged?.Invoke();
        }
    }

    /// <summary>A friend left: their questions and what they were allowed go with them.</summary>
    public void Forget(ulong clientId)
    {
        allowed.Remove(clientId);
        stashApplied.Remove(clientId);
        closingStash.Remove(clientId);
        craftRefused.Remove(clientId);
        if (asks.RemoveAll(ask => ask.ClientId == clientId) > 0)
        {
            AsksChanged?.Invoke();
        }
    }

    // The host sends its stash to those using it when it changed; a guest sends what they changed in it.
    private void Look(bool isHost)
    {
        if (network == null)
        {
            return;
        }

        if (isHost)
        {
            StashUsers();
            if (stashUsers.Count > 0 && stash.HostStashChanged(GameSession.Stash))
            {
                foreach (ulong user in stashUsers)
                {
                    SendSnapshot(user);
                }
            }
        }
        else if (HavenVisit.MayUseStash)
        {
            StashShare.Change change = stash.CollectChange(GameSession.Stash);
            if (change != null)
            {
                Send(StashChangeMessage, NetworkManager.ServerClientId, WorldTransfer.Pack(change));
            }
        }
    }

    // ---- Guest

    /// <summary>Asks the host to build, or to use the stash. Says so, or that the answer is still awaited.</summary>
    public void Ask(VisitorRight right)
    {
        if (network == null || !network.IsConnectedClient || !HavenVisit.IsVisiting)
        {
            GameMessages.Post(HavenVisit.Refusal, MessageKind.Warning);
            return;
        }

        if (right == VisitorRight.Stash && HavenVisit.StashAllowed)
        {
            GameMessages.Post("The stash is still on its way. Try again in a moment.");
            return;
        }

        if (!waiting.Add(right))
        {
            GameMessages.Post($"Still waiting for {HavenVisit.HostName}'s answer.");
            return;
        }

        using (var writer = new FastBufferWriter(4, Allocator.Temp))
        {
            writer.WriteNetworkSerializable(new RightAskMessage { Right = (byte)right });
            link.Send(AskMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }

        GameMessages.Post(right == VisitorRight.Build ? $"You asked {HavenVisit.HostName} to let you build here."
            : right == VisitorRight.Craft ? $"You asked {HavenVisit.HostName} to let you craft at their stations."
            : $"You asked {HavenVisit.HostName} to let you use the stash.");
    }

    private void OnAnswer(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out RightAnswerMessage answer);
        bool yes = answer.Yes;
        var right = (VisitorRight)answer.Right;
        waiting.Remove(right);
        if (!HavenVisit.IsVisiting)
        {
            return;
        }

        // A yes taken back while using the stash: what was just put in or taken goes first, then the stash closes.
        if (!yes && right == VisitorRight.Stash && HavenVisit.MayUseStash)
        {
            StashShare.Change change = stash.CollectChange(GameSession.Stash);
            if (change != null)
            {
                Send(StashChangeMessage, NetworkManager.ServerClientId, WorldTransfer.Pack(change));
            }

            StashWindow window = UIStateManager.Current != null ? UIStateManager.Current.Find<StashWindow>(UIWindowId.Stash) : null;
            if (window != null)
            {
                window.Close();
            }
        }

        HavenVisit.Allow(right, yes);
        string what = right == VisitorRight.Build ? "build here" : right == VisitorRight.Craft ? "craft at their stations" : "use the stash";
        GameMessages.Post(yes ? $"{HavenVisit.HostName} lets you {what}." : $"{HavenVisit.HostName} would rather you didn't {what}.",
            yes ? MessageKind.Gain : MessageKind.Warning);
    }

    private void OnStash(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out StashPacketMessage snapshot);
        if (!HavenVisit.IsVisiting || !HavenVisit.StashAllowed)
        {
            return;
        }

        StashShare.Snapshot taken = WorldTransfer.Unpack<StashShare.Snapshot>(snapshot.Packed);
        // What the host's stash couldn't do of this player's change: settled here, once, before the copy is taken on.
        Player player = Player.Current;
        string settled = player != null ? StashShare.Settle(taken.shortfall, player.Bag, player.GetComponent<ResourceInventory>(), Content()) : null;
        if (!string.IsNullOrEmpty(settled))
        {
            GameMessages.Post(settled, MessageKind.Warning);
        }

        if (stash.TakeSnapshot(taken, GameSession.Stash, Content()))
        {
            HavenVisit.StashArrived();
        }
    }

    // ---- Host

    /// <summary>True when any friend may build or use the stash.</summary>
    public bool AnyAllowed
    {
        get
        {
            foreach (HashSet<VisitorRight> rights in allowed.Values)
            {
                if (rights.Count > 0)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The host takes back every yes: friends can no longer build or use the stash until they ask again.</summary>
    public void RevokeAll()
    {
        foreach (KeyValuePair<ulong, HashSet<VisitorRight>> pair in allowed)
        {
            if (pair.Value.Contains(VisitorRight.Stash))
            {
                closingStash.Add(pair.Key);
            }

            foreach (VisitorRight right in pair.Value)
            {
                if (network != null && link.IsConnected(pair.Key))
                {
                    using var writer = new FastBufferWriter(8, Allocator.Temp);
                    writer.WriteNetworkSerializable(new RightAnswerMessage { Right = (byte)right, Yes = false });
                    link.Send(AnswerMessage, pair.Key, writer, NetworkDelivery.ReliableFragmentedSequenced);
                }
            }
        }

        allowed.Clear();
        GameMessages.Post("Friends can no longer build or use your stash.");
        AsksChanged?.Invoke();
    }

    /// <summary>The host's answer: a yes lasts while the friend stays.</summary>
    public void Answer(FriendAsk ask, bool yes) => Set(ask.ClientId, ask.Right, yes);

    /// <summary>Whether a friend may do this now: crafting until the host says no; building and the stash once they said yes.</summary>
    public bool IsAllowed(ulong clientId, VisitorRight right) =>
        right == VisitorRight.Craft ? !craftRefused.Contains(clientId) : allowed.TryGetValue(clientId, out HashSet<VisitorRight> rights) && rights.Contains(right);

    /// <summary>
    /// The host sets what one friend may do, asked or not (the Permissions window, the Escape menu's question): told to them at once, a
    /// question about it answered with it. Lasts while the friend stays.
    /// </summary>
    public void Set(ulong clientId, VisitorRight right, bool yes)
    {
        asks.RemoveAll(waitingAsk => waitingAsk.ClientId == clientId && waitingAsk.Right == right);
        if (right == VisitorRight.Craft)
        {
            if (yes)
            {
                craftRefused.Remove(clientId);
            }
            else
            {
                craftRefused.Add(clientId);
            }
        }
        else if (yes)
        {
            if (!allowed.TryGetValue(clientId, out HashSet<VisitorRight> rights))
            {
                allowed[clientId] = rights = new HashSet<VisitorRight>();
            }

            rights.Add(right);
        }
        else if (allowed.TryGetValue(clientId, out HashSet<VisitorRight> rights) && rights.Remove(right) && right == VisitorRight.Stash)
        {
            // What they just put in or took still lands (OnStashChange), then their stash closes.
            closingStash.Add(clientId);
        }

        AsksChanged?.Invoke();
        if (network != null && link.IsConnected(clientId))
        {
            SendAnswer(clientId, right, yes);
        }
    }

    private void OnAsk(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out RightAskMessage ask);
        var right = (VisitorRight)ask.Right;
        if (right != VisitorRight.Build && right != VisitorRight.Stash && right != VisitorRight.Craft)
        {
            return;
        }

        // Asked again after a yes (a dropped answer): the same yes.
        if (IsAllowed(sender, right))
        {
            SendAnswer(sender, right, true);
            return;
        }

        if (asks.Exists(ask => ask.ClientId == sender && ask.Right == right))
        {
            return;
        }

        var question = new FriendAsk(sender, NetworkPlayerAvatar.NameOf(sender), right);
        asks.Add(question);
        GameMessages.Post($"{question.Question} Answer from the Escape menu.");
        AsksChanged?.Invoke();
    }

    private void SendAnswer(ulong clientId, VisitorRight right, bool yes)
    {
        using (var writer = new FastBufferWriter(8, Allocator.Temp))
        {
            writer.WriteNetworkSerializable(new RightAnswerMessage { Right = (byte)right, Yes = yes });
            link.Send(AnswerMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }

        if (yes && right == VisitorRight.Stash)
        {
            stashApplied[clientId] = stashApplied.TryGetValue(clientId, out int applied) ? applied : 0;
            SendSnapshot(clientId);
        }
    }

    private void OnStashChange(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out StashPacketMessage changed);
        bool using_ = allowed.TryGetValue(sender, out HashSet<VisitorRight> rights) && rights.Contains(VisitorRight.Stash);
        bool closing = !using_ && closingStash.Remove(sender);
        if (!using_ && !closing)
        {
            return;
        }

        // Always answered, even when nothing could be done: the guest waits for this number before taking the stash on.
        StashShare.Change shortfall = null;
        try
        {
            StashShare.Change change = WorldTransfer.Unpack<StashShare.Change>(changed.Packed);
            stashApplied[sender] = Mathf.Max(stashApplied.TryGetValue(sender, out int applied) ? applied : 0, change.number);
            shortfall = StashShare.ApplyChange(change, GameSession.Stash, Content());
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            SendSnapshot(sender, shortfall);
        }
    }

    private void SendSnapshot(ulong clientId, StashShare.Change settle = null)
    {
        int applied = stashApplied.TryGetValue(clientId, out int number) ? number : 0;
        StashShare.Snapshot snapshot = StashShare.SnapshotOf(GameSession.Stash, applied);
        if (settle != null)
        {
            snapshot.shortfall = settle;
        }

        Send(StashMessage, clientId, WorldTransfer.Pack(snapshot));
    }

    private void StashUsers()
    {
        stashUsers.Clear();
        foreach (KeyValuePair<ulong, HashSet<VisitorRight>> pair in allowed)
        {
            if (pair.Value.Contains(VisitorRight.Stash))
            {
                stashUsers.Add(pair.Key);
            }
        }
    }

    // Same channel as the world and its changes, so everything arrives in the order it was sent.
    private void Send(string message, ulong to, byte[] packed)
    {
        using var writer = new FastBufferWriter(packed.Length + 16, Allocator.Temp);
        writer.WriteNetworkSerializable(new StashPacketMessage { Packed = packed });
        link.Send(message, to, writer, NetworkDelivery.ReliableFragmentedSequenced);
    }

    // A guest asks for a VisitorRight.
    private struct RightAskMessage : INetworkSerializable
    {
        public byte Right;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter => serializer.SerializeValue(ref Right);
    }

    // The host's answer to it (a no also takes a yes back).
    private struct RightAnswerMessage : INetworkSerializable
    {
        public byte Right;
        public bool Yes;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Right);
            serializer.SerializeValue(ref Yes);
        }
    }

    // The stash both ways, packed (WorldTransfer.Pack): the host's snapshot (Stash), a guest's change (StashChange).
    private struct StashPacketMessage : INetworkSerializable
    {
        public byte[] Packed;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter => serializer.SerializeValue(ref Packed);
    }

    private static ContentDatabase content;

    private static IContentLookup Content() => content != null ? content : content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
}
