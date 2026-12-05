using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The player's animals at a glance (Docs/TamingResearch_2026-12-05.md: a small HUD chip), kept small as the horse's is: one short line
/// each, right of the screen beside the minimap. The raven: ready, out, or resting with its seconds. The hound: its health while hurt,
/// "down" while it lies hurt, otherwise nothing. Hidden behind windows and when there is nothing to say. Built in code, made by itself.
/// </summary>
public sealed class BeastHud : MonoBehaviour
{
    private const float Gap = 18f;
    private const float MinimapMargin = 26f;
    private const float RefreshEvery = 0.25f;
    private const float BottomHints = 34f;

    private static BeastHud current;
    private CanvasGroup group;
    private TMP_Text text;
    private float nextRefresh;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Make()
    {
        if (current != null)
        {
            return;
        }

        var root = new GameObject("Beast HUD");
        DontDestroyOnLoad(root);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 71;
        UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
        current = root.AddComponent<BeastHud>();
        current.group = root.AddComponent<CanvasGroup>();
        current.group.blocksRaycasts = false;
        current.group.alpha = 0f;
        current.Build(root.transform);
    }

    private void OnDestroy()
    {
        if (current == this)
        {
            current = null;
        }
    }

    private void Build(Transform root)
    {
        UIStyle style = UIStyle.Current;
        float size = MinimapSettings.Current != null ? MinimapSettings.Current.Size : 190f;
        RectTransform box = CodeUI.Box("Lines", root, new Vector2(1f, 0f), new Vector2(260f, 60f), Vector2.zero);
        box.pivot = new Vector2(1f, 0f);
        // Left of the minimap and up off the bottom line, where the key hints ("Skills (N)") sit.
        box.anchoredPosition = new Vector2(-(MinimapMargin + size + Gap), MinimapMargin + BottomHints);
        text = CodeUI.Label("Text", box, 0f, 0f, 260f, 60f, 16f, style.Text, TextAlignmentOptions.BottomRight);
        text.font = style.BodyFont;
        text.richText = true;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextRefresh)
        {
            return;
        }

        nextRefresh = Time.unscaledTime + RefreshEvery;
        bool hidden = Player.Current == null || GamePause.HidesHud || (UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen)
                      || WorldMapHud.IsOpen;
        string said = hidden ? "" : Lines();
        text.text = said;
        group.alpha = string.IsNullOrEmpty(said) ? 0f : 1f;
    }

    private static string Lines()
    {
        UIStyle style = UIStyle.Current;
        string lines = "";
        RavenRecord raven = GameSession.Progress.Beasts.raven;
        if (raven.tamed && (Place.OnRaid || Place.InAHaven))
        {
            string state = PlayerRaven.IsOut ? "out" : PlayerRaven.RestingSeconds > 0f ? $"rests {Mathf.CeilToInt(PlayerRaven.RestingSeconds)}s" : "ready";
            string colour = ColorUtility.ToHtmlStringRGB(state == "ready" ? style.Good : style.Muted);
            lines += $"{raven.name} <color=#{colour}>{state}</color>";
        }

        Hound hound = PlayerHound.Body;
        if (hound != null && !hound.IsPup)
        {
            float share = hound.Health.HealthFraction;
            string say = hound.IsDown ? $"<color=#{ColorUtility.ToHtmlStringRGB(style.Danger)}>down</color>"
                : share < 0.999f ? $"<color=#{ColorUtility.ToHtmlStringRGB(share < 0.35f ? style.Danger : style.Warning)}>{Mathf.RoundToInt(share * 100f)}%</color>"
                : "";
            if (!string.IsNullOrEmpty(say))
            {
                lines += (lines.Length > 0 ? "\n" : "") + $"{hound.Name} {say}";
            }
        }

        return lines;
    }
}
