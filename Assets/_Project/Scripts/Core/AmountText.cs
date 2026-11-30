using System.Collections.Generic;
using System.Text;

/// <summary>
/// Writes amounts of things the way the player reads them everywhere: "3 Iron Ingot, 2 Bone". One place for this text,
/// so loot messages, gathering messages and quest rewards always agree. Extend it here (pluralisation, colours) rather
/// than formatting amounts in each system.
/// </summary>
public static class AmountText
{
    public static string Describe(IReadOnlyList<ItemAmount> amounts)
    {
        var builder = new StringBuilder();
        foreach (ItemAmount amount in amounts)
        {
            if (amount.Item != null)
            {
                Append(builder, amount.Amount, amount.Item.DisplayName);
            }
        }

        return builder.ToString();
    }

    public static string Describe(IReadOnlyList<ResourceAmount> amounts)
    {
        var builder = new StringBuilder();
        foreach (ResourceAmount amount in amounts)
        {
            if (amount.Resource != null)
            {
                Append(builder, amount.Amount, amount.Resource.DisplayName);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// What a cost needs against what is held, each as "held/needed Name" with the numbers in <paramref name="enough"/> or
    /// <paramref name="shortOf"/> (the user, 2026-11-30: "7/7 logs ... in green, versus 5/6 stones with the numbers in red"). Held is
    /// shown no higher than needed. Rich text, parts joined by " · ".
    /// </summary>
    public static string HaveOfNeed(IReadOnlyList<ResourceAmount> resources, IReadOnlyList<ItemAmount> items,
        System.Func<ResourceDefinition, int> haveResource, System.Func<ItemDefinition, int> haveItem,
        UnityEngine.Color enough, UnityEngine.Color shortOf)
    {
        var builder = new StringBuilder();
        string good = UnityEngine.ColorUtility.ToHtmlStringRGB(enough);
        string bad = UnityEngine.ColorUtility.ToHtmlStringRGB(shortOf);
        if (resources != null)
        {
            foreach (ResourceAmount amount in resources)
            {
                if (amount.Resource != null && amount.Amount > 0)
                {
                    AppendHeld(builder, haveResource(amount.Resource), amount.Amount, amount.Resource.DisplayName, good, bad);
                }
            }
        }

        if (items != null)
        {
            foreach (ItemAmount amount in items)
            {
                if (amount.Item != null && amount.Amount > 0)
                {
                    AppendHeld(builder, haveItem(amount.Item), amount.Amount, amount.Item.DisplayName, good, bad);
                }
            }
        }

        return builder.ToString();
    }

    private static void AppendHeld(StringBuilder builder, int held, int needed, string name, string good, string bad)
    {
        builder.Append(builder.Length > 0 ? " · " : "")
            .Append("<color=#").Append(held >= needed ? good : bad).Append('>')
            .Append(System.Math.Min(held, needed)).Append('/').Append(needed).Append("</color> ").Append(name);
    }

    private static void Append(StringBuilder builder, int amount, string name)
    {
        builder.Append(builder.Length > 0 ? ", " : "").Append(amount).Append(' ').Append(name);
    }
}
