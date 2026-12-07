using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Everyone Safe Haven is for, for the Haven window: who is home, what job they hold and what it does for the haven, and who of
/// the expedition is still out there and what they would bring.
/// </summary>
public static class HavenPeople
{
    public const string HomeShelf = "Home";
    public const string AwayShelf = "Still out there";

    /// <summary>The expedition from the settings, plus anyone else who has come to live here.</summary>
    public static List<HavenShelf> Read() => Read(HavenSettings.Current.Expedition, GameSession.Here);

    public static List<HavenShelf> Read(IEnumerable<ResidentDefinition> expedition, IHavenView settlement)
    {
        var home = new HavenShelf(HomeShelf);
        var away = new HavenShelf(AwayShelf);
        List<ResidentDefinition> everyone = expedition.Where(person => person != null).ToList();
        everyone.AddRange(settlement.Residents.Select(record => record.Resident).Where(person => person != null && !everyone.Contains(person)));
        foreach (ResidentDefinition person in everyone)
        {
            ResidentRecord record = settlement.Find(person);
            if (record != null)
            {
                home.Entries.Add(HomeEntry(person, record, settlement));
            }
            else
            {
                away.Entries.Add(AwayEntry(person));
            }
        }

        return new List<HavenShelf> { home, away };
    }

    private static HavenEntry HomeEntry(ResidentDefinition person, ResidentRecord record, IHavenView settlement)
    {
        JobDefinition job = record.Job;
        bool canWork = GameSession.Here.JobsOpenTo(person).Count > 0;
        var entry = new HavenEntry
        {
            Key = person,
            Name = person.DisplayName,
            Line = job != null ? job.DisplayName : canWork ? "No job yet" : "Home",
            State = job == null && canWork ? HavenEntryState.Attention : HavenEntryState.Good,
            Status = job != null ? $"Home, working as {job.DisplayName}" : "Home",
            Description = person.Description,
            Icon = person.Portrait,
        };

        if (job != null)
        {
            entry.Details.Add(new HavenDetail(job.DisplayName, JobText(job)));
            if (job.WorkOrders.Count > 0)
            {
                ProficiencyDefinition skill = ResidentTalents.JobSkill(record);
                entry.Details.Add(new HavenDetail("Rank", skill != null ? $"{ResidentTalents.RankName(record)} ({skill.DisplayName} {ResidentTalents.LevelOf(record, skill)}, {record.WorkDone} made)"
                    : $"{ResidentTalents.RankName(record)} ({record.WorkDone} made)"));
            }

            if (job.Teaches != null)
            {
                entry.Details.Add(new HavenDetail("Teaches", record.TaughtSinceRaid ? $"{job.Teaches.DisplayName} (again after a raid survived)" : job.Teaches.DisplayName));
            }
            string workplace = WorkplaceText(job);
            if (workplace != null)
            {
                entry.Details.Add(new HavenDetail("Where they work", workplace));
            }
        }

        BuildingObject house = HavenHomes.HomeOf(record);
        entry.Details.Add(new HavenDetail("Where they sleep", house != null
            ? $"In the {HavenHomes.Describe(house)}, a bed of their own: their work goes {CraftingStation.BedSpeedBonus * 100f:0}% faster, and home is that bit more comfortable."
            : settlement.HasBed(record)
            ? $"In a bed of their own: their work goes {CraftingStation.BedSpeedBonus * 100f:0}% faster, and home is that bit more comfortable."
            : "By the fire. They manage, but a Hut or Cottage would help."));
        // Their own page: the house they live in (and moving them), their work and their story.
        entry.Actions.Add(new HavenAction("Their page", () => ResidentWindow.Show(person, "Home"), primary: false));
        if (!HavenVisit.InHostsHaven && settlement.KnownJobs().Count >= 3)
        {
            entry.Actions.Add(new HavenAction("Who does what", WorkGridWindow.Show, closesWindow: false, primary: false));
        }
        AddWork(entry, record, settlement);
        // Their own trades first, then the best of the rest by their level (any known trade with room: §2.1), a few at most here; the
        // whole picture is Who does what.
        ResidentRecord them = GameSession.Here.Find(person);
        List<JobDefinition> others = GameSession.Here.JobsOpenTo(person).Where(one => one != null && one != job)
            .OrderBy(one => System.Array.IndexOf(person.Jobs, one) >= 0 ? 0 : 1)
            .ThenByDescending(one => ResidentTalents.LevelOf(them, one.Skill != null ? one.Skill : ResidentTalents.JobSkill(them))).Take(3).ToList();
        if (others.Count > 0)
        {
            entry.Details.Add(new HavenDetail(job != null ? "Could also work as" : "Could work as",
                string.Join("\n\n", others.Select(one => $"<b>{one.DisplayName}</b>\n{JobText(one)}"))));
        }

        foreach (JobDefinition other in others)
        {
            JobDefinition offered = other;
            entry.Actions.Add(new HavenAction($"Work as {offered.DisplayName}", () => ResidentNpc.GiveJob(person, offered, Player.Current != null ? Player.Current.gameObject : null), closesWindow: false));
        }

        foreach (ResidentNpc npc in Object.FindObjectsByType<ResidentNpc>())
        {
            if (npc.Resident == person)
            {
                HavenTravel.AddGoTo(entry, npc.transform);
                break;
            }
        }

        // What they are doing now and how their spirits stand, at a glance before their trade (the UI review of 2026-12-07; the Keeper's
        // cards read the same: KeeperPeople.DoingIcon, ResidentSpirits). Light: two small pictures, no bars.
        if (!record.IsAway)
        {
            string doing = KeeperPeople.DoingIcon(record, ResidentLife.Of(person), out _);
            Spirits spirits = ResidentSpirits.Cached(record);
            string mood = spirits != Spirits.Steady ? HearthKit.InlineIcon(ResidentSpirits.IconOf(spirits)) + " " : "";
            entry.Line = $"{HearthKit.InlineIcon(doing)} {mood}{entry.Line}";
        }

        return entry;
    }

