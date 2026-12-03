using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static CodeUI;

/// <summary>
/// The state of a ward breach while it runs: the wave, how many are left and how much the ward can still take. Type and a thin
/// line under the clock, as the rest of the HUD. And where the band is (WardBreachDirector.TryGetBandMark, 2026-12-03): a mark over its
/// gathering place or the wall it breaks with the distance, an arrow at the screen's edge when that is off screen, as a quest's way is
/// shown (QuestWaypointHud). Only reads WardBreachDirector. Made when a breach begins.
/// </summary>
public sealed class BreachHud : MonoBehaviour
{
    private const float Width = 340f;
    private const float FromTop = 138f;
    private const float WardInDanger = 0.3f;

    private CanvasGroup group;
    private TMP_Text title;
    private TMP_Text progress;
    private RectTransform bar;
    private RectTransform fill;
    private Image fillImage;
    // The band's mark: a diamond, the label and distance under it, an arrow at the edge when off screen.
    private const float EdgeMargin = 70f;
    private const float BottomMargin = 240f;
    private const float HideWithin = 6f;
    private RectTransform root;
    private RectTransform mark;
    private RectTransform markArrow;
    private TMP_Text markText;
    private Image markDiamond;
    private TMP_Text markArrowText;
    private Camera view;
    private (string label, int metres) markWritten = (null, -1);
    // The progress line as written (wave, waves, left, ward %, gathering, the breach point): written again only when one changes.
    private (int wave, int waves, int left, int ward, bool gathering, Damageable point) written = (-1, -1, -1, -1, false, null);

    public static BreachHud Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

    public static BreachHud Create()
    {
        if (Current != null)
        {
            return Current;
        }

        var root = new GameObject("Breach HUD");
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
        var hud = root.AddComponent<BreachHud>();
        hud.group = root.AddComponent<CanvasGroup>();
        hud.group.blocksRaycasts = false;
        hud.root = (RectTransform)root.transform;
        hud.Build(root.transform);
        hud.BuildMark(root.transform);
        return hud;
    }

    private void OnEnable() => Current = this;

    private void OnDisable()
    {
        if (Current == this)
        {
            Current = null;
        }
    }

    private void Build(Transform root)
    {
        UIStyle style = UIStyle.Current;
        RectTransform box = Box("Breach", root, new Vector2(0.5f, 1f), new Vector2(Width, 56f), new Vector2(0f, -FromTop));
        title = Label("Title", box, 0f, 0f, Width, 26f, 20f, style.Accent, TextAlignmentOptions.Center);
        style.OnWorld(title, true);
        bar = At("Ward", box, 0f, 30f, Width, 3f);
        bar.gameObject.AddComponent<Image>().color = style.Track;
        fill = Stretch("Fill", bar);
        fillImage = fill.gameObject.AddComponent<Image>();
        // Two lines: the count, and where the band is (gathering, or the wall it breaks).
        progress = Label("Progress", box, 0f, 35f, Width, 46f, 17f, style.Text, TextAlignmentOptions.Top);
        progress.richText = true;
        style.OnWorld(progress);
    }

    private void BuildMark(Transform parent)
    {
        Color danger = UIStyle.Current.Danger;
        mark = new GameObject("Band Mark", typeof(RectTransform)).GetComponent<RectTransform>();
        mark.SetParent(parent, false);
        mark.sizeDelta = new Vector2(30f, 30f);

        var diamond = new GameObject("Diamond", typeof(RectTransform)).GetComponent<RectTransform>();
        diamond.SetParent(mark, false);
        diamond.sizeDelta = new Vector2(16f, 16f);
        diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
        markDiamond = diamond.gameObject.AddComponent<Image>();
        markDiamond.raycastTarget = false;
        markDiamond.color = danger;

        markArrow = new GameObject("Arrow", typeof(RectTransform)).GetComponent<RectTransform>();
        markArrow.SetParent(mark, false);
        markArrow.sizeDelta = new Vector2(34f, 34f);
        markArrowText = markArrow.gameObject.AddComponent<TextMeshProUGUI>();
        markArrowText.text = ">";
        markArrowText.fontStyle = FontStyles.Bold;
        markArrowText.fontSize = 30f;
        markArrowText.alignment = TextAlignmentOptions.Center;
        markArrowText.raycastTarget = false;
        markArrowText.color = danger;

        var label = new GameObject("Label", typeof(RectTransform)).GetComponent<RectTransform>();
        label.SetParent(mark, false);
        label.sizeDelta = new Vector2(280f, 44f);
        label.anchoredPosition = new Vector2(0f, -34f);
        markText = label.gameObject.AddComponent<TextMeshProUGUI>();
        markText.fontSize = 18f;
        markText.alignment = TextAlignmentOptions.Center;
        markText.raycastTarget = false;
        markText.textWrappingMode = TextWrappingModes.NoWrap;
        markText.color = danger;
        UIStyle.Current.OnWorld(markText);
        mark.gameObject.SetActive(false);
    }

