using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The player's own marks on the map (UI gap F5, the UI review of 2026-12-07; Valheim's and WoW's map pins): a picture put down where
/// something is worth coming back to, drawn on the world map and on the minimap's rim. At home they are the journal's
/// (JournalRecord.Pins, saved); on a raid the raid's own, kept until it ends: a raid's ground is new each time. In a friend's Haven or
/// the prologue's camp there are none (the journal's are the player's own Haven's ground). Light: six pictures, right-click to put one down or lift it.
/// </summary>
public static class MapPins
{
    /// <summary>The pictures a pin can have (kit icons).</summary>
    public static readonly string[] Icons = { "Flag", "Star", "Skull", "Pickaxe", "Wheat", "Eye" };

    private static readonly List<MapPin> raidPins = new List<MapPin>();
    private static RaidDirector raidOf;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        raidPins.Clear();
        raidOf = null;
    }

    /// <summary>The pins where the player is: the raid's on a raid, the journal's at home, none elsewhere.</summary>
    public static IReadOnlyList<MapPin> Here
    {
        get
        {
            RaidDirector raid = RaidDirector.Current;
            if (raid != null)
            {
                ForgetEarlierRaid(raid);
                return raidPins;
            }

            return Place.InOwnHaven && GameSession.Progress != null ? GameSession.Progress.Journal.Pins : (IReadOnlyList<MapPin>)System.Array.Empty<MapPin>();
        }
    }

    /// <summary>Puts a pin down at <paramref name="world"/>; false with why not.</summary>
    public static bool Add(Vector3 world, string icon, out string problem)
    {
        problem = null;
        var pin = new MapPin(world.x, world.z, string.IsNullOrEmpty(icon) ? Icons[0] : icon);
        RaidDirector raid = RaidDirector.Current;
        if (raid != null)
        {
            ForgetEarlierRaid(raid);
            if (raidPins.Count >= JournalRecord.MostPins)
            {
                problem = $"{JournalRecord.MostPins} pins already: lift one first.";
                return false;
            }

            raidPins.Add(pin);
            return true;
        }

        if (!Place.InOwnHaven || GameSession.Progress == null)
        {
            problem = "Pins go on your own Haven's map, and on a raid's.";
            return false;
        }

        if (!GameSession.Progress.Journal.AddPin(pin))
        {
            problem = $"{JournalRecord.MostPins} pins already: lift one first.";
            return false;
        }

        return true;
    }

    /// <summary>Writes a note on the pin at <paramref name="index"/> of <see cref="Here"/> (MapPin.MostNote letters at most).</summary>
    public static void SetNote(int index, string note)
    {
        if (RaidDirector.Current != null)
        {
            if (index >= 0 && index < raidPins.Count)
            {
                raidPins[index] = raidPins[index].WithNote(note);
            }
        }
        else if (Place.InOwnHaven && GameSession.Progress != null)
        {
            GameSession.Progress.Journal.SetPinNote(index, note);
        }
    }

    /// <summary>Lifts the pin at <paramref name="index"/> of <see cref="Here"/>.</summary>
    public static void RemoveAt(int index)
    {
        if (RaidDirector.Current != null)
        {
            if (index >= 0 && index < raidPins.Count)
            {
                raidPins.RemoveAt(index);
            }
        }
        else if (Place.InOwnHaven && GameSession.Progress != null)
        {
            GameSession.Progress.Journal.RemovePinAt(index);
        }
    }

    // A raid's pins belong to that raid: the next one starts with none.
    private static void ForgetEarlierRaid(RaidDirector raid)
    {
        if (raidOf != raid)
        {
            raidOf = raid;
            raidPins.Clear();
        }
    }
}
