using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static CodeUI;

/// <summary>
/// The state of a ward breach while it runs: the wave, how many are left and how much the ward can still take. Type and a thin
/// line under the clock, as the rest of the HUD. Only reads WardBreachDirector. Made when a breach begins.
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
        hud.Build(root.transform);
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

    private void LateUpdate()
    {
        WardBreachDirector breach = WardBreachDirector.Current;
        bool running = breach != null && breach.IsActive;
        bool windows = UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen;
        group.alpha = running && !windows && !GamePause.HidesHud ? 1f : 0f;
        if (!running)
        {
            return;
        }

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
