using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static CodeUI;

/// <summary>
/// A tab of the Haven window: headed shelves of rows on the left and, on the right, what the chosen row is, in detail, with its
/// button. It only draws the HavenShelf lists it is given. Rows are kept and reused, so reading again every second neither
/// allocates new objects nor loses the player's place in the list.
/// </summary>
public sealed class HavenListPage
{
    private const float Margin = 44f;
    private const float TitleTop = 20f;
    private const float ListTop = 88f;
    private const float DefaultDetailWidth = 400f;
    private const float DetailGap = 40f;
    private const float RowHeight = 62f;
    private const float RowGap = 8f;
    private const float ColumnGap = 10f;
    private const float HeadingHeight = 34f;
    private const float ShelfGap = 14f;
    private const float IconSize = 46f;
    private const float DefaultIconSize = 84f;
    private const float ActionHeight = 46f;
    private const float CompactHeight = 36f;
    private const float ActionGap = 8f;
    private const int MostActions = 4;

    private sealed class Row
    {
        public GameObject Root;
        public Image Frame;
        public Outline Rim;
        public Image Icon;
        public TMP_Text Glyph;
        public TMP_Text Name;
        public TMP_Text Line;
        public TMP_Text Badge;
        public Image Pin;
        public HavenEntry Entry;
    }

    // ----- Tiles (the Stores: redesign R2, the UI review of 2026-12-07; Valheim's and PoE2's stash read as a wall of pictures) -----

    private const float TileWide = 104f;
    private const float TileHigh = 116f;
    private const float TileIcon = 62f;
    private bool tiles;

    /// <summary>
    /// Shows the entries as picture tiles, as many across as fit: the picture, its count on it, its name under it and the line under that
    /// (a tracked material's "need 3 more"); a flag on what something tracked wants (HavenEntry.Pinned), an amber edge on what needs
    /// seeing to. Called once, before the first draw.
    /// </summary>
    public void UseTiles() => tiles = true;

    private float StepHeight => tiles ? TileHigh : RowHeight;

    private sealed class ActionButton
    {
        public GameObject Root;
        public Button Button;
        public UIRole Role;
        public TMP_Text Label;
        public HavenAction Action;
    }

    private readonly RectTransform root;
    private readonly float listWidth;
    private readonly int columns;
    private readonly float height;
    private readonly Action<HavenAction> runAction;
    private readonly List<Row> rows = new List<Row>();
    private readonly List<TMP_Text> headings = new List<TMP_Text>();
    private ScrollRect scroll;
    private RectTransform content;
    private TMP_Text note;
    private TMP_Text emptyNote;
    private GameObject detail;
    private Image detailIcon;
    private TMP_Text detailGlyph;
    private TMP_Text detailName;
    private TMP_Text detailStatus;
    private TMP_Text detailBody;
    private ScrollRect detailScroll;
    private float detailHeight;
    private readonly List<ActionButton> actions = new List<ActionButton>();
    private HavenEntry selectedEntry;
    private object selectedKey;
    private readonly float detailWidth;
    private readonly float detailIconSize;
    private readonly float detailIconWidth;
    private float detailBodyTop;

    /// <param name="runAction">Runs an entry's button; the window decides what else that means (closing, reading again).</param>
    /// <param name="detailPictureAspect">The detail picture's width over its height: 1 for icons and portraits, 16/9 for paintings.</param>
    public HavenListPage(RectTransform parent, string title, float width, float height, int columns, string emptyText, Action<HavenAction> runAction,
        float detailWidth = DefaultDetailWidth, float detailIconSize = DefaultIconSize, float detailPictureAspect = 1f, bool heroPicture = false)
    {
        this.detailWidth = detailWidth;
        this.detailIconSize = detailIconSize;
        detailIconWidth = detailIconSize * Mathf.Max(1f, detailPictureAspect);
        detailBodyTop = detailIconSize + 16f;
        hero = heroPicture;
        if (hero)
        {
            // The painting across the pane, the name on its foot, the words under it (redesign R5).
            this.detailIconSize = HeroHigh;
            detailIconWidth = Mathf.Min(detailWidth, HeroHigh * Mathf.Max(1f, detailPictureAspect));
            detailBodyTop = HeroHigh + 16f;
        }
        this.columns = Mathf.Max(1, columns);
        this.height = height;
        this.runAction = runAction;
        listWidth = width - Margin * 2f - detailWidth - DetailGap;
        UIStyle style = UIStyle.Current;
        root = At(title, parent, 0f, 0f, width, height);
        TMP_Text heading = Label("Title", root, Margin, TitleTop, listWidth, 48f, 34f, style.Text);
        style.Title(heading);
        heading.text = title;
        titleLabel = heading;
        // Clear of the carved rule under the title (it ran through "25 of 28 pages written": the UI review of 2026-12-07).
        note = Label("Note", root, Margin, TitleTop + 49f, listWidth, 22f, 17f, style.Muted);
        // Shrinks to fit its one line (the Lands note ran off it).
        note.enableAutoSizing = true;
        note.fontSizeMin = 12f;
        note.fontSizeMax = 17f;
        BuildList(style, emptyText);
        Hairline(root, Margin + listWidth + DetailGap * 0.5f, TitleTop, 1f, height - TitleTop - 10f, style);
        BuildDetail(style, Margin + listWidth + DetailGap);
    }

