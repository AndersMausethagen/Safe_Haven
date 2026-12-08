using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Swearing a Haven rank's oath (HavenOaths; Docs/HavenOaths_2026-12-08.md): the rank's question as the title, the leader's word on how the
/// Haven stands (HavenAppraisal: what it is good at, what it lacks; the portal's voice before Sigrid is home), and the two oaths side by
/// side, each its painting, its name, one line of what it is and a few rows of what it lets the player do, with a button to swear it.
/// Sworn for good, and the other is gone. Closing it puts the choice off: the portal and the Haven window's What next keep it waiting.
/// Opened once by itself when a rank with oaths is reached (HavenProgress, when nothing else is on screen), and from the portal.
/// Built in code the first time it opens, as BuildingUpgradeWindow.
/// </summary>
public sealed class HavenOathWindow : MonoBehaviour
{
    private const float Width = 1180f;
    private const float Height = 850f;
    private const float Margin = 44f;
    private const float WordTop = 128f;
    private const float CardsTop = 246f;
    private const float Gap = 36f;
    private const float CardWidth = (Width - Margin * 2f - Gap) * 0.5f;
    private const float PaintingHeight = 230f;
    private const float RowHeight = 34f;

    private static HavenOathWindow current;

    private sealed class Side
    {
        public KitPictureCard Card;
        public TMP_Text Pitch;
        public readonly List<Image> Icons = new List<Image>();
        public readonly List<TMP_Text> Rows = new List<TMP_Text>();
        public KitButton Swear;
    }

    private UIWindow window;
    private RectTransform panel;
    private TMP_Text kicker;
    private TMP_Text question;
    private Image speakerPicture;
    private TMP_Text speakerName;
    private TMP_Text word;
    private TMP_Text footer;
    private readonly Side[] sides = new Side[2];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;

    /// <summary>True while it is open.</summary>
    public static bool IsOpen => current != null && current.window != null && current.window.IsOpen;

