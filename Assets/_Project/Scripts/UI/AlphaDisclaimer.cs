using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static CodeUI;

/// <summary>
/// The early alpha notice (the user, 2026-11-28: "a black screen with a big disclaimer that this is a very early alpha test and saves can
/// and will break, how to report through the Discord, a typical early access text; they press a button to go on to the main menu"). Over
/// the start menu, once each time the game is started, on black, made in code. Continue (selected first on a pad) takes it away; the
/// Discord button shows only when MainMenuView has the invite link.
/// </summary>
public sealed class AlphaDisclaimer : MonoBehaviour
{
    private const float Width = 1180f;
    private static bool seen;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => seen = false;

    private static readonly string[] Paragraphs =
    {
        "<b>This is a very early alpha.</b> Safe Haven is in active development, and what you are about to play is far from finished. " +
        "Expect bugs, crashes, missing features, placeholder art and sound, and balance that changes from one build to the next.",

        "<b>Your saves can and will break.</b> An update may change, damage or wipe saved games without warning. Don't get too attached " +
        "to a character or a Haven yet, and don't expect your progress to carry over to later builds or the finished game.",

        "<b>Tell us what you find.</b> Press <b>F8</b> in the game to send a report with your logs, or post in the playtest Discord. " +
        "Say what you did, what you expected and what happened instead; a screenshot or a short clip helps a lot. Ideas, likes and " +
        "dislikes are just as welcome as bugs.",

        "<b>Performance is not tuned yet.</b> If the game runs slowly, lower the settings under Options. Your feedback on how it runs " +
        "on your machine helps too.",

        "<b>This is a closed playtest.</b> Please don't share the build, or post screenshots and videos outside the playtest group, " +
        "without asking first.",
    };

    /// <summary>Shows the notice over the start menu, the first time it opens since the game started.</summary>
    public static void ShowOnce(string discordInvite)
    {
        if (seen)
        {
            return;
        }

        seen = true;
        var root = new GameObject("Alpha Disclaimer");
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Over the menu and its windows.
        canvas.sortingOrder = 900;
        UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
        root.AddComponent<GraphicRaycaster>();
        root.AddComponent<AlphaDisclaimer>().Build(discordInvite);
    }

    private void Build(string discordInvite)
    {
        UIStyle style = UIStyle.Current;
        RectTransform back = Stretch("Black", transform);
        back.gameObject.AddComponent<Image>().color = Color.black;

        RectTransform column = Box("Column", back, new Vector2(0.5f, 0.5f), new Vector2(Width, 900f), Vector2.zero);
        TMP_Text kicker = Label("Kicker", column, 0f, 0f, Width, 30f, 22f, style.Accent, TextAlignmentOptions.Center);
        kicker.text = "SAFE HAVEN  ·  PLAYTEST";
        kicker.characterSpacing = 12f;
        TMP_Text title = Label("Title", column, 0f, 34f, Width, 110f, 88f, style.Warning, TextAlignmentOptions.Center);
        style.Title(title);
        title.color = style.Warning;
        title.enableAutoSizing = false;
        title.fontSize = 88f;
        title.textWrappingMode = TextWrappingModes.NoWrap;
        title.overflowMode = TextOverflowModes.Overflow;
        title.text = "Early Alpha: Please Read";
        TMP_Text thanks = Label("Thanks", column, 0f, 150f, Width, 40f, 28f, style.Text, TextAlignmentOptions.Center);
        thanks.text = "Thank you for playing, and for helping us build this game.";

        float y = 216f;
        foreach (string words in Paragraphs)
        {
            TMP_Text paragraph = Paragraph("Paragraph", column, 0f, y, Width, 100f, 26f, style.Text);
            paragraph.richText = true;
            paragraph.text = words;
            float height = Mathf.Ceil(paragraph.GetPreferredValues(words, Width, 0f).y);
            paragraph.rectTransform.sizeDelta = new Vector2(Width, height);
            y += height + 22f;
        }

        TMP_Text build = Label("Build", column, 0f, y + 2f, Width, 28f, 19f, style.Muted, TextAlignmentOptions.Center);
        build.text = $"Build {Application.version}  ·  Everything you see may change.";

        const float buttonWidth = 440f;
        bool discord = !string.IsNullOrWhiteSpace(discordInvite);
        float buttonsWidth = discord ? buttonWidth * 2f + 24f : buttonWidth;
        float x = (Width - buttonsWidth) * 0.5f;
        TMP_Text continueLabel = AddButton("Continue", column, x, y + 48f, buttonWidth, UIRole.Kind.PrimaryButton, Continue, out Button continueButton);
        continueLabel.text = "I understand, continue";
        continueLabel.fontSize = 24f;
        if (discord)
        {
            string link = discordInvite.Trim();
            AddButton("Discord", column, x + buttonWidth + 24f, y + 48f, buttonWidth, UIRole.Kind.Button, () => Application.OpenURL(link), out _).text = "Join the playtest Discord";
        }

        column.sizeDelta = new Vector2(Width, y + 116f);
        this.column = column;

        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(continueButton.gameObject);
        }
    }

    private RectTransform column;

    // Fitted to the screen as it is (the UI scale option makes the canvas smaller than 1080 tall): read after layout, every frame, cheap.
    private void LateUpdate()
    {
        Rect screen = ((RectTransform)transform).rect;
        if (column != null && screen.height > 0f)
        {
            column.localScale = Vector3.one * Mathf.Min(1f, (screen.height - 60f) / column.sizeDelta.y, (screen.width - 60f) / Width);
        }
    }

    private void Continue()
    {
        UIMotion.Sound(AudioManager.Sounds != null ? AudioManager.Sounds.Click : null);
        Destroy(gameObject);
    }
}
