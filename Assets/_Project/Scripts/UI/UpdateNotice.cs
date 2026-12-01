using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static CodeUI;

/// <summary>
/// "A newer version is out" on the start menu (the user, 2026-12-01: a friend started an old build from the itch app and nothing told
/// him). A card at the top right of the menu, under the early alpha notice, when BuildUpdate finds this build behind the newest on itch:
/// which version they have and which is out, a button to the download page, and Later (until the game is started again). Made in code;
/// it goes with the menu's scene.
/// </summary>
public sealed class UpdateNotice : MonoBehaviour
{
    private const float Width = 760f;
    private const float Height = 192f;
    private static bool putAside;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => putAside = false;

    /// <summary>Asks whether this build is the newest (once a game start) and shows the card over <paramref name="menu"/> when it isn't.</summary>
    public static void ShowWhenBehind(MonoBehaviour menu)
    {
        BuildUpdate.Ask(() =>
        {
            string newest = BuildUpdate.NewerThanMine;
            // The answer can come after the menu is gone (a game started meanwhile): shown on the next menu then.
            if (menu == null || newest == null || putAside || FindAnyObjectByType<UpdateNotice>() != null)
            {
                return;
            }

            var root = new GameObject("Update Notice");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Over the menu and its windows, under the early alpha notice (900): seen as that is put away.
            canvas.sortingOrder = 850;
            UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<UpdateNotice>().Build(BuildUpdate.Mine(), newest);
        });
    }

    private void Build(BuildUpdate.Stamp mine, string newest)
    {
        UIStyle style = UIStyle.Current;
        RectTransform screen = Stretch("Screen", transform);
        RectTransform card = HearthKit.Card(screen, "Card", 0f, 0f, Width, Height, 0.8f, style.Panel);
        // Top right, clear of the game's title and the menu down the left.
        card.anchorMin = card.anchorMax = new Vector2(1f, 1f);
        card.pivot = new Vector2(1f, 1f);
        card.anchoredPosition = new Vector2(-40f, -28f);
        HearthKit.Icon(card, "Horn", 26f, 26f, 56f, style.Warning);

        const float left = 104f;
        TMP_Text title = Label("Title", card, left, 16f, Width - left - 24f, 40f, 30f, style.Warning);
        style.Title(title);
        title.color = style.Warning;
        title.text = "A newer version is out";
        TMP_Text line = Label("Versions", card, left, 58f, Width - left - 24f, 28f, 20f, style.Text);
        line.richText = true;
        line.text = $"You have <color={style.MutedHex}>{mine?.Version}</color>   Newest: <b>{newest}</b>";
        TMP_Text hint = Label("How", card, left, 88f, Width - left - 24f, 26f, 18f, style.Muted);
        hint.text = "Close the game and update it in the itch app, or download it again.";

        bool page = mine != null && !string.IsNullOrEmpty(mine.Page);
        const float buttonWidth = 260f;
        if (page)
        {
            string link = mine.Page;
            AddButton("Get It", card, left, 126f, buttonWidth, UIRole.Kind.PrimaryButton, () => Application.OpenURL(link), out _).text = "Open the download page";
        }

        AddButton("Later", card, page ? left + buttonWidth + 16f : left, 126f, 160f, UIRole.Kind.Button, Later, out _).text = "Later";
    }

    private void Later()
    {
        UIMotion.Sound(AudioManager.Sounds != null ? AudioManager.Sounds.Click : null);
        putAside = true;
        Destroy(gameObject);
    }
}
