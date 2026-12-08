using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The player's health and stamina bars, the thin Focus bar (earned by fighting well: it shows the circle filling, FocusCirclesView the full ones), and the smaller
/// hunger and thirst bars (GDD §11, §18.2). Each bar has a fill that tracks the value at once and a pale trail behind it
/// that lingers and then drains, so a hit or a spend reads at a glance. Refused attacks, skills and dodges flash the
/// stamina bar and post a warning through the existing message feed. While the dodge cools down the stamina bar glows
/// red around its edge, and the glow going out says the dodge is ready. Quiet by default (GDD §18.2): with health and
/// stamina full, needs in hand and nothing changing, the bars dim until something happens (Options: Always Show Vitals).
/// <para>
/// Where it belongs: the PlayerVitalsHUD prefab, placed in every gameplay scene. It finds the player through
/// Player.Current / Player.Spawned, so it needs no scene references.
/// </para>
/// </summary>
public sealed class PlayerVitalsView : MonoBehaviour
{
    private const float StaminaMessageInterval = 1f;
    // How long everything has to stay full before the bars dim, how far, and how quickly they move.
    private const float QuietAfterSeconds = 5f;
    private const float QuietAlpha = 0.4f;
    private const float QuietFadePerSecond = 1.5f;
    private const float FullShare = 0.995f;
    // Hunger and thirst below this keep the bars lit: they are worth seeing even with nothing else going on.
    private const float NeedsInHandShare = 0.3f;

    [Serializable]
    private sealed class Bar
    {
        [Tooltip("Stretched from the left; its right anchor follows the value.")]
        public RectTransform fill;
        [Tooltip("Optional: lags behind the fill when the value drops.")]
        public RectTransform trail;
        [Tooltip("Optional: shows \"current / max\".")]
        public TMP_Text value;

        [NonSerialized] public float target = 1f;
        [NonSerialized] public float shown = 1f;
        [NonSerialized] public float holdUntil;
        // What the label says now: stamina changes every frame while it fills, and SetText rebuilds the label every time.
        [NonSerialized] public float labelCurrent = float.NaN;
        [NonSerialized] public float labelMax = float.NaN;
    }

    [SerializeField] private Bar health = new Bar();
    [SerializeField] private Bar stamina = new Bar();
    [Tooltip("Optional: Focus, from PlayerFocus.")]
    [SerializeField] private Bar focus = new Bar();
    [Tooltip("Optional: hunger, from PlayerNeeds.")]
    [SerializeField] private Bar hunger = new Bar();
    [Tooltip("Optional: thirst, from PlayerNeeds.")]
    [SerializeField] private Bar thirst = new Bar();

    [Header("Trail")]
    [Tooltip("Seconds the trail waits before draining.")]
    [SerializeField, Min(0f)] private float trailDelay = 0.45f;
    [Tooltip("Fraction of the bar the trail drains per second.")]
    [SerializeField, Min(0.01f)] private float trailSpeed = 0.9f;

    [Header("Exhausted flash")]
    [Tooltip("Tinted when an action is refused for lack of stamina.")]
    [SerializeField] private Graphic staminaFrame;
    [SerializeField] private Color exhaustedColor = new Color(0.85f, 0.32f, 0.18f, 1f);
    [SerializeField, Min(0.01f)] private float flashDuration = 0.4f;

    [Header("Dodge cooldown glow")]
    [Tooltip("The stamina bar glows this colour around its edge while the dodge is cooling down.")]
    [SerializeField] private Color dodgeCooldownGlow = new Color(0.95f, 0.16f, 0.08f, 0.95f);
    [Tooltip("How far the glow reaches out from the bar, in UI units.")]
    [SerializeField, Min(1f)] private float glowSpread = 9f;

    [Tooltip("Optional: hidden while there is no player.")]
    [SerializeField] private CanvasGroup group;

    private const int GlowTexture = 64;
    private const int GlowBorder = 24;
    // The glow fades out over the dodge's last moment of cooldown, so "ready" reads as the glow going out.
    private const float GlowFadeSeconds = 0.2f;
    private static Sprite glowSprite;

