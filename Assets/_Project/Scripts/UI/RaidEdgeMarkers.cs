using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// On a raid, where the things the player must not lose are (UI gap F10, the UI review of 2026-12-07; Hunt: Showdown points to a
/// downed partner with a marker that keeps to a ring round the view): a companion or the hound who is down, over them while they are
/// near in view and on a ring round the player with an arrow when they aren't, with the seconds left to help them up; and the cart left
/// behind, on the ring only, once it is far enough to be lost track of. The ring, not the screen's edge: the edges are the HUD's (the
/// clock and the way out at the top, the bars, the cart's panel and the messages along the foot), and the markers sat on them.
/// The way out keeps its own arrow beside the clock (RaidHudView). Only reads.
/// <para>Where it belongs: on the player (PlayerInputHandler), beside the target frame; it makes its own canvas under the windows.</para>
/// </summary>
public sealed class RaidEdgeMarkers : MonoBehaviour
{
    private const int Most = 4;
    // The ring round the player, in canvas units (1280 x 720): wide to the sides; under the clock above; above the cart's panel and the
    // bars below (TransportHud, the item bar), so flatter there.
    private const float RingWide = 480f;
    private const float RingUp = 150f;
    private const float RingDown = 105f;
    private const float StepDegrees = 11f;
    private const float CartFarther = 14f;
    private const float Size = 40f;
    private const float Apart = 56f;
    private const float LabelWide = 250f;

    private sealed class Marker
    {
        public RectTransform Root;
        public Image Ring;
        public Image Back;
        public Image Icon;
        public RectTransform Arrow;
        public TMP_Text ArrowMark;
        public TMP_Text Label;
        // What its words were written from: written again only when one of these changes, not every frame.
        public Object Who;
        public int Seconds = -1;
        public int Metres = -1;
        public int Load = -1;
        // Over the thing (inside the ring) last frame: it takes a little more to change, so it doesn't flicker at the ring.
        public bool WasNear;
    }

    private enum Kind
    {
        Companion,
        Hound,
        Cart,
    }

    private struct Wanted
    {
        public Kind Kind;
        public Object Who;
        public string Name;
        public Vector3 At;
        public Sprite Icon;
        public bool Tinted;
        public Color Colour;
        public int Seconds;
        public int Metres;
        public int Load;
        public bool OnlyOffScreen;
    }

    private readonly List<Marker> markers = new List<Marker>();
    private readonly List<Wanted> wanted = new List<Wanted>();
    private readonly List<(Vector2 At, bool Right)> placed = new List<(Vector2 At, bool Right)>();
    private GameObject root;
    private RectTransform rootRect;
    private Camera view;

    /// <summary>The one on the player, made the first time.</summary>
    public static RaidEdgeMarkers For(GameObject player) =>
        player.TryGetComponent(out RaidEdgeMarkers markers) ? markers : player.AddComponent<RaidEdgeMarkers>();

