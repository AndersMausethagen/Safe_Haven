using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Settling a custom in the Keeper's view (HavenCustoms; Docs/KeepersViewResearch_2026-11-30.md Step 7, light): a card in the middle of
/// the screen with the customs offered, each a row with its picture, its name and what it gives and costs; one click settles it for good
/// (the haven.custom decision). Under them, the customs already kept. Opened from its alert while one is owed, or from the Ready card.
/// A plain helper KeeperHud owns.
/// </summary>
public sealed class KeeperCustomsCard
{
    private const float Width = 560f;
    private const float Pad = 18f;
    private const float RowHeight = 62f;
    private const float HeadHeight = 92f;

    private readonly RectTransform root;
    private readonly TMP_Text intro;
    private readonly TMP_Text kept;
    private readonly List<KitButton> rows = new List<KitButton>();
    private readonly List<HavenCustomDefinition> shown = new List<HavenCustomDefinition>();
    private string shownKey = "-";

    public KeeperCustomsCard(RectTransform canvas)
    {
        UIStyle style = UIStyle.Current;
        root = HearthKit.Card(canvas, "Keeper Customs", 0f, 0f, Width, 300f, 0.7f, style.Panel);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = new Vector2(0f, 60f);
        HearthKit.Corners(root, 34f);
        HearthKit.Section(root, "A custom for the Haven", "Flag", Pad, 12f);
        intro = CodeUI.Paragraph("Intro", root, Pad + 4f, 50f, Width - Pad * 2f, 40f, 15f, style.Muted);
        kept = CodeUI.Paragraph("Kept", root, Pad + 4f, 0f, Width - Pad * 2f, 40f, 14f, style.Muted);
        root.gameObject.SetActive(false);
    }

    /// <summary>The card itself (for the overlap audit).</summary>
    public RectTransform Root => root;

    public bool IsShown => root.gameObject.activeSelf;

    public void Toggle()
    {
        root.gameObject.SetActive(!IsShown);
        shownKey = "-";
        Refresh();
    }

    public void Hide() => root.gameObject.SetActive(false);

    /// <summary>The offer read again when it changed.</summary>
    public void Refresh()
    {
        if (!IsShown)
        {
            return;
        }

        HavenSettings settings = HavenSettings.Current;
        List<HavenCustomDefinition> offered = HavenCustoms.Offered(GameSession.Here, settings);
        List<HavenCustomDefinition> chosen = HavenCustoms.Chosen(GameSession.Here, settings);
        string key = string.Join(",", offered.ConvertAll(c => c.Id)) + "|" + string.Join(",", chosen.ConvertAll(c => c.Id)) + HavenVisit.IsVisiting;
        if (key == shownKey)
        {
            return;
        }

        shownKey = key;
        shown.Clear();
        shown.AddRange(offered);
        intro.text = offered.Count > 0
            ? "The Haven has grown, and its people would settle how they live. Choose one: it is kept for good."
            : "No custom to choose now. Another is settled at the next rank.";
        while (rows.Count < offered.Count)
        {
            rows.Add(new KitButton(root, Pad, HeadHeight + rows.Count * (RowHeight + 8f), Width - Pad * 2f, RowHeight, Choose, KitButtonShape.Row));
        }

        bool visiting = HavenVisit.IsVisiting;
        for (int i = 0; i < rows.Count; i++)
        {
            HavenCustomDefinition custom = i < offered.Count ? offered[i] : null;
            rows[i].Bind(custom == null ? null : new MenuAction(custom.DisplayName, $"{custom.Gives} · {custom.Costs}", !visiting, () => { })
            {
                Icon = custom.Icon,
            });
        }

        var names = chosen.ConvertAll(c => c.DisplayName);
        float bottom = HeadHeight + offered.Count * (RowHeight + 8f) + 6f;
        kept.rectTransform.anchoredPosition = new Vector2(Pad + 4f, -bottom);
        kept.text = names.Count > 0 ? $"Kept: {string.Join(", ", names)}." : "";
        root.sizeDelta = new Vector2(Width, bottom + (names.Count > 0 ? 44f : 8f) + Pad);
    }

    private void Choose(MenuAction action)
    {
        if (action == null || !action.Enabled)
        {
            return;
        }

        foreach (HavenCustomDefinition custom in shown)
        {
            if (custom.DisplayName == action.Label)
            {
                HavenDecisions.Do("haven.custom", custom.Id);
                break;
            }
        }

        shownKey = "-";
        Refresh();
        if (HavenCustoms.Owed(GameSession.Here, HavenSettings.Current) == 0)
        {
            Hide();
        }
    }
}
