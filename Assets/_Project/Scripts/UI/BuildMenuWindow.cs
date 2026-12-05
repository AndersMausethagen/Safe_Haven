using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static CodeUI;

/// <summary>
/// The build menu (G, GDD §14.1), built in code: a panel docked at the bottom of the screen with a tab per kind of building,
/// a grid of picture cards and, on the right, the pointed-at building's description, what it costs against what the player has,
/// and a Build button. Choosing a building closes the menu and hands it to BuildPlacer to place. The world stays in view above it.
/// </summary>
public sealed class BuildMenuWindow : MonoBehaviour
{
    private const float Width = 1480f;
    private const float Height = 456f;
    private const float Margin = 28f;
    private const float BottomGap = 24f;
    private const float ScreenMargin = 40f;
    private const float TabsLeft = 170f;
    private const float TabWidth = 196f;
    private const float GridTop = 72f;
    private const float GridWidth = 980f;
    private const float GridHeight = 328f;
    private const float CardSize = 152f;
    private const float CardGap = 10f;
    private const float DetailLeft = 1040f;
    private const float DetailWidth = Width - DetailLeft - Margin;
    private const float RiseSeconds = 0.12f;
    private const float RiseUnits = 30f;
    private const float ReadSeconds = 0.5f;

    // Decorations last of the things to build (appended to the enum so saved tab choices keep their numbers), then Manage. Defence
    // (2026-12-05 review: torches, watch posts, traps and totems had been mixed in with homes and chests) beside Structures.
    private static readonly BuildCategory[] Tabs =
        { BuildCategory.Stations, BuildCategory.Walls, BuildCategory.Structures, BuildCategory.Defence, BuildCategory.Decorations, BuildCategory.Manage };
    private static BuildCategory lastTab = BuildCategory.Stations;

    // Hearthline 3: framed tabs as KitTabs draws them, with the count of what is in each.
    private sealed class Tab
    {
        public BuildCategory Category;
        public GameObject Root;
        public TMP_Text Label;
        public Image Fill;
        public Image Rim;
    }

    // One cost in the details: what it is, its picture, and what the player has of it.
    private sealed class CostRow
    {
        public GameObject Root;
        public Image Icon;
        public TMP_Text Name;
        public TMP_Text Amount;
    }

    private sealed class Card
    {
        public BuildingDefinition Building;
        public bool ToUpgrade;
        public bool ToDemolish;
        public string Title;
        public string Line;
        public Image Frame;
        public Image Rim;
        public Image Icon;
        public TMP_Text Name;
        public TMP_Text Cost;
        public bool Affordable = true;
        public string Missing;
        /// <summary>Known, but not open yet: what it waits for ("Needs a Workshop."). Null when it can be built.</summary>
        public string Locked;
        /// <summary>A quest under way asks for it to be built: the whole card glows round its edge (QuestLog.WantsBuilt).</summary>
        public Image Glow;
    }

    private UIWindow window;
    private RectTransform panel;
    private RectTransform grid;
    private ScrollRect scroll;
    private TMP_Text emptyNote;
    private Image detailIcon;
    private TMP_Text detailGlyph;
    private TMP_Text detailName;
    private TMP_Text detailKind;
    private TMP_Text detailTags;
    private TMP_Text detailText;
    private TMP_Text costHeading;
    private TMP_Text costNone;
    private readonly List<CostRow> costRows = new List<CostRow>();
    private RectTransform detailFrame;
    private TMP_Text buildLabel;
    private Button buildButton;
    private TMP_Text hint;
    private readonly List<Tab> tabs = new List<Tab>();
    private readonly List<Card> cards = new List<Card>();
    private BuildPlacer builder;
    private BuildCategory shown;
    private int selected = -1;
    private float openedAt;
    private float nextRead;

