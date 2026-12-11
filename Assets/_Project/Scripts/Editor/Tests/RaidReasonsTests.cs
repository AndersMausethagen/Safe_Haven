using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>What raids alone can give: relics, people, plans, living things, and the rumours that promise them.</summary>
public sealed class RaidReasonsTests
{
    private const string Raid = "Assets/_Project/Data/Raids/MistyWoods.asset";
    private const string Layout = "Assets/_Project/Data/Raids/Maps/MistyWoods Layout.asset";
    private const string People = "Assets/_Project/Data/Prologue/Residents/";

    private static RaidDefinition Woods => AssetDatabase.LoadAssetAtPath<RaidDefinition>(Raid);

    private static IEnumerable<RaidRumourDefinition> AllRumours => Woods.GetSystem<RaidRumoursSystem>().Pool;

    private static ResidentDefinition Person(string file) => AssetDatabase.LoadAssetAtPath<ResidentDefinition>(People + file + ".asset");

    private static RaidRumourDefinition Rumour(string file) => AllRumours.First(rumour => rumour.name == file);

    private static SettlementState Survived(int raids)
    {
        var settlement = new SettlementState();
        for (int i = 0; i < raids; i++)
        {
            settlement.RecordExtraction();
        }

        return settlement;
    }

    private static int SeedAt(string hour)
    {
        for (int seed = 1; seed < 10000; seed++)
        {
            if (RaidTimeOfDay.For(Woods, seed).name == hour)
            {
                return seed;
            }
        }

        throw new InvalidOperationException("No seed gives " + hour);
    }

    [Test]
    public void ARelic_FitsItsPower_AndNeverOutranksTheRaidByMuch()
    {
        var random = new System.Random(5);
        for (int i = 0; i < 300; i++)
        {
            ItemStack relic = RelicSettings.Current.Roll(random, 1);
            Assert.IsFalse(relic.IsEmpty);
            Assert.IsTrue(relic.Enchantment.IsRelic);
            Assert.IsTrue(relic.Enchantment.Fits(relic.Item), relic.DisplayName);
            Assert.LessOrEqual(relic.Item.Tier, 2, relic.DisplayName);
        }
    }

    [Test]
    public void Relics_ComeInManyForms()
    {
        var random = new System.Random(9);
        var seen = new HashSet<string>();
        var powers = new HashSet<EnchantmentDefinition>();
        for (int i = 0; i < 300; i++)
        {
            ItemStack relic = RelicSettings.Current.Roll(random, 1);
            seen.Add(relic.DisplayName);
            powers.Add(relic.Enchantment);
        }

        Assert.AreEqual(RelicSettings.Current.Powers.Count, powers.Count, "every power turns up");
        Assert.Greater(seen.Count, 40, "finding another stays worthwhile");
    }

    [Test]
    public void EveryRelicPower_DoesSomethingNumbersCant_AndSaysSo()
    {
        foreach (EnchantmentDefinition power in RelicSettings.Current.Powers)
        {
            Assert.IsTrue(power.IsRelic, power.name);
            Assert.IsNotEmpty(power.Effects, power.name);
            Assert.IsNotNull(power.Effects[0], power.name);
            Assert.IsNotEmpty(power.Effects[0].Describe(), power.name);
            Assert.IsFalse(EssenceSettings.Current.Enchantments.Contains(power), $"{power.name}: the altar must not offer it");
        }
    }

