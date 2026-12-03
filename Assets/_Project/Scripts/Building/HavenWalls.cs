using UnityEngine;

/// <summary>
/// The Haven's own wall pieces and gates (a building placed in lines, or a gate), as a fight at the walls sees them: the defenders' blows,
/// arrows and aim reach over them (HitDetector, ArrowProjectile, CompanionWeapon), and a breach's throwers lob over them where a straight
/// shot would strike them (MonsterAttacks). One rule, so a blow and an arrow and a guard's aim never disagree about what a wall is.
/// </summary>
public static class HavenWalls
{
    // Roomy: the hits come back in no order, and in a busy Haven a small buffer could leave the wall out.
    private static readonly RaycastHit[] Between = new RaycastHit[64];

    /// <summary>True when <paramref name="building"/> is a wall piece or gate. Not a path, though paths are laid in lines too (found 2026-12-03
    /// in a mid-game save: a band's breach point could be a stone path, and guards were sent to mend one).</summary>
    public static bool IsWall(BuildingObject building) =>
        building != null && building.Definition != null && IsWall(building.Definition);

    /// <summary>The same, of a kind of building.</summary>
    public static bool IsWall(BuildingDefinition kind) => kind != null && (kind.PlaceInLines || kind.IsGate) && !kind.IsPath;

    /// <summary>True when <paramref name="part"/> belongs to a wall piece or gate.</summary>
    public static bool IsWall(Collider part) => part != null && IsWall(part.GetComponentInParent<BuildingObject>());

    /// <summary>True when a wall piece or gate stands on the straight line from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static bool StandsBetween(Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        float length = way.magnitude;
        if (length < 0.05f)
        {
            return false;
        }

        int count = Physics.RaycastNonAlloc(from, way / length, Between, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (IsWall(Between[i].collider))
            {
                return true;
            }
        }

        return false;
    }
}
