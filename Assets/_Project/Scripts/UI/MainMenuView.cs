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

    // "Ann invited you": continue into the newest save and walk through to them, or not now (the join review of 2026-11-28: the menu
    // said nothing, the line went to a message feed the menu doesn't have).
    private void ShowInvite()
    {
        CoopSession coop = CoopSession.Current;
        string from = coop != null ? coop.PendingInviteFrom : null;
        if (inviteBanner != null)
        {
            Destroy(inviteBanner.gameObject);
            inviteBanner = null;
        }

        if (string.IsNullOrEmpty(from))
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        Transform canvas = newGameButton.GetComponentInParent<Canvas>().rootCanvas.transform;
        inviteBanner = CodeUI.Box("Invite Banner", canvas, new Vector2(0.5f, 1f), new Vector2(720f, 150f), new Vector2(0f, -40f));
        inviteBanner.pivot = new Vector2(0.5f, 1f);
        HearthKit.Card(inviteBanner, "Back", 0f, 0f, 720f, 150f, 0.94f, style.Panel, 1.4f);
        bool canJoin = latest != null;
        TMP_Text line = CodeUI.Label("Line", inviteBanner, 24f, 18f, 672f, 60f, 22f, style.Text, TextAlignmentOptions.Center);
        line.text = canJoin ? $"<b>{from}</b> invited you to play together." : $"<b>{from}</b> invited you. Start a game first: you can join once you reach your Haven.";
        if (canJoin)
        {
            CodeUI.AddButton("Join", inviteBanner, 120f, 86f, 260f, UIRole.Kind.PrimaryButton, () =>
            {
                Destroy(inviteBanner.gameObject);
                LoadGame();
            }, out _).text = "Continue and join";
        }

        CodeUI.AddButton("Not now", inviteBanner, canJoin ? 400f : 230f, 86f, 200f, UIRole.Kind.Button, () =>
        {
            coop.DropPendingInvite();
            Destroy(inviteBanner.gameObject);
        }, out _).text = "Not now";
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
