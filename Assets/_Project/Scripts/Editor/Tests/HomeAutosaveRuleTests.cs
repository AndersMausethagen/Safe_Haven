using NUnit.Framework;

/// <summary>
/// When the game saves on its own at home (HomeAutosaveRule, run by HomeAutosave; review 2026-12-10, coop-1: nothing saved a home stretch
/// between raids): a stretch spent at home, a building or a dawn once settled, never too often, and any save of the journey starting the
/// count again.
/// </summary>
public sealed class HomeAutosaveRuleTests
{
    private const float Step = 0.5f;

    // Runs the rule's clock in half-second frames; returns how many were run.
    private static int Run(HomeAutosaveRule rule, float seconds, bool atHome)
    {
        int frames = (int)System.Math.Round(seconds / Step);
        for (int i = 0; i < frames; i++)
        {
            rule.Tick(Step, atHome);
        }

        return frames;
    }

    [Test]
    public void AStretchAtHome_IsSavedOnceTheIntervalHasPassed_AndAnySaveStartsItAgain()
    {
        Assert.That(HomeAutosaveRule.DefaultInterval, Is.InRange(10f * 60f, 15f * 60f), "every 10-15 minutes at home");
        var rule = new HomeAutosaveRule(600f, 4f, 60f);
        Assert.Greater(Run(rule, 599.5f, true), 0);
        Assert.IsFalse(rule.Due, "not before the interval");
        Run(rule, 0.5f, true);
        Assert.IsTrue(rule.Due, "due once the interval has been spent at home");

        rule.Saved();
        Assert.IsFalse(rule.Due, "a save (this one, F5, the menu, a raid's) starts the count again");
        Assert.AreEqual(0f, rule.AtHome);
    }

    [Test]
    public void TimeAway_DoesNotCountTowardsTheInterval()
    {
        var rule = new HomeAutosaveRule(600f, 4f, 60f);
        Assert.Greater(Run(rule, 3000f, false), 0, "a raid, a friend's Haven, the pause menu");
        Assert.IsFalse(rule.Due);
        Assert.AreEqual(0f, rule.AtHome);

        Run(rule, 600f, true);
        Assert.IsTrue(rule.Due, "only the time at home counts");
    }

    [Test]
    public void ABuilding_IsSavedOnceItHasSettled_AndNoSoonerThanTheLeastGapAfterTheLastSave()
    {
        var rule = new HomeAutosaveRule(600f, 4f, 60f);
        Run(rule, 10f, true);
        rule.Ask();
        Run(rule, 3.5f, true);
        Assert.IsFalse(rule.Due, "still settling");
        Run(rule, 1f, true);
        Assert.IsTrue(rule.Asked);
        Assert.IsFalse(rule.Due, "settled, but the last save was only 14.5 s ago");

        Run(rule, 45.5f, true);
        Assert.IsTrue(rule.Due, "a minute after the last save");
        rule.Saved();
        Assert.IsFalse(rule.Asked, "what was asked for is in the save");
        Assert.IsFalse(rule.Due);
    }

    [Test]
    public void ARunOfBuildings_IsSavedOnce_AfterTheLast()
    {
        var rule = new HomeAutosaveRule(600f, 4f, 0f);
        int placed = 0;
        for (int i = 0; i < 10; i++)
        {
            rule.Ask();
            placed++;
            Run(rule, 3f, true);
            Assert.IsFalse(rule.Due, $"wall {i + 1}: the next was placed before it settled");
        }

        Assert.AreEqual(10, placed);
        Run(rule, 1f, true);
        Assert.IsTrue(rule.Due, "saved once the last has settled");
    }

    [Test]
    public void ADawn_OnTheHavenKept_AsksForASave_AndAnotherHavensDayOnlySetsWhereTheCountStarts()
    {
        var rule = new HomeAutosaveRule(600f, 0f, 0f);
        object haven = new object();
        object loaded = new object();
        rule.SeeDay(haven, 3);
        Assert.IsFalse(rule.Asked, "the first day seen is where counting starts");
        rule.SeeDay(haven, 3);
        Assert.IsFalse(rule.Asked, "the same day");
        rule.SeeDay(haven, 4);
        Assert.IsTrue(rule.Asked, "a dawn");
        Assert.IsTrue(rule.Due);

        rule.Saved();
        rule.SeeDay(loaded, 9);
        Assert.IsFalse(rule.Asked, "another Haven (a game loaded) with more days is no dawn");
        rule.SeeDay(loaded, 10);
        Assert.IsTrue(rule.Asked, "a dawn in the Haven now kept");
    }

    [Test]
    public void AFailedSave_IsTriedAgainOnlyAfterTheLeastGap()
    {
        var rule = new HomeAutosaveRule(600f, 4f, 60f);
        Run(rule, 600f, true);
        Assert.IsTrue(rule.Due);

        rule.Failed();
        Assert.IsFalse(rule.Due, "not again the next frame");
        Run(rule, 59.5f, true);
        Assert.IsFalse(rule.Due);
        Run(rule, 0.5f, true);
        Assert.IsTrue(rule.Due, "tried again a minute later");
    }

    [Test]
    public void AnotherGame_ForgetsWhatTheLastOneAskedFor()
    {
        var rule = new HomeAutosaveRule(600f, 4f, 60f);
        object haven = new object();
        rule.SeeDay(haven, 1);
        Run(rule, 100f, true);
        rule.Ask();

        rule.Forget();
        Assert.IsFalse(rule.Asked);
        Run(rule, 120f, true);
        Assert.IsFalse(rule.Due, "a building placed in the game left doesn't save the one loaded");
        rule.SeeDay(haven, 2);
        Assert.IsFalse(rule.Asked, "nor does the left game's day count");
    }
}
