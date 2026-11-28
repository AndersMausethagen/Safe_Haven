using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Edit Mode tests for deployed equipment (GDD §8.3, §13.4): what a failed raid keeps and wears down, and what repairs
/// cost.
/// </summary>
public sealed class DurabilityTests
{
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object asset in created)
        {
            Object.DestroyImmediate(asset);
        }

        created.Clear();
    }

    // ----- Failed raids -----

    [Test]
    public void FailedRaid_KeepsOnlyCarriedInEquipment_WornDown()
    {
        ItemDefinition axe = Gear("axe");
        ItemDefinition potion = Create<ItemDefinition>("potion");
        ResourceDefinition wood = Create<ResourceDefinition>("wood");
        var bag = new ItemContainer(4, 2);
        bag.SetSlot(2, new ItemStack(axe, 1));
        bag.SetSlot(3, new ItemStack(potion, 2));
        var carried = new ResourceStorage(100);
        carried.Add(wood, 20);
        PlayerSnapshot loadout = PlayerSnapshot.Capture(bag, carried, null);

        // During the raid a sword was looted and more wood gathered.
        bag.SetSlot(5, new ItemStack(Gear("sword"), 1));
        carried.Add(wood, 30);
        PlayerSnapshot atDeath = PlayerSnapshot.Capture(bag, carried, null);
        var wear = new List<EquipmentWear>();

        PlayerSnapshot kept = atDeath.AfterFailedRaid(loadout, 0.25f, wear);

        Assert.AreEqual(1, kept.Slots.Count, "Only the axe carried in is kept: loot and consumables are lost.");
        Assert.AreEqual(2, kept.Slots[0].Index);
        Assert.AreEqual(axe, kept.Slots[0].Stack.Item);
        Assert.AreEqual(0.75f, kept.Slots[0].Stack.Durability, 0.001f);
        Assert.IsEmpty(kept.Resources, "Carried materials are lost.");
        Assert.AreEqual(1, wear.Count);
        Assert.AreEqual(1f, wear[0].Before, 0.001f);
        Assert.AreEqual(0.75f, wear[0].After, 0.001f);
    }

    [Test]
    public void FailedRaid_BreaksWornGearButKeepsIt()
    {
        ItemDefinition axe = Gear("axe");
        var bag = new ItemContainer(2, 1);
        bag.SetSlot(0, new ItemStack(axe, 1, 0.1f));
        PlayerSnapshot snapshot = PlayerSnapshot.Capture(bag, null, null);

        PlayerSnapshot kept = snapshot.AfterFailedRaid(snapshot, 0.25f);

        Assert.AreEqual(1, kept.Slots.Count);
        Assert.IsTrue(kept.Slots[0].Stack.IsBroken);
    }

    [Test]
    public void FailedRaid_KeepsConditionAndTheEquippedSlotOfKeptGear()
    {
        ItemDefinition axe = Gear("axe");
        var bag = new ItemContainer(2, 1);
        bag.SetSlot(1, new ItemStack(axe, 1));
        PlayerSnapshot snapshot = PlayerSnapshot.Capture(bag, null, null, null, null, new PlayerSnapshot.Condition(50f, 40f, 1));

        PlayerSnapshot kept = snapshot.AfterFailedRaid(snapshot, 0.25f);

        Assert.AreEqual(1, kept.State.EquippedSlot);
        Assert.AreEqual(50f, kept.State.Hunger);
        Assert.AreEqual(40f, kept.State.Thirst);
    }

    [Test]
    public void FailedRaid_DoesNotKeepAnEquippedWeaponLootedInTheRaid()
    {
        var bag = new ItemContainer(2, 1);
        PlayerSnapshot loadout = PlayerSnapshot.Capture(bag, null, null);
        bag.SetSlot(0, new ItemStack(Gear("sword"), 1));
        PlayerSnapshot atDeath = PlayerSnapshot.Capture(bag, null, null, null, null, new PlayerSnapshot.Condition(50f, 40f, 0));

        PlayerSnapshot kept = atDeath.AfterFailedRaid(loadout, 0.25f);

        Assert.IsEmpty(kept.Slots);
        Assert.AreEqual(-1, kept.State.EquippedSlot);
    }

    [Test]
    public void FailedRaid_AFoundCopyOfAnotherMake_DoesntTakeTheCarriedPiecesPlace()
    {
        // Review 2026-11-16: matched on item and wear only, a relic of the same sword in an earlier slot was kept and the sword
        // carried in lost.
        ItemDefinition sword = Gear("sword");
        EnchantmentDefinition relicMark = Create<EnchantmentDefinition>("relic mark");
        var bag = new ItemContainer(4, 1);
        bag.SetSlot(2, new ItemStack(sword, 1));
        PlayerSnapshot loadout = PlayerSnapshot.Capture(bag, null, null);
        bag.SetSlot(0, new ItemStack(sword, 1, 1f, 0, relicMark));

        PlayerSnapshot kept = PlayerSnapshot.Capture(bag, null, null).AfterFailedRaid(loadout, 0.25f);

        Assert.AreEqual(1, kept.Slots.Count);
        Assert.AreEqual(2, kept.Slots[0].Index, "the sword carried in is kept");
        Assert.IsNull(kept.Slots[0].Stack.Enchantment, "the relic found out there is lost");
    }

    [Test]
    public void AddStack_PutsSeveralIdenticalPieces_OneToASlot()
    {
        // Review 2026-11-16: a co-op friend's two identical axes arrived as one "2 axes" gear slot, which a reload clamped to one.
        ItemDefinition axe = Gear("axe");
        var chest = new ItemContainer(4, 1);

        Assert.AreEqual(2, chest.AddStack(new ItemStack(axe, 2, 0.5f)));
        Assert.AreEqual(1, chest.GetSlot(0).Count);
        Assert.AreEqual(1, chest.GetSlot(1).Count);
        Assert.AreEqual(0.5f, chest.GetSlot(1).Durability, 0.001f, "each keeps its condition");
    }

    [Test]
    public void Settings_CountFailedRaidsUntilNewGearBreaks()
    {
        DurabilitySettings settings = Create<DurabilitySettings>("durability");
        // A tier I piece's share (the by-tier list, Docs/DurabilityResearch_2026-11-28.md).
        int RaidsAt(float loss)
        {
            var data = new SerializedObject(settings);
            data.FindProperty("failedRaidShareByTier").GetArrayElementAtIndex(1).floatValue = loss;
            data.ApplyModifiedPropertiesWithoutUndo();
            return settings.FailedRaidsUntilBroken;
        }

        // 25% a raid is four exactly; 30% leaves a tenth after three, so the fourth breaks it (rounded up, never down).
        Assert.AreEqual(4, RaidsAt(0.25f));
        Assert.AreEqual(4, RaidsAt(0.3f));
        Assert.AreEqual(int.MaxValue, RaidsAt(0f), "no wear: never breaks");
    }

    // ----- Points (Docs/DurabilityResearch_2026-11-28.md) -----

    // The user, 2026-11-28: "worse gear has lower durability, higher tiers more; gear loses a given sum".
    [Test]
    public void HigherTierGear_LastsMorePoints_AndTheSameBlowWearsItLess()
    {
        ContentDatabase content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        ItemDefinition low = null, high = null;
        foreach (ItemDefinition item in content.Items)
        {
            if (item == null || !item.IsWeapon || item.Weapon.IsShield || item.MaxDurabilityOverride > 0 || GearWear.MostOf(item) <= 0)
            {
                continue;
            }

            if (low == null || item.Tier < low.Tier) low = item;
            if (high == null || item.Tier > high.Tier) high = item;
        }

        Assert.IsNotNull(low);
        Assert.Greater(high.Tier, low.Tier, "weapons of more than one tier ship");
        Assert.Greater(GearWear.MostOf(high), GearWear.MostOf(low));

        var slots = new ItemContainer(2, 1);
        slots.SetSlot(0, new ItemStack(low, 1, 1f));
        slots.SetSlot(1, new ItemStack(high, 1, 1f));
        GearWear.Wear(slots, 0, 30f);
        GearWear.Wear(slots, 1, 30f);
        Assert.AreEqual(GearWear.MostOf(low) - 30, GearWear.PointsLeft(slots.GetSlot(0)), "a given sum off, not a share");
        Assert.Greater(slots.GetSlot(1).Durability, slots.GetSlot(0).Durability, "the same wear is a smaller share of the better piece");
    }

    // The user, 2026-11-28: "a backpack broken in a raid shouldn't stop working, but new items can't go into the bag until it is repaired".
    [Test]
    public void ATornPack_KeepsTheBag_ButTakesNothingNew()
    {
        var player = new GameObject("Torn");
        created.Add(player);
        var inventory = player.AddComponent<ItemInventory>();
        ItemDefinition stone = Gear("stone thing");
        Assert.Greater(inventory.Container.Add(stone, 1), 0, "a whole bag takes things");

        var gear = new ItemContainer(4, 1);
        var stash = new ItemContainer(4, 1);
        gear.Add(stone, 1);
        stash.Add(stone, 1);
        inventory.SetTorn(true, gear);
        Assert.AreEqual(1, inventory.Container.Count(stone), "what it holds stays");
        Assert.AreEqual(0, inventory.Container.Add(stone, 1), "nothing new goes in");
        Assert.AreEqual(0, stash.TransferTo(0, inventory.Container), "nor from the stash");
        Assert.IsFalse(stash.MoveTo(0, inventory.Container, 5), "nor dragged in");

        // The review of 2026-11-29: locking every slot stopped weapon swaps, the torch and equipping from the bag.
        int at = FirstWith(inventory.Container, stone);
        Assert.IsTrue(inventory.Container.MoveTo(at, inventory.Container, at == 3 ? 4 : 3), "it moves about inside the bag");
        Assert.AreEqual(1, gear.TransferTo(0, inventory.Container), "the gear worn goes back in");
        Assert.AreEqual(1, inventory.Container.RemoveAt(FirstWith(inventory.Container, stone), 1), "it can still be taken out");

        inventory.SetTorn(false);
        Assert.Greater(inventory.Container.Add(stone, 1), 0, "mended, it takes things again");
    }

    [Test]
    public void ABlowFromBehind_WearsThePackMore()
    {
        DurabilitySettings rules = Create<DurabilitySettings>("rules");
        Assert.Greater(ArmourWear.BackpackWear(15f, true, rules), ArmourWear.BackpackWear(15f, false, rules));
        Assert.Greater(ArmourWear.BackpackWear(15f, false, rules), 0f);
    }

    private static int FirstWith(ItemContainer container, ItemDefinition item)
    {
        for (int i = 0; i < container.SlotCount; i++)
        {
            if (container.GetSlot(i).Item == item)
            {
                return i;
            }
        }

        return -1;
    }

    // ----- Repairs -----

    [Test]
    public void RepairCost_ScalesWithMissingDurability_RoundedUp()
    {
        (ItemDefinition axe, RecipeDefinition recipe, ResourceDefinition wood, ResourceDefinition stone) = AxeRecipe();

        // Half worn: 50% of the recipe for a full repair x 50% missing = 25%: 10 wood -> 2.5 -> 3, 4 stone -> 1.
        List<ResourceAmount> cost = Repairs.Cost(new ItemStack(axe, 1, 0.5f), recipe, Create<DurabilitySettings>("rules")).Resources;

        Assert.AreEqual(2, cost.Count);
        Assert.AreEqual(wood, cost[0].Resource);
        Assert.AreEqual(3, cost[0].Amount);
        Assert.AreEqual(stone, cost[1].Resource);
        Assert.AreEqual(1, cost[1].Amount);
    }

    [Test]
    public void RepairCost_FromBrokenIsTheConfiguredShare_AndMoreForLettingItBreak()
    {
        (ItemDefinition axe, RecipeDefinition recipe, _, _) = AxeRecipe();
        DurabilitySettings rules = Create<DurabilitySettings>("rules");

        // Broken: half the recipe (10 wood, 4 stone) times the broken surcharge (1.25), rounded up: 6.25 -> 7, 2.5 -> 3.
        List<ResourceAmount> broken = Repairs.Cost(new ItemStack(axe, 1, 0f), recipe, rules).Resources;
        Assert.AreEqual(Mathf.CeilToInt(10 * 0.5f * rules.BrokenRepairSurcharge), broken[0].Amount);
        Assert.AreEqual(Mathf.CeilToInt(4 * 0.5f * rules.BrokenRepairSurcharge), broken[1].Amount);
        Assert.Greater(rules.BrokenRepairSurcharge, 1f);

        // Nearly broken costs less than broken: mending in time pays.
        List<ResourceAmount> nearly = Repairs.Cost(new ItemStack(axe, 1, 0.01f), recipe, rules).Resources;
        Assert.Less(nearly[0].Amount, broken[0].Amount);
    }

    [Test]
    public void RepairCost_NeverDropsBelowTheMinimumPerMaterial_AndAScratchIsFree()
    {
        (ItemDefinition axe, RecipeDefinition recipe, _, _) = AxeRecipe();
        DurabilitySettings rules = Create<DurabilitySettings>("rules");

        List<ResourceAmount> cost = Repairs.Cost(new ItemStack(axe, 1, 0.9f), recipe, rules).Resources;
        Assert.AreEqual(1, cost[0].Amount);
        Assert.AreEqual(1, cost[1].Amount);

        Assert.IsTrue(Repairs.Cost(new ItemStack(axe, 1, 1f - rules.FreeRepairBelowMissing * 0.5f), recipe, rules).IsFree,
            "less missing than Free Repair Below Missing costs nothing");
    }

    [Test]
    public void RepairCost_IsFreeForUndamagedGearOrGearWithoutARecipe()
    {
        (ItemDefinition axe, RecipeDefinition recipe, _, _) = AxeRecipe();
        DurabilitySettings settings = Create<DurabilitySettings>("rules");

        Assert.IsTrue(Repairs.Cost(new ItemStack(axe, 1), recipe, settings).IsFree);
        Assert.IsTrue(Repairs.Cost(new ItemStack(axe, 1, 0.2f), null, settings).IsFree);
    }

    [Test]
    public void RecipeFor_FindsTheRecipeThatMakesTheItem()
    {
        (ItemDefinition axe, RecipeDefinition recipe, _, _) = AxeRecipe();
        RecipeDefinition other = Create<RecipeDefinition>("other");

        Assert.AreEqual(recipe, Repairs.RecipeFor(axe, new[] { other, recipe }));
        Assert.IsNull(Repairs.RecipeFor(Gear("sword"), new[] { other, recipe }));
    }

    // ----- Helpers -----

    private (ItemDefinition, RecipeDefinition, ResourceDefinition, ResourceDefinition) AxeRecipe()
    {
        ItemDefinition axe = Gear("axe");
        ResourceDefinition wood = Create<ResourceDefinition>("wood");
        ResourceDefinition stone = Create<ResourceDefinition>("stone");
        RecipeDefinition recipe = Create<RecipeDefinition>("axe_recipe");
        var data = new SerializedObject(recipe);
        data.FindProperty("output").objectReferenceValue = axe;
        SerializedProperty cost = data.FindProperty("resourceCost");
        cost.arraySize = 2;
        cost.GetArrayElementAtIndex(0).FindPropertyRelative("resource").objectReferenceValue = wood;
        cost.GetArrayElementAtIndex(0).FindPropertyRelative("amount").intValue = 10;
        cost.GetArrayElementAtIndex(1).FindPropertyRelative("resource").objectReferenceValue = stone;
        cost.GetArrayElementAtIndex(1).FindPropertyRelative("amount").intValue = 4;
        data.ApplyModifiedPropertiesWithoutUndo();
        return (axe, recipe, wood, stone);
    }

    // A tool, so it has durability.
    private ItemDefinition Gear(string name)
    {
        ItemDefinition item = Create<ItemDefinition>(name);
        var data = new SerializedObject(item);
        data.FindProperty("toolType").intValue = (int)ToolType.Axe;
        data.FindProperty("toolTier").intValue = 1;
        data.ApplyModifiedPropertiesWithoutUndo();
        return item;
    }

    private T Create<T>(string name) where T : ScriptableObject
    {
        var asset = ScriptableObject.CreateInstance<T>();
        asset.name = name;
        created.Add(asset);
        return asset;
    }
}
