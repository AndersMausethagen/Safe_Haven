using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// What the next step at home still needs (Docs/SystemsGapReview_2026-11-19.md §1): the player tracks up to three building levels (H ›
/// Buildings, "Track"), and the portal's next tier is always among them, so there is a goal on the spine from the first day. For each
/// material, what the tracked targets cost less what is home (the bag and the stash) is wanted: the tooltip says so, a pickup on a raid
/// counts it ("Copper Ore 7/10 for the Smithy II"), the raid's briefing lists it, and the results tick it off. Recipes tracked in the
/// journal are targets too (UI gap F1). It reads the costs that exist and adds no
/// goal-giver; nothing is hidden or scaled. Plain C#; the tracked list is the character's (CharacterProgress), the costs the data's.
/// </summary>
public static class WantedAtHome
{
    public const int MostTracked = 3;
    // A pickup's count is said once per material in this many seconds (a stack of ten picked up is one line).
    private const float SaySeconds = 2f;
    private static readonly Dictionary<Object, float> lastSaid = new Dictionary<Object, float>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => lastSaid.Clear();

    // After GameEvents clears its listeners at the start of a play session (SubsystemRegistration), listen again.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Listen()
    {
        GameEvents.Raised -= OnRaised;
        GameEvents.Raised += OnRaised;
        Construction.Finished -= OnFinished;
        Construction.Finished += OnFinished;
    }

    // A level finished in the player's own Haven is done with: its key goes, so it neither counts on a raid nor holds a slot.
    private static void OnFinished(Construction construction)
    {
        if (construction == null || HavenVisit.IsVisiting || GameSession.Progress == null
            || construction.Definition == null)
        {
            return;
        }

        for (int tier = 1; tier <= construction.Level; tier++)
        {
            GameSession.Progress.RemoveTracked(BuildingKey(construction.Definition, tier));
        }
    }

    // On a raid, a wanted material picked up says how far it has come: "Copper Ore 7/10 for the Smithy II". None once it is all home.
    private static void OnRaised(GameEvent gameEvent)
    {
        if ((gameEvent.Kind != GameEventKind.ItemObtained && gameEvent.Kind != GameEventKind.ResourceGathered) || RaidDirector.Current == null
            || gameEvent.Subject == null || !gameEvent.ByPlayer || Player.Current == null || gameEvent.Actor != Player.Current.gameObject)
        {
            return;
        }

        Object material = gameEvent.Subject;
        if (lastSaid.TryGetValue(material, out float at) && Time.unscaledTime - at < SaySeconds)
        {
            return;
        }

        foreach (Want want in Now(Player.Current))
        {
            if (want.Item == material || want.Resource == material)
            {
                lastSaid[material] = Time.unscaledTime;
                GameMessages.Post($"{want.Name} {want.Have}/{want.Need} for {want.For}", MessageKind.Gain);
                return;
            }
        }
    }

    /// <summary>One material a target still wants.</summary>
    public readonly struct Want
    {
        public readonly ItemDefinition Item;
        public readonly ResourceDefinition Resource;
        public readonly int Have;
        public readonly int Need;
        public readonly string For;

        public Want(ItemDefinition item, ResourceDefinition resource, int have, int need, string target)
        {
            Item = item;
            Resource = resource;
            Have = have;
            Need = need;
            For = target;
        }

        public string Name => Item != null ? Item.DisplayName : Resource != null ? Resource.DisplayName : "";
        public int Short => Mathf.Max(0, Need - Have);
    }

    /// <summary>What a target is: how it is reached once everything is home (Homecoming says so).</summary>
    public enum TargetKind
    {
        Portal,
        Level,
        Recipe,
        Plan,
    }

    /// <summary>One target's cost: what it is called and what it takes.</summary>
    public sealed class Target
    {
        public string Name;
        public TargetKind Kind;
        /// <summary>The recipe, for a tracked recipe.</summary>
        public RecipeDefinition Recipe;
        public readonly List<ItemAmount> Items = new List<ItemAmount>();
        public readonly List<ResourceAmount> Resources = new List<ResourceAmount>();
    }

    public static string BuildingKey(BuildingDefinition building, int tier) => building != null ? $"building:{building.Id}:{tier}" : null;

