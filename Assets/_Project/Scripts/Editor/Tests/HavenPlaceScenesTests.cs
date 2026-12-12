using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Docs/HavenWorldStory_2026-11-26.md steps 3-4: the places' scenes (HavenPlaceVerbs › Scenes, HavenPlaceScenes) and the first walk
/// out (Smoke in the Grey Pines): the errand leads to a place, the thing to use there shows only on the errand, the place changes once
/// it is done, and a work site's yield comes back every few days without ever being there twice in one span.
/// </summary>
public sealed class HavenPlaceScenesTests
{
    private static HavenPlaceVerbs Verbs => AssetDatabase.LoadAssetAtPath<HavenPlaceVerbs>("Assets/_Project/Resources/HavenPlaceVerbs.asset");
    private static WorldAtlas Atlas => AssetDatabase.LoadAssetAtPath<WorldAtlas>("Assets/_Project/Resources/Atlases/SafeHaven.asset");

    [Test]
    public void TheFirstWalkOut_RelightsTheClamp_OnTheWayHomeFromTheQuarry()
    {
        var quest = AssetDatabase.LoadAssetAtPath<QuestDefinition>("Assets/_Project/Data/Quests/SmokeInTheGreyPines.asset");
        Assert.IsNotNull(quest);
        Assert.That(quest.Prerequisites.Select(p => p.name), Does.Contain("CutStone"), "it follows the first walk out, to the Old Quarry");
        Assert.IsFalse(quest.HeldForHomecoming, "it carries on the walk, not held for another homecoming");

        QuestObjective reach = quest.Objectives.First(o => o.Type == ObjectiveType.ReachPlace);
        QuestObjective use = quest.Objectives.First(o => o.Type == ObjectiveType.UseObject);
        HavenPlaceVerbs verbs = Verbs;
        string placeId = verbs.Targets.First(t => t.target == reach.Target).placeId;
        WorldAtlas.Place place = Atlas.Places.First(p => p.id == placeId);
        Assert.AreEqual("The Grey Pines", Atlas.RegionAt(new Vector3(place.at.x, 0f, place.at.y)).name, "the clamp burns in the Grey Pines");

        HavenPlaceVerbs.Find clamp = verbs.Finds.Single(f => f.questTarget == use.Target);
        Assert.AreEqual(placeId, clamp.placeId, "what is lit stands where the errand leads");
        Assert.AreEqual(HavenPlaceVerbs.Gate.QuestStarted, clamp.gate, "only there on the errand: before it, a cold clamp nobody asked for");
        Assert.AreEqual(quest, clamp.quest);

        HavenPlaceVerbs.PlaceScene scene = verbs.SceneOf(placeId);
        Assert.IsTrue(scene.stages.Any(s => s.gate == HavenPlaceVerbs.Gate.QuestDone && s.quest == quest && s.smokeRise > 10f),
            "once lit it smokes high enough to be seen from the meadows");
        Assert.IsTrue(verbs.Finds.Any(f => f.placeId == placeId && f.gate == HavenPlaceVerbs.Gate.QuestDone && f.quest == quest && f.everyDays > 0),
            "a work site: its charcoal comes back");
        Assert.IsNotNull(verbs.Smoke, "the smoke has something to be drawn with");
    }

    // "They'll do for the altar" was said of Fine Stone Blocks, which the altar doesn't take (2026-12-12).
    [Test]
    public void TheMasonsStone_IsWhatTheAltarTakes()
    {
        QuestDefinition cutStone = AssetDatabase.LoadAssetAtPath<QuestDefinition>("Assets/_Project/Data/Quests/CutStone.asset");
        BuildingDefinition altar = AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Project/Data/Buildings/PurificationAltar.asset");
        HavenPlaceVerbs.Find stack = HavenPlaceVerbs.Current.Finds.FirstOrDefault(find => find.questTarget != null
            && cutStone.Objectives.Any(step => step.Type == ObjectiveType.UseObject && step.Target == find.questTarget));
        Assert.IsNotNull(stack, "the quest's stack lies somewhere");
        ItemAmount cost = altar.ConstructionItems.FirstOrDefault(amount => amount.Item == stack.item);
        Assert.IsNotNull(cost.Item, $"the altar doesn't take {stack.item.DisplayName}");
        Assert.GreaterOrEqual(stack.amount, cost.Amount, "enough for the whole altar");
    }

