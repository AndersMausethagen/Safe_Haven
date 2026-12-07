using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "Why?" for the Keeper's view (Docs/KeepersViewResearch_2026-11-30.md Step 1: RimWorld's alerts, Dwarf Fortress's "why not"): why a
/// person at their bench stands still ("waiting: not enough Logs in the stash", "idle: every stock target is met", "output full"), who is
/// idle or stalled, why a station isn't working, and the top reason behind someone's spirits. Read from what the work already decides
/// (WorkerProduction.BenchWhy, ResidentLife's state, ResidentSpirits), never worked out a second way. Read by KeeperPeople, KeeperAlerts and
/// KeeperHud's tag and chips.
/// </summary>
public static class KeeperReadouts
{
    /// <summary>True while they are at their own bench: at work, and not building, on a ring or a mark, carrying or on an order.</summary>
    public static bool AtBench(ResidentLife life) =>
        life != null && life.Activity == ResidentActivity.Work && life.Guard == null && life.OrderWords == null && !life.IsBuilding
        && !life.IsFelling && !life.IsFetchingWater && !life.IsHauling && !life.IsTakingWorkBack;

    /// <summary>Why their bench stands still, or null while it works (or they have none). <paramref name="stall"/> says which.</summary>
    public static string BenchWhy(ResidentRecord record, out BenchStall stall)
    {
        stall = BenchStall.None;
        if (record == null || record.Job == null || GameSession.Stash == null)
        {
            return null;
        }

        StationQueue queue = WorkerProduction.QueueOf(GameSession.Here, record);
        return WorkerProduction.BenchWhy(record.Job, queue, GameSession.Stash, out stall);
    }

    /// <summary>
    /// Why someone isn't getting on with their work, in a few words, or null when they are (or it isn't their working time): paused by
    /// the keeper, nowhere to work, or their bench's own reason.
    /// </summary>
    public static string PersonWhy(ResidentRecord record, ResidentLife life, out BenchStall stall)
    {
        stall = BenchStall.None;
        // At work, or by the fire in working hours (no job, nowhere to work, paused): the rest of the day is their own.
        if (record == null || life == null || life.Guard != null || HavenVisit.IsVisiting
            || !(life.Activity == ResidentActivity.Work || (life.Activity == ResidentActivity.Fire && !life.IsInScene && InWorkingHours(record))))
        {
            return null;
        }

        if (record.Job == null)
        {
            stall = BenchStall.CantMake;
            return "no work: give them a job";
        }

        if (record.Job.Workplace != null && WorkerProduction.QueueOf(GameSession.Here, record) == null && record.Job.WorkOrders.Count > 0)
        {
            stall = BenchStall.CantMake;
            return $"nowhere to work: build a {record.Job.Workplace.DisplayName}";
        }

        if (record.PausedByPlayer)
        {
            stall = BenchStall.Paused;
            return "resting: you paused their work";
        }

        string bench = AtBench(life) ? BenchWhy(record, out stall) : null;
        // Free for shared work and none waits they may do (WorkPriorities_2026-11-30): said, not left as a blank stare.
        if (bench == null && life.FreeForSharedWork() && !life.IsBuilding && !life.IsFelling && !life.IsHauling && !life.IsFetchingWater
            && !life.IsTakingWorkBack)
        {
            stall = BenchStall.Plenty;
            return "free: no work waiting that they may do";
        }

        return bench;
    }

    /// <summary>Idle: in working time with nothing their bench can make (targets met, paused, no job, nowhere to work).</summary>
    public static bool IsIdle(BenchStall stall) => stall == BenchStall.Plenty || stall == BenchStall.Paused || stall == BenchStall.CantMake;

    /// <summary>Stalled: their bench wants to work and can't (short of an input, its output full).</summary>
    public static bool IsStalled(BenchStall stall) => stall == BenchStall.Short || stall == BenchStall.Full;

