using UnityEngine;

/// <summary>
/// Grazing in the Paddock (Docs/TamingResearch_2026-12-05.md §4): a tamed horse of the player's standing in a yard whose role is
/// HorseSettings › Paddock at the people's morning feeds itself on the grass. It counts as cared for that day (its bond doesn't wear) and
/// grows Paddock Bond Per Day fonder: no barley, nobody's work. A horse in a stall is the Stablehand's (Stablehands). Run by PeopleDay.
/// </summary>
public static class HorsePaddock
{
    /// <summary>True when <paramref name="point"/> is inside a gated yard whose role is the paddock's.</summary>
    public static bool IsIn(Vector3 point, HorseSettings settings)
    {
        if (settings.Paddock == null)
        {
            return false;
        }

        Yards.Yard yard = Yards.At(point);
        return yard != null && yard.Role == settings.Paddock;
    }

    /// <summary>Each horse grazing in a paddock this morning is fed by it. Returns how many were.</summary>
    public static int Morning()
    {
        HorseSettings settings = HorseSettings.Current;
        int grazed = 0;
        foreach (Horse horse in Horse.All)
        {
            if (horse != null && horse.IsAlive && horse.IsTamed && horse.IsMine && !horse.IsStabled && IsIn(horse.transform.position, settings))
            {
                horse.Tended(settings.PaddockBondPerDay);
                grazed++;
            }
        }

        return grazed;
    }
}
