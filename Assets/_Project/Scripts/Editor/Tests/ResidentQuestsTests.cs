using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// A rescued resident's quest line starts at the rescue, and their workplace is learned only once its first quest has started
/// (ResidentQuests, the user 2026-11-20); a building a later quest introduces waits for that quest (BuildingGate, the approved quest
/// flow review). Checked on every shipped resident that has a quest line.
/// </summary>
public sealed class ResidentQuestsTests
{
    private GameObject player;

    [TearDown]
    public void TearDown()
    {
        if (player != null)
        {
            Object.DestroyImmediate(player);
        }

        GameSession.StartNewGame();
    }

    private static T Asset<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>("Assets/_Project/" + path + ".asset");
    private static ContentDatabase Content => Asset<ContentDatabase>("Resources/ContentDatabase");

    private static List<ResidentDefinition> WithQuestLines() =>
        Content.Residents.Where(person => person != null && ResidentQuests.FirstQuest(person) != null).ToList();

    // What their jobs teach that a new game doesn't already know.
    private static List<BuildingDefinition> Workplaces(ResidentDefinition person) =>
        person.Jobs.Where(job => job != null).SelectMany(job => job.TeachesBuildings).Where(b => b != null && !b.KnownFromStart).Distinct().ToList();

    private PlayerCrafting NewPlayer()
    {
        if (player != null)
        {
            Object.DestroyImmediate(player);
        }

        player = new GameObject("Player");
        player.SetActive(false);
        PlayerCrafting crafting = player.AddComponent<PlayerCrafting>();
        var data = new SerializedObject(crafting);
        data.FindProperty("recipeBook").objectReferenceValue = Asset<RecipeBook>("Data/Crafting/RecipeBook");
        data.ApplyModifiedPropertiesWithoutUndo();
        return crafting;
    }

    [Test]
    public void AWorkplace_IsLearnedOnlyOnceTheFirstQuestStarts()
    {
        List<ResidentDefinition> people = WithQuestLines();
        Assert.Greater(people.Count, 0, "at least one resident has a quest line (Ingrid's)");
        int checkedPlaces = 0;
        foreach (ResidentDefinition person in people)
        {
            GameSession.StartNewGame();
            PlayerCrafting crafting = NewPlayer();
            QuestDefinition first = ResidentQuests.FirstQuest(person);
            List<BuildingDefinition> places = Workplaces(person);

            ResidentNpc.TeachWhatTheyKnow(person, player, false);
            foreach (BuildingDefinition place in places)
            {
                Assert.IsFalse(crafting.IsKnown(place), $"{person.name}'s {place.name} waits for {first.name} to start");
            }

            Assert.IsTrue(ResidentQuests.StartFirst(person, player, false), $"{first.name} starts at the rescue, prerequisites aside");
            Assert.AreEqual(QuestStatus.Active, GameSession.Quests.StatusOf(first));
            foreach (BuildingDefinition place in places)
            {
                // What the first quest introduces (or nothing does) comes now; what a later quest of theirs introduces waits for it.
                bool now = BuildingGate.IntroducedBy(place).Count == 0 || BuildingGate.IntroducedBy(place).Contains(first);
                Assert.AreEqual(now, crafting.IsKnown(place), $"{person.name}'s {place.name} " + (now ? "is learned with " + first.name : "waits for its own quest"));
                checkedPlaces++;
            }

            Assert.IsFalse(ResidentQuests.StartFirst(person, player, false), "a quest under way isn't started twice");
        }

        Assert.Greater(checkedPlaces, 0, "a workplace was checked");
    }

