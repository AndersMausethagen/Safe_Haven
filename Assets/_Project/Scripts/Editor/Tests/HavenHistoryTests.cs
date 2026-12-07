using NUnit.Framework;
using UnityEngine;

/// <summary>The Haven's history (UI gap F4): a morning's numbers kept for the last fortnight, saved, and read as trends.</summary>
public sealed class HavenHistoryTests
{
    [Test]
    public void TheHistory_KeepsAFortnight_OneMorningADay()
    {
        var home = new SettlementState();
        for (int day = 0; day < SettlementState.HistoryDays + 5; day++)
        {
            home.RecordDay(new HavenDay { Day = day, FoodDays = day });
        }

        Assert.AreEqual(SettlementState.HistoryDays, home.History.Count, "the oldest give way");
        Assert.AreEqual(5, home.History[0].Day, "oldest first");
        home.RecordDay(new HavenDay { Day = SettlementState.HistoryDays + 4, FoodDays = 1 });
        Assert.AreEqual(SettlementState.HistoryDays, home.History.Count, "a day recorded again replaces itself");
        Assert.AreEqual(1, home.History[home.History.Count - 1].FoodDays);
    }

    [Test]
    public void TheHistory_IsSavedWithTheHome()
    {
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        var home = new SettlementState();
        home.RecordDay(new HavenDay { Day = 3, FoodDays = 6, StashUsed = 40, StashOpen = 80, Renown = 120, Home = 4, Beds = 5, Low = 1 });
        home.RecordDay(new HavenDay { Day = 4, FoodDays = 4, StashUsed = 44, StashOpen = 80, Renown = 130, Home = 5, Beds = 5, Bright = 2 });

        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);

        Assert.AreEqual(2, back.History.Count);
        Assert.AreEqual(6, back.History[0].FoodDays);
        Assert.AreEqual(130, back.History[1].Renown);
        Assert.AreEqual(2, back.History[1].Bright);
    }

    [Test]
    public void ATrend_ReadsTheLastFewMornings()
    {
        Assert.AreEqual(-1, HavenHistory.Trend(new[] { 9f, 8f, 6f, 4f }, 0.5f), "food running down");
        Assert.AreEqual(1, HavenHistory.Trend(new[] { 100f, 110f, 130f }, 0.5f), "renown climbing");
        Assert.AreEqual(0, HavenHistory.Trend(new[] { 5f, 5.2f, 5f }, 0.5f), "about level");
        Assert.AreEqual(0, HavenHistory.Trend(new[] { 5f }, 0.5f), "one morning is no trend");

        var series = HavenHistory.Series(new[] { new HavenDay { Day = 1, Renown = 10 }, new HavenDay { Day = 2, Renown = 20 } },
            new HavenDay { Day = 2, Renown = 25 }, day => day.Renown);
        CollectionAssert.AreEqual(new[] { 10f, 25f }, series, "today stands in for its own morning");
    }
}
