using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The nearest way to a gear score that is asked for, in a sentence (AfterHeartrootAndKeepersView 2026-12-12: "a player at 14 is told where the
/// last point can be got"): a piece already lying in the bag or the chests first, then one the player knows how to make, at a station
/// that stands. A single piece that closes the gap is named before a better one further off. Reads only; nothing is put on or made.
/// </summary>
public static class GearAdvice
{
    /// <summary>Where a better piece is, for <paramref name="player"/> to reach <paramref name="wanted"/>, or null when nothing held or known
    /// would raise the score.</summary>
    public static string For(GameObject player, int wanted)
    {
        if (player == null || !player.TryGetComponent(out PlayerEquipment equipment))
        {
            return null;
        }

        int gap = wanted - GearScore.Of(equipment.Gear);
        if (gap <= 0)
        {
            return null;
        }

        ItemDefinition held = Best(Held(player), equipment.Gear, gap, out bool enough);
        if (held != null && enough)
        {
            return $"Your {held.DisplayName} would do it: put it on.";
        }

        var made = new Dictionary<ItemDefinition, RecipeDefinition>();
        if (player.TryGetComponent(out PlayerCrafting crafting))
        {
            foreach (RecipeDefinition recipe in crafting.KnownRecipes)
            {
                if (recipe != null && recipe.Output != null && !made.ContainsKey(recipe.Output) && CanBeMade(recipe)
                    && recipe.SkillProblem(GameSession.Progress) == null)
                {
                    made[recipe.Output] = recipe;
                }
            }
        }

        ItemDefinition best = Best(made.Keys, equipment.Gear, gap, out enough);
        if (best != null && (enough || held == null))
        {
            string where = made[best].IsHandcrafted ? "made by hand" : $"made at {made[best].Station.WithArticle()}";
            return enough ? $"{best.DisplayName} would do it, {where}." : $"{best.DisplayName} would help most, {where}.";
        }

        return held != null ? $"Your {held.DisplayName} would help: put it on." : null;
    }

    /// <summary>
    /// The piece of <paramref name="pieces"/> that lifts the score of <paramref name="worn"/> the least that still closes
    /// <paramref name="gap"/> (the nearest one, not the finest), else the one that lifts it most. Null when none lifts it.
    /// </summary>
    public static ItemDefinition Best(IEnumerable<ItemDefinition> pieces, GearSet worn, int gap, out bool enough)
    {
        ItemDefinition best = null;
        int bestGain = 0;
        enough = false;
        foreach (ItemDefinition piece in pieces)
        {
            int gain = Gain(piece, worn);
            bool closes = gain >= gap;
            if (gain > 0 && (best == null || (closes ? !enough || gain < bestGain : !enough && gain > bestGain)))
            {
                best = piece;
                bestGain = gain;
                enough = closes;
            }
        }

        return best;
    }

    /// <summary>What <paramref name="piece"/> would add to the score of <paramref name="worn"/>, put on where it adds most.</summary>
    public static int Gain(ItemDefinition piece, GearSet worn)
    {
        int most = 0;
        if (piece == null || !GearScore.Counts(piece))
        {
            return 0;
        }

        for (int i = 0; i < GearSlots.Count; i++)
        {
            if (worn.Accepts(i, piece))
            {
                most = Mathf.Max(most, GearScore.Of(piece) - GearScore.Of(worn.Slots.GetSlot(i)));
            }
        }

        return most;
    }

    private static IEnumerable<ItemDefinition> Held(GameObject player)
    {
        ItemContainer bag = player.TryGetComponent(out ItemInventory inventory) ? inventory.Container : null;
        ItemContainer chests = Place.StashUsable && GameSession.Stash != null ? GameSession.Stash.Items : null;
        foreach (ItemContainer store in new[] { bag, chests })
        {
            for (int i = 0; store != null && i < store.SlotCount; i++)
            {
                ItemStack stack = store.GetSlot(i);
                if (!stack.IsEmpty && !stack.IsBroken)
                {
                    yield return stack.Item;
                }
            }
        }
    }

    // By hand, or at a station that stands, works and is of the tier and fitted as the recipe asks (StationCrafting would refuse it else).
    private static bool CanBeMade(RecipeDefinition recipe)
    {
        if (recipe.IsHandcrafted)
        {
            return true;
        }

        foreach (CraftingStation station in CraftingStation.Active)
        {
            if (station != null && station.Type == recipe.Station && station.Usable && station.Tier >= recipe.RequiredStationTier
                && station.Queue.HasModule(recipe.NeedsModule))
            {
                return true;
            }
        }

        return false;
    }
}
