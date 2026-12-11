using System.Collections.Generic;

/// <summary>
/// A raid's portal lines waiting to be said (RaidPortalVoice; Docs/PortalRaidLines_2026-12-10.md §5): each moment claims its turn once a
/// raid (a stage by its number), a line is due a moment after its cue, never over talk, and the portal's own lines keep a gap between
/// them. A line that can't be said within the wait is dropped for the raid. Plain C#, tested in PortalVoiceTests.
/// </summary>
public sealed class PortalLineQueue
{
    /// <summary>A line and when it is due (Time.time).</summary>
    public struct Due
    {
        public PortalVoiceLine Line;
        public float At;
    }

    private readonly HashSet<int> claimed = new HashSet<int>();
    private readonly List<Due> waiting = new List<Due>();
    private float lastSaidAt = float.NegativeInfinity;

    /// <summary>Lines waiting.</summary>
    public int Count => waiting.Count;

    /// <summary>True the first time <paramref name="moment"/> comes this raid (stages each by <paramref name="stage"/>): only then may
    /// its line be said. The first stone lit speaks, the second doesn't, whatever became of the first's line.</summary>
    public bool Claim(PortalMoment moment, int stage) => claimed.Add((int)moment * 1000 + stage);

    /// <summary>Waits <paramref name="line"/> to be said from <paramref name="at"/>.</summary>
    public void Add(PortalVoiceLine line, float at) => waiting.Add(new Due { Line = line, At = at });

    /// <summary>The portal said a line at <paramref name="now"/>: the next waits the gap.</summary>
    public void Said(float now) => lastSaidAt = now;

    /// <summary>
    /// The line to say at <paramref name="now"/>, taken off the queue: the first due while nobody is <paramref name="talking"/> and the
    /// portal's last line began <paramref name="gap"/> seconds ago or more. A due line kept waiting longer than <paramref name="wait"/>
    /// seconds is dropped into <paramref name="dropped"/>. False when none is to be said now.
    /// </summary>
    public bool TryNext(float now, bool talking, float wait, float gap, List<PortalVoiceLine> dropped, out Due due)
    {
        bool held = talking || now - lastSaidAt < gap;
        for (int i = 0; i < waiting.Count; i++)
        {
            Due line = waiting[i];
            if (now < line.At)
            {
                continue;
            }

            if (held)
            {
                if (now - line.At > wait)
                {
                    dropped?.Add(line.Line);
                    waiting.RemoveAt(i--);
                }

                continue;
            }

            waiting.RemoveAt(i);
            due = line;
            return true;
        }

        due = default;
        return false;
    }

    /// <summary>Drops every waiting line into <paramref name="dropped"/> (the raid is decided, the player is down).</summary>
    public void DropAll(List<PortalVoiceLine> dropped)
    {
        foreach (Due line in waiting)
        {
            dropped?.Add(line.Line);
        }

        waiting.Clear();
    }
}
