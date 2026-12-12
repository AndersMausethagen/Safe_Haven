using System.Collections.Generic;
using UnityEngine;

/// <summary>One command on a target in the Keeper's view: its picture and word, what it does in a sentence, why it can't be given now
/// (null when it can), whether it is the target's default (a right-click), and what it does.</summary>
public sealed class KeeperAction
{
    public string Icon;
    public string Word;
    public string Title;
    public string Why;
    public bool IsDefault;
    /// <summary>True for what gives nobody an order: looking (Follow, a window) and the player's own hands. It stays while the view is
    /// only for looking (KeeperView.IsLookOnly).</summary>
    public bool IsOwn;
    public System.Action Run;
    /// <summary>When set, the command is a pick of one of these (a row of portraits over the card, a page of the pad's radial: Docs/
    /// KeepersViewUX_2026-11-30.md step 6) rather than a deed of its own; Run is then unused.</summary>
    public List<KeeperChoice> Choices;
}

/// <summary>One of a command's picks: who to give the work to, which work to give, whom to send. A portrait (else an icon), a name, a
/// short line, a heart for work they love, why not (null when it can be picked), and what picking it does.</summary>
public sealed class KeeperChoice
{
    public Sprite Portrait;
    public string Icon;
    public string Name;
    public string Line;
    public bool Loved;
    public string Why;
    public System.Action Run;
}

/// <summary>
/// What can be done with a target from the Keeper's view (Docs/KeepersViewUX_2026-11-30.md, step 3, the user's "Clicking a command
/// button over for example will prompt a harvest command on a resource node or other relatable command to that object"): the commands
/// on its selection card, the first its default (a right-click, step 4). Each runs through KeeperView's own verbs (marks, rings, orders,
/// priorities, the building verbs), so costs, refusals and co-op rules stay where they were.
/// </summary>
public static class KeeperActions
{
    /// <summary>The commands on <paramref name="target"/>, the default first; empty for nothing. While the view is only for looking
    /// (KeeperViewSettings › Early) no orders are among them, only what looks and what the player's own hands do.</summary>
    public static List<KeeperAction> For(KeeperTarget target, KeeperView view)
    {
        if (view == null || !target.IsSet)
        {
            return new List<KeeperAction>();
        }

        List<KeeperAction> actions = All(target, view);
        if (view.IsLookOnly)
        {
            actions.RemoveAll(action => !action.IsOwn);
            if (!actions.Exists(action => action.IsDefault) && actions.Count > 0)
            {
                actions[0].IsDefault = true; // the default was an order: the first left is
            }
        }

        return actions;
    }

