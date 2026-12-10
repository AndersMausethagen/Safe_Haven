using System.Collections.Generic;

/// <summary>
/// The Haven's oaths (Docs/HavenOaths_2026-12-08.md): each Haven rank with oaths (HavenSettings › Ranks › Oaths) offers two, and one is
/// sworn for good; the other is gone. Ranks are answered in order, so a rank reached past the one still waiting is offered after it.
/// Nothing hangs on swearing soon: an oath waits until the player chooses. Sworn through the haven.oath decision (in co-op only the keeping
/// game swears), saved with the settlement (SettlementSaveData.oaths). What an oath does is asked of <see cref="IsSworn"/> by the
/// buildings and systems it opens.
/// </summary>
public static class HavenOaths
{
    /// <summary>True when <paramref name="here"/> has sworn <paramref name="oathId"/>.</summary>
    public static bool IsSworn(IHavenView here, string oathId)
    {
        if (here == null || string.IsNullOrEmpty(oathId))
        {
            return false;
        }

        IReadOnlyList<string> sworn = here.Oaths;
        for (int i = 0; i < sworn.Count; i++)
        {
            if (sworn[i] == oathId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the Haven the player stands in (theirs, or the friend's they visit) has sworn <paramref name="oathId"/>.</summary>
    public static bool IsSworn(string oathId) => IsSworn(GameSession.Here, oathId);

    /// <summary>True when the player's own Haven has sworn <paramref name="oathId"/>: for what it gives them in raids, wherever they are.</summary>
    public static bool OwnSworn(string oathId) => IsSworn(GameSession.Home, oathId);

    /// <summary>
    /// How far the sworn oath's building stands in the player's own Haven (its tier; 0: not sworn, or its building not raised), as the
    /// Haven last noted it (SettlementState.BuiltTier): what an oath does on a raid, where the Haven can't be looked at. An oath with no
    /// building counts as tier 1 once sworn.
    /// </summary>
    public static int OwnTier(string oathId) => TierIn(GameSession.Home, oathId, HavenSettings.Current);

    /// <summary>The same for <paramref name="home"/>. For tests.</summary>
    public static int TierIn(SettlementState home, string oathId, HavenSettings settings)
    {
        if (home == null || !IsSworn(home, oathId))
        {
            return 0;
        }

        HavenOathDefinition oath = Find(oathId, settings);
        return oath == null ? 0 : oath.Building == null ? 1 : home.BuiltTier(oath.Building);
    }

    /// <summary>
    /// The rank whose oath waits to be sworn: the lowest reached rank with two oaths, neither sworn. -1 when none waits.
    /// </summary>
    public static int Waiting(IHavenView here, HavenSettings settings)
    {
        if (here == null || settings == null)
        {
            return -1;
        }

        IReadOnlyList<HavenSettings.Rank> ranks = settings.Ranks;
        for (int rank = 0; rank <= here.HavenRank && rank < ranks.Count; rank++)
        {
            HavenOathDefinition[] pair = ranks[rank].oaths;
            if (pair == null || pair.Length < 2 || pair[0] == null || pair[1] == null)
            {
                continue;
            }

            if (!IsSworn(here, pair[0].Id) && !IsSworn(here, pair[1].Id))
            {
                return rank;
            }
        }

        return -1;
    }

    /// <summary>The two oaths offered now (empty when none waits).</summary>
    public static HavenOathDefinition[] Offered(IHavenView here, HavenSettings settings)
    {
        int rank = Waiting(here, settings);
        return rank < 0 ? new HavenOathDefinition[0] : settings.Ranks[rank].oaths;
    }

    /// <summary>Every oath of the ranks, in rank order (for finding one by id, and the Chronicle).</summary>
    public static IEnumerable<HavenOathDefinition> All(HavenSettings settings)
    {
        if (settings == null)
        {
            yield break;
        }

        foreach (HavenSettings.Rank rank in settings.Ranks)
        {
            if (rank?.oaths == null)
            {
                continue;
            }

            foreach (HavenOathDefinition oath in rank.oaths)
            {
                if (oath != null)
                {
                    yield return oath;
                }
            }
        }
    }

    public static HavenOathDefinition Find(string id, HavenSettings settings)
    {
        foreach (HavenOathDefinition oath in All(settings))
        {
            if (oath.Id == id)
            {
                return oath;
            }
        }

        return null;
    }

    /// <summary>The oath sworn at <paramref name="rank"/> (null: none yet, or the rank has none).</summary>
    public static HavenOathDefinition SwornAt(IHavenView here, HavenSettings settings, int rank)
    {
        if (settings == null || rank < 0 || rank >= settings.Ranks.Count || settings.Ranks[rank].oaths == null)
        {
            return null;
        }

        foreach (HavenOathDefinition oath in settings.Ranks[rank].oaths)
        {
            if (oath != null && IsSworn(here, oath.Id))
            {
                return oath;
            }
        }

        return null;
    }

    /// <summary>Swears <paramref name="oathId"/> when it is one offered now.</summary>
    [HavenDecision("haven.oath")]
    private static HavenDecisions.Outcome Swear(string oathId)
    {
        SettlementState home = GameSession.Home;
        HavenSettings settings = HavenSettings.Current;
        int rank = Waiting(home, settings);
        HavenOathDefinition oath = Find(oathId, settings);
        if (oath == null || rank < 0 || System.Array.IndexOf(settings.Ranks[rank].oaths, oath) < 0)
        {
            return HavenDecisions.Outcome.Refused("That oath isn't one to swear now.");
        }

        home.AddOath(oath.Id);
        HavenLog.Note($"The Haven swore an oath: {oath.DisplayName}.", oath.Icon, ownHaven: true);
        string building = oath.Building != null ? "building:" + oath.Building.name : "rank";
        // The banner and the card of what it opened (its building), and a line in the Chronicle.
        HavenMilestones.Mark(MilestoneSize.Major, "AN OATH IS SWORN", oath.DisplayName, oath.Pitch, $"We swore to the {oath.DisplayName}", building,
            key: "oath:" + oath.Id, logged: true);
        return HavenDecisions.Outcome.Made(string.IsNullOrWhiteSpace(oath.SwornLine) ? $"The Haven has sworn: {oath.DisplayName}." : oath.SwornLine);
    }
}
