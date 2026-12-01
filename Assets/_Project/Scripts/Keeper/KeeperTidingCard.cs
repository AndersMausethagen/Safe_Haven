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
    private readonly UnityEngine.UI.RawImage banner;
    private readonly RectTransform bannerFrame;
    private const float BannerHeight = 190f;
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
        // The tiding's painting across the top, as the raid events show theirs (cropped to a band; none: the words move up).
        RectTransform frame = HearthKit.Card(root, "Picture", Pad, 50f, Width - Pad * 2f, BannerHeight, 0.6f, style.Inset);
        banner = CodeUI.At("Painting", frame, 2f, 2f, Width - Pad * 2f - 4f, BannerHeight - 4f).gameObject.AddComponent<UnityEngine.UI.RawImage>();
        banner.raycastTarget = false;
        frame.Find("Rim").SetAsLastSibling();
        bannerFrame = frame;
        told = CodeUI.Paragraph("Told", root, Pad + 4f, 50f, Width - Pad * 2f - 8f, 60f, 16f, style.Text);
        later = CodeUI.Paragraph("Later", root, Pad + 4f, 0f, Width - Pad * 2f - 8f, 22f, 13f, style.Muted);
        root.gameObject.SetActive(false);
    }

    /// <summary>The card itself (for the overlap audit).</summary>
    public RectTransform Root => root;

    public bool IsShown => root.gameObject.activeSelf;

    public void Toggle()
    {
        story = null;
        root.gameObject.SetActive(!IsShown);
        shownKey = "-";
        Refresh();
    }

    public void Hide()
    {
        story = null;
        root.gameObject.SetActive(false);
    }

    // A tiding shown to read again (its pin clicked on the map), not to answer: its painting and its tale, no rows.
    private HavenTidingDefinition story;
    private int storyDay;

    /// <summary>Shows the tiding that waits for an answer (its alert), in place of a story being read.</summary>
    public void ShowWaiting()
    {
        story = null;
        root.gameObject.SetActive(true);
        shownKey = "-";
        Refresh();
    }

    /// <summary>True while a story is being read (a pin's), not the waiting tiding.</summary>
    public bool IsReading => IsShown && story != null;

    /// <summary>Shows <paramref name="tiding"/> to read again (a pin on the map), from day <paramref name="day"/>; the same again hides it.</summary>
    public void ShowStory(HavenTidingDefinition tiding, int day)
    {
        if (IsShown && story == tiding)
        {
            Hide();
            return;
        }

        story = tiding;
        storyDay = day;
        root.gameObject.SetActive(tiding != null);
        shownKey = "-";
        Refresh();
    }

    /// <summary>The waiting tiding read again when it changed; hidden once nothing waits.</summary>
    public void Refresh()
    {
        if (!IsShown)
        {
            return;
        }

        HavenTidingSettings settings = HavenTidingSettings.Current;
        HavenTidingDefinition tiding = story != null ? story : HavenVisit.IsVisiting ? null : settings.Find(GameSession.Home.TidingWaiting);
        if (tiding == null)
        {
            Hide();
            return;
        }

        // Its answers' costs against the chests change the rows (greyed while short); a story to read has none.
        bool reading = story != null;
        string key = tiding.Id + "|" + reading + "|" + string.Join(",", Whys(tiding));
        if (key == shownKey)
        {
            return;
        }

        shownKey = key;
        title.text = tiding.DisplayName;
        titleIcon.sprite = UIStyle.Current.Icon(tiding.Icon);
        titleIcon.color = HearthKit.IconColour(tiding.Icon);
        told.text = tiding.Told.Replace("{name}", "one of yours");
        bool painted = tiding.Picture != null;
        bannerFrame.gameObject.SetActive(painted);
        float wordsAt = 50f;
        if (painted)
        {
            banner.texture = tiding.Picture.texture;
            // The middle band of a 16:9 painting, as wide as the card.
            float shown = Mathf.Clamp01((tiding.Picture.rect.width / tiding.Picture.rect.height) / ((Width - Pad * 2f) / BannerHeight));
            banner.uvRect = new Rect(0f, (1f - shown) * 0.5f, 1f, shown);
            wordsAt = 50f + BannerHeight + 10f;
        }

        told.rectTransform.anchoredPosition = new Vector2(Pad + 4f, -wordsAt);
        float toldHeight = Mathf.Ceil(told.GetPreferredValues(told.text, told.rectTransform.rect.width, 0f).y) + 6f;
        told.rectTransform.sizeDelta = new Vector2(told.rectTransform.sizeDelta.x, toldHeight);
        float top = wordsAt + toldHeight + 12f;
        int answers = reading ? 0 : tiding.Choices.Count;
        while (rows.Count < answers)
        {
            rows.Add(new KitButton(root, Pad, 0f, Width - Pad * 2f, RowHeight, Choose, KitButtonShape.Row));
        }

        for (int i = 0; i < rows.Count; i++)
        {
            HavenTidingChoice choice = i < answers ? tiding.Choices[i] : null;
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

        float bottom = top + answers * (RowHeight + 8f) + 4f;
        later.rectTransform.anchoredPosition = new Vector2(Pad + 4f, -bottom);
        int ago = reading ? GameSession.Here.DaysPassed - storyDay : 0;
        later.text = reading ? (ago <= 0 ? "Today." : ago == 1 ? "Yesterday." : $"{ago} days ago.")
            : "Leave it, and the first answer is given by itself in a day or so.";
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
