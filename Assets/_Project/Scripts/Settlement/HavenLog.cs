using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What happened at home, for the keeper's log in the Keeper's view (Docs/KeepersViewResearch_2026-11-30.md Step 8, the light version:
/// RimWorld's letters as a short scroll to read, nothing to answer): a building raised, someone inspired at dawn, people gone hungry,
/// torches dark, the builders' work while away. The newest first, a few dozen at most; each where it happened, so the view can fly
/// there. Kept for the session in one's own Haven only (a friend's Haven tells its own keeper); not saved.
/// </summary>
public static class HavenLog
{
    public const int MostKept = 40;

    public readonly struct Entry
    {
        public Entry(string words, string icon, Vector3 at, bool hasPlace, int day, float hour)
        {
            Words = words;
            Icon = icon;
            At = at;
            HasPlace = hasPlace;
            Day = day;
            Hour = hour;
        }

        public string Words { get; }
        public string Icon { get; }
        public Vector3 At { get; }
        public bool HasPlace { get; }
        public int Day { get; }
        public float Hour { get; }
    }

    private static readonly List<Entry> Entries = new List<Entry>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Entries.Clear();

    /// <summary>Forgets the log (a new game, a load).</summary>
    public static void ForgetGame() => Entries.Clear();

    /// <summary>The entries, newest first.</summary>
    public static IReadOnlyList<Entry> All => Entries;

    /// <summary>
    /// Writes a line, at <paramref name="at"/> when given. What happens in the scene is one's own only at home (a friend's Haven tells its
    /// own keeper); <paramref name="ownHaven"/> marks a line about one's own Haven's state (a dawn passed, a foray come home, a custom),
    /// kept while visiting too.
    /// </summary>
    public static void Note(string words, string icon, Vector3? at = null, bool ownHaven = false)
    {
        if (string.IsNullOrEmpty(words) || (HavenVisit.IsVisiting && !ownHaven))
        {
            return;
        }

        if (HavenVisit.IsVisiting)
        {
            // A place in a friend's Haven means nothing for one's own.
            at = null;
        }

        Add(new Entry(words, icon, at ?? Vector3.zero, at.HasValue, GameSession.Home.DaysPassed, AtmosphereConditions.Hour));
    }

    /// <summary>Puts an entry at the top, dropping the oldest past MostKept. For tests too.</summary>
    public static void Add(Entry entry)
    {
        Entries.Insert(0, entry);
        if (Entries.Count > MostKept)
        {
            Entries.RemoveAt(Entries.Count - 1);
        }
    }

    /// <summary>"Day 4, 14:00".</summary>
    public static string When(Entry entry) => $"Day {entry.Day + 1}, {Mathf.FloorToInt(Mathf.Repeat(entry.Hour, 24f)):00}:00";
}
