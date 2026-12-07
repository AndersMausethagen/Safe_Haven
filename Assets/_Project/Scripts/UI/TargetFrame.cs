using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The enemy in focus, as a slim card under the clock (UI gap F2, the UI review of 2026-12-07; WoW's target frame, D4's enemy bar): its
/// picture, its name (in its elite colour) and tier, its health with its poise strip under it, an elite's affixes by name in their
/// colours, what is on it (a bleed, a burn), and, once the journal knows the creature, one line of how to live through it. The aim picks
/// the target (PlayerFocusTarget, or the bow's PlayerArchery.Target); a boss keeps its own bar (BossBar). It fades a moment after the
/// fight; off on a Minimal HUD, and unless the Enemy Card option is on (off by default: the user, 2026-12-07). Only reads.
/// <para>Where it belongs: on the player (PlayerInputHandler), beside the station bars; it makes its own canvas over the world.</para>
/// </summary>
public sealed class TargetFrame : MonoBehaviour
{
    private const float Width = 380f;
    private const float Portrait = 46f;
    private const float FromTop = 150f;
    private const float LingerSeconds = 2f;
    private const float FadePerSecond = 5f;

    private GameObject root;
    private CanvasGroup group;
    private Image picture;
    private TMP_Text initial;
    private TMP_Text nameLabel;
    private TMP_Text lineLabel;
    private TMP_Text adviceLabel;
    private RectTransform healthFill;
    private Image healthImage;
    private RectTransform poiseTrack;
    private RectTransform poiseFill;
    private PlayerFocusTarget focus;
    private PlayerArchery archery;
    private Damageable shown;
    private float lastSeen = float.NegativeInfinity;
    // The shown target's parts, fetched when the target changes, not every frame.
    private Damageable partsOf;
    private MonsterAI monster;
    private EliteCreature elite;
    private StatusEffects statuses;
    // What the words were written from: written again when one of these changes.
    private Damageable writtenFor;
    private int writtenStatuses = -1;
    private string writtenTitle;
    private int writtenKnowledge = -1;

    /// <summary>The one on the player, made the first time.</summary>
    public static TargetFrame For(GameObject player) =>
        player.TryGetComponent(out TargetFrame frame) ? frame : player.AddComponent<TargetFrame>();

    private void Awake()
    {
        focus = GetComponent<PlayerFocusTarget>();
        archery = GetComponent<PlayerArchery>();
        Build();
    }

    private void OnDestroy()
    {
        if (root != null)
        {
            Destroy(root);
        }
    }