    // What they make on their own, and why they aren't right now, with the way to stop them using up the stash.
    private static void AddWork(HavenEntry entry, ResidentRecord record, IHavenView settlement)
    {
        if (record.Job == null || record.Job.WorkOrders.Count == 0)
        {
            return;
        }

        StationQueue queue = WorkerProduction.QueueOf(settlement, record);
        if (queue == null)
        {
            entry.Line = $"{record.Job.DisplayName}, nowhere to work";
            entry.State = HavenEntryState.Attention;
            return;
        }

        if (record.IsAway)
        {
            entry.Line = $"{record.Job.DisplayName}, away on a foray";
        }
        else if (record.WorkPaused)
        {
            entry.Line = $"{record.Job.DisplayName}, resting";
        }
        else if (queue.Current != null)
        {
            entry.Line = $"{record.Job.DisplayName}, making {queue.Current.DisplayName}";
            entry.State = HavenEntryState.Working;
        }

        var orders = new List<string>();
        foreach (WorkOrder order in record.Job.WorkOrders)
        {
            if (order.recipe != null)
            {
                string why = WorkerProduction.WhyNot(order, queue, GameSession.Stash);
                orders.Add(why == null ? $"{order.recipe.DisplayName}: ready" : $"{order.recipe.DisplayName}: {why}");
            }
        }

        entry.Details.Add(new HavenDetail("Keeps making, from the stash", string.Join("\n", orders)));
        // Made where the Haven is kept: a visitor's word goes to their friend's game (HavenDecisions).
        entry.Actions.Add(new HavenAction(record.PausedByPlayer ? "Back to work" : "Pause their work",
            () => HavenDecisions.Do("resident.pause", record.Resident.Id), closesWindow: false, primary: false));
    }

    [HavenDecision("resident.pause")]
    private static HavenDecisions.Outcome TogglePause(string residentId)
    {
        ResidentRecord record = RecordOf(residentId);
        if (record == null || record.Job == null)
        {
            return HavenDecisions.Outcome.Refused("They have no work to pause now.");
        }

        record.WorkPaused = !record.PausedByPlayer;
        return HavenDecisions.Outcome.Made(record.PausedByPlayer ? $"{record.Resident.DisplayName} rests from their work." : $"{record.Resident.DisplayName} goes back to work.");
    }

