using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Mending what a breach broke (GDD §6.9: limited repair costs): all of it at once, at the portal, for a share of what the
/// damaged part of each building cost to build, or one building at a time (the user, 2026-11-29: short of what one costs, none could be
/// mended), broken ones first. So one bad night can't leave a home that can't be rebuilt.
/// </summary>
public static class BuildingRepairs
{
    /// <summary>What repairing part of a cost comes to: never nothing for a building that is hurt and cost something.</summary>
    // A carpenter makes mending cheaper.
    private static float MendShare => WardBreachSettings.Current.RepairShare
        * Mathf.Clamp01(1f - GameSession.Here.JobBonus(job => job.BuildingRepairDiscount))
        * (Techniques.Has(PerkTechnique.PatchUp) ? TechniqueSettings.Current.PatchUpCost : 1f);

    /// <summary>The share of a damaged part's cost that mending it takes now (a carpenter and Patch Up lower it).</summary>
    public static float CurrentShare => MendShare;

    public static int Share(int amount, float missing, float share) =>
        amount <= 0 || missing <= 0f || share <= 0f ? 0 : Mathf.CeilToInt(amount * Mathf.Clamp01(missing) * share);

    /// <summary>The buildings standing hurt in the loaded scene.</summary>
    public static List<Damageable> Damaged()
    {
        var damaged = new List<Damageable>();
        foreach (BuildingObject building in BuildingObject.Active)
        {
            // A plan was never paid for: mending it would charge for what isn't there (it is whole once paid: Construction).
            if (building.TryGetComponent(out Damageable health) && health.IsAlive && health.HealthFraction < 0.999f && !Construction.IsPlanned(building))
            {
                damaged.Add(health);
            }
        }

        return damaged;
    }

    /// <summary>What mending them all costs together.</summary>
    public static void Cost(IEnumerable<Damageable> damaged, float share, out List<ResourceAmount> resources, out List<ItemAmount> items)
    {
        var owedResources = new Dictionary<ResourceDefinition, int>();
        var owedItems = new Dictionary<ItemDefinition, int>();
        foreach (Damageable health in damaged)
        {
            BuildingDefinition building = health.GetComponent<BuildingObject>().Definition;
            // Iron Bands and the like make mending dearer (mendCostShare): what they gain in health they cost in repairs.
            float missing = 1f - health.HealthFraction;
            float dearer = share * (1f + (health.TryGetComponent(out Construction construction) ? construction.Sum(bonus => bonus.mendCostShare) : 0f));
            foreach (ResourceAmount cost in building.ConstructionCost)
            {
                owedResources.TryGetValue(cost.Resource, out int owed);
                owedResources[cost.Resource] = owed + Share(cost.Amount, missing, dearer);
            }

            foreach (ItemAmount cost in building.ConstructionItems)
            {
                owedItems.TryGetValue(cost.Item, out int owed);
                owedItems[cost.Item] = owed + Share(cost.Amount, missing, dearer);
            }
        }

        resources = new List<ResourceAmount>(owedResources.Count);
        foreach (KeyValuePair<ResourceDefinition, int> owed in owedResources)
        {
            resources.Add(new ResourceAmount(owed.Key, owed.Value));
        }

        items = new List<ItemAmount>(owedItems.Count);
        foreach (KeyValuePair<ItemDefinition, int> owed in owedItems)
        {
            items.Add(new ItemAmount(owed.Key, owed.Value));
        }
    }

    // Nothing is mended at once any more (the user, 2026-11-30): a repair is ordered and paid (Construction.TryOrderRepair), then hammered
    // whole over time by the player or the builders, from the building itself, the Haven window, or the Keeper's view.

    /// <summary>The damaged buildings no repair is ordered for yet: the broken first, then the most hurt.</summary>
    public static List<Construction> NeedingRepair()
    {
        var waiting = new List<Construction>();
        foreach (Damageable health in Damaged())
        {
            if (health.TryGetComponent(out Construction construction) && construction.CanOrderRepair)
            {
                waiting.Add(construction);
            }
        }

        waiting.Sort((a, b) =>
        {
            Damageable x = a.GetComponent<Damageable>(), y = b.GetComponent<Damageable>();
            return x.IsBroken != y.IsBroken ? (x.IsBroken ? -1 : 1) : x.HealthFraction.CompareTo(y.HealthFraction);
        });
        return waiting;
    }

    /// <summary>
    /// The choice to order every repair at once (after a breach), for a menu: each paid in turn, broken first, as far as the materials go;
    /// the builders then mend them. Null when nothing waits for one.
    /// </summary>
    public static MenuAction OrderAllAction(GameObject user)
    {
        List<Construction> waiting = NeedingRepair();
        if (waiting.Count == 0 || user == null || HavenVisit.IsVisiting)
        {
            return null;
        }

        var hurt = new List<Damageable>(waiting.Count);
        foreach (Construction construction in waiting)
        {
            hurt.Add(construction.GetComponent<Damageable>());
        }

        Cost(hurt, MendShare, out List<ResourceAmount> resources, out List<ItemAmount> items);
        string costs = AmountText.Describe(resources) + (resources.Count > 0 && items.Count > 0 ? ", " : "") + AmountText.Describe(items);
        return new MenuAction($"Order {waiting.Count} repair{(waiting.Count == 1 ? "" : "s")}", $"Builders mend them over time: {costs}", true,
            () => OrderAll(user)) { Icon = "Hammer" };
    }

    /// <summary>Orders every repair waiting, broken first, each paid in turn as far as the materials go.</summary>
    public static void OrderAll(GameObject user)
    {
        int ordered = 0;
        int left = 0;
        foreach (Construction construction in NeedingRepair())
        {
            if (construction.TryOrderRepair(user, quiet: true))
            {
                ordered++;
            }
            else
            {
                left++;
            }
        }

        GameMessages.Post(ordered == 0 ? "Not enough materials for any repair."
            : $"{ordered} repair{(ordered == 1 ? "" : "s")} ordered{(left > 0 ? $"; {left} more when there is enough" : "")}. Builders will mend them, or hold {{key:Hammer}} at one yourself.",
            ordered == 0 ? MessageKind.Warning : MessageKind.Gain);
    }
}
