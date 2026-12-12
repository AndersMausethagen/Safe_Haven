using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Everything lying in camp, for the Haven window: the stash, what the stations have finished and the cargo of carts and boats,
/// added up per kind and shelved by what it is for. What the player carries isn't in camp; the bag shows that.
/// </summary>
public static class HavenStores
{
    private const string StashName = "Stash";
    private const string EssenceShelf = "Essences";

    private static readonly (ItemCategory Category, string Title)[] Shelves =
    {
        (ItemCategory.Material, "Materials"),
        (ItemCategory.Consumable, "Supplies"),
        (ItemCategory.Equipment, "Gear"),
        (ItemCategory.Tool, "Tools"),
        (ItemCategory.Valuable, "Valuables"),
        (ItemCategory.Quest, "Keepsakes"),
    };

    private sealed class Tally
    {
        public Object Definition;
        public int Total;
        public readonly List<(string Place, int Amount)> Places = new List<(string, int)>();

        public void Add(string place, int amount)
        {
            Total += amount;
            int known = Places.FindIndex(entry => entry.Place == place);
            if (known >= 0)
            {
                Places[known] = (place, Places[known].Amount + amount);
            }
            else
            {
                Places.Add((place, amount));
            }
        }
    }

    /// <summary>The camp as it is: the session's stash and workshops, and every transport in the scene.</summary>
    public static List<HavenShelf> Read()
    {
        var cargo = new List<(string, ItemContainer)>();
        foreach (Transport transport in Transport.All)
        {
            cargo.Add((transport.Definition != null ? transport.Definition.DisplayName : transport.name, transport.Cargo));
        }

        GameObject player = Player.Current != null ? Player.Current.gameObject : null;
        MaterialPool pool = TrackedCosts.Pool(player);
        // Everything gathered for is flagged (the portal's next tier, tracked levels, plans, tracked recipes), as the briefing lists it.
        var wanted = GameSession.Progress != null
            ? TrackedCosts.Wanted(WantedAtHome.Targets(GameSession.Home, GameSession.Progress, ContentDatabase.Current, GameSession.Quests))
            : null;
        return Read(GameSession.Stash, GameSession.Here.Workshops, cargo, wanted, material =>
            material is ItemDefinition item ? pool.Have(item) : material is ResourceDefinition resource ? pool.Have(resource) : 0);
    }

    /// <param name="wanted">What is gathered for (TrackedCosts.Wanted): those are flagged, and marked while short.</param>
    /// <param name="had">How many of a material count as had for them (carried and in the stash, as the quest list counts).</param>
    public static List<HavenShelf> Read(StashStorage stash, WorkshopState workshops, IEnumerable<(string Place, ItemContainer Items)> cargo,
        IReadOnlyDictionary<Object, TrackedCosts.Want> wanted = null, System.Func<Object, int> had = null)
    {
        var tallies = new Dictionary<Object, Tally>();
        AddContainer(tallies, StashName, stash.Items);
        foreach (ResourceAmount stored in stash.Resources.StoredAmounts)
        {
            Add(tallies, stored.Resource, StashName, stored.Amount);
        }

        foreach ((string place, ItemContainer items) in cargo)
        {
            AddContainer(tallies, place, items);
        }

        foreach (StationQueue queue in workshops.Queues)
        {
            Add(tallies, queue.Output, queue.Type.DisplayName(), queue.OutputAmount);
        }

        var shelves = new List<HavenShelf>();
        foreach ((ItemCategory category, string title) in Shelves)
        {
            var shelf = new HavenShelf(title);
            shelf.Entries.AddRange(tallies.Values
                .Where(tally => tally.Definition is ItemDefinition item && item.Category == category)
                .OrderByDescending(tally => ((ItemDefinition)tally.Definition).Tier)
                .ThenBy(tally => ((ItemDefinition)tally.Definition).DisplayName)
                .Select(tally => ItemEntry(tally, (ItemDefinition)tally.Definition, wanted, had)));
            shelves.Add(shelf);
        }

        var essences = new HavenShelf(EssenceShelf);
        essences.Entries.AddRange(tallies.Values
            .Where(tally => tally.Definition is ResourceDefinition)
            .OrderByDescending(tally => ((ResourceDefinition)tally.Definition).Tier)
            .ThenBy(tally => ((ResourceDefinition)tally.Definition).DisplayName)
            .Select(tally => ResourceEntry(tally, (ResourceDefinition)tally.Definition, wanted, had)));
        shelves.Add(essences);
        return shelves;
    }

