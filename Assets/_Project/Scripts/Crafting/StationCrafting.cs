using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a player does at a crafting station: queue a known recipe (its costs are paid at once from the MaterialPool),
/// cancel the last craft that hasn't started (refunded to what is carried, overflow to storage) and collect the output
/// slot (items to the bag, resources to what is carried; whatever doesn't fit stays in the slot).
/// <para>
/// The rules live here so the station menu, tests and future UIs share them. The queue itself is StationQueue.
/// </para>
/// </summary>
public static class StationCrafting
{
    /// <summary>Why the recipe can't be queued right now, in words for the player, or null when it can.</summary>
    public static string Check(GameObject user, StationQueue queue, RecipeDefinition recipe)
    {
        PlayerCrafting crafting = user != null ? user.GetComponent<PlayerCrafting>() : null;
        if (queue == null || recipe == null || !recipe.HasOutput)
        {
            return "This recipe makes nothing.";
        }

        if (recipe.Station != queue.Type)
        {
            return $"Made at {recipe.Station.WithArticle()}.";
        }

        if (crafting == null || !crafting.IsKnown(recipe))
        {
            return "Not learned yet.";
        }

        if (recipe.RequiredStationTier > queue.Tier && !Cheats.NoRequirements)
        {
            return $"Needs {queue.Type.DisplayName()} Tier {Tiers.ToRoman(recipe.RequiredStationTier)}.";
        }

        if (!queue.HasModule(recipe.NeedsModule) && !Cheats.NoRequirements)
        {
            return $"Needs the {recipe.NeedsModule.DisplayName} fitted here (the Upgrade tab).";
        }

        if (recipe.SkillProblem(GameSession.Progress) is string unskilled)
        {
            return unskilled;
        }

        if (queue.FreeQueueSlots <= 0)
        {
            return "The queue is full.";
        }

        return MaterialPool.For(user).CanAfford(recipe.ResourceCost, recipe.ItemCost, out string missing) ? null : missing;
    }

    /// <summary>How many crafts of the recipe can be queued right now, with what is held and the room in the queue.</summary>
    public static int QueueableCount(GameObject user, StationQueue queue, RecipeDefinition recipe)
    {
        if (Check(user, queue, recipe) != null)
        {
            return 0;
        }

        MaterialPool pool = MaterialPool.For(user);
        return Mathf.Min(queue.FreeQueueSlots, RecipeMaking.Batches(recipe, pool.Have, pool.Have));
    }

    /// <summary>Pays for one craft and puts it at the end of the queue. Tells the player why not when it can't.</summary>
    public static bool TryQueue(GameObject user, StationQueue queue, RecipeDefinition recipe)
    {
        // A friend's workshop (co-op): crafting with their own materials until the host says no (VisitorRight.Craft; asked again then).
        if (HavenVisit.CraftingNeedsAsking())
        {
            return false;
        }

        string problem = Check(user, queue, recipe);
        if (problem != null)
        {
            GameMessages.Post(problem, MessageKind.Warning);
            return false;
        }

        // What was paid from where goes with the craft, so a cancel gives exactly that back (as HandCraftQueue does).
        if (!MaterialPool.For(user).TrySpend(recipe.ResourceCost, recipe.ItemCost, out MaterialPool.Payment paid))
        {
            return false;
        }

        if (HavenVisit.IsVisiting)
        {
            // The queue is the host's (this one only mirrors it): queued in their game, and what was paid comes back if it can't be.
            var resources = new List<ResourceAmount>(paid.Carried);
            resources.AddRange(paid.Stored);
            var items = new List<ItemAmount>(paid.FromBag);
            items.AddRange(paid.FromStore);
            return HavenDecisions.Do(CraftDecision, queue.StationId + Separator + recipe.Id, resources, items);
        }

        queue.Enqueue(recipe, paid);
        return true;
    }

