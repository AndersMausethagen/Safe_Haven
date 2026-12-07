using UnityEngine;

/// <summary>
/// A lake, mere or pond drawn as a closed outline (World Tools research: Unreal's Water Body Lake): the ground inside
/// dug to a basin (sloping from the shore to its depth), a low shore just above the water outside blending back to the
/// ground, low spots on the bank raised so the water cannot spill, a sheet of still water at its level reaching a little
/// under the bank (the terrain draws the waterline), its bed and bank painted, grass and trees kept off it, and stones and
/// plants along the shore. The level is the lowest ground on the outline (a little below it) unless set.
/// </summary>
public sealed class LakeFeature : WorldFeature
{
    [Tooltip("Metres from the water's level to its deepest bed.")]
    [SerializeField, Min(0.3f)] private float depth = 2.5f;
    [Tooltip("Metres from the shore inwards over which the bed slopes down to its full depth.")]
    [SerializeField, Min(0.5f)] private float shoreSlope = 6f;
    [Tooltip("Metres out from the shore over which the bank blends back into the ground (raised where it was too low): " +
             "on steep ground a wider bank keeps it from a sharp cut (it never comes out steeper than it must to fit).")]
    [SerializeField, Min(2f)] private float bankWidth = 8f;
    [Tooltip("Set the water's level by hand (World Y) instead of from the lowest ground on the outline.")]
    [SerializeField] private bool fixedLevel;
    [Tooltip("The water's level (World Y) when Fixed Level is on.")]
    [SerializeField] private float level;
    [Tooltip("How far below the lowest ground on the outline the water stands, when the level is worked out.")]
    [SerializeField, Min(0f)] private float belowShore = 0.25f;
    [Tooltip("The water's material (the look's Water Still).")]
    [SerializeField] private Material water;
    [Tooltip("Ground layer for the lake's bed (empty: none).")]
    [SerializeField] private TerrainLayer bedLayer;
    [Tooltip("Ground layer for the shore (empty: none).")]
    [SerializeField] private TerrainLayer bankLayer;
    [Tooltip("Stones and plants along the shore.")]
    [SerializeField] private ScatterPalette shore;
    [SerializeField, Min(0f)] private float shorePer10m = 3f;
    [Tooltip("People and animals may drink from it.")]
    [SerializeField] private bool drinkable = true;

    public float Depth => depth;
    public float ShoreSlope => shoreSlope;
    public float BankWidth => bankWidth;
    public bool FixedLevel => fixedLevel;
    public float Level => level;
    public float BelowShore => belowShore;
    public Material Water => water;
    public TerrainLayer BedLayer => bedLayer;
    public TerrainLayer BankLayer => bankLayer;
    public ScatterPalette Shore => shore;
    public float ShorePer10m => shorePer10m;
    public bool Drinkable => drinkable;

    public override float Reach => bankWidth + 1f;
    public override bool IsArea => true;

    /// <summary>After stamps, cliffs and set pieces, before paths and rivers: its level comes from the ground before a
    /// river carves its mouth (else every rebuild lowered it by the river's depth), and a river then cuts through its bank
    /// to the water (else the bank dammed it).</summary>
    protected override int DefaultOrder => 15;

    public void Configure(Material waterMaterial, TerrainLayer bed, TerrainLayer bank, ScatterPalette shoreStones)
    {
        water = waterMaterial;
        bedLayer = bed;
        bankLayer = bank;
        shore = shoreStones;
    }
}
