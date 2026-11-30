using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a building does, in short lines for the build menu's hover (the user, 2026-11-30: "the different buildings in the building menu
/// could use some explanation on what they do when you hover over them"): its own written lines first (BuildingDefinition › What It
/// Does), then what its data says: what it makes, who works it, the station it helps, beds, comfort, renown, paths and fences, and the
/// yards it helps make. Read from the data, so a change to a building's numbers shows in its hover with no words to keep up.
/// <para>Where it is used: BuildMenuWindow's card tooltip. Pure apart from reading the definitions; BuildingFactsTests.</para>
/// </summary>
public static class BuildingFacts
{
    private const int NamesShown = 3;

    /// <summary>The lines for <paramref name="building"/>, most telling first. <paramref name="roles"/> are the yard roles (YardSettings).</summary>
    public static List<string> Of(BuildingDefinition building, ContentDatabase content, IReadOnlyList<YardRoleDefinition> roles)
    {
        var lines = new List<string>();
        if (building == null)
        {
            return lines;
        }

        foreach (string line in building.WhatItDoes)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                lines.Add(line.Trim());
            }
        }

        string makes = Makes(building, content);
        if (makes != null)
        {
            lines.Add(makes);
        }

        foreach (JobDefinition job in JobsAt(building, content))
        {
            // A station's worker crafts on while the player is out; other workplaces (an altar, a post) just name the work.
            lines.Add($"Work for {Article(job.DisplayName)} {job.DisplayName}"
                + (building.Station != CraftingStationType.None ? ", who keeps at it while you are away" : ""));
        }

        if (building.Prefab != null && building.Prefab.GetComponentInChildren<RepairBench>(true) != null)
        {
            lines.Add("Mends worn gear");
        }

        if (building.Prefab != null && building.Prefab.GetComponentInChildren<SalvageBench>(true) != null)
        {
            lines.Add("Takes apart gear you don't need, for some of its materials");
        }

        if (building.Extends != null)
        {
            string bonus = building.Extension.Describe();
            lines.Add($"Set beside {Article(building.Extends.DisplayName)} {building.Extends.DisplayName}: {(bonus.Length > 0 ? bonus : "it works better")}");
        }

        if (building.ExtensionSlots > 0)
        {
            lines.Add(building.ExtensionSlots == 1
                ? "Room beside it for an add-on that makes it better"
                : $"Room beside it for {building.ExtensionSlots} add-ons that make it better");
        }

        if (building.Beds > 0)
        {
            lines.Add($"Beds for {building.Beds}");
        }

        if (building.Comfort > 0)
        {
            lines.Add($"+{building.Comfort} comfort, for Well Rested on raids (each kind counts once)");
        }

        if (building.IsPath)
        {
            lines.Add($"You walk {Mathf.RoundToInt((building.PathSpeed - 1f) * 100f)}% faster on it at home");
        }

        if (building.IsGate)
        {
            lines.Add("Opens for your people, stays shut to the creatures of the woods");
        }
        else if (building.Encloses)
        {
            lines.Add("Closes a yard: fence one in, and what stands in it gives it a use");
        }

        string yards = Yards(building, roles);
        if (yards != null)
        {
            lines.Add(yards);
        }

        if (building.TeachesRecipes.Count > 0)
        {
            lines.Add($"Teaches {building.TeachesRecipes.Count} recipe{(building.TeachesRecipes.Count == 1 ? "" : "s")}");
        }

        if (building.MaxLevel > 1)
        {
            lines.Add($"Upgrades through {building.MaxLevel} tiers");
        }

        if (building.Renown > 0)
        {
            lines.Add($"+{building.Renown} renown, toward the Haven's next rank");
        }

        return lines;
    }

    // "Makes Bronze Bar, Tin Bar, Bronze Sword and 12 more": what its station makes, the earliest tiers first.
    private static string Makes(BuildingDefinition building, ContentDatabase content)
    {
        if (building.Station == CraftingStationType.None || content == null)
        {
            return null;
        }

        var made = new List<RecipeDefinition>();
        foreach (RecipeDefinition recipe in content.Recipes)
        {
            if (recipe != null && recipe.Station == building.Station && recipe.HasOutput && !recipe.IsThriftierCopy)
            {
                made.Add(recipe);
            }
        }

        made.Sort((a, b) => a.RequiredStationTier != b.RequiredStationTier
            ? a.RequiredStationTier.CompareTo(b.RequiredStationTier)
            : a.SortOrder.CompareTo(b.SortOrder));
        var names = new List<string>();
        foreach (RecipeDefinition recipe in made)
        {
            if (!names.Contains(recipe.OutputName))
            {
                names.Add(recipe.OutputName);
            }
        }

        if (names.Count == 0)
        {
            return null;
        }

        return names.Count <= NamesShown
            ? "Makes " + Join(names)
            : $"Makes {string.Join(", ", names.GetRange(0, NamesShown))} and {names.Count - NamesShown} more";
    }

    // The jobs whose workplace it is, from the residents who can take them.
    private static List<JobDefinition> JobsAt(BuildingDefinition building, ContentDatabase content)
    {
        var jobs = new List<JobDefinition>();
        if (content == null)
        {
            return jobs;
        }

        foreach (ResidentDefinition resident in content.Residents)
        {
            if (resident == null || resident.Jobs == null)
            {
                continue;
            }

            foreach (JobDefinition job in resident.Jobs)
            {
                if (job != null && job.Workplace == building && !jobs.Contains(job))
                {
                    jobs.Add(job);
                }
            }
        }

        return jobs;
    }

    // "Helps make a yard: Feast Green, Home Yard": the yard roles it counts toward.
    private static string Yards(BuildingDefinition building, IReadOnlyList<YardRoleDefinition> roles)
    {
        if (roles == null)
        {
            return null;
        }

        var names = new List<string>();
        foreach (YardRoleDefinition role in roles)
        {
            if (role == null)
            {
                continue;
            }

            foreach (YardRoleDefinition.Need need in role.Needs)
            {
                if (need != null && need.anyOf != null && need.anyOf.Contains(building) && !names.Contains(role.DisplayName))
                {
                    names.Add(role.DisplayName);
                }
            }
        }

        return names.Count == 0 ? null : $"Helps make a fenced yard: {Join(names)}";
    }

    /// <summary>"a" or "an" before <paramref name="word"/>. Public for the tests.</summary>
    public static string Article(string word) =>
        !string.IsNullOrEmpty(word) && "AEIOUaeiou".IndexOf(word[0]) >= 0 ? "an" : "a";

    private static string Join(List<string> names) => names.Count <= 1
        ? (names.Count == 1 ? names[0] : "")
        : string.Join(", ", names.GetRange(0, names.Count - 1)) + " and " + names[names.Count - 1];
}
