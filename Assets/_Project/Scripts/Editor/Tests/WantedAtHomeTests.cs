using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Wanted at home (Docs/SystemsGapReview_2026-11-19.md §1): the portal's next tier and up to three tracked building levels say what they
/// still need, less what is home; through the real settlement, the shipped costs and a material pool as the game makes one.
/// </summary>
public sealed class WantedAtHomeTests
{
    private static ContentDatabase Content => Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);

    [Test]
    public void ThePortalsNextTier_IsAlwaysWanted_LessWhatIsHome()
    {
        var settlement = new SettlementState();
        settlement.RepairPortal();
        SettlementSettings.WardLevel next = PortalTiers.Next(settlement);
        Assert.IsNotNull(next, "a repaired portal has a next tier");
        Assert.Greater(next.cost.Count, 0);
        ResourceAmount first = next.cost[0];

        var stash = new ResourceStorage(9999);
        stash.Add(first.Resource, first.Amount - 2);
        var home = new MaterialPool(new ResourceStorage(), new ItemContainer(4, 4), stash, new ItemContainer(4, 4));
        List<WantedAtHome.Want> wants = WantedAtHome.Compute(WantedAtHome.Targets(settlement, new CharacterProgress(), Content), home);
        WantedAtHome.Want want = wants.Find(w => w.Resource == first.Resource);
        Assert.AreEqual(2, want.Short, $"{first.Resource.DisplayName}: two more than the stash holds");
        StringAssert.Contains("portal", want.For);

        stash.Add(first.Resource, 5);
        wants = WantedAtHome.Compute(WantedAtHome.Targets(settlement, new CharacterProgress(), Content), home);
        Assert.IsFalse(wants.Exists(w => w.Resource == first.Resource), "all of it home: no longer wanted");
    }

    [Test]
    public void ATrackedLevel_WantsItsCost_AndAFourthLetsTheOldestGo()
    {
        var smithy = AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Project/Data/Buildings/Forge.asset");
        Assert.IsNotNull(smithy);
        BuildingLevel second = smithy.UpgradeTo(2);
        Assert.IsNotNull(second, "the Smithy has a second tier");
        Assert.Greater(second.cost.Count, 0);
        var progress = new CharacterProgress();
        Assert.IsTrue(progress.ToggleTracked(WantedAtHome.BuildingKey(smithy, 2), WantedAtHome.MostTracked));
        List<WantedAtHome.Target> targets = WantedAtHome.Targets(new SettlementState(), progress, Content);
        WantedAtHome.Target tracked = targets.Find(t => t.Name.Contains(smithy.DisplayName));
        Assert.IsNotNull(tracked, "the tracked level is a target");
        Assert.AreEqual(second.cost.Count, tracked.Items.Count);
        List<WantedAtHome.Want> wants = WantedAtHome.Compute(targets, new MaterialPool(new ResourceStorage(), new ItemContainer(4, 4)));
        Assert.IsTrue(wants.Exists(w => w.Item == second.cost[0].Item && w.Short == second.cost[0].Amount), "nothing home: the whole cost is wanted");

        progress.ToggleTracked("building:a:2", WantedAtHome.MostTracked);
        progress.ToggleTracked("building:b:2", WantedAtHome.MostTracked);
        progress.ToggleTracked("building:c:2", WantedAtHome.MostTracked);
        Assert.AreEqual(WantedAtHome.MostTracked, progress.Tracked.Count);
        Assert.IsFalse(progress.IsTracked(WantedAtHome.BuildingKey(smithy, 2)), "the oldest went");
        Assert.IsFalse(progress.ToggleTracked("building:c:2", WantedAtHome.MostTracked), "tracked again: untracked");
    }

    // Yrsa's kitchen takes Tin Bars, and tin runs out on bronze first: the quest that asks for it says so from its start (2026-12-12).
    [Test]
    public void WhatAQuestAsksBuilt_IsWanted_UntilItIsBuilt()
    {
        QuestDefinition quest = AssetDatabase.LoadAssetAtPath<QuestDefinition>("Assets/_Project/Data/Quests/HeavyLoads.asset");
        int build = -1, raise = -1;
        for (int i = 0; i < quest.Objectives.Count; i++)
        {
            build = quest.Objectives[i].Type == ObjectiveType.BuildStructure ? i : build;
            raise = quest.Objectives[i].Type == ObjectiveType.UpgradeBuilding ? i : raise;
        }

        Assert.IsTrue(build >= 0 && raise >= 0);
        var log = new QuestLog();
        var progress = new CharacterProgress();
        int without = WantedAtHome.Targets(new SettlementState(), progress, Content, log).Count;
        log.Restore(quest, QuestStatus.Active, new int[quest.Objectives.Count]);
        List<WantedAtHome.Target> targets = WantedAtHome.Targets(new SettlementState(), progress, Content, log);
        Assert.AreEqual(without + 2, targets.Count, "what it has built and what it has raised");
        BuildingDefinition yard = quest.Objectives[build].Building;
        WantedAtHome.Target wanted = targets.Find(target => target.Name.Contains(yard.DisplayName));
        CollectionAssert.AreEqual(yard.ConstructionItems, wanted.Items);

        // Paid for and going up, its materials are spent: asking for them again sent the player for a second load (review 2026-12-12).
        var building = new SettlementState();
        building.NotePlans(null, new[] { WantedAtHome.BuildingKey(yard, 1) });
        Assert.AreEqual(without + 1, WantedAtHome.Targets(building, progress, Content, log).Count, "the scaffold stands: only the raise is wanted");

        var done = new int[quest.Objectives.Count];
        done[raise] = quest.Objectives[raise].Amount;
        done[build] = quest.Objectives[build].Amount;
        log.Restore(quest, QuestStatus.Active, done);
        Assert.AreEqual(without, WantedAtHome.Targets(new SettlementState(), progress, Content, log).Count, "built: no longer wanted");
    }

    // UI gap F1: a recipe tracked in the journal is gathered for like a building level, so the briefing, pickups and results count it.
    [Test]
    public void ATrackedRecipe_IsWanted_LessWhatIsHome_AndLetGoItIsNot()
    {
        RecipeDefinition recipe = null;
        foreach (string guid in AssetDatabase.FindAssets("t:RecipeDefinition", new[] { "Assets/_Project/Data" }))
        {
            var found = AssetDatabase.LoadAssetAtPath<RecipeDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (found != null && found.ResourceCost.Count > 0 && found.ResourceCost[0].Resource != null && found.ResourceCost[0].Amount > 1
                && Content.FindRecipe(found.Id) == found)
            {
                recipe = found;
                break;
            }
        }

        Assert.IsNotNull(recipe, "a shipped recipe with a resource cost");
        ResourceAmount cost = recipe.ResourceCost[0];
        var progress = new CharacterProgress();
        var stash = new ResourceStorage(9999);
        stash.Add(cost.Resource, 1);
        var home = new MaterialPool(new ResourceStorage(), new ItemContainer(4, 4), stash, new ItemContainer(4, 4));
        Assert.IsFalse(WantedAtHome.Compute(WantedAtHome.Targets(new SettlementState(), progress, Content), home)
            .Exists(w => w.For == recipe.DisplayName), "not tracked: not wanted for it");

        progress.Journal.Track(recipe.Id, true);
        List<WantedAtHome.Want> wants = WantedAtHome.Compute(WantedAtHome.Targets(new SettlementState(), progress, Content), home);
        WantedAtHome.Want want = wants.Find(w => w.Resource == cost.Resource);
        Assert.AreEqual(cost.Resource, want.Resource, $"{recipe.DisplayName}: {cost.Resource.DisplayName} is wanted");
        Assert.GreaterOrEqual(want.Need, cost.Amount, "at least the recipe's share");
        Assert.AreEqual(1, want.Have, "less what is home");

        Dictionary<Object, TrackedCosts.Want> stores = TrackedCosts.Wanted(WantedAtHome.Targets(new SettlementState(), progress, Content));
        StringAssert.Contains(recipe.DisplayName, stores[cost.Resource].For, "the Stores flag it for the recipe");
    }

    // Review 2026-12-07: ten Copper at home said "everything is home" for two targets that each wanted ten.
    [Test]
    public void Home_IsSharedOut_SoTwoTargetsDontBothCountTheSameOre()
    {
        string guid = AssetDatabase.FindAssets("t:ResourceDefinition", new[] { "Assets/_Project/Data" })[0];
        var ore = AssetDatabase.LoadAssetAtPath<ResourceDefinition>(AssetDatabase.GUIDToAssetPath(guid));
        var first = new WantedAtHome.Target { Name = "first" };
        first.Resources.Add(new ResourceAmount(ore, 10));
        var second = new WantedAtHome.Target { Name = "second" };
        second.Resources.Add(new ResourceAmount(ore, 10));
        var targets = new List<WantedAtHome.Target> { first, second };

        var stash = new ResourceStorage(9999);
        stash.Add(ore, 10);
        var home = new MaterialPool(new ResourceStorage(), new ItemContainer(4, 4), stash, new ItemContainer(4, 4));
        List<Dictionary<Object, int>> shares = WantedAtHome.Allot(targets, home);
        Assert.IsTrue(WantedAtHome.IsWhole(first, shares[0]), "the first in order takes the ten");
        Assert.IsFalse(WantedAtHome.IsWhole(second, shares[1]), "none left for the second");

        stash.Add(ore, 10);
        shares = WantedAtHome.Allot(targets, home);
        Assert.IsTrue(WantedAtHome.IsWhole(first, shares[0]) && WantedAtHome.IsWhole(second, shares[1]), "twenty: both whole");
    }

    // A fuller homecoming (§2): what a station holds ready, what the people made, and an answerable ask, each a line.
    [Test]
    public void TheHomecoming_SaysWhatIsReady_AndWhatThePeopleMade()
    {
        var home = new SettlementState();
        var player = new GameObject("Player", typeof(Player), typeof(ItemInventory));
        try
        {
            Assert.AreEqual(0, Homecoming.Compose(player.GetComponent<Player>(), home).FindAll(l => !l.StartsWith("Within reach")).Count, "nothing waiting: nothing to say");
            var plank = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Project/Data/Items/Materials/StoneBlock.asset");
            home.MadeByWorkers[plank] = 4;
            List<string> lines = Homecoming.Compose(player.GetComponent<Player>(), home);
            Assert.IsTrue(lines.Exists(l => l.Contains("Your people made 4 " + plank.DisplayName)), string.Join(" | ", lines));
            Assert.LessOrEqual(lines.Count, Homecoming.MostLines);
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    // A reason to stay (§4): a stage that reveals a cache has one to place, a real Loot Cache.
    [Test]
    public void EveryStageReveal_HasACacheToPlace()
    {
        int reveals = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:RaidDefinition", new[] { "Assets/_Project/Data" }))
        {
            var raid = AssetDatabase.LoadAssetAtPath<RaidDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (raid == null || raid.Stages == null)
            {
                continue;
            }

            foreach (RaidStage stage in raid.Stages)
            {
                if (stage == null || stage.Reveal == RaidStage.RevealKind.None)
                {
                    continue;
                }

                reveals++;
                Assert.IsNotNull(stage.RevealCache, $"{raid.name} › {stage.DisplayName}: a reveal with no cache");
                Assert.IsNotNull(stage.RevealCache.GetComponent<LootCache>(), $"{raid.name} › {stage.DisplayName}: {stage.RevealCache.name} is no Loot Cache");
                Assert.GreaterOrEqual(stage.RevealLoot, 1f);
            }
        }

        Assert.Greater(reveals, 0, "the raids reveal something to stay for");
    }
}
