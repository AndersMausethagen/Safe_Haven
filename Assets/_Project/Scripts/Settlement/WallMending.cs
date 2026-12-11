using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// The keeper's rule "Keep the walls mended" (KeeperRules.MendWalls; Docs/GameplaySystemsAnalysis_2026-12-10.md, answer 13 and
/// building-10; Kingdom Two Crowns' builders mend the walls by day): each dawn in one's own Haven, repairs are ordered for the hurt wall
/// pieces, gates and traps (broken first, then the most hurt: BuildingRepairs.NeedingRepair), paid from the chests at the usual cost
/// (BuildingRepairs.CurrentShare, the Carpenter and Patch Up as ever), up to a small cap (WardBreachSettings › Mended at dawn): only pieces
/// hurt below the line the hurt-buildings alert draws (a scratch costs nothing and puts up no scaffold), a few a dawn, never more than a
/// share of what the chests hold of any material, and never what a plan waiting for its materials needs. What isn't ordered waits for a
/// later dawn or the keeper's own order. Nothing is mended at once: the builders and free hands hammer the repairs as any ordered repair
/// (ResidentLife, ResidentBuilders), and so may the player. One quiet line says it and what it spent, in the feed and the keeper's log,
/// and the repairs end without a line each (Construction.TryOrderRepairFrom).
/// <para>
/// A dawn passed away (a raid over 6:00, passed as home loads: DayNightCycle) is ordered as home comes back, before the builders' time
/// saved while away is spent (ResidentBuilders.Start through <see cref="OrderDue"/>). So that there is time saved for it, home notes when
/// its next dawn comes on the away clock and the hammering that dawn's repairs would need (<see cref="Tick"/>), and once that dawn has come
/// round the builders left at home go on to the walls while the player is away (<see cref="WorkWaitingAway"/>, read by
/// SettlementState.ScaffoldsWantHands). A dawn at home is ordered once home has settled (Tick), one in a breach once the breach is over:
/// its guards mend the walls while a wave gathers (WardBreachDirector), and the morning's mending comes after. Only in the game that keeps
/// the Haven (HavenDawn passes no dawn in a friend's).
/// </para>
/// </summary>
public static class WallMending
{
    // As PeopleDay: home's buildings are in (PersistentScene restores them as the scene loads) and settled.
    private const float SettleSeconds = 3f;

    // How often, at home, the next dawn's mending is worked out ahead for the builders left there (as BuildPlans looks at the plans).
    private const float NoteSeconds = 2f;

    // A dawn passed, its mending still to order.
    private static bool due;

