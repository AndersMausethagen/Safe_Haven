// Eirik's short lesson in A Morning by the Fire (Docs/DeepDive2_FirstTwoHours_2026-12-10.md, question 4; branch ans/eirik).
// An eval body for `unity command script eval --file <this file>`, run once the C# of ans/eirik is in the Editor and compiled.
// It makes the two Quest Events, gives A Morning by the Fire its three lesson steps, adds the lesson's nodes to
// "Story - A Lesson from Eirik" in Prologue_MistyWoods, ticks Only What Is Missing on the full lesson's practice sword, and makes
// Eirik's Dummy impossible to lose (Sparring Dummy added, Destroy On Death off, a new save id).
// It refuses (and writes nothing) in Play mode, when already applied, when the scene has unsaved changes, or when the story
// isn't as expected. It saves only what it changed: the two new events, MorningCamp.asset and the prologue scene.
// The five new lines were approved by the user on 2026-12-11 ("replikkene til Eirik er greie, ta dem opp"); record them after the merge.
if (UnityEditor.EditorApplication.isPlaying) return "refused: Play mode is on";
const string Root = "Assets/_Project/Data/Prologue/";
const string ScenePath = "Assets/_Project/Scenes/Prologue_MistyWoods.unity";
const string DrillLine = "Good. Now me. When I wind up, raise your guard just before the blow."; // APPROVED 12-11: the voiced line less ", or roll through it"
const string ParriedLine = "Good. Catch the blow and they stagger. That's when you strike."; // APPROVED 12-11: new
const string AgainLine = "Down you go. Again: guard just as I swing, or roll through the blow."; // APPROVED 12-11: new (first fall)
const string SecondGoLine = "Good. Catch it or roll through it, then strike back."; // APPROVED 12-11: new (the second go passed)
const string EnoughLine = "Enough for one morning. It will come; keep your guard up on the road."; // APPROVED 12-11: new (the second fall)

var morning = UnityEditor.AssetDatabase.LoadAssetAtPath<QuestDefinition>(Root + "Quests/MorningCamp.asset");
var met = UnityEditor.AssetDatabase.LoadAssetAtPath<GameEventDefinition>(Root + "Events/MetTheExpedition.asset");
var hit = UnityEditor.AssetDatabase.LoadAssetAtPath<GameEventDefinition>(Root + "Events/LessonHit.asset");
var sword = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Project/Data/Items/Weapons/PracticeSword.asset");
if (morning == null || met == null || hit == null || sword == null)
{
    return "refused: MorningCamp, MetTheExpedition, LessonHit or the PracticeSword is missing";
}

if (morning.Objectives.Count != 1 || morning.Objectives[0].QuestEvent != met)
{
    return "refused: A Morning by the Fire has " + morning.Objectives.Count + " steps, not the one it had (already applied?)";
}

// The scene first: nothing is written unless the story is as expected and can be saved on its own.
UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(ScenePath);
bool wasOpen = scene.IsValid() && scene.isLoaded;
if (wasOpen && scene.isDirty)
{
    return "refused: Prologue_MistyWoods has unsaved changes; save or revert them first";
}

if (!wasOpen)
{
    scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
}

string Leave(string message)
{
    if (!wasOpen)
    {
        UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
    }

    return message;
}

StoryScript story = null;
foreach (UnityEngine.GameObject root in scene.GetRootGameObjects())
{
    foreach (StoryScript candidate in root.GetComponentsInChildren<StoryScript>(true))
    {
        if (candidate.name == "Story - A Lesson from Eirik")
        {
            story = candidate;
        }
    }
}

if (story == null)
{
    return Leave("refused: no Story - A Lesson from Eirik in the scene");
}

SayNode eirikSays = null;
SparNode duel = null;
WhenPlayerDoes dodgeTrigger = null;
WhenObjectHit hitTrigger = null;
GiveItemsNode fullGift = null;
int parryDrills = 0, stepChecks = 0, gifts = 0, duels = 0, dodgeTriggers = 0, hitTriggers = 0;
foreach (StoryNode node in story.Nodes)
{
    if (node is SayNode say && say.speaker != null && say.speaker.name == "Eirik" && eirikSays == null) eirikSays = say;
    if (node is SparNode spar) { if (spar.endsAt == CompanionSpar.Ending.Yield) { duel = spar; duels++; } else parryDrills++; }
    if (node is WhenPlayerDoes does && does.move == WhenPlayerDoes.Move.Dodge) { dodgeTrigger = does; dodgeTriggers++; }
    if (node is WhenObjectHit struck) { hitTrigger = struck; hitTriggers++; }
    if (node is GiveItemsNode give) { fullGift = give; gifts++; }
    if (node is CheckQuestStepNode) stepChecks++;
}

