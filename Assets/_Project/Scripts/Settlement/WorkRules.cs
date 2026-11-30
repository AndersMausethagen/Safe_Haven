using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// How much the keeper wants a piece of work done before the rest (Docs/KeepersViewResearch_2026-11-30.md, Step 2): four levels only (Now,
/// for the urgent, added 2026-12-01), because the genre's own failure is ONI's "priority creep to 9". Normal is 0, so older saves and new things read Normal.
/// </summary>
public enum WorkPriority
{
    Low = -1,
    Normal = 0,
    High = 1,
    /// <summary>Before everything, even a trade holder's own bench (the user's list of 2026-11-30; ONI's urgent errands): for a breach's
    /// walls, a storm's roof. A tree under way is still finished.</summary>
    Now = 2,
}

/// <summary>
/// The rules the keeper sets at one workplace (the Keeper's view, Step 2; RimWorld's "do until you have X", Banished's production
/// limits): the workplace's priority, and for each thing its worker keeps making a stock target, a pause and how much of its inputs to
/// keep back in the chests. Each overrides the job's data (WorkOrder) only where set, so a Haven nobody has touched works as before.
/// Held by the station's queue (StationQueue.Rules) and saved with it (StationSaveData.priority, .rules); changed through HavenDecisions,
/// so in co-op only the keeping game changes them.
/// </summary>
public sealed class WorkRules
{
    /// <summary>The steps a stock target or keep-back moves by in the windows.</summary>
    public const int Step = 5;
    public const int MostTarget = 999;

    /// <summary>One product's rule: -1 for a number the data still decides.</summary>
    public sealed class Product
    {
        public int Target = -1;
        public int Keep = -1;
        public bool Paused;

        public bool IsPlain => Target < 0 && Keep < 0 && !Paused;
    }

    private readonly Dictionary<string, Product> products = new Dictionary<string, Product>();

    /// <summary>Before or after other work (ResidentLife weighs it against scaffolds and rings).</summary>
    public WorkPriority Priority { get; set; }

    /// <summary>True when nothing has been set: the data decides everything.</summary>
    public bool IsPlain => Priority == WorkPriority.Normal && products.Count == 0;

    /// <summary>The products with a rule set, by recipe id.</summary>
    public IReadOnlyDictionary<string, Product> Products => products;

    /// <summary>The stock target in force for <paramref name="order"/>: the keeper's, else its data's.</summary>
    public int TargetOf(WorkOrder order)
    {
        Product rule = Find(order);
        return rule != null && rule.Target >= 0 ? rule.Target : order.stockTarget;
    }

    /// <summary>What of each input is left in the chests for <paramref name="order"/>: the keeper's, else its data's.</summary>
    public int KeepOf(WorkOrder order)
    {
        Product rule = Find(order);
        return rule != null && rule.Keep >= 0 ? rule.Keep : order.keepInput;
    }

    /// <summary>True when the keeper has paused <paramref name="order"/>.</summary>
    public bool IsPaused(WorkOrder order) => Find(order)?.Paused ?? false;

    /// <summary>True when the keeper has set something for <paramref name="order"/> (shown as theirs in the window).</summary>
    public bool IsSet(WorkOrder order) => Find(order) != null;

    /// <summary>Moves the stock target by <paramref name="by"/> (from what is in force), between 0 and MostTarget.</summary>
    public void MoveTarget(WorkOrder order, int by)
    {
        Product rule = Get(order);
        if (rule != null)
        {
            rule.Target = Mathf.Clamp(TargetOf(order) + by, 0, MostTarget);
            Tidy(order, rule);
        }
    }

    /// <summary>Moves what is kept back of each input by <paramref name="by"/>, between 0 and MostTarget.</summary>
    public void MoveKeep(WorkOrder order, int by)
    {
        Product rule = Get(order);
        if (rule != null)
        {
            rule.Keep = Mathf.Clamp(KeepOf(order) + by, 0, MostTarget);
            Tidy(order, rule);
        }
    }

    public void SetPaused(WorkOrder order, bool paused)
    {
        Product rule = Get(order);
        if (rule != null)
        {
            rule.Paused = paused;
            Tidy(order, rule);
        }
    }

    /// <summary>Back to what the data says for <paramref name="order"/>.</summary>
    public void Reset(WorkOrder order)
    {
        if (order?.recipe != null)
        {
            products.Remove(order.recipe.Id);
        }
    }

