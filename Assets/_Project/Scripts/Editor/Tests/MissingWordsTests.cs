using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;

/// <summary>
/// What is said at home of those still out there (MissingWords; Docs/AfterHeartrootAndKeepersView_2026-12-12.md §6): the story must not run
/// on past the people. Read with the game's own words, rescues and quests.
/// </summary>
public sealed class MissingWordsTests
{
    private static IReadOnlyList<MissingWord> Words => HomecomingSettings.Current.Missing;
    private static QuestDefinition Quest(string name) => AssetDatabase.LoadAssetAtPath<QuestDefinition>($"Assets/_Project/Data/Quests/{name}.asset");
    private static RaidDefinition Raid(string name) => AssetDatabase.LoadAssetAtPath<RaidDefinition>($"Assets/_Project/Data/Raids/{name}.asset");
    private static MissingWord Word(string id) => Words.Single(word => word.id == id);

    private static ResidentDefinition Person(string name) => AssetDatabase.FindAssets("t:ResidentDefinition " + name)
        .Select(guid => AssetDatabase.LoadAssetAtPath<ResidentDefinition>(AssetDatabase.GUIDToAssetPath(guid))).First(person => person.name == name);

    private static SettlementState HomeWith(params string[] names)
    {
        var home = new SettlementState();
        foreach (string name in names)
        {
            home.AddResident(Person(name));
        }

        return home;
    }

    private static QuestLog UnderWay(string quest, params string[] done)
    {
        var log = new QuestLog();
        foreach (string name in done)
        {
            log.ForceComplete(Quest(name));
        }

        log.TryStart(Quest(quest), true);
        Assert.AreEqual(QuestStatus.Active, log.StatusOf(Quest(quest)), quest);
        return log;
    }

    [Test]
    public void ARescuePassedByTwice_IsSpokenOf_Once()
    {
        SettlementState home = HomeWith("Ingrid", "Bjarne");
        QuestLog log = UnderWay("BringTorHome");
        var journal = new JournalRecord();
        Assert.IsNull(MissingWords.Tell(Words, home, log, journal, _ => false), "once is no pattern");
        Assert.IsNull(MissingWords.Tell(Words, home, log, journal, _ => true), "gone to the Misty Woods and not found: that is no passing by");
        Assert.AreEqual(Word("tor.passed").line, MissingWords.Tell(Words, home, log, journal, _ => false));
        for (int raid = 0; raid < 4; raid++)
        {
            Assert.IsNull(MissingWords.Tell(Words, home, log, journal, _ => false), "said once");
        }
    }

    [Test]
    public void NobodyIsPassedBy_WhoCannotBeLookedForYet()
    {
        SettlementState home = HomeWith("Ingrid", "Bjarne");
        var journal = new JournalRecord();
        for (int raid = 0; raid < 5; raid++)
        {
            Assert.IsNull(MissingWords.Tell(Words, home, new QuestLog(), journal, _ => false), "Tor's rescue hasn't begun");
        }
    }

    [Test]
    public void AfterTheHeartroot_BjarneSpeaksOfTor_AndOnlyIfTorIsMissing()
    {
        QuestLog log = UnderWay("BringTorHome", "WhatBreathesUnderTheRoots");
        Assert.AreEqual(Word("tor.road").line, MissingWords.Tell(Words, HomeWith("Ingrid", "Bjarne"), log, new JournalRecord(), _ => true));
        Assert.IsNull(MissingWords.Tell(Words, HomeWith("Ingrid", "Bjarne", "Tor"), log, new JournalRecord(), _ => true));
    }

    [Test]
    public void AfterTheBrukam_TheMissingAreNamed_OrWhatComesBeforeThem()
    {
        SettlementState home = HomeWith("Ingrid", "Bjarne");
        string known = MissingWords.Tell(Words, home, UnderWay("BringTorHome", "NobodyCrosses"), new JournalRecord(), _ => true);
        StringAssert.Contains("Tor is next", known);

        var log = new QuestLog();
        log.ForceComplete(Quest("NobodyCrosses"));
        string first = MissingWords.Tell(Words, home, log, new JournalRecord(), _ => true);
        QuestDefinition before = Quest("BringTorHome").Prerequisites.First(quest => quest != null);
        StringAssert.Contains(before.DisplayName, first, "what his rescue waits for");
        StringAssert.DoesNotContain("Tor", first, "and nobody is named before their time");
        StringAssert.DoesNotContain("{", first);
    }

    // The words follow the rescues as they are: one of passing by for each on the road home but the last, in its order, said by someone who
    // can be home by then.
    [Test]
    public void EveryRescueOnTheRoadHome_HasItsWord()
    {
        List<RaidRumourDefinition> rescues = Raid("MistyWoods").GetSystem<RaidRumoursSystem>().Pool.Where(rumour => rumour != null && rumour.Seeks != null && rumour.AfterHome != null).ToList();
        CollectionAssert.AreEquivalent(rescues, Words.Where(word => word.passedBy > 0).Select(word => word.rescue));
        Assert.IsTrue(Words.All(word => !string.IsNullOrEmpty(word.id)) && Words.Select(word => word.id).Distinct().Count() == Words.Count);
        var order = new List<ResidentDefinition> { Person("Ingrid") };
        for (RaidRumourDefinition next; (next = rescues.Find(rescue => rescue.AfterHome == order[order.Count - 1])) != null;)
        {
            foreach (MissingWord word in Words.Where(word => word.rescue == next && word.says != null))
            {
                CollectionAssert.Contains(order, word.says, $"{word.id}: home before {next.Seeks.name}");
            }

            order.Add(next.Seeks);
        }
    }

    // Hild may be met in the valley the story leads through as well as in the Misty Woods; never anywhere once she is home.
    [Test]
    public void Hild_IsInTheValleyToo_OnTheSameTerms()
    {
        RaidDefinition valley = Raid("TrollValley");
        RaidRumourDefinition there = valley.GetSystem<RaidRumoursSystem>().Pool.Single(rumour => rumour != null && rumour.Seeks == Person("Hild"));
        RaidRumourDefinition woods = Raid("MistyWoods").GetSystem<RaidRumoursSystem>().Pool.Single(rumour => rumour != null && rumour.Seeks == Person("Hild"));
        Assert.AreSame(woods.AfterHome, there.AfterHome);
        Assert.AreSame(woods.WhileQuest, there.WhileQuest);
        Assert.AreNotEqual(woods.Id, there.Id);
        SettlementState home = HomeWith("Ingrid", "Runa");
        home.RecordExtraction();
        string[] underWay = { there.WhileQuest.Id };
        for (int seed = 1; seed <= 20; seed++)
        {
            CollectionAssert.Contains(RaidRumours.For(valley, seed, home, null, 1f, 0, underWay), there, $"seed {seed}");
            CollectionAssert.DoesNotContain(RaidRumours.For(valley, seed, home, null, 1f, 0, new string[0]), there, $"seed {seed}: not before her quest");
        }

        home.AddResident(Person("Hild"));
        Assert.IsFalse(there.CanComeUp(null, home, null, underWay), "home is home");
    }
}