    private const string CraftDecision = "station.craft";
    private const float CollectAskSeconds = 2f;
    private static readonly Dictionary<string, float> collectAskedAt = new Dictionary<string, float>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => collectAskedAt.Clear();
    private const string CollectDecision = "station.collect";
    private const char Separator = '\n';

    // In the host's game: a friend's craft at one of its stations, paid already in theirs: theirs (Job.Owner, their journey id), with what they
    // paid, so they can cancel it and have that back, and what refined materials it makes wait for them in the output.
    [HavenDecision(CraftDecision)]
    private static HavenDecisions.Outcome QueueForFriend(string args)
    {
        string[] parts = args.Split(Separator);
        StationQueue queue = parts.Length == 2 ? GameSession.Home.Workshops.Find(parts[0]) : null;
        RecipeDefinition recipe = parts.Length == 2 ? Content().FindRecipe(parts[1]) : null;
        string refused = FriendMayNotCraft() ?? (queue == null || recipe == null || recipe.Station != queue.Type ? "That station can't make it now." : null)
            ?? (recipe.RequiredStationTier > queue.Tier && !Cheats.NoRequirements ? $"Needs {queue.Type.DisplayName()} Tier {Tiers.ToRoman(recipe.RequiredStationTier)}." : null)
            ?? (!queue.HasModule(recipe.NeedsModule) && !Cheats.NoRequirements ? $"Needs the {recipe.NeedsModule.DisplayName} fitted here." : null)
            ?? (queue.FreeQueueSlots <= 0 ? "The queue is full." : null)
            // Whose it is must be known: without an id it was the Haven's own, the friend's payment with it, for the host to cancel and keep.
            ?? (AskerId().Length == 0 ? "The host's game doesn't know you yet. Try again in a moment." : null);
        if (refused != null)
        {
            return HavenDecisions.Outcome.Refused(refused + " What you gave is back.");
        }

        queue.Enqueue(recipe, PaymentOf(HavenDecisions.AskedPaid), AskerId());
        return HavenDecisions.Outcome.Made($"Queued {recipe.DisplayName}.");
    }

    private const string CancelDecision = "station.cancel";

    // In the host's game: a friend takes their own last craft off a station's queue, and has what they paid for it handed back.
    [HavenDecision(CancelDecision)]
    private static HavenDecisions.Outcome CancelForFriend(string stationId)
    {
        StationQueue queue = GameSession.Home.Workshops.Find(stationId);
        string asker = AskerId();
        if (queue == null || asker.Length == 0 || queue.LastOwner != asker || !queue.CanCancelLast)
        {
            return HavenDecisions.Outcome.Refused("That craft can't be taken back now.");
        }

        RecipeDefinition recipe = queue.CancelLast(out MaterialPool.Payment paid);
        var resources = new List<ResourceAmount>();
        var items = new List<ItemAmount>();
        if (paid != null)
        {
            resources.AddRange(paid.Carried);
            resources.AddRange(paid.Stored);
            items.AddRange(paid.FromBag);
            items.AddRange(paid.FromStore);
        }

        return HavenDecisions.Outcome.Made($"Cancelled {recipe.DisplayName}; its materials are back.", HavenDecisions.Paid(resources, items));
    }

    // The friend whose decision is being made here, by journey id (CoopSession.PlayerIdOf), or empty.
    private static string AskerId() => HavenDecisions.AskedBy.HasValue ? CoopSession.PlayerIdOf(HavenDecisions.AskedBy.Value) ?? "" : "";

    // A friend's payment as the host keeps it with their craft: what they gave, to hand back whole (it came from what they carried).
    private static MaterialPool.Payment PaymentOf(string paid)
    {
        var payment = new MaterialPool.Payment();
        var resources = new List<ResourceAmount>();
        var items = new List<ItemAmount>();
        HavenDecisions.ReadPaid(paid, Content(), resources, items);
        payment.Carried.AddRange(resources);
        payment.FromBag.AddRange(items);
        return payment;
    }

