using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>How the Haven stood one morning: a few numbers for its trends (UI gap F4). Serializable: kept in the save as it is.</summary>
[Serializable]
public struct HavenDay
{
    public int Day;
    /// <summary>Days the food in the chests feeds those at home (-1 before meals are expected, 99 for plenty).</summary>
    public int FoodDays;
    public int StashUsed;
    public int StashOpen;
    public int Renown;
    public int Home;
    public int Beds;
    /// <summary>How many at home are in low spirits, and how many bright.</summary>
    public int Low;
    public int Bright;
}

/// <summary>
/// One milestone in the Haven's chronicle (HavenMilestones, Docs/BaseProgressionReview_2026-12-08.md R4): the day it came, what it was and
/// a line on it, and its picture as a key (HavenMilestones.PictureOf: "building:&lt;asset&gt;", "portal", "rank", "breach"). Serializable:
/// kept in the save as it is.
/// </summary>
[Serializable]
public struct HavenMoment
{
    public int Day;
    public string Title;
    public string Line;
    public string Picture;
    /// <summary>What it was the first of ("raised:Smithy", "tier:Smithy:3", "portal:4"), so it is marked once (HavenMilestones). Empty in
    /// older saves.</summary>
    public string Key;
}

/// <summary>
/// The Haven's history (UI gap F4, the UI review of 2026-12-07; Frostpunk and Manor Lords show how things trend, here only today's
/// numbers were known): each dawn (HavenDawn) the morning's numbers go into SettlementState.History, the last
/// <see cref="SettlementState.HistoryDays"/> kept and saved. The overview's gauges read today against the days before.
/// </summary>
public static class HavenHistory
{
    /// <summary>Takes the morning's numbers into <paramref name="home"/>'s history.</summary>
    public static void Record(SettlementState home)
    {
        if (home != null)
        {
            home.RecordDay(Now(home));
        }
    }

    /// <summary>The numbers as they stand now (the day after the last dawn).</summary>
    public static HavenDay Now(IHavenView home)
    {
        KeeperReadouts.StashSlots(out int used, out int open);
        var day = new HavenDay
        {
            Day = home.DaysPassed,
            FoodDays = KeeperReadouts.FoodDays(),
            StashUsed = used,
            StashOpen = open,
            // Read from the Haven's standing buildings: a dawn passed on a raid keeps the last morning's.
            Renown = Place.AtHome || home.History.Count == 0 ? HavenRenown.Compute(new List<HavenRenown.Part>()) : home.History[home.History.Count - 1].Renown,
            Beds = home.Beds,
        };

        foreach (ResidentRecord record in home.Residents)
        {
            if (record?.Resident == null || record.IsAway)
            {
                continue;
            }

            day.Home++;
            Spirits spirits = ResidentSpirits.Cached(record);
            day.Low += spirits == Spirits.Low ? 1 : 0;
            day.Bright += spirits == Spirits.Bright ? 1 : 0;
        }

        return day;
    }

    /// <summary>One number across the kept days, oldest first, then <paramref name="today"/>'s (the overview's sparklines).</summary>
    public static List<float> Series(IReadOnlyList<HavenDay> days, HavenDay today, Func<HavenDay, float> pick)
    {
        var series = new List<float>();
        foreach (HavenDay day in days)
        {
            if (day.Day != today.Day)
            {
                series.Add(pick(day));
            }
        }

        series.Add(pick(today));
        return series;
    }

    /// <summary>Which way a series has gone over its last few points: +1 up, -1 down, 0 about level (within <paramref name="level"/>).</summary>
    public static int Trend(IReadOnlyList<float> series, float level)
    {
        if (series == null || series.Count < 2)
        {
            return 0;
        }

        float from = series[Mathf.Max(0, series.Count - 4)];
        float to = series[series.Count - 1];
        return to - from > level ? 1 : from - to > level ? -1 : 0;
    }
}
