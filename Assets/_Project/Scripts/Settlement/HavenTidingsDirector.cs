using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brings the day's tiding at its hour in one's own Haven (HavenTidings): looks every few seconds whether today brings one and its hour has
/// come, draws it among those possible now, does it and tells it (a line, the keeper's log, an alert while it asks). One that asks waits
/// until answered in the Keeper's view (KeeperTidingCard) or, past HavenTidingSettings › Answer Hours, settles with its first, quiet answer.
/// Corruption nights bring theirs through <see cref="Trigger"/>. Nothing while visiting a friend (their Haven draws its own), during a
/// breach's fight or a cinematic. Added by the HomePortal.
/// </summary>
[DisallowMultipleComponent]
public sealed class HavenTidingsDirector : MonoBehaviour
{
    private const float LookSeconds = 4f;
    private float nextLook;
    private int passedDay = -1;

    /// <summary>The Haven's, while it is the scene.</summary>
    public static HavenTidingsDirector Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

    private void OnEnable() => Current = this;

    private void OnDisable()
    {
        if (Current == this)
        {
            Current = null;
        }
    }

    private void Update()
    {
        if (Time.unscaledTime < nextLook)
        {
            return;
        }

        nextLook = Time.unscaledTime + LookSeconds;
        Look();
    }

    /// <summary>The hour of the Haven's day: past midnight, before dawn, counts on from 24 (a day turns at dawn: HavenDawn).</summary>
    public static float DayHour(float hour) => hour < HavenDawn.Hour ? hour + 24f : hour;

    // Nothing drawn in a breach's fight, a corruption night's (the review of 2026-12-01: a wedding told mid-fight), or a cinematic.
    private static bool Quiet => HavenVisit.IsVisiting || WardBreachDirector.UnderWay || CinematicScreen.IsPlaying || InGameCinematic.IsPlaying
                                 || GameSession.Home == null || (CorruptionNights.Current != null && CorruptionNights.Current.IsActive);

    private void Look()
    {
        HavenTidingSettings settings = HavenTidingSettings.Current;
        if (Quiet || !HavenTidings.Begun(settings))
        {
            return;
        }

        SettlementState home = GameSession.Home;
        float hour = DayHour(AtmosphereConditions.Hour);
        // One at a time: while one asks, nothing new comes; left unanswered long enough, it settles with its quiet answer.
        if (home.TidingWaiting != null)
        {
            if (HavenTidings.HoursSince(home.DaysPassed, hour) - home.TidingWaitingSince >= settings.AnswerHours)
            {
                SettleQuietly(home, settings);
            }

            return;
        }

        // A drawn day whose hour came with nothing possible is let go (not drawn again every few seconds until something is).
        if (home.DaysPassed != passedDay && HavenTidings.DayBrings(home.DaysPassed, home.LastTidingDay, settings, out float at, out bool night) && hour >= at)
        {
            if (!Bring(HavenTidingTrigger.Rolled, night, settings))
            {
                passedDay = home.DaysPassed;
            }
        }
    }

    /// <summary>A corruption night's end brings its tiding (CorruptionNights: let through at dawn, or beaten back).</summary>
    public static void Trigger(HavenTidingTrigger trigger)
    {
        HavenTidingSettings settings = HavenTidingSettings.Current;
        if (Current == null || HavenVisit.IsVisiting || GameSession.Home == null || !HavenTidings.Begun(settings))
        {
            return;
        }

        Bring(trigger, true, settings);
    }

    // The tiding drawn among those possible now, done and told.
    private static bool Bring(HavenTidingTrigger trigger, bool night, HavenTidingSettings settings)
    {
        SettlementState home = GameSession.Home;
        StashStorage stash = GameSession.Stash;
        bool crops = false;
        foreach (StationQueue queue in home.Workshops.Queues)
        {
            crops |= Fields.Grows(queue) && !queue.IsIdle;
        }

        var possible = new List<HavenTidingDefinition>();
        foreach (HavenTidingDefinition tiding in settings.Tidings)
        {
            if (HavenTidings.Possible(tiding, trigger, night, home, stash, building => BuildingObject.CountStanding(building) > 0, crops))
            {
                possible.Add(tiding);
            }
        }

        int day = home.DaysPassed;
        HavenTidingDefinition chosen = HavenTidings.Pick(possible, HavenTidings.Roll(day, 20 + (ulong)trigger));
        if (chosen == null)
        {
            return false;
        }

        string line = HavenTidings.Come(chosen, home, stash, day * 97 + (int)trigger, DayHour(AtmosphereConditions.Hour), trigger == HavenTidingTrigger.Rolled);
        Tell(chosen, line);
        return true;
    }

    // A line on the screen and in the keeper's log; one that asks says where to answer it.
    private static void Tell(HavenTidingDefinition tiding, string line)
    {
        MessageKind kind = tiding.Tone == HavenTidingTone.Bad ? MessageKind.Warning : tiding.Tone == HavenTidingTone.Good ? MessageKind.Gain : MessageKind.Info;
        string answer = tiding.Asks ? $" It waits for your answer in the Keeper's view ({GameInput.KeyLabel(GameInput.KeeperView)})." : "";
        GameMessages.Post($"{tiding.DisplayName}: {line}{answer}", kind);
        HavenLog.Note($"{tiding.DisplayName}: {line}", tiding.Icon, HavenTidings.LastPlace, ownHaven: true);
    }

    // Unanswered too long: its first answer, the quiet one, given by itself.
    private static void SettleQuietly(SettlementState home, HavenTidingSettings settings)
    {
        HavenTidingDefinition tiding = settings.Find(home.TidingWaiting);
        string said = tiding != null && tiding.Choices.Count > 0 && HavenTidings.WhyNot(tiding.Choices[0], GameSession.Stash) == null
            ? HavenTidings.Answer(home, GameSession.Stash, settings, 0, home.DaysPassed * 31, DayHour(AtmosphereConditions.Hour))
            : null;
        if (said == null)
        {
            // Not even the quiet answer can be paid: it passes with nothing done.
            home.SetTidingWaiting(null, 0f);
            return;
        }

        GameMessages.Post($"{tiding.DisplayName}: {said}", MessageKind.Info);
        HavenLog.Note($"{tiding.DisplayName}: {said}", tiding.Icon, ownHaven: true);
    }
}
