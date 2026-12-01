using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// One crafting station's work: a short queue of crafts (ingredients already paid) and an output slot. The station works
/// on the first craft for its recipe's Craft Seconds, then delivers the result: items go to the output slot; resources go
/// to base storage first and only what doesn't fit lands in the output slot. The slot holds one kind of thing, up to
/// Capacity. When the result has nowhere to go the station waits (Blocked) until the slot is emptied.
/// <para>
/// Plain data owned by WorkshopState (part of SettlementState, so it is saved and keeps working during raids). Stations
/// in the scene find their queue by their SaveableEntity id.
/// </para>
/// </summary>
public sealed class StationQueue
{
    private const float MinSpeed = 0.01f;

    /// <summary>A recipe waiting in the queue, Count times.</summary>
    public sealed class Job
    {
        public Job(RecipeDefinition recipe, int count)
        {
            Recipe = recipe;
            Count = count;
        }

        public RecipeDefinition Recipe { get; }
        public int Count { get; internal set; }

        /// <summary>Whose craft it is: a visiting friend's journey id (co-op: they queued it with their own materials), empty for the Haven's
        /// own. A friend's is theirs to cancel, and the refined materials it makes wait in the output for them rather than go to storage.</summary>
        public string Owner { get; internal set; } = "";

        /// <summary>
        /// What the player paid for the job's last crafts, one per craft, oldest first (MaterialPool.Payment: what came from where), so a
        /// cancelled craft gives back exactly what it took: nothing under Free Costs, stash materials to the stash. Shorter than Count
        /// when the first crafts were a worker's (paid from the station's supplies, never cancelled) or come from a save older than
        /// this. Saved with the station.
        /// </summary>
        public List<MaterialPool.Payment> Paid { get; } = new List<MaterialPool.Payment>();

        // The first craft is about to be made: its payment, if it was the player's, is spent for good.
        internal void FirstMade()
        {
            if (Paid.Count >= Count && Paid.Count > 0)
            {
                Paid.RemoveAt(0);
            }

            Count--;
        }

        // The last craft is taken off: what it was paid with, or null when nobody's payment is known (a worker's, an old save's).
        internal MaterialPool.Payment LastTakenOff()
        {
            MaterialPool.Payment paid = null;
            if (Paid.Count > 0)
            {
                paid = Paid[Paid.Count - 1];
                Paid.RemoveAt(Paid.Count - 1);
            }

            Count--;
            return paid;
        }
    }

    private readonly List<Job> jobs = new List<Job>();

    public StationQueue(string stationId, CraftingStationType type, int capacity, int maxQueued)
    {
        StationId = stationId;
        Type = type;
        Configure(capacity, maxQueued);
    }

    public string StationId { get; }
    public CraftingStationType Type { get; }
    public int Capacity { get; private set; }
    public int MaxQueued { get; private set; }
    public IReadOnlyList<Job> Jobs => jobs;
    /// <summary>Seconds spent on the craft in progress.</summary>
    public float Progress { get; private set; }
    /// <summary>What sits in the output slot (an ItemDefinition or a ResourceDefinition), or null when empty.</summary>
    public Object Output { get; private set; }
    public int OutputAmount { get; private set; }
    // Crafts a friend queued here that finished, by their id, until they collect (co-op): the host's game counts none of them, the
    // friend's counts them on the collect (quests, practice). For this session: a host's reload forgets them, as it does the friend.
    private readonly Dictionary<string, List<RecipeDefinition>> friendCrafts = new Dictionary<string, List<RecipeDefinition>>();

    /// <summary>Takes the crafts <paramref name="owner"/> queued here that have finished since they last collected (co-op).</summary>
    public List<RecipeDefinition> TakeFriendCrafts(string owner)
    {
        if (string.IsNullOrEmpty(owner) || !friendCrafts.TryGetValue(owner, out List<RecipeDefinition> theirs))
        {
            return new List<RecipeDefinition>();
        }

        friendCrafts.Remove(owner);
        return theirs;
    }

    // Pieces a friend's crafts put in the output slots and nobody has collected yet, by what they are (co-op). The output is the players'
    // to share (whoever collects has it), but the Haven's own hands carry only the Haven's: a Smith hauled a guest's paid-for Iron Bars
    // to the host's stash, and their collect found nothing (bug hunt 2026-12-01). By owner, for this session, as friendCrafts: a friend who
    // leaves lets go of theirs (LetGoOf), or their pieces would be kept from the Haven's hands for good and block the station.
    private readonly Dictionary<string, Dictionary<Object, int>> friendsPieces = new Dictionary<string, Dictionary<Object, int>>();

