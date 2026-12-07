using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What is at work on the player, above the vitals, as a tray of picture chips (the user, 2026-12-05: "Make it easier for the player to see
/// buffs and debuffs in the ui"): what harms them first, each on a dark red card with a red rim, then what helps them on the kit's card with
/// a gold rim, a small gap between the two. Under each chip its time left, short ("4m", "38s"); a chip blinks through its last seconds, and
/// a new one says its name beside the tray for a moment, so a player sees what has just come on without opening the character sheet (which
/// keeps the full words: what gave it and what it does, ActiveEffects). The mist's grip on a raid shows as a debuff with no time. Pictures
/// are the effect's own (a meal's item, a skill's icon, a status's icon), a kit icon when there is none. HUD density (HudRules): Minimal
/// keeps only what harms. Builds its own chips on the PlayerVitalsView it sits on and only reads.
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerConditionsView : MonoBehaviour
{
    private const float RefreshSeconds = 0.25f;
    private const string PanelName = "Vitals Panel";

    private const float Chip = 38f;
    private const float Spacing = 6f;
    private const float GroupGap = 14f;
    private const float TimerHeight = 16f;
    private const float RowStep = Chip + TimerHeight + 6f;
    private const int PerRow = 8;
    private const float LiftGap = 4f;
    private const float Inner = 4f;
    private const float EndingSeconds = 10f;
    private const float NewNameSeconds = 3f;

    private static readonly Vector2 Offset = new Vector2(6f, 8f);

    private sealed class ChipView
    {
        public RectTransform Root;
        public Image Fill;
        public Image Rim;
        public Image Picture;
        public TMP_Text Timer;
        public CanvasGroup Fade;
        public bool Ending;
        // What it shows now, for its hover tip.
        public ActiveEffect Effect;
    }

    /// <summary>
    /// The top of the column over the vitals in screen pixels from the bottom: the raid's At risk and companion lines and these
    /// conditions (0 when neither shows). The message feed rests above it (MessageFeedView), not on it.
    /// </summary>
    public static float ColumnTopPixels { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => ColumnTopPixels = 0f;

    private readonly List<ChipView> chips = new List<ChipView>();
    private readonly List<ActiveEffect> effects = new List<ActiveEffect>();
    private readonly HashSet<string> seen = new HashSet<string>();
    private readonly HashSet<string> seenNow = new HashSet<string>();
    private readonly Vector3[] corners = new Vector3[4];
    private Canvas canvas;
    private RectTransform holder;
    private TMP_Text newName;
    private float newNameUntil;
    private float nextRefresh;
    private bool firstRead = true;
    private int used;

    private void Start()
    {
        // Stacked up from the top of the vitals panel, which sits at the bottom of the screen.
        Transform panel = transform.Find(PanelName);
        var go = new GameObject("Conditions", typeof(RectTransform));
        holder = (RectTransform)go.transform;
        holder.SetParent(panel != null ? panel : transform, false);
        holder.anchorMin = new Vector2(0f, 1f);
        holder.anchorMax = new Vector2(1f, 1f);
        holder.pivot = new Vector2(0f, 0f);
        holder.anchoredPosition = Offset;
        holder.sizeDelta = new Vector2(0f, 110f);
        canvas = GetComponentInParent<Canvas>();

        RectTransform nameRect = Corner("New Effect", holder, 0f, 0f, 320f, Chip);
        newName = nameRect.gameObject.AddComponent<TextMeshProUGUI>();
        newName.fontSize = 18f;
        newName.alignment = TextAlignmentOptions.Left;
        newName.textWrappingMode = TextWrappingModes.NoWrap;
        newName.raycastTarget = false;
        UIStyle.Current.Title(newName);
        newName.gameObject.SetActive(false);
    }

    private void OnDisable() => ColumnTopPixels = 0f;

    private void Update()
    {
        if (holder == null)
        {
            return;
        }

        // The last seconds blink every frame; the rest is read a few times a second.
        Blink();
        if (Time.unscaledTime < nextRefresh)
        {
            return;
        }

        nextRefresh = Time.unscaledTime + RefreshSeconds;
        // On a raid the At risk and companion lines sit just above the vitals: the conditions stand above them, not on them.
        float lift = RaidHudView.LeftLinesHeight > 0f ? RaidHudView.LeftLinesHeight + LiftGap : 0f;
        Vector2 at = Offset + new Vector2(0f, lift);
        if (holder.anchoredPosition != at)
        {
            holder.anchoredPosition = at;
        }

        ActiveEffects.Fill(Player.Current, effects, false);
        used = 0;
        float x = 0f;
        int inRow = 0;
        int row = 0;
        bool lastHarmful = true;
        seenNow.Clear();
        foreach (ActiveEffect effect in effects)
        {
            if (!effect.Harmful && HudRules.IsMinimal)
            {
                continue;
            }

            if (inRow == PerRow)
            {
                inRow = 0;
                row++;
                x = 0f;
            }
            else if (inRow > 0 && lastHarmful && !effect.Harmful)
            {
                x += GroupGap;
            }

            lastHarmful = effect.Harmful;
            Show(effect, x, row);
            x += Chip + Spacing;
            inRow++;
            Announce(effect);
        }

        seen.Clear();
        seen.UnionWith(seenNow);
        // What is on when the player is first there (a load) is taken note of, not announced; before then nothing is read.
        firstRead &= Player.Current == null;
        for (int i = used; i < chips.Count; i++)
        {
            if (chips[i].Root.gameObject.activeSelf)
            {
                chips[i].Root.gameObject.SetActive(false);
            }
        }

        // The new one's name beside the last chip of the bottom row, for a moment.
        bool naming = used > 0 && Time.unscaledTime < newNameUntil;
        newName.gameObject.SetActive(naming);
        if (naming)
        {
            float rowEnd = Mathf.Min(used, PerRow) * (Chip + Spacing) + GroupGap;
            ((RectTransform)newName.transform).anchoredPosition = new Vector2(rowEnd, TimerHeight);
        }

        ColumnTopPixels = used > 0 ? TopOf((RectTransform)chips[used - 1].Root) : lift > 0f ? BottomOf(holder) : 0f;
    }

    // A chip that came on since the last read says its name (not those already on when the HUD first reads, after a load).
    private void Announce(ActiveEffect effect)
    {
        string key = effect.Name ?? "";
        seenNow.Add(key);
        if (firstRead || seen.Contains(key))
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        newName.text = effect.Harmful ? key : "+ " + key;
        newName.color = effect.Harmful ? style.Danger : style.AccentBright;
        newNameUntil = Time.unscaledTime + NewNameSeconds;
    }

    private void Show(ActiveEffect effect, float x, int row)
    {
        UIStyle style = UIStyle.Current;
        ChipView chip = used < chips.Count ? chips[used] : AddChip();
        used++;
        chip.Effect = effect;
        chip.Root.anchoredPosition = new Vector2(x, TimerHeight + row * RowStep);
        if (!chip.Root.gameObject.activeSelf)
        {
            chip.Root.gameObject.SetActive(true);
        }

        Sprite picture = effect.Picture != null ? effect.Picture : style.Icon(effect.Icon);
        chip.Picture.sprite = picture;
        chip.Picture.enabled = picture != null;
        // A kit icon takes the kit's colour; a picture of its own is shown as painted.
        chip.Picture.color = effect.Picture != null ? Color.white : effect.Harmful ? style.Danger : HearthKit.IconColour(effect.Icon);
        chip.Rim.color = effect.Harmful ? style.Danger : style.Accent;
        // Opaque: dark see-through colours blend faintly on this canvas (Linear).
        chip.Fill.color = effect.Harmful ? new Color(0.24f, 0.06f, 0.05f, 1f) : style.Inset;
        string time = Short(effect.SecondsLeft);
        if (chip.Timer.text != time)
        {
            chip.Timer.text = time;
        }

        chip.Timer.color = effect.Harmful ? style.Danger : style.Text;
        chip.Fade.alpha = 1f;
        chip.Ending = effect.SecondsLeft > 0f && effect.SecondsLeft < EndingSeconds;
    }

    private void Blink()
    {
        float pulse = 0.35f + 0.65f * Mathf.Abs(Mathf.Cos(Time.unscaledTime * 4f));
        for (int i = 0; i < used; i++)
        {
            if (chips[i].Ending)
            {
                chips[i].Fade.alpha = pulse;
            }
        }
    }

    /// <summary>A time left in a few letters: "1h", "4m", "38s"; empty for what lasts as long as something else does. Public for tests.</summary>
    public static string Short(float seconds)
    {
        if (seconds < 0f)
        {
            return "";
        }

        if (seconds >= 3600f)
        {
            return $"{Mathf.FloorToInt(seconds / 3600f)}h";
        }

        return seconds >= 60f ? $"{Mathf.CeilToInt(seconds / 60f)}m" : $"{Mathf.CeilToInt(seconds)}s";
    }

    private Camera CanvasCamera => canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

    private float TopOf(RectTransform rect)
    {
        rect.GetWorldCorners(corners);
        return RectTransformUtility.WorldToScreenPoint(CanvasCamera, corners[1]).y;
    }

    private float BottomOf(RectTransform rect)
    {
        rect.GetWorldCorners(corners);
        return RectTransformUtility.WorldToScreenPoint(CanvasCamera, corners[0]).y;
    }

    // A rect placed from the holder's bottom-left corner, as the chips stack up from the vitals.
    private static RectTransform Corner(string name, Transform parent, float x, float y, float width, float height)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = Vector2.zero;
        rect.pivot = Vector2.zero;
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private static HoverTips.Tip TipFor(ActiveEffect effect)
    {
        if (string.IsNullOrEmpty(effect.Name))
        {
            return default;
        }

        // The tray reads effects without their words (several times a second); the tip asks for them once, when shown.
        foreach (ActiveEffect worded in ActiveEffects.On(Player.Current))
        {
            if (worded.Name == effect.Name)
            {
                effect = worded;
                break;
            }
        }

        UIStyle style = UIStyle.Current;
        var body = new System.Text.StringBuilder();
        if (!string.IsNullOrEmpty(effect.Does))
        {
            body.Append(effect.Does);
        }

        if (!string.IsNullOrEmpty(effect.Source))
        {
            body.Append(body.Length > 0 ? "\n" : "").Append($"<color={style.MutedHex}>From: {effect.Source}</color>");
        }

        if (effect.SecondsLeft > 0f)
        {
            body.Append(body.Length > 0 ? "\n" : "").Append($"<color={style.MutedHex}>{RaidStats.FormatTime(effect.SecondsLeft)} left</color>");
        }

        Sprite picture = effect.Picture != null ? effect.Picture : style.Icon(effect.Icon);
        return new HoverTips.Tip(effect.Name, body.ToString(), picture, effect.Harmful ? style.Danger : style.AccentBright);
    }

    private ChipView AddChip()
    {
        UIStyle style = UIStyle.Current;
        var chip = new ChipView { Root = Corner("Effect", holder, 0f, 0f, Chip, Chip) };
        chip.Fade = chip.Root.gameObject.AddComponent<CanvasGroup>();
        chip.Fill = HearthKit.Sliced(chip.Root.gameObject.AddComponent<Image>(), style.Card, 2f);
        // Pointed at, it says what it is, what it does, where it came from and how long it lasts (UI gap F3, the UI review of
        // 2026-12-07: WoW and D4 tell a buff on hover; the words were only on the character sheet). Only the chip takes the pointer.
        chip.Fill.raycastTarget = true;
        HoverTips.Add(chip.Root.gameObject, () => TipFor(chip.Effect));

        RectTransform inner = CodeUI.Stretch("Picture", chip.Root);
        inner.offsetMin = Vector2.one * Inner;
        inner.offsetMax = -Vector2.one * Inner;
        chip.Picture = inner.gameObject.AddComponent<Image>();
        chip.Picture.preserveAspect = true;
        chip.Picture.raycastTarget = false;
        chip.Rim = HearthKit.Rim(chip.Root, 1f, 2f);

        RectTransform timer = Corner("Time", chip.Root, -6f, -TimerHeight, Chip + 12f, TimerHeight);
        chip.Timer = timer.gameObject.AddComponent<TextMeshProUGUI>();
        chip.Timer.fontSize = 14f;
        chip.Timer.alignment = TextAlignmentOptions.Center;
        chip.Timer.textWrappingMode = TextWrappingModes.NoWrap;
        chip.Timer.raycastTarget = false;
        chips.Add(chip);
        return chip;
    }
}