    /// <summary>Raised when an entry is shown in the detail pane, by choosing it or by being the one a draw falls on.</summary>
    public event Action<HavenEntry> Chosen;

    public void SetVisible(bool visible) => root.gameObject.SetActive(visible);

    public void ScrollToTop() => scroll.verticalNormalizedPosition = 1f;

    // ----- Finding (the Stores: the user, 2026-11-29, "sort by type, or filter by type ... search for an item") -----

    private const float FilterHeight = 40f;
    private TMP_Text titleLabel;
    private const float FilterGap = 10f;
    private TMP_InputField search;
    private string emptyText = "";
    private readonly List<(Button button, TMP_Text label, Image underline, string shelf)> shelfTabs = new List<(Button, TMP_Text, Image, string)>();
    private string shownShelf;
    private IReadOnlyList<HavenShelf> lastShelves;
    private string lastSummary;

    /// <summary>
    /// A search field and a tab for each shelf over the list (All first): only what matches the words, on the shelf chosen, is drawn.
    /// The tabs are named after the shelves of the first draw.
    /// </summary>
    public void EnableFinding()
    {
        if (search != null)
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        RectTransform field = At("Search", root, Margin, ListTop, 240f, FilterHeight);
        field.gameObject.AddComponent<Image>();
        field.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Slot);
        RectTransform area = Stretch("Text Area", field);
        area.offsetMin = new Vector2(12f, 4f);
        area.offsetMax = new Vector2(-12f, -4f);
        area.gameObject.AddComponent<RectMask2D>();
        TMP_Text text = Label("Text", area, 0f, 0f, 216f, 32f, 18f, style.Text);
        TMP_Text hint = Label("Hint", area, 0f, 0f, 216f, 32f, 18f, style.Muted);
        foreach (TMP_Text part in new[] { text, hint })
        {
            var rect = (RectTransform)part.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            part.alignment = TextAlignmentOptions.MidlineLeft;
        }

        hint.text = "Find…";
        search = field.gameObject.AddComponent<TMP_InputField>();
        search.textViewport = area;
        search.textComponent = text;
        search.placeholder = hint;
        search.lineType = TMP_InputField.LineType.SingleLine;
        search.onValueChanged.AddListener(_ => Redraw());
        KitSearchGuard.On(search);

