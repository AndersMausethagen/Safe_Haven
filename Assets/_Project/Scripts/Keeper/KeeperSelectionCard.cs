using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The selection card of the Keeper's view (Docs/KeepersViewUX_2026-11-30.md, step 3): what is selected (a picture, its name, one
/// fact) and a row of its commands (KeeperActions), each a picture with a word under it, the default rimmed in gold, greyed with the
/// reason on hover when it can't be given. Docked over the bar's left end. A plain helper; KeeperHud owns it and fills it a few times a
/// second.
/// </summary>
public sealed class KeeperSelectionCard
{
    // Room for a workplace's whole set (Repair, Open, Worker, Assign…, Upgrade, Water, Bring in, Priority, Send, Who…, Another, Move,
    // Take down), in two rows past PerRow.
    private const int MostButtons = 14;
    private const int PerRow = 8;
    // The row of portraits over the card for a command that is a pick (KeeperAction.Choices: Assign…, Job…, Who…).
    private const int MostChoices = 12;
    private const float ChoiceSize = 70f;
    private const float ButtonWidth = 66f;
    private const float ButtonHeight = 74f;
    private const float Gap = 6f;
    private const float Pad = 12f;
    private const float HeadHeight = 62f;
    private const float MostWidth = 720f;
    private string shownTitle;

    private sealed class Button
    {
        public RectTransform Rect;
        public Image Fill;
        public Image Rim;
        public Image Icon;
        public TMP_Text Word;
        public KeeperAction Action;
    }

    private readonly RectTransform root;
    private readonly KeeperTip tip;
    private readonly Image picture;
    private readonly TMP_Text initial;
    private readonly TMP_Text name;
    private readonly TMP_Text fact;
    private readonly List<Button> buttons = new List<Button>();
    private Button pointed;
    private readonly RectTransform strip;
    private readonly TMP_Text stripTitle;
    private readonly List<KitPictureCard> choiceCards = new List<KitPictureCard>();
    private readonly List<KeeperChoice> shownChoices = new List<KeeperChoice>();
    private KeeperAction choosing;
    private int rows = 1;

    public RectTransform Root => root;

    public bool IsShown => root.gameObject.activeSelf;