    /// <summary>How many of the first output slot's pieces the Haven's own hands (workers, haulers) may carry off: all but a friend's
    /// crafts' still waiting for them.</summary>
    public int HavensOutput => Mathf.Max(0, OutputAmount - FriendsPiecesOf(Output));

    private int FriendsPiecesOf(Object made)
    {
        int count = 0;
        if (made != null)
        {
            foreach (Dictionary<Object, int> theirs in friendsPieces.Values)
            {
                count += theirs.TryGetValue(made, out int pieces) ? pieces : 0;
            }
        }

        return count;
    }

    /// <summary>
    /// A friend has left (co-op, FriendBelongings.LetGo): what their crafts made here and the crafts they queued are the Haven's now,
    /// as the shared output always let anyone collect them. Their game can't collect any more of it this visit (the open item of
    /// Docs/BugPatterns.md's fourteenth round), and kept for them it blocked the station.
    /// </summary>
    public void LetGoOf(string owner)
    {
        if (string.IsNullOrEmpty(owner))
        {
            return;
        }

        friendsPieces.Remove(owner);
        friendCrafts.Remove(owner);
        foreach (Job job in jobs)
        {
            if (job.Owner == owner)
            {
                job.Owner = "";
            }
        }
    }

    /// <summary>Whose craft the one just finished was, as the finished callback runs: a friend's id (co-op, queued at the host's station),
    /// or empty for the Haven's own. A friend's craft isn't the host's: no quest counts it, no practice, no luck (SettlementSystem).</summary>
    public string FinishedOwner { get; private set; } = "";

    /// <summary>True when the last finished craft couldn't be delivered: the station waits for the slot to be emptied.</summary>
    public bool Blocked { get; private set; }

    /// <summary>How many kinds of thing may wait in the output at once: 1, more with a module that adds output slots (the Storage
    /// Loft). The first is Output; the others wait in <see cref="MoreOutput"/> and move up as it is emptied. Set by its station.</summary>
    public int OutputSlots
    {
        get => outputSlots;
        set => outputSlots = Mathf.Max(1, value);
    }

    private int outputSlots = 1;
    private readonly List<(Object made, int amount)> moreOutput = new List<(Object, int)>();

    /// <summary>What waits in the output slots after the first.</summary>
    public IReadOnlyList<(Object made, int amount)> MoreOutput => moreOutput;

    public RecipeDefinition Current => jobs.Count > 0 ? jobs[0].Recipe : null;
    public bool IsIdle => jobs.Count == 0;

    public int QueuedCount
    {
        get
        {
            int count = 0;
            foreach (Job job in jobs)
            {
                count += job.Count;
            }

            return count;
        }
    }

    /// <summary>
    /// How many more crafts may be queued: as many as the player likes (the user, 2026-12-01: "we should be able to queue up as much as
    /// we want"). <see cref="MaxQueued"/> (the building's queue length and its upgrades') is still kept and saved, but limits nothing.
    /// </summary>
    public int FreeQueueSlots => NoLimit - Mathf.Min(QueuedCount, NoLimit);

    // Room enough never to run out, with headroom so sums of it never overflow an int.
    private const int NoLimit = 1_000_000;

    /// <summary>
    /// How many crafts' worth its worker restocks ahead: they set off for more while that much is still at the bench, so it keeps
    /// working through their trip instead of standing empty until they're back (WorkerProduction.PlanFetch). What "+1 in the queue"
    /// upgrades, modules and extensions give now that the queue has no limit (the user, 2026-12-01). Set by its CraftingStation; 0 none.
    /// </summary>
    public int RestockAhead { get; set; }

    /// <summary>Seconds left on the craft in progress.</summary>
    public float CurrentRemaining => Current != null ? Mathf.Max(0f, Current.CraftSeconds - Progress) / Mathf.Max(MinSpeed, Speed) : 0f;

    /// <summary>Real seconds until everything in the queue is made, at the station's speed.</summary>
    public float TotalRemaining
    {
        get
        {
            float work = -Progress;
            foreach (Job job in jobs)
            {
                work += job.Recipe.CraftSeconds * job.Count;
            }

            return Mathf.Max(0f, work) / Mathf.Max(MinSpeed, Speed);
        }
    }