    [Test]
    public void AFindWhoseItemChanged_StaysTaken_InASaveThatTookTheOldOne()
    {
        var place = new WorldAtlas.Place { id = "test.place" };
        var now = ScriptableObject.CreateInstance<ItemDefinition>();
        var before = ScriptableObject.CreateInstance<ItemDefinition>();
        now.name = "Now";
        before.name = "Before";
        try
        {
            var find = new HavenPlaceVerbs.Find { placeId = place.id, item = now, formerItem = before };
            string old = PlaceFind.TakenKey(place.id, before.Id);
            Assert.AreEqual(1, PlaceFind.Waiting(place, find, 0, key => false));
            Assert.AreEqual(0, PlaceFind.Waiting(place, find, 0, key => key == old), "taken before the item changed: not there again");
            Assert.AreEqual(0, PlaceFind.Waiting(place, find, 0, key => key == PlaceFind.KeyOf(place, find, 0)));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(now);
            UnityEngine.Object.DestroyImmediate(before);
        }
    }

    [Test]
    public void AYield_IsOncePerSpan_AndComesBack()
    {
        var place = new WorldAtlas.Place { id = "test.place" };
        var item = ScriptableObject.CreateInstance<ItemDefinition>();
        try
        {
            var yield = new HavenPlaceVerbs.Find { placeId = place.id, item = item, everyDays = 2 };
            Assert.AreEqual(PlaceFind.KeyOf(place, yield, 4), PlaceFind.KeyOf(place, yield, 5), "taken on day 4, not there again on day 5");
            Assert.AreNotEqual(PlaceFind.KeyOf(place, yield, 5), PlaceFind.KeyOf(place, yield, 6), "there again two days on");

            var once = new HavenPlaceVerbs.Find { placeId = place.id, item = item };
            Assert.AreEqual(PlaceFind.KeyOf(place, once, 0), PlaceFind.KeyOf(place, once, 40), "a find for good is never there again");
            Assert.AreEqual(PlaceFind.TakenKey(place.id, item.Id), PlaceFind.KeyOf(place, once, 3), "old saves' finds stay taken");
        }
        finally
        {
            Object.DestroyImmediate(item);
        }
    }

    [Test]
    public void EveryScene_IsAtAPlace_AndEveryStageHasSomethingToShow()
    {
        HavenPlaceVerbs verbs = Verbs;
        var ids = Atlas.Places.Select(p => p.id).ToHashSet();
        foreach (HavenPlaceVerbs.PlaceScene scene in verbs.Scenes)
        {
            Assert.IsTrue(ids.Contains(scene.placeId), $"{scene.placeId}: no such place");
            foreach (HavenPlaceVerbs.Stage stage in scene.stages)
            {
                Assert.IsTrue(stage.dressing != null || stage.thoughts.Length > 0 || stage.smokeRise > 0f || stage.clearsMist > 0f,
                    $"{scene.placeId} {stage.note}: shows nothing");
                if (stage.gate == HavenPlaceVerbs.Gate.QuestStarted || stage.gate == HavenPlaceVerbs.Gate.QuestDone)
                {
                    Assert.IsNotNull(stage.quest, $"{scene.placeId} {stage.note}: waits on no quest, so it never shows");
                }
            }
        }

        foreach (HavenPlaceVerbs.Find find in verbs.Finds)
        {
            Assert.IsTrue(ids.Contains(find.placeId), $"{find.name}: no such place {find.placeId}");
            if (find.gate == HavenPlaceVerbs.Gate.QuestStarted || find.gate == HavenPlaceVerbs.Gate.QuestDone)
            {
                Assert.IsNotNull(find.quest, $"{find.name}: waits on no quest, so it never shows");
            }
        }
    }

