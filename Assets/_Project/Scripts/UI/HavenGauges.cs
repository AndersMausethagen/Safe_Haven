using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// How the Haven stands, as four gauges under the Haven window's figures (redesign R4, the UI review of 2026-12-07; Frostpunk and Gord
/// lead their overview with food, stores and spirits, each with where it is heading): food in days, the stash's slots, beds for those
/// at home and their spirits. Each is its picture, today's number (amber or red when low) and the last mornings as a row of small bars
/// (HavenHistory); pointed at, it says the same in words with which way it is going. Light: nothing to set, one glance.
/// </summary>
public sealed class HavenGauges
{
    private const float GaugeWidth = 140f;
    private const float Bars = SettlementState.HistoryDays;
    private const float BarWidth = 4f;
    private const float BarGap = 1.5f;
    private const float BarHeight = 14f;

    private sealed class Gauge
    {
        public Image Icon;
        public TMP_Text Value;
        public readonly List<Image> Bars = new List<Image>();
        public string Tip = "";
        public string Name = "";
    }

    private readonly Gauge food;
    private readonly Gauge stash;
    private readonly Gauge beds;
    private readonly Gauge spirits;
    private readonly Image shade;
    private readonly System.Action<string> open;

    /// <param name="open">Clicked, a gauge opens where its numbers come from (its name: "Food", "Stash", "Beds", "Spirits").</param>
    public HavenGauges(Transform parent, float x, float y, System.Action<string> open = null)
    {
        this.open = open;
        UIStyle style = UIStyle.Current;
        // On a soft dark shade: the header's painting is bright there.
        shade = CodeUI.At("Gauges Shade", parent, x - 14f, y - 4f, GaugeWidth * 4f + 28f, 54f).gameObject.AddComponent<Image>();
        shade.sprite = UISprites.Soft;
        shade.type = Image.Type.Sliced;
        shade.color = new Color(0.02f, 0.015f, 0.01f, 0.78f);
        shade.raycastTarget = false;
        food = Make(parent, x, y, "Wheat", "Food", style, open);
        stash = Make(parent, x + GaugeWidth, y, "Bags", "Stash", style, open);
        beds = Make(parent, x + GaugeWidth * 2f, y, "Bed", "Beds", style, open);
        spirits = Make(parent, x + GaugeWidth * 3f, y, "Bond", "Spirits", style, open);
    }

    private static Gauge Make(Transform parent, float x, float y, string icon, string name, UIStyle style, System.Action<string> open)
    {
        var gauge = new Gauge { Name = name };
        RectTransform root = CodeUI.At(name + " Gauge", parent, x, y, GaugeWidth - 10f, 46f);
        Image face = root.gameObject.AddComponent<Image>();
        face.color = Color.clear; // something for the pointer
        if (open != null)
        {
            Button button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => open(name));
            UIHighlight.On(root.gameObject);
        }

        HoverTips.Add(root.gameObject, () => new HoverTips.Tip(gauge.Name, gauge.Tip, style.Icon(icon)));
        gauge.Icon = HearthKit.Icon(root, icon, 0f, 2f, 22f);
        gauge.Value = CodeUI.Label("Value", root, 28f, 0f, GaugeWidth - 38f, 24f, 18f, style.Text);
        gauge.Value.richText = true;
        gauge.Value.textWrappingMode = TextWrappingModes.NoWrap;
        for (int i = 0; i < Bars; i++)
        {
            Image bar = CodeUI.At("Bar " + i, root, 28f + i * (BarWidth + BarGap), 28f, BarWidth, BarHeight).gameObject.AddComponent<Image>();
            bar.raycastTarget = false;
            var rect = bar.rectTransform;
            rect.pivot = new Vector2(0f, 0f);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(28f + i * (BarWidth + BarGap), -(28f + BarHeight));
            gauge.Bars.Add(bar);
        }

