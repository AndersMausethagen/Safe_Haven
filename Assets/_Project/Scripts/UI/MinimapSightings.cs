using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Creatures an animal of the player's has spotted (Docs/TamingResearch_2026-12-05.md): a sentinel horse's snort, a raven's circling;
/// and caches a raven's keen eye found. Each shows on the minimap until its time runs out (MinimapHud reads <see cref="Shows"/> and
/// <see cref="Caches"/>). Scene objects only: gone with their scene.
/// <para>It also keeps who has been warned of (<see cref="FirstToWarn(object, MonsterAI, float)"/>): one warning per creature, whichever
/// animal notices it first (the user's answer 20, 2026-12-10; Docs/GameplaySystemsAnalysis_2026-12-10.md companions-6).</para>
/// </summary>
public static class MinimapSightings
{
    // Past this many warnings kept, the gone and the dead are let go (a long game at home meets many creatures).
    private const int MostWarnedBeforeForgetting = 32;

    private static readonly Dictionary<MonsterAI, float> until = new Dictionary<MonsterAI, float>();
    private static readonly List<MonsterAI> stale = new List<MonsterAI>();
    private static readonly List<LootCache> caches = new List<LootCache>();
    // Who was warned of and when: keyed by the creature alone while warnings are shared (BeastSettings › One Warning Per Creature),
    // else by the animal and the creature.
    private static readonly Dictionary<(object by, MonsterAI creature), float> warned = new Dictionary<(object by, MonsterAI creature), float>();
    private static readonly List<(object by, MonsterAI creature)> unwarned = new List<(object by, MonsterAI creature)>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        until.Clear();
        stale.Clear();
        caches.Clear();
        warned.Clear();
        unwarned.Clear();
    }

    /// <summary>
    /// True when <paramref name="by"/> (one of the player's animals: the hound, a horse, the raven) should warn of <paramref name="creature"/>
    /// now, and notes that it has. The first to notice a creature speaks, and no animal warns of it again (BeastSettings › One Warning Per
    /// Creature; off, each animal warns of it once on its own, as before 2026-12-10). <paramref name="forgetAfter"/> seconds after the last
    /// warning it may be warned of again (the raven's "behind you"); by default never while it lives. Ask it last, once the animal would
    /// speak: asking marks the creature warned of.
    /// </summary>
    public static bool FirstToWarn(object by, MonsterAI creature, float forgetAfter = float.PositiveInfinity) =>
        FirstToWarn(by, creature, forgetAfter, Time.time, BeastSettings.Current.OneWarningPerCreature);

    /// <summary>The rule of <see cref="FirstToWarn(object, MonsterAI, float)"/>, with the time and the setting given (tests).</summary>
    public static bool FirstToWarn(object by, MonsterAI creature, float forgetAfter, float now, bool oneWarningPerCreature)
    {
        if (creature == null)
        {
            return false;
        }

        if (warned.Count > MostWarnedBeforeForgetting)
        {
            ForgetWarned();
        }

        (object by, MonsterAI creature) key = (oneWarningPerCreature ? null : by, creature);
        if (warned.TryGetValue(key, out float at) && now - at <= forgetAfter)
        {
            return false;
        }

        warned[key] = now;
        return true;
    }

    /// <summary>Forgets every warning given (tests).</summary>
    public static void ForgetWarnings() => warned.Clear();

    // The dead and the gone, and the warnings of an animal that is gone, are let go.
    private static void ForgetWarned()
    {
        unwarned.Clear();
        foreach ((object by, MonsterAI creature) key in warned.Keys)
        {
            if (key.creature == null || key.creature.CurrentState == MonsterAI.State.Dead || (key.by is Object animal && animal == null))
            {
                unwarned.Add(key);
            }
        }

        foreach ((object by, MonsterAI creature) gone in unwarned)
        {
            warned.Remove(gone);
        }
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
