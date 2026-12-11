using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// The portal's own lines (Docs/PortalRaidLines_2026-12-10.md and DeepDive2_FirstTwoHours_2026-12-10.md question 3, the user's answers of
/// 2026-12-10): which line a moment says, that a heard line rests for the character's next two raids and that this survives a save, that a
/// line never talks over anyone and keeps its gap, that each moment speaks once a raid, that the home line waits only while someone can
/// still be rescued, and that one switch, on by default, covers them all.
/// </summary>
public sealed class PortalVoiceTests
{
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

    private T Make<T>(string name) where T : ScriptableObject
    {
        var thing = ScriptableObject.CreateInstance<T>();
        thing.name = name;
        made.Add(thing);
        return thing;
    }

    private static PortalVoiceLine Line(string id, PortalMoment moment, RaidDefinition raid = null, int stage = 0, bool freed = false, string text = null) =>
        new PortalVoiceLine { id = id, moment = moment, raid = raid, stage = stage, someoneFreed = freed, text = text ?? $"<i>{id}, little one.</i>" };

    private static string Picked(IReadOnlyList<PortalVoiceLine> lines, PortalMoment moment, RaidDefinition raid, int stage = 0, bool freed = false) =>
        PortalVoiceSettings.Pick(lines, moment, raid, stage, freed, out PortalVoiceLine line) ? line.id : null;

    [Test]
    public void AMoment_SaysTheRaidsOwnLine_ThenOneForEveryRaid_AndTheFreedLineOnlyWithSomeoneFreed()
    {
        RaidDefinition woods = Make<RaidDefinition>("Woods");
        RaidDefinition marsh = Make<RaidDefinition>("Marsh");
        var lines = new List<PortalVoiceLine>
        {
            // Without words or an id a line can't be found by its recording or the rest rule: never said.
            Line("silent", PortalMoment.Arrival, woods, text: " "),
            Line("", PortalMoment.Arrival, woods),
            Line("arrive-any", PortalMoment.Arrival),
            Line("arrive-woods", PortalMoment.Arrival, woods),
            Line("stage1-woods", PortalMoment.Stage, woods, 1),
            Line("stage3", PortalMoment.Stage, null, 3),
            Line("portal-open-freed", PortalMoment.PortalOpen, freed: true),
            Line("portal-open", PortalMoment.PortalOpen),
            Line("home-wait", PortalMoment.HomeStay),
        };

        Assert.AreEqual("arrive-woods", Picked(lines, PortalMoment.Arrival, woods), "the raid's own line over the one for every raid");
        Assert.AreEqual("arrive-any", Picked(lines, PortalMoment.Arrival, marsh), "a raid without its own line hears the one for every raid");
        Assert.AreEqual("stage1-woods", Picked(lines, PortalMoment.Stage, woods, 1));
        Assert.IsNull(Picked(lines, PortalMoment.Stage, marsh, 1), "another raid's stage line is not said here");
        Assert.IsNull(Picked(lines, PortalMoment.Stage, woods, 2), "a stage without a line is quiet");
        Assert.AreEqual("stage3", Picked(lines, PortalMoment.Stage, marsh, 3), "a shared stage line for every raid");
        Assert.AreEqual("portal-open", Picked(lines, PortalMoment.PortalOpen, woods, freed: false), "nobody freed: the plain line");
        Assert.AreEqual("portal-open-freed", Picked(lines, PortalMoment.PortalOpen, woods, freed: true), "someone freed: the line that teaches sending them home");
        Assert.AreEqual("home-wait", Picked(lines, PortalMoment.HomeStay, null), "at home, no raid");
        Assert.IsNull(Picked(lines, PortalMoment.Overtime, woods), "a moment without a line is quiet");

        // With only the freed line, nobody freed hears nothing: it would tell of someone who isn't there.
        var freedOnly = new List<PortalVoiceLine> { Line("portal-open-freed", PortalMoment.PortalOpen, freed: true) };
        Assert.IsNull(Picked(freedOnly, PortalMoment.PortalOpen, woods, freed: false));
        Assert.IsNull(Picked(new List<PortalVoiceLine>(), PortalMoment.Arrival, woods), "no lines (no asset): nothing is said");
        Assert.IsNull(Picked(null, PortalMoment.Arrival, woods));

        // A raid is known by its id too, so a copy of its definition still hears its lines.
        RaidDefinition copy = Make<RaidDefinition>("Woods");
        Assert.AreEqual("arrive-woods", Picked(lines, PortalMoment.Arrival, copy));
    }

