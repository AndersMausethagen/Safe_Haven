using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Traces (map-plan step 1.5, Docs/WorldAndRaidsResearch_2026-12-11.md §4.1): which Trace opens a tier, the pity counter of a land's elites,
/// which raids ask for one, a Trace's tale on top of a run's rumours, the raid's smaller share of basic goods, and when a land's camp stands.
/// </summary>
public sealed class RaidTracesTests
{
    private const string Woods = "Assets/_Project/Data/Raids/MistyWoods.asset";

    private readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (UnityEngine.Object thing in made)
        {
            if (thing != null)
            {
                UnityEngine.Object.DestroyImmediate(thing);
            }
        }

        made.Clear();
    }

    private T Make<T>() where T : ScriptableObject
    {
        var thing = ScriptableObject.CreateInstance<T>();
        made.Add(thing);
        return thing;
    }

    private ItemDefinition Trace(string id, RaidDefinition raid, int tier, RaidRumourDefinition tale = null)
    {
        var item = Make<ItemDefinition>();
        item.name = id;
        var serialized = new SerializedObject(item);
        serialized.FindProperty("id").stringValue = id;
        serialized.FindProperty("raidTrace.raid").objectReferenceValue = raid;
        serialized.FindProperty("raidTrace.tier").intValue = tier;
        serialized.FindProperty("raidTrace.tale").objectReferenceValue = tale;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return item;
    }

    private ItemDefinition Plain(string id)
    {
        var item = Make<ItemDefinition>();
        item.name = id;
        var serialized = new SerializedObject(item);
        serialized.FindProperty("id").stringValue = id;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return item;
    }

    [Test]
    public void Pick_TakesTheChosenTrace_ElseAPlainOne_AndNeverAnotherTiersOrRaids()
    {
        var woods = Make<RaidDefinition>();
        var marsh = Make<RaidDefinition>();
        var rumour = Make<RaidRumourDefinition>();
        ItemDefinition withTale = Trace("tale", woods, 1, rumour);
        ItemDefinition plain = Trace("plain", woods, 1);
        ItemDefinition tierTwo = Trace("two", woods, 2);
        ItemDefinition marshes = Trace("marsh", marsh, 1);
        var tierI = new RaidDifficulty { tier = 1 };
        var bag = new ItemContainer(6, 1);
        bag.Add(withTale, 1);
        bag.Add(tierTwo, 1);
        bag.Add(marshes, 1);

        Assert.AreSame(withTale, RaidTraces.Pick(bag, woods, tierI, null), "the only tier I Trace of the woods");
        bag.Add(plain, 2);
        Assert.AreSame(plain, RaidTraces.Pick(bag, woods, tierI, null), "a plain one first, so a tale is spent only when chosen");
        Assert.AreSame(withTale, RaidTraces.Pick(bag, woods, tierI, withTale), "the chosen one");
        Assert.AreSame(plain, RaidTraces.Pick(bag, woods, tierI, tierTwo), "a tier II Trace chosen doesn't open tier I");
        CollectionAssert.AreEquivalent(new[] { withTale, plain }, RaidTraces.InBag(bag, woods, 1));
        CollectionAssert.AreEqual(new[] { tierTwo }, RaidTraces.InBag(bag, woods, 2));
        Assert.IsNull(RaidTraces.Pick(bag, woods, new RaidDifficulty { tier = 3 }, null), "none for tier III");
        Assert.IsNull(RaidTraces.Pick(bag, Make<RaidDefinition>(), tierI, null), "another raid's Traces open nothing");
        Assert.IsFalse(Plain("rock").IsRaidTrace);
    }

    [Test]
    public void AnElitesTrace_IsSureOnTheFourthKillWithoutOne_AndTheCountStartsAgain()
    {
        var progress = new CharacterProgress();
        const string key = "trace:misty_woods:1";
        var unlucky = new List<bool>();
        for (int kill = 0; kill < 5; kill++)
        {
            unlucky.Add(RaidTraces.RollWithPity(progress, key, 0.5f, 4, 0.99f));
        }

        CollectionAssert.AreEqual(new[] { false, false, false, true, false }, unlucky);
        Assert.IsTrue(RaidTraces.RollWithPity(progress, key, 0.5f, 4, 0.1f), "a lucky roll drops it");
        Assert.AreEqual(0, progress.PlainRunOf(key), "and starts the count again");
        Assert.IsFalse(RaidTraces.RollWithPity(progress, "trace:other:1", 0.5f, 4, 0.99f));
        Assert.AreEqual(1, progress.PlainRunOf("trace:other:1"), "each raid and tier counts on its own");
    }

    [Test]
    public void OnlyTheRaidsTheScenesRulesList_AskForATrace()
    {
        var woods = Make<RaidDefinition>();
        var marsh = Make<RaidDefinition>();
        var holder = new GameObject("A test's trace rules") { hideFlags = HideFlags.HideAndDontSave };
        made.Add(holder);
        var rules = holder.AddComponent<RaidTraceRules>();
        var serialized = new SerializedObject(rules);
        SerializedProperty raids = serialized.FindProperty("raids");
        raids.arraySize = 1;
        raids.GetArrayElementAtIndex(0).FindPropertyRelative("raid").objectReferenceValue = woods;
        raids.GetArrayElementAtIndex(0).FindPropertyRelative("whereToLook").stringValue = "East of the Haven.";
        serialized.ApplyModifiedPropertiesWithoutUndo();

        Assert.IsTrue(RaidTraces.Asked(woods, rules, false));
        Assert.IsFalse(RaidTraces.Asked(marsh, rules, false), "a raid not listed keeps its old rules");
        Assert.IsFalse(RaidTraces.Asked(woods, null, false), "a scene without rules (the live Haven) asks for none");
        Assert.IsFalse(RaidTraces.Asked(woods, rules, true), "requirements turned off");
        Assert.AreEqual("East of the Haven.", rules.WhereToLook(woods));
        StringAssert.Contains("East of the Haven.", RaidTraces.Missing(woods, new RaidDifficulty { tier = 1 }, rules.WhereToLook(woods)));
    }

    [Test]
    public void ATracesTale_ComesUpOnTopOfTheRunsRumours_EvenBeforeItsExtractions()
    {
        var raid = AssetDatabase.LoadAssetAtPath<RaidDefinition>(Woods);
        Assert.IsNotNull(raid);
        RaidRumourDefinition den = raid.GetSystem<RaidRumoursSystem>().Pool.First(rumour => rumour != null && rumour.name == "WolfDen");
        // A new Haven: no extractions yet, which the den's rumour waits for (After Extractions 2), and no hound.
        var settlement = new SettlementState();
        Assert.Greater(new SerializedObject(den).FindProperty("afterExtractions").intValue, settlement.SuccessfulExtractions,
            "the rumour waits for extractions, or this proves nothing");
        for (int seed = 1; seed <= 12; seed++)
        {
            List<RaidRumourDefinition> own = RaidRumours.For(raid, seed, settlement, null, 1f, 0, Array.Empty<string>());
            List<RaidRumourDefinition> told = RaidRumours.For(raid, seed, settlement, null, 1f, 0, Array.Empty<string>(), new[] { den.Id });
            Assert.IsFalse(own.Contains(den), $"seed {seed}: not without the Trace");
            CollectionAssert.AreEqual(own, told.Where(rumour => rumour != den).ToList(), $"seed {seed}: the run's own picks stay as they were");
            Assert.AreEqual(1, told.Count(rumour => rumour == den), $"seed {seed}: the tale is told once");
        }
    }

    [Test]
    public void EveryTrace_OpensATierItsRaidHas_AndItsTaleIsInThatRaidsPool()
    {
        var traces = AssetDatabase.FindAssets("t:" + nameof(ItemDefinition), new[] { "Assets/_Project/Data" })
            .Select(guid => AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(item => item != null && item.IsRaidTrace).ToList();
        Assert.IsNotEmpty(traces, "the loop test's Traces");
        foreach (ItemDefinition trace in traces)
        {
            RaidTrace spec = trace.RaidTrace;
            Assert.IsTrue(spec.Raid.Difficulties.Any(tier => tier != null && tier.tier == spec.Tier), $"{trace.name}: {spec.Raid.name} has no tier {spec.Tier}");
            if (spec.Tale != null)
            {
                RaidRumoursSystem rumours = spec.Raid.GetSystem<RaidRumoursSystem>();
                Assert.IsTrue(rumours != null && rumours.Pool.Contains(spec.Tale),
                    $"{trace.name}: its tale {spec.Tale.name} is not in {spec.Raid.name}'s rumours, so it would never be told");
            }

            Assert.IsFalse(trace.IsRaidModifier, $"{trace.name}: a Trace is no rune as well");
        }
    }

    [Test]
    public void ARaidsGathering_GivesLessOfTheBasicGoodsOnly()
    {
        ItemDefinition wood = Plain("wood");
        ItemDefinition ore = Plain("ore");
        var settings = Make<RaidPacingSettings>();
        var serialized = new SerializedObject(settings);
        serialized.FindProperty("raidBasicGoods").floatValue = 0.85f;
        SerializedProperty basic = serialized.FindProperty("basicGoods");
        basic.arraySize = 1;
        basic.GetArrayElementAtIndex(0).objectReferenceValue = wood;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var yield = new List<ItemAmount> { new ItemAmount(wood, 10), new ItemAmount(ore, 10) };

        List<ItemAmount> unlucky = settings.FewerBasicGoods(yield, () => 0.99f);
        Assert.AreEqual(8, unlucky.First(item => item.Item == wood).Amount, "8.5 rounded down by an unlucky roll");
        Assert.AreEqual(10, unlucky.First(item => item.Item == ore).Amount, "a tier's material stays whole");
        Assert.AreEqual(9, settings.FewerBasicGoods(yield, () => 0f).First(item => item.Item == wood).Amount, "and up by a lucky one");
        var one = new List<ItemAmount> { new ItemAmount(wood, 1) };
        Assert.AreEqual(1, settings.FewerBasicGoods(one, () => 0.99f).Single().Amount, "a swing that gave one still gives one");

        serialized.FindProperty("raidBasicGoods").floatValue = 1f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Assert.AreSame(yield, settings.FewerBasicGoods(yield, () => 0.99f), "1: as before");
    }

    [Test]
    public void ATracesDarkness_ReachesAFriendThroughTheInvite()
    {
        var woods = Make<RaidDefinition>();
        var darkness = Make<RaidModifierDefinition>();
        var dark = new SerializedObject(darkness);
        dark.FindProperty("id").stringValue = "test.trace.darkness";
        dark.ApplyModifiedPropertiesWithoutUndo();
        ItemDefinition trace = Trace("dark", woods, 1);
        var serialized = new SerializedObject(trace);
        serialized.FindProperty("raidTrace.darkness").objectReferenceValue = darkness;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var content = Make<ContentDatabase>();
        var list = new SerializedObject(content);
        SerializedProperty items = list.FindProperty("items");
        items.arraySize = 1;
        items.GetArrayElementAtIndex(0).objectReferenceValue = trace;
        list.ApplyModifiedPropertiesWithoutUndo();

        // Only the Trace carries this darkness: no rune, Omen or Fate names it.
        var invite = new RaidInvite { modifiers = new List<string> { "test.trace.darkness" } };
        CollectionAssert.Contains(invite.ModifiersFrom(content), darkness, "the friend's run is as dark as the host's");
    }

    [Test]
    public void ALandsCamp_StandsWhenFirstNeared_AndAgainOnlyAfterItsRefillWithThePlayerAway()
    {
        const float wake = 80f, away = 120f, refill = 15f;
        Assert.IsTrue(LandCamp.ShouldStand(false, 0, -1f, 0f, refill, 70f, wake, away), "first near");
        Assert.IsFalse(LandCamp.ShouldStand(false, 0, -1f, 0f, refill, 90f, wake, away), "not yet near");
        Assert.IsFalse(LandCamp.ShouldStand(true, 2, -1f, 100f, refill, 300f, wake, away), "still standing");
        Assert.IsFalse(LandCamp.ShouldStand(true, 0, 100f, 100f + 14f * 60f, refill, 300f, wake, away), "cleared too lately");
        Assert.IsTrue(LandCamp.ShouldStand(true, 0, 100f, 100f + 16f * 60f, refill, 300f, wake, away), "refilled, the player away");
        Assert.IsFalse(LandCamp.ShouldStand(true, 0, 100f, 100f + 16f * 60f, refill, 60f, wake, away), "not before the player's eyes");
    }

    [Test]
    public void PlayingTheLoopTest_PutsThePrototypeOnTheBuildsListOnce_AndOn()
    {
        const string prototype = "Assets/_Project/Prototypes/Haven World/HavenWorldPrototype.unity";
        var haven = new EditorBuildSettingsScene("Assets/_Project/Scenes/SafeHaven.unity", true);
        EditorBuildSettingsScene[] widened = HavenPrototypePlay.WithScene(new[] { haven }, prototype);
        Assert.AreEqual(2, widened.Length);
        Assert.IsTrue(widened[1].path == prototype && widened[1].enabled);
        Assert.AreEqual(2, HavenPrototypePlay.WithScene(widened, prototype).Length, "once");
        EditorBuildSettingsScene[] off = { haven, new EditorBuildSettingsScene(prototype, false) };
        EditorBuildSettingsScene[] on = HavenPrototypePlay.WithScene(off, prototype);
        Assert.AreEqual(2, on.Length);
        Assert.IsTrue(on.Single(scene => scene.path == prototype).enabled, "a scene there but off is turned on");
    }

    [Test]
    public void TheLandsLog_KnowsWhenThePlayerStandsOverTheLand()
    {
        var land = new Rect(500f, -500f, 1000f, 1000f);
        Assert.IsTrue(LandTileLog.Over(land, new Vector3(600f, 20f, -220f)));
        Assert.IsFalse(LandTileLog.Over(land, new Vector3(0f, 0f, 0f)), "the Haven's tile");
        Assert.IsFalse(LandTileLog.Over(land, new Vector3(1600f, 0f, 0f)));
    }
}
