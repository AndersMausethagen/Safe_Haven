using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What putting a piece on in place of another changes, stat by stat (the UX pass of 2026-11-28: the raid planner's kit picker and the
/// loot window said only the gear score): a weapon's damage, each bonus the two pieces give (enchantments and empowering included), and
/// the weight carried. Plain C#: lines for a tooltip, the gains green and the losses red.
/// </summary>
public static class GearCompare
{
    /// <summary>One line a change, "Damage 14 → 18", "+3 Armor", "−2 Max Stamina"; empty when nothing changes.</summary>
    public static List<string> Lines(ItemStack candidate, ItemStack worn, Color better, Color worse)
    {
        var lines = new List<string>();
        if (candidate.IsEmpty)
        {
            return lines;
        }

        string good = ColorUtility.ToHtmlStringRGB(better), bad = ColorUtility.ToHtmlStringRGB(worse);
        float damageNow = !worn.IsEmpty && worn.Item.IsWeapon ? worn.Item.Weapon.Damage : 0f;
        float damageThen = candidate.Item.IsWeapon ? candidate.Item.Weapon.Damage : 0f;
        if (!Mathf.Approximately(damageNow, damageThen) && (candidate.Item.IsWeapon || (!worn.IsEmpty && worn.Item.IsWeapon)))
        {
            lines.Add($"<color=#{(damageThen > damageNow ? good : bad)}>Damage {damageNow:0} → {damageThen:0}</color>");
        }

        var totals = new Dictionary<(StatType, StatModifierOp), float>();
        Add(totals, candidate, 1f);
        Add(totals, worn, -1f);
        foreach (KeyValuePair<(StatType stat, StatModifierOp op), float> change in totals)
        {
            if (Mathf.Abs(change.Value) < 0.001f)
            {
                continue;
            }

            string words = new StatBonus(change.Key.stat, change.Value, change.Key.op).Describe();
            lines.Add($"<color=#{(change.Value > 0f ? good : bad)}>{words}</color>");
        }

        float weightNow = worn.IsEmpty ? 0f : worn.Item.Weight;
        if (!Mathf.Approximately(weightNow, candidate.Item.Weight))
        {
            // Lighter is better: carrying less.
            lines.Add($"<color=#{(candidate.Item.Weight < weightNow ? good : bad)}>Weight {weightNow:0.#} → {candidate.Item.Weight:0.#}</color>");
        }

        return lines;
    }

    private static void Add(Dictionary<(StatType, StatModifierOp), float> totals, ItemStack stack, float sign)
    {
        if (stack.IsEmpty)
        {
            return;
        }

        foreach (StatBonus bonus in GearPower.BonusesOf(stack, EssenceSettings.Current))
        {
            var key = (bonus.stat, bonus.op);
            totals[key] = (totals.TryGetValue(key, out float had) ? had : 0f) + bonus.value * sign;
        }
    }
}
