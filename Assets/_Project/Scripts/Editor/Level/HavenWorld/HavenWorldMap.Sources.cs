using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// What leads on in the Haven's world (part of HavenWorldMap, in its own file; the progression plan of 2026-12-12): the known sources of
/// the raids' Traces, each where its land's recipe asks (by the road, at a ford, by the water, off the road), with nothing hostile near;
/// the high way beside the low, from a lookout back to the road further on; ways enough at each boundary stone to make it worth a
/// journey; and at each fork of a road a mark, with a sign a little before it, so a choice is seen before it has to be made. It draws
/// from a random row of its own, so a source asked for moves nothing that was placed before it.
/// </summary>
public sealed partial class HavenWorldMap
{
    /// <summary>Metres round a source where no creature zone lies.</summary>
    public const float SourceCalm = 60f;
    private const float RoadSample = 4f;
    // A source nearer its road than this is stepped aside to; further off it gets a path.
    private const float StepAside = 14f;

    /// <summary>A known source of a raid's Trace.</summary>
    public sealed class Source
    {
        public WorldTraceSource Rule;
        public int Land;
        public Vector2 At;
        /// <summary>The bearing it faces (to its road).</summary>
        public float Turn;
        /// <summary>Metres along the roads from where they come into its land, and from where they leave the Haven.</summary>
        public float Into, FromHome;
    }

    /// <summary>Where a way leaves a trunk road.</summary>
    public sealed class Fork
    {
        public Vector2 At;
        public int Land;
        /// <summary>The bearings of the ways from it.</summary>
        public readonly List<float> Arms = new List<float>();
        /// <summary>It has its mark, or a boundary stone stands at it.</summary>
        public bool Marked;
    }

    /// <summary>A fork's mark, or (Fore) the sign before it: Kind indexes the land's Fork Marks or Fore Signs.</summary>
    public sealed class WaySign
    {
        public int Kind, Land;
        public bool Fore;
        public Vector2 At;
        public float Turn;
    }

    private struct RoadPoint
    {
        public Vector2 At, Along;
        public int Way, Land;
        public float Into, FromHome;
    }

    public readonly List<Source> Sources = new List<Source>();
    /// <summary>The sources no spot was found for, in words.</summary>
    public readonly List<string> SourceProblems = new List<string>();
    public readonly List<Fork> Forks = new List<Fork>();
    public readonly List<WaySign> Signs = new List<WaySign>();

    private System.Random leading;

    private float Leading(float min, float max) => min + (float)leading.NextDouble() * (max - min);

    // ------------------------------------------------------------------ the sources

    private void PlaceSources()
    {
        leading = new System.Random(Seed * 31 + 17);
        List<RoadPoint> roads = RoadPoints();
        // The roads in ring order, and each land's sources as its recipe lists them: the first Traces take the nearest spots.
        for (int land = 0; land < Recipe.lands.Count; land++)
        {
            List<RoadPoint> own = roads.Where(point => point.Land == land).ToList();
            foreach (WorldTraceSource rule in Recipe.lands[land].sources)
            {
                if (rule == null || rule.trace == null)
                {
                    continue;
                }

                if (!PlaceSource(rule, land, own.Where(point => InBand(rule.into, point.Into)).ToList()))
                {
                    bool elsewhere = rule.into.y > 0f && PlaceSource(rule, land, own);
                    SourceProblems.Add($"{rule.name} ({rule.trace.DisplayName}) in {Recipe.lands[land].name}: no spot {rule.spot}" +
                                       (rule.into.y > 0f ? $" {rule.into.x:0}-{rule.into.y:0} m into the land" : "") + (elsewhere ? ", stands elsewhere along its roads" : ""));
                }
            }
        }
    }

    private static bool InBand(Vector2 band, float value) => band.y <= 0f || (value >= band.x && value <= band.y);