    [Test]
    public void EveryPlaceWrittenByHand_IsDressed_AndItsClearingHoldsItsScene()
    {
        HavenPlaceVerbs verbs = Verbs;
        Assert.GreaterOrEqual(Atlas.Authored.Count, 5, "step 4: new places in the map's empty wedges");
        foreach (WorldAtlas.Place place in Atlas.Authored)
        {
            HavenPlaceVerbs.PlaceScene scene = verbs.SceneOf(place.id);
            Assert.IsNotNull(scene, $"{place.name}: a scene");
            HavenPlaceVerbs.Stage always = scene.stages.FirstOrDefault(s => s.gate == HavenPlaceVerbs.Gate.Always && s.dressing != null);
            Assert.IsNotNull(always, $"{place.name}: dressed from the start");
            Assert.IsNotNull(verbs.KindOf(place.kind), $"{place.name}: its kind ({place.kind}) has thoughts");
            Assert.Greater(place.clearing, 0f, $"{place.name}: open ground kept round it");
            float reach = 0f;
            foreach (Transform prop in always.dressing.transform)
            {
                if (prop.GetComponentInChildren<Collider>(true) != null)
                {
                    reach = Mathf.Max(reach, new Vector2(prop.localPosition.x, prop.localPosition.z).magnitude);
                }
            }

            Assert.LessOrEqual(reach, place.clearing + 3f, $"{place.name}: a solid prop stands {reach:0} m out, where trees still grow");
        }
    }

