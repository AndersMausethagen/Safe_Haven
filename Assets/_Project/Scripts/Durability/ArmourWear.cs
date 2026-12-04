using UnityEngine;

/// <summary>
/// Armour wears in a fight (the user's playtest, 2026-11-21: "Armor should suffer damage as we get attacked ... I have not needed to
/// ... craft or repair armor"). Every blow a creature lands on the player wears one piece of the body armour they wear, the one it
/// struck, picked by how much of the body each covers (the chest most often, the belt least), by Durability Settings › Armour Wear
/// Per Hit scaled by how hard the blow was; a blocked blow wears the shield instead. Damage over time (a burn, poison) and blows
/// with nobody behind them (a fall) wear nothing. A piece says once when it is worn low; when it breaks, PlayerEquipment says so,
/// and broken armour stops protecting (GearSet) until repaired.
/// <para>One piece a blow, not all of them (the review of 2026-11-21): a set repaired together broke together on one hit, with a
/// line for each, and every write restarted the gear's enchantments (PlayerRelics now rebuilds only on a real change).</para>
/// </summary>
public static class ArmourWear
{
    // Body armour only, and how often a blow finds each: rings, the amulet and a cloak don't take the blows.
    private static readonly (GearSlot slot, float share)[] Struck =
    {
        (GearSlot.Chest, 30f), (GearSlot.Legs, 18f), (GearSlot.Head, 14f), (GearSlot.Shoulders, 10f), (GearSlot.Hands, 10f),
        (GearSlot.Feet, 8f), (GearSlot.Wrists, 6f), (GearSlot.Waist, 4f),
    };

    // The player's last swing that wore its weapon: a sweep through three wears it once (Time.frameCount, the swinger).
    private static int weaponWornFrame = -1;
    private static Combatant weaponWornBy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Listen()
    {
        weaponWornFrame = -1;
        weaponWornBy = null;
        Damageable.AnyDamaged -= OnAnyDamaged;
        Damageable.AnyDamaged += OnAnyDamaged;
    }

    private static void OnAnyDamaged(Damageable victim, DamageInfo damage, DamageResult result)
    {
        if (victim == null || damage.IsOverTime || damage.Source == null)
        {
            return;
        }

        if (!Player.IsPlayer(victim.gameObject))
        {
            WearWeapon(victim, damage, result);
            return;
        }

        if (!victim.TryGetComponent(out PlayerEquipment equipment))
        {
            return;
        }

        DurabilitySettings settings = DurabilitySettings.Current;
        // The blow as it was struck, before any guard took its share: a good shield is hammered by the same blow as a poor one.
        float blow = damage.Amount;
        if (result.Blocked)
        {
            Wear(equipment.Gear.Slots, (int)GearSlot.OffHand, ShieldWear(blow, settings), true);
            return;
        }

        if (result.Parried || !result.Landed)
        {
            return;
        }

        int slot = PieceStruck(equipment.Gear.Slots, Random.value);
        if (slot >= 0)
        {
            Wear(equipment.Gear.Slots, slot, WearFor(blow, settings), false);
        }

        // The pack on the back takes every blow too, three times over from behind: watching your back keeps the haul.
        bool fromBehind = Vector3.Dot(victim.transform.forward, damage.Direction) > settings.RearDot;
        GearWear.Wear(equipment.Gear.Slots, (int)GearSlot.Backpack, BackpackWear(blow, fromBehind, settings));
    }

