using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Raid callings (Docs/RaidCompanionsResearch_2026-12-04.md, the user's "as recommended" of 2026-12-04): everyone who goes along brings a
/// role of their own with a signature from the first raid, Trusted asks a pick, the forest keeps the picks but not the rank, and lore comes
/// from the kills counted along. Rules tested on the shipped people and settings, their numbers read back.
/// </summary>
public sealed class CompanionCallingsTests
{
    private static IEnumerable<ResidentDefinition> GoingAlong() => AssetDatabase.FindAssets("t:ResidentDefinition")
        .Select(guid => AssetDatabase.LoadAssetAtPath<ResidentDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
        .Where(one => one != null && one.RaidCompanion != null);

    private static int Trusted => SettlementSettings.Current.BondRanks[0].raids;
    private static int Sworn => SettlementSettings.Current.BondRanks[1].raids;

    [Test]
    public void EveryoneWhoGoesAlong_BringsAKnack_ASignature_AndBothSidesOfEachPick()
    {
        int people = 0;
        foreach (ResidentDefinition who in GoingAlong())
        {
            CompanionCalling calling = who.RaidCalling;
            Assert.IsNotNull(calling, $"{who.name} goes along with no calling");
            Assert.IsTrue(calling.Knack.IsSet, $"{who.name}'s knack");
            Assert.IsNotNull(calling.Signature, $"{who.name}'s signature");
            Assert.IsTrue(calling.HasPick(CompanionPickTier.Trusted) && calling.HasPick(CompanionPickTier.Sworn), $"{who.name}'s picks");
            foreach (CompanionPickTier tier in new[] { CompanionPickTier.Trusted, CompanionPickTier.Sworn })
            {
                Assert.Greater(calling.Pick(tier, false).effects.Count, 0, $"{who.name} {tier} first side does nothing");
                Assert.Greater(calling.Pick(tier, true).effects.Count, 0, $"{who.name} {tier} second side does nothing");
            }

            people++;
        }

        Assert.Greater(people, 0);
    }

    [Test]
    public void WhoYouBring_IsAChoice_NoTwoShareASignature_AndThereAreSeveralStyles()
    {
        var signatures = new HashSet<CompanionSignature>();
        var styles = new HashSet<CompanionDefinition>();
        int people = 0;
        foreach (ResidentDefinition who in GoingAlong())
        {
            Assert.IsTrue(signatures.Add(who.RaidCalling.Signature), $"{who.name} shares a signature");
            styles.Add(who.RaidCompanion);
            people++;
        }

        Assert.Greater(people, 1);
        // Two kinds for eleven people was the problem this fixed (the research's §1).
        Assert.GreaterOrEqual(styles.Count, 4);
    }

    [Test]
    public void TheSignature_IsTheirsFromTheFirstRaid_AndTrustedAsksAPick_MadeOnce()
    {
        ResidentDefinition who = GoingAlong().First();
        var record = new ResidentRecord(who);
        Assert.IsTrue(CompanionCallings.HasSignature(record), "from the first raid along");
        Assert.AreEqual(0, CompanionCallings.OwedCount(record), "no pick before Trusted");
        Assert.IsFalse(CompanionCallings.Holds(record, CompanionPickTier.Trusted));

        record.Bond = Trusted;
        Assert.IsTrue(CompanionCallings.HasSignature(record));
        Assert.IsTrue(CompanionCallings.IsOwed(record, CompanionPickTier.Trusted));
        Assert.IsFalse(CompanionCallings.IsOwed(record, CompanionPickTier.Sworn), "Sworn's pick waits for Sworn");

        Assert.IsTrue(CompanionCallings.Choose(record, CompanionPickTier.Trusted, true));
        Assert.AreEqual(2, CompanionCallings.Picked(record, CompanionPickTier.Trusted));
        Assert.AreSame(who.RaidCalling.Pick(CompanionPickTier.Trusted, true), CompanionCallings.PickMade(record, CompanionPickTier.Trusted));
        Assert.IsFalse(CompanionCallings.Choose(record, CompanionPickTier.Trusted, false), "A pick is made once");
        Assert.AreEqual(2, CompanionCallings.Picked(record, CompanionPickTier.Trusted));
    }

    [Test]
    public void FoundAgain_KeepsThePicks_ButTheTrustedPickWaitsForTrustedAgain()
    {
        ResidentDefinition who = GoingAlong().First();
        var home = new SettlementState();
        home.AddResident(who);
        ResidentRecord record = home.Find(who);
        record.Bond = Sworn;
        Assert.IsTrue(CompanionCallings.Choose(record, CompanionPickTier.Trusted, false));
        Assert.IsTrue(CompanionCallings.Choose(record, CompanionPickTier.Sworn, false));

        home.LoseResident(who, "the test");
        Assert.IsTrue(home.FindAgain(who));
        ResidentRecord found = home.Find(who);

        Assert.AreEqual(1, CompanionCallings.Picked(found, CompanionPickTier.Trusted), "the forest keeps the Trusted pick");
        Assert.AreEqual(1, CompanionCallings.Picked(found, CompanionPickTier.Sworn), "the forest keeps the Sworn pick");
        Assert.IsTrue(CompanionCallings.HasSignature(found), "the signature stays: only its pick waits");
        Assert.AreEqual(0, CompanionCallings.OwedCount(found), "nothing is owed twice");
        // Only the Sworn pick (how they fight) counts while the rank is lost.
        List<CompanionPickEffect> counted = CompanionCallings.Effects(found).ToList();
        CollectionAssert.AreEqual(who.RaidCalling.Pick(CompanionPickTier.Sworn, false).effects, counted);

        found.Bond = Trusted;
        Assert.IsTrue(CompanionCallings.HasSignature(found));
        Assert.AreEqual(who.RaidCalling.Pick(CompanionPickTier.Trusted, false).effects.Count + counted.Count, CompanionCallings.Effects(found).Count());
    }

    [Test]
    public void CreatureLore_ComesAtTheSettingsKills_AndSoonerWithLoreFaster()
    {
        CompanionCallingSettings settings = CompanionCallingSettings.Current;
        Assert.Greater(settings.LoreLevels, 1);
        for (int level = 1; level <= settings.LoreLevels; level++)
        {
            int kills = settings.LoreKills(level);
            Assert.AreEqual(level - 1, CompanionCallings.LoreLevel(kills - 1, 0f), $"one short of level {level}");
            Assert.AreEqual(level, CompanionCallings.LoreLevel(kills, 0f), $"at level {level}'s kills");
            // Lore Faster reaches each level on fewer kills, and on no more than half again rounded up.
            int sooner = 0;
            while (CompanionCallings.LoreLevel(sooner, 0.5f) < level)
            {
                sooner++;
            }

            Assert.Less(sooner, kills, $"Lore Faster brings level {level} sooner");
            Assert.LessOrEqual(sooner, kills / 2 + 1, $"Lore Faster 0.5 halves level {level}'s kills");
        }

        // Written as a raid writes it (ResidentMarks.AfterRaid from the companion's KillsBy), so the keys must agree.
        var record = new ResidentRecord(GoingAlong().First());
        var facts = new RaidFacts
        {
            Extracted = true, KillsBy = new Dictionary<string, int> { { "test_wolf", settings.LoreKills(settings.LoreLevels) } }, DownedBy = new List<string>(),
        };
        ResidentMarks.AfterRaid(record, facts, () => 1f);
        Assert.AreEqual(settings.LoreLevels, CompanionCallings.LoreOf(record, "test_wolf"));
        Assert.AreEqual(0, CompanionCallings.LoreOf(record, "test_bear"));
        Assert.Greater(CompanionCallings.LoreDamage(record, "test_wolf"), CompanionCallings.LoreDamage(record, "test_bear"));
        Assert.AreEqual(("test_wolf", settings.LoreLevels), CompanionCallings.Known(record).Single());
    }

    [Test]
    public void AStand_IsOnlyForTheOathbound()
    {
        ResidentDefinition who = GoingAlong().FirstOrDefault(one => one.RaidCalling.Stand != null);
        Assert.IsNotNull(who, "no calling has a stand");
        var record = new ResidentRecord(who) { Bond = CompanionCallingSettings.Current.OathBond };
        Assert.IsFalse(CompanionCallings.HasStand(record), "the bond alone doesn't make an oath");
        record.AddDeed(CompanionCallings.OathDeed, 1);
        Assert.IsTrue(CompanionCallings.HasStand(record));
        record.Bond = CompanionCallingSettings.Current.OathBond - 1f;
        Assert.IsFalse(CompanionCallings.HasStand(record), "the quest alone doesn't either");
    }

    [Test]
    public void TheOath_IsSwornOnce_AndKeptWhenTheBondComes()
    {
        ResidentDefinition who = GoingAlong().First(one => one.RaidCalling.Stand != null);
        var record = new ResidentRecord(who) { Bond = 1f };
        Assert.IsTrue(CompanionCallings.Swear(record, null));
        Assert.IsFalse(CompanionCallings.Swear(record, null), "sworn once");
        Assert.IsFalse(CompanionCallings.HasStand(record), "the bond isn't there yet");
        Assert.AreEqual(0, record.DeedOf(CompanionCallings.ToldDeed), "nothing told before the bond");

        record.Bond = CompanionCallingSettings.Current.OathBond;
        CompanionCallings.KeepOath(record, null);
        Assert.IsTrue(CompanionCallings.HasStand(record));
        Assert.AreEqual(1, record.DeedOf(CompanionCallings.ToldDeed));
        CompanionCallings.KeepOath(record, null);
        Assert.AreEqual(1, record.DeedOf(CompanionCallings.ToldDeed), "told once");
    }

    // The three personal quests (the research's §8, built 2026-12-05 on the user's "do all recommended"): each is offered by its person only
    // once they are Sworn (QuestDefinition › Bond With), swears the oath when done, and their calling has an heirloom to give.
    private static IEnumerable<QuestDefinition> OwnQuests() => AssetDatabase.FindAssets("t:QuestDefinition")
        .Select(guid => AssetDatabase.LoadAssetAtPath<QuestDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
        .Where(quest => quest != null && quest.RewardOath);

    [Test]
    public void TheirOwnQuest_IsOfferedAtSworn_SwearsTheOath_AndTheyHaveAnHeirloom()
    {
        int quests = 0;
        foreach (QuestDefinition quest in OwnQuests())
        {
            Assert.IsTrue(quest.AsksBond, $"{quest.name} swears an oath but asks no bond");
            ResidentDefinition who = quest.BondWith;
            Assert.AreSame(who, QuestManager.SwornBy(quest), $"{quest.name} swears the oath of the one it is offered by");
            Assert.AreEqual(Sworn, quest.BondAtLeast, 0.001f, $"{quest.name} opens at Sworn");
            Assert.Less(quest.BondAtLeast, CompanionCallingSettings.Current.OathBond, "the oath's bond comes after the quest is offered");
            Assert.IsTrue(who.RaidCalling != null && who.RaidCalling.Stand != null, $"{who.name}'s oath opens a stand");
            Assert.IsNotNull(who.RaidCalling.Heirloom, $"{who.name} has an heirloom to give");
            Assert.AreNotEqual(ArmorSlot.None, who.RaidCalling.Heirloom.ArmorSlot, $"{who.name}'s heirloom is worn");
            Assert.IsTrue(who.SideQuests.Any(offer => offer.Quest == quest), $"{who.name} offers {quest.name} in talk");
            quests++;
        }

        Assert.AreEqual(3, quests, "Eirik's, Ingrid's and Runa's");

        QuestDefinition own = OwnQuests().First();
        GameSession.StartNewGame();
        Assert.IsFalse(QuestLog.BondMet(own), "nobody home yet: no bond to give");
        GameSession.Home.AddResident(own.BondWith);
        ResidentRecord record = HavenPeople.RecordOf(own.BondWith.Id);
        record.Bond = Sworn - 1;
        Assert.IsFalse(QuestLog.BondMet(own), "Trusted is not enough");
        record.Bond = Sworn;
        Assert.IsTrue(QuestLog.BondMet(own));

        // A thief never runs off with what can't be had again (the Play check of 2026-12-05).
        ItemDefinition heirloom = own.BondWith.RaidCalling.Heirloom;
        Assert.IsFalse(MonsterAI.CanLift(heirloom), "an heirloom of someone at home");
        Assert.IsFalse(MonsterAI.CanLift(own.Objectives[0].Item), "the quest's keepsake");
        Assert.IsTrue(MonsterAI.CanLift(AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Project/Data/Items/Jewelry/TuskRing.asset")),
            "ordinary jewellery is still fair game");
        GameSession.StartNewGame();
    }

    // Ingrid's "come home alive" (QuestObjective › Complete Raids › Person): only a raid she came home from counts.
    [Test]
    public void ARaidWithSomeoneAlong_CountsOnlyWhenTheyCameHome()
    {
        ResidentDefinition[] two = GoingAlong().Take(2).ToArray();
        QuestObjective raid = QuestObjective.Create(ObjectiveType.CompleteRaids, 1, two[0]);
        GameEvent Finished(ResidentDefinition cameHome, RaidOutcome outcome) =>
            new GameEvent(GameEventKind.RaidFinished, null, 1, null, outcome, 300f, detail: cameHome);

        Assert.AreEqual(1, raid.Progress(Finished(two[0], RaidOutcome.Extracted)));
        Assert.AreEqual(0, raid.Progress(Finished(null, RaidOutcome.Extracted)), "they were lost on the way");
        Assert.AreEqual(0, raid.Progress(Finished(two[1], RaidOutcome.Extracted)), "someone else along");
        Assert.AreEqual(0, raid.Progress(Finished(two[0], RaidOutcome.Died)), "the player didn't get out");
        StringAssert.Contains(two[0].DisplayName, raid.Describe());
        Assert.AreEqual(1, QuestObjective.Create(ObjectiveType.CompleteRaids, 1).Progress(Finished(null, RaidOutcome.Extracted)), "no one asked: any raid");
    }

    // How far to Oathbound is shown once the oath is sworn (their window, the results), and only until it is reached.
    [Test]
    public void OathProgress_IsSaidOnlyBetweenTheOathAndOathbound()
    {
        ResidentDefinition who = OwnQuests().First().BondWith;
        var record = new ResidentRecord(who);
        float oath = CompanionCallingSettings.Current.OathBond;
        record.Bond = oath - 3f;
        Assert.AreEqual("", CompanionCallings.OathWords(record), "not sworn yet");
        record.AddDeed(CompanionCallings.OathDeed, 1);
        string words = CompanionCallings.OathWords(record);
        StringAssert.Contains(Mathf.CeilToInt(oath).ToString(), words);
        StringAssert.Contains(Mathf.FloorToInt(oath - 3f).ToString(), words);
        record.Bond = oath;
        Assert.AreEqual("", CompanionCallings.OathWords(record), "Oathbound: nothing left to say");
    }

    // What a quest takes on hand-in must be there (a step once counted stays counted, even if the thing was lost since): with nothing
    // carried, the hand-in names what to bring; a quest that takes nothing never waits on it.
    [Test]
    public void AHandIn_WaitsForWhatTheGiverTakes()
    {
        QuestDefinition takes = OwnQuests().First(quest => quest.TakesOnTurnIn.Count > 0);
        GameSession.StartNewGame();
        Assert.AreSame(takes.TakesOnTurnIn[0].Item, QuestManager.MissingHandOver(takes));
        Assert.IsNull(QuestManager.MissingHandOver(OwnQuests().First(quest => quest.TakesOnTurnIn.Count == 0)));
    }
}