    /// <summary>
    /// The keeper's rule for one thing a worker makes (WorkRules, Docs/KeepersViewResearch_2026-11-30.md Step 2), changed at their station:
    /// "resident id|recipe id|what", what being T+ / T- (the stock target up or down a step), K+ / K- (what is kept back of each input), P
    /// (pause or go on), R (back to the data's numbers).
    /// </summary>
    public static string RuleArgs(ResidentDefinition who, WorkOrder order, string what) => $"{who.Id}|{order.recipe.Id}|{what}";

    [HavenDecision("work.rule")]
    private static HavenDecisions.Outcome ChangeRule(string args)
    {
        string[] parts = (args ?? "").Split('|');
        ResidentRecord record = parts.Length == 3 ? RecordOf(parts[0]) : null;
        StationQueue queue = record != null ? WorkerProduction.QueueOf(GameSession.Home, record) : null;
        WorkOrder order = null;
        foreach (WorkOrder one in record?.Job != null ? record.Job.WorkOrders : (IReadOnlyList<WorkOrder>)System.Array.Empty<WorkOrder>())
        {
            order = order == null && one?.recipe != null && one.recipe.Id == parts[1] ? one : order;
        }

        if (queue == null || order == null)
        {
            return HavenDecisions.Outcome.Refused("That work isn't theirs now.");
        }

        WorkRules rules = queue.Rules;
        switch (parts[2])
        {
            case "T+": rules.MoveTarget(order, WorkRules.Step); break;
            case "T-": rules.MoveTarget(order, -WorkRules.Step); break;
            case "K+": rules.MoveKeep(order, WorkRules.Step); break;
            case "K-": rules.MoveKeep(order, -WorkRules.Step); break;
            case "P": rules.SetPaused(order, !rules.IsPaused(order)); break;
            case "R": rules.Reset(order); break;
            default: return HavenDecisions.Outcome.Refused("No such rule.");
        }

        string name = order.recipe.DisplayName;
        return HavenDecisions.Outcome.Made(rules.IsPaused(order) ? $"{name}: paused."
            : $"{name}: made up to {rules.TargetOf(order)}, keeping {rules.KeepOf(order)} of each input in the chests.");
    }

    /// <summary>
    /// One "keep" for a good across the Haven (the Keeper's view's goods card, KeeperGoodsCard): "item id|by" moves the stock target of
    /// every workplace that makes it by that many, from what the first of them keeps, so they all keep the same.
    /// </summary>
    [HavenDecision("stores.keep")]
    private static HavenDecisions.Outcome KeepAcrossTheHaven(string args)
    {
        string[] parts = (args ?? "").Split('|');
        ItemDefinition good = parts.Length == 2 ? ContentDatabase.Current.FindItem(parts[0]) : null;
        if (good == null || !int.TryParse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int by))
        {
            return HavenDecisions.Outcome.Refused("No such good.");
        }

        var making = KeeperGoodsCard.Makers(good);
        if (making.Count == 0)
        {
            return HavenDecisions.Outcome.Refused($"Nobody here makes {good.DisplayName}.");
        }

        int target = Mathf.Clamp(making[0].queue.Rules.TargetOf(making[0].order) + by, 0, WorkRules.MostTarget);
        foreach ((ResidentRecord _, WorkOrder order, StationQueue queue) in making)
        {
            queue.Rules.MoveTarget(order, target - queue.Rules.TargetOf(order));
        }

