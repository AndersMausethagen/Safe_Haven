using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hands looted or rewarded resources to someone: into their ResourceInventory, as far as caps and carry weight allow,
/// raising ResourceGathered for what arrived so quests and the HUD notice. Shared by monster loot, supply caches and
/// rewards, so every "you got resources" path behaves the same.
/// <para>Finds handed over at once (a gathered node, a broken crate, a kill far off) go through <see cref="GiveFound"/> and
/// <see cref="GiveFoundResources"/>, so what the bag can't take is never lost (items-4, the user 2026-12-10: the bag stays as it is,
/// but overflow must not vanish).</para>
/// </summary>
public static class LootGrant
{
    /// <summary>
    /// Where the finds a bag couldn't take went (<see cref="GiveFound"/>, <see cref="GiveFoundResources"/>): filled by them, then
    /// <see cref="Report"/>ed once. Plain C#, one per hand-over.
    /// </summary>
    public sealed class Overflow
    {
        /// <summary>Into the stash (the chests): at home only.</summary>
        public readonly List<ItemAmount> Stashed = new List<ItemAmount>();
        /// <summary>A guest's in a friend's Haven (co-op): held for their own Haven and set down at its portal when they are home
        /// (SettlementState.AtThePortal, kept with their journey), never on the host's ground.</summary>
        public readonly List<ItemAmount> HeldAtHome = new List<ItemAmount>();
        /// <summary>On the ground at the finder's feet, theirs to pick up (DroppedItem, unclaimed: counted for quests then). On a raid,
        /// what still lies there at its end is left behind (RaidDirector).</summary>
        public readonly List<ItemAmount> Dropped = new List<ItemAmount>();
        /// <summary>Nowhere to go: no bag to give it to, or water with nothing to pour it in.</summary>
        public readonly List<ItemAmount> Lost = new List<ItemAmount>();
        /// <summary>Essences the bars couldn't hold, into the stash's at home.</summary>
        public readonly List<ResourceAmount> EssencesStashed = new List<ResourceAmount>();
        /// <summary>Essences with nowhere to go (away from home: an essence can't lie on the ground).</summary>
        public readonly List<ResourceAmount> EssencesLost = new List<ResourceAmount>();

        /// <summary>True when anything didn't fit.</summary>
        public bool Any => Stashed.Count + HeldAtHome.Count + Dropped.Count + Lost.Count + EssencesStashed.Count + EssencesLost.Count > 0;

        /// <summary>The feed's line, saying where it went: "" when everything fit.</summary>
        public string Line()
        {
            var went = new List<string>(3);
            string stashed = Join(AmountText.Describe(Stashed), AmountText.Describe(EssencesStashed));
            if (stashed.Length > 0)
            {
                went.Add(stashed + " went to the stash");
            }

            string held = AmountText.Describe(HeldAtHome);
            if (held.Length > 0)
            {
                went.Add(held + " will wait at your portal at home");
            }

            string dropped = AmountText.Describe(Dropped);
            if (dropped.Length > 0)
            {
                went.Add(dropped + " dropped at your feet");
            }

            string line = went.Count > 0 ? "Bag full: " + string.Join(", ", went) + "." : "";
            string lost = Join(AmountText.Describe(Lost), AmountText.Describe(EssencesLost));
            if (lost.Length > 0)
            {
                line += (line.Length > 0 ? " " : "") + "Can't carry more: " + lost + " left behind.";
            }

            return line;
        }

        /// <summary>Says where it went in the feed, raises LeftBehind for what is gone (the raid's summary counts it) and notes the
        /// playtest log's Overflow rows. Nothing when everything fit.</summary>
        public void Report(GameObject who)
        {
            if (!Any)
            {
                return;
            }

            GameMessages.Post(Line(), MessageKind.Warning);
            Note(Stashed, "stash");
            Note(HeldAtHome, "home");
            Note(Dropped, "ground");
            LeftBehind(who, Lost);
            LeftBehind(who, EssencesLost);
        }

        private static string Join(string items, string essences) =>
            items.Length > 0 && essences.Length > 0 ? items + ", " + essences : items + essences;

        private static void Note(List<ItemAmount> went, string where)
        {
            foreach (ItemAmount entry in went)
            {
                PlaytestLogger.Note(PlaytestLog.Overflow, entry.Item.name, entry.Amount, where);
            }
        }
    }

    /// <summary>Whether the stash takes what a full bag can't: at home, with a chest standing to hold it. With none standing (the
    /// prologue's camp, a Haven before its first chest) the stash's open slots aren't any chest's, and what it took would lie where no
    /// chest shows it: it drops at the finder's feet instead.</summary>
    public static bool StashTakesFinds => Place.AtHome && StashChest.SlotsStanding() > 0;

