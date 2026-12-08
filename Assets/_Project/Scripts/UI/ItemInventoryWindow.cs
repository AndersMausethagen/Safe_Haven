using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// The bag window (B or I): the grid of item slots and the carried essences (CarriedEssencesView) on one side and a RecipeBrowser on the other. Drag a stack to move it
/// (onto the same item to merge, onto another item to swap, into the safe pocket to protect it), Shift-click to split a
/// stack in half, right-click to use a consumable or equip gear (on something that breaks down: a ChoiceMenu of equip, break down and
/// drop) and Ctrl+right-click to drop a stack. Stacks can also be
/// dragged to and from the character screen's gear slots (see ItemDrag). Locked slots (past what the
/// carried backpack unlocks) are shown dark. The browser makes what can be made by hand, and lists the recipes made at
/// stations to plan with. Everything shown comes from the player's ItemInventory, ResourceInventory and PlayerCrafting.
/// </summary>
public sealed partial class ItemInventoryWindow : MonoBehaviour, IItemSlotHandler
{
    private const float RecipeRefreshInterval = 0.4f;

    [Tooltip("Left empty, the first ItemInventory in the scene is used.")]
    [SerializeField] private ItemInventory inventory;

    [Header("Bag")]
    [Tooltip("Parent for the slots. Should have a GridLayoutGroup.")]
    [SerializeField] private RectTransform grid;
    [Tooltip("Parent for the safe pocket's slots. Should have a GridLayoutGroup. Optional: without it the pocket isn't shown.")]
    [SerializeField] private RectTransform pocketGrid;
    [SerializeField] private ItemSlotView slotPrefab;
    [SerializeField] private ItemTooltipView tooltip;
    [Tooltip("Follows the pointer while a stack is dragged. Should not block raycasts.")]
    [SerializeField] private Image dragIcon;
    [Tooltip("Shows the player's tool tiers and carry bonus.")]
    [SerializeField] private TMP_Text gatheringLabel;

    [Header("Crafting")]
    [SerializeField] private RecipeBrowser recipes;
    [Tooltip("Where buildings come from, and how many recipes are still to be learned.")]
    [SerializeField] private TMP_Text recipeFooter;

    private readonly List<ItemSlotView> slots = new List<ItemSlotView>();
    private readonly List<ItemSlotView> pocketSlots = new List<ItemSlotView>();
    private ItemContainer container;
    private ItemContainer pocket;
    private ResourceStorage storage;
    private PlayerCrafting crafting;
    private BackpackCapacity backpack;
    private int dragFrom = -1;
    private ItemSlotView hovered;
    private float nextRecipeRefresh;
    private bool recipesDirty = true;
    private PlayerEquipment equipment;

    // The prefab's hints say what the mouse does; on a controller they say what its buttons do (the pointer is PadCursor's).
    private TMP_Text bagHint;
    private TMP_Text closeHint;
    private string bagHintForMouse;
    private string closeHintForMouse;

    private void OnEnable()
    {
        inventory = inventory != null ? inventory : Player.Current != null ? Player.Current.Bag : null;
        if (inventory == null || grid == null || slotPrefab == null || tooltip == null || dragIcon == null || recipes == null)
        {
            Debug.LogError("ItemInventoryWindow is missing a reference (inventory, grid, slot prefab, tooltip, drag icon or recipe browser).", this);
            enabled = false;
            return;
        }

        // Hearthline 3: the sections' headings carry their icons.
        HearthKit.DecorateHeadings(transform, ("Bag", "Bags"), ("Safe Pocket", "Lock"), ("Essences", "Spark"), ("Crafting", "Hammer"),
            ("Needs", "Wheat"));

        container = inventory.Container;
        pocket = pocketGrid != null ? inventory.SafePocket : null;
        crafting = inventory.GetComponent<PlayerCrafting>();
        backpack = inventory.GetComponent<BackpackCapacity>();
        equipment = inventory.GetComponent<PlayerEquipment>();
        if (equipment != null)
        {
            equipment.Changed += OnEquipmentChanged;
        }

        var resources = inventory.GetComponent<ResourceInventory>();
        storage = resources != null ? resources.Storage : null;

        container.SlotChanged += OnSlotChanged;
        container.LayoutChanged += OnLayoutChanged;
        inventory.Quick.Changed += OnQuickChanged;
        inventory.Kept.Changed += OnQuickChanged;
        inventory.ItemUsed += OnItemUsed;
        container.WeightChanged += RefreshGathering;
        if (pocket != null)
        {
            pocket.SlotChanged += OnPocketSlotChanged;
        }

        if (storage != null)
        {
            storage.Changed += OnResourcesChanged;
        }

        if (crafting != null)
        {
            crafting.KnownRecipesChanged += RebuildRecipes;
        }

        BuildSlots();
        BuildPocketSlots();
        RebuildRecipes();
        RefreshGathering();
        dragIcon.gameObject.SetActive(false);
        tooltip.Hide();
        GameInput.KeysChanged += OnKeysChanged;
        WriteHints();
    }

