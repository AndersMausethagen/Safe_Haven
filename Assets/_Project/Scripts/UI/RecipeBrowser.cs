using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Choosing and making recipes, the same in the bag (B) and at every station: tabs by what recipes make and a Can Make
/// filter over a list of named rows, and beside it the selected recipe with what it does, each material against what is
/// held, how many the player already owns, and the buttons to make one or as many as possible. A right-click or
/// double-click on a row makes one straight away. A shortage of materials is the everyday state of most of a list, so it
/// stays quiet and what can be made stands out. It reads and makes through an IRecipeMaker; the rules stay in
/// PlayerCrafting and StationCrafting. A finer make shares its item's row, picked by a chip on the row (RecipeBrowser.Choices).
/// Built by Safe Haven › Setup › UI › Build Recipe Browsers.
/// </summary>
public sealed partial class RecipeBrowser : MonoBehaviour
{
    [Header("List")]
    [Tooltip("Parent for the tab buttons. Should have a horizontal layout group.")]
    [SerializeField] private RectTransform tabBar;
    [Tooltip("A hidden button copied for each tab: a label and a line under it (the child called Line) that marks the open tab.")]
    [SerializeField] private Button tabTemplate;
    [Tooltip("Switches the list to what can be made now. Built like a tab.")]
    [SerializeField] private Button canMakeButton;
    [Tooltip("Parent for the rows. Should be a ScrollRect's content with a layout group.")]
    [SerializeField] private RectTransform list;
    [SerializeField] private RecipeRowView rowPrefab;
    [Tooltip("Shown when the list is empty.")]
    [SerializeField] private TMP_Text emptyLabel;

    [Header("Selected recipe")]
    [SerializeField] private GameObject selectedPanel;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameLabel;
    [Tooltip("Where it is made and how long it takes.")]
    [SerializeField] private TMP_Text infoLabel;
    [Tooltip("Inside a ScrollRect: gear with many bonuses says more than fits.")]
    [SerializeField] private TMP_Text descriptionLabel;
    [Tooltip("Parent for the material rows. Should have a vertical layout group.")]
    [SerializeField] private RectTransform costList;
    [SerializeField] private RecipeCostRow costTemplate;
    [Tooltip("What stands in the way of the recipe, or else how many the player already owns.")]
    [SerializeField] private TMP_Text problemLabel;
    [SerializeField] private Button makeButton;
    [SerializeField] private Button makeAllButton;

    private readonly List<Button> tabButtons = new List<Button>();
    private readonly List<RecipeRowView> rows = new List<RecipeRowView>();
    private readonly List<RecipeCostRow> costRows = new List<RecipeCostRow>();
    private readonly List<RecipeDefinition> here = new List<RecipeDefinition>();
    private readonly HashSet<RecipeDefinition> elsewhere = new HashSet<RecipeDefinition>();
    private List<RecipeDefinition> shown = new List<RecipeDefinition>();
    private List<RecipeTabs.Tab> tabs = new List<RecipeTabs.Tab>();
    private IRecipeMaker maker;
    private string activeTab;
    private bool onlyMakeable;
    private RecipeDefinition selected;
    private RecipeDefinition described;
    private string emptyText;
    private bool wired;

    /// <summary>Raised after something was made, so the window can show its effects.</summary>
    public event Action Made;

    /// <summary>
    /// Fills the browser. <paramref name="recipes"/> are made through <paramref name="source"/>; the known recipes made
    /// somewhere else go in <paramref name="madeElsewhere"/> and get a tab of their own, to plan with.
    /// </summary>
    public void Show(IRecipeMaker source, IEnumerable<RecipeDefinition> recipes, IEnumerable<RecipeDefinition> madeElsewhere = null)
    {
        Wire();
        maker = source;
        described = null;
        here.Clear();
        here.AddRange(recipes);
        elsewhere.Clear();
        tabs = RecipeTabs.Build(here);
        if (madeElsewhere != null)
        {
            var away = new RecipeTabs.Tab(RecipeTabs.Stations);
            foreach (RecipeDefinition recipe in madeElsewhere)
            {
                away.Recipes.Add(recipe);
                elsewhere.Add(recipe);
            }

            if (away.Recipes.Count > 0)
            {
                tabs.Add(away);
            }
        }

        if (TabNamed(activeTab) == null)
        {
            activeTab = tabs.Count > 0 ? tabs[0].Label : null;
        }

        BuildTabButtons();
        Refresh();
    }