    public KeeperSelectionCard(RectTransform canvas, KeeperTip tip)
    {
        UIStyle style = UIStyle.Current;
        this.tip = tip;
        float width = Pad * 2f + PerRow * ButtonWidth + (PerRow - 1) * Gap;
        root = HearthKit.Card(canvas, "Keeper Selection", 0f, 0f, width, Pad + HeadHeight + ButtonHeight + Pad, 0.6f, KeeperHud.Ground);
        root.anchorMin = root.anchorMax = new Vector2(0f, 0f);
        root.pivot = new Vector2(0f, 0f);
        HearthKit.Corners(root, 28f);
        RectTransform frame = HearthKit.Card(root, "Frame", Pad, Pad, 50f, 50f, 0.6f, style.Inset);
        picture = CodeUI.At("Picture", frame, 2f, 2f, 46f, 46f).gameObject.AddComponent<Image>();
        picture.preserveAspect = true;
        picture.raycastTarget = false;
        frame.Find("Rim").SetAsLastSibling();
        initial = CodeUI.Label("Initial", frame, 0f, 0f, 50f, 50f, 26f, style.Accent, TextAlignmentOptions.Center);
        name = CodeUI.Label("Name", root, Pad + 62f, Pad + 2f, width - Pad * 2f - 62f, 26f, 19f, style.Text);
        name.overflowMode = TextOverflowModes.Overflow;
        fact = CodeUI.Label("Fact", root, Pad + 62f, Pad + 30f, width - Pad * 2f - 62f, 22f, 15f, style.Muted);
        fact.overflowMode = TextOverflowModes.Overflow;
        // Past the card's widest, set smaller rather than run off it.
        fact.enableAutoSizing = true;
        fact.fontSizeMin = 11f;
        fact.fontSizeMax = 15f;
        for (int i = 0; i < MostButtons; i++)
        {
            buttons.Add(MakeButton(Pad + (i % PerRow) * (ButtonWidth + Gap), Pad + HeadHeight + (i / PerRow) * (ButtonHeight + Gap)));
        }

        // The pick's row of portraits, over the card: a picture and name each, what they do now on hover.
        float stripWidth = Pad * 2f + MostChoices * ChoiceSize + (MostChoices - 1) * Gap;
        // Room for a two-line name under each picture ("Free the place"): never cut short.
        strip = HearthKit.Card(root, "Choices", 0f, 0f, stripWidth, 30f + ChoiceSize + 4f + 32f + Pad, 0.6f, KeeperHud.Ground);
        strip.anchorMin = strip.anchorMax = new Vector2(0f, 1f);
        strip.pivot = new Vector2(0f, 0f);
        strip.anchoredPosition = new Vector2(0f, 8f);
        stripTitle = CodeUI.Label("Title", strip, Pad, 6f, stripWidth - Pad * 2f, 22f, 15f, style.Accent);
        stripTitle.overflowMode = TextOverflowModes.Overflow;
        for (int i = 0; i < MostChoices; i++)
        {
            int index = i;
            var card = new KitPictureCard(strip, "Choice", ChoiceSize, ChoiceSize, 2, 12f, () => ShowChoiceTip(index), () => tip.Hide());
            card.Place(Pad + i * (ChoiceSize + Gap), 30f);
            var press = card.Root.gameObject.AddComponent<UnityEngine.UI.Button>();
            press.targetGraphic = card.Root.GetComponent<Image>();
            press.onClick.AddListener(() => Choose(index));
            choiceCards.Add(card);
        }

        strip.gameObject.SetActive(false);
        root.gameObject.SetActive(false);
    }

    /// <summary>True while a pick's portraits are shown over the card.</summary>
    public bool IsChoosing => strip.gameObject.activeSelf;

    /// <summary>Puts a pick's portraits away (a new selection, Back).</summary>
    public void CloseChoices()
    {
        choosing = null;
        shownChoices.Clear();
        strip.gameObject.SetActive(false);
    }

    private void OpenChoices(KeeperAction action)
    {
        if (choosing != null && choosing.Word == action.Word)
        {
            CloseChoices();
            return;
        }

        choosing = action;
        shownChoices.Clear();
        shownChoices.AddRange(action.Choices);
        UIStyle style = UIStyle.Current;
        int count = Mathf.Min(shownChoices.Count, MostChoices);
        for (int i = 0; i < choiceCards.Count; i++)
        {
            KitPictureCard card = choiceCards[i];
            KeeperChoice choice = i < count ? shownChoices[i] : null;
            card.SetActive(choice != null);
            if (choice == null)
            {
                continue;
            }

            card.ShowPicture(choice.Portrait, choice.Icon ?? "Lead");
            card.SetName(choice.Name);
            // Work they love rimmed bright; one that can't be picked dimmed.
            card.SetLook(choice.Why != null, choice.Loved ? style.AccentBright : (Color?)null);
        }

        stripTitle.text = shownChoices.Count > MostChoices ? $"{action.Title} (the first {MostChoices})" : action.Title;
        // As wide as its pictures, or its title, whichever is wider.
        float width = Pad * 2f + Mathf.Max(1, count) * ChoiceSize + Mathf.Max(0, count - 1) * Gap;
        float titleWidth = Pad * 2f + Mathf.Ceil(stripTitle.GetPreferredValues(stripTitle.text).x) + 8f;
        width = Mathf.Max(width, titleWidth, 260f);
        strip.sizeDelta = new Vector2(width, strip.sizeDelta.y);
        stripTitle.rectTransform.sizeDelta = new Vector2(width - Pad * 2f, stripTitle.rectTransform.sizeDelta.y);
        strip.gameObject.SetActive(true);
    }

