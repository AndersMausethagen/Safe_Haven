using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// The start menu: start a new game, carry on with the newest save (shown with what it is), pick another from the saved
/// games, change the options, watch a cinematic seen before again, or quit. It only reads saves to describe them; starting and loading go through
/// SaveGameService. A new game gets a save of its own, so it never touches the others.
/// </summary>
public sealed class MainMenuView : MonoBehaviour
{
    [Tooltip("Turns the ids in a save file back into items, resources and recipes.")]
    [SerializeField] private ContentDatabase content;
    [Tooltip("Where a new game starts.")]
    [SerializeField] private string newGameScene = "Prologue_MistyWoods";
    [Tooltip("Played when a new game starts, before its first scene: the backstory. Empty goes straight to the scene.")]
    [SerializeField] private CinematicDefinition openingCinematic;
    [Tooltip("Loads the first scene in the background while the cinematic plays, so the wait after it is short.")]
    [SerializeField] private bool loadDuringCinematic = true;
    [Tooltip("The prologue a new game walks. Once this computer has finished it, New Game also offers Begin at the Haven, with the arrival " +
        "the walk gives (BeginAtHaven). Empty: never offered.")]
    [SerializeField] private PrologueDefinition prologue;
    [Tooltip("Where an existing save goes when its own scene no longer exists. Never restart its prologue.")]
    [SerializeField] private string fallbackLoadScene = "SafeHaven";
    [Tooltip("The prologue a new game walks. A friend's invite can be joined before walking it: the new character visits in the kit it " +
             "carries home (its Worn Gear Comes Home) and walks it later. Empty: they visit with nothing on.")]
    [SerializeField] private PrologueDefinition prologue;
    [Tooltip("Seconds the menu waits for a friend's game to answer a join, and again for their Haven to arrive once connected, before it " +
             "gives up and can be used again. Cancel gives up at once.")]
    [SerializeField, Min(5f)] private float joinPatience = 60f;
    [SerializeField] private Button newGameButton;
    [SerializeField] private Button loadGameButton;
    [SerializeField] private Button exitButton;
    [Tooltip("Empty: made at start as a copy of the Exit button, which moves down to make room.")]
    [SerializeField] private Button savesButton;
    [Tooltip("Empty: made at start as a copy of the Exit button, which moves down to make room.")]
    [SerializeField] private Button optionsButton;
    [Tooltip("Opens the cinematics seen on this computer, to watch again. Empty: made at start as a copy of the Exit button.")]
    [SerializeField] private Button cinematicsButton;
    [Tooltip("How far the Exit button moves down for each button made.")]
    [SerializeField, Min(0f)] private float buttonSpacing = 72f;
    [Tooltip("Describes the save under the Load Game button.")]
    [SerializeField] private TMP_Text saveInfoLabel;
    [Tooltip("Reports problems, such as a damaged save.")]
    [SerializeField] private TMP_Text statusLabel;
    [Tooltip("The playtest Discord's invite link, for the early alpha notice's button. Empty: the notice names the Discord without a button.")]
    [SerializeField] private string discordInvite = "https://discord.gg/7zsqRyW2dx";

    private SaveSlotInfo latest;
    // Walking through to a friend from here (JoinWith): the menu waits, its buttons off, until the visit loads or the join fails.
    private bool joining;
    private float joinGivesUpAt;
    // Connected to the friend's game while walking through: their Haven is on its way, and the patience counts again from here.
    private bool throughToHost;

    private void Awake()
    {
        savesButton = savesButton != null ? savesButton : AddButton("Saved Games Button", "SAVED GAMES");
        optionsButton = optionsButton != null ? optionsButton : AddButton("Options Button", "OPTIONS");
        cinematicsButton = cinematicsButton != null ? cinematicsButton : AddButton("Cinematics Button", "CINEMATICS");
        // With the buttons made, the column is fitted to the screen's height: on a 16:9 screen it ran off both ends.
        if (!exitButton.transform.parent.TryGetComponent(out FitColumnToScreen _))
        {
            exitButton.transform.parent.gameObject.AddComponent<FitColumnToScreen>();
        }
    }

    // A copy of the Exit button in its place; Exit moves down one step.
    private Button AddButton(string objectName, string text)
    {
        Button button = Instantiate(exitButton, exitButton.transform.parent);
        button.name = objectName;
        TMP_Text label = button.GetComponentInChildren<TMP_Text>();
        if (label != null)
        {
            label.text = text;
        }

        var exitRect = (RectTransform)exitButton.transform;
        ((RectTransform)button.transform).anchoredPosition = exitRect.anchoredPosition;
        exitRect.anchoredPosition += Vector2.down * buttonSpacing;
        return button;
    }