    private static List<KeeperAction> All(KeeperTarget target, KeeperView view)
    {
        var actions = new List<KeeperAction>();

        string visiting = HavenVisit.IsVisiting ? "Your friend's Haven is theirs to run." : null;
        ResidentNpc person = view.PickedPerson;
        if (target.IsNode)
        {
            string what = target.NodeKind == RingKind.Quarry ? "rock" : "tree";
            bool marked = target.Ring != null && target.Ring.IsMark;
            if (marked)
            {
                Add(actions, "Cross", "Unmark", $"Take the mark off this {what}", visiting, () => view.RemoveRing(target.Ring));
            }
            else if (target.Ring == null)
            {
                Add(actions, "Pencil", target.NodeKind == RingKind.Quarry ? "Quarry" : "Fell",
                    $"Mark this {what}: a {(target.NodeKind == RingKind.Quarry ? "mason" : "woodcutter")} takes it, or anyone free",
                    visiting, () => view.MarkNode(target));
                Add(actions, target.NodeKind == RingKind.Quarry ? "Pickaxe" : "Axe", "Ring",
                    target.NodeKind == RingKind.Quarry ? "A quarry ring round this rock and those near it" : "A felling ring round this tree and those near it",
                    visiting ?? KeeperView.WhyNoRing(target.NodeKind), () => view.RingHere(target.NodeKind, target.At));
            }

            if (person != null && person.Resident != null)
            {
                Add(actions, "Lead", "Send", $"Send {person.Resident.DisplayName} to take this {what} now", visiting ?? view.WhyNoOrder(), () => view.SendPickedTo(target));
            }

            AddChoices(actions, "Lead", "Who…", $"Pick who takes this {what} now: those of the trade first, then whoever is free", visiting,
                SendChoices(target, view));
            return actions;
        }

        if (target.IsPost)
        {
            int index = target.PostIndex;
            string guard = GuardPosts.GuardFor(GameSession.Here, index);
            Add(actions, "Cross", "Remove", guard != null ? $"Take this post away: {guard} stands elsewhere when called out" : "Take this post away",
                visiting, () => view.RemovePost(index));
            return actions;
        }

        if (target.IsRing)
        {
            RingOrder ring = target.Ring;
            Add(actions, "Cross", ring.IsMark ? "Unmark" : "Remove", ring.IsMark ? "Take this mark off" : "Take this ring away: its workers go back to their own work",
                visiting, () => view.RemoveRing(ring));
            if (!ring.IsMark)
            {
                Add(actions, KeeperHud.PriorityIcon(WorkRules.Next(ring.Priority)), "Priority", $"Now {WorkRules.NameOf(ring.Priority)}: walks Normal, High, Now, Low",
                    visiting, () => view.CyclePriority(target));
            }

            return actions;
        }

        Component thing = target.Thing;
        if (thing is ResidentNpc resident)
        {
            AddOwn(actions, "Eye", "Follow", "The view follows them", null, () => view.FollowPerson(resident.transform));
            Add(actions, "Lead", "Order", "Then click what they should do: a tree or rock, a scaffold, a workplace (or right-click it)",
                visiting ?? view.WhyNoOrder(), view.BeginOrder);
            AddOwn(actions, "Book", "Page", "Their page: work, home, kit, friends", null, () => view.OpenTarget(target));
            // Their work from here, as from their page (HavenPeople's Work as and Pause their work).
            AddChoices(actions, "Hammer", "Job…", "Give them other work: the trades open to them, the ones they love marked", visiting, JobChoices(resident));
            ResidentRecord record = resident.Resident != null ? GameSession.Here.Find(resident.Resident) : null;
            if (record != null && record.Job != null)
            {
                Add(actions, record.PausedByPlayer ? "Return" : "Hourglass", record.PausedByPlayer ? "Resume" : "Pause",
                    record.PausedByPlayer ? "Back to their work" : "Let them rest from their work until you say so", visiting,
                    () => HavenDecisions.Do("resident.pause", record.Resident.Id));
            }

            return actions;
        }

        // The player's own character (PlayerKeeperWork): help out, wait, go to the middle of the view, follow.
        if (thing is PlayerKeeperWork self)
        {
            bool helping = self.Doing == PlayerKeeperWork.Mode.Help;
            AddOwn(actions, "Hammer", "Help", "Raise scaffolds, mend what was ordered and plant saplings, as the builders do",
                helping ? "Helping out already." : null, self.HelpOut);
            AddOwn(actions, "Stay", "Stay", "Finish what you are at, then wait where you stand", self.Doing == PlayerKeeperWork.Mode.Stay ? "Waiting already." : null, self.Stay);
            AddOwn(actions, "Lead", "Go", "Walk to the middle of the view and wait there", null, () => self.GoTo(view.ViewMiddle));
            AddOwn(actions, "Eye", "Follow", "The view follows you", null, () => view.FollowThing(self.transform));
            return actions;
        }

        if (thing is Horse horse)
        {
            AddOwn(actions, "Eye", "Follow", "The view follows it", null, () => view.FollowThing(horse.transform));
            return actions;
        }

        if (thing is Haulable cart)
        {
            AddOwn(actions, "Eye", "Follow", "The view follows it", null, () => view.FollowThing(cart.transform));
            return actions;
        }

        if (thing is BoundaryStone)
        {
            Add(actions, "Flag", "Lands", "The Haven's lands: what each holds, gives and asks, and the parties sent there", null, view.OpenLands);
            return actions;
        }

        if (thing is HomePortal)
        {
            AddOwn(actions, "Spark", "Open", "Plan a raid, the ward and the portal's tier", null, () => view.OpenTarget(target));
            int hurt = BuildingRepairs.NeedingRepair().Count;
            if (hurt > 0)
            {
                Add(actions, "Heart", "Repair all", $"Order every repair ({hurt}), paid from the chests; the builders mend them over time", visiting,
                    () => view.RepairAll());
            }

            return actions;
        }

        if (thing is BuildingObject building && building.Definition != null)
        {
            building.TryGetComponent(out Construction construction);
            string change = KeeperView.WhyNoBuildingChange();
            bool site = construction != null && (construction.IsPlan || construction.IsBuilding || construction.IsRepairing);
            if (site)
            {
                WorkPriority now = GameSession.Here.ScaffoldPriority(building.Id);
                Add(actions, KeeperHud.PriorityIcon(WorkRules.Next(now)), "Priority", $"Now {WorkRules.NameOf(now)}: walks Normal, High, Now, Low",
                    visiting, () => view.CyclePriority(target));
            }
            else
            {
                AddOwn(actions, building.Definition.Icon != null ? "House" : "Info", "Open", "Its window: what it makes, its upgrades and fittings", null,
                    () => view.OpenTarget(target));
            }

            if (construction != null && construction.CanOrderRepair)
            {
                construction.RepairCost(out List<ResourceAmount> resources, out List<ItemAmount> items);
                bool affordable = view.Player == null || MaterialPool.For(view.Player.gameObject).CanAfford(resources, items, out _);
                // Each material as held/needed, green or red (KeeperHud.RepairNeeds); the reason under it kept short (it is drawn red).
                Add(actions, "Heart", "Repair", $"Needs {KeeperHud.RepairNeeds(construction)}",
                    visiting ?? (affordable ? null : "Not enough in the chests"), () => view.RepairTarget(target), first: true);
            }

            if (construction != null && construction.CanUpgrade)
            {
                Add(actions, "Star", "Upgrade", "What the next tier costs and brings", visiting ?? change, () => view.UpgradeTarget(target));
            }

            // The keeper's rule for the defences, from any wall piece, gate or trap: mended at dawn from the chests, or left for an order
            // (KeeperRules, WallMending). One switch for the whole Haven.
            if (WallMending.Covers(building.Definition))
            {
                bool mending = KeeperRules.IsOn(GameSession.Here, KeeperRules.MendWalls);
                Add(actions, "Sun", mending ? "Mend: on" : "Mend: off",
                    $"{KeeperRules.Words(KeeperRules.MendWalls, mending)}. Click: {(mending ? "leave them for your own order" : "mend them each dawn")}",
                    visiting, () => HavenDecisions.Do("keeper.rule", KeeperRules.MendWalls));
            }

            // Its worker, from the building itself (the feature research of 2026-11-30: Against the Storm's, Manor Lords' slots; only
            // through the person was Gord's way): who works here, or one click gives the work to whoever is best at it.
            if (!site)
            {
                ResidentNpc worker = KeeperView.WorkerAt(building);
                if (worker != null && worker.Resident != null)
                {
                    Add(actions, "Lead", "Worker", $"{worker.Resident.DisplayName} works here: follow them", null,
                        () => view.FollowPerson(worker.transform));
                }
                else
                {
                    List<(ResidentRecord record, JobDefinition job)> could = KeeperView.WorkersFor(building);
                    if (could.Count > 0)
                    {
                        (ResidentRecord best, JobDefinition job) = could[0];
                        Add(actions, "Lead", "Assign", $"Give the work here to {best.Resident.DisplayName}, the best at it ({job.DisplayName})",
                            visiting, () => view.AssignWorker(building, best.Resident, job));
                    }
                }

                // Who works here, picked from their portraits (Against the Storm's worker slot): those who love the work first, then
                // the most skilled, then whoever is idle; with someone here, a way to free the place too.
                List<KeeperChoice> workers = WorkerChoices(building, worker, view);
                if (workers.Count > 0)
                {
                    AddChoices(actions, "Lead", worker != null ? "Swap…" : "Assign…",
                        worker != null ? "Give the work here to someone else, or free the place" : "Pick who works here", visiting, workers);
                }
            }

            // Errands: someone walks to water a dry field now, or to carry a bench's finished work to the chests (ResidentLife).
            if (!site && building.TryGetComponent(out CraftingStation station))
            {
                StationQueue work = GameSession.Here.Workshops.Find(station.Id);
                if (work != null && station.Type == CraftingStationType.Farm && Fields.WantsWater(work, FarmSettings.Current))
                {
                    Add(actions, "Drop", "Water", "Send someone to water it now", visiting, () => view.SendOnErrand(building, water: true));
                }

                if (work != null && (WorkerProduction.HasWorkToTakeBack(work) || WorkerProduction.HasSuppliesToTakeBack(work)))
                {
                    Add(actions, "Bags", "Bring in", "Send someone to carry what waits here to the chests", visiting,
                        () => view.SendOnErrand(building, water: false));
                }
            }

            // A chest's one rule: kept as it is (the Store key and put-away pass it over) or filled as any (StashChest.SkipsStore).
            if (!site && building.TryGetComponent(out StashChest chest) && chest.IsStanding)
            {
                Add(actions, "Lock", chest.SkipsStore ? "Let fill" : "Keep as is",
                    chest.SkipsStore ? "The Store key fills it again" : "The Store key passes it over: for a chest kept for one purpose", visiting,
                    () =>
                    {
                        chest.SkipsStore = !chest.SkipsStore;
                        GameMessages.Post(chest.SkipsStore ? "The Store key passes this chest over now." : "The Store key fills this chest again.", MessageKind.Info);
                    });
            }

            StationQueue queue = KeeperReadouts.QueueOf(building);
            if (!site && queue != null && KeeperReadouts.WorkerAt(queue) != null)
            {
                Add(actions, KeeperHud.PriorityIcon(WorkRules.Next(queue.Rules.Priority)), "Priority",
                    $"Its work now {WorkRules.NameOf(queue.Rules.Priority)}: walks Normal, High, Now, Low", visiting, () => view.CyclePriority(target));
            }

            if (person != null && person.Resident != null)
            {
                Add(actions, "Lead", "Send", $"Send {person.Resident.DisplayName} here: to raise or repair it, or to take its work", visiting ?? view.WhyNoOrder(),
                    () => view.SendPickedTo(target));
            }

            // One's own hands, sent from above (PlayerKeeperWork): a scaffold paid or one they can pay for, an ordered repair.
            if (construction != null && view.PlayerWork != null && view.Player != null
                && (construction.WantsHands || (construction.IsBuilding && construction.CanWork(view.Player.gameObject, out _))))
            {
                Construction raise = construction;
                AddOwn(actions, "Hammer", "You", construction.IsRepairing ? "Go and mend it with your own hands" : "Go and raise it with your own hands",
                    visiting, () => view.SendPlayerTo(raise));
            }

            if (construction != null && (construction.IsBuilding || construction.IsRepairing) && construction.Paid)
            {
                AddChoices(actions, "Lead", "Who…", construction.IsRepairing ? "Pick who mends it now" : "Pick who raises it now", visiting,
                    SendChoices(target, view));
            }

            if (!site)
            {
                Add(actions, "Hammer", "Another", $"Build another {building.Definition.DisplayName}", change, () => view.BuildAnother(building));
            }

            Add(actions, "Wheel", "Move", "Lift it and set it down somewhere else", change, view.MoveBuilding);
            Add(actions, "Return", "Take down", "Take it down (asked first): everything it cost comes back", change, view.TakeDownBuilding);
            return actions;
        }

        return actions;
    }

