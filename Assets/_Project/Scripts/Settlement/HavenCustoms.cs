using System;
using System.Collections.Generic;

/// <summary>
/// The Haven's customs (Docs/KeepersViewResearch_2026-11-30.md Step 7, light; the user's answer: trades between two goods, one pick a
/// rank, never a heavy system): from HavenSettings › Customs From Rank, each rank reached owes one custom, chosen from a few offered
/// (Customs Offered, in turn through the list, so later picks see others); chosen for good. A custom moves what the Haven already has:
/// the working day's length (ResidentRoutine.HoursOf), everyone's spirits (ResidentSpirits), what breakfast eats (ResidentMeals),
/// comfort (HavenReadiness), work speed (HomeLife.WorkBonus). Settled through the haven.custom decision, so in co-op only the keeping game
/// does it; saved with the settlement (SettlementSaveData.customs).
/// <para>Since the user's answer 6 (2026-12-10: the oath is the rank's one pick) no new custom is owed while HavenSettings › Offer Customs
/// At Rank Up is off, its default: nothing is offered, the alert and the card stay away and the decision refuses. Customs a Haven settled
/// before keep doing all of the above, from its save, exactly as before.</para>
/// </summary>
public static class HavenCustoms
{
    /// <summary>The customs <paramref name="here"/> has settled, as definitions (unknown ids skipped).</summary>
    public static List<HavenCustomDefinition> Chosen(IHavenView here, HavenSettings settings)
    {
        var chosen = new List<HavenCustomDefinition>();
        if (here == null || settings == null)
        {
            return chosen;
        }

        foreach (string id in here.Customs)
        {
            HavenCustomDefinition custom = Find(id, settings);
            if (custom != null)
            {
                chosen.Add(custom);
            }
        }

        return chosen;
    }

    /// <summary>How many customs <paramref name="rank"/> (0 the camp) has earned, at most as many as there are. Pure, for tests.</summary>
    public static int Earned(int rank, int fromRank, int customs) => Math.Min(customs, Math.Max(0, rank - fromRank + 1));

    /// <summary>How many customs wait to be chosen now: none while Offer Customs At Rank Up is off (the oath is the rank's one pick).</summary>
    public static int Owed(IHavenView here, HavenSettings settings) =>
        here == null || settings == null || !settings.OfferCustomsAtRankUp ? 0
            : Math.Max(0, Earned(here.HavenRank, settings.CustomsFromRank, settings.Customs.Count) - here.Customs.Count);

    /// <summary>
    /// The customs offered now: Customs Offered of those not chosen, starting further down the list with each pick made, so the same few
    /// aren't offered every time. Empty when none is owed.
    /// </summary>
    public static List<HavenCustomDefinition> Offered(IHavenView here, HavenSettings settings)
    {
        var offered = new List<HavenCustomDefinition>();
        if (Owed(here, settings) <= 0)
        {
            return offered;
        }

        // A custom that moves breakfasts means nothing before the Haven's people eat from its chests (ResidentMeals.Expected): it would
        // be a free gift (Feast Nights' spirits) or an empty one (Lean Larders), so it waits until the Kitchen stands.
        bool eating = ResidentMeals.Expected(here, HomeLifeSettings.Current);
        var open = new List<HavenCustomDefinition>();
        foreach (HavenCustomDefinition custom in settings.Customs)
        {
            if (custom != null && !Contains(here.Customs, custom.Id) && (eating || custom.HungerShare == 0f))
            {
                open.Add(custom);
            }
        }

        int start = open.Count > 0 ? here.Customs.Count * settings.CustomsOffered % open.Count : 0;
        for (int i = 0; i < open.Count && offered.Count < settings.CustomsOffered; i++)
        {
            offered.Add(open[(start + i) % open.Count]);
        }

        return offered;
    }

    /// <summary>
    /// The Haven <paramref name="record"/> lives in: one's own (GameSession.Home) when it is one of its people, else the one here. In a
    /// friend's Haven one's own people still work at home (away), and their customs are their own Haven's, not the friend's.
    /// </summary>
    public static IHavenView HavenOf(ResidentRecord record)
    {
        SettlementState home = GameSession.Home;
        IReadOnlyList<ResidentRecord> people = home != null ? home.Residents : null;
        for (int i = 0; people != null && i < people.Count; i++)
        {
            if (ReferenceEquals(people[i], record))
            {
                return home;
            }
        }

        return GameSession.Here;
    }

    // ----- What they add up to, read by the systems they move -----

    public static float WorkHours(IHavenView here) => Sum(here, custom => custom.WorkHours);

    public static int SpiritSteps(IHavenView here) => (int)Sum(here, custom => custom.SpiritSteps);

    public static float HungerShare(IHavenView here) => Sum(here, custom => custom.HungerShare);

    public static int Comfort(IHavenView here) => (int)Sum(here, custom => custom.Comfort);

    public static float WorkSpeed(IHavenView here) => Sum(here, custom => custom.WorkSpeed);

    /// <summary>The customs settled, as reasons for spirits (each that moves them): its name, its icon, its step.</summary>
    public static IEnumerable<HavenCustomDefinition> MovingSpirits(IHavenView here)
    {
        foreach (HavenCustomDefinition custom in Chosen(here, HavenSettings.Current))
        {
            if (custom.SpiritSteps != 0)
            {
                yield return custom;
            }
        }
    }

    private static float Sum(IHavenView here, Func<HavenCustomDefinition, float> of)
    {
        // Indexed, no garbage: station speeds ask every frame.
        if (here == null || here.Customs.Count == 0)
        {
            return 0f;
        }

        HavenSettings settings = HavenSettings.Current;
        float sum = 0f;
        IReadOnlyList<string> ids = here.Customs;
        for (int i = 0; i < ids.Count; i++)
        {
            HavenCustomDefinition custom = Find(ids[i], settings);
            sum += custom != null ? of(custom) : 0f;
        }

        return sum;
    }

    public static HavenCustomDefinition Find(string id, HavenSettings settings)
    {
        if (string.IsNullOrEmpty(id) || settings == null)
        {
            return null;
        }

        IReadOnlyList<HavenCustomDefinition> all = settings.Customs;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] != null && all[i].Id == id)
            {
                return all[i];
            }
        }

        return null;
    }

    private static bool Contains(IReadOnlyList<string> ids, string id)
    {
        for (int i = 0; i < ids.Count; i++)
        {
            if (ids[i] == id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Settles <paramref name="customId"/> when it is one offered now.</summary>
    [HavenDecision("haven.custom")]
    private static HavenDecisions.Outcome Settle(string customId)
    {
        SettlementState home = GameSession.Home;
        HavenSettings settings = HavenSettings.Current;
        HavenCustomDefinition custom = Find(customId, settings);
        if (custom == null || !Offered(home, settings).Contains(custom))
        {
            return HavenDecisions.Outcome.Refused("That custom isn't one to choose now.");
        }

        home.AddCustom(custom.Id);
        HavenLog.Note($"The Haven settled a custom: {custom.DisplayName}.", custom.Icon, ownHaven: true);
        return HavenDecisions.Outcome.Made(string.IsNullOrWhiteSpace(custom.SettledLine)
            ? $"{custom.DisplayName} is the Haven's custom now: {custom.Gives}; {custom.Costs}."
            : custom.SettledLine);
    }
}
