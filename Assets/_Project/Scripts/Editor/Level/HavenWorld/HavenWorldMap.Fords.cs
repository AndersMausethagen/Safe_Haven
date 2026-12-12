using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where the world's rivers are crossed (part of HavenWorldMap, in its own file). A way over deep water crosses it square: a trunk
/// road on a bridge where one spans it from bank to bank, the others at a ford; a stream is waded anywhere, broad and shallow where a
/// way runs through it. A river nothing crosses for a while gets a ford of its own, so it turns a walk but never ends one.
/// </summary>
public sealed partial class HavenWorldMap
{
    // Metres either side of a crossing that are shallow enough to walk.
    private const float FordReach = 7f;
    // Metres along the river either side of a ford's middle that are as shallow as it; its other knots stay twice as far off.
    private const float FordShoulder = 5f;
    // A way that meets deep water this near a crossing goes over that one, in metres.
    private const float SharedReach = 16f;
    /// <summary>Metres deep a ford is, and how much broader than its river.</summary>
    public const float FordDepth = 0.24f, FordWidth = 1.4f;

    public enum CrossingKind { Ford, Bridge }

    /// <summary>Where a river is crossed.</summary>
    public sealed class WaterCrossing
    {
        public int River;
        public Vector2 At;
        /// <summary>The way across, bank to bank.</summary>
        public Vector2 Over;
        public CrossingKind Kind;
        /// <summary>The water's width there, in metres.</summary>
        public float Width;
        /// <summary>The way that crosses, or -1 for a ford of the river's own.</summary>
        public int Way = -1;
    }

    public readonly List<WaterCrossing> WaterCrossings = new List<WaterCrossing>();

    /// <summary>The bridge the trunk roads cross by, or null.</summary>
    public RaidValleyRule BridgeRule => Recipe.bridgeRules != null && Recipe.bridgeRules.Valley.bridgePrefab != null ? Recipe.bridgeRules.Valley : null;

    // Each crossing of a river by the ways from one on.
    private void CrossWater(int firstWay)
    {
        int before = WaterCrossings.Count;
        for (int w = firstWay; w < Ways.Count; w++)
        {
            for (int r = 0; r < Rivers.Count; r++)
            {
                River river = Rivers[r];
                int from = 0;
                while (NextMeeting(Ways[w], river.Line, ref from, out int knot, out Vector2 meets))
                {
                    // Two ways near one another share a crossing (a trail that leaves a road there, or meets a ford of the river's own):
                    // the later is laid over it, never through the deep beside a bridge. One that cannot be (it starts or ends by the
                    // water, or is the Haven's own) keeps its line and wades where it meets the river.
                    bool moves = river.Deep && WayKinds[w] != WayKind.Kept;
                    WaterCrossing shared = CrossingNear(r, meets, moves ? SharedReach : 5f);
                    Vector2 square = Vector2.Perpendicular((river.Line[knot + 1] - river.Line[knot]).normalized), ahead = Ways[w][from] - Ways[w][from - 1];
                    square *= Vector2.Dot(square, ahead) < 0f ? -1f : 1f;
                    Vector2 at = meets, over = square;
                    float width = WidthAt(river, meets);
                    if (shared != null)
                    {
                        at = shared.At;
                        over = shared.Over * (Vector2.Dot(shared.Over, ahead) < 0f ? -1f : 1f);
                        width = shared.Width;
                    }

                    bool bridge = shared != null ? shared.Kind == CrossingKind.Bridge : river.Deep && WayKinds[w] == WayKind.Road && BridgeSpans(at, over, width);
                    if (moves && !Straighten(Ways[w], river, ref from, at, over, width * 0.5f, bridge ? 9f : 5f))
                    {
                        bridge = false;
                        at = meets;
                        over = square;
                        width = WidthAt(river, meets);
                        shared = CrossingNear(r, meets, 5f);
                        if (shared != null && shared.Kind == CrossingKind.Bridge)
                        {
                            WaterProblems.Add($"{river.Name}: a {WayKinds[w].ToString().ToLowerInvariant()} wades it beside the bridge at {shared.At}");
                            shared = null;
                        }
                    }

                    if (shared != null)
                    {
                        shared.Way = shared.Way < 0 ? w : shared.Way;
                        continue;
                    }

                    WaterCrossings.Add(new WaterCrossing { River = r, At = at, Over = over, Width = width, Way = w, Kind = bridge ? CrossingKind.Bridge : CrossingKind.Ford });
                    if (!bridge && Falls.Exists(fall => (fall - at).sqrMagnitude < (FallFar + FordShoulder) * (FallFar + FordShoulder)))
                    {
                        WaterProblems.Add($"{river.Name}: a {WayKinds[w].ToString().ToLowerInvariant()} wades it by a fall at {at}");
                    }
                }
            }
        }

        OpenCrossings(before);
    }

