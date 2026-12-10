using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// One home log (the user's answer 20, 2026-12-10; Docs/GameplaySystemsAnalysis_2026-12-10.md people-9 and coop-12): what happened at home
/// is one list (HavenLog), saved with the Haven, that every home feed writes into and three places read (the keeper's log, the Chronicle's
/// Lately shelf, the journal's At home); an older save begins it from its milestones. And the Haven window's Raids tab reads "Readiness",
/// so no two windows have a "Raids" tab that means different things.
/// </summary>
public sealed class HavenLogTests
{
    private static ContentDatabase Content => Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);

    private static SettlementState RoundTrip(SettlementSaveData data) =>
        SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(data)), Content);

    [Test]
    public void TheHomeLog_IsSavedWithTheHaven_NewestFirst_WithWhereAndWhen()
    {
        var home = new SettlementState();
        HavenLog.Add(home, new HavenLog.Entry("The Smithy was raised.", "Hammer", new Vector3(3f, 0f, 7f), true, 4, 14.5f));
        HavenLog.Add(home, new HavenLog.Entry("Ingrid is in a working fever today.", "Spark", Vector3.zero, false, 5, 6f));

        SettlementSaveData data = SaveMapper.ToData(home);
        Assert.IsTrue(data.homeLogKept, "a save written now says it kept its log");
        SettlementState back = RoundTrip(data);

        Assert.AreEqual(2, back.HomeLog.Count);
        Assert.AreEqual("Ingrid is in a working fever today.", back.HomeLog[0].Words, "newest first");
        HavenLog.Entry raised = back.HomeLog[1];
        Assert.AreEqual("The Smithy was raised.", raised.Words);
        Assert.AreEqual("Hammer", raised.Icon);
        Assert.IsTrue(raised.HasPlace, "where it happened comes back, for the Keeper's view to fly to");
        Assert.AreEqual(new Vector3(3f, 0f, 7f), raised.At);
        Assert.AreEqual(4, raised.Day);
        Assert.AreEqual(14.5f, raised.Hour, 0.0001f);
        Assert.IsFalse(back.HomeLog[0].HasPlace);
    }

    [Test]
    public void TheSameWords_TheSameDay_AreEachTheirOwnLine_WhereEachHappened()
    {
        // Four walls raised in a row: the keeper's log always had four lines, each to fly to its own wall (Construction.Finish).
        var home = new SettlementState();
        const string raised = "The Wooden Wall was raised.";
        for (int wall = 0; wall < 4; wall++)
        {
            HavenLog.Add(home, new HavenLog.Entry(raised, "Hammer", new Vector3(wall * 2f, 0f, 5f), true, 3, 10f + wall));
        }

        Assert.AreEqual(4, home.HomeLog.Count, "each wall its own line, though the words are the same");
        Assert.AreEqual(new Vector3(6f, 0f, 5f), home.HomeLog[0].At, "the newest on top, at the newest wall");
        Assert.AreEqual(new Vector3(0f, 0f, 5f), home.HomeLog[3].At, "the first still at the first");
        Assert.IsTrue(home.HomeLog.All(entry => entry.Words == raised && entry.HasPlace));
    }

    [Test]
    public void AnOlderSave_BeginsItsLogFromTheMilestonesItKept_ANewOneMakesNothingUp()
    {
        var home = new SettlementState();
        home.RecordMoment(new HavenMoment { Day = 2, Title = "The Workshop stands", Line = "Tools and stone work.", Picture = "building:Workshop" });
        home.RecordMoment(new HavenMoment { Day = 9, Title = "Hamlet", Line = "Someone lives here now.", Picture = "rank", Key = "rank:1" });
        SettlementSaveData data = SaveMapper.ToData(home);

        // As written before the log was kept: no log, and no mark of one.
        data.homeLog.Clear();
        data.homeLogKept = false;
        SettlementState old = RoundTrip(data);
        Assert.AreEqual(home.Chronicle.Count, old.HomeLog.Count, "each milestone the old save kept is carried over");
        Assert.AreEqual(HavenLog.LineOf(home.Chronicle[1]), old.HomeLog[0].Words, "the newest on top");
        Assert.AreEqual(9, old.HomeLog[0].Day);
        Assert.Less(old.HomeLog[0].Hour, 0f, "its hour wasn't kept, so none is shown");
        Assert.AreEqual("Day 10", HavenLog.When(old.HomeLog[0]));
        Assert.AreEqual(2, old.HomeLog[1].Day);

        // Kept, and empty: it stays empty.
        data.homeLogKept = true;
        Assert.AreEqual(0, RoundTrip(data).HomeLog.Count, "a log kept empty isn't begun again from the milestones");
    }

    [Test]
    public void AnOlderSave_CarriesOverTheNewestMilestones_AsManyAsTheLogKeeps()
    {
        var home = new SettlementState();
        int most = HavenLog.MostKept;
        for (int day = 0; day < most + 3; day++)
        {
            home.RecordMoment(new HavenMoment { Day = day, Title = "Moment " + day });
        }

        SettlementSaveData data = SaveMapper.ToData(home);
        data.homeLog.Clear();
        data.homeLogKept = false;
        SettlementState old = RoundTrip(data);

        Assert.AreEqual(most, old.HomeLog.Count);
        Assert.AreEqual(most + 2, old.HomeLog[0].Day, "the newest on top");
        Assert.AreEqual(3, old.HomeLog[old.HomeLog.Count - 1].Day, "the oldest that fit; the three before it are in the Chronicle only");
    }

    [Test]
    public void TheHostsWorld_SentToAGuest_CarriesNoHomeLog_NorBeginsOneFromTheHostsMilestones()
    {
        // A guest's Chronicle reads the mirror of the host's Haven (GameSession.Here): the world sent on joining (HavenShare.SendWorld)
        // is all a guest has of it until the settlement next changes, so the host's lines must not be in it.
        var host = new SettlementState();
        host.RecordMoment(new HavenMoment { Day = 2, Title = "Hamlet", Line = "Someone lives here now.", Picture = "rank", Key = "rank:1" });
        HavenLog.Add(host, new HavenLog.Entry("The Smithy was raised.", "Hammer", new Vector3(3f, 0f, 7f), true, 2, 9f));
        HavenLog.Add(host, new HavenLog.Entry("Not enough to eat at breakfast for Tor.", "Pot", Vector3.zero, false, 3, 6f));
        var full = new SaveData { scene = HavenVisit.HavenScene, settlement = SaveMapper.ToData(host) };

        SaveData world = HavenVisit.WorldOf(full, hostIsHome: true);

        Assert.AreEqual(2, full.settlement.homeLog.Count, "the host's own game keeps its log");
        Assert.IsNotNull(world.settlement, "the Haven itself is sent");
        Assert.AreEqual(1, world.settlement.chronicle.Count, "its milestones among it");
        Assert.AreEqual(0, world.settlement.homeLog.Count, "the host's lines stay the host's");
        Assert.AreEqual(0, RoundTrip(world.settlement).HomeLog.Count, "and the guest's copy doesn't begin one from the host's milestones");
    }

    [Test]
    public void AMilestone_ReadsAsALine()
    {
        Assert.AreEqual("Hamlet: Someone lives here now.", HavenLog.LineOf(new HavenMoment { Title = "Hamlet", Line = "Someone lives here now." }));
        Assert.AreEqual("The Breach Is Beaten Back.", HavenLog.LineOf(new HavenMoment { Title = "The Breach Is Beaten Back" }));
    }

    [Test]
    public void AMilestoneWhoseCallerLogsItself_HasItsOwnLineInTheLog()
    {
        // HavenMilestones.Mark writes each milestone into the home log unless its caller says it wrote its own line (logged: true): such a
        // caller must write one, or the milestone is missing from the log.
        int callers = 0;
        var silent = new List<string>();
        foreach ((string path, string source) in ConventionTests.RuntimeScripts())
        {
            if (!Regex.IsMatch(source, @"HavenMilestones\.Mark\([^;]*logged:\s*true"))
            {
                continue;
            }

            callers++;
            if (!source.Contains("HavenLog.Note("))
            {
                silent.Add(path);
            }
        }

        Assert.Greater(callers, 0, "a building raised and an oath sworn write their own lines");
        CollectionAssert.IsEmpty(silent, "logged: true, but no line of its own in the home log");
    }

    [Test]
    public void PeoplesNews_GoesIntoTheHomeLog_AsItIsTold()
    {
        SettlementState home = GameSession.Home;
        var before = new List<HavenLog.Entry>(home.HomeLog);
        PeopleNews.ForgetGame();
        try
        {
            // From an empty log: the session's own is shared by every test that tells news, and full at Log Lines it only turns over.
            home.RestoreHomeLog(new List<HavenLog.Entry>());
            PeopleNews.Tell("Hild and Gunnar are friends now.", MessageKind.Gain);
            PeopleNews.Tell("Tor has a passion to grow: talk to them.", MessageKind.Gain, "Spark");

            Assert.AreEqual(2, home.HomeLog.Count, "each piece, told away from home, is in the log at once");
            Assert.AreEqual("Hild and Gunnar are friends now.", home.HomeLog[1].Words);
            Assert.AreEqual("Tor has a passion to grow: talk to them.", home.HomeLog[0].Words);
            Assert.AreEqual("Spark", home.HomeLog[0].Icon, "with the picture it was told with");
            Assert.AreEqual(PeopleNews.LogIcon, home.HomeLog[1].Icon, "the people's own picture by default");
            Assert.AreEqual(2, PeopleNews.TakeAway(5).Count, "and still kept for the homecoming card");
        }
        finally
        {
            PeopleNews.ForgetGame();
            home.RestoreHomeLog(before);
        }
    }

    [Test]
    public void TheHomecoming_LogsWhatHappenedAway_InTheCardsOrder_NotItsAdvice()
    {
        SettlementState home = GameSession.Home;
        var before = new List<HavenLog.Entry>(home.HomeLog);
        try
        {
            // From an empty log, as above.
            home.RestoreHomeLog(new List<HavenLog.Entry>());
            var lines = new List<string>
            {
                "A trader passed the gate and left you 3 Iron Bar.",
                "Within reach: Stabilized. Everything it takes is home: strengthen it at the portal.",
                "Ready at the Smithy: 2 Iron Bar.",
            };
            var happened = new List<string> { lines[0], lines[2], "Cut for room: not on the card." };
            Homecoming.Log(lines, happened);

            Assert.AreEqual(2, home.HomeLog.Count, "what happened, as the card shows it; its advice stays on the card");
            Assert.AreEqual(lines[0], home.HomeLog[0].Words, "the card's first line on top");
            Assert.AreEqual(lines[2], home.HomeLog[1].Words);
            Assert.IsFalse(home.HomeLog.Any(entry => entry.Words == lines[1] || entry.Words == happened[2]));
        }
        finally
        {
            home.RestoreHomeLog(before);
        }
    }

    [Test]
    public void TheChronicle_OpensOnLately_TheLogsLastFewDays()
    {
        var home = new SettlementState();
        home.RestoreDays(20);
        int days = KeeperViewSettings.Current.LatelyDays;
        // A line on each of the last days and a little before, the oldest first.
        for (int day = 20 - days - 2; day <= 20; day++)
        {
            HavenLog.Add(home, new HavenLog.Entry("On day " + day, "Star", Vector3.zero, false, day, 9f));
        }

        List<HavenShelf> shelves = HavenChronicle.Read(home, null);
        Assert.Greater(shelves.Count, 0);
        HavenShelf lately = shelves[0];
        Assert.AreEqual(HavenLog.LatelyShelf, lately.Title, "the Chronicle's top shelf");
        Assert.AreEqual(days, lately.Entries.Count, "today and the days before it, as many as Lately Days");
        Assert.AreEqual("On day 20", lately.Entries[0].Name, "newest first");
        Assert.IsTrue(lately.Entries.All(entry => entry.Name != "On day " + (20 - days)), "nothing from before");

        Assert.AreEqual(0, HavenChronicle.Read(new SettlementState(), null).Count, "an empty log and no milestones: no shelf at all");
    }

    [Test]
    public void TheJournalsAtHome_ShowsTheWholeLog_WithWhen()
    {
        var home = new SettlementState();
        HavenLog.Add(home, new HavenLog.Entry("Long ago.", "Star", Vector3.zero, false, 1, 8f));
        HavenLog.Add(home, new HavenLog.Entry("Today.", "Hammer", Vector3.zero, false, 30, 15f));
        HavenShelf shelf = HavenLog.Shelf(HavenLog.AtHomeShelf, home.HomeLog);
        Assert.AreEqual(home.HomeLog.Count, shelf.Entries.Count);
        Assert.AreEqual("Today.", shelf.Entries[0].Name);
        Assert.AreEqual(HavenLog.When(home.HomeLog[0]), shelf.Entries[0].Line);
        Assert.AreNotEqual(shelf.Entries[0].Key, shelf.Entries[1].Key, "each line its own, for the list to keep the one chosen");
    }

    [Test]
    public void NoTwoWindows_HaveATabOfOneName_ThatMeansDifferentThings()
    {
        // Haven › Raids (what the base does for raids) and Journal › Raids (the raids behind you) meant different things (coop-12).
        IReadOnlyList<string> haven = HavenWindow.TabNames;
        IReadOnlyList<string> journal = JournalWindow.TabNames;
        Assert.Greater(haven.Count, 0);
        Assert.Greater(journal.Count, 0);
        CollectionAssert.IsEmpty(haven.Intersect(journal).ToList(), "a tab named alike in the Haven window and the journal");
    }
}