    /// <summary>Tracks a building's level, or stops; true when tracked now.</summary>
    public static bool Toggle(BuildingDefinition building, int tier)
    {
        bool now = GameSession.Progress.ToggleTracked(BuildingKey(building, tier), MostTracked);
        GameMessages.Post(now ? $"Tracking {building.DisplayName} {Tiers.ToRoman(tier)}: what it still needs is marked as wanted." : $"No longer tracking {building.DisplayName} {Tiers.ToRoman(tier)}.", MessageKind.Info);
        return now;
    }

    /// <summary>The targets being gathered for: the portal's next tier, then what the quests under way ask to have built or raised
    /// (<paramref name="quests"/>; at most <see cref="MostAsked"/>), then each tracked building level not yet reached, recipe and plan.</summary>
    public static List<Target> Targets(IHavenView settlement, CharacterProgress progress, ContentDatabase content, QuestLog quests = null)
    {
        var targets = new List<Target>();
        SettlementSettings.WardLevel ward = PortalTiers.Next(settlement);
        if (ward != null)
        {
            var portal = new Target { Kind = TargetKind.Portal, Name = $"the portal's tier {Tiers.ToRoman(PortalTiers.Of(settlement) + 1)}" };
            portal.Resources.AddRange(ward.cost);
            portal.Items.AddRange(ward.items);
            targets.Add(portal);
        }

        AddAsked(targets, settlement, progress, quests);
        if (progress == null || content == null)
        {
            return targets;
        }

        foreach (string key in progress.Tracked)
        {
            string[] parts = key.Split(':');
            if (parts.Length != 3 || parts[0] != "building" || !int.TryParse(parts[2], out int tier))
            {
                continue;
            }

            BuildingDefinition building = content.FindBuilding(parts[1]);
            BuildingLevel level = building != null ? building.UpgradeTo(tier) : null;
            // What stands is read from the scene, so only at the player's own home; elsewhere a built level was dropped when it finished.
            bool ownHome = Place.AtHome && !HavenVisit.IsVisiting;
            if (level == null || (ownHome && BuildingUnlocks.HighestTier(building) >= tier))
            {
                continue;
            }

            var target = new Target { Kind = TargetKind.Level, Name = $"{building.DisplayName} {Tiers.ToRoman(tier)}" };
            target.Items.AddRange(level.cost);
            target.Resources.AddRange(level.essence);
            targets.Add(target);
        }

        // Recipes tracked in the journal (UI gap F1, the UI review of 2026-12-07): what each costs is wanted as a building level's is, so
        // the briefing's cards, a raid's pickups, the tooltips and the results count it too.
        foreach (string id in progress.Journal.Tracked)
        {
            RecipeDefinition recipe = content.FindRecipe(id);
            if (recipe == null)
            {
                continue;
            }

            var target = new Target { Kind = TargetKind.Recipe, Recipe = recipe, Name = recipe.DisplayName };
            target.Items.AddRange(recipe.ItemCost);
            target.Resources.AddRange(recipe.ResourceCost);
            targets.Add(target);
        }

        // Plans laid out at home (BuildPlans): what each still needs is wanted, on a raid too (noted on the settlement).
        if (!HavenVisit.IsVisiting && settlement is SettlementState keeping)
        {
            foreach (BuildingDefinition plan in keeping.Plans)
            {
                if (plan == null)
                {
                    continue;
                }

                var target = new Target { Kind = TargetKind.Plan, Name = $"the planned {plan.DisplayName}" };
                target.Items.AddRange(plan.ConstructionItems);
                target.Resources.AddRange(plan.ConstructionCost);
                targets.Add(target);
            }
        }

        return targets;
    }

    /// <summary>Building steps of quests counted at once: the player's own goals stay in sight.</summary>
    public const int MostAsked = 3;

