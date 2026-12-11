using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// The Carpenter and the Mason finish what the player left as scaffolds while the player raids (the user, 2026-11-15:
/// "yes, Tor and Hild finish scaffolds while the player is on a raid"; DQB2's residents and Sons of the Forest's Kelvin).
/// Away from home, SettlementSystem saves up builder-seconds (<see cref="WorkAway"/>: each second times the builders at
/// home then); back home, this spends them on the paid-for scaffolds standing there, oldest first: builder-seconds ×
/// HomeLifeSettings › Builder Work Per Second of hammering. Only builders at home count (review 2026-11-16): not one who
/// went along on the raid, nor one whose work the player paused. The player can still hammer anything themselves. On the
/// portal, added by HomePortal; only in the game that keeps the Haven.
/// </summary>
[DisallowMultipleComponent]
public sealed class ResidentBuilders : MonoBehaviour
{
    // Who did the work while the player was away, for the message home. Not saved: after a load the message names the
    // builders at home now.
    private static readonly List<ResidentDefinition> worked = new List<ResidentDefinition>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => ForgetGame();

    /// <summary>Forgets who built while the player was away in the game being played (a new game, or a load: GameSession): a raid
    /// left by the menu named the old game's builders in the next game's message home.</summary>
    public static void ForgetGame()
    {
        worked.Clear();
        hammered.Clear();
    }

    // Seconds of building work while the player is away not yet counted toward each one's Construction (counted a second's worth at a
    // time: a frame's sliver was lost to a float holding thousands of experience).
    private static readonly Dictionary<ResidentDefinition, float> hammered = new Dictionary<ResidentDefinition, float>();

    /// <summary>
    /// How many who live here build (their job is one of HomeLifeSettings › Builders) and are at home to do it: not
    /// <paramref name="away"/> (who went along on the raid), nor anyone whose work is paused.
    /// </summary>
    public static int Count(SettlementState settlement, ResidentDefinition away = null)
    {
        int count = 0;
        foreach (ResidentRecord record in settlement.Residents)
        {
            count += Builds(record, away) ? 1 : 0;
        }

        return count;
    }

    /// <summary>True when this resident builds while the player is away: a builder's job, at home, not paused.</summary>
    public static bool Builds(ResidentRecord record, ResidentDefinition away = null) =>
        record != null && record.Job != null && !record.WorkPaused && record.Resident != null && record.Resident != away
        && Contains(HomeLifeSettings.Current.Builders, record.Job);

    /// <summary>
    /// True when this resident lends a hand at scaffolds (the user, 2026-11-22: "NPC's in base should help build structures even
    /// before we unlock Keeper's view"): anyone at home and not paused who isn't a builder, at HomeLifeSettings › Helper Share of a
    /// builder's pace, and only while their own work has nothing for them (ResidentLife at home; <see cref="WorkAway"/> away).
    /// </summary>
    public static bool Helps(ResidentRecord record, ResidentDefinition away = null) =>
        record != null && !record.WorkPaused && record.Resident != null && record.Resident != away
        && HomeLifeSettings.Current.HelperShare > 0f && !Builds(record, away);

    /// <summary>How much of a builder's pace this resident hammers at: 1 for a builder, Helper Share for anyone else who helps.</summary>
    public static float ShareOf(ResidentRecord record, ResidentDefinition away = null) =>
        Builds(record, away) ? 1f : Helps(record, away) ? HomeLifeSettings.Current.HelperShare : 0f;