    private void Choose(int index)
    {
        if (index < 0 || index >= shownChoices.Count)
        {
            return;
        }

        KeeperChoice choice = shownChoices[index];
        if (choice.Why != null)
        {
            GameMessages.Post(choice.Why, MessageKind.Warning);
            return;
        }

        CloseChoices();
        tip.Hide();
        choice.Run?.Invoke();
    }

    private void ShowChoiceTip(int index)
    {
        if (index < 0 || index >= shownChoices.Count)
        {
            return;
        }

        KeeperChoice choice = shownChoices[index];
        string words = (choice.Line ?? "") + (choice.Loved ? "\nLoves this work." : "")
            + (choice.Why != null ? $"\n<color={UIStyle.Current.DangerHex}>{choice.Why}</color>" : "");
        tip.Show(choice.Name, words, choiceCards[index].Root);
    }

    /// <summary>Places it over the bar's left end, a little above it.</summary>
    public void DockAbove(RectTransform bar)
    {
        if (bar == null)
        {
            return;
        }

        // The bar is centred at the bottom: the card's left edge with its left edge, above it.
        float left = bar.anchoredPosition.x - bar.sizeDelta.x * bar.pivot.x;
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
        root.anchoredPosition = new Vector2(left, bar.anchoredPosition.y + bar.sizeDelta.y + 44f);
    }

    public void Hide()
    {
        if (root.gameObject.activeSelf)
        {
            CloseChoices();
            root.gameObject.SetActive(false);
            if (pointed != null)
            {
                pointed = null;
                tip.Hide();
            }
        }
    }

    /// <summary>Fills it: <paramref name="sprite"/> (else <paramref name="icon"/>, else the name's first letter), the name, one fact and the
    /// commands, the first <see cref="MostButtons"/> of them.</summary>
    public void Show(Sprite sprite, string icon, string title, string line, IReadOnlyList<KeeperAction> actions)
    {
        UIStyle style = UIStyle.Current;
        root.gameObject.SetActive(true);
        Sprite shown = sprite != null ? sprite : style.Icon(icon);
        picture.sprite = shown;
        picture.enabled = shown != null;
        picture.color = sprite != null || shown == null ? Color.white : HearthKit.IconColour(icon);
        initial.text = shown == null && title.Length > 0 ? title.Substring(0, 1) : "";
        name.text = title;
        fact.text = line;
        // As wide as its buttons, or wider for a long line (a repair's materials), so the words stay on the card.
        // As wide as the buttons it shows (at least four's room for the name and fact), a second row past PerRow.
        int shownButtons = Mathf.Clamp(actions.Count, 4, PerRow);
        int wantRows = actions.Count > PerRow ? 2 : 1;
        if (wantRows != rows)
        {
            rows = wantRows;
            root.sizeDelta = new Vector2(root.sizeDelta.x, Pad + HeadHeight + rows * ButtonHeight + (rows - 1) * Gap + Pad);
        }
        float buttonsWidth = Pad * 2f + shownButtons * ButtonWidth + (shownButtons - 1) * Gap;
        float words = Mathf.Max(name.GetPreferredValues(title).x, fact.GetPreferredValues(line).x);
        float width = Mathf.Clamp(Pad * 2f + 62f + Mathf.Ceil(words) + 12f, buttonsWidth, MostWidth);
        // The same thing shown again only grows the card (its counts changing every read made it twitch: the review of 2026-11-30).
        if (title == shownTitle)
        {
            width = Mathf.Max(width, root.sizeDelta.x);
        }

        if (title != shownTitle)
        {
            CloseChoices();
        }

        shownTitle = title;
        if (!Mathf.Approximately(width, root.sizeDelta.x))
        {
            root.sizeDelta = new Vector2(width, root.sizeDelta.y);
            name.rectTransform.sizeDelta = new Vector2(width - Pad * 2f - 62f, name.rectTransform.sizeDelta.y);
            fact.rectTransform.sizeDelta = new Vector2(width - Pad * 2f - 62f, fact.rectTransform.sizeDelta.y);
        }

        // The buttons centred under a wider card, not left with a gap at the end; each row on its own.
        int count = Mathf.Min(actions.Count, buttons.Count);
        for (int i = 0; i < buttons.Count; i++)
        {
            Button button = buttons[i];
            KeeperAction action = i < actions.Count ? actions[i] : null;
            button.Action = action;
            button.Rect.gameObject.SetActive(action != null);
            int inRow = i < PerRow ? Mathf.Min(count, PerRow) : count - PerRow;
            float row = inRow * ButtonWidth + Mathf.Max(0, inRow - 1) * Gap;
            float startX = Mathf.Max(Pad, (width - row) * 0.5f);
            button.Rect.anchoredPosition = new Vector2(startX + (i % PerRow) * (ButtonWidth + Gap), button.Rect.anchoredPosition.y);
            if (action == null)
            {
                continue;
            }

            bool can = action.Why == null;
            button.Icon.sprite = style.Icon(action.Icon);
            button.Icon.color = can ? HearthKit.IconColour(action.Icon) : style.Inactive;
            button.Word.text = action.Word;
            button.Word.color = can ? style.Text : style.Inactive;
            button.Fill.color = can ? style.Control : style.Disabled;
            button.Rim.color = action.IsDefault && can ? style.AccentBright : HearthKit.Faded(can ? style.Accent : style.Inactive, can ? 0.5f : 0.35f);
            if (pointed == button)
            {
                ShowTip(button);
            }
        }
    }