    [Test]
    public void SomeoneHomeWhoseLineNeverStarted_StartsItWhenThePlayerArrives()
    {
        ResidentDefinition person = WithQuestLines().FirstOrDefault();
        Assert.IsNotNull(person);
        GameSession.Home.AddResident(person);
        NewPlayer();
        Assert.AreEqual(QuestStatus.NotStarted, GameSession.Quests.StatusOf(ResidentQuests.FirstQuest(person)));

        ResidentNpc.TeachEveryoneHome(player);
        Assert.AreEqual(QuestStatus.Active, GameSession.Quests.StatusOf(ResidentQuests.FirstQuest(person)));
    }

    // The user, 2026-11-21: Ingrid's rescue completed itself on extraction and taught her building; it must be handed in to her at
    // home, and her building waits for that. Checked on every shipped quest that brings someone home.
    [Test]
    public void ARescue_IsHandedInToThePersonAtHome_AndTheirLineWaitsForIt()
    {
        List<QuestDefinition> rescues = Content.Quests.Where(q => q != null && q.BroughtHome != null && ResidentQuests.FirstQuest(q.BroughtHome) != null).ToList();
        Assert.GreaterOrEqual(rescues.Count, 5, "the Bring ... Home quests are found (Ingrid's, Bjarne's, Liv's ...)");
        int checkedPlaces = 0;
        foreach (QuestDefinition rescue in rescues)
        {
            GameSession.StartNewGame();
            PlayerCrafting crafting = NewPlayer();
            ResidentDefinition person = rescue.BroughtHome;
            QuestDefinition first = ResidentQuests.FirstQuest(person);
            Assert.IsTrue(rescue.TurnInToGiver, rescue.name + " is handed in");
            StringAssert.Contains(person.DisplayName, rescue.TurnInTo, rescue.name + ": the tracker says who to return to");

            Assert.IsTrue(GameSession.Quests.TryStart(rescue, prerequisitesAside: true), rescue.name);
            GameSession.Home.AddResident(person);
            for (int i = 0; i < rescue.Objectives.Count; i++)
            {
                GameSession.Quests.AddProgress(rescue, i, rescue.Objectives[i].Amount);
            }

            Assert.AreEqual(QuestStatus.ReadyToTurnIn, GameSession.Quests.StatusOf(rescue), rescue.name + " waits at the end, not completed on extraction");
            Assert.AreEqual(rescue, ResidentQuests.RescueToHandIn(person));
            Assert.IsFalse(ResidentQuests.StartFirst(person, player, false), $"{first.name} waits for the hand-in");
            ResidentNpc.TeachEveryoneHome(player);
            Assert.AreEqual(QuestStatus.NotStarted, GameSession.Quests.StatusOf(first), $"arriving home doesn't start {first.name} either");
            List<BuildingDefinition> places = Workplaces(person).Where(p => BuildingGate.IntroducedBy(p).Contains(first)).ToList();
            foreach (BuildingDefinition place in places)
            {
                Assert.IsFalse(crafting.IsKnown(place), $"{place.name} waits until {person.name} is spoken to");
            }

            Assert.IsTrue(ResidentQuests.HandInRescue(person, player), rescue.name + " is handed in to " + person.name);
            Assert.AreEqual(QuestStatus.Completed, GameSession.Quests.StatusOf(rescue));
            Assert.AreEqual(QuestStatus.Active, GameSession.Quests.StatusOf(first), $"{first.name} starts with the hand-in");
            Assert.IsNull(ResidentQuests.RescueToHandIn(person));
            Assert.IsFalse(ResidentQuests.HandInRescue(person, player), "handed in once");
            foreach (BuildingDefinition place in places)
            {
                Assert.IsTrue(crafting.IsKnown(place), $"{place.name} is learned with the hand-in");
                checkedPlaces++;
            }
        }

        Assert.Greater(checkedPlaces, 0, "a workplace was checked (the Purification Altar)");
    }

