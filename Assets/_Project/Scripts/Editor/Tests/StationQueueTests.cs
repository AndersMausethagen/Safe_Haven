using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>Edit Mode tests for station crafting: the queue, timing, output slot, storage-first delivery and saving.</summary>
public sealed class StationQueueTests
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

    [Test]
    public void Outputs_ItemsAndEssencesShowTheSameWay()
    {
        ItemDefinition axe = Create<ItemDefinition>("axe");
        ResourceDefinition essence = Create<ResourceDefinition>("essence");
        RecipeDefinition makesAxe = Recipe("axe_recipe", axe, null, 1, 1f);
        RecipeDefinition makesEssence = Recipe("essence_recipe", null, essence, 1, 1f);

        IStackDefinition item = axe, resource = essence;
        Assert.AreEqual(axe.MaximumStack, item.StackSize);
        Assert.IsNull(item.SlotTint, "A common item sits in a plain slot.");
        Assert.AreEqual(int.MaxValue, resource.StackSize, "Essences have no slots.");
        Assert.AreEqual(essence.Color, resource.SlotTint);
        Assert.AreEqual(axe.DisplayName, makesAxe.OutputName);
        Assert.AreEqual(essence.DisplayName, makesEssence.OutputName);
    }

    [Test]
    public void Tick_DeliversItemsToOutputSlotAfterCraftTime()
    {
        ItemDefinition axe = Create<ItemDefinition>("axe");
        RecipeDefinition recipe = Recipe("axe_recipe", axe, null, 1, 10f);
        var queue = new StationQueue("forge", CraftingStationType.Anvil, 10, 5);
        Assert.AreEqual(2, queue.Enqueue(recipe, 2));

        Assert.AreEqual(0, queue.Tick(9f, null));
        Assert.AreEqual(1, queue.Tick(2f, null));
        Assert.AreEqual(axe, queue.Output);
        Assert.AreEqual(1, queue.OutputAmount);
        Assert.AreEqual(1f, queue.Progress, 0.001f);
        Assert.AreEqual(1, queue.Tick(9f, null));
        Assert.AreEqual(2, queue.OutputAmount);
        Assert.IsTrue(queue.IsIdle);
        Assert.AreEqual(0f, queue.Progress);
    }

    // 2026-12-01: a Smith carried a visiting friend's paid-for bars to the host's stash, and the friend's collect found nothing.
    [Test]
    public void AFriendsFinishedCraft_IsLeftForThem_ByTheHavensHands()
    {
        ItemDefinition bar = Create<ItemDefinition>("bar");
        RecipeDefinition recipe = Recipe("bar_recipe", bar, null, 2, 1f);
        var queue = new StationQueue("furnace", CraftingStationType.Smelter, 10, 5);
        queue.Enqueue(recipe);
        Assert.IsTrue(queue.Enqueue(recipe, new MaterialPool.Payment(), "friend"));
        Assert.AreEqual(2, queue.Tick(5f, null));

        Assert.AreEqual(4, queue.OutputAmount, "the output is shared: anyone collecting sees it all");
        Assert.AreEqual(2, queue.HavensOutput, "the friend's two wait for them");
        Assert.IsTrue(WorkerProduction.HasWorkToTakeBack(queue));
        Assert.AreEqual(2, queue.TakeOutput(queue.HavensOutput), "a worker's trip");
        Assert.AreEqual(0, queue.HavensOutput);
        Assert.IsFalse(WorkerProduction.HasWorkToTakeBack(queue), "nothing left for the Haven's hands");
        Assert.AreEqual(2, queue.TakeOutput(5, "friend"), "the friend collects theirs");
        Assert.AreEqual(0, queue.OutputAmount);

        // A friend's collect takes theirs first; anyone else's takes the Haven's first.
        queue.Enqueue(recipe);
        queue.Enqueue(recipe, new MaterialPool.Payment(), "friend");
        queue.Tick(5f, null);
        Assert.AreEqual(1, queue.TakeOutput(1, "friend"));
        Assert.AreEqual(2, queue.HavensOutput);
        Assert.AreEqual(2, queue.TakeOutput(2));
        Assert.AreEqual(0, queue.HavensOutput, "the friend's last piece still waits");
        Assert.AreEqual(1, queue.OutputAmount);

        // Gone home: what was theirs is the Haven's, and a craft of theirs still queued too (review 2026-12-01: kept for them for good, it
        // blocked the station).
        queue.Enqueue(recipe, new MaterialPool.Payment(), "friend");
        queue.LetGoOf("friend");
        Assert.AreEqual(1, queue.HavensOutput);
        queue.Tick(5f, null);
        Assert.AreEqual(3, queue.HavensOutput, "their craft finished after they left is the Haven's");
    }

    [Test]
    public void Tick_LongAbsenceCatchesUpSeveralCrafts()
    {
        ResourceDefinition plank = Create<ResourceDefinition>("plank");
        RecipeDefinition recipe = Recipe("plank_recipe", null, plank, 2, 4f);
        var queue = new StationQueue("saw", CraftingStationType.Sawbench, 10, 5);
        queue.Enqueue(recipe, 5);
        var storage = new ResourceStorage(100);

        Assert.AreEqual(5, queue.Tick(600f, storage));
        Assert.AreEqual(10, storage.GetAmount(plank));
        Assert.IsNull(queue.Output);
    }

    [Test]
    public void Tick_ResourcesFillStorageFirstThenOutputSlot()
    {
        ResourceDefinition ingot = Create<ResourceDefinition>("ingot");
        RecipeDefinition recipe = Recipe("ingot_recipe", null, ingot, 3, 1f);
        var queue = new StationQueue("furnace", CraftingStationType.Smelter, 10, 5);
        queue.Enqueue(recipe);
        var storage = new ResourceStorage(5);
        storage.Add(ingot, 4);

        Assert.AreEqual(1, queue.Tick(1f, storage));
        Assert.AreEqual(5, storage.GetAmount(ingot));
        Assert.AreEqual(ingot, queue.Output);
        Assert.AreEqual(2, queue.OutputAmount);
    }

    [Test]
    public void Tick_FullOrDifferentOutputBlocksUntilCollected()
    {
        ItemDefinition axe = Create<ItemDefinition>("axe");
        ItemDefinition sword = Create<ItemDefinition>("sword");
        RecipeDefinition axes = Recipe("axe_recipe", axe, null, 1, 1f);
        RecipeDefinition swords = Recipe("sword_recipe", sword, null, 1, 1f);
        var queue = new StationQueue("forge", CraftingStationType.Anvil, 2, 5);
        queue.Enqueue(axes, 3);
        queue.Enqueue(swords);

        Assert.AreEqual(2, queue.Tick(10f, null));
        Assert.IsTrue(queue.Blocked);
        Assert.AreEqual(2, queue.OutputAmount);
        Assert.AreEqual(0, queue.Tick(10f, null), "nothing more fits");

        Assert.AreEqual(2, queue.TakeOutput(99));
        Assert.IsFalse(queue.Blocked);
        Assert.IsNull(queue.Output);
        Assert.AreEqual(1, queue.Tick(0.01f, null), "the waiting axe is delivered at once");
        Assert.AreEqual(axe, queue.Output);
        Assert.AreEqual(0, queue.Tick(1f, null), "a sword can't share the slot with an axe");
        Assert.IsTrue(queue.Blocked);
    }

    [Test]
    public void WaitingFor_NamesTheOtherKindWhenTheSlotHasRoomAndFullWhenItHasNone()
    {
        ItemDefinition bandage = Create<ItemDefinition>("Bandage");
        ItemDefinition club = Create<ItemDefinition>("Club");
        RecipeDefinition bandages = Recipe("bandage_recipe", bandage, null, 1, 1f);
        RecipeDefinition clubs = Recipe("club_recipe", club, null, 1, 1f);

        var otherKind = new StationQueue("forge", CraftingStationType.Anvil, 10, 5);
        Assert.IsNull(otherKind.WaitingFor);
        otherKind.Enqueue(bandages);
        otherKind.Enqueue(clubs);
        otherKind.Tick(10f, null);
        Assert.AreEqual(9, otherKind.SlotRoomFor(bandage), "there is room, just not for a club");
        Assert.AreEqual("collect the Bandage first", otherKind.WaitingFor);

        var full = new StationQueue("forge", CraftingStationType.Anvil, 1, 5);
        full.Enqueue(bandages, 2);
        full.Tick(10f, null);
        Assert.AreEqual("the output is full, collect it", full.WaitingFor);
    }

    [Test]
    public void Remaining_IsInRealSecondsAtTheStationsSpeed()
    {
        RecipeDefinition slow = Recipe("slow_recipe", Create<ItemDefinition>("slow"), null, 1, 10f);
        RecipeDefinition quick = Recipe("quick_recipe", Create<ItemDefinition>("quick"), null, 1, 4f);
        var queue = new StationQueue("forge", CraftingStationType.Anvil, 10, 5) { SpeedMultiplier = 2f };
        Assert.AreEqual(0f, queue.TotalRemaining);

        queue.Enqueue(slow);
        queue.Enqueue(quick, 2);
        Assert.AreEqual(5f, queue.CurrentRemaining, 0.001f);
        Assert.AreEqual(9f, queue.TotalRemaining, 0.001f);
        Assert.AreEqual(2, queue.CountOf(quick));

        queue.Tick(1f, null);
        Assert.AreEqual(4f, queue.CurrentRemaining, 0.001f);
        Assert.AreEqual(8f, queue.TotalRemaining, 0.001f);
    }

    [Test]
    // The user, 2026-12-01: "we should be able to queue up as much as we want". The building's queue length limits nothing now.
    public void Enqueue_TakesAsManyAsAsked_PastTheBuildingsQueueLength()
    {
        RecipeDefinition recipe = Recipe("axe_recipe", Create<ItemDefinition>("axe"), null, 1, 1f);
        var queue = new StationQueue("table", CraftingStationType.Workbench, 10, 3);

        Assert.AreEqual(50, queue.Enqueue(recipe, 50));
        Assert.AreEqual(1, queue.Enqueue(recipe));
        Assert.AreEqual(51, queue.QueuedCount);
        Assert.Greater(queue.FreeQueueSlots, 1000);
    }

    [Test]
    public void CancelLast_OnlyRemovesUnstartedCrafts()
    {
        RecipeDefinition axes = Recipe("axe_recipe", Create<ItemDefinition>("axe"), null, 1, 10f);
        RecipeDefinition swords = Recipe("sword_recipe", Create<ItemDefinition>("sword"), null, 1, 10f);
        var queue = new StationQueue("forge", CraftingStationType.Anvil, 10, 5);
        queue.Enqueue(axes);
        queue.Enqueue(swords);
        queue.Tick(5f, null);

        Assert.AreEqual(swords, queue.CancelLast());
        Assert.IsFalse(queue.CanCancelLast, "the axe in progress has started");
        Assert.IsNull(queue.CancelLast());
        Assert.AreEqual(1, queue.QueuedCount);
    }

    [Test]
    public void Workshops_RoundTripThroughSave()
    {
        ItemDefinition axe = Create<ItemDefinition>("axe");
        ResourceDefinition ingot = Create<ResourceDefinition>("ingot");
        RecipeDefinition axes = Recipe("axe_recipe", axe, null, 1, 10f);
        var settlement = new SettlementState();
        StationQueue forge = settlement.Workshops.GetOrCreate("forge-1", CraftingStationType.Anvil, 10, 5);
        forge.Enqueue(axes, 3);
        var paid = new MaterialPool.Payment();
        paid.Stored.Add(new ResourceAmount(ingot, 3));
        forge.Enqueue(axes, paid);
        forge.Tick(14f, null);
        settlement.Workshops.GetOrCreate("idle", CraftingStationType.Loom, 10, 5);

        SaveData data = SaveMapper.ToSaveData(PlayerSnapshot.Capture(new ItemContainer(4, 2), null, null), null, "SafeHaven", null,
            System.DateTime.UtcNow, settlement: settlement);
        var lookup = new TestLookup();
        lookup.Items[axe.Id] = axe;
        lookup.Resources[ingot.Id] = ingot;
        lookup.Recipes[axes.Id] = axes;
        LoadedGame loaded = SaveMapper.FromSaveData(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)), lookup);

        Assert.IsEmpty(loaded.MissingContent);
        StationQueue restored = loaded.Settlement.Workshops.Find("forge-1");
        Assert.IsNotNull(restored);
        Assert.AreEqual(CraftingStationType.Anvil, restored.Type);
        Assert.AreEqual(3, restored.QueuedCount);
        Assert.AreEqual(4f, restored.Progress, 0.001f);
        Assert.AreEqual(axe, restored.Output);
        Assert.AreEqual(1, restored.OutputAmount);
        Assert.IsNull(loaded.Settlement.Workshops.Find("idle"), "empty stations aren't saved");
        Assert.AreEqual(axes, restored.CancelLast(out MaterialPool.Payment back));
        Assert.IsNotNull(back, "the player's craft keeps what it was paid with through a save");
        Assert.AreEqual(1, back.Stored.Count);
        Assert.AreEqual(ingot, back.Stored[0].Resource);
        Assert.AreEqual(3, back.Stored[0].Amount, "paid from the stash, given back to the stash");
        Assert.AreEqual(axes, restored.CancelLast(out MaterialPool.Payment unknown));
        Assert.IsNull(unknown, "the crafts before it had no payment of the player's");
    }

    [Test]
    public void ACancelledCraft_GivesBackWhatItWasPaid_AndAMadeOneTakesItsOwnPaymentAlong()
    {
        ItemDefinition axe = Create<ItemDefinition>("axe");
        ResourceDefinition ingot = Create<ResourceDefinition>("ingot");
        RecipeDefinition axes = Recipe("axe_recipe", axe, null, 1, 10f);
        var fromStash = new MaterialPool.Payment();
        fromStash.Stored.Add(new ResourceAmount(ingot, 3));
        var free = new MaterialPool.Payment(); // Free Costs: nothing was taken, so nothing comes back

        var queue = new StationQueue("forge", CraftingStationType.Anvil, 10, 5);
        Assert.AreEqual(1, queue.Enqueue(axes), "a worker's, paid from the station's supplies");
        Assert.IsTrue(queue.Enqueue(axes, fromStash));
        Assert.IsTrue(queue.Enqueue(axes, free));
        Assert.AreEqual(1, queue.Jobs.Count, "one line of axes");
        Assert.AreEqual(1, queue.Tick(10f, null), "the worker's axe is made first");
        Assert.AreEqual(axes, queue.CancelLast(out MaterialPool.Payment last));
        Assert.AreSame(free, last, "the last queued comes off with its own payment, not the recipe's list");
        Assert.AreEqual(axes, queue.CancelLast(out MaterialPool.Payment next));
        Assert.AreSame(fromStash, next, "making the worker's axe used up none of the player's payments");

        var mine = new StationQueue("forge-2", CraftingStationType.Anvil, 10, 5);
        mine.Enqueue(axes, fromStash);
        mine.Enqueue(axes, free);
        Assert.AreEqual(1, mine.Tick(10f, null));
        Assert.AreEqual(axes, mine.CancelLast(out MaterialPool.Payment left));
        Assert.AreSame(free, left, "the made craft took its own payment along");
        Assert.IsNull(mine.CancelLast(out _), "nothing left to cancel");

        var afterPaid = new StationQueue("forge-3", CraftingStationType.Anvil, 10, 5);
        afterPaid.Enqueue(axes, fromStash);
        afterPaid.Enqueue(axes);
        Assert.AreEqual(2, afterPaid.Jobs.Count, "an unpaid craft never joins a line after a paid one");
    }

    [Test]
    public void OlderSavesWithoutStationsLoad()
    {
        SaveData data = SaveMapper.ToSaveData(PlayerSnapshot.Capture(new ItemContainer(4, 2), null, null), null, "SafeHaven", null, System.DateTime.UtcNow);
        data.settlement.stations = null;

        LoadedGame loaded = SaveMapper.FromSaveData(data, new TestLookup());

        CollectionAssert.IsEmpty(loaded.Settlement.Workshops.Queues);
    }

    private sealed class TestLookup : IContentLookup
    {
        public readonly Dictionary<string, ItemDefinition> Items = new Dictionary<string, ItemDefinition>();
        public readonly Dictionary<string, ResourceDefinition> Resources = new Dictionary<string, ResourceDefinition>();
        public readonly Dictionary<string, RecipeDefinition> Recipes = new Dictionary<string, RecipeDefinition>();
        public ItemDefinition FindItem(string id) => id != null && Items.TryGetValue(id, out ItemDefinition item) ? item : null;
        public ResourceDefinition FindResource(string id) => id != null && Resources.TryGetValue(id, out ResourceDefinition r) ? r : null;
        public RecipeDefinition FindRecipe(string id) => id != null && Recipes.TryGetValue(id, out RecipeDefinition r) ? r : null;
        public QuestDefinition FindQuest(string id) => null;
        public BuildingDefinition FindBuilding(string id) => null;
        public ResidentDefinition FindResident(string id) => null;
        public JobDefinition FindJob(string id) => null;
    }

    private RecipeDefinition Recipe(string id, ItemDefinition item, ResourceDefinition resource, int amount, float seconds)
    {
        RecipeDefinition recipe = Create<RecipeDefinition>(id);
        var data = new SerializedObject(recipe);
        data.FindProperty("output").objectReferenceValue = item;
        data.FindProperty("outputResource").objectReferenceValue = resource;
        data.FindProperty("outputAmount").intValue = amount;
        data.FindProperty("craftSeconds").floatValue = seconds;
        data.FindProperty("station").intValue = (int)CraftingStationType.Anvil;
        data.ApplyModifiedPropertiesWithoutUndo();
        return recipe;
    }

    private T Create<T>(string name) where T : ScriptableObject
    {
        var asset = ScriptableObject.CreateInstance<T>();
        asset.name = name;
        created.Add(asset);
        return asset;
    }
}
