using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One hour a raid can take place at (RaidDefinition › Time of Day): its name in the briefing, the clock hour, how
/// often it comes up and what it pays. Which one a run gets is rolled from the run's seed (<see cref="For"/>), before
/// the portal opens, so the briefing can show it. Night raids are darker (the night veil; monsters see less, the player
/// too), hold more and stronger creatures, and pay more.
/// </summary>
[Serializable]
public sealed class RaidTimeOfDay
{
    [Tooltip("Shown in the briefing, e.g. Day, Dusk, Night.")]
    public string name = "Day";
    [Tooltip("Hour of the day the raid is played at (0–24). The clock stands still during the raid.")]
    [Range(0f, 24f)] public float hour = 12f;
    [Tooltip("How often it comes up, against the others' chances.")]
    [Min(0f)] public float chance = 1f;
    [Tooltip("Multiplies what supply caches hold, like a raid modifier (1 = normal).")]
    [Min(0f)] public float lootMultiplier = 1f;
    [Tooltip("Multiplies how many creatures the raid spawns (1 = normal). How strong they are follows the dark: Resources/NightSettings.")]
    [Min(0f)] public float enemyDensity = 1f;
    [Tooltip("One line for the briefing: what this hour means.")]
    [TextArea(1, 3)] public string briefing;
    [Tooltip("How strongly what stands above (trees, rocks) darkens the ground at this hour: the sky-occlusion strength, 0 to 1 " +
             "(Docs/LightingBakeResearch_2026-11-17.md §3: a dense wood more, an open valley less, the night less so the player stays " +
             "readable). Below 0: Rendering Settings › Sky Occlusion In Raids.")]
    [Range(-1f, 1f)] public float skyCover = -1f;

    public string DisplayName => string.IsNullOrWhiteSpace(name) ? $"{hour:00}:00" : name;

    /// <summary>True for the hours after the sun is low: dusk and night.</summary>
    public bool IsDark => hour >= 18f || hour < 6f;

    /// <summary>The hour a run with this seed gets, or null when the raid has no times of day (the scene's own hour).</summary>
    public static RaidTimeOfDay For(RaidDefinition raid, int seed)
    {
        if (raid == null)
        {
            return null;
        }

        IReadOnlyList<RaidTimeOfDay> times = raid.TimesOfDay;
        int index = Pick(times, RaidLayout.SeedFor(seed, "TimeOfDay"));
        return index >= 0 ? times[index] : null;
    }

    /// <summary>The raid's first dark hour after sundown (dusk, where it has one), or null when it is never dark there.</summary>
    public static RaidTimeOfDay DuskOf(RaidDefinition raid)
    {
        RaidTimeOfDay dusk = null;
        foreach (RaidTimeOfDay time in raid != null ? raid.TimesOfDay : Array.Empty<RaidTimeOfDay>())
        {
            if (time != null && time.chance > 0f && time.IsDark && (dusk == null || SinceNoon(time) < SinceNoon(dusk)))
            {
                dusk = time;
            }
        }

        return dusk;
    }

    private static float SinceNoon(RaidTimeOfDay time) => Mathf.Repeat(time.hour - 12f, 24f);

    /// <summary>Weighted pick by chance from a seed; -1 when nothing can be picked. Same seed, same pick.</summary>
    public static int Pick(IReadOnlyList<RaidTimeOfDay> times, int seed)
    {
        if (times == null)
        {
            return -1;
        }

        float total = 0f;
        foreach (RaidTimeOfDay time in times)
        {
            total += time != null ? Mathf.Max(0f, time.chance) : 0f;
        }

        if (total <= 0f)
        {
            return -1;
        }

        float roll = (float)new System.Random(seed).NextDouble() * total;
        for (int i = 0; i < times.Count; i++)
        {
            float chance = times[i] != null ? Mathf.Max(0f, times[i].chance) : 0f;
            if (chance <= 0f)
            {
                continue;
            }

            if (roll < chance)
            {
                return i;
            }

            roll -= chance;
        }

        for (int i = times.Count - 1; i >= 0; i--)
        {
            if (times[i] != null && times[i].chance > 0f)
            {
                return i;
            }
        }

        return -1;
    }
}