    /// <summary>How many crafts of a recipe are waiting or being made.</summary>
    public int CountOf(RecipeDefinition recipe)
    {
        int count = 0;
        foreach (Job job in jobs)
        {
            if (job.Recipe == recipe)
            {
                count += job.Count;
            }
        }

        return count;
    }

    /// <summary>
    /// What a finished craft is waiting for, in words for the player, or null when nothing holds it up. The slot takes one
    /// kind at a time, so it can stop with room to spare: "full" would be wrong then.
    /// </summary>
    public string WaitingFor
    {
        get
        {
            if (!Blocked || Current == null)
            {
                return null;
            }

            return Output != null && Output != Current.OutputDefinition && Output is IDisplayName other
                ? $"collect the {other.DisplayName} first"
                : "the output is full, collect it";
        }
    }

    /// <summary>Applies the station's current output size and queue length (they come from its building definition).</summary>
    public void Configure(int capacity, int maxQueued)
    {
        Capacity = Mathf.Max(1, capacity);
        MaxQueued = Mathf.Max(1, maxQueued);
    }

    /// <summary>Adds crafts of the recipe (already paid for) to the end of the queue. Returns how many fit.</summary>
    public int Enqueue(RecipeDefinition recipe, int count = 1) => Add(recipe, count, null);

    /// <summary>Adds one craft the player paid for, with what it was paid from where, so cancelling it gives exactly that back (an empty
    /// payment, Free Costs, gives nothing back; null is unknown, and a cancel gives back the recipe's list). Returns whether it fit.</summary>
    public bool Enqueue(RecipeDefinition recipe, MaterialPool.Payment paid) => Add(recipe, 1, paid) == 1;

    /// <summary>One craft a visiting friend paid for (<paramref name="owner"/>: their journey id), with what they paid.</summary>
    public bool Enqueue(RecipeDefinition recipe, MaterialPool.Payment paid, string owner) => Add(recipe, 1, paid, owner ?? "") == 1;

    /// <summary>Whose the last craft in the queue is (Job.Owner), empty for the Haven's own or when there is none.</summary>
    public string LastOwner => jobs.Count > 0 ? jobs[jobs.Count - 1].Owner : "";

    private int Add(RecipeDefinition recipe, int count, MaterialPool.Payment paid, string owner = "")
    {
        int added = Mathf.Min(count, FreeQueueSlots);
        if (recipe == null || !recipe.HasOutput || added <= 0)
        {
            return 0;
        }

        // Paid covers a job's LAST crafts, so an unpaid craft never goes in after a paid one: it starts a line of its own.
        Job last = jobs.Count > 0 ? jobs[jobs.Count - 1] : null;
        if (last == null || last.Recipe != recipe || (paid == null && last.Paid.Count > 0) || last.Owner != owner)
        {
            last = new Job(recipe, 0) { Owner = owner };
            jobs.Add(last);
        }

        last.Count += added;
        if (paid != null)
        {
            last.Paid.Add(paid);
        }

        return added;
    }

    /// <summary>True when the last craft in the queue hasn't been started and is the player's, so it can be cancelled and refunded. A
    /// worker's (they queue only on an idle station, so theirs come first) is theirs: cancelled, the player was refunded what the worker
    /// took from the stash, and their own next order was counted as the worker's.</summary>
    public bool CanCancelLast => QueuedCount > WorkerCrafts
        && (jobs.Count > 1 || (jobs.Count == 1 && (jobs[0].Count > 1 || (Progress <= 0f && !Blocked))));

    /// <summary>Removes the last unstarted craft and returns its recipe so the caller can refund it; null when none.</summary>
    public RecipeDefinition CancelLast() => CancelLast(out _);

    /// <summary>Removes the last unstarted craft and returns its recipe, with what it was paid with (null when that isn't known: an old
    /// save's craft); null when none can be cancelled.</summary>
    public RecipeDefinition CancelLast(out MaterialPool.Payment paid)
    {
        paid = null;
        if (!CanCancelLast)
        {
            return null;
        }

        Job last = jobs[jobs.Count - 1];
        paid = last.LastTakenOff();
        if (last.Count <= 0)
        {
            jobs.RemoveAt(jobs.Count - 1);
        }

        return last.Recipe;
    }