    // Away, a helper helps only with nothing of their own to do: an idle bench (or a stuck one, as at home) and no ring of theirs drawn.
    private static bool FreeToHelp(SettlementState settlement, ResidentRecord record)
    {
        StationQueue bench = WorkerProduction.QueueOf(settlement, record);
        if (bench != null && !bench.IsIdle && !bench.Blocked)
        {
            return false;
        }

        if (RingWork.KindFor(record, WorkerSettings.Current, out RingKind kind))
        {
            foreach (RingOrder ring in settlement.Rings)
            {
                if (ring.Kind == kind)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>The names of those who build at home now, for the message home.</summary>
    public static string Names(SettlementState settlement, ResidentDefinition away = null)
    {
        var names = new List<string>();
        foreach (ResidentRecord record in settlement.Residents)
        {
            if (Builds(record, away))
            {
                names.Add(record.Resident.DisplayName);
            }
        }

        return Join(names);
    }

    private static string Join(List<string> names) =>
        names.Count <= 1 ? string.Join("", names) : string.Join(", ", names.GetRange(0, names.Count - 1)) + " and " + names[names.Count - 1];

    /// <summary>
    /// The player has been away <paramref name="seconds"/> more (SettlementSystem, in a raid): the builders at home then put
    /// in that much each, and anyone else free to help their share (<see cref="Helps"/>), and are remembered for the message home.
    /// False when nobody could.
    /// </summary>
    public static bool WorkAway(SettlementState settlement, float seconds, ResidentDefinition away)
    {
        float hands = 0f;
        foreach (ResidentRecord record in settlement.Residents)
        {
            // Out of the Haven (a party, an outpost, a foray: ResidentsOut), nobody builds at home.
            float share = ResidentsOut.Now(settlement, record, away) ? 0f
                : Builds(record, away) ? 1f : Helps(record, away) && FreeToHelp(settlement, record) ? HomeLifeSettings.Current.HelperShare : 0f;
            if (share > 0f)
            {
                // A practised builder's hands count for more (their Construction: ResidentTalents), and practise as they work.
                PeopleSettings people = PeopleSettings.Current;
                hands += share * ResidentLife.WorkPace(record, people.BuildingSkill);
                if (settlement.ScaffoldsWantHands && seconds > 0f && record.Resident != null)
                {
                    float since = (hammered.TryGetValue(record.Resident, out float had) ? had : 0f) + seconds * share;
                    if (since >= 1f)
                    {
                        ResidentTalents.Practise(record, people.BuildingSkill, 1, since * people.BuildPracticePerSecond);
                        since = 0f;
                    }

                    hammered[record.Resident] = since;
                }

                if (!worked.Contains(record.Resident))
                {
                    worked.Add(record.Resident);
                }
            }
        }

        if (hands <= 0f || seconds <= 0f)
        {
            return false;
        }

        settlement.AddBuilderSeconds(seconds * hands);
        return true;
    }

    /// <summary>True when a paid-for scaffold stands at home (work waiting for builders).</summary>
    /// <summary>The hammering every paid scaffold at home still needs (Construction work), noted for the time away.</summary>
    public static float ScaffoldWorkLeft()
    {
        float left = 0f;
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building.TryGetComponent(out Construction construction) && ((construction.IsBuilding && construction.Paid) || construction.IsRepairing))
            {
                left += construction.WorkLeft;
            }
        }

        return left;
    }

    public static bool AnyScaffold()
    {
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building.TryGetComponent(out Construction construction) && ((construction.IsBuilding && construction.Paid) || construction.IsRepairing))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// How the work is shared: <paramref name="work"/> seconds of hammering over scaffolds still needing
    /// <paramref name="remaining"/> seconds each, in order, each finished before the next is begun. Pure, for the tests.
    /// </summary>
    public static float[] Spread(float work, IReadOnlyList<float> remaining)
    {
        var given = new float[remaining.Count];
        for (int i = 0; i < remaining.Count && work > 0f; i++)
        {
            given[i] = Mathf.Min(work, Mathf.Max(0f, remaining[i]));
            work -= given[i];
        }

        return given;
    }

    private IEnumerator Start()
    {
        // Saved work is put back in every building's Start: wait until it is.
        yield return null;
        yield return null;
        if (HavenVisit.IsVisiting)
        {
            yield break;
        }

        // Only off a visit (above), where one's own Haven is the one here.
        SettlementState settlement = GameSession.Home;
        // A dawn passed away (a raid over 6:00): the walls it mends are ordered now, before the time saved is spent (WallMending: the
        // builders went on to them once that dawn came), and given that time after the scaffolds standing when the player left.
        List<Construction> dawn = WallMending.OrderDue(settlement);
        // Builder-seconds: each second away already times the builders who were at home then (WorkAway).
        float seconds = settlement.TakeBuilderSeconds();
        var who = new List<string>();
        foreach (ResidentDefinition one in worked)
        {
            if (one != null && HavenPeople.RecordOf(one.Id) != null)
            {
                who.Add(one.DisplayName);
            }
        }

        worked.Clear();
        string names = who.Count > 0 ? Join(who) : Names(settlement);
        if (seconds <= 0f || names.Length == 0)
        {
            yield break;
        }

        var sites = new List<Construction>();
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building.TryGetComponent(out Construction construction) && ((construction.IsBuilding && construction.Paid) || construction.IsRepairing))
            {
                sites.Add(construction);
            }
        }

