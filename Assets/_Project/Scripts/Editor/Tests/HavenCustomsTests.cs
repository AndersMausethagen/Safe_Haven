using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The Haven's customs and the keeper's log (Docs/KeepersViewResearch_2026-11-30.md Steps 7 and 8, the light versions): a custom is
/// earned at each rank from the first one set, offered a few at a time in turn, kept for good and saved; each custom in the data is a
/// trade (it gives something and costs something); customs move breakfasts and spirits; the log keeps the newest few dozen.
/// </summary>
public sealed class HavenCustomsTests
{
    private static ContentDatabase Content => Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);

    [Test]
    public void ACustom_IsEarnedAtEachRank_FromTheFirstOneSet()
    {
        Assert.AreEqual(0, HavenCustoms.Earned(1, 2, 6), "before the first rank that settles one");
        Assert.AreEqual(1, HavenCustoms.Earned(2, 2, 6));
        Assert.AreEqual(3, HavenCustoms.Earned(4, 2, 6));
        Assert.AreEqual(2, HavenCustoms.Earned(9, 2, 2), "never more than there are");
    }

    [Test]
    public void EveryCustom_IsATrade_AndCanBeFound()
    {
        HavenSettings settings = HavenSettings.Current;
        Assert.GreaterOrEqual(settings.Customs.Count, settings.CustomsOffered, "enough to choose between");
        foreach (HavenCustomDefinition custom in settings.Customs)
        {
            Assert.IsNotNull(custom);
            // Each effect read as good (+) or bad (-) for the Haven: more hours, spirits, comfort and speed are good; more eaten is a cost.
            float[] effects = { custom.WorkHours, custom.SpiritSteps, -custom.HungerShare, custom.Comfort, custom.WorkSpeed * 10f };
            Assert.IsTrue(effects.Any(e => e > 0f), $"{custom.name} gives something");
            Assert.IsTrue(effects.Any(e => e < 0f), $"{custom.name} costs something: a custom is a trade (the user's answer 2)");
            Assert.IsFalse(string.IsNullOrWhiteSpace(custom.Gives) || string.IsNullOrWhiteSpace(custom.Costs), $"{custom.name} says what it gives and costs");
            Assert.IsNotNull(UIStyle.Current.Icon(custom.Icon), $"{custom.name}'s icon {custom.Icon} is in the UI style");
            Assert.AreSame(custom, HavenCustoms.Find(custom.Id, settings));
        }

        Assert.AreEqual(settings.Customs.Count, settings.Customs.Select(c => c.Id).Distinct().Count(), "ids are unique");
    }

    [Test]
    public void TheOffer_TurnsThroughTheList_AndAChoiceIsKeptAndSaved()
    {
        HavenSettings settings = HavenSettings.Current;
        var home = new SettlementState();
        Assert.IsEmpty(HavenCustoms.Offered(home, settings), "the camp owes none");

        home.ReachHavenRank(settings.CustomsFromRank);
        Assert.IsFalse(HavenCustoms.Offered(home, settings).Any(c => c.HungerShare != 0f), "before the Kitchen, no custom that moves breakfasts");
        home.NoteBuilt(HomeLifeSettings.Current.MealsFrom, 1);
        var first = HavenCustoms.Offered(home, settings);
        Assert.AreEqual(settings.CustomsOffered, first.Count);
        home.AddCustom(first[0].Id);
        Assert.AreEqual(0, HavenCustoms.Owed(home, settings), "one a rank");

        home.ReachHavenRank(settings.CustomsFromRank + 1);
        var second = HavenCustoms.Offered(home, settings);
        CollectionAssert.DoesNotContain(second, first[0], "a custom kept isn't offered again");
        Assert.IsTrue(second.Except(first).Any(), "the next offer reaches further down the list");

        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), Content);
        CollectionAssert.AreEqual(home.Customs, back.Customs);
    }

    [Test]
    public void Customs_MoveBreakfastsAndSpirits()
    {
        HavenSettings settings = HavenSettings.Current;
        HavenCustomDefinition hungrier = settings.Customs.First(c => c.HungerShare > 0f);
        HavenCustomDefinition gloomier = settings.Customs.First(c => c.SpiritSteps < 0);
        var home = new SettlementState();
        HomeLifeSettings meals = HomeLifeSettings.Current;
        float plain = ResidentMeals.DailyHunger(home, meals);
        home.AddCustom(hungrier.Id);
        Assert.Greater(ResidentMeals.DailyHunger(home, meals), plain, "a hungrier custom: more eaten at breakfast");

        ResidentDefinition someone = Content.Residents.First(r => r != null);
        home.AddResident(someone);
        ResidentRecord record = home.Find(someone);
        Assert.IsFalse(ResidentSpirits.ReasonsOf(record, home).Any(r => r.Words == gloomier.DisplayName));
        home.AddCustom(gloomier.Id);
        Assert.IsTrue(ResidentSpirits.ReasonsOf(record, home).Any(r => r.Words == gloomier.DisplayName && r.Steps == gloomier.SpiritSteps),
            "the custom is a reason for their spirits");
    }

    [Test]
    public void TheLog_KeepsTheNewestFirst_AndAFewDozenAtMost()
    {
        // The log is the Haven's own (SettlementState.HomeLog, saved with it since 2026-12-10): a fresh Haven, not the session's.
        var home = new SettlementState();
        for (int i = 0; i < HavenLog.MostKept + 5; i++)
        {
            HavenLog.Add(home, new HavenLog.Entry($"line {i}", "Star", Vector3.zero, false, i, 8f));
        }

        Assert.AreEqual(HavenLog.MostKept, home.HomeLog.Count);
        Assert.AreEqual($"line {HavenLog.MostKept + 4}", home.HomeLog[0].Words, "newest first");
        Assert.AreEqual("Day 3, 08:00", HavenLog.When(new HavenLog.Entry("x", "Star", Vector3.zero, false, 2, 8.5f)));
        Assert.AreEqual("Day 3", HavenLog.When(new HavenLog.Entry("x", "Star", Vector3.zero, false, 2, -1f)), "an hour not known isn't made up");
    }
}
