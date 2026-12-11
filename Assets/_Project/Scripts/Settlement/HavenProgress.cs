using UnityEngine;

/// <summary>
/// Watches Safe Haven grow: adds up its renown (HavenRenown) whenever something is built, upgraded or cleared, shows
/// the gain, and celebrates each new rank once: a banner, a sound, experience, and the ward widening (HavenSettings), so
/// the moss spreads out to the new edge and there is new ground to build on. Clearing a quarter, half, three quarters
/// and all of the overgrowth is announced too. Added to the portal when the scene starts; makes the Haven HUD and the
/// Haven window (H).
/// </summary>
[DisallowMultipleComponent]
public sealed class HavenProgress : MonoBehaviour
{
    private const float RecountSeconds = 2f;

    private int renown = -1;
    private int clearedQuarter = -1;
    private float nextCount;
    private bool offerOath;

    public static HavenProgress Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;
    public int Renown => Mathf.Max(0, renown);

    private void OnEnable()
    {
        Current = this;
        HavenMilestones.Forget();
        Construction.Finished += OnChanged;
        Overgrowth.Cleared += OnCleared;
    }

    private void OnDisable()
    {
        Construction.Finished -= OnChanged;
        Overgrowth.Cleared -= OnCleared;
        if (Current == this)
        {
            Current = null;
        }
    }

    private void Start()
    {
        HavenHud.Create();
        HavenWindow.Create();
        KeepTrackOfBuildings();
        // Home from a raid: one card of what the Haven has for the player (Homecoming); else the workers' line as before.
        if (!Homecoming.Tell())
        {
            TellWhatWorkersMade();
        }
        clearedQuarter = Mathf.FloorToInt(Overgrowth.ClearedShare * 4f + 0.001f);
        Count(false);
    }

    private void Update()
    {
        if (Time.time >= nextCount)
        {
            Count(true);
        }

        // A rank that waited for the portal's raise has had its ceremony (its own, the raise's, or as the player set out): its oath follows
        // it, as after any rank, also when this Haven was loaded since it was reached.
        if (HavenMilestones.Tick())
        {
            offerOath |= HavenOaths.Waiting(GameSession.Here, HavenSettings.Current) >= 0;
        }

        if (offerOath && FreeForOath())
        {
            offerOath = false;
            HavenOathWindow.Show();
        }
    }

    // A rank's oath card opens by itself once, when nothing else holds the screen: not over the banner, a window, a breach or a fall,
    // nor before the rank's own ceremony while it waits for the portal's raise (one ceremony, then the rank's one pick).
    private static bool FreeForOath() =>
        Place.AtHome && !HavenVisit.IsVisiting && !HavenMilestones.RankWaiting && (HavenHud.Current == null || !HavenHud.Current.ShowingMilestone)
        && (UIStateManager.Current == null || !UIStateManager.Current.IsAnyWindowOpen)
        && (WardBreachDirector.Current == null || !WardBreachDirector.Current.IsUnderWay)
        && Player.Current != null && (!Player.Current.TryGetComponent(out Damageable health) || health.IsAlive);

    private void OnChanged(Construction _) => Count(true);

    private void OnCleared(Overgrowth _)
    {
        int quarter = Mathf.FloorToInt(Overgrowth.ClearedShare * 4f + 0.001f);
        if (quarter > clearedQuarter)
        {
            clearedQuarter = quarter;
            GameMessages.Post(quarter >= 4 ? "The clearing is free of the overgrowth. The whole glade breathes again."
                : $"The clearing breathes again: {quarter * 25}% cleared.", MessageKind.Gain);
            ExperienceTracker.GrantInsight(HavenSettings.Current.ClearingExperiencePerQuarter * quarter);
        }

        Count(true);
    }

    /// <summary>Adds the renown up again; a gain is shown, a new rank celebrated.</summary>
    public void Count(bool announce)
    {
        nextCount = Time.time + RecountSeconds;
        // A friend's Haven: its renown and rank are counted in their game and arrive with the settlement.
        if (HavenVisit.IsVisiting)
        {
            return;
        }

        KeepTrackOfBuildings();
        HavenMilestones.Settle();
        int now = HavenRenown.Compute();
        if (announce && renown >= 0 && now > renown)
        {
            if (HavenHud.Current != null)
            {
                HavenHud.Current.ShowGain(now - renown);
            }
        }

        renown = now;
        HavenSettings settings = HavenSettings.Current;
        int rank = settings.RankFor(renown);
        if (GameSession.Home.ReachHavenRank(rank))
        {
            HavenSettings.Rank reached = settings.Ranks[rank];
            // The banner, the sound, the people gathering and what the rank opened (HavenMilestones); one ceremony with the portal's
            // raise when its next tier is within reach (MarkRank: answer 6).
            HavenMilestones.MarkRank(reached.name, reached.line, $"Safe Haven is a {reached.name} now", new[] { WardReach() }, "rank:" + rank);
            ExperienceTracker.GrantInsight(settings.RankExperience);
            // Its oaths, once the banner and the card have had their moment (Update).
            offerOath = HavenOaths.Waiting(GameSession.Here, settings) >= 0;
            GameMessages.Post($"Safe Haven is now a {reached.name}! The ward reaches {(HomePortal.Current != null ? HomePortal.Current.WardRadius : 0f):0} m.", MessageKind.Gain);
        }

        RaiseRankEvents(settings);
        WelcomeSettlers(settings);
        // Deeds done that the Mead Hall now sings (its oath sworn and the Hall standing).
        MeadHallSagas.SingNew();
    }

