using UnityEngine;

/// <summary>
/// An island in a lake (World Tools research: Unreal's Water Body Island), drawn as a closed outline inside one: the
/// ground inside rises from a shore just above the water to its height, outside it slopes gently down under the water to
/// the lake's bed. Its level is the lake's it stands in (this build's). The lake leaves its grass, trees and paint alone,
/// so forests and plants grow on it as on the shore.
/// </summary>
public sealed class IslandFeature : WorldFeature
{
    [Tooltip("Metres its top stands above the water.")]
    [SerializeField, Min(0.5f)] private float height = 2f;
    [Tooltip("Metres from its shore inwards over which it rises to its top.")]
    [SerializeField, Min(1f)] private float slope = 5f;
    [Tooltip("Ground layer for its shore (empty: none).")]
    [SerializeField] private TerrainLayer shoreLayer;
    [Tooltip("Stones and plants along its shore.")]
    [SerializeField] private ScatterPalette shore;
    [SerializeField, Min(0f)] private float shorePer10m = 3f;

    public float Height => height;
    public float Slope => slope;
    public TerrainLayer ShoreLayer => shoreLayer;
    public ScatterPalette Shore => shore;
    public float ShorePer10m => shorePer10m;

    /// <summary>Its slope, and the skirt under the water (to 6 m below it at 0.35 a metre: IslandBuilder).</summary>
    public override float Reach => slope + (0.25f + 6f) / 0.35f;
    public override bool IsArea => true;

    /// <summary>Right after lakes (15), whose level it reads and whose basin it rises from.</summary>
    protected override int DefaultOrder => 16;

    public void Configure(TerrainLayer shoreGround, ScatterPalette shoreStones)
    {
        shoreLayer = shoreGround;
        shore = shoreStones;
    }
}