    private void OnEnable()
    {
        newGameButton.onClick.AddListener(NewGame);
        loadGameButton.onClick.AddListener(LoadGame);
        exitButton.onClick.AddListener(Exit);
        savesButton.onClick.AddListener(OpenSaves);
        optionsButton.onClick.AddListener(OpenOptions);
        cinematicsButton.onClick.AddListener(OpenCinematics);
    }

    private void OnDisable()
    {
        newGameButton.onClick.RemoveListener(NewGame);
        loadGameButton.onClick.RemoveListener(LoadGame);
        exitButton.onClick.RemoveListener(Exit);
        savesButton.onClick.RemoveListener(OpenSaves);
        optionsButton.onClick.RemoveListener(OpenOptions);
        cinematicsButton.onClick.RemoveListener(OpenCinematics);
    }

    private void Start()
    {
        statusLabel.text = "";
        RefreshSave();
        // The early alpha notice, once each time the game starts (the user, 2026-11-28).
        AlphaDisclaimer.ShowOnce(discordInvite);
        // A newer build on itch than this one: said here, with the way to get it (the user, 2026-12-01).
        UpdateNotice.ShowWhenBehind(this);
        // A friend's invite waiting for a game to bring (Steam started the game to join, or the invite came here).
        if (CoopSession.Current != null)
        {
            CoopSession.Current.JoinPending += ShowInvite;
            ShowInvite();
        }
    }

    private void RefreshSave()
    {
        savesButton.interactable = SaveGameService.HasSave;
        // Every save began with a new game, and so with the opening.
        if (SaveGameService.HasSave)
        {
            CinematicArchive.Remember(openingCinematic);
        }

        cinematicsButton.interactable = CinematicsScreen.HasAny;
        latest = SaveGameService.LatestSave();
        loadGameButton.interactable = latest != null;
        if (latest != null)
        {
            saveInfoLabel.text = !string.IsNullOrEmpty(latest.RaidCutShort) ? $"{latest.Name}: a raid into {latest.RaidCutShort} was cut short. Continue goes back to the portal."
                : latest.VisitingOnly ? $"{latest.Name}: has only visited friends. Continue plays the prologue."
                : $"{latest.Name}, last saved {latest.SavedAt.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)}";
        }
        else
        {
            saveInfoLabel.text = SaveGameService.HasSave
                ? $"<color={UIStyle.Current.DangerHex}>No save can be loaded. See Saved Games.</color>"
                : "No saved game yet. The prologue saves safe checkpoints; press F5 at home to save.";
        }
    }

    // A new game starts by making its character; once this computer has walked the prologue, by choosing first whether to walk it again
    // (the default) or begin at the Haven (the user's answer 6 of deep dive 2, 2026-12-10).
    private void NewGame() => ChooseStart(null);

    private void ChooseStart(BeginAtHaven.Choice? shown)
    {
        if (!BeginAtHaven.IsOffered(prologue, PrologueRecord.FinishedHere(prologue), PlayingAsAGuest))
        {
            CharacterCreationScreen.Open(StartNewGame);
            return;
        }

        // Back on the character screen comes back here, as picked.
        BeginJourneyScreen.Open(prologue, openingCinematic != null ? openingCinematic.Poster : null, shown, choice =>
            CharacterCreationScreen.Open(look =>
            {
                if (choice.HasValue)
                {
                    BeginAtHome(look, choice.Value);
                }
                else
                {
                    StartNewGame(look);
                }
            }, () => ChooseStart(choice)));
    }

    // In a friend's game as their guest: a guest never sees Begin at the Haven.
    private static bool PlayingAsAGuest => CoopSession.Current != null && CoopSession.Current.IsActive && !CoopSession.Current.IsHost;

    // Begin at the Haven: The Catch, the walk's own ending (skippable as any cinematic), while home loads; then home, with the arrival the
    // walk gives written into the new game as it begins (BeginAtHaven.Arrive). The opening stays in Cinematics, seen on the walk before.
    private void BeginAtHome(CharacterAppearance look, BeginAtHaven.Choice choice)
    {
        PrologueDefinition road = prologue;
        if (road.EndingCinematic == null)
        {
            ArriveHome(road, look, choice);
            return;
        }

        SetButtons(false);
        if (road.LoadHomeDuringCinematic)
        {
            SceneTransition.Preload(road.HomeScene);
        }

        CinematicScreen.Play(road.EndingCinematic, () => ArriveHome(road, look, choice));
    }