        return HavenDecisions.Outcome.Made($"{good.DisplayName}: made up to {target} at every workplace that makes it.");
    }

    /// <summary>The keeper's priority for <paramref name="residentId"/>'s workplace, one step round Normal, High, Now, Low (WorkRules).</summary>
    [HavenDecision("work.priority")]
    private static HavenDecisions.Outcome CyclePriority(string residentId)
    {
        ResidentRecord record = RecordOf(residentId);
        StationQueue queue = record != null ? WorkerProduction.QueueOf(GameSession.Home, record) : null;
        if (queue == null)
        {
            return HavenDecisions.Outcome.Refused("They have no workplace to put first.");
        }

        queue.Rules.Priority = WorkRules.Next(queue.Rules.Priority);
        return HavenDecisions.Outcome.Made($"{record.Resident.DisplayName}'s work: {WorkRules.NameOf(queue.Rules.Priority)} priority, " +
                                           $"{char.ToLowerInvariant(PriorityWords(queue.Rules.Priority)[0])}{PriorityWords(queue.Rules.Priority).Substring(1)}.");
    }

    /// <summary>What a workplace's priority means, in a line.</summary>
    public static string PriorityWords(WorkPriority priority) => priority == WorkPriority.Now ? "Before everything else"
        : priority == WorkPriority.High ? "Before scaffolds and rings"
        : priority == WorkPriority.Low ? "After scaffolds and rings" : "In the usual order";

    /// <summary>A resident of this Haven by their id, or null (what a friend's decision names them by).</summary>
    public static ResidentRecord RecordOf(string residentId)
    {
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            if (record != null && record.Resident != null && record.Resident.Id == residentId)
            {
                return record;
            }
        }

        return null;
    }

    private static HavenEntry AwayEntry(ResidentDefinition person)
    {
        var entry = new HavenEntry
        {
            Key = person,
            Name = person.DisplayName,
            Line = "Still out there",
            State = HavenEntryState.Locked,
            Status = "Still out there",
            Description = person.Description,
            Icon = person.Portrait,
        };

        // Who they were, kept while the forest has them (Docs/PeopleSystemReview_2026-11-23.md §1.5): the marks they carried, the kit that waits
        // in their house, and who misses them.
        FallenRecord lost = null;
        foreach (FallenRecord one in GameSession.Here.Fallen)
        {
            lost = one.Resident == person ? one : lost;
        }

        if (lost != null)
        {
            var carried = new List<string>();
            foreach (string id in lost.Marks)
            {
                MarkDefinition mark = ResidentMarks.Find(id);
                if (mark != null)
                {
                    carried.Add(mark.DisplayName);
                }
            }

            if (carried.Count > 0)
            {
                entry.Details.Add(new HavenDetail("They carried", string.Join(", ", carried)));
            }

            string kit = string.Join(", ", new[] { lost.KitWeapon, lost.KitBody }.Where(piece => !piece.IsEmpty).Select(piece => piece.DisplayName));
            if (kit.Length > 0)
            {
                entry.Details.Add(new HavenDetail("Waiting in their house", kit));
            }

            List<string> missing = GameSession.Here.Residents.Where(other => other.Resident != null && other.FeelingUntil(ResidentSpirits.LostFeeling + person.Id) >= GameSession.Here.DaysPassed)
                .Select(other => other.Resident.DisplayName).ToList();
            if (missing.Count > 0)
            {
                entry.Details.Add(new HavenDetail("Missed by", string.Join(", ", missing)));
            }
        }

        // Their own trades (whose building may be learned): any known trade is open to anyone now, so JobsOpenTo would list others'.
        List<JobDefinition> jobs = person.Jobs.Where(one => one != null && (one.Workplace == null || BuildingGate.MayLearn(one.Workplace))).ToList();
        if (jobs.Count > 0)
        {
            entry.Details.Add(new HavenDetail("What they would bring",
                string.Join("\n\n", jobs.Select(one => $"<b>{one.DisplayName}</b>\n{JobText(one)}"))));
        }

        return entry;
    }

    private static string JobText(JobDefinition job)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(job.Description)) parts.Add(job.Description);
        string bonus = job.DescribeBonus();
        bool alreadySaid = job.Description != null && job.Description.IndexOf(bonus, System.StringComparison.OrdinalIgnoreCase) >= 0;
        if (bonus.Length > 0 && !alreadySaid) parts.Add(char.ToUpperInvariant(bonus[0]) + bonus.Substring(1) + ".");
        string taught = string.Join(", ", job.TeachesBuildings.Where(b => b != null).Select(b => b.DisplayName)
            .Concat(job.TeachesRecipes.Where(r => r != null).Select(r => r.DisplayName)));
        if (taught.Length > 0) parts.Add($"Teaches: {taught}.");
        return string.Join("\n", parts);
    }

    private static string WorkplaceText(JobDefinition job)
    {
        if (job.Workplace == null)
        {
            return null;
        }

        return BuildingObject.CountStanding(job.Workplace) > 0
            ? $"At the {job.Workplace.DisplayName}."
            : $"Needs a {job.Workplace.DisplayName}: none stands yet.";
    }
}