if (parryDrills > 0 || stepChecks > 0)
{
    return Leave("refused: the story already has a parry drill or a step check (already applied?)");
}

if (eirikSays == null || duels != 1 || dodgeTriggers != 1 || gifts != 1 || hitTriggers != 1 || duel.companion == null || hitTrigger.target == null)
{
    return Leave($"refused: the story isn't as expected (Eirik's lines {(eirikSays != null)}, duels {duels}, dodge triggers {dodgeTriggers}, " +
                 $"hit triggers {hitTriggers}, gifts {gifts})");
}

Damageable dummy = hitTrigger.target;
SaveableEntity dummySaved = dummy.GetComponent<SaveableEntity>();
if (dummy.name != "Eirik's Dummy" || dummySaved == null)
{
    return Leave($"refused: the dummy the lesson counts is {dummy.name}, not Eirik's Dummy with a Saveable Entity");
}

int nodesBefore = story.Nodes.Count, linksBefore = story.Links.Count;
string dummyIdBefore = dummySaved.Id;

// The two Quest Events, with their values in before they are written.
GameEventDefinition MakeEvent(string file, string id, string display)
{
    string path = Root + "Events/" + file + ".asset";
    var made = UnityEngine.ScriptableObject.CreateInstance<GameEventDefinition>();
    var data = new UnityEditor.SerializedObject(made);
    data.FindProperty("id").stringValue = id;
    data.FindProperty("displayName").stringValue = display;
    data.ApplyModifiedPropertiesWithoutUndo();
    UnityEditor.AssetDatabase.CreateAsset(made, path);
    return made;
}

GameEventDefinition dodged = MakeEvent("MorningLessonDodged", "prologue.morning_lesson_dodged", "Dodged in the Morning Lesson");
GameEventDefinition parried = MakeEvent("MorningLessonParried", "prologue.morning_lesson_parried", "Parried Eirik in the Morning Lesson");

// A Morning by the Fire: after "Hear the others out by the fire", in order, the dummy, a dodge, a parry. Handed in to Sigrid as before.
var quest = new UnityEditor.SerializedObject(morning);
quest.FindProperty("objectivesInOrder").boolValue = true;
UnityEditor.SerializedProperty steps = quest.FindProperty("objectives");
void Step(int index, string text, int amount, GameEventDefinition raised)
{
    if (steps.arraySize < index + 1)
    {
        steps.arraySize = index + 1;
    }

    UnityEditor.SerializedProperty step = steps.GetArrayElementAtIndex(index);
    step.FindPropertyRelative("type").intValue = (int)ObjectiveType.QuestEvent;
    step.FindPropertyRelative("description").stringValue = text;
    step.FindPropertyRelative("amount").intValue = amount;
    step.FindPropertyRelative("questEvent").objectReferenceValue = raised;
    step.FindPropertyRelative("countAlreadyOwned").boolValue = false;
}

Step(1, "Strike the dummy three times ({key:Attack})", 3, hit);
Step(2, "Dodge ({key:Dodge})", 1, dodged);
Step(3, "Parry Eirik: raise your guard ({key:Guard}) just before his blow lands", 1, parried);
quest.ApplyModifiedPropertiesWithoutUndo();
UnityEditor.EditorUtility.SetDirty(morning);

// Eirik's Dummy is on the prologue's only road now: it never falls (Sparring Dummy holds it at 1 and mends it when left alone), is never
// removed, and takes a new save id so a prologue save that already lost it gets it back. All three are overrides on the prefab instance.
if (dummy.GetComponent<SparringDummy>() == null)
{
    UnityEditor.Undo.AddComponent<SparringDummy>(dummy.gameObject);
}

var dummyBody = new UnityEditor.SerializedObject(dummy);
dummyBody.FindProperty("destroyOnDeath").boolValue = false;
dummyBody.ApplyModifiedProperties();
dummySaved.AssignNewId();

// The story: laid out below the full lesson's nodes.
if (wasOpen)
{
    UnityEditor.Undo.RecordObject(story, "Eirik's short lesson");
}

