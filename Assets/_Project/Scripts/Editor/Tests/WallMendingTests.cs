using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The keeper's rule "Keep the walls mended" (the user's answer 13, 2026-12-10; WallMending, KeeperRules): on by default, the keeper's word
/// kept through a save and old saves mending their walls, turned by one decision; walls, gates and traps mended, never paths, homes or
/// workplaces; a dawn away waiting for home; one morning line; and the dawn's repairs finished without a line each, through a save.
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
    public void TheMorning_IsOneLine_SayingWhatWasOrderedAndWhatWaits_AndNothingWhenNothingWasPaid()
    {
        Assert.IsNull(WallMending.Line(0, 0, true, false), "nothing hurt: nothing to say");
        Assert.IsNull(WallMending.Line(0, 4, true, false), "nothing paid: no feed line every morning (the hurt-buildings alert stands)");

        string one = WallMending.Line(1, 0, true, false);
        StringAssert.Contains("1 wall repair ", one);
        StringAssert.DoesNotContain("wait", one, "all paid: nothing waits");

        string some = WallMending.Line(3, 2, true, true);
        StringAssert.Contains("3 wall and trap repairs", some);
        StringAssert.Contains("2 more wait", some, "what the chests couldn't pay is said");
        string traps = WallMending.Line(2, 1, false, true);
        StringAssert.Contains("2 trap repairs", traps);
        StringAssert.Contains("1 more waits", traps);

        int checkedLines = 0;
        foreach (string line in new[] { one, some, traps })
        {
            Assert.IsFalse(line.Contains("\n"), $"one line: {line}");
            Assert.Less(line.Length, 110, $"short: {line}");
            checkedLines++;
        }

        Assert.AreEqual(3, checkedLines);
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
