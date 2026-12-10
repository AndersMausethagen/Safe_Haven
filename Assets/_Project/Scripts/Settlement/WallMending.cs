using UnityEngine;

/// <summary>
/// The keeper's rule "Keep the walls mended" (KeeperRules.MendWalls; Docs/GameplaySystemsAnalysis_2026-12-10.md, answer 13 and
/// building-10; Kingdom Two Crowns' builders mend the walls by day): each dawn in one's own Haven, a repair is ordered for every hurt wall
/// piece, gate and trap (broken first, then the most hurt: BuildingRepairs.NeedingRepair), paid from the chests at the usual cost
/// (BuildingRepairs.CurrentShare, the Carpenter and Patch Up as ever) as far as they go; what they can't pay waits for a later dawn or the
/// keeper's own order. Nothing is mended at once: the builders and free hands hammer the repairs as any ordered repair (ResidentLife,
/// ResidentBuilders), and so may the player. One quiet line says it, in the feed and the keeper's log, and the repairs end without a
/// line each (Construction.TryOrderRepairFrom).
/// <para>
/// A dawn passed away (a raid, a friend's Haven) waits for home to settle, as the people's morning does (PeopleDay), and a dawn in a breach
/// waits for the breach to end: its guards mend the walls while a wave gathers (WardBreachDirector), and the morning's mending comes after.
/// Only in the game that keeps the Haven (HavenDawn passes no dawn in a friend's).
/// </para>
/// </summary>
public static class WallMending
{
    // As PeopleDay: home's buildings are in (PersistentScene restores them as the scene loads) and settled.
    private const float SettleSeconds = 3f;

    // A dawn passed, its mending still to order.
    private static bool due;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => due = false;

    /// <summary>Forgets a morning's mending still waiting (a new game or a load: GameSession.Reset).</summary>
    public static void ForgetGame() => due = false;

    /// <summary>True while a dawn's mending waits to be ordered (for tests and probes).</summary>
    public static bool Due => due;

    /// <summary>A dawn in one's own Haven, at home or passed away (HavenDawn): its mending is ordered once home has settled (Tick).</summary>
    public static void Dawn() => due = true;

    /// <summary>
    /// A wall piece or gate (HavenWalls: not a path) or a trap (its prefab bites: SpikeTrap) of the player's own: what the rule mends.
    /// Homes, workplaces and paths are left to the keeper's order.
    /// </summary>
    public static bool Covers(BuildingDefinition kind) =>
        kind != null && kind.Faction == Faction.Player && (HavenWalls.IsWall(kind) || IsTrap(kind));

    private static bool IsTrap(BuildingDefinition kind) => kind != null && kind.Prefab != null && kind.Prefab.GetComponent<SpikeTrap>() != null;

    /// <summary>Home again, or the breach over, with a dawn's mending waiting: ordered now (SettlementSystem.Update).</summary>
    public static void Tick(SettlementState home, float secondsHere)
    {
        if (!due || secondsHere <= SettleSeconds || !Place.InOwnHaven)
        {
            return;
        }

        WardBreachDirector breach = WardBreachDirector.Current;
        if (breach != null && breach.IsUnderWay)
        {
            return;
        }

        due = false;
        Morning(home);
    }

    /// <summary>
    /// Orders the morning's repairs now (Tick; a probe may call it), if the rule holds: each hurt wall, gate and trap in turn, broken first,
    /// paid from the chests alone (not what the player carries) while they hold its whole cost; the rest left. Says it in one line.
    /// </summary>
    public static void Morning(SettlementState home)
    {
        if (home == null || !Place.InOwnHaven || !KeeperRules.IsOn(home, KeeperRules.MendWalls))
        {
            return;
        }

        // The chests only: what the player carries is theirs to spend (as BuildPlans pays a plan).
        var chests = new MaterialPool(null, null, GameSession.Stash.Resources, GameSession.Stash.Items);
        int ordered = 0, unpaid = 0;
        bool walls = false, traps = false;
        Vector3? first = null;
        foreach (Construction construction in BuildingRepairs.NeedingRepair())
        {
            BuildingObject piece = construction.GetComponent<BuildingObject>();
            if (piece == null || !Covers(piece.Definition))
            {
                continue;
            }

            if (!construction.TryOrderRepairFrom(chests))
            {
                unpaid++;
                continue;
            }

            ordered++;
            first ??= piece.transform.position;
            bool trap = IsTrap(piece.Definition);
            traps |= trap;
            walls |= !trap;
        }

        if (ordered == 0 && unpaid == 0)
        {
            return;
        }

        PlaytestLogger.Note(PlaytestLog.WallsMended, "dawn", ordered, $"unpaid {unpaid}");
        string line = Line(ordered, unpaid, walls, traps);
        if (line != null)
        {
            GameMessages.Post(line, MessageKind.Info);
            HavenLog.Note(line, "Hammer", first, ownHaven: true);
        }
        else
        {
            // Nothing paid: no line in the feed each morning (the hurt-buildings alert stands), only the keeper's log says why.
            HavenLog.Note("The walls are hurt, but the chests hold too little to mend them.", "Hammer", ownHaven: true);
        }
    }

    /// <summary>
    /// The morning's one line: "Dawn: 3 wall repairs ordered, paid from the chests. 2 more wait for materials." Null when nothing was
    /// ordered (nothing to tell in the feed).
    /// </summary>
    public static string Line(int ordered, int unpaid, bool walls, bool traps)
    {
        if (ordered <= 0)
        {
            return null;
        }

        string what = walls && traps ? "wall and trap" : traps ? "trap" : "wall";
        string line = $"Dawn: {ordered} {what} repair{(ordered == 1 ? "" : "s")} ordered, paid from the chests.";
        return unpaid > 0 ? $"{line} {unpaid} more wait{(unpaid == 1 ? "s" : "")} for materials." : line;
    }
}