        // The keeper's highest first (WorkRules), then the scaffolds the time was saved for before the dawn's repairs (in the dawn's own
        // order, broken first), then oldest first (save ids are stable), so the same work goes to the same place on every machine.
        sites.Sort((a, b) =>
        {
            string idA = a.GetComponent<BuildingObject>().Id, idB = b.GetComponent<BuildingObject>().Id;
            int first = settlement.ScaffoldPriority(idB).CompareTo(settlement.ScaffoldPriority(idA));
            if (first != 0)
            {
                return first;
            }

            int dawnA = dawn.IndexOf(a), dawnB = dawn.IndexOf(b);
            if (dawnA != dawnB)
            {
                return dawnA < 0 ? -1 : dawnB < 0 ? 1 : dawnA.CompareTo(dawnB);
            }

            return string.CompareOrdinal(idA ?? a.name, idB ?? b.name);
        });
        var remaining = new List<float>();
        foreach (Construction site in sites)
        {
            // A scaffold's hammering left, or a repair's (Construction.WorkLeft).
            remaining.Add(site.WorkLeft);
        }

        float[] given = Spread(seconds * HomeLifeSettings.Current.BuilderWorkPerSecond, remaining);
        var finished = new List<string>();
        var raised = new List<string>();
        int mended = 0, mending = 0;
        for (int i = 0; i < sites.Count; i++)
        {
            if (given[i] <= 0f)
            {
                continue;
            }

            string name = sites[i].Definition.DisplayName;
            sites[i].AddWork(given[i]);
            bool done = !sites[i].IsBuilding && !sites[i].IsRepairing;
            // The dawn's repairs are told together (the walls), not a wall piece at a time.
            if (dawn.Contains(sites[i]))
            {
                mended += done ? 1 : 0;
                mending += done ? 0 : 1;
                continue;
            }

            (done ? finished : raised).Add(name);
        }

        if (finished.Count == 0 && raised.Count == 0 && mended + mending == 0)
        {
            yield break;
        }

        var parts = new List<string>();
        if (finished.Count > 0)
        {
            parts.Add($"the {string.Join(", the ", finished)} {(finished.Count == 1 ? "stands" : "stand")}");
        }

        if (raised.Count > 0)
        {
            parts.Add($"the {string.Join(", the ", raised)} rose further");
        }

        if (mended + mending > 0)
        {
            parts.Add($"the {WallMending.Kinds(dawn)} {(mended == dawn.Count ? "are mended" : "are partly mended")}");
        }

        string said = $"While you were away {names} worked on the scaffolds: {Clauses(parts)}.";
        GameMessages.Post(said, MessageKind.Gain);
        HavenLog.Note(said, "Hammer");
    }

    /// <summary>"a", "a, and b", "a, b, and c": the parts of the builders' line home.</summary>
    public static string Clauses(IReadOnlyList<string> parts)
    {
        if (parts.Count <= 1)
        {
            return parts.Count == 1 ? parts[0] : "";
        }

        var said = new StringBuilder();
        for (int i = 0; i < parts.Count - 1; i++)
        {
            said.Append(i > 0 ? ", " : "").Append(parts[i]);
        }

        return said.Append(", and ").Append(parts[parts.Count - 1]).ToString();
    }

    private static bool Contains(IReadOnlyList<JobDefinition> jobs, JobDefinition job)
    {
        foreach (JobDefinition one in jobs)
        {
            if (one == job)
            {
                return true;
            }
        }

        return false;
    }
}
