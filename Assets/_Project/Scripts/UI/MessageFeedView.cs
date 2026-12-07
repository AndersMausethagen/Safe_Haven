using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Short messages. One feed shows the player's pickups ("+3 Oak Wood", newly found resources) following them on screen, so the eye
/// stays on the character; another rests apart with anything longer posted through GameMessages ("Needs a Tier II Pickaxe"), so
/// that sentences don't cover the fight. Without a player in view a following feed rests where the prefab put it. Each line fades out after a few seconds; the newest is at
/// the bottom. While the dialogue box is open resting lines move up above it.
/// </summary>
public sealed class MessageFeedView : MonoBehaviour
{
    private struct Line
    {
        public TMP_Text Label;
        public float ShownAt;
        // The message as posted, and how many times it came while still on screen ("×2").
        public string Text;
        public int Times;
        // When it was first posted, which the hold for open windows never moves.
        public float Born;
        // A pickup: what was picked up (more of it while the line is up adds to its count), how many, and its picture.
        public object Key;
        public int Amount;
        public Image Icon;
        // A soft dark shade behind the words (a sibling drawn before the line, outside the layout).
        public Image Shade;
    }

    private float coveredSince = -1f;

    [Tooltip("Text used as a template for each line. It is hidden itself.")]
    [SerializeField] private TMP_Text lineTemplate;
    [Tooltip("Show what is posted through GameMessages: warnings, what the raid is doing, who said what.")]
    [SerializeField] private bool showPosted = true;
    [Tooltip("Show what the player picks up.")]
    [SerializeField] private bool showPickups = true;
    [SerializeField, Min(1)] private int maxLines = 5;
    [SerializeField, Min(0.5f)] private float visibleSeconds = 3.5f;
    [SerializeField, Min(0.05f)] private float fadeSeconds = 0.6f;
    [SerializeField] private Color infoColor = new Color(0.92f, 0.92f, 0.92f);
    [SerializeField] private Color gainColor = new Color(0.62f, 0.92f, 0.55f);
    [SerializeField] private Color warningColor = new Color(1f, 0.7f, 0.35f);
    [Tooltip("How far the lines move up while the dialogue box is open, so they don't cover what is said.")]
    [SerializeField, Min(0f)] private float liftWhileTalking = 230f;
    private const float ColumnGap = 6f;
    [Tooltip("Keep the lines beside the player on screen rather than at their resting place.")]
    [SerializeField] private bool followPlayer = true;
    [Tooltip("The point on the player the lines start from, in metres above their feet.")]
    [SerializeField, Min(0f)] private float followHeight = 1.1f;
    [Tooltip("Where the lines' lower left corner sits from that point, in canvas units: to the right of the character.")]
    [SerializeField] private Vector2 followOffset = new Vector2(70f, -10f);
    [Tooltip("How quickly the lines catch up with the player on screen.")]
    [SerializeField, Min(0.1f)] private float followSharpness = 14f;

    private readonly List<Line> lines = new List<Line>();
    private ResourceInventory resources;
    private ItemInventory items;
    private RectTransform area;
    private RectTransform areaParent;
    private Canvas canvas;
    private Vector2 restingPosition;
    private Vector2 restingPivot;
    private TextAnchor restingAlignment;
    private bool following;

    private void Awake()
    {
        area = lineTemplate.transform.parent as RectTransform;
        if (area != null)
        {
            restingPosition = area.anchoredPosition;
            restingPivot = area.pivot;
            restingAlignment = area.TryGetComponent(out VerticalLayoutGroup layout) ? layout.childAlignment : TextAnchor.LowerRight;
            areaParent = area.parent as RectTransform;
            canvas = area.GetComponentInParent<Canvas>();
        }
    }

    private void OnEnable()
    {
        lineTemplate.gameObject.SetActive(false);
        if (showPosted)
        {
            GameMessages.Posted += Show;
            GameMessages.Gained += ShowPickup;
        }

        // The player's own pickups, from the player now or once they arrive.
        Player.Spawned += Bind;
        Bind(Player.Current);
    }

    private void OnDisable()
    {
        GameMessages.Posted -= Show;
        GameMessages.Gained -= ShowPickup;
        Player.Spawned -= Bind;
        Unbind();
    }

