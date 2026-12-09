using UnityEngine;

/// <summary>A prop surface's name (Original, Grey Stone, Realistic, Marsh...: a generated rock's other materials), shown in
/// the Inspector as a list of the surfaces there are rather than typed by hand. Empty means as made.</summary>
public sealed class SurfaceNameAttribute : PropertyAttribute
{
    /// <summary>Also offers From biome: the stone of the Biome Area each rock stands in.</summary>
    public readonly bool FromBiome;

    public SurfaceNameAttribute(bool fromBiome = false) => FromBiome = fromBiome;
}