    private WaterCrossing CrossingNear(int river, Vector2 at, float within)
    {
        WaterCrossing nearest = null;
        foreach (WaterCrossing crossing in WaterCrossings)
        {
            float squared = (crossing.At - at).sqrMagnitude;
            if (crossing.River == river && squared < within * within)
            {
                within = Mathf.Sqrt(squared);
                nearest = crossing;
            }
        }

        return nearest;
    }

    // Where a way next meets a river's line, looking from a knot of the way on: the river's knot before the meeting, and the point. The
    // knot looked from is then the way's first past it.
    private static bool NextMeeting(List<Vector2> way, List<Vector2> river, ref int from, out int knot, out Vector2 at)
    {
        for (; from + 1 < way.Count; from++)
        {
            for (int i = 0; i + 1 < river.Count; i++)
            {
                if (HavenWorldPlan.Intersect(way[from], way[from + 1], river[i], river[i + 1], out at))
                {
                    knot = i;
                    from++;
                    return true;
                }
            }
        }

        knot = -1;
        at = default;
        return false;
    }

    // Lays a way square over a river between two points as far past its edges either side of a crossing, its knots nearer than that taken
    // out, its ends kept; "after" is then its first knot past the crossing. False, and nothing moved, where it starts or ends in the
    // water or would meet the river a second time on its way to the crossing.
    private static bool Straighten(List<Vector2> way, River river, ref int after, Vector2 at, Vector2 over, float half, float past)
    {
        float reach = half + past;
        int low = after - 1, high = after;
        while (low > 0 && Vector2.Distance(way[low], at) < reach + 5f)
        {
            low--;
        }

        while (high + 1 < way.Count && Vector2.Distance(way[high], at) < reach + 5f)
        {
            high++;
        }

        Vector2 near = at - over * reach, far = at + over * reach;
        if (Vector2.Dot(way[low] - at, over) > -half || Vector2.Dot(way[high] - at, over) < half || Meets(river, way[low], near) || Meets(river, far, way[high]))
        {
            return false;
        }

        // An end all but at the crossing's own is that end.
        var laid = new List<Vector2>();
        if (Vector2.Distance(way[low], near) > 2f)
        {
            laid.Add(near);
        }

        int last = laid.Count;
        if (Vector2.Distance(way[high], far) > 2f)
        {
            laid.Add(far);
        }

        way.RemoveRange(low + 1, high - low - 1);
        way.InsertRange(low + 1, laid);
        after = low + 1 + last;
        return true;
    }

    private static bool Meets(River river, Vector2 a, Vector2 b)
    {
        for (int i = 0; i + 1 < river.Line.Count; i++)
        {
            if (HavenWorldPlan.Intersect(a, b, river.Line[i], river.Line[i + 1], out _))
            {
                return true;
            }
        }

        return false;
    }

    // True where the bridge reaches from bank to bank, both of them the same level bench.
    private bool BridgeSpans(Vector2 at, Vector2 over, float width)
    {
        RaidValleyRule rule = BridgeRule;
        if (rule == null || !RaidBridgeFit.Spans(rule, width * 0.5f) || Falls.Exists(fall => Vector2.Distance(fall, at) < 18f))
        {
            return false;
        }

        float reach = RaidBridgeFit.HalfLength(rule, RaidBridgeFit.Scale(rule, width * 0.5f)) + 2f;
        Vector2 near = at - over * reach, far = at + over * reach;
        return Mathf.Abs(Height(near) - Height(far)) < 0.6f && !InLake(near) && !InLake(far);
    }

    // A ford of its own wherever a deep river has run a while with no crossing: on the flat, clear of its falls and lakes.
    private void FordRivers()
    {
        int before = WaterCrossings.Count;
        float apart = Recipe.fordSpacing * 0.5f;
        for (int r = 0; r < Rivers.Count; r++)
        {
            River river = Rivers[r];
            if (!river.Deep)
            {
                continue;
            }

            List<Vector2> line = Even(river.Line, 4f);
            float since = apart;
            for (int i = 2; i + 2 < line.Count; i++)
            {
                since += 4f;
                Vector2 at = line[i];
                if (WaterCrossings.Exists(crossing => crossing.River == r && (crossing.At - at).sqrMagnitude < apart * apart))
                {
                    since = apart;
                    continue;
                }

                if (since < Recipe.fordSpacing || KeepWeight(at) > 0f || !Playable(at, 10f) || groundLake[GroundIndex(at)] < 18f || CliffDistance(at) < 14f
                    || Falls.Exists(fall => (fall - at).sqrMagnitude < 22f * 22f))
                {
                    continue;
                }

                WaterCrossings.Add(new WaterCrossing { River = r, At = at, Over = Vector2.Perpendicular((line[i + 1] - line[i - 1]).normalized), Width = WidthAt(river, at) });
                since = 0f;
            }
        }

        OpenCrossings(before);
    }

