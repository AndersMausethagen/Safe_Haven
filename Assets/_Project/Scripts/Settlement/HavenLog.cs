using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The home log: what happened at home, in one list (Docs/KeepersViewResearch_2026-11-30.md Step 8, the light version: RimWorld's letters
/// as a short scroll to read, nothing to answer). Since the user's answer 20 (2026-12-10; Docs/GameplaySystemsAnalysis_2026-12-10.md
/// people-9 and coop-12) it is the one home log, saved with the Haven (SettlementState.HomeLog), and the home feeds write into it: the
/// keeper's own lines (a building raised, someone hungry, torches dark, the builders' work while away, customs, oaths, tidings, forays),
/// the people's news as it is told (PeopleNews, an inspired morning among it), what the homecoming card told of the time away (Homecoming:
/// a gift, a visitor, a happening, what the people made) and the Haven's milestones (HavenMilestones; the Chronicle keeps them too). Each
/// feed still shows where it did. The newest first, Keeper View Settings › Log Lines at most; each where it happened when it has a place,
/// so the Keeper's view can fly there. Read in three places, never copied: the keeper's log (L), the Chronicle's Lately shelf and the
/// journal's Messages › At home. One's own Haven only (a friend's Haven tells its own keeper, and the host's word doesn't carry it).
/// </summary>
public static class HavenLog
{
    /// <summary>The journal's Messages shelf the home log is on: its At home filter (JournalWindow).</summary>
    public const string AtHomeShelf = "At home";

    /// <summary>The Chronicle tab's top shelf: the home log's last few days (HavenChronicle).</summary>
    public const string LatelyShelf = "Lately";

    /// <summary>A milestone's picture in the log.</summary>
    public const string MilestoneIcon = "Star";

    /// <summary>The most lines the log keeps (Keeper View Settings › Log Lines).</summary>
    public static int MostKept => KeeperViewSettings.Current.LogLines;

    /// <summary>One line of the log. Serializable: kept in the save as it is. An hour below 0 isn't known (a line begun from an older save).</summary>
    [Serializable]
    public struct Entry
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

        public string Words;
        public string Icon;
        public Vector3 At;
        public bool HasPlace;
        public int Day;
        public float Hour;
    }

    /// <summary>One's own Haven's log, newest first.</summary>
    public static IReadOnlyList<Entry> All => GameSession.Home.HomeLog;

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

    /// <summary>Puts an entry at the top of one's own Haven's log, dropping the oldest past MostKept.</summary>
    public static void Add(Entry entry) => Add(GameSession.Home, entry);

    /// <summary>Puts an entry at the top of <paramref name="home"/>'s log, dropping the oldest past MostKept (tests too). The same words
    /// as the line on top, the same day, are that line: two feeds telling one thing make one line.</summary>
    public static void Add(SettlementState home, Entry entry)
    {
        if (home == null || (home.HomeLog.Count > 0 && home.HomeLog[0].Day == entry.Day && home.HomeLog[0].Words == entry.Words))
        {
            return;
        }

        home.NoteInLog(entry, MostKept);
    }

    /// <summary>"Day 4, 14:00"; "Day 4" when the hour isn't known.</summary>
    public static string When(Entry entry) =>
        entry.Hour < 0f ? $"Day {entry.Day + 1}" : $"Day {entry.Day + 1}, {Mathf.FloorToInt(Mathf.Repeat(entry.Hour, 24f)):00}:00";

    /// <summary>A milestone as a line of the log: "Hamlet: Someone lives here now." (its title alone when it has no line).</summary>
    public static string LineOf(HavenMoment moment) =>
        string.IsNullOrWhiteSpace(moment.Line) ? $"{moment.Title}." : $"{moment.Title}: {moment.Line}";

    /// <summary>
    /// A save from before the log was kept (2026-12-10; SaveMapper) begins it from the Haven's newest milestones, the one home feed that
    /// was saved then (the Chronicle): the keeper's log, the people's news and the homecoming lines lived for a session only.
    /// </summary>
    public static void BeginFromChronicle(SettlementState home)
    {
        if (home == null || home.HomeLog.Count > 0)
        {
            return;
        }

        int most = MostKept;
        IReadOnlyList<HavenMoment> moments = home.Chronicle;
        // Oldest first, so the newest ends on top.
        for (int i = Mathf.Max(0, moments.Count - most); i < moments.Count; i++)
        {
            home.NoteInLog(new Entry(LineOf(moments[i]), MilestoneIcon, Vector3.zero, false, moments[i].Day, -1f), most);
        }
    }

    /// <summary>The first day the Chronicle's Lately shelf shows when today is <paramref name="today"/>: the last <paramref name="days"/>
    /// Haven days, today among them (Keeper View Settings › Lately Days).</summary>
    public static int LatelyFrom(int today, int days) => today - Mathf.Max(1, days) + 1;

    /// <summary>
    /// The log's lines (from <paramref name="fromDay"/> on) as a shelf of a window's list (HavenListPage): the Chronicle's Lately, the
    /// journal's At home. Newest first; each its picture, its words and when.
    /// </summary>
    public static HavenShelf Shelf(string title, IReadOnlyList<Entry> entries, int fromDay = int.MinValue)
    {
        var shelf = new HavenShelf(title);
        if (entries == null)
        {
            return shelf;
        }

        UIStyle style = UIStyle.Current;
        foreach (Entry entry in entries)
        {
            if (entry.Day < fromDay)
            {
                continue;
            }

            shelf.Entries.Add(new HavenEntry
            {
                Key = $"log:{entry.Day}:{entry.Hour:0.###}:{entry.Words}",
                Name = entry.Words,
                Line = When(entry),
                Icon = style.Icon(entry.Icon),
                IconTint = HearthKit.IconColour(entry.Icon),
                State = HavenEntryState.Good,
                Description = "", // the line says it all; the detail shows it as its title
            });
        }

        return shelf;
    }
}
