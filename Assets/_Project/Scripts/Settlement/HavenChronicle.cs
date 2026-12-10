using System.Collections.Generic;

/// <summary>
/// The Haven window's Chronicle tab (Docs/BaseProgressionReview_2026-12-08.md R4): the Haven's milestones (SettlementState.Chronicle,
/// written by HavenMilestones) as a timeline, a shelf a day, newest first, each with its picture: the "look how far we've come" that
/// Valheim's trophy wall and RimWorld's history give. Over them, the Lately shelf: the home log's last few days (HavenLog; the user's
/// answer 20, 2026-12-10), what happened at home since, milestones among it. Plain data read fresh, for HavenListPage to draw.
/// </summary>
public static class HavenChronicle
{
    /// <summary>The home log's last few days of <paramref name="home"/> (Lately, when there is any), then its milestones, a shelf a day,
    /// newest first.</summary>
    public static List<HavenShelf> Read(IHavenView home, PlayerCrafting crafting)
    {
        var shelves = new List<HavenShelf>();
        if (home is not SettlementState settlement)
        {
            return shelves;
        }

        // A friend's Haven shows none: the host's word doesn't carry their log (HavenSync).
        HavenShelf lately = HavenLog.Shelf(HavenLog.LatelyShelf, settlement.HomeLog,
            HavenLog.LatelyFrom(settlement.DaysPassed, KeeperViewSettings.Current.LatelyDays));
        if (lately.Entries.Count > 0)
        {
            shelves.Add(lately);
        }

        HavenShelf day = null;
        int shelfDay = int.MinValue;
        IReadOnlyList<HavenMoment> moments = settlement.Chronicle;
        for (int i = moments.Count - 1; i >= 0; i--)
        {
            HavenMoment moment = moments[i];
            if (day == null || moment.Day != shelfDay)
            {
                shelfDay = moment.Day;
                day = new HavenShelf(moment.Day <= 0 ? "The first day" : $"Day {moment.Day + 1}");
                shelves.Add(day);
            }

            var entry = new HavenEntry
            {
                Key = "moment:" + i,
                Name = moment.Title,
                Line = moment.Line,
                Description = moment.Line,
                Status = moment.Day <= 0 ? "The first day" : $"Day {moment.Day + 1}",
                Icon = HavenMilestones.PictureOf(moment.Picture, crafting),
                State = HavenEntryState.Good,
            };
            day.Entries.Add(entry);
        }

        return shelves;
    }

    /// <summary>The line over the tab: how many milestones, over how many days.</summary>
    public static string Summary(IHavenView home)
    {
        if (!(home is SettlementState settlement) || settlement.Chronicle.Count == 0)
        {
            return "The Haven's story, as it is made.";
        }

        int count = settlement.Chronicle.Count;
        int days = settlement.DaysPassed - settlement.Chronicle[0].Day + 1;
        return $"{count} milestone{(count == 1 ? "" : "s")} in {days} day{(days == 1 ? "" : "s")}.";
    }
}
