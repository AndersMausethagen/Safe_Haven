using UnityEngine;

/// <summary>
/// Marks the small terrain tile an <see cref="OverpassFeature"/> builds over a valley: a deck at path height with holes cut to
/// everything but the path (Docs/TerrainOverpasses_2026-12-11.md). The World Builder never shapes, paints or reads it as the
/// world's ground (the valley under it is that); the game's ground lookups (<see cref="Terrains.SurfaceBelow"/>) do see it,
/// so walkers, prints and marks find the deck on it and the valley under it. Only data: nothing runs in the game.
/// </summary>
[RequireComponent(typeof(Terrain))]
[DisallowMultipleComponent]
public sealed class OverpassDeck : MonoBehaviour
{
    /// <summary>Whether a terrain is an overpass deck (not the world's own ground).</summary>
    public static bool Is(Terrain terrain) => terrain != null && terrain.TryGetComponent(out OverpassDeck _);
}