    // What quests under way still ask to be built or raised, so a raid says what they need before it is missed at home (Yrsa's kitchen
    // takes 4 Tin Bars: the rescue analysis, 2026-12-12). One already tracked or planned is counted there, and one paid for and going up
    // wants nothing more.
    private static void AddAsked(List<Target> targets, IHavenView settlement, CharacterProgress progress, QuestLog quests)
    {
        if (quests == null)
        {
            return;
        }

        int added = 0;
        IReadOnlyList<string> underWay = settlement is SettlementState home ? home.UnderWay : System.Array.Empty<string>();
        var asked = new HashSet<string>();
        foreach (QuestLog.Entry entry in quests.Entries)
        {
            for (int i = 0; entry.Status == QuestStatus.Active && i < entry.Counts.Length && added < MostAsked; i++)
            {
                QuestObjective step = entry.Quest.Objectives[i];
                bool raises = step.Type == ObjectiveType.UpgradeBuilding;
                BuildingDefinition building = raises || step.Type == ObjectiveType.BuildStructure ? step.Building : null;
                BuildingLevel level = raises && building != null ? building.UpgradeTo(step.Tier) : null;
                string key = BuildingKey(building, raises ? step.Tier : 1);
                if (building == null || (raises && level == null) || entry.IsObjectiveDone(i) || (progress != null && progress.IsTracked(key))
                    || (!raises && settlement is SettlementState keeping && keeping.Plans.Contains(building)) || !asked.Add(key))
                {
                    continue;
                }

                int wanted = step.Amount - entry.Counts[i];
                foreach (string paid in underWay)
                {
                    wanted -= paid == key ? 1 : 0;
                }

                if (wanted <= 0)
                {
                    continue;
                }

                var target = new Target { Kind = TargetKind.Level, Name = raises ? $"{building.DisplayName} {Tiers.ToRoman(step.Tier)}" : $"the {building.DisplayName}" };
                for (int left = wanted; left > 0; left--)
                {
                    target.Items.AddRange(raises ? level.cost : building.ConstructionItems);
                    target.Resources.AddRange(raises ? level.essence : building.ConstructionCost);
                }

                targets.Add(target);
                added++;
            }
        }
    }

    /// <summary>What the targets still want, given what is home (<paramref name="home"/>: the bag and the stash), each material once
    /// with the first target that wants it named.</summary>
    public static List<Want> Compute(IEnumerable<Target> targets, MaterialPool home)
    {
        var needItems = new Dictionary<ItemDefinition, (int need, string first)>();
        var needResources = new Dictionary<ResourceDefinition, (int need, string first)>();
        foreach (Target target in targets)
        {
            foreach (ItemAmount cost in target.Items)
            {
                if (cost.Item != null && cost.Amount > 0)
                {
                    needItems[cost.Item] = needItems.TryGetValue(cost.Item, out var had) ? (had.need + cost.Amount, had.first) : (cost.Amount, target.Name);
                }
            }

            foreach (ResourceAmount cost in target.Resources)
            {
                if (cost.Resource != null && cost.Amount > 0)
                {
                    needResources[cost.Resource] = needResources.TryGetValue(cost.Resource, out var had) ? (had.need + cost.Amount, had.first) : (cost.Amount, target.Name);
                }
            }
        }

        var wants = new List<Want>();
        foreach (KeyValuePair<ItemDefinition, (int need, string first)> pair in needItems)
        {
            int have = home != null ? home.Have(pair.Key) : 0;
            if (have < pair.Value.need)
            {
                wants.Add(new Want(pair.Key, null, have, pair.Value.need, pair.Value.first));
            }
        }

        foreach (KeyValuePair<ResourceDefinition, (int need, string first)> pair in needResources)
        {
            int have = home != null ? home.Have(pair.Key) : 0;
            if (have < pair.Value.need)
            {
                wants.Add(new Want(null, pair.Key, have, pair.Value.need, pair.Value.first));
            }
        }

        return wants;
    }

    // What is home for this player: what they carry and the stash, wherever they are (a raid's pickups count toward home).
    private static MaterialPool Home(Player player)
    {
        ResourceInventory resources = player != null ? player.GetComponent<ResourceInventory>() : null;
        ItemInventory items = player != null ? player.GetComponent<ItemInventory>() : null;
        return new MaterialPool(resources != null ? resources.Storage : null, items != null ? items.Container : null,
            GameSession.Stash != null ? GameSession.Stash.Resources : null, GameSession.Stash != null ? GameSession.Stash.Items : null);
    }

    /// <summary>What this game's player's targets still want now.</summary>
    public static List<Want> Now(Player player)
    {
        if (player == null || GameSession.Progress == null)
        {
            return new List<Want>();
        }

        return Compute(Targets(GameSession.Home, GameSession.Progress, ContentDatabase.Current, GameSession.Quests), Home(player));
    }

