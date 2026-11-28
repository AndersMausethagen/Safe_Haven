using UnityEngine;

/// <summary>
/// Durability in points (the user, 2026-11-28: "not a percentage but a given number: worse gear has lower durability, higher tiers more,
/// and gear loses a given sum on wear"; Docs/DurabilityResearch_2026-11-28.md). A piece's most durability is its kind's times its tier's
/// multiplier (DurabilitySettings.MostDurabilityOf) or its own (ItemDefinition › Max Durability); wear takes points off it. The save and
/// the co-op messages keep the share left (ItemStack.Durability), so old saves need nothing and a balance change keeps each piece's share.
/// Every wear in points goes through <see cref="Wear"/>: the armour a blow finds, a blocked shield, the weapon that lands, the backpack
/// struck, the tool's glancing blow. Lanterns (hours) and waterskins (water) keep their own measures.
/// </summary>
public static class GearWear
{
    /// <summary>The most durability of <paramref name="item"/> in points; 0 for what doesn't wear in points.</summary>
    public static int MostOf(ItemDefinition item)
    {
        if (item == null)
        {
            return 0;
        }

        int own = item.MaxDurabilityOverride;
        int worked = DurabilitySettings.Current != null ? DurabilitySettings.Current.MostDurabilityOf(item) : 0;
        return worked <= 0 ? 0 : own > 0 ? own : worked;
    }

    /// <summary>The points left in <paramref name="stack"/>, rounded up: a piece with any left never reads 0.</summary>
    public static int PointsLeft(ItemStack stack)
    {
        int most = stack.IsEmpty ? 0 : MostOf(stack.Item);
        return most <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt(stack.Durability * most - 0.0001f), 0, most);
    }

    /// <summary>"212/300", or "" for what doesn't wear in points.</summary>
    public static string Shown(ItemStack stack)
    {
        int most = stack.IsEmpty ? 0 : MostOf(stack.Item);
        return most <= 0 ? "" : $"{PointsLeft(stack)}/{most}";
    }

    /// <summary>
    /// Takes <paramref name="points"/> off the piece in slot <paramref name="index"/>, saying once when it falls to worn (Worn Warning At);
    /// PlayerEquipment says when one breaks. Returns its durability share after, or -1 when nothing wore (an empty slot, a broken piece,
    /// what doesn't wear in points).
    /// </summary>
    public static float Wear(ItemContainer slots, int index, float points, string warnedName = null)
    {
        if (points <= 0f || slots == null || index < 0 || index >= slots.SlotCount)
        {
            return -1f;
        }

        ItemStack stack = slots.GetSlot(index);
        int most = stack.IsEmpty ? 0 : MostOf(stack.Item);
        if (most <= 0 || stack.IsBroken)
        {
            return -1f;
        }

        float before = stack.Durability;
        float after = Mathf.Max(0f, before - points / most);
        slots.SetDurability(index, after);
        float warnAt = DurabilitySettings.Current.WornWarningAt;
        if (after > 0.0001f && before > warnAt && after <= warnAt)
        {
            GameMessages.Post($"{warnedName ?? stack.Item.DisplayName} is badly worn ({PointsLeft(slots.GetSlot(index))}/{most}). Repair it at " +
                              $"{DurabilitySettings.Current.RepairPlaces} before it breaks.", MessageKind.Warning);
        }

        return after;
    }
}