    private Image dodgeGlow;
    private PlayerDodge boundDodge;
    private PlayerRunning boundRunning;
    private bool shownWinded;
    private Player bound;
    private Color frameColor;
    private float flashUntil = -1f;
    private float nextStaminaMessageAt = -1f;
    private PlayerFocus boundFocus;
    // Regain (PlayerRegain): an amber stretch past the health fill, what striking back can still win back.
    private static readonly Color RegainColour = new Color(0.95f, 0.6f, 0.22f, 0.85f);
    private PlayerRegain boundRegain;
    private RectTransform regainSegment;
    private float lastActiveAt;

    // Docked beside the skill bar (the UI review of 2026-12-07: health sat in the far corner, a long way from the fight,
    // and twice that on an ultrawide screen; D4 and PoE2 keep it by the skill bar). The panel's right foot sits this
    // many canvas units left of the skill bar's left foot.
    private const float DockGap = 14f;
    private RectTransform panel;
    private RectTransform skillBar;
    private Image hungerIcon;
    private Image thirstIcon;
    private readonly Vector3[] corners = new Vector3[4];

    private void LateUpdate()
    {
        Dock();
        if (bound != null && bound.Needs != null)
        {
            TintNeed(hungerIcon, bound.Needs.Hunger.Current / Mathf.Max(1f, bound.Needs.Hunger.Max));
            TintNeed(thirstIcon, bound.Needs.Thirst.Current / Mathf.Max(1f, bound.Needs.Thirst.Max));
        }
    }

    private void Dock()
    {
        if (panel == null)
        {
            return;
        }

        if (skillBar == null)
        {
            SkillBarView bar = FindAnyObjectByType<SkillBarView>();
            skillBar = bar != null ? (RectTransform)bar.transform : null;
            if (skillBar == null)
            {
                return;
            }
        }

        if (!skillBar.gameObject.activeInHierarchy)
        {
            return; // keep where it was (the Keeper's view hides the bar)
        }

        skillBar.GetWorldCorners(corners);
        float scale = panel.lossyScale.x;
        Vector3 at = corners[0] - new Vector3(DockGap * scale, 0f, 0f);
        if ((panel.position - at).sqrMagnitude > 0.25f)
        {
            panel.position = at;
        }
    }