    private void ArriveHome(PrologueDefinition road, CharacterAppearance look, BeginAtHaven.Choice choice)
    {
        bool started = SaveGameService.TryStartNewGame(road.HomeScene, look, () => BeginAtHaven.Arrive(road, choice), out string problem);
        SetButtons(!started);
        if (!started)
        {
            statusLabel.text = problem;
        }
    }

    // The backstory first, when there is one; the new game itself begins as it ends or is skipped.
    private void StartNewGame(CharacterAppearance look)
    {
        if (openingCinematic == null)
        {
            BeginNewGame(look);
            return;
        }

        SetButtons(false);
        if (loadDuringCinematic)
        {
            SceneTransition.Preload(newGameScene);
        }

        CinematicScreen.Play(openingCinematic, () => BeginNewGame(look));
    }

    private void BeginNewGame(CharacterAppearance look)
    {
        bool started = SaveGameService.TryStartNewGame(newGameScene, look, out string problem);
        SetButtons(!started);
        if (!started)
        {
            statusLabel.text = problem;
        }
    }

    private void LoadGame()
    {
        if (latest == null)
        {
            return;
        }

        if (SaveGameService.TryLoad(latest.Slot, content, fallbackLoadScene, out string problem))
        {
            SetButtons(false);
        }
        else
        {
            statusLabel.text = problem;
            RefreshSave();
        }
    }

    private void OpenSaves() => SavesScreen.Open(content, fallbackLoadScene, RefreshSave, () => SetButtons(false));

    private static void OpenOptions() => OptionsScreen.Open();

    private void OpenCinematics() => CinematicsScreen.Open(RefreshSave);

    private static void Exit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private RectTransform inviteBanner;

    // "Ann invited you" (the join review of 2026-11-28: the menu said nothing, the line went to a message feed the menu doesn't have).
    // Deep dive 2, decision 3: a friend can join at once, before walking the prologue (JourneyRoad). With no journey yet: join now as a
    // new character, or play the prologue first. With one that has only visited: join with it again. With one under way: continue into
    // it and walk through to them once home, as before. A new character can always join at once.
    private void ShowInvite()
    {
        // Walking through already: the banner with its Cancel stays (an invite that comes meanwhile shows once the join is over).
        if (joining)
        {
            return;
        }

        CoopSession coop = CoopSession.Current;
        string from = coop != null ? coop.PendingInviteFrom : null;
        CloseInvite();
        if (string.IsNullOrEmpty(from))
        {
            return;
        }

        TMP_Text line = OpenBanner();
        if (latest == null)
        {
            line.text = $"<b>{from}</b> invited you. Join now and play the prologue later, or play it first.";
            AddInviteButton("Join", 0, UIRole.Kind.PrimaryButton, JoinAsNewCharacter).text = "Join now";
            AddInviteButton("Prologue First", 1, UIRole.Kind.Button, () =>
            {
                CloseInvite();
                CharacterCreationScreen.Open(StartNewGame, ShowInvite);
            }).text = "Prologue first";
        }
        else
        {
            line.text = $"<b>{from}</b> invited you to play together.";
            SaveSlotInfo journey = latest;
            AddInviteButton("Join", 0, UIRole.Kind.PrimaryButton, () =>
            {
                CloseInvite();
                if (journey.VisitingOnly)
                {
                    JoinWithSaved(journey.Slot);
                }
                else
                {
                    LoadGame();
                }
            }).text = journey.VisitingOnly ? "Join" : "Continue and join";
            AddInviteButton("New Character", 1, UIRole.Kind.Button, JoinAsNewCharacter).text = "New character";
        }

        AddInviteButton("Not now", 2, UIRole.Kind.Button, () =>
        {
            coop.DropPendingInvite();
            CloseInvite();
        }).text = "Not now";
    }

    // The banner at the top of the menu, with its line of words (the invite, or the walk through to a friend).
    private TMP_Text OpenBanner()
    {
        UIStyle style = UIStyle.Current;
        Transform canvas = newGameButton.GetComponentInParent<Canvas>().rootCanvas.transform;
        inviteBanner = CodeUI.Box("Invite Banner", canvas, new Vector2(0.5f, 1f), new Vector2(720f, 150f), new Vector2(0f, -40f));
        inviteBanner.pivot = new Vector2(0.5f, 1f);
        HearthKit.Card(inviteBanner, "Back", 0f, 0f, 720f, 150f, 0.94f, style.Panel, 1.4f);
        return CodeUI.Label("Line", inviteBanner, 24f, 18f, 672f, 60f, 22f, style.Text, TextAlignmentOptions.Center);
    }

    // Three buttons in a row under the line.
    private TMP_Text AddInviteButton(string objectName, int column, UIRole.Kind role, UnityEngine.Events.UnityAction onClick) =>
        CodeUI.AddButton(objectName, inviteBanner, 30f + column * 225f, 86f, 210f, role, onClick, out _);