    /// <summary>The default of <paramref name="target"/> (the first command that can be given), or null.</summary>
    public static KeeperAction Default(KeeperTarget target, KeeperView view)
    {
        foreach (KeeperAction action in For(target, view))
        {
            if (action.IsDefault)
            {
                return action;
            }
        }

        return null;
    }

    // A pick of one of several (a row of portraits, a radial's page); left out when there is nothing to pick.
    private static void AddChoices(List<KeeperAction> actions, string icon, string word, string title, string why, List<KeeperChoice> choices)
    {
        if (choices == null || choices.Count == 0)
        {
            return;
        }

        Add(actions, icon, word, title, why, null);
        // A pick is never the default: a right-click or a pad tap on it did nothing while the hint offered it (review 2026-12-01).
        // The command after it takes the default then.
        KeeperAction pick = actions[actions.Count - 1];
        pick.Choices = choices;
        pick.IsDefault = false;
    }

    /// <summary>Who could work at <paramref name="building"/>, best first (loves the work, then their level in it, then idle now), and
    /// with someone working there (<paramref name="worker"/>), "Free the place" last.</summary>
    public static List<KeeperChoice> WorkerChoices(BuildingObject building, ResidentNpc worker, KeeperView view)
    {
        var choices = new List<KeeperChoice>();
        List<(ResidentRecord record, JobDefinition job)> could = KeeperView.WorkersFor(building);
        could.Sort((a, b) =>
        {
            int byLove = Love(b.record, b.job).CompareTo(Love(a.record, a.job));
            if (byLove != 0)
            {
                return byLove;
            }

            int byLevel = Level(b.record, b.job).CompareTo(Level(a.record, a.job));
            return byLevel != 0 ? byLevel : Idle(b.record).CompareTo(Idle(a.record));
        });

        foreach ((ResidentRecord record, JobDefinition job) in could)
        {
            ResidentDefinition who = record.Resident;
            JobDefinition offered = job;
            choices.Add(new KeeperChoice
            {
                Portrait = who.Portrait,
                Name = who.DisplayName,
                Line = $"{offered.DisplayName}, level {Level(record, offered)} · now {Now(record)}",
                Loved = Love(record, offered) > 0,
                Run = () => view.AssignWorker(building, who, offered),
            });
        }

        if (worker != null && worker.Resident != null)
        {
            ResidentDefinition who = worker.Resident;
            choices.Add(new KeeperChoice
            {
                Icon = "Cross",
                Name = "Free the place",
                Line = $"{who.DisplayName} leaves this work and helps where needed",
                Run = () => view.FreeWorker(building, who),
            });
        }

        return choices;
    }