    [Test]
    public void AHeardLine_RestsForTheCharactersNextTwoRaids_AndThatIsSaved()
    {
        var heard = new PortalLinesHeard();
        heard.Note("stage1-woods", 4);
        int checkedRaids = 0;
        for (int raid = 4; raid <= 6; raid++, checkedRaids++)
        {
            Assert.IsTrue(heard.Rests("stage1-woods", raid, 2), $"heard on raid 4: rests on raid {raid}");
        }

        Assert.IsFalse(heard.Rests("stage1-woods", 7, 2), "the third raid after hears it again");
        Assert.IsFalse(heard.Rests("exit-lit", 4, 2), "a line never heard doesn't rest");
        Assert.IsFalse(heard.Rests("stage1-woods", 5, 0), "no rest: said on every raid");
        Assert.IsFalse(heard.Rests("stage1-woods", 3, 2), "a raid count that went back frees it");
        Assert.Greater(checkedRaids, 0);

        // Heard again later: the rest runs from then.
        heard.Note("stage1-woods", 7);
        Assert.IsTrue(heard.Rests("stage1-woods", 9, 2));

        var progress = new CharacterProgress();
        progress.PortalHeard.Note("exit-lit", 9);
        SaveData data = SaveMapper.ToSaveData(null, new StashStorage(), "SafeHaven", null, DateTime.UtcNow, null, new QuestLog(), new SettlementState(), null, progress);
        data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        LoadedGame loaded = SaveMapper.FromSaveData(data, content);
        Assert.IsTrue(loaded.Progress.PortalHeard.Rests("exit-lit", 10, 2), "a line heard before the save still rests after loading");
        Assert.IsFalse(loaded.Progress.PortalHeard.Rests("exit-lit", 12, 2));

        // A save from before the portal spoke on raids has heard nothing.
        data.progress.portalHeard = null;
        Assert.AreEqual(0, SaveMapper.FromSaveData(data, content).Progress.PortalHeard.All.Count);
    }

    [Test]
    public void ALine_NeverTalksOverAnyone_KeepsItsGap_AndIsDroppedWhenItCannotBeSaidInTime()
    {
        var queue = new PortalLineQueue();
        var dropped = new List<PortalVoiceLine>();
        PortalVoiceLine arrival = Line("arrive-woods", PortalMoment.Arrival);
        const float wait = 10f, gap = 15f;

        queue.Add(arrival, 3f);
        Assert.IsFalse(queue.TryNext(2f, false, wait, gap, dropped, out _), "not before its moment's delay");
        Assert.IsFalse(queue.TryNext(4f, true, wait, gap, dropped, out _), "someone is talking: it waits");
        Assert.IsEmpty(dropped);
        Assert.IsTrue(queue.TryNext(9f, false, wait, gap, dropped, out PortalLineQueue.Due due), "said once the talk ends, within the wait");
        Assert.AreEqual("arrive-woods", due.Line.id);
        queue.Said(9f);
        Assert.AreEqual(0, queue.Count, "said once");

        // The portal's next line keeps the gap; past the wait it is dropped, not said late.
        queue.Add(Line("stage1-woods", PortalMoment.Stage, stage: 1), 12f);
        Assert.IsFalse(queue.TryNext(20f, false, wait, gap, dropped, out _), "the portal spoke 11 s ago");
        Assert.IsEmpty(dropped, "still within its wait");
        Assert.IsFalse(queue.TryNext(22.5f, false, wait, gap, dropped, out _));
        Assert.AreEqual(1, dropped.Count, "10.5 s past its moment with the gap not yet kept: dropped");
        Assert.AreEqual("stage1-woods", dropped[0].id);
        Assert.AreEqual(0, queue.Count);

        // Talk that goes on past the wait drops the line too.
        dropped.Clear();
        queue.Add(Line("exit-lit", PortalMoment.ExitLit), 40f);
        Assert.IsFalse(queue.TryNext(45f, true, wait, gap, dropped, out _));
        Assert.IsFalse(queue.TryNext(50.5f, true, wait, gap, dropped, out _));
        Assert.AreEqual(1, dropped.Count);
        Assert.IsFalse(queue.TryNext(51f, false, wait, gap, dropped, out _), "a dropped line is not said once the talk ends");

        // The raid decided or the player down: everything waiting goes.
        dropped.Clear();
        queue.Add(Line("overtime", PortalMoment.Overtime), 60f);
        queue.Add(Line("overtime-closing", PortalMoment.OvertimeClosing), 61f);
        queue.DropAll(dropped);
        Assert.AreEqual(2, dropped.Count);
        Assert.AreEqual(0, queue.Count);
    }

