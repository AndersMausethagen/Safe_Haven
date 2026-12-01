using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// A tiding that asks, answered in the Keeper's view (HavenTidings; Docs/HavenTidings_2026-12-01.md): a card in the middle of the screen
/// with its name and picture, what happened in the tale's voice, and its answers as rows (what each costs from the chests and means); one
/// click answers through the haven.tiding decision. Opened from its alert. A plain helper KeeperHud owns.
/// </summary>
public sealed class KeeperTidingCard
{
    private const float Width = 560f;
    private const float Pad = 18f;
    private const float RowHeight = 62f;

    private readonly RectTransform root;
    private readonly TMP_Text title;
    private readonly TMP_Text told;
    private readonly TMP_Text later;
    private readonly UnityEngine.UI.Image titleIcon;
    private readonly List<KitButton> rows = new List<KitButton>();
    private string shownKey = "-";

    public KeeperTidingCard(RectTransform canvas)
    {
        UIStyle style = UIStyle.Current;
        root = HearthKit.Card(canvas, "Keeper Tiding", 0f, 0f, Width, 300f, 0.7f, KeeperHud.Ground);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = new Vector2(0f, 60f);
        HearthKit.Corners(root, 34f);
        // The tiding's own picture beside its name (the section's heading drawn without one of its own).
        titleIcon = HearthKit.Icon(root, "Spark", Pad, 15f, 24f);
        title = HearthKit.Section(root, "A tiding", "", Pad + 34f, 12f, Width - Pad * 2f - 34f);
        told = CodeUI.Paragraph("Told", root, Pad + 4f, 50f, Width - Pad * 2f - 8f, 60f, 16f, style.Text);
        later = CodeUI.Paragraph("Later", root, Pad + 4f, 0f, Width - Pad * 2f - 8f, 22f, 13f, style.Muted);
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

    /// <summary>The waiting tiding read again when it changed; hidden once nothing waits.</summary>
    public void Refresh()
    {
        if (!IsShown)
        {
            return;
        }

        HavenTidingSettings settings = HavenTidingSettings.Current;
        HavenTidingDefinition tiding = HavenVisit.IsVisiting ? null : settings.Find(GameSession.Home.TidingWaiting);
        if (tiding == null)
        {
            Hide();
            return;
        }

        // Its answers' costs against the chests change the rows (greyed while short).
        string key = tiding.Id + "|" + string.Join(",", Whys(tiding));
        if (key == shownKey)
        {
            return;
        }

        shownKey = key;
        title.text = tiding.DisplayName;
        titleIcon.sprite = UIStyle.Current.Icon(tiding.Icon);
        titleIcon.color = HearthKit.IconColour(tiding.Icon);
        told.text = tiding.Told.Replace("{name}", "one of yours");
        float toldHeight = Mathf.Ceil(told.GetPreferredValues(told.text, told.rectTransform.rect.width, 0f).y) + 6f;
        told.rectTransform.sizeDelta = new Vector2(told.rectTransform.sizeDelta.x, toldHeight);
        float top = 50f + toldHeight + 12f;
        while (rows.Count < tiding.Choices.Count)
        {
            rows.Add(new KitButton(root, Pad, 0f, Width - Pad * 2f, RowHeight, Choose, KitButtonShape.Row));
        }

        for (int i = 0; i < rows.Count; i++)
        {
            HavenTidingChoice choice = i < tiding.Choices.Count ? tiding.Choices[i] : null;
            rows[i].Rect.anchoredPosition = new Vector2(Pad, -(top + i * (RowHeight + 8f)));
            if (choice == null)
            {
                rows[i].Bind(null);
                continue;
            }

            string why = HavenTidings.WhyNot(choice, GameSession.Stash);
            string cost = choice.cost.Count > 0 ? AmountText.Describe(choice.cost) : "";
            string detail = string.IsNullOrEmpty(cost) ? choice.detail : $"{choice.detail} · {cost}";
            string args = tiding.Id + "|" + i;
            rows[i].Bind(new MenuAction(choice.label, why ?? detail, why == null, () => HavenDecisions.Do("haven.tiding", args))
            {
                Icon = i == 0 ? "Stay" : tiding.Icon,
            });
        }

        float bottom = top + tiding.Choices.Count * (RowHeight + 8f) + 4f;
        later.rectTransform.anchoredPosition = new Vector2(Pad + 4f, -bottom);
        later.text = "Leave it, and the first answer is given by itself in a day or so.";
        root.sizeDelta = new Vector2(Width, bottom + 26f + Pad);
    }

    private static IEnumerable<string> Whys(HavenTidingDefinition tiding)
    {
        foreach (HavenTidingChoice choice in tiding.Choices)
        {
            yield return HavenTidings.WhyNot(choice, GameSession.Stash) ?? "";
        }
    }

    private void Choose(MenuAction action)
    {
        if (action == null || !action.Enabled)
        {
            return;
        }

        action.Chosen?.Invoke();
        shownKey = "-";
        Hide();
    }
}
