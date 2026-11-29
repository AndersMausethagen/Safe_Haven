using Unity.Netcode;

/// <summary>
/// A visitor's decisions for the host's Haven (<see cref="HavenDecisions"/>), made in the host's game: a guest asks
/// (<c>SafeHaven.Decision</c>: the decision's name, what it is about, and what they paid), the host's game makes it as its own
/// and answers (<c>SafeHaven.DecisionAnswer</c>: made or not, what to say, and the payment to give back when not). The host
/// hears what their friend did; the settlement mirror brings the guest the result. Plain C#.
/// </summary>
public sealed class CoopDecisions : ICoopPart
{
    private const string AskMessage = "SafeHaven.Decision";
    private const string AnswerMessage = "SafeHaven.DecisionAnswer";

    private CoopLink link;
    // What this guest paid for asks the host hasn't answered yet, oldest first (answers come back in order, on one channel). Given
    // back if the session ends first (tenth round: the host quitting after a guest paid kept the payment for nobody).
    // With each, who takes what a made decision gives (a station's output taken: a guest's craft).
    private readonly System.Collections.Generic.Queue<(string paid, System.Action<string> given)> open = new System.Collections.Generic.Queue<(string, System.Action<string>)>();

    /// <summary>The session's, while one runs.</summary>
    public static CoopDecisions Current { get; private set; }

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

    public void Begin(CoopLink session)
    {
        link = session;
        Current = this;
        if (link.IsHost)
        {
            link.On(AskMessage, OnAsk);
            // Found now rather than at the first friend's word.
            _ = HavenDecisions.All;
        }
        else
        {
            link.On(AnswerMessage, OnAnswer);
        }
    }

    public void Tick()
    {
    }

    public void FriendLeft(ulong clientId)
    {
    }

    public void End()
    {
        // Asked and paid for, never answered: back to the guest.
        bool any = false;
        while (open.Count > 0)
        {
            string paid = open.Dequeue().paid;
            any |= !string.IsNullOrEmpty(paid);
            HavenDecisions.GiveBack(paid);
        }

        if (any)
        {
            GameMessages.Post("Your friend's Haven closed before it answered: what you gave is back with you.", MessageKind.Info);
        }

        link = null;
        if (Current == this)
        {
            Current = null;
        }
    }

    /// <summary>A guest's game asks the host's to make a decision. False when it can't be sent (not a guest now).</summary>
    public bool Ask(string name, string args, string paid, System.Action<string> given = null)
    {
        if (link == null || link.IsHost)
        {
            return false;
        }

        using FastBufferWriter writer = CoopLink.Writer(256, 16 * 1024);
        writer.WriteNetworkSerializable(new DecisionAskMessage { Name = name ?? "", Args = args ?? "", Paid = paid ?? "" });
        link.ToHost(AskMessage, writer);
        open.Enqueue((paid ?? "", given));
        return true;
    }

    private void OnAsk(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out DecisionAskMessage ask);
        HavenDecisions.Outcome outcome;
        HavenDecisions.AskedBy = sender;
        HavenDecisions.AskedPaid = ask.Paid ?? "";
        try
        {
            outcome = HavenDecisions.Make(ask.Name, ask.Args);
        }
        finally
        {
            HavenDecisions.AskedBy = null;
            HavenDecisions.AskedPaid = "";
        }

        if (outcome.Done && !string.IsNullOrEmpty(outcome.Text))
        {
            GameMessages.Post($"{NetworkPlayerAvatar.NameOf(sender)}, for your Haven: {outcome.Text}", MessageKind.Info);
        }

        using FastBufferWriter writer = CoopLink.Writer(256, 16 * 1024);
        writer.WriteNetworkSerializable(new DecisionAnswerMessage
        {
            Done = outcome.Done,
            Text = outcome.Text ?? "",
            Paid = outcome.Done ? "" : ask.Paid ?? "",
            Gives = outcome.Done ? outcome.Gives : "",
        });
        link.Send(AnswerMessage, sender, writer);
    }

    private void OnAnswer(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out DecisionAnswerMessage answer);
        System.Action<string> given = open.Count > 0 ? open.Dequeue().given : null;
        HavenDecisions.Say(answer.Done ? HavenDecisions.Outcome.Made(answer.Text) : HavenDecisions.Outcome.Refused(answer.Text));
        if (!answer.Done)
        {
            HavenDecisions.GiveBack(answer.Paid);
        }
        else if (!string.IsNullOrEmpty(answer.Gives))
        {
            if (given != null)
            {
                given(answer.Gives);
            }
            else
            {
                // Nobody waits for it any more: still theirs, into what they carry.
                HavenDecisions.GiveBack(answer.Gives);
            }
        }
    }

    // A guest's ask: the decision's name, what it is about, and what they paid.
    private struct DecisionAskMessage : INetworkSerializable
    {
        public string Name;
        public string Args;
        public string Paid;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Name);
            serializer.SerializeValue(ref Args);
            serializer.SerializeValue(ref Paid);
        }
    }

    // The host's answer: made or not, what to say, the payment to give back when not, and what a made one hands the guest.
    private struct DecisionAnswerMessage : INetworkSerializable
    {
        public bool Done;
        public string Text;
        public string Paid;
        public string Gives;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Done);
            serializer.SerializeValue(ref Text);
            serializer.SerializeValue(ref Paid);
            serializer.SerializeValue(ref Gives);
        }
    }
}