    private bool PlaceSource(WorldTraceSource rule, int land, List<RoadPoint> roads)
    {
        if (roads.Count == 0)
        {
            return false;
        }

        if (rule.spot == WorldSourceSpot.AtAFord)
        {
            // The first ford along the road, on either bank.
            var fords = WaterCrossings.Where(crossing => crossing.Kind == CrossingKind.Ford)
                .Select(crossing => (crossing, road: roads.OrderBy(point => (point.At - crossing.At).sqrMagnitude).First()))
                .Where(ford => Vector2.Distance(ford.road.At, ford.crossing.At) < 40f).OrderBy(ford => ford.road.Into);
            foreach ((WaterCrossing crossing, RoadPoint road) in fords)
            {
                for (int tries = 0; tries < 60; tries++)
                {
                    Vector2 at = crossing.At + HavenWorldPlan.Dir(Leading(0f, 360f)) * (crossing.Width * 0.5f + Leading(rule.away.x, rule.away.y));
                    if (SourceFits(at, land))
                    {
                        AddSource(rule, land, at, road);
                        return true;
                    }
                }
            }

            return false;
        }

        for (int tries = 0; tries < 600; tries++)
        {
            RoadPoint road = roads[leading.Next(roads.Count)];
            Vector2 side = Vector2.Perpendicular(road.Along) * (leading.Next(2) == 0 ? 1f : -1f);
            float off = rule.spot == WorldSourceSpot.ByTheWater ? Leading(8f, 220f) : Leading(rule.away.x, rule.away.y);
            Vector2 at = road.At + (Vector2)(Quaternion.Euler(0f, 0f, rule.spot == WorldSourceSpot.ByTheRoad ? 0f : Leading(-40f, 40f)) * side) * off;
            if (rule.spot == WorldSourceSpot.ByTheWater)
            {
                float water = WaterDistance(at);
                if (water < rule.away.x || water > rule.away.y)
                {
                    continue;
                }
            }

            // Off the road means off every way, or it would only be another thing by the road.
            if (SourceFits(at, land) && (rule.spot != WorldSourceSpot.OffTheRoad || !NearWays(at, rule.away.x * 0.6f)))
            {
                AddSource(rule, land, at, road);
                return true;
            }
        }

        return false;
    }

    private void AddSource(WorldTraceSource rule, int land, Vector2 at, RoadPoint road) =>
        Sources.Add(new Source { Rule = rule, Land = land, At = at, Turn = HavenWorldPlan.BearingOf(road.At - at), Into = road.Into, FromHome = road.FromHome });

    // Its whole circle of calm must be free of lairs: what prowls is placed after, and keeps off (ZoneFits).
    private bool SourceFits(Vector2 at, int land) =>
        LandOf(at) == land && KeepWeight(at) <= 0f && Playable(at, 12f) && Reachable(at) && CliffDistance(at) >= 6f && WaterDistance(at) >= 3.5f
        && !NearWays(at, Recipe.roadWidth * 0.5f + 2.5f)
        && !Places.Exists(place => Vector2.Distance(place.At, at) < place.Rule.clearing + 25f)
        && !Stones.Exists(stone => (stone.at - at).sqrMagnitude < 30f * 30f)
        && !Sources.Exists(source => (source.At - at).sqrMagnitude < 120f * 120f)
        && !Glades.Exists(glade => Vector2.Distance(glade.Centre, at) < glade.Radius + (glade.Kind == HavenWorldPlan.GladeKind.Lair ? SourceCalm : 6f));

    // Points along the trunk roads with how far each is into its land and from the Haven. A road starts on one laid before it, or where
    // a Haven road leaves the keep mask.
    private List<RoadPoint> RoadPoints()
    {
        var points = new List<RoadPoint>();
        for (int w = 0; w < Ways.Count; w++)
        {
            if (WayKinds[w] != WayKind.Road)
            {
                continue;
            }

            List<Vector2> line = Ways[w];
            float fromHome = line[0].magnitude, into = 0f;
            int land = -2;
            if (points.Count > 0)
            {
                RoadPoint start = points.OrderBy(point => (point.At - line[0]).sqrMagnitude).First();
                if (Vector2.Distance(start.At, line[0]) < RoadSample * 2f)
                {
                    (fromHome, into, land) = (start.FromHome, start.Into, start.Land);
                }
            }

            var own = new List<RoadPoint>();
            for (int i = 0; i + 1 < line.Count; i++)
            {
                float length = Vector2.Distance(line[i], line[i + 1]);
                Vector2 along = (line[i + 1] - line[i]) / Mathf.Max(length, 0.001f);
                for (float d = 0f; d < length; d += RoadSample)
                {
                    Vector2 at = line[i] + along * d;
                    float step = Mathf.Min(RoadSample, length - d);
                    int here = LandOf(at);
                    into = here == land ? into : 0f;
                    land = here;
                    if (KeepWeight(at) <= 0f)
                    {
                        own.Add(new RoadPoint { At = at, Along = along, Way = w, Land = here, Into = into, FromHome = fromHome });
                    }

                    into += step;
                    fromHome += step;
                }
            }

            points.AddRange(own);
        }

        return points;
    }