    [Test]
    public void EachMoment_SpeaksOnceARaid_EachStageItsOwn()
    {
        var queue = new PortalLineQueue();
        Assert.IsTrue(queue.Claim(PortalMoment.ExitLit, 0), "the first stone lit");
        Assert.IsFalse(queue.Claim(PortalMoment.ExitLit, 0), "the second stone lit is quiet");
        Assert.IsTrue(queue.Claim(PortalMoment.PortalOpen, 0), "the portal opening is a moment of its own");
        Assert.IsFalse(queue.Claim(PortalMoment.PortalOpen, 0));
        int stages = 0;
        for (int stage = 1; stage <= 3; stage++, stages++)
        {
            Assert.IsTrue(queue.Claim(PortalMoment.Stage, stage), $"stage {stage} has its own moment");
            Assert.IsFalse(queue.Claim(PortalMoment.Stage, stage), $"stage {stage} once");
        }

        Assert.Greater(stages, 0);
        Assert.IsTrue(new PortalLineQueue().Claim(PortalMoment.ExitLit, 0), "the next raid starts afresh");
    }

    [Test]
    public void TheHomeLine_WaitsOnlyWhileARescueCanComeUp_OnAnOpenRaid()
    {
        ResidentDefinition sought = Make<ResidentDefinition>("Probe Sought");
        RaidRumourDefinition rescue = Rumour("Probe Rescue", sought, dark: false);
        RaidRumourDefinition plain = Rumour("Probe Plain", null, dark: false);
        RaidDefinition raid = Raid("Probe Woods", rescue);
        var settlement = new SettlementState();
        var none = new List<string>();

        Assert.IsTrue(RaidRumours.RescueWaits(new[] { raid }, settlement, null, none), "someone waits to be found");
        Assert.IsFalse(RaidRumours.RescueWaits(new[] { Raid("Probe Quiet", plain) }, settlement, null, none), "a rumour that seeks nobody is no rescue");
        Assert.IsFalse(RaidRumours.RescueWaits(new RaidDefinition[0], settlement, null, none), "no raid the portal opens to");

        RaidDefinition boss = Raid("Probe Boss", rescue);
        var serialized = new SerializedObject(boss);
        serialized.FindProperty("encounter").objectReferenceValue = Make<BossEncounterDefinition>("Probe Encounter");
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Assert.IsFalse(RaidRumours.RescueWaits(new[] { boss }, settlement, null, none), "a boss encounter is not where people wait");

        // A rescue of the dark waits for a night run: there is one only when the raid is played at night.
        RaidRumourDefinition night = Rumour("Probe Night Rescue", sought, dark: true);
        Assert.IsFalse(RaidRumours.RescueWaits(new[] { Raid("Probe No Hours", night) }, settlement, null, none), "no hour to be dark at");
        Assert.IsFalse(RaidRumours.RescueWaits(new[] { Raid("Probe Days", night, 12f) }, settlement, null, none), "only ever played by day");
        Assert.IsTrue(RaidRumours.RescueWaits(new[] { Raid("Probe Day And Night", night, 12f, 0f) }, settlement, null, none));

        settlement.AddResident(sought);
        Assert.IsFalse(RaidRumours.RescueWaits(new[] { raid }, settlement, null, none), "once they are home nobody waits");
    }

