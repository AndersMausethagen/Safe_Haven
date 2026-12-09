using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A cliff, crag or rock wall along a spline (GameObject › Safe Haven › World › Cliff). Draw the line where the face
/// should stand: the World Builder raises the ground on the high side (or cuts it away on the low side) into a steep
/// face, stands rock-face pieces from a <see cref="CliffKit"/> along it, overlapping like a real crag, drops rubble at
/// its foot and paints rock under it. A closed spline makes an outcrop (high inside) or a pit (high outside).
/// </summary>
public sealed class CliffFeature : WorldFeature
{
    public enum HighSide
    {
        [Tooltip("Left of the line, looking from the first knot to the next. Closed splines: inside.")]
        Left = 0,
        [Tooltip("Right of the line, looking from the first knot to the next. Closed splines: outside.")]
        Right = 1,
    }

    public enum Shaping
    {
        [Tooltip("Lift the high side up by the height (a ledge, plateau or outcrop).")]
        Raise = 0,
        [Tooltip("Cut the low side down by the height (a ravine or quarry wall).")]
        Cut = 1,
        [Tooltip("Leave the terrain alone: only stand rocks along the line.")]
        RocksOnly = 2,
    }

    [Header("Shape")]
    [Tooltip("Height of the face (metres). Drag the height handles at each knot to vary it.")]
    [SerializeField, Min(0.5f)] private float height = 6f;
    [SerializeField] private HighSide highSide = HighSide.Left;
    [SerializeField] private Shaping shaping = Shaping.Raise;
    [Tooltip("How far the raised or cut ground reaches from the face before blending back (metres).")]
    [SerializeField, Min(1f)] private float plateau = 10f;
    [Tooltip("Steepest the raised ground falls away behind the top (degrees), so a cliff drawn on flat ground stands as a " +
             "ledge with a slope behind it, not a thin wall. 0: it falls back within half the plateau, however tall (cliffs " +
             "made before 12-09 keep that).")]
    [SerializeField, Range(0f, 60f)] private float backSlope;
    [Tooltip("Horizontal depth of the face: smaller is steeper (metres).")]
    [SerializeField, Min(0.3f)] private float faceDepth = 1.5f;
    [Tooltip("How ragged the edge is along its length (0 = straight, 1 = broken).")]
    [SerializeField, Range(0f, 1f)] private float raggedness = 0.5f;
    [Tooltip("Ledges across the face, like layered rock. 0: one smooth face.")]
    [SerializeField, Range(0, 6)] private int ledges;
    [Tooltip("How flat the ledges are: 0 barely shows them, 1 makes clear steps.")]
    [SerializeField, Range(0f, 1f)] private float ledgeStrength = 0.5f;
    [Tooltip("Bumps and hollows in the face itself, so it isn't a smooth ramp under the rocks.")]
    [SerializeField, Range(0f, 1f)] private float faceNoise;
    [Tooltip("Share of crag pieces with a block leaning out over the rim above them (overhangs).")]
    [SerializeField, Range(0f, 1f)] private float overhangs;
    [Tooltip("Per knot: height multiplier (the handles above each knot).")]
    [SerializeField] private KnotValues heightAtKnots = new KnotValues();

    [Header("Rocks")]
    [Tooltip("Rock-face pieces to stand along the face. Empty: the terrain alone (rock paint and the terrain's cliff shading).")]
    [SerializeField] private CliffKit kit;
    [Tooltip("How much neighbouring pieces overlap (0 = edge to edge, 0.6 = heavily).")]
    [SerializeField, Range(0f, 0.8f)] private float overlap = 0.45f;
    [Tooltip("Random size variation of the pieces (their tops always sit on the rim; taller ones go deeper into the ground).")]
    [SerializeField] private Vector2 sizeVariation = new Vector2(0.95f, 1.15f);
    [Tooltip("Where the pieces' finished side stands: 0 at the foot of the face, 1 at its top edge. Their backs reach " +
             "into the high ground, out of sight.")]
    [SerializeField, Range(0f, 1f)] private float inset = 0.1f;
    [Tooltip("Boulders and rubble at the foot of the face. Empty: none.")]
    [SerializeField] private ScatterPalette rubble;
    [Tooltip("Rubble per 10 metres of cliff.")]
    [SerializeField, Min(0f)] private float rubblePer10m = 2f;

    [Header("Ground")]
    [Tooltip("Terrain layer painted on and around the face.")]
    [SerializeField] private TerrainLayer rockLayer;
    [SerializeField] private bool clearGrass = true;
    [SerializeField] private bool removeTrees = true;

    public float Height => height;
    public HighSide High => highSide;
    public Shaping Shape => shaping;
    public float Plateau => plateau;
    public float FaceDepth => faceDepth;
    public float Raggedness => raggedness;
    public int Ledges => ledges;
    public float LedgeStrength => ledgeStrength;
    public float FaceNoise => faceNoise;
    public float BackSlope => backSlope;
    public float Overhangs => overhangs;
    public KnotValues HeightAtKnots => heightAtKnots;
    public CliffKit Kit => kit;
    public float Overlap => overlap;
    public Vector2 SizeVariation => sizeVariation;
    public float Inset => inset;
    public ScatterPalette Rubble => rubble;
    public float RubblePer10m => rubblePer10m;
    public TerrainLayer RockLayer => rockLayer;
    public bool ClearGrass => clearGrass;
    public bool RemoveTrees => removeTrees;

    public override float Reach => BackReach(height * TallestKnot()) + faceDepth + 4f;

    /// <summary>How far behind the face the raised ground reaches for a face this tall (metres): the flat top, half the
    /// plateau, then the fall back to the ground, no steeper than the back slope.</summary>
    public float BackReach(float faceHeight) => plateau * 0.5f + BackFall(plateau, faceHeight, shaping == Shaping.Raise ? backSlope : 0f);

    /// <summary>The fall behind a raised top: half the plateau, or longer for a tall face with a back slope (smoothstep's
    /// steepest part is 1.5 times its mean, hence the 1.5).</summary>
    public static float BackFall(float plateau, float faceHeight, float backSlope) =>
        backSlope > 0f ? Mathf.Max(plateau * 0.5f, 1.5f * faceHeight / Mathf.Tan(backSlope * Mathf.Deg2Rad)) : plateau * 0.5f;

    private float TallestKnot()
    {
        float most = 1f;
        for (int i = 0; i < heightAtKnots.Count; i++) most = Mathf.Max(most, heightAtKnots[i]);
        return most;
    }

    // New cliffs stand on flat ground as a ledge with a slope behind (the user, 12-09: "it generates a thin, really high
    // wall"); their faces less sheer, with ledges and bumps, so the bare rock face reads as rock. Not in Reset: the World
    // Builder's fingerprint leaves out values equal to a fresh component's, so new defaults there would make every cliff
    // already built count as changed and build again.
    public void UseNewCliffShape()
    {
        backSlope = 30f;
        plateau = 16f;
        faceDepth = 2.5f;
        ledges = 2;
        faceNoise = 0.3f;
    }

    public override IEnumerable<KnotValues> PerKnot
    {
        get { yield return heightAtKnots; }
    }

    protected override int DefaultOrder => 0;

    public void Configure(CliffKit pieces, ScatterPalette footRubble, TerrainLayer rock)
    {
        kit = pieces;
        rubble = footRubble;
        rockLayer = rock;
    }
}