    /// <summary>Opens it on the oath waiting, if one is.</summary>
    public static void Show()
    {
        if (HavenOaths.Waiting(GameSession.Here, HavenSettings.Current) < 0)
        {
            return;
        }

        if (current == null)
        {
            var root = new GameObject("Haven Oath Window");
            root.SetActive(false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 205;
            UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
            root.AddComponent<GraphicRaycaster>();
            current = root.AddComponent<HavenOathWindow>();
            current.Build(root.transform);
            root.SetActive(true);
        }

        current.window.Open();
        HearthKit.FitToScreen(current.panel, (RectTransform)current.transform, Width, Height);
        current.Refresh();
    }

    private void Build(Transform root)
    {
        UIStyle style = UIStyle.Current;
        panel = HearthKit.Window(root, Width, Height, () => window.Close(), out RectTransform content);
        // Clear of the window's corner ornaments.
        kicker = CodeUI.Label("Kicker", panel, Margin + 64f, 40f, Width - Margin * 2f - 160f, 26f, 18f, style.Accent);
        question = HearthKit.DisplayName(panel, Margin + 40f, 64f, Width - Margin * 2f - 120f, 46f);

        RectTransform frame = HearthKit.Card(panel, "Speaker Frame", Margin, WordTop, 92f, 92f, 0.7f, style.Inset, 1.6f);
        speakerPicture = CodeUI.At("Speaker", frame, 6f, 6f, 80f, 80f).gameObject.AddComponent<Image>();
        speakerPicture.preserveAspect = true;
        speakerPicture.raycastTarget = false;
        speakerName = CodeUI.Label("Speaker Name", panel, Margin + 110f, WordTop + 2f, 600f, 26f, 19f, style.Accent);
        word = CodeUI.Paragraph("Word", panel, Margin + 110f, WordTop + 30f, Width - Margin * 2f - 110f, 66f, 18f, style.Text);
        word.fontStyle = FontStyles.Italic;
        HearthKit.Rule(panel, Margin, CardsTop - 18f, Width - Margin * 2f);

        for (int i = 0; i < 2; i++)
        {
            float x = Margin + i * (CardWidth + Gap);
            // A square picture over its column (a building's icon is square), its name under it.
            float pictureWidth = PaintingHeight * 1.3f;
            var side = new Side
            {
                Card = new KitPictureCard(panel, $"Oath {i}", pictureWidth, PaintingHeight, 1, 26f, null, null),
            };
            side.Card.Place(x + (CardWidth - pictureWidth) * 0.5f, CardsTop);
            float y = CardsTop + side.Card.Height + 8f;
            side.Pitch = CodeUI.Paragraph("Pitch", panel, x + 4f, y, CardWidth - 8f, 48f, 17f, style.Muted);
            y += 54f;
            for (int row = 0; row < 3; row++)
            {
                side.Icons.Add(HearthKit.Icon(panel, "Flag", x + 4f, y + row * RowHeight, 26f, style.Accent));
                side.Rows.Add(CodeUI.Label($"Does {row}", panel, x + 40f, y + row * RowHeight, CardWidth - 44f, 28f, 17f, style.Text));
            }

            side.Swear = new KitButton(panel, x, Height - 150f, CardWidth, 62f, Swear, KitButtonShape.Row);
            sides[i] = side;
        }

        footer = CodeUI.Label("Footer", panel, Margin, Height - 74f, Width - Margin * 2f, 26f, 16f, style.Muted, TextAlignmentOptions.Center);
        window = root.gameObject.AddComponent<UIWindow>();
        window.Configure(UIWindowId.HavenOath, content.gameObject);
        window.OpenChanged += open => PlayerHold.Set(this, open);
    }

    private void Refresh()
    {
        HavenSettings settings = HavenSettings.Current;
        int rank = HavenOaths.Waiting(GameSession.Here, settings);
        if (rank < 0)
        {
            window.Close();
            return;
        }

        HavenSettings.Rank reached = settings.Ranks[rank];
        kicker.text = $"{reached.name.ToUpperInvariant()}  ·  AN OATH TO SWEAR";
        question.text = string.IsNullOrWhiteSpace(reached.oathQuestion) ? "Which way will the Haven go?" : reached.oathQuestion;

        // The leader, once home, says how the Haven stands; before that, the portal does.
        ResidentDefinition leader = settings.Appraiser;
        bool leaderHome = leader != null && GameSession.Here.Residents.Count > 0 && IsHome(leader);
        speakerPicture.sprite = leaderHome && leader.Portrait != null ? leader.Portrait : UIStyle.Current.Hearthmark;
        speakerName.text = leaderHome ? leader.DisplayName : "The portal";
        HavenAppraisal.Word said = HavenAppraisal.Read(settings);
        word.text = $"“{said.Good} {said.Lacking}”";

        bool visiting = HavenVisit.IsVisiting;
        for (int i = 0; i < 2; i++)
        {
            HavenOathDefinition oath = reached.oaths[i];
            Side side = sides[i];
            side.Card.SetName(oath.DisplayName);
            // An oath's own painting fills its frame; a building's icon (until it has one) is shown whole, not cropped and blown up.
            if (oath.HasPainting)
            {
                side.Card.ShowPainting(oath.Picture);
            }
            else
            {
                side.Card.ShowPicture(oath.Picture, oath.Icon);
            }

            side.Pitch.text = oath.Pitch;
            for (int row = 0; row < side.Rows.Count; row++)
            {
                string line = row < oath.Does.Length ? oath.Does[row] : null;
                int bar = line != null ? line.IndexOf('|') : -1;
                side.Rows[row].text = line == null ? "" : bar >= 0 ? line.Substring(bar + 1) : line;
                side.Icons[row].enabled = line != null;
                side.Icons[row].sprite = UIStyle.Current.Icon(bar > 0 ? line.Substring(0, bar) : oath.Icon);
            }

            string id = oath.Id;
            side.Swear.Bind(new MenuAction($"Swear to the {oath.DisplayName}", visiting ? "Only in your own Haven" : "For good", !visiting,
                () => HavenDecisions.Do("haven.oath", id)) { Icon = oath.Icon });
        }

        footer.text = "One is sworn for good, and the other is gone. Close this to decide later: the portal keeps it.";
    }

    private static bool IsHome(ResidentDefinition who)
    {
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            if (record != null && record.Resident == who)
            {
                return true;
            }
        }

        return false;
    }

    private void Swear(MenuAction action)
    {
        if (action == null || !action.Enabled)
        {
            return;
        }

        action.Chosen?.Invoke();
        // Sworn: the next rank's oath, if one waits too, or nothing.
        if (HavenOaths.Waiting(GameSession.Here, HavenSettings.Current) < 0)
        {
            window.Close();
        }
        else
        {
            Refresh();
        }
    }
}
