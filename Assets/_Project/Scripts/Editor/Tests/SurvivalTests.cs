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
    // mid-fight. Its Warmed Through now lasts the raid it sets out with until that raid ends, as Well Rested does. At home it keeps its
    // clock (review 2026-12-10): with no clock there, one sit after each raid kept +20 health and +10% experience up all through the
    // stay at home, which Well Rested never gives. The raid's end takes it off, and a save never keeps it.
    [Test]
    public void TheSaunasWarmth_IsOnTheClockAtHome_AndLastsTheRaidItSetsOutWith()
    {
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Structures/Sauna.prefab");
        Assert.IsNotNull(prefab, "the Sauna prefab");
        BoonSource sauna = prefab.GetComponentInChildren<BoonSource>(true);
        Assert.IsNotNull(sauna, "the Sauna gives its warmth through a BoonSource");
        Assert.AreEqual(BoonSource.Lasting.SecondsThenTheRaid, sauna.Lasts, "Sauna › Boon Source › Lasts");
        float clock = new UnityEditor.SerializedObject(sauna).FindProperty("seconds").floatValue;
        Assert.Greater(clock, 120f, "Sauna › Boon Source › Seconds: time to reach the portal");

        // At home: its clock wears it off, however the sit was timed.
        PlayerBoons stayedHome = CreateBoons("Stayed Home");
        Assert.IsTrue(sauna.GiveTo(stayedHome), "the sauna gives something");
        BoonRecord atHome = stayedHome.Capture()[0];
        Assert.IsFalse(atHome.UntilRaidEnds, "on the clock at home");
        Assert.AreEqual(clock, atHome.SecondsLeft, 0.01f, "its time is shown");
        StringAssert.Contains("lasts the raid", ActiveEffects.SourceOf(atHome, null), "the words say a raid set out on is lasted");
        stayedHome.Tick(clock + 1f);
        Assert.AreEqual(0, stayedHome.Count, "a sit doesn't keep its bonuses up all through the stay at home");

        // Set out with a minute left: the raid is lasted.
        PlayerBoons boons = CreateBoons("Bather");
        Assert.IsTrue(sauna.GiveTo(boons));
        boons.Tick(clock - 60f);
        Assert.AreEqual(1, boons.SetOut(), "the launch stops its clock (RaidLauncher)");
        BoonRecord warmth = boons.Capture()[0];
        Assert.IsTrue(warmth.UntilRaidEnds);
        Assert.Less(warmth.SecondsLeft, 0f, "no time is shown for it on the raid");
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

    // A raid set out on that doesn't happen after all (turned back from an encounter's gate, a scene that never loaded) gives the sauna's
    // warmth back its clock as it was: nothing lost, and nothing lasting at home until some later raid ends. Other boons are left alone.
    [Test]
    public void TheSaunasWarmth_GetsItsClockBack_WhenTheRaidIsCalledOff()
    {
        BoonSource sauna = CreateSource(BoonSource.Lasting.SecondsThenTheRaid, 600f);
        PlayerBoons boons = CreateBoons("Turned Back");
        var plain = new List<StatBonus> { new StatBonus(StatType.Armor, 5f) };
        Assert.IsTrue(boons.Add("gift", "A Gift", plain, 900f, false));
        Assert.IsTrue(sauna.GiveTo(boons));
        boons.Tick(100f);

        Assert.AreEqual(1, boons.SetOut(), "only the sauna's warmth lasts the raid");
        Assert.AreEqual(0, boons.SetOut(), "set out once");
        PlayerBoons onTheRaid = CreateBoons("At The Gate");
        onTheRaid.Restore(boons.Capture());
        onTheRaid.Tick(300f);
        Assert.AreEqual(1, onTheRaid.CallOffRaid(), "turned back (RaidDirector.TurnBack)");

        BoonRecord warmth = onTheRaid.Capture().Find(boon => boon.Id.StartsWith("place_"));
        Assert.IsFalse(warmth.UntilRaidEnds, "on its clock again");
        Assert.AreEqual(500f, warmth.SecondsLeft, 0.01f, "with the time it had when the raid set out");
        Assert.AreEqual(500f, onTheRaid.Capture().Find(boon => boon.Id == "gift").SecondsLeft, 0.01f, "the gift's clock ran all along");
        Assert.AreEqual(0, onTheRaid.EndUntilRaidEnds(), "nothing lasts until a raid ends now");
        onTheRaid.Tick(499f);
        Assert.AreEqual(2, onTheRaid.Count);
        onTheRaid.Tick(2f);
        Assert.AreEqual(0, onTheRaid.Count, "both wear off at their time");
    }

    // The other ways stay reachable. Seconds (before 2026-12-10): its own clock everywhere, which a raid's start or end leaves alone. Until
    // Raid Ends (the decision read word for word): no clock at home either, until a raid ends.
    [Test]
    public void ABoonSourcesOtherWays_StillWork()
    {
        PlayerBoons timed = CreateBoons("Old Bather");
        Assert.IsTrue(CreateSource(BoonSource.Lasting.Seconds, 600f).GiveTo(timed));
        Assert.AreEqual(600f, timed.Capture()[0].SecondsLeft, 0.01f, "its own clock");
        Assert.AreEqual(0, timed.SetOut(), "a raid's start leaves a boon on the clock alone");
        Assert.AreEqual(0, timed.EndUntilRaidEnds(), "so does its end");
        timed.Tick(599f);
        Assert.AreEqual(1, timed.Count);
        timed.Tick(2f);
        Assert.AreEqual(0, timed.Count, "it wears off at its time");

        PlayerBoons untimed = CreateBoons("Long Bather");
        Assert.IsTrue(CreateSource(BoonSource.Lasting.UntilRaidEnds, 600f).GiveTo(untimed));
        untimed.Tick(4f * 3600f);
        Assert.AreEqual(1, untimed.Count, "no clock at home");
        Assert.AreEqual(0, untimed.CallOffRaid(), "a raid called off doesn't put it on a clock");
        Assert.AreEqual(1, untimed.EndUntilRaidEnds(), "a raid's end takes it off");
    }

    private BoonSource CreateSource(BoonSource.Lasting lasts, float seconds)
    {
        var place = new GameObject("Sauna " + lasts);
        created.Add(place);
        var source = place.AddComponent<BoonSource>();
        var data = new UnityEditor.SerializedObject(source);
        data.FindProperty("lasts").intValue = (int)lasts;
        data.FindProperty("seconds").floatValue = seconds;
        UnityEditor.SerializedProperty bonuses = data.FindProperty("bonuses");
        bonuses.arraySize = 1;
        bonuses.GetArrayElementAtIndex(0).FindPropertyRelative("stat").intValue = (int)StatType.MaxHealth;
        bonuses.GetArrayElementAtIndex(0).FindPropertyRelative("value").floatValue = 20f;
        data.ApplyModifiedPropertiesWithoutUndo();
        Assert.AreEqual(lasts, source.Lasts);
        return source;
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
