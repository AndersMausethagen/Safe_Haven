using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// New Game's first question once this computer has walked the prologue (BeginAtHaven.IsOffered): walk the road again, the default,
/// or begin at the Haven. Beginning there asks what the road would have asked, on picture cards: the weapon taken from Sigrid's cart and
/// why the player came (the motive the Haven's portal remembers), never picked for them. It only hands the answer back; the main menu
/// starts the game (MainMenuView). Built in code when first opened, from the same parts as the character creation screen.
/// </summary>
public sealed class BeginJourneyScreen : MonoBehaviour
{
    private const float PanelWidth = 1400f;
    private const float PanelHeight = 980f;
    private const float PathWidth = 356f;
    private const float PathPicture = 200f;
    private const float WeaponWidth = 150f;
    private const float WeaponPicture = 110f;
    private const float MotiveWidth = 240f;
    private const float MotivePicture = 150f;
    private const float Gap = 18f;

    private static BeginJourneyScreen current;

    private readonly List<KitPictureCard> weaponCards = new List<KitPictureCard>();
    private readonly List<KitPictureCard> motiveCards = new List<KitPictureCard>();
    private GameObject window;
    private RectTransform panel;
    private RectTransform choices;
    private KitPictureCard walkCard;
    private KitPictureCard beginCard;
    private TMP_Text weaponQuestion;
    private TMP_Text motiveQuestion;
    private TMP_Text helpLine;
    private Button next;
    private PrologueDefinition prologue;
    private bool beginning;
    private int weapon = -1;
    private int motive = -1;
    private int openedFrame = -1;
    private Action<BeginAtHaven.Choice?> chosen;
    private Action cancelled;

    /// <summary>True while the screen is up.</summary>
    public static bool IsOpen => current != null && current.window.activeSelf;

    /// <summary>Shows the screen, walking the road picked.</summary>
    /// <param name="walkPicture">The walk's card picture when the prologue has none of its own (the opening's poster); empty shows a kit icon.</param>
    /// <param name="shown">What to show picked (coming back from the character screen); null for the default, the walk.</param>
    /// <param name="onChosen">Gets null to walk the road, or the weapon and motive to begin at the Haven with.</param>
    /// <param name="onCancelled">Runs when the player backs out.</param>
    public static void Open(PrologueDefinition prologue, Sprite walkPicture, BeginAtHaven.Choice? shown, Action<BeginAtHaven.Choice?> onChosen,
        Action onCancelled = null)
    {
        if (current == null)
        {
            Create();
        }

        current.Begin(prologue, walkPicture, shown, onChosen, onCancelled);
    }

    private static void Create()
    {
        var root = new GameObject("Begin Journey Screen");
        root.SetActive(false);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 800;
        UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
        root.AddComponent<GraphicRaycaster>();
        var screen = root.AddComponent<BeginJourneyScreen>();
        screen.Build(root.transform);
        root.SetActive(true);
        current = screen;
    }

    private void Begin(PrologueDefinition from, Sprite walkPicture, BeginAtHaven.Choice? shown, Action<BeginAtHaven.Choice?> onChosen, Action onCancelled)
    {
        prologue = from;
        chosen = onChosen;
        cancelled = onCancelled;
        bool valid = shown.HasValue && BeginAtHaven.IsValid(from, shown.Value);
        beginning = valid;
        weapon = valid ? shown.Value.Weapon : -1;
        motive = valid ? shown.Value.Motive : -1;

        Sprite walk = from.WalkPicture != null ? from.WalkPicture : walkPicture;
        walkCard.ShowPainting(walk);
        if (walk == null)
        {
            walkCard.ShowPicture(null, "Path");
        }

        Sprite homePicture = from.HavenPicture;
        beginCard.ShowPainting(homePicture);
        if (homePicture == null)
        {
            beginCard.ShowPicture(null, "House");
        }

        weaponQuestion.text = from.WeaponQuestion;
        motiveQuestion.text = from.MotiveQuestion;
        FillWeapons();
        FillMotives();
        openedFrame = Time.frameCount;
        window.SetActive(true);
        Refresh();
        ShowHelp(beginning ? NextStep() : WalkHelp);
        if (EventSystem.current != null)
        {
            Button first = (beginning ? beginCard : walkCard).Root.GetComponent<Button>();
            EventSystem.current.SetSelectedGameObject(InputDevices.UsingGamepad ? first.gameObject : null);
        }
    }

    private void OnEnable()
    {
        if (GameInput.Pause != null) GameInput.Pause.performed += OnBackPressed;
        if (GameInput.Cancel != null) GameInput.Cancel.performed += OnBackPressed;
    }