    private void Awake()
    {
        root = new GameObject("Raid Edge Markers", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 3; // with the HUD, under the windows
        UIRoot.ConfigureScaler(root.GetComponent<CanvasScaler>());
        rootRect = (RectTransform)root.transform;
        for (int i = 0; i < Most; i++)
        {
            markers.Add(Make(i));
        }
    }

    private void OnDestroy()
    {
        if (root != null)
        {
            Destroy(root);
        }
    }

    private Marker Make(int index)
    {
        UIStyle style = UIStyle.Current;
        var marker = new Marker();
        marker.Root = new GameObject("Marker " + index, typeof(RectTransform)).GetComponent<RectTransform>();
        marker.Root.SetParent(root.transform, false);
        marker.Root.sizeDelta = new Vector2(Size, Size);

        // A ring in the marker's colour round a dark disc: it reads over snow and over the night alike.
        marker.Ring = new GameObject("Ring", typeof(RectTransform)).AddComponent<Image>();
        marker.Ring.rectTransform.SetParent(marker.Root, false);
        Centre(marker.Ring.rectTransform, Size + 8f);
        marker.Ring.sprite = UISprites.Disc;
        marker.Ring.raycastTarget = false;
        marker.Back = new GameObject("Back", typeof(RectTransform)).AddComponent<Image>();
        marker.Back.rectTransform.SetParent(marker.Root, false);
        Centre(marker.Back.rectTransform, Size + 3f);
        marker.Back.sprite = UISprites.Disc;
        marker.Back.color = new Color(0.03f, 0.02f, 0.015f, 0.85f);
        marker.Back.raycastTarget = false;
        marker.Icon = new GameObject("Icon", typeof(RectTransform)).AddComponent<Image>();
        marker.Icon.rectTransform.SetParent(marker.Root, false);
        Centre(marker.Icon.rectTransform, Size - 6f);
        marker.Icon.preserveAspect = true;
        marker.Icon.raycastTarget = false;

        marker.Arrow = new GameObject("Arrow", typeof(RectTransform)).GetComponent<RectTransform>();
        marker.Arrow.SetParent(marker.Root, false);
        marker.Arrow.sizeDelta = new Vector2(30f, 30f);
        marker.ArrowMark = marker.Arrow.gameObject.AddComponent<TextMeshProUGUI>();
        marker.ArrowMark.text = ">";
        marker.ArrowMark.fontStyle = FontStyles.Bold;
        marker.ArrowMark.fontSize = 28f;
        marker.ArrowMark.alignment = TextAlignmentOptions.Center;
        marker.ArrowMark.raycastTarget = false;

        var label = new GameObject("Label", typeof(RectTransform)).GetComponent<RectTransform>();
        label.SetParent(marker.Root, false);
        label.sizeDelta = new Vector2(240f, 40f);
        marker.Label = label.gameObject.AddComponent<TextMeshProUGUI>();
        marker.Label.fontSize = 16f;
        marker.Label.richText = true;
        marker.Label.textWrappingMode = TextWrappingModes.NoWrap;
        marker.Label.raycastTarget = false;
        marker.Label.color = style.Text;
        marker.Label.outlineWidth = 0.18f;
        marker.Label.outlineColor = new Color32(0, 0, 0, 200);
        marker.Root.gameObject.SetActive(false);
        return marker;
    }

    private static void Centre(RectTransform rect, float size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(size, size);
    }

    private void LateUpdate()
    {
        wanted.Clear();
        bool up = RaidDirector.Current != null && !GamePause.HidesHud && !HudGivesWay.Covered;
        view = view != null && view.isActiveAndEnabled ? view : Camera.main;
        if (up && view != null)
        {
            Gather();
        }

        placed.Clear();
        int shown = 0;
        foreach (Wanted want in wanted)
        {
            if (shown < markers.Count && Place(markers[shown], want))
            {
                shown++;
            }
        }

        for (int i = shown; i < markers.Count; i++)
        {
            if (markers[i].Root.gameObject.activeSelf)
            {
                markers[i].Root.gameObject.SetActive(false);
            }
        }
    }

    // The downed first (the only ones with a clock), then the cart.
    private void Gather()
    {
        UIStyle style = UIStyle.Current;
        Vector3 me = transform.position;
        IReadOnlyList<Companion> companions = Companion.Active;
        for (int i = 0; i < companions.Count; i++)
        {
            Companion companion = companions[i];
            if (companion == null || !companion.IsDowned || companion.IsLost || companion.Paused)
            {
                continue;
            }

            Sprite face = companion.Resident != null ? companion.Resident.Portrait : null;
            wanted.Add(new Wanted
            {
                Kind = Kind.Companion,
                Who = companion,
                Name = companion.DisplayName,
                At = companion.transform.position + Vector3.up * 1.2f,
                Icon = face != null ? face : style.CompanionMark,
                Tinted = face == null,
                Colour = style.Danger,
                Seconds = Mathf.CeilToInt(companion.BleedOutLeft),
                Metres = Metres(companion.transform.position, me),
            });
        }

        Hound hound = PlayerHound.Body;
        if (hound != null && hound.IsDown)
        {
            wanted.Add(new Wanted
            {
                Kind = Kind.Hound,
                Who = hound,
                Name = hound.Name,
                At = hound.transform.position + Vector3.up * 0.8f,
                Icon = style.Icon("Bond"),
                Tinted = true,
                Colour = style.Danger,
                Metres = Metres(hound.transform.position, me),
            });
        }

        float away = 0f;
        Transport cart = PlayerTransport.Current != null && !HudRules.IsMinimal ? PlayerTransport.Current.RaidCart(out away) : null;
        if (cart != null && away > CartFarther && !(cart.Driver is Haulable haul && haul.InUse))
        {
            wanted.Add(new Wanted
            {
                Kind = Kind.Cart,
                Who = cart,
                Name = cart.Definition.DisplayName,
                At = cart.transform.position + Vector3.up * 1.4f,
                Icon = style.Icon("Wheel"),
                Tinted = true,
                Colour = style.AccentBright,
                Metres = Mathf.RoundToInt(away),
                Load = cart.Cargo != null ? cart.Cargo.CountItems() : 0,
                OnlyOffScreen = true,
            });
        }
    }

    private static int Metres(Vector3 at, Vector3 me) => Mathf.RoundToInt(Vector3.Distance(at, me));

    private static string Words(Wanted want)
    {
        UIStyle style = UIStyle.Current;
        switch (want.Kind)
        {
            case Kind.Cart:
                string load = want.Load > 0 ? $"  ·  {HearthKit.InlineIcon("Bags", style.Warning)} {want.Load}" : "";
                return $"{want.Name}{load}\n{want.Metres} m";
            default:
                string clock = want.Seconds > 0 ? $"  ·  {want.Seconds} s" : "";
                return $"<color={style.DangerHex}>{want.Name} is down{clock}</color>\n{want.Metres} m";
        }
    }

    // Over the thing while it is in view; pushed to the screen's edge with an arrow when it isn't (QuestWaypointHud's way).
    private bool Place(Marker marker, Wanted want)
    {
        float scale = rootRect.localScale.x > 0f ? rootRect.localScale.x : 1f;
        Vector2 size = rootRect.sizeDelta;
        Vector2 centre = ToCanvas(view.WorldToScreenPoint(transform.position + Vector3.up * 1.2f), scale, size);
        Vector3 screen = view.WorldToScreenPoint(want.At);
        Vector2 local = ToCanvas(screen, scale, size);
        Vector2 away = local - centre;
        bool behind = screen.z < 0f;
        if (behind)
        {
            // Behind the camera the point comes back mirrored through the screen's middle: unmirrored, and towards the foot.
            away = -local - centre;
            away.y = Mathf.Min(away.y, -1f);
        }

        // Inside the ring it stands over the thing; outside, on the ring towards it. A little more to change than to stay, so a
        // marker at the ring doesn't flicker between the two.
        bool same = marker.Who == want.Who;
        float reach = Reach(away);
        bool near = !behind && reach >= (same && marker.WasNear ? 0.95f : 1.05f);
        marker.WasNear = near;
        if (near && want.OnlyOffScreen)
        {
            return false;
        }

        if (!near)
        {
            local = centre + away * reach;
            // Two at one place on the ring, or their words over each other: the later steps round it.
            Vector2 first = away;
            for (int tries = 0; tries < 8 && Crowded(local, LabelRight(local - centre)); tries++)
            {
                away = Quaternion.Euler(0f, 0f, StepDegrees * (tries % 2 == 0 ? 1f : -1f) * (tries / 2 + 1)) * first;
                local = centre + away * Reach(away);
            }
        }

        bool right = LabelRight(local - centre);
        placed.Add((local, right));
        if (!marker.Root.gameObject.activeSelf)
        {
            marker.Root.gameObject.SetActive(true);
        }

        marker.Root.anchoredPosition = local;
        marker.Icon.sprite = want.Icon;
        marker.Icon.enabled = want.Icon != null;
        marker.Icon.color = want.Tinted ? want.Colour : Color.white;
        marker.Ring.color = want.Colour;
        marker.ArrowMark.color = want.Colour;
        marker.Arrow.gameObject.SetActive(!near);
        if (!near)
        {
            marker.Arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(away.y, away.x) * Mathf.Rad2Deg);
            marker.Arrow.anchoredPosition = away.normalized * (Size * 0.5f + 16f);
        }

        RectTransform words = marker.Label.rectTransform;
        words.pivot = new Vector2(right ? 0f : 1f, 0.5f);
        words.anchoredPosition = new Vector2(right ? Size * 0.5f + 10f : -Size * 0.5f - 10f, 0f);
        marker.Label.alignment = right ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
        if (!same || want.Seconds != marker.Seconds || want.Metres != marker.Metres || want.Load != marker.Load)
        {
            marker.Who = want.Who;
            marker.Seconds = want.Seconds;
            marker.Metres = want.Metres;
            marker.Load = want.Load;
            marker.Label.text = Words(want);
        }

        return true;
    }

