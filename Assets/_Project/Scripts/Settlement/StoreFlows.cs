using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What comes into the chests and goes out of them at home, over the last game day (the Keeper's view's flows,
/// Docs/KeepersViewResearch_2026-11-30.md Step 4: "+12 / −8 a day" on the stores strip). Made: a worker's finished work carried to the
/// chests, the logs and stone from rings and marks. Used: a worker's inputs as a craft starts, breakfast, the torches' charcoal. What the
/// player brings home or takes isn't the Haven's own flow and isn't counted. Only what happens in one's own Haven while it is the scene is
/// counted (a raid's away results come at once and would read as one huge hour); a rolling day of hourly buckets, not saved: it fills
/// again within a day.
/// </summary>
public static class StoreFlows
{
    public const int HoursKept = 24;

    private static readonly Dictionary<string, Track> Tracks = new Dictionary<string, Track>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Tracks.Clear();

    /// <summary>Forgets every flow (a new game, a load).</summary>
    public static void ForgetGame() => Tracks.Clear();

    /// <summary>
    /// The hour now, counted from dawn so it only ever grows: the day count turns at dawn (HavenDawn), so a plain day × 24 + hour would
    /// step back at midnight.
    /// </summary>
    public static int HourNow => HourOf(GameSession.Home.DaysPassed, AtmosphereConditions.Hour, DawnHour);

    /// <summary>The hour of day the day count turns (HavenDawn.Hour, which Seasons and DayNightCycle pass dawns at).</summary>
    public const float DawnHour = HavenDawn.Hour;

    /// <summary>An hour stamp that only grows across midnight: days since the start, and hours since that day's dawn. Pure, for tests.</summary>
    public static int HourOf(int days, float hour, float dawn) => days * HoursKept + Mathf.FloorToInt(Mathf.Repeat(hour - dawn, HoursKept));

    /// <summary>Something finished and put in the chests at home.</summary>
    public static void Made(ItemDefinition item, int amount)
    {
        if (Counts(item, amount))
        {
            Note(item.Id, amount, 0, HourNow);
        }
    }

    /// <summary>Something used up from the chests at home.</summary>
    public static void Used(ItemDefinition item, int amount)
    {
        if (Counts(item, amount))
        {
            Note(item.Id, 0, amount, HourNow);
        }
    }

    /// <summary>Adds <paramref name="made"/> and <paramref name="used"/> of <paramref name="id"/> at hour <paramref name="hour"/>. For tests too.</summary>
    public static void Note(string id, int made, int used, int hour)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        if (!Tracks.TryGetValue(id, out Track track))
        {
            Tracks[id] = track = new Track();
        }

        int slot = ((hour % HoursKept) + HoursKept) % HoursKept;
        if (track.Stamp[slot] != hour)
        {
            track.Stamp[slot] = hour;
            track.Made[slot] = 0;
            track.Used[slot] = 0;
        }

        track.Made[slot] += Mathf.Max(0, made);
        track.Used[slot] += Mathf.Max(0, used);
    }

    /// <summary>What came in and went out of <paramref name="item"/> over the last day. False when nothing moved.</summary>
    public static bool Day(ItemDefinition item, out int made, out int used) => Day(item != null ? item.Id : null, HourNow, out made, out used);

    /// <summary>The same for an id at hour <paramref name="now"/>. Pure over what was noted, for tests.</summary>
    public static bool Day(string id, int now, out int made, out int used)
    {
        made = 0;
        used = 0;
        if (string.IsNullOrEmpty(id) || !Tracks.TryGetValue(id, out Track track))
        {
            return false;
        }

        for (int i = 0; i < HoursKept; i++)
        {
            int age = now - track.Stamp[i];
            if (age >= 0 && age < HoursKept)
            {
                made += track.Made[i];
                used += track.Used[i];
            }
        }

        return made > 0 || used > 0;
    }

    /// <summary>"+12 / −8 a day", "+12 a day", "−8 a day", or empty when nothing moved.</summary>
    public static string Words(int made, int used) =>
        made > 0 && used > 0 ? $"+{made} / −{used} a day" : made > 0 ? $"+{made} a day" : used > 0 ? $"−{used} a day" : "";

    // At home in one's own Haven, and something real.
    private static bool Counts(ItemDefinition item, int amount) =>
        item != null && amount > 0 && Place.AtHome && !HavenVisit.IsVisiting;

    // An item's last day by the hour. Below ForgetGame, which SharedStateTests reads as the last class's above it.
    private sealed class Track
    {
        public readonly int[] Made = new int[HoursKept];
        public readonly int[] Used = new int[HoursKept];
        public readonly int[] Stamp = new int[HoursKept];

        public Track()
        {
            for (int i = 0; i < HoursKept; i++)
            {
                Stamp[i] = int.MinValue;
            }
        }
    }
}
