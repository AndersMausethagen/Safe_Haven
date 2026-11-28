using UnityEngine;

/// <summary>
/// Applies the equipped backpack (the character screen's Backpack slot): its extra carry weight to the bag's weight
/// budget, and its extra bag slots to the ItemInventory. Unequipping or losing it shrinks the bag again; a worn backpack that
/// breaks keeps its room and weight, but the bag takes nothing new until it is repaired (ItemInventory.IsTorn, 2026-11-28).
/// Players without gear slots (no PlayerEquipment) use the best unbroken backpack carried in the bag or safe pocket instead.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(ItemInventory))]
public sealed class BackpackCapacity : MonoBehaviour
{
    private ItemInventory items;
    private PlayerEquipment equipment;
    private ItemDefinition applied;

    /// <summary>The backpack whose bonus is applied, or null.</summary>
    public ItemDefinition Applied => applied;

    private void Awake()
    {
        items = GetComponent<ItemInventory>();
        equipment = GetComponent<PlayerEquipment>();
    }

    private void OnEnable()
    {
        if (equipment != null)
        {
            equipment.Gear.Slots.SlotChanged += OnSlotChanged;
        }
        else
        {
            items.Container.SlotChanged += OnSlotChanged;
            if (items.SafePocket != null)
            {
                items.SafePocket.SlotChanged += OnSlotChanged;
            }
        }

        Apply();
    }

    private void OnDisable()
    {
        if (equipment != null)
        {
            equipment.Gear.Slots.SlotChanged -= OnSlotChanged;
        }
        else
        {
            items.Container.SlotChanged -= OnSlotChanged;
            if (items.SafePocket != null)
            {
                items.SafePocket.SlotChanged -= OnSlotChanged;
            }
        }

        items.Container.RemoveWeightBonus(this);
        items.SetBonusSlots(0);
        items.SetTorn(false);
        applied = null;
    }

    private void OnSlotChanged(int slot) => Apply();

    private void Apply()
    {
        ItemDefinition best = null;
        int slotBonus = 0;
        bool torn = false;
        if (equipment != null)
        {
            // A worn pack that breaks keeps its room and its weight: the bag only takes nothing new until it is mended (ItemInventory.IsTorn).
            ItemStack pack = equipment.Gear.Get(GearSlot.Backpack);
            Consider(pack, ref best, ref slotBonus, true);
            torn = pack.IsBroken;
        }
        else
        {
            Consider(items.Container, ref best, ref slotBonus);
            Consider(items.SafePocket, ref best, ref slotBonus);
        }

        if (torn && !items.IsTorn && Player.IsPlayer(gameObject))
        {
            GameMessages.Post("Your pack is torn: nothing new goes into your bag until it is mended at " +
                              $"{DurabilitySettings.Current.RepairPlaces}. What it holds stays.", MessageKind.Warning);
        }

        items.SetTorn(torn, equipment != null ? equipment.Gear.Slots : null);
        items.SetBonusSlots(slotBonus);

        if (best == applied)
        {
            return;
        }

        applied = best;
        if (best == null)
        {
            items.Container.RemoveWeightBonus(this);
        }
        else
        {
            items.Container.SetWeightBonus(this, best.CarryCapacityBonus);
        }
    }

    private static void Consider(ItemContainer container, ref ItemDefinition best, ref int slotBonus)
    {
        if (container == null)
        {
            return;
        }

        for (int i = 0; i < container.SlotCount; i++)
        {
            Consider(container.GetSlot(i), ref best, ref slotBonus);
        }
    }

    private static void Consider(ItemStack stack, ref ItemDefinition best, ref int slotBonus, bool evenBroken = false)
    {
        ItemDefinition item = stack.Item;
        if (item == null || !item.IsBackpack || (stack.IsBroken && !evenBroken))
        {
            return;
        }

        slotBonus = Mathf.Max(slotBonus, item.BagSlotBonus);
        if (item.CarryCapacityBonus > 0 && (best == null || item.CarryCapacityBonus > best.CarryCapacityBonus))
        {
            best = item;
        }
    }
}