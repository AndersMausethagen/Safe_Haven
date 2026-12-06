using UnityEngine;

/// <summary>
/// Death and repair rules for deployed equipment (GDD §8.3, §13.4, design decisions of the first-90-minutes pass):
/// tools, weapons and backpacks the player carried through the portal are kept when a raid fails, but lose durability.
/// Gear at 0% is broken: kept, but useless until repaired. Use wears gear in one way only: a glancing blow (a missed
/// timing press) in the gathering minigame chips the axe or pickaxe.
/// Repairing at the repair station costs a share of the item's recipe, scaled by how damaged it is. Read by
/// PlayerSnapshot.AfterFailedRaid, PlayerGathering and Repairs.
/// </summary>
[CreateAssetMenu(fileName = "DurabilitySettings", menuName = "Safe Haven/Settings/Durability Settings")]
public sealed class DurabilitySettings : GameSettings<DurabilitySettings>
{
    [Header("Durability in points (Docs/DurabilityResearch_2026-11-28.md)")]
    [Tooltip("Each piece's most durability is its kind's below times its tier's multiplier here (index = tier 0-5): better gear lasts " +
             "longer (the user, 2026-11-28: \"not a percentage but a given number: worse gear lower durability, higher tiers more\"). " +
             "An item's own Max Durability overrides it. Wear takes points off; the save keeps the share left, so a change here keeps " +
             "every piece's share.")]
    [SerializeField] private float[] tierMultiplier = { 0.7f, 1f, 1.5f, 2.2f, 3.2f, 4.5f };
    [Tooltip("Tier I most durability of a weapon (melee, bow, staff): about 110 blows land in a tier I raid.")]
    [SerializeField, Min(1)] private int weaponDurability = 300;
    [SerializeField, Min(1)] private int shieldDurability = 160;
    [Tooltip("Axes, pickaxes, sickles, fishing rods.")]
    [SerializeField, Min(1)] private int toolDurability = 100;
    [SerializeField, Min(1)] private int backpackDurability = 120;
    [Tooltip("Rings and amulets: worn only by a failed raid, as they aren't struck.")]
    [SerializeField, Min(1)] private int jewelleryDurability = 50;
    [Tooltip("Body armour, by how often a blow finds the piece (ArmourWear): the chest most.")]
    [SerializeField, Min(1)] private int chestDurability = 120;
    [SerializeField, Min(1)] private int headDurability = 60;
    [SerializeField, Min(1)] private int handsDurability = 50;
    [SerializeField, Min(1)] private int feetDurability = 40;
    [SerializeField, Min(1)] private int waistDurability = 25;

    [Header("Failed raids")]
    [Tooltip("Share of its most durability each piece of deployed equipment loses when a raid fails, by tier (index = tier 0-5): higher " +
             "tiers suffer a little less.")]
    [SerializeField] private float[] failedRaidShareByTier = { 0.25f, 0.25f, 0.2f, 0.17f, 0.14f, 0.12f };
    [Tooltip("The share used when an item's tier is past the list.")]
    [SerializeField, Range(0f, 1f)] private float lossOnFailedRaid = 0.25f;

    [Header("Use")]
    [Tooltip("Points a gathering tool loses on each glancing blow in the timing minigame. A clean blow costs nothing.")]
    [SerializeField, Min(0f)] private float toolPointsPerGlancingBlow = 2f;
    [Tooltip("Points the weapon loses for a blow that lands, once a swing however many it hits. A miss costs nothing.")]
    [SerializeField, Min(0f)] private float weaponPointsPerBlow = 1f;
    [Tooltip("Points for a heavy or charged blow or a weapon art.")]
    [SerializeField, Min(0f)] private float weaponPointsPerHeavyBlow = 2f;