    /// <summary>How fast it works on its own: 1 is a recipe's Craft Seconds. Set by its CraftingStation from WorkerSettings › Unattended
    /// Speed and its upgrades, yard and extensions; not saved.</summary>
    public float SpeedMultiplier { get; set; } = 1f;

    /// <summary>What its worker adds while at it (their work speed, rank, bed, home and gear; Palworld's work adding up). Set by its
    /// CraftingStation; kept through raids, when no station is loaded. Not saved.</summary>
    public float WorkerSpeed { get; set; }

    /// <summary>What its worker adds for being cheered by a small scene nearby (SmallScenes), set by its CraftingStation at home and
    /// cleared while the player is away (a cheer is for the day at home, not the raid). Not saved.</summary>
    public float WorkerCheer { get; set; }

    /// <summary>Whether its worker is at it now: standing at the station at home (ResidentLife), and taken to be so while the player is
    /// away (WorkshopState.Tick). Not saved.</summary>
    public bool WorkerHere { get; set; }

    /// <summary>A horse works at its station (HorseJobs): its worker carries more. Set at home with the speed; not saved.</summary>
    public bool HorseHelps { get; set; }

    /// <summary>Metres from its station to the chest its worker fetches from, measured at home (0 until then: WorkerSettings › Assumed
    /// Trip Distance). Sets how long a trip takes while the player is away. Not saved.</summary>
    public float TripMetres { get; set; }

    /// <summary>What the player adds while standing at its station (WorkerSettings › Player Speed; Palworld's player at the bench). Set
    /// at home with the speed; not saved.</summary>
    public float PlayerSpeed { get; set; }

    /// <summary>Whether the player stands at its station now (set at home; never while away).</summary>
    public bool PlayerHere { get; set; }

    /// <summary>True while the player is away (WorkshopState.Tick): nobody's hours are walked, so a station works as it always did. Not saved.</summary>
    public bool Away { get; set; }

    /// <summary>
    /// How fast it works now. A station with a worker of its own that waits for hands (WorkerSettings.NeedsHands: the benches, the dock)
    /// works only while its worker or the player stands at it, faster for it (Attended Scale), so a day makes about what it did when it
    /// ran through the night (the user, 2026-11-30: "no shortcut on work"); away, as before. Any other station: on its own, plus
    /// its worker and the player while they are at it.
    /// </summary>
    public float Speed => SpeedNow * Fields.GrowthFactor(this);

    private float SpeedNow
    {
        get
        {
            WorkerSettings settings = WorkerSettings.Current;
            // Away nobody's hours are walked: the work goes on as it always did there (raids are most of the time; slower there would
            // starve the Haven).
            if (Away || WorkerSpeed <= 0f || settings == null || !settings.NeedsHands(Type))
            {
                return SpeedMultiplier + (WorkerHere ? WorkerSpeed + WorkerCheer : 0f) + (PlayerHere ? PlayerSpeed : 0f);
            }

            float worked = WorkerHere ? (SpeedMultiplier + WorkerSpeed + WorkerCheer) * settings.AttendedScale : 0f;
            float player = PlayerHere ? PlayerSpeed + (WorkerHere ? 0f : SpeedMultiplier) : 0f;
            return worked + player;
        }
    }

    /// <summary>A field's water (Fields): seconds of growing left before its soil is dry; drains only while something grows. Saved.</summary>
    public float Water { get; set; }

    // What its worker fetched from the chests for their work orders: what a worker's order is paid from (WorkerProduction).
    private readonly Dictionary<ItemDefinition, int> supplies = new Dictionary<ItemDefinition, int>();

    /// <summary>What its worker has fetched from the chests and not yet used (saved with the station).</summary>
    public IReadOnlyDictionary<ItemDefinition, int> Supplies => supplies;

    /// <summary>How many of <paramref name="item"/> lie fetched here.</summary>
    public int Supplied(ItemDefinition item) => item != null && supplies.TryGetValue(item, out int count) ? count : 0;

    /// <summary>Puts what was fetched by the station, for the worker's orders.</summary>
    public void AddSupply(ItemDefinition item, int amount)
    {
        if (item == null || amount <= 0)
        {
            return;
        }

        supplies[item] = Supplied(item) + amount;
    }

