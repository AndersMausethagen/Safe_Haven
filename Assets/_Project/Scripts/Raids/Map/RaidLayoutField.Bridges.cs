using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The ground at a valley's bridges (RaidBridgeFit): both banks levelled to one landing height where the deck meets them, a level pad
/// past each end, a ramp back to the trail, and nothing under the deck above it. The deck's ends sink into the pads as into abutments.
/// Before (the user, 2026-12-02) the bridge was set by its higher bank and the ground left as it was: its ends buried in one bank and
/// hanging over the other's steep cut, and some bridges could not be walked onto. Part of RaidLayoutField, in its own file.
/// </summary>
public sealed partial class RaidLayoutField
{
    // Metres of level pad past each end of the deck; then, ahead and to the sides, the pad meets the ground around it no steeper than
    // this on average (degrees; the smooth middle is half again as steep, about 23°), over these lengths. The way off a bridge may leave
    // its end aslant (seed 7 crossed a 3 m rise beside the pad), so the sides ease out as far as the end does.
    private const float BridgePad = 1.5f;
    private const float BridgeFadeSlope = 16f;
    private const float BridgeFadeLeast = 2.5f;
    private const float BridgeFadeMost = 16f;
    // Metres either side of the deck the pad is level.
    private const float BridgeShoulder = 1f;
    // The ground under the deck sinks this far below its landing height, over this many metres in from the landing (the deck climbs from
    // there, so the ground never meets it, and there is no step at the landing).
    private const float BridgeUnderDeck = 0.3f;
    private const float BridgeUnderDeckIn = 1f;

    private struct BridgeGround
    {
        public Vector2 Middle, Across, Along;
        public float Landing, End, Height, HalfWidth, FadeNear, FadeFar, Reach;
        // Metres from the landing in to the water's edge, over which the levelled bank gives way to the river's own.
        public float Inward;
    }

    // Metres from the water's edge over which the ground beside a bridge eases in: never into the river (at a bend the water lies beside
    // the pad), and no shelf at its edge. Under the deck the footing is whole whatever the water does.
    private const float BridgeDryFrom = 2.5f;

    private readonly List<BridgeGround> bridges = new List<BridgeGround>();

    // After the rivers (a landing's bank is read before the river cuts it): each bridged crossing gets its landing height, the mean of
    // the two banks' ground there, so the one is raised and the other cut by half the difference each.
    private void BuildBridges()
    {
        // Without a bridge to lay (no prefab) there is nothing to fit the ground to. (Not Unity's ==: this runs on a worker thread.)
        if (plan.Valley == null || plan.Rivers.Count == 0 || ReferenceEquals(rules.Valley.bridgePrefab, null))
        {
            return;
        }

        RaidValleyRule rule = rules.Valley;
        RaidLayoutRiver river = plan.Rivers[0];
        foreach (RaidLayoutCrossing crossing in plan.Crossings)
        {
            if (!crossing.Bridge)
            {
                continue;
            }

            river.Nearest(crossing.Position, out int segment, out float share, out _);
            float water = RaidLayoutRavine.At(river.HalfWidths, segment, share);
            float scale = RaidBridgeFit.Scale(rule, water);
            float landing = RaidBridgeFit.Landing(rule, scale);
            float end = RaidBridgeFit.HalfLength(rule, scale);
            Vector2 direction = crossing.Direction.normalized;
            float Bank(float side) => GroundAt((crossing.Position.x + direction.x * landing * side) / plan.Size,
                (crossing.Position.y + direction.y * landing * side) / plan.Size);
            float near = Bank(-1f), far = Bank(1f);
            float height = (near + far) * 0.5f;
            var acrossDirection = new Vector2(-direction.y, direction.x);
            float halfWidth = RaidBridgeFit.DeckHalfWidth(rule, scale) + BridgeShoulder;
            // How far each end's pad stands from the ground round it (ahead of it and to both sides, a few metres out), and so how long
            // it takes to meet that ground no steeper than BridgeFadeSlope.
            float FadeFor(float side)
            {
                float most = 0f;
                foreach (float ahead in new[] { 3f, 6f, 10f })
                {
                    foreach (float aside in new[] { 0f, -(halfWidth + 3f), halfWidth + 3f })
                    {
                        Vector2 at = crossing.Position + direction * (side * (end + BridgePad + ahead)) + acrossDirection * aside;
                        most = Mathf.Max(most, Mathf.Abs(GroundAt(at.x / plan.Size, at.y / plan.Size) - height));
                    }
                }

                return Mathf.Clamp(most / Mathf.Tan(BridgeFadeSlope * Mathf.Deg2Rad), BridgeFadeLeast, BridgeFadeMost);
            }

            crossing.Landing = height;
            var ground = new BridgeGround
            {
                Middle = crossing.Position,
                Along = direction,
                Across = acrossDirection,
                Landing = landing,
                End = end,
                Height = height,
                HalfWidth = halfWidth,
                FadeNear = FadeFor(-1f),
                FadeFar = FadeFor(1f),
                Inward = Mathf.Max(0.5f, landing - water),
            };
            ground.Reach = end + BridgePad + Mathf.Max(ground.FadeNear, ground.FadeFar);
            bridges.Add(ground);
        }
    }

    // The ground at a point with the bridges' landings, pads and ramps on it (HeightAt, after the rivers have cut their beds). One blend,
    // continuous everywhere (review 2026-12-02: the landing line had been a step, beside the deck and under it on the lower bank): level
    // from the landing out over the deck's sunk end and the pad, then easing back to the ground ahead; from the landing in, easing back to
    // the river's own bank by the water's edge; across, level over the deck and a shoulder, then easing into the ground beside. Never in
    // the water, and under the deck never above it.
    private float Bridges(Vector2 point, float u, float v, float height)
    {
        foreach (BridgeGround bridge in bridges)
        {
            Vector2 offset = point - bridge.Middle;
            float along = Vector2.Dot(offset, bridge.Along);
            float across = Mathf.Abs(Vector2.Dot(offset, bridge.Across));
            float fade = along < 0f ? bridge.FadeNear : bridge.FadeFar;
            if (Mathf.Abs(along) > bridge.Reach || across > bridge.HalfWidth + fade)
            {
                continue;
            }

            float past = Mathf.Abs(along) - bridge.Landing;
            float level = bridge.End - bridge.Landing + BridgePad;
            float alongShare = past >= 0f
                ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((past - level) / fade))
                : 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(-past / bridge.Inward));
            float acrossShare = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((across - bridge.HalfWidth) / fade));
            // Beside the deck and its shoulder only: under them is the bridge's own footing, level whatever the water does at a bend.
            float dry = riverEdge != null && across > bridge.HalfWidth ? Mathf.Clamp01(Sample(riverEdge, u, v) / BridgeDryFrom) : 1f;
            height = Mathf.Lerp(height, bridge.Height, alongShare * acrossShare * dry);
            if (past < 0f && across <= bridge.HalfWidth)
            {
                // Between the landings, under the deck: nothing rises through it (the deck only climbs from its landings to its middle).
                height = Mathf.Min(height, bridge.Height - BridgeUnderDeck * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(-past / BridgeUnderDeckIn)));
            }
        }

        return height;
    }
}
