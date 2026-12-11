using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Loot with no thing of its own in the world to stay on (the user, 2026-11-28: a Haven place's find and a raid event's reward open the
/// loot window too): what was found, shown in LootWindow where it was found. Nothing is lost by closing it: what is left then goes to
/// the bag (at home the stash when the bag is full, else on the ground at the player's feet), and resources the bars can't hold go to
/// the stash at home, else are left behind and said (LootGrant.GiveFoundResources). Plain C#, made and shown by <see cref="Show"/>.
/// </summary>
public sealed class LootPile : ILootSource
{
    private readonly List<ResourceAmount> resources = new List<ResourceAmount>();
    private bool closed;

    private LootPile(string title, Vector3 position, IReadOnlyList<ItemAmount> items, IReadOnlyList<ResourceAmount> rolled)
    {
        Title = title;
        Position = position;
        Items = LootableRemains.Packed(null, items ?? new List<ItemAmount>());
        foreach (ResourceAmount resource in rolled ?? new List<ResourceAmount>())
        {
            if (resource.Resource != null && resource.Amount > 0)
            {
                resources.Add(resource);
            }
        }
    }

    public string Title { get; }
    public ItemContainer Items { get; }
    public IReadOnlyList<ResourceAmount> Resources => resources;
    public int Version { get; private set; }
    public Vector3 Position { get; }
    public bool IsGone => closed || IsEmpty;
    public bool IsEmpty => Items.CountItems() == 0 && resources.Count == 0;

    /// <summary>Opens the loot window on what was found for <paramref name="looter"/>, where they stand. Null when there was nothing.</summary>
    public static LootPile Show(string title, GameObject looter, IReadOnlyList<ItemAmount> items, IReadOnlyList<ResourceAmount> rolled)
    {
        if (looter == null)
        {
            return null;
        }

        var pile = new LootPile(title, looter.transform.position, items, rolled);
        if (pile.IsEmpty)
        {
            return null;
        }

        LootWindow.Show(pile, looter);
        // No window to show it in (no slot prefab, a test): it all goes as it did before the window.
        if (LootWindow.Current == null || !LootWindow.Current.IsShowing(pile))
        {
            pile.Closed(looter);
        }

        return pile;
    }

    public bool Take(int index, GameObject looter)
    {
        ItemInventory bag = looter != null ? looter.GetComponentInParent<ItemInventory>() : null;
        ItemStack stack = Items.IsValid(index) ? Items.GetSlot(index) : ItemStack.Empty;
        if (bag == null || stack.IsEmpty)
        {
            return false;
        }

        int given = bag.GiveMade(stack, ArrivalCause.Found);
        if (given > 0)
        {
            Items.RemoveAt(index, given);
            Version++;
        }

        return given > 0;
    }

    public bool TakeResource(int index, GameObject looter)
    {
        if (looter == null || index < 0 || index >= resources.Count)
        {
            return false;
        }

        ResourceAmount wanted = resources[index];
        List<ResourceAmount> left = LootGrant.GiveResources(looter, new List<ResourceAmount> { wanted });
        int kept = left.Count > 0 ? left[0].Amount : 0;
        if (kept > 0)
        {
            resources[index] = new ResourceAmount(wanted.Resource, kept);
        }
        else
        {
            resources.RemoveAt(index);
        }

        Version++;
        return kept < wanted.Amount;
    }

    public int TakeAll(GameObject looter, bool tell)
    {
        for (int i = 0; i < Items.SlotCount; i++)
        {
            if (!Items.GetSlot(i).IsEmpty)
            {
                Take(i, looter);
            }
        }

        for (int i = resources.Count - 1; i >= 0; i--)
        {
            TakeResource(i, looter);
        }

        int stayed = resources.Count;
        for (int i = 0; i < Items.SlotCount; i++)
        {
            stayed += Items.GetSlot(i).IsEmpty ? 0 : 1;
        }

        if (stayed > 0 && tell)
        {
            GameMessages.Post("No room for the rest: it goes where it can when you close this.", MessageKind.Warning);
        }

        return stayed;
    }

    /// <summary>The window closed: what is left goes to the bag, the stash at home, or the ground; resources with no room are left behind.</summary>
    public void Closed(GameObject looter)
    {
        if (closed)
        {
            return;
        }

        closed = true;
        ItemInventory bag = looter != null ? looter.GetComponentInParent<ItemInventory>() : null;
        // No one left to give it to (a scene going, the player gone): left behind and noted, as loot that didn't fit always is, never
        // dropped into a scene that is unloading. PlayerHandover.Settle makes this the rare case.
        if (bag == null)
        {
            var left = new List<ItemAmount>();
            for (int i = 0; i < Items.SlotCount; i++)
            {
                if (!Items.GetSlot(i).IsEmpty)
                {
                    left.Add(new ItemAmount(Items.GetSlot(i).Item, Items.GetSlot(i).Count));
                }
            }

            Debug.LogWarning($"A loot pile ({Title}) closed with no one to take it: {left.Count} stacks left behind.");
            LootGrant.LeftBehind(looter, left);
            LootGrant.LeftBehind(looter, resources);
            Items.Clear();
            resources.Clear();
            return;
        }

        bool fell = false;
        for (int i = 0; i < Items.SlotCount; i++)
        {
            ItemStack stack = Items.GetSlot(i);
            if (!stack.IsEmpty)
            {
                fell |= ItemDelivery.Give(bag, stack, ArrivalCause.Found, toStash: Place.StashUsable, looter != null ? looter.transform : null).Fell;
                Items.RemoveAt(i, stack.Count);
            }
        }

        if (fell)
        {
            GameMessages.Post("No room in your bag: the rest is on the ground at your feet.", MessageKind.Warning);
        }

        // Essences the bars can't hold: into the stash at home, else left behind, said in the feed (they went unsaid before: items-4).
        if (resources.Count > 0)
        {
            var overflow = new LootGrant.Overflow();
            LootGrant.GiveFoundResources(looter, resources, overflow);
            overflow.Report(looter);
            resources.Clear();
        }
    }
}