    // Who works at each queue, found once a frame however many chips and alerts ask (the review of 2026-11-30).
    private static readonly Dictionary<StationQueue, ResidentRecord> Workers = new Dictionary<StationQueue, ResidentRecord>();
    private static int workersFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Workers.Clear();
        workersFrame = -1;
    }

    /// <summary>The worker at a station's queue, or null when nobody works there.</summary>
    public static ResidentRecord WorkerAt(StationQueue queue)
    {
        if (queue == null)
        {
            return null;
        }

        if (workersFrame != Time.frameCount || !Application.isPlaying)
        {
            workersFrame = Time.frameCount;
            Workers.Clear();
            foreach (ResidentRecord record in GameSession.Here.Residents)
            {
                StationQueue at = record != null && record.Job != null && record.Job.WorkOrders.Count > 0 ? WorkerProduction.QueueOf(GameSession.Here, record) : null;
                if (at != null && !Workers.ContainsKey(at))
                {
                    Workers[at] = record;
                }
            }
        }

        return Workers.TryGetValue(queue, out ResidentRecord worker) ? worker : null;
    }

    /// <summary>Why the station on <paramref name="building"/> stands still while its worker is at it, or null.</summary>
    public static string StationWhy(BuildingObject building, out BenchStall stall)
    {
        stall = BenchStall.None;
        StationQueue queue = QueueOf(building);
        ResidentRecord worker = WorkerAt(queue);
        if (worker == null || worker.WorkPaused)
        {
            return null;
        }

        return WorkerProduction.BenchWhy(worker.Job, queue, GameSession.Stash, out stall);
    }

    /// <summary>The queue of the station on <paramref name="building"/> (standing, not a scaffold), found and never made by looking.</summary>
    public static StationQueue QueueOf(BuildingObject building) =>
        building != null && building.TryGetComponent(out CraftingStation station)
        && (!building.TryGetComponent(out Construction construction) || (!construction.IsBuilding && construction.IsStanding))
            ? GameSession.Here.Workshops.Find(station.Id) : null;

    /// <summary>"Low: went hungry this morning", "Bright: content at home", or empty for Steady.</summary>
    public static string SpiritsWhy(ResidentRecord record)
    {
        Spirits spirits = ResidentSpirits.Cached(record);
        if (spirits == Spirits.Steady)
        {
            return "";
        }

        int sign = spirits == Spirits.Low ? -1 : 1;
        foreach (SpiritReason reason in ResidentSpirits.ReasonsOf(record))
        {
            if (Mathf.Sign(reason.Steps) == sign)
            {
                return $"{ResidentSpirits.NameOf(spirits)}: {char.ToLowerInvariant(reason.Words[0])}{reason.Words.Substring(1)}";
            }
        }

        return ResidentSpirits.NameOf(spirits);
    }

    /// <summary>Days the food in the chests feeds everyone at home (−1 before meals are expected; 99 for plenty).</summary>
    public static int FoodDays()
    {
        HomeLifeSettings settings = HomeLifeSettings.Current;
        if (!ResidentMeals.Expected(GameSession.Here, settings) || GameSession.Stash == null)
        {
            return -1;
        }

        int eating = 0;
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            eating += record != null && record.Resident != null && !record.IsAway ? 1 : 0;
        }

        return DaysOf(ResidentMeals.HungerIn(GameSession.Stash.Items, settings), eating * ResidentMeals.DailyHunger(GameSession.Here, settings));
    }

    /// <summary>Whole days <paramref name="food"/> lasts at <paramref name="perDay"/> a day, at most 99. Pure, for tests.</summary>
    public static int DaysOf(float food, float perDay) => perDay <= 0f ? 99 : Mathf.Min(99, Mathf.FloorToInt(Mathf.Max(0f, food) / perDay));

    /// <summary>How full the chests are (0-1), by slots.</summary>
    public static float ChestsFull()
    {
        StashSlots(out int used, out int open);
        return open > 0 ? used / (float)open : 0f;
    }

    /// <summary>The stash's slots in use and open (built chests), the one count the Haven's overview, its Stores and the "chests
    /// full" alert read. Over every slot, locked ones too, the fill read 12% beside the Stores' "119 of 164" and the alert at 90%
    /// could never come (the UI review of 2026-12-07).</summary>
    public static void StashSlots(out int used, out int open) =>
        SlotsOf(GameSession.Stash != null ? GameSession.Stash.Items : null, out used, out open);

    /// <summary>A container's open slots and how many of them hold something (locked slots count for neither).</summary>
    public static void SlotsOf(ItemContainer chests, out int used, out int open)
    {
        used = 0;
        open = 0;
        if (chests == null)
        {
            return;
        }

        open = chests.UnlockedSlots;
        for (int i = 0; i < chests.SlotCount; i++)
        {
            used += chests.IsUnlocked(i) && !chests.GetSlot(i).IsEmpty ? 1 : 0;
        }
    }

    // Their own working hours, as ResidentLife reads them: their traits and the Haven's customs (Long Days later, Early Hearths sooner).
    private static bool InWorkingHours(ResidentRecord record)
    {
        ResidentHours hours = ResidentRoutine.HoursOf(record, SettlementSettings.Current.ResidentHours, HavenCustoms.WorkHours(GameSession.Here));
        float hour = AtmosphereConditions.Hour;
        return hour >= hours.WorkFrom && hour < hours.WorkUntil && Festivals.Now == null;
    }

    /// <summary>The names in a short list: "Tor", "Tor and Ingrid", "Tor, Ingrid and 2 more".</summary>
    public static string Names(List<string> names) =>
        names.Count == 0 ? "" : names.Count == 1 ? names[0] : names.Count == 2 ? $"{names[0]} and {names[1]}" : $"{names[0]}, {names[1]} and {names.Count - 2} more";
}
