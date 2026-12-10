using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class CompanionBondTests
{
    private static readonly List<CompanionBondRank> Ranks = new List<CompanionBondRank>
    {
        new CompanionBondRank { name = "Trusted", raids = 3 },
        new CompanionBondRank { name = "Sworn", raids = 8 },
    };

    [TestCase(0, null)]
    [TestCase(2, null)]
    [TestCase(3, "Trusted")]
    [TestCase(7, "Trusted")]
    [TestCase(8, "Sworn")]
    [TestCase(30, "Sworn")]
    public void RaidsTogetherMakeARank(int raids, string rank)
    {
        Assert.AreEqual(rank, CompanionBond.RankFor(raids, Ranks)?.name);
    }

    [Test]
    public void TheBiggestThingIsWhatStays()
    {
        Assert.AreEqual(CompanionMemory.BossBeaten, CompanionBond.Remember(false, 1, 3, true, 5f, 9));
        Assert.AreEqual(CompanionMemory.HelpedUp, CompanionBond.Remember(false, 0, 1, true, 5f, 9));
        Assert.AreEqual(CompanionMemory.Failed, CompanionBond.Remember(false, 0, 0, true, 5f, 9));
        Assert.AreEqual(CompanionMemory.RoseInRank, CompanionBond.Remember(true, 0, 0, true, 5f, 9));
        Assert.AreEqual(CompanionMemory.CloseCall, CompanionBond.Remember(true, 0, 0, false, 30f, 9));
        Assert.AreEqual(CompanionMemory.HardFight, CompanionBond.Remember(true, 0, 0, false, 500f, 9));
        Assert.AreEqual(CompanionMemory.None, CompanionBond.Remember(true, 0, 0, false, 500f, 1), "A quiet raid leaves nothing to say");
    }

    [Test]
    public void TheirOwnWordsComeFirstAndStayTheSame()
    {
        var own = new List<CompanionMemoryLines> { new CompanionMemoryLines { kind = CompanionMemory.HelpedUp, lines = new[] { "mine" } } };
        var general = new List<CompanionMemoryLines>
        {
            new CompanionMemoryLines { kind = CompanionMemory.HelpedUp, lines = new[] { "theirs" } },
            new CompanionMemoryLines { kind = CompanionMemory.Failed, lines = new[] { "a", "b", "c" } },
        };

        Assert.AreEqual("mine", CompanionBond.LineFor(CompanionMemory.HelpedUp, "x", own, general));
        string once = CompanionBond.LineFor(CompanionMemory.Failed, "sigrid", own, general);
        Assert.AreEqual(once, CompanionBond.LineFor(CompanionMemory.Failed, "sigrid", own, general));
        Assert.IsNull(CompanionBond.LineFor(CompanionMemory.None, "x", own, general));
    }

    // ----- Bond rank lines (Docs/BondRankUpLines_2026-12-10.md, the user's answers of 2026-12-10) -----

    [Test]
    public void TheRankPicksTheirOwnLine_AndTheGeneralLineKeepsItsStablePick()
    {
        var own = new List<CompanionMemoryLines>
        {
            new CompanionMemoryLines { kind = CompanionMemory.HelpedUp, lines = new[] { "helped" } },
            new CompanionMemoryLines { kind = CompanionMemory.RoseInRank, lines = new[] { "trusted", "sworn" } },
        };
        var trustedOnly = new List<CompanionMemoryLines> { new CompanionMemoryLines { kind = CompanionMemory.RoseInRank, lines = new[] { "trusted", " " } } };
        var general = new List<CompanionMemoryLines> { new CompanionMemoryLines { kind = CompanionMemory.RoseInRank, lines = new[] { "a", "b", "c" } } };
        int stableFirst = 0, stableSecond = 0;
        foreach (string id in new[] { "a", "b", "c", "d", "expedition.sigrid", "settler.hild" })
        {
            Assert.AreEqual("trusted", CompanionBond.RankLineFor(0, id, own, general), id);
            Assert.AreEqual("sworn", CompanionBond.RankLineFor(1, id, own, general), id);
            string stable = CompanionBond.LineFor(CompanionMemory.RoseInRank, id, null, general);
            Assert.IsNotNull(stable);
            Assert.AreEqual(stable, CompanionBond.RankLineFor(0, id, null, general), "no own line: the general one, kept per person");
            Assert.AreEqual(stable, CompanionBond.RankLineFor(1, id, null, general), "the same at every rank");
            Assert.AreEqual(stable, CompanionBond.RankLineFor(1, id, trustedOnly, general), "a rank their own list leaves blank: the general one");
            Assert.AreEqual(stable, CompanionBond.RankLineFor(2, id, own, general), "a rank past their own list: the general one");
            if (CompanionBond.StableIndex(id, 2) == 0)
            {
                stableFirst++;
            }
            else
            {
                stableSecond++;
            }
        }

        Assert.Greater(stableFirst, 0, "someone whose stable pick is Lines 0 still says Lines 1 at Sworn");
        Assert.Greater(stableSecond, 0, "and someone whose stable pick is Lines 1 still says Lines 0 at Trusted");
        Assert.IsNull(CompanionBond.RankLineFor(0, "x", null, null));
    }

    [Test]
    public void ARankReached_IsSaidInTheirOwnWords_AtTheNextTalk_BeforeTheRaidsMemory_WhateverRaisedIt()
    {
        IReadOnlyList<CompanionBondRank> ranks = BondRanks();
        SettlementSettings settings = SettlementSettings.Current;
        ResidentDefinition who = Speaker("probe.rank");
        Assert.AreEqual(0, CompanionBond.StableIndex(who.Id, 2), "a stable pick would say the Trusted line at Sworn as well");
        try
        {
            var home = new SettlementState();
            home.AddResident(who);
            ResidentRecord record = home.Find(who);
            record.Memory = CompanionMemory.HardFight;
            Assert.IsTrue(PeopleBond.Grow(record, ranks[0].raids, "gift"), "a gift, not a raid");
            Assert.AreEqual("trusted words", ResidentNpc.Remembered(record, settings));
            Assert.AreEqual("hard words", ResidentNpc.Remembered(record, settings), "the raid's memory waits for the talk after");
            Assert.IsNull(ResidentNpc.Remembered(record, settings), "each once");

            Assert.IsTrue(PeopleBond.Grow(record, ranks[1].raids - record.Bond, "wish met"));
            Assert.AreEqual("sworn words", ResidentNpc.Remembered(record, settings), "the rank picks the line");
            Assert.IsNull(ResidentNpc.Remembered(record, settings));

            var jumped = new SettlementState();
            jumped.AddResident(who);
            ResidentRecord twice = jumped.Find(who);
            Assert.IsTrue(PeopleBond.Grow(twice, ranks[1].raids, "one great deed"));
            Assert.AreEqual("trusted words", ResidentNpc.Remembered(twice, settings), "a bond that jumped two ranks: the lower first");
            Assert.AreEqual("sworn words", ResidentNpc.Remembered(twice, settings), "then the higher, at the next talk");
            Assert.IsNull(ResidentNpc.Remembered(twice, settings));
        }
        finally
        {
            Object.DestroyImmediate(who);
        }
    }

    [Test]
    public void ARaidThatReachesARank_SaysTheRanksLineFirst_AndKeepsItsOwnMemoryForTheTalkAfter()
    {
        IReadOnlyList<CompanionBondRank> ranks = BondRanks();
        SettlementSettings settings = SettlementSettings.Current;
        float raid = PeopleSettings.Current.BondRaid;
        Assert.Greater(raid, 0f);
        ResidentDefinition who = Speaker("probe.rank");
        try
        {
            var home = new SettlementState();
            home.AddResident(who);
            ResidentRecord record = home.Find(who);
            PeopleBond.Grow(record, ranks[0].raids - raid, "probe: one raid short");
            Assert.IsNull(PeopleBond.Rank(record));
            Assert.IsTrue(home.RecordRaidAlong(who, ranks, true, 0, 0, 500f, 9), "this raid reaches the first rank");
            Assert.AreEqual(CompanionMemory.HardFight, record.Memory, "the raid's own memory is kept, not taken by the rank");
            CollectionAssert.Contains(record.Remembers, CompanionMemory.RoseInRank, "what they went through together still counts the rank");
            Assert.AreEqual("trusted words", ResidentNpc.Remembered(record, settings));
            Assert.AreEqual("hard words", ResidentNpc.Remembered(record, settings));
            Assert.IsNull(ResidentNpc.Remembered(record, settings));
        }
        finally
        {
            Object.DestroyImmediate(who);
        }
    }

    [Test]
    public void FoundAgain_EachRanksLineIsSaidOncePerPerson()
    {
        IReadOnlyList<CompanionBondRank> ranks = BondRanks();
        SettlementSettings settings = SettlementSettings.Current;
        ResidentDefinition who = Speaker("probe.rank");
        try
        {
            var home = new SettlementState();
            home.AddResident(who);
            ResidentRecord record = home.Find(who);
            PeopleBond.Grow(record, ranks[0].raids, "gift");
            Assert.AreEqual("trusted words", ResidentNpc.Remembered(record, settings));
            // Sworn is reached, and the forest takes them before they say it.
            PeopleBond.Grow(record, ranks[1].raids - record.Bond, "gift");
            Assert.IsTrue(PeopleBond.OwesRankLine(record, ranks[1]));
            home.LoseResident(who, "probe");
            Assert.IsTrue(home.FindAgain(who));
            ResidentRecord again = home.Find(who);
            Assert.IsFalse(PeopleBond.OwesRankLine(again, ranks[1]), "a stranger owes nothing until they climb back to it");

            PeopleBond.Grow(again, ranks[1].raids, "back all the way");
            var heard = new List<string>();
            for (int talk = 0; talk < 4; talk++)
            {
                heard.Add(ResidentNpc.Remembered(again, settings));
            }

            CollectionAssert.DoesNotContain(heard, "trusted words", "said before the forest: never again");
            Assert.AreEqual(1, heard.FindAll(line => line == "sworn words").Count, "owed when the forest took them: said once, back at the rank");
        }
        finally
        {
            Object.DestroyImmediate(who);
        }
    }

    [Test]
    public void AnOldSavesRankMemory_IsSaidAsTheRankPicksIt_AndNoHeldRankOwesALine()
    {
        IReadOnlyList<CompanionBondRank> ranks = BondRanks();
        SettlementSettings settings = SettlementSettings.Current;
        ResidentDefinition who = Speaker("probe.rank");
        try
        {
            var home = new SettlementState();
            home.AddResident(who);
            ResidentRecord record = home.Find(who);
            // As a save from before rank lines loads it: Sworn held, no line deeds, and the raid that rose into it not yet talked of.
            record.Bond = ranks[1].raids;
            record.Memory = CompanionMemory.RoseInRank;
            PeopleBond.SettleRankLinesOnLoad(record);
            Assert.AreEqual(CompanionMemory.None, record.Memory, "the memory is now the held rank's line");
            Assert.AreEqual(PeopleBond.RankLineSaid, record.DeedOf(PeopleBond.RankLineDeed(ranks[0])), "Trusted, held before: counted as said");
            Assert.IsTrue(PeopleBond.OwesRankLine(record, ranks[1]), "Sworn, the rank the memory was of: owed");
            PeopleBond.SettleRankLinesOnLoad(record);
            Assert.IsTrue(PeopleBond.OwesRankLine(record, ranks[1]), "loaded again before the talk: still owed, not counted as said");
            Assert.AreEqual(0, PeopleBond.CountReachedRankLinesSaid(record), "and nothing more counted");
            CollectionAssert.AreEqual(new[] { "sworn words", null, null }, Talks(record, settings, 3), "the old memory, in the held rank's line, once");
        }
        finally
        {
            Object.DestroyImmediate(who);
        }
    }

    // Review of 2026-12-10: an old save's Rose In Rank memory was said at the talk in the line of the rank held then, so a bond that rose
    // to Sworn before that talk said Sworn's line twice and Trusted's never. Turned into the rank's owed line on load, each rank says its
    // own line once, lowest first, however the bond rises before the talk and whatever the cheat owes again.
    [Test]
    public void AnOldSavesRankMemory_ThenSwornBeforeTheTalk_SaysTrustedThenSworn_EachOnce()
    {
        IReadOnlyList<CompanionBondRank> ranks = BondRanks();
        SettlementSettings settings = SettlementSettings.Current;
        ResidentDefinition who = Speaker("probe.rank");
        try
        {
            var home = new SettlementState();
            home.AddResident(who);
            ResidentRecord record = home.Find(who);
            // An old save: Trusted crossed on the last raid, not talked of yet.
            record.Bond = ranks[0].raids;
            record.Memory = CompanionMemory.RoseInRank;
            PeopleBond.SettleRankLinesOnLoad(record);
            Assert.IsTrue(PeopleBond.OwesRankLine(record, ranks[0]), "the rank the memory was of owes its line");
            Assert.IsTrue(PeopleBond.Grow(record, ranks[1].raids - record.Bond, "gifts and wishes"), "Sworn before the next talk");
            CollectionAssert.AreEqual(new[] { "trusted words", "sworn words", null }, Talks(record, settings, 3), "Trusted's own line, then Sworn's, each once");
            Assert.AreEqual(2, PeopleBond.OweHeldRankLinesAgain(record), "the cheat: both held ranks owe again");
            CollectionAssert.AreEqual(new[] { "trusted words", "sworn words", null }, Talks(record, settings, 3), "heard again, each once");

            // The cheat on someone whose Rose In Rank memory still waits (Rank Line Each Rank turned on since the load): the memory goes,
            // or the rank would be said once more after its own line.
            var later = new SettlementState();
            later.AddResident(who);
            ResidentRecord waiting = later.Find(who);
            waiting.Bond = ranks[0].raids;
            waiting.Memory = CompanionMemory.RoseInRank;
            Assert.AreEqual(1, PeopleBond.OweHeldRankLinesAgain(waiting));
            Assert.AreEqual(CompanionMemory.None, waiting.Memory);
            CollectionAssert.AreEqual(new[] { "trusted words", null }, Talks(waiting, settings, 2));
        }
        finally
        {
            Object.DestroyImmediate(who);
        }
    }

    private static List<string> Talks(ResidentRecord record, SettlementSettings settings, int count)
    {
        var heard = new List<string>();
        for (int talk = 0; talk < count; talk++)
        {
            heard.Add(ResidentNpc.Remembered(record, settings));
        }

        return heard;
    }

    private static IReadOnlyList<CompanionBondRank> BondRanks()
    {
        IReadOnlyList<CompanionBondRank> ranks = SettlementSettings.Current.BondRanks;
        Assert.Greater(ranks.Count, 1, "Trusted and Sworn");
        Assert.IsTrue(PeopleSettings.Current.RankLineEachRank, "the shipped rule: a line for each rank");
        return ranks;
    }

    // Someone with their own words: Rose In Rank (Lines 0 at Trusted, 1 at Sworn) and a Hard Fight line.
    private static ResidentDefinition Speaker(string id)
    {
        var who = ScriptableObject.CreateInstance<ResidentDefinition>();
        who.name = id;
        var data = new SerializedObject(who);
        data.FindProperty("id").stringValue = id;
        SerializedProperty entries = data.FindProperty("memoryLines");
        entries.arraySize = 2;
        SetLines(entries.GetArrayElementAtIndex(0), CompanionMemory.RoseInRank, "trusted words", "sworn words");
        SetLines(entries.GetArrayElementAtIndex(1), CompanionMemory.HardFight, "hard words");
        data.ApplyModifiedPropertiesWithoutUndo();
        return who;
    }

    private static void SetLines(SerializedProperty entry, CompanionMemory kind, params string[] said)
    {
        entry.FindPropertyRelative("kind").intValue = (int)kind;
        SerializedProperty lines = entry.FindPropertyRelative("lines");
        lines.arraySize = said.Length;
        for (int i = 0; i < said.Length; i++)
        {
            lines.GetArrayElementAtIndex(i).stringValue = said[i];
        }
    }

    [Test]
    public void ARaidTogetherGrowsTheBond()
    {
        var settlement = new SettlementState();
        var sigrid = ScriptableObject.CreateInstance<ResidentDefinition>();
        settlement.AddResident(sigrid);
        Assert.IsFalse(settlement.RecordRaidAlong(sigrid, Ranks, true, 0, 0, 500f, 2));
        Assert.IsFalse(settlement.RecordRaidAlong(sigrid, Ranks, true, 0, 0, 500f, 2));
        Assert.IsTrue(settlement.RecordRaidAlong(sigrid, Ranks, true, 0, 1, 500f, 3), "The third reaches Trusted");
        ResidentRecord record = settlement.Find(sigrid);
        Assert.AreEqual(3, record.RaidsAlong);
        Assert.AreEqual(7, record.KillsAlong);
        Assert.AreEqual(1, record.TimesHelpedUp);
        Assert.AreEqual(CompanionMemory.HelpedUp, record.Memory);
        Object.DestroyImmediate(sigrid);
    }

    [Test]
    public void ACairnRemembersHowLong()
    {
        var settlement = new SettlementState();
        var sigrid = ScriptableObject.CreateInstance<ResidentDefinition>();
        settlement.AddResident(sigrid);
        settlement.RecordRaidAlong(sigrid, Ranks, true, 0, 0, 500f, 0);
        settlement.RecordRaidAlong(sigrid, Ranks, true, 0, 0, 500f, 0);
        settlement.LoseResident(sigrid, "There");
        Assert.AreEqual(2, settlement.Fallen[0].RaidsAlong);
        Object.DestroyImmediate(sigrid);
    }

    [Test]
    public void TheDataIsThere()
    {
        IReadOnlyList<CompanionBondRank> ranks = SettlementSettings.Current.BondRanks;
        Assert.IsNotEmpty(ranks);
        for (int i = 1; i < ranks.Count; i++)
        {
            Assert.Greater(ranks[i].raids, ranks[i - 1].raids, $"{ranks[i].name} takes more raids together than {ranks[i - 1].name}");
        }

        Assert.IsNotEmpty(SettlementSettings.Current.MemoryLines);
        var sigrid = AssetDatabase.LoadAssetAtPath<ResidentDefinition>("Assets/_Project/Data/Prologue/Residents/Sigrid.asset");
        Assert.IsNotEmpty(sigrid.MemoryLines);
    }
}
