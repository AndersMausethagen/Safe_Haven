using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The keeper's log in the Keeper's view (Docs/KeepersViewResearch_2026-11-30.md Step 8, light: read, never answered): the last things
/// that happened at home (HavenLog, the one home log, saved with the Haven since 2026-12-10), newest first, each a picture and its line,
/// when it was on hover; clicked, the view flies where it happened. Beside the people column; opened from the bar's Log (L). A plain
/// helper KeeperHud owns.
/// </summary>
public sealed class KeeperLogCard
{
    private const float Width = 420f;
    private const float RowHeight = 44f;
    private const float Pad = 14f;
    private const float HeadHeight = 40f;
    private const int MostRows = 10;

    private sealed class Row
    {
        public RectTransform Rect;
        public Image Icon;
        public TMP_Text Words;
        public HavenLog.Entry Entry;
    }

    private readonly RectTransform root;
    private readonly KeeperTip tip;
    private readonly List<Row> rows = new List<Row>();
    private readonly TMP_Text empty;
    private int shownCount = -1;
    private string shownTop;

    public KeeperLogCard(RectTransform canvas, KeeperTip tip)
    {
        UIStyle style = UIStyle.Current;
        this.tip = tip;
        root = HearthKit.Card(canvas, "Keeper Log", 0f, 0f, Width, HeadHeight + Pad + RowHeight, 0.6f, KeeperHud.Ground);
        // Where the Ready card stands (beside the alerts, under the stores): the two are never open at once (KeeperHud).
        root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
        root.pivot = new Vector2(0f, 1f);
        root.anchoredPosition = new Vector2(500f, -88f);
        HearthKit.Corners(root, 30f);
        HearthKit.Section(root, "The keeper's log", "Book", Pad, 10f);
        empty = CodeUI.Paragraph("Nothing", root, Pad + 4f, HeadHeight + 6f, Width - Pad * 2f, RowHeight, 15f, style.Muted);
        empty.text = "Nothing yet. What happens at home is written here: buildings raised, people inspired or hungry, torches dark.";
        for (int i = 0; i < MostRows; i++)
        {
            rows.Add(Make(i));
        }

        root.gameObject.SetActive(false);
    }

    /// <summary>The card itself (for the overlap audit).</summary>
    public RectTransform Root => root;

    public bool IsShown => root.gameObject.activeSelf;

    public void Hide()
    {
        root.gameObject.SetActive(false);
        tip.Hide();
    }

    public void Toggle()
    {
        root.gameObject.SetActive(!IsShown);
        shownCount = -1;
        if (IsShown)
        {
            Refresh();
        }
        else
        {
            tip.Hide();
        }
    }

    /// <summary>The lines read again when the log changed (a couple of times a second while shown).</summary>
    public void Refresh()
    {
        IReadOnlyList<HavenLog.Entry> entries = HavenLog.All;
        string top = entries.Count > 0 ? entries[0].Words + entries[0].Day + entries[0].Hour : "";
        if (!IsShown || (entries.Count == shownCount && top == shownTop))
        {
            return;
        }

        shownCount = entries.Count;
        shownTop = top;
        int used = Mathf.Min(MostRows, entries.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            bool on = i < used;
            row.Rect.gameObject.SetActive(on);
            if (!on)
            {
                continue;
            }

            row.Entry = entries[i];
            row.Icon.sprite = UIStyle.Current.Icon(row.Entry.Icon);
            row.Icon.enabled = row.Icon.sprite != null;
            row.Icon.color = HearthKit.IconColour(row.Entry.Icon);
            row.Words.text = row.Entry.Words;
        }

        empty.gameObject.SetActive(used == 0);
        root.sizeDelta = new Vector2(Width, HeadHeight + Mathf.Max(1, used) * RowHeight + Pad);
    }

    private Row Make(int index)
    {
        UIStyle style = UIStyle.Current;
        var row = new Row();
        row.Rect = CodeUI.At("Log Row", root, Pad, HeadHeight + index * RowHeight, Width - Pad * 2f, RowHeight - 4f);
        Image hit = row.Rect.gameObject.AddComponent<Image>();
        hit.color = Color.clear;
        var button = row.Rect.gameObject.AddComponent<Button>();
        button.targetGraphic = hit;
        UIHighlight.On(row.Rect.gameObject);
        button.onClick.AddListener(() =>
        {
            // The log is one's own Haven's: its places mean nothing in a friend's.
            if (row.Entry.HasPlace && KeeperView.Current != null && !HavenVisit.IsVisiting)
            {
                KeeperView.Current.LookAt(row.Entry.At);
            }
        });
        var hover = row.Rect.gameObject.AddComponent<UIHover>();
        hover.Entered = () => tip.Show(HavenLog.When(row.Entry), row.Entry.HasPlace && !HavenVisit.IsVisiting ? "Click to look there." : "", row.Rect, beside: -1);
        hover.Exited = tip.Hide;
        row.Icon = HearthKit.Icon(row.Rect, "Star", 2f, (RowHeight - 4f - 24f) * 0.5f, 24f);
        // Two lines at most, sized down to fit rather than cut short (never "…").
        row.Words = CodeUI.Label("Words", row.Rect, 34f, 0f, Width - Pad * 2f - 38f, RowHeight - 4f, 15f, style.Text, TextAlignmentOptions.MidlineLeft);
        row.Words.textWrappingMode = TextWrappingModes.Normal;
        row.Words.enableAutoSizing = true;
        row.Words.fontSizeMin = 10f;
        row.Words.fontSizeMax = 15f;
        row.Rect.gameObject.SetActive(false);
        return row;
    }
}