    /// <summary>The work open to <paramref name="resident"/> (the trades the Haven knows, with room), those they love and are best at
    /// first; their own work left out.</summary>
    public static List<KeeperChoice> JobChoices(ResidentNpc resident)
    {
        var choices = new List<KeeperChoice>();
        ResidentRecord record = resident != null && resident.Resident != null ? GameSession.Here.Find(resident.Resident) : null;
        if (record == null)
        {
            return choices;
        }

        var jobs = new List<JobDefinition>();
        foreach (JobDefinition job in GameSession.Here.JobsOpenTo(resident.Resident))
        {
            if (job != null && job != record.Job)
            {
                jobs.Add(job);
            }
        }

        jobs.Sort((a, b) =>
        {
            int byLove = Love(record, b).CompareTo(Love(record, a));
            return byLove != 0 ? byLove : Level(record, b).CompareTo(Level(record, a));
        });

        foreach (JobDefinition job in jobs)
        {
            JobDefinition offered = job;
            ResidentDefinition who = resident.Resident;
            choices.Add(new KeeperChoice
            {
                Portrait = offered.Workplace != null ? offered.Workplace.Icon : null,
                Icon = "Hammer",
                Name = offered.DisplayName,
                Line = (offered.Workplace != null ? $"At the {offered.Workplace.DisplayName} · " : "") + $"level {Level(record, offered)}",
                Loved = Love(record, offered) > 0,
                Run = () => ResidentNpc.GiveJob(who, offered, Player.Current != null ? Player.Current.gameObject : null),
            });
        }

        return choices;
    }

