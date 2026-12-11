using UnityEngine;

/// <summary>
/// A path over a valley, drawn as a line from one bank to the other (World Tools › Overpass; Docs/TerrainOverpasses_2026-12-11.md,
/// option 1). The World Builder makes a small terrain tile at deck height over the line (<see cref="OverpassDeck"/>): the same
/// terrain shader and layers as the ground round it, its own collider, holes cut to everything but the path, so walkers cross on
/// it and pass under it. Under the deck a rock underside gives it thickness, and rocks along both edges hide the stepped edge of
/// the holes. The deck meets the ground at both ends of the line and rises a little in the middle. The valley's own ground is
/// never changed, except for trees that would stand through the deck.
/// </summary>
public sealed class OverpassFeature : WorldFeature
{
    [Tooltip("Width of the walkable path on the deck, in metres.")]
    [SerializeField, Min(1f)] private float width = 3f;
    [Tooltip("Metres of solid deck beside the path on each side, falling away a little to the edge.")]
    [SerializeField, Min(0f)] private float shoulder = 1f;
    [Tooltip("How far the deck rises above the straight line between its two ends, at the middle (an arch), in metres.")]
    [SerializeField, Min(0f)] private float rise = 0.5f;
    [Tooltip("How thick the rock under the deck is at the middle, in metres (thinner towards the banks).")]
    [SerializeField, Min(0.5f)] private float thickness = 2.5f;
    [Tooltip("The ground layer of the path on the deck (empty: the ground layer at the start of the line).")]
    [SerializeField] private TerrainLayer pathGround;
    [Tooltip("The ground layer beside the path (empty: the ground layer at the start of the line).")]
    [SerializeField] private TerrainLayer edgeGround;
    [Tooltip("Rock pieces along both sides of the underside.")]
    [SerializeField] private CliffKit undersideRocks;
    [Tooltip("Rocks and plants along both edges of the deck, over the stepped edge of the holes.")]
    [SerializeField] private ScatterPalette edgeCover;
    [SerializeField, Min(0f)] private float edgeCoverPer10m = 6f;
    [Tooltip("The deck tile's own terrain data (made by the World Builder beside the ground's).")]
    [SerializeField, HideInInspector] private TerrainData deck;

    public float Width => width;
    public float Shoulder => shoulder;
    public float Rise => rise;
    public float Thickness => thickness;
    public TerrainLayer PathGround => pathGround;
    public TerrainLayer EdgeGround => edgeGround;
    public CliffKit UndersideRocks => undersideRocks;
    public ScatterPalette EdgeCover => edgeCover;
    public float EdgeCoverPer10m => edgeCoverPer10m;

    /// <summary>The deck tile's terrain data, kept from build to build (the World Builder makes it the first time).</summary>
    public TerrainData Deck
    {
        get => deck;
        set => deck = value;
    }

    public override float Reach => width * 0.5f + shoulder + 2f;

    /// <summary>The deck is its own tile: the valley's heights are never changed.</summary>
    public override bool AffectsHeights => false;

    /// <summary>After everything that shapes or plants the valley, so the deck is laid over the finished ground.</summary>
    protected override int DefaultOrder => 45;

    public void Configure(TerrainLayer path, TerrainLayer edge, CliffKit rocks, ScatterPalette cover)
    {
        pathGround = path;
        edgeGround = edge;
        undersideRocks = rocks;
        edgeCover = cover;
    }
}
