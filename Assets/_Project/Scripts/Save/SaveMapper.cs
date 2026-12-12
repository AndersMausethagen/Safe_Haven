using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>What a save file turns back into in memory: the runtime objects GameSession hands to the next scene.</summary>
public sealed class LoadedGame
{
    public PlayerSnapshot Player { get; set; }
    public StashStorage Stash { get; set; }
    public WorldState World { get; set; } = new WorldState();
    public QuestLog Quests { get; set; } = new QuestLog();
    public CharacterProgress Progress { get; set; } = new CharacterProgress();
    public SettlementState Settlement { get; set; } = new SettlementState();
    /// <summary>The playtest run the save belongs to; null for older saves, which then start a new run.</summary>
    public PlaytestRun Playtest { get; set; }
    /// <summary>How the player looks and their name.</summary>
    public CharacterAppearance Appearance { get; set; }
    public string Scene { get; set; }
    public PlayerPose? Pose { get; set; }
    /// <summary>Ids in the file that no longer match any content; their entries were skipped.</summary>
    public List<string> MissingContent { get; } = new List<string>();
}

/// <summary>
/// Translates between the game's in-memory state (PlayerSnapshot, StashStorage, references to definitions) and the save
/// file format (SaveData: ids and numbers only). It is the only place that knows both sides, so the runtime systems never
/// see the disk format and the disk format never holds runtime objects. Pure and free of file access, so it is testable.
/// </summary>
public static class SaveMapper
{
    /// <summary>The format version written by this build. Raise it when existing fields change meaning.</summary>
    public const int CurrentVersion = 1;

    public static SaveData ToSaveData(PlayerSnapshot player, StashStorage stash, string scene, PlayerPose? pose, DateTime savedAtUtc,
        WorldState world = null, QuestLog quests = null, SettlementState settlement = null, PlaytestRun playtest = null,
        CharacterProgress progress = null)
    {
        var data = new SaveData
        {
            version = CurrentVersion,
            savedAtUtc = savedAtUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
            scene = scene,
            hasPlayerPose = pose.HasValue,
        };

        if (pose.HasValue)
        {
            data.playerPosition = pose.Value.Position;
            data.playerYaw = pose.Value.Yaw;
        }

        if (player != null)
        {
            WritePlayer(player, data.player);
            data.player.meals = WriteMeals(player.Boons);
        }

        if (stash != null)
        {
            for (int i = 0; i < stash.Items.SlotCount; i++)
            {
                ItemStack stack = stash.Items.GetSlot(i);
                if (!stack.IsEmpty)
                {
                    data.stash.items.Add(ToSlot(i, stack));
                }
            }

            WriteAmounts(stash.Resources.StoredAmounts, data.stash.resources);
        }

        WriteWorld(world, data.world);
        WriteQuests(quests, data.quests);
        if (quests != null)
        {
            data.happenedEvents.AddRange(quests.HappenedEventIds);
        }
        WriteSettlement(settlement, data.settlement);
        WriteProgress(progress, data.progress);
        if (playtest != null)
        {
            data.playtest = new PlaytestSaveData { runId = playtest.Id, playedSeconds = playtest.PlayedSeconds, sessions = playtest.Sessions };
        }

        return data;
    }

    /// <summary>Every occupied slot of a container, for what saves its own contents (a cart's cargo).</summary>
    public static List<SlotSaveData> ToSlots(ItemContainer container)
    {
        var slots = new List<SlotSaveData>();
        for (int i = 0; i < container.SlotCount; i++)
        {
            ItemStack stack = container.GetSlot(i);
            if (!stack.IsEmpty)
            {
                slots.Add(ToSlot(i, stack));
            }
        }

        return slots;
    }

    /// <summary>A stack as save data, in no slot (-1): everything about the piece, as a save keeps it.</summary>
    public static SlotSaveData SlotOf(ItemStack stack) => ToSlot(-1, stack);

    /// <summary>Writes what a payment took from where into <paramref name="into"/> (a hand craft's entry, a station craft's), so a refund
    /// after a load puts each thing back where it came from.</summary>
    public static T WritePayment<T>(MaterialPool.Payment paid, T into) where T : PaymentSaveData
    {
        if (paid == null || into == null)
        {
            return into;
        }

        foreach (ResourceAmount amount in paid.Carried) into.carried.Add(new AmountSaveData { id = amount.Resource.Id, amount = amount.Amount });
        foreach (ResourceAmount amount in paid.Stored) into.stored.Add(new AmountSaveData { id = amount.Resource.Id, amount = amount.Amount });
        foreach (ItemAmount amount in paid.FromBag) into.fromBag.Add(new AmountSaveData { id = amount.Item.Id, amount = amount.Amount });
        foreach (ItemAmount amount in paid.FromStore) into.fromStore.Add(new AmountSaveData { id = amount.Item.Id, amount = amount.Amount });
        return into;
    }

    /// <summary>Reads a payment written by <see cref="WritePayment"/>; what is no longer in the game is left out.</summary>
    public static MaterialPool.Payment ReadPayment(PaymentSaveData saved, IContentLookup content)
    {
        var paid = new MaterialPool.Payment();
        if (saved == null || content == null)
        {
            return paid;
        }

        foreach (AmountSaveData amount in saved.carried ?? new List<AmountSaveData>())
        {
            if (content.FindResource(amount.id) is ResourceDefinition resource && amount.amount > 0) paid.Carried.Add(new ResourceAmount(resource, amount.amount));
        }

        foreach (AmountSaveData amount in saved.stored ?? new List<AmountSaveData>())
        {
            if (content.FindResource(amount.id) is ResourceDefinition resource && amount.amount > 0) paid.Stored.Add(new ResourceAmount(resource, amount.amount));
        }

        foreach (AmountSaveData amount in saved.fromBag ?? new List<AmountSaveData>())
        {
            if (content.FindItem(amount.id) is ItemDefinition item && amount.amount > 0) paid.FromBag.Add(new ItemAmount(item, amount.amount));
        }

        foreach (AmountSaveData amount in saved.fromStore ?? new List<AmountSaveData>())
        {
            if (content.FindItem(amount.id) is ItemDefinition item && amount.amount > 0) paid.FromStore.Add(new ItemAmount(item, amount.amount));
        }

        return paid;
    }