    private void OnDisable()
    {
        if (GameInput.Pause != null) GameInput.Pause.performed -= OnBackPressed;
        if (GameInput.Cancel != null) GameInput.Cancel.performed -= OnBackPressed;
    }

    private void OnDestroy()
    {
        if (current == this)
        {
            current = null;
        }
    }

    private void OnBackPressed(InputAction.CallbackContext context)
    {
        // Not the press that brought it back (Escape on the character screen opens this again in the same frame).
        if (window.activeSelf && openedFrame != Time.frameCount)
        {
            Close(cancelled);
        }
    }

    private void Close(Action then)
    {
        window.SetActive(false);
        chosen = null;
        cancelled = null;
        then?.Invoke();
    }

    private void Confirm()
    {
        if (beginning && !Ready)
        {
            ShowHelp(NextStep());
            return;
        }

        BeginAtHaven.Choice? answer = beginning ? new BeginAtHaven.Choice(weapon, motive) : (BeginAtHaven.Choice?)null;
        Action<BeginAtHaven.Choice?> then = chosen;
        Close(null);
        then?.Invoke(answer);
    }

    private bool Ready => BeginAtHaven.IsValid(prologue, new BeginAtHaven.Choice(weapon, motive));

    // ----- Building -----

    private const string WalkHelp = "Walk the road from the meadow with the expedition, as the story begins.";
    private const string BeginHelp = "Start at home beside the old portal, with what the road gives. For those who have walked it before.";

    private void Build(Transform root)
    {
        UIStyle style = UIStyle.Current;
        RectTransform dim = OptionsWidgets.Rect("Dim", root);
        OptionsWidgets.Stretch(dim);
        dim.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.78f);
        window = dim.gameObject;

        panel = OptionsWidgets.Place(OptionsWidgets.Rect("Panel", dim), new Vector2(0.5f, 0.5f), new Vector2(PanelWidth, PanelHeight), Vector2.zero);
        panel.gameObject.AddComponent<FitInsideParent>();
        panel.gameObject.AddComponent<Image>().color = OptionsWidgets.Panel;
        var rim = panel.gameObject.AddComponent<Outline>();
        rim.effectColor = OptionsWidgets.WindowRim;
        rim.effectDistance = new Vector2(2f, -2f);
        HearthlineArt.AddFrame(panel, style, RaidDirector.Current != null);

        TMP_Text title = OptionsWidgets.Text("Title", panel, "How Will You Begin?", 38f, OptionsWidgets.Title);
        OptionsWidgets.Place((RectTransform)title.transform, new Vector2(0f, 1f), new Vector2(900f, 56f), new Vector2(36f, -22f));
        title.fontStyle = FontStyles.Bold;

        float pathLeft = (PanelWidth - PathWidth * 2f - Gap * 2f) * 0.5f;
        walkCard = PathCard("Walk the Road", WalkHelp, pathLeft, false);
        beginCard = PathCard("Begin at the Haven", BeginHelp, pathLeft + PathWidth + Gap * 2f, true);

        // What beginning at the Haven asks, shown only while it is picked.
        choices = CodeUI.At("Begin Choices", panel, 0f, 352f, PanelWidth, 460f);
        weaponQuestion = CodeUI.Label("Weapon Question", choices, 0f, 0f, PanelWidth, 32f, 24f, style.Accent, TextAlignmentOptions.Center);
        motiveQuestion = CodeUI.Label("Motive Question", choices, 0f, 214f, PanelWidth, 32f, 24f, style.Accent, TextAlignmentOptions.Center);

        helpLine = OptionsWidgets.Text("Help", panel, "", 21f, OptionsWidgets.Muted);
        OptionsWidgets.Place((RectTransform)helpLine.transform, new Vector2(0f, 0f), new Vector2(1000f, 48f), new Vector2(36f, 84f));

        RectTransform bottom = OptionsWidgets.Place(OptionsWidgets.Rect("Footer", panel), new Vector2(0f, 0f), new Vector2(PanelWidth - 72f, 50f), new Vector2(36f, 20f));
        Button back = OptionsWidgets.Button("Back", bottom, "Back", 22f, () => Close(cancelled), out _);
        OptionsWidgets.Place((RectTransform)back.transform, new Vector2(0f, 0.5f), new Vector2(220f, 50f), Vector2.zero);
        next = OptionsWidgets.Button("Next", bottom, "Next", 22f, Confirm, out _);
        OptionsWidgets.Place((RectTransform)next.transform, new Vector2(1f, 0.5f), new Vector2(260f, 50f), Vector2.zero);

