using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The always-visible skill bar on the HUD, V Rising style: the nine loadout slots with their keys (a skill, or a
/// consumable with how many are carried), a radial shade and seconds counter while a skill cools down, a bright pulse when it is cast and a red one when a cast is refused. The
/// slots are the same ItemSlotView cells the bag and skill window use; this view only feeds them. Casting is input ->
/// PlayerSkills and arranging skills is the skill window; the one change made here is a consumable dragged from the bag
/// and dropped on a slot (the user, 2026-11-15). Its size is the Skill Bar Size option (GameOptions.SkillBarSize).
/// Its slots can also be reordered by dragging one onto another (the user, 2026-11-20), while the bag, the character screen or the
/// skill book is open: the two swap (SkillLoadout.Move). In play a slot pointed at says what it holds (HoverTips) inside a faint gold
/// ring, and a click uses it as its key would (SkillBarPress; the user, 2026-12-02).
/// <para>
/// Where it belongs: the SkillHUD prefab, placed in every gameplay scene. It finds the player through Player.Current /
/// Player.Spawned, so it needs no scene references.
/// </para>
/// </summary>
public sealed class SkillBarView : MonoBehaviour, IItemSlotHandler
{
    [Serializable]
    private sealed class Slot
    {
        public ItemSlotView view;
        [Tooltip("Filled (radial) image over the icon showing the cooldown left.")]
        public Image cooldown;
        [Tooltip("Optional: seconds left.")]
        public TMP_Text timer;
        [Tooltip("Optional: pulses when the skill is cast or refused.")]
        public Image flash;

        [NonSerialized] public float flashUntil = -1f;
        [NonSerialized] public CanvasGroup fade;
        [NonSerialized] public Color flashColor;
        [NonSerialized] public int shownSeconds = -1;
        [NonSerialized] public int shownCount = -1;
        [NonSerialized] public bool dimmed;
        // A faint gold ring while the pointer is on it (the user, 2026-12-02: "a faint yellow outline when you hover it").
        [NonSerialized] public Image hoverRim;
        // The count of a consumable (red at none) and whether none is carried (its icon greyed, as WoW and D4 grey an empty potion).
        [NonSerialized] public TMP_Text count;
        [NonSerialized] public Color countColour;
        [NonSerialized] public bool noneCarried;
    }

    private static readonly Color HoverRimColour = new Color(1f, 0.86f, 0.42f, 0.55f);

    // A skill that is aimed, clicked on the bar: its area follows the pointer until a click in the world casts it (-1: none), and the
    // frame that click was used on (it is no swing as well: PlayerInputHandler).
    private int aimingFrom = -1;
    private int aimingSince;
    private static int clickClaimedFrame = -1;

    /// <summary>True on the frame (and the next) a click in the world cast a skill aimed from the bar: that click swings nothing.</summary>
    public static bool ClaimsClick => clickClaimedFrame >= 0 && Time.frameCount - clickClaimedFrame <= 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => clickClaimedFrame = -1;

    [SerializeField] private Slot[] slots = new Slot[SkillLoadout.SlotCount];
    [SerializeField] private Color castColor = new Color(0.98f, 0.90f, 0.70f, 0.55f);
    [SerializeField] private Color refusedColor = new Color(0.85f, 0.18f, 0.12f, 0.6f);
    [SerializeField, Min(0.01f)] private float flashDuration = 0.35f;
    [Tooltip("Optional: hidden while there is no player.")]
    [SerializeField] private CanvasGroup group;

    private Player bound;
    private PlayerSkills skills;
    private ItemInventory inventory;
    private PlayerFocus focus;
    private PlayerCombat combat;
    [Tooltip("The pulse on the weapon art's slot while a free follow-up can be struck.")]
    [SerializeField] private Color followUpColor = new Color(0.98f, 0.80f, 0.40f, 0.5f);
    private Vector3 baseScale;
    private bool baseScaleKnown;
    // A slot of this bar being dragged onto another (-1: none), and the icon that follows the pointer meanwhile.
    private int dragFrom = -1;
    private Image dragGhost;

    private void OnEnable()
    {
        Player.Spawned += Bind;
        GameInput.KeysChanged += OnKeysChanged;
        GameOption.AnyChanged += OnOptionChanged;
        SetVisible(false);
        ApplySize();
        BuildPlate();
        // Only the slots take the pointer: the bar's own back and the slots' pictures let it through to the world (a click beside a
        // slot still swings, a building is still placed there).
        foreach (Graphic graphic in GetComponentsInChildren<Graphic>(true))
        {
            graphic.raycastTarget = false;
        }

        for (int i = 0; i < slots.Length; i++)
        {
            // The skill window is where skills are arranged; here a consumable can only be dropped on from the bag. The
            // slot's frame catches the drop, and only while the bag is open (CatchDrops): in play the bar never takes a click.
            slots[i]?.view?.Bind(this, i);
            if (slots[i]?.view != null && slots[i].view.TryGetComponent(out Image frame))
            {
                frame.raycastTarget = true;
            }

            Fit(i);
        }
    }

    // The hover and the click (the user, 2026-12-02: "Hovering over the skill bar should tell you about the skill or item you're hovering
    // over. It should also get a faint yellow outline when you hover it. Clicking it should use that skill or item"). Made once per slot.
    private void Fit(int index)
    {
        Slot slot = slots[index];
        if (slot?.view == null || slot.hoverRim != null)
        {
            return;
        }

        var rect = (RectTransform)slot.view.transform;
        Keycap(rect);
        Transform countLabel = rect.Find("Count");
        if (countLabel != null && countLabel.TryGetComponent(out slot.count))
        {
            slot.countColour = slot.count.color;
        }

        slot.hoverRim = HearthKit.Rim(rect, 1f, 1.3f);
        slot.hoverRim.color = HoverRimColour;
        slot.hoverRim.enabled = false;
        HoverTips.Add(slot.view.gameObject, () => TipFor(index));
        slot.view.gameObject.AddComponent<SkillBarPress>().Pressed = down => Press(index, down);
    }

    // The UI review of 2026-12-07: the slots floated over the world with nothing holding them together (WoW, D4 and PoE2 set
    // theirs in a plate), the skills and the consumables ran into each other, and the key in each corner was a small number lost on
    // a bright icon. A dark card with the Hearthline gold rim behind the bar (the prefab's own old plate stays off, as Hearthline
    // left it), a gold rule between the skills and the consumables, and each key on a dark keycap.
    private const string PlateName = "Hearthline Plate";
    private const float PlatePad = 5f;
    private RectTransform plate;
    private Image itemRule;
    // Each slot's left and right edge in the bar's own space (the slots stand at fixed places: no layout group).
    private float[] slotLeft, slotRight;

    private void BuildPlate()
    {
        var bar = (RectTransform)transform;
        if (bar.Find(PlateName) != null || UIStyle.Current == null)
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        slotLeft = new float[slots.Length];
        slotRight = new float[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            RectTransform slotRect = SlotRect(i);
            if (slotRect != null)
            {
                slotLeft[i] = bar.InverseTransformPoint(slotRect.TransformPoint(new Vector3(slotRect.rect.xMin, 0f, 0f))).x;
                slotRight[i] = bar.InverseTransformPoint(slotRect.TransformPoint(new Vector3(slotRect.rect.xMax, 0f, 0f))).x;
            }
        }

        plate = HearthKit.Card(bar, PlateName, 0f, 0f, 0f, 0f, 0.5f, HearthKit.Faded(style.Panel, 0.82f), 2.2f);
        plate.anchorMin = Vector2.zero;
        plate.anchorMax = Vector2.one;
        plate.pivot = new Vector2(0.5f, 0.5f);
        plate.offsetMin = new Vector2(-PlatePad, -PlatePad);
        plate.offsetMax = new Vector2(PlatePad, PlatePad);
        int first = FirstSlotSibling();
        plate.SetSiblingIndex(first);

        // Between the last skill and the first consumable: the slots stand at fixed places (no layout group), so measured once here.
        RectTransform lastSkill = SlotRect(SkillLoadout.SkillSlotCount - 1), firstItem = SlotRect(SkillLoadout.SkillSlotCount);
        if (lastSkill != null && firstItem != null)
        {
            float right = bar.InverseTransformPoint(lastSkill.TransformPoint(new Vector3(lastSkill.rect.xMax, 0f, 0f))).x;
            float left = bar.InverseTransformPoint(firstItem.TransformPoint(new Vector3(firstItem.rect.xMin, 0f, 0f))).x;
            float height = lastSkill.rect.height * lastSkill.localScale.y;
            // Placed from its anchor (the bar's left edge); the edges above are in the bar's own space (from its pivot).
            RectTransform rule = CodeUI.Box("Skill Item Rule", bar, new Vector2(0f, 0.5f), new Vector2(1.2f, height * 0.8f),
                new Vector2((right + left) * 0.5f - bar.rect.xMin, 0f));
            itemRule = rule.gameObject.AddComponent<Image>();
            itemRule.color = HearthKit.Faded(style.Accent, 0.55f);
            itemRule.raycastTarget = false;
            rule.SetSiblingIndex(first + 1);
        }
    }

    // The plate holds the slots shown (in a Contextual HUD the empty ones fade out: an early bar of one skill sat in a long empty
    // plate), from the first to the last, and slides when one comes or goes; the rule only while there are skills and consumables both.
    private void FitPlate(bool[] shown)
    {
        if (plate == null || slotLeft == null)
        {
            return;
        }

        int first = -1, last = -1;
        bool skillShown = false, itemShown = false;
        for (int i = 0; i < shown.Length && i < slotLeft.Length; i++)
        {
            if (!shown[i])
            {
                continue;
            }

            first = first < 0 ? i : first;
            last = i;
            skillShown |= i < SkillLoadout.SkillSlotCount;
            itemShown |= i >= SkillLoadout.SkillSlotCount;
        }

        plate.gameObject.SetActive(first >= 0);
        if (itemRule != null)
        {
            itemRule.enabled = skillShown && itemShown;
        }

        if (first < 0)
        {
            return;
        }

        var bar = (RectTransform)transform;
        Vector2 min = new Vector2(slotLeft[first] - bar.rect.xMin - PlatePad, -PlatePad);
        Vector2 max = new Vector2(slotRight[last] - bar.rect.xMax + PlatePad, PlatePad);
        float step = 900f * Time.unscaledDeltaTime;
        plate.offsetMin = Vector2.MoveTowards(plate.offsetMin, min, step);
        plate.offsetMax = Vector2.MoveTowards(plate.offsetMax, max, step);
    }

    private int FirstSlotSibling()
    {
        foreach (Slot slot in slots)
        {
            if (slot?.view != null)
            {
                return slot.view.transform.GetSiblingIndex();
            }
        }

        return transform.childCount;
    }

    private RectTransform SlotRect(int index) =>
        index >= 0 && index < slots.Length && slots[index]?.view != null ? (RectTransform)slots[index].view.transform : null;

    // A dark rounded chip under the key in the slot's top-left corner, and the key a little larger and in parchment.
    private static void Keycap(RectTransform slot)
    {
        Transform key = slot.Find("Tier");
        if (key == null || !key.TryGetComponent(out TMP_Text label) || slot.Find("Keycap") != null)
        {
            return;
        }

        label.fontSize = 17f;
        label.fontStyle = FontStyles.Bold;
        label.margin = new Vector4(2f, -1f, 0f, 0f);
        RectTransform cap = CodeUI.Box("Keycap", slot, new Vector2(0f, 1f), new Vector2(22f, 22f), new Vector2(14f, -14f));
        var chip = cap.gameObject.AddComponent<Image>();
        HearthKit.Sliced(chip, UIStyle.Current != null ? UIStyle.Current.Card : null, 3f);
        chip.color = new Color(0.03f, 0.03f, 0.03f, 0.72f);
        chip.raycastTarget = false;
        cap.SetSiblingIndex(key.GetSiblingIndex());
    }

    private HoverTips.Tip TipFor(int index)
    {
        if (skills == null)
        {
            return default;
        }

        ItemDefinition item = skills.Loadout.GetItem(index);
        if (item != null)
        {
            int carried = inventory != null ? inventory.CountCarried(item) : 0;
            return HoverTips.Describe(item, $"<color={UIStyle.Current.AccentHex}>On the skill bar: {PlayerInputHandler.SkillKeyLabel(index)} or a click uses it ({carried} carried).</color>");
        }

        SkillDefinition skill = skills.Loadout.Get(index);
        return skill != null ? HoverTips.Describe(skill, null, index) : default;
    }

    // In play only: with the bag or the skill book open the bar is being arranged, and a press there starts a drag. The key's own checks
    // hold for a click too (a conversation asking, the bag claiming the number keys, anything else holding the controls). An aimed skill
    // is aimed (its area follows the pointer) and cast by the next click in the world: cast at once it went toward the bar.
    private void Press(int index, bool down)
    {
        PlayerStateMachine machine = bound != null ? bound.GetComponent<PlayerStateMachine>() : null;
        if (machine == null || skills == null || Arranging)
        {
            return;
        }

        if (!down)
        {
            if (aimingFrom != index)
            {
                machine.ReleaseSkill(index);
            }

            return;
        }

        if (DialogueBox.IsAsking || ItemInventoryWindow.ClaimsKeys || PlayerControl.HeldOn(bound.gameObject) || !bound.Health.IsAlive)
        {
            return;
        }

        SkillDefinition skill = skills.Loadout.Get(index);
        if (skill != null && skill.IsAimed)
        {
            if (aimingFrom >= 0)
            {
                skills.CancelAim();
            }

            machine.AimSkill(index);
            aimingFrom = index;
            aimingSince = Time.frameCount;
            return;
        }

        machine.RequestSkill(index);
    }

    // A skill aimed from the bar: a left click in the world casts it there; a right click or Escape lets it go.
    private void UpdateClickAim()
    {
        if (aimingFrom < 0 || Time.frameCount == aimingSince)
        {
            return;
        }

        PlayerStateMachine machine = bound != null ? bound.GetComponent<PlayerStateMachine>() : null;
        UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
        UnityEngine.InputSystem.Keyboard keys = UnityEngine.InputSystem.Keyboard.current;
        // PlayerSkills holds what is aimed; the bar only remembers that it began it. Let go there (a window opened, the hands taken, the
        // aim refused, its key pressed and let go), it is let go here too: kept, the next click in the world swung nothing.
        if (machine == null || skills == null || mouse == null || skills.AimingSlot != aimingFrom)
        {
            aimingFrom = -1;
            return;
        }

        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        if (mouse.leftButton.wasPressedThisFrame && !overUI)
        {
            clickClaimedFrame = Time.frameCount;
            machine.ReleaseSkill(aimingFrom);
            aimingFrom = -1;
        }
        else if (mouse.rightButton.wasPressedThisFrame || (keys != null && keys.escapeKey.wasPressedThisFrame))
        {
            skills.CancelAim();
            aimingFrom = -1;
        }
    }

    private static bool Arranging => ItemDrag.Active || SkillsWindow.IsOpen
        || (UIStateManager.Current != null && (UIStateManager.Current.IsOpen(UIWindowId.Items) || UIStateManager.Current.IsOpen(UIWindowId.Skills)));

    private void OnDisable()
    {
        Player.Spawned -= Bind;
        GameInput.KeysChanged -= OnKeysChanged;
        GameOption.AnyChanged -= OnOptionChanged;
        EndBarDrag();
        Unbind();
    }

    private void OnOptionChanged(GameOption option)
    {
        if (option == GameOptions.SkillBarSize)
        {
            ApplySize();
        }
    }

    // The bar grows from its bottom centre (its pivot), so it stays on the screen's edge at any size.
    private void ApplySize()
    {
        if (!baseScaleKnown)
        {
            baseScale = transform.localScale;
            baseScaleKnown = true;
        }

        transform.localScale = baseScale * GameOptions.SkillBarSize.Value;
    }

    // ----- Dropping a consumable from the bag -----

    public void OnSlotDropped(ItemSlotView target)
    {
        if (skills != null && target != null && dragFrom >= 0)
        {
            int from = dragFrom;
            EndBarDrag();
            SkillDefinition moving = skills.Loadout.Get(from), there = skills.Loadout.Get(target.Index);
            if (!SkillLoadout.Fits(target.Index, moving))
            {
                SkillWindow.SayDoesNotFit(target.Index, moving);
            }
            else if (!SkillLoadout.Fits(from, there))
            {
                SkillWindow.SayDoesNotFit(from, there);
            }
            else if (skills.Loadout.Move(from, target.Index))
            {
                GameMessages.Post($"Moved to {PlayerInputHandler.SkillKeyLabel(target.Index)} on the skill bar.", MessageKind.Info);
            }

            return;
        }

        if (skills == null || !ItemDrag.Active || target == null)
        {
            return;
        }

        ItemStack stack = ItemDrag.Source.GetSlot(ItemDrag.Index);
        if (stack.IsEmpty)
        {
            return;
        }

        if (!QuickItems.Accepts(stack.Item))
        {
            GameMessages.Post("Only things you can use go on the skill bar.", MessageKind.Warning);
            return;
        }

        SkillDefinition replaced = skills.Loadout.Get(target.Index);
        if (skills.Loadout.EquipItem(target.Index, stack.Item))
        {
            GameMessages.Post($"{stack.Item.DisplayName} is on the skill bar: {PlayerInputHandler.SkillKeyLabel(target.Index)} uses it"
                + (replaced != null ? $" ({replaced.DisplayName} went back to the skill book)." : "."), MessageKind.Info);
        }
    }

    public void OnSlotClicked(ItemSlotView slot, PointerEventData eventData)
    {
    }

    // ----- Reordering the bar by dragging one of its slots onto another -----

    public void OnSlotDragStarted(ItemSlotView slot, PointerEventData eventData)
    {
        // Arranged only while the bag or the skill book is open: in play a press is a cast (SkillBarPress), never a drag.
        if (skills == null || slot == null || skills.Loadout.IsEmpty(slot.Index) || !Arranging)
        {
            return;
        }

        dragFrom = slot.Index;
        SkillDefinition skill = skills.Loadout.Get(slot.Index);
        ItemDefinition item = skills.Loadout.GetItem(slot.Index);
        Sprite sprite = skill != null ? skill.Icon : item != null ? item.Icon : null;
        if (dragGhost == null)
        {
            var go = new GameObject("Skill Bar Drag", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            dragGhost = go.AddComponent<Image>();
            dragGhost.raycastTarget = false;
            dragGhost.preserveAspect = true;
            var ghostRect = (RectTransform)go.transform;
            // Anchored at the bar's pivot, so a point local to the bar is where the ghost goes.
            ghostRect.anchorMin = ghostRect.anchorMax = ((RectTransform)transform).pivot;
            ghostRect.sizeDelta = ((RectTransform)slot.transform).rect.size * 0.9f;
        }

        dragGhost.sprite = sprite;
        dragGhost.color = new Color(1f, 1f, 1f, 0.8f);
        dragGhost.transform.SetAsLastSibling();
        dragGhost.gameObject.SetActive(sprite != null);
        OnSlotDragged(eventData);
    }

    public void OnSlotDragged(PointerEventData eventData)
    {
        if (dragFrom < 0 || dragGhost == null || eventData == null)
        {
            return;
        }

        var parent = (RectTransform)dragGhost.transform.parent;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out Vector2 local))
        {
            ((RectTransform)dragGhost.transform).anchoredPosition = local;
        }
    }

    // Let go anywhere else: nothing moves.
    public void OnSlotDragEnded() => EndBarDrag();

    private void EndBarDrag()
    {
        dragFrom = -1;
        if (dragGhost != null)
        {
            dragGhost.gameObject.SetActive(false);
        }
    }

    public void OnSlotHovered(ItemSlotView slot) => LightRim(slot, true);

    public void OnSlotUnhovered(ItemSlotView slot) => LightRim(slot, false);

    private void LightRim(ItemSlotView view, bool lit)
    {
        Slot slot = view != null && view.Index >= 0 && view.Index < slots.Length ? slots[view.Index] : null;
        if (slot?.hoverRim != null)
        {
            // An empty slot shows nothing to use: no ring.
            slot.hoverRim.enabled = lit && skills != null && !skills.Loadout.IsEmpty(view.Index);
        }
    }

    // Each slot shows the key or button that casts it.
    private void OnKeysChanged()
    {
        FadeForWindows();
        if (skills == null)
        {
            return;
        }

        for (int i = 0; i < slots.Length; i++)
        {
            OnSlotChanged(i);
        }
    }

    private void Bind(Player player)
    {
        if (player == bound)
        {
            return;
        }

        Unbind();
        bound = player;
        skills = bound != null ? bound.Skills : null;
        inventory = bound != null ? bound.GetComponent<ItemInventory>() : null;
        focus = bound != null ? bound.GetComponent<PlayerFocus>() : null;
        combat = bound != null ? bound.GetComponent<PlayerCombat>() : null;
        if (skills == null)
        {
            return;
        }

        skills.Loadout.SlotChanged += OnSlotChanged;
        skills.SkillCast += OnSkillCast;
        skills.CastRefused += OnCastRefused;
        skills.BarItemUsed += OnBarItemUsed;
        for (int i = 0; i < slots.Length; i++)
        {
            OnSlotChanged(i);
        }

        SetVisible(true);
    }

    private void Unbind()
    {
        // The player may already be destroyed (scene change); its events went with it.
        if (!ReferenceEquals(skills, null) && skills != null)
        {
            skills.Loadout.SlotChanged -= OnSlotChanged;
            skills.SkillCast -= OnSkillCast;
            skills.CastRefused -= OnCastRefused;
            skills.BarItemUsed -= OnBarItemUsed;
        }

        bound = null;
        skills = null;
        inventory = null;
    }

    private void OnSlotChanged(int index)
    {
        if (index < 0 || index >= slots.Length || slots[index]?.view == null)
        {
            return;
        }

        SkillDefinition skill = skills.Loadout.Get(index);
        ItemDefinition item = skills.Loadout.GetItem(index);
        if (item != null)
        {
            // A consumable: its icon and how many are carried (greyed when none).
            int carried = inventory != null ? inventory.CountCarried(item) : 0;
            slots[index].view.Show(item.Icon, Color.clear, PlayerInputHandler.SkillKeyLabel(index), carried.ToString(), isLocked: carried <= 0);
            slots[index].view.SetPlaceholder("");
            slots[index].shownCount = carried;
            slots[index].noneCarried = carried <= 0;
            if (slots[index].count != null)
            {
                slots[index].count.color = carried <= 0 && UIStyle.Current != null
                    ? Color.Lerp(UIStyle.Current.Danger, slots[index].countColour, 0.25f) : slots[index].countColour;
            }
        }
        else
        {
            // An empty skill slot says what kind goes there (it is only seen while the bar is being arranged).
            slots[index].view.Show(
                skill != null ? skill.Icon : null,
                skill != null ? SkillSchools.ColorOf(skill.School) : Color.clear,
                PlayerInputHandler.SkillKeyLabel(index));
            // The kind it takes, in the kind's colour, as in the skill window.
            Color? takes = null;
            foreach (SkillKind kind in SkillLoadout.SlotTakes(index))
            {
                takes = SkillKinds.Colour(kind);
            }

            slots[index].view.SetPlaceholder(skill == null ? SkillLoadout.SlotBadge(index) : "", takes);
            slots[index].shownCount = -1;
            slots[index].noneCarried = false;
        }

        slots[index].shownSeconds = -1;
        slots[index].dimmed = false; // Show set the icon afresh: UpdateSlot greys it again if it still can't be paid for
    }

    private void OnSkillCast(int index, SkillDefinition skill) => Flash(index, castColor);

    private void OnBarItemUsed(int index, ItemDefinition item) => Flash(index, castColor);

    private void OnCastRefused(int index, SkillCastResult result)
    {
        if (result != SkillCastResult.EmptySlot)
        {
            Flash(index, refusedColor);
        }
    }

    private void Flash(int index, Color color)
    {
        if (index >= 0 && index < slots.Length && slots[index] != null)
        {
            slots[index].flashColor = color;
            slots[index].flashUntil = Time.unscaledTime + flashDuration;
        }
    }

    private void Update()
    {
        if (bound == null)
        {
            if (Player.Current != null)
            {
                Bind(Player.Current);
            }
            else if (group != null && group.alpha > 0f)
            {
                SetVisible(false);
            }
        }

        FadeForWindows();
        if (skills == null)
        {
            return;
        }

        UpdateClickAim();

        // Empty slots, in a Contextual HUD, only while something could go into them (dragged, or the skills window open): four empty
        // frames sat beside five filled ones all game (the HUD review of 2026-11-18). Faded, not removed, so every key keeps its place.
        // The ability book (K, UIWindowId.Skills) too: that is where the bar is arranged, and its empty slots say what kind they take.
        bool showEmpty = HudRules.ShowsEverything || ItemDrag.Active || SkillsWindow.IsOpen
            || (UIStateManager.Current != null && (UIStateManager.Current.IsOpen(UIWindowId.Skills)
                // With the bag open the bar is shown so a hovered item can go on it by its number: its empty slots are the targets
                // (design review 2026-11-28: one slot and nothing to aim at).
                || UIStateManager.Current.IsOpen(UIWindowId.Items)));
        if (shownSlots == null || shownSlots.Length != slots.Length)
        {
            shownSlots = new bool[slots.Length];
        }

        for (int i = 0; i < slots.Length; i++)
        {
            UpdateSlot(slots[i], skills.Loadout.Get(i));
            ItemDefinition item = skills.Loadout.GetItem(i);
            if (item != null && slots[i] != null && inventory != null && inventory.CountCarried(item) != slots[i].shownCount)
            {
                OnSlotChanged(i);
            }

            shownSlots[i] = showEmpty || item != null || skills.Loadout.Get(i) != null;
            FadeEmpty(slots[i], shownSlots[i]);
        }

        FitPlate(shownSlots);
    }

    private bool[] shownSlots;

    private static void FadeEmpty(Slot slot, bool shown)
    {
        if (slot?.view == null)
        {
            return;
        }

        if (slot.fade == null && !slot.view.TryGetComponent(out slot.fade))
        {
            slot.fade = slot.view.gameObject.AddComponent<CanvasGroup>();
        }

        slot.fade.alpha = Mathf.MoveTowards(slot.fade.alpha, shown ? 1f : 0f, 6f * Time.unscaledDeltaTime);
        // Still a drop target while dragging (showEmpty), so a faded slot never takes a click it can't be seen to.
        slot.fade.blocksRaycasts = shown;
    }

    private void UpdateSlot(Slot slot, SkillDefinition skill)
    {
        if (slot == null)
        {
            return;
        }

        float fraction = skill != null ? skills.CooldownFraction(skill) : 0f;
        if (slot.cooldown != null)
        {
            slot.cooldown.enabled = fraction > 0f;
            slot.cooldown.fillAmount = fraction;
        }

        if (slot.timer != null)
        {
            int seconds = fraction > 0f ? Mathf.CeilToInt(skills.CooldownRemaining(skill)) : 0;
            if (seconds != slot.shownSeconds)
            {
                slot.shownSeconds = seconds;
                slot.timer.SetText(seconds > 0 ? "{0}" : "", seconds);
            }
        }

        // Grey while no Focus circle is full to pay for it (an art's free follow-up needs none): it showed ready until pressed.
        bool followUp = skill != null && skill.WeaponArt == WeaponArtSlot.Own && combat != null && combat.ArtFollowUpOpen;
        bool unpaid = skill != null && focus != null && !followUp
            && (skill.WeaponArt != WeaponArtSlot.None ? !focus.HasCircle : focus.Circles < PlayerSkills.CirclesFor(skill));
        // And while a weapon's own technique hasn't its weapon in hand (swapped away with Z).
        unpaid |= skill != null && !skill.CastsWith(combat != null ? combat.Weapon : null);
        // And a consumable none of which is carried.
        unpaid |= skill == null && slot.noneCarried;
        if (slot.view != null && unpaid != slot.dimmed)
        {
            slot.dimmed = unpaid;
            slot.view.SetDimmed(unpaid);
        }

        if (slot.flash != null)
        {
            float t = slot.flashUntil >= 0f ? Mathf.Clamp01((slot.flashUntil - Time.unscaledTime) / flashDuration) : 0f;
            if (t > 0f)
            {
                slot.flash.enabled = true;
                Color color = slot.flashColor;
                color.a *= t;
                slot.flash.color = color;
            }
            else if (followUp)
            {
                // The art may be struck again, free: the slot pulses gold until the window shuts.
                slot.flashUntil = -1f;
                slot.flash.enabled = true;
                Color color = followUpColor;
                color.a *= 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 14f);
                slot.flash.color = color;
            }
            else
            {
                slot.flash.enabled = false;
                slot.flashUntil = -1f;
            }
        }
    }

    // Out of the way while a window covers the screen (as the rest of the HUD, HudGivesWay), except the bag and the skill window:
    // putting things on the bar from the bag (hover, then a number key) shows where they went. Not the character sheet any more: its
    // foot reaches the bar (design review 2026-11-28).
    private void FadeForWindows()
    {
        if (group == null || bound == null)
        {
            return;
        }

        UIStateManager ui = UIStateManager.Current;
        // Not the character sheet: it covers the bar (review 2026-11-28). Nor the skill book: it has its own bar, and two showed (the
        // UI review of 2026-12-07).
        bool bagOpen = ui != null && ui.IsOpen(UIWindowId.Items) && !ui.IsOpen(UIWindowId.Skills);
        bool hide = HudGivesWay.Covered && !bagOpen;
        float target = hide ? 0f : 1f;
        if (group.alpha != target)
        {
            group.alpha = Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime * 7f);
        }

        // Takes the pointer while it can be seen: a stack dragged from the bag, and in play a hover tells what a slot holds and a click
        // uses it (the user, 2026-12-02). A click on the bar is then not a swing (PlayerInputHandler: clicks over the UI don't attack).
        bool takesPointer = group.alpha > 0.5f;
        if (group.blocksRaycasts != takesPointer)
        {
            group.blocksRaycasts = takesPointer;
        }
    }

    private void SetVisible(bool visible)
    {
        if (group != null)
        {
            group.alpha = visible ? 1f : 0f;
        }
    }
}
