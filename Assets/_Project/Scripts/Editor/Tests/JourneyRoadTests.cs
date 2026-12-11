using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Join now, walk the prologue later (Docs/DeepDive2_FirstTwoHours_2026-12-10.md, decision 3; JourneyRoad): a journey made to join a
/// friend at once owes its road. Until it sets out its story waits, the road travels with the character into a friend's Haven and back,
/// and is saved; on the road its kit is set aside, and on arrival it comes back on top of what the road carried home.
/// </summary>
public sealed class JourneyRoadTests
{
    private const string RoadScene = "Prologue_MistyWoods";

    private static T Load<T>(string path) where T : Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        Assert.IsNotNull(asset, path);
        return asset;
    }

    private static ItemDefinition Axe => Load<ItemDefinition>("Assets/_Project/Data/Items/WoodsmansAxe.asset");
    private static ItemDefinition Torch => Load<ItemDefinition>("Assets/_Project/Data/Items/HandTorch.asset");
    private static ItemDefinition Sticks => Load<ItemDefinition>("Assets/_Project/Data/Items/Materials/Sticks.asset");
    private static ResourceDefinition Essence => Load<ResourceDefinition>("Assets/_Project/Data/ResourceInventory/Definitions/PurifiedEssence.asset");
    private static PrologueDefinition Prologue => Load<PrologueDefinition>("Assets/_Project/Data/Prologue/ForestPrologue.asset");
    private static RecipeDefinition EmberPitch => Load<RecipeDefinition>("Assets/_Project/Data/Crafting/Recipes/EmberPitch.asset");
    private static BuildingDefinition Forge => Load<BuildingDefinition>("Assets/_Project/Data/Buildings/Forge.asset");
    private static SkillDefinition FrostRune => Load<SkillDefinition>("Assets/_Project/Data/Skills/FrostRune.asset");
    private static SkillDefinition WhirlingSteel => Load<SkillDefinition>("Assets/_Project/Data/Skills/WhirlingSteel.asset");
    private static SkillDefinition WolfsLunge => Load<SkillDefinition>("Assets/_Project/Data/Skills/WolfsLunge.asset");
    private static ItemDefinition Stew => Load<ItemDefinition>("Assets/_Project/Data/Items/StewedBerries.asset");

    [TearDown]
    public void TearDown() => GameSession.StartNewGame();

    [Test]
    public void AJourneyThatOwesItsRoad_StartsNoQuest_UntilItSetsOut()
    {
        GameSession.StartNewGame();
        var log = new QuestLog();
        var startable = new List<QuestDefinition>();
        foreach (string guid in AssetDatabase.FindAssets("t:QuestDefinition"))
        {
            var quest = AssetDatabase.LoadAssetAtPath<QuestDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (quest != null && log.PrerequisitesMet(quest) && !log.IsClosed(quest))
            {
                startable.Add(quest);
            }
        }

        Assert.IsTrue(startable.Contains(Load<QuestDefinition>("Assets/_Project/Data/Quests/Awakening.asset")),
            "the first quest has nothing before it: it is one of those held back");

        GameSession.Progress.Road.Owe();
        Assert.IsTrue(JourneyRoad.HoldsQuests);
        int held = 0;
        foreach (QuestDefinition quest in startable)
        {
            Assert.IsFalse(log.TryStart(quest), $"{quest.name} began before the road was walked");
            Assert.IsFalse(log.TryStart(quest, prerequisitesAside: true), $"{quest.name} began from a rescue before the road was walked");
            Assert.AreEqual(QuestStatus.NotStarted, log.StatusOf(quest));
            held++;
        }

        Assert.Greater(held, 0);

        // Setting out on the road (the prologue's first moment) lets the story begin: each one held back now starts.
        var player = new GameObject("Walker");
        try
        {
            Assert.IsTrue(GameSession.Progress.Road.SetAsideFor(player));
            Assert.IsFalse(JourneyRoad.HoldsQuests);
            foreach (QuestDefinition quest in startable)
            {
                if (log.StatusOf(quest) == QuestStatus.NotStarted && !log.IsClosed(quest) && log.PrerequisitesMet(quest))
                {
                    Assert.IsTrue(log.TryStart(quest), $"{quest.name} still waits once the road is under way");
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void TheRoad_SurvivesASave_KitAndAll()
    {
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        Assert.IsNotNull(content);
        var progress = new CharacterProgress();
        // What they knew as the road began: a recipe, a plan, a found essence, two skills on their bar, the quickbar and a kept item.
        var found = new ResourceStorage();
        found.MarkDiscovered(Essence);
        var bar = new SkillDefinition[SkillLoadout.SlotCount];
        bar[1] = WhirlingSteel;
        bar[3] = FrostRune;
        var barItems = new ItemDefinition[SkillLoadout.SlotCount];
        barItems[6] = Stew;
        PlayerSnapshot knew = PlayerSnapshot.Capture(null, found, new[] { EmberPitch }, null, new[] { Forge })
            .WithSkills(new[] { WhirlingSteel, FrostRune }, bar).WithSkillBarItems(barItems).WithQuickItems(new[] { Stew })
            .WithKeptItems(new[] { Sticks });
        progress.Road.Restore(true, true,
            new[]
            {
                new PlayerSnapshot.SlotRecord((int)GearSlot.MainHand, new ItemStack(Axe, 1).WithDurability(0.6f)),
                new PlayerSnapshot.SlotRecord((int)GearSlot.OffHand, new ItemStack(Torch, 1)),
            },
            new[] { new ItemStack(Sticks, 7) },
            new[] { new ResourceAmount(Essence, 5) },
            knew);

        SaveData data = SaveMapper.ToSaveData(null, new StashStorage(), RoadScene, null, DateTime.UtcNow, null, new QuestLog(), new SettlementState(), null,
            progress);
        data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
        JourneyRoad back = SaveMapper.FromSaveData(data, content).Progress.Road;

        Assert.IsTrue(back.Owed);
        Assert.IsTrue(back.Walking);
        Assert.AreEqual(2, back.Worn.Count);
        Assert.AreSame(Axe, back.Worn[0].Stack.Item);
        Assert.AreEqual((int)GearSlot.MainHand, back.Worn[0].Index, "in the slot it was worn in");
        Assert.AreEqual(0.6f, back.Worn[0].Stack.Durability, 0.001f, "worn as it was");
        Assert.AreSame(Torch, back.Worn[1].Stack.Item);
        Assert.AreEqual((int)GearSlot.OffHand, back.Worn[1].Index);
        Assert.AreEqual(1, back.Carried.Count);
        Assert.AreSame(Sticks, back.Carried[0].Item);
        Assert.AreEqual(7, back.Carried[0].Count);
        Assert.AreEqual(1, back.Essences.Count);
        Assert.AreSame(Essence, back.Essences[0].Resource);
        Assert.AreEqual(5, back.Essences[0].Amount);

        PlayerSnapshot known = back.Knowledge;
        Assert.IsNotNull(known, "what they knew is kept with the road");
        CollectionAssert.AreEqual(new[] { EmberPitch }, known.KnownRecipes);
        CollectionAssert.AreEqual(new[] { Forge }, known.KnownBuildings);
        CollectionAssert.Contains(known.Discovered, Essence);
        CollectionAssert.AreEquivalent(new[] { WhirlingSteel, FrostRune }, known.KnownSkills);
        Assert.IsNotNull(known.SkillBar);
        Assert.AreSame(WhirlingSteel, known.SkillBar[1], "on the bar where it was");
        Assert.AreSame(FrostRune, known.SkillBar[3]);
        Assert.AreSame(Stew, known.SkillBarItems[6]);
        CollectionAssert.AreEqual(new[] { Stew }, known.QuickBar);
        CollectionAssert.AreEqual(new[] { Sticks }, known.KeptItems);
        Assert.AreEqual(0, known.Slots.Count + known.Gear.Count + known.Pocket.Count + known.Resources.Count, "knowledge only: no belongings");

        // A save from before: nothing owed, nothing set aside.
        data.progress.road = null;
        JourneyRoad older = SaveMapper.FromSaveData(data, content).Progress.Road;
        Assert.IsFalse(older.Owed);
        Assert.IsFalse(older.Walking);
        Assert.AreEqual(0, older.Worn.Count + older.Carried.Count + older.Essences.Count);
        Assert.IsNull(older.Knowledge);
        Assert.IsFalse(JourneyRoad.IsVisitingOnly(data));
    }

    [Test]
    public void AVisitingOnlyJourney_TravelsWithTheCharacter_AndIsSeenInItsSave()
    {
        var progress = new CharacterProgress();
        progress.Road.Owe();
        SaveData guest = SaveMapper.ToSaveData(JourneyRoad.WornKit(Prologue.KitCarriedHome()), new StashStorage(), RoadScene, null, DateTime.UtcNow, null,
            new QuestLog(), new SettlementState(), null, progress);
        SaveData host = SaveMapper.ToSaveData(null, new StashStorage(), "SafeHaven", null, DateTime.UtcNow, null, new QuestLog(), new SettlementState(), null,
            new CharacterProgress());
        Assert.IsTrue(JourneyRoad.IsVisitingOnly(guest));
        Assert.IsFalse(JourneyRoad.IsVisitingOnly(host));

        SaveData visit = HavenVisit.Combine(HavenVisit.WorldOf(host, true), guest);
        Assert.IsTrue(JourneyRoad.IsVisitingOnly(visit), "the road goes into the friend's Haven with the character");
        Assert.AreEqual("SafeHaven", visit.scene);
        Assert.AreEqual(Prologue.KitCarriedHome().Count, visit.player.gear.Count, "the visitor wears the road's kit");

        SaveData back = HavenVisit.KeepHome(guest, visit);
        Assert.IsTrue(JourneyRoad.IsVisitingOnly(back), "and comes home with it, still owed");
        Assert.AreEqual(RoadScene, back.scene, "home is still where the road starts");

        var info = new SaveSlotInfo("probe", back, null, DateTime.Now);
        Assert.IsTrue(info.VisitingOnly);
        Assert.AreEqual("Visiting only", info.Place);

        // Set out on: no longer only visiting (an invite waits until home, as for anyone on the road).
        progress.Road.Restore(true, true, null, null, null);
        SaveData walking = SaveMapper.ToSaveData(null, new StashStorage(), RoadScene, null, DateTime.UtcNow, null, new QuestLog(), new SettlementState(), null,
            progress);
        Assert.IsFalse(JourneyRoad.IsVisitingOnly(walking));
        Assert.IsFalse(new SaveSlotInfo("probe", walking, null, DateTime.Now).VisitingOnly);
    }

    [Test]
    public void TheKit_IsSetAside_ForTheRoad_AndComesBackOnTopOfWhatTheRoadCarriesHome()
    {
        GameSession.StartNewGame();
        JourneyRoad road = GameSession.Progress.Road;
        var player = new GameObject("Visitor");
        try
        {
            var equipment = player.AddComponent<PlayerEquipment>();
            var pouch = player.AddComponent<ResourceInventory>();
            ItemInventory items = player.GetComponent<ItemInventory>();
            ItemContainer bag = items.Container;
            ItemContainer gear = equipment.Gear.Slots;
            ItemDefinition rucksack = Prologue.StartingBackpack;
            Assert.IsNotNull(rucksack);
            bag.Add(Axe, 1);
            Assert.IsTrue(equipment.EquipFromBag(Axe));
            bag.Add(rucksack, 1);
            Assert.IsTrue(equipment.EquipFromBag(rucksack));
            int axeSlot = SlotOf(gear, Axe);
            int packSlot = SlotOf(gear, rucksack);
            Assert.GreaterOrEqual(axeSlot, 0);
            Assert.GreaterOrEqual(packSlot, 0);
            bag.Add(Sticks, 7);
            items.SafePocket.Add(Torch, 1);
            pouch.Storage.PutBack(Essence, 5);

            Assert.IsFalse(road.SetAsideFor(player), "nothing is set aside on a journey that owes no road");
            Assert.AreSame(Axe, gear.GetSlot(axeSlot).Item);

            road.Owe();
            Assert.IsTrue(road.SetAsideFor(player));
            Assert.AreEqual(-1, SlotOf(gear, Axe), "the road is walked without what was worn");
            Assert.AreEqual(-1, SlotOf(gear, rucksack));
            Assert.AreEqual(0, bag.Count(Sticks) + bag.Count(Axe) + bag.Count(rucksack), "or carried");
            Assert.AreEqual(0, items.SafePocket.Count(Torch), "or kept in the pocket");
            Assert.AreEqual(0, pouch.Storage.GetAmount(Essence), "or the essences");
            Assert.IsTrue(road.Walking);
            Assert.IsFalse(road.SetAsideFor(player), "set aside once");

            // What the road gives and carries home: its own rucksack, worn, and a bundle of sticks in the bag.
            gear.SetSlot(packSlot, new ItemStack(rucksack, 1));
            bag.Add(Sticks, 3);

            Assert.IsTrue(road.GiveBackTo(player));
            Assert.AreSame(Axe, gear.GetSlot(axeSlot).Item, "worn again in its own slot, which was free");
            Assert.AreSame(rucksack, gear.GetSlot(packSlot).Item, "the road's own rucksack stays on");
            Assert.AreEqual(1, bag.Count(rucksack), "and their own goes in the bag beside it");
            Assert.AreEqual(10, bag.Count(Sticks), "on top of what the road carried home");
            Assert.AreEqual(1, bag.Count(Torch) + items.SafePocket.Count(Torch));
            Assert.AreEqual(5, pouch.Storage.GetAmount(Essence));
            Assert.IsFalse(road.Owed);
            Assert.IsFalse(road.GiveBackTo(player), "given back once");
            Assert.AreEqual(10, bag.Count(Sticks));
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    // The road's end hands the Haven only what was worn (PrologueDirector: PlayerSnapshot.WhatWasWorn), so the player who arrives starts
    // with the Haven's own knowledge: what was learned while visiting (a friend's raid's recipe, a plan, a boss's skill) was lost there.
    [Test]
    public void WhatTheyKnew_IsTaughtAgainOnArrival_OnTopOfWhatTheyKnowThere()
    {
        GameSession.StartNewGame();
        JourneyRoad road = GameSession.Progress.Road;
        GameObject visitor = Walker("Visitor");
        GameObject arrived = Walker("Arrived");
        try
        {
            var crafting = visitor.GetComponent<PlayerCrafting>();
            var skills = visitor.GetComponent<PlayerSkills>();
            ItemInventory items = visitor.GetComponent<ItemInventory>();
            crafting.Unlock(new[] { EmberPitch }, announce: false);
            crafting.UnlockBuildings(new[] { Forge }, announce: false);
            visitor.GetComponent<ResourceInventory>().Storage.MarkDiscovered(Essence);
            Assert.IsTrue(skills.Learn(WhirlingSteel, false));
            Assert.IsTrue(skills.Learn(FrostRune, false));
            Assert.IsTrue(skills.Equip(1, WhirlingSteel));
            Assert.IsTrue(skills.Equip(3, FrostRune));
            Assert.IsTrue(items.Quick.Toggle(Stew));
            Assert.IsTrue(items.Kept.Toggle(Sticks));

            road.Owe();
            Assert.IsTrue(road.SetAsideFor(visitor));
            Assert.IsTrue(crafting.KnownRecipes.Contains(EmberPitch), "what they know stays with them on the road");
            Assert.IsTrue(skills.IsKnown(FrostRune));

            // The Haven's player: none of it, and a technique of its own on the bar (the weapon in hand taught it).
            var craftingThere = arrived.GetComponent<PlayerCrafting>();
            var skillsThere = arrived.GetComponent<PlayerSkills>();
            ItemInventory itemsThere = arrived.GetComponent<ItemInventory>();
            ResourceStorage foundThere = arrived.GetComponent<ResourceInventory>().Storage;
            Assert.IsFalse(craftingThere.KnownRecipes.Contains(EmberPitch));
            Assert.IsFalse(craftingThere.KnownBuildings.Contains(Forge));
            Assert.IsFalse(foundThere.IsDiscovered(Essence));
            Assert.IsFalse(skillsThere.IsKnown(FrostRune));
            Assert.IsTrue(skillsThere.Learn(WolfsLunge, false));
            Assert.IsTrue(skillsThere.Equip(2, WolfsLunge));

            Assert.IsTrue(road.GiveBackTo(arrived));
            Assert.IsTrue(craftingThere.KnownRecipes.Contains(EmberPitch), "the recipe learned while visiting is known again");
            Assert.IsTrue(craftingThere.KnownBuildings.Contains(Forge), "and the plan");
            Assert.IsTrue(foundThere.IsDiscovered(Essence), "and what they had found");
            Assert.IsTrue(skillsThere.IsKnown(FrostRune), "and their skills");
            Assert.IsTrue(skillsThere.IsKnown(WhirlingSteel));
            Assert.AreEqual(1, skillsThere.Loadout.IndexOf(WhirlingSteel), "on their bar where they were");
            Assert.AreEqual(3, skillsThere.Loadout.IndexOf(FrostRune));
            Assert.IsTrue(skillsThere.IsKnown(WolfsLunge), "nothing known there is forgotten");
            Assert.AreEqual(2, skillsThere.Loadout.IndexOf(WolfsLunge), "and a slot theirs left empty keeps what stood in it");
            Assert.IsTrue(itemsThere.Quick.Contains(Stew), "their quickbar");
            Assert.IsTrue(itemsThere.Kept.Contains(Sticks), "and what they keep");
            Assert.IsNull(road.Knowledge, "taught once");
        }
        finally
        {
            Object.DestroyImmediate(visitor);
            Object.DestroyImmediate(arrived);
        }
    }

    // A player with what the road and the arrival touch: bag, pouch, gear, crafting and skills (no settings: no starting skills).
    private static GameObject Walker(string name)
    {
        var player = new GameObject(name);
        player.AddComponent<PlayerEquipment>();
        player.AddComponent<ResourceInventory>();
        player.AddComponent<PlayerCrafting>();
        player.AddComponent<PlayerSkills>();
        return player;
    }

    // Read as text, as CinematicTests reads the menu's opening: no scene is opened.
    [Test]
    public void TheMainMenu_KnowsTheRoad_ItsVisitorsWearTheKitOf()
    {
        string guid = AssetDatabase.AssetPathToGUID("Assets/_Project/Data/Prologue/ForestPrologue.asset");
        Assert.IsNotEmpty(guid);
        string menu = System.IO.File.ReadAllText("Assets/_Project/Scenes/MainMenu.unity");
        StringAssert.Contains("prologue: {fileID: 11400000, guid: " + guid, menu,
            "MainMenu › Main Menu View › Prologue should be ForestPrologue: without it a friend who joins first visits with nothing on.");
    }

    private static int SlotOf(ItemContainer gear, ItemDefinition item)
    {
        for (int i = 0; i < gear.SlotCount; i++)
        {
            if (gear.GetSlot(i).Item == item)
            {
                return i;
            }
        }

        return -1;
    }

    [Test]
    public void TheVisitorsKit_IsTheRoadsKitWorn()
    {
        List<ItemDefinition> kit = Prologue.KitCarriedHome();
        Assert.Greater(kit.Count, 0, "the forest prologue carries its kit home");
        PlayerSnapshot worn = JourneyRoad.WornKit(kit);
        Assert.AreEqual(kit.Count, worn.Gear.Count, "each piece is worn");
        Assert.AreEqual(0, worn.Slots.Count);
        int matched = 0;
        foreach (PlayerSnapshot.SlotRecord record in worn.Gear)
        {
            Assert.IsTrue(kit.Contains(record.Stack.Item));
            Assert.IsTrue(GearSlots.Accepts(record.Index, record.Stack.Item), $"{record.Stack.Item.name} in a slot that takes it");
            matched++;
        }

        Assert.Greater(matched, 0);

        // What can't be worn, or a second of a slot's kind, goes in the bag.
        PlayerSnapshot packed = JourneyRoad.WornKit(new List<ItemDefinition> { Sticks, kit[0], kit[0] });
        Assert.AreEqual(1, packed.Gear.Count);
        Assert.AreEqual(2, packed.Slots.Count);
        Assert.AreEqual(0, packed.Resources.Count);
    }
}
