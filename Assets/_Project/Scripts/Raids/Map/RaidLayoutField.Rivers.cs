using UnityEngine;

/// <summary>
/// Rivers cut through the open land: their banks, water level and depth stamped along them, shallower at fords, and how
/// wet the ground near them is. Part of RaidLayoutField, in its own file.
/// </summary>
public sealed partial class RaidLayoutField
{
    private const float RiverBank = 3f;

    private const float RiverFordFade = 4f;

    private const float RiverFordBank = 3f;

    private const float RiverFreeboard = 0.35f;

    private const float RiverWaterline = 0.2f;

    private const float RiverReachBeyond = 10f;

    // A river's surface lies just under the ground along it and both its banks, and only ever falls, from the higher end; where the land
    // rises across its way it cuts a deeper bed through. Its channel is cut down from that surface (RiverCut).
    private void BuildRivers()
    {
        if (plan.Rivers.Count == 0)
        {
            return;
        }

        riverEdge = Filled(Far);
        riverHalf = new float[resolution * resolution];
        riverLevel = new float[resolution * resolution];
        riverDepth = new float[resolution * resolution];
        foreach (RaidLayoutRiver river in plan.Rivers)
        {
            int count = river.Line.Count;
            var surface = new float[count];
            for (int i = 0; i < count; i++)
            {
                Vector2 point = river.Line[i];
                Vector2 along = (river.Line[Mathf.Min(i + 1, count - 1)] - river.Line[Mathf.Max(i - 1, 0)]).normalized;
                Vector2 side = new Vector2(-along.y, along.x) * (river.HalfWidths[i] + RiverBank * 0.5f);
                float low = Mathf.Min(GroundAt(point.x / plan.Size, point.y / plan.Size),
                    Mathf.Min(GroundAt((point.x + side.x) / plan.Size, (point.y + side.y) / plan.Size), GroundAt((point.x - side.x) / plan.Size, (point.y - side.y) / plan.Size)));
                surface[i] = low - RiverFreeboard;
            }

            if (surface[0] < surface[count - 1])
            {
                river.Line.Reverse();
                river.HalfWidths.Reverse();
                System.Array.Reverse(surface);
            }

            for (int i = 1; i < count; i++)
            {
                surface[i] = Mathf.Max(RavineFloorLowest + river.Depth, Mathf.Min(surface[i], surface[i - 1]));
            }

            if (river == plan.Rivers[0])
            {
                surface = HeadFall(river, surface);
                count = surface.Length;
            }

            river.Level = surface;
            for (int i = 0; i + 1 < count; i++)
            {
                StampRiver(river.Line[i], river.Line[i + 1], river.HalfWidths[i], river.HalfWidths[i + 1], surface[i], surface[i + 1], river.Depth);
            }
        }
    }

    // Metres below the head bridge's middle where the falls drop, and the run below it whose own descent the falls gather into one step
    // (a pool lies under the falls, the bed cut deeper with the water, until the river's own surface meets it again).
    private const float HeadFallBelow = 3f;
    private const float HeadFallGathers = 60f;
    private const float HeadFallLeast = 0.3f;
    // How long the step itself is: a point is set this far above the falls' point, the water level down to it (the line's points lie
    // about 4 m apart, and the surface between two points is a straight slope: without it the drop was a 17° ramp starting under the deck).
    private const float HeadFallStep = 0.35f;

