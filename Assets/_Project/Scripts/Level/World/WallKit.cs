using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The pieces a <see cref="WallFeature"/> lays along its line (Create › Safe Haven › World › Wall Kit): sections laid end to
/// end, posts at the knots, gates where a knot asks for one. Each piece's run (which way it is long, where it starts and
/// ends, its bottom) is measured from its meshes when it is laid, so pivots in the middle or at one end and pieces long
/// along x or z all fit; Turn corrects a piece whose length measures the wrong way.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/World/Wall Kit", fileName = "Wall Kit")]
public sealed class WallKit : ScriptableObject
{
    [Serializable]
    public sealed class Piece
    {
        public GameObject prefab;
        [Min(0f)] public float weight = 1f;
        [Tooltip("Degrees about up added after the piece is turned to run along the line (180: laid the other way round).")]
        public float turn;
    }

    [Tooltip("Laid end to end along the line, picked by weight; stretched a little so each span between knots fills exactly.")]
    [SerializeField] private List<Piece> sections = new List<Piece>();
    [Tooltip("Stood at the knots (corners and ends) when the line has posts; empty: the sections meet there.")]
    [SerializeField] private List<Piece> posts = new List<Piece>();
    [Tooltip("Stood across a knot marked as a gate (the sections stop short of it on both sides).")]
    [SerializeField] private List<Piece> gates = new List<Piece>();
    [Tooltip("Stood at a bare knot (no post) where the line turns more than Corner Angle: a corner block instead of two " +
             "sections meeting at a kink (the World Tools review's B7). Empty: none.")]
    [SerializeField] private List<Piece> corners = new List<Piece>();
    [Tooltip("Degrees the line must turn at a bare knot for a corner piece to stand there.")]
    [SerializeField, Range(10f, 120f)] private float cornerAngle = 35f;

    [Tooltip("How much a piece tilts with the slope along the line: 1 follows it (fences), 0 stays upright and sinks its " +
             "low end into the ground instead (stacked stone).")]
    [SerializeField, Range(0f, 1f)] private float followSlope = 1f;
    [Tooltip("The most a section may be stretched or squeezed along its length to fill a span (0.2: 80-120 %).")]
    [SerializeField, Range(0f, 0.4f)] private float maxStretch = 0.2f;
    [Tooltip("Metres left open between sections (0: they touch; negative: they overlap, so sections with a post at each " +
             "end share it, e.g. -0.59 for the Stick Fence, whose posts stand 0.3 m in from its ends).")]
    [SerializeField, Range(-1.5f, 3f)] private float gap;
    [Tooltip("Lay about half the sections the other way round, so a run does not repeat (symmetric pieces only).")]
    [SerializeField] private bool flipSome = true;
    [Tooltip("Metres every piece is sunk into the ground (hides a gap under it on uneven ground).")]
    [SerializeField, Min(0f)] private float sink = 0.05f;
    [Tooltip("How much a section bends to follow a curving line (as Unreal's spline meshes): 1 follows it, 0 stays a " +
             "straight piece across the curve. Needs its models' Read/Write on (World Tools turns it on).")]
    [SerializeField, Range(0f, 1f)] private float bend = 1f;
    [Tooltip("How much a section bends up and down to sit on the ground along its length: 1 hugs every bump (fences, " +
             "hedges), 0 stays straight and is sunk instead (stacked stone).")]
    [SerializeField, Range(0f, 1f)] private float followGround;

    public List<Piece> Sections => sections;
    public List<Piece> Posts => posts;
    public List<Piece> Gates => gates;
    public List<Piece> Corners => corners;
    public float CornerAngle => cornerAngle;
    public float FollowSlope => followSlope;
    public float MaxStretch => maxStretch;
    public float Gap => gap;
    public bool FlipSome => flipSome;
    public float Sink => sink;
    public float Bend => bend;
    public float FollowGround => followGround;
    public bool Bends => bend > 0f || followGround > 0f;

    /// <summary>A piece of the list by weight (null when it has none with a prefab).</summary>
    public static Piece Pick(List<Piece> list, System.Random random)
    {
        float total = 0f;
        foreach (Piece piece in list)
        {
            total += piece.prefab != null ? piece.weight : 0f;
        }

        if (total <= 0f)
        {
            return null;
        }

        float roll = (float)random.NextDouble() * total;
        foreach (Piece piece in list)
        {
            if (piece.prefab == null) continue;
            roll -= piece.weight;
            if (roll <= 0f) return piece;
        }

        return list.FindLast(p => p.prefab != null);
    }

    /// <summary>Sets up a new kit (the default kits, tests).</summary>
    public void Configure(IEnumerable<GameObject> sectionPrefabs, GameObject post, GameObject gate, float slope, bool flip, float joint = 0f)
    {
        gap = joint;
        sections.Clear();
        foreach (GameObject prefab in sectionPrefabs)
        {
            sections.Add(new Piece { prefab = prefab });
        }

        posts.Clear();
        if (post != null) posts.Add(new Piece { prefab = post });
        gates.Clear();
        if (gate != null) gates.Add(new Piece { prefab = gate });
        followSlope = slope;
        flipSome = flip;
    }
}