    /// <summary>The ward's reach as a picture for a milestone's card: what a rank or a portal tier widens.</summary>
    public static HavenUnlocks.Opened WardReach() =>
        new HavenUnlocks.Opened($"Ward {(HomePortal.Current != null ? HomePortal.Current.WardRadius : 0f):0} m", UIStyle.Current.Hearthmark, -1);

    // Every rank reached counts, so a haven that got there before this settler existed still gets them. Beds help, but nobody waits for one.
    private static void WelcomeSettlers(HavenSettings settings)
    {
        // Called by Count past its visit guard: one's own Haven is the one here.
        SettlementState settlement = GameSession.Home;
        for (int i = 0; i <= settlement.HavenRank && i < settings.Ranks.Count; i++)
        {
            ResidentDefinition settler = settings.Ranks[i].settler;
            if (settler == null || !settlement.AddResident(settler))
            {
                continue;
            }

            GameMessages.Post($"{settler.DisplayName} has come to live in Safe Haven. \"{settler.ArrivalLine}\"", MessageKind.Gain);
            if (settler.Jobs.Length > 0 && settler.Jobs[0] != null)
            {
                ResidentNpc.GiveJob(settler, settler.Jobs[0], Player.Current != null ? Player.Current.gameObject : null);
            }
        }
    }

    // Raids can't see the base, so what they go by is noted here; touching a staffed station's queue keeps its tier and speed
    // current, and creates it, so its worker can start.
    private static void KeepTrackOfBuildings()
    {
        // In a friend's Haven (co-op) what stands there is noted too, into the copy: its tiers and beds count for the guest
        // there and on the raids they follow from it (SettlementState.TakeOn keeps them).
        GameSession.HereItself.NoteBuildings(System.Linq.Enumerable.Where(BuildingObject.Active, IsStanding));
        GameSession.HereItself.NoteScaffolds(ResidentBuilders.AnyScaffold(), ResidentBuilders.ScaffoldWorkLeft());
        // The friend's stations are theirs to run: their queues are made in their game.
        if (HavenVisit.IsVisiting)
        {
            return;
        }

        PurificationAltar.NoteBest();

        // Staffed ones (made, so the worker can start), and any with a queue already: a station whose worker left kept working the
        // player's orders at the staffed speed until its window was opened.
        foreach (CraftingStation station in CraftingStation.Active)
        {
            if (station.Usable && (station.HasWorker || GameSession.HereItself.Workshops.Find(station.Id) != null))
            {
                _ = station.Queue;
            }
        }
    }

    private static bool IsStanding(BuildingObject building) => !building.TryGetComponent(out Construction construction) || construction.IsStanding;

    private static void TellWhatWorkersMade()
    {
        // One's own people's work, noted in one's own Haven (SettlementSystem); told once, then forgotten.
        var made = GameSession.Home.MadeByWorkers;
        if (made.Count == 0)
        {
            return;
        }

        var lines = new System.Collections.Generic.List<string>();
        foreach (var entry in made)
        {
            lines.Add($"{entry.Value} {entry.Key.DisplayName}");
        }

        made.Clear();
        GameMessages.Post($"While you were gone your people made {string.Join(", ", lines)}.", MessageKind.Gain);
    }

    // Every rank reached counts, so a quest about a rank also finishes for a haven that got there before the event existed.
    private static void RaiseRankEvents(HavenSettings settings)
    {
        int rank = GameSession.Here.HavenRank;
        if (rank > 0)
        {
            GameEvents.Raise(new GameEvent(GameEventKind.HavenRankReached, null, rank, Player.Current != null ? Player.Current.gameObject : null));
        }

        for (int i = 0; i <= GameSession.Here.HavenRank && i < settings.Ranks.Count; i++)
        {
            GameEventDefinition reachedEvent = settings.Ranks[i].reachedEvent;
            if (reachedEvent != null && !GameSession.Quests.HasHappened(reachedEvent))
            {
                GameEvents.Raise(reachedEvent, Player.Current != null ? Player.Current.gameObject : null);
            }
        }
    }
}
