using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The strip along the top left of the Keeper's view (the way Frostpunk, Against the Storm and Gord keep the stores in sight): the
/// Haven's rank and renown, the day and the hour, and the stores that matter for building and work (KeeperViewSettings › Stores),
/// each its picture and how many the chests hold; the name on hover. A plain helper; KeeperHud owns it and refreshes it twice a second.
/// </summary>
public sealed class KeeperStores
{
    private const float Height = 56f;
    private const float Pad = 14f;
    private const float IconSize = 30f;

    private sealed class Chip
    {
        public ItemDefinition Item;
        public RectTransform Rect;
        public TMP_Text Count;
        public TMP_Text Flow;
        public int Shown = -1;
        public int ShownFlow = int.MinValue;
    }

    private readonly RectTransform root;
    private readonly KeeperTip tip;
    private readonly TMP_Text rank;
    private readonly TMP_Text renown;
    private readonly RectTransform clock;
    private const float DialSize = 44f;
    private readonly EnvironmentDialGraphic dial;
    // The scene's clock, for when its parts of the day begin.
    private DayNightCycle cycle;
    private string clockTip = "";
    private readonly TMP_Text clockLabel;
    private readonly List<Chip> chips = new List<Chip>();
    private readonly float headWidth;
    private string shownClock = "-";
    private string shownRank = "-";

    private readonly RectTransform canvas;
    private readonly KeeperGoodsCard goods;

    /// <summary>The good's card opened from the strip (for the overlap audit).</summary>
    public KeeperGoodsCard Goods => goods;

    public KeeperStores(RectTransform canvas, KeeperTip tip)
    {
        UIStyle style = UIStyle.Current;
        this.tip = tip;
        this.canvas = canvas;
        goods = new KeeperGoodsCard(canvas);
        root = HearthKit.Card(canvas, "Keeper Stores", 0f, 0f, 400f, Height, 0.5f, KeeperHud.Ground);
        root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
        root.anchoredPosition = new Vector2(20f, -20f);

        // The Haven's house by its name and rank.
        float headX = Pad + 38f;
        HearthKit.Icon(root, "House", Pad, (Height - 30f) * 0.5f, 30f);

        rank = CodeUI.Label("Rank", root, headX, 6f, 170f, 26f, 21f, style.AccentBright);
        rank.overflowMode = TextOverflowModes.Overflow;
        if (style.TitleFont != null)
        {
            rank.font = style.TitleFont;
        }

        renown = CodeUI.Label("Renown", root, headX, 32f, 170f, 18f, 13f, style.Muted);
        renown.overflowMode = TextOverflowModes.Overflow;
        headWidth = headX + 170f;
        // Every part of the view says what it is on hover (the user, 2026-11-30).
        Hover(CodeUI.At("Head", root, 0f, 0f, headWidth, Height), () => (rank.text, $"The Haven's rank. {renown.text}: the renown it has toward the next rank."));

        // The day and the hour, on a card of their own at the top right (the picture: the time apart from the stores).
        clock = HearthKit.Card(canvas, "Keeper Clock", 0f, 0f, 210f, Height, 0.5f, KeeperHud.Ground);
        clock.anchorMin = clock.anchorMax = new Vector2(1f, 1f);
        clock.pivot = new Vector2(1f, 1f);
        clock.anchoredPosition = new Vector2(-20f, -20f);
        // The day's dial, as on the HUD (the user, 2026-12-08); the hour and what comes next on hover.
        dial = EnvironmentDialGraphic.Make(clock, DialSize);
        var dialRect = (RectTransform)dial.transform;
        dialRect.anchorMin = dialRect.anchorMax = new Vector2(0f, 0.5f);
        dialRect.pivot = new Vector2(0f, 0.5f);
        dialRect.anchoredPosition = new Vector2(8f, 0f);
        clockLabel = CodeUI.Label("Time", clock, DialSize + 18f, 0f, 200f - DialSize - 18f, Height, 18f, style.Text, TextAlignmentOptions.MidlineLeft);
        clockLabel.overflowMode = TextOverflowModes.Overflow;
        if (style.TitleFont != null)
        {
            clockLabel.font = style.TitleFont;
        }

        Hover(clock, () => ("The day", clockTip));

        foreach (ItemDefinition item in KeeperViewSettings.Current.Stores)
        {
            if (item != null)
            {
                chips.Add(MakeChip(item));
            }
        }

        // The people and their beds, last on the strip (the picture's "12 / 20").
        people = CodeUI.At("People", root, 0f, 0f, 90f, Height);
        people.gameObject.AddComponent<Image>().color = Color.clear;
        // People and their beds: the bed (the lasso of "Lead" read as a magnifier, the review of 2026-11-30).
        HearthKit.Icon(people, "Bed", 6f, (Height - IconSize) * 0.5f, IconSize);
        peopleLabel = CodeUI.Label("Count", people, IconSize + 12f, 0f, 70f, Height, 17f, style.AccentBright, TextAlignmentOptions.MidlineLeft);
        peopleLabel.fontStyle = FontStyles.Bold;
        peopleLabel.overflowMode = TextOverflowModes.Overflow;
        var peopleHover = people.gameObject.AddComponent<UIHover>();
        peopleHover.Entered = () => tip.Show("People", "Who lives in the Haven, and the beds its homes hold. More beds let more people settle.", people, below: true);
        peopleHover.Exited = tip.Hide;

        Refresh();
    }

