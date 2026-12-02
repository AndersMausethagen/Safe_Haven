using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Stone (Docs/StoneEconomy_2026-12-02.md, the user's "do 1-5"): the Dry-stone Wall stands up to more than a fence, cut blocks are worth
/// more than their stone, mortar strengthens the stone walls as Hardwood braces the wooden ones, a Granite whetstone mends edges, and the
/// remembered Old Quarry gives Granite at home.
/// </summary>
public sealed class StoneEconomyTests
{
    private static List<T> All<T>() where T : UnityEngine.Object =>
        AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets/_Project/Data" })
            .Select(g => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(g))).Where(a => a != null).ToList();

    private static ItemDefinition Item(string id) => All<ItemDefinition>().First(i => i.Id == id);

    private static BuildingDefinition Building(string assetName) => All<BuildingDefinition>().First(b => b.name == assetName);

    // A building's health, read from its combat stats asset (stat 0).
    private static float Health(BuildingDefinition building)
    {
        UnityEngine.Object stats = new SerializedObject(building).FindProperty("combatStats").objectReferenceValue;
        Assert.IsNotNull(stats, $"{building.name} has combat stats");
        SerializedProperty list = new SerializedObject(stats).FindProperty("stats");
        for (int i = 0; i < list.arraySize; i++)
        {
            SerializedProperty entry = list.GetArrayElementAtIndex(i);
            if (entry.FindPropertyRelative("stat").intValue == (int)StatType.MaxHealth)
            {
                return entry.FindPropertyRelative("value").floatValue;
            }
        }

        Assert.Fail($"{building.name}: no health in its stats");
        return 0f;
    }

    [TearDown]
    public void TearDown() => GameSession.StartNewGame();

    [Test]
    public void TheDryStoneWall_OutlastsABracedFence_ButNotAPalisade()
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        float fence = Health(Building("Skigard")) * (1f + settings.BracedHealthShare);
        foreach (string piece in new[] { "DryStoneWall", "DryStoneGap" })
        {
            float dry = Health(Building(piece));
            Assert.Greater(dry, fence, $"{piece}: stone stands up to more than a braced wooden fence");
            Assert.Less(dry, Health(Building("Palisade")), $"{piece}: the Palisade is still the stronger wall");
        }
    }

    [Test]
    public void EveryStoneBlock_IsWorthMoreThanTheStoneItIsCutFrom()
    {
        var blocks = new HashSet<ItemDefinition> { Item("rough_stone_block"), Item("stone_bricks"), Item("granite_blocks") };
        List<RecipeDefinition> cuts = All<RecipeDefinition>().Where(r => r.Output != null && blocks.Contains(r.Output)).ToList();
        Assert.GreaterOrEqual(cuts.Count, 4, "the three blocks and their Mason's Frame cuts");
        foreach (RecipeDefinition cut in cuts)
        {
            int stone = cut.ItemCost.Sum(c => c.Item.Value * c.Amount);
            Assert.Greater(cut.Output.Value * cut.OutputAmount, stone, $"{cut.name}: cutting adds worth");
        }
    }

    [Test]
    public void MortaringTheWalls_StrengthensEveryStonePiece_NotWood_AndIsSaved()
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        BuildingDefinition palisade = Building("Palisade");
        string[] stone = { "StoneWall", "StoneWallGate", "DryStoneWall", "DryStoneGap" };
        foreach (string piece in stone)
        {
            Assert.IsTrue(settings.MortaredWalls.Contains(Building(piece)), $"{piece} is mortared");
        }

        Assert.IsTrue(settings.MortarCost.Any(c => c.Item == Item("granite_blocks") && c.Amount > 0), "with Granite Blocks");
        Assert.Greater(settings.MortaredHealthShare, 0f);

        var settlement = new SettlementState();
        Assert.AreEqual(0f, WallBracing.ShareFor(Building("StoneWall"), settlement), "not yet bought");
        settlement.MortarWalls();
        Assert.AreEqual(settings.MortaredHealthShare, WallBracing.ShareFor(Building("StoneWall"), settlement), 1e-4f);
        Assert.AreEqual(0f, WallBracing.ShareFor(palisade, settlement), "a wooden wall isn't mortared");
        settlement.BraceWalls();
        Assert.AreEqual(settings.BracedHealthShare, WallBracing.ShareFor(palisade, settlement), 1e-4f, "bracing still works beside it");
        Assert.AreEqual(settings.MortaredHealthShare, WallBracing.ShareFor(Building("StoneWall"), settlement), 1e-4f, "and doesn't add to stone");

        SaveData data = SaveMapper.ToSaveData(null, new StashStorage(), "SafeHaven", null, DateTime.UtcNow, null, new QuestLog(), settlement, null, new CharacterProgress());
        data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
        LoadedGame loaded = SaveMapper.FromSaveData(data, Resources.Load<ContentDatabase>(ContentDatabase.ResourceName));
        Assert.IsTrue(loaded.Settlement.WallsMortared, "kept");
        Assert.IsTrue(loaded.Settlement.WallsBraced, "and the bracing beside it");
    }

    [Test]
    public void TheWhetstone_MendsEdgesOnly_AndIsCutFromGranite()
    {
        ItemDefinition whetstone = Item("whetstone");
        Assert.Greater(whetstone.GearRepair, 0f);
        List<ItemDefinition> items = All<ItemDefinition>();
        ItemDefinition blade = items.First(i => i.IsWeapon && !i.Weapon.IsShield && !i.Weapon.IsBow && !i.Weapon.IsFishingRod && i.HasDurability);
        ItemDefinition dagger = items.First(i => i != blade && i.IsWeapon && !i.Weapon.IsShield && !i.Weapon.IsBow && !i.Weapon.IsFishingRod && i.HasDurability);
        ItemDefinition shield = items.First(i => i.IsWeapon && i.Weapon.IsShield && i.HasDurability);
        ItemDefinition pick = items.First(i => i.ToolType == ToolType.Pickaxe && i.HasDurability);
        ItemDefinition helm = items.First(i => i.ArmorSlot == ArmorSlot.Head && i.HasDurability);

        // The gear slots as the player wears them (indexed by GearSlot), every piece half worn.
        ItemContainer Worn()
        {
            var worn = new ItemContainer(GearSlots.Count, 1);
            worn.SetSlot((int)GearSlot.MainHand, new ItemStack(blade, 1, 0.5f));
            worn.SetSlot((int)GearSlot.OffHand, new ItemStack(dagger, 1, 0.5f));
            worn.SetSlot((int)GearSlot.PickaxeTool, new ItemStack(pick, 1, 0.5f));
            worn.SetSlot((int)GearSlot.Head, new ItemStack(helm, 1, 0.5f));
            return worn;
        }

        ItemContainer honed = Worn();
        Assert.AreEqual(3, ItemInventory.Mend(honed, whetstone, null), "the blade, the off-hand blade and the pickaxe");
        Assert.AreEqual(0.5f + whetstone.GearRepair, honed.GetSlot((int)GearSlot.MainHand).Durability, 1e-4f);
        Assert.AreEqual(0.5f + whetstone.GearRepair, honed.GetSlot((int)GearSlot.OffHand).Durability, 1e-4f);
        Assert.AreEqual(0.5f + whetstone.GearRepair, honed.GetSlot((int)GearSlot.PickaxeTool).Durability, 1e-4f);
        Assert.AreEqual(0.5f, honed.GetSlot((int)GearSlot.Head).Durability, 1e-4f, "not the helmet");
        Assert.IsFalse(whetstone.Mends(GearSlot.OffHand, shield), "not a shield");

        ItemContainer kitted = Worn();
        Assert.AreEqual(4, ItemInventory.Mend(kitted, Item("fieldrepairkit"), null), "the Field Repair Kit still mends everything");
        RecipeDefinition cut = All<RecipeDefinition>().FirstOrDefault(r => r.Output == whetstone);
        Assert.IsNotNull(cut, "a recipe makes it");
        Assert.IsTrue(cut.ItemCost.Any(c => c.Item == Item("granite")), "from Granite");
        Assert.IsTrue(cut.KnownFromStart, "known from the start");
    }

    [Test]
    public void TheRememberedQuarry_GivesGranite_ToThePlayerAndTheMasons()
    {
        WorkerSettings workers = WorkerSettings.Current;
        ItemDefinition granite = Item("granite");
        Assert.AreEqual(granite, workers.QuarryFind, "masons find Granite");
        Assert.IsNotNull(workers.QuarryFindAfter, "once the quarry is remembered");

        var found = new List<ItemAmount>();
        RingWork.AddQuarryFind(found, workers, workers.QuarryFindChance - 0.01f, open: false);
        Assert.AreEqual(0, found.Count, "nothing before Ravenwood is remembered");
        RingWork.AddQuarryFind(found, workers, workers.QuarryFindChance + 0.01f, open: true);
        Assert.AreEqual(0, found.Count, "a miss is a miss");
        RingWork.AddQuarryFind(found, workers, workers.QuarryFindChance - 0.01f, open: true);
        Assert.AreEqual(1, found.Count);
        Assert.AreEqual(granite, found[0].Item);

        GameSession.StartNewGame();
        Assert.IsFalse(RingWork.QuarryFindOpen(workers), "a new game hasn't remembered the quarry");
        Assert.IsFalse(RingWork.AwayStone(workers, 0f).Any(a => a.Item == granite), "and its masons find none while away");
        GameSession.Quests.ForceComplete(workers.QuarryFindAfter);
        Assert.IsTrue(RingWork.QuarryFindOpen(workers), "remembered, the quarry is open");
        Assert.IsTrue(RingWork.AwayStone(workers, 0f).Any(a => a.Item == granite), "and the masons find Granite while away");
        Assert.IsFalse(RingWork.AwayStone(workers, 0.99f).Any(a => a.Item == granite), "now and then, not always");

        HavenPlaceVerbs verbs = HavenPlaceVerbs.Current;
        Assert.IsTrue(verbs.Finds.Any(f => f.placeId.StartsWith("haven.old_quarry") && f.item == granite && f.everyDays > 0
                                           && f.gate == HavenPlaceVerbs.Gate.QuestDone && f.quest == workers.QuarryFindAfter),
            "the Old Quarry has Granite to take every few days once it is remembered");
    }
}