    private void OnKeysChanged()
    {
        WriteHints();
        RebuildRecipes();
    }

    private void WriteHints()
    {
        if (bagHint == null && transform.Find("Bag Hint") is Transform bag && bag.TryGetComponent(out bagHint))
        {
            bagHintForMouse = bagHint.text;
        }

        if (closeHint == null && transform.Find("Close Hint") is Transform close && close.TryGetComponent(out closeHint))
        {
            closeHintForMouse = closeHint.text;
        }

        bool pad = InputDevices.UsingGamepad;
        PadFamily family = InputDevices.Family;
        string a = ControllerGlyphs.For("<Gamepad>/buttonSouth", family), x = ControllerGlyphs.For("<Gamepad>/buttonWest", family);
        if (bagHint != null)
        {
            bagHint.text = !pad ? bagHintForMouse
                : $"hold {a} and move to drag  ·  {GameInput.KeyLabel(GameInput.SplitModifier)} + {a} split  ·  {x} use  ·  {GameInput.KeyLabel(GameInput.DiscardModifier)} + {x} drop";
        }

        if (closeHint != null)
        {
            // The key as it is bound (the prefab's "B to close" against the pause menu's I: the UI review of 2026-12-07).
            closeHint.text = !pad ? $"{GameInput.KeyLabel(GameInput.Inventory)} to close" : $"{GameInput.KeyLabel(GameInput.Inventory)} or {GameInput.KeyLabel(GameInput.Back)} to close";
        }
    }

