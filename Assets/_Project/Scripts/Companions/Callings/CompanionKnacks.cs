using UnityEngine;

/// <summary>
/// The knacks that need a reader of their own (KnackKind), asked by the system they change: what every companion beside
/// <paramref name="leader"/> who is up and near brings of a kind (CompanionSignatureCaster.KnackWorksFor). Knacks that are stats
/// on the leader need nothing here (the caster puts them on).
/// </summary>
public static class CompanionKnacks
{
    /// <summary>The sum of <paramref name="kind"/>'s amounts from the companions whose knack works for <paramref name="leader"/>.</summary>
    public static float Sum(KnackKind kind, Player leader)
    {
        float total = 0f;
        if (leader == null || kind == KnackKind.None)
        {
            return total;
        }

        var all = Companion.Active;
        for (int i = 0; i < all.Count; i++)
        {
            CompanionSignatureCaster calling = all[i] != null ? all[i].Calling : null;
            if (calling != null && calling.Calling.Knack.special == kind && calling.KnackWorksFor(leader))
            {
                total += calling.Calling.Knack.amount;
            }
        }

        return total;
    }

    /// <summary>The knack of <paramref name="kind"/> working for <paramref name="leader"/>, or null (for one with items: Skinning).</summary>
    public static CompanionKnack Working(KnackKind kind, Player leader)
    {
        if (leader == null)
        {
            return null;
        }

        var all = Companion.Active;
        for (int i = 0; i < all.Count; i++)
        {
            CompanionSignatureCaster calling = all[i] != null ? all[i].Calling : null;
            if (calling != null && calling.Calling.Knack.special == kind && calling.KnackWorksFor(leader))
            {
                return calling.Calling.Knack;
            }
        }

        return null;
    }

    /// <summary>As <see cref="Working"/>, from a companion within <paramref name="reach"/> of <paramref name="at"/> (a body they helped bring
    /// down, not one fallen across the map).</summary>
    public static CompanionKnack WorkingNear(KnackKind kind, Player leader, Vector3 at, float reach)
    {
        if (leader == null)
        {
            return null;
        }

        var all = Companion.Active;
        for (int i = 0; i < all.Count; i++)
        {
            CompanionSignatureCaster calling = all[i] != null ? all[i].Calling : null;
            if (calling != null && calling.Calling.Knack.special == kind && calling.KnackWorksFor(leader)
                && (all[i].transform.position - at).sqrMagnitude <= reach * reach)
            {
                return calling.Calling.Knack;
            }
        }

        return null;
    }

    /// <summary>Counts what a reader knack did for <paramref name="leader"/> (the results line): the first companion whose knack of
    /// <paramref name="kind"/> works for them.</summary>
    public static void Credit(KnackKind kind, Player leader, float amount)
    {
        Caster(kind, leader)?.Credit(amount);
    }

    /// <summary>As <see cref="Credit"/>, once for each <paramref name="key"/>.</summary>
    public static void CreditOnce(KnackKind kind, Player leader, object key)
    {
        Caster(kind, leader)?.CreditOnce(key);
    }

    private static CompanionSignatureCaster Caster(KnackKind kind, Player leader)
    {
        if (leader == null)
        {
            return null;
        }

        var all = Companion.Active;
        for (int i = 0; i < all.Count; i++)
        {
            CompanionSignatureCaster calling = all[i] != null ? all[i].Calling : null;
            if (calling != null && calling.Calling.Knack.special == kind && calling.KnackWorksFor(leader))
            {
                return calling;
            }
        }

        return null;
    }

    /// <summary>A share left of something a knack cuts (Weapon Care, Cart Load): 1 with none, never below 0.</summary>
    public static float Left(KnackKind kind, Player leader) => Mathf.Clamp01(1f - Sum(kind, leader));
}