    private static Vector2 ToCanvas(Vector3 screen, float scale, Vector2 size) =>
        new Vector2(screen.x / scale - size.x * 0.5f, screen.y / scale - size.y * 0.5f);

    // How far along the offset the ring is: 1 or more when the offset is within it.
    private static float Reach(Vector2 away)
    {
        float up = away.y >= 0f ? RingUp : RingDown;
        float x = away.x / RingWide;
        float y = away.y / up;
        float length = Mathf.Sqrt(x * x + y * y);
        return length > 0.0001f ? 1f / length : float.MaxValue;
    }

    // The words beside the picture: towards the player on the ring's sides (outwards they would leave the screen), outwards above and
    // below, so two near the top spread apart instead of writing over each other.
    private static bool LabelRight(Vector2 fromPlayer) =>
        Mathf.Abs(fromPlayer.x) > RingWide * 0.7f ? fromPlayer.x < 0f : fromPlayer.x >= 0f;

    // Too near another marker, or this one's words and another's on one line and overlapping.
    private bool Crowded(Vector2 at, bool right)
    {
        foreach ((Vector2 other, bool otherRight) in placed)
        {
            Vector2 apart = at - other;
            if (apart.sqrMagnitude < Apart * Apart)
            {
                return true;
            }

            // Words written away from each other (the left one's to the left, the right one's to the right) never meet.
            bool facingAway = apart.x > 0f ? right && !otherRight : !right && otherRight;
            if (Mathf.Abs(apart.y) < 46f && Mathf.Abs(apart.x) < LabelWide + Size && !facingAway)
            {
                return true;
            }
        }

        return false;
    }
}