        return gauge;
    }

    /// <summary>Reads <paramref name="home"/> now and its history and shows them.</summary>
    public void Draw(IHavenView home)
    {
        if (home == null)
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        HavenDay today = HavenHistory.Now(home);
        IReadOnlyList<HavenDay> days = home.History;

        // Food: days the chests feed those at home.
        bool meals = today.FoodDays >= 0;
        string foodTone = !meals ? style.MutedHex : today.FoodDays < 1 ? style.DangerHex : today.FoodDays < 3 ? style.WarningHex : style.TextHex;
        Show(food, !meals ? "—" : today.FoodDays >= 99 ? "plenty" : $"{today.FoodDays} days", foodTone,
            HavenHistory.Series(days, today, day => Mathf.Clamp(day.FoodDays, 0, 14)), 0.5f,
            !meals ? "Meals aren't expected yet: the people find their own." : $"The chests feed those at home for {(today.FoodDays >= 99 ? "many days" : $"{today.FoodDays} days")}.",
            style);

        // The stash: open slots in use.
        float full = today.StashOpen > 0 ? today.StashUsed / (float)today.StashOpen : 0f;
        string stashTone = full >= 0.95f ? style.DangerHex : full >= 0.8f ? style.WarningHex : style.TextHex;
        Show(stash, $"{today.StashUsed}/{today.StashOpen}", stashTone,
            HavenHistory.Series(days, today, day => day.StashOpen > 0 ? day.StashUsed / (float)day.StashOpen * 14f : 0f), 0.7f,
            $"{today.StashUsed} of the stash's {today.StashOpen} slots hold something.", style);

        // Beds for those at home.
        string bedTone = today.Beds < today.Home ? style.WarningHex : style.TextHex;
        Show(beds, $"{today.Beds} for {today.Home}", bedTone,
            HavenHistory.Series(days, today, day => Mathf.Min(14f, day.Home)), 0.5f,
            today.Beds < today.Home ? $"{today.Home - today.Beds} sleep without a bed of their own." : $"{today.Beds} beds for the {today.Home} at home.",
            style);

        // Spirits: the bright against the low.
        string mood = today.Low > 0 ? $"{today.Low} low" : today.Bright > 0 ? $"{today.Bright} bright" : "steady";
        string moodTone = today.Low > 0 ? style.WarningHex : today.Bright > 0 ? style.GoodHex : style.TextHex;
        // The customs are named only when one this Haven keeps lifts spirits (Feast Nights): ranks offer no new ones by default (answer 6).
        string lifts = CustomLifts(home) ? "their wishes and the customs lift them" : "their wishes lift them";
        Show(spirits, mood, moodTone, HavenHistory.Series(days, today, day => 7f + day.Bright - day.Low), 0.5f,
            today.Low > 0 ? $"{today.Low} at home in low spirits: {lifts}." : today.Bright > 0 ? $"{today.Bright} in bright spirits." : "Spirits are steady.",
            style);
    }

    private static bool CustomLifts(IHavenView home)
    {
        foreach (HavenCustomDefinition custom in HavenCustoms.MovingSpirits(home))
        {
            if (custom.SpiritSteps > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static void Show(Gauge gauge, string value, string tone, List<float> series, float level, string words, UIStyle style)
    {
        gauge.Value.text = $"<color={tone}>{value}</color>";
        int trend = HavenHistory.Trend(series, level);
        gauge.Tip = words + (series.Count < 2 ? "" : trend > 0 ? "\nRising over the last mornings." : trend < 0 ? "\nFalling over the last mornings." : "\nLevel over the last mornings.");
        float top = 0.01f;
        foreach (float point in series)
        {
            top = Mathf.Max(top, point);
        }

        // The newest at the right end; empty bars to the left until the history fills.
        int start = gauge.Bars.Count - series.Count;
        for (int i = 0; i < gauge.Bars.Count; i++)
        {
            Image bar = gauge.Bars[i];
            int at = i - start;
            bool has = at >= 0 && at < series.Count;
            float share = has ? Mathf.Clamp01(series[at] / top) : 0f;
            bar.rectTransform.sizeDelta = new Vector2(BarWidth, Mathf.Max(1.5f, share * BarHeight));
            bar.color = !has ? HearthKit.Faded(style.Muted, 0.25f) : at == series.Count - 1 ? style.AccentBright : HearthKit.Faded(style.Accent, 0.65f);
        }
    }
}
