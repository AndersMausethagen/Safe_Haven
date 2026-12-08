using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Every building in the game as Safe Haven stands with it, for the Haven window: what stands (level, what it is doing, what the
/// next upgrade asks), what could be built now, and what isn't unlocked yet and how to unlock it. The ward's own upgrades lead the list.
/// </summary>
public static class HavenBuildings
{
    public const string StandingShelf = "Standing";
    public const string ReadyShelf = "Ready to build";
    public const string LockedShelf = "Not unlocked yet";
    private const int MostNamed = 5;

    /// <summary>The buildings as the player's knowledge and the loaded scene have them. A null placer: no buttons.</summary>
    public static List<HavenShelf> Read(PlayerCrafting crafting, MaterialPool pool, IContentTeachers teachers, BuildPlacer builder)
    {
        var standing = new HavenShelf(StandingShelf);
        var ready = new HavenShelf(ReadyShelf);
        var locked = new HavenShelf(LockedShelf);
        HavenEntry ward = WardEntry(pool);
        if (ward != null)
        {
            standing.Entries.Add(ward);
        }

        ILookup<BuildingDefinition, BuildingObject> placed = BuildingObject.Active
            .Where(building => building.Definition != null && building.Definition.Faction == Faction.Player)
            .ToLookup(building => building.Definition);
        IEnumerable<BuildingDefinition> known = crafting != null ? crafting.Buildings.Where(b => b != null && b.ShowInBuildMenu && BuildingUnlocks.OathSworn(b)) : Enumerable.Empty<BuildingDefinition>();
        foreach (BuildingDefinition building in known.Union(placed.Select(group => group.Key)).OrderBy(b => b.SortOrder).ThenBy(b => b.DisplayName))
        {
            if (placed.Contains(building))
            {
                standing.Entries.Add(StandingEntry(building, placed[building].ToList(), crafting, pool, builder));
            }
            else if (crafting != null && crafting.IsKnown(building) && BuildingUnlocks.IsOpen(building))
            {
                ready.Entries.Add(ReadyEntry(building, pool, builder));
            }
            else
            {
                locked.Entries.Add(LockedEntry(building, crafting, pool, teachers));
            }
        }

        return new List<HavenShelf> { standing, ready, locked };
    }

    private static HavenEntry StandingEntry(BuildingDefinition building, List<BuildingObject> placed, PlayerCrafting crafting, MaterialPool pool, BuildPlacer builder)
    {
        int up = 0;
        int scaffolds = 0;
        int ruins = 0;
        int plans = 0;
        int highest = 0;
        int canUpgrade = 0;
        Construction next = null;
        foreach (BuildingObject one in placed)
        {
            if (!one.TryGetComponent(out Construction construction))
            {
                up++;
                highest = Mathf.Max(highest, 1);
                continue;
            }

            if (construction.IsStanding)
            {
                up++;
                highest = Mathf.Max(highest, construction.Level);
            }

            if (construction.IsPlan)
            {
                plans++;
            }
            else if (construction.IsBuilding && !construction.Paid)
            {
                ruins++;
            }
            else if (construction.IsBuilding)
            {
                scaffolds++;
            }
            else if (construction.CanUpgrade)
            {
                canUpgrade++;
                next = next == null || construction.Level < next.Level ? construction : next;
            }
        }

        int hurt = BuildingRepairs.Damaged().Count(health => health.TryGetComponent(out BuildingObject one) && one.Definition == building);
        // Repairs: ordered here, mended over time (Construction's repair).
        List<Construction> toRepair = placed.Select(one => one.TryGetComponent(out Construction c) ? c : null).Where(c => c != null && c.CanOrderRepair).ToList();
        int mending = placed.Count(one => one.TryGetComponent(out Construction c) && c.IsRepairing);
        string doing = WhatItIsDoing(placed, out bool stalled);
        var notes = new List<string>();
        if (ruins > 0) notes.Add(ruins == 1 && placed.Count == 1 ? "In ruins" : $"{ruins} in ruins");
        if (scaffolds > 0) notes.Add(scaffolds == 1 && placed.Count == 1 ? "Being built" : $"{scaffolds} being built");
        if (plans > 0) notes.Add(plans == 1 && placed.Count == 1 ? "Planned" : $"{plans} planned");
        if (mending > 0) notes.Add(mending == 1 && placed.Count == 1 ? "Being repaired" : $"{mending} being repaired");
        if (hurt - mending > 0) notes.Add(hurt - mending == 1 && placed.Count == 1 ? "Damaged" : $"{hurt - mending} damaged");
        if (doing != null) notes.Add(doing);
        string level = building.MaxLevel > 1 && up > 0 ? $"Level {highest} of {building.MaxLevel}" : up > 0 ? "Built" : "";
        string line = string.Join(", ", new[] { level }.Concat(notes).Where(part => part.Length > 0));
        // The row's badge says the level ("2/5"): its line keeps to what else there is (the UI review of 2026-12-07: "Level 2 of 5"
        // beside "2/5" said it twice). The detail keeps the whole line.
        bool badged = building.MaxLevel > 1 && up > 0;
        string rowLine = badged ? string.Join(", ", notes.Where(part => part.Length > 0)) : line;

        var entry = new HavenEntry
        {
            Key = building,
            Name = placed.Count > 1 ? $"{building.DisplayName} ×{placed.Count}" : building.DisplayName,
            Icon = building.Icon,
            Line = rowLine,
            Badge = building.MaxLevel > 1 && up > 0 ? $"{highest}/{building.MaxLevel}" : "",
            State = ruins > 0 || hurt > 0 || stalled ? HavenEntryState.Attention : scaffolds > 0 || plans > 0 || doing != null ? HavenEntryState.Working : HavenEntryState.Good,
            Status = line,
            Description = building.Description,
        };

        if (building.MaxLevel > 1)
        {
            entry.Details.Add(new HavenDetail("Levels", LevelList(building, highest)));
        }

        if (next != null)
        {
            BuildingLevel upgrade = building.UpgradeTo(next.Level + 1);
            string who = placed.Count > 1 ? $" ({canUpgrade} can)" : "";
            entry.Details.Add(new HavenDetail($"Next: Tier {Tiers.ToRoman(next.Level + 1)}, {upgrade.title}{who}", WhatTierBrings(building, next.Level + 1, upgrade, crafting), LevelCosts(upgrade, pool)));
        }
        else if (up > 0 && building.MaxLevel > 1 && highest >= building.MaxLevel)
        {
            entry.Details.Add(new HavenDetail("Next", "It has reached its highest level."));
        }

        GameObject player = crafting != null ? crafting.gameObject : null;
        if (toRepair.Count > 0 && player != null)
        {
            var hurtOnes = toRepair.Select(c => c.GetComponent<Damageable>()).ToList();
            BuildingRepairs.Cost(hurtOnes, BuildingRepairs.CurrentShare, out List<ResourceAmount> owedResources, out List<ItemAmount> owedItems);
            bool affordable = pool == null || pool.CanAfford(owedResources, owedItems);
            entry.Details.Insert(0, new HavenDetail(toRepair.Count == 1 ? "Repair" : $"Repair {toRepair.Count}",
                "Builders mend it over time once it is ordered, or hold the hammer key at it yourself.", Costs(owedResources, owedItems, pool)));
            List<Construction> chosen = toRepair;
            entry.Actions.Add(new HavenAction(!affordable ? "Not enough to repair" : toRepair.Count == 1 ? "Repair" : $"Repair {toRepair.Count}",
                () => OrderRepairs(chosen, player), affordable && !HavenVisit.IsVisiting, closesWindow: false));
        }

        if (next != null && player != null)
        {
            Construction chosen = next;
            next.Cost(out IReadOnlyList<ResourceAmount> resources, out IReadOnlyList<ItemAmount> items);
            bool affordable = pool == null || pool.CanAfford(resources, items);
            bool open = BuildingUnlocks.IsOpen(building.UpgradeTo(next.Level + 1));
            entry.Actions.Add(new HavenAction(!open ? "Not open yet" : affordable ? "Upgrade" : "Not enough materials", () => chosen.TryOrderUpgrade(player), open && affordable, closesWindow: false));
            // What it still needs, marked as wanted wherever it is found (WantedAtHome).
            int tier = next.Level + 1;
            bool tracked = GameSession.Progress.IsTracked(WantedAtHome.BuildingKey(building, tier));
            entry.Actions.Add(new HavenAction(tracked ? "Stop tracking" : "Track", () => WantedAtHome.Toggle(building, tier), true, closesWindow: false, primary: false));
        }
        else if (builder != null && crafting != null && crafting.IsKnown(building))
        {
            AddBuildAction(entry, building, pool, builder, "Build another");
        }

        // A scaffold, a ruin or a repair first: that is where the player is wanted.
        BuildingObject target = placed.FirstOrDefault(one => one.TryGetComponent(out Construction construction) && (construction.IsBuilding || construction.IsRepairing || construction.CanOrderRepair)) ?? placed[0];
        HavenTravel.AddGoTo(entry, target.transform);
        return entry;
    }

    // Orders the repairs of several of a kind, each paid in turn as far as the materials go.
    private static void OrderRepairs(List<Construction> buildings, GameObject player)
    {
        if (buildings.Count == 1)
        {
            buildings[0].TryOrderRepair(player);
            return;
        }

        int ordered = buildings.Count(construction => construction != null && construction.TryOrderRepair(player, quiet: true));
        GameMessages.Post(ordered == 0 ? "Not enough materials for any of the repairs."
            : $"{ordered} repair{(ordered == 1 ? "" : "s")} ordered. Builders will mend them, or hold {{key:Hammer}} at one yourself.",
            ordered == 0 ? MessageKind.Warning : MessageKind.Gain);
    }

    private static HavenEntry ReadyEntry(BuildingDefinition building, MaterialPool pool, BuildPlacer builder)
    {
        var entry = new HavenEntry
        {
            Key = building,
            Name = building.DisplayName,
            Icon = building.Icon,
            Line = BuildCostText(building),
            Badge = building.Renown > 0 ? $"+{building.Renown}" : "",
            State = HavenEntryState.Ready,
            Status = building.Renown > 0 ? $"Not built yet. Brings {building.Renown} renown." : "Not built yet.",
            Description = building.Description,
        };
        entry.Details.Add(new HavenDetail("Cost", "", BuildCosts(building, pool)));
        if (builder != null)
        {
            AddBuildAction(entry, building, pool, builder, "Build");
        }

        return entry;
    }

    private static HavenEntry LockedEntry(BuildingDefinition building, PlayerCrafting crafting, MaterialPool pool, IContentTeachers teachers)
    {
        // Learned but waiting on another building: what stands in the way is the building, not the knowledge.
        string how = crafting != null && crafting.IsKnown(building) ? BuildingUnlocks.Missing(building) : HowToUnlock(building, pool, teachers);
        string missing = BuildingUnlocks.Missing(building);
        if (missing.Length > 0 && !how.Contains(missing))
        {
            how = $"{how} {missing}";
        }

        var entry = new HavenEntry
        {
            Key = building,
            Name = building.DisplayName,
            Icon = building.Icon,
            Line = how,
            State = HavenEntryState.Locked,
            Status = "Not unlocked yet",
            Description = building.Description,
        };
        entry.Details.Add(new HavenDetail("How to unlock it", how));
        entry.Details.Add(new HavenDetail("It will cost", "", BuildCosts(building, pool)));
        return entry;
    }

    /// <summary>What a building's teachers ask: a job someone can take, or a blueprint to find and use.</summary>
    public static string HowToUnlock(BuildingDefinition building, MaterialPool pool, IContentTeachers teachers)
    {
        var ways = new List<string>();
        if (teachers != null)
        {
            foreach (ResidentDefinition resident in teachers.Residents)
            {
                if (resident == null)
                {
                    continue;
                }

                foreach (JobDefinition job in resident.Jobs)
                {
                    if (job != null && job.TeachesBuildings.Contains(building))
                    {
                        ways.Add(GameSession.Here.HasResident(resident)
                            ? $"Give {resident.DisplayName} the {job.DisplayName} job."
                            : $"Bring {resident.DisplayName} home: the {job.DisplayName} knows how.");
                    }
                }
            }

            foreach (ItemDefinition item in teachers.Items)
            {
                if (item != null && item.TeachesBuildings.Contains(building))
                {
                    ways.Add(pool != null && pool.Have(item) > 0
                        ? $"You have the {item.DisplayName}. Use it from your bag."
                        : $"Find the {item.DisplayName}.");
                }
            }
        }

        return ways.Count > 0 ? string.Join(" ", ways) : "Nobody here knows how yet.";
    }

    private static void AddBuildAction(HavenEntry entry, BuildingDefinition building, MaterialPool pool, BuildPlacer builder, string label)
    {
        bool affordable = pool == null || pool.CanAfford(building.ConstructionCost, building.ConstructionItems);
        // As the build menu: short of it, one that takes work is laid out as a plan.
        bool plan = !affordable && BuildPlacer.CanPlan(building);
        entry.Actions.Add(new HavenAction(affordable ? label : plan ? "Lay out a plan" : "Not enough materials", () => builder.Place(building), affordable || plan));
    }

    // The ward isn't a building of its own: it grows at the portal, and that is an upgrade like any other.
    private static HavenEntry WardEntry(MaterialPool pool)
    {
        SettlementSettings settings = SettlementSettings.Current;
        if (settings == null || settings.WardLevels.Count == 0)
        {
            return null;
        }

        int level = GameSession.Here.WardLevel;
        int most = settings.WardLevels.Count;
        string radius = HomePortal.Current != null ? $"{HomePortal.Current.WardRadius:0} m" : $"{settings.WardRadiusAt(level):0} m";
        var entry = new HavenEntry
        {
            Key = settings,
            Name = "Portal ward",
            Icon = UIStyle.Current.Icon("Spark"),
            IconTint = UIStyle.Current.AccentBright,
            Line = $"Level {level + 1} of {most + 1}, {radius}",
            Badge = $"{level + 1}/{most + 1}",
            State = HavenEntryState.Good,
            Status = $"The ward reaches {radius}.",
            Description = "Build anywhere in the Haven's meadows. The portal's ward keeps the ground nearest it safe at night: renown and strengthening it at the portal both widen it.",
        };
        if (HomePortal.Current != null)
        {
            HavenTravel.AddGoTo(entry, HomePortal.Current.transform);
        }

        if (level < most)
        {
            SettlementSettings.WardLevel next = settings.WardLevels[level];
            var costs = new List<HavenCost>();
            // Things first (Life Orbs: items since 2026-11-28), then essence.
            foreach (ItemAmount cost in next.items)
            {
                if (cost.Item != null)
                {
                    costs.Add(new HavenCost(cost.Item, cost.Item.Icon, cost.Item.DisplayName, pool != null ? pool.Have(cost.Item) : 0, cost.Amount));
                }
            }

            foreach (ResourceAmount cost in next.cost)
            {
                if (cost.Resource != null)
                {
                    costs.Add(new HavenCost(cost.Resource, cost.Resource.Icon, cost.Resource.DisplayName, pool != null ? pool.Have(cost.Resource) : 0, cost.Amount));
                }
            }

            entry.Details.Add(new HavenDetail("Next", $"{next.extraRadius:0} m wider. Strengthen it at the portal.", costs));
        }
        else
        {
            entry.Details.Add(new HavenDetail("Next", "The ward is as strong as the portal can make it."));
        }

        return entry;
    }

    // Production at a glance (UI gap F11, the UI review of 2026-12-07; Manor Lords' building rows say who works there and what holds it
    // up): who works the station, what it makes and how far, what waits behind it; or why it stands still (short of an input, its
    // output full), marked for attention; or what is ready to collect. Read through KeeperReadouts, which finds a queue and never makes
    // one by looking.
    private static string WhatItIsDoing(List<BuildingObject> placed, out bool stalled)
    {
        stalled = false;
        // A stall first, whichever of several it is at (one smithy making, the other short of wood: the short one is the news).
        foreach (BuildingObject one in placed)
        {
            StationQueue queue = KeeperReadouts.QueueOf(one);
            if (queue == null || queue.Current != null)
            {
                continue;
            }

            string why = KeeperReadouts.StationWhy(one, out BenchStall stall);
            if (why != null && (stall == BenchStall.Short || stall == BenchStall.Full))
            {
                // The row is short: "Tor: not enough Wood", not "Tor: waiting: not enough Wood" (the amber says it waits).
                stalled = true;
                return WhoAt(queue) + (why.StartsWith("waiting: ") ? why.Substring("waiting: ".Length) : why);
            }
        }

        foreach (BuildingObject one in placed)
        {
            StationQueue queue = KeeperReadouts.QueueOf(one);
            if (queue == null)
            {
                continue;
            }

            string who = WhoAt(queue);
            if (queue.Current != null)
            {
                int done = Mathf.Clamp(Mathf.FloorToInt(queue.Progress / queue.Current.CraftSeconds * 100f), 0, 99);
                int behind = queue.QueuedCount - 1;
                return $"{(who.Length > 0 ? who + "making" : "Making")} {queue.Current.DisplayName} {done}%" + (behind > 0 ? $", {behind} more queued" : "");
            }

            if (queue.OutputAmount > 0)
            {
                return $"{queue.OutputAmount} ready to collect";
            }

            string why = who.Length > 0 ? KeeperReadouts.StationWhy(one, out _) : null;
            if (why != null)
            {
                return who + why;
            }
        }

        return null;
    }

    private static string WhoAt(StationQueue queue)
    {
        ResidentRecord worker = KeeperReadouts.WorkerAt(queue);
        return worker != null && worker.Resident != null ? worker.Resident.DisplayName + ": " : "";
    }

    private static string LevelList(BuildingDefinition building, int highest)
    {
        var levels = new List<string>();
        for (int level = 1; level <= building.MaxLevel; level++)
        {
            string title = level == 1 ? "Built" : building.UpgradeTo(level).title;
            levels.Add(level == highest ? $"<b>{level}. {title}</b>" : $"{level}. {title}");
        }

        return string.Join("\n", levels);
    }

    /// <summary>What a tier makes and opens comes first: that is why anyone would build it. Then its other bonuses.</summary>
    public static string WhatTierBrings(BuildingDefinition building, int tier, BuildingLevel level, PlayerCrafting crafting)
    {
        var parts = new List<string>();
        if (crafting != null)
        {
            List<string> makes = crafting.Recipes.Where(recipe => recipe != null && building.Station != CraftingStationType.None
                    && recipe.Station == building.Station && recipe.RequiredStationTier == tier && crafting.IsKnown(recipe))
                .Select(recipe => recipe.DisplayName).Take(MostNamed + 1).ToList();
            if (makes.Count > 0)
            {
                parts.Add($"Makes {string.Join(", ", makes.Take(MostNamed))}{(makes.Count > MostNamed ? " and more" : "")}.");
            }

            List<string> opens = BuildingUnlocks.OpenedBy(building, tier, crafting.Buildings);
            if (opens.Count > 0)
            {
                parts.Add($"Opens {string.Join(", ", opens)}.");
            }
        }

        parts.Add(WhatItBrings(level));
        parts.Add(BuildingUnlocks.Missing(level));
        return string.Join("\n", parts.Where(part => part.Length > 0));
    }

    /// <summary>A tier's description, then its bonuses in words on the next line.</summary>
    public static string WhatItBrings(BuildingLevel level)
    {
        string brings = BonusesOf(level);
        return string.IsNullOrWhiteSpace(level.description) ? brings : brings.Length > 0 ? $"{level.description}\n{brings}" : level.description;
    }

    /// <summary>A tier's bonuses alone, in words, lower case: "15% faster, 1 more in the queue, 8 renown".</summary>
    public static string BonusesOf(BuildingLevel level)
    {
        var parts = new List<string>();
        if (level.craftSpeed > 0f) parts.Add($"{Mathf.RoundToInt(level.craftSpeed * 100f)}% faster");
        if (level.extraQueue > 0) parts.Add(ExtensionBonus.RestockText(level.extraQueue));
        if (level.extraOutput > 0) parts.Add($"{level.extraOutput} more output");
        if (level.extraStorage > 0) parts.Add($"{level.extraStorage} more stash slots");
        if (level.raidSeconds > 0f) parts.Add($"{RaidStats.FormatTime(level.raidSeconds)} more in every raid");
        if (level.extraRumours > 0) parts.Add($"{level.extraRumours} more rumours");
        if (level.comfort > 0) parts.Add($"{level.comfort} more comfort");
        if (level.extraLogs > 0) parts.Add($"{level.extraLogs} more logs per cut at home");
        if (level.beds > 0) parts.Add($"{level.beds} more beds");
        if (level.purifyYield > 0f) parts.Add($"{Mathf.RoundToInt(level.purifyYield * 100f)}% more Purified Essence");
        if (level.extraMealSlots > 0) parts.Add($"{level.extraMealSlots} more meal at once");
        if (level.extraTonicSlots > 0) parts.Add($"{level.extraTonicSlots} more tonic at once");
        if (level.extraGame > 0) parts.Add($"{level.extraGame} more game at home");
        if (level.extraLight > 0f) parts.Add($"{level.extraLight:0} m more light");
        foreach (RecipeDefinition recipe in level.teachesRecipes)
        {
            if (recipe != null) parts.Add($"teaches {recipe.DisplayName}");
        }

        if (level.renown > 0) parts.Add($"{level.renown} renown");
        return string.Join(", ", parts);
    }

    private static string BuildCostText(BuildingDefinition building)
    {
        string resources = AmountText.Describe(building.ConstructionCost);
        string items = AmountText.Describe(building.ConstructionItems);
        string cost = resources.Length > 0 && items.Length > 0 ? $"{resources}, {items}" : resources + items;
        return cost.Length > 0 ? cost : "Free";
    }

    private static List<HavenCost> BuildCosts(BuildingDefinition building, MaterialPool pool) =>
        Costs(building.ConstructionCost, building.ConstructionItems, pool);

    private static List<HavenCost> LevelCosts(BuildingLevel level, MaterialPool pool) => Costs(level.essence, level.cost, pool);

    private static List<HavenCost> Costs(IEnumerable<ResourceAmount> resources, IEnumerable<ItemAmount> items, MaterialPool pool)
    {
        var costs = new List<HavenCost>();
        foreach (ResourceAmount cost in resources)
        {
            if (cost.Resource != null && cost.Amount > 0)
            {
                costs.Add(new HavenCost(cost.Resource, cost.Resource.Icon, cost.Resource.DisplayName, pool != null ? pool.Have(cost.Resource) : 0, cost.Amount));
            }
        }

        foreach (ItemAmount cost in items)
        {
            if (cost.Item != null && cost.Amount > 0)
            {
                costs.Add(new HavenCost(cost.Item, cost.Item.Icon, cost.Item.DisplayName, pool != null ? pool.Have(cost.Item) : 0, cost.Amount));
            }
        }

        return costs;
    }
}

/// <summary>Who and what can teach a building: every resident and item in the game. ContentDatabase is the real one.</summary>
public interface IContentTeachers
{
    IReadOnlyList<ResidentDefinition> Residents { get; }
    IReadOnlyList<ItemDefinition> Items { get; }
}
