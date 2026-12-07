using TMPro;
using UnityEngine;

/// <summary>Read-only clock and weather display, wired to the scene's existing sky rig.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]
public sealed class EnvironmentHudView : MonoBehaviour
{
    // Gives way to windows (HudGivesWay), which is told of each HUD part as it is made.
    private void Awake() => HudGivesWay.Register(this);

    [SerializeField] private DayNightCycle cycle;
    [SerializeField] private WeatherSystem weather;
    [SerializeField] private EnvironmentTimelineGraphic timeline;
    [SerializeField] private WeatherIconGraphic weatherIcon;
    [SerializeField] private TMP_Text timeLabel;
    [SerializeField] private TMP_Text weatherLabel;
    [Tooltip("Night, dawn, day, dusk, night, in timeline order.")]
    [SerializeField] private TMP_Text[] phaseLabels;

    private int lastMinute = -1;
    private string lastPhase;
    private WeatherDefinition lastWeather;
    private bool lastTransition;

    public DayNightCycle Cycle => cycle;
    public WeatherSystem Weather => weather;

    private void Start()
    {
        if (cycle == null || cycle.Profile == null || weather == null || timeline == null ||
            weatherIcon == null || timeLabel == null || weatherLabel == null ||
            phaseLabels == null || phaseLabels.Length != 5 ||
            System.Array.Exists(phaseLabels, label => label == null))
        {
            Debug.LogError("Environment HUD needs a scene clock, profile, weather and all display references.", this);
            enabled = false;
            return;
        }

        ApplyTypography();
        BuildDial();
        Refresh();
    }

    // The day's dial (EnvironmentDialGraphic) took the place of the line across the top (the user, 2026-12-07): in the middle, framed
    // by the medallion's ring, the part of the day on its left and the weather on its right. The hour and when the next part begins
    // come up under it while the pointer is on it (the HUD takes no pointer, so it is looked for: ShowHover).
    private const float DialSize = 56f;
    private const float RowY = -38f;
    private const float TimeWide = 300f;
    private EnvironmentDialGraphic dial;
    private RectTransform dialRect;
    private GameObject hoverCard;
    private TMP_Text hoverTime;
    private float hoverSince = -1f;
    private bool padHour;
    // How long the pointer rests on the dial before its card comes up.
    private const float HoverDelay = 0.3f;

    private void BuildDial()
    {
        var made = new GameObject("Day Dial", typeof(RectTransform), typeof(CanvasRenderer), typeof(EnvironmentDialGraphic));
        var rect = (RectTransform)made.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, RowY);
        rect.sizeDelta = Vector2.one * DialSize;
        dial = made.GetComponent<EnvironmentDialGraphic>();
        dialRect = rect;
        dial.UsePainted(UIStyle.Current.DayDial);
        Sprite ring = UIStyle.Current.ClockFrame;
        if (ring != null)
        {
            var frame = new GameObject("Frame", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
            var frameRect = (RectTransform)frame.transform;
            frameRect.SetParent(rect, false);
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = frameRect.offsetMax = Vector2.zero;
            var image = frame.GetComponent<UnityEngine.UI.Image>();
            image.sprite = ring;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        // The HUD takes no pointer: nothing to hover.
        dial.raycastTarget = false;

        // The time to the dial's left, the weather to its right, on its middle.
        float side = DialSize * 0.5f + 10f;
        timeLabel.rectTransform.sizeDelta = new Vector2(TimeWide, timeLabel.rectTransform.sizeDelta.y);
        timeLabel.overflowMode = TextOverflowModes.Overflow;
        Place(timeLabel.rectTransform, -side - TimeWide * 0.5f);
        timeLabel.alignment = TextAlignmentOptions.MidlineRight;
        RectTransform icon = (RectTransform)weatherIcon.transform;
        Place(icon, side + icon.sizeDelta.x * 0.5f);
        Place(weatherLabel.rectTransform, side + icon.sizeDelta.x + 8f + weatherLabel.rectTransform.sizeDelta.x * 0.5f);
        weatherLabel.alignment = TextAlignmentOptions.MidlineLeft;
        Transform divider = transform.Find("Status Divider");
        if (divider != null)
        {
            divider.gameObject.SetActive(false);
        }

        // The line and its five names are the dial's now.
        timeline.gameObject.SetActive(false);

        // The hover: a small card under the dial with the hour and what comes next.
        const float CardWide = 150f;
        const float CardHigh = 50f;
        RectTransform card = HearthKit.Card(transform, "Dial Hover", 0f, 0f, CardWide, CardHigh, 0.45f, HearthKit.Faded(UIStyle.Current.Panel, 0.94f));
        card.anchorMin = card.anchorMax = new Vector2(0.5f, 1f);
        card.pivot = new Vector2(0.5f, 1f);
        card.anchoredPosition = new Vector2(0f, RowY - DialSize * 0.5f - 6f);
        hoverTime = CodeUI.Label("Time", card, 0f, 4f, CardWide, CardHigh - 8f, 19f, UIStyle.Current.Text, TextAlignmentOptions.Center);
        hoverTime.richText = true;
        hoverTime.raycastTarget = false;
        hoverCard = card.gameObject;
        hoverCard.SetActive(false);
    }

    // The card while the pointer is on the dial.
    private void ShowHover()
    {
        if (hoverCard == null)
        {
            return;
        }

        // The label follows the device in hand (the minute may not have turned since it changed).
        if (padHour != GameInput.UsingGamepad)
        {
            lastMinute = -1;
        }

        Canvas canvas = dial.canvas;
        Camera eye = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        bool pointing = !GameInput.UsingGamepad && Cursor.visible && canvas != null
            && RectTransformUtility.RectangleContainsScreenPoint(dialRect, GameInput.PointerPosition, eye);
        hoverSince = pointing ? (hoverSince < 0f ? Time.unscaledTime : hoverSince) : -1f;
        bool over = pointing && Time.unscaledTime - hoverSince >= HoverDelay;
        if (hoverCard.activeSelf != over)
        {
            hoverCard.SetActive(over);
        }
    }

    private static void Place(RectTransform rect, float x)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(x, RowY);
    }