    private Button MakeButton(float x, float y)
    {
        UIStyle style = UIStyle.Current;
        var button = new Button();
        button.Rect = CodeUI.At("Command", root, x, y, ButtonWidth, ButtonHeight);
        button.Fill = HearthKit.Sliced(button.Rect.gameObject.AddComponent<Image>(), style.Card, 1.4f);
        button.Rim = HearthKit.Rim(button.Rect, 0.5f, 1.4f);
        var press = button.Rect.gameObject.AddComponent<UnityEngine.UI.Button>();
        press.targetGraphic = button.Fill;
        HearthKit.Tint(press);
        UIHighlight.On(button.Rect.gameObject);
        press.onClick.AddListener(() => Run(button));
        var hover = button.Rect.gameObject.AddComponent<UIHover>();
        hover.Entered = () =>
        {
            pointed = button;
            ShowTip(button);
        };
        hover.Exited = () =>
        {
            if (pointed == button)
            {
                pointed = null;
                tip.Hide();
            }
        };

        button.Icon = HearthKit.Icon(button.Rect, "Star", (ButtonWidth - 34f) * 0.5f, 9f, 34f);
        button.Word = CodeUI.Label("Word", button.Rect, 2f, ButtonHeight - 26f, ButtonWidth - 4f, 22f, 14f, style.Text, TextAlignmentOptions.Center);
        button.Word.overflowMode = TextOverflowModes.Overflow;
        button.Word.enableAutoSizing = true;
        button.Word.fontSizeMin = 11f;
        button.Word.fontSizeMax = 14f;
        return button;
    }

    private void Run(Button button)
    {
        KeeperAction action = button.Action;
        if (action == null)
        {
            return;
        }

        if (action.Why != null)
        {
            GameMessages.Post(action.Why, MessageKind.Warning);
            return;
        }

        if (action.Choices != null)
        {
            OpenChoices(action);
            return;
        }

        CloseChoices();
        action.Run?.Invoke();
    }

    private void ShowTip(Button button)
    {
        KeeperAction action = button.Action;
        if (action == null)
        {
            return;
        }

        string words = action.Why != null ? $"{action.Title}.\n<color={UIStyle.Current.DangerHex}>{action.Why}</color>"
            : action.IsDefault ? $"{action.Title}. (Right-click it to do this at once.)"
            : action.Choices != null ? $"{action.Title}: click to see who, or what." : action.Title + ".";
        tip.Show(action.Word, words, button.Rect);
    }
}