    /// <summary>Whom to send to <paramref name="target"/> now (a tree, a rock, a scaffold or a repair): those whose trade it is first, then
    /// whoever is free, then the rest; not anyone away.</summary>
    public static List<KeeperChoice> SendChoices(KeeperTarget target, KeeperView view)
    {
        var choices = new List<KeeperChoice>();
        if (view == null || HavenVisit.IsVisiting)
        {
            return choices;
        }

        // One's own hands first, for a scaffold or a repair (PlayerKeeperWork).
        Construction raising = target.Thing is BuildingObject site && site.TryGetComponent(out Construction under)
            && (under.WantsHands || (under.IsBuilding && view.Player != null && under.CanWork(view.Player.gameObject, out _))) ? under : null;
        if (raising != null && view.PlayerWork != null)
        {
            choices.Add(new KeeperChoice
            {
                Icon = "Hammer",
                Name = "You",
                Line = $"your own hands · now {view.PlayerWork.Words.ToLowerInvariant()}",
                Run = () => view.SendPlayerTo(raising),
            });
        }

        WorkerSettings settings = WorkerSettings.Current;
        var people = new List<(ResidentNpc npc, ResidentRecord record, int score)>();
        foreach (ResidentLife life in ResidentLife.All)
        {
            if (life == null || !life.TryGetComponent(out ResidentNpc npc) || npc.Resident == null)
            {
                continue;
            }

            ResidentRecord record = GameSession.Here.Find(npc.Resident);
            if (record == null || record.IsAway)
            {
                continue;
            }

            bool trade = target.IsNode ? RingWork.Works(record, target.NodeKind, settings) : IsBuilder(record);
            int score = (trade ? 2 : 0) + (life.FreeForSharedWork() ? 1 : 0);
            people.Add((npc, record, score));
        }

        people.Sort((a, b) => b.score.CompareTo(a.score));
        foreach ((ResidentNpc npc, ResidentRecord record, int score) in people)
        {
            ResidentNpc sent = npc;
            choices.Add(new KeeperChoice
            {
                Portrait = npc.Resident.Portrait,
                Name = npc.Resident.DisplayName,
                Line = (score >= 2 ? "Their trade · " : "") + $"now {Now(record)}",
                Run = () => view.SendTo(sent, target),
            });
        }

        return choices;
    }