    [TestCase("WhereThePactStonesWereCut", "RavenwoodRemembered", "Ravenwood", "TheColdStones", true)]
    [TestCase("AshesInTheHollowPines", "TheHollowPinesRemembered", "The Hollow Pines", "TheColdStones", true)]
    [TestCase("NetsAtTheFishersRest", "StillwaterRemembered", "Stillwater", "TheColdStones", true)]
    [TestCase("TheHealersSpring", "AlderMereRemembered", "Alder Mere", "TheColdStones", true)]
    [TestCase("WhereThePactWasSworn", "EastwoodRemembered", "Eastwood", "TheRoadNorth", false)]
    [TestCase("TheWatchThatFled", "WolfwoodRemembered", "The Wolfwood", "TheRoadNorth", false)]
    [TestCase("MarksForTheWay", "WestwoodRemembered", "Westwood", "TheRoadNorth", false)]
    [TestCase("AWayAcrossTheFen", "TheDrowningFenRemembered", "The Drowning Fen", "TheRoadNorth", false)]
    [TestCase("TheFarewellStones", "GreyfellRemembered", "Greyfell", "WhatSigridKnows", false)]
    public void ARegionsArc_LeadsFromSomeoneHome_ToTheirRegion_RememberedAtItsStone(string first, string last, string region, string opens, bool worked)
    {
        var hook = AssetDatabase.LoadAssetAtPath<QuestDefinition>($"Assets/_Project/Data/Quests/{first}.asset");
        var end = AssetDatabase.LoadAssetAtPath<QuestDefinition>($"Assets/_Project/Data/Quests/{last}.asset");
        // Someone home tells of the place in their own voice: a side quest of theirs, taken in talk (the quest review: they were mute),
        // and the end is handed back to them, the payoff said at home.
        ResidentDefinition teller = AssetDatabase.FindAssets("t:ResidentDefinition").Select(g => AssetDatabase.LoadAssetAtPath<ResidentDefinition>(AssetDatabase.GUIDToAssetPath(g)))
            .SingleOrDefault(r => r.SideQuests.Any(o => o != null && o.Quest == hook));
        Assert.IsNotNull(teller, $"{first}: no one home offers it");
        QuestOffer offer = teller.SideQuests.First(o => o.Quest == hook);
        Assert.AreEqual(QuestStart.ByQuestGiver, hook.Start, "taken from them in talk");
        Assert.IsFalse(string.IsNullOrWhiteSpace(offer.Text) || string.IsNullOrWhiteSpace(offer.AskText), "the hook in their voice, and the question that asks for it");
        QuestOffer back = teller.SideQuests.FirstOrDefault(o => o.Quest == end);
        Assert.IsTrue(end.TurnInToGiver && back != null && !string.IsNullOrWhiteSpace(back.ThanksText), $"{last}: handed back to {teller.name}, who says something");
        Assert.That(hook.Prerequisites.Select(p => p.name), Does.Contain(opens), $"{region}'s ring opens with {opens}");

        // Walk the chain from the hook to the end: each quest follows the last, and every place and thing it asks for is there.
        HavenPlaceVerbs verbs = Verbs;
        var quests = AssetDatabase.FindAssets("t:QuestDefinition", new[] { "Assets/_Project/Data/Quests" })
            .Select(g => AssetDatabase.LoadAssetAtPath<QuestDefinition>(AssetDatabase.GUIDToAssetPath(g))).ToList();
        QuestDefinition at = hook;
        for (int guard = 0; at != end && guard < 8; guard++)
        {
            QuestDefinition next = quests.Single(q => q.Prerequisites.Contains(at) && q.Chain == hook.Chain);
            Assert.IsFalse(next.HeldForHomecoming, $"{next.name}: carries on from {at.name}, not held for another homecoming");
            at = next;
        }

        Assert.AreEqual(end, at, $"{first} leads to {last}");
        QuestTargetDefinition stone = HavenRegionSettings.Current.LookOf(region).stoneTarget;
        Assert.AreEqual(stone, end.Objectives.Last().Target, $"{last} ends with {region}'s stone lit");
        Assert.IsNotNull(end.RewardWorkFor, "the one who told of it grows in their work");

        foreach (QuestDefinition quest in quests.Where(q => q.Chain == hook.Chain && (q == hook || q.Prerequisites.Any(p => p.Chain == hook.Chain))))
        {
            foreach (QuestObjective step in quest.Objectives)
            {
                if (step.Type == ObjectiveType.ReachPlace)
                {
                    Assert.IsTrue(verbs.Targets.Any(t => t.target == step.Target), $"{quest.name}: no place counts as reaching {step.Target?.name}");
                }
                else if (step.Type == ObjectiveType.UseObject && step.Target != null && step.Target != stone)
                {
                    HavenPlaceVerbs.Find thing = verbs.Finds.SingleOrDefault(f => f.questTarget == step.Target);
                    Assert.IsNotNull(thing, $"{quest.name}: nothing to use for {step.Target?.name}");
                    Assert.AreEqual(quest, thing.quest, $"{thing.name}: there on {quest.name}'s errand");
                }
            }
        }

        Assert.IsTrue(verbs.Scenes.Any(s => s.stages.Any(st => st.quest == end && st.gate == HavenPlaceVerbs.Gate.QuestDone)), "remembered, the place shows it");
        if (worked)
        {
            Assert.IsTrue(verbs.Finds.Any(f => f.quest == end && f.everyDays > 0), "the near ring's places are worked and give back every few days");
        }
    }

