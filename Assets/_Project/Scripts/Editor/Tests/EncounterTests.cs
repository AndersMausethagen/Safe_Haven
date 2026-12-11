using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Boss encounters (Docs/BossEncounterResearch_2026-11-17.md, option C, with the user's decisions): a rematch waits an in-game day
/// after a kill (and never longer; game hours since 2026-12-10, an older save's real hours carried over), the first fight is at the encounter's own tier, every encounter has its boss and that tier, the ways
/// home an arena holds shut or closes behave, the launcher refuses a rematch too soon, and what a character has done in encounters
/// survives a save. Co-op: the arena and When Boss know the boss by its definition, so a friend's copy of the host's stands in for
/// the one placed (removed on a friend's game).
/// </summary>
public sealed class EncounterTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

    private readonly List<Object> created = new List<Object>();

    [SetUp]
    public void SetUp() => GameSession.StartNewGame();

    [TearDown]
    public void TearDown()
    {
        foreach (Object made in created)
        {
            if (made != null)
            {
                Object.DestroyImmediate(made);
            }
        }

        created.Clear();
        GameSession.StartNewGame();
    }

    private BossEncounterDefinition Encounter(float rematchHours = 24f, int firstTier = 2)
    {
        var encounter = ScriptableObject.CreateInstance<BossEncounterDefinition>();
        created.Add(encounter);
        var so = new SerializedObject(encounter);
        so.FindProperty("rematchHours").floatValue = rematchHours;
        so.FindProperty("firstTier").intValue = firstTier;
        so.ApplyModifiedPropertiesWithoutUndo();
        return encounter;
    }

    private RaidDefinition Raid(BossEncounterDefinition encounter, params int[] tiers)
    {
        var raid = ScriptableObject.CreateInstance<RaidDefinition>();
        created.Add(raid);
        var so = new SerializedObject(raid);
        so.FindProperty("id").stringValue = "test_encounter";
        so.FindProperty("encounter").objectReferenceValue = encounter;
        SerializedProperty list = so.FindProperty("difficulties");
        list.ClearArray();
        foreach (int tier in tiers)
        {
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).FindPropertyRelative("tier").intValue = tier;
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        return raid;
    }

    // The user, 2026-12-10: the rematch waits 24 GAME hours (the day's clock), not real ones.
    [Test]
    public void ARematch_WaitsAnInGameDayAfterAKill_AndNotBeforeAnyKill()
    {
        BossEncounterDefinition encounter = Encounter();
        Assert.AreEqual(0f, encounter.RematchHoursLeft(null), "a boss never brought down can be fought");
        Assert.AreEqual(24f, encounter.RematchHoursLeft(0f), 1e-4f);
        Assert.AreEqual(6f, encounter.RematchHoursLeft(18f), 1e-4f);
        Assert.AreEqual(0f, encounter.RematchHoursLeft(24f));
        Assert.AreEqual(0f, encounter.RematchHoursLeft(72f));
        Assert.AreEqual(0f, Encounter(0f).RematchHoursLeft(0f), "Rematch Hours 0: at once");
    }

    [Test]
    public void AWait_IsSaidInWholeInGameHours_RoundedUp()
    {
        Assert.AreEqual("22 in-game hours", BossEncounterDefinition.DescribeHours(22f));
        Assert.AreEqual("19 in-game hours", BossEncounterDefinition.DescribeHours(18.3f));
        Assert.AreEqual("1 in-game hour", BossEncounterDefinition.DescribeHours(1f));
        Assert.AreEqual("less than an in-game hour", BossEncounterDefinition.DescribeHours(0.4f));
    }

    [Test]
    public void TheWait_CountsInGameHours_OnTheDaysOwnClock()
    {
        // The clock all time away is counted on (DayNightCycle: game time, still while paused), at the day's pace: twice the seconds,
        // twice the hours; and nothing from a stamp of another run (loaded from disk), as the day itself counts.
        double now = DayNightCycle.AwayStamp;
        float minute = DayNightCycle.HoursAwaySince(DayNightCycle.Run, now - 60.0);
        Assert.Greater(minute, 0f, "a minute of play passes in-game time");
        Assert.AreEqual(2f * minute, DayNightCycle.HoursAwaySince(DayNightCycle.Run, now - 120.0), 1e-4f);
        Assert.AreEqual(0f, DayNightCycle.HoursAwaySince(new string('0', 32), now - 60.0));

        // A kill just made has had no in-game hours yet: its rematch waits the whole of them.
        var progress = new CharacterProgress();
        progress.RecordKill("brukams_bridge", DateTime.UtcNow);
        Assert.AreEqual(0f, progress.HoursSinceKill("brukams_bridge").Value, 0.05f);
        Assert.AreEqual(24f, Encounter().RematchHoursLeft(progress.HoursSinceKill("brukams_bridge")), 0.05f);
    }

    [Test]
    public void TheFirstFight_IsAtTheEncountersTier_RematchesAtTheChosenOne()
    {
        BossEncounterDefinition encounter = Encounter(firstTier: 2);
        RaidDefinition raid = Raid(encounter, 2, 3, 4);
        RaidDifficulty chosen = raid.Difficulties[2];
        Assert.AreEqual(2, encounter.DifficultyFor(raid, false, chosen).tier, "the first fight is at its own tier");
        Assert.AreEqual(4, encounter.DifficultyFor(raid, true, chosen).tier, "a rematch is at the tier chosen");
        Assert.IsTrue(raid.IsEncounter);
    }

    [Test]
    public void TheLauncher_RefusesARematchTooSoon_AndAllowsItAnInGameDayLater()
    {
        RaidDefinition raid = Raid(Encounter(), 2);
        var progress = new CharacterProgress();
        Assert.IsNull(RaidLauncher.CheckRematch(raid, progress), "never fought: open");
        progress.RestoreEncounters(null, new[] { (raid.Id, DateTime.UtcNow, 2f) });
        StringAssert.Contains("22 in-game hours", RaidLauncher.CheckRematch(raid, progress));
        progress.RestoreEncounters(null, new[] { (raid.Id, DateTime.UtcNow, 24.01f) });
        Assert.IsNull(RaidLauncher.CheckRematch(raid, progress));

        // Real time no longer counts: a kill a real week ago with two in-game hours since still waits, the other way round it doesn't.
        progress.RestoreEncounters(null, new[] { (raid.Id, DateTime.UtcNow.AddDays(-7), 2f) });
        StringAssert.Contains("22 in-game hours", RaidLauncher.CheckRematch(raid, progress), "a real week, two in-game hours: still waiting");
        progress.RestoreEncounters(null, new[] { (raid.Id, DateTime.UtcNow, 30f) });
        Assert.IsNull(RaidLauncher.CheckRematch(raid, progress), "a real moment, thirty in-game hours: open");

        // The launch asks this character's own (GameSession.Progress).
        GameSession.Progress.RecordKill(raid.Id, DateTime.UtcNow);
        StringAssert.Contains("24 in-game hours", RaidLauncher.CheckRematch(raid, GameSession.Progress), "a kill just now waits the whole day");
    }

    [Test]
    public void AnArena_HoldsItsWayHomeShut_UntilReleased_AndClosesTheArrivalStoneForGood()
    {
        var wayHome = new GameObject("Way Home", typeof(Interactable), typeof(ExtractionPoint)).GetComponent<ExtractionPoint>();
        var arrival = new GameObject("Arrival Stone", typeof(Interactable), typeof(ExtractionPoint)).GetComponent<ExtractionPoint>();
        created.Add(wayHome.gameObject);
        created.Add(arrival.gameObject);
        Assert.IsTrue(wayHome.IsOpen, "outside a held raid a way home is open");

        wayHome.HoldShut("The way home opens when the Brukam falls.");
        Assert.AreEqual(ExtractionStatus.NotYetOpen, wayHome.Status);
        Assert.AreEqual(-1f, wayHome.SecondsUntilChange, "held shut: no time to it");
        Assert.IsFalse(wayHome.CanInteract(null, out string reason));
        Assert.AreEqual("The way home opens when the Brukam falls.", reason);
        wayHome.Release();
        Assert.IsTrue(wayHome.IsOpen);

        arrival.Close();
        Assert.AreEqual(ExtractionStatus.Closed, arrival.Status);
        arrival.Release();
        Assert.AreEqual(ExtractionStatus.Closed, arrival.Status, "closed stays closed");
    }

    [Test]
    public void GatesReachedAndKills_SurviveASave()
    {
        var progress = new CharacterProgress();
        var kill = new DateTime(2026, 11, 17, 9, 30, 0, DateTimeKind.Utc);
        Assert.IsTrue(progress.MarkGateReached("brukams_bridge"));
        Assert.IsFalse(progress.MarkGateReached("brukams_bridge"), "only the first time is new");
        progress.RestoreEncounters(new List<string>(progress.EncounterGates), new[] { ("brukams_bridge", kill, 7.5f) });

        CharacterProgress loaded = SaveMapper.FromSaveData(RoundTrip(progress), Resources.Load<ContentDatabase>(ContentDatabase.ResourceName)).Progress;

        Assert.IsTrue(loaded.HasReachedGate("brukams_bridge"));
        Assert.IsFalse(loaded.HasReachedGate("the_heartroot"));
        Assert.AreEqual(kill, loaded.LastKill("brukams_bridge"));
        Assert.AreEqual(DateTimeKind.Utc, loaded.LastKill("brukams_bridge").Value.Kind);
        Assert.AreEqual(7.5f, loaded.HoursSinceKill("brukams_bridge").Value, 0.05f, "the in-game hours since, which the rematch waits on");
        Assert.IsNull(loaded.LastKill("the_heartroot"));
        Assert.IsNull(loaded.HoursSinceKill("the_heartroot"));
        Assert.AreEqual(1, loaded.BossesBeaten);
    }

    private static SaveData RoundTrip(CharacterProgress progress)
    {
        SaveData data = SaveMapper.ToSaveData(null, new StashStorage(), "SafeHaven", null, DateTime.UtcNow, null, new QuestLog(), new SettlementState(), null, progress);
        return JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
    }

    [Test]
    public void LoadingAGame_CountsTheKillsHoursOnInItsOwnWorld()
    {
        // A loaded game has a world of its own, so DayNightCycle.Run is new: a kill still stamped with the run it was read in would never
        // count on, and its rematch would wait for ever (as the fall's grace: GameSession.LoadGame begins both again).
        var progress = new CharacterProgress();
        progress.RestoreEncounters(null, new[] { ("brukams_bridge", DateTime.UtcNow, 5f) });
        LoadedGame game = SaveMapper.FromSaveData(RoundTrip(progress), Resources.Load<ContentDatabase>(ContentDatabase.ResourceName));
        GameSession.LoadGame(game);

        var kills = (System.Collections.IDictionary)typeof(CharacterProgress).GetField("encounterKills", Private).GetValue(GameSession.Progress);
        int counted = 0;
        foreach (object kill in kills.Values)
        {
            Assert.AreEqual(DayNightCycle.Run, kill.GetType().GetField("Run").GetValue(kill), "counted on in the loaded game's own run");
            counted++;
        }

        Assert.AreEqual(1, counted);
        Assert.AreEqual(5f, GameSession.Progress.HoursSinceKill("brukams_bridge").Value, 0.05f, "with the hours it had");
    }

    [Test]
    public void AnEncounter_IsLockedUntilItsStoryOpensIt_AndAnExpeditionIsNotAnEncounter()
    {
        BossEncounterDefinition encounter = Encounter();
        RaidDefinition raid = Raid(encounter, 2);
        Assert.IsFalse(raid.IsLocked, "no quest named: open with the raid");

        QuestDefinition quest = AssetDatabase.LoadAssetAtPath<QuestDefinition>(FirstQuestPath());
        var so = new SerializedObject(encounter);
        so.FindProperty("opensWhen.quest").objectReferenceValue = quest;
        so.FindProperty("opensWhen.requirement").enumValueIndex = (int)QuestGate.Requirement.Started;
        so.ApplyModifiedPropertiesWithoutUndo();
        Assert.AreEqual(GameSession.Quests.StatusOf(quest) == QuestStatus.NotStarted, raid.IsLocked, "locked until its quest has begun");

        RaidDefinition woods = AssetDatabase.LoadAssetAtPath<RaidDefinition>("Assets/_Project/Data/Raids/MistyWoods.asset");
        Assert.IsFalse(woods.IsEncounter);
    }

    [Test]
    public void ThePlanner_HidesAnEncounterUntilItsStoryOpensIt_AndOffersNoSparks()
    {
        BossEncounterDefinition encounter = Encounter();
        RaidDefinition raid = Raid(encounter, 2);
        RaidDefinition woods = AssetDatabase.LoadAssetAtPath<RaidDefinition>("Assets/_Project/Data/Raids/MistyWoods.asset");
        Assert.AreEqual(2, RaidPlan.Shown(new[] { woods, raid }).Count, "open: shown");

        QuestDefinition quest = AssetDatabase.LoadAssetAtPath<QuestDefinition>(FirstQuestPath());
        if (GameSession.Quests.StatusOf(quest) != QuestStatus.NotStarted)
        {
            Assert.Ignore("the first quest is already under way in a new game");
        }

        var so = new SerializedObject(encounter);
        so.FindProperty("opensWhen.quest").objectReferenceValue = quest;
        so.ApplyModifiedPropertiesWithoutUndo();
        IReadOnlyList<RaidDefinition> shown = RaidPlan.Shown(new[] { woods, raid });
        Assert.AreEqual(Cheats.NoRequirements ? 2 : 1, shown.Count, "not yet opened by the story: hidden");
    }

    [Test]
    public void WhenBoss_SaysWhatIsMissing()
    {
        StringAssert.Contains("boss", new WhenBoss().FindProblem());
    }

    [Test]
    public void ARematch_NeverWaitsLongerThanItsHours_WhateverItIsGiven()
    {
        BossEncounterDefinition encounter = Encounter();
        Assert.AreEqual(24f, encounter.RematchHoursLeft(-5f), 1e-4f, "hours since below none: the whole wait, no more");
        Assert.AreEqual(0f, encounter.RematchHoursLeft(float.NaN), "hours that can't be read hold nothing shut");

        var progress = new CharacterProgress();
        progress.RestoreEncounters(null, new[] { ("nan", DateTime.UtcNow, float.NaN), ("below", DateTime.UtcNow, -3f), ("far", DateTime.UtcNow, 1e12f) });
        Assert.AreEqual(CharacterProgress.KillLongAgo, progress.HoursSinceKill("nan").Value, 1f);
        Assert.AreEqual(0f, progress.HoursSinceKill("below").Value, 0.05f);
        Assert.AreEqual(CharacterProgress.KillLongAgo, progress.HoursSinceKill("far").Value, 1f, "no overflow at the end of time");
        Assert.AreEqual(3, progress.BossesBeaten, "none is lost");
    }

    [Test]
    public void AnOldSavesKills_WaitOnTheRealHoursSince_TakenAsInGameHours_AndNoneIsLost()
    {
        // Before 2026-12-10 rematches waited on real time, and a save kept only when each kill was (Encounter Kills In Game Hours off).
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var saved = new ProgressSaveData();
        saved.encounterKills.Add(new StampSaveData { id = "behind", utcTicks = now.AddHours(-5).Ticks, gameHours = 99f });
        saved.encounterKills.Add(new StampSaveData { id = "ahead", utcTicks = now.AddHours(5).Ticks });
        saved.encounterKills.Add(new StampSaveData { id = "untimed", utcTicks = 0 });

        List<(string raid, DateTime at, float hoursSince)> kills = SaveMapper.EncounterKillsOf(saved, now);
        Assert.AreEqual(2, kills.Count, "an untimed one is dropped, as it always was; the others are kept");
        (string raid, DateTime at, float hoursSince) behind = kills.Find(kill => kill.raid == "behind");
        Assert.AreEqual(5f, behind.hoursSince, 1e-3f, "the real hours since, as in-game hours: never a longer wait than before");
        Assert.AreEqual(now.AddHours(-5), behind.at);
        (string raid, DateTime at, float hoursSince) ahead = kills.Find(kill => kill.raid == "ahead");
        Assert.AreEqual("ahead", ahead.raid, "a kill stamped ahead of now (a clock set back) is still a boss beaten");
        Assert.AreEqual(0f, Encounter().RematchHoursLeft(ahead.hoursSince), "and holds nothing shut, as before");

        saved.encounterKillsInGameHours = true;
        Assert.AreEqual(99f, SaveMapper.EncounterKillsOf(saved, now).Find(kill => kill.raid == "behind").hoursSince, "a newer save's own in-game hours");

        // The whole way, from disk: an older save of a kill three real hours ago waits 21 in-game hours.
        var progress = new CharacterProgress();
        progress.RecordKill("brukams_bridge", DateTime.UtcNow);
        SaveData data = RoundTrip(progress);
        data.progress.encounterKillsInGameHours = false;
        data.progress.encounterKills[0].utcTicks = DateTime.UtcNow.AddHours(-3).Ticks;
        data.progress.encounterKills[0].gameHours = 0f;
        CharacterProgress loaded = SaveMapper.FromSaveData(data, Resources.Load<ContentDatabase>(ContentDatabase.ResourceName)).Progress;
        Assert.AreEqual(3f, loaded.HoursSinceKill("brukams_bridge").Value, 0.05f);
    }

    [Test]
    public void AnEncounter_SaysWhenItHasNoBossOrItsRaidLacksTheFirstTier()
    {
        BossEncounterDefinition encounter = Encounter(firstTier: 2);
        StringAssert.Contains("boss", encounter.Problem(Raid(encounter, 2, 3)));

        var so = new SerializedObject(encounter);
        so.FindProperty("boss").objectReferenceValue = BossKind();
        so.ApplyModifiedPropertiesWithoutUndo();
        Assert.IsNull(encounter.Problem(Raid(encounter, 2, 3)));

        RaidDefinition lacking = Raid(encounter, 3, 4);
        StringAssert.Contains("tier II", encounter.Problem(lacking));
        Assert.AreEqual(4, encounter.DifficultyFor(lacking, false, lacking.Difficulties[1]).tier, "the launch still falls back to the tier picked");
    }

    [Test]
    public void EveryEncounterRaid_HasItsBossAndItsFirstTier()
    {
        var problems = new List<string>();
        int encounters = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:RaidDefinition"))
        {
            var raid = AssetDatabase.LoadAssetAtPath<RaidDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (raid == null || !raid.IsEncounter)
            {
                continue;
            }

            encounters++;
            string problem = raid.Encounter.Problem(raid);
            if (problem != null)
            {
                problems.Add($"{raid.name}: {problem}");
            }
        }

        Assert.Greater(encounters, 0, "the encounters were found");
        CollectionAssert.IsEmpty(problems, string.Join("\n", problems));
    }

    [Test]
    public void TheBossEvents_AreClearedWhenPlayStarts()
    {
        Action<BossEncounter> heard = _ => { };
        Action<BossEncounter, int> heardPhase = (boss, phase) => { };
        BossEncounter.Appeared += heard;
        BossEncounter.AnyPhaseEntered += heardPhase;
        BossEncounter.AnyFell += heard;
        try
        {
            typeof(BossEncounter).GetMethod("ResetForNewPlaySession", PrivateStatic).Invoke(null, null);
            foreach (string name in new[] { nameof(BossEncounter.Appeared), nameof(BossEncounter.AnyPhaseEntered), nameof(BossEncounter.AnyFell) })
            {
                Assert.IsNull(typeof(BossEncounter).GetField(name, PrivateStatic).GetValue(null), $"{name} keeps the last session's listeners");
            }
        }
        finally
        {
            BossEncounter.Appeared -= heard;
            BossEncounter.AnyPhaseEntered -= heardPhase;
            BossEncounter.AnyFell -= heard;
        }
    }

    // Co-op: on a friend's game the boss placed in the scene is removed as it wakes, and the host's comes later as a copy.
    [Test]
    public void WhenBoss_HearsItsBossByDefinition_EvenOnceThePlacedOneIsGone()
    {
        BossDefinition kind = BossKind();
        BossEncounter placed = Boss("Placed Boss", kind);
        BossEncounter copy = Boss("The host's copy", kind);
        BossEncounter other = Boss("Another boss", BossKind());
        var falls = new WhenBoss { boss = placed, moment = WhenBoss.Moment.Falls };
        var reaches = new WhenBoss { boss = placed, moment = WhenBoss.Moment.ReachesPhase, phase = 2 };
        Object.DestroyImmediate(placed.gameObject);

        int fell = 0;
        int reached = 0;
        Action stopFalls = falls.Listen(null, () => fell++);
        Action stopReaches = reaches.Listen(null, () => reached++);
        Assert.IsNotNull(stopFalls, "it still knows which boss it waits for");
        Assert.IsNotNull(stopReaches);
        try
        {
            RaiseFell(other);
            RaisePhase(other, 2);
            Assert.AreEqual(0, fell + reached, "another boss isn't this one");

            RaisePhase(copy, 1);
            Assert.AreEqual(0, reached, "not the phase it waits for");
            RaisePhase(copy, 2);
            RaiseFell(copy);
            Assert.AreEqual(1, reached, "the copy's phase");
            Assert.AreEqual(1, fell, "the copy's fall");
        }
        finally
        {
            stopFalls();
            stopReaches();
        }

        RaiseFell(copy);
        Assert.AreEqual(1, fell, "no longer listening");
    }

    [Test]
    public void AnArena_TakesItsBossInByDefinition_HoldsItBeforeTheGate_AndGivesALateOneTheRageSoFar()
    {
        BossDefinition kind = BossKind();
        BossEncounter placed = Boss("Placed Boss", kind);
        BossEncounter copy = Boss("The host's copy", kind);
        BossEncounter other = Boss("Another boss", BossKind());
        var arena = new GameObject("Arena").AddComponent<EncounterArena>();
        created.Add(arena.gameObject);
        var so = new SerializedObject(arena);
        so.FindProperty("boss").objectReferenceValue = placed;
        so.ApplyModifiedPropertiesWithoutUndo();
        typeof(EncounterArena).GetMethod("Awake", Private).Invoke(arena, null); // outside Play nothing wakes
        try
        {
            Object.DestroyImmediate(placed.gameObject);
            arena.Adopt(other);
            Assert.IsNull(arena.Boss, "another boss isn't this arena's");

            arena.Adopt(copy);
            Assert.AreSame(copy, arena.Boss, "the host's copy stands in for the one placed");
            Assert.IsTrue(IsHeld(copy), "before the gate it waits");
            arena.Adopt(copy);
            Assert.AreSame(copy, arena.Boss, "taken in once");

            // A copy made after the gate has sealed and the rage has begun: it wakes, as strong as the clock has made the boss.
            BossEncounter late = Boss("A copy made late", kind);
            typeof(EncounterArena).GetField("sealedAt", Private).SetValue(arena, 1f);
            typeof(EncounterArena).GetField("rageAdded", Private).SetValue(arena, 0.65f);
            Combatant combatant = late.GetComponent<Combatant>();
            float before = combatant.Stats.Get(StatType.DamageBonus);
            late.Hold();
            arena.Adopt(late);
            Assert.AreSame(late, arena.Boss);
            Assert.IsFalse(IsHeld(late), "past the gate it wakes");
            Assert.AreEqual(before + 0.65f, combatant.Stats.Get(StatType.DamageBonus), 1e-4f, "with the rage added so far");
        }
        finally
        {
            typeof(EncounterArena).GetMethod("OnDestroy", Private).Invoke(arena, null);
        }
    }

    private BossDefinition BossKind()
    {
        var kind = ScriptableObject.CreateInstance<BossDefinition>();
        created.Add(kind);
        return kind;
    }

    // A boss of a kind, readied as its Awake would (outside Play nothing wakes).
    private BossEncounter Boss(string name, BossDefinition kind)
    {
        var body = new GameObject(name);
        created.Add(body);
        BossEncounter boss = body.AddComponent<BossEncounter>();
        var so = new SerializedObject(boss);
        so.FindProperty("definition").objectReferenceValue = kind;
        so.ApplyModifiedPropertiesWithoutUndo();
        typeof(BossEncounter).GetMethod("Awake", Private).Invoke(boss, null);
        return boss;
    }

    private static bool IsHeld(BossEncounter boss) => (bool)typeof(BossEncounter).GetField("held", Private).GetValue(boss);

    private static void RaiseFell(BossEncounter boss) =>
        (typeof(BossEncounter).GetField(nameof(BossEncounter.AnyFell), PrivateStatic).GetValue(null) as Action<BossEncounter>)?.Invoke(boss);

    private static void RaisePhase(BossEncounter boss, int phase) =>
        (typeof(BossEncounter).GetField(nameof(BossEncounter.AnyPhaseEntered), PrivateStatic).GetValue(null) as Action<BossEncounter, int>)?.Invoke(boss, phase);

    private static string FirstQuestPath()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:QuestDefinition", new[] { "Assets/_Project/Data" }))
        {
            return AssetDatabase.GUIDToAssetPath(guid);
        }

        Assert.Fail("no quests in the project");
        return null;
    }
}