    private static bool IsBuilder(ResidentRecord record)
    {
        foreach (JobDefinition job in HomeLifeSettings.Current != null ? HomeLifeSettings.Current.Builders : System.Array.Empty<JobDefinition>())
        {
            if (job != null && record.Job == job)
            {
                return true;
            }
        }

        return false;
    }

    private static int Love(ResidentRecord record, JobDefinition job) =>
        job != null && job.Skill != null ? (int)ResidentTalents.PassionOf(record, job.Skill) : 0;

    private static int Level(ResidentRecord record, JobDefinition job) =>
        ResidentTalents.LevelOf(record, job != null && job.Skill != null ? job.Skill : ResidentTalents.JobSkill(record));

    private static int Idle(ResidentRecord record)
    {
        ResidentLife life = record != null ? ResidentLife.Of(record.Resident) : null;
        return life != null && life.FreeForSharedWork() ? 1 : 0;
    }

    // What they are about now, in a few words (the people column's line).
    private static string Now(ResidentRecord record)
    {
        ResidentLife life = record != null ? ResidentLife.Of(record.Resident) : null;
        if (life == null || !life.TryGetComponent(out ResidentNpc npc))
        {
            return record != null && record.IsAway ? "away" : "elsewhere";
        }

        string fact = KeeperHud.FactOf(npc);
        int dot = fact.IndexOf(" · ", System.StringComparison.Ordinal);
        return dot >= 0 ? fact.Substring(dot + 3) : fact;
    }

    // The first added is the default; one added with first goes in front and is the default (a hurt building's repair).
    private static void AddOwn(List<KeeperAction> actions, string icon, string word, string title, string why, System.Action run)
    {
        Add(actions, icon, word, title, why, run);
        actions[actions.Count - 1].IsOwn = true;
    }

    private static void Add(List<KeeperAction> actions, string icon, string word, string title, string why, System.Action run, bool first = false)
    {
        var action = new KeeperAction { Icon = icon, Word = word, Title = title, Why = why, Run = run };
        if (first)
        {
            foreach (KeeperAction other in actions)
            {
                other.IsDefault = false;
            }

            action.IsDefault = true;
            actions.Insert(0, action);
            return;
        }

        // The first that can be run is the default (a pick before it isn't one).
        action.IsDefault = run != null && !actions.Exists(other => other.IsDefault);
        actions.Add(action);
    }
}
