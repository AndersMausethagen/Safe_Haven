using UnityEngine;

/// <summary>
/// Marks a land's skirt: the low terrain of forest past a forest wall's stretch of the world's edge, there for the horizon only
/// (LandTileWall, Docs/HavenWorldMapPlan_2026-12-11.md §6). It has no collider and lies out of the NavMesh, and the World Builder
/// never shapes, paints or reads it as the world's ground. Only data: nothing runs in the game.
/// </summary>
[RequireComponent(typeof(Terrain))]
[DisallowMultipleComponent]
public sealed class TerrainSkirt : MonoBehaviour
{
    /// <summary>Whether a terrain is a land's skirt (not the world's own ground).</summary>
    public static bool Is(Terrain terrain) => terrain != null && terrain.TryGetComponent(out TerrainSkirt _);
}
