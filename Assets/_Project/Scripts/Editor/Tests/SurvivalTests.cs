using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>Edit Mode tests for hunger and thirst (GDD §11): the meters, the settings' helper numbers and eating.</summary>
public sealed class SurvivalTests
{
    // The Haven's lakes and rivers gave no waterskin for a week after its one Drinking Spot was removed (found 2026-11-14).
    [Test]
    public void OpenWater_HandsOutAWaterContainer()
    {
        SurvivalSettings settings = SurvivalSettings.Current;
        Assert.NotNull(settings.OpenWaterFillItem, "Survival Settings › Open Water Fill Item");
        Assert.IsTrue(settings.OpenWaterFillItem.HoldsWater, "it holds water");
        Assert.Greater(settings.OpenWaterFillUpTo, 0);
    }

    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object thing in created)
        {
            Object.DestroyImmediate(thing);
        }

        created.Clear();
    }

    [Test]
    public void Meter_StartsAtTheGivenShareOfItsMaximum()
    {
        var meter = new NeedMeter(100f, 0.7f);

        Assert.AreEqual(70f, meter.Current, 0.001f);
        Assert.AreEqual(0.7f, meter.Fraction, 0.001f);
    }

    [Test]
    public void Meter_DrainStopsAtZero()
    {
        var meter = new NeedMeter(100f, 0.5f);

        Assert.IsTrue(meter.Drain(80f));
        Assert.AreEqual(0f, meter.Current);
        Assert.IsTrue(meter.IsEmpty);
        Assert.IsFalse(meter.Drain(1f), "An empty meter can't drain further.");
    }

    [Test]
    public void Meter_RestoreStopsAtTheMaximumAndReportsWhatItGained()
    {
        var meter = new NeedMeter(100f, 0.9f);

        Assert.AreEqual(10f, meter.Restore(25f), 0.001f);
        Assert.IsTrue(meter.IsFull);
        Assert.AreEqual(0f, meter.Restore(5f));
    }

    [Test]
    public void Meter_IgnoresNegativeAmountsAndClampsSetValues()
    {
        var meter = new NeedMeter(100f, 0.5f);

        Assert.IsFalse(meter.Drain(-5f));
        Assert.AreEqual(0f, meter.Restore(-5f));
        meter.Set(500f);
        Assert.AreEqual(100f, meter.Current);
        meter.Set(-3f);
        Assert.AreEqual(0f, meter.Current);
    }

    [Test]
    public void Settings_MinutesToEmptyIncludeTheRaidMultiplier()
    {
        Assert.AreEqual(40f, SurvivalSettings.MinutesToEmpty(100f, 2.5f), 0.001f);
        Assert.AreEqual(16f, SurvivalSettings.MinutesToEmpty(100f, 2.5f, 2.5f), 0.001f);
        Assert.IsTrue(float.IsPositiveInfinity(SurvivalSettings.MinutesToEmpty(100f, 0f)));
    }

    [Test]
    public void Eating_RestoresBothMeters()
    {
        PlayerNeeds needs = CreateNeeds();
        needs.Restore(20f, 30f);

        Assert.IsTrue(needs.TryConsume("Stewed Berries", 25f, 10f));

        Assert.AreEqual(45f, needs.Hunger.Current, 0.001f);
        Assert.AreEqual(40f, needs.Thirst.Current, 0.001f);
    }

    [Test]
    public void Eating_IsRefusedWhenItWouldNotHelp()
    {
        PlayerNeeds needs = CreateNeeds();
        needs.Restore(needs.Hunger.Max, 10f);

        Assert.IsFalse(needs.TryConsume("Berries", 10f, 0f), "Food isn't wasted on a full stomach.");
        Assert.IsTrue(needs.TryConsume("Water", 0f, 10f), "Drinking still helps while thirsty.");
    }

    // Playtest 2026-11-05: one waterskin holds its water (100 then), drunk from and refilled at any water. How much is the item's.
    [Test]
    public void Waterskin_HoldsItsWater_EachOneItsOwn()
    {
        ItemDefinition skin = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Project/Data/Items/Waterskin.asset");
        Assert.IsTrue(skin.HoldsWater);
        Assert.Greater(skin.WaterCapacity, 0f);
        Assert.IsFalse(skin.Stackable, "each skin keeps its own level");
        Assert.IsTrue(skin.IsUsable, "right-click drinks from it");

        var full = new ItemStack(skin, 1);
        Assert.AreEqual(skin.WaterCapacity, full.Water, 0.01f, "a new skin comes full");
        float sip = skin.WaterCapacity * 0.4f;
        ItemStack sipped = full.WithWater(sip);
        Assert.AreEqual(sip, sipped.Water, 0.01f);
        var reloaded = new ItemStack(skin, 1, sipped.Durability);
        Assert.AreEqual(sip, reloaded.Water, 0.01f, "the level is kept the way saves and moves keep a stack");
    }

    [Test]
    public void WaterSources_RefillEverySkinInTheBag()
    {
        ItemDefinition skin = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Project/Data/Items/Waterskin.asset");
        var bag = new ItemContainer(4, 1);
        bag.AddStack(new ItemStack(skin, 1).WithWater(10f));
        bag.AddStack(new ItemStack(skin, 1).WithWater(100f));
        ItemDefinition sticks = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemDefinition>(UnityEditor.AssetDatabase.GUIDToAssetPath(UnityEditor.AssetDatabase.FindAssets("Sticks t:ItemDefinition")[0]));
        bag.AddStack(new ItemStack(sticks, 3));

        Assert.AreEqual(1, WaterSource.Refill(bag), "only the one that wasn't full");
        Assert.AreEqual(100f, bag.GetSlot(0).Water, 0.01f);
        Assert.AreEqual(100f, bag.GetSlot(1).Water, 0.01f);
        Assert.AreEqual(3, bag.Count(sticks), "other things are left alone");
    }

    // Answer 22 (Docs/GameplaySystemsAnalysis_2026-12-10.md, survival-2): the sauna's ten minutes ran out mid-raid, taking health away
    // mid-fight. Its Warmed Through now lasts until the next raid ends, as Well Rested does: no clock at home or on the raid, the raid's
    // end takes it off, and a save never keeps it.
    [Test]
    public void TheSaunasWarmth_LastsUntilARaidEnds_NotByTheClock()
    {
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Structures/Sauna.prefab");
        Assert.IsNotNull(prefab, "the Sauna prefab");
        BoonSource sauna = prefab.GetComponentInChildren<BoonSource>(true);
        Assert.IsNotNull(sauna, "the Sauna gives its warmth through a BoonSource");
        Assert.IsTrue(sauna.LastsUntilRaidEnds, "Sauna › Boon Source › Lasts Until Raid Ends");

        PlayerBoons boons = CreateBoons("Bather");
        Assert.IsTrue(sauna.GiveTo(boons), "the sauna gives something");
        boons.Tick(4f * 3600f);
        Assert.AreEqual(1, boons.Count, "no clock wears it off however long the wait at home");
        BoonRecord warmth = boons.Capture()[0];
        Assert.IsTrue(warmth.UntilRaidEnds);
        Assert.Less(warmth.SecondsLeft, 0f, "no time is shown for it");
        StringAssert.Contains("raid ends", ActiveEffects.SourceOf(warmth, null), "the words say how long it lasts, as no time is shown");

        // Through the portal (PlayerSnapshot carries the boons as records) and a whole raid with its overtime: still at work.
        PlayerBoons onTheRaid = CreateBoons("Raider");
        onTheRaid.Restore(boons.Capture());
        onTheRaid.Tick(3f * 3600f);
        Assert.AreEqual(1, onTheRaid.Count, "it lasts the whole raid");

        SaveData saved = SaveMapper.ToSaveData(PlayerSnapshot.Capture(onTheRaid.gameObject), null, "SafeHaven", null, System.DateTime.UtcNow);
        Assert.AreEqual(0, saved.player.meals.Count, "a save doesn't keep it: it is for the session");

        Assert.AreEqual(1, onTheRaid.EndUntilRaidEnds(), "the raid's end takes it off (RaidDirector.Finish)");
        Assert.AreEqual(0, onTheRaid.Count);
    }

    // The old way stays reachable: with Lasts Until Raid Ends off, a BoonSource's boon runs on its own clock, and a raid's end leaves a
    // boon on the clock alone.
    [Test]
    public void ABoonSourceOnTheClock_StillWearsOffAtItsTime()
    {
        var place = new GameObject("Old Sauna");
        created.Add(place);
        var source = place.AddComponent<BoonSource>();
        var data = new UnityEditor.SerializedObject(source);
        data.FindProperty("lastsUntilRaidEnds").boolValue = false;
        data.FindProperty("seconds").floatValue = 600f;
        UnityEditor.SerializedProperty bonuses = data.FindProperty("bonuses");
        bonuses.arraySize = 1;
        bonuses.GetArrayElementAtIndex(0).FindPropertyRelative("stat").intValue = (int)StatType.MaxHealth;
        bonuses.GetArrayElementAtIndex(0).FindPropertyRelative("value").floatValue = 20f;
        data.ApplyModifiedPropertiesWithoutUndo();
        Assert.IsFalse(source.LastsUntilRaidEnds);

        PlayerBoons boons = CreateBoons("Old Bather");
        Assert.IsTrue(source.GiveTo(boons));
        Assert.AreEqual(600f, boons.Capture()[0].SecondsLeft, 0.01f, "its own clock");
        Assert.AreEqual(0, boons.EndUntilRaidEnds(), "a raid's end leaves a boon on the clock alone");
        boons.Tick(599f);
        Assert.AreEqual(1, boons.Count);
        boons.Tick(2f);
        Assert.AreEqual(0, boons.Count, "it wears off at its time");
    }

    private PlayerBoons CreateBoons(string name)
    {
        var player = new GameObject(name);
        created.Add(player);
        return player.AddComponent<PlayerBoons>();
    }

    private PlayerNeeds CreateNeeds()
    {
        var player = new GameObject("Player");
        created.Add(player);
        return player.AddComponent<PlayerNeeds>();
    }
}
