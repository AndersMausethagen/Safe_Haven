using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// One recipe in a RecipeBrowser's list: what it makes, its tier, and in a word or two whether it can be made and why
/// not. Reports clicks; the browser decides what they do.
/// </summary>
public sealed class RecipeRowView : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    private static readonly Color DimIcon = new Color(1f, 1f, 1f, 0.7f);

    [SerializeField] private Image background;
    [Tooltip("The thin line that marks the selected row.")]
    [SerializeField] private Image selectedLine;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameLabel;
    [SerializeField] private TMP_Text statusLabel;
    [SerializeField] private TMP_Text tierLabel;

    private bool isSelected;
    private bool hovered;

    /// <summary>Raised when the row is clicked.</summary>
    public event Action<RecipeRowView, PointerEventData> Clicked;

    /// <summary>Raised when its star is clicked: the recipe made a favourite, or no longer one.</summary>
    public event Action<RecipeRowView> Starred;

    private Image star;
    private Outline rim;
    private bool favourite;

    /// <summary>Shows whether it is a favourite (a gold star; a faint one to click otherwise).</summary>
    public void ShowFavourite(bool isFavourite)
    {
        favourite = isFavourite;
        UIStyle style = UIStyle.Current;
        if (star == null && style.Icon("Star") != null)
        {
            // On the name's line, beside the tier: the line under it is the recipe's needs, which run long.
            var rect = CodeUI.Box("Star", transform, new Vector2(1f, 1f), new Vector2(20f, 20f), new Vector2(-40f, -14f));
            star = rect.gameObject.AddComponent<Image>();
            star.sprite = style.Icon("Star");
            star.preserveAspect = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = star;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => Starred?.Invoke(this));
            // The name gives way to it, so a long one ends before the star rather than under it.
            RectTransform name = nameLabel.rectTransform;
            name.offsetMax = new Vector2(name.offsetMax.x - 30f, name.offsetMax.y);
        }

        if (star != null)
        {
            star.color = favourite ? style.AccentBright : HearthKit.Faded(style.Inactive, hovered ? 0.8f : 0.3f);
        }
    }

    public RecipeDefinition Recipe { get; private set; }

    public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke(this, eventData);

    public void OnPointerEnter(PointerEventData eventData)
    {
        hovered = true;
        Paint();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        hovered = false;
        Paint();
    }

    /// <summary>Shows the recipe. A count above zero says how many can be made; otherwise the problem does.</summary>
    /// <param name="muted">The ordinary state of a list: materials still to gather, or a recipe made at another station. What can be made should stand out, not this.</param>
    /// <param name="waiting">How many are already on their way.</param>
    // What a row says it lacks, in the room it has: "Need 5 Grey Stone, 6 Wood" was cut mid-word and read as the whole cost. It says
    // what is missing, the first of it and how many more (the detail pane lists them all).
    private static string Shortfall(string problem)
    {
        if (string.IsNullOrEmpty(problem))
        {
            return problem;
        }

        // An aside in brackets is the detail pane's ("Needs the Charcoal Clamp fitted here (the Upgrade tab)" ran off the row).
        int aside = problem.IndexOf(" (", System.StringComparison.Ordinal);
        if (aside > 0)
        {
            problem = problem.Substring(0, aside);
        }

        if (!problem.StartsWith("Need ", System.StringComparison.Ordinal))
        {
            return problem;
        }

        string[] parts = problem.Substring(5).TrimEnd('.').Split(new[] { ", " }, System.StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? problem : parts.Length == 1 ? $"Missing {parts[0]}" : $"Missing {parts[0]} +{parts.Length - 1}";
    }

    private TMP_Text newSeal;

    /// <summary>A small "NEW" by its name while it hasn't been looked at (CharacterProgress.IsNewRecipe).</summary>
    public void ShowNew(bool isNew)
    {
        if (newSeal == null && isNew)
        {
            UIStyle style = UIStyle.Current;
            newSeal = CodeUI.Label("New", nameLabel.transform, 0f, 0f, 60f, 18f, 12f, style.AccentBright, TextAlignmentOptions.TopRight);
            var rect = newSeal.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-4f, 0f);
            newSeal.text = "NEW";
            newSeal.fontStyle = FontStyles.Bold;
            newSeal.characterSpacing = 6f;
            newSeal.raycastTarget = false;
        }

        if (newSeal != null)
        {
            newSeal.gameObject.SetActive(isNew);
        }
    }

    // Tighter rows (redesign R3, the UI review of 2026-12-07: 54-unit rows showed eight recipes; WoW's tradeskill list shows many more):
    // 44 units, a smaller picture, the name over its short status ("×14" can be made, or what is short). One line doesn't fit the narrow
    // list beside the bag (its name was squeezed away): the shared bag panel (R1) is where it can grow.
    private const float RowHeight = 44f;
    private bool compact;

    private void Compact()
    {
        if (compact)
        {
            return;
        }

        compact = true;
        var row = (RectTransform)transform;
        row.sizeDelta = new Vector2(row.sizeDelta.x, RowHeight);
        if (TryGetComponent(out LayoutElement element))
        {
            element.minHeight = RowHeight;
            element.preferredHeight = RowHeight;
        }

        icon.rectTransform.sizeDelta = new Vector2(32f, 32f);
        RectTransform name = nameLabel.rectTransform;
        name.anchoredPosition = new Vector2(50f, -3f);
        RectTransform status = statusLabel.rectTransform;
        status.anchoredPosition = new Vector2(50f, -23f);
        tierLabel.rectTransform.anchoredPosition = new Vector2(-6f, -4f);
    }

    /// <param name="title">The row's name when it stands for more than one make (RecipeChoices.Group.Name); null for the recipe's own.</param>
    public void Show(RecipeDefinition recipe, int count, string problem, bool selected, bool muted, int waiting, string title = null)
    {
        Compact();
        Recipe = recipe;
        isSelected = selected;
        UIStyle style = UIStyle.Current;
        bool canMake = count > 0;

        icon.sprite = recipe.OutputIcon;
        icon.enabled = icon.sprite != null;
        icon.color = canMake ? Color.white : DimIcon;
        string named = string.IsNullOrEmpty(title) ? recipe.DisplayName : title;
        nameLabel.text = recipe.OutputAmount > 1 ? $"{named} ×{recipe.OutputAmount}" : named;
        nameLabel.color = canMake ? style.Text : style.Inactive;
        // Tier I is every early recipe's: its lone "I" at the row's edge read as a stray bar (design review 2026-11-28).
        tierLabel.text = recipe.Tier > 1 ? Tiers.ToRoman(recipe.Tier) : "";
        tierLabel.color = Tiers.ColorOf(recipe.Tier);
        string status = canMake ? $"×{count}" : Shortfall(problem);
        if (!statusLabel.enableAutoSizing)
        {
            // Shrinks a little to fit its line rather than being cut.
            statusLabel.fontSizeMax = statusLabel.fontSize;
            statusLabel.fontSizeMin = Mathf.Max(11f, statusLabel.fontSize - 4f);
            statusLabel.enableAutoSizing = true;
        }

        statusLabel.text = waiting > 0 ? $"{waiting} queued  ·  {status}" : status;
        statusLabel.color = canMake ? style.Good : muted ? style.Muted : style.Warning;
        Paint();
    }

    // ----- Choice chips: the makes of one item in one row (RecipeChoices; the user's answer 20, 2026-12-10) -----

    private const float ChipSize = 20f;
    private const float ChipGap = 3f;
    // On the status line, just under the star (whose foot is at -24) so neither covers the other, down to the row's foot (44).
    private const float ChipTop = -24f;
    private static readonly Color DimChip = new Color(1f, 1f, 1f, 0.4f);

    private sealed class Chip
    {
        public RectTransform Rect;
        public Image Fill;
        public Image Rim;
        public Image Picture;
        public HoverTip Tip;
        public RecipeDefinition Recipe;
        public UnityEngine.Object Mark;
    }

    private readonly System.Collections.Generic.List<Chip> chips = new System.Collections.Generic.List<Chip>();
    private float statusRight = float.NaN;

    /// <summary>Raised when a choice chip is clicked: the make it stands for.</summary>
    public event Action<RecipeRowView, RecipeDefinition> Picked;

    /// <summary>
    /// A chip per make when the row stands for more than one (RecipeChoices.Group), at the right end of the status line: the picture of
    /// the material that sets the make apart, framed in gold for the one shown, dim while it can't be made. A click (A on a controller,
    /// through PadCursor) picks it; its tip names the material and the Fine chance it adds. A row with one make has none, and its
    /// status line has its whole width back. Call after <see cref="Show"/>.
    /// </summary>
    /// <param name="ready">Whether a make can be made now; null when none of them is made here (planning in the bag's Stations tab).</param>
    public void ShowChoices(RecipeChoices.Group group, RecipeDefinition shown, Predicate<RecipeDefinition> ready)
    {
        int count = group != null && group.HasChoice ? group.Variants.Count : 0;
        while (chips.Count < count)
        {
            chips.Add(MakeChip());
        }

        UIStyle style = UIStyle.Current;
        for (int i = 0; i < chips.Count; i++)
        {
            Chip chip = chips[i];
            bool used = i < count;
            chip.Rect.gameObject.SetActive(used);
            if (!used)
            {
                chip.Recipe = null;
                continue;
            }

            UnityEngine.Object mark = group.Marks[i];
            bool changed = chip.Recipe != group.Variants[i] || chip.Mark != mark;
            chip.Recipe = group.Variants[i];
            chip.Mark = mark;
            bool picked = chip.Recipe == shown;
            bool can = ready == null || ready(chip.Recipe);
            chip.Rect.anchoredPosition = new Vector2(-8f - (count - 1 - i) * (ChipSize + ChipGap), ChipTop);
            chip.Picture.sprite = mark is IStackDefinition material ? material.Icon : chip.Recipe.OutputIcon;
            chip.Picture.enabled = chip.Picture.sprite != null;
            chip.Picture.color = can ? Color.white : DimChip;
            chip.Fill.color = picked ? Color.Lerp(style.Inset, style.AccentDeep, 0.55f) : style.Inset;
            chip.Rim.color = picked ? HearthKit.Faded(style.AccentBright, 0.95f) : HearthKit.Faded(style.Accent, 0.3f);
            if (changed && chip.Tip != null)
            {
                chip.Tip.Refresh();
            }
        }

        // The status gives the chips its right end (Compact has placed it by now).
        RectTransform status = statusLabel.rectTransform;
        if (float.IsNaN(statusRight))
        {
            statusRight = status.offsetMax.x;
        }

        float room = count > 0 ? count * ChipSize + (count - 1) * ChipGap + 6f : 0f;
        status.offsetMax = new Vector2(statusRight - room, status.offsetMax.y);
    }

    private Chip MakeChip()
    {
        UIStyle style = UIStyle.Current;
        RectTransform rect = CodeUI.Box("Choice", transform, new Vector2(1f, 1f), new Vector2(ChipSize, ChipSize), Vector2.zero);
        rect.pivot = new Vector2(1f, 1f);
        var chip = new Chip { Rect = rect };
        chip.Fill = HearthKit.Sliced(rect.gameObject.AddComponent<Image>(), style.Card, 2.4f);
        chip.Fill.color = style.Inset;
        RectTransform picture = CodeUI.Stretch("Picture", rect);
        picture.offsetMin = new Vector2(2f, 2f);
        picture.offsetMax = new Vector2(-2f, -2f);
        chip.Picture = picture.gameObject.AddComponent<Image>();
        chip.Picture.preserveAspect = true;
        chip.Picture.raycastTarget = false;
        chip.Rim = HearthKit.Rim(rect, 0.3f, 2.4f);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = chip.Fill;
        HearthKit.Tint(button);
        button.onClick.AddListener(() =>
        {
            if (chip.Recipe != null)
            {
                Picked?.Invoke(this, chip.Recipe);
            }
        });
        chip.Tip = HoverTips.Add(rect.gameObject, () => Describe(chip));
        return chip;
    }

    // "Hardwood Plank" over "Finer make: +25% Fine or better": the words for the picture, on hover.
    private static HoverTips.Tip Describe(Chip chip)
    {
        if (chip.Recipe == null)
        {
            return default;
        }

        string title = chip.Recipe.DisplayName;
        Sprite picture = chip.Recipe.OutputIcon;
        if (chip.Mark is IStackDefinition material)
        {
            title = material.DisplayName;
            picture = material.Icon;
        }

        string body = chip.Recipe.FineChance > 0f ? ItemTooltipView.FinerWoodWords(chip.Recipe) : "Plain make";
        return new HoverTips.Tip(title, body, picture);
    }

    private void Paint()
    {
        UIStyle style = UIStyle.Current;
        background.color = isSelected ? style.ControlLit : hovered ? style.Control : style.Inset;
        selectedLine.enabled = isSelected;
        // Hearthline 3: the chosen recipe framed in gold.
        if (rim == null)
        {
            rim = background.TryGetComponent(out Outline had) ? had : background.gameObject.AddComponent<Outline>();
            rim.effectDistance = new Vector2(1.2f, -1.2f);
        }

        rim.effectColor = isSelected ? HearthKit.Faded(style.AccentBright, 0.85f) : new Color(0f, 0f, 0f, 0f);
        if (star != null)
        {
            ShowFavourite(favourite);
        }
    }
}