T Add<T>(T node, float x, float y) where T : StoryNode
{
    node.position = new UnityEngine.Vector2(x, y);
    story.AddNode(node);
    return node;
}

SayNode Aside(string line) => new SayNode
{
    speaker = new StorySpeaker
    {
        player = false, name = eirikSays.speaker.name, model = eirikSays.speaker.model, portrait = eirikSays.speaker.portrait,
        voice = eirikSays.speaker.voice, voiceFrom = eirikSays.speaker.voiceFrom,
    },
    line = line, aside = true, afterFightPause = false,
};

const float Top = 1300f;
var heardOut = Add(new WhenQuestEvent { questEvent = met, once = true }, 40f, Top);
var dummyFirst = Add(Aside("Dummy first, then me. Watch my shoulders: the blow is coming when they drop."), 340f, Top);
var gift = Add(new GiveItemsNode { equip = true, onlyWhatIsMissing = true, items = { new ItemAmount(sword, 1) } }, 340f, Top + 170f);
var dodgeStep = Add(new CheckQuestStepNode { quest = morning, step = 3 }, 340f, Top + 340f);
var countDodge = Add(new RaiseQuestEventNode { questEvent = dodged }, 640f, Top + 340f);
var nowMe = Add(Aside(DrillLine), 640f, Top + 510f);
var squareUp = Add(new WaitNode { seconds = 3f }, 640f, Top + 680f);
var drill = Add(new SparNode { companion = duel.companion, yieldAt = duel.yieldAt, endsAt = CompanionSpar.Ending.Parry }, 940f, Top + 680f);
var countParry = Add(new RaiseQuestEventNode { questEvent = parried }, 1240f, Top + 510f);
var strike = Add(Aside(ParriedLine), 1240f, Top + 680f);
var goAgain = Add(Aside(AgainLine), 1240f, Top + 850f);
var breath = Add(new WaitNode { seconds = 5f }, 1540f, Top + 850f);
var secondGo = Add(new SparNode { companion = duel.companion, yieldAt = duel.yieldAt, endsAt = CompanionSpar.Ending.ParryOrDodgeThrough }, 1840f, Top + 850f);
var strikeBack = Add(Aside(SecondGoLine), 2140f, Top + 850f);
var enough = Add(Aside(EnoughLine), 2140f, Top + 1020f);
var loaded = Add(new WhenSceneStarts { once = false }, 40f, Top + 1020f);
var parryStep = Add(new CheckQuestStepNode { quest = morning, step = 4 }, 340f, Top + 1020f);

int open = (int)QuestStepState.Open;
const int companionWon = 1, playerParried = 2;
story.Connect(heardOut, 0, dummyFirst);
story.Connect(heardOut, 0, gift);
story.Connect(dodgeTrigger, 0, dodgeStep);
story.Connect(dodgeStep, open, countDodge);
story.Connect(dodgeStep, open, nowMe);
story.Connect(dodgeStep, open, squareUp);
story.Connect(squareUp, 0, drill);
story.Connect(drill, playerParried, countParry);
story.Connect(drill, playerParried, strike);
story.Connect(drill, companionWon, goAgain);
story.Connect(goAgain, 0, breath);
story.Connect(breath, 0, secondGo);
// The second go: a parry or a dodge through passes; a second fall ends the lesson anyway, so nobody is held up on the only road.
story.Connect(secondGo, playerParried, countParry);
story.Connect(secondGo, playerParried, strikeBack);
story.Connect(secondGo, companionWon, countParry);
story.Connect(secondGo, companionWon, enough);
story.Connect(loaded, 0, parryStep);
story.Connect(parryStep, open, squareUp);
fullGift.onlyWhatIsMissing = true;

var problems = story.FindProblems();
UnityEditor.EditorUtility.SetDirty(story);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
UnityEditor.AssetDatabase.SaveAssetIfDirty(morning);
bool saved = UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
string report = $"MorningCamp steps 1 -> {morning.Objectives.Count} (in order {morning.ObjectivesInOrder}); story nodes {nodesBefore} -> {story.Nodes.Count}, " +
                $"links {linksBefore} -> {story.Links.Count}; dummy: Sparring Dummy {dummy.GetComponent<SparringDummy>() != null}, destroys on death " +
                $"{dummy.DestroysOnDeath}, id {dummyIdBefore} -> {dummySaved.Id}; problems: {(problems.Count == 0 ? "none" : string.Join("; ", problems))}; " +
                $"scene saved {saved}";
return Leave(report);