    [Header("Wear in a fight")]
    [Tooltip("Points the piece of armour a blow strikes loses to a blow of Armour Wear Reference Damage, more for a harder blow (up to 3x) " +
             "and less for a lighter one (down to a quarter). One piece a blow, picked by how much of the body it covers (ArmourWear). " +
             "Broken armour stops protecting (the user's playtest, 2026-11-21: \"Armor should suffer damage as we get attacked\").")]
    [SerializeField, Min(0f)] private float armourPointsPerBlow = 3f;
    [Tooltip("The blow (damage before armour) that wears armour by exactly Armour Points Per Blow.")]
    [SerializeField, Min(1f)] private float armourWearReferenceDamage = 15f;
    [Tooltip("Points a shield loses to a blocked blow of the reference damage. A parry costs nothing.")]
    [SerializeField, Min(0f)] private float shieldPointsPerBlock = 3f;
    [Tooltip("Points the worn backpack loses to every blow that lands on the player, scaled like armour (the user, 2026-11-28: \"the " +
             "backpack should take some damage in a fight, especially from attacks from behind\").")]
    [SerializeField, Min(0f)] private float backpackPointsPerBlow = 1f;
    [Tooltip("Times as much for a blow from behind.")]
    [SerializeField, Min(1f)] private float backpackRearMultiplier = 3f;
    [Tooltip("A blow is from behind when its direction along the player's facing is above this (0.5: the rear 120°).")]
    [SerializeField, Range(-1f, 1f)] private float rearDot = 0.5f;
    [Tooltip("A piece of armour worn down to this says so once (\"worn\"), before it breaks.")]
    [SerializeField, Range(0f, 0.5f)] private float wornWarningAt = 0.2f;
    [Tooltip("Generated gear (LocalSpawn) shows its worn texture, grime, scratches and rust, at or below this share of its durability, " +
             "and as made again once repaired above it.")]
    [SerializeField, Range(0f, 1f)] private float wornLookBelow = 0.4f;

    [Header("Repairs")]
    [Tooltip("Where gear is repaired.")]
    [SerializeField] private CraftingStationType repairStation = CraftingStationType.Workbench;
    [Tooltip("Other stations gear is repaired at too (each needs a Repair Bench on its prefab): the Smithy (the user, 2026-11-22: \"there " +
             "is no repair button on the smithy\").")]
    [SerializeField] private System.Collections.Generic.List<CraftingStationType> alsoRepairsAt = new System.Collections.Generic.List<CraftingStationType> { CraftingStationType.Anvil };
    [Tooltip("Share of the item's recipe a full repair (from broken) costs. 0.5 = half the recipe.")]
    [SerializeField, Min(0f)] private float fullRepairCostShare = 0.5f;
    [Tooltip("Every material in a repair costs at least this many.")]
    [SerializeField, Min(0)] private int minimumCostPerMaterial = 1;
    [Tooltip("Breaking gear down at the Workshop (Salvage): the share of its recipe's materials it gives back in full condition, " +
             "less as it wears. Junk finds give what their item's Breaks Into says instead.")]
    [SerializeField, Range(0f, 1f)] private float salvageShare = 0.5f;
    [Tooltip("What a broken piece still gives back, as a share of its recipe (at least one of its main material): Salvage Share in full " +
             "condition, this when broken, in a line between (the user, 2026-11-28: \"broken gear should give very little back, based " +
             "on durability\").")]
    [SerializeField, Range(0f, 1f)] private float salvageShareBroken = 0.1f;
    [Tooltip("A repair is free while less than this share is missing: no single ore to top a piece up.")]
    [SerializeField, Range(0f, 0.25f)] private float freeRepairBelowMissing = 0.05f;
    [Tooltip("Mending a broken piece costs this many times as much: mend in time.")]
    [SerializeField, Min(1f)] private float brokenRepairSurcharge = 1.25f;