    // A path to each source that does not stand by a way already.
    private void LinkSources()
    {
        foreach (Source source in Sources)
        {
            if (!NearWays(source.At, StepAside))
            {
                Link(source.At, WayKind.Spur);
            }
        }
    }

    // ------------------------------------------------------------------ the high way, and the stones' ways

    // From each high place a second way back to a road further on: up by the lookout or along by the road, and both arrive.
    private void LinkHighPlaces()
    {
        if (Recipe.highWay.y <= 0f)
        {
            return;
        }

        List<RoadPoint> roads = RoadPoints();
        for (int p = 0; p < Places.Count; p++)
        {
            HavenWorldPlan.Poi place = Places[p];
            if (!place.Rule.high || roads.Count == 0)
            {
                continue;
            }

            // Where its first way leaves the road: the road point nearest the way's start.
            int spur = Enumerable.Range(0, Ways.Count).Where(w => WayKinds[w] == WayKind.Spur && Vector2.Distance(Ways[w][Ways[w].Count - 1], place.At) < 2f)
                .DefaultIfEmpty(-1).First();
            if (spur < 0)
            {
                continue;
            }

            RoadPoint start = roads.OrderBy(point => (point.At - Ways[spur][0]).sqrMagnitude).First();
            if (Vector2.Distance(start.At, Ways[spur][0]) > RoadSample * 2f)
            {
                continue; // it leaves another path, not a road
            }

            foreach (RoadPoint end in roads.Where(point => point.Way == start.Way && point.Land == start.Land && WaterDistance(point.At) > 4f
                                                           && InBand(Recipe.highWay, Mathf.Abs(point.FromHome - start.FromHome)))
                                           .Where((_, i) => i % 5 == 0).OrderBy(point => (point.At - place.At).sqrMagnitude).Take(4))
            {
                List<Vector2> line = RouteNear(place.At, end.At);
                if (line != null && LengthOf(line) < 2.4f * Vector2.Distance(place.At, end.At) && !HugsAWay(line))
                {
                    Ways.Add(line);
                    WayKinds.Add(WayKind.Spur);
                    break;
                }
            }
        }
    }

    // Each boundary stone gets paths on to the nearest glades, places and sources until enough ways meet there, each in a direction of its own.
    private void LinkStones()
    {
        foreach ((int land, Vector2 stone) in Stones)
        {
            List<Vector2> ends = Glades.Select(glade => glade.Centre).Concat(Places.Select(place => place.At)).Concat(Sources.Select(source => source.At))
                .Where(end => LandOf(end) == land && Vector2.Distance(end, stone) < 320f).OrderBy(end => (end - stone).sqrMagnitude).ToList();
            foreach (Vector2 end in ends)
            {
                List<float> arms = ArmsAt(stone, 10f);
                if (arms.Count >= Recipe.waysAtStone)
                {
                    break;
                }

                List<Vector2> line = RouteNear(stone, end);
                if (line == null || HugsAWay(line))
                {
                    continue;
                }

                float bearing = HavenWorldPlan.BearingOf(PointAlong(line, 12f) - stone);
                if (arms.TrueForAll(arm => Mathf.Abs(Mathf.DeltaAngle(arm, bearing)) >= 40f))
                {
                    Ways.Add(line);
                    WayKinds.Add(WayKind.Trail);
                }
            }
        }
    }

    // A line that runs beside a way already there for more than a third of its length is no second way.
    private bool HugsAWay(List<Vector2> line)
    {
        int near = 0, all = 0;
        float length = LengthOf(line);
        for (float d = 12f; d < length - 12f; d += 6f)
        {
            all++;
            near += NearWays(PointAlong(line, d), 6f) ? 1 : 0;
        }

        return all > 0 && near * 3 > all;
    }