    // A need's icon: the text colour while there is plenty, amber below a third, a red pulse below a seventh.
    private static void TintNeed(Image icon, float share)
    {
        if (icon == null)
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        Color plenty = style != null ? style.Text : Color.white;
        Color low = style != null ? style.Warning : new Color(0.95f, 0.65f, 0.2f);
        Color empty = style != null ? style.Danger : new Color(0.9f, 0.2f, 0.15f);
        icon.color = share >= 0.3f ? plenty
                   : share >= 0.15f ? low
                   : Color.Lerp(low, empty, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f));
    }

    // The same dark, gold-rimmed plate as the skill bar's behind the bars, so the two read as one group at the foot of the screen
    // (the UI review of 2026-12-07: D4 and PoE2 frame their vitals and their skills alike).
    private void BuildPlate()
    {
        if (panel == null || UIStyle.Current == null || panel.Find("Hearthline Plate") != null)
        {
            return;
        }

        RectTransform plate = HearthKit.Card(panel, "Hearthline Plate", 0f, 0f, 0f, 0f, 0.5f, HearthKit.Faded(UIStyle.Current.Panel, 0.82f), 2.2f);
        plate.anchorMin = Vector2.zero;
        plate.anchorMax = Vector2.one;
        plate.pivot = new Vector2(0.5f, 0.5f);
        plate.offsetMin = new Vector2(-8f, -5f);
        plate.offsetMax = new Vector2(8f, 6f);
        plate.SetAsFirstSibling();
    }

    /// <summary>A value as whole points beside its rounded maximum: rounded up (a sliver left still reads 1), never past the
    /// maximum shown ("188 / 187" on the HUD and the character sheet).</summary>
    public static float WholeOf(float current, float max) => Mathf.Min(Mathf.Ceil(current - 0.001f), Mathf.Round(max));

    /// <summary>"current / max" in whole points, as the HUD shows them.</summary>
    public static string Whole(float current, float max) => $"{WholeOf(current, max):0} / {Mathf.Round(max):0}";

    private void Awake()
    {
        HudGivesWay.Register(this);
        panel = transform.Find("Vitals Panel") as RectTransform;
        hungerIcon = panel != null ? panel.Find("Hunger Icon")?.GetComponent<Image>() : null;
        thirstIcon = panel != null ? panel.Find("Thirst Icon")?.GetComponent<Image>() : null;
        BuildPlate();
        if (staminaFrame != null)
        {
            frameColor = staminaFrame.color;
        }

        // Hearthline 3: the fills drawn as the kit's bars (gradient, shine, a glowing edge); this view still moves them.
        foreach (Bar bar in new[] { health, stamina, focus, hunger, thirst })
        {
            if (bar.fill != null && bar.fill.TryGetComponent(out Image image))
            {
                KitBarFill.Look(image);
            }
        }

        staminaImage = stamina.fill != null ? stamina.fill.GetComponent<Image>() : null;
        if (staminaImage != null)
        {
            staminaMade = staminaImage.color;
            ShowColourVision();
        }

        BuildDodgeGlow();
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas != null)
        {
            overhead = OverheadVitalsView.Create(canvas, FillColour(health, new Color(0.78f, 0.22f, 0.2f, 1f)), FillColour(stamina, new Color(0.85f, 0.7f, 0.25f, 1f)));
        }
    }

    private static Color FillColour(Bar bar, Color fallback) =>
        bar.fill != null && bar.fill.TryGetComponent(out Graphic graphic) ? graphic.color : fallback;

    // A soft red ring laid just behind the stamina bar's frame (or its bar, without a frame), reaching out past its edge.
    private void BuildDodgeGlow()
    {
        var around = (staminaFrame != null ? staminaFrame.transform : stamina.fill != null ? stamina.fill.parent : null) as RectTransform;
        if (around == null)
        {
            return;
        }

        var glow = new GameObject("Dodge Cooldown Glow", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        glow.GetComponent<LayoutElement>().ignoreLayout = true;
        var rect = (RectTransform)glow.transform;
        rect.SetParent(around.parent, false);
        rect.SetSiblingIndex(around.GetSiblingIndex());
        rect.anchorMin = around.anchorMin;
        rect.anchorMax = around.anchorMax;
        rect.pivot = around.pivot;
        rect.anchoredPosition = around.anchoredPosition;
        rect.sizeDelta = around.sizeDelta + Vector2.one * (glowSpread * 2f);
        dodgeGlow = glow.GetComponent<Image>();
        dodgeGlow.sprite = GlowSprite();
        dodgeGlow.type = Image.Type.Sliced;
        dodgeGlow.fillCenter = false;
        dodgeGlow.pixelsPerUnitMultiplier = GlowBorder / glowSpread;
        dodgeGlow.raycastTarget = false;
        dodgeGlow.color = Color.clear;
    }

    // White, opaque at the inner edge and fading out to nothing at the outer one; sliced so only the ring is drawn.
    private static Sprite GlowSprite()
    {
        if (glowSprite != null)
        {
            return glowSprite;
        }

        var texture = new Texture2D(GlowTexture, GlowTexture, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };
        var pixels = new Color32[GlowTexture * GlowTexture];
        float inner = GlowTexture - GlowBorder;
        for (int y = 0; y < GlowTexture; y++)
        {
            for (int x = 0; x < GlowTexture; x++)
            {
                float dx = Mathf.Max(GlowBorder - (x + 0.5f), 0f, (x + 0.5f) - inner);
                float dy = Mathf.Max(GlowBorder - (y + 0.5f), 0f, (y + 0.5f) - inner);
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / GlowBorder);
                float a = (1f - d) * (1f - d);
                pixels[y * GlowTexture + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        glowSprite = Sprite.Create(texture, new Rect(0, 0, GlowTexture, GlowTexture), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, Vector4.one * GlowBorder);
        glowSprite.hideFlags = HideFlags.HideAndDontSave;
        return glowSprite;
    }

    private void UpdateRegain()
    {
        float left = boundRegain != null && bound != null && bound.Health != null ? boundRegain.Regainable : 0f;
        if (left <= 0.01f || health.fill == null)
        {
            if (regainSegment != null && regainSegment.gameObject.activeSelf) regainSegment.gameObject.SetActive(false);
            return;
        }

        if (regainSegment == null)
        {
            var made = new GameObject("Regain", typeof(RectTransform), typeof(Image));
            regainSegment = (RectTransform)made.transform;
            regainSegment.SetParent(health.fill.parent, false);
            // Over the trail, under the fill.
            regainSegment.SetSiblingIndex(health.fill.GetSiblingIndex());
            var image = made.GetComponent<Image>();
            image.color = RegainColour;
            image.raycastTarget = false;
            regainSegment.pivot = new Vector2(0f, 0.5f);
        }

        float max = Mathf.Max(1f, bound.Health.MaxHealth);
        float from = Mathf.Clamp01(bound.Health.CurrentHealth / max);
        regainSegment.gameObject.SetActive(true);
        regainSegment.anchorMin = new Vector2(from, health.fill.anchorMin.y);
        regainSegment.anchorMax = new Vector2(Mathf.Clamp01(from + left / max), health.fill.anchorMax.y);
        regainSegment.offsetMin = new Vector2(0f, health.fill.offsetMin.y);
        regainSegment.offsetMax = new Vector2(0f, health.fill.offsetMax.y);
    }

    // Winded from a run (PlayerRunning): the stamina fill pulses the exhausted colour until running is back, as Breath of the Wild's
    // emptied wheel goes red. The one sign of why the run key does nothing for a moment; no new icon (HUD: less is more).
    private void UpdateWinded()
    {
        bool winded = boundRunning != null && boundRunning.IsWinded;
        if (staminaImage == null || (!winded && !shownWinded))
        {
            return;
        }

        Color made = ColourVision.Stamina(staminaMade);
        if (winded)
        {
            Color tint = Color.Lerp(made, exhaustedColor, 0.5f + 0.2f * Mathf.Sin(Time.unscaledTime * 6f));
            tint.a = made.a;
            staminaImage.color = tint;
        }
        else
        {
            staminaImage.color = made;
        }

        shownWinded = winded;
    }

    private void UpdateDodgeGlow()
    {
        if (dodgeGlow == null)
        {
            return;
        }

        float remaining = boundDodge != null && boundDodge.CooldownFraction > 0f ? boundDodge.CooldownRemaining : 0f;
        float strength = Mathf.Clamp01(remaining / GlowFadeSeconds) * (0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 12f));
        Color color = dodgeCooldownGlow;
        color.a *= strength;
        dodgeGlow.color = color;
    }

    private void OnEnable()
    {
        // Binding waits for Player.Spawned or the first Update: during scene load the player's stats may not be built yet.
        Player.Spawned += Bind;
        GameOption.AnyChanged += OnOptionChanged;
        ShowColourVision();
        SetVisible(false);
    }

    private void OnDisable()
    {
        Player.Spawned -= Bind;
        GameOption.AnyChanged -= OnOptionChanged;
        Unbind();
    }

    // The stamina bar amber beside the red health bar with red-green colour blindness (ColourVision); as made otherwise.
    private Image staminaImage;
    private Color staminaMade;
    private OverheadVitalsView overhead;

    private void OnOptionChanged(GameOption option)
    {
        if (option == GameOptions.ColourVision)
        {
            ShowColourVision();
        }
    }

    private void ShowColourVision()
    {
        if (staminaImage != null)
        {
            staminaImage.color = ColourVision.Stamina(staminaMade);
            if (overhead != null)
            {
                overhead.SetStaminaColour(staminaImage.color);
            }
        }
    }

    private void Bind(Player player)
    {
        if (player == bound)
        {
            return;
        }

        Unbind();
        bound = player;
        if (bound == null)
        {
            return;
        }

        bound.Health.HealthChanged += OnHealthChanged;
        if (bound.Stamina != null)
        {
            bound.Stamina.StaminaChanged += OnStaminaChanged;
            bound.Stamina.SpendRefused += OnSpendRefused;
        }

        SetTarget(health, bound.Health.CurrentHealth, bound.Health.MaxHealth, snap: true);
        if (bound.Stamina != null)
        {
            SetTarget(stamina, bound.Stamina.Current, bound.Stamina.Max, snap: true);
        }

        boundDodge = bound.GetComponent<PlayerDodge>();
        boundRunning = bound.GetComponent<PlayerRunning>();
        boundFocus = bound.GetComponent<PlayerFocus>();
        boundRegain = bound.GetComponent<PlayerRegain>();
        if (boundFocus != null)
        {
            boundFocus.FocusChanged += OnFocusChanged;
            boundFocus.SpendRefused += OnFocusRefused;
            SetTarget(focus, boundFocus.Filling, 1f, snap: true);
        }

        SetVisible(true);
    }

    private void Unbind()
    {
        // The player may already be destroyed (scene change); its events went with it.
        if (!ReferenceEquals(bound, null) && bound != null)
        {
            bound.Health.HealthChanged -= OnHealthChanged;
            if (bound.Stamina != null)
            {
                bound.Stamina.StaminaChanged -= OnStaminaChanged;
                bound.Stamina.SpendRefused -= OnSpendRefused;
            }
        }

        if (!ReferenceEquals(boundFocus, null) && boundFocus != null)
        {
            boundFocus.FocusChanged -= OnFocusChanged;
            boundFocus.SpendRefused -= OnFocusRefused;
        }

        boundFocus = null;
        boundRegain = null;
        boundDodge = null;
        boundRunning = null;
        if (shownWinded && staminaImage != null)
        {
            staminaImage.color = ColourVision.Stamina(staminaMade);
        }

        shownWinded = false;
        bound = null;
        nextStaminaMessageAt = -1f;
    }

    private void OnHealthChanged(float current, float max)
    {
        lastActiveAt = Time.unscaledTime;
        SetTarget(health, current, max, snap: false);
    }

    private void OnStaminaChanged(float current, float max)
    {
        lastActiveAt = Time.unscaledTime;
        SetTarget(stamina, current, max, snap: false);
    }

    private void OnFocusChanged(float current, float max) => SetTarget(focus, boundFocus != null ? boundFocus.Filling : 0f, 1f, snap: false);

    private void OnFocusRefused()
    {
        float now = Time.unscaledTime;
        if (now < nextStaminaMessageAt)
        {
            return;
        }

        nextStaminaMessageAt = now + StaminaMessageInterval;
        // A power takes one circle or two, an ultimate the full bar (2026-11-27): "not enough", not "none full".
        GameMessages.Post("Not enough Focus. Fight to fill the circles: land hits, parry, dodge at the last moment; blows taken and a crowd of foes fill them too.", MessageKind.Warning);
    }

    private void OnSpendRefused()
    {
        float now = Time.unscaledTime;
        flashUntil = now + flashDuration;
        if (now < nextStaminaMessageAt)
        {
            return;
        }

        nextStaminaMessageAt = now + StaminaMessageInterval;
        GameMessages.Post("Not enough stamina.", MessageKind.Warning);
    }

    private void SetTarget(Bar bar, float current, float max, bool snap)
    {
        float fraction = max > 0f ? Mathf.Clamp01(current / max) : 0f;
        if (snap || fraction >= bar.shown)
        {
            bar.shown = fraction;
        }
        else if (fraction < bar.target)
        {
            bar.holdUntil = Time.unscaledTime + trailDelay;
        }

        bar.target = fraction;
        SetAnchor(bar.fill, fraction);
        SetAnchor(bar.trail, bar.shown);

        // Rounded up (a sliver left never reads 0) but never past the maximum as shown: a maximum of 187.4 at full health
        // read "188 / 187".
        float shownMax = Mathf.Round(max);
        float whole = WholeOf(current, max);
        if (bar.value != null && (whole != bar.labelCurrent || shownMax != bar.labelMax))
        {
            bar.labelCurrent = whole;
            bar.labelMax = shownMax;
            bar.value.SetText("{0:0} / {1:0}", whole, shownMax);
        }
    }

    private void Update()
    {
        if (bound == null)
        {
            if (Player.Current != null)
            {
                Bind(Player.Current);
            }
            else if (group != null && group.alpha > 0f)
            {
                SetVisible(false);
            }
        }

        DrainTrail(health);
        DrainTrail(stamina);
        DrainTrail(focus);
        if (bound != null && bound.Needs != null)
        {
            float hungerWas = hunger.target, thirstWas = thirst.target;
            SetTarget(hunger, bound.Needs.Hunger.Current, bound.Needs.Hunger.Max, snap: true);
            SetTarget(thirst, bound.Needs.Thirst.Current, bound.Needs.Thirst.Max, snap: true);
            // Eaten or drunk: shown for a moment, so the meal is seen to count (they fall slowly all day, which says nothing).
            if (hunger.target > hungerWas + 0.01f || thirst.target > thirstWas + 0.01f)
            {
                needsFedAt = Time.unscaledTime;
            }
        }

        UpdateQuiet();
        UpdateDodgeGlow();
        UpdateWinded();
        UpdateRegain();
        if (staminaFrame != null && flashUntil >= 0f)
        {
            float t = Mathf.Clamp01((flashUntil - Time.unscaledTime) / flashDuration);
            staminaFrame.color = Color.Lerp(frameColor, exhaustedColor, t);
            if (t <= 0f)
            {
                flashUntil = -1f;
            }
        }
    }

    private void UpdateQuiet()
    {
        if (group != null && bound != null)
        {
            // Contextual and Minimal (HudRules): quiet is gone, not dim. At 40% the four full bars still read as on, and were a good
            // part of a screen cluttered with nothing happening (the HUD review of 2026-11-18).
            float quiet = HudRules.ShowsEverything ? QuietAlpha : 0f;
            group.alpha = Mathf.MoveTowards(group.alpha, IsQuiet ? quiet : 1f, QuietFadePerSecond * Time.unscaledDeltaTime);
        }

        UpdateNeedsRows();
    }

    // Hunger and thirst, labels and bars, when the vitals are up for something else: shown when one is getting low (below Needs
    // Shown Below), just after a meal or a drink, or always on a Full HUD or with Always Show Vitals.
    private const float NeedsShownBelow = 0.6f;
    private CanvasGroup[] needsRows;
    private float needsFedAt = float.NegativeInfinity;

    private void UpdateNeedsRows()
    {
        if (bound == null || bound.Needs == null)
        {
            return;
        }

        needsRows ??= Rows("Hunger Bar", "Hunger Label", "Thirst Bar", "Thirst Label");
        bool shown = HudRules.ShowsEverything || GameOptions.AlwaysShowVitals.On || hunger.target < NeedsShownBelow || thirst.target < NeedsShownBelow
            || Time.unscaledTime < needsFedAt + QuietAfterSeconds;
        foreach (CanvasGroup row in needsRows)
        {
            row.alpha = Mathf.MoveTowards(row.alpha, shown ? 1f : 0f, QuietFadePerSecond * Time.unscaledDeltaTime);
        }
    }

    // The prefab's parts by name, each given a CanvasGroup of its own to fade.
    private CanvasGroup[] Rows(params string[] names)
    {
        var rows = new System.Collections.Generic.List<CanvasGroup>();
        foreach (Transform part in GetComponentsInChildren<Transform>(true))
        {
            if (System.Array.IndexOf(names, part.name) >= 0)
            {
                rows.Add(part.TryGetComponent(out CanvasGroup existing) ? existing : part.gameObject.AddComponent<CanvasGroup>());
            }
        }

        return rows.ToArray();
    }

    // A refused action, a cooling dodge or a fight all count as something going on.
    private bool IsQuiet => !GameOptions.AlwaysShowVitals.On && !HudRules.ShowsEverything
        && Time.unscaledTime >= lastActiveAt + QuietAfterSeconds && flashUntil < 0f
        && health.target >= FullShare && stamina.target >= FullShare
        && (bound.Needs == null || (hunger.target >= NeedsInHandShare && thirst.target >= NeedsInHandShare))
        && (boundDodge == null || boundDodge.CooldownFraction <= 0f)
        && !MonsterAI.AnyHuntingPlayerSide();

    private void DrainTrail(Bar bar)
    {
        if (bar.shown <= bar.target || Time.unscaledTime < bar.holdUntil)
        {
            return;
        }

        bar.shown = Mathf.MoveTowards(bar.shown, bar.target, trailSpeed * Time.unscaledDeltaTime);
        SetAnchor(bar.trail, bar.shown);
    }

    private static void SetAnchor(RectTransform rect, float fraction)
    {
        if (rect != null)
        {
            rect.anchorMax = new Vector2(fraction, rect.anchorMax.y);
        }
    }

    private void SetVisible(bool visible)
    {
        if (group != null)
        {
            group.alpha = visible ? 1f : 0f;
        }
    }
}