    /// <summary>Takes <paramref name="amount"/> of what was fetched (paying an order); false, taking nothing, when there is too little.</summary>
    public bool TakeSupply(ItemDefinition item, int amount)
    {
        if (item == null || amount <= 0)
        {
            return true;
        }

        int have = Supplied(item);
        if (have < amount)
        {
            return false;
        }

        if (have == amount)
        {
            supplies.Remove(item);
        }
        else
        {
            supplies[item] = have - amount;
        }

        return true;
    }

    /// <summary>Gives back everything fetched (the station taken down, the worker gone): what lay here, emptied.</summary>
    public List<ItemAmount> TakeAllSupplies()
    {
        var all = new List<ItemAmount>();
        foreach (var pair in supplies)
        {
            all.Add(new ItemAmount(pair.Key, pair.Value));
        }

        supplies.Clear();
        return all;
    }

    /// <summary>The extra chance of one more here, from the station's extensions and modules, for workers and the player (set at home with the speed).</summary>
    public float ExtraChance { get; set; }

    /// <summary>How much more often gear made here comes out Fine, from the station's modules (set at home with the speed); not saved.</summary>
    public float FineChance { get; set; }

    /// <summary>The tier of the station working this queue, kept up by the station. Stations that aren't buildings have no limit.</summary>
    public int Tier { get; set; } = Tiers.Max;

    /// <summary>The modules fitted to the station working this queue, kept up by the station (a recipe's Needs Module); not saved.</summary>
    public IReadOnlyList<BuildingModuleDefinition> Modules { get; set; } = System.Array.Empty<BuildingModuleDefinition>();

