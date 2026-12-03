using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Crowds that can be fought and fights against few that bite (combat review 2026-12-03, Docs/CombatAndAnimationReview_2026-12-03.md
/// B1-B12): the pressure budget on what is on its way to one target, momentum for a kill in a crowd, and the settings and data the
/// review changed.
/// </summary>
public sealed class CrowdCombatTests
{
    [Test]
    public void ThePressureBudget_HoldsTheNextStrike_OnceTheBudgetIsOnItsWay()
    {
        Assert.IsTrue(PressureBudget.Allows(0f, 0.5f, 0.3f), "one great blow with nothing else on its way may always come");
        Assert.IsTrue(PressureBudget.Allows(0.2f, 0.15f, 0.3f), "under the budget a strike may start, whatever its size");
        Assert.IsFalse(PressureBudget.Allows(0.3f, 0.15f, 0.3f), "at the budget the next waits");
        Assert.IsFalse(PressureBudget.Allows(0.45f, 0.05f, 0.3f));
        Assert.IsTrue(PressureBudget.Allows(0.6f, 0f, 0.3f), "a howl costs nothing");
        Assert.AreEqual(0.12f, PressureBudget.CostOf(18f, 150f), 1e-5f, "a wolf's bite is 12% of 150 health");
        Assert.AreEqual(0f, PressureBudget.CostOf(18f, 0f));
    }

    [Test]
    public void ThePressureBudget_AddsUpWhatIsOnItsWay_ForAWindow_PerTarget()
    {
        var player = new object();
        var friend = new object();
        PressureBudget.Book(player, 10f, 0.1f);
        PressureBudget.Book(player, 11f, 0.15f);
        PressureBudget.Book(friend, 11f, 0.2f);
        Assert.AreEqual(0.25f, PressureBudget.Spent(player, 12f, 3f), 1e-5f);
        Assert.AreEqual(0.2f, PressureBudget.Spent(friend, 12f, 3f), 1e-5f, "each target has its own");
        Assert.AreEqual(0.15f, PressureBudget.Spent(player, 13.5f, 3f), 1e-5f, "a strike older than the window is let go");
        Assert.AreEqual(0f, PressureBudget.Spent(player, 20f, 3f), 1e-5f);
        Assert.AreEqual(0f, PressureBudget.Spent(new object(), 20f, 3f));
    }

    [Test]
    public void OnlyEarnedTopples_MakeABossTakeLessLyingDown()
    {
        // The finale's kill window (a strike that ends in a topple), a stage's fall and a bond's break are the fight's own beats: they
        // don't count towards the later-topple discount (review 2026-12-03).
        Assert.IsTrue(MonsterAI.EarnedTopple(ToppleCause.Blows));
        Assert.IsTrue(MonsterAI.EarnedTopple(ToppleCause.Parry));
        Assert.IsTrue(MonsterAI.EarnedTopple(ToppleCause.Crush));
        Assert.IsFalse(MonsterAI.EarnedTopple(ToppleCause.Strike));
        Assert.IsFalse(MonsterAI.EarnedTopple(ToppleCause.Bond));
        Assert.IsFalse(MonsterAI.EarnedTopple(ToppleCause.Stage));
    }

    [Test]
    public void Momentum_ComesFromAKillInACrowd()
    {
        Assert.IsFalse(PlayerCombat.CrowdMomentum.Earns(2, 3));
        Assert.IsTrue(PlayerCombat.CrowdMomentum.Earns(3, 3));
        Assert.IsFalse(PlayerCombat.CrowdMomentum.Earns(7, 0), "0 turns it off");
    }
}
