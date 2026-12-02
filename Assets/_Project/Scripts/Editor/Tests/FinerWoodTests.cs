using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The finer woods (Docs/WoodEconomy_2026-11-30.md, the user's "gjør det"): a finer-wood make stands beside a plain recipe and makes
/// the same piece, Fine more often, so plain Wood stays what gear is made of; the bonus follows each piece made at a station through
/// the output slot and a save to whoever collects it; the Elder Sapling grows more Elderwood than it takes.
/// </summary>
public sealed class FinerWoodTests
{
    private static List<T> All<T>() where T : UnityEngine.Object =>
        AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets/_Project/Data" })
            .Select(g => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(g))).Where(a => a != null).ToList();

    private static ItemDefinition Item(string id) => All<ItemDefinition>().First(i => i.Id == id);

    [TearDown]
    public void TearDown() => GameSession.StartNewGame();

    [Test]
    public void EachFinerMake_StandsBesideItsPlainRecipe_WithOnlyItsWoodChanged()
    {
        List<RecipeDefinition> recipes = All<RecipeDefinition>();
        ContentDatabase content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        // The finer materials and what each stands in for: a finer wood for a plank, Thick Hide for Cured Leather
        // (Docs/FabricLeatherEconomy_2026-12-02.md).
        // Grave Iron for an Iron Ingot and Nykk's Mane for Nettle Cord (the metals and parts pass, same day).
        var woods = new HashSet<ItemDefinition> { Item("hardwood"), Item("greatwood"), Item("thick_hide"), Item("graveiron"), Item("nykks_mane") };
        var planks = new HashSet<ItemDefinition> { Item("rough_plank"), Item("planks"), Item("hardwood_planks"), Item("curedleather"), Item("iron_ingot"), Item("plant_rope") };
        var pairs = new Dictionary<ItemDefinition, ItemDefinition>
        {
            { Item("curedleather"), Item("thick_hide") }, { Item("iron_ingot"), Item("graveiron") }, { Item("plant_rope"), Item("nykks_mane") },
        };
        int finer = 0;
        // The stored value, not FineChance (which is 0 for anything but gear): a chance set on a recipe that makes no gear does nothing.
        foreach (RecipeDefinition recipe in recipes.Where(r => new SerializedObject(r).FindProperty("fineChance").floatValue > 0f))
        {
            finer++;
            Assert.IsTrue(recipe.Output != null && recipe.Output.HasDurability, $"{recipe.name}: a finer make is gear (quality is what it gives)");
            Assert.LessOrEqual(recipe.FineChance, 0.5f, $"{recipe.name}: a nudge, not a sure thing");
            RecipeDefinition plain = recipes.FirstOrDefault(r => r != recipe && r.FineChance <= 0f && r.Output == recipe.Output && r.Station == recipe.Station);
            Assert.IsNotNull(plain, $"{recipe.name}: its plain recipe stays, so Wood stays what gear is made of");
            Assert.AreEqual(plain.KnownFromStart, recipe.KnownFromStart, $"{recipe.name}: known when its plain one is, never taught on its own");
            Assert.AreEqual(plain.CraftSeconds, recipe.CraftSeconds, recipe.name);
            Assert.AreEqual(plain.ItemCost.Count, recipe.ItemCost.Count, recipe.name);
            int swapped = 0;
            for (int i = 0; i < plain.ItemCost.Count; i++)
            {
                ItemAmount was = plain.ItemCost[i], now = recipe.ItemCost[i];
                // One finer wood for each plank; one Thick Hide for every two Cured Leather (it cures into two or three).
                int expected = was.Item != now.Item && now.Item == Item("thick_hide") ? Mathf.CeilToInt(was.Amount / 2f) : was.Amount;
                Assert.AreEqual(expected, now.Amount, $"{recipe.name}: one finer wood for each plank, a Thick Hide for two Cured Leather");
                if (was.Item != now.Item)
                {
                    bool paired = pairs.TryGetValue(was.Item, out ItemDefinition finerOf);
                    Assert.IsTrue(planks.Contains(was.Item) && woods.Contains(now.Item) && (paired ? now.Item == finerOf : !pairs.ContainsValue(now.Item)),
                        $"{recipe.name}: a plank becomes a finer wood, Cured Leather Thick Hide, an Iron Ingot Grave Iron, Nettle Cord Nykk's Mane");
                    swapped++;
                }
            }

            Assert.Greater(swapped, 0, $"{recipe.name}: it asks for the finer wood");
            Assert.AreSame(recipe, content.FindRecipe(recipe.Id), $"{recipe.name}: in the recipe book, so a queued one is saved and found again");
            Assert.AreSame(plain, Repairs.RecipeFor(recipe.Output, content.Recipes), $"{recipe.name}: repairs and salvage go by the plain recipe");
        }

        Assert.GreaterOrEqual(finer, 15, "copper and the Hunter's Bow in Hardwood, iron in Elderwood");
    }

    [Test]
    public void AFinerPiece_CarriesItsChance_ThroughTheOutputAndASave()
    {
        RecipeDefinition finer = All<RecipeDefinition>().First(r => r.FineChance > 0f);
        RecipeDefinition plain = All<RecipeDefinition>().First(r => r.FineChance <= 0f && r.Output == finer.Output && r.Station == finer.Station);
        var settlement = new SettlementState();
        StationQueue queue = settlement.Workshops.GetOrCreate("probe_bench", finer.Station, 5, 5);
        queue.Enqueue(plain);
        queue.Enqueue(finer, 2);
        Assert.AreEqual(3, queue.Tick(plain.CraftSeconds + finer.CraftSeconds * 2 + 1f, null));
        Assert.AreEqual(3, queue.OutputAmount, "the three pieces wait in one slot");

        SaveData data = SaveMapper.ToSaveData(null, new StashStorage(), "SafeHaven", null, DateTime.UtcNow, null, new QuestLog(), settlement, null, new CharacterProgress());
        data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
        LoadedGame loaded = SaveMapper.FromSaveData(data, Resources.Load<ContentDatabase>(ContentDatabase.ResourceName));
        StationQueue read = loaded.Settlement.Workshops.Find("probe_bench");
        Assert.IsNotNull(read);

        float[] chances = Enumerable.Range(0, 3).Select(_ => read.TakeFinerWood(finer.Output)).ToArray();
        Assert.AreEqual(2, chances.Count(c => Mathf.Approximately(c, finer.FineChance)), "two finer pieces, each with its chance");
        Assert.AreEqual(1, chances.Count(c => c == 0f), "and the plain one without");
        Assert.AreEqual(0f, read.TakeFinerWood(finer.Output), "used up");
    }

    [Test]
    public void FinerWoodLeft_NeverOutnumbersThePiecesWaiting()
    {
        RecipeDefinition finer = All<RecipeDefinition>().First(r => r.FineChance > 0f);
        var queue = new StationQueue("probe", finer.Station, 5, 5);
        queue.Enqueue(finer, 2);
        queue.Tick(finer.CraftSeconds * 2 + 1f, null);
        // Taken out some other way than a collect (a friend's, through the host's game): the chances go with the pieces.
        queue.TakeOutput(1);
        Assert.AreEqual(finer.FineChance, queue.TakeFinerWood(finer.Output), 1e-4f);
        Assert.AreEqual(0f, queue.TakeFinerWood(finer.Output), "one piece left, one chance");
    }

    // A bag for a maker with no skill (every piece Plain but for the chance given), filled with planks until it has room for exactly
    // <paramref name="free"/> pieces of <paramref name="gear"/> (its room isn't simply its empty slots).
    private static ItemInventory Bag(GameObject owner, ItemDefinition gear, int free)
    {
        var bag = owner.AddComponent<ItemInventory>();
        ItemDefinition filler = Item("rough_plank");
        for (int i = 0; i < bag.Container.SlotCount && bag.Container.SpaceFor(gear) > free; i++)
        {
            if (bag.Container.GetSlot(i).IsEmpty)
            {
                bag.Container.SetSlot(i, new ItemStack(filler, 1));
            }
        }

        Assert.AreEqual(free, bag.Container.SpaceFor(gear), "the bag set up with room for that many");
        return bag;
    }

    private static List<ItemStack> Gear(ItemInventory bag, ItemDefinition item) =>
        Enumerable.Range(0, bag.Container.SlotCount).Select(i => bag.Container.GetSlot(i)).Where(s => !s.IsEmpty && s.Item == item).ToList();

    [Test]
    public void EachPiece_GetsItsOwnChance_WhenGiven()
    {
        ItemDefinition gear = All<RecipeDefinition>().First(r => r.FineChance > 0f).Output;
        var owner = new GameObject("FinerWoodTests maker");
        try
        {
            ItemInventory bag = Bag(owner, gear, 3);
            var chances = new Queue<float>(new[] { 1f, 0f, 1f });
            Assert.AreEqual(3, CraftedWork.GiveTo(bag, gear, 3, null, 0f, null, null, () => chances.Dequeue()));
            List<ItemStack> made = Gear(bag, gear);
            Assert.AreEqual(3, made.Count);
            Assert.AreEqual(2, made.Count(s => s.Quality != ItemQuality.Plain), "the two finer pieces: better than Plain for sure");
            Assert.AreEqual(1, made.Count(s => s.Quality == ItemQuality.Plain), "the plain one: no skill, no chance, Plain");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(owner);
        }
    }

    [Test]
    public void ABagWithRoomForOne_TakesOne_AndTheOtherKeepsItsChance()
    {
        RecipeDefinition finer = All<RecipeDefinition>().First(r => r.FineChance > 0f);
        var queue = new StationQueue("probe", finer.Station, 5, 5);
        queue.Enqueue(finer, 2);
        queue.Tick(finer.CraftSeconds * 2 + 1f, null);
        var owner = new GameObject("FinerWoodTests collector");
        try
        {
            Bag(owner, finer.Output, 1);
            Assert.AreEqual(1, StationCrafting.Collect(owner, queue));
            Assert.AreEqual(1, queue.OutputAmount);
            Assert.AreEqual(finer.FineChance, queue.TakeFinerWood(finer.Output), 1e-4f, "the piece left waits with its chance");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(owner);
        }
    }

    [Test]
    public void AFriendsCollect_CarriesTheChances_AndTheHostKeepsNoneForThem()
    {
        RecipeDefinition finer = All<RecipeDefinition>().First(r => r.FineChance > 0f);
        RecipeDefinition plain = All<RecipeDefinition>().First(r => r.FineChance <= 0f && r.Output == finer.Output && r.Station == finer.Station);
        var queue = new StationQueue("probe", finer.Station, 5, 5);
        queue.Enqueue(plain);
        queue.Enqueue(finer);
        queue.Tick(plain.CraftSeconds + finer.CraftSeconds + 1f, null);

        string gives = StationCrafting.HandOver(queue, 1, out int taken);
        Assert.AreEqual(1, taken);
        Queue<float> carried = StationCrafting.FinerWoodIn(gives, finer.Output);
        Assert.AreEqual(1, carried.Count, "the finer piece went to the friend, its chance with it");
        Assert.AreEqual(finer.FineChance, carried.Peek(), 1e-3f);
        Assert.AreEqual(0f, queue.TakeFinerWood(finer.Output), "the host's last piece is the plain one: no second go at the chance");

        var resources = new List<ResourceAmount>();
        var items = new List<ItemAmount>();
        HavenDecisions.ReadPaid(gives, Resources.Load<ContentDatabase>(ContentDatabase.ResourceName), resources, items);
        Assert.AreEqual(1, items.Count, "the chances are no items: a refused handover gives back only the piece");
        Assert.AreEqual(1, items[0].Amount);
    }

    // A worker's finer piece goes with a friend's collect, taken in the host's queue (bug hunt 2026-12-01: lifted from the guest's copy,
    // the host's queue kept it and lifted the next collect again).
    [Test]
    public void AFriendsCollect_CarriesTheWorkersFinerPiece_AndTheHostKeepsNoneForThem()
    {
        RecipeDefinition recipe = All<RecipeDefinition>().First(r => r.Output != null && r.Output.HasDurability && r.Station != CraftingStationType.None);
        var queue = new StationQueue("probe", recipe.Station, 5, 5);
        queue.Enqueue(recipe);
        queue.Tick(recipe.CraftSeconds + 1f, null);
        queue.Lifts.Add((int)ItemQuality.Masterwork + "|Ingrid|" + recipe.Output.Id);

        string gives = StationCrafting.HandOver(queue, 1, out int taken);
        Assert.AreEqual(1, taken);
        Assert.AreEqual(0, queue.Lifts.Count, "taken in the host's queue: none left to lift a second time");
        Queue<string> lifts = StationCrafting.LiftsIn(gives, recipe.Output);
        Assert.AreEqual(1, lifts.Count, "the finer piece went with the handover");
        ItemStack piece = ResidentTalents.LiftWith(lifts.Dequeue(), new ItemStack(recipe.Output, 1));
        Assert.AreEqual(ItemQuality.Masterwork, piece.Quality);
        Assert.AreEqual("Ingrid", piece.Maker);

        var resources = new List<ResourceAmount>();
        var items = new List<ItemAmount>();
        HavenDecisions.ReadPaid(gives, Resources.Load<ContentDatabase>(ContentDatabase.ResourceName), resources, items);
        Assert.AreEqual(1, items.Count, "the lift is no item: a refused handover gives back only the piece");
    }

    // A friend's own craft at the host's station is theirs to be credited with, once, when they collect (2026-12-01: the host's game
    // counts none of them, and the friend's counted none either).
    [Test]
    public void AFriendsOwnCraft_IsCreditedToThemOnce_WhenTheyCollect()
    {
        RecipeDefinition recipe = All<RecipeDefinition>().First(r => r.Output != null && r.Station != CraftingStationType.None);
        var queue = new StationQueue("probe", recipe.Station, 5, 5);
        Assert.IsTrue(queue.Enqueue(recipe, null, "friend"));
        queue.Tick(recipe.CraftSeconds + 1f, null);
        Assert.AreEqual("friend", queue.FinishedOwner, "the host's game knows whose it was");
        Assert.AreEqual(0, queue.TakeFriendCrafts("someone else").Count);
        List<RecipeDefinition> credited = queue.TakeFriendCrafts("friend");
        CollectionAssert.AreEqual(new[] { recipe }, credited);
        Assert.AreEqual(0, queue.TakeFriendCrafts("friend").Count, "credited once");
        CollectionAssert.AreEqual(new[] { recipe.Id }, StationCrafting.CraftsIn(";i:x:1;c:" + recipe.Id));
    }

    [Test]
    public void BracingTheWalls_StrengthensEveryWoodenPiece_NotStone_AndIsSaved()
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        BuildingDefinition palisade = All<BuildingDefinition>().First(b => b.Id == "palisade");
        BuildingDefinition stone = All<BuildingDefinition>().First(b => b.name == "StoneWall");
        Assert.IsTrue(settings.BracedWalls.Contains(palisade), "the Palisade is braced");
        Assert.IsTrue(settings.BracingCost.Any(c => c.Item == Item("hardwood") && c.Amount > 0), "with Hardwood");

        var settlement = new SettlementState();
        Assert.AreEqual(0f, WallBracing.ShareFor(palisade, settlement), "not yet bought");
        settlement.BraceWalls();
        Assert.AreEqual(settings.BracedHealthShare, WallBracing.ShareFor(palisade, settlement), 1e-4f);
        Assert.Greater(settings.BracedHealthShare, 0f);
        Assert.AreEqual(0f, WallBracing.ShareFor(stone, settlement), "a stone wall isn't braced with wood");

        SaveData data = SaveMapper.ToSaveData(null, new StashStorage(), "SafeHaven", null, DateTime.UtcNow, null, new QuestLog(), settlement, null, new CharacterProgress());
        data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
        LoadedGame loaded = SaveMapper.FromSaveData(data, Resources.Load<ContentDatabase>(ContentDatabase.ResourceName));
        Assert.IsTrue(loaded.Settlement.WallsBraced, "kept");
    }

    [Test]
    public void TheElderSapling_GrowsMoreElderwoodThanItTakes()
    {
        ItemDefinition elderwood = Item("greatwood");
        RecipeDefinition farm = All<RecipeDefinition>().First(r => r.Station == CraftingStationType.Farm && r.Output == elderwood);
        int takes = farm.ItemCost.Where(c => c.Item == elderwood).Sum(c => c.Amount);
        Assert.Greater(farm.OutputAmount, takes, "a cutting grows into more than itself");
    }
}