    // A blow the player lands on a creature wears what struck it: the main hand's weapon (a bow by its arrow), the shield for a bash.
    // Once a swing, however many it finds; a spell, a building or a wall wear nothing.
    private static void WearWeapon(Damageable victim, DamageInfo damage, DamageResult result)
    {
        // A swing, a shot or a bash: not a status's burst, a felled tree, a riposte enchantment or a skill's spell (review 2026-11-29).
        if (!result.Landed || victim.Category != TargetCategory.Creature
            || (damage.Technique & (HitTechnique.Melee | HitTechnique.Shot | HitTechnique.ShieldBash)) == 0
            || !Player.IsPlayer(damage.Source.gameObject) || !damage.Source.TryGetComponent(out PlayerEquipment equipment))
        {
            return;
        }

        if (weaponWornFrame == Time.frameCount && weaponWornBy == damage.Source)
        {
            return;
        }

        weaponWornFrame = Time.frameCount;
        weaponWornBy = damage.Source;
        DurabilitySettings settings = DurabilitySettings.Current;
        bool heavy = (damage.Technique & (HitTechnique.Heavy | HitTechnique.Charged | HitTechnique.WeaponArt)) != 0;
        GearSlot hand = (damage.Technique & HitTechnique.ShieldBash) != 0 ? GearSlot.OffHand : GearSlot.MainHand;
        // A companion's knack (Bjarne's: Weapon Care) keeps the edge: a share less wear.
        Player wielder = damage.Source.GetComponent<Player>();
        float care = wielder != null ? CompanionKnacks.Left(KnackKind.WeaponCare, wielder) : 1f;
        float points = heavy ? settings.WeaponPointsPerHeavyBlow : settings.WeaponPointsPerBlow;
        GearWear.Wear(equipment.Gear.Slots, (int)hand, points * care);
        if (care < 1f)
        {
            CompanionKnacks.Credit(KnackKind.WeaponCare, wielder, points * (1f - care));
        }
    }

    /// <summary>Points a blow of <paramref name="blow"/> damage wears from the worn backpack, three times as many from behind.</summary>
    public static float BackpackWear(float blow, bool fromBehind, DurabilitySettings settings) =>
        settings == null || blow <= 0f ? 0f
            : settings.BackpackPointsPerBlow * Mathf.Clamp(blow / settings.ArmourWearReferenceDamage, 0.25f, 3f) * (fromBehind ? settings.BackpackRearMultiplier : 1f);

    /// <summary>
    /// The slot of the worn armour piece a blow finds at <paramref name="roll"/> (0-1), each by its share of the body among those worn;
    /// -1 when no armour that can wear is worn.
    /// </summary>
    public static int PieceStruck(ItemContainer slots, float roll)
    {
        float total = 0f;
        foreach ((GearSlot slot, float share) in Struck)
        {
            total += CanWear(slots, (int)slot, false) ? share : 0f;
        }

        if (total <= 0f)
        {
            return -1;
        }

        float at = Mathf.Clamp01(roll) * total;
        int last = -1;
        foreach ((GearSlot slot, float share) in Struck)
        {
            if (!CanWear(slots, (int)slot, false))
            {
                continue;
            }

            last = (int)slot;
            at -= share;
            if (at <= 0f)
            {
                return last;
            }
        }

        return last;
    }

    /// <summary>Points a blow of <paramref name="blow"/> damage wears from the piece it strikes.</summary>
    public static float WearFor(float blow, DurabilitySettings settings) =>
        settings == null || blow <= 0f ? 0f
            : settings.ArmourPointsPerBlow * Mathf.Clamp(blow / settings.ArmourWearReferenceDamage, 0.25f, 3f);

    /// <summary>Points a blocked blow of <paramref name="blow"/> damage wears from the shield.</summary>
    public static float ShieldWear(float blow, DurabilitySettings settings) =>
        settings == null || blow <= 0f ? 0f
            : settings.ShieldPointsPerBlock * Mathf.Clamp(blow / settings.ArmourWearReferenceDamage, 0.25f, 3f);

    private static bool CanWear(ItemContainer slots, int index, bool shield)
    {
        if (slots == null || index < 0 || index >= slots.SlotCount)
        {
            return false;
        }

        ItemStack stack = slots.GetSlot(index);
        return !stack.IsEmpty && stack.Item.HasDurability && !stack.IsBroken
               && (shield ? stack.Item.IsWeapon && stack.Item.Weapon.IsShield : stack.Item.IsArmor);
    }

    /// <summary>
    /// Wears the piece in slot <paramref name="index"/> by <paramref name="points"/> (only armour, or a shield when
    /// <paramref name="shield"/>), saying so when it falls to worn (GearWear). Returns its durability after, or -1 when nothing wore.
    /// </summary>
    public static float Wear(ItemContainer slots, int index, float points, bool shield) =>
        CanWear(slots, index, shield) ? GearWear.Wear(slots, index, points) : -1f;
}
