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
    // Room for a workplace's whole set (Repair, Open, Worker, Upgrade, Priority, Send, Another, Move, Take down).
    private const int MostButtons = 9;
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

    public RectTransform Root => root;

    public bool IsShown => root.gameObject.activeSelf;

    public KeeperSelectionCard(RectTransform canvas, KeeperTip tip)
    {
        UIStyle style = UIStyle.Current;
        this.tip = tip;
        float width = Pad * 2f + MostButtons * ButtonWidth + (MostButtons - 1) * Gap;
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
            buttons.Add(MakeButton(Pad + i * (ButtonWidth + Gap), Pad + HeadHeight));
        }

        root.gameObject.SetActive(false);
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
        // As wide as the buttons it shows (at least four's room for the name and fact).
        int shownButtons = Mathf.Clamp(actions.Count, 4, MostButtons);
        float buttonsWidth = Pad * 2f + shownButtons * ButtonWidth + (shownButtons - 1) * Gap;
        float words = Mathf.Max(name.GetPreferredValues(title).x, fact.GetPreferredValues(line).x);
        float width = Mathf.Clamp(Pad * 2f + 62f + Mathf.Ceil(words) + 12f, buttonsWidth, MostWidth);
        // The same thing shown again only grows the card (its counts changing every read made it twitch: the review of 2026-11-30).
        if (title == shownTitle)
        {
            width = Mathf.Max(width, root.sizeDelta.x);
        }

        shownTitle = title;
        if (!Mathf.Approximately(width, root.sizeDelta.x))
        {
            root.sizeDelta = new Vector2(width, root.sizeDelta.y);
            name.rectTransform.sizeDelta = new Vector2(width - Pad * 2f - 62f, name.rectTransform.sizeDelta.y);
            fact.rectTransform.sizeDelta = new Vector2(width - Pad * 2f - 62f, fact.rectTransform.sizeDelta.y);
        }

        // The buttons centred under a wider card, not left with a gap at the end.
        int count = Mathf.Min(actions.Count, buttons.Count);
        float row = count * ButtonWidth + Mathf.Max(0, count - 1) * Gap;
        float startX = Mathf.Max(Pad, (width - row) * 0.5f);
        for (int i = 0; i < buttons.Count; i++)
        {
            Button button = buttons[i];
            KeeperAction action = i < actions.Count ? actions[i] : null;
            button.Action = action;
            button.Rect.gameObject.SetActive(action != null);
            button.Rect.anchoredPosition = new Vector2(startX + i * (ButtonWidth + Gap), button.Rect.anchoredPosition.y);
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
            : action.IsDefault ? $"{action.Title}. (Right-click it to do this at once.)" : action.Title + ".";
        tip.Show(action.Word, words, button.Rect);
    }
}
