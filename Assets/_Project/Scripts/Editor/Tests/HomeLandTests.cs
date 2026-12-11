using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// The home land and its spirits (Docs/GameplaySystemsAnalysis_2026-12-10.md, the user's answer 25): a worked place's yield comes home
/// with its worker unless the player took it first (gap1-6); the first lookout stands on the first errand's way, at the Raven Stair
/// (gap1-1); the skill page names the land's place before the raids (gap1-2); the Nøkk teaches its air only after the Nøkken has been
/// met (gap4-3); Nøkken's Respect gives the air and bite speed (gap4-4); the offering's favour is once a Haven day, kept with the
/// player's own Haven and saved (gap4-8).
/// </summary>
public sealed class HomeLandTests
{
    private const string Place = "probe.worked_place";

    private static ItemDefinition AnItem(int skip = 0) =>
        AssetDatabase.FindAssets("t:ItemDefinition")
            .Select(guid => AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(item => item != null && !string.IsNullOrEmpty(item.Id) && item.TeachesSkill == null)
            .Skip(skip).First();

    private static HavenPlaceVerbs.Find Yield(string placeId, ItemDefinition item, int everyDays, HavenPlaceVerbs.Gate gate = HavenPlaceVerbs.Gate.Always) =>
        new HavenPlaceVerbs.Find { placeId = placeId, name = item.DisplayName, item = item, amount = 2, everyDays = everyDays, keepsSpans = 3, gate = gate };

    [Test]
    public void AWorkedPlacesYield_ComesHomeWithItsWorker_UnlessThePlayerTookItFirst()
    {
        GameSession.StartNewGame();
        var verbs = ScriptableObject.CreateInstance<HavenPlaceVerbs>();
        var keys = new List<string>();
        try
        {
            ItemDefinition charcoal = AnItem(), seed = AnItem(1);
            var place = new WorldAtlas.Place { id = Place, name = "The Probe Clamp" };
            HavenPlaceVerbs.Find yield = Yield(Place, charcoal, 2);
            HavenPlaceVerbs.Find second = Yield(Place, seed, 3);
            HavenPlaceVerbs.Find once = Yield(Place, seed, 0);
            HavenPlaceVerbs.Find elsewhere = Yield("probe.another_place", charcoal, 2);
            HavenPlaceVerbs.Find shut = Yield(Place, seed, 2, HavenPlaceVerbs.Gate.QuestDone);
            HavenPlaceVerbs.Find paid = Yield(Place, seed, 2);
            paid.name = "Paid for";
            paid.costItem = charcoal;
            verbs.Set(new List<HavenPlaceVerbs.Kind>(), new List<HavenPlaceVerbs.Find> { yield, second, once, elsewhere, shut, paid });
            Assert.IsTrue(PlaceFind.IsWorkedYield(yield, place) && PlaceFind.IsWorkedYield(second, place));
            Assert.IsFalse(PlaceFind.IsWorkedYield(once, place), "a find taken once is the player's to find, never a worker's to fetch");
            Assert.IsFalse(PlaceFind.IsWorkedYield(elsewhere, place) || PlaceFind.IsWorkedYield(paid, place));

            // Day 4: the clamp's yield (every 2 days) has built up three spans, the field's (every 3 days) two.
            GameSession.Home.RestoreDays(4);
            List<ItemAmount> brought = PlaceFind.TakeYieldsFor(verbs, place, null, keys);
            Assert.AreEqual(2, brought.Count, "both yields of the place, nothing of another place, a shut gate or a paid-for find");
            Assert.AreEqual(3 * yield.amount, brought.Single(b => b.Item == charcoal).Amount, "every span that built up comes home");
            Assert.AreEqual(2 * second.amount, brought.Single(b => b.Item == seed).Amount);
            Assert.AreEqual(5, keys.Count, "a key for each span carried");
            Assert.IsTrue(PlaceFind.IsTaken(place, yield) && PlaceFind.IsTaken(place, second), "gone from the place as they set off");
            Assert.IsFalse(keys.Any(GameSession.Progress.HasUsedStone),
                "not yet marked for good: a save on the way home, without the load in hand, leaves it waiting there rather than lost");
            Assert.IsFalse(PlaceFind.IsTaken(place, once), "the find taken once still lies there for the player");
            Assert.IsFalse(PlaceFind.IsTaken(new WorldAtlas.Place { id = elsewhere.placeId }, elsewhere), "another place's yield waits there");
            var again = new List<string>();
            CollectionAssert.IsEmpty(PlaceFind.TakeYieldsFor(verbs, place, null, again), "nothing twice in one span, while carried either");

            var carried = new List<string>(keys);
            Assert.IsTrue(PlaceFind.Brought(keys), "taken and brought in the same game");
            Assert.IsEmpty(keys);
            int marked = 0;
            foreach (string key in carried)
            {
                Assert.IsTrue(GameSession.Progress.HasUsedStone(key), $"{key}: in the chests, taken for good");
                marked++;
            }

            Assert.AreEqual(5, marked);
            Assert.IsTrue(PlaceFind.IsTaken(place, yield) && PlaceFind.IsTaken(place, second));

            // The next span: the player takes the clamp's first; the worker brings home only what is left.
            GameSession.Home.RestoreDays(6);
            Assert.IsTrue(GameSession.Progress.MarkStoneUsed(PlaceFind.KeyOf(place, yield, 6)), "the player's own taking");
            brought = PlaceFind.TakeYieldsFor(verbs, place, null, keys);
            int checkedItems = 0;
            foreach (ItemAmount one in brought)
            {
                Assert.AreNotSame(charcoal, one.Item, "what the player took first isn't brought again");
                checkedItems++;
            }

            Assert.AreEqual(1, checkedItems, "the field's yield of its new span");
        }
        finally
        {
            // Nothing left held as carried for the next test.
            PlaceFind.Brought(keys);
            Object.DestroyImmediate(verbs);
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void AYieldInHand_GoesToNoOtherGame_WhenOneComesInBeforeTheSceneCloses()
    {
        // A load's commit and a visit's TryPlay put another game in GameSession before the old Haven's scene closes: the yield a worker
        // still held then went into that game's stores (a friend's, on a visit) and its spans were marked in that game's progress (the
        // guest's travelling character, copied home), so the player's own Haven had neither the items nor the yield waiting.
        GameSession.StartNewGame();
        var verbs = ScriptableObject.CreateInstance<HavenPlaceVerbs>();
        var keys = new List<string>();
        try
        {
            ItemDefinition charcoal = AnItem(), logs = AnItem(1);
            var place = new WorldAtlas.Place { id = Place, name = "The Probe Clamp" };
            HavenPlaceVerbs.Find yield = Yield(Place, charcoal, 2);
            verbs.Set(new List<HavenPlaceVerbs.Kind>(), new List<HavenPlaceVerbs.Find> { yield });

            int checkedSpans = 0, ways = 0;
            // The old scene's worker meets the swap as the scene closes (OnDisable: LetYieldGo, then StopFelling's PutAway), or reaches the
            // chests in the frames before it closes (PutAway alone).
            foreach (bool sceneCloses in new[] { true, false })
            {
                GameSession.StartNewGame();
                GameSession.Home.RestoreDays(4);
                CharacterProgress left = GameSession.Progress;
                StashStorage leftStores = GameSession.Stash;
                List<ItemAmount> taken = PlaceFind.TakeYieldsFor(verbs, place, null, keys);
                Assert.AreEqual(3 * yield.amount, taken.Single().Amount, "the clamp's three spans in hand");
                var carried = new List<string>(keys);
                // Their hands as ResidentLife holds them: a ring's logs, and the yield on top.
                var load = new List<ItemAmount> { new ItemAmount(logs, 4) };
                load.AddRange(taken);
                var yieldPart = new List<ItemAmount>(taken);

                GameSession.StartNewGame();
                GameSession.Home.RestoreDays(4);
                CharacterProgress next = GameSession.Progress;
                Assert.AreNotSame(left, next);
                if (sceneCloses)
                {
                    ResidentLife.LetYieldGo(load, yieldPart, keys);
                    Assert.AreEqual(1, load.Count, "only the yield is let go");
                    Assert.AreSame(logs, load[0].Item);
                    Assert.AreEqual(4, load[0].Amount, "the ring's logs stay in hand");
                }

                bool yieldIn = ResidentLife.PutAway(load, yieldPart, keys, null);
                Assert.AreEqual(sceneCloses, yieldIn,
                    sceneCloses ? "nothing of the yield left to put away" : "the yield can't go in: its game is gone");
                Assert.AreEqual(0, GameSession.Stash.Items.Count(charcoal), "the yield isn't in the next game's stores");
                Assert.AreEqual(0, leftStores.Items.Count(charcoal), "nor in the stores left behind");
                Assert.IsFalse(PlaceFind.IsTaken(place, yield), "the next game's clamp isn't emptied by the last game's worker");
                CollectionAssert.IsEmpty(keys);
                foreach (string key in carried)
                {
                    Assert.IsFalse(next.HasUsedStone(key), $"{key}: not marked taken in the next game");
                    Assert.IsFalse(left.HasUsedStone(key), $"{key}: nor in the game left, whose save holds it waiting at the clamp");
                    checkedSpans++;
                }

                ways++;
            }

            Assert.AreEqual(2, ways);
            Assert.AreEqual(6, checkedSpans, "three spans each way");
        }
        finally
        {
            PlaceFind.Release(keys);
            Object.DestroyImmediate(verbs);
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void TheFirstLookout_StandsOnTheFirstErrandsWay()
    {
        WorldAtlas atlas = WorldAtlas.For(HavenVisit.HavenScene);
        HavenPlaceVerbs verbs = HavenPlaceVerbs.Current;
        // Where Cut Stone, the first hour's errand, sends the player.
        WorldAtlas.Place quarry = atlas.Places.FirstOrDefault(p => p.id == "haven.old_quarry.0");
        Assert.IsNotNull(quarry, "the Old Quarry");
        var lookouts = atlas.Places.Where(p => verbs.KindOf(p.kind) != null && verbs.KindOf(p.kind).lookout).ToList();
        Assert.Greater(lookouts.Count, 0);
        // Within the lookout's own sight (HavenLookout marks what lies within Lookout Sees of it), so a look from there marks the quarry.
        float nearest = lookouts.Min(p => Vector2.Distance(p.at, quarry.at));
        Assert.LessOrEqual(nearest, verbs.LookoutSees,
            "a lookout on the way to the Old Quarry (the Raven Stair) that marks it, so the first look comes in the first hour");

        // A lookout written by hand has something to stand on: a stage that always shows, with its dressing.
        int dressed = 0;
        foreach (WorldAtlas.Place lookout in atlas.Authored.Where(p => lookouts.Contains(p)))
        {
            HavenPlaceVerbs.PlaceScene scene = verbs.SceneOf(lookout.id);
            Assert.IsNotNull(scene, $"{lookout.name}: an authored place is dressed by its scene");
            Assert.IsTrue(scene.stages.Any(s => s != null && s.gate == HavenPlaceVerbs.Gate.Always && s.dressing != null),
                $"{lookout.name}: a cairn or stones to look out from, always there");
            dressed++;
        }

        Assert.Greater(dressed, 0, "the Raven Stair's lookout is a place written by hand");
    }

    [Test]
    public void TheSkillPage_NamesTheLandsPlaceFirst_ThenTheRaids()
    {
        GameSession.StartNewGame();
        try
        {
            WorldAtlas atlas = WorldAtlas.For(HavenVisit.HavenScene);
            HavenPlaceVerbs verbs = HavenPlaceVerbs.Current;
            CharacterProgress progress = GameSession.Progress;
            int checkedLore = 0;
            foreach (HavenPlaceVerbs.Find find in verbs.Finds.Where(f => f != null && f.item != null && f.item.IsSkillLore && f.everyDays == 0))
            {
                WorldAtlas.Place place = atlas.Places.First(p => p.id == find.placeId);
                string unseen = SkillSources.LoreLine(find.item, atlas, verbs, progress);
                StringAssert.DoesNotContain(place.name, unseen, "not named before it is seen");
                StringAssert.Contains(HavenPlaceVerbs.Compass(Vector2.zero, place.at), unseen, "only the way to it");
                Assert.Less(unseen.IndexOf("land", StringComparison.Ordinal), unseen.IndexOf("raids", StringComparison.Ordinal), "the land first");

                progress.Journal.NoteSeen(place.id);
                string seen = SkillSources.LoreLine(find.item, atlas, verbs, progress);
                Assert.GreaterOrEqual(seen.IndexOf(place.name, StringComparison.Ordinal), 0, $"{find.item.name}: named once seen from a lookout");
                Assert.Less(seen.IndexOf(place.name, StringComparison.Ordinal), seen.IndexOf("raids", StringComparison.Ordinal), "the place before the raids");
                StringAssert.Contains(find.item.DisplayName, seen);

                progress.MarkStoneUsed(PlaceFind.KeyOf(place, find, 0));
                string taken = SkillSources.LoreLine(find.item, atlas, verbs, progress);
                StringAssert.DoesNotContain(place.name, taken, "taken from the land: only the raids are left");
                StringAssert.Contains("raids", taken);
                checkedLore++;
            }

            Assert.GreaterOrEqual(checkedLore, 3, "the land's three ability finds");
        }
        finally
        {
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void TheNokksAir_IsTaughtOnlyAfterMeetingTheNokken()
    {
        FishingSettings settings = FishingSettings.Current;
        Assert.IsNotNull(settings.MetNokken, "the meeting is remembered");
        Assert.IsTrue(settings.NokkAirAfterMeeting, "the user's answer 25: the scare comes first");
        var quests = new QuestLog();
        Assert.IsFalse(SpiritBonds.MayTeachNokkAir(settings, quests), "a stranger to the Nøkken hears nothing at the water");
        quests.RestoreHappened(settings.MetNokken.Id);
        Assert.IsTrue(SpiritBonds.MayTeachNokkAir(settings, quests), "once it has had hold of them, it plays to them");

        FishingSettings old = Object.Instantiate(settings);
        try
        {
            var serialized = new SerializedObject(old);
            serialized.FindProperty("nokkAirAfterMeeting").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.IsTrue(SpiritBonds.MayTeachNokkAir(old, new QuestLog()), "switched off: the old way, anyone at night water");
        }
        finally
        {
            Object.DestroyImmediate(old);
        }
    }

    [Test]
    public void APerk_TeachesItsSpiritsGift_OnceAndForGood()
    {
        var respect = ScriptableObject.CreateInstance<PerkDefinition>();
        var plain = ScriptableObject.CreateInstance<PerkDefinition>();
        try
        {
            respect.SetSpiritGift(SpiritBonds.NokkGift);
            var home = new SettlementState();
            var gave = new List<PerkDefinition>();
            SpiritBonds.GiveFromPerks(new[] { plain, respect }, home, gave);
            Assert.IsTrue(home.HasSpiritGift(SpiritBonds.NokkGift), "held, the perk gives the air");
            CollectionAssert.AreEqual(new[] { respect }, gave, "told once, for the perk that gave it");
            gave.Clear();
            SpiritBonds.GiveFromPerks(new[] { respect }, home, gave);
            CollectionAssert.IsEmpty(gave, "nothing to tell a second time");
            SpiritBonds.GiveFromPerks(new PerkDefinition[0], home, gave);
            Assert.IsTrue(home.HasSpiritGift(SpiritBonds.NokkGift), "kept for good, as one learnt at the water");

            var strange = new SettlementState();
            plain.SetSpiritGift("not a gift");
            SpiritBonds.GiveFromPerks(new[] { plain }, strange, gave);
            CollectionAssert.IsEmpty(strange.SpiritGifts, "only the spirits' own gifts");
        }
        finally
        {
            Object.DestroyImmediate(respect);
            Object.DestroyImmediate(plain);
        }
    }

    [Test]
    public void NokkensRespect_GivesTheAirAndBiteSpeed_NotBlightResistance()
    {
        int checkedPerks = 0, givers = 0;
        PerkDefinition respect = null;
        foreach (ProficiencyDefinition skill in LevelingSettings.Current.Skills.Where(s => s != null))
        {
            foreach (PerkDefinition perk in skill.Milestones.SelectMany(m => new[] { m.first, m.second }).Where(p => p != null))
            {
                checkedPerks++;
                if (string.IsNullOrEmpty(perk.GrantsSpiritGift))
                {
                    continue;
                }

                Assert.IsTrue(SpiritBonds.IsGift(perk.GrantsSpiritGift), $"{perk.name}: \"{perk.GrantsSpiritGift}\" is no spirit's gift");
                givers++;
                if (perk.GrantsSpiritGift == SpiritBonds.NokkGift)
                {
                    Assert.AreEqual("fishing", skill.Id, $"{perk.name}: the water spirit's gift is a fisher's");
                    respect = perk;
                }
            }
        }

        Assert.Greater(checkedPerks, 0);
        Assert.Greater(givers, 0, "a perk gives a spirit's gift");
        Assert.IsNotNull(respect, "Nøkken's Respect grants the Nøkk's air (Data/Proficiencies/Perks/NokkensRespect.asset › Grants Spirit Gift)");
        Assert.IsTrue(respect.Bonuses.Any(b => b.stat == StatType.BiteSpeed && b.value > 0f), "something a fisher feels: bites come sooner");
        Assert.IsFalse(respect.Bonuses.Any(b => b.stat == StatType.HolyResistance), "the Nøkken's grip is no blight");
    }

    [Test]
    public void BiteSpeed_BringsTheBiteSooner_AsAWorkStat()
    {
        float plain = PlayerFishing.BiteSooner(1f, 1f, 1f, 0f);
        Assert.AreEqual(1.25f, PlayerFishing.BiteSooner(1f, 1f, 1f, 0.25f) / plain, 0.001f, "a quarter sooner");
        Assert.AreEqual(1.5f * 2f * 1.25f, PlayerFishing.BiteSooner(1f, 1.5f, 2f, 0.25f), 0.001f, "on top of the air and Quick Bite");
        Assert.IsTrue(BoonFamily.IsWork(StatType.BiteSpeed), "a fisher's boon, in no fighting family");
        Assert.AreNotEqual(StatType.BiteSpeed.ToString(), StatNames.Of(StatType.BiteSpeed), "a name to show");
    }

    [Test]
    public void TheOffering_IsOnceAHavenDay_KeptWithTheOwnHaven_AndSaved()
    {
        var home = new SettlementState();
        Assert.IsFalse(home.HasOfferedOn(home.DaysPassed), "a new Haven has given nothing, even on day 0");
        home.RestoreDays(3);
        home.NoteOffering(home.DaysPassed);
        Assert.IsTrue(home.HasOfferedOn(home.DaysPassed), "once a day, at any stone");

        SaveData data = SaveMapper.ToSaveData(null, null, HavenVisit.HavenScene, null, DateTime.UtcNow, settlement: home);
        LoadedGame loaded = SaveMapper.FromSaveData(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)),
            Resources.Load<ContentDatabase>(ContentDatabase.ResourceName));
        Assert.IsTrue(loaded.Settlement.HasOfferedOn(loaded.Settlement.DaysPassed), "a homecoming (the Haven loaded again) doesn't make it fresh");
        loaded.Settlement.PassDay();
        Assert.IsFalse(loaded.Settlement.HasOfferedOn(loaded.Settlement.DaysPassed), "the next Haven day it may be given again");

        SettlementSaveData older = JsonUtility.FromJson<SettlementSaveData>("{}");
        Assert.AreEqual(-1, older.offeringDay, "a save from before keeps no offering");
        var fromOlder = new SettlementState();
        fromOlder.RestoreOffering(older.offeringDay);
        Assert.IsFalse(fromOlder.HasOfferedOn(fromOlder.DaysPassed), "and may give one on its day 0");
    }
}
