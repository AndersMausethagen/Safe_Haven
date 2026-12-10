using System;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Setting down a field kit (Item Definition › Places In Raid: a Forward Camp, a Waystone Shard's way home): where it may go and making
/// it. Only out in a raid, where it is worth carrying. A kit that opens a way home (its prefab is an ExtractionPoint) is refused in every
/// encounter raid, whose way home a boss keeps shut ("all in"), as the Hearth-Tree oath already is (RaidOathPowers); the kit is kept. A
/// camp is still welcome there (the user, 2026-12-10, answer 24). In co-op a kit set down here is made in every friend's game in the same
/// place too (<see cref="SetHere"/>, CoopKits).
/// </summary>
public static class FieldKits
{
    /// <summary>
    /// This game's player set a kit down (not a friend's, made here by CoopKits): the kit, where and facing. CoopKits sends it to friends.
    /// </summary>
    public static event Action<ItemDefinition, Vector3, Quaternion> SetHere;

    /// <summary>True when <paramref name="kit"/> sets down a way home (the Waystone Shard): its prefab is an extraction point.</summary>
    public static bool OpensAWayHome(ItemDefinition kit) =>
        kit != null && kit.PlacesInRaid != null && kit.PlacesInRaid.GetComponentInChildren<ExtractionPoint>(true) != null;

    /// <summary>
    /// Why <paramref name="kit"/> can't be set down, or null when it can: at home (outside a raid) never, and a way home never in an
    /// encounter raid. Pure, for tests.
    /// </summary>
    public static string Refusal(ItemDefinition kit, bool inRaid, bool encounter)
    {
        string name = kit != null ? kit.DisplayName : "That";
        if (!inRaid)
        {
            return $"{name} is for the woods. You won't need it at home.";
        }

        if (encounter && OpensAWayHome(kit))
        {
            return $"The mist here won't open for the {name}. Not on a boss's ground.";
        }

        return null;
    }

    /// <summary><see cref="Refusal"/> in the raid running now (RaidDirector.Current), or at home when none is.</summary>
    public static string RefusalHere(ItemDefinition kit)
    {
        RaidDirector raid = RaidDirector.Current;
        return Refusal(kit, raid != null, raid != null && raid.Session != null && raid.Session.Definition.IsEncounter);
    }

    /// <summary>True while a kit set down <paramref name="age"/> seconds ago still stands: a camp burns out, anything else lasts the raid.</summary>
    public static bool StillStands(ItemDefinition kit, float age)
    {
        if (kit == null || kit.PlacesInRaid == null)
        {
            return false;
        }

        FieldCamp camp = kit.PlacesInRaid.GetComponentInChildren<FieldCamp>(true);
        return camp == null || age < camp.Seconds;
    }

    /// <summary>Sets <paramref name="kit"/> down for this game's player (after <see cref="RefusalHere"/>), and tells co-op.</summary>
    public static GameObject Set(ItemDefinition kit, Vector3 at, Quaternion facing)
    {
        GameObject made = Make(kit, at, facing, 0f);
        if (made != null)
        {
            SetHere?.Invoke(kit, at, facing);
        }

        return made;
    }

    /// <summary>
    /// Makes what <paramref name="kit"/> sets down in this game, <paramref name="age"/> seconds after it was set down (a friend's, reaching a
    /// game that arrived later): a camp has burnt that long. Null when there is nothing to make or it no longer stands.
    /// </summary>
    public static GameObject Make(ItemDefinition kit, Vector3 at, Quaternion facing, float age)
    {
        if (!StillStands(kit, age))
        {
            return null;
        }

        GameObject made = Object.Instantiate(kit.PlacesInRaid, at, facing);
        FieldCamp camp = made.GetComponentInChildren<FieldCamp>(true);
        if (camp != null && age > 0f)
        {
            camp.BurntFor(age);
        }

        return made;
    }
}