    private static void AddContainer(Dictionary<Object, Tally> tallies, string place, ItemContainer items)
    {
        if (items == null)
        {
            return;
        }

        // Slots past the unlocked ones count too: what a lost chest closed off is still there.
        for (int i = 0; i < items.SlotCount; i++)
        {
            ItemStack stack = items.GetSlot(i);
            if (!stack.IsEmpty)
            {
                Add(tallies, stack.Item, place, stack.Count);
            }
        }
    }

    private static void Add(Dictionary<Object, Tally> tallies, Object definition, string place, int amount)
    {
        if (definition == null || amount <= 0)
        {
            return;
        }

        if (!tallies.TryGetValue(definition, out Tally tally))
        {
            tally = new Tally { Definition = definition };
            tallies.Add(definition, tally);
        }

        tally.Add(place, amount);
    }

    // Where it is, when that says something: every row read "Stash" (the UI review of 2026-12-07), so the stash alone is left
    // unsaid (the detail's "Where it is" still names it) and only a workshop's or a cart's place is shown.
    private static string Places(Tally tally) => tally.Places.Count == 1
        ? (tally.Places[0].Place == StashName ? "" : tally.Places[0].Place)
        : string.Join(", ", tally.Places.Select(entry => $"{entry.Place} {entry.Amount}"));

    private static HavenEntry ItemEntry(Tally tally, ItemDefinition item, IReadOnlyDictionary<Object, TrackedCosts.Want> wanted, System.Func<Object, int> had) =>
        Entry(tally, item.DisplayName, item.Icon, item.Description, wanted, had);

    private static HavenEntry ResourceEntry(Tally tally, ResourceDefinition resource, IReadOnlyDictionary<Object, TrackedCosts.Want> wanted,
        System.Func<Object, int> had) =>
        Entry(tally, resource.DisplayName, resource.Icon, resource.Description, wanted, had);

    private static HavenEntry Entry(Tally tally, string name, Sprite icon, string description, IReadOnlyDictionary<Object, TrackedCosts.Want> wanted,
        System.Func<Object, int> had)
    {
        var entry = new HavenEntry
        {
            Key = tally.Definition,
            Name = name,
            Icon = icon,
            Line = Places(tally),
            Badge = tally.Total.ToString(),
            State = HavenEntryState.Good,
            Status = $"{tally.Total} in camp",
            Description = description,
        };
        entry.Details.Add(new HavenDetail("Where it is", string.Join("\n", tally.Places.Select(place => $"{place.Place}: {place.Amount}"))));
        MarkWanted(entry, tally, wanted, had);
        AddUses(entry, tally.Definition);
        AddTaking(entry, tally);
        return entry;
    }

    // Tracked recipes call for it: flagged, and while what is had falls short, marked and saying how many more (the UI review of
    // 2026-12-07, redesign R2: the Stores said what lay there, not what it was being gathered for).
    private static void MarkWanted(HavenEntry entry, Tally tally, IReadOnlyDictionary<Object, TrackedCosts.Want> wanted, System.Func<Object, int> had)
    {
        if (wanted == null || !wanted.TryGetValue(tally.Definition, out TrackedCosts.Want want))
        {
            return;
        }

        int have = had != null ? had(tally.Definition) : tally.Total;
        entry.Pinned = true;
        entry.Details.Insert(0, new HavenDetail("Wanted for", want.For, new[] { new HavenCost("Had (carried and stored)", have, want.Need) }));
        if (have < want.Need)
        {
            entry.State = HavenEntryState.Attention;
            entry.Line = $"need {want.Need - have} more";
            entry.Status = $"{tally.Total} in camp  ·  {want.Need - have} more wanted for {want.For}";
        }
    }