    [Test]
    public void TheOldGrey_KeepsItsDen_UntilItIsBroughtDown()
    {
        var quest = AssetDatabase.LoadAssetAtPath<QuestDefinition>("Assets/_Project/Data/Quests/TheOldGrey.asset");
        MonsterDefinition grey = quest.Objectives.Single(o => o.Type == ObjectiveType.KillMonster).Monster;
        var wolf = AssetDatabase.LoadAssetAtPath<MonsterDefinition>("Assets/_Project/Data/Monsters/ForestBittenWolf.asset");
        Assert.AreNotEqual(wolf, grey, "the Old Grey, not any wolf of the pack");
        Assert.AreEqual(grey, grey.Prefab.GetComponentInChildren<MonsterAI>(true).Definition, "its body is its own: a kill counts as the Old Grey");
        Assert.Greater(grey.Prefab.transform.localScale.x, 1.2f, "bigger than the pack");

        HavenPlaceVerbs.PlaceScene den = Verbs.SceneOf("haven.wolf_den.0");
        HavenPlaceVerbs.Stage keeps = den.stages.Single(s => s.creature != null);
        Assert.AreEqual(grey.Prefab, keeps.creature);
        Assert.AreEqual(HavenPlaceVerbs.Gate.QuestStarted, keeps.gate);
        Assert.AreEqual(quest, keeps.quest);
        Assert.IsTrue(den.stages.Any(s => s.gate == HavenPlaceVerbs.Gate.QuestDone && s.quest == quest && s.hidesEarlier), "once it is down, it doesn't come back");
    }

    [Test]
    public void TheLastMemory_IsAtTheTarnByNight_AndEndsWithHightarnRemembered()
    {
        var first = AssetDatabase.LoadAssetAtPath<QuestDefinition>("Assets/_Project/Data/Quests/TheLastMemory.asset");
        var end = AssetDatabase.LoadAssetAtPath<QuestDefinition>("Assets/_Project/Data/Quests/HightarnRemembered.asset");
        Assert.That(first.Prerequisites.Select(p => p.name), Is.SupersetOf(new[] { "WhatSigridKnows", "TheRoomBeneathTheRoad" }), "Act II's end");
        HavenPlaceVerbs.Find memory = Verbs.Finds.Single(f => f.quest == first && f.questTarget != null);
        Assert.AreEqual(HavenPlaceVerbs.When.Night, memory.when, "the tarn shows it only at night");
        Assert.AreEqual(HavenRegionSettings.Current.LookOf("Hightarn").stoneTarget, end.Objectives.Last().Target);
        Assert.IsTrue(HavenRegionSettings.Current.Openings.Any(o => o.ring == 3 && o.residentHome != null), "Hightarn opens with the last one home");
    }

    [Test]
    public void TheLitStones_LeadToOneAnother_OnlyOnceWestwoodIsRemembered()
    {
        var regions = AssetDatabase.LoadAssetAtPath<HavenRegionSettings>("Assets/_Project/Resources/HavenRegionSettings.asset");
        var after = new SerializedObject(regions).FindProperty("stoneTravelAfter").objectReferenceValue as QuestDefinition;
        Assert.AreEqual("WestwoodRemembered", after != null ? after.name : null, "the cairn-builders' ways");
        GameSession.StartNewGame();
        Assert.IsFalse(regions.StoneTravelOpen, "not before");
    }

    [Test]
    public void ThePlanksForTheFen_AreUsedUp()
    {
        HavenPlaceVerbs.Find planks = Verbs.Finds.Single(f => f.placeId == "haven.authored.sunken_causeway" && f.costItem != null);
        Assert.AreEqual("HardwoodPlank", planks.costItem.name);
        Assert.GreaterOrEqual(planks.costAmount, 4, "a causeway's worth of boards");
        Assert.IsNull(planks.item, "nothing taken: it is laid");
    }

    [Test]
    public void AGate_WithNoQuest_NeverOpens_AndAlwaysDoes()
    {
        Assert.IsTrue(HavenPlaceVerbs.Passes(HavenPlaceVerbs.Gate.Always, null, "The Grey Pines"));
        Assert.IsFalse(HavenPlaceVerbs.Passes(HavenPlaceVerbs.Gate.QuestStarted, null, "The Grey Pines"));
        Assert.IsFalse(HavenPlaceVerbs.Passes(HavenPlaceVerbs.Gate.QuestDone, null, "The Grey Pines"));
    }
}
