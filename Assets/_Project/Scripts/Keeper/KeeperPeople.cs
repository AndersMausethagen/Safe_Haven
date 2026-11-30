using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Haven's people down the right of the Keeper's view (Gord's column of its folk): a card for each with their portrait, name, rank
/// and work, and an icon for what they are about now (building, felling, quarrying, fetching, on guard, asleep...), a heart while a
/// wish for their home waits. Clicking a card flies the view to them and follows; hovering says what they are doing in words. The cards
/// shrink to fit when there are many. A plain helper; KeeperHud owns it and refreshes it twice a second.
/// </summary>
public sealed class KeeperPeople
{
    // One card with a row for each person, thin lines between (the user's picture, 2026-11-30), not a box apiece.
    private const float Width = 270f;
    private const float Pad = 8f;
    // Below the clock's card at the top right (KeeperStores.Clock).
    private const float Top = 84f;
    private const float Bottom = 150f;
    private const float Tallest = 60f;
    private const float Shortest = 40f;
    private static readonly Color BarAmber = new Color(0.85f, 0.57f, 0.18f, 1f);
    private static readonly Color BarBack = new Color(0.1f, 0.07f, 0.05f, 0.85f);

    private sealed class Card
    {
        public RectTransform Rect;
        public Image Ground;
        public Image Line;
        public Image Portrait;
        public TMP_Text Initial;
        public TMP_Text Name;
        public TMP_Text Work;
        public Image Doing;
        public Image Wish;
        public RectTransform Bar;
        public RectTransform BarFill;
        public ResidentRecord Record;
        public string Shown = "-";
    }

    private readonly RectTransform canvas;
    private readonly RectTransform root;
    private readonly KeeperTip tip;
    private readonly List<Card> cards = new List<Card>();
    private Card pointed;
    private float cardHeight = Tallest;

    public KeeperPeople(RectTransform canvas, KeeperTip tip)
    {
        this.canvas = canvas;
        this.tip = tip;
        root = CodeUI.Box("Keeper People", canvas, new Vector2(1f, 1f), new Vector2(Width, 10f), new Vector2(-20f, -Top));
        root.pivot = new Vector2(1f, 1f);
        panel = HearthKit.Card(root, "Folk", 0f, 0f, Width, Pad * 2f, 0.4f, KeeperHud.Ground);
        panel.gameObject.SetActive(false);
    }

    private readonly RectTransform panel;

    /// <summary>The column itself (for the overlap audit).</summary>
    public RectTransform Root => root;

    /// <summary>One card a resident of the Haven being looked at, in the order they live there.</summary>
    public void Refresh()
    {
        IReadOnlyList<ResidentRecord> residents = GameSession.Here.Residents;
        float room = canvas.rect.height - Top - Bottom - Pad * 2f;
        float height = Mathf.Clamp(room / Mathf.Max(1, residents.Count), Shortest, Tallest);
        if (!Mathf.Approximately(height, cardHeight))
        {
            cardHeight = height;
            foreach (Card card in cards)
            {
                Object.Destroy(card.Rect.gameObject);
            }

            cards.Clear();
        }

        while (cards.Count < residents.Count)
        {
            cards.Add(Make(cards.Count));
        }

        for (int i = 0; i < cards.Count; i++)
        {
            Card card = cards[i];
            bool used = i < residents.Count;
            if (card.Rect.gameObject.activeSelf != used)
            {
                card.Rect.gameObject.SetActive(used);
            }

            if (used)
            {
                Fill(card, residents[i]);
            }
        }

        root.sizeDelta = new Vector2(Width, residents.Count * cardHeight + Pad * 2f);
        panel.sizeDelta = root.sizeDelta;
        if (panel.gameObject.activeSelf != residents.Count > 0)
        {
            panel.gameObject.SetActive(residents.Count > 0);
        }

        for (int i = 0; i < cards.Count; i++)
        {
            cards[i].Line.enabled = i < residents.Count - 1;
        }
        if (pointed != null && pointed.Rect.gameObject.activeSelf)
        {
            ShowTip(pointed);
        }
    }

    private Card Make(int index)
    {
        UIStyle style = UIStyle.Current;
        // Tall enough for the work line and the rank bar under it (the bar overlapped the line below 60).
        bool tall = cardHeight >= 60f;
        float portrait = cardHeight - 10f;
        var card = new Card();
        float rowWidth = Width - Pad * 2f;
        card.Rect = CodeUI.At("Person", panel, Pad, Pad + index * cardHeight, rowWidth, cardHeight);
        // The row catches the pointer: clicked, the view follows them. Clear unless they are followed (warmed then).
        Image hit = card.Rect.gameObject.AddComponent<Image>();
        hit.color = Color.clear;
        hit.raycastTarget = true;
        card.Ground = hit;
        card.Line = CodeUI.At("Line", card.Rect, 0f, cardHeight - 1f, rowWidth, 1f).gameObject.AddComponent<Image>();
        card.Line.color = HearthKit.Faded(style.Accent, 0.18f);
        card.Line.raycastTarget = false;
        var button = card.Rect.gameObject.AddComponent<Button>();
        button.targetGraphic = hit;
        HearthKit.Tint(button);
        UIHighlight.On(card.Rect.gameObject);
        button.onClick.AddListener(() => FollowThem(card));
        var hover = card.Rect.gameObject.AddComponent<UIHover>();
        hover.Entered = () =>
        {
            pointed = card;
            ShowTip(card);
        };
        hover.Exited = () =>
        {
            if (pointed == card)
            {
                pointed = null;
                tip.Hide();
            }
        };

        RectTransform frame = HearthKit.Card(card.Rect, "Frame", 5f, 5f, portrait, portrait, 0.55f, style.Inset);
        card.Portrait = CodeUI.At("Portrait", frame, 2f, 2f, portrait - 4f, portrait - 4f).gameObject.AddComponent<Image>();
        card.Portrait.preserveAspect = true;
        card.Portrait.raycastTarget = false;
        frame.Find("Rim").SetAsLastSibling();
        card.Initial = CodeUI.Label("Initial", frame, 0f, 0f, portrait, portrait, portrait * 0.5f, style.Accent, TextAlignmentOptions.Center);
        card.Initial.overflowMode = TextOverflowModes.Overflow;
        if (style.TitleFont != null)
        {
            card.Initial.font = style.TitleFont;
        }

        float textX = portrait + 14f;
        float textWidth = rowWidth - textX - 36f;
        card.Name = CodeUI.Label("Name", card.Rect, textX, tall ? 7f : (cardHeight - 24f) * 0.5f, textWidth, 24f, 16f, style.Text);
        card.Name.overflowMode = TextOverflowModes.Overflow;
        card.Work = CodeUI.Label("Work", card.Rect, textX, 32f, textWidth, 20f, 14f, style.Muted);
        card.Work.overflowMode = TextOverflowModes.Overflow;
        // Kept clear of the icon at the right: a long rank and job set smaller, never cut.
        card.Work.enableAutoSizing = true;
        card.Work.fontSizeMin = 10f;
        card.Work.fontSizeMax = 13f;
        card.Work.gameObject.SetActive(tall);
        // How far they are toward their next rank at their work (the UI review of 2026-11-30: a work bar, amber on dark).
        card.Bar = CodeUI.At("Rank Bar", card.Rect, textX, cardHeight - 9f, textWidth, 5f);
        card.Bar.gameObject.AddComponent<Image>().color = BarBack;
        card.Bar.GetComponent<Image>().raycastTarget = false;
        card.BarFill = CodeUI.At("Fill", card.Bar, 0f, 0f, textWidth, 5f);
        card.BarFill.gameObject.AddComponent<Image>().color = BarAmber;
        card.BarFill.GetComponent<Image>().raycastTarget = false;
        card.Bar.gameObject.SetActive(tall);
        float iconSize = Mathf.Min(28f, cardHeight - 16f);
        card.Doing = HearthKit.Icon(card.Rect, "Doing", rowWidth - iconSize - 4f, (cardHeight - iconSize) * 0.5f, iconSize);
        // A wish for their home: a house (a heart here and the heart of a loved trade read as the same thing: the review of 2026-11-30).
        card.Wish = HearthKit.Icon(frame, "House", portrait - 18f, -4f, 18f);
        card.Wish.enabled = false;
        return card;
    }

    private void Fill(Card card, ResidentRecord record)
    {
        UIStyle style = UIStyle.Current;
        card.Record = record;
        ResidentDefinition who = record.Resident;
        ResidentLife life = ResidentLife.Of(who);
        string doing = DoingIcon(record, life, out string doingWords);
        bool wish = HomeWishes.WishOf(record) != null;
        bool followed = KeeperView.Current != null && life != null && KeeperView.Current.Following == life.transform;
        bool hungry = record.Meal == ResidentMeal.Hungry && ResidentMeals.Expected(GameSession.Here, HomeLifeSettings.Current);
        Spirits spirits = ResidentSpirits.Cached(record);
        bool loves = record.Job != null && ResidentTalents.PassionOf(record, ResidentTalents.JobSkill(record)) != Passion.None;
        ProficiencyDefinition jobSkill = record.Job != null ? ResidentTalents.JobSkill(record) : null;
        float toNext = jobSkill != null ? Mathf.Round(ResidentTalents.LevelShare(record, jobSkill) * 50f) / 50f : 0f;
        string state = $"{who.name}|{(record.Job != null ? record.Job.name : "")}|{ResidentTalents.JobLevel(record)}|{doing}|{wish}|{followed}|{hungry}|{spirits}|{loves}|{toNext}";
        if (state == card.Shown)
        {
            return;
        }

        card.Shown = state;
        card.Portrait.sprite = who.Portrait;
        card.Portrait.enabled = who.Portrait != null;
        card.Initial.text = who.Portrait != null ? "" : who.DisplayName.Substring(0, 1);
        card.Name.text = who.DisplayName;
        string rank = record.Job != null ? ResidentTalents.RankName(record) : "";
        card.Work.text = record.Job != null ? (string.IsNullOrEmpty(rank) ? record.Job.DisplayName : $"{rank} {record.Job.DisplayName}") : "No work yet";
        // Who they are at a glance (Docs/PeopleResearch_2026-11-23.md §4): a heart when the work is what they love, a sun or a drop
        // when their spirits are Bright or Low; nothing for Steady, so the column stays quiet.
        card.Work.text = (spirits != Spirits.Steady ? HearthKit.InlineIcon(ResidentSpirits.IconOf(spirits)) + " " : "") + card.Work.text
                         + (loves ? " " + HearthKit.InlineIcon(ResidentTalents.PassionIcon) : "");
        card.Work.richText = true;
        // Hungry this morning: their work line goes the warning colour (the tip says why).
        card.Work.color = hungry ? style.Warning : style.Muted;
        card.Doing.sprite = style.Icon(doing);
        card.Doing.enabled = card.Doing.sprite != null;
        card.Doing.color = doing == "Sword" ? Color.Lerp(style.Danger, style.Accent, 0.4f) : doing == "Bed" ? style.Muted : HearthKit.IconColour(doing);
        card.Wish.enabled = wish;
        card.Bar.gameObject.SetActive(card.Work.gameObject.activeSelf && jobSkill != null);
        card.BarFill.sizeDelta = new Vector2(card.Bar.sizeDelta.x * toNext, card.BarFill.sizeDelta.y);
        // The one followed: their row warmed.
        card.Ground.color = followed ? HearthKit.Faded(style.AccentBright, 0.14f) : Color.clear;
    }

    // What they are about, as an icon and in words; idle or stalled at their work, why (KeeperReadouts).
    private static string DoingIcon(ResidentRecord record, ResidentLife life, out string words)
    {
        words = "away";
        if (life == null)
        {
            return "Path";
        }

        if (life.Guard != null)
        {
            words = "on guard";
            return "Sword";
        }

        string why = KeeperReadouts.PersonWhy(record, life, out BenchStall stall);
        if (why != null)
        {
            words = why;
            return KeeperReadouts.IsStalled(stall) ? "Cross" : "Hourglass";
        }

        switch (life.Activity)
        {
            case ResidentActivity.Work:
                // The Keeper's order first (ResidentLife.OrderWords), with the icon of what it is.
                if (life.OrderWords != null)
                {
                    words = life.OrderWords;
                    return life.IsBuilding ? "Hammer" : life.IsQuarrying ? "Pickaxe" : life.IsFelling ? "Axe" : "Lead";
                }

                if (life.IsOnMark) { words = life.IsQuarrying ? "breaking a marked rock" : "felling a marked tree"; return life.IsQuarrying ? "Pickaxe" : "Axe"; }
                if (life.IsBuilding) { words = "building"; return "Hammer"; }
                if (life.IsQuarrying) { words = "quarrying stone"; return "Pickaxe"; }
                if (life.IsFelling) { words = "felling the ring"; return "Axe"; }
                if (life.IsFetchingWater) { words = "fetching water"; return "Drop"; }
                if (life.IsHauling || life.IsTakingWorkBack) { words = "carrying for work"; return "Bags"; }
                words = "at work";
                return "Gear";
            case ResidentActivity.Meal:
                words = "eating";
                return "Pot";
            case ResidentActivity.Sleep:
                words = life.IsIndoors ? "asleep at home" : "going to bed";
                return "Bed";
            case ResidentActivity.Shelter:
                words = "sheltering at the portal";
                return "House";
            case ResidentActivity.Outing:
                words = "out for a walk";
                return "Path";
            default:
                words = life.IsInScene ? "with a friend" : "by the fire";
                return life.IsInScene ? "Spark" : "Bench";
        }
    }

    private void ShowTip(Card card)
    {
        if (card.Record == null || card.Record.Resident == null)
        {
            return;
        }

        ResidentLife life = ResidentLife.Of(card.Record.Resident);
        DoingIcon(card.Record, life, out string doing);
        string wish = HomeWishes.WishOf(card.Record);
        string meal = ResidentMeals.Describe(card.Record);
        string spirits = KeeperReadouts.SpiritsWhy(card.Record);
        string inspired = Inspirations.NameOf(card.Record.Inspiration);
        // A job with no skill of its own (the Leader with none practised yet) has no bar and no words for it.
        ProficiencyDefinition jobSkill = card.Record.Job != null ? ResidentTalents.JobSkill(card.Record) : null;
        string words = char.ToUpperInvariant(doing[0]) + doing.Substring(1) + "." + (wish != null ? $" Wishes for a home with: {wish}." : "")
            + (spirits.Length > 0 ? $" Spirits {spirits}." : "")
            + (inspired.Length > 0 ? $" Inspired: {char.ToLowerInvariant(inspired[0])}{inspired.Substring(1)}." : "")
            + (meal.Length > 0 ? " " + meal : "")
            + (jobSkill != null
                ? $" {Mathf.FloorToInt(ResidentTalents.LevelShare(card.Record, jobSkill) * 100f)}% of the way to their next level at their work (the bar)."
                : "")
            + (life != null ? " Click to follow; click them in the Haven for their page." : "");
        tip.Show(card.Record.Resident.DisplayName, words, card.Rect, beside: -1);
    }

    private int stepped = -1;

    /// <summary>A controller's d-pad: the view follows the next (or previous) person in the column, whose words show beside them.</summary>
    public void Step(int direction)
    {
        int count = 0;
        foreach (Card card in cards)
        {
            count += card.Rect.gameObject.activeSelf ? 1 : 0;
        }

        if (count == 0 || direction == 0)
        {
            return;
        }

        stepped = stepped < 0 ? (direction > 0 ? 0 : count - 1) : (stepped + direction + count) % count;
        Card chosen = cards[stepped];
        FollowThem(chosen);
        ShowTip(chosen);
    }

    private static void FollowThem(Card card)
    {
        ResidentLife life = card.Record != null ? ResidentLife.Of(card.Record.Resident) : null;
        if (life != null && KeeperView.Current != null)
        {
            KeeperView.Current.FollowPerson(life.transform);
        }
    }
}