    // The game's own lines: every biome has a line at each moment, each can be recorded and is told apart by its id.
    [Test]
    public void TheShippedLines_CoverEveryMomentOfEveryBiome_AndCanBeRecorded()
    {
        var settings = Resources.Load<PortalVoiceSettings>(PortalVoiceSettings.ResourceName);
        Assert.IsNotNull(settings, "Resources/PortalVoiceSettings: made by AgentScripts/AddPortalVoiceLines.cs");
        var ids = new HashSet<string>();
        foreach (PortalVoiceLine line in settings.Lines)
        {
            Assert.IsTrue(ids.Add(line.id), $"the id {line.id} is used twice: the rest rule would mix them up");
            Assert.IsFalse(string.IsNullOrWhiteSpace(line.text), $"{line.id} has words");
            Assert.IsFalse(line.text.Contains("\n"), $"{line.id}: never a line break, the recording would be cut in parts");
            Assert.IsFalse(line.text.Contains("{"), $"{line.id}: nothing put in, the lines are recorded ahead");
            if (line.raid != null)
            {
                Assert.IsFalse(line.raid.IsEncounter, $"{line.id}: a boss encounter has no portal lines");
            }
        }

        Assert.Greater(ids.Count, 0, "the lines were read");

        var moments = new[] { PortalMoment.Arrival, PortalMoment.ExitLit, PortalMoment.PortalOpen, PortalMoment.Overtime, PortalMoment.OvertimeClosing };
        int biomes = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:RaidDefinition", new[] { "Assets/_Project/Data/Raids" }))
        {
            var raid = AssetDatabase.LoadAssetAtPath<RaidDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (raid.IsEncounter)
            {
                continue;
            }

            biomes++;
            foreach (PortalMoment moment in moments)
            {
                Assert.IsTrue(settings.TryPick(moment, raid, 0, false, out _), $"{raid.name}: no line for {moment}");
            }

            for (int stage = 1; stage <= raid.Stages.Count; stage++)
            {
                Assert.IsTrue(settings.TryPick(PortalMoment.Stage, raid, stage, false, out _), $"{raid.name}: no line for stage {stage}");
            }

            Assert.IsTrue(settings.TryPick(PortalMoment.PortalOpen, raid, 0, true, out PortalVoiceLine freed) && freed.someoneFreed,
                $"{raid.name}: no line that teaches sending the freed home");
        }

        Assert.Greater(biomes, 0, "the biomes were found");
        Assert.IsTrue(settings.TryPick(PortalMoment.HomeStay, null, 0, false, out _), "the home-stay line");
    }

    [Test]
    public void OneSwitch_InOptionsAudio_IsOnByDefault()
    {
        CollectionAssert.Contains(GameOptions.Audio, GameOptions.PortalVoice, "drawn on the Audio tab");
        Assert.AreEqual(OptionKind.Toggle, GameOptions.PortalVoice.Kind);
        Assert.AreEqual(1f, GameOptions.PortalVoice.Default, "the user, 2026-12-10: on by default");
        Assert.AreEqual("The Portal's Voice", GameOptions.PortalVoice.Label);
    }

    private RaidRumourDefinition Rumour(string name, ResidentDefinition seeks, bool dark)
    {
        RaidRumourDefinition rumour = Make<RaidRumourDefinition>(name);
        var serialized = new SerializedObject(rumour);
        serialized.FindProperty("site").objectReferenceValue = Make<RaidEventDefinition>(name + " Site");
        serialized.FindProperty("seeks").objectReferenceValue = seeks;
        serialized.FindProperty("hour").enumValueIndex = dark ? (int)RumourHour.Dark : (int)RumourHour.Any;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return rumour;
    }

    private RaidDefinition Raid(string name, RaidRumourDefinition rumour, params float[] hours)
    {
        RaidDefinition raid = Make<RaidDefinition>(name);
        if (hours.Length > 0)
        {
            var serialized = new SerializedObject(raid);
            SerializedProperty times = serialized.FindProperty("timesOfDay");
            times.arraySize = hours.Length;
            for (int i = 0; i < hours.Length; i++)
            {
                SerializedProperty time = times.GetArrayElementAtIndex(i);
                time.FindPropertyRelative("hour").floatValue = hours[i];
                time.FindPropertyRelative("chance").floatValue = 1f;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // Added after the hours: a SerializedObject applied later would write the systems back as copies.
        var system = new RaidRumoursSystem();
        system.Configure(new[] { rumour }, 1);
        raid.EditorSystems.Add(system);
        return raid;
    }
}