    /// <summary>The next part of the day and when it begins: "Night from 20:00" (after the night, dawn).</summary>
    public static string NextPart(float hour, float sunrise, float sunset)
    {
        hour = Mathf.Repeat(hour, 24f);
        for (int i = 1; i <= 4; i++)
        {
            float start = Boundary(i, sunrise, sunset);
            if (hour < start)
            {
                return $"{SegmentName(i)} from {FormatHour(start)}";
            }
        }

        return $"{SegmentName(1)} from {FormatHour(sunrise)}";
    }

    private void LateUpdate() => Refresh();

    private void ApplyTypography()
    {
        timeLabel.fontSize = Mathf.Max(timeLabel.fontSize, 18f);
        weatherLabel.fontSize = Mathf.Max(weatherLabel.fontSize, 17f);
        foreach (TMP_Text label in phaseLabels)
        {
            label.fontSize = Mathf.Max(label.fontSize, 15f);
            Vector2 size = label.rectTransform.sizeDelta;
            label.rectTransform.sizeDelta = new Vector2(Mathf.Max(size.x, 68f), Mathf.Max(size.y, 36f));
        }
    }

    public void Refresh()
    {
        if (cycle == null || cycle.Profile == null || weather == null)
        {
            return;
        }

        float sunrise = cycle.Profile.Sunrise;
        float sunset = cycle.Profile.Sunset;
        float hour = cycle.Hour;
        if (dial != null)
        {
            dial.SetTime(hour, sunrise, sunset);
        }

        int minute = Mathf.FloorToInt(Mathf.Repeat(hour, 24f) * 60f);
        string phase = PhaseAt(hour, sunrise, sunset);
        if (minute != lastMinute || phase != lastPhase)
        {
            lastMinute = minute;
            lastPhase = phase;
            // Only the part of the day beside the dial (the user, 2026-12-07); the hour is on the dial's hover. A pad has no pointer on
            // the HUD (review 2026-12-07): with one in hand the hour stays beside it.
            padHour = GameInput.UsingGamepad;
            timeLabel.text = padHour ? phase.ToUpperInvariant() + "  " + FormatHour(hour) : phase.ToUpperInvariant();
            if (hoverTime != null)
            {
                hoverTime.text = $"{FormatHour(hour)}\n<size=72%><color={UIStyle.Current.MutedHex}>{NextPart(hour, sunrise, sunset)}</color></size>";
            }
        }

        ShowHover();

        WeatherDefinition current = weather.Weather;
        bool transitioning = weather.Blend < 1f;
        if (current != lastWeather || transitioning != lastTransition || string.IsNullOrEmpty(weatherLabel.text))
        {
            lastWeather = current;
            lastTransition = transitioning;
            weatherLabel.text = current != null
                ? (transitioning ? "To " + current.DisplayName : current.DisplayName)
                : "No weather";
        }

        // During a blend, describe the conditions actually visible, not the destination forecast.
        weatherIcon.SetWeather(weather.Current, cycle.IsNight);
    }

    /// <summary>Two hours before nightfall until it falls, and an hour and a half before dawn: when the time is worth planning by.</summary>
    public static bool TimeMatters(float hour, float sunrise, float sunset)
    {
        hour = Mathf.Repeat(hour, 24f);
        return (hour >= sunset - 2f && hour < sunset) || (hour >= sunrise - 1.5f && hour < sunrise);
    }

    public static string FormatHour(float hour)
    {
        int minutes = Mathf.FloorToInt(Mathf.Repeat(hour, 24f) * 60f);
        return $"{minutes / 60:00}:{minutes % 60:00}";
    }

    public static float Boundary(int index, float sunrise, float sunset)
    {
        float twilight = Mathf.Min(2f, Mathf.Max(0f, sunset - sunrise) * 0.25f);
        switch (index)
        {
            case 0: return 0f;
            case 1: return sunrise;
            case 2: return sunrise + twilight;
            case 3: return sunset - twilight;
            case 4: return sunset;
            default: return 24f;
        }
    }

    public static string SegmentName(int index)
    {
        switch (index)
        {
            case 1: return "Dawn";
            case 2: return "Day";
            case 3: return "Dusk";
            default: return "Night";
        }
    }

    public static string PhaseAt(float hour, float sunrise, float sunset)
    {
        hour = Mathf.Repeat(hour, 24f);
        for (int i = 0; i < 5; i++)
        {
            if (hour < Boundary(i + 1, sunrise, sunset))
            {
                return SegmentName(i);
            }
        }

        return "Night";
    }
}
