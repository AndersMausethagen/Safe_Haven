using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Keeper's view's orders, as a slim bar along the bottom (the way Manor Lords, Frostpunk and Gord keep their commands: icons in
/// groups, a word under each, the sentence on hover). Each command is an icon button that lights while it is under way (a ring being
/// drawn, the horn sounding), goes grey with the reason in its tooltip when it can't be given, and can carry a count (rings drawn,
/// posts set). Groups: the Haven's work (felling, quarrying), its defence (posts, the horn) and the Haven itself (build, its window,
/// back to one's feet). A plain helper; KeeperHud owns it and refreshes it a few times a second.
/// </summary>
public sealed class KeeperCommandBar
{
    // A command centre (the user, 2026-11-30, with a picture: category tabs above, the chosen category's tools below, "much more flexible
    // than one long toolbar"): the tabs along the top, one group's square buttons under them, so eighteen orders no longer crowd one row.
    // Slim (the user, 2026-11-30: "The bottom menu does take up way too much space"): the world is the main thing.
    private const float ButtonWidth = 56f;
    private const float ButtonHeight = 56f;
    private const float Gap = 6f;
    private const float Pad = 8f;
    private const float TabWidth = 100f;
    private const float TabHeight = 30f;
    private const float TabGap = 4f;
    private const float IconSize = 26f;
    // How far the tabs reach down over the tools' panel.
    private const float Overlap = 4f;

    /// <summary>One order: what it looks like, whether it can be given (null) or why not, whether it is under way, its count, and what
    /// it does.</summary>
    public sealed class Command
    {
        public string Icon;
        public string Caption;
        public Func<string> Title;
        public Func<string> Why = () => null;
        public Func<bool> Lit = () => false;
        public Func<int> Count = () => 0;
        public Func<bool> Shown = () => true;
        public Func<string> Words = () => "";
        public Action Run;
        /// <summary>Its own key (GameInput.Keeper*), shown in its corner and its title; null for none.</summary>
        public Func<UnityEngine.InputSystem.InputAction> Key = () => null;
    }

    private sealed class Slot
    {
        public Command Command;
        public RectTransform Rect;
        public Button Button;
        public Image Fill;
        public Image Rim;
        public Image Icon;
        public TMP_Text Caption;
        public TMP_Text KeyLabel;
        public RectTransform Badge;
        public TMP_Text BadgeLabel;
        public string Why = "-";
        public bool Lit;
        public int Count = -1;
        public int Group;
    }

    private sealed class Tab
    {
        public RectTransform Rect;
        public Image Fill;
        public Image Rim;
        public Image Icon;
        public TMP_Text Word;
    }

    private readonly List<Slot> slots = new List<Slot>();
    private readonly List<Tab> tabs = new List<Tab>();
    private int shownGroup;
    private readonly KeeperTip tip;
    private Slot pointed;
    // The order lit with a controller's d-pad (-1: none); A gives it.
    private int focused = -1;

    /// <summary>True while an order is lit with the d-pad.</summary>
    public bool HasFocus => focused >= 0;

    /// <summary>The bar itself (for the key line above it and the overlap audit).</summary>
    public RectTransform Root { get; }

    /// <summary>Builds the bar at the bottom of <paramref name="canvas"/> with <paramref name="groups"/> of commands, each under its title.</summary>
    public KeeperCommandBar(RectTransform canvas, KeeperTip tip, IReadOnlyList<(string title, Command[] commands)> groups)
    {
        UIStyle style = UIStyle.Current;
        this.tip = tip;
        int most = 0;
        foreach ((string _, Command[] commands) in groups)
        {
            most = Mathf.Max(most, commands.Length);
        }

        float tabsWidth = groups.Count * TabWidth + (groups.Count - 1) * TabGap;
        float toolsWidth = most * ButtonWidth + (most - 1) * Gap;
        width = Mathf.Max(tabsWidth, Pad * 2f + toolsWidth);
        float panelHeight = Pad * 2f + ButtonHeight;
        // The tabs a strip of their own over the tools' panel (the review of 2026-11-30: navigation apart from the tools), the panel only
        // as wide as the chosen tab's tools.
        Root = CodeUI.Box("Keeper Commands", canvas, new Vector2(0.5f, 0f), new Vector2(width, TabHeight + panelHeight - Overlap), new Vector2(0f, 18f));
        Root.pivot = new Vector2(0.5f, 0f);
        Root.anchoredPosition = new Vector2(0f, 14f);
        panel = HearthKit.Card(Root, "Tools", 0f, TabHeight - Overlap, width, panelHeight, 0.55f, KeeperHud.Ground);

        // The tabs, centred along the top, over the panel's edge.
        float tabX = (width - tabsWidth) * 0.5f;
        for (int g = 0; g < groups.Count; g++)
        {
            tabs.Add(MakeTab(groups[g].title, g, tabX + g * (TabWidth + TabGap), 0f));
        }

        // Each group's buttons, centred under the tabs; only the chosen group's are shown.
        for (int g = 0; g < groups.Count; g++)
        {
            Command[] commands = groups[g].commands;
            float rowWidth = commands.Length * ButtonWidth + (commands.Length - 1) * Gap;
            float x = (width - rowWidth) * 0.5f;
            foreach (Command command in commands)
            {
                Slot slot = MakeSlot(command, x, TabHeight - Overlap + Pad);
                slot.Group = g;
                slots.Add(slot);
                x += ButtonWidth + Gap;
            }
        }

        ShowGroup(0);
    }

    private readonly RectTransform panel;
    private readonly float width;

    // The tools' panel as wide as the chosen tab's tools, centred.
    private void FitPanel()
    {
        int count = 0;
        foreach (Slot slot in slots)
        {
            count += slot.Group == shownGroup ? 1 : 0;
        }

        float panelWidth = Pad * 2f + Mathf.Max(1, count) * ButtonWidth + Mathf.Max(0, count - 1) * Gap;
        panel.anchoredPosition = new Vector2((width - panelWidth) * 0.5f, panel.anchoredPosition.y);
        panel.sizeDelta = new Vector2(panelWidth, panel.sizeDelta.y);
    }

    /// <summary>The group whose tools are shown (a tab clicked, or a tool's key used: its tab comes up with it).</summary>
    public void ShowGroup(int group)
    {
        shownGroup = Mathf.Clamp(group, 0, Mathf.Max(0, tabs.Count - 1));
        UIStyle style = UIStyle.Current;
        for (int i = 0; i < tabs.Count; i++)
        {
            bool on = i == shownGroup;
            Tab tab = tabs[i];
            // The chosen tab picked out by a bright gold rim and words on the same dark ground (a light fill washed its word out).
            tab.Fill.color = on ? HearthKit.Faded(style.Control, KeeperViewSettings.Current.PanelAlpha) : KeeperHud.Ground;
            tab.Rim.color = on ? style.AccentBright : HearthKit.Faded(style.Accent, 0.3f);
            // The chosen tab lit in the accent, the others quiet.
            tab.Word.color = on ? style.AccentBright : style.Muted;
            tab.Icon.color = on ? style.AccentBright : HearthKit.Faded(style.Muted, 0.9f);
        }

        if (focused >= 0 && focused < slots.Count && slots[focused].Group != shownGroup)
        {
            // Its words went with it (the review: the tip stayed over a hidden button).
            focused = -1;
            tip.Hide();
        }

        FitPanel();
        Refresh(true);
    }

    private static string TabIcon(string title) => title switch
    {
        "Work" => "Axe",
        "People" => "Lead",
        "Defence" => "Sword",
        "Views" => "Eye",
        "Haven" => "House",
        _ => "Star",
    };

    // "Its orders: Fell, Quarry, Mark, Clear." (those shown now).
    private string ToolsIn(int group)
    {
        var names = new List<string>();
        foreach (Slot slot in slots)
        {
            if (slot.Group == group && slot.Command.Shown())
            {
                names.Add(slot.Command.Caption);
            }
        }

        return names.Count > 0 ? $"Its orders: {string.Join(", ", names)}." : "Nothing to order here yet.";
    }

    private Tab MakeTab(string title, int group, float x, float y)
    {
        UIStyle style = UIStyle.Current;
        var tab = new Tab();
        tab.Rect = CodeUI.At(title, Root, x, y, TabWidth, TabHeight);
        tab.Fill = HearthKit.Sliced(tab.Rect.gameObject.AddComponent<Image>(), style.Card, 1.4f);
        tab.Rim = HearthKit.Rim(tab.Rect, 0.5f, 1.4f);
        var button = tab.Rect.gameObject.AddComponent<Button>();
        button.targetGraphic = tab.Fill;
        HearthKit.Tint(button);
        UIHighlight.On(tab.Rect.gameObject);
        button.onClick.AddListener(() => ShowGroup(group));
        // What the tab holds, on hover (every part of the view says what it is: the user, 2026-11-30).
        var hover = tab.Rect.gameObject.AddComponent<UIHover>();
        hover.Entered = () => tip.Show(title, ToolsIn(group), tab.Rect);
        hover.Exited = tip.Hide;
        tab.Icon = HearthKit.Icon(tab.Rect, TabIcon(title), 12f, (TabHeight - 16f) * 0.5f, 16f);
        tab.Word = CodeUI.Label("Word", tab.Rect, 34f, 0f, TabWidth - 38f, TabHeight, 13f, style.Text, TextAlignmentOptions.MidlineLeft);
        tab.Word.text = title;
        tab.Word.overflowMode = TextOverflowModes.Overflow;
        if (style.TitleFont != null)
        {
            tab.Word.font = style.TitleFont;
        }

        return tab;
    }

    private Slot MakeSlot(Command command, float x, float y)
    {
        UIStyle style = UIStyle.Current;
        var slot = new Slot { Command = command };
        slot.Rect = CodeUI.At(command.Caption, Root, x, y, ButtonWidth, ButtonHeight);
        slot.Fill = HearthKit.Sliced(slot.Rect.gameObject.AddComponent<Image>(), style.Card, 1.4f);
        slot.Rim = HearthKit.Rim(slot.Rect, 0.5f, 1.4f);
        slot.Button = slot.Rect.gameObject.AddComponent<Button>();
        slot.Button.targetGraphic = slot.Fill;
        HearthKit.Tint(slot.Button);
        UIHighlight.On(slot.Rect.gameObject);
        slot.Button.onClick.AddListener(() =>
        {
            if (slot.Why == null)
            {
                command.Run?.Invoke();
                Refresh(true);
            }
        });
        var hover = slot.Rect.gameObject.AddComponent<UIHover>();
        hover.Entered = () =>
        {
            pointed = slot;
            ShowTip(slot);
        };
        hover.Exited = () =>
        {
            if (pointed == slot)
            {
                pointed = null;
                tip.Hide();
            }
        };

        slot.Icon = HearthKit.Icon(slot.Rect, command.Icon, (ButtonWidth - IconSize) * 0.5f, 5f, IconSize);
        slot.Caption = CodeUI.Label("Caption", slot.Rect, 1f, ButtonHeight - 18f, ButtonWidth - 2f, 14f, 12f, style.Text, TextAlignmentOptions.Center);
        slot.Caption.overflowMode = TextOverflowModes.Overflow;
        // Sized down to fit the narrow button ("Take down"), never below a readable size (the review of 2026-11-30).
        slot.Caption.enableAutoSizing = true;
        slot.Caption.fontSizeMin = 10.5f;
        slot.Caption.fontSizeMax = 12f;
        slot.Caption.text = command.Caption;

        // Its key in the top left corner, small (none on a pad: the d-pad walks the bar).
        slot.KeyLabel = CodeUI.Label("Key", slot.Rect, 5f, 2f, 20f, 12f, 8.5f, style.Muted, TextAlignmentOptions.TopLeft);
        slot.KeyLabel.overflowMode = TextOverflowModes.Overflow;
        slot.KeyLabel.raycastTarget = false;
        slot.KeyLabel.text = "";

        // A count in the corner (rings drawn, posts set).
        slot.Badge = CodeUI.At("Badge", slot.Rect, ButtonWidth - 22f, -6f, 26f, 18f);
        Image plate = HearthKit.Sliced(slot.Badge.gameObject.AddComponent<Image>(), style.Card, 2f);
        plate.color = style.ControlOn;
        plate.raycastTarget = false;
        HearthKit.Rim(slot.Badge, 0.8f, 2f);
        slot.BadgeLabel = CodeUI.Label("Count", slot.Badge, 0f, 0f, 26f, 18f, 11f, style.AccentBright, TextAlignmentOptions.Center);
        slot.BadgeLabel.fontStyle = FontStyles.Bold;
        slot.BadgeLabel.overflowMode = TextOverflowModes.Overflow;
        slot.Badge.gameObject.SetActive(false);
        return slot;
    }

    /// <summary>Each command's look from its state, written again only when the state changed (<paramref name="all"/>: every one).</summary>
    public void Refresh(bool all = false)
    {
        UIStyle style = UIStyle.Current;
        // A tool started by its key in another tab (a ring being drawn, the horn): its tab comes up with it, after this pass.
        int bringUp = -1;
        foreach (Slot slot in slots)
        {
            Command command = slot.Command;
            bool listed = command.Shown();
            bool shown = listed && slot.Group == shownGroup;
            if (slot.Rect.gameObject.activeSelf != shown)
            {
                slot.Rect.gameObject.SetActive(shown);
            }

            string why = command.Why();
            bool lit = why == null && command.Lit();
            if (listed && slot.Group != shownGroup && lit && !slot.Lit && bringUp < 0)
            {
                bringUp = slot.Group;
            }
            int count = command.Count();
            if (!all && why == slot.Why && lit == slot.Lit && count == slot.Count)
            {
                continue;
            }

            slot.Why = why;
            slot.Lit = lit;
            slot.Count = count;
            bool can = why == null;
            bool focus = focused >= 0 && focused < slots.Count && slots[focused] == slot;
            // A little of the world through them too, less than through the panel (they are what is clicked).
            slot.Fill.color = HearthKit.Faded(!can ? style.Disabled : lit ? style.ControlOn : focus ? style.ControlLit : style.Control,
                Mathf.Lerp(KeeperViewSettings.Current.PanelAlpha, 1f, 0.5f));
            slot.Rim.color = focus ? style.AccentBright
                : !can ? HearthKit.Faded(style.Inactive, 0.35f) : HearthKit.Faded(lit ? style.AccentBright : style.Accent, lit ? 0.95f : 0.5f);
            slot.Icon.color = !can ? style.Inactive : lit ? style.AccentBright : HearthKit.IconColour(command.Icon);
            slot.Caption.color = !can ? style.Inactive : lit ? style.AccentBright : style.Text;
            slot.Badge.gameObject.SetActive(count > 0);
            slot.BadgeLabel.text = count.ToString();
            UnityEngine.InputSystem.InputAction key = command.Key();
            slot.KeyLabel.text = key != null && !InputDevices.UsingGamepad ? GameInput.KeyLabel(key) : "";
            // Quiet: a hint for those who look, not a word on the button.
            slot.KeyLabel.color = HearthKit.Faded(!can ? style.Inactive : style.Muted, 0.6f);
            if (pointed == slot || focus)
            {
                ShowTip(slot);
            }
        }

        if (bringUp >= 0)
        {
            ShowGroup(bringUp);
        }
    }

    /// <summary>Lights the next (or previous) order that is shown, its words above it; from none, the first (or last).</summary>
    public void Step(int direction)
    {
        if (slots.Count == 0 || direction == 0)
        {
            return;
        }

        int at = focused;
        for (int tries = 0; tries < slots.Count; tries++)
        {
            at = at < 0 ? (direction > 0 ? 0 : slots.Count - 1) : (at + direction + slots.Count) % slots.Count;
            if (slots[at].Command.Shown())
            {
                break;
            }
        }

        // Past the last of a tab's tools, on into the next tab.
        if (slots[at].Group != shownGroup)
        {
            ShowGroup(slots[at].Group);
        }

        SetFocus(at);
    }

    /// <summary>Gives the lit order (when it can be given), and lets go of it.</summary>
    public void RunFocused()
    {
        if (focused < 0)
        {
            return;
        }

        Slot slot = slots[focused];
        SetFocus(-1);
        if (slot.Why == null)
        {
            slot.Command.Run?.Invoke();
            Refresh(true);
        }
        else
        {
            GameMessages.Post(slot.Why, MessageKind.Warning);
        }
    }

    /// <summary>Lets go of the lit order. False when none was lit.</summary>
    public bool ClearFocus()
    {
        if (focused < 0)
        {
            return false;
        }

        SetFocus(-1);
        return true;
    }

    private void SetFocus(int index)
    {
        int before = focused;
        focused = index;
        if (before >= 0 && before < slots.Count)
        {
            Restyle(slots[before]);
        }

        if (index < 0)
        {
            tip.Hide();
            return;
        }

        Restyle(slots[index]);
        ShowTip(slots[index]);
    }

    // The lit order's rim bright and its face raised, over its state's look.
    private void Restyle(Slot slot)
    {
        slot.Count = -1;
        Refresh(true);
    }

    private void ShowTip(Slot slot)
    {
        string words = slot.Why ?? slot.Command.Words();
        string title = slot.Command.Title != null ? slot.Command.Title() : slot.Command.Caption;
        UnityEngine.InputSystem.InputAction key = slot.Command.Key();
        if (key != null && !InputDevices.UsingGamepad)
        {
            title += $" ({GameInput.KeyLabel(key)})";
        }

        tip.Show(title, GameInput.WithRebinds(words ?? ""), slot.Rect);
    }
}