    /// <summary>Redraws what can be made from what the player holds now.</summary>
    /// <summary>The scrolled area the rows are in (null when the list isn't in a ScrollRect).</summary>
    public RectTransform ListArea
    {
        get
        {
            ScrollRect scroll = list != null ? list.GetComponentInParent<ScrollRect>(true) : null;
            return scroll != null ? (RectTransform)scroll.transform : null;
        }
    }

    public void Refresh()
    {
        if (maker == null)
        {
            return;
        }

        Wire();
        RefreshFilter();
        RefreshList();
        RefreshSelected();
        RefreshKit();
    }

    // Children of a closed window wake late, after their window has already filled them.
    private void Wire()
    {
        if (wired)
        {
            return;
        }

        wired = true;
        emptyText = emptyLabel.text;
        tabTemplate.gameObject.SetActive(false);
        costTemplate.gameObject.SetActive(false);
        canMakeButton.onClick.AddListener(() =>
        {
            onlyMakeable = !onlyMakeable;
            Refresh();
        });
        makeButton.onClick.AddListener(() => Make(selected, AmountToMake));
        BuildKit();
        makeAllButton.onClick.AddListener(() => Make(selected, maker.HowMany(selected)));
        BuildTrackButton();
    }

    // Track: the recipe's costs go to the quest list, had against needed, on raids too (UI gap F1, the UI review of 2026-12-07; Valheim's
    // and WoW's tracked recipes). A copy of the Make-all button, over the amount row.
    private Button trackButton;
    private TMP_Text trackLabel;