    // A tip on hover over <paramref name="area"/>, its words read when shown.
    private void Hover(RectTransform area, System.Func<(string heading, string words)> say)
    {
        if (!area.TryGetComponent(out Image hit))
        {
            hit = area.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
        }

        hit.raycastTarget = true;
        var hover = area.gameObject.AddComponent<UIHover>();
        hover.Entered = () =>
        {
            (string heading, string words) = say();
            tip.Show(heading, words, area, below: true);
        };
        hover.Exited = tip.Hide;
    }

    private readonly RectTransform people;
    private readonly TMP_Text peopleLabel;
    private string shownPeople = "-";

    /// <summary>The clock's card (for the overlap audit and to keep the people column below it).</summary>
    public RectTransform Clock => clock;

    /// <summary>The strip itself (for the overlap audit).</summary>
    public RectTransform Root => root;

    private Chip MakeChip(ItemDefinition item)
    {
        UIStyle style = UIStyle.Current;
        var chip = new Chip { Item = item };
        chip.Rect = CodeUI.At(item.DisplayName, root, 0f, 0f, 80f, Height);
        // Something for the pointer to land on.
        chip.Rect.gameObject.AddComponent<Image>().color = Color.clear;
        Image picture = CodeUI.At("Picture", chip.Rect, 6f, (Height - IconSize) * 0.5f, IconSize, IconSize).gameObject.AddComponent<Image>();
        picture.sprite = item.Icon;
        picture.preserveAspect = true;
        picture.raycastTarget = false;
        chip.Count = CodeUI.Label("Count", chip.Rect, IconSize + 10f, 4f, 60f, Height - 20f, 17f, style.AccentBright, TextAlignmentOptions.MidlineLeft);
        chip.Count.fontStyle = FontStyles.Bold;
        chip.Count.overflowMode = TextOverflowModes.Overflow;
        // What a day adds or takes, small under the count (StoreFlows): green up, the warning colour down.
        chip.Flow = CodeUI.Label("Flow", chip.Rect, IconSize + 10f, Height - 22f, 60f, 18f, 12f, style.Muted, TextAlignmentOptions.MidlineLeft);
        chip.Flow.overflowMode = TextOverflowModes.Overflow;
        var hover = chip.Rect.gameObject.AddComponent<UIHover>();
        hover.Entered = () => tip.Show(item.DisplayName, Describe(item) + " Click for its card: who makes it, and how many to keep.", chip.Rect, below: true);
        hover.Exited = tip.Hide;
        // Clicked: the good's card (KeeperGoodsCard: one "keep" for the whole Haven).
        Image hit = chip.Rect.GetComponent<Image>();
        var button = chip.Rect.gameObject.AddComponent<Button>();
        button.targetGraphic = hit;
        UIHighlight.On(chip.Rect.gameObject);
        button.onClick.AddListener(() =>
        {
            tip.Hide();
            goods.Toggle(item, chip.Rect, canvas);
        });
        return chip;
    }

    // How many the chests hold, what the last day added and took, and how long it lasts at that pace.
    private static string Describe(ItemDefinition item)
    {
        int count = GameSession.Stash.Items.Count(item);
        string words = $"{count} in the chests.";
        if (!StoreFlows.Day(item, out int made, out int used))
        {
            return words + " Nothing made or used at home in the last day.";
        }

        words += $" The last day: {StoreFlows.Words(made, used).Replace(" a day", "")} (made by the Haven's work; used by its work, breakfasts and torches).";
        int net = made - used;
        if (net < 0)
        {
            int days = count / -net;
            words += days < 1 ? " At this pace it runs out today." : $" At this pace it lasts {days} more day{(days == 1 ? "" : "s")}.";
        }

        return words;
    }

