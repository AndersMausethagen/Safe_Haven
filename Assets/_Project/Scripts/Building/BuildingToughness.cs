using UnityEngine;

/// <summary>
/// How much a building can take, in words (the user, 2026-12-02: "Gates and walls should show information about how durable and how much hp
/// they have in the UI"): its health against its most, and its armour as the share it takes off a blow (and fire, where it resists it).
/// Read by the Keeper's card and the wall's own page (ConstructionUpgradeOffer).
/// </summary>
public static class BuildingToughness
{
    /// <summary>A piece of the Haven's defences: a wall piece (it can become a gate or hold a torch) or a gate.</summary>
    public static bool IsDefence(BuildingObject building) =>
        building != null && building.Definition != null
        && (building.Definition.IsGate || building.Definition.GateVersion != null || building.TryGetComponent(out WallFittings _));

    /// <summary>"Health 320 / 400 · Armour 30: blows lose 23%", or null for something that can't be hit.</summary>
    public static string Describe(BuildingObject building)
    {
        if (building == null || !building.TryGetComponent(out Damageable health) || !building.TryGetComponent(out Combatant body))
        {
            return null;
        }

        string line = $"Health {Mathf.CeilToInt(health.CurrentHealth)} / {Mathf.CeilToInt(health.MaxHealth)}";
        float armour = body.Stats.Get(StatType.Armor);
        if (armour > 0f)
        {
            line += $" · Armour {armour:0}: blows lose {Mathf.RoundToInt(body.Rules.GetArmorReduction(armour) * 100f)}%";
        }

        float fire = body.Rules.ClampResistance(body.Stats.Get(DamageType.Fire.ResistanceStat()));
        if (fire > 0.005f)
        {
            line += $" · fire {Mathf.RoundToInt(fire * 100f)}% less";
        }
        else if (fire < -0.005f)
        {
            line += $" · fire {Mathf.RoundToInt(-fire * 100f)}% more";
        }

        return line;
    }
}
