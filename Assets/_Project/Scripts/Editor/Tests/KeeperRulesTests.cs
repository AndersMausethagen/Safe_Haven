using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The Keeper's view's rules and readouts (Docs/KeepersViewResearch_2026-11-30.md Steps 1-4): the keeper's stock targets, pauses and
/// keep-backs stand over a job's data and are kept in the save; priorities are saved for workplaces, rings and scaffolds; a still bench
/// says why; the stores' flows count a rolling day; the clocks count whole days and nights.
/// </summary>
public sealed class KeeperRulesTests
{
    private static ContentDatabase Content => Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);

    // A plain recipe with one item input and an item output, made at a station of its own kind, with no module or tier asked.
    private static RecipeDefinition PlainRecipe() => Content.Recipes.First(r => r != null && r.Output != null && r.Replaces == null && r.NeedsModule == null
        && r.RequiredStationTier <= 1 && r.ItemCost.Count == 1 && r.ItemCost[0].Item != null && r.ResourceCost.Count == 0 && r.ItemCost[0].Item != r.Output);

    private static (WorkOrder order, StationQueue queue, StashStorage stash, ItemDefinition input) Bench(int inStash, int target = 30, int keep = 0)
    {
        RecipeDefinition recipe = PlainRecipe();
        var queue = new StationQueue("keeper-test", recipe.Station, 20, 5) { Tier = Tiers.Max };
        var stash = new StashStorage();
        ItemDefinition input = recipe.ItemCost[0].Item;
        stash.Items.Add(input, inStash);
        return (new WorkOrder { recipe = recipe, stockTarget = target, keepInput = keep }, queue, stash, input);
    }

    [Test]
    public void TheKeepersStockTarget_StandsOverTheData()
    {
        (WorkOrder order, StationQueue queue, StashStorage stash, _) = Bench(100);
        Assert.IsNull(WorkerProduction.WhyNot(order, queue, stash), "plenty of input, nothing made yet: it works");

        // The output already in the chests, at the data's target 30.
        stash.Items.Add(order.recipe.Output, 10);
        Assert.IsNull(WorkerProduction.WhyNot(order, queue, stash), "10 of 30");
        queue.Rules.MoveTarget(order, -25);
        Assert.AreEqual(5, queue.Rules.TargetOf(order));
        StringAssert.Contains("as you asked", WorkerProduction.WhyNot(order, queue, stash, out BenchStall stall), "the keeper asked for 5, and 10 are there");
        Assert.AreEqual(BenchStall.Plenty, stall);

        // Moved back to the data's own number, it is the data's again (and nothing is kept for the save).
        queue.Rules.MoveTarget(order, 25);
        Assert.IsFalse(queue.Rules.IsSet(order));
        Assert.IsTrue(queue.Rules.IsPlain);
    }

    [Test]
    public void APause_AndAKeepBack_StopTheWork_AndSayWhy()
    {
        (WorkOrder order, StationQueue queue, StashStorage stash, ItemDefinition input) = Bench(order0Cost() + 5);
        Assert.IsNull(WorkerProduction.WhyNot(order, queue, stash));
        Assert.IsTrue(queue.Rules.IsPlain);

        queue.Rules.SetPaused(order, true);
        Assert.AreEqual("paused by you", WorkerProduction.WhyNot(order, queue, stash, out BenchStall stall));
        Assert.AreEqual(BenchStall.Paused, stall);
        queue.Rules.SetPaused(order, false);

        // Keep 10 back: what is there no longer covers a craft and the 10.
        queue.Rules.MoveKeep(order, 10);
        StringAssert.Contains(input.DisplayName, WorkerProduction.WhyNot(order, queue, stash, out stall));
        Assert.AreEqual(BenchStall.Short, stall);

        queue.Rules.Reset(order);
        Assert.IsTrue(queue.Rules.IsPlain);
    }

    [Test]
    public void AWorkerFetches_NoMoreThanTheKeepBackLeaves()
    {
        int cost = order0Cost();
        (WorkOrder order, StationQueue queue, StashStorage stash, ItemDefinition input) = Bench(cost * 10, target: 500);
        JobDefinition job = JobWith(order);
        // Keep five crafts' worth back: the order can still be worked, but a trip takes at most what lies above the keep-back.
        queue.Rules.MoveKeep(order, cost * 5);
        Assert.IsNull(WorkerProduction.WhyNot(order, queue, stash), "ten crafts' worth there, five kept: it works");
        int fetched = WorkerProduction.PlanFetch(job, queue, stash, new CarryLimits(100000f, 10)).Where(a => a.Item == input).Sum(a => a.Amount);
        Assert.Greater(fetched, 0);
        Assert.LessOrEqual(fetched, cost * 5, "the keeper's keep-back stays in the chests");
        Object.DestroyImmediate(job);
    }

    // The user, 2026-12-01: the queue has no limit, so "+1 in the queue" became restocking ahead (StationQueue.RestockAhead).
    [Test]
    public void AWorkerRestocksAhead_WhileTheBenchStillHasWork()
    {
        int cost = order0Cost();
        (WorkOrder order, StationQueue queue, StashStorage stash, ItemDefinition input) = Bench(cost * 10, target: 500);
        JobDefinition job = JobWith(order);
        queue.AddSupply(input, cost);
        var limits = new CarryLimits(100000f, 10);

        Assert.IsEmpty(WorkerProduction.PlanFetch(job, queue, stash, limits), "one craft's worth at the bench: no trip yet");
        queue.RestockAhead = 2;
        int fetched = WorkerProduction.PlanFetch(job, queue, stash, limits).Where(a => a.Item == input).Sum(a => a.Amount);
        Assert.GreaterOrEqual(fetched, cost * 2, "restocking two ahead: off for more while one craft's worth is still there");
        queue.AddSupply(input, fetched);
        Assert.IsEmpty(WorkerProduction.PlanFetch(job, queue, stash, limits), "three crafts' worth there: no trip");
        Object.DestroyImmediate(job);
    }

    [Test]
    public void AllNormal_KeepsTheOldOrder_AndAPriorityAboveWins()
    {
        // Before priorities: a woodcutter's bench came before rings, a helper's own work before scaffolds, a builder's scaffold before
        // their bench. With everything Normal that holds.
        Assert.IsTrue(WorkRules.BenchBeforeRing(WorkPriority.Normal, WorkPriority.Normal));
        Assert.IsFalse(WorkRules.HelperBuilds(WorkPriority.Normal, WorkPriority.Normal));
        Assert.IsTrue(WorkRules.HelperBuilds(null, WorkPriority.Normal), "nothing of their own: they help");
        Assert.IsFalse(WorkRules.BuilderBenchFirst(WorkPriority.Normal, WorkPriority.Normal));

        // One step above wins.
        Assert.IsFalse(WorkRules.BenchBeforeRing(WorkPriority.Normal, WorkPriority.High), "a High ring before the bench");
        Assert.IsFalse(WorkRules.BenchBeforeRing(WorkPriority.Low, WorkPriority.Normal), "a Low bench after the rings");
        Assert.IsTrue(WorkRules.HelperBuilds(WorkPriority.Normal, WorkPriority.High), "a High scaffold draws helpers");
        Assert.IsTrue(WorkRules.HelperBuilds(WorkPriority.Low, WorkPriority.Normal), "a Low bench lends its worker");
        Assert.IsFalse(WorkRules.HelperBuilds(WorkPriority.Normal, WorkPriority.Low), "a Low scaffold waits for idle hands");
        Assert.IsTrue(WorkRules.BuilderBenchFirst(WorkPriority.High, WorkPriority.Normal), "a High bench keeps its builder");
    }

    [Test]
    public void ACoveredTrade_StaysItsHolders_AndWorkBeyondThemIsShared()
    {
        // The user, 2026-11-30: a job covered isn't done by others; tasks aren't left undone while others stand idle.
        Assert.IsFalse(WorkRules.HelperTakesMark(1, 1), "one mark, one free woodcutter: theirs");
        Assert.IsFalse(WorkRules.HelperTakesMark(0, 0), "no marks: nothing to help with");
        Assert.IsTrue(WorkRules.HelperTakesMark(3, 1), "more marks than free woodcutters: free hands help");
        Assert.IsTrue(WorkRules.HelperTakesMark(1, 0), "the woodcutter busy or away: a free hand takes it");
        Assert.IsFalse(WorkRules.HelperWorksRing(1), "a free woodcutter works the ring");
        Assert.IsTrue(WorkRules.HelperWorksRing(0), "nobody of the trade free: the ring is shared");
    }

    private static int order0Cost() => PlainRecipe().ItemCost[0].Amount;

    // A job that keeps making just this order (built in memory: the data's jobs aren't touched).
    private static JobDefinition JobWith(WorkOrder order)
    {
        JobDefinition job = ScriptableObject.CreateInstance<JobDefinition>();
        var field = typeof(JobDefinition).GetField("workOrders", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        field.SetValue(job, new System.Collections.Generic.List<WorkOrder> { order });
        return job;
    }

    [Test]
    public void AStillBench_SaysWhy_ShortBeforePlenty()
    {
        (WorkOrder order, StationQueue queue, StashStorage stash, ItemDefinition input) = Bench(0);
        JobDefinition job = JobWith(order);
        StringAssert.StartsWith("waiting:", WorkerProduction.BenchWhy(job, queue, stash, out BenchStall stall));
        Assert.AreEqual(BenchStall.Short, stall);

        stash.Items.Add(order.recipe.Output, 50);
        StringAssert.StartsWith("idle:", WorkerProduction.BenchWhy(job, queue, stash, out stall), "at its target: idle, not waiting");
        Assert.AreEqual(BenchStall.Plenty, stall);

        stash.Items.Remove(order.recipe.Output, 50);
        stash.Items.Add(input, 100);
        Assert.IsNull(WorkerProduction.BenchWhy(job, queue, stash, out stall), "something can start");
        Object.DestroyImmediate(job);
    }

    [Test]
    public void TheKeepersRules_AndPriorities_ComeBackFromASave()
    {
        (WorkOrder order, StationQueue queue, _, _) = Bench(0);
        var settlement = new SettlementState();
        settlement.Workshops.Add(queue);
        queue.Rules.Priority = WorkPriority.High;
        queue.Rules.MoveTarget(order, 15);
        queue.Rules.MoveKeep(order, 20);
        queue.Rules.SetPaused(order, true);
        settlement.AddRing(new RingOrder(new Vector3(3f, 0f, 4f), 6f) { Priority = WorkPriority.Low });
        settlement.SetScaffoldPriority("hut-1", WorkPriority.High);

        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(settlement))), Content);
        StationQueue read = back.Workshops.Find("keeper-test");
        Assert.IsNotNull(read, "an idle queue with rules is saved");
        Assert.AreEqual(WorkPriority.High, read.Rules.Priority);
        Assert.AreEqual(45, read.Rules.TargetOf(order));
        Assert.AreEqual(20, read.Rules.KeepOf(order));
        Assert.IsTrue(read.Rules.IsPaused(order));
        Assert.AreEqual(WorkPriority.Low, back.Rings.Single().Priority);
        Assert.AreEqual(WorkPriority.High, back.ScaffoldPriority("hut-1"));
        Assert.AreEqual(WorkPriority.Normal, back.ScaffoldPriority("hut-2"));
    }

    [Test]
    public void Priorities_WalkNormalHighLow_AndReadAnyNumber()
    {
        Assert.AreEqual(WorkPriority.High, WorkRules.Next(WorkPriority.Normal));
        Assert.AreEqual(WorkPriority.Now, WorkRules.Next(WorkPriority.High));
        Assert.AreEqual(WorkPriority.Low, WorkRules.Next(WorkPriority.Now));
        Assert.AreEqual(WorkPriority.Normal, WorkRules.Next(WorkPriority.Low));
        Assert.AreEqual(WorkPriority.Now, WorkRules.Read(7), "out of range reads as the nearest level");
        Assert.AreEqual(WorkPriority.High, WorkRules.Read(1));
        // Now pulls a trade holder off their own bench, even a High one; a builder's bench never beats it.
        Assert.IsTrue(WorkRules.HelperBuilds(WorkPriority.High, WorkPriority.Now));
        Assert.IsFalse(WorkRules.BuilderBenchFirst(WorkPriority.High, WorkPriority.Now));
        Assert.AreEqual(WorkPriority.Normal, WorkRules.Read(0), "older saves: normal");
    }

    [Test]
    public void TheStoresFlow_CountsARollingDay()
    {
        StoreFlows.ForgetGame();
        int now = StoreFlows.HourOf(3, 10f, StoreFlows.DawnHour);
        StoreFlows.Note("keeper-test-planks", 12, 0, now - 30);
        StoreFlows.Note("keeper-test-planks", 8, 3, now - 5);
        StoreFlows.Note("keeper-test-planks", 4, 0, now);
        Assert.IsTrue(StoreFlows.Day("keeper-test-planks", now, out int made, out int used));
        Assert.AreEqual(12, made, "the hour 30 back has left the day");
        Assert.AreEqual(3, used);
        Assert.IsFalse(StoreFlows.Day("keeper-test-nothing", now, out _, out _));
        Assert.AreEqual("+12 / −3 a day", StoreFlows.Words(12, 3));
        StoreFlows.ForgetGame();
    }

    [Test]
    public void TheHourStamp_NeverStepsBack_AtMidnight()
    {
        // The day count turns at dawn: 23:00 and then 01:00 of the same day count, then dawn.
        int lateEvening = StoreFlows.HourOf(5, 23f, StoreFlows.DawnHour);
        int pastMidnight = StoreFlows.HourOf(5, 1f, StoreFlows.DawnHour);
        int dawn = StoreFlows.HourOf(6, 6f, StoreFlows.DawnHour);
        Assert.Less(lateEvening, pastMidnight);
        Assert.Less(pastMidnight, dawn);
        Assert.AreEqual(1, dawn - StoreFlows.HourOf(5, 5.5f, StoreFlows.DawnHour));
    }

    [Test]
    public void TheClocks_CountWholeDaysAndNights()
    {
        Assert.AreEqual(2, TorchFuel.NightsOf(9, 4));
        Assert.AreEqual(0, TorchFuel.NightsOf(3, 4));
        Assert.AreEqual(int.MaxValue, TorchFuel.NightsOf(3, 0), "no torch to feed: no clock");
        Assert.AreEqual(1, KeeperReadouts.DaysOf(150f, 100f));
        Assert.AreEqual(0, KeeperReadouts.DaysOf(99f, 100f));
        Assert.AreEqual(99, KeeperReadouts.DaysOf(10f, 0f), "nobody eating: plenty");
    }
}