    /// <summary>The counts and the hour; the chips laid out again when a count's width changes.</summary>
    public void Refresh()
    {
        goods.Refresh();
        HavenSettings settings = HavenSettings.Current;
        int points = HavenProgress.Current != null ? HavenProgress.Current.Renown : 0;
        int index = settings.Ranks.Count > 0 ? Mathf.Clamp(Mathf.Max(GameSession.Here.HavenRank, settings.RankFor(points)), 0, settings.Ranks.Count - 1) : 0;
        bool last = index >= settings.Ranks.Count - 1;
        string standing = settings.Ranks.Count == 0 ? "" : last ? $"{points} renown" : $"{points} / {settings.Ranks[index + 1].renown} renown";
        string rankName = settings.Ranks.Count == 0 ? "The Haven" : settings.Ranks[index].name;
        if (rankName + standing != shownRank)
        {
            shownRank = rankName + standing;
            rank.text = rankName;
            renown.text = standing;
        }

        // The day and its part beside the dial; the hour and what comes next on hover (as the HUD's clock).
        float hour = Mathf.Repeat(AtmosphereConditions.Hour, 24f);
        if (cycle == null || cycle.Profile == null)
        {
            cycle = Object.FindAnyObjectByType<DayNightCycle>();
        }

        float sunrise = cycle != null && cycle.Profile != null ? cycle.Profile.Sunrise : 6f;
        float sunset = cycle != null && cycle.Profile != null ? cycle.Profile.Sunset : 20f;
        dial.SetTime(hour, sunrise, sunset);
        string time = $"Day {GameSession.Here.DaysPassed + 1} · {EnvironmentHudView.PhaseAt(hour, sunrise, sunset)}";
        if (time != shownClock)
        {
            shownClock = time;
            clockLabel.text = time;
        }

        clockTip = $"{EnvironmentHudView.FormatHour(hour)}. {EnvironmentHudView.NextPart(hour, sunrise, sunset)}.";

        bool moved = false;
        UIStyle style = UIStyle.Current;
        foreach (Chip chip in chips)
        {
            int count = GameSession.Stash.Items.Count(chip.Item);
            if (count != chip.Shown)
            {
                moved |= chip.Shown < 0 || count.ToString().Length != chip.Shown.ToString().Length;
                chip.Shown = count;
                chip.Count.text = count.ToString();
            }

            // The day's net, signed (blank when nothing moved).
            int net = StoreFlows.Day(chip.Item, out int made, out int used) ? made - used : 0;
            if (net != chip.ShownFlow)
            {
                chip.ShownFlow = net;
                moved = true;
                chip.Flow.text = net > 0 ? $"+{net}/day" : net < 0 ? $"−{-net}/day" : "";
                chip.Flow.color = net > 0 ? style.Good : style.Warning;
            }
        }

        int living = GameSession.Here.Residents.Count;
        int beds = GameSession.Here.Beds;
        string folk = beds > 0 ? $"{living} / {beds}" : living.ToString();
        if (folk != shownPeople)
        {
            // The first count always laid out (the placeholder "-" is one character, like a one-digit count).
            moved |= shownPeople == "-" || shownPeople.Length != folk.Length;
            shownPeople = folk;
            peopleLabel.text = folk;
        }

        if (moved)
        {
            Lay();
        }
    }

    // Side by side after the name, each as wide as its count, the people last; the strip as long as they are.
    private void Lay()
    {
        float x = headWidth + 6f;
        foreach (Chip chip in chips)
        {
            float words = Mathf.Max(chip.Count.GetPreferredValues(chip.Count.text).x,
                string.IsNullOrEmpty(chip.Flow.text) ? 0f : chip.Flow.GetPreferredValues(chip.Flow.text).x);
            float width = IconSize + 10f + Mathf.Ceil(words) + 14f;
            chip.Rect.anchoredPosition = new Vector2(x, 0f);
            chip.Rect.sizeDelta = new Vector2(width, Height);
            chip.Count.rectTransform.sizeDelta = new Vector2(width - IconSize - 10f, Height - 20f);
            chip.Flow.rectTransform.sizeDelta = new Vector2(width - IconSize - 10f, 18f);
            x += width;
        }

        float peopleWidth = IconSize + 12f + Mathf.Ceil(peopleLabel.GetPreferredValues(peopleLabel.text).x) + 12f;
        people.anchoredPosition = new Vector2(x + 8f, 0f);
        people.sizeDelta = new Vector2(peopleWidth, Height);
        peopleLabel.rectTransform.sizeDelta = new Vector2(peopleWidth - IconSize - 12f, Height);
        x += 8f + peopleWidth;
        root.sizeDelta = new Vector2(x + Pad, Height);
    }
}