        window.SetActive(false);
    }

    private KitPictureCard PathCard(string name, string help, float x, bool begin)
    {
        var card = new KitPictureCard(panel, name, PathWidth, PathPicture, 1, 26f, () => ShowHelp(help), RestoreHelp);
        card.SetName(name);
        card.Place(x, 100f);
        Clickable(card, () =>
        {
            beginning = begin;
            Refresh();
            ShowHelp(begin ? NextStep() : help);
        });
        return card;
    }

    private static void Clickable(KitPictureCard card, Action clicked)
    {
        var press = card.Root.gameObject.AddComponent<Button>();
        press.targetGraphic = card.Root.GetComponent<Image>();
        press.onClick.AddListener(() => clicked());
    }

    // As many weapon cards as the definition offers, a row in the middle.
    private void FillWeapons()
    {
        IReadOnlyList<PrologueWeaponChoice> offered = prologue.WeaponChoices;
        while (weaponCards.Count < offered.Count)
        {
            int index = weaponCards.Count;
            var card = new KitPictureCard(choices, "Weapon " + index, WeaponWidth, WeaponPicture, 2, 16f, () => ShowHelp(WeaponHelp(index)), RestoreHelp);
            Clickable(card, () =>
            {
                weapon = index;
                Refresh();
                ShowHelp(Ready ? WeaponHelp(index) : NextStep());
            });
            weaponCards.Add(card);
        }

        float left = (PanelWidth - (offered.Count * WeaponWidth + (offered.Count - 1) * Gap)) * 0.5f;
        for (int i = 0; i < weaponCards.Count; i++)
        {
            KitPictureCard card = weaponCards[i];
            ItemDefinition item = i < offered.Count ? offered[i].Weapon : null;
            card.SetActive(item != null);
            if (item == null)
            {
                continue;
            }

            card.ShowPicture(item.Icon, "Sword");
            card.SetName(item.DisplayName);
            card.Place(left + i * (WeaponWidth + Gap), 40f);
        }
    }

    private void FillMotives()
    {
        IReadOnlyList<PrologueMotive> offered = prologue.Motives;
        while (motiveCards.Count < offered.Count)
        {
            int index = motiveCards.Count;
            var card = new KitPictureCard(choices, "Motive " + index, MotiveWidth, MotivePicture, 2, 18f, null, null);
            Clickable(card, () =>
            {
                motive = index;
                Refresh();
                ShowHelp(NextStep());
            });
            motiveCards.Add(card);
        }

        float left = (PanelWidth - (offered.Count * MotiveWidth + (offered.Count - 1) * Gap)) * 0.5f;
        for (int i = 0; i < motiveCards.Count; i++)
        {
            KitPictureCard card = motiveCards[i];
            PrologueMotive shown = i < offered.Count ? offered[i] : null;
            card.SetActive(shown != null);
            if (shown == null)
            {
                continue;
            }

            if (shown.Picture != null)
            {
                card.ShowPainting(shown.Picture);
            }
            else
            {
                card.ShowPicture(null, shown.Icon);
            }

            card.SetName(shown.Label);
            card.Place(left + i * (MotiveWidth + Gap), 254f);
        }
    }

    // The picked cards rimmed bright; the begin choices shown only while beginning at the Haven is picked.
    private void Refresh()
    {
        UIStyle style = UIStyle.Current;
        walkCard.SetLook(false, beginning ? (Color?)null : style.AccentBright);
        beginCard.SetLook(false, beginning ? style.AccentBright : (Color?)null);
        choices.gameObject.SetActive(beginning);
        for (int i = 0; i < weaponCards.Count; i++)
        {
            weaponCards[i].SetLook(false, i == weapon ? style.AccentBright : (Color?)null);
        }

        for (int i = 0; i < motiveCards.Count; i++)
        {
            motiveCards[i].SetLook(false, i == motive ? style.AccentBright : (Color?)null);
        }

        next.interactable = !beginning || Ready;
    }

    // What the weapon choice gives: the weapon and what comes with it ("1 Crude Wooden Bow, 99 Crude Stone Arrow").
    private string WeaponHelp(int index) =>
        index >= 0 && index < prologue.WeaponChoices.Count ? AmountText.Describe(prologue.WeaponChoices[index].Items) : "";

    private string NextStep() =>
        weapon < 0 && motive < 0 ? "Pick a weapon and why you came."
        : weapon < 0 ? "Pick a weapon."
        : motive < 0 ? "Pick why you came."
        : BeginHelp;

    private void ShowHelp(string line) => helpLine.text = line;

    // The pointer left a card: back to what the screen is waiting for.
    private void RestoreHelp() => ShowHelp(beginning ? NextStep() : WalkHelp);

    // Entering Play doesn't reload scripts in this project: what a session left in the statics goes (EngineHazardTests).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;
}
