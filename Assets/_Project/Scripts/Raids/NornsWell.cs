using System.Collections.Generic;

/// <summary>
/// The Norns' Well's oath (Docs/HavenOaths_2026-12-08.md), with the Well standing: before each raid it shows Fates Shown fates (OathSettings
/// › Fates, raid modifiers with two sides), drawn anew at each homecoming, and the player may take one of them, or none, on the
/// preparation window beside the Omens. A fate travels as an Omen does (RaidPlan.ToggleOmen, RaidLauncher, a co-op invite by id): free,
/// and at most one. Drawn from the character's homecomings, so the same homecoming always shows the same three.
/// </summary>
public static class NornsWell
{
    /// <summary>True when <paramref name="modifier"/> is one of the Well's fates.</summary>
    public static bool IsFate(RaidModifierDefinition modifier)
    {
        if (modifier == null)
        {
            return false;
        }

        foreach (RaidModifierDefinition fate in OathSettings.Current.Fates)
        {
            if (fate == modifier)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><paramref name="shown"/> of <paramref name="fates"/>, drawn by <paramref name="seed"/> without repeats. Pure, for tests.</summary>
    public static List<RaidModifierDefinition> Draw(IReadOnlyList<RaidModifierDefinition> fates, int shown, int seed)
    {
        var pool = new List<RaidModifierDefinition>();
        foreach (RaidModifierDefinition fate in fates)
        {
            if (fate != null)
            {
                pool.Add(fate);
            }
        }

        var random = new System.Random(seed * 7919 + 17);
        var drawn = new List<RaidModifierDefinition>();
        while (drawn.Count < shown && pool.Count > 0)
        {
            int at = random.Next(pool.Count);
            drawn.Add(pool[at]);
            pool.RemoveAt(at);
        }

        return drawn;
    }

    /// <summary>The fates the Well shows now (none without the Well standing in the player's own Haven).</summary>
    public static List<RaidModifierDefinition> Offered()
    {
        if (HavenOaths.OwnTier(OathSettings.NornsWell) <= 0)
        {
            return new List<RaidModifierDefinition>();
        }

        OathSettings settings = OathSettings.Current;
        return Draw(settings.Fates, settings.FatesShown, GameSession.Progress.LostOnes.Homecomings);
    }

    /// <summary>True when <paramref name="modifier"/> is a fate the Well shows now.</summary>
    public static bool IsOffered(RaidModifierDefinition modifier) => IsFate(modifier) && Offered().Contains(modifier);
}