    // A valley's head rapids (Valley › Head Fall, 2026-12-02): just below the bridge nearest the head, the river's descent over the next
    // stretch is gathered into one step of at most the rule's metres, the water below it lying level until its own surface meets it again.
    // Below that stretch the river is as it was (lowering all of it, where it ran level, cut every bank below steeper: seed 9). Where the
    // river runs level there is nothing to gather and no falls. The surface still only ever falls. Returns the surface, a point longer
    // when the step's top was added to the line.
    private float[] HeadFall(RaidLayoutRiver river, float[] surface)
    {
        river.FallAt = -1;
        river.FallDrop = 0f;
        float drop = rules.Valley.headFall;
        if (plan.Valley == null || drop <= 0f)
        {
            return surface;
        }

        RaidLayoutCrossing head = null;
        foreach (RaidLayoutCrossing crossing in plan.Crossings)
        {
            if (crossing.Bridge && (head == null || plan.Valley.ShareOf(crossing.Position) > plan.Valley.ShareOf(head.Position)))
            {
                head = crossing;
            }
        }

        if (head == null)
        {
            return surface;
        }

        // Downstream is the way the line runs (it was turned to run from its higher end).
        river.Nearest(head.Position, out int segment, out float share, out _);
        int at = -1;
        float run = -share * Vector2.Distance(river.Line[segment], river.Line[Mathf.Min(segment + 1, river.Line.Count - 1)]);
        for (int i = segment + 1; i < river.Line.Count; i++)
        {
            run += Vector2.Distance(river.Line[i - 1], river.Line[i]);
            if (run >= HeadFallBelow)
            {
                at = i;
                break;
            }
        }

        if (at <= 0 || at >= river.Line.Count - 1)
        {
            return surface;
        }

        // The field built again from the same plan: the step's top is in the line already (just above at, or at itself).
        bool stepThere = Vector2.Distance(river.Line[at - 1], river.Line[at]) <= HeadFallStep * 1.01f;
        if (!stepThere && at + 2 < river.Line.Count && Vector2.Distance(river.Line[at], river.Line[at + 1]) <= HeadFallStep * 1.01f)
        {
            at++;
            stepThere = true;
        }

        // The descent there is to gather: from just above the falls to the end of the stretch below.
        int end = at;
        for (float below = 0f; end + 1 < surface.Length && below < HeadFallGathers; end++)
        {
            below += Vector2.Distance(river.Line[end], river.Line[end + 1]);
        }

        drop = Mathf.Min(drop, surface[at - 1] - surface[end]);
        if (drop < HeadFallLeast)
        {
            return surface;
        }

        // The step's top, a short way above the falls' point, the water level from the point before down to it.
        Vector2 into = river.Line[at] - river.Line[at - 1];
        if (!stepThere && into.magnitude > HeadFallStep * 2f)
        {
            float stepShare = 1f - HeadFallStep / into.magnitude;
            river.Line.Insert(at, river.Line[at] - into.normalized * HeadFallStep);
            river.HalfWidths.Insert(at, Mathf.Lerp(river.HalfWidths[at - 1], river.HalfWidths[at], stepShare));
            var longer = new float[surface.Length + 1];
            System.Array.Copy(surface, 0, longer, 0, at);
            longer[at] = surface[at - 1];
            System.Array.Copy(surface, at, longer, at + 1, surface.Length - at);
            surface = longer;
            at++;
            end++;
        }

        // The pool below the falls: the water level until the river's own surface comes down to it.
        float pool = Mathf.Max(RavineFloorLowest + river.Depth, surface[at - 1] - drop);
        for (int i = at; i <= end; i++)
        {
            surface[i] = Mathf.Min(surface[i], pool);
        }

        river.FallAt = at;
        river.FallDrop = surface[at - 1] - surface[at];
        return surface;
    }