    // ----- How ResidentLife weighs them (pure, for tests): ties keep the order the Haven had before priorities -----

    /// <summary>A woodcutter's or mason's bench with work comes before a ring unless the ring is higher (ties: the bench, as before).</summary>
    public static bool BenchBeforeRing(WorkPriority bench, WorkPriority ring) => bench >= ring;

    /// <summary>A helper with work of their own (<paramref name="busy"/>: its priority; null for none) lends a hand at a scaffold only
    /// above it (ties: their own work, as before); with none, at any.</summary>
    public static bool HelperBuilds(WorkPriority? busy, WorkPriority scaffold) => busy == null || scaffold > busy.Value;

    /// <summary>A builder leaves the scaffolds for their bench only when the bench is above them (ties: the scaffold, as before).</summary>
    public static bool BuilderBenchFirst(WorkPriority bench, WorkPriority scaffold) => bench > scaffold;

    /// <summary>Someone of another trade, free, takes a marked tree or rock only while more marks wait than the trade has free hands: a
    /// job covered stays its holders' (the user, 2026-11-30), work beyond them isn't left undone.</summary>
    public static bool HelperTakesMark(int marksWaiting, int freeHolders) => marksWaiting > freeHolders;

    /// <summary>Someone of another trade, free, works a ring only when nobody of the trade is free to (none held, all busy or away).</summary>
    public static bool HelperWorksRing(int freeHolders) => freeHolders <= 0;

    /// <summary>The next level up the cycle Normal, High, Now, Low (one key or click walks it).</summary>
    public static WorkPriority Next(WorkPriority priority) =>
        priority == WorkPriority.Normal ? WorkPriority.High : priority == WorkPriority.High ? WorkPriority.Now
        : priority == WorkPriority.Now ? WorkPriority.Low : WorkPriority.Normal;

    public static string NameOf(WorkPriority priority) =>
        priority == WorkPriority.Now ? "Now" : priority == WorkPriority.High ? "High" : priority == WorkPriority.Low ? "Low" : "Normal";

    /// <summary>A saved level, any number out of range read as Normal.</summary>
    public static WorkPriority Read(int saved) => saved >= 2 ? WorkPriority.Now : saved > 0 ? WorkPriority.High : saved < 0 ? WorkPriority.Low : WorkPriority.Normal;

    // ----- Saving: "recipe id|target|keep|paused" -----

    public List<string> Pack()
    {
        var packed = new List<string>();
        foreach (KeyValuePair<string, Product> entry in products)
        {
            packed.Add(string.Join("|", entry.Key, entry.Value.Target.ToString(CultureInfo.InvariantCulture),
                entry.Value.Keep.ToString(CultureInfo.InvariantCulture), entry.Value.Paused ? "1" : "0"));
        }

        return packed;
    }

    public void Unpack(int priority, IEnumerable<string> packed)
    {
        Priority = Read(priority);
        products.Clear();
        if (packed == null)
        {
            return;
        }

        foreach (string entry in packed)
        {
            string[] parts = entry != null ? entry.Split('|') : null;
            if (parts == null || parts.Length < 4 || string.IsNullOrEmpty(parts[0])
                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int target)
                || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int keep))
            {
                continue;
            }

            var rule = new Product { Target = Mathf.Min(target, MostTarget), Keep = Mathf.Min(keep, MostTarget), Paused = parts[3] == "1" };
            if (!rule.IsPlain)
            {
                products[parts[0]] = rule;
            }
        }
    }

    private Product Find(WorkOrder order) =>
        order?.recipe != null && products.TryGetValue(order.recipe.Id, out Product rule) ? rule : null;

    private Product Get(WorkOrder order)
    {
        if (order?.recipe == null)
        {
            return null;
        }

        if (!products.TryGetValue(order.recipe.Id, out Product rule))
        {
            products[order.recipe.Id] = rule = new Product();
        }

        return rule;
    }

    // A number moved back to the data's own is the data's again; a rule with nothing left set goes.
    private void Tidy(WorkOrder order, Product rule)
    {
        if (rule.Target == order.stockTarget)
        {
            rule.Target = -1;
        }

        if (rule.Keep == order.keepInput)
        {
            rule.Keep = -1;
        }

        if (rule.IsPlain)
        {
            products.Remove(order.recipe.Id);
        }
    }
}
