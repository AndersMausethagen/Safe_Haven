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
    /// <summary>The commands on <paramref name="target"/>, the default first; empty for nothing.</summary>
    public static List<KeeperAction> For(KeeperTarget target, KeeperView view)
    {
        var actions = new List<KeeperAction>();
        if (view == null || !target.IsSet)
        {
            return actions;
        }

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
            Add(actions, "Eye", "Follow", "The view follows them", null, () => view.FollowPerson(resident.transform));
            Add(actions, "Lead", "Order", "Then click what they should do: a tree or rock, a scaffold, a workplace (or right-click it)",
                visiting ?? view.WhyNoOrder(), view.BeginOrder);
            Add(actions, "Book", "Page", "Their page: work, home, kit, friends", null, () => view.OpenTarget(target));
            return actions;
        }

        if (thing is HomePortal)
        {
            Add(actions, "Spark", "Open", "Plan a raid, the ward and the portal's tier", null, () => view.OpenTarget(target));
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
                Add(actions, building.Definition.Icon != null ? "House" : "Info", "Open", "Its window: what it makes, its upgrades and fittings", null,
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

    // The first added is the default; one added with first goes in front and is the default (a hurt building's repair).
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

        action.IsDefault = actions.Count == 0;
        actions.Add(action);
    }
}
