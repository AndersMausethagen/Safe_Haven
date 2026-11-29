using UnityEngine;

/// <summary>
/// Gives a stack to a player so that none of it is ever lost: into the bag, then (where allowed: at home) the stash, then onto
/// the ground at their feet. The one way rewards, refunds, finds and moved gear arrive (review 2026-11-16: each place did it its
/// own way, each with its own gap: a sale into a full stash, a refund counted again as a find, a reward with nowhere to go).
/// <para>Where it belongs: every "give the player this" outside picking up and crafting's own output. Pure rules on containers,
/// apart from the ground (DroppedItem).</para>
/// </summary>
public static class ItemDelivery
{
    /// <summary>How many pieces went where.</summary>
    public readonly struct Delivery
    {
        public readonly int Bag;
        public readonly int Stash;
        public readonly int Ground;

        public Delivery(int bag, int stash, int ground)
        {
            Bag = bag;
            Stash = stash;
            Ground = ground;
        }

        public int Total => Bag + Stash + Ground;

        /// <summary>Some of it fell at the player's feet: the bag (and the stash) were full.</summary>
        public bool Fell => Ground > 0;
    }

    /// <summary>
    /// Gives <paramref name="stack"/> to a player's bag, the rest to the stash (when <paramref name="toStash"/>), the rest at
    /// <paramref name="dropAt"/> (the bag's owner when null).
    /// </summary>
    /// <param name="cause">Why it came, with no default to forget. Whether it is newly had is the cause's declared rule
    /// (ArrivalCauses.IsNewlyHad), not a second flag beside it: newly had, what reaches the bag or the stash raises ItemObtained
    /// (collect quests count it, gear is put on), and what falls to the ground is counted when it is picked up (DroppedItem). A
    /// refund, a move or a salvage is no find anywhere.</param>
    /// <param name="toStash">The stash may take what the bag can't: at home only, where it can be reached.</param>
    public static Delivery Give(ItemInventory bag, ItemStack stack, ArrivalCause cause, bool toStash, Transform dropAt = null)
    {
        if (stack.IsEmpty)
        {
            return default;
        }

        bool newFind = ArrivalCauses.IsNewlyHad(cause);
        int inBag = bag == null ? 0 : newFind ? bag.GiveMade(stack, cause) : bag.Container.AddStack(stack);
        // At home only, decided here rather than by each caller (third co-op pass, 2026-11-29): six passed "true" as if always home, and
        // a guest's refund, trade or reward went into the copy of the host's stash, which then sent it to the host as the guest's change.
        ItemContainer stash = toStash && Place.AtHome && GameSession.Stash != null ? GameSession.Stash.Items : null;
        Delivery rest = Give(null, stack.WithCount(stack.Count - inBag), stash, dropAt != null ? dropAt : bag != null ? bag.transform : null,
            newFind ? cause : (ArrivalCause?)null);
        // A find the stash took is had as surely as one in the bag: a full bag at home made a request's 10 Iron Ore count 0 for a
        // collect quest (review 2026-11-27).
        if (newFind && bag != null && rest.Stash > 0)
        {
            GameEvents.Raise(new GameEvent(GameEventKind.ItemObtained, stack.Item, rest.Stash, bag.gameObject, cause: cause));
        }

        return new Delivery(inBag, rest.Stash, rest.Ground);
    }

    /// <summary>The same into bare containers, raising nothing (MaterialPool's refunds). Either container may be null.</summary>
    public static Delivery Give(ItemContainer bag, ItemStack stack, ItemContainer stash, Transform dropAt) => Give(bag, stack, stash, dropAt, null);

    // What falls carries the cause when it was newly had, so it is counted once, when it is picked up.
    private static Delivery Give(ItemContainer bag, ItemStack stack, ItemContainer stash, Transform dropAt, ArrivalCause? newlyHad)
    {
        if (stack.IsEmpty)
        {
            return default;
        }

        int inBag = bag != null ? bag.AddStack(stack) : 0;
        int left = stack.Count - inBag;
        int inStash = left > 0 && stash != null ? stash.AddStack(stack.WithCount(left)) : 0;
        left -= inStash;
        int onGround = 0;
        // Water as a measure is poured into containers, never set down: a "Water" sack could only be picked up into a waterskin.
        if (left > 0 && dropAt != null && !stack.Item.IsWaterMeasure)
        {
            DroppedItem.Drop(dropAt, stack.WithCount(left), newlyHad);
            onGround = left;
        }

        return new Delivery(inBag, inStash, onGround);
    }
}