    public static BuildMenuWindow Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Current = null;
        lastTab = BuildCategory.Stations;
    }

    public bool IsOpen => window != null && window.IsOpen;

    /// <summary>Builds the menu (closed) for this scene, unless it has one.</summary>
    public static BuildMenuWindow Create()
    {
        if (Current != null)
        {
            return Current;
        }

        var root = new GameObject("Build Menu Window");
        root.SetActive(false);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
        root.AddComponent<GraphicRaycaster>();
        var view = root.AddComponent<BuildMenuWindow>();
        view.Build(root.transform);
        root.SetActive(true);
        return view;
    }

    public void Open(BuildPlacer placer)
    {
        builder = placer;
        window.Open();
    }

    public void Close() => window.Close();

    private void OnEnable()
    {
        Current = this;
        PadTabs.Register(this, () => IsOpen, StepTab, () => tabs.ConvertAll(tab => (RectTransform)tab.Root.transform));
    }

    // LB and RB on a controller (PadTabs): the categories shown, in order, round from the last to the first.
    private void StepTab(int direction)
    {
        var showing = tabs.FindAll(tab => tab.Root != null && tab.Root.activeSelf);
        if (showing.Count == 0)
        {
            return;
        }

        int at = showing.FindIndex(tab => tab.Category == shown);
        ShowTab(showing[PadTabs.Next(Mathf.Max(0, at), showing.Count, direction)].Category);
    }

    private void OnDisable()
    {
        PadTabs.Unregister(this);
        if (Current == this)
        {
            Current = null;
        }
    }

    private void Update()
    {
        if (!window.IsOpen)
        {
            return;
        }

        if (builder == null || !BuildPlacer.HasBuildArea)
        {
            window.Close();
            return;
        }

        // What a quest asks to be built glows, breathing: the whole card, not its picture (the user, 2026-11-27: "The whole square icon
        // should glow, not the picture of the building itself").
        Color glow = UIStyle.Current.AccentBright;
        glow.a = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 4f);
        foreach (Card card in cards)
        {
            if (card.Glow != null && card.Glow.enabled)
            {
                card.Glow.color = glow;
            }
        }

        float shownShare = Mathf.Clamp01((Time.unscaledTime - openedAt) / RiseSeconds);
        panel.anchoredPosition = new Vector2(0f, BottomGap - (1f - shownShare) * (1f - shownShare) * RiseUnits);
        if (Time.unscaledTime >= nextRead)
        {
            Read();
        }
    }

    private void OnOpenChanged(bool open)
    {
        if (!open)
        {
            HideTip();
            return;
        }

        if (ActionMenuWindow.Current != null && ActionMenuWindow.Current.IsOpen)
        {
            ActionMenuWindow.Current.Close();
        }

        openedAt = Time.unscaledTime;
        FitTheScreen();
        hint.text = $"Click a building to place it  \u2022  Mouse wheel turns it, Shift for small steps  \u2022  Hold Alt to place freely  \u2022  "
            + $"Right-click cancels  \u2022  {GameInput.KeyLabel(GameInput.Build)} or Esc closes";
        ShowTab(Count(lastTab) > 0 ? lastTab : FirstFilledTab());
    }

    private void FitTheScreen()
    {
        Rect screen = ((RectTransform)transform).rect;
        float fit = Mathf.Min((screen.width - ScreenMargin) / Width, (screen.height - ScreenMargin) / Height);
        panel.localScale = Vector3.one * Mathf.Min(1f, fit);
    }

    private BuildCategory FirstFilledTab()
    {
        foreach (BuildCategory category in Tabs)
        {
            if (Count(category) > 0)
            {
                return category;
            }
        }

        return BuildCategory.Stations;
    }

    private int Count(BuildCategory category)
    {
        if (builder == null)
        {
            return 0;
        }

        if (category == BuildCategory.Manage)
        {
            return builder.AllowsChanges ? ManageCards : 0;
        }

        int count = 0;
        foreach (BuildingDefinition building in builder.Buildable())
        {
            if (BuildCategories.Of(building) == category)
            {
                count++;
            }
        }

        foreach (BuildingDefinition building in builder.KnownNotOpen())
        {
            if (BuildCategories.Of(building) == category)
            {
                count++;
            }
        }

        return count;
    }

    // Upgrade or repair, Move, Take down.
    private const int ManageCards = 3;

    private void ShowTab(BuildCategory category)
    {
        HideTip();
        shown = category;
        lastTab = category;
        foreach (Transform child in grid)
        {
            Destroy(child.gameObject);
        }

        cards.Clear();
        if (category == BuildCategory.Manage)
        {
            if (builder.AllowsChanges)
            {
                AddCard(new Card { ToUpgrade = true, Title = "Upgrade or repair", Line = "Make something better, or bring a ruin back." });
                AddCard(new Card { ToUpgrade = false, Title = "Move", Line = "Pick up something you built and place it again, for free." });
                AddCard(new Card { ToDemolish = true, Title = "Take down", Line = "Remove something you built. Everything it cost comes back." });
            }
        }
        else
        {
            // What goes together stands together: a station's extensions after it, a wall's gate after it (BuildCategories.CompareInTab).
            List<BuildingDefinition> open = builder.Buildable();
            open.RemoveAll(building => BuildCategories.Of(building) != category);
            open.Sort(BuildCategories.CompareInTab);
            foreach (BuildingDefinition building in open)
            {
                AddCard(new Card { Building = building, Title = building.DisplayName });
            }

            // Known but waiting (a building it needs, the rank): after what can be built, locked, saying what for.
            List<BuildingDefinition> waiting = builder.KnownNotOpen();
            waiting.RemoveAll(building => BuildCategories.Of(building) != category);
            waiting.Sort(BuildCategories.CompareInTab);
            foreach (BuildingDefinition building in waiting)
            {
                AddCard(new Card { Building = building, Title = building.DisplayName, Locked = BuildingUnlocks.Missing(building) });
            }
        }

        emptyNote.gameObject.SetActive(cards.Count == 0);
        emptyNote.text = category == BuildCategory.Manage
            ? "Nothing here can be moved or upgraded yet."
            : $"You don't know how to build any {BuildCategories.Name(category).ToLowerInvariant()} yet.\n\n{builder.Guidance}";
        scroll.verticalNormalizedPosition = 1f;
        selected = -1;
        Read();
        Select(cards.Count > 0 ? 0 : -1);
    }

    private void AddCard(Card card)
    {
        UIStyle style = UIStyle.Current;
        int index = cards.Count;
        var go = new GameObject(card.Title, typeof(RectTransform));
        go.transform.SetParent(grid, false);
        // Hearthline 3: a rounded card with a gold rim (bright on the one chosen), lifting under the pointer.
        card.Frame = HearthKit.Sliced(go.AddComponent<Image>(), style.Card, 1.3f);
        var button = go.AddComponent<Button>();
        button.targetGraphic = card.Frame;
        HearthKit.Tint(button);
        button.onClick.AddListener(() => Choose(index));
        UIHighlight.On(go);
        card.Rim = HearthKit.Rim((RectTransform)go.transform, 0.25f, 1.3f);
        var focus = go.AddComponent<BuildMenuCard>();
        focus.Index = index;
        focus.Focused += c =>
        {
            Select(c.Index);
            ShowTip(c.Index);
        };
        focus.Left += c =>
        {
            if (tipFor == c.Index)
            {
                HideTip();
            }
        };

        if (card.Building != null && card.Building.Icon != null)
        {
            card.Icon = At("Icon", go.transform, (CardSize - 96f) * 0.5f, 10f, 96f, 96f).gameObject.AddComponent<Image>();
            card.Icon.sprite = card.Building.Icon;
            card.Icon.preserveAspect = true;
            card.Icon.raycastTarget = false;
        }
        else if (card.Building == null && style.Icon(ManageIcon(card)) != null)
        {
            // The Manage cards' marks from the kit (Hearthline 3), where text glyphs stood.
            card.Icon = HearthKit.Icon(go.transform, ManageIcon(card), (CardSize - 70f) * 0.5f, 22f, 70f);
        }
        else
        {
            TMP_Text glyph = Label("Glyph", go.transform, 0f, 10f, CardSize, 96f, 54f, style.Accent, TextAlignmentOptions.Center);
            glyph.text = card.Building != null ? Initials(card.Title) : ManageGlyph(card);
        }

        card.Name = Label("Name", go.transform, 6f, 106f, CardSize - 12f, 24f, 17f, style.Text, TextAlignmentOptions.Center);
        card.Name.text = card.Title;
        Shrink(card.Name, 12f);
        // Whether it can be built now, and if not the first thing short; every cost is in the details beside.
        card.Cost = Label("State", go.transform, 6f, 128f, CardSize - 12f, 20f, 14f, style.Muted, TextAlignmentOptions.Center);
        card.Cost.text = "";
        Shrink(card.Cost, 11f);
        cards.Add(card);
    }

    // A bright rim just outside the card's own, over everything on it, with a soft halo: the card glows, its picture is left as it is.
    private static Image CardGlow(RectTransform card)
    {
        UIStyle style = UIStyle.Current;
        RectTransform ring = CodeUI.Stretch("Quest Glow", card);
        ring.offsetMin = new Vector2(-GlowSpread, -GlowSpread);
        ring.offsetMax = new Vector2(GlowSpread, GlowSpread);
        Image glow = HearthKit.Sliced(ring.gameObject.AddComponent<Image>(), style.CardRim, 1.3f);
        glow.raycastTarget = false;
        glow.color = style.AccentBright;
        var halo = ring.gameObject.AddComponent<Outline>();
        halo.effectDistance = new Vector2(2f, -2f);
        halo.effectColor = HearthKit.Faded(style.AccentBright, 0.5f);
        ring.SetAsLastSibling();
        return glow;
    }

    private const float GlowSpread = 4f;

    // The Manage cards' marks: up for upgrade, a cross for taking down, arrows for moving.
    private static string ManageGlyph(Card card) => card.ToDemolish ? "×" : card.ToUpgrade ? "▲" : "⇄";

    // The same as kit icons: a star for raising it, an axe for taking it down, a wheel for moving it.
    private static string ManageIcon(Card card) => card.ToDemolish ? "Axe" : card.ToUpgrade ? "Star" : "Wheel";

    // Each tab's kit mark beside its name.
    private static string TabIcon(BuildCategory category)
    {
        switch (category)
        {
            case BuildCategory.Stations: return "Hammer";
            case BuildCategory.Walls: return "Fence";
            case BuildCategory.Structures: return "House";
            case BuildCategory.Defence: return "Sword";
            case BuildCategory.Decorations: return "Bench";
            default: return "Wheel";
        }
    }

    private static void Shrink(TMP_Text text, float smallest)
    {
        text.fontSizeMax = text.fontSize;
        text.fontSizeMin = smallest;
        text.enableAutoSizing = true;
    }

    private static QuestLog QuestsHere() => QuestManager.Current != null ? QuestManager.Current.Log : GameSession.Quests;

    private static string Initials(string title) => string.IsNullOrEmpty(title) ? "?" : title.Substring(0, 1).ToUpperInvariant();

    // Affordability changes as the player gathers, so cards and details are re-read while open.
    private void Read()
    {
        nextRead = Time.unscaledTime + ReadSeconds;
        UIStyle style = UIStyle.Current;
        MaterialPool pool = builder != null ? MaterialPool.For(builder.gameObject) : null;
        foreach (Tab tab in tabs)
        {
            int count = Count(tab.Category);
            bool on = tab.Category == shown;
            tab.Root.SetActive(tab.Category != BuildCategory.Manage || builder.AllowsChanges);
            string name = HearthKit.InlineIcon(TabIcon(tab.Category)) + " " + BuildCategories.Name(tab.Category);
            tab.Label.text = count > 0 ? $"{name}  <color=#{ColorUtility.ToHtmlStringRGB(on ? style.Accent : style.Muted)}><size=85%>{count}</size></color>"
                : name;
            tab.Label.color = on ? style.AccentBright : count > 0 ? style.Text : style.Inactive;
            tab.Label.fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
            tab.Fill.color = on ? Color.Lerp(style.Inset, style.AccentDeep, 0.55f) : style.Inset;
            tab.Rim.color = on ? style.Accent : HearthKit.Faded(style.Accent, 0.3f);
        }

        for (int i = 0; i < cards.Count; i++)
        {
            Card card = cards[i];
            if (card.Locked != null && card.Building != null)
            {
                // A Workshop finished while the menu is open: the card opens.
                card.Locked = BuildingUnlocks.IsOpen(card.Building) ? null : BuildingUnlocks.Missing(card.Building);
            }

            if (card.Locked != null)
            {
                card.Affordable = false;
                card.Missing = card.Locked;
            }
            else if (card.Building != null && pool != null)
            {
                card.Affordable = pool.CanAfford(card.Building.ConstructionCost, card.Building.ConstructionItems, out card.Missing);
            }

            bool wanted = card.Building != null && QuestsHere() != null && QuestsHere().WantsBuilt(card.Building);
            if (wanted && card.Glow == null)
            {
                card.Glow = CardGlow((RectTransform)card.Frame.transform);
            }

            if (card.Glow != null)
            {
                card.Glow.enabled = wanted;
            }

            if (card.Icon != null)
            {
                // A building's painting is shown as painted; a Manage card's kit mark keeps the kit's gold.
                card.Icon.color = card.Building == null ? HearthKit.IconColour(ManageIcon(card))
                    : card.Affordable ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            }

            // What can't be built yet goes grey; what it is short of in red under it.
            // A name stays readable when it can't be built yet: its picture dims and its need says why (review 2026-11-28: grey on
            // brown read at about 2.5:1).
            card.Name.color = card.Affordable ? style.Text : style.Muted;
            card.Cost.text = card.Building == null ? "" : card.Locked != null ? "Locked" : card.Affordable ? "Can build" : Short(card.Building, pool);
            card.Cost.color = card.Locked != null ? style.Warning : card.Affordable ? style.Good : style.Danger;
            Paint(card, i == selected);
        }

        DrawDetails(pool);
    }

    private void Paint(Card card, bool on)
    {
        UIStyle style = UIStyle.Current;
        // Only a little lit, the rim carries it: a grey name (what can't be built yet) must still read on it.
        card.Frame.color = on ? Color.Lerp(style.Inset, style.AccentDeep, 0.2f) : style.Inset;
        card.Rim.color = on ? style.Accent : HearthKit.Faded(style.Accent, 0.25f);
    }

    private void Select(int index)
    {
        if (index == selected && index >= 0)
        {
            return;
        }

        selected = index;
        for (int i = 0; i < cards.Count; i++)
        {
            Paint(cards[i], i == selected);
        }

        DrawDetails(builder != null ? MaterialPool.For(builder.gameObject) : null);
    }

    private void DrawDetails(MaterialPool pool)
    {
        UIStyle style = UIStyle.Current;
        Card card = selected >= 0 && selected < cards.Count ? cards[selected] : null;
        bool any = card != null;
        detailName.gameObject.SetActive(any);
        detailKind.gameObject.SetActive(any);
        detailTags.gameObject.SetActive(any);
        detailText.gameObject.SetActive(any);
        costHeading.gameObject.SetActive(any && card.Building != null);
        if (!any || card.Building == null)
        {
            ShowCosts(null, pool);
        }

        buildButton.gameObject.SetActive(any);
        detailFrame.gameObject.SetActive(any);
        detailIcon.gameObject.SetActive(any && (card.Building != null ? card.Building.Icon != null : style.Icon(ManageIcon(card)) != null));
        detailGlyph.gameObject.SetActive(any && !detailIcon.gameObject.activeSelf);
        if (!any)
        {
            return;
        }

        detailName.text = card.Title;
        if (card.Building == null)
        {
            detailGlyph.text = ManageGlyph(card);
            detailIcon.sprite = style.Icon(ManageIcon(card));
            detailIcon.color = HearthKit.IconColour(ManageIcon(card));
            detailKind.text = "Manage";
            detailTags.text = "";
            detailText.text = card.ToDemolish
                ? "Click a building you have built to take it down. What it cost, its upgrades too, comes back to your bag (or your chests when the bag is full), less what mending any damage would take; its modules wait in store. Empty a chest first."
                : card.ToUpgrade
                ? "Click a building you have built to see what its next tier costs and brings and to fit its modules, or walk up to a ruin to repair it."
                : "Click a building you have built to pick it up, then place it somewhere else. Moving costs nothing.";
            buildLabel.text = "Choose a building";
            buildButton.interactable = true;
            return;
        }

        BuildingDefinition building = card.Building;
        detailIcon.sprite = building.Icon;
        detailIcon.color = Color.white;
        detailGlyph.text = Initials(building.DisplayName);
        detailKind.text = BuildCategories.Name(BuildCategories.Of(building));
        detailTags.text = Tags(building, style);
        detailText.text = (string.IsNullOrWhiteSpace(building.Description) ? "" : building.Description) + MadeAt(building, pool, style);
        costHeading.text = building.PlaceInLines ? "COST, EACH PIECE" : "COST";
        ShowCosts(building, pool);
        if (card.Locked != null)
        {
            detailText.text += $"\n\n<color={style.WarningHex}>{card.Locked}</color>";
            buildButton.interactable = false;
            buildLabel.text = "Locked";
            return;
        }

        // Short of it, a building that takes work can still be laid out as a plan, to be paid when its materials are home.
        bool plan = !card.Affordable && BuildPlacer.CanPlan(building);
        buildButton.interactable = card.Affordable || plan;
        buildLabel.text = card.Affordable ? "Build" : plan ? "Lay out a plan" : "Not enough materials";
    }

    /// <summary>
    /// Where a material the player is short of is made, from the recipes they know: "Stone Block: Workshop, 4 Grey Stone → 2". A
    /// cost never names a material without saying where it comes from (the user, 2026-11-15: the altar asked for stone blocks and
    /// nothing said how to make them). Empty when nothing is short or nothing known makes it.
    /// </summary>
    public static string MadeAt(BuildingDefinition building, MaterialPool pool, UIStyle style)
    {
        PlayerCrafting crafting = Player.Current != null ? Player.Current.GetComponent<PlayerCrafting>() : null;
        if (building == null || crafting == null)
        {
            return "";
        }

        var lines = new List<string>();
        foreach (ItemAmount cost in building.ConstructionItems)
        {
            if (cost.Item == null || cost.Amount <= 0 || (pool != null && pool.Have(cost.Item) >= cost.Amount))
            {
                continue;
            }

            string ways = WaysToMake(cost.Item, crafting);
            lines.Add($"{cost.Item.DisplayName}: {(ways.Length > 0 ? ways : NotYetMade(cost.Item, crafting))}");
        }

        if (lines.Count == 0)
        {
            return "";
        }

        string muted = ColorUtility.ToHtmlStringRGB(style.Muted);
        return $"\n<size=85%><color=#{muted}>" + string.Join("\n", lines) + "</color></size>";
    }

    /// <summary>"Workshop, 4 Grey Stone → 2" for each known recipe that makes the item, joined with "or". Empty when none does.</summary>
    public static string WaysToMake(ItemDefinition item, PlayerCrafting crafting)
    {
        var ways = new List<string>();
        foreach (RecipeDefinition recipe in crafting.Recipes)
        {
            if (recipe == null || recipe.Output != item || !crafting.IsKnown(recipe))
            {
                continue;
            }

            var inputs = new List<string>();
            foreach (ItemAmount input in recipe.ItemCost)
            {
                if (input.Item != null)
                {
                    inputs.Add($"{input.Amount} {input.Item.DisplayName}");
                }
            }

            foreach (ResourceAmount input in recipe.ResourceCost)
            {
                if (input.Resource != null)
                {
                    inputs.Add($"{input.Amount} {input.Resource.DisplayName}");
                }
            }

            string where = recipe.IsHandcrafted ? "by hand" : recipe.Station.DisplayName();
            ways.Add($"{where}, {string.Join(" + ", inputs)} → {recipe.OutputAmount}");
        }

        return string.Join(" or ", ways);
    }

    /// <summary>Where an item no known recipe makes comes from (review 2026-11-16: a Life Orb or an unlearned Stone Block said
    /// nothing): the station of a recipe not learned yet, or else that it is found, not made.</summary>
    public static string NotYetMade(ItemDefinition item, PlayerCrafting crafting)
    {
        foreach (RecipeDefinition recipe in crafting.Recipes)
        {
            if (recipe != null && recipe.Output == item)
            {
                string where = recipe.IsHandcrafted ? "by hand" : $"at {recipe.Station.WithArticle()}";
                return $"made {where}, once you learn how";
            }
        }

        return "not made: found on raids or gathered";
    }

    private static string Tags(BuildingDefinition building, UIStyle style)
    {
        var tags = new List<string>();
        if (building.Renown > 0) tags.Add($"+{building.Renown} renown");
        if (building.PlaceInLines) tags.Add("drag to build a line");
        if (building.YardDepth > 0f) tags.Add("needs clear ground in front");
        if (building.MaxLevel > 1) tags.Add($"{building.MaxLevel} levels");
        return string.Join("   \u2022   ", tags);
    }

    // Each cost as a row with its picture, what the player has against what it takes (green when enough, red when not);
    // past three they go in two columns.
    private void ShowCosts(BuildingDefinition building, MaterialPool pool)
    {
        UIStyle style = UIStyle.Current;
        var shownCosts = new List<(string name, Sprite icon, int need, int have)>();
        if (building != null)
        {
            foreach (ResourceAmount cost in building.ConstructionCost)
            {
                if (cost.Resource != null && cost.Amount > 0)
                {
                    shownCosts.Add((cost.Resource.DisplayName, cost.Resource.Icon, cost.Amount, pool != null ? pool.Have(cost.Resource) : 0));
                }
            }

            foreach (ItemAmount cost in building.ConstructionItems)
            {
                if (cost.Item != null && cost.Amount > 0)
                {
                    shownCosts.Add((cost.Item.DisplayName, cost.Item.Icon, cost.Amount, pool != null ? pool.Have(cost.Item) : 0));
                }
            }
        }

        costNone.gameObject.SetActive(building != null && shownCosts.Count == 0);
        bool twoColumns = shownCosts.Count > 3;
        float columnWidth = twoColumns ? (DetailWidth - 16f) * 0.5f : DetailWidth;
        for (int i = 0; i < Mathf.Max(costRows.Count, shownCosts.Count); i++)
        {
            if (i >= costRows.Count)
            {
                costRows.Add(MakeCostRow(i));
            }

            CostRow row = costRows[i];
            bool used = i < shownCosts.Count && i < CostRowsShown;
            row.Root.SetActive(used);
            if (!used)
            {
                continue;
            }

            var (name, icon, need, have) = shownCosts[i];
            int column = twoColumns ? i / 3 : 0;
            int line = twoColumns ? i % 3 : i;
            var rect = (RectTransform)row.Root.transform;
            rect.anchoredPosition = new Vector2(DetailLeft + column * (columnWidth + 16f), -(CostTop + line * CostRowHeight));
            rect.sizeDelta = new Vector2(columnWidth, CostRowHeight);
            row.Amount.rectTransform.anchoredPosition = new Vector2(columnWidth - 90f, 0f);
            row.Name.rectTransform.sizeDelta = new Vector2(columnWidth - 30f - 92f, CostRowHeight);
            row.Icon.sprite = icon;
            row.Icon.enabled = icon != null;
            row.Name.text = name;
            row.Name.color = have >= need ? style.Text : style.Muted;
            string colour = ColorUtility.ToHtmlStringRGB(have >= need ? style.Good : style.Danger);
            row.Amount.text = $"<color=#{colour}>{have}</color><color=#{ColorUtility.ToHtmlStringRGB(style.Muted)}> / {need}</color>";
        }
    }

    private const float CostRowHeight = 24f;
    private const int CostRowsShown = 6;
    private float CostTop => GridTop + 10f + 120f + 106f;

    private CostRow MakeCostRow(int index)
    {
        UIStyle style = UIStyle.Current;
        RectTransform rect = At("Cost " + index, panel, DetailLeft, CostTop, DetailWidth, CostRowHeight);
        var row = new CostRow { Root = rect.gameObject };
        row.Icon = At("Icon", rect, 0f, 1f, 22f, 22f).gameObject.AddComponent<Image>();
        row.Icon.preserveAspect = true;
        row.Icon.raycastTarget = false;
        row.Name = Label("Name", rect, 30f, 0f, DetailWidth - 122f, CostRowHeight, 17f, style.Text);
        row.Amount = Label("Amount", rect, DetailWidth - 90f, 0f, 90f, CostRowHeight, 17f, style.Text, TextAlignmentOptions.Right);
        return row;
    }

    // "Needs 8 Sticks", and "+2" when two more things are short as well.
    private static string Short(BuildingDefinition building, MaterialPool pool)
    {
        if (pool == null)
        {
            return "";
        }

        string first = null;
        int more = 0;
        foreach (ResourceAmount cost in building.ConstructionCost)
        {
            if (cost.Resource != null && pool.Have(cost.Resource) < cost.Amount)
            {
                if (first == null) first = $"Needs {cost.Amount - pool.Have(cost.Resource)} {cost.Resource.DisplayName}";
                else more++;
            }
        }

        foreach (ItemAmount cost in building.ConstructionItems)
        {
            if (cost.Item != null && pool.Have(cost.Item) < cost.Amount)
            {
                if (first == null) first = $"Needs {cost.Amount - pool.Have(cost.Item)} {cost.Item.DisplayName}";
                else more++;
            }
        }

        return first == null ? "" : more > 0 ? $"{first} +{more}" : first;
    }

    private void Choose(int index)
    {
        if (index < 0 || index >= cards.Count || builder == null)
        {
            return;
        }

        Card card = cards[index];
        if (card.Building == null)
        {
            window.Close();
            if (card.ToDemolish)
            {
                builder.PickToDemolish();
            }
            else
            {
                builder.PickBuilding(card.ToUpgrade);
            }

            return;
        }

        if (card.Locked != null)
        {
            Select(index);
            GameMessages.Post($"The {card.Building.DisplayName} isn't open yet. {card.Locked}", MessageKind.Warning);
            return;
        }

        if (!card.Affordable && !BuildPlacer.CanPlan(card.Building))
        {
            Select(index);
            GameMessages.Post($"Not enough for the {card.Building.DisplayName}: {card.Missing}", MessageKind.Warning);
            return;
        }

        window.Close();
        builder.Place(card.Building);
    }

    private void Build(Transform root)
    {
        UIStyle style = UIStyle.Current;
        RectTransform content = Stretch("Content", root);

        panel = Box("Panel", content, new Vector2(0.5f, 0f), new Vector2(Width, Height), new Vector2(0f, BottomGap));
        panel.pivot = new Vector2(0.5f, 0f);
        panel.gameObject.AddComponent<Image>();
        panel.gameObject.AddComponent<Outline>().effectDistance = new Vector2(1f, -1f);
        panel.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Window);

        TMP_Text kicker = Label("Kicker", panel, Margin, 20f, 130f, 30f, 22f, style.Accent);
        kicker.text = "BUILD";
        kicker.characterSpacing = 12f;
        for (int i = 0; i < Tabs.Length; i++)
        {
            BuildTab(Tabs[i], TabsLeft + i * (TabWidth + 8f), style);
        }

        Hairline(panel, Margin, 62f, Width - Margin * 2f, 1f, style);
        BuildGrid(style);
        Hairline(panel, DetailLeft - 20f, GridTop + 4f, 1f, Height - GridTop - 24f, style);
        BuildDetails(style);
        hint = Label("Hint", panel, Margin, GridTop + GridHeight + 18f, GridWidth, 24f, 15f, style.Muted);
        BuildTooltip(content, style);

        window = root.gameObject.AddComponent<UIWindow>();
        window.Configure(UIWindowId.Build, content.gameObject);
        window.OpenChanged += OnOpenChanged;
    }

    // ----- What a building does, on hover (BuildingFacts; the user, 2026-11-30) -----

    private ItemTooltipView tooltip;
    private RectTransform tipPanel;
    private RectTransform tipArea;
    private int tipFor = -1;

    // The game's tooltip, over the whole screen rather than the panel, so it can stand above the cards.
    private void BuildTooltip(RectTransform content, UIStyle style)
    {
        var holder = new GameObject("Tooltip Holder", typeof(RectTransform));
        holder.SetActive(false);
        holder.transform.SetParent(content, false);
        tipArea = content;
        tipPanel = Box("Tooltip", content, new Vector2(0.5f, 0.5f), new Vector2(400f, 100f), Vector2.zero);
        tipPanel.pivot = new Vector2(0f, 0f);
        tipPanel.gameObject.AddComponent<Image>().raycastTarget = false;
        tipPanel.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Window);
        var layout = tipPanel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(14, 14, 10, 12);
        layout.spacing = 4f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        tipPanel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        TMP_Text title = Paragraph("Title", tipPanel, 0f, 0f, 372f, 28f, 19f, style.Text);
        TMP_Text body = Paragraph("Body", tipPanel, 0f, 0f, 372f, 28f, 16f, style.Text);
        tooltip = holder.AddComponent<ItemTooltipView>();
        tooltip.Configure(tipPanel, title, body);
        holder.SetActive(true);
    }

    /// <summary>The words the hover shows for <paramref name="building"/>: its kind, then a line for each thing it does, then its
    /// description in small type. Public for the tests.</summary>
    public static string TipBody(BuildingDefinition building, UIStyle style)
    {
        var text = new System.Text.StringBuilder(BuildCategories.Name(BuildCategories.Of(building)));
        foreach (string line in BuildingFacts.Of(building, ContentDatabase.Current, YardSettings.Current != null ? YardSettings.Current.Roles : null))
        {
            text.Append($"\n<color={style.AccentHex}>•</color> {line}");
        }

        if (!string.IsNullOrWhiteSpace(building.Description))
        {
            text.Append($"\n\n<size=90%><color=#{ColorUtility.ToHtmlStringRGB(style.Muted)}>{building.Description}</color></size>");
        }

        return text.ToString();
    }

    private void ShowTip(int index)
    {
        Card card = index >= 0 && index < cards.Count ? cards[index] : null;
        if (tooltip == null || card == null)
        {
            HideTip();
            return;
        }

        UIStyle style = UIStyle.Current;
        tipFor = index;
        if (card.Building != null)
        {
            string locked = card.Locked != null ? $"\n\n<color={style.WarningHex}>{card.Locked}</color>" : "";
            tooltip.Show(card.Building.DisplayName, style.Text, TipBody(card.Building, style) + locked, card.Building.Icon);
        }
        else
        {
            tooltip.Show(card.Title, style.Text, card.Line);
        }

        // Above the card, its left edges lined up; kept on the screen.
        var cardRect = (RectTransform)card.Frame.transform;
        var corners = new Vector3[4];
        cardRect.GetWorldCorners(corners);
        Vector2 at = tipArea.InverseTransformPoint(corners[1]);
        Rect area = tipArea.rect;
        Vector2 size = tipPanel.rect.size;
        at.y += 10f;
        at.x = Mathf.Clamp(at.x, area.xMin + 8f, area.xMax - size.x - 8f);
        at.y = Mathf.Min(at.y, area.yMax - size.y - 8f);
        tipPanel.anchorMin = tipPanel.anchorMax = new Vector2(0.5f, 0.5f);
        tipPanel.anchoredPosition = at;
    }

    private void HideTip()
    {
        tipFor = -1;
        if (tooltip != null)
        {
            tooltip.Hide();
        }
    }

    private void BuildTab(BuildCategory category, float x, UIStyle style)
    {
        RectTransform rect = At(category + " Tab", panel, x, 14f, TabWidth, 40f);
        Image fill = HearthKit.Sliced(rect.gameObject.AddComponent<Image>(), style.Card, 1.4f);
        Image rim = HearthKit.Rim(rect, 0.3f, 1.4f);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = fill;
        HearthKit.Tint(button);
        UIHighlight.On(rect.gameObject);
        button.onClick.AddListener(() => ShowTab(category));
        TMP_Text label = Label("Label", rect, 8f, 0f, TabWidth - 16f, 40f, 19f, style.Text, TextAlignmentOptions.Center);
        style.Title(label);
        Shrink(label, 14f);
        tabs.Add(new Tab { Category = category, Root = rect.gameObject, Label = label, Fill = fill, Rim = rim });
    }

    private void BuildGrid(UIStyle style)
    {
        RectTransform area = At("Grid", panel, Margin, GridTop + 6f, GridWidth, GridHeight);
        scroll = area.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;
        area.gameObject.AddComponent<RectMask2D>();
        // A transparent graphic lets the wheel scroll over the gaps between cards.
        area.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f);

        grid = At("Cards", area, 0f, 0f, GridWidth, GridHeight);
        var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(CardSize, CardSize);
        layout.spacing = new Vector2(CardGap, CardGap);
        layout.padding = new RectOffset(4, 4, 4, 4);
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = 6;
        var fitter = grid.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = grid;
        scroll.viewport = area;
        // Two rows show at once; a thumb and chevrons say there are more (the user, 2026-12-05).
        KitScrollHint.On(scroll);

        emptyNote = Paragraph("Empty", area, 20f, 30f, GridWidth - 40f, GridHeight - 60f, 19f, style.Muted);
    }

    private void BuildDetails(UIStyle style)
    {
        const float icon = 120f;
        float top = GridTop + 10f;
        // The picture in a gold-framed card, as the tooltip's.
        detailFrame = HearthKit.Card(panel, "Icon Frame", DetailLeft, top, icon, icon, 0.7f);
        detailIcon = At("Icon", panel, DetailLeft + 8f, top + 8f, icon - 16f, icon - 16f).gameObject.AddComponent<Image>();
        detailIcon.preserveAspect = true;
        detailIcon.raycastTarget = false;
        detailGlyph = Label("Glyph", panel, DetailLeft, top, icon, icon, 64f, style.Accent, TextAlignmentOptions.Center);
        float textLeft = DetailLeft + icon + 18f;
        float textWidth = DetailWidth - icon - 18f;
        detailName = Label("Name", panel, textLeft, top + 6f, textWidth, 44f, 32f, style.Text);
        style.Title(detailName);
        detailKind = Label("Kind", panel, textLeft, top + 52f, textWidth, 24f, 17f, style.Muted);
        detailTags = Paragraph("Tags", panel, textLeft, top + 78f, textWidth, 44f, 15f, style.Accent);
        detailText = Paragraph("Description", panel, DetailLeft, top + icon + 12f, DetailWidth, 70f, 17f, style.Text);
        costHeading = Label("Cost Heading", panel, DetailLeft, top + icon + 86f, DetailWidth, 22f, 15f, style.Accent);
        costHeading.characterSpacing = 6f;
        costNone = Label("Free", panel, DetailLeft, CostTop, DetailWidth, CostRowHeight, 17f, style.Good);
        costNone.text = "Free";
        buildLabel = AddButton("Build", panel, DetailLeft, Height - 66f, DetailWidth, UIRole.Kind.PrimaryButton,
            () => Choose(selected), out buildButton);
    }
}