    private void Build()
    {
        UIStyle style = UIStyle.Current;
        root = new GameObject("Target Frame", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 4; // with the HUD
        UIRoot.ConfigureScaler(root.GetComponent<CanvasScaler>());
        group = root.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;

        RectTransform card = HearthKit.Card(root.transform, "Card", 0f, 0f, Width, 78f, 0.45f, HearthKit.Faded(style.Panel, 0.9f), 2.2f);
        card.anchorMin = card.anchorMax = new Vector2(0.5f, 1f);
        card.pivot = new Vector2(0.5f, 1f);
        card.anchoredPosition = new Vector2(0f, -FromTop);

        RectTransform frame = HearthKit.Card(card, "Portrait", 8f, 8f, Portrait, Portrait, 0.5f);
        picture = CodeUI.At("Picture", frame, 3f, 3f, Portrait - 6f, Portrait - 6f).gameObject.AddComponent<Image>();
        picture.preserveAspect = true;
        picture.raycastTarget = false;
        initial = CodeUI.Label("Initial", frame, 0f, 0f, Portrait, Portrait, 24f, style.Accent, TextAlignmentOptions.Center);

        float x = Portrait + 18f;
        float wide = Width - x - 10f;
        nameLabel = CodeUI.Label("Name", card, x, 6f, wide, 22f, 17f, style.Text);
        nameLabel.richText = true;
        nameLabel.textWrappingMode = TextWrappingModes.NoWrap;
        nameLabel.overflowMode = TextOverflowModes.Ellipsis;
        healthFill = KitBar.Make(card, x, 30f, wide, 8f, out healthImage);
        poiseTrack = CodeUI.At("Poise", card, x, 40f, wide, 3f);
        poiseTrack.gameObject.AddComponent<Image>().color = style.Track;
        poiseFill = CodeUI.Stretch("Fill", poiseTrack);
        poiseFill.gameObject.AddComponent<Image>().color = new Color(0.96f, 0.68f, 0.22f, 0.95f);
        lineLabel = CodeUI.Label("Line", card, x, 46f, wide, 16f, 13f, style.Muted);
        lineLabel.richText = true;
        lineLabel.textWrappingMode = TextWrappingModes.NoWrap;
        lineLabel.overflowMode = TextOverflowModes.Ellipsis;
        adviceLabel = CodeUI.Label("Advice", card, x, 61f, wide, 16f, 13f, style.Accent);
        adviceLabel.textWrappingMode = TextWrappingModes.NoWrap;
        adviceLabel.overflowMode = TextOverflowModes.Ellipsis;
    }

    private Damageable Current()
    {
        Damageable aimed = archery != null && archery.Target != null ? archery.Target : focus != null ? focus.Target : null;
        if (aimed == null || !aimed.IsAlive || !aimed.TryGetComponent(out MonsterAI _) || aimed.GetComponent<BossEncounter>() != null)
        {
            return null;
        }

        return aimed;
    }

    private void LateUpdate()
    {
        Damageable now = !GameOptions.EnemyCard.On || HudRules.IsMinimal || HudGivesWay.Covered ? null : Current();
        if (now != null)
        {
            shown = now;
            lastSeen = Time.unscaledTime;
        }

        // Gone at once when a window opens, the HUD goes Minimal or the game pauses; the linger is for a fight's turns only.
        bool up = shown != null && shown.IsAlive && Time.unscaledTime - lastSeen < LingerSeconds
                  && GameOptions.EnemyCard.On && !HudRules.IsMinimal && !HudGivesWay.Covered && !GamePause.HidesHud;
        group.alpha = Mathf.MoveTowards(group.alpha, up ? 1f : 0f, FadePerSecond * Time.unscaledDeltaTime);
        if (group.alpha <= 0f || shown == null)
        {
            return;
        }

        Fill(shown);
    }

    private void Fill(Damageable target)
    {
        UIStyle style = UIStyle.Current;
        if (partsOf != target)
        {
            partsOf = target;
            monster = target.GetComponent<MonsterAI>();
            elite = target.GetComponent<EliteCreature>();
            statuses = target.GetComponent<StatusEffects>();
        }

        MonsterDefinition definition = monster != null ? monster.Definition : null;
        KitBar.Set(healthFill, healthImage, target.HealthFraction, style.Danger, true);
        PoiseMeter poise = monster != null ? monster.Poise : null;
        poiseTrack.gameObject.SetActive(poise != null && GameOptions.PoiseBars.On);
        if (poise != null)
        {
            poiseFill.anchorMax = new Vector2(Mathf.Clamp01(poise.Fraction), 1f);
            poiseFill.offsetMax = Vector2.zero;
        }

        // The words change rarely: written when what they say changes (a status's own name and colour come with it, so a hash of the
        // statuses on it, not their count, which stays the same when one ends as another starts).
        int statusKey = statuses != null ? StatusKey(statuses) : -1;
        string title = elite != null ? elite.Title : null;
        int knowledge = definition != null && GameSession.Progress != null ? JournalContent.KnowledgeOf(definition, GameSession.Progress) : -1;
        if (target == writtenFor && statusKey == writtenStatuses && title == writtenTitle && knowledge == writtenKnowledge)
        {
            return;
        }

        writtenFor = target;
        writtenStatuses = statusKey;
        writtenTitle = title;
        writtenKnowledge = knowledge;
        string name = elite != null && !string.IsNullOrEmpty(elite.Title) ? elite.Title : definition != null ? definition.DisplayName : target.name;
        Color nameColour = elite != null && elite.Affixes.Count > 0 ? elite.Affixes[0].Colour : style.Text;
        nameLabel.text = $"<color=#{ColorUtility.ToHtmlStringRGB(nameColour)}>{name}</color>";
        Sprite face = definition != null ? definition.Portrait : null;
        picture.sprite = face;
        picture.enabled = face != null;
        initial.text = face == null && name.Length > 0 ? name.Substring(0, 1) : "";

        var line = new StringBuilder();
        if (elite != null)
        {
            foreach (EliteAffixDefinition affix in elite.Affixes)
            {
                line.Append(line.Length > 0 ? "  " : "").Append($"<color=#{ColorUtility.ToHtmlStringRGB(affix.Colour)}>{affix.DisplayName}</color>");
            }
        }

        if (statuses != null)
        {
            foreach (StatusEffects.Active status in statuses.Current)
            {
                if (status.Definition != null)
                {
                    line.Append(line.Length > 0 ? "  ·  " : "").Append($"<color={style.WarningHex}>{status.Definition.DisplayName}</color>");
                }
            }
        }

        lineLabel.text = line.ToString();
        adviceLabel.text = Advice(definition);
    }

    private static int StatusKey(StatusEffects on)
    {
        int key = 17;
        foreach (StatusEffects.Active status in on.Current)
        {
            key = key * 31 + (status.Definition != null ? status.Definition.GetHashCode() : 0);
        }

        return key;
    }

    // What the journal can say of fighting it, once it knows (JournalContent.KnowledgeOf: enough have fallen, or it has killed the player):
    // its first sentence, short enough for the card; the journal keeps the rest.
    private static string Advice(MonsterDefinition creature)
    {
        if (creature == null || GameSession.Progress == null || JournalContent.KnowledgeOf(creature, GameSession.Progress) < 2
            || string.IsNullOrWhiteSpace(creature.JournalAdvice))
        {
            return "";
        }

        string advice = creature.JournalAdvice.Trim();
        int stop = advice.IndexOf(". ", System.StringComparison.Ordinal);
        return stop > 0 ? advice.Substring(0, stop + 1) : advice;
    }
}