    /// <summary>
    /// Gives found items to a finder's bag as ItemInventory.Give does (ItemObtained, gear put on), and what the bag can't take goes on
    /// through ItemDelivery, never lost: at home to the stash (<see cref="StashTakesFinds"/>), and what the chests can't take either onto
    /// the ground at the finder's feet; on a raid onto the ground. Adds what went where to <paramref name="into"/>; with no bag, all of it
    /// is lost there.
    /// <para>Co-op: each game gives its own player's finds. On a raid the drop is only in the finder's game (it is no DropByChoice, so
    /// CoopDrops never shares it). A Haven is kept in step between the games (HavenSync shares and saves every drop there), so a drop is
    /// the Haven's, not the finder's: a host with friends over drops theirs in their own world, where friends see it too; a guest in a
    /// friend's Haven gets theirs held for their own Haven instead, set down at its portal when they are home (<see cref="HeldForOwnHaven"/>).</para>
    /// </summary>
    public static void GiveFound(ItemInventory bag, IReadOnlyList<ItemAmount> items, Overflow into)
    {
        if (items == null || items.Count == 0)
        {
            return;
        }

        if (bag == null)
        {
            foreach (ItemAmount entry in items)
            {
                Add(into.Lost, entry.Item, entry.Amount);
            }

            return;
        }

        ItemGrantResult result = bag.Give(items, ArrivalCause.Found);
        bool toStash = result.HasOverflow && StashTakesFinds;
        foreach (ItemAmount rest in result.Overflow)
        {
            if (HeldForOwnHaven(rest))
            {
                Add(into.HeldAtHome, rest.Item, rest.Amount);
                continue;
            }

            // What is left falls at the bag owner's feet (ItemDelivery): the finder stands by the node, and the drop is somewhere they can
            // reach (a spot by the node itself can be inside its rock).
            ItemDelivery.Delivery went = ItemDelivery.Give(bag, new ItemStack(rest.Item, rest.Amount), ArrivalCause.Found, toStash);
            Add(into.Stashed, rest.Item, went.Stash);
            Add(into.Dropped, rest.Item, went.Ground);
            Add(into.Lost, rest.Item, rest.Amount - went.Total);
        }
    }

    // A guest in a friend's Haven (co-op, reviewed 2026-12-10): the find is theirs, so what the bag can't take waits for their own Haven,
    // set down at its portal when they are home (SettlementState.HoldAtThePortal on their own Haven, kept with their journey at once:
    // HavenVisit.ChangeHome). On the ground it would be the host's world's: HavenSync sends every drop to the host and saves it there, where
    // the host picking it up had it counted as their own find, and it stayed when the guest left. Water is never set down: nowhere to wait.
    private static bool HeldForOwnHaven(ItemAmount rest) =>
        Place.InFriendsHaven && rest.Item != null && rest.Amount > 0 && !rest.Item.IsWaterMeasure
        && HavenVisit.ChangeHome(own => own.HoldAtThePortal(rest.Item, rest.Amount));

    /// <summary>
    /// As <see cref="GiveResources"/> for found essences, and at home what the bars can't hold goes into the stash's, as a quest's reward
    /// does (had as surely: ResourceGathered for it too). Away from home the rest has nowhere to go: <see cref="Overflow.EssencesLost"/>.
    /// </summary>
    public static void GiveFoundResources(GameObject recipient, IReadOnlyList<ResourceAmount> resources, Overflow into)
    {
        List<ResourceAmount> overflow = GiveResources(recipient, resources);
        ResourceStorage stash = overflow.Count > 0 && StashTakesFinds ? GameSession.Stash.Resources : null;
        foreach (ResourceAmount rest in overflow)
        {
            int stored = stash != null ? stash.Add(rest.Resource, rest.Amount) : 0;
            if (stored > 0)
            {
                into.EssencesStashed.Add(new ResourceAmount(rest.Resource, stored));
                GameEvents.Raise(new GameEvent(GameEventKind.ResourceGathered, rest.Resource, stored, recipient));
            }

            if (stored < rest.Amount)
            {
                into.EssencesLost.Add(new ResourceAmount(rest.Resource, rest.Amount - stored));
            }
        }
    }

    private static void Add(List<ItemAmount> into, ItemDefinition item, int amount)
    {
        if (item != null && amount > 0)
        {
            into.Add(new ItemAmount(item, amount));
        }
    }

    /// <summary>Stores what fits and returns what didn't, so the caller can keep it (a cache) or report it.</summary>
    public static List<ResourceAmount> GiveResources(GameObject recipient, IReadOnlyList<ResourceAmount> resources)
    {
        var overflow = new List<ResourceAmount>();
        if (resources == null || resources.Count == 0)
        {
            return overflow;
        }

        ResourceInventory inventory = recipient != null ? recipient.GetComponentInParent<ResourceInventory>() : null;
        foreach (ResourceAmount entry in resources)
        {
            if (entry.Resource == null || entry.Amount <= 0)
            {
                continue;
            }

            int stored = inventory != null ? inventory.Storage.Add(entry.Resource, entry.Amount) : 0;
            if (stored > 0)
            {
                GameEvents.Raise(new GameEvent(GameEventKind.ResourceGathered, entry.Resource, stored, inventory.gameObject));
            }

            if (stored < entry.Amount)
            {
                overflow.Add(new ResourceAmount(entry.Resource, entry.Amount - stored));
            }
        }

        return overflow;
    }

    /// <summary>Raises LeftBehind for loot that didn't fit and is gone, so the raid report can say what a cart would have carried.</summary>
    public static void LeftBehind(GameObject who, IEnumerable<ItemAmount> items)
    {
        foreach (ItemAmount entry in items)
        {
            if (entry.Item != null && entry.Amount > 0)
            {
                GameEvents.Raise(new GameEvent(GameEventKind.LeftBehind, entry.Item, entry.Amount, who));
            }
        }
    }

    /// <summary>Raises LeftBehind for essences that didn't fit.</summary>
    public static void LeftBehind(GameObject who, IEnumerable<ResourceAmount> resources)
    {
        foreach (ResourceAmount entry in resources)
        {
            if (entry.Resource != null && entry.Amount > 0)
            {
                GameEvents.Raise(new GameEvent(GameEventKind.LeftBehind, entry.Resource, entry.Amount, who));
            }
        }
    }
}