    private void Bind(Player player)
    {
        if (!showPickups)
        {
            return;
        }

        if (player != null && player.Resources == resources && player.Bag == items)
        {
            return;
        }

        Unbind();
        if (player == null)
        {
            return;
        }

        resources = player.Resources;
        if (resources != null)
        {
            resources.Storage.Changed += OnResourceChanged;
            resources.Storage.Discovered += OnResourceDiscovered;
        }

        items = player.Bag;
        if (items != null)
        {
            items.Received += OnItemsReceived;
        }
    }

    private void Unbind()
    {
        if (resources != null)
        {
            resources.Storage.Changed -= OnResourceChanged;
            resources.Storage.Discovered -= OnResourceDiscovered;
        }

        if (items != null)
        {
            items.Received -= OnItemsReceived;
        }

        resources = null;
        items = null;
    }

    private void Update()
    {
        PlaceArea();

        // While a window is open the lines wait, hidden, their time held: they drew over the windows (the systems review, 2026-11-21).
        bool covered = UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen;
        if (covered != coveredSince >= 0f)
        {
            coveredSince = covered ? Time.unscaledTime : -1f;
        }

        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (covered && lines[i].Born < coveredSince)
            {
                Line held = lines[i];
                held.ShownAt += Time.unscaledDeltaTime;
                lines[i] = held;
                Color hidden = lines[i].Label.color;
                hidden.a = 0f;
                lines[i].Label.color = hidden;
                PlaceIcon(lines[i], 0f);
                PlaceShade(lines[i], 0f);
                continue;
            }

            float age = Time.unscaledTime - lines[i].ShownAt;
            float alpha = 1f - Mathf.Clamp01((age - visibleSeconds) / fadeSeconds);
            if (alpha <= 0f)
            {
                DestroyLine(lines[i]);
                lines.RemoveAt(i);
                continue;
            }

            Color color = lines[i].Label.color;
            color.a = alpha;
            lines[i].Label.color = color;
            PlaceIcon(lines[i], alpha);
            PlaceShade(lines[i], alpha);
        }
    }

    /// <summary>A pickup: "+N Name" with the thing's picture before it (the UI review of 2026-12-07: WoW, D4 and PoE2 show what was
    /// picked up as its icon). More of the same while its line is up adds to that line ("+5 Oak Wood", not five lines or "×5").</summary>
    public void ShowPickup(object key, string name, int amount, Sprite icon)
    {
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (key != null && Equals(lines[i].Key, key) && lines[i].Label != null)
            {
                Line more = lines[i];
                more.Amount += amount;
                more.ShownAt = Time.unscaledTime;
                more.Text = $"+{more.Amount} {name}";
                more.Label.text = more.Text;
                more.Label.transform.SetAsLastSibling();
                lines.RemoveAt(i);
                lines.Add(more);
                MessageHistory.Note(more.Text, MessageKind.Gain, icon, key);
                return;
            }
        }

        Line line = AddLine($"+{amount} {name}", MessageKind.Gain);
        MessageHistory.Note(line.Text, MessageKind.Gain, icon, key);
        line.Key = key;
        line.Amount = amount;
        if (icon != null)
        {
            line.Icon = PickupIcon(line.Label, icon);
        }

        lines[lines.Count - 1] = line;
    }

    // The picture sits just before the words: the line leaves it room on the left, and Update keeps it beside the words' first
    // letter whichever way the line is aligned (left beside the player, right where it rests).
    private static Image PickupIcon(TMP_Text label, Sprite sprite)
    {
        float size = Mathf.Max(16f, label.fontSize * 1.55f);
        var holder = new GameObject("Icon", typeof(RectTransform));
        var rect = (RectTransform)holder.transform;
        rect.SetParent(label.transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(size, size);
        var image = holder.AddComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        image.enabled = false; // until the words are laid out and it can be placed
        Vector4 margin = label.margin;
        margin.x = size + 6f;
        label.margin = margin;
        return image;
    }

    // The UI review of 2026-12-07: a line posted while a window was open ("Night falls...", "+1 Purified Essence") lay straight over
    // the window's own words. Every line has a soft shade behind it, as the quest list, so it reads over a window or a bright meadow.
    private static Image MakeShade(TMP_Text label)
    {
        var holder = new GameObject("Shade", typeof(RectTransform));
        var rect = (RectTransform)holder.transform;
        rect.SetParent(label.transform.parent, false);
        holder.AddComponent<LayoutElement>().ignoreLayout = true;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        var image = holder.AddComponent<Image>();
        image.sprite = UISprites.Soft;
        image.type = Image.Type.Sliced;
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    private static void PlaceShade(Line line, float alpha)
    {
        if (line.Shade == null)
        {
            return;
        }

        Bounds words = line.Label.textBounds;
        bool laidOut = words.size.x > 0f && alpha > 0f;
        line.Shade.enabled = laidOut;
        if (!laidOut)
        {
            return;
        }

        float left = words.min.x;
        if (line.Icon != null)
        {
            left -= ((RectTransform)line.Icon.transform).sizeDelta.x + 3f;
        }

        var labelRect = (RectTransform)line.Label.transform;
        var parent = (RectTransform)labelRect.parent;
        Vector2 from = parent.InverseTransformPoint(labelRect.TransformPoint(new Vector3(left, words.min.y, 0f)));
        Vector2 to = parent.InverseTransformPoint(labelRect.TransformPoint(new Vector3(words.max.x, words.max.y, 0f)));
        var rect = (RectTransform)line.Shade.transform;
        rect.anchorMin = rect.anchorMax = parent.pivot;
        rect.sizeDelta = new Vector2(to.x - from.x + 52f, to.y - from.y + 26f);
        rect.anchoredPosition = (from + to) * 0.5f;
        line.Shade.color = new Color(0.02f, 0.015f, 0.01f, 0.55f * alpha);
        // Just before its line (drawn behind it): from after the line, it takes the line's place and the line steps on; from
        // further before, the place before the line.
        int at = rect.GetSiblingIndex(), order = labelRect.GetSiblingIndex();
        if (at != order - 1)
        {
            rect.SetSiblingIndex(at > order ? order : order - 1);
        }
    }

    private static void PlaceIcon(Line line, float alpha)
    {
        if (line.Icon == null)
        {
            return;
        }

        Bounds words = line.Label.textBounds;
        bool laidOut = words.size.x > 0f;
        line.Icon.enabled = laidOut && alpha > 0f;
        if (laidOut)
        {
            float size = ((RectTransform)line.Icon.transform).sizeDelta.x;
            ((RectTransform)line.Icon.transform).anchoredPosition =
                new Vector2(words.min.x - size * 0.5f - 3f, words.center.y) - ((RectTransform)line.Label.transform).rect.center;
            line.Icon.color = new Color(1f, 1f, 1f, alpha);
        }
    }

    public void Show(string text, MessageKind kind)
    {
        // Kept after it fades (MessageHistory, the journal's Messages); the same words again are one entry.
        MessageHistory.Note(text, kind, null, text);
        // The same words again while they are still up: one line, counted. Two wolves howling wrote the same sentence twice, one
        // above the other (the HUD review of 2026-11-18).
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (lines[i].Text == text && lines[i].Label != null)
            {
                Line again = lines[i];
                again.Times++;
                again.ShownAt = Time.unscaledTime;
                again.Label.text = $"{text}  ×{again.Times}";
                again.Label.transform.SetAsLastSibling();
                lines.RemoveAt(i);
                lines.Add(again);
                return;
            }
        }

        AddLine(text, kind);
    }

    private Line AddLine(string text, MessageKind kind)
    {
        if (lines.Count >= maxLines)
        {
            DestroyLine(lines[0]);
            lines.RemoveAt(0);
        }

        TMP_Text label = Instantiate(lineTemplate, lineTemplate.transform.parent);
        label.gameObject.SetActive(true);
        label.text = text;
        label.alignment = following ? TextAlignmentOptions.Left : lineTemplate.alignment;
        label.color = kind == MessageKind.Gain ? gainColor : kind == MessageKind.Warning ? warningColor : infoColor;
        label.transform.SetAsLastSibling();
        var line = new Line { Label = label, ShownAt = Time.unscaledTime, Text = text, Times = 1, Born = Time.unscaledTime, Shade = MakeShade(label) };
        lines.Add(line);
        return line;
    }

    private static void DestroyLine(Line line)
    {
        if (line.Shade != null)
        {
            Destroy(line.Shade.gameObject);
        }

        if (line.Label != null)
        {
            Destroy(line.Label.gameObject);
        }
    }

    // Beside the player while they are on screen; at the resting place (lifted above an open dialogue box) otherwise.
    private void PlaceArea()
    {
        if (area == null)
        {
            return;
        }

        Vector2 target = default;
        bool follow = followPlayer && TryPlayerPoint(out target);
        if (follow != following)
        {
            SetFollowing(follow);
            if (follow)
            {
                area.anchoredPosition = target;
            }
        }

        if (!follow)
        {
            Vector2 rest = restingPosition + (DialogueBox.IsOpen ? Vector2.up * liftWhileTalking : Vector2.zero);
            rest.y = Mathf.Max(rest.y, AboveTheColumn());
            area.anchoredPosition = rest;
            return;
        }

        float blend = 1f - Mathf.Exp(-followSharpness * Time.unscaledDeltaTime);
        area.anchoredPosition = Vector2.Lerp(area.anchoredPosition, target, blend);
    }

    // The resting height that keeps the lines above the column over the vitals (the raid's lines and the conditions,
    // PlayerConditionsView.ColumnTopPixels): with Well Rested on, a message lay across it. 0 when there is nothing there.
    private float AboveTheColumn()
    {
        float top = PlayerConditionsView.ColumnTopPixels;
        // Only a feed on the left, over the column; the bottom-right one has nothing under it.
        if (top <= 0f || areaParent == null || area.anchorMin.x >= 0.5f)
        {
            return 0f;
        }

        Camera canvasCamera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(areaParent, new Vector2(0f, top), canvasCamera, out Vector2 local))
        {
            return 0f;
        }

        // The area hangs from the parent's lower corner: its anchored height is its pivot's above that.
        return local.y - areaParent.rect.yMin + area.pivot.y * area.rect.height + ColumnGap;
    }

    // The anchored position that puts the lines' lower left corner beside the player, kept inside the screen.
    private bool TryPlayerPoint(out Vector2 anchored)
    {
        anchored = default;
        Player player = Player.Current;
        Camera view = Camera.main;
        if (player == null || view == null || areaParent == null || canvas == null)
        {
            return false;
        }

        Vector3 screen = view.WorldToScreenPoint(player.transform.position + Vector3.up * followHeight);
        if (screen.z <= 0f || screen.x < 0f || screen.y < 0f || screen.x > Screen.width || screen.y > Screen.height)
        {
            return false;
        }

        Camera canvasCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(areaParent, screen, canvasCamera, out Vector2 local))
        {
            return false;
        }

        Rect bounds = areaParent.rect;
        Vector2 size = area.rect.size;
        local += followOffset;
        local.x = Mathf.Clamp(local.x, bounds.xMin, bounds.xMax - size.x);
        local.y = Mathf.Clamp(local.y, bounds.yMin, bounds.yMax - size.y);
        Vector2 anchor = bounds.min + Vector2.Scale(bounds.size, (area.anchorMin + area.anchorMax) * 0.5f);
        anchored = local - anchor;
        return true;
    }

    private void SetFollowing(bool follow)
    {
        following = follow;
        area.pivot = follow ? Vector2.zero : restingPivot;
        if (area.TryGetComponent(out VerticalLayoutGroup layout))
        {
            layout.childAlignment = follow ? TextAnchor.LowerLeft : restingAlignment;
        }

        foreach (Line line in lines)
        {
            line.Label.alignment = follow ? TextAlignmentOptions.Left : lineTemplate.alignment;
        }
    }

    private void OnResourceChanged(ResourceChange change)
    {
        int gained = change.Amount - change.PreviousAmount;
        if (gained > 0)
        {
            ShowPickup(change.Resource, change.Resource.DisplayName, gained, change.Resource.Icon);
        }
    }

    private void OnResourceDiscovered(ResourceDefinition resource)
    {
        Show($"New resource found: {resource.DisplayName} (Tier {Tiers.ToRoman(resource.Tier)})", MessageKind.Info);
    }

    // Item names show in their rarity's color; rarities set to announce get an extra line so a big find stands out.
    private void OnItemsReceived(ItemDefinition item, int amount)
    {
        ShowPickup(item, Rarity.RichName(item), amount, item.Icon);
        RarityStyle style = Rarity.StyleOf(item.Rarity);
        if (style.Announce)
        {
            Show($"<b>{Rarity.Rich(style.Label.ToUpperInvariant() + " FIND!", item.Rarity)}</b>  {Rarity.RichName(item)}", MessageKind.Gain);
        }
    }
}
