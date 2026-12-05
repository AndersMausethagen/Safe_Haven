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

    [Test]
    public void APackOfBiters_BringsAShooter_FromItsOwnList()
    {
        GameObject wolf = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Enemies/ForestBittenWolf.prefab");
        GameObject light = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Enemies/MarshLight.prefab");
        GameObject shaman = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Enemies/MossShaman.prefab");
        Assert.IsFalse(CreatureRoles.IsSupport(wolf), "a wolf presses");
        Assert.IsTrue(CreatureRoles.IsSupport(light), "a marsh light shoots from afar");
        var entries = new System.Collections.Generic.List<SpawnTable.Entry>
        {
            new SpawnTable.Entry { prefab = wolf, weight = 5f },
            new SpawnTable.Entry { prefab = shaman, weight = 5f, alone = true },
            new SpawnTable.Entry { prefab = light, weight = 1f },
        };
        Assert.AreSame(light, CreatureRoles.PickSupport(entries, 0.01), "the only support that may join a pack");
        Assert.AreSame(light, CreatureRoles.PickSupport(entries, 0.99));
        entries.RemoveAt(2);
        Assert.IsNull(CreatureRoles.PickSupport(entries, 0.5), "none that may join: the pack stays as it is");
    }

    [Test]
    public void EveryOmen_MakesTheRaidHarder_AndPaysForIt()
    {
        var raid = UnityEditor.AssetDatabase.LoadAssetAtPath<RaidDefinition>("Assets/_Project/Data/Raids/MistyWoods.asset");
        RaidParameters plain = RaidParameters.Calculate(raid, new RaidModifierDefinition[0]);
        Assert.Greater(RaidOmens.All.Count, 0, "omens are on offer");
        foreach (RaidModifierDefinition omen in RaidOmens.All)
        {
            Assert.IsNotNull(omen);
            RaidParameters with = RaidParameters.Calculate(raid, new[] { omen });
            bool harder = with.Get(RaidStat.ExtraElites) > plain.Get(RaidStat.ExtraElites) || with.Get(RaidStat.AllPress) >= 1f
                          || with.Get(RaidStat.PressureShare) > plain.Get(RaidStat.PressureShare) || with.EnemyPowerMultiplier > plain.EnemyPowerMultiplier;
            Assert.IsTrue(harder, $"{omen.DisplayName} asks something of the raid");
            Assert.Greater(with.LootMultiplier, plain.LootMultiplier, $"{omen.DisplayName} pays in loot");
            Assert.IsNotNull(omen.Icon, $"{omen.DisplayName} has a picture");
        }

        Assert.AreEqual(1f, plain.Get(RaidStat.PressureShare), 1e-5f, "without one, the budget is as set");
        Assert.AreEqual(0f, plain.Get(RaidStat.AllPress), 1e-5f);
    }

    // A strike cut off before it lands gives its booking back, its own only (bug round 16: three cancelled wind-ups held a crowd back
    // for the whole window).
    [Test]
    public void AStrikeCutOff_GivesItsBookingBack()
    {
        var target = new object();
        var wolf = new object();
        var other = new object();
        PressureBudget.Book(target, 100f, 0.12f, wolf);
        PressureBudget.Book(target, 100f, 0.10f, other);
        Assert.AreEqual(0.22f, PressureBudget.Spent(target, 100.5f, 3f), 0.0001f);
        PressureBudget.Release(target, wolf);
        Assert.AreEqual(0.10f, PressureBudget.Spent(target, 100.5f, 3f), 0.0001f, "the other's blow is still on its way");
        PressureBudget.Release(target, wolf);
        Assert.AreEqual(0.10f, PressureBudget.Spent(target, 100.5f, 3f), 0.0001f, "given back once");
        PressureBudget.Release(target, other);
    }
}