    // In the host's game: a friend takes up to that many of the first output slot's thing, handed to them (the Haven's output is shared:
    // whoever collects it has it).
    [HavenDecision(CollectDecision)]
    private static HavenDecisions.Outcome CollectForFriend(string args)
    {
        string[] parts = args.Split(Separator);
        StationQueue queue = parts.Length == 3 ? GameSession.Home.Workshops.Find(parts[0]) : null;
        string refused = FriendMayNotCraft();
        if (refused != null)
        {
            return HavenDecisions.Outcome.Refused(refused);
        }

        if (queue == null || queue.Output == null || IdOf(queue.Output) != parts[1]
            || !int.TryParse(parts[2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int wanted) || wanted <= 0)
        {
            return HavenDecisions.Outcome.Refused("Someone took it first.");
        }

        string gives = HandOver(queue, wanted, AskerId(), out int taken);
        // Their own crafts finished here go with it, for their game to count (quests, practice): the host's counts none of them.
        if (taken > 0)
        {
            gives += CraftsCredited(queue.TakeFriendCrafts(AskerId()));
        }

        return taken > 0 ? HavenDecisions.Outcome.Made(null, gives) : HavenDecisions.Outcome.Refused("Someone took it first.");
    }

    // ";c:recipe id" for each of a friend's own crafts finished at the host's station (StationQueue.TakeFriendCrafts).
    private static string CraftsCredited(List<RecipeDefinition> recipes)
    {
        var parts = new System.Text.StringBuilder();
        foreach (RecipeDefinition recipe in recipes)
        {
            if (recipe != null)
            {
                parts.Append(";c:").Append(recipe.Id);
            }
        }

        return parts.ToString();
    }

    /// <summary>The friend's own crafts a handover credits them with (CraftsCredited), by recipe id. Pure, for tests.</summary>
    public static List<string> CraftsIn(string gives)
    {
        var ids = new List<string>();
        foreach (string part in (gives ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("c:", System.StringComparison.Ordinal) && part.Length > 2)
            {
                ids.Add(part.Substring(2));
            }
        }

        return ids;
    }

    // ";w:item id:chance in thousandths" for each finer-wood piece among the first <paramref name="count"/> handed over, taken from the queue.
    // HavenDecisions.ReadPaid passes these parts by (a refused or returned handover gives back only the pieces).
    private static string FinerWoodGiven(StationQueue queue, ItemDefinition item, int count)
    {
        var parts = new System.Text.StringBuilder();
        for (int i = 0; i < count; i++)
        {
            float chance = queue.TakeFinerWood(item);
            if (chance > 0f)
            {
                parts.Append(";w:").Append(item.Id).Append(':')
                    .Append(Mathf.RoundToInt(chance * 1000f).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return parts.ToString();
    }

    // The workers' finer pieces of what is handed over (ResidentTalents.Lifts), taken here in the host's queue as the finer wood is (bug
    // hunt 2026-12-01: taken in the guest's copy, the host's queue kept them and the next collect lifted again): ";l:quality|maker|item".
    // A maker's name is kept clear of the separators.
    private static string LiftsGiven(StationQueue queue, ItemDefinition item, int count)
    {
        var parts = new System.Text.StringBuilder();
        for (int i = 0; i < count; i++)
        {
            string lift = ResidentTalents.TakeLift(queue, item);
            if (lift != null)
            {
                parts.Append(";l:").Append(lift.Replace(';', ' ').Replace(':', ' '));
            }
        }

        return parts.ToString();
    }

    /// <summary>The workers' finer pieces a handover carries for <paramref name="item"/> (LiftsGiven), oldest first. Pure, for tests.</summary>
    public static Queue<string> LiftsIn(string gives, ItemDefinition item)
    {
        var lifts = new Queue<string>();
        foreach (string part in (gives ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
        {
            if (item != null && part.StartsWith("l:", System.StringComparison.Ordinal) && part.EndsWith("|" + item.Id, System.StringComparison.Ordinal))
            {
                lifts.Enqueue(part.Substring(2));
            }
        }

        return lifts;
    }

    /// <summary>The finer-wood chances a handover carries for <paramref name="item"/> (FinerWoodGiven), one per finer piece. Pure, for tests.</summary>
    public static Queue<float> FinerWoodIn(string gives, ItemDefinition item)
    {
        var chances = new Queue<float>();
        foreach (string part in (gives ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
        {
            string[] bits = part.Split(':');
            if (item != null && bits.Length == 3 && bits[0] == "w" && bits[1] == item.Id
                && int.TryParse(bits[2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int thousandths) && thousandths > 0)
            {
                chances.Enqueue(thousandths / 1000f);
            }
        }

        return chances;
    }

    // Each piece's chance in turn, 0 once they run out (the plain pieces handed over with them).
    private static System.Func<float> NextOf(Queue<float> chances) => () => chances.Count > 0 ? chances.Dequeue() : 0f;

    /// <summary>
    /// The host's side of a friend's collect: up to <paramref name="wanted"/> of the first output slot's thing taken out, as the handover
    /// string (HavenDecisions.Paid's form). The finer-wood pieces' chances go with them (StationQueue.FinerWood), taken here in the host's
    /// queue: the friend's copy is the host's to change (Docs/BugPatterns.md, guard 9), and taken there the host's next collect had the
    /// same chance again.
    /// </summary>
    public static string HandOver(StationQueue queue, int wanted, out int taken) => HandOver(queue, wanted, null, out taken);

    /// <summary>As <see cref="HandOver(StationQueue, int, out int)"/>, by <paramref name="friend"/> (their journey id): their own crafts'
    /// pieces go first (StationQueue.TakeOutput).</summary>
    public static string HandOver(StationQueue queue, int wanted, string friend, out int taken)
    {
        Object output = queue.Output;
        int handed = Mathf.Min(wanted, queue.OutputAmount);
        string finer = output is ItemDefinition made ? FinerWoodGiven(queue, made, handed) + LiftsGiven(queue, made, handed) : "";
        taken = queue.TakeOutput(handed, friend);
        return output is ItemDefinition item ? HavenDecisions.Paid(null, new[] { new ItemAmount(item, taken) }) + finer
            : output is ResourceDefinition resource ? HavenDecisions.Paid(new[] { new ResourceAmount(resource, taken) }, null) : "";
    }

    // The host said no to this friend crafting here (the Permissions window): why, or null.
    private static string FriendMayNotCraft()
    {
        ulong? friend = HavenDecisions.AskedBy;
        VisitorAccess access = CoopSession.Current != null ? CoopSession.Current.Access : null;
        return friend.HasValue && access != null && !access.IsAllowed(friend.Value, VisitorRight.Craft) ? "Crafting here isn't allowed for you now." : null;
    }

    private static string IdOf(Object thing) => thing is ItemDefinition item ? item.Id : thing is ResourceDefinition resource ? resource.Id : "";

    // In a guest's game: what the host's station handed them, as their own collecting gives it (gear's quality from their skill and the
    // station's fine work, as the host's copy of it shows).
    private static void Receive(GameObject user, string stationId, string gives)
    {
        if (user == null)
        {
            if (Player.Current == null)
            {
                HavenDecisions.GiveBack(gives);
                return;
            }

            user = Player.Current.gameObject;
        }

        collectAskedAt.Remove(stationId);
        // Their own crafts that finished at the host's station: counted here, as their own crafts at home are when they finish (quests,
        // practice; SettlementSystem.OnCrafted). Not the host's workers' goods they collect with them.
        foreach (string recipeId in CraftsIn(gives))
        {
            RecipeDefinition recipe = Content().FindRecipe(recipeId);
            if (recipe != null && recipe.Output != null)
            {
                GameEvents.Raise(new GameEvent(GameEventKind.Crafted, recipe.OutputDefinition, recipe.OutputAmount));
                ExperienceTracker.PractiseCraft(recipe);
            }
        }

        var resources = new List<ResourceAmount>();
        var items = new List<ItemAmount>();
        HavenDecisions.ReadPaid(gives, Content(), resources, items);
        StationQueue queue = GameSession.Here.Workshops.Find(stationId);
        foreach (ResourceAmount resource in resources)
        {
            int added = MaterialPool.For(user).Add(resource.Resource, resource.Amount);
            if (added > 0)
            {
                GameMessages.Post($"+{added} {resource.Resource.DisplayName}", MessageKind.Gain);
            }

            if (added < resource.Amount)
            {
                GameMessages.Post($"No room for {resource.Amount - added} {resource.Resource.DisplayName}.", MessageKind.Warning);
            }
        }

        ItemInventory bag = user.GetComponent<ItemInventory>();
        foreach (ItemAmount item in items)
        {
            if (item.Item.HasDurability && bag != null)
            {
                StatSheet maker = user.TryGetComponent(out Combatant combatant) ? combatant.Stats : null;
                // The workers' finer pieces came with the handover, taken in the host's queue (LiftsGiven): never from the copy here.
                Queue<string> lifts = LiftsIn(gives, item.Item);
                int given = CraftedWork.GiveTo(bag, item.Item, item.Amount, maker, queue != null ? queue.FineChance : 0f, null,
                    piece => ResidentTalents.LiftWith(lifts.Count > 0 ? lifts.Dequeue() : null, piece), NextOf(FinerWoodIn(gives, item.Item)));
                if (given < item.Amount)
                {
                    ItemDelivery.Give(bag, new ItemStack(item.Item, item.Amount - given), ArrivalCause.Crafted, toStash: false, user.transform);
                }
            }
            else
            {
                ItemDelivery.Give(bag, new ItemStack(item.Item, item.Amount), ArrivalCause.Crafted, toStash: false, user.transform);
            }
        }
    }

    private static ContentDatabase content;

    private static IContentLookup Content() => content != null ? content : content = ContentDatabase.Current;

    /// <summary>Whether <paramref name="queue"/>'s last craft can be cancelled by this player: theirs (the Haven's own at home, their own
    /// in a friend's Haven) and not started.</summary>
    public static bool MayCancelLast(StationQueue queue) =>
        queue != null && queue.CanCancelLast && (HavenVisit.IsVisiting ? queue.LastOwner.Length > 0 && queue.LastOwner == GameSession.Playtest.Id : queue.LastOwner.Length == 0);

    /// <summary>Takes the last unstarted craft off the queue and gives its costs back. Returns false when nothing could be cancelled.</summary>
    public static bool CancelLast(GameObject user, StationQueue queue)
    {
        // A friend's workshop (co-op) is the host's: cancelling here refunded the host's materials to the guest, and the job came
        // back with the host's next word, to be cancelled again. Their own last craft they take back through the host's game.
        if (HavenVisit.IsVisiting)
        {
            if (queue == null || queue.LastOwner != GameSession.Playtest.Id || queue.LastOwner.Length == 0)
            {
                return HavenVisit.LeftToHost() && false;
            }

            return HavenDecisions.Do(CancelDecision, queue.StationId, given: gives => HavenDecisions.GiveBack(gives));
        }

        // A friend's craft is theirs to take back: cancelled here, what they paid would come to this player.
        if (queue != null && queue.LastOwner.Length > 0)
        {
            GameMessages.Post("That's a friend's craft: theirs to cancel.", MessageKind.Warning);
            return false;
        }

        MaterialPool.Payment paid = null;
        RecipeDefinition recipe = queue != null ? queue.CancelLast(out paid) : null;
        if (recipe == null)
        {
            return false;
        }

        if (paid != null)
        {
            // Each back where it came from; nothing when nothing was paid (Free Costs).
            MaterialPool.For(user).GiveBack(paid, user != null ? user.transform : null);
        }
        else
        {
            RefundRecipe(user, recipe);
        }

        GameMessages.Post($"Cancelled {recipe.DisplayName}; its materials are back.");
        return true;
    }

    // A craft queued before payments were kept (an old save): its recipe's list, carried first.
    private static void RefundRecipe(GameObject user, RecipeDefinition recipe)
    {
        MaterialPool pool = MaterialPool.For(user);
        foreach (ResourceAmount cost in recipe.ResourceCost)
        {
            int added = pool.Add(cost.Resource, cost.Amount);
            if (added < cost.Amount && cost.Resource != null)
            {
                GameSession.Stash.Resources.Add(cost.Resource, cost.Amount - added);
            }
        }

        ItemInventory bag = user != null ? user.GetComponent<ItemInventory>() : null;
        foreach (ItemAmount cost in recipe.ItemCost)
        {
            if (cost.Item == null || cost.Amount <= 0)
            {
                continue;
            }

            // No find (ItemObtained would count it again for collect quests: cancel, queue, cancel...). What neither bag nor
            // stash takes falls at the player's feet.
            ItemDelivery.Give(bag, new ItemStack(cost.Item, cost.Amount), ArrivalCause.Refunded, toStash: true, user != null ? user.transform : null);
        }
    }

    /// <summary>Moves what fits from every output slot to the player (a Storage Loft's too). Returns how many were taken.</summary>
    public static int Collect(GameObject user, StationQueue queue)
    {
        int total = 0;
        // One slot at a time: an emptied slot lets the next kind move up. Stops when the bag takes nothing more.
        for (int slot = 0; queue != null && queue.Output != null && slot < queue.OutputSlots; slot++)
        {
            int taken = CollectFirst(user, queue);
            total += taken;
            if (taken <= 0 || queue.Output == null)
            {
                break;
            }
        }

        return total;
    }

    // The first output slot.
    private static int CollectFirst(GameObject user, StationQueue queue)
    {
        if (queue == null || queue.Output == null || user == null || HavenVisit.CraftingNeedsAsking())
        {
            return 0;
        }

        Object output = queue.Output;
        int wanted = queue.OutputAmount;
        int taken;
        // The host's output, in a friend's Haven (co-op): taken here it was given to the guest while the host kept it too. Asked of the
        // host's game, which takes it from its station and hands it over (Receive); 0 here, the answer tells.
        if (HavenVisit.IsVisiting)
        {
            ItemInventory guestBag = user.GetComponent<ItemInventory>();
            // As much as they can take: their bag's room for a thing, their carry's for a resource (a friend's Haven has no store of
            // theirs to overflow into: asked for the whole stack, the rest was lost in Receive: bug hunt 2026-12-01).
            int room = output is ItemDefinition made ? (guestBag != null ? Mathf.Min(wanted, guestBag.Container.SpaceFor(made)) : 0)
                : output is ResourceDefinition material ? Mathf.Min(wanted, MaterialPool.For(user).FreeSpaceFor(material)) : 0;
            if (room <= 0)
            {
                GameMessages.Post("No room to take any of it.", MessageKind.Warning);
                return 0;
            }

            string stationId = queue.StationId;
            // One ask a station at a time: a second click before the answer asked for the same output again, sized to the same room.
            if (collectAskedAt.TryGetValue(stationId, out float asked) && Time.unscaledTime - asked < CollectAskSeconds)
            {
                return 0;
            }

            collectAskedAt[stationId] = Time.unscaledTime;
            HavenDecisions.Do(CollectDecision, stationId + Separator + IdOf(output) + Separator + room.ToString(System.Globalization.CultureInfo.InvariantCulture),
                given: gives => Receive(user, stationId, gives));
            return 0;
        }

        if (output is ItemDefinition item)
        {
            ItemInventory bag = user.GetComponent<ItemInventory>();
            taken = bag != null ? Mathf.Min(wanted, bag.Container.SpaceFor(item)) : 0;
            if (taken > 0)
            {
                // Gear comes out as the one collecting it made it: its quality and condition from their crafting skill.
                if (item.HasDurability)
                {
                    StatSheet maker = user.TryGetComponent(out Combatant combatant) ? combatant.Stats : null;
                    // A finer-wood piece's chance (StationQueue.FinerWood) is asked just before it is made, so the cue names the wood.
                    float wood = 0f;
                    int asked = 0;
                    string lift = null;
                    taken = CraftedWork.GiveTo(bag, item, taken, maker, queue.FineChance,
                        () => ModuleCues.Fire(queue, wood > 0f ? "Fine work: the finer material" : "Fine work: the building's skill"),
                        piece => ResidentTalents.LiftWith(lift = ResidentTalents.TakeLift(queue, item), piece), () =>
                        {
                            asked++;
                            lift = null;
                            return wood = queue.TakeFinerWood(item);
                        });
                    // A piece the bag wouldn't take stays in the slot: its chance stays with it, and so does a worker's finer hand on it.
                    if (asked > taken && wood > 0f)
                    {
                        queue.PutBackFinerWood(item, wood);
                    }

                    if (asked > taken && lift != null)
                    {
                        queue.Lifts.Insert(0, lift);
                    }
                    queue.TakeOutput(taken);
                }
                else
                {
                    bag.Give(item, queue.TakeOutput(taken), ArrivalCause.Crafted);
                }
            }
        }
        else if (output is ResourceDefinition resource)
        {
            taken = MaterialPool.For(user).Add(resource, wanted);
            queue.TakeOutput(taken);
            if (taken > 0)
            {
                GameMessages.Post($"+{taken} {resource.DisplayName}", MessageKind.Gain);
            }
        }
        else
        {
            return 0;
        }

        if (taken < wanted)
        {
            GameMessages.Post(taken == 0 ? "No room to take any of it." : "No room for the rest; it stays at the station.", MessageKind.Warning);
        }

        return taken;
    }

    /// <summary>
    /// The known recipes for a station, as its list shows them: a recipe a thriftier variant beats here (RecipeVariants) is left out, so only the
    /// better of the two is offered.
    /// </summary>
    public static List<RecipeDefinition> KnownRecipesFor(GameObject user, CraftingStationType type, StationQueue queue)
    {
        List<RecipeDefinition> recipes = KnownRecipesFor(user, type);
        if (queue != null)
        {
            // A module's thriftier copy stands in for its recipe in place (it is in no recipe book); a variant asset that is known
            // already sits in the list, and the recipe it beats leaves it.
            for (int i = 0; i < recipes.Count; i++)
            {
                RecipeDefinition open = RecipeVariants.OpenAt(recipes[i], queue);
                if (open != null && open.IsThriftierCopy)
                {
                    recipes[i] = open;
                }
            }

            recipes.RemoveAll(recipe => RecipeVariants.OpenAt(recipe, queue) != recipe && recipes.Contains(RecipeVariants.OpenAt(recipe, queue)));
        }

        return recipes;
    }

    /// <summary>The known recipes made at the station type, in recipe-book order.</summary>
    public static List<RecipeDefinition> KnownRecipesFor(GameObject user, CraftingStationType type)
    {
        var recipes = new List<RecipeDefinition>();
        PlayerCrafting crafting = user != null ? user.GetComponent<PlayerCrafting>() : null;
        if (crafting == null)
        {
            return recipes;
        }

        foreach (RecipeDefinition recipe in crafting.Recipes)
        {
            if (recipe != null && recipe.Station == type && crafting.IsKnown(recipe))
            {
                recipes.Add(recipe);
            }
        }

        return recipes;
    }
}