    /// <summary>
    /// What of home each target may count as its own: home handed out in the targets' order (the portal, tracked levels, tracked
    /// recipes, plans), so two that want the same ore don't both count all of it (review 2026-12-07: ten Copper at home said "everything
    /// is home" for a recipe and a level that each wanted ten). One share per target, by material.
    /// </summary>
    public static List<Dictionary<Object, int>> Allot(IReadOnlyList<Target> targets, MaterialPool home)
    {
        var left = new Dictionary<Object, int>();
        var shares = new List<Dictionary<Object, int>>(targets.Count);
        foreach (Target target in targets)
        {
            var share = new Dictionary<Object, int>();
            foreach (ItemAmount cost in target.Items)
            {
                Take(left, share, cost.Item, cost.Amount, home);
            }

            foreach (ResourceAmount cost in target.Resources)
            {
                Take(left, share, cost.Resource, cost.Amount, home);
            }

            shares.Add(share);
        }

        return shares;
    }

    private static void Take(Dictionary<Object, int> left, Dictionary<Object, int> share, Object material, int need, MaterialPool home)
    {
        if (material == null || need <= 0)
        {
            return;
        }

        if (!left.TryGetValue(material, out int free))
        {
            free = home == null ? 0 : material is ItemDefinition item ? home.Have(item) : material is ResourceDefinition resource ? home.Have(resource) : 0;
        }

        int taken = Mathf.Min(free, need);
        left[material] = free - taken;
        share[material] = (share.TryGetValue(material, out int had) ? had : 0) + taken;
    }

    /// <summary>Whether a target's share (<see cref="Allot"/>) covers all it costs.</summary>
    public static bool IsWhole(Target target, Dictionary<Object, int> share)
    {
        foreach (ItemAmount cost in target.Items)
        {
            if (cost.Item != null && cost.Amount > 0 && Of(share, cost.Item) < Need(target, cost.Item))
            {
                return false;
            }
        }

        foreach (ResourceAmount cost in target.Resources)
        {
            if (cost.Resource != null && cost.Amount > 0 && Of(share, cost.Resource) < Need(target, cost.Resource))
            {
                return false;
            }
        }

        return true;
    }

    private static int Of(Dictionary<Object, int> share, Object material) => share.TryGetValue(material, out int had) ? had : 0;

    // What a target costs of one material in all (a cost may name it twice).
    private static int Need(Target target, Object material)
    {
        int need = 0;
        foreach (ItemAmount cost in target.Items)
        {
            need += cost.Item == material ? Mathf.Max(0, cost.Amount) : 0;
        }

        foreach (ResourceAmount cost in target.Resources)
        {
            need += cost.Resource == material ? Mathf.Max(0, cost.Amount) : 0;
        }

        return need;
    }

    // How much of a material the haul brought.
    private static int BroughtOf(Object material, IReadOnlyList<ItemAmount> items, IReadOnlyList<ResourceAmount> resources)
    {
        int brought = 0;
        for (int i = 0; items != null && i < items.Count; i++)
        {
            brought += items[i].Item == material ? Mathf.Max(0, items[i].Amount) : 0;
        }

        for (int i = 0; resources != null && i < resources.Count; i++)
        {
            brought += resources[i].Resource == material ? Mathf.Max(0, resources[i].Amount) : 0;
        }

        return brought;
    }

    // The materials the haul moved this target on: brought, and its share without them was short of what it costs.
    private static List<Object> Advanced(Target target, Dictionary<Object, int> share, IReadOnlyList<ItemAmount> items, IReadOnlyList<ResourceAmount> resources)
    {
        var advanced = new List<Object>();
        void Check(Object material)
        {
            if (material == null || advanced.Contains(material))
            {
                return;
            }

            int brought = BroughtOf(material, items, resources);
            if (brought > 0 && Of(share, material) - brought < Need(target, material))
            {
                advanced.Add(material);
            }
        }

        foreach (ItemAmount cost in target.Items)
        {
            Check(cost.Item);
        }

        foreach (ResourceAmount cost in target.Resources)
        {
            Check(cost.Resource);
        }

        return advanced;
    }

