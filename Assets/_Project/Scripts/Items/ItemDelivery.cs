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

    /// <summary>
    /// What the Haven's own people bring home (a foray, a land party, an outpost, a land's or a resident's gift, a sale's coin; since
    /// 2026-12-10 the rings' work away, a tiding's goods, a homecoming's gift or visit; the seekers' finds go whole, BringBack): into the stash, and what the
    /// full chests can't take set down at the portal, never lost (2026-12-03: each dropped it unsaid). Away from home
    /// (a raid's end, a dawn on a raid) it waits in the home's state until the player is back (SetDownWaiting). Set down as an unclaimed
    /// arrival, so it lies until picked up rather than going after an hour. Returns how many pieces didn't go into the stash.
    /// </summary>
    public static int ToStores(ItemDefinition item, int amount) =>
        ToStores(item, amount, GameSession.Stash != null ? GameSession.Stash.Items : null, GameSession.Home);

    /// <summary>The same into <paramref name="chests"/>, holding the rest in <paramref name="home"/> when away (Forays: its own chests).</summary>
    public static int ToStores(ItemDefinition item, int amount, ItemContainer chests, SettlementState home) =>
        ToStores(item, amount, chests, home, false);

    /// <summary>
    /// The same. <paramref name="unsaid"/>: no line of the caller's tells of what doesn't fit (the rings' logs and stone, worked unseen
    /// while the player is away), so the home counts it and it is told once, in one line, as it is set down (SetDownWaiting). Before,
    /// the full chests' share of those was dropped unsaid (people-v1, 2026-12-10).
    /// </summary>
    public static int ToStores(ItemDefinition item, int amount, ItemContainer chests, SettlementState home, bool unsaid)
    {
        if (item == null || amount <= 0)
        {
            return 0;
        }

        int rest = amount - (chests != null ? chests.Add(item, amount) : 0);
        if (rest <= 0)
        {
            return 0;
        }

        if (Place.InOwnHaven && !item.IsWaterMeasure)
        {
            Give((ItemContainer)null, new ItemStack(item, rest), null, HomePortal.Current.transform, ArrivalCause.Rewarded);
        }
        else if (home != null && !HavenVisit.IsVisiting)
        {
            home.HoldAtThePortal(item, rest);
        }

        if (unsaid && home != null && !HavenVisit.IsVisiting)
        {
            home.NoteUnsaidAtThePortal(rest);
        }

        return rest;
    }

    /// <summary>
    /// The player's own goods brought back whole (the seekers' finds after a fall: a worn, inscribed or Masterwork piece, a fish of a
    /// length): into <paramref name="chests"/> as they are, and what the chests can't take set down at the portal, or held for it in
    /// <paramref name="home"/> while away (SettlementState.PiecesAtThePortal, saved), as they are too. Never re-made from the item:
    /// held as an item and a count (ToStores), such a piece came back new and plain, and ToStores' second try by item could top up a
    /// plain stack with it (review of people-v1, 2026-12-10). Theirs before, so no new find. <paramref name="home"/> is the caller's to
    /// choose: the player's own Haven (a guest's own while visiting: SeekersLodge). Stash: how many went into the chests; Ground: how
    /// many were set down at the portal or held for it (none without a home to hold them).
    /// </summary>
    public static Delivery BringBack(ItemStack stack, ItemContainer chests, SettlementState home)
    {
        if (stack.IsEmpty)
        {
            return default;
        }

        int inChests = chests != null ? chests.AddStack(stack) : 0;
        int rest = stack.Count - inChests;
        // Water as a measure is poured into containers, never set down or held (as ToStores).
        if (rest <= 0 || stack.Item.IsWaterMeasure)
        {
            return new Delivery(0, inChests, 0);
        }

        ItemStack left = stack.WithCount(rest);
        if (Place.InOwnHaven)
        {
            Give((ItemContainer)null, left, null, HomePortal.Current.transform);
            return new Delivery(0, inChests, rest);
        }

        if (home == null)
        {
            return new Delivery(0, inChests, 0);
        }

        home.HoldPieceAtThePortal(left);
        return new Delivery(0, inChests, rest);
    }

    /// <summary>Back home: what waited is set down at the portal (SettlementSystem), and what no line told of yet is told, once.</summary>
    public static void SetDownWaiting(SettlementState home)
    {
        if (home == null || (home.AtThePortal.Count == 0 && home.PiecesAtThePortal.Count == 0 && home.UnsaidAtThePortal <= 0) || !Place.InOwnHaven)
        {
            return;
        }

        foreach (ItemAmount held in home.TakeAtThePortal())
        {
            if (held.Item != null && held.Amount > 0 && !held.Item.IsWaterMeasure)
            {
                Give((ItemContainer)null, new ItemStack(held.Item, held.Amount), null, HomePortal.Current.transform, ArrivalCause.Rewarded);
            }
        }

        // Whole, as they were held (BringBack): the player's own goods coming back, so no new find, and they lie until picked up.
        foreach (ItemStack piece in home.TakePiecesAtThePortal())
        {
            Give((ItemContainer)null, piece, null, HomePortal.Current.transform);
        }

        int unsaid = home.UnsaidAtThePortal > 0 ? home.TakeUnsaidAtThePortal() : 0;
        if (unsaid > 0)
        {
            string line = UnsaidLine(unsaid);
            GameMessages.Post(line, MessageKind.Info);
            HavenLog.Note(line, "Bags", HomePortal.Current.transform.position, ownHaven: true);
        }
    }

    /// <summary>The one line for pieces of the people's own work set down at the portal with no other line to say so.</summary>
    public static string UnsaidLine(int pieces) =>
        $"The chests were full: {pieces} of what your people gathered while you were away {(pieces == 1 ? "lies" : "lie")} by the portal.";

    /// <summary>The words for pieces set down at the portal, or "" for none.</summary>
    public static string SetDownNote(int pieces) => pieces > 0 ? $" ({SetDownWords(pieces)})" : "";

    /// <summary>The same without the brackets, for a list already in them ("+3 Oak Plank, 1 set down at the portal: ..."); "" for none.</summary>
    public static string SetDownWords(int pieces) => pieces > 0 ? $"{pieces} set down at the portal: the chests were full" : "";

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
            // Onto a like stack that fell here before, as far as it holds (a full bag mining a vein left a sack a swing): DroppedItem.Fall.
            DroppedItem.Fall(dropAt, stack.WithCount(left), newlyHad);
            onGround = left;
        }

        return new Delivery(inBag, inStash, onGround);
    }
}