    // Every rescued person starts a quest chain (the user, 2026-11-20): a line of two or more, the first introducing their workplace.
    [Test]
    public void EveryoneRescued_HasAQuestChain()
    {
        int people = 0;
        foreach (ResidentDefinition person in Content.Residents.Where(p => p != null && p.Jobs.Length > 0))
        {
            Assert.GreaterOrEqual(person.QuestLine.Count(offer => offer?.Quest != null), 2, person.name + " has a chain of their own");
            Assert.IsTrue(person.QuestLine.All(offer => offer?.Quest != null && !string.IsNullOrWhiteSpace(offer.Text)), person.name + " says what each quest wants");
            people++;
        }

        Assert.Greater(people, 5);
    }

    [Test]
    public void ALaterTrade_IsLearnedWithItsQuest_NotWithTheJob()
    {
        int checkedPlaces = 0;
        foreach (ResidentDefinition person in WithQuestLines())
        {
            foreach (BuildingDefinition place in Workplaces(person))
            {
                QuestDefinition introducing = BuildingGate.IntroducedBy(place).FirstOrDefault();
                if (introducing == null || introducing == ResidentQuests.FirstQuest(person))
                {
                    continue;
                }

                GameSession.StartNewGame();
                PlayerCrafting crafting = NewPlayer();
                ResidentQuests.StartFirst(person, player, false);
                Assert.IsFalse(crafting.IsKnown(place), $"{place.name} waits for {introducing.name}");
                Assert.IsTrue(GameSession.Quests.TryStart(introducing, prerequisitesAside: true));
                ResidentNpc.TeachWhatTheyKnow(person, player, false);
                Assert.IsTrue(crafting.IsKnown(place), $"{place.name} comes with {introducing.name}");
                checkedPlaces++;
            }
        }

        Assert.Greater(checkedPlaces, 0, "a second trade was checked (the Cauldron, the Dock, the Yard)");
    }

    [Test]
    public void AJob_IsOfferedOnlyOnceTheQuestThatTeachesItsWorkplaceHasBegun()
    {
        // Yrsa could be a Fisher long before Gunnar's line taught the Dock (the review of 2026-11-21).
        int checkedJobs = 0;
        foreach (ResidentDefinition person in Content.Residents.Where(r => r != null))
        {
            foreach (JobDefinition job in person.Jobs.Where(j => j != null && j.Workplace != null))
            {
                QuestDefinition introducing = BuildingGate.IntroducedBy(job.Workplace).FirstOrDefault();
                if (introducing == null)
                {
                    continue;
                }

                GameSession.StartNewGame();
                Assert.IsFalse(GameSession.Here.JobsOpenTo(person).Contains(job), $"{person.name}: {job.name} waits for {introducing.name}");
                Assert.IsTrue(GameSession.Quests.TryStart(introducing, prerequisitesAside: true));
                Assert.IsTrue(GameSession.Here.JobsOpenTo(person).Contains(job), $"{person.name}: {job.name} once {introducing.name} has begun");
                checkedJobs++;
            }
        }

        Assert.Greater(checkedJobs, 0, "the Fisher at the Dock was checked");
    }

    // ----- Their own trade on arrival (Docs/DeepDive2_FirstTwoHours_2026-12-10.md §7.2, the user's answer 2 of 2026-12-10) -----

    private static SettlementSettings Settings => SettlementSettings.Current;

    private static QuestDefinition RescueOf(ResidentDefinition person) => Content.Quests.FirstOrDefault(q => q != null && q.BroughtHome == person);

    // The quest that brought them home, done and waiting to be handed in to them at home, with these already home before them.
    private void ComeHome(QuestDefinition rescue, IEnumerable<ResidentDefinition> homeBefore)
    {
        ResidentDefinition person = rescue.BroughtHome;
        foreach (ResidentDefinition other in homeBefore)
        {
            Assert.IsTrue(GameSession.Home.AddResident(other), other.name + " is home first");
        }

        Assert.IsTrue(GameSession.Quests.TryStart(rescue, prerequisitesAside: true), rescue.name);
        Assert.IsTrue(GameSession.Home.AddResident(person), person.name + " comes home");
        for (int i = 0; i < rescue.Objectives.Count; i++)
        {
            GameSession.Quests.AddProgress(rescue, i, rescue.Objectives[i].Amount);
        }

        Assert.AreEqual(rescue, ResidentQuests.RescueToHandIn(person), rescue.name + " waits to be handed in");
        Assert.IsNull(ArrivalTrade.TakeUp(person, player), $"{person.name}'s work waits for the hand-in, as their line does");
        Assert.IsNull(GameSession.Home.Find(person).Job);
    }

