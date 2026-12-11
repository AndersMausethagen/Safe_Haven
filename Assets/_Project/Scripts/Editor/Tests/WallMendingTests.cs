using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The keeper's rule "Keep the walls mended" (the user's answer 13, 2026-12-10; WallMending, KeeperRules): on by default, the keeper's word
/// kept through a save and old saves mending their walls, turned by one decision; walls, gates and traps mended, never paths, homes or
/// workplaces; a small cap (building-10): only the hurt, a few a dawn, a share of each material, never what a plan waits for; a dawn away
/// waiting for home, ordered before the builders' time saved away is spent, and the builders going on to it away once it has come; one
/// morning line naming the spend; and the dawn's repairs finished without a line each, through a save.
/// </summary>
public sealed class WallMendingTests
{
    private GameObject holder;
    private BuildingDefinition definition;

    [TearDown]
    public void TearDown()
    {
        if (holder != null) Object.DestroyImmediate(holder);
        if (definition != null) Object.DestroyImmediate(definition);
        foreach (Object one in made)
        {
            if (one != null) Object.DestroyImmediate(one);
        }

        made.Clear();
        WallMending.ForgetGame();
        GameSession.StartNewGame();
    }

    private static SettlementState ThroughASave(SettlementState home) =>
        SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), ContentDatabase.Current);

    [Test]
    public void TheRule_IsOnUntilTheKeeperSaysOtherwise_TheirWordIsSaved_AndAnOlderSaveMendsItsWalls()
    {
        Assert.IsTrue(WardBreachSettings.Current.MendWallsAtDawn, "the user's answer 13: the walls are mended at dawn by default");
        var home = new SettlementState();
        Assert.IsTrue(KeeperRules.IsOn(home, KeeperRules.MendWalls), "a Haven whose keeper never set it mends its walls");

        home.SetRuleChoice(KeeperRules.MendWalls, false);
        Assert.IsFalse(KeeperRules.IsOn(home, KeeperRules.MendWalls), "turned off, it is off");
        SettlementState back = ThroughASave(home);
        Assert.IsFalse(KeeperRules.IsOn(back, KeeperRules.MendWalls), "and stays off through a save, whatever the data's default");

        back.SetRuleChoice(KeeperRules.MendWalls, true);
        Assert.IsTrue(KeeperRules.IsOn(ThroughASave(back), KeeperRules.MendWalls), "turned on again, a save keeps that too");

        // A save from before the rule: no word of it at all.
        string json = JsonUtility.ToJson(SaveMapper.ToData(new SettlementState()));
        string older = Regex.Replace(json, ",?\"ruleChoices\":\\[[^\\]]*\\]", "");
        Assert.IsFalse(older.Contains("ruleChoices"), "the save is made as one from before the rule");
        SettlementState old = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(older), ContentDatabase.Current);
        Assert.IsTrue(KeeperRules.IsOn(old, KeeperRules.MendWalls), "an older save mends its walls as a new one does");
        Assert.IsFalse(KeeperRules.IsOn(null, KeeperRules.MendWalls), "no Haven, nothing mended");
    }

    [Test]
    public void TheDecision_TurnsTheRuleForOnesOwnHaven_EachWay_AndRefusesARuleThereIsnt()
    {
        GameSession.StartNewGame();
        bool before = KeeperRules.IsOn(GameSession.Home, KeeperRules.MendWalls);
        HavenDecisions.Outcome turned = HavenDecisions.Make("keeper.rule", KeeperRules.MendWalls);
        Assert.IsTrue(turned.Done, turned.Text);
        Assert.AreEqual(!before, KeeperRules.IsOn(GameSession.Home, KeeperRules.MendWalls), "one click turns it");
        Assert.IsNotEmpty(turned.Text, "and says what it means now");

        Assert.IsTrue(HavenDecisions.Make("keeper.rule", KeeperRules.MendWalls).Done);
        Assert.AreEqual(before, KeeperRules.IsOn(GameSession.Home, KeeperRules.MendWalls), "a second turns it back");

        HavenDecisions.Outcome unknown = HavenDecisions.Make("keeper.rule", "no.such.rule");
        Assert.IsFalse(unknown.Done, "a rule there isn't is refused");
        Assert.IsFalse(GameSession.Home.RuleChoices.ContainsKey("no.such.rule"), "and nothing is kept of it");
    }

    [Test]
    public void TheDawnMends_WallsGatesAndTraps_NeverPathsHomesOrWorkplaces()
    {
        int walls = 0, gates = 0, traps = 0, paths = 0, others = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:BuildingDefinition", new[] { "Assets/_Project/Data" }))
        {
            var kind = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (kind == null || kind.Faction != Faction.Player)
            {
                continue;
            }

            bool trap = kind.Prefab != null && kind.Prefab.GetComponent<SpikeTrap>() != null;
            bool works = kind.Prefab != null && kind.Prefab.GetComponentInChildren<CraftingStation>(true) != null;
            if (kind.IsPath)
            {
                Assert.IsFalse(WallMending.Covers(kind), $"{kind.name} is a path: nothing to mend at dawn");
                paths++;
            }
            else if (kind.IsGate || kind.PlaceInLines)
            {
                Assert.IsTrue(WallMending.Covers(kind), $"{kind.name} is a wall piece or gate: mended at dawn");
                gates += kind.IsGate ? 1 : 0;
                walls += kind.IsGate ? 0 : 1;
            }
            else if (trap)
            {
                Assert.IsTrue(WallMending.Covers(kind), $"{kind.name} is a trap: mended at dawn");
                traps++;
            }
            else if (works || kind.name == "Hut" || kind.name == "StorageShed")
            {
                Assert.IsFalse(WallMending.Covers(kind), $"{kind.name} is a home or workplace: left to the keeper's order");
                others++;
            }
        }

        Assert.Greater(walls, 0, "wall pieces were checked");
        Assert.Greater(gates, 0, "gates were checked");
        Assert.Greater(traps, 0, "traps were checked");
        Assert.Greater(paths, 0, "paths were checked");
        Assert.Greater(others, 1, "homes and workplaces were checked");
        Assert.IsFalse(WallMending.Covers(null));
    }

    [Test]
    public void ADawnAway_WaitsForHome_AndANewGameForgetsIt()
    {
        WallMending.ForgetGame();
        Assert.IsFalse(WallMending.Due);
        WallMending.Dawn();
        Assert.IsTrue(WallMending.Due, "a dawn leaves the walls' mending to order");
        WallMending.Tick(new SettlementState(), 600f);
        Assert.IsTrue(WallMending.Due, "away from one's own Haven (no portal here) it waits for home, not lost");
        WallMending.ForgetGame();
        Assert.IsFalse(WallMending.Due, "a new game or a load doesn't mend the last game's walls");

        // Each dawn, at home or passed away, leaves it to order (HavenDecisions' twin: HavenDawn is the one way a dawn passes).
        string meals = File.ReadAllText("Assets/_Project/Scripts/Settlement/ResidentMeals.cs");
        Match pass = Regex.Match(meals, @"public static void Pass\(\)\s*\{(?:(?!\n    \}).)*", RegexOptions.Singleline);
        Assert.IsTrue(pass.Success, "HavenDawn.Pass was found");
        StringAssert.Contains("WallMending.Dawn()", pass.Value, "every dawn leaves the walls to mend");
        StringAssert.Contains("WallMending.Tick(", File.ReadAllText("Assets/_Project/Scripts/Settlement/SettlementSystem.cs"),
            "and the Haven orders it once home has settled");
    }

    [Test]
    public void TheMorning_IsOneLine_SayingWhatWasOrderedWhatItCostAndWhatWaits_AndNothingWhenNothingWasOrdered()
    {
        Assert.IsNull(WallMending.Line(0, 0, true, false, ""), "nothing hurt: nothing to say");
        Assert.IsNull(WallMending.Line(0, 4, true, false, ""), "nothing ordered: no feed line every morning (the hurt-buildings alert stands)");

        string one = WallMending.Line(1, 0, true, false, "4 Log");
        StringAssert.Contains("1 wall repair ", one);
        StringAssert.Contains("4 Log from the chests", one, "the morning names what it spent");
        StringAssert.DoesNotContain("wait", one, "all ordered: nothing waits");

        string some = WallMending.Line(3, 2, true, true, "9 Log, 2 Stone");
        StringAssert.Contains("3 wall and trap repairs", some);
        StringAssert.Contains("9 Log, 2 Stone", some);
        StringAssert.Contains("2 more wait", some, "what the cap or the chests left is said");
        string traps = WallMending.Line(2, 1, false, true, "");
        StringAssert.Contains("2 trap repairs", traps);
        StringAssert.Contains("1 more waits", traps);
        StringAssert.DoesNotContain("chests", traps, "nothing paid (free costs): no spend named");

        int checkedLines = 0;
        foreach (string line in new[] { one, some, traps })
        {
            Assert.IsFalse(line.Contains("\n"), $"one line: {line}");
            Assert.Less(line.Length, 110, $"short: {line}");
            checkedLines++;
        }

        Assert.AreEqual(3, checkedLines);
    }

    private readonly List<Object> made = new List<Object>();

    private T Make<T>(string name) where T : ScriptableObject
    {
        var one = ScriptableObject.CreateInstance<T>();
        one.name = name;
        made.Add(one);
        return one;
    }

    // Each piece (by its place in the dawn's order, broken first) costs what its row says: (material, amount) pairs.
    private static WallMending.CostOf<int> Costs(params (Object what, int amount)[][] rows) =>
        (int piece, out List<ResourceAmount> resources, out List<ItemAmount> items) =>
        {
            resources = new List<ResourceAmount>();
            items = new List<ItemAmount>();
            foreach ((Object what, int amount) in rows[System.Math.Min(piece, rows.Length - 1)])
            {
                if (what is ResourceDefinition resource) resources.Add(new ResourceAmount(resource, amount));
                if (what is ItemDefinition item) items.Add(new ItemAmount(item, amount));
            }
        };

    private static IEnumerable<int> Pieces(int count) => Enumerable.Range(0, count);

    [Test]
    public void TheDawn_OrdersAFewAtATime_BrokenFirst_NeverMoreThanItsShareOfAMaterial_NorWhatAPlanWaitsFor()
    {
        var log = Make<ResourceDefinition>("Log");
        var stone = Make<ResourceDefinition>("Stone");
        var band = Make<ItemDefinition>("Iron Band");
        int cases = 0;

        // The cap: eight hurt pieces at a log each, logs to spare: only the first three in the dawn's order, the rest wait.
        var asked = new List<int>();
        var spent = new Dictionary<Object, int>();
        int ordered = WallMending.OrderWithin(Pieces(8), Costs(new (Object, int)[] { (log, 1) }), piece => { asked.Add(piece); return true; },
            _ => 1000, 3, spent, out int waiting);
        Assert.AreEqual(3, ordered, "no more than the cap a dawn");
        Assert.AreEqual(5, waiting, "the rest wait for a later dawn");
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, asked, "in the dawn's order (broken first), and none past the cap is even paid for");
        Assert.AreEqual(3, spent[log], "what was spent is added up for the morning line");
        cases++;

        // No cap (0): every one.
        Assert.AreEqual(8, WallMending.OrderWithin(Pieces(8), Costs(new (Object, int)[] { (log, 1) }), _ => true, _ => 1000, 0, null, out waiting));
        Assert.AreEqual(0, waiting);
        cases++;

        // Its share: 20 logs at half, so never past 10 spent; pieces at 4 logs each: two of four.
        const int logs = 20;
        spent.Clear();
        ordered = WallMending.OrderWithin(Pieces(4), Costs(new (Object, int)[] { (log, 4) }), _ => true,
            material => WallMending.Spendable(logs, 0.5f, 0), 0, spent, out waiting);
        Assert.AreEqual(2, ordered);
        Assert.AreEqual(2, waiting);
        Assert.LessOrEqual(spent[log], logs / 2, "never more than half the chests' logs in one dawn");
        cases++;

        // A plan waiting for 15 of those logs keeps them: only the 5 above it, one piece.
        ordered = WallMending.OrderWithin(Pieces(4), Costs(new (Object, int)[] { (log, 4) }), _ => true,
            material => WallMending.Spendable(logs, 0.5f, 15), 0, null, out waiting);
        Assert.AreEqual(1, ordered, "the walls never eat into what a plan waits for");
        Assert.AreEqual(3, waiting);
        cases++;

        // A piece the chests can't spare for doesn't hold up the next: the first wants stone there is none of, the next a log and a band.
        spent.Clear();
        var have = new Dictionary<Object, int> { [log] = 10, [band] = 1 };
        ordered = WallMending.OrderWithin(Pieces(2), Costs(new (Object, int)[] { (stone, 2) }, new (Object, int)[] { (log, 1), (band, 1) }),
            _ => true, material => have.TryGetValue(material, out int n) ? n : 0, 0, spent, out waiting);
        Assert.AreEqual(1, ordered);
        Assert.AreEqual(1, waiting);
        Assert.IsFalse(spent.ContainsKey(stone), "nothing spent on the one left");
        Assert.AreEqual(1, spent[band], "items count as materials too");
        cases++;

        // A repair that can't be ordered after all (Construction refuses) waits and costs nothing.
        spent.Clear();
        ordered = WallMending.OrderWithin(Pieces(2), Costs(new (Object, int)[] { (log, 1) }), piece => piece == 1, _ => 1000, 0, spent, out waiting);
        Assert.AreEqual(1, ordered);
        Assert.AreEqual(1, waiting);
        Assert.AreEqual(1, spent[log], "only the one ordered is paid for");
        cases++;

        Assert.AreEqual(6, cases);
    }

    [Test]
    public void WhatADawnMaySpend_IsAShareOfTheChests_AboveWhatPlansWaitFor_AndOnlyTheHurtAreMended()
    {
        Assert.AreEqual(0, WallMending.Spendable(0, 0.5f, 0), "nothing held, nothing spent");
        Assert.AreEqual(0, WallMending.Spendable(1, 0.5f, 0), "half of one log is none: the last log stays");
        Assert.AreEqual(5, WallMending.Spendable(10, 0.5f, 0));
        Assert.AreEqual(10, WallMending.Spendable(10, 1f, 0), "a share of 1 is the old way: all of it");
        Assert.AreEqual(2, WallMending.Spendable(10, 0.5f, 8), "a plan's 8 kept: only the 2 above it");
        Assert.AreEqual(0, WallMending.Spendable(10, 0.5f, 20), "a plan wanting more than there is keeps it all");

        Assert.IsFalse(WallMending.WantsMending(0.8f, false, 0.75f), "a scratch costs nothing and raises no scaffold");
        Assert.IsTrue(WallMending.WantsMending(0.7f, false, 0.75f), "hurt below the line: mended");
        Assert.IsTrue(WallMending.WantsMending(0.9f, true, 0.75f), "broken is always mended");
        Assert.IsTrue(WallMending.WantsMending(0.99f, false, 1f), "a line of 1 is the old way: every scratch");

        // The user's rule as data (building-10: "up to a small cap"): on by default, for every save.
        WardBreachSettings rules = WardBreachSettings.Current;
        Assert.Less(rules.MendAtDawnBelow, 1f, "a scratch isn't mended at dawn");
        Assert.Greater(rules.MendAtDawnBelow, 0f, "but the hurt are");
        Assert.Greater(rules.MendAtDawnMostRepairs, 0, "a few a dawn, not the whole wall line");
        Assert.Less(rules.MendAtDawnSpendShare, 1f, "one dawn never empties the chests");
        Assert.Greater(rules.MendAtDawnSpendShare, 0f);
        Assert.IsTrue(rules.MendAtDawnKeepsPlanMaterials, "the walls never starve a plan");
    }

    [Test]
    public void ADawnPassedAway_IsOrderedBeforeTheBuildersTimeIsSpent_AndTheBuildersGoOnToItAway()
    {
        // As home loads, the dawn's repairs are ordered before the builders' time saved away is shared out, so it reaches them.
        string builders = File.ReadAllText("Assets/_Project/Scripts/Settlement/ResidentBuilders.cs");
        int order = builders.IndexOf("WallMending.OrderDue(", System.StringComparison.Ordinal);
        int take = builders.IndexOf(".TakeBuilderSeconds()", System.StringComparison.Ordinal);
        Assert.Greater(order, 0, "ResidentBuilders orders the dawn's mending");
        Assert.Greater(take, order, "before it takes the time saved away");

        // Home's next dawn, as DayNightCycle counts a dawn passed away: at 6:00.
        Assert.AreEqual(1f, WallMending.HoursToDawn(5f), 0.0001f);
        Assert.AreEqual(23f, WallMending.HoursToDawn(7f), 0.0001f);
        Assert.AreEqual(24f, WallMending.HoursToDawn(6f), 0.0001f, "from dawn itself, the next is a day away");
        Assert.AreEqual(6.5f, WallMending.HoursToDawn(23.5f), 0.0001f);

        // Away, the builders want to be at the walls once that dawn has come, until the time put in covers them (and the scaffolds).
        var home = new SettlementState();
        float rate = HomeLifeSettings.Current.BuilderWorkPerSecond;
        Assert.Greater(rate, 0f);
        Assert.IsFalse(home.HandsWanted(0f), "no scaffolds, no dawn's walls: the builders stay at their benches");
        Assert.IsTrue(home.HandsWanted(10f), "home's dawn come round: the walls it mends want them");
        home.AddBuilderSeconds(9f / rate);
        Assert.IsTrue(home.HandsWanted(10f), "9 of 10 put in: still wanted");
        home.AddBuilderSeconds(2f / rate);
        Assert.IsFalse(home.HandsWanted(10f), "covered: back to their benches");
        home.NoteScaffolds(true, 5f);
        Assert.IsTrue(home.HandsWanted(10f), "with scaffolds left standing too, both are worked (11 of 15)");
        Assert.IsFalse(home.HandsWanted(0f), "the scaffolds alone are covered, as before");
        home.NoteScaffolds(true, 0f);
        Assert.IsTrue(home.HandsWanted(0f), "scaffolds whose work isn't known want hands, as before");

        Assert.AreEqual(0f, WallMending.WorkWaitingAway(home), "only one's own Haven's builders go on to its walls");
        Assert.AreEqual(home.HandsWanted(0f), home.ScaffoldsWantHands, "a Haven not one's own: the scaffolds alone, as before");
        WallMending.ForgetGame();
        Assert.AreEqual(0f, WallMending.WorkWaitingAway(GameSession.Home), "nothing noted ahead (a new game, a load): no dawn's work away");
    }

    [Test]
    public void TheBuildersLineHome_JoinsItsParts_AndNamesTheDawnsRepairsTogether()
    {
        Assert.AreEqual("", ResidentBuilders.Clauses(new List<string>()));
        Assert.AreEqual("the Hut stands", ResidentBuilders.Clauses(new[] { "the Hut stands" }));
        Assert.AreEqual("the Hut stands, and the walls are mended", ResidentBuilders.Clauses(new[] { "the Hut stands", "the walls are mended" }),
            "two parts as the line always read");
        Assert.AreEqual("a, b, and c", ResidentBuilders.Clauses(new[] { "a", "b", "c" }));
        Assert.AreEqual("walls", WallMending.Kinds(new List<Construction>()), "the dawn's repairs, said together");
    }

    [Test]
    public void ARepairTheDawnOrdered_IsSavedAsQuiet_AndOtherOrdersSaveAsBefore()
    {
        definition = ScriptableObject.CreateInstance<BuildingDefinition>();
        definition.name = "Test Palisade";
        definition.ConfigureBuildingUp(6f, 5, new BuildingLevel[0]);
        holder = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var building = holder.AddComponent<BuildingObject>();
        var data = new SerializedObject(building);
        data.FindProperty("definition").objectReferenceValue = definition;
        data.ApplyModifiedPropertiesWithoutUndo();
        Construction construction = holder.AddComponent<Construction>();

        construction.RestoreState("1,1,0,1,,,r0.4q");
        Assert.IsTrue(construction.RepairOrdered, "a dawn's order comes back from a save");
        Assert.AreEqual("1,1,0,1,,,r0.4q", construction.CaptureState(), "with its share and its quiet end");

        construction.RestoreState("1,1,0,1,,,rq");
        Assert.AreEqual("1,1,0,1,,,r1q", construction.CaptureState(), "a bare quiet order: all of it");

        construction.RestoreState("1,1,0,1,,,r0.4");
        Assert.AreEqual("1,1,0,1,,,r0.4", construction.CaptureState(), "the keeper's or player's own order is told when done, as before");

        construction.RestoreState("1,1,0,1");
        Assert.IsFalse(construction.RepairOrdered);
        Assert.AreEqual("1,1,0,1", construction.CaptureState(), "no order: saved as it always was");
    }
}
