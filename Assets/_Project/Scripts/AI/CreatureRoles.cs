using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a creature does in a group (combat review 2026-12-03, B6): a pressure creature closes in and bites; a support creature keeps its
/// distance, shoots, lobs or calls others. A group with both has a target to pick first ("kill the support"), which
/// is what makes a fight against two or three tense instead of a matter of trading blows.
/// </summary>
public static class CreatureRoles
{
    /// <summary>Keeps its distance, or has a ranged or summoning action.</summary>
    public static bool IsSupport(MonsterDefinition definition)
    {
        if (definition == null)
        {
            return false;
        }

        if (definition.MovementTactic == MonsterMovementTactic.KeepDistance)
        {
            return true;
        }

        foreach (MonsterAttack action in definition.Attacks)
        {
            if (action == null)
            {
                continue;
            }

            // Not a rallying howl: a wolf howls its pack on and still bites (CrowdCombatTests caught it counted as support).
            if (MonsterAttacks.IsRanged(action.kind) || action.kind == MonsterAttackKind.Summon)
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsSupport(GameObject prefab) =>
        prefab != null && prefab.TryGetComponent(out MonsterAI ai) && IsSupport(ai.Definition);

    /// <summary>
    /// A support creature for a pack among <paramref name="entries"/> (by their weights; never one that must stand alone), or null when
    /// the list has none. <paramref name="roll"/> is 0 to 1.
    /// </summary>
    public static GameObject PickSupport(IReadOnlyList<SpawnTable.Entry> entries, double roll)
    {
        float total = 0f;
        foreach (SpawnTable.Entry entry in entries)
        {
            total += Eligible(entry) ? entry.weight : 0f;
        }

        if (total <= 0f)
        {
            return null;
        }

        float at = (float)roll * total;
        foreach (SpawnTable.Entry entry in entries)
        {
            if (!Eligible(entry))
            {
                continue;
            }

            at -= entry.weight;
            if (at <= 0f)
            {
                return entry.prefab;
            }
        }

        return null;
    }

    private static bool Eligible(SpawnTable.Entry entry) => entry != null && !entry.alone && entry.weight > 0f && IsSupport(entry.prefab);
}
