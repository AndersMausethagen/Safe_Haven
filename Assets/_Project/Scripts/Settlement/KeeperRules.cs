/// <summary>
/// The keeper's standing rules (Docs/GameplaySystemsAnalysis_2026-12-10.md, answer 13 and building-10; people-10's kit mending is meant to
/// be the next): chores the Haven sees to by itself, each on or off for the whole Haven, with no orders to give. A rule stands at its
/// data's default until the keeper sets it (SettlementState.RuleChoices, saved), as WorkRules stand over a job's numbers, so a Haven
/// never touched works as the data says. Changed through the "keeper.rule" decision: in a friend's Haven the host's game makes it.
/// Each rule says what it does in a line, and one morning line at most when it does it (WallMending).
/// </summary>
public static class KeeperRules
{
    /// <summary>"Keep the walls mended": each dawn, repairs are ordered for the hurt wall pieces, gates and traps, a few at a time, paid
    /// from what the chests can spare (WallMending). On by default (WardBreachSettings › Mend Walls At Dawn).</summary>
    public const string MendWalls = "walls.mend";

    /// <summary>True for a rule there is.</summary>
    public static bool Known(string rule) => rule == MendWalls;

    /// <summary>What a rule is where the keeper hasn't set it: its data's word.</summary>
    public static bool DefaultOf(string rule) => rule == MendWalls && WardBreachSettings.Current.MendWallsAtDawn;

    /// <summary>Whether <paramref name="rule"/> holds in <paramref name="haven"/>: the keeper's word where set, else the data's.</summary>
    public static bool IsOn(IHavenView haven, string rule) =>
        haven != null && rule != null && (haven.RuleChoices.TryGetValue(rule, out bool on) ? on : DefaultOf(rule));

    /// <summary>What the rule means, set as it is, in a line (its button's hover, the decision's answer).</summary>
    public static string Words(string rule, bool on) => rule != MendWalls ? ""
        : on ? "Hurt walls, gates and traps are mended each dawn, a few at a time, from what the chests can spare"
        : "Hurt walls, gates and traps wait for your order";

    /// <summary>Turns <paramref name="rule"/> the other way for the Haven where it is kept (one's own; a friend's in their game).</summary>
    [HavenDecision("keeper.rule")]
    private static HavenDecisions.Outcome Turn(string rule)
    {
        if (!Known(rule))
        {
            return HavenDecisions.Outcome.Refused("No such rule.");
        }

        bool on = !IsOn(GameSession.Home, rule);
        GameSession.Home.SetRuleChoice(rule, on);
        return HavenDecisions.Outcome.Made(Words(rule, on) + ".");
    }
}