    /// <summary>
    /// The targets a raid's haul made whole: each wants something in <paramref name="items"/> or <paramref name="resources"/> and now has
    /// all it needs at home (bag and stash, shared out: <see cref="Allot"/>). The results screen says them ("Everything is home for the
    /// Smithy II").
    /// </summary>
    public static List<string> MadeWhole(Player player, IReadOnlyList<ItemAmount> items, IReadOnlyList<ResourceAmount> resources)
    {
        var whole = new List<string>();
        if (player == null || GameSession.Progress == null)
        {
            return whole;
        }

        List<Target> targets = Targets(GameSession.Home, GameSession.Progress, ContentDatabase.Current, GameSession.Quests);
        List<Dictionary<Object, int>> shares = Allot(targets, Home(player));
        for (int i = 0; i < targets.Count; i++)
        {
            // Whole now and not before this haul: a level already whole isn't said again every raid (review 2026-11-28).
            if (IsWhole(targets[i], shares[i]) && Advanced(targets[i], shares[i], items, resources).Count > 0)
            {
                whole.Add(targets[i].Name);
            }
        }

        return whole;
    }

    /// <summary>One target a haul brought something for and left still short: its name, and what it brought as "name had/needed".</summary>
    public readonly struct Closer
    {
        public Closer(string target, string line)
        {
            Target = target;
            Line = line;
        }

        public string Target { get; }
        public string Line { get; }
    }

    /// <summary>
    /// The targets a raid's haul brought nearer without making whole (the results screen's tick-off: "Closer to the Smithy II", "Copper
    /// Ore 7/10"): only what the haul moved on, had of needed; <see cref="MadeWhole"/> says the whole ones.
    /// </summary>
    public static List<Closer> BroughtCloser(Player player, IReadOnlyList<ItemAmount> items, IReadOnlyList<ResourceAmount> resources)
    {
        var closer = new List<Closer>();
        if (player == null || GameSession.Progress == null)
        {
            return closer;
        }

        List<Target> targets = Targets(GameSession.Home, GameSession.Progress, ContentDatabase.Current, GameSession.Quests);
        List<Dictionary<Object, int>> shares = Allot(targets, Home(player));
        for (int i = 0; i < targets.Count; i++)
        {
            if (IsWhole(targets[i], shares[i]))
            {
                continue;
            }

            List<Object> advanced = Advanced(targets[i], shares[i], items, resources);
            if (advanced.Count == 0)
            {
                continue;
            }

            var parts = new List<string>();
            foreach (Object material in advanced)
            {
                string name = material is ItemDefinition item ? item.DisplayName : material is ResourceDefinition resource ? resource.DisplayName : material.name;
                parts.Add($"{name} {Of(shares[i], material)}/{Need(targets[i], material)}");
            }

            closer.Add(new Closer(targets[i].Name, string.Join("  ·  ", parts)));
        }

        return closer;
    }

    /// <summary>The tooltip's line for a material, or null when nothing tracked wants it.</summary>
    public static string LineFor(Object material, Player player)
    {
        foreach (Want want in Now(player))
        {
            if ((want.Item != null && want.Item == material) || (want.Resource != null && want.Resource == material))
            {
                return $"Wanted at home: {want.Short} more for {want.For} ({want.Have}/{want.Need})";
            }
        }

        return null;
    }

    /// <summary>The briefing's line, "Wanted at home: Copper Ore ×4, Wolf Fang ×2", each marked when the raid is likely to give it.</summary>
    public static string BriefingLine(Player player, RaidDefinition raid)
    {
        List<Want> wants = Now(player);
        if (wants.Count == 0)
        {
            return null;
        }

        var parts = new List<string>();
        foreach (Want want in wants)
        {
            bool likely = raid != null && ((want.Item != null && Contains(raid.LikelyItems, want.Item)) || (want.Resource != null && Contains(raid.LikelyResources, want.Resource)));
            parts.Add($"{want.Name} ×{want.Short}{(likely ? " (likely here)" : "")}");
            if (parts.Count == 6)
            {
                break;
            }
        }

        return $"Wanted at home: {string.Join(", ", parts)}.";
    }

    private static bool Contains<T>(IEnumerable<T> list, T one) where T : Object
    {
        if (list == null)
        {
            return false;
        }

        foreach (T entry in list)
        {
            if (entry == one)
            {
                return true;
            }
        }

        return false;
    }
}
