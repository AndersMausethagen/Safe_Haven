using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Omens (combat review 2026-12-03, B7): raid modifiers the player may take on at the portal for free, each making the raid harder for
/// richer caches (an extra elite, every creature pressing, more pressure at once), as Hades' Pact of Punishment lets a player who has
/// outgrown a tier ask more of it. Chosen on the preparation window beside the runes (RaidPlan.ToggleOmen), applied as the runes are
/// (RaidParameters), and sent with a co-op invite by id. Not for a boss encounter. Lives at Resources/RaidOmens.
/// </summary>
[CreateAssetMenu(fileName = "RaidOmens", menuName = "Safe Haven/Raids/Raid Omens")]
public sealed class RaidOmens : ScriptableObject
{
    [SerializeField] private List<RaidModifierDefinition> omens = new List<RaidModifierDefinition>();

    private static RaidOmens current;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;

    public static RaidOmens Current
    {
        get
        {
            if (current == null)
            {
                current = Resources.Load<RaidOmens>("RaidOmens");
            }

            return current;
        }
    }

    public IReadOnlyList<RaidModifierDefinition> Omens => omens;

    /// <summary>The omens on offer, or none without the asset.</summary>
    public static IReadOnlyList<RaidModifierDefinition> All => Current != null ? Current.omens : (IReadOnlyList<RaidModifierDefinition>)System.Array.Empty<RaidModifierDefinition>();

    public static bool IsOmen(RaidModifierDefinition modifier)
    {
        IReadOnlyList<RaidModifierDefinition> all = All;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] == modifier)
            {
                return true;
            }
        }

        return false;
    }
}