    // What lies in the stash can be taken into the bag from here (the user, 2026-11-29: "search for an item in the haven from that menu
    // and add it to its own inventory"). Carts and stations keep theirs: fetched where they stand.
    private static void AddTaking(HavenEntry entry, Tally tally)
    {
        int inStash = tally.Places.Where(place => place.Place == StashName).Sum(place => place.Amount);
        if (inStash <= 0 || Player.Current == null)
        {
            return;
        }

        Object kind = tally.Definition;
        entry.Actions.Add(new HavenAction("Take one", () => Take(kind, 1), true, closesWindow: false));
        if (inStash > 1)
        {
            entry.Actions.Add(new HavenAction($"Take all ({inStash})", () => Take(kind, int.MaxValue), true, closesWindow: false, primary: false));
        }
    }

    /// <summary>
    /// Takes up to <paramref name="most"/> of a kind from the stash into what the player carries (items whole, as they lie: worn gear keeps
    /// its wear), as far as there is room. Says what came, or why nothing did. Returns how many came.
    /// </summary>
    public static int Take(Object kind, int most)
    {
        Player player = Player.Current;
        if (player == null || most <= 0 || HavenVisit.StoresNeedAsking())
        {
            return 0;
        }

        int moved = 0;
        string name = kind is IDisplayName named ? named.DisplayName : kind != null ? kind.name : "";
        if (kind is ItemDefinition item && player.Bag != null)
        {
            ItemContainer stash = GameSession.Stash.Items;
            for (int i = 0; i < stash.SlotCount && moved < most; i++)
            {
                ItemStack stack = stash.GetSlot(i);
                if (stack.IsEmpty || stack.Item != item)
                {
                    continue;
                }

                int arrived = player.Bag.Container.AddStack(stack.WithCount(Mathf.Min(stack.Count, most - moved)));
                if (arrived <= 0)
                {
                    break;
                }

                stash.RemoveAt(i, arrived);
                moved += arrived;
            }
        }
        else if (kind is ResourceDefinition resource && player.Resources != null)
        {
            int wanted = Mathf.Min(most, GameSession.Stash.Resources.GetAmount(resource));
            int arrived = player.Resources.Storage.Add(resource, wanted);
            GameSession.Stash.Resources.Remove(resource, arrived);
            moved = arrived;
        }

        GameMessages.Post(moved > 0 ? $"Took {moved} {name} from the stash." : $"No room for {name}.", moved > 0 ? MessageKind.Info : MessageKind.Warning);
        return moved;
    }

    // What it goes into and where it is made, from the recipes the player knows (the UX pass of 2026-11-28: the pane said only where
    // it lay, so whether to keep it or trade it away needed the crafting window open beside it).
    private static void AddUses(HavenEntry entry, Object definition)
    {
        PlayerCrafting crafting = Player.Current != null ? Player.Current.GetComponent<PlayerCrafting>() : null;
        if (crafting == null)
        {
            return;
        }

        var usedIn = new SortedSet<string>();
        var madeAt = new SortedSet<string>();
        foreach (RecipeDefinition recipe in crafting.KnownRecipes)
        {
            if (recipe == null || recipe.IsThriftierCopy)
            {
                continue;
            }

            if (recipe.OutputDefinition == definition)
            {
                madeAt.Add(recipe.Station.DisplayName());
            }

            bool uses = recipe.ResourceCost.Any(part => part.Resource == definition) || recipe.ItemCost.Any(part => part.Item == definition);
            if (uses && recipe.HasOutput)
            {
                usedIn.Add(recipe.DisplayName);
            }
        }

        if (madeAt.Count > 0)
        {
            entry.Details.Add(new HavenDetail("Made at", string.Join(", ", madeAt)));
        }

        if (usedIn.Count > 0)
        {
            const int most = 6;
            string list = string.Join(", ", usedIn.Take(most)) + (usedIn.Count > most ? $" and {usedIn.Count - most} more" : "");
            entry.Details.Add(new HavenDetail($"Goes into ({usedIn.Count})", list));
        }
    }
}
