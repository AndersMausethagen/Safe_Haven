using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Finer makes in one row (RecipeChoices; the user's answer 20 of 2026-12-10, items-8): the list shows one row per item, and a row
/// whose item has finer makes carries a chip per make (RecipeRowView.ShowChoices). A chip picks the make the row and the detail pane
/// show, so the name, the Fine chance, the costs and what Make queues all follow it. The last pick of each row is kept between games
/// in PlayerPrefs, as the favourites are: a convenience of this player's, not of the save, and nothing a host or a worker reads.
/// Gameplay › Recipe Material Chips off gives every make its own row again. Part of RecipeBrowser, in its own file.
/// </summary>
public sealed partial class RecipeBrowser
{
    // Not a const: CoopWireTests reads every "SafeHaven." constant as a co-op message name, and this is a PlayerPrefs key.
    private static readonly string PicksKey = "SafeHaven.RecipePicks";

    private static Dictionary<string, string> picks;

    private readonly Dictionary<RecipeDefinition, RecipeChoices.Group> groupOf = new Dictionary<RecipeDefinition, RecipeChoices.Group>();
    private List<RecipeChoices.Group> shownGroups = new List<RecipeChoices.Group>();
    private Predicate<RecipeDefinition> canMakeTest;

    private static bool MergeMakes => GameOptions.RecipeChips.On;

    private static Dictionary<string, string> Picks => picks ??= RecipeChoices.ReadPicks(PlayerPrefs.GetString(PicksKey, ""));

    private Predicate<RecipeDefinition> CanMakeTest => canMakeTest ??= CanMake;

    /// <summary>The rows for <paramref name="recipes"/>: one per item when the chips are on, one per recipe when not.</summary>
    private static List<RecipeChoices.Group> Rows(IEnumerable<RecipeDefinition> recipes) => RecipeChoices.Build(recipes, MergeMakes);

    /// <summary>How many rows the Can Make filter shows: rows, not recipes, so the number is what the list then holds.</summary>
    private int MakeableRows()
    {
        int count = 0;
        foreach (RecipeChoices.Group row in Rows(here))
        {
            if (row.Any(CanMakeTest))
            {
                count++;
            }
        }

        return count;
    }

    // Which row each make shown is in: the favourite star, the amount kept across a pick and a pick's memory go by the row.
    private void IndexRows()
    {
        groupOf.Clear();
        foreach (RecipeChoices.Group row in shownGroups)
        {
            foreach (RecipeDefinition variant in row.Variants)
            {
                groupOf[variant] = row;
            }
        }
    }

    /// <summary>
    /// The make a row shows: the one in the detail pane when it is this row's, else the row's last pick (the plain make until one is
    /// picked). With Can Make on, a pick that can't be made now gives way to one that can, without forgetting the pick.
    /// </summary>
    private RecipeDefinition Displayed(RecipeChoices.Group row)
    {
        if (row.Contains(selected))
        {
            return selected;
        }

        RecipeDefinition pick = RecipeChoices.Pick(row, row.HasChoice && Picks.TryGetValue(row.Key, out string id) ? id : null);
        if (onlyMakeable && !CanMake(pick))
        {
            foreach (RecipeDefinition variant in row.Variants)
            {
                if (CanMake(variant))
                {
                    return variant;
                }
            }
        }

        return pick;
    }

    private bool SameRow(RecipeDefinition one, RecipeDefinition other) =>
        one != null && other != null && groupOf.TryGetValue(one, out RecipeChoices.Group row) && row.Contains(other);

    private void OnPicked(RecipeRowView row, RecipeDefinition recipe)
    {
        if (recipe == null)
        {
            return;
        }

        if (groupOf.TryGetValue(recipe, out RecipeChoices.Group group))
        {
            Remember(group, recipe);
        }

        selected = recipe;
        Refresh();
    }

    private static void Remember(RecipeChoices.Group row, RecipeDefinition recipe)
    {
        if (!row.HasChoice)
        {
            return;
        }

        // The plain make is what a row shows unpicked: only another pick needs keeping.
        if (recipe == row.First && recipe.FineChance <= 0f)
        {
            Picks.Remove(row.Key);
        }
        else
        {
            Picks[row.Key] = recipe.BookId;
        }

        PlayerPrefs.SetString(PicksKey, RecipeChoices.WritePicks(Picks));
    }

    // Entering Play doesn't reload scripts in this project: what a session left in the statics goes (EngineHazardTests).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ForgetPicksForNewPlaySession() => picks = null;
}
