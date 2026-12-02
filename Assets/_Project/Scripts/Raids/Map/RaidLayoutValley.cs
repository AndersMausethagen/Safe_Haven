using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The valley of a map of the Valley shape, in metres from the map's south-west corner: a centreline from the mouth (its first point,
/// off one edge of the map) to the head (its last, off the opposite edge), the floor's half width along it, and the walls on either
/// side. The river runs down the centreline. Made by RaidLayoutPlanner (.Valley) and turned into ground by RaidLayoutField.
/// </summary>
public sealed class RaidLayoutValley
{
    /// <summary>The middle of the floor, a point every <see cref="Step"/> metres along <see cref="Axis"/>, from the mouth to the head.</summary>
    public readonly List<Vector2> Line = new List<Vector2>();
    /// <summary>Half the floor's width at each point of the line.</summary>
    public readonly List<float> FloorHalf = new List<float>();
    /// <summary>Unit direction from the mouth to the head, and the direction across it (the left bank's side, looking up the valley).</summary>
    public Vector2 Axis;
    public Vector2 Across;
    /// <summary>Where the line starts: the mouth's middle, <see cref="Extend"/> metres beyond the map's edge.</summary>
    public Vector2 Origin;
    public float Step;
    public float Extend;
    /// <summary>The map's width along the axis.</summary>
    public float Length;
    /// <summary>How high each wall stands above the floor at its foot: the left (+Across) and the right.</summary>
    public float LeftWall;
    public float RightWall;
    /// <summary>Metres a wall climbs over, and in how many ledges.</summary>
    public float WallRun;
    public int Benches;
    /// <summary>Metres the floor climbs from the mouth to the head.</summary>
    public float Tilt;

    /// <summary>Metres along the axis from the mouth's edge of the map (0) to the head's (Length).</summary>
    public float AlongOf(Vector2 point) => Vector2.Dot(point - Origin, Axis) - Extend;

    /// <summary>0 at the mouth's edge of the map, 1 at the head's.</summary>
    public float ShareOf(Vector2 point) => Mathf.Clamp01(AlongOf(point) / Mathf.Max(1f, Length));

    /// <summary>The centreline's point and the floor's half width at a distance along the axis from the mouth's edge.</summary>
    public Vector2 CentreAt(float along, out float floorHalf)
    {
        float index = Mathf.Clamp((along + Extend) / Step, 0f, Line.Count - 1.001f);
        int i = (int)index;
        float t = index - i;
        floorHalf = Mathf.Lerp(FloorHalf[i], FloorHalf[i + 1], t);
        return Vector2.Lerp(Line[i], Line[i + 1], t);
    }

    /// <summary>Metres across the valley from its centreline at the point's place along it: positive on the left bank.</summary>
    public float OffsetOf(Vector2 point)
    {
        Vector2 centre = CentreAt(AlongOf(point), out _);
        return Vector2.Dot(point - centre, Across);
    }

    /// <summary>Metres from the point to the edge of the floor (a wall's foot): below zero it is on the floor.</summary>
    public float FloorEdge(Vector2 point)
    {
        Vector2 centre = CentreAt(AlongOf(point), out float half);
        return Mathf.Abs(Vector2.Dot(point - centre, Across)) - half;
    }

    /// <summary>True when a circle of this radius about the point lies on the floor.</summary>
    public bool Holds(Vector2 point, float radius) => FloorEdge(point) + radius <= 0f;

    /// <summary>Which bank the point is on: 1 the left, -1 the right.</summary>
    public int BankOf(Vector2 point) => OffsetOf(point) >= 0f ? 1 : -1;

    /// <summary>The point at a distance along the axis and an offset across it from the centreline (positive: the left bank).</summary>
    public Vector2 At(float along, float offset) => CentreAt(along, out _) + Across * offset;

    /// <summary>
    /// How high the valley's shape lifts the ground at a point, given its metres beyond the floor's edge: the floor climbing up the
    /// valley and dipping gently towards its middle, then a wall of steep faces and level ledges, then the land above.
    /// </summary>
    public float RiseAt(Vector2 point, float beyondFloor, float roughness)
    {
        float rise = Tilt * ShareOf(point);
        float half = Mathf.Max(1f, CentreHalf(point));
        if (beyondFloor <= 0f)
        {
            // A U, not a V: nearly level, rising a little towards the walls.
            float across = 1f + beyondFloor / half;
            return rise + FloorDip * across * across * across;
        }

        float wall = OffsetOf(point) >= 0f ? LeftWall : RightWall;
        return rise + FloorDip + wall * Benched(beyondFloor / WallRun + roughness, Benches);
    }

    private float CentreHalf(Vector2 point)
    {
        CentreAt(AlongOf(point), out float half);
        return half;
    }

    /// <summary>The floor rises this much from the river's line to the foot of a wall.</summary>
    public const float FloorDip = 1.6f;

