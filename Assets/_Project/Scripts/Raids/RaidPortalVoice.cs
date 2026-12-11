using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The portal's voice on a raid (Docs/PortalRaidLines_2026-12-10.md, the user's answers of 2026-12-10): a line as the player arrives
/// (every visit to the raid but the character's first), as each danger stage begins, when the first stone is lit and when its portal opens
/// (another line while someone freed follows), as the clock runs out and as overtime's portals are about to close. The lines and their
/// timing are PortalVoiceSettings'. Each moment speaks at most once a raid; a line waits for talk and cinematics to end and is dropped
/// when it can't be said in time (PortalLineQueue); a line heard rests for the character's next raids (PortalLinesHeard, saved); nothing
/// is said while the player is down or once the raid is decided, nor in a boss encounter. Options › Audio › The Portal's Voice turns it
/// off. Each player's game speaks for its own portal: nothing is sent between games in co-op. Added by RaidDirector.Awake, so it ends
/// with the raid.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RaidDirector))]
public sealed class RaidPortalVoice : MonoBehaviour
{
    private readonly PortalLineQueue queue = new PortalLineQueue();
    private readonly List<PortalVoiceLine> dropped = new List<PortalVoiceLine>();
    private RaidDirector director;

    private void Awake() => director = GetComponent<RaidDirector>();

    private void OnEnable()
    {
        if (director == null)
        {
            return;
        }

        director.Began += OnBegan;
        director.StageChanged += OnStageChanged;
        director.OvertimeBegan += OnOvertimeBegan;
        director.OvertimeWarned += OnOvertimeWarned;
        ExtractionPoint.AnyLit += OnLit;
        ExtractionPoint.AnyPortalOpened += OnPortalOpened;
    }

    private void OnDisable()
    {
        ExtractionPoint.AnyLit -= OnLit;
        ExtractionPoint.AnyPortalOpened -= OnPortalOpened;
        if (director == null)
        {
            return;
        }

        director.Began -= OnBegan;
        director.StageChanged -= OnStageChanged;
        director.OvertimeBegan -= OnOvertimeBegan;
        director.OvertimeWarned -= OnOvertimeWarned;
    }

    // A character's first time in a raid is its cinematic's (or, together, its first sight): the portal waits for the next visit.
    private void OnBegan()
    {
        if (!director.IsFirstVisit)
        {
            Cue(PortalMoment.Arrival, 0, PortalVoiceSettings.Current.ArrivalDelay);
        }
    }

    // index: the stages begun, 1 the first. A raid joined inside a stage gets no event, so no line.
    private void OnStageChanged(int index, RaidStage stage) => Cue(PortalMoment.Stage, index, PortalVoiceSettings.Current.StageDelay);

    private void OnOvertimeBegan() => Cue(PortalMoment.Overtime, 0, 0f);

    private void OnOvertimeWarned(float secondsLeft)
    {
        if (secondsLeft <= PortalVoiceSettings.Current.ClosingWarning)
        {
            Cue(PortalMoment.OvertimeClosing, 0, 0f);
        }
    }

    // A boss encounter's arrival stone turns back rather than lighting the way home: not the moment this line is for.
    private void OnLit(ExtractionPoint stone)
    {
        if (stone != null && !stone.TurnsBack)
        {
            Cue(PortalMoment.ExitLit, 0, 0f);
        }
    }

    private void OnPortalOpened(ExtractionPoint stone) => Cue(PortalMoment.PortalOpen, 0, 0f, SomeoneFreedFollows());

    private void Cue(PortalMoment moment, int stage, float delay, bool someoneFreed = false)
    {
        RaidSession session = director.Session;
        if (session == null || session.Definition == null || session.Definition.IsEncounter || !queue.Claim(moment, stage) || !GameOptions.PortalVoice.On)
        {
            return;
        }

        PortalVoiceSettings settings = PortalVoiceSettings.Current;
        if (!settings.TryPick(moment, session.Definition, stage, someoneFreed, out PortalVoiceLine line))
        {
            return;
        }

        if (GameSession.Progress.PortalHeard.Rests(line.id, GameSession.Progress.Journal.RaidsEver, settings.RestRaids))
        {
            PortalLines.Log(line.id, false, "resting");
            return;
        }

        queue.Add(line, Time.time + delay);
    }

    private void Update()
    {
        if (queue.Count == 0)
        {
            return;
        }

        string gone = !GameOptions.PortalVoice.On ? "switched off" : director.IsDecided ? "raid over" : !PortalLines.CanHear(director.Player) ? "player down" : null;
        if (gone != null)
        {
            queue.DropAll(dropped);
            LogDropped(gone);
            return;
        }

        PortalVoiceSettings settings = PortalVoiceSettings.Current;
        bool talking = DialogueBox.BarkWouldInterrupt || GamePause.IsPaused;
        if (queue.TryNext(Time.time, talking, settings.WaitSeconds, settings.GapSeconds, dropped, out PortalLineQueue.Due due))
        {
            if (PortalLines.Say(due.Line.text))
            {
                queue.Said(Time.time);
                GameSession.Progress.PortalHeard.Note(due.Line.id, GameSession.Progress.Journal.RaidsEver);
                PortalLines.Log(due.Line.id, true, director.Session.Definition.Id);
            }
            else
            {
                dropped.Add(due.Line);
            }
        }

        LogDropped("talking");
    }

    private void LogDropped(string why)
    {
        foreach (PortalVoiceLine line in dropped)
        {
            PortalLines.Log(line.id, false, why);
        }

        dropped.Clear();
    }

    // The portal opened with someone freed at the player's heels: its line teaches sending them home first (HomewardSpot). Once a raid.
    private static bool SomeoneFreedFollows()
    {
        foreach (RescuableTraveler freed in FindObjectsByType<RescuableTraveler>(FindObjectsInactive.Exclude))
        {
            if (freed != null && freed.IsFollowing)
            {
                return true;
            }
        }

        return false;
    }
}