    // Hands in the quest that brought them home, as their first talk at home does, in a new game with these already home before them.
    private void ComeHomeAndHandIn(QuestDefinition rescue, IEnumerable<ResidentDefinition> homeBefore)
    {
        GameSession.StartNewGame();
        NewPlayer();
        ComeHome(rescue, homeBefore);
        Assert.IsTrue(ResidentQuests.HandInRescue(rescue.BroughtHome, player), rescue.name + " is handed in");
    }

    // Brought home with no quest of theirs to hand in: rescued on a friend's raid, say, or with their rescue quest never started.
    private void ArriveWithNoQuest(ResidentDefinition person) =>
        Assert.IsTrue(RescuableTraveler.ArriveHome(person, null, player, person.DisplayName + " steps through the portal with you.", null), person.name + " comes home");

    // Their own line's steps asking the player to give them their own trade: the lesson one given work by hand keeps.
    private static List<(QuestDefinition quest, int step)> GiveOwnWorkSteps(ResidentDefinition person)
    {
        var steps = new List<(QuestDefinition, int)>();
        JobDefinition own = person.Jobs.FirstOrDefault();
        foreach (QuestDefinition quest in person.QuestLine.Where(offer => offer != null && offer.Quest != null).Select(offer => offer.Quest))
        {
            for (int i = 0; i < quest.Objectives.Count; i++)
            {
                QuestObjective step = quest.Objectives[i];
                if (own != null && step != null && step.Type == ObjectiveType.AssignJob && step.Job == own && (step.Person == null || step.Person == person))
                {
                    steps.Add((quest, i));
                }
            }
        }

        return steps;
    }