    // The point some metres along a line from its start (its end when it is shorter).
    private static Vector2 PointAlong(List<Vector2> line, float metres)
    {
        for (int i = 0; i + 1 < line.Count; i++)
        {
            float length = Vector2.Distance(line[i], line[i + 1]);
            if (metres <= length)
            {
                return Vector2.Lerp(line[i], line[i + 1], metres / Mathf.Max(length, 0.001f));
            }

            metres -= length;
        }

        return line[line.Count - 1];
    }

    // Metres along a line to its point nearest another, and how far apart they are.
    private static float NearestAlong(List<Vector2> line, Vector2 point, out float distance)
    {
        float best = 0f, walked = 0f;
        distance = float.MaxValue;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            Vector2 along = line[i + 1] - line[i];
            float length = along.magnitude;
            float t = length > 0.001f ? Mathf.Clamp01(Vector2.Dot(point - line[i], along) / (length * length)) : 0f;
            float away = Vector2.Distance(line[i] + along * t, point);
            if (away < distance)
            {
                distance = away;
                best = walked + length * t;
            }

            walked += length;
        }

        return best;
    }

    // The bearings of the ways from a point, measured some metres out; ways that leave it side by side (within 25 degrees) are one.
    private List<float> ArmsAt(Vector2 point, float reach)
    {
        var arms = new List<float>();
        foreach (List<Vector2> way in Ways)
        {
            float at = NearestAlong(way, point, out float distance);
            if (distance > 4f)
            {
                continue;
            }

            float length = LengthOf(way);
            foreach (float d in new[] { at - reach, at + reach })
            {
                if (d < 0f || d > length)
                {
                    continue;
                }

                float bearing = HavenWorldPlan.BearingOf(PointAlong(way, d) - point);
                if (arms.TrueForAll(arm => Mathf.Abs(Mathf.DeltaAngle(arm, bearing)) > 25f))
                {
                    arms.Add(bearing);
                }
            }
        }

        return arms;
    }

    /// <summary>How many ways meet at a point.</summary>
    public int WaysAt(Vector2 point) => ArmsAt(point, 10f).Count;

    // ------------------------------------------------------------------ the forks

    // Where a road or a spur leaves or joins a trunk road (a trail to a glade stays a find of the player's own): a mark in the widest gap
    // between the ways, and on each side of it along the road a sign a little before, on the side the branch leaves by.
    private void MarkForks()
    {
        for (int w = 0; w < Ways.Count; w++)
        {
            if (WayKinds[w] != WayKind.Road && WayKinds[w] != WayKind.Spur)
            {
                continue;
            }

            foreach (bool first in new[] { true, false })
            {
                Vector2 at = first ? Ways[w][0] : Ways[w][Ways[w].Count - 1];
                int road = Enumerable.Range(0, Ways.Count).Where(o => o != w && WayKinds[o] == WayKind.Road && HavenWorldPlan.NearLine(Ways[o], at, 3f)).DefaultIfEmpty(-1).First();
                if (road < 0 || KeepWeight(at) > 0f || Land(LandOf(at)) == null || Forks.Exists(fork => (fork.At - at).sqrMagnitude < 15f * 15f))
                {
                    continue;
                }

                var here = new Fork { At = at, Land = LandOf(at) };
                here.Arms.AddRange(ArmsAt(at, 9f));
                if (here.Arms.Count < 3)
                {
                    continue; // the way only goes on
                }

                Forks.Add(here);
            }
        }

        foreach (Fork fork in Forks)
        {
            WorldLand land = Land(fork.Land);
            fork.Marked = Stones.Exists(stone => (stone.at - fork.At).sqrMagnitude < 25f * 25f) || (land.forkMarks.Count > 0 && PlaceMark(fork, land));
        }

        foreach (Fork fork in Forks)
        {
            if (Land(fork.Land).foreSigns.Count > 0)
            {
                PlaceForeSigns(fork);
            }
        }
    }

    private bool PlaceMark(Fork fork, WorldLand land)
    {
        List<float> arms = fork.Arms.OrderBy(arm => arm).ToList();
        IEnumerable<(float middle, float gap)> gaps = arms.Select((arm, i) =>
        {
            float gap = i + 1 < arms.Count ? arms[i + 1] - arm : arms[0] + 360f - arm;
            return (arm + gap * 0.5f, gap);
        }).OrderByDescending(gap => gap.Item2);
        foreach ((float middle, float _) in gaps)
        {
            for (float off = 5f; off <= 9f; off += 1f)
            {
                Vector2 at = fork.At + HavenWorldPlan.Dir(middle) * off;
                if (SignFits(at))
                {
                    Signs.Add(new WaySign { Kind = leading.Next(land.forkMarks.Count), Land = fork.Land, At = at, Turn = HavenWorldPlan.BearingOf(fork.At - at) });
                    return true;
                }
            }
        }

        return false;
    }

    private void PlaceForeSigns(Fork fork)
    {
        for (int w = 0; w < Ways.Count; w++)
        {
            if (WayKinds[w] != WayKind.Road)
            {
                continue;
            }

            float joint = NearestAlong(Ways[w], fork.At, out float distance), length = LengthOf(Ways[w]);
            if (distance > 3f)
            {
                continue;
            }

            foreach (float direction in new[] { -1f, 1f })
            {
                for (float back = Recipe.foreSignDistance.x; back <= Recipe.foreSignDistance.y; back += 2.5f)
                {
                    float d = joint + direction * back;
                    if (d < 0f || d > length)
                    {
                        break;
                    }

                    Vector2 on = PointAlong(Ways[w], d), toFork = (fork.At - on).normalized, right = new Vector2(toFork.y, -toFork.x);
                    if (Forks.Exists(other => other != fork && (other.At - on).sqrMagnitude < 18f * 18f))
                    {
                        break; // another fork's mark stands there
                    }

                    // The side the branch leaves by: the arm that runs neither back nor straight on.
                    float ahead = HavenWorldPlan.BearingOf(toFork);
                    float branch = fork.Arms.OrderBy(arm => Mathf.Abs(Mathf.Abs(Mathf.DeltaAngle(ahead, arm)) - 90f)).First();
                    float side = Mathf.DeltaAngle(ahead, branch) >= 0f ? 1f : -1f;
                    Vector2 at = on + right * side * (Recipe.roadWidth * 0.5f + 2.2f);
                    if (SignFits(at))
                    {
                        int land = LandOf(at) >= 0 && Land(LandOf(at)).foreSigns.Count > 0 ? LandOf(at) : fork.Land;
                        Signs.Add(new WaySign { Kind = leading.Next(Land(land).foreSigns.Count), Land = land, Fore = true, At = at, Turn = HavenWorldPlan.BearingOf(on - at) });
                        break;
                    }
                }
            }
        }
    }

    private bool SignFits(Vector2 at) =>
        !NearWays(at, Recipe.roadWidth * 0.5f + 1.2f) && KeepWeight(at) <= 0f && Playable(at, 3f) && CliffDistance(at) >= 2.5f && WaterDistance(at) >= 2f
        && !Places.Exists(place => Vector2.Distance(place.At, at) < place.Rule.clearing)
        && !Sources.Exists(source => (source.At - at).sqrMagnitude < 25f)
        && !Signs.Exists(sign => (sign.At - at).sqrMagnitude < 36f);

    // ------------------------------------------------------------------ the measure

    // The longest stretch of trunk road in each land with no choice on it: no way that leaves or joins, no stone.
    private void MeasureChoices()
    {
        for (int w = 0; w < Ways.Count; w++)
        {
            if (WayKinds[w] != WayKind.Road)
            {
                continue;
            }

            float since = 0f, length = LengthOf(Ways[w]);
            for (float d = 0f; d < length; d += RoadSample)
            {
                Vector2 on = PointAlong(Ways[w], d);
                bool choice = Stones.Exists(stone => (stone.at - on).sqrMagnitude < 64f)
                              || Ways.Where((way, other) => other != w).Any(way => (way[0] - on).sqrMagnitude < 49f || (way[way.Count - 1] - on).sqrMagnitude < 49f);
                since = choice ? 0f : since + RoadSample;
                LandReport report = ReportAt(on);
                if (report != null)
                {
                    report.LongestWithoutChoice = Mathf.Max(report.LongestWithoutChoice, since);
                }
            }
        }
    }
}
