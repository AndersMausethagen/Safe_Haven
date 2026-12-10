using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// What a full bag can't take from a gathered node is never lost (items-4, the user 2026-12-10: the bag stays as it is, but overflow must
/// not vanish). At home it goes to the stash; with the chests full too (or no chest yet), or on a raid, it drops at the gatherer's feet to
/// pick up later; the feed says where. What still lies on the ground at a raid's end is left behind then. Before, it was deleted with a
/// "left behind" line (307 units on raids in one run, 102 at home beside the chests).
/// </summary>
public sealed class GatheringOverflowTests
{
    private readonly List<Object> made = new List<Object>();
    private readonly List<string> said = new List<string>();
    private readonly List<GameEvent> happened = new List<GameEvent>();
    private HashSet<DroppedItem> lyingBefore;
    private readonly List<StashChest> chests = new List<StashChest>();
    private int unlocked;
    private int stashed;

    private static ItemDefinition Rocks
    {
        get
        {
            var rocks = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Project/Data/Items/Materials/SmallRocks.asset");
            Assert.IsNotNull(rocks);
            Assert.Greater(rocks.MaximumStack, 5, "a material that stacks");
            return rocks;
        }
    }

    [SetUp]
    public void SetUp()
    {
        lyingBefore = new HashSet<DroppedItem>(Object.FindObjectsByType<DroppedItem>());
        unlocked = GameSession.Stash.Items.UnlockedSlots;
        stashed = 0;
        GameMessages.Posted += Said;
        GameEvents.Raised += Happened;
    }

    [TearDown]
    public void TearDown()
    {
        GameMessages.Posted -= Said;
        GameEvents.Raised -= Happened;
        if (stashed > 0)
        {
            GameSession.Stash.Items.Remove(Rocks, stashed);
        }

        foreach (StashChest chest in chests)
        {
            if (chest != null)
            {
                Invoke(chest, "OnDisable");
                made.Add(chest.gameObject);
            }
        }

        chests.Clear();
        GameSession.Stash.Items.SetUnlockedSlots(unlocked);
        foreach (DroppedItem drop in NewDrops())
        {
            made.Add(drop.gameObject);
        }

        foreach (Object thing in made)
        {
            if (thing != null)
            {
                Object.DestroyImmediate(thing);
            }
        }

        made.Clear();
        said.Clear();
        happened.Clear();
    }

    private void Said(string line, MessageKind kind) => said.Add(line);
    private void Happened(GameEvent gameEvent) => happened.Add(gameEvent);

    private List<DroppedItem> NewDrops() => Object.FindObjectsByType<DroppedItem>().Where(d => !lyingBefore.Contains(d)).ToList();

    // A gatherer whose bag takes nothing new (as full as a bag gets), and a node to gather.
    private GameObject Gatherer(out ItemInventory bag, out ResourceSource node)
    {
        var gatherer = new GameObject("Gatherer");
        made.Add(gatherer);
        bag = gatherer.AddComponent<ItemInventory>();
        bag.SetTorn(true);
        var rock = new GameObject("Rock");
        made.Add(rock);
        node = rock.AddComponent<ResourceSource>();
        return gatherer;
    }

    private RaidSession Session()
    {
        var raid = ScriptableObject.CreateInstance<RaidDefinition>();
        made.Add(raid);
        RaidModifierDefinition[] none = new RaidModifierDefinition[0];
        return new RaidSession(raid, none, RaidParameters.Calculate(raid, none), null, "SafeHaven");
    }

    // A chest standing at home, as EarlyStorageTests makes one: its block of the stash is the only one open.
    private StashChest Chest(int slots)
    {
        var go = new GameObject("Chest");
        go.AddComponent<Interactable>();
        var chest = go.AddComponent<StashChest>();
        var data = new SerializedObject(chest);
        data.FindProperty("stashSlots").intValue = slots;
        data.ApplyModifiedPropertiesWithoutUndo();
        foreach (string step in new[] { "Awake", "OnEnable", "Start", "LateUpdate" })
        {
            Invoke(chest, step);
        }

        chests.Add(chest);
        return chest;
    }