    // Over the band's place when it is on screen, pushed to the edge with an arrow when it isn't.
    private void ShowMark(WardBreachDirector breach, bool shown)
    {
        Player player = Player.Current;
        if (!shown || player == null || !breach.TryGetBandMark(out Vector3 at, out string label))
        {
            mark.gameObject.SetActive(false);
            return;
        }

        float distance = Vector3.Distance(player.transform.position, at);
        view = view != null && view.isActiveAndEnabled ? view : Camera.main;
        if (view == null || distance <= HideWithin)
        {
            mark.gameObject.SetActive(false);
            return;
        }

        mark.gameObject.SetActive(true);
        Vector3 screen = view.WorldToScreenPoint(at + Vector3.up * 3f);
        float scale = root.localScale.x > 0f ? root.localScale.x : 1f;
        Vector2 size = root.sizeDelta;
        var local = new Vector2(screen.x / scale - size.x * 0.5f, screen.y / scale - size.y * 0.5f);
        bool behind = screen.z < 0f;
        if (behind)
        {
            local = -local;
        }

        // Kept off the HUD's corners: the bars bottom left and the minimap bottom right sit higher than the edge (it lay on the minimap).
        var half = new Vector2(size.x * 0.5f - EdgeMargin, local.y < 0f ? size.y * 0.5f - BottomMargin : size.y * 0.5f - EdgeMargin);
        bool onScreen = !behind && Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y;
        if (!onScreen)
        {
            float push = Mathf.Min(half.x / Mathf.Max(0.001f, Mathf.Abs(local.x)), half.y / Mathf.Max(0.001f, Mathf.Abs(local.y)));
            local *= push;
        }

        mark.anchoredPosition = local;
        markArrow.gameObject.SetActive(!onScreen);
        markArrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg);
        markArrow.anchoredPosition = local.normalized * 26f;
        int metres = Mathf.RoundToInt(distance);
        if (label != markWritten.label || metres != markWritten.metres)
        {
            markWritten = (label, metres);
            markText.text = $"{label}\n{metres} m";
        }
    }

    private void LateUpdate()
    {
        WardBreachDirector breach = WardBreachDirector.Current;
        bool running = breach != null && breach.IsActive;
        bool windows = UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen;
        bool shown = running && !windows && !GamePause.HidesHud;
        group.alpha = shown ? 1f : 0f;
        if (!running)
        {
            mark.gameObject.SetActive(false);
            return;
        }

        ShowMark(breach, shown);

        UIStyle style = UIStyle.Current;
        title.text = breach.Definition.DisplayName;
        int left = breach.AttackersLeft;
        int wardShare = breach.WardAtRisk ? Mathf.CeilToInt(breach.WardHealth * 100f) : -1;
        // Where the band is: gathering on one side, or breaking one place in the walls (WardBreachDirector.Band).
        bool gathering = breach.IsGathering;
        Damageable point = breach.BreachPoint;
        var now = (breach.Wave, breach.WaveCount, left, wardShare, gathering, point);
        if (now != written)
        {
            written = now;
            string ward = wardShare >= 0 ? $"  ·  Ward {wardShare}%" : "";
            string front = breach.Front;
            string where = gathering && front != null ? $"\n<color={style.WarningHex}>Gathering to the {front}</color>"
                : point != null && point.TryGetComponent(out BuildingObject piece) && piece.Definition != null
                    ? $"\n<color={style.WarningHex}>Breaking the {piece.Definition.DisplayName.ToLowerInvariant()}{(front != null ? $" to the {front}" : "")}</color>"
                    : "";
            progress.text = $"Wave {breach.Wave} of {breach.WaveCount}  ·  {left} left{ward}{where}";
        }
        bar.gameObject.SetActive(breach.WardAtRisk);
        KitBar.Drive(fill, breach.WardHealth);
        fillImage.color = breach.WardHealth <= WardInDanger ? style.Danger : style.Accent;
    }
}