    private void CloseInvite()
    {
        if (inviteBanner != null)
        {
            Destroy(inviteBanner.gameObject);
            inviteBanner = null;
        }
    }

    // Join now, the prologue later: a character made here goes to the friend at once (SaveGameService.TryStartJourneyToVisit), after the
    // backstory as a new game has it. Backing out of the character screen brings the invite back.
    private void JoinAsNewCharacter()
    {
        CloseInvite();
        CharacterCreationScreen.Open(StartJourneyToVisit, ShowInvite);
    }

    private void StartJourneyToVisit(CharacterAppearance look)
    {
        if (openingCinematic == null)
        {
            BeginJourneyToVisit(look);
            return;
        }

        SetButtons(false);
        CinematicScreen.Play(openingCinematic, () => BeginJourneyToVisit(look));
    }

    private void BeginJourneyToVisit(CharacterAppearance look)
    {
        if (prologue == null)
        {
            Debug.LogWarning("Main Menu View has no Prologue: a friend joining before walking it visits with nothing on.", this);
        }

        if (!SaveGameService.TryStartJourneyToVisit(newGameScene, look, prologue != null ? prologue.KitCarriedHome() : null, out SaveData journey,
                out string problem))
        {
            CantJoin(problem);
            return;
        }

        JoinWith(journey);
    }

    // A journey that has only visited goes to the friend again without being played here (its prologue waits for Continue).
    private void JoinWithSaved(string slot)
    {
        if (!SaveGameService.TryBringJourney(slot, content, out SaveData journey, out string problem))
        {
            CantJoin(problem);
            return;
        }

        JoinWith(journey);
    }

    private void JoinWith(SaveData journey)
    {
        CoopSession coop = CoopSession.Current;
        string from = coop != null ? coop.PendingInviteFrom : null;
        string problem = "Playing together isn't available.";
        if (coop == null || !coop.JoinFromMenu(journey, out problem))
        {
            CantJoin(problem);
            return;
        }

        joining = true;
        throughToHost = false;
        joinGivesUpAt = Time.unscaledTime + joinPatience;
        // Everything else waits, but the game can still be left, and the walk called off (the menu stayed locked for good when the
        // friend's game never sent its Haven).
        SetButtons(false);
        exitButton.interactable = true;
        statusLabel.text = "";
        CloseInvite();
        OpenBanner().text = $"Walking through to <b>{from}</b>...";
        AddInviteButton("Cancel", 1, UIRole.Kind.Button, () => GiveUpJoining("")).text = "Cancel";
    }

    private void CantJoin(string problem)
    {
        joining = false;
        HavenVisit.Bring(null);
        SetButtons(true);
        RefreshSave();
        statusLabel.text = problem;
        ShowInvite();
    }

    // The walk through to a friend called off (Cancel) or given up: the session closes, so a late answer from their game can't take
    // whatever is played next into their Haven.
    private void GiveUpJoining(string problem)
    {
        if (!joining)
        {
            return;
        }

        if (CoopSession.Current != null)
        {
            CoopSession.Current.Leave(false);
        }

        CantJoin(problem);
    }

    // While walking through: the friend's Haven loading takes the menu away; a join that failed or got no answer gives it back. The
    // patience counts to the connection, and again from it to the Haven's arrival (a big Haven takes a while to send).
    private void Update()
    {
        if (!joining || HavenVisit.IsVisiting || SceneTransition.IsBusy)
        {
            return;
        }

        CoopSession coop = CoopSession.Current;
        if (coop != null && coop.State == CoopState.Joined && !throughToHost)
        {
            throughToHost = true;
            joinGivesUpAt = Time.unscaledTime + joinPatience;
        }

        bool failed = coop == null || (!coop.IsActive && !string.IsNullOrEmpty(coop.LastProblem));
        bool noAnswer = Time.unscaledTime >= joinGivesUpAt;
        if (failed || noAnswer)
        {
            GiveUpJoining(failed && coop != null ? coop.LastProblem : "Your friend's game didn't answer. Ask them to invite you again.");
        }
    }

    private void OnDestroy()
    {
        if (CoopSession.Current != null)
        {
            CoopSession.Current.JoinPending -= ShowInvite;
        }
    }

    private void SetButtons(bool interactable)
    {
        newGameButton.interactable = interactable;
        loadGameButton.interactable = interactable;
        exitButton.interactable = interactable;
        savesButton.interactable = interactable;
        optionsButton.interactable = interactable;
        cinematicsButton.interactable = interactable && CinematicsScreen.HasAny;
    }
}