    private static void Invoke(object target, string method) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);

    [Test]
    public void AtHome_WhatTheFullBagCantTake_GoesToTheStash_AndTheFeedSaysSo()
    {
        Assert.IsTrue(Place.AtHome, "edit mode is home: no raid, no visit");
        ItemDefinition rocks = Rocks;
        GameObject gatherer = Gatherer(out ItemInventory bag, out ResourceSource node);
        Chest(12);
        Assert.Greater(StashChest.SlotsStanding(), 0, "a chest stands to hold it");
        int before = GameSession.Stash.Items.Count(rocks);

        Assert.IsTrue(node.GrantItems(gatherer, new List<ItemAmount> { new ItemAmount(rocks, 4) }));
        stashed = GameSession.Stash.Items.Count(rocks) - before;

        Assert.AreEqual(0, bag.Container.Count(rocks), "the bag took none");
        Assert.AreEqual(4, stashed, "into the chests, not deleted");
        Assert.IsEmpty(NewDrops(), "nothing on the ground while the chests have room");
        Assert.IsFalse(happened.Any(e => e.Kind == GameEventKind.LeftBehind), "nothing is gone");
        GameEvent had = happened.Single(e => e.Kind == GameEventKind.ItemObtained);
        Assert.AreEqual(4, had.Amount, "a find the stash took is had: collect quests count it");
        Assert.AreEqual(ArrivalCause.Found, had.Cause);
        string line = said.Single(l => l.Contains(rocks.DisplayName));
        StringAssert.Contains("stash", line, "the feed says where it went");
        StringAssert.DoesNotContain("left behind", line);
    }

    [Test]
    public void WithTheChestsFull_OrNoChestToHoldIt_ItDropsAtTheGatherersFeet_TheirsToPickUp()
    {
        Assert.IsTrue(Place.AtHome);
        ItemDefinition rocks = Rocks;
        int checkedCases = 0;
        // No chest standing (the prologue's camp, a Haven before its first chest): the stash's slots are no chest's, so nothing goes in
        // however open they are. Then a chest standing, but full.
        foreach (bool chestStanding in new[] { false, true })
        {
            Assert.AreEqual(chestStanding, StashChest.SlotsStanding() > 0);
            GameObject gatherer = Gatherer(out ItemInventory bag, out ResourceSource node);
            // Apart from the first case's drop, so this one can't land on it (DroppedItem.Heap).
            gatherer.transform.position = chestStanding ? new Vector3(20f, 0f, 0f) : Vector3.zero;
            GameSession.Stash.Items.SetUnlockedSlots(chestStanding ? 0 : GameSession.Stash.Items.SlotCount);
            int before = GameSession.Stash.Items.Count(rocks);
            lyingBefore.UnionWith(Object.FindObjectsByType<DroppedItem>());
            said.Clear();
            happened.Clear();

            Assert.IsTrue(node.GrantItems(gatherer, new List<ItemAmount> { new ItemAmount(rocks, 4) }));

            Assert.AreEqual(before, GameSession.Stash.Items.Count(rocks), "nothing into the stash");
            int lying = 0;
            foreach (DroppedItem drop in NewDrops())
            {
                Assert.AreEqual(rocks, drop.Stack.Item);
                Assert.AreEqual(ArrivalCause.Found, drop.Unclaimed, "a find: counted when it is picked up");
                Assert.IsFalse(drop.Tossed, "it fell, so it never goes after the hour");
                Assert.Less(Vector3.Distance(drop.transform.position, gatherer.transform.position), 3f, "at the gatherer's feet");
                lying += drop.Stack.Count;
                made.Add(drop.gameObject);
            }

            Assert.AreEqual(4, lying, "all of it on the ground, none lost");
            Assert.AreEqual(0, bag.Container.Count(rocks));
            Assert.IsFalse(happened.Any(e => e.Kind == GameEventKind.LeftBehind), "not left behind while it can be picked up");
            Assert.IsFalse(happened.Any(e => e.Kind == GameEventKind.ItemObtained), "not had until picked up");
            string line = said.Single(l => l.Contains(rocks.DisplayName));
            StringAssert.Contains("feet", line, "the feed says where it went");
            StringAssert.DoesNotContain("left behind", line);
            StringAssert.DoesNotContain("stash", line);
            checkedCases++;
            Chest(12);
        }

        Assert.AreEqual(2, checkedCases);
    }

    [Test]
    public void WhatStillLiesAtARaidsEnd_IsLeftBehindThen_OnlyWhatFell_AndOnce()
    {
        ItemDefinition rocks = Rocks;
        GameObject gatherer = Gatherer(out ItemInventory _, out ResourceSource node);
        GameSession.Stash.Items.SetUnlockedSlots(0);
        Assert.IsTrue(node.GrantItems(gatherer, new List<ItemAmount> { new ItemAmount(rocks, 3) }));
        List<DroppedItem> fell = NewDrops();
        Assert.Greater(fell.Count, 0);
        DroppedItem tossed = DroppedItem.DropByChoice(gatherer.transform, new ItemStack(rocks, 5));
        made.Add(tossed.gameObject);
        DroppedItem refund = DroppedItem.Drop(gatherer.transform, new ItemStack(rocks, 7), ArrivalCause.Refunded);
        made.Add(refund.gameObject);

        List<ItemAmount> left = DroppedItem.NeverPickedUp(fell.Concat(new[] { tossed, refund }));
        Assert.AreEqual(1, left.Count);
        Assert.AreEqual(rocks, left[0].Item);
        Assert.AreEqual(3, left[0].Amount, "the find that fell; not what was put down on purpose, nor a refund");

        RaidSession session = Session();
        session.End(RaidOutcome.Extracted);
        session.RecordLeftLying(left);
        session.RecordLeftLying(left);
        RaidReport report = RaidReport.Create(session, null, null);
        Assert.AreEqual(3, report.ItemsLeftBehind.Single(entry => entry.Item == rocks).Amount, "counted at the end, once");
    }

    [Test]
    public void ALikeFindFallingNearby_JoinsTheStackLyingThere_ButNeverATossedOneOrARefund()
    {
        ItemDefinition rocks = Rocks;
        var gatherer = new GameObject("Gatherer");
        made.Add(gatherer);
        DroppedItem first = DroppedItem.Drop(gatherer.transform, new ItemStack(rocks, 2), ArrivalCause.Found);
        made.Add(first.gameObject);
        DroppedItem tossed = DroppedItem.DropByChoice(gatherer.transform, new ItemStack(rocks, 2));
        made.Add(tossed.gameObject);
        var lying = new List<DroppedItem> { tossed, first };
        Vector3 here = gatherer.transform.position;
        // Where they landed depends on the open scene's ground: set beside the gatherer, within reach.
        first.transform.position = here + Vector3.forward;
        tossed.transform.position = here + Vector3.back;

        Assert.AreEqual(3, DroppedItem.Heap(lying, here, new ItemStack(rocks, 3), ArrivalCause.Found));
        Assert.AreEqual(5, first.Stack.Count, "one sack for the vein, not one a swing");
        Assert.AreEqual(2, tossed.Stack.Count, "a find never joins a stack put down on purpose: it would go after the hour with it");
        Assert.AreEqual(0, DroppedItem.Heap(lying, here, new ItemStack(rocks, 1), ArrivalCause.Refunded), "a refund would be counted as a find");
        Assert.AreEqual(0, DroppedItem.Heap(lying, here + Vector3.right * 10f, new ItemStack(rocks, 1), ArrivalCause.Found), "too far: a sack of its own");
        int room = rocks.MaximumStack - first.Stack.Count;
        Assert.AreEqual(room, DroppedItem.Heap(lying, here, new ItemStack(rocks, room + 4), ArrivalCause.Found), "as far as the stack holds");
        Assert.AreEqual(rocks.MaximumStack, first.Stack.Count);
    }
}
