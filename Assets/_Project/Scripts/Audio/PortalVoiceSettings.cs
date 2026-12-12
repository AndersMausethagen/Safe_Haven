using System.Collections.Generic;
using UnityEngine;

/// <summary>When one of the portal's own lines is said (PortalVoiceSettings › Lines).</summary>
public enum PortalMoment
{
    /// <summary>A raid's clock starts, on every visit to that raid but this character's first (RaidDirector.Began).</summary>
    Arrival,
    /// <summary>A danger stage begins (RaidDirector.StageChanged); the line's Stage says which.</summary>
    Stage,
    /// <summary>The first stone lit on a raid (ExtractionPoint.AnyLit). A boss encounter's arrival stone never counts.</summary>
    ExitLit,
    /// <summary>The first portal a full hold opens on a raid (ExtractionPoint.AnyPortalOpened).</summary>
    PortalOpen,
    /// <summary>The clock runs out and a portal opens at every stone (RaidDirector.OvertimeBegan).</summary>
    Overtime,
    /// <summary>Overtime's portals are about to close (RaidDirector.OvertimeWarned, at Closing Warning seconds or less).</summary>
    OvertimeClosing,
    /// <summary>A long stay at home while someone still waits to be rescued (PortalHomeVoice).</summary>
    HomeStay,
    /// <summary>The first time a character comes up against the edge of the Haven's world (WorldEdge).</summary>
    WorldEdge,
}

/// <summary>One line of the portal's own: when it is said, where, and the words. Its recording is found by the words, as every line's
/// is (VoiceBank): the voice harvest reads these (DialogueVoices) so Safe Haven › Voice Lines speaks them in the portal's voice.</summary>
[System.Serializable]
public struct PortalVoiceLine
{
    [Tooltip("A stable name for the line (\"arrive-woods\"): the playtest log and the rest rule know it by this. Give new words a new id.")]
    public string id;
    public PortalMoment moment;
    [Tooltip("The raid (biome) it is said in. Empty: every raid. A line for the raid is chosen over one for every raid.")]
    public RaidDefinition raid;
    [Tooltip("Stage lines: the danger stage it greets, 1 the first.")]
    [Min(0)] public int stage;
    [Tooltip("Portal Open lines: said only while someone freed follows the player, and then over a line without it (it teaches sending " +
             "them home first).")]
    public bool someoneFreed;
    [Tooltip("The words, in italics (<i>...</i>) and on one line: a line break cuts the recording into parts.")]
    [TextArea(2, 4)] public string text;
    [Tooltip("Optional: a recording placed by hand. Safe Haven › Voice Lines › Add to the game puts it in the voice bank for these words, " +
             "in place of a generated one. Empty: the voice tool speaks the line like every line of the portal's.")]
    public AudioClip clip;
}

/// <summary>
/// The portal's voice beyond its menu (Docs/PortalRaidLines_2026-12-10.md and DeepDive2_FirstTwoHours_2026-12-10.md question 3, the
/// user's answers of 2026-12-10): its lines on raids (as the player arrives, as the danger grows, when a stone is lit and its portal opens,
/// as the clock runs out) and its one line at home during a long stay while someone waits to be rescued, with when and how often they
/// are said. Said by RaidPortalVoice and PortalHomeVoice, through the dialogue box as the portal ("The Portal"), so they are subtitled and
/// voiced like its other lines. A new biome gets its lines by adding rows. Options › Audio › The Portal's Voice turns them all off.
/// Without this asset nothing is said.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Audio/Portal Voice Settings", fileName = "PortalVoiceSettings")]
public sealed class PortalVoiceSettings : GameSettings<PortalVoiceSettings>
{
    [Tooltip("Every line, each with its moment. Each moment speaks at most once a raid; a raid's own line is chosen over one for every raid.")]
    [SerializeField] private List<PortalVoiceLine> lines = new List<PortalVoiceLine>();

    [Header("How often")]
    [Tooltip("A raid line heard rests for this many of the character's next raids (the user, 2026-12-10: two). 0: said on every raid.")]
    [SerializeField, Min(0)] private int restRaids = 2;
    [Tooltip("Seconds a due raid line waits for talk, a cinematic or the portal's last line to end; then it is dropped for the raid and " +
             "not counted as heard.")]
    [SerializeField, Min(0f)] private float waitSeconds = 10f;
    [Tooltip("Seconds between the starts of two of the portal's raid lines.")]
    [SerializeField, Min(0f)] private float gapSeconds = 15f;

    [Header("When")]
    [Tooltip("Seconds after the clock starts that the arrival line is due: after the raid's name has shown.")]
    [SerializeField, Min(0f)] private float arrivalDelay = 3f;
    [Tooltip("Seconds after a danger stage begins (its stinger) that its line is due.")]
    [SerializeField, Min(0f)] private float stageDelay = 2f;
    [Tooltip("Overtime's portals-closing line is said at the first warning with this many seconds left or fewer.")]
    [SerializeField, Min(0f)] private float closingWarning = 30f;
    [Tooltip("Minutes at home (played, the game in focus) before the home line may be said, once a stay, while someone waits to be rescued.")]
    [SerializeField, Min(0f)] private float homeStayMinutes = 15f;

    public IReadOnlyList<PortalVoiceLine> Lines => lines;
    public int RestRaids => restRaids;
    public float WaitSeconds => waitSeconds;
    public float GapSeconds => gapSeconds;
    public float ArrivalDelay => arrivalDelay;
    public float StageDelay => stageDelay;
    public float ClosingWarning => closingWarning;
    public float HomeStaySeconds => homeStayMinutes * 60f;

    /// <summary>This asset's line for a moment (see <see cref="Pick"/>).</summary>
    public bool TryPick(PortalMoment moment, RaidDefinition raid, int stage, bool someoneFreed, out PortalVoiceLine line) =>
        Pick(lines, moment, raid, stage, someoneFreed, out line);

    /// <summary>
    /// The line for <paramref name="moment"/> in <paramref name="raid"/> (null: none, at home): of the lines with an id and words for
    /// that moment (a stage line for that <paramref name="stage"/>), one for someone freed when <paramref name="someoneFreed"/> (never
    /// otherwise), then one for that raid, over one for every raid; the first in the list of equals. False when none fits.
    /// </summary>
    public static bool Pick(IReadOnlyList<PortalVoiceLine> lines, PortalMoment moment, RaidDefinition raid, int stage, bool someoneFreed,
        out PortalVoiceLine line)
    {
        line = default;
        int best = -1;
        for (int i = 0; lines != null && i < lines.Count; i++)
        {
            PortalVoiceLine candidate = lines[i];
            if (candidate.moment != moment || string.IsNullOrWhiteSpace(candidate.id) || string.IsNullOrWhiteSpace(candidate.text)
                || (moment == PortalMoment.Stage && candidate.stage != stage) || (candidate.someoneFreed && !someoneFreed))
            {
                continue;
            }

            bool forRaid = candidate.raid != null;
            if (forRaid && !SameRaid(candidate.raid, raid))
            {
                continue;
            }

            int score = (candidate.someoneFreed ? 2 : 0) + (forRaid ? 1 : 0);
            if (score > best)
            {
                best = score;
                line = candidate;
            }
        }

        return best >= 0;
    }

    private static bool SameRaid(RaidDefinition a, RaidDefinition b) => b != null && (a == b || a.Id == b.Id);
}
