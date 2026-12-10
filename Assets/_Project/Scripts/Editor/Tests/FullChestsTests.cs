using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Goods that come home while the chests are full are never lost (Docs/GameplaySystemsAnalysis_2026-12-10.md, people-v1): the rings'
/// work while away, a tiding's goods, a homecoming's gift or visit and the seekers' finds go into the chests as far as they have room, and
/// the rest waits for the portal (ItemDelivery.ToStores, SettlementState.AtThePortal, saved), told once. Before, each dropped it unsaid.
/// The seekers' finds wait whole (ItemDelivery.BringBack, SettlementState.PiecesAtThePortal), and a co-op guest's at their own portal.
/// Chests with every slot shut stand for full ones: neither takes a piece.
/// </summary>
public sealed class FullChestsTests
{
    private const string CarpenterPath = "Assets/_Project/Data/Settlement/Carpenter.asset";
    private const string TorPath = "Assets/_Project/Data/Prologue/Residents/Tor.asset";
    private const string PlankPath = "Assets/_Project/Data/Items/Materials/OakPlank.asset";
    private const string SwordPath = "Assets/_Project/Data/Items/Weapons/CopperSword.asset";
    private const string PerchPath = "Assets/_Project/Data/Items/Fish/Perch.asset";

    private readonly List<Object> made = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object thing in made)
        {
            Object.DestroyImmediate(thing);
        }

        made.Clear();
    }

    private static T Load<T>(string path) where T : Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        Assert.IsNotNull(asset, $"{path} has moved: update the path");
        return asset;
    }

    private static StashStorage FullStash()
    {
        var stash = new StashStorage();
        stash.Items.SetUnlockedSlots(0);
        return stash;
    }

    private static int HeldAtThePortal(SettlementState home, ItemDefinition item = null) =>
        home.AtThePortal.Where(held => item == null || held.Item == item).Sum(held => held.Amount);

    [Test]
    public void TheRingsWorkAway_WithTheChestsFull_WaitsForThePortal_AllOfIt_AndIsToldOnce()
    {
        WorkerSettings settings = WorkerSettings.Current;
        var carpenter = Load<JobDefinition>(CarpenterPath);
        var tor = Load<ResidentDefinition>(TorPath);
        Assert.IsTrue(RingWork.Works(new ResidentRecord(null, carpenter), RingKind.Fell, settings), "the shipped settings make the Carpenter fell");
        Assert.Greater(settings.AwayFellingShare, 0f, "the rings are worked while away");
        float seconds = RingWork.SecondsPerTree(1f, settings) / settings.AwayFellingShare * 10f;

        // The same felling twice, every tree that stood: once into chests with room, once into full ones. A tree's log count is fixed
        // (TreeChoppingSettings.AllLogs; the rolls pick only the woods), so both bring as many.
        (SettlementState roomy, RingOrder roomyRing) = Felling(tor, carpenter);
        var open = new StashStorage();
        RingWork.WorkAway(roomy, open, seconds, null, settings);

        (SettlementState full, RingOrder fullRing) = Felling(tor, carpenter);
        StashStorage shut = FullStash();
        RingWork.WorkAway(full, shut, seconds, null, settings);

        Assert.AreEqual(3, roomyRing.PendingFells, "every tree that stood was felled");
        Assert.AreEqual(roomyRing.PendingFells, fullRing.PendingFells, "full chests don't stop the work");
        int logs = open.Items.CountItems();
        Assert.Greater(logs, 0, "the felling brought logs");
        Assert.AreEqual(0, HeldAtThePortal(roomy), "with room, nothing waits");
        Assert.AreEqual(0, roomy.UnsaidAtThePortal, "and there is nothing to tell");

        Assert.AreEqual(0, shut.Items.CountItems(), "the full chests took none");
        Assert.AreEqual(logs, HeldAtThePortal(full), "every log the open chests took waits for the portal");
        Assert.AreEqual(logs, full.UnsaidAtThePortal, "and is told once, as it is set down (no line said it as it came)");
        Assert.AreEqual(logs, full.TakeUnsaidAtThePortal());
        Assert.AreEqual(0, full.UnsaidAtThePortal, "told once, not again");
    }

    private static (SettlementState home, RingOrder ring) Felling(ResidentDefinition who, JobDefinition job)
    {
        var home = new SettlementState();
        home.AddResident(who, job);
        var ring = new RingOrder(Vector3.zero, 10f) { StandingSeen = 3 };
        home.AddRing(ring);
        return (home, ring);
    }

    [Test]
    public void ATidingsGoods_WithTheChestsFull_WaitForThePortal_AndItsLineSaysSo()
    {
        int checkedTidings = 0;
        foreach (HavenTidingDefinition tiding in HavenTidingSettings.Current.Tidings.Where(t => t != null))
        {
            var effectLists = new List<IReadOnlyList<HavenTidingEffect>> { tiding.Effects };
            effectLists.AddRange(tiding.Choices.Select(choice => (IReadOnlyList<HavenTidingEffect>)choice.effects));
            foreach (IReadOnlyList<HavenTidingEffect> effects in effectLists)
            {
                // Only what it gives: the rest (spirits, a building's knock, fields) is other tests' business.
                List<HavenTidingEffect> gives = (effects ?? new List<HavenTidingEffect>())
                    .Where(e => e != null && e.kind == HavenTidingEffectKind.Items && e.item != null && e.amount > 0 && !e.item.IsWaterMeasure).ToList();
                if (gives.Count == 0)
                {
                    continue;
                }

                int given = gives.Sum(e => e.amount);
                var home = new SettlementState();
                StashStorage stash = FullStash();
                string said = HavenTidings.Apply(tiding, gives, home, stash, null, 1);
                Assert.AreEqual(0, stash.Items.CountItems(), tiding.Id);
                Assert.AreEqual(given, HeldAtThePortal(home), $"{tiding.Id}: all it gives waits for the portal");
                StringAssert.Contains(ItemDelivery.SetDownWords(given), said, $"{tiding.Id}: its line says where");
                Assert.AreEqual(0, home.UnsaidAtThePortal, $"{tiding.Id}: its own line told it, so it isn't told twice");

                // With room: all in the chests, nothing set down, no word of it.
                var roomy = new SettlementState();
                var open = new StashStorage();
                string saidRoomy = HavenTidings.Apply(tiding, gives, roomy, open, null, 1);
                Assert.AreEqual(given, open.Items.CountItems(), tiding.Id);
                Assert.AreEqual(0, HeldAtThePortal(roomy), tiding.Id);
                Assert.IsFalse(saidRoomy.Contains(ItemDelivery.SetDownWords(given)), tiding.Id);
                checkedTidings++;
            }
        }

        Assert.Greater(checkedTidings, 0, "a shipped tiding (or an answer) that gives goods was checked");
    }

    private HomecomingSettings GiftSettings(JobDefinition job, ItemDefinition item, int amount)
    {
        var settings = ScriptableObject.CreateInstance<HomecomingSettings>();
        made.Add(settings);
        var so = new SerializedObject(settings);
        so.FindProperty("chance").floatValue = 1f;
        SerializedProperty gifts = so.FindProperty("gifts");
        gifts.arraySize = 1;
        SerializedProperty gift = gifts.GetArrayElementAtIndex(0);
        gift.FindPropertyRelative("job").objectReferenceValue = job;
        gift.FindPropertyRelative("item").objectReferenceValue = item;
        gift.FindPropertyRelative("amount").intValue = amount;
        gift.FindPropertyRelative("line").stringValue = "{name} split some planks.";
        gift.FindPropertyRelative("weight").floatValue = 1f;
        so.ApplyModifiedPropertiesWithoutUndo();
        return settings;
    }

    [Test]
    public void AHomecomingGift_WithTheChestsFull_StillComes_AndWaitsForThePortal()
    {
        var carpenter = Load<JobDefinition>(CarpenterPath);
        var tor = Load<ResidentDefinition>(TorPath);
        var plank = Load<ItemDefinition>(PlankPath);
        HomecomingSettings settings = GiftSettings(carpenter, plank, 3);

        var home = new SettlementState();
        home.AddResident(tor, carpenter);
        StashStorage stash = FullStash();
        string line = AwayGifts.Draw(settings, home, stash, 0f, 0f);
        Assert.IsNotNull(line, "full chests don't cost the gift");
        StringAssert.Contains("+3", line, "the line says all of it came");
        StringAssert.Contains(ItemDelivery.SetDownWords(3), line, "and where it is");
        Assert.AreEqual(0, stash.Items.Count(plank));
        Assert.AreEqual(3, HeldAtThePortal(home, plank), "all of it waits for the portal");

        // With room, as before: in the chests, no word of the portal.
        var roomy = new SettlementState();
        roomy.AddResident(tor, carpenter);
        var open = new StashStorage();
        string roomyLine = AwayGifts.Draw(settings, roomy, open, 0f, 0f);
        Assert.AreEqual(3, open.Items.Count(plank));
        Assert.AreEqual(0, HeldAtThePortal(roomy));
        Assert.IsFalse(roomyLine.Contains(ItemDelivery.SetDownWords(3)));
    }

    private HomecomingSettings VisitSettings(ItemDefinition item, int amount)
    {
        var settings = ScriptableObject.CreateInstance<HomecomingSettings>();
        made.Add(settings);
        var so = new SerializedObject(settings);
        SerializedProperty visits = so.FindProperty("visits");
        visits.arraySize = 1;
        SerializedProperty visit = visits.GetArrayElementAtIndex(0);
        visit.FindPropertyRelative("needsMark").stringValue = "met";
        visit.FindPropertyRelative("doneMark").stringValue = "met:came";
        visit.FindPropertyRelative("item").objectReferenceValue = item;
        visit.FindPropertyRelative("amount").intValue = amount;
        so.ApplyModifiedPropertiesWithoutUndo();
        return settings;
    }

    [Test]
    public void AVisit_WithRoomForSome_LeavesTheRestAtThePortal_AndWithNoneComesAgainLater()
    {
        var plank = Load<ItemDefinition>(PlankPath);
        HomecomingSettings settings = VisitSettings(plank, 3);
        var marks = new HashSet<string> { "met" };

        // No room at all: they come again another time, nothing spent (as before).
        var home = new SettlementState();
        Assert.IsNull(AwayGifts.Visit(settings, FullStash(), home, marks.Contains, m => marks.Add(m)));
        Assert.IsFalse(marks.Contains("met:came"), "the visit waits for room");
        Assert.AreEqual(0, HeldAtThePortal(home));

        // Room for one: it comes, the one in the chests, the other two at the portal.
        var stash = new StashStorage();
        stash.Items.SetUnlockedSlots(1);
        int already = Mathf.Max(0, plank.MaximumStack - 1);
        stash.Items.Add(plank, already);
        string line = AwayGifts.Visit(settings, stash, home, marks.Contains, m => marks.Add(m));
        Assert.IsNotNull(line);
        Assert.IsTrue(marks.Contains("met:came"), "they came");
        Assert.AreEqual(already + 1, stash.Items.Count(plank), "one fitted");
        Assert.AreEqual(2, HeldAtThePortal(home, plank), "the rest waits for the portal");
        StringAssert.Contains("+3", line);
        StringAssert.Contains(ItemDelivery.SetDownWords(2), line);
    }

    private static int PiecesAtThePortal(SettlementState home) => home.PiecesAtThePortal.Sum(piece => piece.Count);

    private static int PiecesAtThePortal(SettlementState home, ItemDefinition item) =>
        home.PiecesAtThePortal.Where(piece => piece.Item == item).Sum(piece => piece.Count);

    [Test]
    public void TheSeekersFinds_WithTheChestsFull_WaitForThePortal()
    {
        var plank = Load<ItemDefinition>(PlankPath);
        var found = new List<ItemStack> { new ItemStack(plank, 4) };

        var home = new SettlementState();
        ItemContainer shut = FullStash().Items;
        string line = SeekersLodge.BringHome(found, shut, home, guest: false);
        Assert.IsNotNull(line, "what they found is told, room or not");
        StringAssert.Contains("x4", line);
        StringAssert.Contains(ItemDelivery.SetDownWords(4), line);
        Assert.AreEqual(0, shut.CountItems());
        Assert.AreEqual(4, PiecesAtThePortal(home, plank), "all of it waits for the portal");

        var roomy = new SettlementState();
        ItemContainer open = new StashStorage().Items;
        string roomyLine = SeekersLodge.BringHome(found, open, roomy, guest: false);
        Assert.AreEqual(4, open.Count(plank), "with room, whole stacks into the chests");
        Assert.AreEqual(0, PiecesAtThePortal(roomy));
        Assert.IsFalse(roomyLine.Contains(ItemDelivery.SetDownWords(4)));

        // With nowhere to hold them, nothing came home: the line doesn't say four wait at the portal.
        Assert.IsNull(SeekersLodge.BringHome(found, FullStash().Items, null, guest: false), "only what was kept or held is told");
    }

    // A worn, inscribed, empowered Masterwork sword with its maker's name, and a perch of a length: what an item and a count would lose.
    private static List<ItemStack> WornAndWorkedFinds()
    {
        EnchantmentDefinition inscription = EssenceSettings.Current.Enchantments.FirstOrDefault(e => e != null);
        Assert.IsNotNull(inscription, "EssenceSettings lists an enchantment");
        var sword = new ItemStack(Load<ItemDefinition>(SwordPath), 1, 0.4f, 1, inscription, ItemQuality.Masterwork, "Astrid");
        var perch = new ItemStack(Load<ItemDefinition>(PerchPath), 3).WithSize(41.5f);
        Assert.IsTrue(sword.IsUnique && sword.Durability < 1f && sword.Enchantment != null && sword.Quality == ItemQuality.Masterwork,
            "the sword keeps its wear, inscription and quality as made");
        Assert.Greater(perch.Size, 0f, "the perch keeps its length as made");
        return new List<ItemStack> { sword, perch };
    }

    private static bool AsItWas(ItemStack piece, ItemStack was) =>
        piece.SameKind(was) && piece.Count == was.Count && Mathf.Approximately(piece.Durability, was.Durability) && Mathf.Approximately(piece.Size, was.Size);

    // Review of people-v1 (2026-12-10): held as an item and a count, a worn, inscribed Masterwork sword came back new and plain.
    [Test]
    public void TheSeekersFinds_WithTheChestsFull_WaitWhole_AndASaveKeepsThemAsTheyWere()
    {
        List<ItemStack> found = WornAndWorkedFinds();
        int pieces = found.Sum(stack => stack.Count);
        var home = new SettlementState();
        ItemContainer shut = FullStash().Items;
        string line = SeekersLodge.BringHome(found, shut, home, guest: false);
        StringAssert.Contains(ItemDelivery.SetDownWords(pieces), line);
        Assert.AreEqual(0, shut.CountItems());
        Assert.AreEqual(0, HeldAtThePortal(home), "nothing held as a bare item and count, which comes back new and plain");

        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);
        int checkedPieces = 0;
        foreach (ItemStack was in found)
        {
            Assert.IsTrue(home.PiecesAtThePortal.Any(piece => AsItWas(piece, was)), $"{was.DisplayName} waits for the portal as it was");
            Assert.IsTrue(back.PiecesAtThePortal.Any(piece => AsItWas(piece, was)), $"{was.DisplayName} comes back from a save as it was");
            checkedPieces++;
        }

        Assert.Greater(checkedPieces, 0);
        Assert.AreEqual(found.Count, back.TakePiecesAtThePortal().Count, "taken to be set down");
        Assert.AreEqual(0, back.PiecesAtThePortal.Count, "and gone from the home");
    }

    // Review of people-v1 (2026-12-10): a guest's stash on a visit is the copy of the host's, so the finds never reached the guest.
    [Test]
    public void AGuestsSeekersFinds_NeverGoIntoTheHostsStash_AndAllWaitAtTheirOwnPortal()
    {
        List<ItemStack> found = WornAndWorkedFinds();
        int pieces = found.Sum(stack => stack.Count);
        ItemContainer hosts = new StashStorage().Items;
        var own = new SettlementState();
        string line = SeekersLodge.BringHome(found, hosts, own, guest: true);

        Assert.AreEqual(0, hosts.CountItems(), "the host's stash, room and all, took none of it");
        Assert.AreEqual(pieces, PiecesAtThePortal(own), "all of it waits at their own Haven's portal");
        int checkedPieces = 0;
        foreach (ItemStack was in found)
        {
            Assert.IsTrue(own.PiecesAtThePortal.Any(piece => AsItWas(piece, was)), $"{was.DisplayName} waits as it was");
            checkedPieces++;
        }

        Assert.Greater(checkedPieces, 0);
        StringAssert.Contains("your own Haven", line, "the report says where");
        Assert.IsFalse(line.Contains(ItemDelivery.SetDownWords(pieces)), "no chests were tried, so none were full");
    }
}
