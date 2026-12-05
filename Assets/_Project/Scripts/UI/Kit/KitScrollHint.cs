using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows that a list scrolls (the user, 2026-12-05: "show that you can scroll on the building menu"): a slim gold thumb on a track down the
/// list's right edge, sized to how much of it is in view, and a small chevron at the foot (▼) while more lies below and at the head (▲)
/// once some lies above. Both hide when everything fits. The thumb can be dragged. Hearthline: the kit's track and accent, no new colours.
/// Add with <see cref="On"/> to any vertical ScrollRect.
/// </summary>
[DisallowMultipleComponent]
public sealed class KitScrollHint : MonoBehaviour
{
    private const float TrackWidth = 5f;
    private const float Inset = 3f;
    private const float MinThumb = 24f;
    private const float ChevronSize = 22f;

    private ScrollRect scroll;
    private RectTransform viewport;
    private RectTransform track;
    private RectTransform thumb;
    private TMP_Text below;
    private TMP_Text above;
    private readonly Vector3[] corners = new Vector3[4];

    /// <summary>Puts the hint on <paramref name="list"/> (once).</summary>
    public static KitScrollHint On(ScrollRect list)
    {
        if (list == null)
        {
            return null;
        }

        KitScrollHint hint = list.GetComponent<KitScrollHint>();
        if (hint == null)
        {
            hint = list.gameObject.AddComponent<KitScrollHint>();
            hint.Build(list);
        }

        return hint;
    }

    private void Build(ScrollRect list)
    {
        UIStyle style = UIStyle.Current;
        scroll = list;
        viewport = list.viewport != null ? list.viewport : (RectTransform)list.transform;
        // Over the list, not in it: drawn by the list's parent, so the list's mask doesn't clip it.
        Transform holder = viewport.parent != null ? viewport.parent : viewport;
        track = CodeUI.Box("Scroll Track", holder, new Vector2(0.5f, 0.5f), new Vector2(TrackWidth, 10f), Vector2.zero);
        Image trackImage = track.gameObject.AddComponent<Image>();
        trackImage.color = style.Track;
        thumb = CodeUI.Box("Thumb", track, new Vector2(0.5f, 1f), new Vector2(TrackWidth, MinThumb), Vector2.zero);
        thumb.pivot = new Vector2(0.5f, 1f);
        Image thumbImage = thumb.gameObject.AddComponent<Image>();
        thumbImage.color = style.Accent;
        // A real scrollbar on the track, so the thumb can be dragged and the list follows.
        var bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = thumb;
        bar.targetGraphic = thumbImage;
        bar.direction = Scrollbar.Direction.BottomToTop;
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        below = Chevron("More Below", holder, "▼", style);
        above = Chevron("More Above", holder, "▲", style);
    }

    private static TMP_Text Chevron(string name, Transform holder, string glyph, UIStyle style)
    {
        RectTransform rect = CodeUI.Box(name, holder, new Vector2(0.5f, 0.5f), new Vector2(ChevronSize * 2f, ChevronSize), Vector2.zero);
        TMP_Text text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.text = glyph;
        text.fontSize = 16f;
        text.color = style.Accent;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }

    private void LateUpdate()
    {
        if (scroll == null || scroll.content == null)
        {
            return;
        }

        float view = viewport.rect.height;
        float whole = scroll.content.rect.height;
        bool scrolls = whole > view + 1f;
        track.gameObject.SetActive(scrolls);
        float position = scroll.verticalNormalizedPosition;
        // A slow breath on the chevrons, so the eye finds them without their shouting.
        float breath = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 2f));
        below.gameObject.SetActive(scrolls && position > 0.01f);
        above.gameObject.SetActive(scrolls && position < 0.99f);
        below.alpha = breath;
        above.alpha = breath;
        if (!scrolls)
        {
            return;
        }

        // Placed along the viewport's right edge and at its foot and head, in the holder's space.
        viewport.GetWorldCorners(corners);
        var holder = (RectTransform)track.parent;
        Vector2 bottomRight = holder.InverseTransformPoint(corners[3]);
        Vector2 topRight = holder.InverseTransformPoint(corners[2]);
        Vector2 bottomLeft = holder.InverseTransformPoint(corners[0]);
        float height = topRight.y - bottomRight.y;
        track.sizeDelta = new Vector2(TrackWidth, height - Inset * 2f);
        track.localPosition = new Vector3(topRight.x - Inset - TrackWidth * 0.5f, (topRight.y + bottomRight.y) * 0.5f, 0f);
        below.rectTransform.localPosition = new Vector3((bottomLeft.x + bottomRight.x) * 0.5f, bottomRight.y + ChevronSize * 0.5f, 0f);
        above.rectTransform.localPosition = new Vector3((bottomLeft.x + bottomRight.x) * 0.5f, topRight.y - ChevronSize * 0.5f, 0f);
    }
}
