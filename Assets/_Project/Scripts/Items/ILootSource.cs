using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Something with loot to take that the loot window (LootWindow) opens on: a slain creature's body (LootableRemains), a raid's chest,
/// crate or pack (LootCache), the cairn where the player fell (Cairn). The user, 2026-11-28: "all lootable interactions should open the
/// loot UI", resource nodes apart. Each keeps its own rules for taking (a cairn puts gear back on, a body sinks once emptied).
/// </summary>
public interface ILootSource
{
    /// <summary>The window's title.</summary>
    string Title { get; }

    /// <summary>The item stacks it holds, as the window shows them.</summary>
    ItemContainer Items { get; }

    /// <summary>The resources it holds (hides, Cursed Essence); empty for none.</summary>
    IReadOnlyList<ResourceAmount> Resources { get; }

    /// <summary>Goes up whenever what it holds changes (the window redraws then).</summary>
    int Version { get; }

    /// <summary>Where it is: the window closes when the looter walks away from it.</summary>
    Vector3 Position { get; }

    /// <summary>Destroyed, emptied or put away: the window closes.</summary>
    bool IsGone { get; }

    /// <summary>Takes the stack in <paramref name="index"/>, as much as fits. True when any went.</summary>
    bool Take(int index, GameObject looter);

    /// <summary>Takes resource <paramref name="index"/>, as much as the bars hold. True when any went.</summary>
    bool TakeResource(int index, GameObject looter);

    /// <summary>Takes everything that fits; <paramref name="tell"/> false leaves the "no room" word to the caller. How many stacks and
    /// resource kinds stayed.</summary>
    int TakeAll(GameObject looter, bool tell);
}
