using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Begin at the Haven (BeginAtHaven, the user's answer 6 of deep dive 2, 2026-12-10): the same arrival as the walk, offered only once
/// this computer has walked it and never to a guest, asking what the road asks.
/// </summary>
public sealed class BeginAtHavenTests
{
    private const string Root = "Assets/_Project/Data/Prologue";
    private const string PrologueScene = "Assets/_Project/Scenes/Prologue_MistyWoods.unity";
    private const string MenuScene = "Assets/_Project/Scenes/MainMenu.unity";
    private const string RecordKey = "Prologue.FinishedHere";
    private const string CinematicsKey = "Cinematics.Seen";

    private static PrologueDefinition Definition => AssetDatabase.LoadAssetAtPath<PrologueDefinition>(Root + "/ForestPrologue.asset");
    private static QuestDefinition[] ChapterQuests => Definition.Chapters.Select(c => c.Quest).Distinct().ToArray();

    // What doing an objective looks like to the quest log (as PrologueTests walks the chapters).
    private static GameEvent Doing(QuestObjective objective) =>
        objective.DeedKind.HasValue ? new GameEvent(objective.DeedKind.Value, objective.DeedTarget, objective.Amount) :
                    new GameEvent(objective.Type == ObjectiveType.QuestEvent ? GameEventKind.Custom :
                    objective.Type == ObjectiveType.BuildStructure ? GameEventKind.Built :
                    objective.Type == ObjectiveType.CraftItem ? GameEventKind.Crafted : GameEventKind.ItemObtained,
                    objective.Type == ObjectiveType.QuestEvent ? (Object)objective.QuestEvent :
                    objective.Type == ObjectiveType.BuildStructure ? (Object)objective.Building : objective.Item, objective.Amount);

    private static GameEvent Raised(GameEventDefinition happened) => new GameEvent(GameEventKind.Custom, happened);

    [Test]
    public void TheShippedPrologue_HasWhatBeginningAtTheHavenAsks()
    {
        Assert.NotNull(Definition);
        Assert.IsNull(BeginAtHaven.FindProblem(Definition), "ForestPrologue › Begin at the Haven is filled in");
        Assert.NotNull(Definition.EndingCinematic, "The Catch plays on the way home, as after the walk");
    }

    // The quest log the walk leaves (each chapter quest done in its turn, the director's and the scene's story events) against the one
    // Begin at the Haven writes: the same, and the errands lapsed rather than begun.
    [Test]
    public void TheArrival_IsWhatWalkingTheRoadLeaves()
    {
        PrologueDefinition prologue = Definition;
        int checkedSteps = 0;
        for (int motive = 0; motive < prologue.Motives.Count; motive++)
        {
            var walked = new QuestLog();
            foreach (QuestDefinition quest in ChapterQuests)
            {
                Assert.IsTrue(walked.TryStart(quest), quest.name);
                foreach (QuestObjective objective in quest.Objectives)
                {
                    walked.Handle(Doing(objective));
                    checkedSteps++;
                }

                if (quest.TurnInToGiver)
                {
                    Assert.IsTrue(walked.TryTurnIn(quest), quest.name);
                }
            }

            foreach (GameEventDefinition story in prologue.StoryEvents)
            {
                walked.Handle(Raised(story));
            }

            walked.Handle(Raised(prologue.WeaponChosenEvent));
            walked.Handle(Raised(prologue.Motives[motive].Raises));

            var begun = new QuestLog();
            BeginAtHaven.WriteArrival(prologue, begun, new BeginAtHaven.Choice(0, motive));

            Assert.IsNull(prologue.Chapter(begun), "no chapter left to walk");
            Assert.IsTrue(begun.HasHappened(prologue.FinishedEvent), "PrologueHomecoming welcomes them home");
            foreach (QuestDefinition quest in ChapterQuests)
            {
                Assert.AreEqual(walked.StatusOf(quest), begun.StatusOf(quest), quest.name);
                Assert.AreEqual(QuestStatus.Completed, begun.StatusOf(quest), quest.name);
            }

            CollectionAssert.AreEquivalent(walked.HappenedEventIds, begun.HappenedEventIds.Where(id => id != BeginAtHaven.MarkKey),
                "the same story events and deeds as the walk");
            for (int other = 0; other < prologue.Motives.Count; other++)
            {
                Assert.AreEqual(other == motive, begun.HasHappened(prologue.Motives[other].Raises), "only the motive picked");
            }

            Assert.IsTrue(BeginAtHaven.BeganHere(begun));
            Assert.IsFalse(BeginAtHaven.BeganHere(walked));
            Assert.AreSame(prologue.Motives[motive], BeginAtHaven.MotiveOf(prologue, begun));
        }

        Assert.Greater(checkedSteps, 0);
    }

    [Test]
    public void TheErrands_LapseAsOnceTheRoadHasBegun()
    {
        PrologueDefinition prologue = Definition;
        var begun = new QuestLog();
        BeginAtHaven.WriteArrival(prologue, begun, new BeginAtHaven.Choice(0, 0));
        int errands = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:QuestDefinition", new[] { Root }))
        {
            var quest = AssetDatabase.LoadAssetAtPath<QuestDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (quest == null || ChapterQuests.Contains(quest))
            {
                continue;
            }

            errands++;
            Assert.AreEqual(QuestStatus.NotStarted, begun.StatusOf(quest), quest.name);
            Assert.IsTrue(begun.IsClosed(quest), quest.name + " is closed by the road, as for a walker who took none");
            Assert.IsFalse(begun.TryStart(quest), quest.name + " can't be begun at home");
        }

        Assert.Greater(errands, 0);
    }

    // What the walker wears at the stones: the starting kit, the weapon taken in hand, the road's kit, and the arrows; nothing carried.
    [Test]
    public void TheWornKit_IsWhatTheWalkerWearsAtTheStones()
    {
        PrologueDefinition prologue = Definition;
        int checkedChoices = 0;
        for (int weapon = 0; weapon < prologue.WeaponChoices.Count; weapon++)
        {
            PrologueWeaponChoice choice = prologue.WeaponChoices[weapon];
            PlayerSnapshot kit = BeginAtHaven.WornKit(prologue, weapon);
            Assert.IsTrue(kit.HasGear, choice.Weapon.name);
            ItemDefinition[] worn = kit.Gear.Select(record => record.Stack.Item).ToArray();
            Assert.AreSame(choice.Weapon, kit.Gear.Single(record => record.Index == (int)GearSlot.MainHand).Stack.Item, "the weapon taken is in hand");

            var expected = new List<ItemDefinition> { choice.Weapon };
            if (prologue.StartingBackpack != null) expected.Add(prologue.StartingBackpack);
            expected.AddRange(prologue.StartingArmor.Where(armor => armor != null));
            expected.AddRange(prologue.RoadKit.Select(amount => amount.Item).Where(item => item.IsEquippable));
            expected.AddRange(choice.Items.Skip(1).Select(amount => amount.Item).Where(item => item.IsEquippable));
            CollectionAssert.AreEquivalent(expected, worn, "everything given is worn, once");

            Assert.IsTrue(kit.Slots.All(record => record.Stack.Item.IsArrow), "only arrows come home in the bag");
            Assert.AreEqual(choice.Items.Where(amount => amount.Item.IsArrow).Sum(amount => amount.Amount), kit.Slots.Sum(record => record.Stack.Count),
                "every arrow taken comes home");
            checkedChoices++;
        }

        Assert.Greater(checkedChoices, 1, "more than one weapon to choose from");
    }

    [Test]
    public void ItIsOffered_OnlyOnceTheRoadWasWalkedHere_AndNeverToAGuest()
    {
        PrologueDefinition prologue = Definition;
        Assert.IsTrue(BeginAtHaven.IsOffered(prologue, true, false));
        Assert.IsFalse(BeginAtHaven.IsOffered(prologue, false, false), "not before the road was walked on this computer");
        Assert.IsFalse(BeginAtHaven.IsOffered(prologue, true, true), "never to a guest");
        Assert.IsFalse(BeginAtHaven.IsOffered(null, true, false));

        // A definition without the cards' answers isn't offered (the walk stays).
        var bare = ScriptableObject.CreateInstance<PrologueDefinition>();
        try
        {
            Assert.IsFalse(BeginAtHaven.IsOffered(bare, true, false));
        }
        finally
        {
            Object.DestroyImmediate(bare);
        }
    }

    [Test]
    public void TheRecord_IsKeptOnThisComputer_AndFilledInFromTheEndingSeen()
    {
        PrologueDefinition prologue = Definition;
        Assert.NotNull(prologue.EndingCinematic);
        bool hadRecord = PlayerPrefs.HasKey(RecordKey);
        int record = PlayerPrefs.GetInt(RecordKey, 0);
        bool hadSeen = PlayerPrefs.HasKey(CinematicsKey);
        string seen = PlayerPrefs.GetString(CinematicsKey, "");
        try
        {
            PrologueRecord.Forget();
            CinematicArchive.Forget();
            Assert.IsFalse(PrologueRecord.FinishedHere(prologue));
            PrologueRecord.NoteFinished();
            Assert.IsTrue(PrologueRecord.FinishedHere(prologue), "noted as the walk ends");
            PrologueRecord.Forget();
            Assert.IsFalse(PrologueRecord.FinishedHere(prologue));
            CinematicArchive.Remember(prologue.EndingCinematic);
            Assert.IsTrue(PrologueRecord.FinishedHere(prologue), "a computer that finished before the record saw the ending");
        }
        finally
        {
            CinematicArchive.Forget();
            PrologueRecord.Forget();
            if (hadSeen) PlayerPrefs.SetString(CinematicsKey, seen);
            if (hadRecord) PlayerPrefs.SetInt(RecordKey, record);
            PlayerPrefs.Save();
        }
    }

    // The cards ask what the road asks: Sigrid's weapons (Story - Choose a Weapon) and her question (why are you here), each answer
    // giving and raising what the definition gives and raises.
    [Test]
    public void TheCards_AskWhatTheRoadAsks()
    {
        PrologueDefinition prologue = Definition;
        Scene scene = SceneManager.GetSceneByPath(PrologueScene);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(PrologueScene, OpenSceneMode.Additive);
        try
        {
            StoryScript[] stories = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<StoryScript>(true)).ToArray();
            var weaponAnswers = new List<string>();
            var motiveAnswers = new List<GameEventDefinition>();
            var equipped = new HashSet<ItemDefinition>();
            foreach (StoryScript story in stories)
            {
                foreach (GiveItemsNode give in story.Nodes.OfType<GiveItemsNode>().Where(node => node.equip))
                {
                    equipped.UnionWith(give.items.Select(amount => amount.Item));
                }

                foreach (ChoiceNode choice in story.Nodes.OfType<ChoiceNode>())
                {
                    for (int answer = 0; answer < choice.OutputCount; answer++)
                    {
                        // What the answer gives up to taking the weapon, and the motive it raises.
                        List<StoryNode> taking = After(story, choice, answer, node => Raises(node, prologue.WeaponChosenEvent));
                        if (taking.Any(node => Raises(node, prologue.WeaponChosenEvent)))
                        {
                            weaponAnswers.Add(Kit(taking.OfType<GiveItemsNode>().Where(node => node.equip).SelectMany(node => node.items)));
                        }

                        List<StoryNode> telling = After(story, choice, answer, node => prologue.Motives.Any(motive => Raises(node, motive.Raises)));
                        motiveAnswers.AddRange(telling.OfType<RaiseQuestEventNode>().Select(node => node.questEvent)
                            .Where(raised => prologue.Motives.Any(motive => motive.Raises == raised)));
                    }
                }
            }

            Assert.Greater(weaponAnswers.Count, 1);
            CollectionAssert.AreEquivalent(weaponAnswers, prologue.WeaponChoices.Select(choice => Kit(choice.Items)), "the same weapons and arrows");
            CollectionAssert.AreEquivalent(motiveAnswers, prologue.Motives.Select(motive => motive.Raises), "the same answers, each once");
            foreach (ItemAmount item in prologue.RoadKit)
            {
                Assert.IsTrue(equipped.Contains(item.Item), item.Item.name + " is put on somewhere on the road");
            }
        }
        finally
        {
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }

    [Test]
    public void TheMainMenu_KnowsThePrologue()
    {
        Scene scene = SceneManager.GetSceneByPath(MenuScene);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(MenuScene, OpenSceneMode.Additive);
        try
        {
            MainMenuView menu = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MainMenuView>(true)).Single();
            Assert.AreSame(Definition, new SerializedObject(menu).FindProperty("prologue").objectReferenceValue,
                "New Game offers Begin at the Haven from the prologue it walks");
        }
        finally
        {
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static bool Raises(StoryNode node, GameEventDefinition happened) =>
        happened != null && node is RaiseQuestEventNode raise && raise.questEvent == happened;

    // The nodes an answer leads to, up to the next question, and not past a node <paramref name="last"/> takes.
    private static List<StoryNode> After(StoryScript story, StoryNode from, int output, System.Func<StoryNode, bool> last)
    {
        var found = new List<StoryNode>();
        var waiting = new Queue<StoryNode>();
        foreach (StoryLink link in story.Links.Where(link => link.from == from.id && link.output == output))
        {
            StoryNode next = story.Find(link.to);
            if (next != null) waiting.Enqueue(next);
        }

        while (waiting.Count > 0 && found.Count < 32)
        {
            StoryNode node = waiting.Dequeue();
            if (found.Contains(node) || node is ChoiceNode)
            {
                continue;
            }

            found.Add(node);
            if (last(node))
            {
                continue;
            }

            foreach (StoryLink link in story.Links.Where(link => link.from == node.id))
            {
                StoryNode next = story.Find(link.to);
                if (next != null) waiting.Enqueue(next);
            }
        }

        return found;
    }

    // A kit as words to compare: each item with its amount, in name order.
    private static string Kit(IEnumerable<ItemAmount> items) =>
        string.Join(", ", items.Where(amount => amount.Item != null).Select(amount => amount.Item.name + " x" + amount.Amount).OrderBy(text => text));
}
