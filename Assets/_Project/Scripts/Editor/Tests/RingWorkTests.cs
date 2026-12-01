using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Felling rings (RingOrder, RingWork; the Keeper's view, Docs/ColonyModeResearch_2026-11-21.md §4.6-4.7): who fells, what a ring holds,
/// how long a tree takes, felling while the player is away (capped by the trees last seen), and rings kept by a save.
/// </summary>
public sealed class RingWorkTests
{
    [Test]
    public void ARing_HoldsWhatIsInsideIt_AcrossTheGround()
    {
        var ring = new RingOrder(new Vector3(10f, 2f, 10f), 5f);
        Assert.IsTrue(ring.Contains(new Vector3(13f, 40f, 13f)), "height doesn't matter");
        Assert.IsFalse(ring.Contains(new Vector3(16f, 2f, 10f)));
        Assert.AreEqual(1f, new RingOrder(Vector3.zero, 0f).Radius, "never smaller than a metre");
    }

    [Test]
    public void OnlyTheWoodcutter_Fells_AndAFasterOneTakesLess()
    {
        WorkerSettings settings = WorkerSettings.Current;
        var carpenter = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Carpenter.asset");
        var cook = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Cook.asset");
        Assume.That(carpenter != null && cook != null);
        CollectionAssert.Contains(settings.Fellers, carpenter, "the shipped settings make the Carpenter the woodcutter");
        Assert.IsTrue(RingWork.Fells(new ResidentRecord(null, carpenter), settings));
        Assert.IsFalse(RingWork.Fells(new ResidentRecord(null, cook), settings));
        var paused = new ResidentRecord(null, carpenter) { WorkPaused = true };
        Assert.IsFalse(RingWork.Fells(paused, settings), "paused work fells nothing");
        Assert.Greater(RingWork.SecondsPerTree(1f, settings), RingWork.SecondsPerTree(2f, settings));
        Assert.IsNotNull(settings.Sapling, "the forester plants something");
    }

    [Test]
    public void AwayTheRingIsFelled_UpToTheTreesLastSeen_AndTheLogsComeHome()
    {
        WorkerSettings settings = WorkerSettings.Current;
        var carpenter = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Carpenter.asset");
        var tor = AssetDatabase.LoadAssetAtPath<ResidentDefinition>("Assets/_Project/Data/Prologue/Residents/Tor.asset");
        Assume.That(carpenter != null && tor != null);
        var home = new SettlementState();
        var stash = new StashStorage();
        home.AddResident(tor, carpenter);
        var ring = new RingOrder(Vector3.zero, 10f) { StandingSeen = 3 };
        home.AddRing(ring);

        // Away they fell for a share of the time (working hours), as at home.
        float treeAway = RingWork.SecondsPerTree(1f, settings) / settings.AwayFellingShare;
        Assume.That(settings.AwayFellingShare > 0f);
        RingWork.WorkAway(home, stash, treeAway * 2.5f, null, settings);
        Assert.AreEqual(2, ring.PendingFells, "two trees in two and a half trees' time");
        RingWork.WorkAway(home, stash, treeAway * 10f, null, settings);
        Assert.AreEqual(3, ring.PendingFells, "never more than stood in it");
        int logs = 0;
        foreach (ItemAmount log in RingWork.Logs(settings.AverageTreeHeight, settings, () => 0.5f))
        {
            logs += stash.Items.Count(log.Item);
        }

        Assert.Greater(logs, 0, "the logs are in the chests");
        TreeChoppingSettings rules = TreeChoppingSettings.Current;
        int expected = rules.AllLogs(settings.FellerAxeTier, rules.SizeOf(settings.AverageTreeHeight));
        int one = 0;
        foreach (ItemAmount log in RingWork.Logs(settings.AverageTreeHeight, settings, () => 0.5f))
        {
            one += log.Amount;
        }

        Assert.AreEqual(expected, one, "a ring's tree gives what the player's does worked to the end (its size, not its metres)");
        Assert.Less(one, 12, "a tree of average height gives a handful of logs, not a cartload");

        var along = new RingOrder(Vector3.zero, 10f) { StandingSeen = 5 };
        var other = new SettlementState();
        other.AddResident(tor, carpenter);
        other.AddRing(along);
        RingWork.WorkAway(other, new StashStorage(), 1000f, tor, settings);
        Assert.AreEqual(0, along.PendingFells, "the woodcutter along on the raid fells nothing at home");
    }

    [Test]
    public void Away_WithNoWoodcutter_AFreeHandOfAnotherTradeFells()
    {
        // As at home (WorkPriorities_2026-11-30): nobody of the trade free, a free hand works the ring; never alongside a free woodcutter.
        WorkerSettings settings = WorkerSettings.Current;
        var smith = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Smith.asset");
        var carpenter = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Carpenter.asset");
        var bjarne = AssetDatabase.LoadAssetAtPath<ResidentDefinition>("Assets/_Project/Data/Prologue/Residents/Bjarne.asset");
        var tor = AssetDatabase.LoadAssetAtPath<ResidentDefinition>("Assets/_Project/Data/Prologue/Residents/Tor.asset");
        Assume.That(smith != null && carpenter != null && bjarne != null && tor != null);
        Assume.That(!RingWork.Works(new ResidentRecord(null, smith), RingKind.Fell, settings));

        var home = new SettlementState();
        home.AddResident(bjarne, smith);
        var ring = new RingOrder(Vector3.zero, 10f) { StandingSeen = 3 };
        home.AddRing(ring);
        RingWork.WorkAway(home, new StashStorage(), 100000f, null, settings);
        Assert.Greater(ring.PendingFells, 0, "the smith, free at an idle (or no) forge, fells");

        // With a woodcutter free the helper adds nothing: the same felled as by the woodcutter alone.
        float treeAway = RingWork.SecondsPerTree(1f, settings) / settings.AwayFellingShare;
        var alone = new SettlementState();
        alone.AddResident(tor, carpenter);
        var aloneRing = new RingOrder(Vector3.zero, 10f) { StandingSeen = 50 };
        alone.AddRing(aloneRing);
        RingWork.WorkAway(alone, new StashStorage(), treeAway * 6.5f, null, settings);

        var both = new SettlementState();
        both.AddResident(tor, carpenter);
        both.AddResident(bjarne, smith);
        var bothRing = new RingOrder(Vector3.zero, 10f) { StandingSeen = 50 };
        both.AddRing(bothRing);
        RingWork.WorkAway(both, new StashStorage(), treeAway * 6.5f, null, settings);
        Assert.Greater(aloneRing.PendingFells, 0);
        Assert.AreEqual(aloneRing.PendingFells, bothRing.PendingFells, "a covered trade stays its holder's away too");
    }

    [Test]
    public void ABox_HoldsItsOwnGround_AndMeetsOtherRingsOnlyWhereItReaches()
    {
        // A box drawn by dragging (Docs/KeepersViewUX_2026-11-30.md step 5), turned 30 degrees: 10 m across, 4 m deep.
        RingOrder box = RingOrder.Box(new Vector3(20f, 3f, 20f), 5f, 2f, 30f);
        Assert.IsTrue(box.IsBox);
        Assert.IsFalse(box.IsMark, "a box is never a mark, however small");
        Vector3 along = Quaternion.Euler(0f, 30f, 0f) * Vector3.right;
        Vector3 across = Quaternion.Euler(0f, 30f, 0f) * Vector3.forward;
        Assert.IsTrue(box.Contains(box.Centre + along * 4.9f), "near its long end, inside");
        Assert.IsFalse(box.Contains(box.Centre + across * 2.5f), "past its short side, outside (a round ring of its radius would hold it)");
        Assert.IsTrue(box.Contains(box.Centre + across * 1.9f + Vector3.up * 40f), "height doesn't matter");
        Assert.AreEqual(Mathf.Sqrt(29f), box.Radius, 1e-3f, "its radius is the circle round it, where to look");
        Assert.AreEqual(4, box.Corners().Length);
        Assert.IsEmpty(new RingOrder(Vector3.zero, 5f).Corners(), "a round ring has none");

        // A circle beside the short side, inside the box's circle but clear of the box: no overlap.
        Assert.IsFalse(box.Overlaps(new RingOrder(box.Centre + across * 4.5f, 2f)), "a circle clear of the box");
        Assert.IsTrue(box.Overlaps(new RingOrder(box.Centre + across * 3.5f, 2f)), "a circle reaching the box");
        Assert.IsTrue(new RingOrder(box.Centre + across * 3.5f, 2f).Overlaps(box), "either way round");
        Assert.IsTrue(box.Overlaps(RingOrder.Box(box.Centre + along * 8f, 4f, 1f, 30f)), "boxes end to end, sharing a strip");
        Assert.IsFalse(box.Overlaps(RingOrder.Box(box.Centre + along * 10f, 4f, 1f, 30f)), "boxes end to end with a gap");
        Assert.IsFalse(box.Overlaps(RingOrder.Box(box.Centre + across * 3.6f, 5f, 1.5f, 30f)), "side by side with a gap");
        Assert.AreEqual(1.5f, RingOrder.Box(Vector3.zero, 5f, 0.2f, 0f).HalfDepth, 1e-3f, "never thinner than a mark and a half");
    }

    [Test]
    public void Rings_AreSaved()
    {
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        var home = new SettlementState();
        home.AddRing(new RingOrder(new Vector3(4f, 1f, -7f), 12f) { PendingFells = 2, StandingSeen = 9 });
        home.AddRing(new RingOrder(new Vector3(40f, 1f, 7f), 8f, RingKind.Quarry) { StandingSeen = 4 });
        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);
        Assert.AreEqual(2, back.Rings.Count);
        Assert.AreEqual(12f, back.Rings[0].Radius, 1e-3f);
        Assert.AreEqual(-7f, back.Rings[0].Centre.z, 1e-3f);
        Assert.AreEqual(2, back.Rings[0].PendingFells);
        Assert.AreEqual(9, back.Rings[0].StandingSeen);
        Assert.AreEqual(RingKind.Fell, back.Rings[0].Kind);
        Assert.AreEqual(RingKind.Quarry, back.Rings[1].Kind, "a quarry ring stays one");
        Assert.AreEqual(RingKind.Fell, SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>("{\"rings\":[{\"x\":1,\"radius\":5}]}"), content).Rings[0].Kind,
            "a save from before quarry rings reads felling rings");

        // A mark (one tree or rock, the Keeper's view) is a ring of its own size: it comes back a mark.
        home.AddRing(new RingOrder(new Vector3(9f, 0f, 9f), RingOrder.MarkRadius, RingKind.Quarry) { StandingSeen = 1 });
        back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);
        Assert.IsTrue(back.Rings[2].IsMark, "a mark stays a mark");
        Assert.IsFalse(back.Rings[0].IsMark, "a ring stays a ring");
        Assert.IsFalse(back.Rings[0].IsBox, "a round ring stays round");

        // A box keeps its sides and turn.
        home.AddRing(RingOrder.Box(new Vector3(-30f, 0f, 12f), 7f, 3f, 45f, RingKind.Quarry));
        back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);
        RingOrder box = back.Rings[3];
        Assert.IsTrue(box.IsBox, "a box comes back a box");
        Assert.AreEqual(7f, box.HalfWidth, 1e-3f);
        Assert.AreEqual(3f, box.HalfDepth, 1e-3f);
        Assert.AreEqual(45f, box.Yaw, 1e-3f);
        Assert.AreEqual(RingKind.Quarry, box.Kind);
        Assert.IsFalse(box.Contains(new Vector3(-30f, 0f, 12f) + Quaternion.Euler(0f, 45f, 0f) * Vector3.forward * 4f), "and holds only its box");
    }

    [Test]
    public void KeeperOrders_AreSaved_AndFoundAgainAmongTheRings()
    {
        // The user, 2026-11-30: orders given from the Keeper's view (several in turn with Shift) are kept through a save.
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        var carpenter = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Carpenter.asset");
        var tor = AssetDatabase.LoadAssetAtPath<ResidentDefinition>("Assets/_Project/Data/Prologue/Residents/Tor.asset");
        Assume.That(content != null && carpenter != null && tor != null);
        GameSession.StartNewGame();
        try
        {
            SettlementState home = GameSession.Home;
            home.AddResident(tor, carpenter);
            var mark = new RingOrder(new Vector3(12.37f, 1.5f, -3.13f), RingOrder.MarkRadius, RingKind.Quarry) { StandingSeen = 1 };
            var ring = new RingOrder(new Vector3(-40.1f, 2f, 8.9f), 10f) { StandingSeen = 4 };
            home.AddRing(ring);
            home.AddRing(mark);
            string[] given = { ResidentLife.SavedTake(mark), ResidentLife.SavedTake(ring), "build|no-such-building" };
            home.Find(tor).SetOrders(given);

            SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);
            CollectionAssert.AreEqual(given, back.Find(tor).Orders, "the orders come back in turn");

            Assert.IsTrue(ResidentLife.FindSaved(given[0], out RingOrder found, out _));
            Assert.AreSame(mark, found, "a saved order finds its mark again");
            Assert.IsTrue(ResidentLife.FindSaved(given[1], out found, out _));
            Assert.AreSame(ring, found, "and its ring (a tree of a ring)");
            Assert.IsFalse(ResidentLife.FindSaved(given[2], out _, out _), "a scaffold no longer there is let go");
            home.RemoveRing(mark);
            Assert.IsFalse(ResidentLife.FindSaved(given[0], out _, out _), "a mark taken meanwhile is let go");
            Assert.IsFalse(ResidentLife.FindSaved("take|1|x|0|0", out _, out _), "a broken line finds nothing");

            SettlementState older = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(
                "{\"residents\":[{\"id\":\"" + tor.Id + "\",\"job\":\"" + carpenter.Id + "\"}]}"), content);
            Assert.AreEqual(0, older.Find(tor).Orders.Count, "a save from before orders were kept has none");
        }
        finally
        {
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void Marks_AreCountedApartFromRings()
    {
        GameSession.StartNewGame();
        try
        {
            // The user, 2026-11-29: "mark a single resource node for harvesting from the keepers view".
            GameSession.Home.AddRing(new RingOrder(Vector3.zero, 8f));
            GameSession.Home.AddRing(new RingOrder(new Vector3(30f, 0f, 0f), RingOrder.MarkRadius));
            GameSession.Home.AddRing(new RingOrder(new Vector3(40f, 0f, 0f), RingOrder.MarkRadius));
            GameSession.Home.AddRing(new RingOrder(new Vector3(50f, 0f, 0f), RingOrder.MarkRadius, RingKind.Quarry));
            Assert.AreEqual(1, KeeperView.RingsOf(RingKind.Fell), "marks don't use up the rings a kind may have");
            Assert.AreEqual(2, KeeperView.MarksOf(RingKind.Fell));
            Assert.AreEqual(1, KeeperView.MarksOf(RingKind.Quarry));
        }
        finally
        {
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void OnlyTheMason_Quarries_AndAQuarryWithStoneThatGrowsBackStays()
    {
        WorkerSettings settings = WorkerSettings.Current;
        var mason = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Mason.asset");
        var carpenter = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Carpenter.asset");
        Assume.That(mason != null && carpenter != null);
        CollectionAssert.Contains(settings.Quarriers, mason, "the shipped settings make the Mason the quarrier");
        Assert.IsTrue(RingWork.Works(new ResidentRecord(null, mason), RingKind.Quarry, settings));
        Assert.IsFalse(RingWork.Works(new ResidentRecord(null, carpenter), RingKind.Quarry, settings), "the woodcutter fells, the mason quarries");
        Assert.IsTrue(RingWork.KindFor(new ResidentRecord(null, mason), settings, out RingKind kind) && kind == RingKind.Quarry);
        Assert.IsFalse(RingWork.KindFor(new ResidentRecord(null, mason) { WorkPaused = true }, settings, out _), "paused work breaks nothing");
        Assert.Greater(RingWork.SecondsPerRock(1f, settings), RingWork.SecondsPerRock(2f, settings));
        Assert.IsNotNull(settings.QuarryTool, "the mason holds a pickaxe");

        Assert.IsTrue(RingWork.IsDone(0, false), "nothing left, nothing growing back: done");
        Assert.IsFalse(RingWork.IsDone(0, true), "stone that grows back keeps the quarry");
        Assert.IsFalse(RingWork.IsDone(2, false));
    }

    [Test]
    public void AwayTheQuarryIsBroken_UpToTheRocksLastSeen_AndOnlyByTheMason()
    {
        WorkerSettings settings = WorkerSettings.Current;
        var mason = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Mason.asset");
        var hild = AssetDatabase.LoadAssetAtPath<ResidentDefinition>("Assets/_Project/Data/Settlement/Hild.asset");
        Assume.That(mason != null && hild != null && settings.AwayQuarryShare > 0f);
        Assert.Greater(settings.AwayRockYield.Count, 0, "a rock broken away gives something");
        var home = new SettlementState();
        var stash = new StashStorage();
        home.AddResident(hild, mason);
        var felling = new RingOrder(new Vector3(-50f, 0f, 0f), 10f) { StandingSeen = 4 };
        var quarry = new RingOrder(Vector3.zero, 10f, RingKind.Quarry) { StandingSeen = 2 };
        home.AddRing(felling);
        home.AddRing(quarry);

        float rockAway = RingWork.SecondsPerRock(1f, settings) / settings.AwayQuarryShare;
        RingWork.WorkAway(home, stash, rockAway * 1.5f, null, settings);
        Assert.AreEqual(1, quarry.PendingFells, "one rock in one and a half rocks' time");
        RingWork.WorkAway(home, stash, rockAway * 10f, null, settings);
        Assert.AreEqual(2, quarry.PendingFells, "never more than stood in it");
        Assert.AreEqual(0, felling.PendingFells, "a mason fells no trees");
        ItemAmount first = settings.AwayRockYield[0];
        Assert.AreEqual(first.Amount * 2, stash.Items.Count(first.Item), "each rock's stone is in the chests");
    }
}