    /// <summary>
    /// True while the pointer rests on a bag slot (no drag under way): the skill, quickbar, tab and drop keys are the bag's then,
    /// not the player's. Read by the input callbacks, which run before this window's Update: a skill key put the item on the bar
    /// and cast the slot's ability too (or drank the potion it was taking off), and Ctrl for a drop toggled sneaking.
    /// </summary>
    public static bool ClaimsKeys { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetClaims() => ClaimsKeys = false;

    private void OnDisable()
    {
        dock?.Place(false, CraftingHalf);
        if (titleText != null && titleHome != null)
        {
            titleText.text = titleHome;
        }

        ClaimsKeys = false;
        GameInput.KeysChanged -= OnKeysChanged;
        if (container != null)
        {
            container.SlotChanged -= OnSlotChanged;
            container.LayoutChanged -= OnLayoutChanged;
            container.WeightChanged -= RefreshGathering;
        }

        if (pocket != null)
        {
            pocket.SlotChanged -= OnPocketSlotChanged;
        }

        if (storage != null)
        {
            storage.Changed -= OnResourcesChanged;
        }

        if (crafting != null)
        {
            crafting.KnownRecipesChanged -= RebuildRecipes;
        }

        if (equipment != null)
        {
            equipment.Changed -= OnEquipmentChanged;
        }

        if (inventory != null)
        {
            inventory.Quick.Changed -= OnQuickChanged;
            inventory.Kept.Changed -= OnQuickChanged;
            inventory.ItemUsed -= OnItemUsed;
        }

        CancelDrag();
        hovered = null;
        if (tooltip != null)
        {
            tooltip.Hide();
        }
    }

    private void Update()
    {
        ClaimsKeys = hovered != null && dragFrom < 0;
        UpdateLayout();
        KeepRecipesAboveTheBar();
        UpdateStoreButton();
        Vector2 pointer = GameInput.PointerPosition;
        // Beside the slot pointed at; the pointer's place for anything else it describes (a recipe's tip).
        if (hovered != null)
        {
            tooltip.Beside((RectTransform)hovered.transform);
        }
        else
        {
            tooltip.Follow(pointer);
        }
        if (hovered != null && dragFrom < 0 && QuickKeyPressed())
        {
            ToggleQuick(ContainerOf(hovered).GetSlot(hovered.Index));
        }

        // A skill key over a usable item puts it on that slot of the skill bar (again: takes it off).
        for (int slot = 0; hovered != null && dragFrom < 0 && slot < SkillLoadout.SlotCount; slot++)
        {
            if (Pressed(GameInput.Skill(slot)))
            {
                ToggleOnSkillBar(ContainerOf(hovered).GetSlot(hovered.Index), slot);
                break;
            }
        }

        // Recipes depend on what is carried, so they are rechecked now and then while the window is open.
        if (recipesDirty || Time.unscaledTime >= nextRecipeRefresh)
        {
            RefreshRecipes();
        }
    }

    // The skill bar stays up over the bag's foot (things go onto it from here) and its plate covered the recipe list's last row (the
    // UI review of 2026-12-07): the list's area ends just above the plate, measured on the screen (another canvas, another scale).
    private RectTransform recipeArea;
    private RectTransform skillPlate;
    private float recipeAreaBottom = float.NaN;
    private readonly Vector3[] plateCorners = new Vector3[4];
    private readonly Vector3[] areaCorners = new Vector3[4];

    private void KeepRecipesAboveTheBar()
    {
        if (recipes == null)
        {
            return;
        }

        if (recipeArea == null)
        {
            recipeArea = recipes.ListArea;
            if (recipeArea == null)
            {
                return;
            }

            recipeAreaBottom = recipeArea.offsetMin.y;
        }

        if (skillPlate == null)
        {
            SkillBarView bar = FindAnyObjectByType<SkillBarView>();
            skillPlate = bar != null ? bar.transform.Find("Hearthline Plate") as RectTransform : null;
        }

        float lift = 0f;
        if (skillPlate != null && skillPlate.gameObject.activeInHierarchy)
        {
            // Where the list's bottom would be at its own height (offsets are in the parent's space), against the plate's top.
            skillPlate.GetWorldCorners(plateCorners);
            recipeArea.GetWorldCorners(areaCorners);
            var parent = (RectTransform)recipeArea.parent;
            float plateTop = parent.InverseTransformPoint(plateCorners[1]).y;
            float plateLeft = parent.InverseTransformPoint(plateCorners[0]).x, plateRight = parent.InverseTransformPoint(plateCorners[2]).x;
            Vector2 areaLow = parent.InverseTransformPoint(areaCorners[0]), areaHigh = parent.InverseTransformPoint(areaCorners[2]);
            float ownBottom = areaLow.y - (recipeArea.offsetMin.y - recipeAreaBottom);
            bool across = plateRight > areaLow.x && plateLeft < areaHigh.x;
            lift = across ? Mathf.Max(0f, plateTop + 8f - ownBottom) : 0f;
        }

        Vector2 now = recipeArea.offsetMin;
        float wanted = recipeAreaBottom + lift;
        if (!Mathf.Approximately(now.y, wanted))
        {
            recipeArea.offsetMin = new Vector2(now.x, wanted);
        }
    }

    // Beside the character sheet, the bag gives up its crafting half and the two sit side by side at full size (KitDock).
    private static readonly string[] CraftingHalf = { "Crafting Title", "Recipe Footer", "Recipe Browser" };
    private KitDock dock;

    private TMP_Text titleText;
    private string titleHome;
    private static readonly (string, Vector2, Vector2)[] DockedParts = { ("Gathering", new Vector2(KitDock.BagWide - 48f, 24f), new Vector2(24f, -52f)) };

    private void UpdateLayout()
    {
        dock ??= new KitDock((RectTransform)transform, false);
        bool was = dock.Docked;
        dock.Place(KitDock.Together, CraftingHalf, DockedParts);
        if (dock.Docked == was)
        {
            return;
        }

        // Its title says what is shown: "Bag" while the crafting half is put away.
        if (titleText == null && transform.Find("Title") is Transform title)
        {
            titleText = title.GetComponent<TMP_Text>();
        }
        if (titleText != null)
        {
            titleHome ??= titleText.text;
            titleText.text = dock.Docked ? "Bag" : titleHome;
        }
    }

    // ----- Slots -----

    public void OnSlotClicked(ItemSlotView slot, PointerEventData eventData)
    {
        if (eventData.dragging)
        {
            return;
        }

        ItemContainer owner = ContainerOf(slot);
        if (eventData.button == PointerEventData.InputButton.Left && eventData.clickCount == 2 && !GameInput.SplitModifier.IsPressed())
        {
            // A double-click uses it too, for those who reach for the left button.
            inventory.Use(owner, slot.Index);
        }
        else if (eventData.button == PointerEventData.InputButton.Right)
        {
            if (GameInput.DiscardModifier.IsPressed())
            {
                inventory.Drop(owner, slot.Index);
            }
            else if (!OfferBreakDown(owner, slot.Index, slot.gameObject))
            {
                inventory.Use(owner, slot.Index);
            }
        }
        else if (eventData.button == PointerEventData.InputButton.Left && GameInput.SplitModifier.IsPressed())
        {
            if (!owner.SplitHalf(slot.Index) && owner.GetSlot(slot.Index).Count > 1)
            {
                GameMessages.Post("No empty slot to split into.", MessageKind.Warning);
            }
        }
    }

    // Something that breaks down (tools, armour, weapons, junk finds): a right-click asks what to do with it, breaking it down among the
    // choices with what it gives (the user, 2026-12-02: "right click an item and choose break down"). On a raid with a dove left (the
    // Dovecote's oath, RaidOathPowers), any find can be sent home from the same menu. Anything else is used at once, as before. False
    // when there is nothing to choose between.
    private bool OfferBreakDown(ItemContainer owner, int index, GameObject from)
    {
        ItemStack stack = owner != null ? owner.GetSlot(index) : ItemStack.Empty;
        PlayerCrafting crafting = inventory != null ? inventory.GetComponent<PlayerCrafting>() : null;
        if (stack.IsEmpty || crafting == null)
        {
            return false;
        }

        List<ItemAmount> yield = Salvage.YieldOf(stack, crafting.Recipes, DurabilitySettings.Current);
        RaidOathPowers doves = RaidOathPowers.Current;
        bool dove = doves != null && owner == inventory.Container && doves.CanSend(stack);
        if (yield.Count == 0 && !dove)
        {
            return false;
        }

        UIStyle style = UIStyle.Current;
        GameObject user = inventory.gameObject;
        string lost = Salvage.LostWith(stack);
        // The menu acts on a slot: what it was opened on must still be there when a choice is made (a drink taken, a stack moved), and the
        // same piece, not another of its item put in its place (a second sword of other quality or wear would be broken down instead).
        ItemStack opened = stack;
        bool Still()
        {
            ItemStack now = owner.GetSlot(index);
            return now.SameKind(opened) && (now.Item.Stackable || Mathf.Abs(now.Durability - opened.Durability) < 0.01f);
        }
        bool gear = stack.Item.HasDurability || stack.Item.ArmorSlot != ArmorSlot.None || stack.Item.Weapon != null;
        var choices = new List<MenuAction>
        {
            new MenuAction(gear ? "Equip" : "Use", gear ? "Put it on, or take it in hand" : "Use it", true, () => { if (Still()) inventory.Use(owner, index); }) { Icon = gear ? "Sword" : "Spark" },
        };
        if (dove)
        {
            int carried = RaidOathPowers.Carried(stack, OathSettings.Current.DoveLoad);
            choices.Add(new MenuAction("Send home with a dove", $"{(carried < stack.Count ? $"{carried} of {stack.Count}" : "All of it")}, safe whatever happens  ·  {doves.DovesLeft} left",
                true, () => { if (Still() && RaidOathPowers.Current != null) RaidOathPowers.Current.Send(owner, index); }) { Icon = "Bags" });
        }

        if (yield.Count > 0)
        {
            choices.Add(new MenuAction("Break down", "→  " + AmountText.Describe(yield) + (lost != null ? $"   <color={style.DangerHex}>loses {lost}</color>" : ""), true,
                () => { if (Still()) Salvage.TryBreakDown(user, owner, index, 1, crafting.Recipes); }) { Icon = "Hammer" });
        }

        if (yield.Count > 0 && stack.Count > 1)
        {
            List<ItemAmount> all = Salvage.YieldOf(stack, stack.Count, crafting.Recipes, DurabilitySettings.Current);
            choices.Add(new MenuAction($"Break down all {stack.Count}", "→  " + AmountText.Describe(all), true,
                () => { if (Still()) Salvage.TryBreakDown(user, owner, index, owner.GetSlot(index).Count, crafting.Recipes); }) { Icon = "Hammer" });
        }

        choices.Add(new MenuAction("Drop", "On the ground, gone in an hour", true, () => { if (Still()) inventory.Drop(owner, index); }) { Icon = "Drop" });
        tooltip.Hide();
        ChoiceMenu.Show(stack.DisplayName, choices, from);
        return true;
    }

    public void OnSlotDragStarted(ItemSlotView slot, PointerEventData eventData)
    {
        ItemContainer owner = ContainerOf(slot);
        ItemStack stack = owner.GetSlot(slot.Index);
        if (eventData.button != PointerEventData.InputButton.Left || stack.IsEmpty)
        {
            return;
        }

        dragFrom = slot.Index;
        ItemDrag.Begin(owner, slot.Index);
        dragIcon.sprite = stack.Item.Icon;
        dragIcon.gameObject.SetActive(stack.Item.Icon != null);
        dragIcon.transform.SetAsLastSibling();
        tooltip.Hide();
        OnSlotDragged(eventData);
    }

    public void OnSlotDragged(PointerEventData eventData)
    {
        if (dragFrom < 0)
        {
            return;
        }

        var area = (RectTransform)dragIcon.rectTransform.parent;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(area, eventData.position, eventData.pressEventCamera, out Vector2 local);
        dragIcon.rectTransform.anchoredPosition = local;
    }

    public void OnSlotDropped(ItemSlotView target)
    {
        ItemDrag.DropOn(ContainerOf(target), target.Index);
    }

    public void OnSlotDragEnded()
    {
        CancelDrag();
    }

    public void OnSlotHovered(ItemSlotView slot)
    {
        hovered = slot;
        if (dragFrom < 0)
        {
            ItemStack stack = ContainerOf(slot).GetSlot(slot.Index);
            tooltip.Show(stack, QuickHint(stack));
        }
    }

    public void OnSlotUnhovered(ItemSlotView slot)
    {
        if (hovered == slot)
        {
            hovered = null;
            tooltip.Hide();
        }
    }

    // ----- Quickbar and use feedback -----

    // The Player map is off while a window is open, so the quickbar key is read from its bound controls (rebinds included).
    private static bool QuickKeyPressed() => Pressed(GameInput.QuickItems);

    private static bool Pressed(InputAction action)
    {
        if (action == null)
        {
            return false;
        }

        foreach (InputControl control in action.controls)
        {
            if (control is UnityEngine.InputSystem.Controls.ButtonControl button && button.wasPressedThisFrame)
            {
                return true;
            }
        }

        return false;
    }

    // The amber dot: on the quickbar, or marked to keep (both stay in the bag when the Store key is pressed).
    private bool Marked(ItemStack stack) => !stack.IsEmpty && (inventory.Quick.Contains(stack.Item) || inventory.Kept.Contains(stack.Item));

    private string QuickHint(ItemStack stack)
    {
        if (stack.IsEmpty)
        {
            return null;
        }

        if (!QuickItems.Accepts(stack.Item))
        {
            // What can't go on the quickbar can be marked to keep: the Store key leaves it (the systems review, 2026-11-21).
            string keepKey = GameInput.KeyLabel(GameInput.QuickItems);
            return inventory.Kept.Contains(stack.Item)
                ? $"<color={UIStyle.Current.AccentHex}>Kept in the bag: the Store key leaves it. {keepKey}: let it go to the chests.</color>"
                : $"<color={UIStyle.Current.MutedHex}>{keepKey}: keep it in the bag when you store.</color>";
        }

        string key = GameInput.KeyLabel(GameInput.QuickItems);
        // Short, one line each way (UX pass 2026-11-28: three wrapped lines of keys under every tooltip).
        string quick = inventory.Quick.Contains(stack.Item)
            ? $"<color={UIStyle.Current.AccentHex}>On the quickbar</color> <color={UIStyle.Current.MutedHex}>({key}: off)</color>"
            : $"<color={UIStyle.Current.MutedHex}>{key}: quickbar</color>";
        PlayerSkills skills = Player.Current != null ? Player.Current.Skills : null;
        int onBar = skills != null ? skills.Loadout.IndexOf(stack.Item) : -1;
        string first = PlayerInputHandler.SkillKeyLabel(0), last = PlayerInputHandler.SkillKeyLabel(SkillLoadout.SlotCount - 1);
        string bar = onBar >= 0
            ? $"<color={UIStyle.Current.AccentHex}>On the skill bar ({PlayerInputHandler.SkillKeyLabel(onBar)})</color>"
            : $"<color={UIStyle.Current.MutedHex}>{first}-{last}: skill bar</color>";
        return quick + $"<color={UIStyle.Current.MutedHex}>  ·  </color>" + bar;
    }

    private void ToggleOnSkillBar(ItemStack stack, int slot)
    {
        PlayerSkills skills = Player.Current != null ? Player.Current.Skills : null;
        if (stack.IsEmpty || skills == null)
        {
            return;
        }

        string key = PlayerInputHandler.SkillKeyLabel(slot);
        if (!QuickItems.Accepts(stack.Item))
        {
            GameMessages.Post("Only things you can use go on the skill bar.", MessageKind.Warning);
        }
        else if (skills.Loadout.GetItem(slot) == stack.Item)
        {
            skills.Loadout.Clear(slot);
            GameMessages.Post($"{stack.Item.DisplayName} is off the skill bar.", MessageKind.Info);
        }
        else
        {
            SkillDefinition replaced = skills.Loadout.Get(slot);
            skills.Loadout.EquipItem(slot, stack.Item);
            GameMessages.Post($"{stack.Item.DisplayName} is on the skill bar: {key} uses it" + (replaced != null ? $" ({replaced.DisplayName} went back to the skill book)." : "."), MessageKind.Info);
        }

        tooltip.Show(stack, QuickHint(stack));
    }

    private void ToggleQuick(ItemStack stack)
    {
        if (stack.IsEmpty)
        {
            return;
        }

        string key = GameInput.KeyLabel(GameInput.QuickItems);
        if (!QuickItems.Accepts(stack.Item))
        {
            // Not usable: the same key marks it to keep instead.
            bool kept = inventory.Kept.Toggle(stack.Item);
            GameMessages.Post(kept ? $"{stack.Item.DisplayName} stays in your bag when you store." : $"{stack.Item.DisplayName} goes to the chests again when you store.", MessageKind.Info);
            tooltip.Show(stack, QuickHint(stack));
        }
        else if (inventory.Quick.Toggle(stack.Item))
        {
            GameMessages.Post($"{stack.Item.DisplayName} is on the quickbar: hold {key} to use it.", MessageKind.Info);
        }
        else if (inventory.Quick.IsFull && !inventory.Quick.Contains(stack.Item))
        {
            GameMessages.Post($"The quickbar is full ({QuickItems.Capacity}). Take something off it first.", MessageKind.Warning);
        }
        else
        {
            GameMessages.Post($"{stack.Item.DisplayName} is off the quickbar.", MessageKind.Info);
        }
    }

    private void OnQuickChanged()
    {
        ShowAll(container, slots);
        if (pocket != null)
        {
            ShowAll(pocket, pocketSlots);
        }

        if (hovered != null && dragFrom < 0)
        {
            ItemStack stack = ContainerOf(hovered).GetSlot(hovered.Index);
            tooltip.Show(stack, QuickHint(stack));
        }
    }

    // Used from this window: its slot gives a little jump, so the right-click is seen to have worked (the use bar says what).
    private void OnItemUsed(ItemDefinition item, ItemContainer from, int index)
    {
        List<ItemSlotView> views = from == container ? slots : from == pocket ? pocketSlots : null;
        if (views != null && index >= 0 && index < views.Count && isActiveAndEnabled)
        {
            // UIMotion's shared runner, which puts the slot back at its resting scale: a coroutine of this window's died as the bag
            // closed mid-pulse, and the reused slot stayed enlarged over its neighbours (review 2026-11-27).
            UIMotion.Punch(views[index].transform, 0.18f, 0.28f);
        }
    }

    private ItemContainer ContainerOf(ItemSlotView slot)
    {
        return pocket != null && pocketSlots.Contains(slot) ? pocket : container;
    }

    private void CancelDrag()
    {
        if (dragFrom >= 0)
        {
            ItemDrag.End();
        }

        dragFrom = -1;
        if (dragIcon != null)
        {
            dragIcon.gameObject.SetActive(false);
        }
    }

    private void BuildSlots()
    {
        BuildGrid(grid, container, slots, "Slot ");
        ShowAll(container, slots);
    }

    private void BuildPocketSlots()
    {
        if (pocketGrid == null)
        {
            return;
        }

        pocketGrid.gameObject.SetActive(pocket != null);
        if (pocket != null)
        {
            BuildGrid(pocketGrid, pocket, pocketSlots, "Pocket ");
            ShowAll(pocket, pocketSlots);
            FramePocket();
        }
    }

    // UX pass 2026-11-28 (Docs/MenuUXResearch_2026-11-28.md §1, Tarkov's secure container): the safe pocket in a gold frame of its own,
    // its line beside its slots, not over them (the pocket grows to three slots: the prefab's line lay across the second and third).
    private RectTransform pocketFrame;

    private void FramePocket()
    {
        var layout = pocketGrid.GetComponent<GridLayoutGroup>();
        if (layout == null)
        {
            return;
        }

        int count = pocket.SlotCount;
        float width = layout.padding.left + count * layout.cellSize.x + (count - 1) * layout.spacing.x;
        float height = layout.padding.top + layout.cellSize.y;
        if (pocketFrame == null)
        {
            pocketFrame = CodeUI.At("Pocket Frame", pocketGrid, 0f, 0f, 0f, 0f);
            pocketFrame.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Image rim = HearthKit.Rim(pocketFrame, 0.9f, 1f);
            rim.color = UIStyle.Current.AccentBright;
        }

        pocketFrame.anchoredPosition = new Vector2(-4f, 4f);
        pocketFrame.sizeDelta = new Vector2(width + 8f, height + 8f);
        pocketFrame.SetAsLastSibling();
        if (transform.Find("Pocket Hint") is RectTransform hint && hint.TryGetComponent(out TMP_Text words))
        {
            // Measured in the hint's parent from the pocket's top left corner, then laid from that parent's top left.
            var room = (RectTransform)hint.parent;
            Vector3[] corners = new Vector3[4];
            pocketGrid.GetWorldCorners(corners);
            Vector3 topLeft = room.InverseTransformPoint(corners[1]);
            hint.anchorMin = hint.anchorMax = hint.pivot = new Vector2(0f, 1f);
            hint.anchoredPosition = new Vector2(topLeft.x - room.rect.xMin + width + 18f, topLeft.y - room.rect.yMax - (height - hint.sizeDelta.y) * 0.5f);
            hint.sizeDelta = new Vector2(Mathf.Max(160f, 300f - width), hint.sizeDelta.y);
            words.text = "Kept even if you fall.";
            words.color = UIStyle.Current.Muted;
        }
    }

    private void BuildGrid(RectTransform root, ItemContainer source, List<ItemSlotView> views, string prefix)
    {
        if (views.Count == source.SlotCount)
        {
            return;
        }

        for (int i = root.childCount - 1; i >= 0; i--)
        {
            Destroy(root.GetChild(i).gameObject);
        }

        views.Clear();
        var layout = root.GetComponent<GridLayoutGroup>();
        if (layout != null)
        {
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = source.Columns;
        }

        for (int i = 0; i < source.SlotCount; i++)
        {
            ItemSlotView slot = Instantiate(slotPrefab, root);
            slot.name = prefix + i;
            slot.Bind(this, i);
            views.Add(slot);
        }
    }

    private void ShowAll(ItemContainer source, List<ItemSlotView> views)
    {
        for (int i = 0; i < views.Count; i++)
        {
            ItemStack stack = source.GetSlot(i);
            views[i].Show(stack, !source.IsUnlocked(i), false, Marked(stack));
        }

        Compact(source, views);
        BuildKit();
    }

    // Tool tiers come from the tool belt.
    private void OnEquipmentChanged()
    {
        if (container != null)
        {
            RefreshGathering();
        }
    }

    private void OnSlotChanged(int index) => RefreshSlot(container, slots, index);

    private void OnPocketSlotChanged(int index) => RefreshSlot(pocket, pocketSlots, index);

    private void RefreshSlot(ItemContainer source, List<ItemSlotView> views, int index)
    {
        if (index >= 0 && index < views.Count)
        {
            ItemStack stack = source.GetSlot(index);
            views[index].Show(stack, !source.IsUnlocked(index), false, Marked(stack));
            Compact(source, views);
            if (hovered == views[index] && dragFrom < 0)
            {
                tooltip.Show(stack, QuickHint(stack));
            }
        }

        recipesDirty = true;
        RefreshGathering();
    }

    private void OnLayoutChanged()
    {
        ShowAll(container, slots);
        RefreshGathering();
    }

    private void OnResourcesChanged(ResourceChange change)
    {
        recipesDirty = true;
    }

    private void RefreshGathering()
    {
        if (gatheringLabel == null)
        {
            return;
        }

        // Hearthline 3: each tool, the bag and the weight with its kit icon (HearthKit.InlineIcon) rather than a word.
        var builder = new StringBuilder();
        ToolType[] tools = { ToolType.Axe, ToolType.Pickaxe, ToolType.Sickle };
        for (int i = 0; i < tools.Length; i++)
        {
            int tier = ItemInventory.GatheringTier(inventory.gameObject, tools[i]);
            // No tool is said as such, muted ("Axe 0" read as how many axes were carried; design review 2026-11-28).
            builder.Append(i > 0 ? "    " : "").Append(HearthKit.InlineIcon(tools[i].ToString())).Append(' ').Append(tools[i]).Append(' ')
                .Append(tier > 0 ? $"<color=#{ColorUtility.ToHtmlStringRGB(Tiers.ColorOf(tier))}>{Tiers.ToRoman(tier)}</color>"
                    : $"<color={UIStyle.Current.MutedHex}>none</color>");
        }

        int used = 0;
        for (int i = 0; i < container.UnlockedSlots; i++)
        {
            if (!container.GetSlot(i).IsEmpty)
            {
                used++;
            }
        }

        string bagColor = used >= container.UnlockedSlots ? UIStyle.Current.DangerHex : UIStyle.Current.MutedHex;
        builder.Append($"      {HearthKit.InlineIcon("Bags")} <color={bagColor}>Bag {used}/{container.UnlockedSlots}</color>");
        if (container.HasWeightLimit)
        {
            float weight = container.CurrentWeight;
            float budget = container.WeightCapacity;
            string weightColor = weight >= budget - 0.01f ? UIStyle.Current.DangerHex : weight >= budget * 0.8f ? UIStyle.Current.WarningHex : UIStyle.Current.MutedHex;
            builder.Append($"      {HearthKit.InlineIcon("Weight")} <color={weightColor}>Weight {weight:0.#}/{budget:0}</color>");
            if (Player.Current != null && Player.Current.TryGetComponent(out PlayerBurden burden) && burden.IsHeavy)
            {
                builder.Append($"  <color={UIStyle.Current.WarningHex}>Heavy: slower, tires faster</color>");
            }
        }

        gatheringLabel.text = builder.ToString();
    }

    // ----- Crafting -----

    private void RebuildRecipes()
    {
        if (crafting == null)
        {
            SetFooter("No crafting on this character.");
            return;
        }

        var byHand = new List<RecipeDefinition>();
        var atStations = new List<RecipeDefinition>();
        foreach (RecipeDefinition recipe in crafting.Recipes)
        {
            if (recipe == null)
            {
                continue;
            }

            if (!crafting.IsKnown(recipe))
            {
                continue;
            }

            if (recipe.IsHandcrafted)
            {
                byHand.Add(recipe);
            }
            else if (crafting.IsNearStation(recipe.Station))
            {
                atStations.Add(recipe);
            }
        }

        byHand.Sort(RecipeBook.CompareForDisplay);
        atStations.Sort(RecipeBook.CompareForDisplay);
        recipes.Show(new HandMaker(crafting), byHand, atStations);
        if (InputDevices.UsingGamepad)
        {
            PadFamily family = InputDevices.Family;
            SetFooter($"{ControllerGlyphs.For("<Gamepad>/buttonSouth", family)} twice or {ControllerGlyphs.For("<Gamepad>/buttonWest", family)} crafts a recipe. Buildings: hold {GameInput.KeyLabel(GameInput.WindowsWheel)}, Build.");
        }
        else
        {
            SetFooter($"Double-click or right-click a recipe to craft one. Buildings: build menu ({GameInput.KeyLabel(GameInput.Build)}).");
        }
        recipesDirty = true;
    }

    private void RefreshRecipes()
    {
        recipesDirty = false;
        nextRecipeRefresh = Time.unscaledTime + RecipeRefreshInterval;
        recipes.Refresh();
    }

    private void SetFooter(string text)
    {
        if (recipeFooter != null)
        {
            PlaceFooter();
            recipeFooter.text = text;
        }
    }

    // The crafting hint lay behind the recipe list and the detail pane, only a sliver of it seen between them (design review
    // 2026-11-28): it goes to the foot of the bag's side, where there is room, once.
    private bool footerPlaced;

    private void PlaceFooter()
    {
        if (footerPlaced)
        {
            return;
        }

        footerPlaced = true;
        var rect = recipeFooter.rectTransform;
        rect.SetParent(transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        // Just above the skill bar, which shows with the bag: at 236 it lay across the Safe Pocket's row (the UI review of 2026-12-07).
        rect.anchoredPosition = new Vector2(40f, 88f);
        rect.sizeDelta = new Vector2(680f, 44f);
        recipeFooter.alignment = TMPro.TextAlignmentOptions.BottomLeft;
        recipeFooter.textWrappingMode = TMPro.TextWrappingModes.Normal;
        recipeFooter.color = UIStyle.Current.Muted;
        recipeFooter.fontSize = Mathf.Min(recipeFooter.fontSize, 16f);
    }
}
