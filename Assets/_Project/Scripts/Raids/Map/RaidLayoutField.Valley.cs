using UnityEngine;

/// <summary>
/// A Valley map's ground (RaidLayoutShape.Valley): the floor tilting up from the mouth to the head and dipping gently to the river, the
/// walls climbing in steep faces and level ledges with ragged feet, and fords only where a crossing has no bridge. Part of
/// RaidLayoutField, in its own file.
/// </summary>
public sealed partial class RaidLayoutField
{
    private const float WallFootWobble = 4f;
    private const float WallFootScale = 23f;
    private const float WallFaceRough = 0.06f;
    private const float WallFaceScale = 9f;

    private void BuildValley(float trailHalfWidth)
    {
        RaidLayoutValley valley = plan.Valley;
        valleyBeyond = new float[resolution * resolution];
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                valleyBeyond[y * resolution + x] = valley.FloorEdge(new Vector2(x * cell, y * cell));
            }
        }

        fordDistance = Filled(reach);
        foreach (RaidLayoutCrossing crossing in plan.Crossings)
        {
            if (!crossing.Bridge)
            {
                Stamp(crossing.Position - crossing.Direction * crossing.Reach, crossing.Position + crossing.Direction * crossing.Reach,
                    LinkHalfWidth(crossing.Trail, trailHalfWidth), fordDistance);
            }
        }
    }

    // The valley's lift at a point: its foot wanders a few metres in and out, and its faces are rough, so a wall is never a ruled line.
    private float ValleyAt(float x, float y, float u, float v)
    {
        var point = new Vector2(x, y);
        float raw = Sample(valleyBeyond, u, v);
        // Where a waterfall or a ledge route is cut into a wall the wall is regular, so they stand where the planner placed them.
        float keep = 1f - plan.Valley.FeatureMask(point, raw);
        float beyond = raw + (Noise(x, y, WallFootScale, 151f) - 0.5f) * 2f * WallFootWobble * keep;
        float rough = (Noise(x, y, WallFaceScale, 173f) - 0.5f) * 2f * WallFaceRough * keep;
        float rise = plan.Valley.RiseAt(point, beyond, rough);
        return keep < 1f ? plan.Valley.ShapeFeatures(point, raw, rise) : rise;
    }

    // A ledge route's path is a trail (open ground: no ridge on it), the ledge beside its lookout is wild ground and carries the ridge: the
    // route's top is lifted by the difference, so the lookout meets the ledge rather than stopping metres below it (seed 4, 2026-12-02).
    // Never more than the planner left room for in the ramp's length (RaidLayoutPlanner.LedgeLiftAllowance).
    private void LiftLedges()
    {
        if (plan.Valley == null)
        {
            return;
        }

        RaidLayoutValley valley = plan.Valley;
        float middle = valley.FirstLedgeEnd - RaidLayoutValley.LedgePathWidth * 0.5f;
        foreach (RaidValleyFeature feature in valley.Features)
        {
            if (feature.Kind != RaidValleyFeatureKind.LedgeRoute)
            {
                continue;
            }

            float along = feature.Start + feature.Direction * (feature.Ramp + (feature.To - feature.From - feature.Ramp) * 0.5f);
            Vector2 ledge = RaidLayoutPlanner.FeaturePoint(valley, along, feature.Bank, valley.FirstLedgeEnd + 1.5f);
            Vector2 path = RaidLayoutPlanner.FeaturePoint(valley, along, feature.Bank, middle);
            float RidgeHere(Vector2 point) => RidgeAt(point.x, point.y, Mathf.Max(0f, OpenDistance(point.x / plan.Size, point.y / plan.Size)));
            feature.Lift = Mathf.Clamp(RidgeHere(ledge) - RidgeHere(path), 0f, RaidLayoutPlanner.LedgeLiftAllowance(plan, rules));
        }
    }

    /// <summary>On a Valley map, metres from the point (from the map's corner) to the floor's edge: below zero it is on the floor.</summary>
    public float ValleyFloorEdge(Vector2 point) => valleyBeyond != null ? Sample(valleyBeyond, point.x / plan.Size, point.y / plan.Size) : -Far;
}