    public float LossOnFailedRaid => lossOnFailedRaid;
    public float ToolPointsPerGlancingBlow => toolPointsPerGlancingBlow;
    public float WeaponPointsPerBlow => weaponPointsPerBlow;
    public float WeaponPointsPerHeavyBlow => weaponPointsPerHeavyBlow;
    public float ArmourPointsPerBlow => armourPointsPerBlow;
    public float ArmourWearReferenceDamage => armourWearReferenceDamage;
    public float ShieldPointsPerBlock => shieldPointsPerBlock;
    public float BackpackPointsPerBlow => backpackPointsPerBlow;
    public float BackpackRearMultiplier => backpackRearMultiplier;
    public float RearDot => rearDot;
    public float WornWarningAt => wornWarningAt;
    public float WornLookBelow => wornLookBelow;
    public float SalvageShareBroken => salvageShareBroken;
    /// <summary>A tier I tool's most durability, before the tier multiplier.</summary>
    public int ToolDurability => toolDurability;
    public float FreeRepairBelowMissing => freeRepairBelowMissing;
    public float BrokenRepairSurcharge => brokenRepairSurcharge;

    /// <summary>The share of its most durability a piece of <paramref name="tier"/> loses when a raid fails.</summary>
    public float FailedRaidShare(int tier) =>
        failedRaidShareByTier != null && tier >= 0 && tier < failedRaidShareByTier.Length ? failedRaidShareByTier[tier] : lossOnFailedRaid;

    /// <summary>The most durability of <paramref name="item"/> before its own override: its kind's, times its tier's multiplier. 0 for
    /// what doesn't wear in points (a lantern's hours, a waterskin's water, what has no durability).</summary>
    public int MostDurabilityOf(ItemDefinition item)
    {
        if (item == null || !item.HasDurability || item.IsLantern || item.HoldsWater)
        {
            return 0;
        }

        int kind = item.IsBackpack ? backpackDurability
            : item.IsArmor ? item.ArmorSlot switch
            {
                ArmorSlot.Head => headDurability,
                ArmorSlot.Hands or ArmorSlot.Wrists => handsDurability,
                ArmorSlot.Feet => feetDurability,
                ArmorSlot.Waist => waistDurability,
                ArmorSlot.Neck or ArmorSlot.Finger => jewelleryDurability,
                _ => chestDurability,
            }
            : item.IsTool ? toolDurability
            : item.IsWeapon && item.Weapon.IsShield ? shieldDurability
            : item.IsWeapon && item.Weapon.Kind == WeaponKind.FishingRod ? toolDurability
            : weaponDurability;
        float multiplier = tierMultiplier != null && tierMultiplier.Length > 0 ? tierMultiplier[Mathf.Clamp(item.Tier, 0, tierMultiplier.Length - 1)] : 1f;
        return Mathf.Max(1, Mathf.RoundToInt(kind * multiplier));
    }
    public CraftingStationType RepairStation => repairStation;
    /// <summary>Every station gear is repaired at: the first, then the rest.</summary>
    public System.Collections.Generic.IEnumerable<CraftingStationType> RepairStations
    {
        get
        {
            yield return repairStation;
            foreach (CraftingStationType also in alsoRepairsAt)
            {
                if (also != repairStation)
                {
                    yield return also;
                }
            }
        }
    }

    /// <summary>Where repairs are done, in words: "the Workshop or the Smithy".</summary>
    public string RepairPlaces
    {
        get
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (CraftingStationType station in RepairStations)
            {
                names.Add(station.DisplayName());
            }

            return "the " + string.Join(" or the ", names);
        }
    }

    /// <summary>True when <paramref name="crafting"/>'s player is near any station gear is repaired at.</summary>
    public bool NearARepairStation(PlayerCrafting crafting)
    {
        foreach (CraftingStationType station in RepairStations)
        {
            if (crafting.IsNearStation(station))
            {
                return true;
            }
        }

        return false;
    }
    public float FullRepairCostShare => fullRepairCostShare;
    public int MinimumCostPerMaterial => minimumCostPerMaterial;
    public float SalvageShare => salvageShare;

    /// <summary>How many failed raids a new tier I item survives before it breaks, for the Systems Editor.</summary>
    public int FailedRaidsUntilBroken => FailedRaidShare(1) > 0f ? Mathf.CeilToInt(1f / FailedRaidShare(1) - 0.0001f) : int.MaxValue;
}
