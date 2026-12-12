using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The Keeper's view's context commands (Docs/KeepersViewUX_2026-11-30.md, steps 1-4; the user, 2026-11-30: "Clicking a command button
/// ... will prompt a harvest command on a resource node or other relatable command to that object"): every target has its commands, the
/// first its default (a right-click); a mark offers its removal, a ring its removal and its priority; targets compare as the same thing.
/// </summary>
public sealed class KeeperActionsTests
{
    private GameObject holder;

    [TearDown]
    public void TearDown()
    {
        if (holder != null)
        {
            Object.DestroyImmediate(holder);
        }

        GameSession.StartNewGame();
    }

    // The Haven settled: in the opening the view is only for looking, with no commands.
    private KeeperView View(bool settled = true)
    {
        if (settled)
        {
            GameSession.Quests.Restore(UnityEditor.AssetDatabase.LoadAssetAtPath<QuestDefinition>("Assets/_Project/Data/Quests/FirstCamp.asset"), QuestStatus.Completed, null);
            GameSession.Quests.TryStart(UnityEditor.AssetDatabase.LoadAssetAtPath<QuestDefinition>("Assets/_Project/Data/Quests/TheKeepersEye.asset"), true);
        }

        holder = new GameObject("KeeperActionsTests view");
        return holder.AddComponent<KeeperView>();
    }

    [Test]
    public void ARing_IsRemovedByDefault_AndItsPriorityWalks()
    {
        KeeperView view = View();
        var ring = new RingOrder(new Vector3(10f, 0f, 10f), 8f, RingKind.Fell);
        GameSession.Home.AddRing(ring);
        var actions = KeeperActions.For(KeeperTarget.OfRing(ring), view);
        Assert.AreEqual("Remove", actions[0].Word);
        Assert.IsTrue(actions[0].IsDefault, "the first is the right-click");
        Assert.IsTrue(actions.Exists(a => a.Word == "Priority"), "a ring has a priority");
        Assert.AreEqual(1, actions.FindAll(a => a.IsDefault).Count, "one default");

        WorkPriority before = ring.Priority;
        actions.Find(a => a.Word == "Priority").Run();
        Assert.AreNotEqual(before, ring.Priority, "the button walks it on");

        KeeperActions.Default(KeeperTarget.OfRing(ring), view).Run();
        CollectionAssert.DoesNotContain(GameSession.Home.Rings, ring, "a right-click took it away");
    }

    [Test]
    public void WhileTheViewIsOnlyForLooking_NoOrdersAreOffered_ButThePlayersOwnHandsAre()
    {
        KeeperView view = View(settled: false);
        Assert.IsTrue(view.IsLookOnly, "a new game: the hearth is cold");
        var ring = new RingOrder(new Vector3(10f, 0f, 10f), 8f, RingKind.Fell);
        GameSession.Home.AddRing(ring);
        Assert.IsEmpty(KeeperActions.For(KeeperTarget.OfRing(ring), view));
        Assert.IsNull(KeeperActions.Default(KeeperTarget.OfRing(ring), view), "nor a right-click");

        var body = new GameObject("A test's player");
        body.transform.SetParent(holder.transform);
        PlayerKeeperWork hands = body.AddComponent<PlayerKeeperWork>();
        hands.Begin();
        var own = KeeperActions.For(KeeperTarget.OfThing(hands), view);
        CollectionAssert.AreEqual(new[] { "Help", "Stay", "Go", "Follow" }, own.ConvertAll(a => a.Word), "they can still be told to wait");
        own.Find(a => a.Word == "Stay").Run();
        Assert.AreEqual(PlayerKeeperWork.Mode.Stay, hands.Doing);
        StringAssert.Contains("only look", view.WhyNoOrder());
    }

    [Test]
    public void AMark_OffersOnlyItsRemoval()
    {
        KeeperView view = View();
        var mark = new RingOrder(new Vector3(3f, 0f, 3f), RingOrder.MarkRadius, RingKind.Quarry);
        Assert.IsTrue(mark.IsMark, "the canary: it is a mark");
        var actions = KeeperActions.For(KeeperTarget.OfRing(mark), view);
        Assert.AreEqual(1, actions.Count, "a mark has no priority: it is taken first");
        Assert.AreEqual("Unmark", actions[0].Word);
        Assert.AreEqual("Marked rock", KeeperTarget.OfRing(mark).Name);
        Assert.AreEqual("Pickaxe", KeeperTarget.OfRing(mark).Icon);
    }

    [Test]
    public void AGuardPost_IsATarget_RemovedByDefault()
    {
        KeeperView view = View();
        GameSession.Home.AddPost(new Vector3(1f, 0f, 1f));
        GameSession.Home.AddPost(new Vector3(9f, 0f, 9f));
        KeeperTarget post = KeeperTarget.OfPost(1, GameSession.Home.Posts[1]);
        Assert.IsTrue(post.IsPost);
        Assert.IsFalse(post.IsRing || post.IsNode || post.IsThing, "a post is only a post");
        Assert.AreEqual(1, post.PostIndex);
        Assert.AreEqual("Guard post 2", post.Name);
        Assert.IsFalse(post.Same(KeeperTarget.OfPost(0, GameSession.Home.Posts[0])), "posts compare by which they are");
        Assert.IsFalse(KeeperTarget.None.IsPost, "the empty target is no post (the index is kept one up)");

        KeeperAction remove = KeeperActions.Default(post, view);
        Assert.AreEqual("Remove", remove.Word);
        remove.Run();
        Assert.AreEqual(1, GameSession.Home.Posts.Count, "one post went");
        Assert.AreEqual(new Vector3(1f, 0f, 1f), GameSession.Home.Posts[0], "the other stayed");
    }

    [Test]
    public void NothingSelected_HasNoCommands_AndTargetsCompareByWhatTheyAre()
    {
        KeeperView view = View();
        Assert.IsEmpty(KeeperActions.For(KeeperTarget.None, view));
        Assert.IsNull(KeeperActions.Default(KeeperTarget.None, view));

        var ring = new RingOrder(Vector3.zero, 6f);
        var other = new RingOrder(Vector3.one * 50f, 6f);
        Assert.IsTrue(KeeperTarget.OfRing(ring).Same(KeeperTarget.OfRing(ring)));
        Assert.IsFalse(KeeperTarget.OfRing(ring).Same(KeeperTarget.OfRing(other)));
        Assert.IsFalse(KeeperTarget.OfRing(ring).Same(KeeperTarget.OfThing(holder.transform)), "a ring is not a thing");
        Assert.IsFalse(KeeperTarget.None.IsSet);
    }

    // The user, 2026-12-02: the player's character "should continue and act like an NPC... or be commanded from the player via the view".
    [Test]
    public void ThePlayersOwnHands_TakeHelpStayAndGo_FromTheView()
    {
        KeeperView view = View();
        var body = new GameObject("A test's player");
        body.transform.SetParent(holder.transform);
        PlayerKeeperWork hands = body.AddComponent<PlayerKeeperWork>();
        hands.Begin();
        var actions = KeeperActions.For(KeeperTarget.OfThing(hands), view);
        CollectionAssert.AreEqual(new[] { "Help", "Stay", "Go", "Follow" }, actions.ConvertAll(a => a.Word));
        Assert.IsNotNull(actions[0].Why, "helping out already, as it opens");

        actions.Find(a => a.Word == "Stay").Run();
        Assert.AreEqual(PlayerKeeperWork.Mode.Stay, hands.Doing);
        actions.Find(a => a.Word == "Go").Run();
        Assert.AreEqual(PlayerKeeperWork.Mode.Go, hands.Doing);
        KeeperActions.For(KeeperTarget.OfThing(hands), view).Find(a => a.Word == "Help").Run();
        Assert.AreEqual(PlayerKeeperWork.Mode.Help, hands.Doing);
        Assert.AreEqual("You", KeeperHud.NameOf(hands));
        Assert.AreEqual(hands.Words, KeeperHud.FactOf(hands), "the card says what it is about");
    }

    // 2026-12-03: the spots laid were lost at every load. They are the home's now, saved with it; who had taken one is not.
    [Test]
    public void SaplingSpots_AreSavedWithTheHome()
    {
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        ItemDefinition sapling = System.Linq.Enumerable.First(content.Items, item => item != null && item.IsSapling && item.Sapling != null);
        var spot = new Vector3(12f, 3f, -7f);
        try
        {
            GameSession.Home.AddPlanting(new PlantingOrders.Order { Spot = spot, Sapling = sapling, Taker = "someone" });
            Assert.AreEqual(1, PlantingOrders.All.Count);
            Assert.AreSame(PlantingOrders.All[0], PlantingOrders.Near(spot + Vector3.right * 0.5f, 1f), "found where it lies");

            SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(GameSession.Home))), content);
            Assert.AreEqual(1, back.Plantings.Count, "the spot came back");
            Assert.AreEqual(spot, back.Plantings[0].Spot);
            Assert.AreSame(sapling, back.Plantings[0].Sapling);
            Assert.IsNull(back.Plantings[0].Taker, "who had it is found again, not saved");

            PlantingOrders.Order laid = PlantingOrders.All[0];
            Assert.IsTrue(PlantingOrders.IsLaid(laid));
            Assert.AreEqual(1, PlantingOrders.RemoveNear(spot, 0.5f));
            Assert.AreEqual(0, PlantingOrders.All.Count, "taken away");
            Assert.IsFalse(PlantingOrders.IsLaid(laid), "whoever was on the way to it doesn't plant it");
        }
        finally
        {
            GameSession.Home.RemovePlantings(_ => true);
        }
    }

    // Spots are taken by one at a time, handed back when let go, and a taker who moved on loses theirs at the next tick.
    [Test]
    public void APlantingSpot_IsTakenByOne_AndWaitsAgainWhenLetGo()
    {
        GameSession.Home.RemovePlantings(_ => true);
        try
        {
            var body = new GameObject("A test's player");
            holder = body;
            PlayerKeeperWork hands = body.AddComponent<PlayerKeeperWork>();
            Assert.IsNull(PlantingOrders.Take(Vector3.zero, hands), "nothing to take");
            Assert.IsNotNull(PlantingOrders.WhyNot(), "no saplings and no Haven terrain here: none can be ordered");
        }
        finally
        {
            GameSession.Home.RemovePlantings(_ => true);
        }
    }
}
