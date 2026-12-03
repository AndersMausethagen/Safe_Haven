using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// One tooltip for the whole screen, for any picture or part of the UI that has no tooltip of its own window (the user, 2026-12-02:
/// "When hovering over items in the UI, a popup should appear with text about what it is... We got icons, but that's not enough").
/// Put a <see cref="HoverTip"/> on the part with <see cref="Add"/> (any words), <see cref="AddThing"/> (an item, resource or skill,
/// described as the bag and the skill window describe them) or <see cref="AddSkill"/>. The tip stands beside the pointer, over
/// everything, on its own overlay canvas made the first time it is wanted; it is the game's own tooltip (ItemTooltipView).
/// </summary>
public static class HoverTips
{
    /// <summary>What a tip says: a title in its colour, a rich-text body, and a picture beside the title (or none).</summary>
    public readonly struct Tip
    {
        public readonly string Title;
        public readonly string Body;
        public readonly Sprite Icon;
        public readonly Color Colour;
        public readonly ItemRarity Rarity;

        public Tip(string title, string body, Sprite icon = null, Color? colour = null, ItemRarity rarity = ItemRarity.Common)
        {
            Title = title;
            Body = body;
            Icon = icon;
            Colour = colour ?? (UIStyle.Current != null ? UIStyle.Current.Text : Color.white);
            Rarity = rarity;
        }

        public bool IsEmpty => string.IsNullOrEmpty(Title) && string.IsNullOrEmpty(Body);
    }

    // Above every window (they sort under 200), under nothing.
    private const int SortingOrder = 30000;

    private static ItemTooltipView view;
    private static HoverTip showing;

    /// <summary>The part a tip is shown for now, or null.</summary>
    public static HoverTip Showing => showing != null ? showing : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        view = null;
        showing = null;
    }

    /// <summary>Gives <paramref name="part"/> a tip that says what <paramref name="describe"/> returns as the pointer comes onto it
    /// (asked each time, so it is never stale). The part needs a raycast target; one is added, invisible, when it has no graphic.</summary>
    public static HoverTip Add(GameObject part, Func<Tip> describe)
    {
        if (part == null)
        {
            return null;
        }

        if (!part.TryGetComponent(out HoverTip tip))
        {
            tip = part.AddComponent<HoverTip>();
        }

        Graphic target = part.GetComponent<Graphic>();
        if (target == null)
        {
            // Invisible, but the pointer finds it.
            part.AddComponent<Image>().color = Color.clear;
        }
        else
        {
            target.raycastTarget = true;
        }

        tip.Describe = describe;
        return tip;
    }

    /// <summary>A tip describing what <paramref name="thing"/> returns: an item, a resource or a skill (null: no tip).
    /// <paramref name="footer"/> adds a last line, such as "12 in the stores", or null.</summary>
    public static HoverTip AddThing(GameObject part, Func<Object> thing, Func<string> footer = null) =>
        Add(part, () => Describe(thing?.Invoke(), footer?.Invoke()));

    /// <summary>A tip for a skill, as the skill window says it (on the skill bar: which key).</summary>
    public static HoverTip AddSkill(GameObject part, Func<SkillDefinition> skill, Func<int> barSlot = null, Func<string> footer = null) =>
        Add(part, () =>
        {
            SkillDefinition shown = skill?.Invoke();
            if (shown == null)
            {
                return default;
            }

            Tip tip = Describe(shown, null, barSlot != null ? barSlot() : -1);
            string more = footer?.Invoke();
            return string.IsNullOrEmpty(more) ? tip : new Tip(tip.Title, tip.Body + "\n\n" + more, tip.Icon, tip.Colour);
        });

    /// <summary>What the tip says of <paramref name="thing"/>: an item, a resource or a skill as the bag and the skill window say them.</summary>
    public static Tip Describe(Object thing, string footer = null, int barSlot = -1)
    {
        string more = string.IsNullOrEmpty(footer) ? "" : $"\n\n{footer}";
        UIStyle style = UIStyle.Current;
        switch (thing)
        {
            case ItemDefinition item:
                return new Tip(item.DisplayName, ItemTooltipView.Describe(item, null) + more, item.Icon,
                    item.Rarity == ItemRarity.Common ? style.Text : Rarity.ColorOf(item.Rarity), item.Rarity);
            case ResourceDefinition resource:
                return new Tip(resource.DisplayName, ItemTooltipView.DescribeResource(resource) + more, resource.Icon, style.Accent);
            case SkillDefinition skill:
                return new Tip(SkillText.Name(skill), SkillText.Describe(skill, barSlot) + more, skill.Icon, style.Accent);
            case BuildingDefinition building:
                return new Tip(building.DisplayName, BuildMenuWindow.TipBody(building, style) + more, building.Icon);
            default:
                return default;
        }
    }

    internal static void Show(HoverTip from)
    {
        Tip tip = from.Describe != null ? from.Describe() : default;
        if (tip.IsEmpty)
        {
            Hide(from);
            return;
        }

        Ensure();
        showing = from;
        view.Show(tip.Title, tip.Colour, tip.Body, tip.Icon);
        Follow();
    }

    internal static void Hide(HoverTip from)
    {
        if (showing != from || from == null)
        {
            return;
        }

        showing = null;
        if (view != null)
        {
            view.Hide();
        }
    }

    internal static void Follow()
    {
        if (view != null && showing != null)
        {
            view.Follow(GameInput.PointerPosition);
        }
    }

    // The tip's own canvas over everything, scaled as the rest of the UI, kept across scenes.
    private static void Ensure()
    {
        if (view != null)
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        var root = new GameObject("Hover Tips");
        Object.DontDestroyOnLoad(root);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
        // No GraphicRaycaster: the tip never takes the pointer from what it describes.

        var holder = new GameObject("Tooltip Holder", typeof(RectTransform));
        holder.SetActive(false);
        holder.transform.SetParent(root.transform, false);
        RectTransform tip = CodeUI.Box("Tooltip", root.transform, new Vector2(0.5f, 0.5f), new Vector2(380f, 100f), Vector2.zero);
        tip.pivot = new Vector2(0f, 1f);
        tip.gameObject.AddComponent<Image>().raycastTarget = false;
        tip.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Window);
        var layout = tip.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(14, 14, 10, 12);
        layout.spacing = 4f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        tip.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        TMP_Text title = CodeUI.Paragraph("Title", tip, 0f, 0f, 352f, 28f, 19f, style.Text);
        TMP_Text body = CodeUI.Paragraph("Body", tip, 0f, 0f, 352f, 28f, 16f, style.Text);
        view = holder.AddComponent<ItemTooltipView>();
        view.Configure(tip, title, body);
        holder.SetActive(true);
    }
}