    // Noted at home: when home's next dawn comes round on the away clock (DayNightCycle.AwayStamp), and the hammering the repairs it would
    // order need. Not saved: a load lands at home, where it is noted again.
    private static double nextDawnAt = double.PositiveInfinity;
    private static float dawnWork;
    private static float nextNote;
    private static DayNightCycle clock;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        ForgetGame();
        // ForgetGame's ForgetNote too, written out here so EngineHazardTests sees each static reset in the hook.
        nextDawnAt = double.PositiveInfinity;
        dawnWork = 0f;
        nextNote = 0f;
        clock = null;
    }

    /// <summary>Forgets a morning's mending still waiting, and what was noted ahead (a new game or a load: GameSession.Reset).</summary>
    public static void ForgetGame()
    {
        due = false;
        ForgetNote();
    }

    private static void ForgetNote()
    {
        nextDawnAt = double.PositiveInfinity;
        dawnWork = 0f;
    }

    /// <summary>True while a dawn's mending waits to be ordered (for tests and probes).</summary>
    public static bool Due => due;

    /// <summary>A dawn in one's own Haven, at home or passed away (HavenDawn): its mending is ordered once home has settled.</summary>
    public static void Dawn() => due = true;

    /// <summary>
    /// A wall piece or gate (HavenWalls: not a path) or a trap (its prefab bites: SpikeTrap) of the player's own: what the rule mends.
    /// Homes, workplaces and paths are left to the keeper's order.
    /// </summary>
    public static bool Covers(BuildingDefinition kind) =>
        kind != null && kind.Faction == Faction.Player && (HavenWalls.IsWall(kind) || IsTrap(kind));

    /// <summary>True for a trap (its prefab bites: SpikeTrap).</summary>
    public static bool IsTrap(BuildingDefinition kind) => kind != null && kind.Prefab != null && kind.Prefab.GetComponent<SpikeTrap>() != null;

    /// <summary>Whether a covered piece at <paramref name="health"/> (0..1) is hurt enough for the dawn: broken, or below
    /// <paramref name="below"/> (WardBreachSettings › Mend At Dawn Below).</summary>
    public static bool WantsMending(float health, bool broken, float below) => broken || health < below;

    /// <summary>
    /// What one dawn may spend of a material the chests hold <paramref name="have"/> of: at most <paramref name="share"/> of it, and never
    /// into the <paramref name="reserved"/> a waiting plan needs.
    /// </summary>
    public static int Spendable(int have, float share, int reserved)
    {
        if (have <= 0)
        {
            return 0;
        }

        int byShare = Mathf.FloorToInt(have * Mathf.Clamp01(share) + 0.0001f);
        return Mathf.Max(0, Mathf.Min(byShare, have - Mathf.Max(0, reserved)));
    }

    /// <summary>Game hours from <paramref name="hour"/> until the clock next passes dawn (HavenDawn.Hour), as DayNightCycle counts a dawn
    /// passed away: from dawn itself, a whole day.</summary>
    public static float HoursToDawn(float hour) => 24f - Mathf.Repeat(hour - HavenDawn.Hour, 24f);

    /// <summary>
    /// The hammering waiting for the builders left in <paramref name="haven"/> while the player is away: the repairs home's next dawn
    /// orders, noted at home, once that dawn has come round on the away clock. 0 before it, with the rule off, or for any Haven but one's own.
    /// </summary>
    public static float WorkWaitingAway(IHavenView haven) =>
        dawnWork > 0f && DayNightCycle.AwayStamp >= nextDawnAt && haven != null && ReferenceEquals(haven, GameSession.Home) ? dawnWork : 0f;

    /// <summary>
    /// Each frame (SettlementSystem): at home and settled, a dawn's mending waiting is ordered (unless a breach is under way), and the next
    /// dawn's is worked out ahead now and then for the builders while the player is away.
    /// </summary>
    public static void Tick(SettlementState home, float secondsHere)
    {
        if (secondsHere <= SettleSeconds || !Place.InOwnHaven)
        {
            return;
        }

        if (due)
        {
            OrderDue(home);
        }

        if (Time.unscaledTime >= nextNote)
        {
            nextNote = Time.unscaledTime + NoteSeconds;
            NoteAhead(home);
        }
    }

    /// <summary>
    /// Orders a dawn's mending still waiting, now (home come back: ResidentBuilders.Start does it before the time saved away is spent;
    /// Tick otherwise). Nothing while no dawn waits, away from one's own Haven, or in a breach (it waits for the end). Returns the repairs
    /// ordered (empty when none).
    /// </summary>
    public static List<Construction> OrderDue(SettlementState home)
    {
        if (!due || home == null || !Place.InOwnHaven)
        {
            return new List<Construction>();
        }

        WardBreachDirector breach = WardBreachDirector.Current;
        if (breach != null && breach.IsUnderWay)
        {
            return new List<Construction>();
        }

        due = false;
        // What was noted ahead for this dawn is ordered now (its scaffolds count for the builders from here: HavenProgress); the next
        // dawn's is noted again.
        ForgetNote();
        return Morning(home);
    }

    // Home's next dawn, on the away clock, and the hammering its mending would need with the chests as they are: the builders left at home
    // go on to it once that dawn comes, while the player is away (WorkWaitingAway). Nothing with the rule off or a clock that stands.
    private static void NoteAhead(SettlementState home)
    {
        if (clock == null)
        {
            clock = Object.FindAnyObjectByType<DayNightCycle>();
        }

        float secondsPerDay = clock != null && clock.ClockRuns && clock.Profile != null ? clock.Profile.DayLengthMinutes * 60f : 0f;
        if (secondsPerDay <= 0f || home == null || !KeeperRules.IsOn(home, KeeperRules.MendWalls))
        {
            ForgetNote();
            return;
        }

        float work = 0f;
        Choose(Chests(), construction =>
        {
            work += construction.RepairWorkIfOrdered;
            return true;
        }, null, out _);
        nextDawnAt = DayNightCycle.AwayStamp + HoursToDawn(clock.Hour) * secondsPerDay / 24f;
        dawnWork = work;
    }

    /// <summary>
    /// Orders the morning's repairs now (OrderDue; a probe may call it), if the rule holds: the hurt walls, gates and traps in turn, broken
    /// first, within the dawn's cap, paid from the chests alone (not what the player carries); the rest left. Says it in one line. Returns
    /// the repairs ordered.
    /// </summary>
    public static List<Construction> Morning(SettlementState home)
    {
        var ordered = new List<Construction>();
        if (home == null || !Place.InOwnHaven || !KeeperRules.IsOn(home, KeeperRules.MendWalls))
        {
            return ordered;
        }

        MaterialPool chests = Chests();
        var spent = new Dictionary<Object, int>();
        Choose(chests, construction =>
        {
            if (!construction.TryOrderRepairFrom(chests))
            {
                return false;
            }

            ordered.Add(construction);
            return true;
        }, spent, out int waiting);

        if (ordered.Count == 0 && waiting == 0)
        {
            return ordered;
        }

        bool walls = false, traps = false;
        foreach (Construction construction in ordered)
        {
            bool trap = IsTrap(construction.Definition);
            traps |= trap;
            walls |= !trap;
        }

        // Free costs (a playtest cheat) pay nothing: nothing to name.
        string paid = Cheats.FreeCosts ? "" : Paid(spent);
        PlaytestLogger.Note(PlaytestLog.WallsMended, "dawn", ordered.Count, $"waiting {waiting}; paid {paid}");
        string line = Line(ordered.Count, waiting, walls, traps, paid);
        if (line != null)
        {
            GameMessages.Post(line, MessageKind.Info);
            HavenLog.Note(line, "Hammer", ordered[0].transform.position, ownHaven: true);
        }
        else
        {
            // Nothing ordered: no line in the feed each morning (the hurt-buildings alert stands), only the keeper's log says why.
            HavenLog.Note("The walls are hurt, but the chests can't spare enough to mend them.", "Hammer", ownHaven: true);
        }

        return ordered;
    }

    // The chests only: what the player carries is theirs to spend (as BuildPlans pays a plan).
    private static MaterialPool Chests() => new MaterialPool(null, null, GameSession.Stash.Resources, GameSession.Stash.Items);

    // The dawn's choice over the pieces standing here (Morning orders them; NoteAhead only adds up their work): covered and hurt enough,
    // broken first, each whose whole cost fits what the chests can spare, up to the cap.
    private static int Choose(MaterialPool chests, Func<Construction, bool> take, Dictionary<Object, int> spent, out int waiting)
    {
        WardBreachSettings rules = WardBreachSettings.Current;
        var hurt = new List<Construction>();
        foreach (Construction construction in BuildingRepairs.NeedingRepair())
        {
            if (Covers(construction.Definition) && construction.TryGetComponent(out Damageable health)
                && WantsMending(health.HealthFraction, health.IsBroken, rules.MendAtDawnBelow))
            {
                hurt.Add(construction);
            }
        }

        if (hurt.Count == 0)
        {
            waiting = 0;
            return 0;
        }

        Dictionary<Object, int> kept = rules.MendAtDawnKeepsPlanMaterials ? PlansNeed() : null;
        return OrderWithin(hurt, RepairCostOf, take,
            material => Cheats.FreeCosts ? int.MaxValue
                : Spendable(Have(chests, material), rules.MendAtDawnSpendShare, kept != null && kept.TryGetValue(material, out int reserved) ? reserved : 0),
            rules.MendAtDawnMostRepairs, spent, out waiting);
    }

    private static void RepairCostOf(Construction construction, out List<ResourceAmount> resources, out List<ItemAmount> items) =>
        construction.RepairCost(out resources, out items);

    private static int Have(MaterialPool chests, Object material) =>
        material is ResourceDefinition resource ? chests.Have(resource) : material is ItemDefinition item ? chests.Have(item) : 0;

    // What the plans laid out here and waiting for their materials will be paid with, all of it at once (Construction.TryPayPlan).
    private static Dictionary<Object, int> PlansNeed()
    {
        var need = new Dictionary<Object, int>();
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building != null && building.TryGetComponent(out Construction construction) && construction.IsPlan)
            {
                construction.Cost(out IReadOnlyList<ResourceAmount> resources, out IReadOnlyList<ItemAmount> items);
                AddUp(need, resources, items);
            }
        }

        return need;
    }

    /// <summary>What mending one piece costs (Construction.RepairCost).</summary>
    public delegate void CostOf<in T>(T piece, out List<ResourceAmount> resources, out List<ItemAmount> items);

    /// <summary>
    /// The dawn's rule apart from the scene (Morning; the tests): walks <paramref name="hurt"/> in turn (broken first, then the most hurt),
    /// ordering each through <paramref name="order"/> only while fewer than <paramref name="most"/> are ordered (0: no cap) and its whole
    /// cost fits what is left of each material's <paramref name="spendable"/> (asked once a material). What was ordered is added up in
    /// <paramref name="spent"/> (may be null); the rest are counted <paramref name="waiting"/>. Returns how many were ordered.
    /// </summary>
    public static int OrderWithin<T>(IEnumerable<T> hurt, CostOf<T> costOf, Func<T, bool> order, Func<Object, int> spendable, int most,
        Dictionary<Object, int> spent, out int waiting)
    {
        var left = new Dictionary<Object, int>();
        var needs = new Dictionary<Object, int>();
        int ordered = 0;
        waiting = 0;
        foreach (T piece in hurt)
        {
            if (most > 0 && ordered >= most)
            {
                waiting++;
                continue;
            }

            costOf(piece, out List<ResourceAmount> resources, out List<ItemAmount> items);
            needs.Clear();
            AddUp(needs, resources, items);
            if (!Fits(needs, left, spendable) || !order(piece))
            {
                waiting++;
                continue;
            }

            foreach (KeyValuePair<Object, int> need in needs)
            {
                left[need.Key] -= need.Value;
                if (spent != null)
                {
                    spent[need.Key] = (spent.TryGetValue(need.Key, out int had) ? had : 0) + need.Value;
                }
            }

            ordered++;
        }

        return ordered;
    }

    private static bool Fits(Dictionary<Object, int> needs, Dictionary<Object, int> left, Func<Object, int> spendable)
    {
        foreach (KeyValuePair<Object, int> need in needs)
        {
            if (!left.TryGetValue(need.Key, out int can))
            {
                can = left[need.Key] = Mathf.Max(0, spendable(need.Key));
            }

            if (can < need.Value)
            {
                return false;
            }
        }

        return true;
    }

    private static void AddUp(Dictionary<Object, int> into, IEnumerable<ResourceAmount> resources, IEnumerable<ItemAmount> items)
    {
        if (resources != null)
        {
            foreach (ResourceAmount cost in resources)
            {
                if (cost.Resource != null && cost.Amount > 0)
                {
                    into[cost.Resource] = (into.TryGetValue(cost.Resource, out int had) ? had : 0) + cost.Amount;
                }
            }
        }

        if (items != null)
        {
            foreach (ItemAmount cost in items)
            {
                if (cost.Item != null && cost.Amount > 0)
                {
                    into[cost.Item] = (into.TryGetValue(cost.Item, out int had) ? had : 0) + cost.Amount;
                }
            }
        }
    }

    /// <summary>What a dawn spent, as the player reads amounts everywhere (AmountText): "9 Log, 2 Stone".</summary>
    public static string Paid(IReadOnlyDictionary<Object, int> spent)
    {
        var resources = new List<ResourceAmount>();
        var items = new List<ItemAmount>();
        foreach (KeyValuePair<Object, int> one in spent)
        {
            if (one.Value <= 0)
            {
                continue;
            }

            if (one.Key is ResourceDefinition resource)
            {
                resources.Add(new ResourceAmount(resource, one.Value));
            }
            else if (one.Key is ItemDefinition item)
            {
                items.Add(new ItemAmount(item, one.Value));
            }
        }

        string these = AmountText.Describe(resources), those = AmountText.Describe(items);
        return these.Length > 0 && those.Length > 0 ? these + ", " + those : these + those;
    }

    /// <summary>
    /// The morning's one line: "Dawn: 3 wall repairs ordered (9 Log from the chests). 2 more wait for a later dawn." Null when nothing was
    /// ordered (nothing to tell in the feed).
    /// </summary>
    public static string Line(int ordered, int waiting, bool walls, bool traps, string paid)
    {
        if (ordered <= 0)
        {
            return null;
        }

        string what = walls && traps ? "wall and trap" : traps ? "trap" : "wall";
        string line = $"Dawn: {ordered} {what} repair{(ordered == 1 ? "" : "s")} ordered"
                      + (string.IsNullOrEmpty(paid) ? "." : $" ({paid} from the chests).");
        return waiting > 0 ? $"{line} {waiting} more wait{(waiting == 1 ? "s" : "")} for a later dawn." : line;
    }

    /// <summary>What the dawn's repairs were, for the builders' line home: "walls", "traps" or "walls and traps".</summary>
    public static string Kinds(IEnumerable<Construction> repairs)
    {
        bool walls = false, traps = false;
        foreach (Construction repair in repairs)
        {
            bool trap = repair != null && IsTrap(repair.Definition);
            traps |= trap;
            walls |= !trap;
        }

        return walls && traps ? "walls and traps" : traps ? "traps" : "walls";
    }
}
