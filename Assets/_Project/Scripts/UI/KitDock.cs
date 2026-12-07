using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The bag and the character sheet open together (redesign R1, the UI review of 2026-12-07; WoW's bags beside the character frame,
/// D4's one inventory screen): each gives up its other half so the two sit side by side at full size, the sheet's gear and portrait on
/// the left, the bag on the right, gear dragged straight between them. Before, the whole Bag &amp; Crafting window was shrunk to fit
/// beside the full sheet: at 1080p it hit its smallest and ran off the screen's edge. While docked the sheet hides its stats and the
/// bag its crafting; each comes back when the other window closes. Each window docks itself (<see cref="Place"/>); this only says
/// where, and keeps what a window was so it can go back.
/// </summary>
public sealed class KitDock
{
    /// <summary>The sheet's gear half: the two slot columns round the portrait.</summary>
    public const float CharacterWide = 600f;
    /// <summary>The bag's own half: the bag, the safe pocket and the essences.</summary>
    public const float BagWide = 602f;
    private const float Gap = 24f;
    private const float Margin = 16f;

    private readonly RectTransform panel;
    private readonly bool left;
    private readonly float wide;
    private readonly List<GameObject> hidden = new List<GameObject>();
    private readonly List<(RectTransform Part, Vector2 Size, Vector2 At)> moved = new List<(RectTransform, Vector2, Vector2)>();
    private Vector2 homeSize;
    private Vector2 homeAt;
    private float homeScale = 1f;
    private bool docked;
    private RectTransform screen;

    // The two windows' own fit to the screen's height (UIWindow shrinks a tall one): the pair shares the smaller, so their slots match;
    // and where the sheet's top is, so the bag's lines up with it.
    private static float leftScale = 1f;
    private static float rightScale = 1f;
    private static float pairTop = float.NaN;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        leftScale = rightScale = 1f;
        pairTop = float.NaN;
    }

    /// <param name="left">The sheet is on the left; the bag on the right.</param>
    public KitDock(RectTransform panel, bool left)
    {
        this.panel = panel;
        this.left = left;
        wide = left ? CharacterWide : BagWide;
    }

    public bool Docked => docked;

    /// <summary>Both the bag and the character sheet are open.</summary>
    public static bool Together =>
        UIStateManager.Current != null && UIStateManager.Current.IsOpen(UIWindowId.Items) && UIStateManager.Current.IsOpen(UIWindowId.Character);

    /// <summary>Docks the window, or brings it back. <paramref name="hide"/>: the parts given up; <paramref name="reshape"/>: parts
    /// resized or moved while docked (a full-width row narrowed), by name, with their docked size and place.</summary>
    public void Place(bool dock, string[] hide, (string Name, Vector2 Size, Vector2 At)[] reshape = null)
    {
        if (dock && !docked)
        {
            docked = true;
            homeSize = panel.sizeDelta;
            // Where it rests, not where it is: it may be rising into place as it opens (UIWindow).
            UIWindow window = panel.GetComponentInParent<UIWindow>();
            bool settles = window != null && window.Content == panel.gameObject;
            homeAt = settles ? new Vector2(panel.anchoredPosition.x, window.SettledY) : panel.anchoredPosition;
            // Its fit, not the scale caught as it grows in (UIWindow's fade runs from a touch smaller).
            homeScale = settles && window.ContentFit > 0f ? window.ContentFit : panel.localScale.x > 0f ? panel.localScale.x : 1f;
            if (left)
            {
                leftScale = homeScale;
            }
            else
            {
                rightScale = homeScale;
            }
            hidden.Clear();
            moved.Clear();
            foreach (string name in hide)
            {
                Transform part = panel.Find(name);
                if (part != null && part.gameObject.activeSelf)
                {
                    part.gameObject.SetActive(false);
                    hidden.Add(part.gameObject);
                }
            }

            if (reshape != null)
            {
                foreach ((string name, Vector2 size, Vector2 at) in reshape)
                {
                    if (panel.Find(name) is RectTransform part)
                    {
                        moved.Add((part, part.sizeDelta, part.anchoredPosition));
                        part.sizeDelta = size;
                        part.anchoredPosition = at;
                    }
                }
            }

            panel.sizeDelta = new Vector2(wide, homeSize.y);
        }
        else if (!dock && docked)
        {
            docked = false;
            foreach (GameObject part in hidden)
            {
                if (part != null)
                {
                    part.SetActive(true);
                }
            }

            foreach ((RectTransform part, Vector2 size, Vector2 at) in moved)
            {
                if (part != null)
                {
                    part.sizeDelta = size;
                    part.anchoredPosition = at;
                }
            }

            hidden.Clear();
            moved.Clear();
            panel.sizeDelta = homeSize;
            panel.anchoredPosition = homeAt;
            panel.localScale = Vector3.one * homeScale;
            if (left)
            {
                leftScale = 1f;
                pairTop = float.NaN;
            }
            else
            {
                rightScale = 1f;
            }
        }

        if (docked)
        {
            Arrange();
        }
    }

    // The pair centred across the screen at the smaller of the two windows' own fits, shrunk further only if the screen is narrower
    // than the two (a 4:3 one); the bag's top level with the sheet's.
    private void Arrange()
    {
        if (screen == null)
        {
            Canvas canvas = panel.GetComponentInParent<Canvas>();
            screen = canvas != null ? (RectTransform)canvas.rootCanvas.transform : null;
        }

        float screenWide = screen != null ? screen.rect.width : 1920f;
        float pair = CharacterWide + Gap + BagWide;
        float scale = Mathf.Min(leftScale, rightScale);
        scale *= Mathf.Clamp((screenWide - Margin * 2f) / (pair * scale), 0.6f, 1f);
        panel.localScale = new Vector3(scale, scale, 1f);
        float pairLeft = -pair * scale * 0.5f;
        float ownLeft = left ? pairLeft : pairLeft + (CharacterWide + Gap) * scale;
        float above = homeSize.y * (1f - panel.pivot.y) * scale;
        float y = homeAt.y;
        if (left)
        {
            pairTop = homeAt.y + above;
        }
        else if (!float.IsNaN(pairTop))
        {
            y = pairTop - above;
        }

        panel.anchoredPosition = new Vector2(ownLeft + wide * scale * panel.pivot.x, y);
    }
}
