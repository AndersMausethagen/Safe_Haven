using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How much harm may be on its way to one target at a time (combat review 2026-12-03, B1): attack turns (AttackTurns) cap how many
/// creatures close in at once, but a turn frees the moment its blow lands, and heavyweights, elites, shooters and the rest of a crowd
/// skip or barely feel them, so a crowd's damage was simply the sum of every creature's own pace (deaths came in crowds of 6-7; in a
/// fight against one or two it was easy). Every strike started at a target is booked here at its cost, its blow's damage over the
/// target's health; while the last Window seconds hold the Budget or more, the next waits ready. So at most the budget and one strike
/// more arrive in a window: a crowd is still worse than one creature, but by about one blow, not by its size (probe, six wolves on a
/// player of 100 health: holding every strike that would go past the budget let them bite less often than one wolf alone). The idea is Doom 2016's attack tokens, Amalur's attack capacity and God of War 2018's aggression
/// budget; the numbers are in CombatTechniqueSettings (Pressure). Kept per target, so co-op friends each have their own.
/// </summary>
public static class PressureBudget
{
    private struct Booking
    {
        public float At;
        public float Cost;
        // Who struck: a strike cut off before it lands gives its booking back (Release).
        public object By;
    }

    private static readonly Dictionary<object, List<Booking>> booked = new Dictionary<object, List<Booking>>();
    // No window is longer than this (seconds): older bookings can go.
    private const float LongestWindow = 30f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => booked.Clear();

    /// <summary>Whether a strike costing <paramref name="cost"/> may start with <paramref name="spent"/> already booked: while under the
    /// budget, it may (whatever its own size); at it or over, only what costs nothing.</summary>
    public static bool Allows(float spent, float cost, float budget) => cost <= 0f || spent < budget;

    /// <summary>The cost booked at <paramref name="target"/> in the last <paramref name="window"/> seconds.</summary>
    public static float Spent(object target, float now, float window)
    {
        if (target == null || !booked.TryGetValue(target, out List<Booking> list))
        {
            return 0f;
        }

        float sum = 0f;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (now - list[i].At > window)
            {
                list.RemoveAt(i);
            }
            else
            {
                sum += list[i].Cost;
            }
        }

        // Nothing on its way any more: the target is let go of (a dead creature's or a left friend's body isn't kept).
        if (list.Count == 0)
        {
            booked.Remove(target);
        }

        return sum;
    }

    /// <summary>Books a strike's cost at <paramref name="target"/>; false when there was nothing to book (a howl, no target).</summary>
    public static bool Book(object target, float now, float cost, object by = null)
    {
        if (target == null || cost <= 0f)
        {
            return false;
        }

        if (!booked.TryGetValue(target, out List<Booking> list))
        {
            list = new List<Booking>();
            booked[target] = list;
        }

        // Old bookings go as new ones come, so a target nobody asks about (a friend's body after they leave) doesn't grow.
        list.RemoveAll(b => now - b.At > LongestWindow);
        list.Add(new Booking { At = now, Cost = cost, By = by });
        return true;
    }

    /// <summary>
    /// Gives back <paramref name="by"/>'s latest booking at <paramref name="target"/>: its strike was cut off (staggered, killed, gone) before
    /// it landed, so no harm is on its way. Booked harm that never came held the rest of a crowd back for the whole window (bug round 16).
    /// </summary>
    public static void Release(object target, object by)
    {
        if (target == null || by == null || !booked.TryGetValue(target, out List<Booking> list))
        {
            return;
        }

        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(list[i].By, by))
            {
                list.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>A strike's cost: its blow's damage as a share of the health of what it is aimed at.</summary>
    public static float CostOf(float damage, float targetMaxHealth) => targetMaxHealth > 0f ? Mathf.Max(0f, damage) / targetMaxHealth : 0f;
}
