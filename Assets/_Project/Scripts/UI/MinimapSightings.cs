using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Creatures an animal of the player's has spotted (Docs/TamingResearch_2026-12-05.md): a sentinel horse's snort, a raven's circling;
/// and caches a raven's keen eye found. Each shows on the minimap until its time runs out (MinimapHud reads <see cref="Shows"/> and
/// <see cref="Caches"/>). Scene objects only: gone with their scene.
/// </summary>
public static class MinimapSightings
{
    private static readonly Dictionary<MonsterAI, float> until = new Dictionary<MonsterAI, float>();
    private static readonly List<MonsterAI> stale = new List<MonsterAI>();
    private static readonly List<LootCache> caches = new List<LootCache>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        until.Clear();
        stale.Clear();
        caches.Clear();
    }

    /// <summary>Caches a raven found, gold on the minimap until opened (MinimapHud). Gone ones are skipped by the reader.</summary>
    public static IReadOnlyList<LootCache> Caches => caches;

    /// <summary>A cache found: it shows until it is emptied, or its scene goes.</summary>
    public static void ShowCache(LootCache cache)
    {
        caches.RemoveAll(found => found == null);
        if (cache != null && !caches.Contains(cache))
        {
            caches.Add(cache);
        }
    }

    /// <summary>Shows <paramref name="creature"/> on the minimap for <paramref name="seconds"/> (longer if it already shows longer).</summary>
    public static void Show(MonsterAI creature, float seconds)
    {
        if (creature == null)
        {
            return;
        }

        Forget();
        float end = Time.time + seconds;
        if (!until.TryGetValue(creature, out float now) || now < end)
        {
            until[creature] = end;
        }
    }

    /// <summary>True while a sighting shows <paramref name="creature"/>.</summary>
    public static bool Shows(MonsterAI creature) => creature != null && until.TryGetValue(creature, out float end) && Time.time < end;

    // Sightings run out and their creatures die or unload: drop them, so the table doesn't grow over a long game.
    private static void Forget()
    {
        stale.Clear();
        foreach (KeyValuePair<MonsterAI, float> sighting in until)
        {
            if (sighting.Key == null || Time.time >= sighting.Value)
            {
                stale.Add(sighting.Key);
            }
        }

        foreach (MonsterAI gone in stale)
        {
            until.Remove(gone);
        }
    }
}