    /// <summary>A climb of 0 to 1 over 0 to 1 in ledges: each a steep face over most of its run and a level bench after it.</summary>
    public static float Benched(float x, int benches)
    {
        if (x <= 0f)
        {
            return 0f;
        }

        if (x >= 1f)
        {
            return 1f;
        }

        float scaled = x * benches;
        int ledge = Mathf.Min(benches - 1, (int)scaled);
        float within = scaled - ledge;
        return (ledge + Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(within / FaceShare))) / benches;
    }

    /// <summary>Of each ledge's run, the share taken by its face (the rest is its level bench).</summary>
    public const float FaceShare = 0.68f;

    // ----- Set pieces in the walls (2026-12-02): waterfalls off the first ledge, ledge routes up to it -----

    /// <summary>What the walls hold: waterfalls and ledge routes (RaidLayoutPlanner.PlaceValleyFeatures).</summary>
    public readonly List<RaidValleyFeature> Features = new List<RaidValleyFeature>();

    /// <summary>Metres beyond the floor's edge where the first ledge ends (its face, then its level bench).</summary>
    public float FirstLedgeEnd => WallRun / Mathf.Max(1, Benches);

    /// <summary>Metres beyond the floor's edge where the first face ends and its bench begins.</summary>
    public float FirstFaceEnd => FirstLedgeEnd * FaceShare;

    /// <summary>The floor's height at the foot of the wall, at the point's place along the valley.</summary>
    public float FootHeight(Vector2 point) => Tilt * ShareOf(point) + FloorDip;

    /// <summary>How high the first ledge stands above the wall's foot on a bank.</summary>
    public float FirstLedgeRise(int bank) => (bank > 0 ? LeftWall : RightWall) / Mathf.Max(1, Benches);

    /// <summary>Where a waterfall's back wall stands, metres beyond the floor's edge: on the first bench, a little in from its lip.</summary>
    public float FallBackWall => FirstFaceEnd + (FirstLedgeEnd - FirstFaceEnd) * 0.25f;

    // Metres a feature's own ground eases into the wall round it; the wall's ragged foot and rough face are held still inside it, so the
    // feature's shape is the one the planner placed (the field's wobble would move the face by metres).
    private const float FeatureFade = 4f;
    // A waterfall's alcove: half its width, and the metres its sides take to rise.
    public const float FallHalfWidth = 2.2f;
    private const float FallSides = 0.8f;
    // Its pool, sunk into the alcove's floor at the back wall's foot where the water lands (its water is the map's: RaidMapGenerator):
    // how deep at the middle, how far it reaches along the valley and out from the wall.
    public const float FallPoolDepth = 1f;
    public static readonly Vector2 FallPoolRadii = new Vector2(1.8f, 1.7f);

    /// <summary>Metres beyond the floor's edge of a waterfall's pool's middle.</summary>
    public float FallPoolMiddle => FallBackWall - 0.4f - FallPoolRadii.y;

    // 0 at the pool's middle, 1 at its edge.
    private float PoolDistance(float along, float beyondFloor)
    {
        float x = along / FallPoolRadii.x, y = (beyondFloor - FallPoolMiddle) / FallPoolRadii.y;
        return Mathf.Clamp01(Mathf.Sqrt(x * x + y * y));
    }
    // A ledge route's path: metres wide, cut into the face up to the first ledge's end.
    public const float LedgePathWidth = 5f;
    private const float LedgeEnds = 1f;

    /// <summary>0 away from the walls' features, 1 where one shapes the ground: there the wall's foot and face are left regular.</summary>
    public float FeatureMask(Vector2 point, float beyondFloor)
    {
        // Only at the wall: out on the floor (towards the river and its bridges) the ground is as it would be without them.
        if (Features.Count == 0 || beyondFloor > FirstLedgeEnd + FeatureFade + 1f || beyondFloor < -FeatureFade - 2f)
        {
            return 0f;
        }

        float along = AlongOf(point);
        int bank = BankOf(point);
        float mask = 0f;
        foreach (RaidValleyFeature feature in Features)
        {
            if (feature.Bank != bank)
            {
                continue;
            }

            float outside = Mathf.Max(feature.From - along, along - feature.To, 0f);
            float share = (1f - Mathf.SmoothStep(0f, 1f, outside / FeatureFade)) *
                          (1f - Mathf.SmoothStep(0f, 1f, (beyondFloor - FirstLedgeEnd - 1f) / FeatureFade)) *
                          Mathf.SmoothStep(0f, 1f, (beyondFloor + FeatureFade + 2f) / FeatureFade);
            mask = Mathf.Max(mask, share);
        }

        return mask;
    }

    /// <summary>
    /// The ground's height (<paramref name="rise"/>, as RiseAt gave it) with the walls' features cut into it. A waterfall's alcove is cut
    /// down to the floor through the first face, its back wall standing sheer to the first ledge's height, from which the water falls. A
    /// ledge route's path climbs along the face from the floor to the first ledge, the face on the valley's side cut down to it, and ends
    /// on a level lookout; behind it the wall goes on as it was.
    /// </summary>
    public float ShapeFeatures(Vector2 point, float beyondFloor, float rise)
    {
        if (Features.Count == 0 || beyondFloor > FirstLedgeEnd + 1f || beyondFloor < -1f)
        {
            return rise;
        }

        float along = AlongOf(point);
        int bank = BankOf(point);
        float foot = FootHeight(point);
        foreach (RaidValleyFeature feature in Features)
        {
            if (feature.Bank != bank)
            {
                continue;
            }

            float ledge = foot + FirstLedgeRise(bank);
            // The ground behind the features (beyond the first ledge's end) is the wall's own: ease out over the last metre.
            float behind = 1f - Mathf.SmoothStep(0f, 1f, beyondFloor - FirstLedgeEnd);
            if (feature.Kind == RaidValleyFeatureKind.Waterfall)
            {
                float inside = 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Abs(along - feature.Centre) - FallHalfWidth) / FallSides);
                if (inside <= 0f)
                {
                    continue;
                }

                // The alcove's floor with its pool, then the sheer back wall up to the ledge the water spills from.
                float wall = Mathf.SmoothStep(0f, 1f, (beyondFloor - (FallBackWall - 0.6f)) / 0.6f);
                float pool = FallPoolDepth * (1f - Mathf.SmoothStep(0f, 1f, PoolDistance(along - feature.Centre, beyondFloor)));
                // Out on the floor's own ground (the alcove's mouth), its height where lower, so no lip stands across the mouth.
                float bed = beyondFloor < 0f ? Mathf.Min(rise, foot) : foot;
                rise = Mathf.Lerp(rise, Mathf.Lerp(bed - pool, ledge, wall), inside * behind);
            }
            else
            {
                float up = (along - feature.Start) * feature.Direction;
                float length = feature.To - feature.From;
                float inside = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Max(-up, up - length, 0f) / LedgeEnds);
                if (inside <= 0f)
                {
                    continue;
                }

                // Up the ramp, then level along the lookout, which meets the wall's ledge beside it (Lift: the ridge the ledge carries).
                float path = Mathf.Lerp(foot, ledge + feature.Lift, Mathf.Clamp01(up / Mathf.Max(1f, feature.Ramp)));
                float pathFrom = Mathf.Max(-0.5f, FirstLedgeEnd - LedgePathWidth);
                // On the path itself the ground is the path; on the valley's side of it the face is cut down to it (never built up), so
                // the foot of the ramp opens onto the floor and its top is a ledge's edge.
                float target = beyondFloor >= pathFrom ? path : Mathf.Min(rise, path);
                rise = Mathf.Lerp(rise, target, inside * behind);
            }
        }

        return rise;
    }
}