    // Who takes up their own trade is by who they are (Settlement Settings › Given Work By Hand), never by how many came home before them:
    // the rule that broke in co-op, where a friend's raid can bring anyone home first.
    [Test]
    public void WhoTakesUpTheirOwnTrade_IsByWhoTheyAre_AndNobodyWhenSwitchedOff()
    {
        ResidentDefinition byHand = WithQuestLines().First(p => p.Jobs.Length > 0);
        ResidentDefinition takes = WithQuestLines().First(p => p != byHand && p.Jobs.Length > 0);
        var rules = ScriptableObject.CreateInstance<SettlementSettings>();
        try
        {
            var data = new SerializedObject(rules);
            SerializedProperty list = data.FindProperty("givenWorkByHand");
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).objectReferenceValue = byHand;
            data.FindProperty("ownTradeOnArrival").boolValue = true;
            data.ApplyModifiedPropertiesWithoutUndo();

            Assert.IsFalse(rules.TakesOwnTradeOnArrival(byHand), byHand.name + " is given work by hand");
            Assert.IsTrue(rules.TakesOwnTradeOnArrival(takes), takes.name + " takes up their own");

            data.FindProperty("ownTradeOnArrival").boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
            Assert.IsFalse(rules.TakesOwnTradeOnArrival(takes), "switched off: all work is given by hand, as before");
        }
        finally
        {
            Object.DestroyImmediate(rules);
        }
    }

    // A rescued person takes up their own trade as the quest that brought them home is handed in, whether first home or later, says so once,
    // and every "give them the work" step of any quest counts it at once; one given work by hand (Ingrid) waits, first or later.
    // Checked on every shipped quest that brings someone home.
    [Test]
    public void ARescuedPerson_TakesUpTheirOwnTrade_AtTheHandIn_FirstHomeOrLater_ButThoseGivenWorkByHand()
    {
        Assert.IsTrue(Settings.OwnTradeOnArrival, "rescued people take up their own trade on coming home");
        List<QuestDefinition> rescues = Content.Quests.Where(q => q != null && q.BroughtHome != null && ResidentQuests.FirstQuest(q.BroughtHome) != null).ToList();
        Assert.GreaterOrEqual(rescues.Count, 5, "the Bring ... Home quests are found");
        int took = 0, waited = 0, steps = 0;
        var said = new List<string>();
        void Listen(string text, MessageKind kind) => said.Add(text);
        GameMessages.Posted += Listen;
        try
        {
            foreach (QuestDefinition rescue in rescues)
            {
                ResidentDefinition person = rescue.BroughtHome;
                JobDefinition own = person.Jobs.FirstOrDefault();
                Assert.IsNotNull(own, person.name + " has a trade of their own");
                bool takes = Settings.TakesOwnTradeOnArrival(person);
                string line = SettlementSettings.Current.OwnTradeLineFor(person, own);
                List<ResidentDefinition> others = Content.Residents.Where(r => r != null && r != person && !r.Jobs.Contains(own)).Take(3).ToList();
                Assert.AreEqual(3, others.Count);

                // The first to come home, and the fourth: the same.
                foreach (List<ResidentDefinition> before in new[] { new List<ResidentDefinition>(), others })
                {
                    said.Clear();
                    ComeHomeAndHandIn(rescue, before);
                    if (!takes)
                    {
                        Assert.IsNull(GameSession.Home.Find(person).Job, $"{person.name} is given work by hand, {before.Count} home before them");
                        Assert.AreEqual(0, said.Count(text => text == line), person.name + ": nothing said");
                        waited++;
                        continue;
                    }

                    Assert.AreEqual(own, GameSession.Home.Find(person).Job, $"{person.name} takes up the {own.name}'s work, {before.Count} home before them");
                    StringAssert.Contains(person.DisplayName, line);
                    StringAssert.Contains(own.DisplayName, line);
                    Assert.AreEqual(1, said.Count(text => text == line), $"{person.name}: one line in the feed");
                    took++;
                }

                if (!takes)
                {
                    continue;
                }

                foreach (QuestDefinition quest in Content.Quests.Where(q => q != null))
                {
                    foreach (QuestObjective step in quest.Objectives.Where(o => o != null && o.Type == ObjectiveType.AssignJob && o.Job == own
                                 && (o.Person == null || o.Person == person)))
                    {
                        Assert.GreaterOrEqual(step.Owned(null, GameSession.Quests), step.Amount, $"{quest.name}: \"{step.Describe()}\" counts the work taken up");
                        steps++;
                    }
                }

                // Once: the player may change it, and nothing later puts them back to it.
                GameSession.Home.AssignJob(person, null);
                ResidentNpc.TeachEveryoneHome(player);
                Assert.IsFalse(ResidentQuests.HandInRescue(person, player), "handed in once");
                Assert.IsNull(GameSession.Home.Find(person).Job, $"{person.name}'s work, changed by the player, stays changed");
            }
        }
        finally
        {
            GameMessages.Posted -= Listen;
        }

        Assert.Greater(took, 0);
        Assert.Greater(waited, 0, "someone given work by hand (Settlement Settings › Given Work By Hand: Ingrid) was among the rescues checked");
        Assert.Greater(steps, 0, "a \"give them the work\" step was checked (Give Tor the Carpenter's work)");
    }

    // Co-op: a friend's raid can bring anyone home first. (a) Someone else, freed there with no quest of theirs to hand in, comes home first
    // and takes up their own trade; the one given work by hand comes home second and still waits, their "give them the work" step open.
    // (b) The one given work by hand is home, their rescue not yet handed in, when someone else arrives: that one takes theirs, and at the
    // hand-in the first still waits.
    [Test]
    public void SomeoneElseHomeFirst_TheOneGivenWorkByHand_StillWaits_AndTheOtherTakesTheirs()
    {
        int checkedPeople = 0;
        foreach (ResidentDefinition byHand in Settings.GivenWorkByHand.Where(p => p != null))
        {
            QuestDefinition rescue = RescueOf(byHand);
            Assert.IsNotNull(rescue, byHand.name + " is brought home by a quest");
            JobDefinition theirs = byHand.Jobs.FirstOrDefault();
            Assert.IsNotNull(theirs, byHand.name + " has a trade of their own");
            List<(QuestDefinition quest, int step)> lesson = GiveOwnWorkSteps(byHand);
            Assert.Greater(lesson.Count, 0, $"{byHand.name}'s own line asks the player to give them the {theirs.name}'s work: the lesson kept");
            ResidentDefinition other = WithQuestLines().First(p => p != byHand && p.Jobs.Length > 0 && p.Jobs[0] != null && p.Jobs[0] != theirs
                && Settings.TakesOwnTradeOnArrival(p));
            JobDefinition othersOwn = other.Jobs[0];

            // (a) The other first, on a friend's raid; then the one given work by hand.
            GameSession.StartNewGame();
            NewPlayer();
            ArriveWithNoQuest(other);
            Assert.AreEqual(othersOwn, GameSession.Home.Find(other).Job, $"{other.name}, first home, takes up the {othersOwn.name}'s work");
            ComeHome(rescue, new ResidentDefinition[0]);
            Assert.IsTrue(ResidentQuests.HandInRescue(byHand, player), rescue.name + " is handed in");
            Assert.IsNull(GameSession.Home.Find(byHand).Job, $"{byHand.name}, second home, is still given the {theirs.name}'s work by hand");
            int open = 0;
            foreach ((QuestDefinition quest, int step) in lesson.Where(s => GameSession.Quests.StatusOf(s.quest) == QuestStatus.Active))
            {
                Assert.IsFalse(GameSession.Quests.Get(quest).IsObjectiveDone(step), $"{quest.name}: \"{quest.Objectives[step].Describe()}\" waits for the player");
                open++;
            }

            Assert.Greater(open, 0, $"{byHand.name}'s line has begun, its \"give them the work\" step among it");

            // (b) The one given work by hand home first, their rescue waiting to be handed in; the other arrives; then the hand-in.
            GameSession.StartNewGame();
            NewPlayer();
            ComeHome(rescue, new ResidentDefinition[0]);
            ArriveWithNoQuest(other);
            Assert.AreEqual(othersOwn, GameSession.Home.Find(other).Job, $"{other.name} takes up theirs while {rescue.name} waits to be handed in");
            Assert.IsTrue(ResidentQuests.HandInRescue(byHand, player), rescue.name + " is handed in");
            Assert.IsNull(GameSession.Home.Find(byHand).Job, $"{byHand.name}, handed in with two home, is still given theirs by hand");
            checkedPeople++;
        }

        Assert.Greater(checkedPeople, 0, "Settlement Settings › Given Work By Hand names someone (Ingrid)");
    }

    // Rescued with no quest to hand in (on a friend's raid, an older save, or a rescue without its quest under way): their line starts as
    // they arrive, and their trade with it, also when they are the first home.
    [Test]
    public void RescuedWithNoQuestToHandIn_TheyTakeUpTheirTrade_AsTheyArrive_EvenFirstHome()
    {
        int took = 0;
        foreach (ResidentDefinition person in WithQuestLines().Where(p => p.Jobs.Length > 0 && p.Jobs[0] != null))
        {
            GameSession.StartNewGame();
            NewPlayer();
            ArriveWithNoQuest(person);
            Assert.AreEqual(QuestStatus.Active, GameSession.Quests.StatusOf(ResidentQuests.FirstQuest(person)), "their line starts as they arrive");
            bool takes = Settings.TakesOwnTradeOnArrival(person);
            Assert.AreEqual(takes ? person.Jobs[0] : null, GameSession.Home.Find(person).Job,
                person.name + (takes ? " takes up their own trade as they arrive, first home" : " is given work by hand"));
            took += takes ? 1 : 0;
        }

        Assert.Greater(took, 0);
    }

    [Test]
    public void AnArrivalTrade_IsNeverOneSomeoneHolds_NorOverWorkGiven_AndNoneForThoseGivenWorkByHand()
    {
        ResidentDefinition person = WithQuestLines().First(p => p.Jobs.Length > 0 && p.Jobs[0] != null);
        JobDefinition own = person.Jobs[0];
        ResidentDefinition other = Content.Residents.First(r => r != null && r != person && r.Jobs.Length > 0 && r.Jobs[0] != null && r.Jobs[0] != own);
        GameSession.StartNewGame();
        NewPlayer();
        SettlementState home = GameSession.Home;
        home.AddResident(person);
        ResidentQuests.StartFirst(person, player, false);
        Assert.AreEqual(own, ArrivalTrade.TradeFor(home, person, true), "the canary: first home, their line begun, nobody holding it");
        Assert.IsNull(ArrivalTrade.TradeFor(home, person, false), "given work by hand, or switched off: none");

        home.AddResident(other);
        Assert.AreEqual(own, ArrivalTrade.TradeFor(home, person, true), "however many came home before or after them");
        home.AssignJob(other, own);
        Assert.IsNull(ArrivalTrade.TradeFor(home, person, true), "never a trade someone else holds");
        home.AssignJob(other, null);

        home.AssignJob(person, other.Jobs[0]);
        Assert.IsNull(ArrivalTrade.TradeFor(home, person, true), "work given before stays theirs");
        home.AssignJob(person, null);

        home.LoseResident(other, "probe");
        Assert.AreEqual(own, ArrivalTrade.TradeFor(home, person, true), "the lost change nothing");
    }

    // A job held teaches its recipes on every arrival home, as giving it did: a trade taken up at a raid's end was taught to the raid's
    // player after their state was taken home, and one taken up on a friend's raid to a player outside their own Haven.
    [Test]
    public void AJobHeld_TeachesItsRecipes_OnEveryArrivalHome()
    {
        int checkedRecipes = 0;
        foreach (ResidentDefinition person in Content.Residents.Where(r => r != null && r.Jobs.Any(j => j != null && j.TeachesRecipes.Any(t => t != null))))
        {
            JobDefinition job = person.Jobs.First(j => j != null && j.TeachesRecipes.Any(t => t != null));
            GameSession.StartNewGame();
            PlayerCrafting crafting = NewPlayer();
            Assert.IsTrue(GameSession.Home.AddResident(person));
            ResidentNpc.TeachEveryoneHome(player);
            // What only the job teaches: not yet known with them home and no work.
            List<RecipeDefinition> theJobs = job.TeachesRecipes.Where(r => r != null && !crafting.KnownRecipes.Contains(r)).ToList();

            // Taken up where nothing was taught (as on a raid, after the player's state was taken home), then a fresh arrival home.
            GameSession.Home.AssignJob(person, job);
            crafting = NewPlayer();
            ResidentNpc.TeachEveryoneHome(player);
            foreach (RecipeDefinition recipe in theJobs)
            {
                Assert.IsTrue(crafting.KnownRecipes.Contains(recipe), $"{person.name}'s {job.name} work teaches {recipe.name} on arriving home");
                checkedRecipes++;
            }
        }

        Assert.Greater(checkedRecipes, 0, "a job that teaches recipes was checked (the Rune Scholar's runes)");
    }
}