    private static List<string> Pairs(IReadOnlyDictionary<string, int> values)
    {
        var saved = new List<string>();
        foreach (KeyValuePair<string, int> pair in values)
        {
            saved.Add(pair.Key + "|" + pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return saved;
    }

    private static IEnumerable<(string, int)> FromPairs(List<string> saved)
    {
        foreach (string entry in saved ?? new List<string>())
        {
            int bar = entry != null ? entry.LastIndexOf('|') : -1;
            if (bar > 0 && int.TryParse(entry.Substring(bar + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int value))
            {
                yield return (entry.Substring(0, bar), value);
            }
        }
    }

    // A piece of kit to save, or none for an empty hand (an empty stack has no item to write).
    private static SlotSaveData KitSlot(ItemStack stack) => stack.IsEmpty ? null : SlotOf(stack);

    // A piece of kit as saved, or empty (none given, an older save, or content gone).
    private static ItemStack KitFrom(SlotSaveData slot, IContentLookup content, List<string> missing) =>
        slot != null && !string.IsNullOrEmpty(slot.item) && TryReadStack(slot, content, missing, out ItemStack stack) ? stack : ItemStack.Empty;

    private static TalentSaveData TalentsOf(TalentSheet sheet)
    {
        var saved = new TalentSaveData { picksOwed = sheet.PicksOwed };
        foreach (KeyValuePair<string, float> pair in sheet.Experience)
        {
            saved.experience.Add(pair.Key + "|" + pair.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }

        foreach (KeyValuePair<string, int> pair in sheet.Passions)
        {
            saved.passions.Add(pair.Key + "|" + pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return saved;
    }

    // Null for a save from before talents (none saved), so the written start stands.
    private static TalentSheet TalentsFrom(TalentSaveData saved)
    {
        if (saved == null || saved.experience == null || saved.experience.Count == 0)
        {
            return null;
        }

        var sheet = new TalentSheet();
        foreach (string entry in saved.experience)
        {
            int bar = entry != null ? entry.LastIndexOf('|') : -1;
            if (bar > 0 && float.TryParse(entry.Substring(bar + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float amount))
            {
                sheet.SetExperience(entry.Substring(0, bar), amount);
            }
        }

        foreach (string entry in saved.passions ?? new List<string>())
        {
            int bar = entry != null ? entry.LastIndexOf('|') : -1;
            if (bar > 0 && int.TryParse(entry.Substring(bar + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int passion)
                && System.Enum.IsDefined(typeof(Passion), passion))
            {
                sheet.SetPassion(entry.Substring(0, bar), (Passion)passion);
            }
        }

        sheet.SetPicksOwed(saved.picksOwed);
        return sheet;
    }

    private static SlotSaveData ToSlot(int index, ItemStack stack)
    {
        return new SlotSaveData
        {
            slot = index,
            item = stack.Item.Id,
            count = stack.Count,
            wear = 1f - stack.Durability,
            empower = stack.Empower,
            enchantment = stack.Enchantment != null ? stack.Enchantment.Id : "",
            quality = (int)stack.Quality,
            maker = stack.Maker,
            size = stack.Size,
        };
    }

    /// <summary>The settlement as save data (co-op sends it to visiting friends).</summary>
    public static SettlementSaveData ToData(SettlementState settlement)
    {
        var data = new SettlementSaveData();
        WriteSettlement(settlement, data);
        return data;
    }

    /// <summary>A settlement read from save data, on its own (co-op: a friend's settlement to take on).</summary>
    public static SettlementState SettlementFrom(SettlementSaveData data, IContentLookup content) => ReadSettlement(data, content, new List<string>());

    private static void WriteSettlement(SettlementState settlement, SettlementSaveData into)
    {
        if (settlement == null)
        {
            return;
        }

        into.portalRepaired = settlement.PortalRepaired;
        into.wardLevel = settlement.WardLevel;
        into.havenRank = settlement.HavenRank;
        into.successfulExtractions = settlement.SuccessfulExtractions;
        into.daysPassed = settlement.DaysPassed;
        into.history = new List<HavenDay>(settlement.History);
        into.chronicle = new List<HavenMoment>(settlement.Chronicle);
        into.homeLog = new List<HavenLog.Entry>(settlement.HomeLog);
        into.homeLogKept = true;
        into.blight = settlement.Blight;
        into.territory = WriteTerritory(settlement.Territory);
        into.spiritGifts = new List<string>(settlement.SpiritGifts);
        into.huldraRespect = settlement.HuldraRespect;
        into.huldraAwayUntil = settlement.HuldraAwayUntil;
        into.offeringDay = settlement.OfferingDay;
        into.requests = new List<string>(settlement.Requests);
        into.requestAskers = settlement.RequestAskerPairs();
        into.requestsAnswered = settlement.RequestsAnswered;
        into.requestsAskedAt = settlement.RequestsAskedAt;
        into.orderRenown = settlement.OrderRenown;
        into.breach = (int)settlement.Breach;
        into.breachesWon = settlement.BreachesWon;
        into.nextBreachAt = settlement.NextBreachAt;
        into.breachPendingSince = settlement.BreachPendingSince;
        into.wardStrain = settlement.WardStrain;
        if (settlement.Plunder != null)
        {
            into.plunderLeader = settlement.Plunder.Leader;
            foreach (ItemAmount taken in settlement.Plunder.Items)
            {
                into.plunder.Add(new AmountSaveData { id = taken.Item.Id, amount = taken.Amount });
            }
        }
        into.breachWeakening = settlement.BreachWeakening;
        into.purificationQueued = settlement.PurificationQueued;
        into.purificationProgress = settlement.PurificationProgress;
        into.purificationBonus = settlement.PurificationBonus;
        into.purificationYield = settlement.PurificationYield;
        into.purifiedRemainder = settlement.PurifiedRemainder;
        into.portalLevel = settlement.PortalLevel;
        foreach (KeyValuePair<string, int> bought in settlement.TradeBought)
        {
            into.tradeBought.Add(new TradeSaveData { offer = bought.Key, count = bought.Value });
        }

        WriteTraders(settlement.Trade, into);

        foreach (ResidentRecord record in settlement.Residents)
        {
            into.residents.Add(new ResidentSaveData { id = record.Resident.Id, workPaused = record.PausedByPlayer, job = record.Job != null ? record.Job.Id : "", raidsAlong = record.RaidsAlong, killsAlong = record.KillsAlong, timesHelpedUp = record.TimesHelpedUp, memory = (int)record.Memory, remembers = ToSaved(record.Remembers), forgotten = ToSaved(record.Forgotten), stranger = record.IsStranger, comingBack = (int)record.ComingBack, allCameBack = record.AllCameBack, workDone = record.WorkDone, taughtSinceRaid = record.TaughtSinceRaid, home = record.Home ?? "", homeChosen = record.HomeChosen ?? "", workplace = record.Workplace ?? "", workplaceChosen = record.WorkplaceChosen ?? "", workQueue = record.WorkQueue ?? "", haulDone = record.HaulDone, workGear = record.WorkGear != null ? record.WorkGear.Id : "", wishMet = record.WishMet, meal = (int)record.Meal, bruised = record.Bruised , talents = TalentsOf(record.Talents), marks = new List<string>(record.Marks), deeds = Pairs(record.Deeds), feelings = Pairs(record.Feelings), bond = record.Bond, inspiration = (int)record.Inspiration, inspiredOn = record.InspiredOn, kitWeapon = KitSlot(record.KitWeapon), kitBody = KitSlot(record.KitBody), orders = new List<string>(record.Orders) });
        }

        foreach (KeyValuePair<string, List<string>> house in settlement.HouseComforts)
        {
            foreach (string comfort in house.Value)
            {
                into.houseComforts.Add(house.Key + "|" + comfort);
            }
        }

        into.footpaths = settlement.Footpaths ?? "";
        into.builderSeconds = settlement.BuilderSeconds;
        into.defeatedBosses.AddRange(settlement.DefeatedBosses);
        into.spareModules.AddRange(settlement.SpareModules);
        into.lastBossBeaten = settlement.LastBossBeaten;
        into.lastBossBeatenAt = settlement.LastBossBeatenAt;
        into.heldQuestsHomecoming = settlement.HeldQuestsHomecoming;
        into.heldQuestsStarted = settlement.HeldQuestsStarted;
        foreach (FallenRecord record in settlement.Fallen)
        {
            into.fallen.Add(new FallenSaveData { id = record.Resident.Id, where = record.Where, atExtraction = record.AtExtraction, raidsAlong = record.RaidsAlong, forgotten = ToSaved(record.Forgotten), home = record.Home, talents = TalentsOf(record.Talents), kitWeapon = KitSlot(record.KitWeapon), kitBody = KitSlot(record.KitBody), marks = new List<string>(record.Marks), deeds = Pairs(record.Deeds) });
        }

        foreach (LostBeast beast in settlement.LostBeasts)
        {
            into.lostBeasts.Add(beast.Copy());
        }

        into.hound = settlement.Hound.Copy();

        foreach (KeyValuePair<string, float> pair in settlement.Standings.Values)
        {
            into.standings.Add(pair.Key + "|" + pair.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }

        foreach (JobDefinition job in settlement.VacantJobs)
        {
            into.vacantJobs.Add(job.Id);
        }

        foreach (UnityEngine.Vector3 post in settlement.Posts)
        {
            into.posts.Add(new PostSaveData { x = post.x, y = post.y, z = post.z });
        }

        foreach (ItemAmount held in settlement.AtThePortal)
        {
            if (held.Item != null && held.Amount > 0)
            {
                into.atThePortal.Add(new AmountSaveData { id = held.Item.Id, amount = held.Amount });
            }
        }

        foreach (ItemStack piece in settlement.PiecesAtThePortal)
        {
            if (!piece.IsEmpty)
            {
                into.piecesAtThePortal.Add(SlotOf(piece));
            }
        }

        foreach (PlantingOrders.Order planting in settlement.Plantings)
        {
            if (planting != null && planting.Sapling != null)
            {
                into.plantings.Add(new PlantingSaveData { x = planting.Spot.x, y = planting.Spot.y, z = planting.Spot.z, item = planting.Sapling.Id });
            }
        }

        into.wishesSeeded = settlement.WishesSeeded;
        foreach (KeyValuePair<LandPartyKind, string> party in settlement.Parties)
        {
            into.parties.Add(new PartySaveData { kind = (int)party.Key, region = party.Value });
        }

        foreach (KeyValuePair<string, string> outpost in settlement.Outposts)
        {
            into.outposts.Add(new OutpostSaveData { region = outpost.Key, keeper = outpost.Value });
        }

        into.ringHeld = settlement.RingHeld;
        into.wallsBraced = settlement.WallsBraced;
        into.wallsMortared = settlement.WallsMortared;
        if (settlement.Foray != null)
        {
            ForayRecord foray = settlement.Foray;
            into.foray = new ForaySaveData { destination = foray.Destination, members = new List<string>(foray.Members), secondsLeft = foray.SecondsLeft,
                seconds = foray.Seconds, chance = foray.Chance, haulScale = foray.HaulScale };
        }

        foreach (RingOrder ring in settlement.Rings)
        {
            into.rings.Add(new RingSaveData { x = ring.Centre.x, y = ring.Centre.y, z = ring.Centre.z, radius = ring.Radius,
                pendingFells = ring.PendingFells, standingSeen = ring.StandingSeen, kind = (int)ring.Kind, priority = (int)ring.Priority,
                halfWidth = ring.HalfWidth, halfDepth = ring.HalfDepth, yaw = ring.Yaw });
        }

        foreach (KeyValuePair<string, WorkPriority> scaffold in settlement.ScaffoldPriorities)
        {
            into.scaffoldPriorities.Add(scaffold.Key + "|" + (int)scaffold.Value);
        }

        foreach (KeyValuePair<string, bool> rule in settlement.RuleChoices)
        {
            into.ruleChoices.Add(rule.Key + "|" + (rule.Value ? "1" : "0"));
        }

        into.customs.AddRange(settlement.Customs);
        into.oaths.AddRange(settlement.Oaths);
        foreach (KeyValuePair<string, int> tiding in settlement.TidingDays)
        {
            into.tidingDays.Add(tiding.Key + "|" + tiding.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        into.tidingWaiting = settlement.TidingWaiting;
        into.tidingWaitingSince = settlement.TidingWaitingSince;
        into.lastTidingDay = settlement.LastTidingDay;
        into.tidingRumours = settlement.TidingRumours;
        into.tidingWork = settlement.TidingWork;
        into.tidingWorkUntil = settlement.TidingWorkUntil;
        foreach (ItemAmount taken in settlement.TakenByNight)
        {
            into.takenByNight.Add(new AmountSaveData { id = taken.Item.Id, amount = taken.Amount });
        }

        System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
        foreach (KeyValuePair<string, int> answer in settlement.TidingAnswers)
        {
            into.tidingAnswers.Add(answer.Key + "|" + answer.Value.ToString(invariant));
        }

        foreach ((string id, UnityEngine.Vector3 at, int day) pin in settlement.TidingPins)
        {
            into.tidingPins.Add(string.Format(invariant, "{0}|{1:R}|{2:R}|{3}", pin.id, pin.at.x, pin.at.z, pin.day));
        }

        foreach (StationQueue queue in settlement.Workshops.Queues)
        {
            // One with nothing in it is left out; one whose worker has fetched for an order isn't (that would be lost), nor one the keeper
            // has set rules for.
            if (queue.IsIdle && queue.Output == null && queue.Supplies.Count == 0 && queue.Water <= 0f && queue.Rules.IsPlain)
            {
                continue;
            }

            var station = new StationSaveData
            {
                id = queue.StationId,
                type = (int)queue.Type,
                capacity = queue.Capacity,
                maxQueued = queue.MaxQueued,
                progress = queue.Progress,
                output = queue.Output is IStackDefinition made ? made.Id : "",
                outputIsResource = queue.Output is ResourceDefinition,
                outputAmount = queue.OutputAmount,
                workerCrafts = queue.WorkerCrafts,
                water = queue.Water,
                lifts = new List<string>(queue.Lifts),
                finerWood = new List<string>(queue.FinerWood),
                priority = (int)queue.Rules.Priority,
                rules = queue.Rules.Pack(),
            };
            foreach ((UnityEngine.Object waiting, int amount) in queue.MoreOutput)
            {
                station.moreOutput.Add(new StationOutputSaveData { id = waiting is IStackDefinition kind ? kind.Id : "", isResource = waiting is ResourceDefinition, amount = amount });
            }

            foreach (StationQueue.Job job in queue.Jobs)
            {
                var saved = new StationJobSaveData { recipe = job.Recipe.Id, count = job.Count, owner = job.Owner ?? "" };
                foreach (MaterialPool.Payment paid in job.Paid)
                {
                    saved.paid.Add(WritePayment(paid, new PaymentSaveData()));
                }

                station.jobs.Add(saved);
            }

            foreach (var supply in queue.Supplies)
            {
                station.supplies.Add(new StationOutputSaveData { id = supply.Key.Id, isResource = false, amount = supply.Value });
            }

            into.stations.Add(station);
        }
    }

    private static SettlementState ReadSettlement(SettlementSaveData saved, IContentLookup content, List<string> missing)
    {
        var settlement = new SettlementState();
        if (saved == null)
        {
            return settlement;
        }

        settlement.Restore(saved.portalRepaired, saved.wardLevel, saved.successfulExtractions, (BreachStatus)saved.breach,
            saved.purificationQueued, saved.purificationProgress, saved.purificationBonus);
        settlement.SetPurificationYield(saved.purificationYield);
        settlement.RestorePurifiedRemainder(saved.purifiedRemainder);
        settlement.RestorePortal(saved.portalLevel);
        settlement.RestoreDays(saved.daysPassed);
        settlement.RestoreHistory(saved.history);
        settlement.RestoreChronicle(saved.chronicle);
        settlement.RestoreHomeLog(saved.homeLog);
        if (!saved.homeLogKept)
        {
            // An older save kept no home log: it begins from the milestones it did keep.
            HavenLog.BeginFromChronicle(settlement);
        }

        settlement.RestoreBlight(saved.blight);
        ReadTerritory(saved.territory, settlement.Territory);
        settlement.RestoreSpirits(saved.spiritGifts, saved.huldraRespect, saved.huldraAwayUntil);
        settlement.RestoreOffering(saved.offeringDay);
        settlement.RestoreRequests(saved.requests, saved.requestsAnswered, saved.orderRenown, saved.requestsAskedAt);
        settlement.RestoreRequestAskers(saved.requestAskers);
        if (saved.tradeBought != null)
        {
            foreach (TradeSaveData bought in saved.tradeBought)
            {
                settlement.RestoreBought(bought.offer, bought.count);
            }
        }

        ReadTraders(saved, settlement.Trade);

        // Older saves never planned a second breach: it comes the usual distance from where the game stands.
        int nextBreachAt = saved.nextBreachAt > 0 || (BreachStatus)saved.breach != BreachStatus.Won
            ? saved.nextBreachAt : saved.successfulExtractions + WardBreachSettings.Current.RaidsBetween;
        settlement.RestoreBreaches(saved.breachesWon, nextBreachAt, saved.breachPendingSince, saved.wardStrain, saved.breachWeakening);
        if (saved.plunder != null && saved.plunder.Count > 0 && content != null)
        {
            var plunder = new PlunderRecord { Leader = saved.plunderLeader };
            foreach (AmountSaveData taken in saved.plunder)
            {
                ItemDefinition item = content.FindItem(taken.id);
                if (item != null && taken.amount > 0)
                {
                    plunder.Items.Add(new ItemAmount(item, taken.amount));
                }
            }

            settlement.SetPlunder(plunder);
        }
        settlement.ReachHavenRank(saved.havenRank);
        foreach (ResidentSaveData entry in saved.residents)
        {
            ResidentDefinition resident = Resolve(content.FindResident(entry?.id), "resident", entry?.id, missing);
            if (resident != null)
            {
                JobDefinition job = string.IsNullOrEmpty(entry.job) ? null : Resolve(content.FindJob(entry.job), "job", entry.job, missing);
                settlement.AddResident(resident, job);
                ResidentRecord restored = settlement.Find(resident);
                restored.WorkPaused = entry.workPaused;
                restored.RaidsAlong = entry.raidsAlong;
                restored.KillsAlong = entry.killsAlong;
                restored.TimesHelpedUp = entry.timesHelpedUp;
                restored.Memory = (CompanionMemory)entry.memory;
                restored.Remembers.AddRange(FromSaved(entry.remembers));
                restored.Forgotten.AddRange(FromSaved(entry.forgotten));
                restored.IsStranger = entry.stranger;
                restored.ComingBack = (CompanionMemory)entry.comingBack;
                restored.AllCameBack = entry.allCameBack;
                restored.WorkDone = entry.workDone;
                restored.TaughtSinceRaid = entry.taughtSinceRaid;
                restored.Home = entry.home ?? "";
                restored.HomeChosen = entry.homeChosen ?? "";
                restored.Workplace = entry.workplace ?? "";
                restored.WorkplaceChosen = entry.workplaceChosen ?? "";
                restored.WorkQueue = entry.workQueue ?? "";
                restored.HaulDone = Math.Max(0f, entry.haulDone);
                restored.SetOrders(entry.orders);
                restored.WishMet = entry.wishMet;
                restored.Bruised = entry.bruised;
                restored.Meal = System.Enum.IsDefined(typeof(ResidentMeal), entry.meal) ? (ResidentMeal)entry.meal : ResidentMeal.Fed;
                restored.WorkGear = string.IsNullOrEmpty(entry.workGear) ? null : Resolve(content.FindItem(entry.workGear), "item", entry.workGear, missing);
                // Talents as saved; a save from before them keeps the written start, with the old rank's level in the job (once).
                TalentSheet talents = TalentsFrom(entry.talents);
                if (talents != null)
                {
                    restored.Talents.CopyFrom(talents);
                    ResidentTalents.Seed(restored.Talents, resident);
                }
                else
                {
                    ResidentTalents.FromOldRank(restored, entry.workDone);
                }

                foreach (string mark in entry.marks ?? new List<string>())
                {
                    restored.AddMark(mark);
                }

                foreach ((string key, int value) in FromPairs(entry.deeds))
                {
                    restored.AddDeed(key, value);
                }

                foreach ((string key, int value) in FromPairs(entry.feelings))
                {
                    restored.Feel(key, value);
                }

                restored.Inspiration = System.Enum.IsDefined(typeof(Inspiration), entry.inspiration) ? (Inspiration)entry.inspiration : Inspiration.None;
                restored.InspiredOn = entry.inspiredOn;
                restored.Bond = entry.bond >= 0f ? entry.bond : entry.raidsAlong;
                // Ranks already held owe their picks (after the deeds above, which say which were paid).
                PeopleBond.OweReachedRanks(restored);
                // But not their lines: a Rose In Rank memory waiting from before rank lines (2026-12-10) becomes the held rank's line, owed;
                // any other rank reached with no line deed (held, or its pick owed) was reached before rank lines, and counts as said.
                PeopleBond.SettleRankLinesOnLoad(restored);
                restored.KitWeapon = KitFrom(entry.kitWeapon, content, missing);
                restored.KitBody = KitFrom(entry.kitBody, content, missing);
            }
        }

        foreach (string entry in saved.houseComforts ?? new List<string>())
        {
            int bar = entry.IndexOf('|');
            if (bar > 0)
            {
                settlement.RestoreComfort(entry.Substring(0, bar), entry.Substring(bar + 1));
            }
        }

        settlement.Footpaths = saved.footpaths ?? "";
        settlement.RestoreBuilderSeconds(saved.builderSeconds);
        foreach (string boss in saved.defeatedBosses ?? new List<string>())
        {
            settlement.MarkBossDefeated(boss);
        }

        foreach (string spare in saved.spareModules ?? new List<string>())
        {
            settlement.AddSpareModule(spare);
        }

        settlement.RestoreLastBoss(saved.lastBossBeaten, saved.lastBossBeatenAt);
        settlement.RestoreHeldQuests(saved.heldQuestsHomecoming, saved.heldQuestsStarted);
        foreach (FallenSaveData entry in saved.fallen ?? new List<FallenSaveData>())
        {
            FallenRecord lost = settlement.RestoreFallen(Resolve(content.FindResident(entry?.id), "resident", entry?.id, missing), entry?.where, entry != null ? entry.atExtraction : 0, entry != null ? entry.raidsAlong : 0, FromSaved(entry?.forgotten), entry?.home, TalentsFrom(entry?.talents));
            if (lost != null && entry != null)
            {
                lost.KitWeapon = KitFrom(entry.kitWeapon, content, missing);
                lost.KitBody = KitFrom(entry.kitBody, content, missing);
                lost.Marks = new List<string>(entry.marks ?? new List<string>());
                foreach ((string key, int value) in FromPairs(entry.deeds))
                {
                    lost.Deeds[key] = value;
                }

                // A rank they reached before rank lines (its pick owed, no line deed) counts as said: found again, they don't say it twice.
                PeopleBond.CountReachedRankLinesSaid(lost);
            }
        }

        settlement.RestoreLostBeasts(saved.lostBeasts ?? new List<LostBeast>());
        settlement.RestoreHound(saved.hound);
        // Standings as saved; a save from before them keeps the written friends and frictions every newcomer was given.
        if (saved.standings != null && saved.standings.Count > 0)
        {
            settlement.Standings.Clear();
            foreach (string entry in saved.standings)
            {
                int bar = entry != null ? entry.LastIndexOf('|') : -1;
                if (bar > 0 && float.TryParse(entry.Substring(bar + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value))
                {
                    settlement.Standings.Restore(entry.Substring(0, bar), value);
                }
            }
        }

        foreach (string job in saved.vacantJobs ?? new List<string>())
        {
            settlement.RestoreVacantJob(Resolve(content.FindJob(job), "job", job, missing));
        }

        if (saved.wishesSeeded)
        {
            settlement.SeedWishes();
        }

        foreach (OutpostSaveData outpost in saved.outposts ?? new List<OutpostSaveData>())
        {
            if (outpost != null && !string.IsNullOrEmpty(outpost.region) && !string.IsNullOrEmpty(outpost.keeper))
            {
                settlement.SetOutpost(outpost.region, outpost.keeper);
            }
        }

        settlement.RestoreRing(saved.ringHeld);
        settlement.RestoreWallsBraced(saved.wallsBraced);
        settlement.RestoreWallsMortared(saved.wallsMortared);
        // After the residents (above): who is on it is marked away.
        if (saved.foray != null && !string.IsNullOrEmpty(saved.foray.destination) && saved.foray.members != null && saved.foray.members.Count > 0)
        {
            ForaySaveData foray = saved.foray;
            settlement.SetForay(new ForayRecord(foray.destination, foray.members, foray.secondsLeft, foray.seconds, foray.chance, foray.haulScale));
        }
        foreach (PartySaveData party in saved.parties ?? new List<PartySaveData>())
        {
            if (party != null && !string.IsNullOrEmpty(party.region) && System.Enum.IsDefined(typeof(LandPartyKind), party.kind))
            {
                settlement.SetParty((LandPartyKind)party.kind, party.region);
            }
        }

        foreach (PostSaveData post in saved.posts ?? new List<PostSaveData>())
        {
            if (post != null)
            {
                settlement.AddPost(new UnityEngine.Vector3(post.x, post.y, post.z));
            }
        }

        foreach (AmountSaveData held in saved.atThePortal ?? new List<AmountSaveData>())
        {
            if (held != null && content.FindItem(held.id) is ItemDefinition item)
            {
                settlement.HoldAtThePortal(item, held.amount);
            }
        }

        // Whole, as they were held: a piece whose item is gone from the game is listed missing, as a stash's is.
        foreach (SlotSaveData piece in saved.piecesAtThePortal ?? new List<SlotSaveData>())
        {
            if (piece != null && TryReadStack(piece, content, missing, out ItemStack stack))
            {
                settlement.HoldPieceAtThePortal(stack);
            }
        }

        foreach (PlantingSaveData planting in saved.plantings ?? new List<PlantingSaveData>())
        {
            if (planting != null && content.FindItem(planting.item) is ItemDefinition sapling && sapling.IsSapling)
            {
                settlement.AddPlanting(new PlantingOrders.Order { Spot = new UnityEngine.Vector3(planting.x, planting.y, planting.z), Sapling = sapling });
            }
        }

        foreach (RingSaveData ring in saved.rings ?? new List<RingSaveData>())
        {
            if (ring != null)
            {
                var centre = new UnityEngine.Vector3(ring.x, ring.y, ring.z);
                RingKind kind = ring.kind == (int)RingKind.Quarry ? RingKind.Quarry : RingKind.Fell;
                // A box drawn by dragging keeps its sides and turn; older saves (and round rings) have none.
                RingOrder restored = ring.halfWidth > 0f && ring.halfDepth > 0f
                    ? RingOrder.Box(centre, ring.halfWidth, ring.halfDepth, ring.yaw, kind)
                    : new RingOrder(centre, ring.radius, kind);
                restored.PendingFells = ring.pendingFells;
                restored.StandingSeen = ring.standingSeen;
                restored.Priority = WorkRules.Read(ring.priority);
                settlement.AddRing(restored);
            }
        }

        foreach (string entry in saved.scaffoldPriorities ?? new List<string>())
        {
            int bar = entry != null ? entry.LastIndexOf('|') : -1;
            if (bar > 0 && int.TryParse(entry.Substring(bar + 1), out int level))
            {
                settlement.SetScaffoldPriority(entry.Substring(0, bar), WorkRules.Read(level));
            }
        }

        // The keeper's standing rules (KeeperRules): only those the keeper set; the rest stand at their data's default.
        foreach (string entry in saved.ruleChoices ?? new List<string>())
        {
            int bar = entry != null ? entry.LastIndexOf('|') : -1;
            if (bar > 0)
            {
                settlement.SetRuleChoice(entry.Substring(0, bar), entry.Substring(bar + 1) == "1");
            }
        }

        foreach (string custom in saved.customs ?? new List<string>())
        {
            settlement.AddCustom(custom);
        }

        foreach (string oath in saved.oaths ?? new List<string>())
        {
            settlement.AddOath(oath);
        }

        var tidingDays = new List<KeyValuePair<string, int>>();
        foreach (string entry in saved.tidingDays ?? new List<string>())
        {
            int bar = entry != null ? entry.LastIndexOf('|') : -1;
            if (bar > 0 && int.TryParse(entry.Substring(bar + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int day))
            {
                tidingDays.Add(new KeyValuePair<string, int>(entry.Substring(0, bar), day));
            }
        }

        var takenByNight = new List<ItemAmount>();
        foreach (AmountSaveData amount in saved.takenByNight ?? new List<AmountSaveData>())
        {
            if (amount != null && content.FindItem(amount.id) is ItemDefinition item && amount.amount > 0)
            {
                takenByNight.Add(new ItemAmount(item, amount.amount));
            }
        }

        settlement.RestoreTidings(tidingDays, saved.tidingWaiting, saved.tidingWaitingSince, saved.lastTidingDay, saved.tidingRumours, saved.tidingWork,
            saved.tidingWorkUntil, takenByNight);
        System.Globalization.CultureInfo culture = System.Globalization.CultureInfo.InvariantCulture;
        var tidingAnswers = new List<KeyValuePair<string, int>>();
        foreach (string entry in saved.tidingAnswers ?? new List<string>())
        {
            int bar = entry != null ? entry.LastIndexOf('|') : -1;
            if (bar > 0 && int.TryParse(entry.Substring(bar + 1), System.Globalization.NumberStyles.Integer, culture, out int answer))
            {
                tidingAnswers.Add(new KeyValuePair<string, int>(entry.Substring(0, bar), answer));
            }
        }

        var tidingPins = new List<(string, UnityEngine.Vector3, int)>();
        foreach (string entry in saved.tidingPins ?? new List<string>())
        {
            string[] parts = entry != null ? entry.Split('|') : new string[0];
            if (parts.Length == 4 && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, culture, out float x)
                && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, culture, out float z)
                && int.TryParse(parts[3], System.Globalization.NumberStyles.Integer, culture, out int day))
            {
                tidingPins.Add((parts[0], new UnityEngine.Vector3(x, 0f, z), day));
            }
        }

        settlement.RestoreTidingMarks(tidingAnswers, tidingPins);

        ReadStations(saved.stations, settlement.Workshops, content, missing);
        return settlement;
    }

    private static void ReadStations(List<StationSaveData> saved, WorkshopState into, IContentLookup content, List<string> missing)
    {
        if (saved == null)
        {
            return;
        }

        foreach (StationSaveData entry in saved)
        {
            if (entry == null || string.IsNullOrEmpty(entry.id))
            {
                continue;
            }

            var jobs = new List<StationQueue.Job>();
            foreach (StationJobSaveData job in entry.jobs ?? new List<StationJobSaveData>())
            {
                RecipeDefinition recipe = Resolve(content.FindRecipe(job?.recipe), "recipe", job?.recipe, missing);
                if (recipe != null)
                {
                    var read = new StationQueue.Job(recipe, job.count) { Owner = job.owner ?? "" };
                    foreach (PaymentSaveData paid in job.paid ?? new List<PaymentSaveData>())
                    {
                        read.Paid.Add(ReadPayment(paid, content));
                    }

                    jobs.Add(read);
                }
            }

            UnityEngine.Object output = null;
            if (!string.IsNullOrEmpty(entry.output))
            {
                // Older saves stored material outputs as resources; their ids now name items.
                UnityEngine.Object resource = entry.outputIsResource ? content.FindResource(entry.output) : null;
                output = resource != null
                    ? resource
                    : Resolve(content.FindItem(entry.output), entry.outputIsResource ? "resource" : "item", entry.output, missing);
            }

            var more = new List<(UnityEngine.Object, int)>();
            foreach (StationOutputSaveData slot in entry.moreOutput ?? new List<StationOutputSaveData>())
            {
                // A resource that became an item (Life Orbs, Portal Sparks: 2026-11-28) keeps its id.
                UnityEngine.Object made = slot == null || string.IsNullOrEmpty(slot.id) ? null
                    : slot.isResource && content.FindResource(slot.id) is ResourceDefinition resource ? resource : content.FindItem(slot.id);
                if (made != null)
                {
                    more.Add((made, slot.amount));
                }
            }

            var queue = new StationQueue(entry.id, (CraftingStationType)entry.type, entry.capacity, entry.maxQueued);
            queue.OutputSlots = 1 + more.Count;
            queue.Restore(jobs, entry.progress, output, entry.outputAmount, more);
            queue.WorkerCrafts = Math.Max(0, entry.workerCrafts);
            queue.Lifts.AddRange(entry.lifts ?? new List<string>());
            queue.FinerWood.AddRange(entry.finerWood ?? new List<string>());
            queue.Rules.Unpack(entry.priority, entry.rules);
            // Saved before fields needed water: they start watered, so nothing grows slower for the update.
            queue.Water = entry.water < 0f ? (queue.Type == CraftingStationType.Farm ? FarmSettings.Current.WateredSeconds : 0f) : entry.water;
            foreach (StationOutputSaveData supply in entry.supplies ?? new List<StationOutputSaveData>())
            {
                ItemDefinition fetched = supply == null || string.IsNullOrEmpty(supply.id) ? null : Resolve(content.FindItem(supply.id), "item", supply.id, missing);
                if (fetched != null && supply.amount > 0)
                {
                    queue.AddSupply(fetched, supply.amount);
                }
            }

            into.Add(queue);
        }
    }

    private static void WriteQuests(QuestLog quests, List<QuestSaveData> into)
    {
        if (quests == null)
        {
            return;
        }

        foreach (QuestLog.Entry entry in quests.Entries)
        {
            into.Add(new QuestSaveData { id = entry.Quest.Id, status = (int)entry.Status, counts = new List<int>(entry.Counts), rewardsWaiting = entry.RewardsWaiting });
        }
    }

    private static QuestLog ReadQuests(List<QuestSaveData> saved, IContentLookup content, List<string> missing)
    {
        var quests = new QuestLog();
        if (saved == null)
        {
            return quests;
        }

        foreach (QuestSaveData entry in saved)
        {
            QuestDefinition quest = Resolve(content.FindQuest(entry?.id), "quest", entry?.id, missing);
            if (quest != null)
            {
                quests.Restore(quest, (QuestStatus)entry.status, entry.counts, entry.rewardsWaiting);
            }
        }

        return quests;
    }

    private static void WriteWorld(WorldState world, List<SceneSaveData> into)
    {
        if (world == null)
        {
            return;
        }

        foreach (SceneState scene in world.Scenes.Values)
        {
            if (!scene.WriteToDisk)
            {
                continue;
            }

            var sceneData = new SceneSaveData { scene = scene.Scene };
            foreach (EntityState entity in scene.Entities.Values)
            {
                sceneData.entities.Add(ToData(entity));
            }

            into.Add(sceneData);
        }
    }

    private static WorldState ReadWorld(List<SceneSaveData> scenes)
    {
        var world = new WorldState();
        if (scenes == null)
        {
            return world;
        }

        foreach (SceneSaveData sceneData in scenes)
        {
            if (string.IsNullOrEmpty(sceneData?.scene))
            {
                continue;
            }

            SceneState scene = world.GetOrAdd(sceneData.scene, true);
            foreach (EntitySaveData entityData in sceneData.entities)
            {
                if (string.IsNullOrEmpty(entityData?.id))
                {
                    continue;
                }

                ReadInto(entityData, scene.GetOrAdd(entityData.id));
            }
        }

        return world;
    }

    /// <summary>One remembered object as save data; <paramref name="include"/> picks its components (all when null).</summary>
    public static EntitySaveData ToData(EntityState entity, Func<string, bool> include = null)
    {
        var data = new EntitySaveData
        {
            id = entity.Id, prefab = entity.PrefabId, spawned = entity.Spawned, destroyed = entity.Destroyed, active = entity.Active,
            hasTransform = entity.HasTransform, position = entity.Position, rotation = entity.Rotation,
        };
        foreach (KeyValuePair<string, string> component in entity.Components)
        {
            if (include == null || include(component.Key))
            {
                data.components.Add(new ComponentSaveData { key = component.Key, state = component.Value });
            }
        }

        return data;
    }

    /// <summary>Copies saved data into a remembered object. Components it doesn't mention keep their state.</summary>
    public static void ReadInto(EntitySaveData data, EntityState entity)
    {
        entity.PrefabId = data.prefab;
        entity.Spawned = data.spawned;
        entity.Destroyed = data.destroyed;
        entity.Active = data.active;
        entity.HasTransform = data.hasTransform;
        entity.Position = data.position;
        entity.Rotation = data.rotation;
        if (data.destroyed)
        {
            entity.Components.Clear();
            return;
        }

        foreach (ComponentSaveData component in data.components)
        {
            if (!string.IsNullOrEmpty(component?.key))
            {
                entity.Components[component.key] = component.state;
            }
        }
    }

    private static List<int> ToSaved(List<CompanionMemory> memories) => memories.ConvertAll(memory => (int)memory);

    private static List<CompanionMemory> FromSaved(List<int> memories) => memories == null ? new List<CompanionMemory>() : memories.ConvertAll(memory => (CompanionMemory)memory);

    // The player's part of a save: their own, or what they knew as the prologue's road began (JourneyRoad, read back by ReadPlayer).
    private static void WritePlayer(PlayerSnapshot player, PlayerSaveData into)
    {
        foreach (PlayerSnapshot.SlotRecord slot in player.Slots)
        {
            into.bag.Add(ToSlot(slot.Index, slot.Stack));
        }

        foreach (PlayerSnapshot.SlotRecord slot in player.Pocket)
        {
            into.safePocket.Add(ToSlot(slot.Index, slot.Stack));
        }

        into.hasGear = player.HasGear;
        foreach (PlayerSnapshot.SlotRecord slot in player.Gear)
        {
            into.gear.Add(ToSlot(slot.Index, slot.Stack));
        }

        WriteAmounts(player.Resources, into.resources);
        foreach (ResourceDefinition resource in player.Discovered)
        {
            into.discoveredResources.Add(resource.Id);
        }

        foreach (RecipeDefinition recipe in player.KnownRecipes)
        {
            into.knownRecipes.Add(recipe.Id);
        }

        foreach (BuildingDefinition building in player.KnownBuildings)
        {
            into.knownBuildings.Add(building.Id);
        }

        if (player.QuickBar != null)
        {
            into.quickItems = new List<string>();
            foreach (ItemDefinition item in player.QuickBar)
            {
                if (item != null)
                {
                    into.quickItems.Add(item.Id);
                }
            }
        }

        if (player.KeptItems != null)
        {
            into.keptItems = new List<string>();
            foreach (ItemDefinition item in player.KeptItems)
            {
                if (item != null)
                {
                    into.keptItems.Add(item.Id);
                }
            }
        }

        if (player.SkillBarItems != null)
        {
            into.skillBarItems = new List<string>();
            foreach (ItemDefinition item in player.SkillBarItems)
            {
                into.skillBarItems.Add(item != null ? item.Id : "");
            }
        }

        // Skills learned in play (a boss's reward) are lost with the session without this.
        if (player.SkillBar != null)
        {
            into.knownSkills = new List<string>();
            foreach (SkillDefinition skill in player.KnownSkills)
            {
                if (skill != null)
                {
                    into.knownSkills.Add(skill.Id);
                }
            }

            into.skillBar = new List<string>();
            foreach (SkillDefinition skill in player.SkillBar)
            {
                into.skillBar.Add(skill != null ? skill.Id : "");
            }
        }

        PlayerSnapshot.Condition state = player.State;
        into.hasNeeds = state.HasNeeds;
        into.hunger = state.Hunger;
        into.thirst = state.Thirst;
        into.equippedSlot = state.EquippedSlot;
    }

    /// <summary>Rebuilds the in-memory state from a save. Entries whose content no longer exists are skipped and listed.</summary>
    public static LoadedGame FromSaveData(SaveData data, IContentLookup content)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        if (content == null)
        {
            throw new ArgumentNullException(nameof(content));
        }

        var loaded = new LoadedGame
        {
            Scene = data.scene,
            Pose = data.hasPlayerPose ? new PlayerPose(data.playerPosition, data.playerYaw) : (PlayerPose?)null,
        };

        PlayerSaveData player = data.player ?? new PlayerSaveData();
        loaded.Player = ReadPlayer(player, content, loaded.MissingContent);
        // Only a player's own save keeps meals: the road's knowledge (ReadPlayer too) is knowledge only.
        loaded.Player.WithBoons(ReadMeals(player.meals, content, loaded.MissingContent));

        StashSaveData stash = data.stash ?? new StashSaveData();
        loaded.Stash = new StashStorage();
        ReadSlots(stash.items, loaded.Stash.Items, content, loaded.MissingContent);
        AddMaterials(ReadAmounts(stash.resources, loaded.Stash.Resources, content, loaded.MissingContent), loaded.Stash.Items);
        loaded.World = ReadWorld(data.world);
        loaded.Quests = ReadQuests(data.quests, content, loaded.MissingContent);
        if (data.happenedEvents != null)
        {
            foreach (string eventId in data.happenedEvents)
            {
                loaded.Quests.RestoreHappened(eventId);
            }
        }
        loaded.Settlement = ReadSettlement(data.settlement, content, loaded.MissingContent);
        loaded.Progress = ReadProgress(data.progress);
        ReadLostOnes(data.progress?.lostOnes, loaded.Progress.LostOnes, content, loaded.MissingContent);
        ReadRoad(data.progress?.road, loaded.Progress.Road, content, loaded.MissingContent);
        loaded.Progress.Beasts.CopyFrom(data.progress?.beasts);
        if (!string.IsNullOrEmpty(data.playtest?.runId))
        {
            loaded.Playtest = new PlaytestRun(data.playtest.runId, data.playtest.playedSeconds, data.playtest.sessions);
        }

        loaded.Appearance = data.appearance;
        return loaded;
    }

    // The player's part of a save (WritePlayer): items and resources that no longer exist are dropped and listed in missing.
    private static PlayerSnapshot ReadPlayer(PlayerSaveData player, IContentLookup content, List<string> missing)
    {
        var resources = new ResourceStorage();
        List<ItemAmount> carriedMaterials = ReadAmounts(player.resources, resources, content, missing);
        ItemContainer bag = ReadSlots(player.bag, NewContainerFor(player.bag, carriedMaterials), content, missing);
        AddMaterials(carriedMaterials, bag);
        foreach (string id in player.discoveredResources)
        {
            // Materials that became items (older saves) have nothing left to discover.
            if (content.FindResource(id) == null && content.FindItem(id) != null)
            {
                continue;
            }

            ResourceDefinition resource = Resolve(content.FindResource(id), "resource", id, missing);
            if (resource != null)
            {
                resources.MarkDiscovered(resource);
            }
        }

        var known = new List<RecipeDefinition>();
        foreach (string id in player.knownRecipes)
        {
            RecipeDefinition recipe = Resolve(content.FindRecipe(id), "recipe", id, missing);
            if (recipe != null)
            {
                known.Add(recipe);
            }
        }

        var buildings = new List<BuildingDefinition>();
        foreach (string id in player.knownBuildings ?? new List<string>())
        {
            BuildingDefinition building = Resolve(content.FindBuilding(id), "building", id, missing);
            if (building != null)
            {
                buildings.Add(building);
            }
        }

        PlayerSnapshot.Condition state = player.hasNeeds
            ? new PlayerSnapshot.Condition(player.hunger, player.thirst, player.equippedSlot)
            : new PlayerSnapshot.Condition { EquippedSlot = player.equippedSlot };
        ItemContainer gear = player.hasGear ? ReadSlots(player.gear ?? new List<SlotSaveData>(), new ItemContainer(GearSlots.Count, 1), content, missing) : null;
        PlayerSnapshot snapshot = PlayerSnapshot.Capture(bag, resources, known, ReadPocket(player.safePocket, content, missing), buildings, state, gear);
        if (player.quickItems != null)
        {
            var quick = new List<ItemDefinition>();
            foreach (string id in player.quickItems)
            {
                ItemDefinition item = Resolve(content.FindItem(id), "item", id, missing);
                if (item != null)
                {
                    quick.Add(item);
                }
            }

            snapshot.WithQuickItems(quick);
        }

        if (player.keptItems != null)
        {
            var kept = new List<ItemDefinition>();
            foreach (string id in player.keptItems)
            {
                ItemDefinition item = Resolve(content.FindItem(id), "item", id, missing);
                if (item != null)
                {
                    kept.Add(item);
                }
            }

            snapshot.WithKeptItems(kept);
        }

        if (player.skillBarItems != null)
        {
            var onBar = new List<ItemDefinition>();
            foreach (string id in player.skillBarItems)
            {
                onBar.Add(string.IsNullOrEmpty(id) ? null : Resolve(content.FindItem(id), "item", id, missing));
            }

            snapshot.WithSkillBarItems(onBar);
        }

        snapshot.HandCrafts = player.handCrafts != null && player.handCrafts.crafts.Count > 0 ? player.handCrafts : null;
        ReadSkills(player, content as ContentDatabase, snapshot, missing);
        return snapshot;
    }

    /// <summary>All the experience a character level from before skills stood for (that curve: 100, then 1.18 times more
    /// each level, rounded to 5), with the experience towards the next. 0 for a newer save.</summary>
    public static int LegacyExperience(int level, int experience)
    {
        int total = Math.Max(0, experience);
        for (int reached = 1; reached < level; reached++)
        {
            total += Math.Max(1, (int)Math.Round(100.0 * Math.Pow(1.18, reached - 1) / 5.0) * 5);
        }

        return total;
    }

    private static void WriteProgress(CharacterProgress progress, ProgressSaveData into)
    {
        if (progress == null)
        {
            return;
        }

        foreach (KeyValuePair<string, int> skill in progress.Experience)
        {
            into.proficiencies.Add(new AmountSaveData { id = skill.Key, amount = skill.Value });
        }

        into.perks.AddRange(progress.Perks);
        into.insight = progress.Insight;
        into.deathRules = (int)progress.DeathRules;
        into.fallGrace = progress.FallGraceLeft;
        foreach (KeyValuePair<string, int> run in progress.PlainRuns)
        {
            into.plainRuns.Add(new AmountSaveData { id = run.Key, amount = run.Value });
        }

        into.techniquesSeen.AddRange(progress.TechniquesSeen);
        into.raidsVisited.AddRange(progress.RaidsVisited);
        into.encounterGates.AddRange(progress.EncounterGates);
        foreach ((string raid, DateTime at, float hoursSince) in progress.EncounterKills)
        {
            into.encounterKills.Add(new StampSaveData { id = raid, utcTicks = at.Ticks, gameHours = hoursSince });
        }

        into.encounterKillsInGameHours = true;

        into.attunedRunes.AddRange(progress.AttunedRunes);
        into.enchantments.AddRange(progress.LearnedEnchantments);
        into.enchantmentsLearned = true;

        foreach (KeyValuePair<string, int> skill in progress.SkillRanks)
        {
            into.skillRanks.Add(new AmountSaveData { id = skill.Key, amount = skill.Value });
        }

        into.crafted.AddRange(progress.CraftedItems);
        into.stones.AddRange(progress.UsedStones);
        foreach (KeyValuePair<string, string> choice in progress.SkillChoices)
        {
            into.skillChoices.Add(new SkillChoiceSaveData { at = choice.Key, option = choice.Value });
        }

        foreach (KeyValuePair<string, int> use in progress.SkillUses)
        {
            into.skillUses.Add(new AmountSaveData { id = use.Key, amount = use.Value });
        }
        into.tracked.AddRange(progress.Tracked);
        into.falls = progress.Falls;
        foreach (KeyValuePair<string, int> kit in progress.SetOut)
        {
            into.setOut.Add(new AmountSaveData { id = kit.Key, amount = kit.Value });
        }
        into.seenRecipes.AddRange(progress.SeenRecipes);
        into.seenRecipesKept = progress.SeenRecipesKept;
        for (int i = 0; i < Loadouts.Count; i++)
        {
            SavedLoadout loadout = progress.GetLoadout(i);
            if (loadout == null)
            {
                continue;
            }

            var saved = new LoadoutSaveData { index = i, name = loadout.Name };
            foreach (KeyValuePair<GearSlot, string> worn in loadout.Gear)
            {
                saved.gear.Add(new AmountSaveData { id = worn.Value, amount = (int)worn.Key });
            }

            // JsonUtility keeps no nulls in a list of strings: an empty slot is "".
            foreach (string entry in loadout.Bar)
            {
                saved.bar.Add(entry ?? "");
            }

            into.loadouts.Add(saved);
        }
        foreach (KeyValuePair<string, int> creature in progress.Creatures)
        {
            into.creatures.Add(new AmountSaveData { id = creature.Key, amount = creature.Value });
        }

        foreach (KeyValuePair<string, int> heard in progress.PortalHeard.All)
        {
            into.portalHeard.Add(new AmountSaveData { id = heard.Key, amount = heard.Value });
        }

        JournalRecord journal = progress.Journal;
        into.journal = new JournalSaveData { pinned = journal.PinnedQuest ?? "" };
        into.journal.read.AddRange(journal.Read);
        into.journal.announced.AddRange(journal.Announced);
        into.journal.found.AddRange(journal.Found);
        into.journal.killedBy.AddRange(journal.KilledBy);
        into.journal.tried.AddRange(journal.Tried);
        into.journal.discovered.AddRange(journal.Discovered);
        into.journal.noticed.AddRange(journal.Noticed);
        into.journal.seen.AddRange(journal.Seen);
        into.journal.tracked.AddRange(journal.Tracked);
        into.journal.pins.AddRange(journal.Pins);
        into.journal.raidsEver = journal.RaidsEver;
        foreach (KeyValuePair<string, float> fish in journal.BiggestFish)
        {
            into.journal.biggestFish.Add(new AmountSaveData { id = fish.Key, amount = (int)Math.Round(fish.Value * 10f) });
        }
        foreach (RaidRecord raid in journal.Raids)
        {
            into.journal.raids.Add(new RaidRecordSaveData { raid = raid.Raid, outcome = raid.Outcome, extracted = raid.Extracted, seconds = raid.Seconds, value = raid.Value, broughtDownBy = raid.BroughtDownBy ?? "",
                raidId = raid.RaidId ?? "", tier = raid.Tier, omens = new List<string>(raid.Omens), lines = new List<string>(raid.Lines) });
        }

        WriteLostOnes(progress.LostOnes, into.lostOnes = new LostRosterSaveData());
        WriteRoad(progress.Road, into.road = new RoadSaveData());
        into.beasts = progress.Beasts.Copy();
    }

    private static void WriteLostOnes(LostOneRoster roster, LostRosterSaveData into)
    {
        into.seed = roster.Seed;
        into.homecomings = roster.Homecomings;
        into.risen = roster.Risen;
        foreach (LostOneRecord record in roster.All)
        {
            var saved = new LostOneSaveData
            {
                id = record.Id ?? "",
                givenName = record.GivenName ?? "",
                epithet = record.Epithet ?? "",
                pastLife = record.PastLife ?? "",
                rank = record.Rank,
                traits = new List<string>(record.Traits),
                learned = new List<string>(record.Learned),
                kills = record.Kills,
                escapes = record.Escapes,
                raidsMet = record.RaidsMet,
                status = (int)record.Status,
                met = record.Met,
                restedAtHomecoming = record.RestedAtHomecoming,
                lastSeenIn = record.LastSeenIn ?? "",
                epitaph = record.Epitaph ?? "",
            };
            for (int i = 0; i < record.Carried.Count; i++)
            {
                if (!record.Carried[i].IsEmpty)
                {
                    saved.carried.Add(ToSlot(i, record.Carried[i]));
                }
            }

            into.records.Add(saved);
        }
    }

    private static void WriteRoad(JourneyRoad road, RoadSaveData into)
    {
        into.owed = road.Owed;
        into.walking = road.Walking;
        foreach (PlayerSnapshot.SlotRecord record in road.Worn)
        {
            into.worn.Add(ToSlot(record.Index, record.Stack));
        }

        WriteStacks(road.Carried, into.carried);
        foreach (ResourceAmount amount in road.Essences)
        {
            into.essences.Add(new AmountSaveData { id = amount.Resource.Id, amount = amount.Amount });
        }

        if (road.Knowledge != null)
        {
            WritePlayer(road.Knowledge, into.known = new PlayerSaveData());
        }
    }

    private static void WriteStacks(IReadOnlyList<ItemStack> stacks, List<SlotSaveData> into)
    {
        for (int i = 0; i < stacks.Count; i++)
        {
            if (!stacks[i].IsEmpty)
            {
                into.Add(ToSlot(i, stacks[i]));
            }
        }
    }

    // The kit set aside for the road is read as the bag is: items and essences that no longer exist are dropped and listed missing.
    private static void ReadRoad(RoadSaveData saved, JourneyRoad into, IContentLookup content, List<string> missing)
    {
        if (saved == null)
        {
            return;
        }

        var essences = new List<ResourceAmount>();
        foreach (AmountSaveData amount in saved.essences ?? new List<AmountSaveData>())
        {
            ResourceDefinition resource = amount != null ? Resolve(content.FindResource(amount.id), "resource", amount.id, missing) : null;
            if (resource != null && amount.amount > 0)
            {
                essences.Add(new ResourceAmount(resource, amount.amount));
            }
        }

        // Worn pieces by the gear slot they were in, which is the slot field.
        var worn = new List<PlayerSnapshot.SlotRecord>();
        foreach (SlotSaveData slot in saved.worn ?? new List<SlotSaveData>())
        {
            if (slot != null && TryReadStack(slot, content, missing, out ItemStack stack))
            {
                worn.Add(new PlayerSnapshot.SlotRecord(slot.slot, stack));
            }
        }

        // What they knew as the road began, read as a player's own is (only a road under way has any).
        PlayerSnapshot known = saved.walking && saved.known != null ? ReadPlayer(saved.known, content, missing) : null;
        into.Restore(saved.owed, saved.walking, worn, ReadStacks(saved.carried, content, missing), essences, known);
    }

    private static List<ItemStack> ReadStacks(List<SlotSaveData> slots, IContentLookup content, List<string> missing)
    {
        var stacks = new List<ItemStack>();
        foreach (SlotSaveData slot in slots ?? new List<SlotSaveData>())
        {
            if (slot != null && TryReadStack(slot, content, missing, out ItemStack stack))
            {
                stacks.Add(stack);
            }
        }

        return stacks;
    }

    // What a Lost One carries is read as the bag is (items that no longer exist are dropped and listed missing); the rest is words and
    // numbers, kept as written (a trait no longer listed is only left out when it walks).
    private static void ReadLostOnes(LostRosterSaveData saved, LostOneRoster into, IContentLookup content, List<string> missing)
    {
        if (saved == null)
        {
            return;
        }

        var records = new List<LostOneRecord>();
        foreach (LostOneSaveData entry in saved.records ?? new List<LostOneSaveData>())
        {
            if (entry == null)
            {
                continue;
            }

            var record = new LostOneRecord
            {
                Id = entry.id ?? "",
                GivenName = entry.givenName ?? "",
                Epithet = entry.epithet ?? "",
                PastLife = entry.pastLife ?? "",
                Rank = entry.rank,
                Kills = entry.kills,
                Escapes = entry.escapes,
                RaidsMet = entry.raidsMet,
                Status = (LostOneStatus)entry.status,
                Met = entry.met,
                RestedAtHomecoming = entry.restedAtHomecoming,
                LastSeenIn = entry.lastSeenIn ?? "",
                Epitaph = entry.epitaph ?? "",
            };
            record.Traits.AddRange(entry.traits ?? new List<string>());
            record.Learned.AddRange(entry.learned ?? new List<string>());
            foreach (SlotSaveData slot in entry.carried ?? new List<SlotSaveData>())
            {
                if (TryReadStack(slot, content, missing, out ItemStack stack))
                {
                    record.Carried.Add(stack);
                }
            }

            records.Add(record);
        }

        into.Restore(records, saved.seed, saved.homecomings, saved.risen);
    }

    // Perks that no longer exist are dropped (their milestone waits for a new choice). A save from before skills turns
    // its character experience into Insight, to put into skills; its talents are gone.
    private static CharacterProgress ReadProgress(ProgressSaveData saved)
    {
        var progress = new CharacterProgress();
        if (saved == null)
        {
            return progress;
        }

        LevelingSettings settings = LevelingSettings.Current;
        var experience = new List<KeyValuePair<string, int>>();
        foreach (AmountSaveData skill in saved.proficiencies ?? new List<AmountSaveData>())
        {
            experience.Add(new KeyValuePair<string, int>(skill.id, skill.amount));
        }

        var perks = new List<string>();
        foreach (string perk in saved.perks ?? new List<string>())
        {
            if (settings.FindPerk(perk, out _) != null)
            {
                perks.Add(perk);
            }
        }

        int insight = saved.insight + LegacyExperience(saved.level, saved.experience);

        int deepest = EssenceSettings.Current.SkillRanks.Count;
        var skillRanks = new List<KeyValuePair<string, int>>();
        foreach (AmountSaveData skill in saved.skillRanks ?? new List<AmountSaveData>())
        {
            skillRanks.Add(new KeyValuePair<string, int>(skill.id, Math.Min(skill.amount, deepest)));
        }

        progress.Restore(experience, perks, insight, saved.crafted, saved.stones, skillRanks);
        var choices = new List<KeyValuePair<string, string>>();
        foreach (SkillChoiceSaveData choice in saved.skillChoices ?? new List<SkillChoiceSaveData>())
        {
            if (choice != null && !string.IsNullOrEmpty(choice.at))
            {
                choices.Add(new KeyValuePair<string, string>(choice.at, choice.option));
            }
        }

        var uses = new List<KeyValuePair<string, int>>();
        foreach (AmountSaveData use in saved.skillUses ?? new List<AmountSaveData>())
        {
            uses.Add(new KeyValuePair<string, int>(use.id, use.amount));
        }

        progress.RestoreSkillChoices(choices, uses);
        progress.RestoreTracked(saved.tracked);
        progress.RestoreFalls(saved.falls);
        progress.DeathRules = System.Enum.IsDefined(typeof(DeathRules), saved.deathRules) ? (DeathRules)saved.deathRules : DeathRules.Normal;
        progress.StartFallGrace(saved.fallGrace);
        var setOut = new List<KeyValuePair<string, int>>();
        foreach (AmountSaveData kit in saved.setOut ?? new List<AmountSaveData>())
        {
            setOut.Add(new KeyValuePair<string, int>(kit.id, kit.amount));
        }

        progress.SetOutKit(setOut);
        progress.RestoreSeenRecipes(saved.seenRecipes, saved.seenRecipesKept);
        foreach (LoadoutSaveData kit in saved.loadouts ?? new List<LoadoutSaveData>())
        {
            if (kit == null || kit.index < 0 || kit.index >= Loadouts.Count)
            {
                continue;
            }

            var loadout = new SavedLoadout(kit.name);
            foreach (AmountSaveData worn in kit.gear ?? new List<AmountSaveData>())
            {
                if (worn != null && !string.IsNullOrEmpty(worn.id) && System.Enum.IsDefined(typeof(GearSlot), worn.amount))
                {
                    loadout.Gear[(GearSlot)worn.amount] = worn.id;
                }
            }

            for (int i = 0; kit.bar != null && i < kit.bar.Count && i < SkillLoadout.SlotCount; i++)
            {
                loadout.Bar[i] = string.IsNullOrEmpty(kit.bar[i]) ? null : kit.bar[i];
            }

            progress.SetLoadout(kit.index, loadout);
        }
        var runs = new List<KeyValuePair<string, int>>();
        foreach (AmountSaveData run in saved.plainRuns ?? new List<AmountSaveData>())
        {
            runs.Add(new KeyValuePair<string, int>(run.id, run.amount));
        }

        progress.RestorePlainRuns(runs);
        progress.RestoreTechniquesSeen(saved.techniquesSeen);
        progress.RestoreRaidsVisited(saved.raidsVisited);
        progress.RestoreEncounters(saved.encounterGates, EncounterKillsOf(saved, DateTime.UtcNow));
        progress.RestoreAttunedRunes(saved.attunedRunes);
        progress.RestoreEnchantments(saved.enchantments);
        if (!saved.enchantmentsLearned)
        {
            // Before inscriptions every enchantment was for sale at the altar: an old save keeps all it could carve.
            foreach (EnchantmentDefinition enchantment in EssenceSettings.Current.Enchantments)
            {
                if (enchantment != null && enchantment.KnownInOldSaves)
                {
                    progress.Learn(enchantment);
                }
            }
        }
        var creatures = new List<KeyValuePair<string, int>>();
        foreach (AmountSaveData creature in saved.creatures ?? new List<AmountSaveData>())
        {
            creatures.Add(new KeyValuePair<string, int>(creature.id, creature.amount));
        }

        progress.RestoreCreatures(creatures);
        var heard = new List<KeyValuePair<string, int>>();
        foreach (AmountSaveData line in saved.portalHeard ?? new List<AmountSaveData>())
        {
            heard.Add(new KeyValuePair<string, int>(line.id, line.amount));
        }

        progress.PortalHeard.Restore(heard);
        JournalSaveData journal = saved.journal ?? new JournalSaveData();
        var raids = new List<RaidRecord>();
        foreach (RaidRecordSaveData raid in journal.raids ?? new List<RaidRecordSaveData>())
        {
            raids.Add(new RaidRecord { Raid = raid.raid, Outcome = raid.outcome,
                Extracted = raid.extracted || (raid.outcome ?? "").StartsWith("Extracted", System.StringComparison.OrdinalIgnoreCase), Seconds = raid.seconds, Value = raid.value, BroughtDownBy = string.IsNullOrEmpty(raid.broughtDownBy) ? null : raid.broughtDownBy,
                RaidId = string.IsNullOrEmpty(raid.raidId) ? null : raid.raidId, Tier = raid.tier, Omens = raid.omens ?? new List<string>(), Lines = raid.lines ?? new List<string>() });
        }

        progress.Journal.Restore(journal.read ?? new List<string>(), journal.announced ?? new List<string>(), journal.found ?? new List<string>(), journal.killedBy ?? new List<string>(), raids, string.IsNullOrEmpty(journal.pinned) ? null : journal.pinned,
            journal.tried ?? new List<string>(), journal.discovered ?? new List<string>());
        progress.Journal.RestoreRaidsEver(journal.raidsEver);
        progress.Journal.RestoreNoticed(journal.noticed);
        progress.Journal.RestoreSeen(journal.seen);
        progress.Journal.RestoreTracked(journal.tracked);
        progress.Journal.RestorePins(journal.pins);
        foreach (AmountSaveData fish in journal.biggestFish ?? new List<AmountSaveData>())
        {
            progress.Journal.NoteCatch(fish.id, fish.amount / 10f, out _);
        }

        return progress;
    }

    /// <summary>
    /// The bosses a saved character has brought down, with the in-game hours since each (a rematch waits on them). A save from before those
    /// hours (Encounter Kills In Game Hours off) waited on real time: the real hours since each kill are taken as in-game hours, so a wait
    /// is never longer than it was (24 in-game hours pass in about 24 minutes of play). Such a kill stamped ahead of <paramref name="utcNow"/>
    /// (a clock set back, a save from another machine) held nothing shut, and was dropped; it is kept now, as beaten long ago.
    /// </summary>
    public static List<(string raid, DateTime at, float hoursSince)> EncounterKillsOf(ProgressSaveData saved, DateTime utcNow)
    {
        var kills = new List<(string raid, DateTime at, float hoursSince)>();
        if (saved?.encounterKills == null)
        {
            return kills;
        }

        long latest = utcNow.AddMinutes(1).Ticks;
        foreach (StampSaveData kill in saved.encounterKills)
        {
            if (kill == null || string.IsNullOrEmpty(kill.id))
            {
                continue;
            }

            bool timed = kill.utcTicks > 0 && kill.utcTicks <= DateTime.MaxValue.Ticks;
            if (saved.encounterKillsInGameHours)
            {
                kills.Add((kill.id, timed ? new DateTime(kill.utcTicks, DateTimeKind.Utc) : utcNow, kill.gameHours));
            }
            else if (timed && kill.utcTicks > latest)
            {
                kills.Add((kill.id, utcNow, CharacterProgress.KillLongAgo));
            }
            else if (timed)
            {
                var at = new DateTime(kill.utcTicks, DateTimeKind.Utc);
                kills.Add((kill.id, at, (float)Math.Min(CharacterProgress.KillLongAgo, Math.Max(0.0, (utcNow - at).TotalHours))));
            }
        }

        return kills;
    }

    private static void WriteAmounts(IEnumerable<ResourceAmount> amounts, List<AmountSaveData> into)
    {
        foreach (ResourceAmount amount in amounts)
        {
            into.Add(new AmountSaveData { id = amount.Resource.Id, amount = amount.Amount });
        }
    }

    private static ItemContainer ReadPocket(List<SlotSaveData> slots, IContentLookup content, List<string> missing)
    {
        return slots != null && slots.Count > 0 ? ReadSlots(slots, NewContainerFor(slots), content, missing) : null;
    }

    // Sized to hold every saved slot index, so the layout survives, plus room for materials from older saves; the
    // player's bag decides its real size on arrival.
    private static ItemContainer NewContainerFor(List<SlotSaveData> slots, List<ItemAmount> extra = null)
    {
        int highest = 0;
        foreach (SlotSaveData slot in slots)
        {
            highest = Math.Max(highest, slot.slot);
        }

        int extraSlots = 0;
        if (extra != null)
        {
            foreach (ItemAmount amount in extra)
            {
                extraSlots += (amount.Amount + amount.Item.MaximumStack - 1) / amount.Item.MaximumStack;
            }
        }

        return new ItemContainer(highest + 1 + extraSlots, 1);
    }

    private static void AddMaterials(List<ItemAmount> materials, ItemContainer into)
    {
        foreach (ItemAmount amount in materials)
        {
            into.Add(amount.Item, amount.Amount);
        }
    }

    public static ItemContainer ReadSlots(List<SlotSaveData> slots, ItemContainer into, IContentLookup content, List<string> missing)
    {
        foreach (SlotSaveData slot in slots)
        {
            if (!TryReadStack(slot, content, missing, out ItemStack stack))
            {
                continue;
            }

            if (into.IsValid(slot.slot) && into.GetSlot(slot.slot).IsEmpty)
            {
                into.SetSlot(slot.slot, stack);
            }
            else
            {
                into.AddStack(stack);
            }
        }

        return into;
    }

    // One saved stack with its wear and essence work, or false when its item no longer exists (listed missing) or it holds none.
    private static bool TryReadStack(SlotSaveData slot, IContentLookup content, List<string> missing, out ItemStack stack)
    {
        stack = ItemStack.Empty;
        ItemDefinition item = Resolve(content.FindItem(slot.item), "item", slot.item, missing);
        if (item == null || slot.count <= 0)
        {
            return false;
        }

        EnchantmentDefinition enchantment = string.IsNullOrEmpty(slot.enchantment) ? null
            : Resolve(EssenceSettings.Current.FindEnchantment(slot.enchantment), "enchantment", slot.enchantment, missing);
        stack = new ItemStack(item, slot.count, 1f - slot.wear, slot.empower, enchantment, (ItemQuality)Math.Max(0, Math.Min(slot.quality, 2)), slot.maker, slot.size);
        return true;
    }

    /// <summary>
    /// Restores resource amounts. Saves from before materials became items list them here too; those come back as items
    /// (their ids match), returned for the caller to put in the bag or stash.
    /// </summary>
    private static List<ItemAmount> ReadAmounts(List<AmountSaveData> amounts, ResourceStorage into, IContentLookup content, List<string> missing)
    {
        var becameItems = new List<ItemAmount>();
        foreach (AmountSaveData amount in amounts ?? new List<AmountSaveData>())
        {
            ResourceDefinition resource = content.FindResource(amount.id);
            if (resource != null)
            {
                into.SetAmount(resource, amount.amount);
                continue;
            }

            ItemDefinition item = Resolve(content.FindItem(amount.id), "resource", amount.id, missing);
            if (item != null && amount.amount > 0)
            {
                becameItems.Add(new ItemAmount(item, amount.amount));
            }
        }

        return becameItems;
    }

    // The skill book and bar, when the save has them (a bar of up to SkillLoadout.SlotCount slots: JsonUtility writes a list
    // it wasn't given as an empty one; saves from before 2026-11-14 hold five, the rest of the bar starts empty). Skills are looked up in the ContentDatabase only, not through IContentLookup, so a
    // lookup without skills (tests) leaves the starting skills alone, and so does a save none of whose skills can be found.
    private static void ReadSkills(PlayerSaveData player, ContentDatabase database, PlayerSnapshot into, List<string> missing)
    {
        if (database == null || player.skillBar == null || player.skillBar.Count == 0 || player.skillBar.Count > SkillLoadout.SlotCount)
        {
            return;
        }

        var known = new List<SkillDefinition>();
        foreach (string id in player.knownSkills ?? new List<string>())
        {
            SkillDefinition skill = Resolve(database.FindSkill(id), "skill", id, missing);
            if (skill != null)
            {
                known.Add(skill);
            }
        }

        if (known.Count == 0)
        {
            return;
        }

        var bar = new SkillDefinition[SkillLoadout.SlotCount];
        for (int i = 0; i < bar.Length; i++)
        {
            string id = i < player.skillBar.Count ? player.skillBar[i] : null;
            bar[i] = string.IsNullOrEmpty(id) ? null : Resolve(database.FindSkill(id), "skill", id, missing);
        }

        into.WithSkills(known, bar);
    }

    // Meals keep their time left through a save and quit (the user, 2026-12-10: Valheim's rule); tonics, coatings, the sauna's warmth,
    // Well Rested and every other boon are for the session, so none of them is written (BoonRecord.KeptInSave, the one rule a co-op
    // visit's reload also reads to carry the rest in memory).
    private static List<MealSaveData> WriteMeals(IReadOnlyList<BoonRecord> boons)
    {
        var meals = new List<MealSaveData>();
        foreach (BoonRecord boon in boons)
        {
            if (boon.KeptInSave)
            {
                meals.Add(new MealSaveData { item = boon.Id, secondsLeft = boon.SecondsLeft, hungerHeldLeft = Math.Max(0f, boon.HungerHeldLeft) });
            }
        }

        return meals;
    }

    // A saved meal is its dish again: the item's name and bonuses as they are now, with the time it had left. One whose dish is gone is
    // reported; one that is no longer a meal, or had no time left, is let go. Older saves have none.
    private static List<BoonRecord> ReadMeals(List<MealSaveData> saved, IContentLookup content, List<string> missing)
    {
        var meals = new List<BoonRecord>();
        foreach (MealSaveData meal in saved ?? new List<MealSaveData>())
        {
            if (meal == null || string.IsNullOrEmpty(meal.item) || meal.secondsLeft <= 0f)
            {
                continue;
            }

            ItemDefinition dish = Resolve(content.FindItem(meal.item), "item", meal.item, missing);
            if (dish == null || !dish.IsMeal)
            {
                continue;
            }

            meals.Add(new BoonRecord(dish.Id, dish.DisplayName, true, meal.secondsLeft, dish.BoonBonuses,
                hungerHeldLeft: Math.Min(Math.Max(0f, meal.hungerHeldLeft), meal.secondsLeft)));
        }

        return meals;
    }

    private static T Resolve<T>(T found, string kind, string id, List<string> missing) where T : UnityEngine.Object
    {
        if (found == null)
        {
            missing.Add($"{kind} '{id}'");
        }

        return found;
    }

    private static void WriteTraders(TradeState trade, SettlementSaveData into)
    {
        into.tradeRolled = trade.RolledAt >= 0;
        into.tradeRolledAt = Math.Max(0, trade.RolledAt);
        foreach (TradeState.Trader trader in trade.Traders)
        {
            var saved = new TraderSaveData
            {
                id = trader.Id, standing = trader.Standing, ask = trader.Ask, askPostedAt = trader.AskPostedAt, asksAnswered = trader.AsksAnswered,
                visitAt = trader.VisitAt, visits = trader.Visits, haggle = (int)trader.Haggle, taken = trader.Taken,
            };
            foreach (KeyValuePair<string, float> sold in trader.Sold)
            {
                saved.soldItems.Add(sold.Key);
                saved.soldUnits.Add(sold.Value);
            }

            foreach (TradeState.StockLine line in trader.Stock)
            {
                saved.stock.Add(new TradeSaveData { offer = line.Item, count = line.Left });
            }

            saved.wanted.AddRange(trader.Wanted);
            into.traders.Add(saved);
        }
    }

    private static void ReadTraders(SettlementSaveData saved, TradeState into)
    {
        var traders = new List<TradeState.Trader>();
        foreach (TraderSaveData trader in saved.traders ?? new List<TraderSaveData>())
        {
            if (trader == null || string.IsNullOrEmpty(trader.id))
            {
                continue;
            }

            var record = new TradeState.Trader
            {
                Id = trader.id, Standing = Math.Max(0f, Math.Min(100f, trader.standing)), Ask = string.IsNullOrEmpty(trader.ask) ? null : trader.ask,
                AskPostedAt = trader.askPostedAt, AsksAnswered = trader.asksAnswered, VisitAt = trader.visitAt, Visits = trader.visits,
                Haggle = (HaggleResult)trader.haggle, Taken = trader.taken,
            };
            for (int i = 0; trader.soldItems != null && trader.soldUnits != null && i < trader.soldItems.Count && i < trader.soldUnits.Count; i++)
            {
                record.Sold[trader.soldItems[i]] = trader.soldUnits[i];
            }

            foreach (TradeSaveData line in trader.stock ?? new List<TradeSaveData>())
            {
                if (line != null && !string.IsNullOrEmpty(line.offer) && line.count > 0)
                {
                    record.Stock.Add(new TradeState.StockLine { Item = line.offer, Left = line.count });
                }
            }

            record.Wanted.AddRange(trader.wanted ?? new List<string>());
            traders.Add(record);
        }

        into.Restore(saved.tradeRolled ? saved.tradeRolledAt : -1, traders);
    }

    private static TerritorySaveData WriteTerritory(TerritoryState territory)
    {
        var saved = new TerritorySaveData
        {
            turn = territory.Turn,
            restUntil = territory.RestUntil,
            firstClaimTurn = territory.FirstClaimTurn,
            freeClaimUsed = territory.FreeClaimUsed,
            hasPush = territory.Incursion != null,
        };
        foreach (TerritoryState.Hold hold in territory.Holds)
        {
            saved.holds.Add(new RegionHoldSaveData
            {
                region = hold.Region, claimed = hold.Claimed, everClaimed = hold.EverClaimed, hold = hold.Value,
                taskProgress = hold.TaskProgress, taskFrom = hold.TaskFrom, tasksDone = hold.TasksDone,
            });
        }

        if (territory.Incursion != null)
        {
            saved.pushRegion = territory.Incursion.Region;
            saved.pushDue = territory.Incursion.DueTurn;
            saved.pushStrength = territory.Incursion.Strength;
            saved.pushWeakened = territory.Incursion.Weakened;
        }

        return saved;
    }

    private static void ReadTerritory(TerritorySaveData saved, TerritoryState into)
    {
        if (saved == null)
        {
            into.Restore(0, 0, -1, false, null, null);
            return;
        }

        var holds = new List<TerritoryState.Hold>();
        foreach (RegionHoldSaveData hold in saved.holds ?? new List<RegionHoldSaveData>())
        {
            holds.Add(new TerritoryState.Hold
            {
                Region = hold.region, Claimed = hold.claimed, EverClaimed = hold.everClaimed, Value = hold.hold,
                TaskProgress = hold.taskProgress, TaskFrom = hold.taskFrom, TasksDone = hold.tasksDone,
            });
        }

        TerritoryState.Push push = saved.hasPush && !string.IsNullOrEmpty(saved.pushRegion)
            ? new TerritoryState.Push { Region = saved.pushRegion, DueTurn = saved.pushDue, Strength = saved.pushStrength, Weakened = saved.pushWeakened }
            : null;
        into.Restore(saved.turn, saved.restUntil, saved.firstClaimTurn, saved.freeClaimUsed, holds, push);
    }
}
