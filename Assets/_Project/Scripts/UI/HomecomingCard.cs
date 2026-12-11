using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// "While you were away" (Homecoming): a Hearthline kit card on the left of the screen, under the Haven's banner, that fades in a
/// moment after coming home from a raid, holds while it is read (longer for more lines) and fades away by itself; it takes no input,
/// so it never stands between the player and the game. Made the first time it is needed; one per game.
/// <para>Its time runs only while it can be seen (SeenClock; coop-v1, 2026-12-10): hidden behind a window, a conversation, the pause,
/// a cinematic, the world map or the loading screen, it waits with the rest of its hold, so going straight to the chests no longer
/// loses it. Another scene (a raid, the menu, another journey) ends it: its news is never shown late.</para>
/// </summary>
public sealed class HomecomingCard : MonoBehaviour
{
    private const float Width = 460f;
    private const float Delay = 2f;
    private const float Fade = 0.4f;

    private static HomecomingCard current;
    private readonly SeenClock clock = new SeenClock(Delay, Fade);
    private RectTransform card;
    private CanvasGroup group;
    private TMP_Text heading;
    private TMP_Text body;
    // The scene the card was filled in: a new one, even the same Haven loaded again, is another place.
    private Scene shownIn;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;

    /// <summary>Shows the lines, after the moment of arriving.</summary>
    public static void Show(List<string> lines)
    {
        if (lines == null || lines.Count == 0)
        {
            return;
        }

        if (current == null)
        {
            var root = new GameObject("Homecoming Card");
            DontDestroyOnLoad(root);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 205;
            UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
            current = root.AddComponent<HomecomingCard>();
            current.Build(root.transform);
        }

        current.Fill(lines);
    }

    private void Build(Transform root)
    {
        UIStyle style = UIStyle.Current;
        card = CodeUI.Box("Card", root, new Vector2(0f, 0.5f), new Vector2(Width, 200f), new Vector2(40f + Width * 0.5f, 120f));
        HearthKit.Sliced(card.gameObject.AddComponent<Image>(), style.Card, 1.3f).color = style.Panel;
        card.GetComponent<Image>().raycastTarget = false;
        HearthKit.Rim(card, 0.85f, 1.3f);
        group = card.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;
        heading = CodeUI.Label("Heading", card, 22f, 14f, Width - 44f, 28f, 20f, style.Accent);
        style.Title(heading);
        heading.text = "While you were away";
        body = CodeUI.Label("Lines", card, 22f, 48f, Width - 44f, 140f, 16f, style.Text);
        body.textWrappingMode = TextWrappingModes.Normal;
        body.raycastTarget = false;
    }

    private void Fill(List<string> lines)
    {
        UIStyle style = UIStyle.Current;
        var text = new System.Text.StringBuilder();
        foreach (string line in lines)
        {
            text.Append(text.Length > 0 ? "\n" : "").Append($"<color={style.AccentHex}>·</color> ").Append(line);
        }

        body.text = text.ToString();
        float height = Mathf.Max(22f, body.GetPreferredValues(body.text, Width - 44f, 0f).y);
        body.rectTransform.sizeDelta = new Vector2(Width - 44f, height);
        card.sizeDelta = new Vector2(Width, 52f + height + 20f);
        Begin(lines.Count, SceneManager.GetActiveScene());
    }

    /// <summary>Seconds the card holds on screen for this many lines (from the start of its fade in to the start of its fade out).</summary>
    internal static float HoldFor(int lines) => Mathf.Clamp(4f + lines * 1.6f, 6f, 16f);

    /// <summary>True while something on screen covers the card or holds the eye: a window (a station, the stash, the Escape menu, the
    /// oath card), a conversation or spoken line, the pause, a cinematic, the world map or the loading screen.</summary>
    internal static bool Covered =>
        (UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen) || DialogueBox.IsSpeaking || GamePause.IsPaused
        || CinematicScreen.IsPlaying || InGameCinematic.IsPlaying || WorldMapHud.IsOpen || SceneTransition.IsBusy;

    // Out of sight: covered, or no player here yet, or on a raid.
    private static bool Hidden => Covered || Player.Current == null || RaidDirector.Current != null;

    /// <summary>How opaque the card is now (0 hidden or done).</summary>
    internal float Alpha => clock.Alpha;

    /// <summary>True once its whole hold has been seen, or it was ended by another scene.</summary>
    internal bool IsOver => clock.IsOver;

    /// <summary>Starts the card's time for <paramref name="lines"/> lines, shown in the scene <paramref name="scene"/>.</summary>
    internal void Begin(int lines, Scene scene)
    {
        clock.Start(HoldFor(lines));
        shownIn = scene;
        enabled = true;
    }

    /// <summary>One frame of the card: <paramref name="seconds"/> pass, counted only while it isn't <paramref name="hidden"/>; in
    /// another scene than its own (<paramref name="scene"/>) it ends.</summary>
    internal void Step(float seconds, bool hidden, Scene scene)
    {
        if (scene != shownIn)
        {
            clock.End();
        }

        float alpha = clock.Tick(seconds, hidden);
        if (group != null)
        {
            group.alpha = alpha;
        }

        // Nothing to show until the next homecoming fills it (Begin wakes it).
        if (clock.IsOver)
        {
            enabled = false;
        }
    }

    private void Update() => Step(Time.unscaledDeltaTime, Hidden, SceneManager.GetActiveScene());
}
