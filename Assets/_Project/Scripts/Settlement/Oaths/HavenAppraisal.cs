using System.Collections.Generic;
using UnityEngine;

/// <summary>What the Haven is weighed on when its leader says how it stands (HavenAppraisal).</summary>
public enum HavenAspect
{
    Rest,
    Defence,
    Craft,
    People,
    Portal,
}

/// <summary>
/// How the Haven stands, as its leader says it when a rank's oaths are brought (BaseProgressionReview R6, "a Haven evaluation by
/// Sigrid"; Animal Crossing's rating): each aspect weighed against what a Haven of its rank should have (0 nothing, 1 all of it), the
/// best said as what it is good at and the worst as what it lacks (HavenSettings › Appraisal). Read when the card opens; nothing saved.
/// </summary>
public static class HavenAppraisal
{
    public readonly struct Word
    {
        public readonly HavenAspect Best;
        public readonly HavenAspect Worst;
        public readonly string Good;
        public readonly string Lacking;

        public Word(HavenAspect best, HavenAspect worst, string good, string lacking)
        {
            Best = best;
            Worst = worst;
            Good = good;
            Lacking = lacking;
        }
    }

    /// <summary>The best and the worst of <paramref name="scores"/> (ties go to the earlier aspect). Pure, for tests.</summary>
    public static void BestAndWorst(IReadOnlyDictionary<HavenAspect, float> scores, out HavenAspect best, out HavenAspect worst)
    {
        best = worst = HavenAspect.Rest;
        float high = float.MinValue, low = float.MaxValue;
        foreach (HavenAspect aspect in System.Enum.GetValues(typeof(HavenAspect)))
        {
            if (!scores.TryGetValue(aspect, out float score))
            {
                continue;
            }

            if (score > high)
            {
                high = score;
                best = aspect;
            }

            if (score < low)
            {
                low = score;
                worst = aspect;
            }
        }
    }

    /// <summary>What a Haven of <paramref name="rank"/> should have, against what it has: 0 to 1. Pure, for tests.</summary>
    public static float Against(float have, float expected) => expected <= 0f ? 1f : Mathf.Clamp01(have / expected);

    /// <summary>The Haven here weighed now, and its leader's word on it.</summary>
    public static Word Read(HavenSettings settings)
    {
        Dictionary<HavenAspect, float> scores = Score(GameSession.Here);
        BestAndWorst(scores, out HavenAspect best, out HavenAspect worst);
        return new Word(best, worst, LineFor(settings, best, true), LineFor(settings, worst, false));
    }

    private static Dictionary<HavenAspect, float> Score(IHavenView here)
    {
        int rank = Mathf.Max(1, here != null ? here.HavenRank : 1);
        var kinds = new HashSet<BuildingDefinition>();
        int craft = 0;
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building == null || building.Definition == null || building.Definition.Faction != Faction.Player || !building.IsStanding)
            {
                continue;
            }

            BuildCategory category = BuildCategories.Of(building.Definition);
            if (category == BuildCategory.Defence || category == BuildCategory.Walls)
            {
                kinds.Add(building.Definition);
            }

            if (category == BuildCategory.Stations)
            {
                craft = Mathf.Max(craft, building.TryGetComponent(out Construction construction) ? construction.Level : 1);
            }
        }

        int people = 0;
        if (here != null)
        {
            foreach (ResidentRecord record in here.Residents)
            {
                people += record != null && !record.IsAway ? 1 : 0;
            }
        }

        return new Dictionary<HavenAspect, float>
        {
            { HavenAspect.Rest, HavenReadiness.RestedShare },
            { HavenAspect.Defence, Against(kinds.Count, 1 + rank) },
            { HavenAspect.Craft, Against(craft, rank + 1) },
            { HavenAspect.People, Against(people, 2 + 2 * rank) },
            { HavenAspect.Portal, Against(PortalTiers.Current, rank) },
        };
    }

    private static string LineFor(HavenSettings settings, HavenAspect aspect, bool good)
    {
        foreach (HavenSettings.AppraisalLines lines in settings.Appraisal)
        {
            if (lines != null && lines.aspect == aspect)
            {
                return good ? lines.good : lines.lacking;
            }
        }

        return "";
    }
}