    private void BuildTrackButton()
    {
        if (makeAllButton == null || trackButton != null)
        {
            return;
        }

        trackButton = Instantiate(makeAllButton, makeAllButton.transform.parent);
        trackButton.name = "Track Button";
        trackButton.onClick = new Button.ButtonClickedEvent();
        trackButton.onClick.AddListener(() =>
        {
            TrackedCosts.Track(selected, !TrackedCosts.IsTracked(selected));
            RefreshSelected();
        });
        var rect = (RectTransform)trackButton.transform;
        rect.SetParent(costList != null ? costList.parent : makeAllButton.transform.parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(1f, 0f);
        rect.sizeDelta = new Vector2(150f, 32f);
        trackLabel = trackButton.GetComponentInChildren<TMP_Text>();
        if (trackLabel != null)
        {
            trackLabel.enableAutoSizing = true;
            trackLabel.fontSizeMin = 12f;
            trackLabel.fontSizeMax = 17f;
        }
    }

    private readonly Vector3[] costCorners = new Vector3[4];

    // At the right end of the Needs heading's row, just over the cost list (it covered a cost row from below).
    private void PlaceTrackButton()
    {
        if (trackButton == null || costList == null)
        {
            return;
        }

        costList.GetWorldCorners(costCorners);
        var rect = (RectTransform)trackButton.transform;
        rect.position = costCorners[1] + (costCorners[2] - costCorners[1]) + Vector3.up * (4f * rect.lossyScale.y);
    }

    private void Make(RecipeDefinition recipe, int count)
    {
        if (maker != null && recipe != null && !elsewhere.Contains(recipe))
        {
            int waiting = maker.Waiting(recipe);
            int could = maker.HowMany(recipe);
            if (count <= 0 || could <= 0)
            {
                // Nothing to make with: the button says no rather than doing nothing.
                UIMotion.Shake(makeButton.transform);
                return;
            }

            maker.Make(recipe, count);
            UIMotion.Punch(icon.transform, 0.18f, 0.4f);
            UIMotion.Flash(icon, Color.white, 0.35f);
            int queued = maker.Waiting(recipe) - waiting;
            if (queued > 0 && recipe.Output != null)
            {
                CraftFeedback.ShowQueued(recipe.Output, queued * recipe.OutputAmount);
            }

            Made?.Invoke();
            Refresh();
        }
    }

    // ----- Tabs -----

    private RecipeTabs.Tab TabNamed(string label)
    {
        foreach (RecipeTabs.Tab tab in tabs)
        {
            if (tab.Label == label)
            {
                return tab;
            }
        }

        return null;
    }

    private void BuildTabButtons()
    {
        // A single tab says nothing, so the bar only shows with two or more.
        int shownTabs = tabs.Count > 1 ? tabs.Count : 0;
        while (tabButtons.Count < shownTabs)
        {
            Button button = Instantiate(tabTemplate, tabBar);
            int index = tabButtons.Count;
            button.onClick.AddListener(() => SelectTab(index));
            tabButtons.Add(button);
        }

        for (int i = 0; i < tabButtons.Count; i++)
        {
            bool used = i < shownTabs;
            tabButtons[i].gameObject.SetActive(used);
            if (used)
            {
                tabButtons[i].name = "Tab " + tabs[i].Label;
                tabButtons[i].GetComponentInChildren<TMP_Text>().text = tabs[i].Label;
            }
        }

        PaintTabs();
    }

    // LB and RB on a controller (PadTabs) turn the categories, in the bag and at a station.
    private void OnEnable() => PadTabs.Register(this, () => isActiveAndEnabled && tabs.Count > 1,
        direction => SelectTab(PadTabs.Next(Mathf.Max(0, tabs.FindIndex(tab => tab.Label == activeTab)), tabs.Count, direction)),
        () => tabButtons.ConvertAll(button => (RectTransform)button.transform));

    private void OnDisable() => PadTabs.Unregister(this);

    private void SelectTab(int index)
    {
        if (index >= 0 && index < tabs.Count)
        {
            activeTab = tabs[index].Label;
            PaintTabs();
            Refresh();
        }
    }

    private void PaintTabs()
    {
        for (int i = 0; i < tabButtons.Count && i < tabs.Count; i++)
        {
            Paint(tabButtons[i], tabs[i].Label == activeTab);
        }
    }

    private static void Paint(Button tab, bool on)
    {
        // The tab answers the pointer too (brightens under it), so it paints itself.
        UITabHover hover = tab.GetComponent<UITabHover>();
        if (hover == null)
        {
            hover = tab.gameObject.AddComponent<UITabHover>();
        }

        hover.SetOpen(on);
    }

    private void RefreshFilter()
    {
        canMakeButton.GetComponentInChildren<TMP_Text>().text = $"Can make ({MakeableRows()})";
        Paint(canMakeButton, onlyMakeable);
    }

    private bool CanMake(RecipeDefinition recipe) => !elsewhere.Contains(recipe) && maker.HowMany(recipe) > 0;

    // ----- List -----

    private void RefreshList()
    {
        RecipeTabs.Tab tab = TabNamed(activeTab);
        List<RecipeDefinition> open = tab != null ? tab.Recipes : new List<RecipeDefinition>();
        // One row per item: a finer make shares its plain recipe's row and is picked by a chip (RecipeBrowser.Choices).
        List<RecipeChoices.Group> groups = Rows(open);
        shownGroups = Arrange(onlyMakeable ? groups.FindAll(row => row.Any(CanMakeTest)) : groups);
        IndexRows();
        if (selected != null && !groupOf.ContainsKey(selected))
        {
            selected = null;
        }

        shown = shownGroups.ConvertAll(Displayed);
        if (selected == null)
        {
            RecipeDefinition first = shown.Find(CanMakeTest);
            selected = first != null || shown.Count == 0 ? first : shown[0];
        }

        // "New" on what was learned since it was last looked at; the one shown in the detail pane is looked at.
        CharacterProgress progress = GameSession.Progress;
        if (progress != null && !progress.SeenRecipesKept && Player.Current != null && Player.Current.TryGetComponent(out PlayerCrafting crafting))
        {
            progress.StartKeepingSeenRecipes(System.Linq.Enumerable.Select(crafting.KnownRecipes, known => known.Id));
        }

        while (rows.Count < shown.Count)
        {
            RecipeRowView row = Instantiate(rowPrefab, list);
            row.Clicked += OnRowClicked;
            row.Starred += starred => ToggleFavourite(starred.Recipe);
            row.Picked += OnPicked;
            rows.Add(row);
        }

        for (int i = 0; i < rows.Count; i++)
        {
            bool used = i < shown.Count;
            rows[i].gameObject.SetActive(used);
            if (used)
            {
                RecipeChoices.Group group = shownGroups[i];
                RecipeDefinition recipe = shown[i];
                bool away = elsewhere.Contains(recipe);
                int count = away ? 0 : maker.HowMany(recipe);
                bool materials = false;
                string problem = away ? recipe.Station.DisplayName() : count > 0 ? null : RecipeMaking.Problem(maker, recipe, out materials);
                rows[i].name = group.Name;
                // The row reads the make it shows: right-click, double-click and pad X make that one, Hardwood and all.
                rows[i].Show(recipe, count, problem, recipe == selected, away || materials, away ? 0 : maker.Waiting(recipe), RecipeChoices.RowName(group, recipe));
                rows[i].ShowChoices(group, recipe, away ? null : CanMakeTest);
                rows[i].ShowFavourite(group.Any(IsFavourite));
                rows[i].ShowNew(progress != null && !group.Contains(selected) && group.Any(variant => progress.IsNewRecipe(variant.Id)));
            }
        }

        // The row looked at is seen with every make its chips show.
        if (progress != null && selected != null)
        {
            if (groupOf.TryGetValue(selected, out RecipeChoices.Group looked))
            {
                foreach (RecipeDefinition variant in looked.Variants)
                {
                    progress.SeeRecipe(variant.Id);
                }
            }
            else
            {
                progress.SeeRecipe(selected.Id);
            }
        }

        emptyLabel.gameObject.SetActive(shown.Count == 0);
        emptyLabel.text = tabs.Count == 0 ? emptyText : "Nothing here can be made right now. Clear the Can Make filter to see what is missing.";
    }

    private void OnRowClicked(RecipeRowView row, PointerEventData eventData)
    {
        selected = row.Recipe;
        if (eventData.button == PointerEventData.InputButton.Right || eventData.clickCount >= 2)
        {
            Make(selected, 1);
        }
        else
        {
            Refresh();
        }
    }

    // ----- The selected recipe -----

    // The family of the meal or tonic it makes, named in its colour beside where it is made; hovering the line says what that means
    // (the user, 2026-11-25: "show the food or buff family the recipe is a part of more clearly, and explain what that means when
    // hovering the word").
    private string shownFamily = "";
    private UIHover familyHover;
    private ItemTooltipView familyTip;

    private string FamilyTag(RecipeDefinition recipe)
    {
        ItemDefinition made = recipe.Output as ItemDefinition;
        shownFamily = made != null && made.HasBoon && !made.IsCoating ? BoonFamily.Of(made.BoonBonuses) : "";
        if (familyHover == null)
        {
            infoLabel.raycastTarget = true;
            familyHover = infoLabel.gameObject.AddComponent<UIHover>();
            familyHover.Entered = ShowFamily;
            familyHover.Exited = HideFamily;
        }

        return shownFamily.Length == 0 ? ""
            : $"  ·  <color=#{ColorUtility.ToHtmlStringRGB(BoonFamily.ColorOf(shownFamily))}><b>{shownFamily}</b> {(made.IsTonic ? "tonic" : "meal")}</color>";
    }

    private void ShowFamily()
    {
        if (shownFamily.Length == 0)
        {
            return;
        }

        // The window's own tooltip: the nearest one up the hierarchy (the station window's, the bag's).
        for (Transform parent = transform; familyTip == null && parent != null; parent = parent.parent)
        {
            familyTip = parent.GetComponentInChildren<ItemTooltipView>(true);
        }

        if (familyTip != null)
        {
            familyTip.Show(shownFamily, BoonFamily.ColorOf(shownFamily), BoonFamily.Explain(shownFamily));
            familyTipShown = true;
        }
    }

    // Hidden by whoever showed it, even if the recipe changed under the pointer meanwhile.
    private bool familyTipShown;

    private void HideFamily()
    {
        if (familyTip != null && familyTipShown)
        {
            familyTip.Hide();
            familyTipShown = false;
        }
    }

    private void RefreshSelected()
    {
        selectedPanel.SetActive(selected != null);
        if (selected == null)
        {
            described = null;
            return;
        }

        if (selected != described)
        {
            described = selected;
            icon.sprite = selected.OutputIcon;
            icon.enabled = icon.sprite != null;
            nameLabel.text = selected.OutputAmount > 1 ? $"{selected.DisplayName} ×{selected.OutputAmount}" : selected.DisplayName;
            nameLabel.color = selected.Output != null ? Rarity.ColorOf(selected.Output.Rarity) : UIStyle.Current.Accent;
            float seconds = elsewhere.Contains(selected) ? selected.CraftSeconds : maker.Seconds(selected);
            infoLabel.text = (selected.IsHandcrafted ? "By hand" : $"{selected.Station.DisplayName()}  ·  {ItemTooltipView.FormatSeconds(seconds)}")
                + FamilyTag(selected)
                + (selected.FineChance > 0f ? "  ·  " + ItemTooltipView.FinerWoodWords(selected) : "");
            descriptionLabel.text = ItemTooltipView.DescribeOutput(selected);
            descriptionLabel.rectTransform.anchoredPosition = Vector2.zero;
        }

        RefreshCosts();
        bool here = !elsewhere.Contains(selected);
        int count = here ? maker.HowMany(selected) : 0;
        // A shortage shows in the Needs list right above, so this line only speaks up for what that can't say.
        bool materials = false;
        string problem = here ? RecipeMaking.Problem(maker, selected, out materials) : null;
        bool blocked = problem != null && !materials;
        problemLabel.text = blocked ? problem : Owned(selected, here);
        problemLabel.color = blocked ? UIStyle.Current.Warning : UIStyle.Current.Muted;
        makeButton.gameObject.SetActive(here);
        makeButton.interactable = count > 0;
        makeButton.GetComponentInChildren<TMP_Text>().text = maker.Verb;
        makeAllButton.gameObject.SetActive(here);
        makeAllButton.interactable = count > 1;
        makeAllButton.GetComponentInChildren<TMP_Text>().text = count > 1 ? $"{maker.Verb} ×{count}" : $"{maker.Verb} all";
        if (trackButton != null)
        {
            trackButton.gameObject.SetActive(true);
            trackButton.interactable = true;
            bool tracked = TrackedCosts.IsTracked(selected);
            trackLabel.text = tracked ? "Stop tracking" : "Track";
            PlaceTrackButton();
        }
    }

    private string Owned(RecipeDefinition recipe, bool here)
    {
        int owned = RecipeMaking.Owned(maker, recipe);
        int waiting = here ? maker.Waiting(recipe) : 0;
        string have = owned > 0 ? $"You have {owned}" : "";
        string queued = waiting > 0 ? $"{waiting} queued" : "";
        return have.Length > 0 && queued.Length > 0 ? $"{have}  ·  {queued}" : have + queued;
    }

    // What the recipe needs, as picture tiles (RecipeBrowser.Costs).
    private readonly List<KitCostTiles.Cost> costsShown = new List<KitCostTiles.Cost>();

    private void RefreshCosts()
    {
        MaterialPool pool = maker.Pool;
        costsShown.Clear();
        foreach (ResourceAmount cost in selected.ResourceCost)
        {
            if (cost.Resource != null)
            {
                costsShown.Add(new KitCostTiles.Cost(cost.Resource, cost.Resource.Icon, cost.Resource.DisplayName, pool.Have(cost.Resource), cost.Amount));
            }
        }

        foreach (ItemAmount cost in selected.ItemCost)
        {
            if (cost.Item != null)
            {
                costsShown.Add(new KitCostTiles.Cost(cost.Item, cost.Item.Icon, cost.Item.DisplayName, pool.Have(cost.Item), cost.Amount));
            }
        }

        ShowCostTiles(costsShown);
    }
}