        // The list moves down under the finding row.
        RectTransform list = (RectTransform)scroll.transform;
        list.anchoredPosition += Vector2.down * (FilterHeight + FilterGap);
        list.sizeDelta -= new Vector2(0f, FilterHeight + FilterGap);
    }

    private void BuildShelfTabs(IReadOnlyList<HavenShelf> shelves)
    {
        if (search == null || shelfTabs.Count > 0)
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        var names = new List<string> { null };
        foreach (HavenShelf shelf in shelves)
        {
            names.Add(shelf.Title);
        }

        // Beside the finding box while they fit at a readable width; else on a row of their own under it, across the list (the UI
        // review of 2026-12-07: eight shelves squeezed beside it ran past the column into the detail pane, their names clipped).
        const float Readable = 84f;
        float beside = (listWidth - 252f - (names.Count - 1) * 6f) / names.Count;
        bool ownRow = beside < Readable;
        float x = ownRow ? Margin : Margin + 240f + 12f;
        float y = ownRow ? ListTop + FilterHeight + FilterGap : ListTop + 2f;
        float width = ownRow ? (listWidth - (names.Count - 1) * 6f) / names.Count : beside;
        if (ownRow)
        {
            RectTransform list = (RectTransform)scroll.transform;
            list.anchoredPosition += Vector2.down * (FilterHeight + FilterGap);
            list.sizeDelta -= new Vector2(0f, FilterHeight + FilterGap);
        }

        foreach (string name in names)
        {
            string shelf = name;
            Button tab = AddTab("Shelf " + (name ?? "All"), root, x, y, width, FilterHeight - 4f, style, out TMP_Text label, out Image underline);
            label.text = name ?? "All";
            label.enableAutoSizing = true;
            label.fontSizeMin = 11f;
            label.fontSizeMax = 16f;
            tab.onClick.AddListener(() =>
            {
                shownShelf = shelf;
                Redraw();
                ScrollToTop();
            });
            shelfTabs.Add((tab, label, underline, shelf));
            x += width + 6f;
        }
    }

    private void Redraw()
    {
        if (lastShelves != null)
        {
            Draw(lastShelves, lastSummary);
        }
    }

    // What the finding row lets through: the shelf chosen, and entries whose name holds every word typed.
    private bool Shows(HavenShelf shelf) => search == null || shownShelf == null || shelf.Title == shownShelf;

    private bool Shows(HavenEntry entry)
    {
        string words = search != null ? search.text.Trim() : "";
        if (words.Length == 0)
        {
            return true;
        }

        foreach (string word in words.Split(' '))
        {
            if (word.Length > 0 && (entry.Name == null || entry.Name.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Draws the shelves, keeping the chosen entry when it is still there and otherwise choosing the first.</summary>
    public void Draw(IReadOnlyList<HavenShelf> shelves, string summary)
    {
        lastShelves = shelves;
        lastSummary = summary;
        BuildShelfTabs(shelves);
        foreach ((Button _, TMP_Text label, Image underline, string shelf) in shelfTabs)
        {
            underline.enabled = shelf == shownShelf;
            label.color = shelf == shownShelf ? UIStyle.Current.Accent : UIStyle.Current.Muted;
        }

        note.text = summary;
        // The carved rule under the title ran through this line (it hangs below the letters); the note does its work here.
        Transform rule = titleLabel != null ? titleLabel.transform.Find(HearthlineArt.RuleName) : null;
        if (rule != null && rule.gameObject.activeSelf)
        {
            rule.gameObject.SetActive(false);
        }

        UIStyle style = UIStyle.Current;
        int across = tiles ? Mathf.Max(1, Mathf.FloorToInt((listWidth + ColumnGap) / (TileWide + ColumnGap))) : columns;
        float rowWidth = (listWidth - ColumnGap * (across - 1)) / across;
        float y = 0f;
        int usedRows = 0;
        int usedHeadings = 0;
        HavenEntry first = null;
        selectedEntry = null;
        var shown = new List<HavenEntry>();
        foreach (HavenShelf shelf in shelves)
        {
            shown.Clear();
            if (Shows(shelf))
            {
                foreach (HavenEntry candidate in shelf.Entries)
                {
                    if (Shows(candidate))
                    {
                        shown.Add(candidate);
                    }
                }
            }

            if (shown.Count == 0)
            {
                continue;
            }

            TMP_Text heading = HeadingAt(usedHeadings++, style);
            heading.gameObject.SetActive(true);
            heading.rectTransform.anchoredPosition = new Vector2(0f, -y);
            heading.text = $"{shelf.Title.ToUpperInvariant()}  <color={UIStyle.Hex(style.Muted)}>{shown.Count}</color>";
            y += HeadingHeight;

            for (int i = 0; i < shown.Count; i++)
            {
                HavenEntry entry = shown[i];
                first ??= entry;
                if (entry.Key != null && Equals(entry.Key, selectedKey))
                {
                    selectedEntry = entry;
                }

                Row row = RowAt(usedRows++, style);
                row.Root.SetActive(true);
                ((RectTransform)row.Root.transform).anchoredPosition = new Vector2((i % across) * (rowWidth + ColumnGap), -(y + (i / across) * (StepHeight + RowGap)));
                ((RectTransform)row.Root.transform).sizeDelta = new Vector2(rowWidth, StepHeight);
                if (tiles)
                {
                    DrawTile(row, entry, rowWidth, style);
                }
                else
                {
                    DrawRow(row, entry, rowWidth, style);
                }
            }

            y += Mathf.CeilToInt(shown.Count / (float)across) * (StepHeight + RowGap) + ShelfGap;
        }

        for (int i = usedRows; i < rows.Count; i++)
        {
            rows[i].Root.SetActive(false);
            rows[i].Entry = null;
        }

        for (int i = usedHeadings; i < headings.Count; i++)
        {
            headings[i].gameObject.SetActive(false);
        }

        content.sizeDelta = new Vector2(listWidth, y);
        emptyNote.gameObject.SetActive(usedRows == 0);
        bool finding = search != null && (shownShelf != null || search.text.Trim().Length > 0);
        emptyNote.text = finding ? "Nothing here matches. Clear the words or choose All." : emptyText;
        selectedEntry ??= first;
        selectedKey = selectedEntry?.Key;
        foreach (Row row in rows)
        {
            if (row.Entry != null)
            {
                DrawChosen(row, row.Entry == selectedEntry, style);
            }
        }

        DrawDetail(style);
        RaiseChosen();
    }

    private void RaiseChosen()
    {
        if (selectedEntry == null)
        {
            return;
        }

        Chosen?.Invoke(selectedEntry);
        foreach (Row row in rows)
        {
            if (row.Entry == selectedEntry)
            {
                row.Badge.text = selectedEntry.Badge;
            }
        }
    }

    // A picture's shape in near-black, its colours gone: what is not known yet, but can be.
    private static readonly Color SilhouetteColour = new Color(0.06f, 0.045f, 0.035f, 0.85f);

    private void DrawRow(Row row, HavenEntry entry, float width, UIStyle style)
    {
        row.Entry = entry;
        bool dimmed = entry.State == HavenEntryState.Locked;
        row.Icon.gameObject.SetActive(entry.Icon != null);
        row.Icon.sprite = entry.Icon;
        row.Icon.color = dimmed && entry.Silhouette ? SilhouetteColour : dimmed ? new Color(1f, 1f, 1f, 0.35f) : entry.IconTint ?? Color.white;
        row.Glyph.gameObject.SetActive(entry.Icon == null);
        row.Glyph.text = string.IsNullOrEmpty(entry.Name) ? "" : entry.Name.Substring(0, 1).ToUpperInvariant();
        row.Glyph.color = dimmed ? style.Muted : style.Accent;
        row.Name.text = entry.Name;
        row.Name.color = dimmed ? style.Muted : style.Text;
        row.Line.text = entry.Line;
        row.Line.color = LineColour(entry.State, style);
        bool hasBadge = !string.IsNullOrEmpty(entry.Badge);
        row.Badge.text = entry.Badge;
        row.Badge.color = entry.State == HavenEntryState.Ready ? style.Accent : style.Text;
        float textWidth = width - IconSize - 28f - (hasBadge ? 62f : 8f);
        row.Name.rectTransform.sizeDelta = new Vector2(textWidth, 28f);
        row.Line.rectTransform.sizeDelta = new Vector2(textWidth, 22f);
        // A name alone sits in the middle of its row (a stash's things have no place line any more).
        Vector2 at = row.Name.rectTransform.anchoredPosition;
        row.Name.rectTransform.anchoredPosition = new Vector2(at.x, string.IsNullOrEmpty(entry.Line) ? -(RowHeight - 28f) * 0.5f : -7f);
        row.Badge.rectTransform.anchoredPosition = new Vector2(width - 62f, -8f);
    }

    private static Color LineColour(HavenEntryState state, UIStyle style)
    {
        switch (state)
        {
            case HavenEntryState.Working:
                return style.Accent;
            case HavenEntryState.Attention:
                return style.Warning;
            default:
                return style.Muted;
        }
    }

    private static void DrawChosen(Row row, bool on, UIStyle style)
    {
        // A tile that needs seeing to keeps an amber edge (a tracked material still short).
        bool marked = row.Pin != null && row.Entry != null && row.Entry.State == HavenEntryState.Attention;
        row.Frame.color = on ? style.ControlLit : style.Inset;
        // The chosen tile brighter and heavier than a marked one: both were the same gold edge.
        bool tile = row.Pin != null;
        row.Rim.effectColor = on ? (tile ? style.AccentBright : style.Accent) : marked ? style.Warning : style.Hairline;
        row.Rim.effectDistance = on ? new Vector2(tile ? 3f : 2f, tile ? -3f : -2f) : marked ? new Vector2(1.5f, -1.5f) : new Vector2(1f, -1f);
    }

    private void DrawTile(Row row, HavenEntry entry, float width, UIStyle style)
    {
        row.Entry = entry;
        row.Icon.gameObject.SetActive(entry.Icon != null);
        row.Icon.sprite = entry.Icon;
        row.Icon.color = entry.IconTint ?? Color.white;
        row.Glyph.gameObject.SetActive(entry.Icon == null);
        row.Glyph.text = string.IsNullOrEmpty(entry.Name) ? "" : entry.Name.Substring(0, 1).ToUpperInvariant();
        float left = (width - TileIcon) * 0.5f;
        row.Icon.rectTransform.anchoredPosition = new Vector2(left, -8f);
        row.Glyph.rectTransform.anchoredPosition = new Vector2(left, -8f);
        row.Name.text = entry.Name;
        row.Name.rectTransform.sizeDelta = new Vector2(width - 8f, 20f);
        row.Line.text = entry.Line;
        row.Line.color = LineColour(entry.State, style);
        row.Line.rectTransform.sizeDelta = new Vector2(width - 8f, 18f);
        row.Badge.text = entry.Badge;
        row.Badge.rectTransform.anchoredPosition = new Vector2(width - 58f, -50f);
        row.Pin.enabled = entry.Pinned;
    }

    private void Choose(Row row)
    {
        if (row.Entry == null)
        {
            return;
        }

        selectedEntry = row.Entry;
        selectedKey = row.Entry.Key;
        UIStyle style = UIStyle.Current;
        foreach (Row other in rows)
        {
            if (other.Entry != null)
            {
                DrawChosen(other, other == row, style);
            }
        }

        DrawDetail(style);
        detailScroll.verticalNormalizedPosition = 1f;
        RaiseChosen();
    }

    // A stick moving down a long list has to be able to see where it has got to.
    private void Reveal(Row row)
    {
        var rect = (RectTransform)row.Root.transform;
        float top = -rect.anchoredPosition.y;
        float bottom = top + StepHeight;
        float viewHeight = ((RectTransform)scroll.transform).rect.height;
        Vector2 at = content.anchoredPosition;
        if (top < at.y)
        {
            at.y = top;
        }
        else if (bottom > at.y + viewHeight)
        {
            at.y = bottom - viewHeight;
        }

        content.anchoredPosition = at;
    }

    private void DrawDetail(UIStyle style)
    {
        HavenEntry entry = selectedEntry;
        detail.SetActive(entry != null);
        if (entry == null)
        {
            return;
        }

        bool dimmed = entry.State == HavenEntryState.Locked;
        detailIcon.gameObject.SetActive(entry.Icon != null);
        detailIcon.sprite = entry.Icon;
        detailIcon.color = dimmed && entry.Silhouette ? SilhouetteColour : dimmed ? new Color(1f, 1f, 1f, 0.35f) : entry.IconTint ?? Color.white;
        detailGlyph.gameObject.SetActive(entry.Icon == null);
        detailGlyph.text = string.IsNullOrEmpty(entry.Name) ? "" : entry.Name.Substring(0, 1).ToUpperInvariant();
        if (hero)
        {
            LayHero(entry.Icon == null || entry.Icon.rect.width > entry.Icon.rect.height * 1.3f);
        }

        detailName.text = entry.Name;
        detailStatus.text = entry.Status;
        detailStatus.color = hero && heroWide ? style.Text : LineColour(entry.State, style);
        if (play != null)
        {
            pictureAction = entry.PictureAction;
            play.SetActive(heroWide && pictureAction != null && pictureAction.Enabled && entry.Icon != null);
        }
        tileParts.Clear();
        detailBody.text = DetailText(entry, style, tileParts);
        PlaceCostTiles();
        DrawActions(entry);
    }

    // Buttons stack up from the bottom of the pane, the first on top; the text above gives way to them. Compact ones (HavenAction.Compact)
    // are chips in one row at the foot, right-aligned, under the stacked ones.
    private void DrawActions(HavenEntry entry)
    {
        int shown = Mathf.Min(entry.Actions.Count, MostActions);
        int compact = 0;
        for (int i = 0; i < shown; i++)
        {
            compact += entry.Actions[i].Compact ? 1 : 0;
        }

        int stacked = shown - compact;
        int stackedAt = 0;
        float rowY = detailHeight - CompactHeight;
        // The chips' row is right-aligned but laid out left to right, so the first choice comes first (pad navigation too).
        float rowWidth = 0f;
        for (int i = 0; i < shown; i++)
        {
            if (entry.Actions[i].Compact)
            {
                rowWidth += ChipWidth(actions[i].Label, entry.Actions[i]) + (rowWidth > 0f ? ActionGap : 0f);
            }
        }

        float chipLeft = detailWidth - rowWidth;
        for (int i = 0; i < actions.Count; i++)
        {
            ActionButton button = actions[i];
            bool used = i < shown;
            button.Root.SetActive(used);
            if (!used)
            {
                continue;
            }

            HavenAction action = entry.Actions[i];
            button.Action = action;
            button.Button.interactable = action.Enabled;
            var rect = (RectTransform)button.Root.transform;
            // The label fills its button, whatever size the button is drawn at.
            RectTransform words = button.Label.rectTransform;
            words.anchorMin = Vector2.zero;
            words.anchorMax = Vector2.one;
            words.offsetMin = words.offsetMax = Vector2.zero;
            if (action.Compact)
            {
                button.Label.text = ChipText(action);
                button.Label.fontStyle = FontStyles.Normal;
                button.Role.Set(UIRole.Kind.Button);
                float width = ChipWidth(button.Label, action);
                rect.sizeDelta = new Vector2(width, CompactHeight);
                rect.anchoredPosition = new Vector2(chipLeft, -rowY);
                chipLeft += width + ActionGap;
                continue;
            }

            button.Label.text = action.Label;
            button.Role.Set(action.Primary ? UIRole.Kind.PrimaryButton : UIRole.Kind.Button);
            button.Label.fontStyle = action.Primary ? FontStyles.Bold : FontStyles.Normal;
            rect.sizeDelta = new Vector2(detailWidth, ActionHeight);
            float below = compact > 0 ? CompactHeight + ActionGap : 0f;
            float y = detailHeight - below - (stacked - stackedAt) * (ActionHeight + ActionGap) + ActionGap;
            stackedAt++;
            rect.anchoredPosition = new Vector2(0f, -y);
        }

        float bodyHeight = detailHeight - detailBodyTop - stacked * (ActionHeight + ActionGap) - (compact > 0 ? CompactHeight + ActionGap : 0f) - 4f;
        // The words scroll, but a person's page stopped mid-line behind the buttons with nothing saying so (the UI review of
        // 2026-12-07): when they are longer, the body gives up a line for a marker.
        float needed = detailBody.GetPreferredValues(detailBody.text, detailBody.rectTransform.rect.width, 0f).y;
        bool more = needed > bodyHeight + 2f;
        if (detailMore == null)
        {
            detailMore = Label("More", detailScroll.transform.parent, detailWidth - 170f, 0f, 170f, 22f, 14f, UIStyle.Current.Accent, TextAlignmentOptions.Right);
            detailMore.overflowMode = TextOverflowModes.Overflow;
            detailMore.raycastTarget = false;
            detailMore.text = "▾ more (scroll)";
        }

        detailMore.gameObject.SetActive(more);
        if (more)
        {
            bodyHeight -= 22f;
            detailMore.rectTransform.anchoredPosition = new Vector2(detailWidth - 170f, -(detailBodyTop + bodyHeight));
        }

        ((RectTransform)detailScroll.transform).sizeDelta = new Vector2(detailWidth, bodyHeight);
    }

    private TMP_Text detailMore;

    // ----- The picture page (the journal's backstory and mechanics: redesign R5, the UI review of 2026-12-07; a codex page in Diablo IV
    // or Pillars of Eternity leads with its painting): the painting as wide as the pane, its name and line on a dark band over its foot,
    // the words under it in a column narrow enough to read (about 60 letters), and a play mark on a cinematic's painting. -----

    private const float HeroHigh = 400f;
    private const float ReadingColumn = 640f;
    private const float SquareSize = 150f;
    private bool hero;
    private GameObject play;
    private Image band;
    private HavenAction pictureAction;
    private bool heroWide = true;

    private void BuildHero(RectTransform pane, UIStyle style)
    {
        float left = (detailWidth - detailIconWidth) * 0.5f;
        detailIcon.rectTransform.anchoredPosition = new Vector2(left, 0f);
        detailIcon.rectTransform.sizeDelta = new Vector2(detailIconWidth, HeroHigh);
        detailGlyph.rectTransform.anchoredPosition = new Vector2(left, 0f);
        detailGlyph.rectTransform.sizeDelta = new Vector2(detailIconWidth, HeroHigh);
        band = At("Band", pane, left, HeroHigh - 92f, detailIconWidth, 92f).gameObject.AddComponent<Image>();
        band.color = new Color(0.02f, 0.015f, 0.01f, 0.72f);
        band.raycastTarget = false;
        band.transform.SetSiblingIndex(detailIcon.transform.GetSiblingIndex() + 1);
        detailName.transform.SetAsLastSibling();
        detailStatus.transform.SetAsLastSibling();
        detailName.rectTransform.anchoredPosition = new Vector2(left + 18f, -(HeroHigh - 88f));
        detailName.rectTransform.sizeDelta = new Vector2(detailIconWidth - 36f, 44f);
        detailStatus.rectTransform.anchoredPosition = new Vector2(left + 18f, -(HeroHigh - 44f));
        detailStatus.rectTransform.sizeDelta = new Vector2(detailIconWidth - 36f, 30f);

        // The play mark: a dark round with a bright triangle, over the middle of the painting; a click there runs the page's picture action.
        RectTransform mark = At("Play", pane, left + detailIconWidth * 0.5f - 44f, HeroHigh * 0.5f - 64f, 88f, 88f);
        Image disc = mark.gameObject.AddComponent<Image>();
        disc.sprite = UISprites.Disc;
        disc.color = new Color(0.03f, 0.02f, 0.015f, 0.72f);
        Button button = mark.gameObject.AddComponent<Button>();
        button.targetGraphic = disc;
        button.onClick.AddListener(() => Run(pictureAction));
        UIHighlight.On(mark.gameObject);
        TMP_Text triangle = Label("Mark", mark, 6f, 0f, 88f, 88f, 46f, style.AccentBright, TextAlignmentOptions.Center);
        triangle.text = "▶";
        triangle.raycastTarget = false;
        play = mark.gameObject;
        play.SetActive(false);
    }

    // Only a painting gets the wide page: a square picture (a kit icon, a portrait) would be blown up, so it keeps a small header,
    // its name beside it, as other pages do.
    private void LayHero(bool wide)
    {
        if (wide == heroWide)
        {
            return;
        }

        heroWide = wide;
        float left = (detailWidth - detailIconWidth) * 0.5f;
        Vector2 at = wide ? new Vector2(left, 0f) : Vector2.zero;
        Vector2 size = wide ? new Vector2(detailIconWidth, HeroHigh) : new Vector2(SquareSize, SquareSize);
        detailIcon.rectTransform.anchoredPosition = detailGlyph.rectTransform.anchoredPosition = at;
        detailIcon.rectTransform.sizeDelta = detailGlyph.rectTransform.sizeDelta = size;
        band.gameObject.SetActive(wide);
        float textLeft = wide ? left + 18f : SquareSize + 16f;
        float textWide = wide ? detailIconWidth - 36f : detailWidth - SquareSize - 16f;
        detailName.rectTransform.anchoredPosition = new Vector2(textLeft, wide ? -(HeroHigh - 88f) : -2f);
        detailName.rectTransform.sizeDelta = new Vector2(textWide, 44f);
        detailStatus.rectTransform.anchoredPosition = new Vector2(textLeft, wide ? -(HeroHigh - 44f) : -46f);
        detailStatus.rectTransform.sizeDelta = new Vector2(textWide, wide ? 30f : 44f);
        detailBodyTop = (wide ? HeroHigh : SquareSize) + 16f;
        var area = (RectTransform)detailScroll.transform;
        area.anchoredPosition = new Vector2(area.anchoredPosition.x, -detailBodyTop);
    }

    // A compact action's words: its kit icon (from its first word) and its label.
    private static string ChipText(HavenAction action)
    {
        string icon = HearthKit.IconForAction(action.Label);
        return (icon != null ? HearthKit.InlineIcon(icon) + " " : "") + action.Label;
    }

    private static float ChipWidth(TMP_Text label, HavenAction action) =>
        Mathf.Ceil(label.GetPreferredValues(ChipText(action), 1000f, CompactHeight).x) + 34f;

    // Costs with pictures (a building's level, the ward's next tier) as tiles (KitCostTiles, as the recipe browser has them): the text
    // keeps a marked line with room under it for each part's row, and PlaceCostTiles puts the row there.
    private const char TileMark = '\u200B';
    private readonly List<IReadOnlyList<HavenCost>> tileParts = new List<IReadOnlyList<HavenCost>>();
    private readonly List<KitCostTiles> detailTiles = new List<KitCostTiles>();
    private readonly List<KitCostTiles.Cost> tileCosts = new List<KitCostTiles.Cost>();

    private void PlaceCostTiles()
    {
        foreach (KitCostTiles row in detailTiles)
        {
            row.Hide();
        }

        if (tileParts.Count == 0)
        {
            return;
        }

        detailBody.ForceMeshUpdate();
        TMP_TextInfo info = detailBody.textInfo;
        RectTransform body = detailBody.rectTransform;
        int placed = 0;
        for (int c = 0; c < info.characterCount && placed < tileParts.Count; c++)
        {
            if (info.characterInfo[c].character != TileMark)
            {
                continue;
            }

            float top = info.lineInfo[info.characterInfo[c].lineNumber].ascender;
            while (detailTiles.Count <= placed)
            {
                detailTiles.Add(new KitCostTiles(body));
            }

            tileCosts.Clear();
            foreach (HavenCost cost in tileParts[placed])
            {
                tileCosts.Add(new KitCostTiles.Cost(cost.Material, cost.Icon, cost.Name, cost.Have, cost.Need));
            }

            detailTiles[placed].Show(tileCosts, body.rect.width, new Vector2(0f, body.rect.yMax - top + 2f));
            placed++;
        }
    }

    private static string DetailText(HavenEntry entry, UIStyle style, List<IReadOnlyList<HavenCost>> tileParts = null)
    {
        var text = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(entry.Description))
        {
            text.Append(entry.Description).Append("\n\n");
        }

        string accent = UIStyle.Hex(style.Accent);
        string good = UIStyle.Hex(style.Good);
        string danger = UIStyle.Hex(style.Danger);
        string muted = UIStyle.Hex(style.Muted);
        foreach (HavenDetail part in entry.Details)
        {
            text.Append("<size=15><color=").Append(accent).Append("><cspace=4>").Append(part.Heading.ToUpperInvariant()).Append("</cspace></color></size>\n");
            if (!string.IsNullOrEmpty(part.Body))
            {
                text.Append(part.Body).Append('\n');
            }

            if (tileParts != null && part.Costs.Count > 0 && AllPictured(part.Costs))
            {
                // A marked line, and room under it for the row of tiles.
                text.Append("<line-height=").Append(Mathf.RoundToInt(KitCostTiles.RowHeight)).Append('>').Append(TileMark).Append("</line-height>\n");
                tileParts.Add(part.Costs);
                text.Append('\n');
                continue;
            }

            foreach (HavenCost cost in part.Costs)
            {
                text.Append(cost.Name).Append("<pos=68%><color=").Append(cost.Have >= cost.Need ? good : danger).Append('>').Append(cost.Have)
                    .Append("</color><color=").Append(muted).Append("> / ").Append(cost.Need).Append("</color>\n");
            }

            text.Append('\n');
        }

        return text.ToString().TrimEnd();
    }


    private static bool AllPictured(IReadOnlyList<HavenCost> costs)
    {
        foreach (HavenCost cost in costs)
        {
            if (cost.Material == null)
            {
                return false;
            }
        }

        return true;
    }

    private TMP_Text HeadingAt(int index, UIStyle style)
    {
        while (headings.Count <= index)
        {
            TMP_Text heading = Label($"Heading {headings.Count}", content, 0f, 0f, listWidth, HeadingHeight, 16f, style.Accent);
            heading.characterSpacing = 6f;
            headings.Add(heading);
        }

        return headings[index];
    }

    private Row RowAt(int index, UIStyle style)
    {
        while (rows.Count <= index)
        {
            rows.Add(tiles ? BuildTile(rows.Count, style) : BuildRow(rows.Count, style));
        }

        return rows[index];
    }

    private Row BuildRow(int index, UIStyle style)
    {
        RectTransform rect = At($"Row {index}", content, 0f, 0f, listWidth, RowHeight);
        var row = new Row { Root = rect.gameObject };
        row.Frame = rect.gameObject.AddComponent<Image>();
        row.Rim = rect.gameObject.AddComponent<Outline>();
        rect.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Slot);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = row.Frame;
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(() => Choose(row));
        rect.gameObject.AddComponent<UISelectHook>().Selected = () =>
        {
            Choose(row);
            Reveal(row);
        };

        float iconTop = (RowHeight - IconSize) * 0.5f;
        row.Icon = At("Icon", rect, 10f, iconTop, IconSize, IconSize).gameObject.AddComponent<Image>();
        row.Icon.preserveAspect = true;
        row.Icon.raycastTarget = false;
        row.Glyph = Label("Glyph", rect, 10f, iconTop, IconSize, IconSize, 28f, style.Accent, TextAlignmentOptions.Center);
        row.Name = Label("Name", rect, IconSize + 20f, 7f, 100f, 28f, 19f, style.Text);
        row.Line = Label("Line", rect, IconSize + 20f, 33f, 100f, 22f, 15f, style.Muted);
        // One line, ending in "…" when longer (it was cut mid-word: "the winter the fire went out: wh").
        row.Line.textWrappingMode = TextWrappingModes.NoWrap;
        row.Line.overflowMode = TextOverflowModes.Ellipsis;
        row.Name.textWrappingMode = TextWrappingModes.NoWrap;
        row.Name.overflowMode = TextOverflowModes.Ellipsis;
        row.Badge = Label("Badge", rect, 0f, 8f, 52f, 46f, 22f, style.Text, TextAlignmentOptions.Right);
        return row;
    }

    private Row BuildTile(int index, UIStyle style)
    {
        RectTransform rect = At($"Tile {index}", content, 0f, 0f, TileWide, TileHigh);
        var row = new Row { Root = rect.gameObject };
        row.Frame = rect.gameObject.AddComponent<Image>();
        row.Rim = rect.gameObject.AddComponent<Outline>();
        rect.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Slot);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = row.Frame;
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(() => Choose(row));
        rect.gameObject.AddComponent<UISelectHook>().Selected = () =>
        {
            Choose(row);
            Reveal(row);
        };

        // The whole of it on a pointer: a long name is cut on the tile.
        HoverTips.Add(rect.gameObject, () => row.Entry == null ? default
            : new HoverTips.Tip(row.Entry.Name, string.IsNullOrEmpty(row.Entry.Line) ? row.Entry.Status : row.Entry.Status + "\n" + row.Entry.Line, row.Entry.Icon));
        row.Icon = At("Icon", rect, 0f, 8f, TileIcon, TileIcon).gameObject.AddComponent<Image>();
        row.Icon.preserveAspect = true;
        row.Icon.raycastTarget = false;
        row.Glyph = Label("Glyph", rect, 0f, 8f, TileIcon, TileIcon, 30f, style.Accent, TextAlignmentOptions.Center);
        row.Name = Label("Name", rect, 4f, TileIcon + 14f, TileWide - 8f, 20f, 14f, style.Text, TextAlignmentOptions.Center);
        row.Line = Label("Line", rect, 4f, TileIcon + 33f, TileWide - 8f, 18f, 12f, style.Muted, TextAlignmentOptions.Center);
        foreach (TMP_Text words in new[] { row.Name, row.Line })
        {
            words.textWrappingMode = TextWrappingModes.NoWrap;
            words.overflowMode = TextOverflowModes.Ellipsis;
            words.raycastTarget = false;
        }

        // The count on the picture's lower right, outlined so it reads over any picture.
        row.Badge = Label("Badge", rect, 0f, 50f, 52f, 24f, 18f, style.Text, TextAlignmentOptions.Right);
        row.Badge.fontStyle = FontStyles.Bold;
        row.Badge.outlineWidth = 0.22f;
        row.Badge.outlineColor = new Color32(0, 0, 0, 220);
        row.Badge.raycastTarget = false;
        row.Pin = HearthKit.Icon(rect, "Flag", 5f, 5f, 22f);
        row.Pin.color = style.AccentBright;
        row.Pin.raycastTarget = false;
        row.Pin.enabled = false;
        return row;
    }

    private void BuildList(UIStyle style, string emptyText)
    {
        RectTransform area = At("List", root, Margin, ListTop, listWidth, height - ListTop - 10f);
        scroll = area.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        area.gameObject.AddComponent<RectMask2D>();
        // A transparent graphic lets the wheel scroll over the gaps between rows.
        area.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
        content = At("Rows", area, 0f, 0f, listWidth, 0f);
        scroll.content = content;
        scroll.viewport = area;
        emptyNote = Paragraph("Empty", area, 0f, 10f, listWidth, 120f, 19f, style.Muted);
        emptyNote.text = emptyText;
        this.emptyText = emptyText;
    }

    private void BuildDetail(UIStyle style, float x)
    {
        RectTransform rect = At("Detail", root, x, TitleTop, detailWidth, height - TitleTop - 10f);
        detail = rect.gameObject;
        detailIcon = At("Icon", rect, 0f, 0f, detailIconWidth, detailIconSize).gameObject.AddComponent<Image>();
        detailIcon.preserveAspect = true;
        detailIcon.raycastTarget = false;
        detailGlyph = Label("Glyph", rect, 0f, 0f, detailIconSize, detailIconSize, 52f, style.Accent, TextAlignmentOptions.Center);
        float textLeft = detailIconWidth + 16f;
        detailName = Label("Name", rect, textLeft, 2f, detailWidth - textLeft, 44f, 30f, style.Text);
        style.Title(detailName);
        detailName.fontSizeMax = detailName.fontSize;
        detailName.fontSizeMin = 18f;
        detailName.enableAutoSizing = true;
        detailStatus = Paragraph("Status", rect, textLeft, 46f, detailWidth - textLeft, 44f, 17f, style.Muted);

        detailHeight = rect.sizeDelta.y;
        RectTransform area = At("Body", rect, 0f, detailBodyTop, detailWidth, detailHeight - detailBodyTop);
        detailScroll = area.gameObject.AddComponent<ScrollRect>();
        detailScroll.horizontal = false;
        detailScroll.movementType = ScrollRect.MovementType.Clamped;
        detailScroll.scrollSensitivity = 40f;
        area.gameObject.AddComponent<RectMask2D>();
        area.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
        detailBody = Paragraph("Text", area, 0f, 0f, hero ? Mathf.Min(detailWidth, ReadingColumn) : detailWidth, 0f, 18f, style.Text);
        detailBody.overflowMode = TextOverflowModes.Overflow;
        detailBody.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        detailScroll.content = detailBody.rectTransform;
        detailScroll.viewport = area;

        if (hero)
        {
            BuildHero(rect, style);
        }

        for (int i = 0; i < MostActions; i++)
        {
            var slot = new ActionButton();
            slot.Label = AddButton($"Action {i}", rect, 0f, 0f, detailWidth, UIRole.Kind.Button, () => Run(slot.Action), out slot.Button);
            slot.Root = slot.Button.gameObject;
            slot.Role = slot.Root.GetComponent<UIRole>();
            slot.Root.SetActive(false);
            actions.Add(slot);
        }
    }

    private void Run(HavenAction action)
    {
        if (action != null && action.Enabled)
        {
            runAction(action);
        }
    }
}