    // The crossings from one on are walked over.
    private void OpenCrossings(int from)
    {
        for (int c = from; c < WaterCrossings.Count; c++)
        {
            WaterCrossing crossing = WaterCrossings[c];
            Vector2 half = crossing.Over * (crossing.Width * 0.5f + 3f);
            ForGround(crossing.At - half, crossing.At + half, FordReach, (k, point) =>
            {
                if (groundLake[k] > 0f && HavenLandTile.DistanceToSegment(point, crossing.At - half, crossing.At + half) < FordReach)
                {
                    groundDeep[k] = false;
                }
            });
        }
    }

    // The river's width at a point of its line.
    private static float WidthAt(River river, Vector2 at)
    {
        int knot = KnotBefore(river, at, out float t, out _);
        return Mathf.Lerp(river.Widths[knot], river.Widths[knot + 1], t);
    }

    private static int KnotBefore(River river, Vector2 at, out float t, out Vector2 on)
    {
        float closest = float.MaxValue;
        int knot = 0;
        t = 0f;
        on = river.Line[0];
        for (int i = 0; i + 1 < river.Line.Count; i++)
        {
            Vector2 a = river.Line[i], along = river.Line[i + 1] - a;
            float share = Mathf.Clamp01(Vector2.Dot(at - a, along) / Mathf.Max(1e-4f, along.sqrMagnitude));
            float squared = (a + along * share - at).sqrMagnitude;
            if (squared < closest)
            {
                closest = squared;
                knot = i;
                t = share;
                on = a + along * share;
            }
        }

        return knot;
    }

    // Each ford broad and as shallow on both its shoulders as in its middle, right where the way runs, and the river its own again beyond:
    // the river's other knots near it are taken out, but for its ends, its falls' and other fords'. Last of all: the knots move, and the
    // crossings were found on the line without them.
    private void ShapeFords()
    {
        foreach (WaterCrossing crossing in WaterCrossings)
        {
            if (crossing.Kind == CrossingKind.Ford)
            {
                ShapeFord(Rivers[crossing.River], crossing.At);
            }
        }
    }

    private void ShapeFord(River river, Vector2 ford)
    {
        List<float> along = AlongLine(river.Line);
        int before = KnotBefore(river, ford, out float t, out _);
        float middle = Mathf.Lerp(along[before], along[before + 1], t), share = Mathf.Min(1f, FordDepth / river.Depth);
        var knots = new List<(float at, Vector2 point, float level, float width, float depth)>();
        for (int s = -1; s <= 1; s++)
        {
            float at = middle + s * FordShoulder;
            if (at < 0f || at > along[along.Count - 1])
            {
                continue;
            }

            int k = Mathf.Max(0, along.FindLastIndex(along.Count - 2, knot => knot <= at));
            float part = Mathf.InverseLerp(along[k], along[k + 1], at);
            knots.Add((at, Vector2.Lerp(river.Line[k], river.Line[k + 1], part), Mathf.Lerp(river.Levels[k], river.Levels[k + 1], part),
                       Mathf.Lerp(river.Widths[k], river.Widths[k + 1], part) * (s == 0 ? FordWidth : (1f + FordWidth) * 0.5f), share));
        }

        for (int k = 0; k < river.Line.Count; k++)
        {
            float apart = Mathf.Abs(along[k] - middle);
            Vector2 point = river.Line[k];
            bool stays = k == 0 || k == river.Line.Count - 1 || river.Depths[k] < 1f || Falls.Exists(fall => (fall - point).sqrMagnitude < (FallFar + 1f) * (FallFar + 1f));
            if (apart >= FordShoulder * 2f)
            {
                knots.Add((along[k], point, river.Levels[k], river.Widths[k], river.Depths[k]));
            }
            else if (stays)
            {
                // A knot that must stay takes the place of the ford's own beside it.
                knots.RemoveAll(knot => Mathf.Abs(knot.at - along[k]) < 2.5f && Mathf.Abs(knot.at - middle) > 0.1f);
                knots.Add((along[k], point, river.Levels[k], river.Widths[k], apart <= FordShoulder + 2.5f ? Mathf.Min(share, river.Depths[k]) : river.Depths[k]));
            }
        }

        knots.Sort((a, b) => a.at.CompareTo(b.at));
        river.Line = knots.ConvertAll(knot => knot.point);
        river.Levels = knots.ConvertAll(knot => knot.level);
        river.Widths = knots.ConvertAll(knot => knot.width);
        river.Depths = knots.ConvertAll(knot => knot.depth);
    }

    // Metres along a line at each of its knots.
    private static List<float> AlongLine(List<Vector2> line)
    {
        var along = new List<float> { 0f };
        for (int i = 1; i < line.Count; i++)
        {
            along.Add(along[i - 1] + Vector2.Distance(line[i - 1], line[i]));
        }

        return along;
    }
}