    public bool HasModule(BuildingModuleDefinition module)
    {
        if (module == null)
        {
            return true;
        }

        foreach (BuildingModuleDefinition fitted in Modules)
        {
            if (fitted == module)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>How many crafts in the queue a worker started: they aren't announced one by one, and they are the worker's work, not the
    /// player's practice (SettlementSystem). Saved with the station.</summary>
    public int WorkerCrafts { get; set; }

    /// <summary>The keeper's rules for this workplace (its priority; stock targets, pauses and keep-backs: WorkRules). Saved with the station.</summary>
    public WorkRules Rules { get; } = new WorkRules();

    /// <summary>Finer pieces its worker made, waiting for whoever collects the gear ("quality|maker": ResidentTalents.WorkerPiece):
    /// each lifts one piece collected to that quality and signs it with their name. Saved with the station.</summary>
    public List<string> Lifts { get; } = new List<string>();

    /// <summary>
    /// Finer-wood pieces waiting in the output ("item id|chance": RecipeDefinition.FineChance), one per piece: the plain and the finer
    /// make of a piece share a slot, so the chance waits here for whoever collects one (StationCrafting, CraftedWork.GiveTo). Never
    /// more than the pieces of that item waiting (TakeOutput trims it). Saved with the station.
    /// </summary>
    public List<string> FinerWood { get; } = new List<string>();

    /// <summary>The finer wood's chance of the next <paramref name="item"/> collected, used up; 0 when it is a plain piece.</summary>
    public float TakeFinerWood(ItemDefinition item)
    {
        if (item == null || FinerWood.Count == 0)
        {
            return 0f;
        }

        for (int i = 0; i < FinerWood.Count; i++)
        {
            if (Parse(FinerWood[i], out string id, out float chance) && id == item.Id)
            {
                FinerWood.RemoveAt(i);
                return chance;
            }
        }

        return 0f;
    }

    /// <summary>Gives back a chance taken for a piece that stayed in the output after all (the bag was full).</summary>
    public void PutBackFinerWood(ItemDefinition item, float chance)
    {
        if (item != null && chance > 0f)
        {
            FinerWood.Insert(0, Entry(item, chance));
            TrimFinerWood();
        }
    }

    private static string Entry(ItemDefinition item, float chance) =>
        item.Id + "|" + chance.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    private static bool Parse(string entry, out string id, out float chance)
    {
        chance = 0f;
        int bar = entry != null ? entry.LastIndexOf('|') : -1;
        id = bar > 0 ? entry.Substring(0, bar) : null;
        return id != null && float.TryParse(entry.Substring(bar + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out chance);
    }

    // Each finer-wood chance goes with its piece: no more of them left for an item than its pieces waiting (some taken out by a friend
    // through the host's game, or by any way but a collect), the newest dropped first.
    private void TrimFinerWood()
    {
        for (int i = FinerWood.Count - 1; i >= 0; i--)
        {
            if (!Parse(FinerWood[i], out string id, out _))
            {
                FinerWood.RemoveAt(i);
                continue;
            }

            int left = 0;
            for (int j = 0; j <= i; j++)
            {
                if (Parse(FinerWood[j], out string other, out _) && other == id)
                {
                    left++;
                }
            }

            if (left > WaitingById(id))
            {
                FinerWood.RemoveAt(i);
            }
        }
    }

    // How many pieces of an item wait in the output slots.
    private int WaitingById(string id)
    {
        int count = Output is ItemDefinition first && first.Id == id ? OutputAmount : 0;
        foreach ((Object made, int amount) in moreOutput)
        {
            if (made is ItemDefinition item && item.Id == id)
            {
                count += amount;
            }
        }

        return count;
    }

    /// <summary>
    /// Works for the given seconds, delivering every craft that finishes. Resources go to storage first (may be null).
    /// Calls finished once per delivered craft. Returns how many crafts were delivered.
    /// </summary>
    public int Tick(float seconds, ResourceStorage storage, Action<RecipeDefinition> finished = null)
    {
        if (seconds <= 0f || jobs.Count == 0)
        {
            return 0;
        }

        Progress += seconds * Speed;
        // A field's soil dries as its crop drinks (Fields); empty, or its harvest waiting with no room, it keeps its water.
        if (Type == CraftingStationType.Farm && !Blocked)
        {
            Water = Mathf.Max(0f, Water - seconds);
        }

        int delivered = 0;
        while (jobs.Count > 0 && Progress >= jobs[0].Recipe.CraftSeconds)
        {
            RecipeDefinition recipe = jobs[0].Recipe;
            // A friend's refined materials wait in the output for them to collect, not in the Haven's storage.
            if (!TryDeliver(recipe, jobs[0].Owner.Length > 0 ? null : storage))
            {
                Blocked = true;
                Progress = recipe.CraftSeconds;
                return delivered;
            }

            Blocked = false;
            Progress -= recipe.CraftSeconds;
            FinishedOwner = jobs[0].Owner ?? "";
            if (FinishedOwner.Length > 0)
            {
                // A friend's craft is theirs to be credited with when they collect (StationCrafting.HandOver).
                if (!friendCrafts.TryGetValue(FinishedOwner, out List<RecipeDefinition> theirs))
                {
                    friendCrafts[FinishedOwner] = theirs = new List<RecipeDefinition>();
                }

                theirs.Add(recipe);
                Object made = recipe.OutputDefinition;
                if (made != null)
                {
                    if (!friendsPieces.TryGetValue(FinishedOwner, out Dictionary<Object, int> pieces))
                    {
                        friendsPieces[FinishedOwner] = pieces = new Dictionary<Object, int>();
                    }

                    pieces[made] = (pieces.TryGetValue(made, out int had) ? had : 0) + recipe.OutputAmount;
                }
            }

            jobs[0].FirstMade();
            if (jobs[0].Count <= 0)
            {
                jobs.RemoveAt(0);
            }

            delivered++;
            finished?.Invoke(recipe);
        }

        if (jobs.Count == 0)
        {
            Progress = 0f;
        }

        return delivered;
    }

    /// <summary>How many of the thing the output slot could still take.</summary>
    public int SlotRoomFor(Object definition)
    {
        if (definition == null)
        {
            return 0;
        }

        if (Output == null || Output == definition)
        {
            return Capacity - OutputAmount;
        }

        foreach ((Object made, int amount) in moreOutput)
        {
            if (made == definition)
            {
                return Capacity - amount;
            }
        }

        return moreOutput.Count < OutputSlots - 1 ? Capacity : 0;
    }

    private bool TryDeliver(RecipeDefinition recipe, ResourceStorage storage)
    {
        int amount = recipe.OutputAmount;
        if (recipe.OutputResource != null)
        {
            int toStorage = storage != null ? Mathf.Min(amount, storage.GetFreeSpace(recipe.OutputResource)) : 0;
            int toSlot = amount - toStorage;
            if (toSlot > SlotRoomFor(recipe.OutputResource))
            {
                return false;
            }

            if (toStorage > 0)
            {
                toSlot += toStorage - storage.Add(recipe.OutputResource, toStorage);
            }

            PutInSlot(recipe.OutputResource, toSlot);
            return true;
        }

        if (amount > SlotRoomFor(recipe.Output))
        {
            return false;
        }

        PutInSlot(recipe.Output, amount);
        string finer = recipe.FineChance > 0f ? Entry(recipe.Output, recipe.FineChance) : null;
        for (int i = 0; finer != null && i < amount; i++)
        {
            FinerWood.Add(finer);
        }

        return true;
    }

    private void PutInSlot(Object definition, int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        if (Output == null || Output == definition)
        {
            Output = definition;
            OutputAmount += amount;
            return;
        }

        for (int i = 0; i < moreOutput.Count; i++)
        {
            if (moreOutput[i].made == definition)
            {
                moreOutput[i] = (definition, moreOutput[i].amount + amount);
                return;
            }
        }

        moreOutput.Add((definition, amount));
    }

    /// <summary>Puts a little more of what was just made into the output slot (a practised hand's extra), if there is
    /// room. Returns whether it went in.</summary>
    public bool AddExtra(Object definition, int amount)
    {
        if (definition == null || amount <= 0 || SlotRoomFor(definition) < amount)
        {
            return false;
        }

        PutInSlot(definition, amount);
        return true;
    }

    /// <summary>Takes up to the given amount out of the output slot. Returns how many were taken. <paramref name="friend"/>: a friend's
    /// collect (co-op, their journey id), which takes their crafts' pieces first; anyone else's takes the Haven's first.</summary>
    public int TakeOutput(int amount, string friend = null)
    {
        Object was = Output;
        int taken = Mathf.Clamp(amount, 0, OutputAmount);
        OutputAmount -= taken;
        if (OutputAmount <= 0)
        {
            OutputAmount = 0;
            Output = null;
            // The next slot's kind moves up.
            if (moreOutput.Count > 0)
            {
                (Output, OutputAmount) = moreOutput[0];
                moreOutput.RemoveAt(0);
            }
        }

        if (taken > 0)
        {
            Blocked = false;
            TrimFinerWood();
            // The collecting friend's own pieces first; then no friend is owed more than is still there (anyone else took the Haven's
            // first, and past them, the friends' pieces).
            int left = taken;
            if (!string.IsNullOrEmpty(friend) && friendsPieces.TryGetValue(friend, out Dictionary<Object, int> mine))
            {
                Owe(mine, was, -left);
            }

            int over = FriendsPiecesOf(was) - Waiting(was);
            foreach (Dictionary<Object, int> theirs in friendsPieces.Values)
            {
                if (over <= 0)
                {
                    break;
                }

                int had = theirs.TryGetValue(was, out int pieces) ? pieces : 0;
                int cut = Mathf.Min(had, over);
                Owe(theirs, was, -cut);
                over -= cut;
            }
        }

        return taken;
    }

    // Changes what a friend is owed of a thing by <paramref name="by"/>, never below none.
    private static void Owe(Dictionary<Object, int> pieces, Object made, int by)
    {
        int now = (pieces.TryGetValue(made, out int had) ? had : 0) + by;
        if (now > 0)
        {
            pieces[made] = now;
        }
        else
        {
            pieces.Remove(made);
        }
    }

    // How many of a thing wait in the output slots (each kind is in one slot only: PutInSlot).
    private int Waiting(Object made)
    {
        if (made == null)
        {
            return 0;
        }

        if (Output == made)
        {
            return OutputAmount;
        }

        foreach ((Object slot, int amount) in moreOutput)
        {
            if (slot == made)
            {
                return amount;
            }
        }

        return 0;
    }

    /// <summary>Puts back saved state. Used by SaveMapper only.</summary>
    public void Restore(IEnumerable<Job> savedJobs, float progress, Object output, int outputAmount, IEnumerable<(Object made, int amount)> more = null)
    {
        moreOutput.Clear();
        friendsPieces.Clear();
        foreach ((Object made, int amount) in more ?? System.Array.Empty<(Object, int)>())
        {
            if (made != null && amount > 0)
            {
                moreOutput.Add((made, amount));
            }
        }

        jobs.Clear();
        foreach (Job job in savedJobs)
        {
            if (job.Recipe != null && job.Count > 0)
            {
                var restored = new Job(job.Recipe, job.Count) { Owner = job.Owner ?? "" };
                // Never more payments than crafts: the extra ones would be given back for crafts that aren't there.
                for (int i = Mathf.Max(0, job.Paid.Count - job.Count); i < job.Paid.Count; i++)
                {
                    restored.Paid.Add(job.Paid[i] ?? new MaterialPool.Payment());
                }

                jobs.Add(restored);
            }
        }

        Progress = jobs.Count > 0 ? Mathf.Max(0f, progress) : 0f;
        Output = outputAmount > 0 ? output : null;
        OutputAmount = Output != null ? outputAmount : 0;
        if (Output == null && moreOutput.Count > 0)
        {
            (Output, OutputAmount) = moreOutput[0];
            moreOutput.RemoveAt(0);
        }

        Blocked = false;
    }
}

/// <summary>
/// Every crafting station's queue in Safe Haven, by station id. Part of SettlementState so it is wiped by New Game,
/// replaced by Load, saved, and ticked by SettlementSystem wherever the player is (stations keep working during raids).
/// </summary>
public sealed class WorkshopState
{
    private readonly Dictionary<string, StationQueue> queues = new Dictionary<string, StationQueue>();

    public IEnumerable<StationQueue> Queues => queues.Values;

    public StationQueue Find(string stationId)
    {
        return stationId != null && queues.TryGetValue(stationId, out StationQueue queue) ? queue : null;
    }

    /// <summary>The station's queue, created on first use. Capacity and queue length follow the station's current values.</summary>
    public StationQueue GetOrCreate(string stationId, CraftingStationType type, int capacity, int maxQueued)
    {
        if (string.IsNullOrEmpty(stationId))
        {
            return null;
        }

        if (queues.TryGetValue(stationId, out StationQueue queue))
        {
            queue.Configure(capacity, maxQueued);
            return queue;
        }

        queue = new StationQueue(stationId, type, capacity, maxQueued);
        queues.Add(stationId, queue);
        return queue;
    }

    /// <summary>Adds a queue read from a save. Used by SaveMapper only.</summary>
    public void Add(StationQueue queue)
    {
        if (queue != null && !string.IsNullOrEmpty(queue.StationId))
        {
            queues[queue.StationId] = queue;
        }
    }

    /// <summary>Forgets a station's queue (it was demolished). Its contents are lost; refund them first.</summary>
    public void Remove(string stationId)
    {
        if (stationId != null)
        {
            queues.Remove(stationId);
        }
    }

    /// <summary>True while the player is away from home (SettlementSystem): no workplace is loaded, so each queue's worker is taken to be at
    /// their station, as the builders are taken to be at their scaffolds; the player is at none of them.</summary>
    [field: NotSaved("whether the player is home, set by SettlementSystem every frame")]
    public bool AwayFromHome { get; set; }

    /// <summary>The station whose worker went along on the raid (its id; SettlementSystem): not worked meanwhile.</summary>
    [field: NotSaved("the raid companion's station, set by SettlementSystem every frame")]
    public string WorkerAbsentAt { get; set; }

    /// <summary>The stations whose workers are out on a party to a held land meanwhile (their ids; SettlementSystem, LandParties): not
    /// worked while the player is away.</summary>
    [field: NotSaved("the parties' stations, set by SettlementSystem while the player is away")]
    public HashSet<string> PartyAbsentAt { get; } = new HashSet<string>();

    /// <summary>
    /// Works every queue for the given seconds, delivering every craft that finishes. Resources go to storage first (may be null).
    /// Calls finished once per delivered craft. Returns how many crafts were delivered.
    /// </summary>
    public int Tick(float seconds, ResourceStorage storage, Action<StationQueue, RecipeDefinition> finished = null)
    {
        int delivered = 0;
        foreach (StationQueue queue in queues.Values)
        {
            queue.Away = AwayFromHome;
            if (AwayFromHome)
            {
                queue.WorkerHere = queue.WorkerSpeed > 0f && queue.StationId != WorkerAbsentAt && !PartyAbsentAt.Contains(queue.StationId);
                queue.WorkerCheer = 0f;
                queue.PlayerHere = false;
            }

            if (queue.IsIdle)
            {
                continue;
            }

            StationQueue current = queue;
            delivered += queue.Tick(seconds, storage, finished != null ? recipe => finished(current, recipe) : (Action<RecipeDefinition>)null);
        }

        return delivered;
    }
}