    [Test]
    public void Saves_KeepARelic()
    {
        ItemStack relic = RelicSettings.Current.Roll(new System.Random(3), 1);
        var bag = new ItemContainer(4, 1);
        bag.SetSlot(0, relic.WithEmpower(2));
        var content = Resources.Load<ContentDatabase>("ContentDatabase");
        SaveData data = SaveMapper.ToSaveData(PlayerSnapshot.Capture(bag, null, null), null, "SafeHaven", null, DateTime.UtcNow);
        LoadedGame loaded = SaveMapper.FromSaveData(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)), content);

        ItemStack back = loaded.Player.Slots.First().Stack;
        Assert.AreEqual(relic.Enchantment, back.Enchantment);
        Assert.AreEqual(2, back.Empower);
        Assert.IsEmpty(loaded.MissingContent);
    }

    [Test]
    public void Rumours_AreTheSameInTheBriefingAndTheRaid()
    {
        SettlementState settlement = Survived(5);
        for (int seed = 1; seed < 30; seed++)
        {
            CollectionAssert.AreEqual(RaidRumours.For(Woods, seed, settlement, null), RaidRumours.For(Woods, seed, settlement, null));
        }
    }

    [Test]
    public void ARun_HasItsRumours_EvenOnTheFirstRaid()
    {
        for (int seed = 1; seed < 60; seed++)
        {
            Assert.GreaterOrEqual(RaidRumours.For(Woods, seed, new SettlementState(), null).Count, 1, $"seed {seed}");
        }
    }

    [Test]
    public void NobodyIsSought_WhoHasComeHome()
    {
        RaidRumourDefinition tor = Rumour("Tor");
        int day = SeedAt("Day");
        SettlementState settlement = Survived(1);
        // His rumour comes up while his rescue is under way (Docs/RescueOrder.md, 2026-11-21: it waits for Bjarne's line).
        string[] searching = { "rescue.tor" };
        Assert.IsFalse(tor.CanComeUp(RaidTimeOfDay.For(Woods, day), settlement, null, searching), "Bjarne comes home first");
        settlement.AddResident(Person("Bjarne"));
        Assert.IsFalse(tor.CanComeUp(RaidTimeOfDay.For(Woods, day), settlement, null), "not before his rescue is asked for");
        Assert.IsTrue(tor.CanComeUp(RaidTimeOfDay.For(Woods, day), settlement, null, searching));
        settlement.AddResident(Person("Tor"));
        Assert.IsFalse(tor.CanComeUp(RaidTimeOfDay.For(Woods, day), settlement, null, searching));
    }

    [Test]
    public void SomeThings_AreOnlyOutThereAtNight()
    {
        RaidRumourDefinition cairn = Rumour("NightCairn");
        var settlement = new SettlementState();
        Assert.IsFalse(cairn.CanComeUp(RaidTimeOfDay.For(Woods, SeedAt("Day")), settlement, null));
        Assert.IsTrue(cairn.CanComeUp(RaidTimeOfDay.For(Woods, SeedAt("Night")), settlement, null));
        Assert.IsTrue(cairn.CanComeUp(RaidTimeOfDay.For(Woods, SeedAt("Dusk")), settlement, null));
    }

    [Test]
    public void TheBreachRumour_OnlyComesUp_WhenABreachIsNear()
    {
        RaidRumourDefinition source = Rumour("BreachSource");
        RaidTimeOfDay hour = RaidTimeOfDay.For(Woods, SeedAt("Day"));
        // A breach won, and the next one four raids off: none near.
        var settlement = new SettlementState();
        settlement.RestoreBreaches(1, 4, 0, 0);
        Assert.IsFalse(settlement.BreachIsNear);
        Assert.IsFalse(source.CanComeUp(hour, settlement, null));
        settlement.WarnOfBreach();
        Assert.IsTrue(source.CanComeUp(hour, settlement, null));

        // The first breach is near from a new game when it comes after the first extraction (the user, 2026-11-16).
        var fresh = new SettlementState();
        Assert.AreEqual(fresh.NextBreachDueAt <= 1, source.CanComeUp(hour, fresh, null));
    }

    [Test]
    public void ATracker_AddsARumour()
    {
        var runa = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Tracker.asset");
        SettlementState without = Survived(5);
        SettlementState with = Survived(5);
        with.AddResident(Person("Runa"), runa);
        int seed = SeedAt("Night");
        Assert.AreEqual(RaidRumours.For(Woods, seed, without, null).Count + 1, RaidRumours.For(Woods, seed, with, null).Count);
    }

    [Test]
    public void ARumourThatWaitsOnAQuest_ComesUpOnlyWhileItIsUnderWay_AndByTheQuestsTheRunCarries()
    {
        var quest = ScriptableObject.CreateInstance<QuestDefinition>();
        quest.name = "Test Breathing Hollow";
        var other = ScriptableObject.CreateInstance<QuestDefinition>();
        other.name = "Test Other Quest";
        var site = ScriptableObject.CreateInstance<RaidEventDefinition>();
        var rumour = ScriptableObject.CreateInstance<RaidRumourDefinition>();
        var plain = ScriptableObject.CreateInstance<RaidRumourDefinition>();
        var raid = ScriptableObject.CreateInstance<RaidDefinition>();
        try
        {
            foreach (RaidRumourDefinition each in new[] { rumour, plain })
            {
                var so = new SerializedObject(each);
                so.FindProperty("site").objectReferenceValue = site;
                so.FindProperty("whileQuest").objectReferenceValue = each == rumour ? quest : null;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var settlement = new SettlementState();
            var underWay = new List<string> { quest.Id };
            Assert.IsTrue(plain.CanComeUp(null, settlement, null), "no quest asked for: as before");
            Assert.IsFalse(rumour.CanComeUp(null, settlement, null), "no quest under way");
            Assert.IsFalse(rumour.CanComeUp(null, settlement, null, new List<string> { other.Id }), "another quest under way");
            Assert.IsTrue(rumour.CanComeUp(null, settlement, null, underWay));

            // Under way is started and not yet done.
            var log = new QuestLog();
            Assert.IsEmpty(RaidRumours.QuestsUnderWay(log));
            log.Restore(quest, QuestStatus.Active, new int[0]);
            log.Restore(other, QuestStatus.Completed, new int[0]);
            CollectionAssert.AreEqual(underWay, RaidRumours.QuestsUnderWay(log));

            // The run's quests decide, not this player's: the host's list in a friend's game picks the same rumours from the same seed.
            var system = new RaidRumoursSystem();
            system.Configure(new[] { rumour, plain }, 2);
            raid.EditorSystems.Add(system);
            for (int seed = 1; seed <= 12; seed++)
            {
                List<RaidRumourDefinition> host = RaidRumours.For(raid, seed, settlement, null, 1f, 0, underWay);
                CollectionAssert.Contains(host, rumour, $"seed {seed}");
                CollectionAssert.AreEqual(host, RaidRumours.For(raid, seed, settlement, null, 1f, 0, new List<string>(underWay)), $"seed {seed}");
                CollectionAssert.DoesNotContain(RaidRumours.For(raid, seed, settlement, null, 1f, 0, new List<string>()), rumour, $"seed {seed}");
            }
        }
        finally
        {
            foreach (UnityEngine.Object made in new UnityEngine.Object[] { quest, other, site, rumour, plain, raid })
            {
                UnityEngine.Object.DestroyImmediate(made);
            }
        }
    }

    // Every raid with rumours and a generated map: a place of its own for each of a run's rumours and a Tracker's one more, and, where the
    // rumours of the lost come on top (answer 21), one more that all the lost share (RaidRumours.WhereTheyStand), so they need not stand
    // beside another rumour's place.
    [Test]
    public void AMap_HasPlaceForEveryRumour_EvenWithATracker_AndOneTheLostShare()
    {
        var wanting = new List<string>();
        int checkedMaps = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:RaidDefinition"))
        {
            var raid = AssetDatabase.LoadAssetAtPath<RaidDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            RaidRumoursSystem system = raid != null ? raid.GetSystem<RaidRumoursSystem>() : null;
            if (system == null || !system.Enabled || system.Pool.Count == 0 || raid.LayoutRules == null)
            {
                continue;
            }

            bool lostOnTop = !system.RecoveryTakesSlots && system.Pool.Any(rumour => rumour != null && rumour.Recovers);
            int wanted = system.Count + 1 + (lostOnTop ? 1 : 0);
            RaidSiteQuota quota = raid.LayoutRules.Sites.FirstOrDefault(site => site != null && site.kind == RaidSiteKind.Rumour);
            int places = quota != null ? quota.count : 0;
            if (places < wanted)
            {
                wanting.Add($"{raid.name} ({raid.LayoutRules.name}): {places} places for rumours, wants {wanted}");
            }

            checkedMaps++;
        }

        Assert.Greater(checkedMaps, 0, "no raid with rumours and a generated map was found");
        Assert.IsEmpty(wanting, string.Join("\n", wanting));
    }

    [Test]
    public void TheLost_StandTogether_AtAPlaceTheRunsOwnLeave_ElseBesideTheFarthestOfTheirs_AndNoneIsLeftOut()
    {
        var site = ScriptableObject.CreateInstance<RaidEventDefinition>();
        var piece = ScriptableObject.CreateInstance<RaidSetPieceDefinition>();
        var made = new List<UnityEngine.Object> { site, piece };
        try
        {
            RaidRumourDefinition plain = TestRumour("Plain", site);
            RaidRumourDefinition withPlace = TestRumour("With A Place", site, setPiece: piece);
            RaidRumourDefinition horse = TestRumour("Lost Horse", site, urgent: true, lostBeast: true);
            RaidRumourDefinition hound = TestRumour("Lost Hound", site, urgent: true, lostBeast: true, kind: BeastKind.Hound);
            RaidRumourDefinition person = TestRumour("Lost Person", site, urgent: true, lostPerson: true);
            made.AddRange(new[] { plain, withPlace, horse, hound, person });
            var own = new List<RaidRumourDefinition> { plain, withPlace };
            var lost = new List<RaidRumourDefinition> { horse, hound, person };
            Vector3 arrival = Vector3.zero;
            var near = new Vector3(70f, 0f, 0f);
            var middle = new Vector3(0f, 6f, 95f);
            var far = new Vector3(-120f, 0f, 30f);
            int checkedRuns = 0;

            // The lost first in the list and last: where they stand mustn't hang on the order they come in.
            foreach (bool lostFirst in new[] { true, false })
            {
                List<RaidRumourDefinition> rumours = lostFirst ? lost.Concat(own).ToList() : own.Concat(lost).ToList();

                // A place left over (the far one): the first of the lost takes it, the others stand beside it.
                var three = new List<Vector3> { near, middle, far };
                var threePieces = new List<RaidSetPieceDefinition> { null, piece, null };
                List<RumourPlace> places = RaidRumours.WhereTheyStand(rumours, three, threePieces, arrival, true);
                AssertTheRunsOwnStandAsWithNobodyLost(rumours, places, own, three, threePieces, arrival);
                Assert.AreEqual(new RumourPlace(RumourPlaceKind.AtSpot, 1), places[rumours.IndexOf(withPlace)], "the one asking for a place has it");
                AssertTheLostShare(rumours, places, lost, 2, RumourPlaceKind.AtSpot);

                // None left over: all stand beside the run's own place farthest from where the player arrives (here the second).
                var two = new List<Vector3> { near, far };
                places = RaidRumours.WhereTheyStand(rumours, two, null, arrival, true);
                AssertTheRunsOwnStandAsWithNobodyLost(rumours, places, own, two, null, arrival);
                AssertTheLostShare(rumours, places, lost, 1, RumourPlaceKind.BesideSpot);

                // A painted map, with no places for rumours: the first far off, the others beside it.
                places = RaidRumours.WhereTheyStand(rumours, new List<Vector3>(), null, arrival, true);
                Assert.AreEqual(rumours.Count, places.Count);
                foreach (RaidRumourDefinition rumour in own)
                {
                    Assert.AreEqual(RumourPlaceKind.Anywhere, places[rumours.IndexOf(rumour)].Kind, rumour.name);
                }

                Assert.AreEqual(1, lost.Count(rumour => places[rumours.IndexOf(rumour)].Kind == RumourPlaceKind.Anywhere), "one of the lost far off");
                Assert.AreEqual(2, lost.Count(rumour => places[rumours.IndexOf(rumour)].Kind == RumourPlaceKind.BesideTheLost), "the others beside it");

                // Recovery Takes Slots, the old way: the lost take the places in turn as any rumour does, and none stands beside another.
                places = RaidRumours.WhereTheyStand(rumours, two, null, arrival, false);
                for (int i = 0; i < rumours.Count; i++)
                {
                    RumourPlace expected = i < two.Count ? new RumourPlace(RumourPlaceKind.AtSpot, i) : new RumourPlace(RumourPlaceKind.Anywhere, -1);
                    Assert.AreEqual(expected, places[i], $"the old way, {rumours[i].name}");
                }

                checkedRuns++;
            }

            Assert.Greater(checkedRuns, 0);
        }
        finally
        {
            foreach (UnityEngine.Object one in made)
            {
                UnityEngine.Object.DestroyImmediate(one);
            }
        }
    }

    // The run's own rumours stand where they stand with nobody lost: a lost horse moves none of them (and a friend's game, whose lost are
    // its own, puts them in the same places).
    private static void AssertTheRunsOwnStandAsWithNobodyLost(List<RaidRumourDefinition> rumours, List<RumourPlace> places,
        List<RaidRumourDefinition> own, List<Vector3> spots, List<RaidSetPieceDefinition> pieces, Vector3 arrival)
    {
        Assert.AreEqual(rumours.Count, places.Count, "one place for each rumour");
        List<RaidRumourDefinition> alone = rumours.Where(rumour => !rumour.Recovers).ToList();
        List<RumourPlace> without = RaidRumours.WhereTheyStand(alone, spots, pieces, arrival, true);
        foreach (RaidRumourDefinition rumour in own)
        {
            Assert.AreEqual(without[alone.IndexOf(rumour)], places[rumours.IndexOf(rumour)], rumour.name);
            Assert.AreEqual(RumourPlaceKind.AtSpot, places[rumours.IndexOf(rumour)].Kind, $"{rumour.name}: the run's own keep the map's places");
        }
    }

    // All the lost at one place: the first (in the list's order) as given, the others beside that same place.
    private static void AssertTheLostShare(List<RaidRumourDefinition> rumours, List<RumourPlace> places, List<RaidRumourDefinition> lost,
        int spot, RumourPlaceKind firstKind)
    {
        List<RaidRumourDefinition> inOrder = rumours.Where(rumour => rumour.Recovers).ToList();
        CollectionAssert.AreEquivalent(lost, inOrder);
        for (int i = 0; i < inOrder.Count; i++)
        {
            RumourPlaceKind kind = i == 0 ? firstKind : RumourPlaceKind.BesideSpot;
            Assert.AreEqual(new RumourPlace(kind, spot), places[rumours.IndexOf(inOrder[i])], inOrder[i].name);
        }
    }

    // ----- Rumours of the lost come on top of a run's count (the user, 2026-12-10, answer 21) -----

    private static RaidRumourDefinition TestRumour(string name, RaidEventDefinition site, bool urgent = false, bool lostBeast = false,
        BeastKind kind = BeastKind.Horse, RaidSetPieceDefinition setPiece = null, bool lostPerson = false)
    {
        var rumour = ScriptableObject.CreateInstance<RaidRumourDefinition>();
        rumour.name = name;
        var data = new SerializedObject(rumour);
        data.FindProperty("site").objectReferenceValue = site;
        data.FindProperty("urgent").boolValue = urgent;
        data.FindProperty("seeksLost").boolValue = lostPerson;
        data.FindProperty("seeksLostBeast").boolValue = lostBeast;
        data.FindProperty("lostBeastKind").intValue = (int)kind;
        data.FindProperty("setPiece").objectReferenceValue = setPiece;
        data.ApplyModifiedPropertiesWithoutUndo();
        return rumour;
    }

    private static SettlementState WithAHorseAndAHoundLost(SettlementState settlement)
    {
        settlement.AddLostBeast(new LostBeast { kind = BeastKind.Horse, prefabId = "x", name = "Sleet" });
        settlement.AddLostBeast(new LostBeast { kind = BeastKind.Hound, prefabId = "hound", name = "Geri" });
        return settlement;
    }

    [Test]
    public void ARumourOfOneLost_ComesOnTopOfTheRunsCount_NeverInOneOfItsPlaces_AndTheOldWayIsStillThere()
    {
        var site = ScriptableObject.CreateInstance<RaidEventDefinition>();
        var raid = ScriptableObject.CreateInstance<RaidDefinition>();
        var oldRaid = ScriptableObject.CreateInstance<RaidDefinition>();
        var made = new List<UnityEngine.Object> { site, raid, oldRaid };
        try
        {
            // As in the raids' own pools: an urgent rescue, plain ones drawn by weight, and the lost animals' urgent rumours last (the
            // urgent pass starts from the end, so under the old rule they took both places).
            var pool = new List<RaidRumourDefinition> { TestRumour("Test Rescue", site, urgent: true) };
            for (int i = 0; i < 4; i++)
            {
                pool.Add(TestRumour("Test Plain " + i, site));
            }

            RaidRumourDefinition horse = TestRumour("Test Lost Horse", site, urgent: true, lostBeast: true);
            RaidRumourDefinition hound = TestRumour("Test Lost Hound", site, urgent: true, lostBeast: true, kind: BeastKind.Hound);
            pool.Add(horse);
            pool.Add(hound);
            made.AddRange(pool);

            var system = new RaidRumoursSystem();
            system.Configure(pool, 2);
            raid.EditorSystems.Add(system);
            var oldWay = new RaidRumoursSystem();
            oldWay.Configure(pool, 2, recoveryTakesSlots: true);
            oldRaid.EditorSystems.Add(oldWay);

            SettlementState lost = WithAHorseAndAHoundLost(new SettlementState());
            var none = new List<string>();
            int seeds = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                List<RaidRumourDefinition> without = RaidRumours.For(raid, seed, new SettlementState(), null, 1f, 0, none);
                List<RaidRumourDefinition> with = RaidRumours.For(raid, seed, lost, null, 1f, 0, none);
                Assert.AreEqual(2, without.Count, $"seed {seed}: the run's count");
                CollectionAssert.AreEqual(without, with.Where(rumour => !rumour.Recovers).ToList(),
                    $"seed {seed}: the run's own rumours are those it has with nobody lost");
                CollectionAssert.Contains(with, horse, $"seed {seed}");
                CollectionAssert.Contains(with, hound, $"seed {seed}");
                Assert.AreEqual(without.Count + 2, with.Count, $"seed {seed}: both on top");

                // Recovery Takes Slots: the old way, they take the run's places, ahead of the rest.
                CollectionAssert.AreEquivalent(new[] { hound, horse }, RaidRumours.For(oldRaid, seed, lost, null, 1f, 0, none), $"seed {seed}: the old way");
                seeds++;
            }

            Assert.Greater(seeds, 0);
        }
        finally
        {
            foreach (UnityEngine.Object one in made)
            {
                UnityEngine.Object.DestroyImmediate(one);
            }
        }
    }

    [Test]
    public void InTheWoods_SomeoneAndTwoAnimalsLost_NeverPushTheRunsOwnRumoursOut()
    {
        RaidRumourDefinition person = AllRumours.First(rumour => rumour.SeeksLost);
        RaidRumourDefinition horse = Rumour("LostHorse");
        RaidRumourDefinition hound = Rumour("LostHound");
        Assert.IsTrue(person.Recovers && horse.Recovers && hound.Recovers, "the lost person's, horse's and hound's rumours come on top");
        Assert.IsFalse(Rumour("Tor").Recovers, "a rescue is one of the run's own");

        var who = ScriptableObject.CreateInstance<ResidentDefinition>();
        var how = ScriptableObject.CreateInstance<CompanionDefinition>();
        try
        {
            var data = new SerializedObject(who);
            data.FindProperty("id").stringValue = "test-lost-companion";
            data.FindProperty("raidCompanion").objectReferenceValue = how;
            data.ApplyModifiedPropertiesWithoutUndo();
            var none = new List<string>();
            int compared = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                // The same Haven but for who is lost: its hound at home in one (so no wolf den in either), out there in the other.
                SettlementState home = Survived(5);
                home.SetHound(HoundRules.NewPup(BeastSettings.Current));
                SettlementState lost = WithAHorseAndAHoundLost(Survived(5));
                lost.RestoreFallen(who, "The Misty Woods", 0);
                List<RaidRumourDefinition> without = RaidRumours.For(Woods, seed, home, null, 1f, 0, none);
                List<RaidRumourDefinition> with = RaidRumours.For(Woods, seed, lost, null, 1f, 0, none);
                CollectionAssert.AreEqual(without, with.Where(rumour => !rumour.Recovers).ToList(), $"seed {seed}: the run's own rumours stand");
                CollectionAssert.IsSubsetOf(new[] { person, horse, hound }, with, $"seed {seed}: all three on top");
                Assert.AreEqual(without.Count + 3, with.Count, $"seed {seed}");
                compared += without.Count;
            }

            Assert.Greater(compared, 0, "the run's own rumours were there to be pushed out");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(who);
            UnityEngine.Object.DestroyImmediate(how);
        }
    }

    [Test]
    public void ARumourOnTop_TakesItsSpotAfterTheRunsOwn_ThoseAskingForAPlaceFirst()
    {
        var site = ScriptableObject.CreateInstance<RaidEventDefinition>();
        var piece = ScriptableObject.CreateInstance<RaidSetPieceDefinition>();
        var made = new List<UnityEngine.Object> { site, piece };
        try
        {
            RaidRumourDefinition lostWithPlace = TestRumour("Lost With A Place", site, lostBeast: true, setPiece: piece);
            RaidRumourDefinition plain = TestRumour("Plain", site);
            RaidRumourDefinition withPlace = TestRumour("With A Place", site, setPiece: piece);
            RaidRumourDefinition lost = TestRumour("Lost", site, lostBeast: true, kind: BeastKind.Hound);
            var picked = new List<RaidRumourDefinition> { lostWithPlace, plain, withPlace, lost };
            made.AddRange(picked);
            CollectionAssert.AreEqual(new[] { withPlace, plain, lostWithPlace, lost }, RaidRumours.PlacingOrder(picked, true));
            CollectionAssert.AreEqual(new[] { lostWithPlace, withPlace, plain, lost }, RaidRumours.PlacingOrder(picked, false),
                "the old way: only those asking for a place go first");
        }
        finally
        {
            foreach (UnityEngine.Object one in made)
            {
                UnityEngine.Object.DestroyImmediate(one);
            }
        }
    }

    [Test]
    public void EveryRumour_LeadsToAChoice()
    {
        foreach (RaidRumourDefinition rumour in AllRumours)
        {
            Assert.IsNotEmpty(rumour.Briefing, rumour.name);
            Assert.IsNotNull(rumour.Site.SitePrefab, rumour.name);
            Assert.IsTrue(rumour.Site.SitePrefab.TryGetComponent(out RaidEventSite _), rumour.name);
            Assert.IsNotEmpty(rumour.Site.Choices, rumour.name);
            foreach (RaidEventChoice choice in rumour.Site.Choices)
            {
                Assert.IsFalse(choice.outcomes.Contains(null), $"{rumour.name}: {choice.label}");
            }

            Assert.AreEqual(0f, rumour.Site.Weight, $"{rumour.name}: only a rumour places it");
        }
    }

    // Every blueprint a raid can hand over, found through what the raid's events and rumours reference (not a list of the six there
    // were): it is read at home, and it teaches something not known from the start.
    [Test]
    public void WhatRaidsTeach_HasToReachHomeFirst()
    {
        // Walked through data and prefabs only (an item is reached through those): the full walk into every model, texture and shader
        // behind the sites took over the 180 s a test may (2026-12-01).
        var reached = new HashSet<string>();
        var waiting = new Queue<string>();
        foreach (string kind in new[] { "t:RaidEventDefinition", "t:RaidRumourDefinition" })
        {
            foreach (string guid in AssetDatabase.FindAssets(kind))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (reached.Add(path))
                {
                    waiting.Enqueue(path);
                }
            }
        }

        while (waiting.Count > 0)
        {
            foreach (string next in AssetDatabase.GetDependencies(waiting.Dequeue(), false))
            {
                if ((next.EndsWith(".asset") || next.EndsWith(".prefab")) && reached.Add(next))
                {
                    waiting.Enqueue(next);
                }
            }
        }

        List<ItemDefinition> blueprints = reached.Select(AssetDatabase.LoadAssetAtPath<ItemDefinition>).Where(item => item != null && item.IsBlueprint).ToList();
        Assert.IsNotEmpty(blueprints, "the raids hand over blueprints");
        foreach (ItemDefinition item in blueprints)
        {
            Assert.IsTrue(item.IsLearnedAtHome, $"{item.name} is read at home");
            foreach (BuildingDefinition building in item.TeachesBuildings)
            {
                Assert.IsFalse(building.KnownFromStart, $"{item.name} must teach something new");
            }

            foreach (RecipeDefinition recipe in item.TeachesRecipes)
            {
                Assert.IsFalse(recipe.KnownFromStart, $"{item.name} must teach something new");
            }
        }
    }

    [Test]
    public void EveryoneOfTheExpedition_HasAJobThatDoesSomething()
    {
        foreach (string file in new[] { "Tor", "Eirik", "Runa", "Liv", "Sigrid", "Bjarne" })
        {
            ResidentDefinition person = Person(file);
            Assert.IsNotEmpty(person.Jobs, file);
            JobDefinition job = person.Jobs[0];
            Assert.IsTrue(job.DescribeBonus().Length > 0 || job.TeachesRecipes.Count > 0, file);
            Assert.AreNotEqual("You came back. I knew the forest had not taken all of us.", person.RescueLine, $"{file} has a voice of their own");
        }
    }

    [Test]
    public void JobBonuses_AddUp_OnlyWhileTheJobIsHeld()
    {
        var smith = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Smith.asset");
        var settlement = new SettlementState();
        settlement.AddResident(Person("Bjarne"));
        Assert.AreEqual(0f, settlement.JobBonus(job => job.GearRepairDiscount));
        settlement.AssignJob(Person("Bjarne"), smith);
        Assert.Greater(smith.GearRepairDiscount, 0f, "the smith's job is worth having");
        Assert.AreEqual(smith.GearRepairDiscount, settlement.JobBonus(job => job.GearRepairDiscount), 0.001f, "his whole discount, while he holds the job");
    }

    [Test]
    public void BlowsAgainstABreach_AddUpToALimit_AndEndWithIt()
    {
        var settlement = new SettlementState();
        settlement.WeakenBreach(0.3f, 0.6f);
        settlement.WeakenBreach(0.3f, 0.6f);
        settlement.WeakenBreach(0.3f, 0.6f);
        Assert.AreEqual(0.6f, settlement.BreachWeakening, 0.001f);
        settlement.WinBreach(3);
        Assert.AreEqual(0f, settlement.BreachWeakening);
    }

    [Test]
    public void Saves_RememberTheBlowAgainstTheBreach()
    {
        var settlement = new SettlementState();
        settlement.WeakenBreach(0.3f, 0.6f);
        var content = Resources.Load<ContentDatabase>("ContentDatabase");
        SaveData data = SaveMapper.ToSaveData(PlayerSnapshot.Capture(new ItemContainer(1, 1), null, null), null, "SafeHaven", null, DateTime.UtcNow, settlement: settlement);
        LoadedGame loaded = SaveMapper.FromSaveData(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)), content);
        Assert.AreEqual(0.3f, loaded.Settlement.BreachWeakening, 0.001f);
    }

    [Test]
    public void TheLayoutRules_MatchTheMapTheyDrawOn()
    {
        var rules = AssetDatabase.LoadAssetAtPath<RaidLayoutRules>(Layout);
        var map = AssetDatabase.LoadAssetAtPath<RaidMapDefinition>("Assets/_Project/Data/Raids/Maps/MistyWoods Map.asset");
        Assert.AreEqual(rules, Woods.LayoutRules);
        Assert.AreEqual(4, rules.Shapes.Count);
        Assert.GreaterOrEqual(rules.Moods.Count, 4);
        foreach (RaidMapMood mood in rules.Moods)
        {
            Assert.IsNotEmpty(mood.briefing, mood.name);
            if (mood.treeWeights.Count > 0)
            {
                Assert.AreEqual(map.Trees.Count, mood.treeWeights.Count, $"{mood.name} names a weight for every tree");
            }
        }
    }
}
