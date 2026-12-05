using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A wild herd round the Haven (Docs/TamingResearch_2026-12-05.md §4): a few horses that came together, one of them its lead stallion,
/// better and warier. They graze near each other and bolt together: when one is frightened or roped, every other still wild within
/// HorseSettings › Herd Spook Reach runs too, so the player chooses which one to stalk, and gets one try at the herd. Not saved, as wild
/// horses aren't.
/// </summary>
public sealed class HorseBand
{
    private readonly List<Horse> horses = new List<Horse>();

    public IReadOnlyList<Horse> Horses => horses;

    public void Add(Horse horse)
    {
        if (horse != null && !horses.Contains(horse))
        {
            horses.Add(horse);
            horse.Band = this;
        }
    }

    /// <summary>One of the herd took fright at <paramref name="from"/> (or was roped): every other one still wild and near runs from it too.</summary>
    public void Spook(Horse frightened, Vector3 from)
    {
        float reach = HorseSettings.Current.HerdSpookReach;
        foreach (Horse mate in horses)
        {
            if (mate == null || mate == frightened || !mate.IsAlive || !mate.IsWild || mate.Motion == null
                || (mate.transform.position - frightened.transform.position).sqrMagnitude > reach * reach)
            {
                continue;
            }

            mate.Motion.Flee(from, mate.Definition.FleeSeconds * mate.Temperament.panic);
        }
    }

    /// <summary>A number made <paramref name="better"/> higher, kept within the top of its kind's range stretched a tenth (as a bred horse's is).</summary>
    public static float Better(float value, Vector2 range, float better) =>
        Mathf.Min(value * (1f + better), Mathf.Max(range.x, range.y) * 1.1f);
}