public enum RaidValleyFeatureKind
{
    Waterfall,
    LedgeRoute,
}

/// <summary>A waterfall or a ledge route in one of a valley's walls, in metres along the valley.</summary>
public sealed class RaidValleyFeature
{
    public RaidValleyFeatureKind Kind;
    /// <summary>Which wall: 1 the left bank's, -1 the right's.</summary>
    public int Bank;
    /// <summary>The span along the valley it takes (a waterfall: its alcove; a ledge route: its ramp and lookout).</summary>
    public float From, To;
    /// <summary>A waterfall's middle along the valley.</summary>
    public float Centre => (From + To) * 0.5f;
    /// <summary>A ledge route: where its ramp starts (on the floor), which way along the valley it climbs (1 up, -1 down), and how long it is.</summary>
    public float Start;
    public int Direction = 1;
    public float Ramp;
    /// <summary>
    /// A ledge route: metres its top is raised so it meets the wall's ledge beside it, which carries the wild ground's ridge where the path
    /// (a trail, open ground) does not. RaidLayoutField works it out; the planner leaves room for it in the ramp's length.
    /// </summary>
    public float Lift;
}

/// <summary>Where a trail crosses a valley's river: squarely, at a ford or over a bridge.</summary>
public sealed class RaidLayoutCrossing
{
    /// <summary>The middle of the crossing, on the river's line.</summary>
    public Vector2 Position;
    /// <summary>Unit direction across the river, the way the trail goes.</summary>
    public Vector2 Direction;
    /// <summary>Metres from the middle to each end: the river's half width and its banks.</summary>
    public float Reach;
    /// <summary>Which trail (index into the plan's trails and links).</summary>
    public int Trail;
    /// <summary>True when a bridge carries the trail over (the river stays deep under it); false at a ford.</summary>
    public bool Bridge;
    /// <summary>
    /// A bridge's landing height, in the field's metres above the map's lowest point: both banks are levelled to it where the deck meets
    /// them (RaidLayoutField.Bridges). NaN until the field is built, and at a ford.
    /// </summary>
    public float Landing = float.NaN;
}