    private void StampRiver(Vector2 from, Vector2 to, float halfFrom, float halfTo, float levelFrom, float levelTo, float depth)
    {
        float extent = Mathf.Max(halfFrom, halfTo) + RiverReachBeyond;
        int xMin = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(from.x, to.x) - extent) / cell));
        int xMax = Mathf.Min(resolution - 1, Mathf.CeilToInt((Mathf.Max(from.x, to.x) + extent) / cell));
        int yMin = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(from.y, to.y) - extent) / cell));
        int yMax = Mathf.Min(resolution - 1, Mathf.CeilToInt((Mathf.Max(from.y, to.y) + extent) / cell));
        Vector2 along = to - from;
        float lengthSquared = Mathf.Max(0.0001f, along.sqrMagnitude);
        for (int y = yMin; y <= yMax; y++)
        {
            for (int x = xMin; x <= xMax; x++)
            {
                var point = new Vector2(x * cell, y * cell);
                float t = Mathf.Clamp01(Vector2.Dot(point - from, along) / lengthSquared);
                float half = Mathf.Lerp(halfFrom, halfTo, t);
                float edge = Vector2.Distance(point, from + along * t) - half;
                int index = y * resolution + x;
                if (edge < riverEdge[index])
                {
                    riverEdge[index] = edge;
                    riverHalf[index] = half;
                    riverLevel[index] = Mathf.Lerp(levelFrom, levelTo, t);
                    riverDepth[index] = depth;
                }
            }
        }
    }

    // A bed deepest in the middle, shallow at a ford where a trail crosses, and banks from the waterline up to the ground: gentle at a
    // ford, so the trail walks down into the water.
    private float RiverCut(float u, float v, float ground)
    {
        float edge = Sample(riverEdge, u, v);
        if (edge >= RiverBank + RiverFordBank)
        {
            return ground;
        }

        float half = Mathf.Max(0.5f, Sample(riverHalf, u, v));
        float level = Sample(riverLevel, u, v);
        float ford = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Sample(fordDistance ?? trailDistance, u, v) / RiverFordFade));
        float bank = RiverBank + RiverFordBank * ford;
        if (edge >= bank)
        {
            return ground;
        }

        float height;
        if (edge < 0f)
        {
            float across = Mathf.Clamp01((edge + half) / half);
            float deep = Mathf.Lerp(Sample(riverDepth, u, v), rules.FordDepth, ford);
            height = Mathf.Lerp(level - deep, level - RiverWaterline, across * across);
        }
        else
        {
            height = Mathf.Lerp(level - RiverWaterline, ground, Mathf.SmoothStep(0f, 1f, edge / bank));
        }

        return Mathf.Min(ground, height);
    }

    /// <summary>
    /// The water nearest a point (metres from the map's corner) whose edge lies within <paramref name="reach"/> metres: a pond's or a
    /// river's, else the fen's one sheet. Gives its surface's height above the map's lowest point and the metres from the point to its
    /// edge (below zero: in it; NaN for the fen, whose edge is wherever the ground dips under it). False when no water is that near. What
    /// the plants that grow by water height and the stones by the water go by (RaidMapSurface.WaterNear); a pond costs a squared
    /// distance unless the point is near it.
    /// </summary>
    public bool WaterNear(Vector2 point, float reach, out float level, out float edge)
    {
        level = 0f;
        edge = float.PositiveInfinity;
        foreach (RaidLayoutPond pond in plan.Ponds)
        {
            float far = pond.Reach + reach;
            if ((point - pond.Position).sqrMagnitude >= far * far)
            {
                continue;
            }

            float distance = pond.Edge(point);
            if (distance < reach && distance < edge)
            {
                edge = distance;
                level = pond.Level;
            }
        }

        // The river's level is stamped only so far from its line; keep inside that, where the samples are its own.
        if (riverEdge != null)
        {
            float u = point.x / plan.Size, v = point.y / plan.Size;
            float distance = Sample(riverEdge, u, v);
            if (distance < Mathf.Min(reach, RiverReachBeyond - 2f * cell) && distance < edge)
            {
                edge = distance;
                level = Sample(riverLevel, u, v);
            }
        }

        if (!float.IsPositiveInfinity(edge))
        {
            return true;
        }

        if (rules.Fen.enabled)
        {
            level = FenWater;
            edge = float.NaN;
            return true;
        }

        return false;
    }

    /// <summary>How wet the ground is by the rivers at a point (metres from the map's corner): 1 at the water, fading over <paramref name="reach"/>.</summary>
    public float RiverWetness(Vector2 point, float reach)
    {
        if (riverEdge == null || reach <= 0f)
        {
            return 0f;
        }

        return 1f - Mathf.Clamp01(Sample(riverEdge, point.x / plan.Size, point.y / plan.Size) / reach);
    }

    /// <summary>
    /// True inside a river's edge (metres from the map's corner), where its bed lies under its water (RiverCut): one sample of the stamped
    /// edge, cheap enough to ask for every cell plants grow on. False on a map without rivers.
    /// </summary>
    public bool InRiverWater(Vector2 point) => riverEdge != null && Sample(riverEdge, point.x / plan.Size, point.y / plan.Size) < 0f;
}
