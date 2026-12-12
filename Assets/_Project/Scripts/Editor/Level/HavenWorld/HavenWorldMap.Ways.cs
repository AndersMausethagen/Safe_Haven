using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The ways of the Haven's world and what stands by them (part of HavenWorldMap, in its own file). The Haven's own paths inside the
/// keep mask are kept; its roads go on from where the mask ends as trunk roads, one to each stretch of a land in ring order, each from
/// the nearest road already laid, so they branch rather than run side by side, and each ends at the stretch's boundary stone. Each land
/// then gets its places (a spur to each), its glades (a trail to each, some a second to the next glade), its creatures (in the lairs
/// first, game in the open glades), its resources and the scenes beside its ways where a walk would pass nothing. Routes take the
/// cheapest way over the benches (LandTileRoute: steep ground dear, a cliff fifty times dearer), so they climb by the scrambles.
/// </summary>
public sealed partial class HavenWorldMap
{
    private const float RoadCell = 10f;
    private const float TrailCell = 5f;
    // Benches a stretch of land needs to get a stone and a road of its own: fewer is a corner of a land, reached from its neighbours.
    private const int StretchBenches = 4;
    // How deep in the keep mask a route may start: it leaves the mask within the 30 m round its ends that the mask does not bar.
    private const float KeepEscape = 20f;

    // Where the Haven's roads leave the keep mask: the trunk roads go on from there.
    private readonly List<Vector2> roadEnds = new List<Vector2>();
    // Where a land's roads on run out to: its At Road End places stand there.
    private readonly List<(int land, Vector2 at)> roadEndPlaces = new List<(int, Vector2)>();

    // The Haven's paths that lie inside the keep mask, whole; its roads up to where the mask ends.
    private void KeepHavenWays()
    {
        if (Haven == null)
        {
            return;
        }

        for (int p = 0; p < Haven.Paths.Count; p++)
        {
            List<Vector2> line = Haven.Paths[p];
            if (line.TrueForAll(point => KeepWeight(point) >= 0.999f))
            {
                Ways.Add(new List<Vector2>(line));
                WayKinds.Add(WayKind.Kept);
                continue;
            }

            if (Haven.PathKinds[p] != HavenWorldPlan.PathKind.Road || KeepWeight(line[0]) < 0.999f)
            {
                continue;
            }

            var kept = new List<Vector2> { line[0] };
            for (int i = 1; i < line.Count; i++)
            {
                if (KeepWeight(line[i]) >= 0.999f)
                {
                    kept.Add(line[i]);
                    continue;
                }

                // Where the mask ends between the last point inside and this one.
                Vector2 inside = line[i - 1], outside = line[i];
                for (int halve = 0; halve < 12; halve++)
                {
                    Vector2 middle = (inside + outside) * 0.5f;
                    if (KeepWeight(middle) >= 0.999f)
                    {
                        inside = middle;
                    }
                    else
                    {
                        outside = middle;
                    }
                }

                kept.Add(inside);
                roadEnds.Add(inside);
                break;
            }

            Ways.Add(kept);
            WayKinds.Add(WayKind.Kept);
        }
    }

    // A trunk road to each stretch of each land, nearest rings first.
    private void PlaceRoads()
    {
        var stretches = new List<(int land, Vector2 heart)>();
        var seen = new bool[Benches.Length];
        for (int k = 0; k < Benches.Length; k++)
        {
            int land = Benches[k].Land;
            if (seen[k] || land < 0 || land == HomeLand || !Usable(k))
            {
                continue;
            }

            // The benches of this land that hang together with this one.
            var stretch = new List<int>();
            var queue = new Queue<int>();
            seen[k] = true;
            queue.Enqueue(k);
            while (queue.Count > 0)
            {
                int bench = queue.Dequeue();
                stretch.Add(bench);
                foreach (Edge edge in Benches[bench].Edges)
                {
                    int other = edge.Other(bench);
                    if (!seen[other] && Benches[other].Land == land && Usable(other))
                    {
                        seen[other] = true;
                        queue.Enqueue(other);
                    }
                }
            }

            // The kept ground cuts the Haven's parts small: each still has its stone.
            if (stretch.Count >= StretchBenches || OfTheHaven(land))
            {
                stretches.Add((land, Heart(stretch)));
            }
        }

        // A part of the Haven is one region with one stone, however the kept ground cuts it: where it stands today or as near as there is
        // room, unless that stone is kept.
        foreach (int part in stretches.Select(stretch => stretch.land).Distinct().Where(OfTheHaven).ToList())
        {
            Vector2 heart = StoneSpot(part) ?? stretches.First(stretch => stretch.land == part).heart;
            stretches.RemoveAll(stretch => stretch.land == part);
            if (!StoneKept(part))
            {
                stretches.Add((part, heart));
            }
        }

        foreach ((int land, Vector2 heart) in stretches.OrderBy(s => Land(s.land).ring).ThenBy(s => s.heart.magnitude))
        {
            Vector2 from = NearestOnRoads(heart);
            List<Vector2> line = Route(from, heart, Bounds, RoadCell, 20f, 12f);
            if (line != null)
            {
                Ways.Add(line);
                WayKinds.Add(WayKind.Road);
                Stones.Add((land, heart));
            }
        }

        for (int land = 0; land < Recipe.lands.Count; land++)
        {
            for (int n = 0; n < Recipe.lands[land].roadsOn; n++)
            {
                RoadOn(land);
            }
        }
    }

    // A road on to the roomy bench of a land farthest from its roads, ending at the edge of the place that will stand there.
    private void RoadOn(int land)
    {
        const float far = 250f, room = 9f;
        Vector2 From(Vector2 at) => NearestOnRoads(at, on => LandOf(on) == land && !roadEndPlaces.Exists(end => (end.at - on).sqrMagnitude < 80f * 80f));
        foreach (Vector2 end in BenchesOf(land).Select(BenchMiddle).Where(at => CliffDistance(at) >= 16f && WaterDistance(at) >= 18f && Playable(at, 40f))
                     .Select(at => (at, away: Vector2.Distance(at, From(at)))).Where(bench => bench.away >= far)
                     .OrderByDescending(bench => bench.away).Take(6).Select(bench => bench.at))
        {
            List<Vector2> line = Route(From(end), end, Bounds, RoadCell, 20f, 12f);
            if (line == null)
            {
                continue;
            }

            while (line.Count > 2 && Vector2.Distance(line[line.Count - 2], end) < room)
            {
                line.RemoveAt(line.Count - 1);
            }

            line[line.Count - 1] = Vector2.MoveTowards(end, line[line.Count - 2], room);
            Ways.Add(line);
            WayKinds.Add(WayKind.Road);
            roadEndPlaces.Add((land, end));
            return;
        }
    }

    private bool Usable(int bench)
    {
        Vector2 middle = BenchMiddle(bench);
        return KeepWeight(middle) <= 0f && Playable(middle, 20f);
    }

    // The middle of a stretch: the bench nearest its centre that is no glade and has room from its cliffs and water.
    private Vector2 Heart(List<int> stretch)
    {
        Vector2 centre = Vector2.zero;
        foreach (int bench in stretch)
        {
            centre += BenchMiddle(bench);
        }

        centre /= stretch.Count;
        IEnumerable<int> roomy = stretch.Where(bench => !Benches[bench].Glade && CliffDistance(BenchMiddle(bench)) >= 12f && WaterDistance(BenchMiddle(bench)) >= 14f);
        IEnumerable<int> dry = stretch.Where(bench => WaterDistance(BenchMiddle(bench)) >= 8f);
        IEnumerable<int> pool = roomy.Any() ? roomy : dry.Any() ? dry : stretch;
        return BenchMiddle(pool.OrderBy(bench => (BenchMiddle(bench) - centre).sqrMagnitude).First());
    }

    // The nearest point to start a trunk road from: the end of a Haven road or a point on a trunk road. When no Haven road leaves the
    // mask (a keep radius past the roads' ends), a kept path near the mask's edge; the portal when there is none.
    private Vector2 NearestOnRoads(Vector2 point, System.Func<Vector2, bool> fits = null)
    {
        Vector2 best = Vector2.zero;
        float closest = float.MaxValue;
        foreach (Vector2 end in roadEnds)
        {
            if ((end - point).sqrMagnitude < closest && (fits == null || fits(end)))
            {
                closest = (end - point).sqrMagnitude;
                best = end;
            }
        }

        for (int w = 0; w < Ways.Count; w++)
        {
            if (WayKinds[w] == WayKind.Road || (roadEnds.Count == 0 && WayKinds[w] == WayKind.Kept))
            {
                ClosestOn(Ways[w], point, on => GridKeepDepth(on) <= KeepEscape && (fits == null || fits(on)), ref best, ref closest);
            }
        }

        return best;
    }

    // The nearest point to start a spur or trail from: on a way, in the given land (any: -1), never in a river it crosses (on a bridge's
    // deck), and never deeper in the keep mask than a route leaves. Its distance is float.MaxValue when there is none.
    private Vector2 NearestOnWays(Vector2 point, int land, out float distance)
    {
        Vector2 best = point;
        float closest = float.MaxValue;
        foreach (List<Vector2> way in Ways)
        {
            ClosestOn(way, point, on => GridKeepDepth(on) <= KeepEscape && (land < 0 || LandOf(on) == land) && WaterDistance(on) > 2f, ref best, ref closest);
        }

        distance = closest < float.MaxValue ? Mathf.Sqrt(closest) : float.MaxValue;
        return best;
    }

    // The point of a line nearest a point, where it is nearer than the best so far and fits; the test runs only on such a point.
    private static void ClosestOn(List<Vector2> line, Vector2 point, System.Func<Vector2, bool> fits, ref Vector2 best, ref float closestSquared)
    {
        for (int i = 0; i < line.Count; i++)
        {
            Vector2 on = line[i];
            if (i + 1 < line.Count)
            {
                Vector2 along = line[i + 1] - line[i];
                float t = along.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(point - line[i], along) / along.sqrMagnitude) : 0f;
                on = line[i] + along * t;
            }

            float squared = (on - point).sqrMagnitude;
            if (squared < closestSquared && fits(on))
            {
                closestSquared = squared;
                best = on;
            }
        }
    }

    private bool NearWays(Vector2 point, float within) => HavenWorldPlan.Near(Ways, point, within);

    // The cheapest way between two points over the benches, inside the forest wall and round the Haven's kept ground (the ends may lie
    // in it), within some bounds; with keepToLands never up a border's cliff but at a crossing. Null when they do not meet.
    private List<Vector2> Route(Vector2 from, Vector2 to, Rect bounds, float cell, float spacing, float margin, bool keepToLands = false)
    {
        bounds = Rect.MinMaxRect(Mathf.Max(bounds.xMin, Bounds.xMin), Mathf.Max(bounds.yMin, Bounds.yMin),
                                 Mathf.Min(bounds.xMax, Bounds.xMax), Mathf.Min(bounds.yMax, Bounds.yMax));
        List<Vector2> line = LandTileRoute.Find(GridHeight, bounds, from, to, cell, 0.4f, spacing,
            point => !GridPlayable(point, margin) || InLake(point) || (keepToLands && GridBorderCliff(point))
                     || (GridKeep(point) >= 0.999f && (point - from).sqrMagnitude > 900f && (point - to).sqrMagnitude > 900f),
            Rivers.Count > 0 ? point => WaterCost(point, cell) : (System.Func<Vector2, float>)null);
        if (line != null)
        {
            KeepOffLakes(line, Recipe.roadWidth * 0.5f + 2.5f);
        }

        return line;
    }

    // A spur or trail between two points near each other, within a box round them (wider when the first finds no way). It climbs a
    // border only at a crossing: the trunk roads alone choose where the lands meet.
    private List<Vector2> RouteNear(Vector2 from, Vector2 to)
    {
        foreach (float room in new[] { 60f, 160f })
        {
            Rect box = Rect.MinMaxRect(Mathf.Min(from.x, to.x) - room, Mathf.Min(from.y, to.y) - room, Mathf.Max(from.x, to.x) + room, Mathf.Max(from.y, to.y) + room);
            List<Vector2> line = Route(from, to, box, TrailCell, 12f, 6f, keepToLands: true);
            if (line != null)
            {
                return line;
            }
        }

        return null;
    }

    // Each land's places, on ground that can be walked to, room round each, never on a cliff.
    private void PlacePlaces()
    {
        for (int land = 0; land < Recipe.lands.Count; land++)
        {
            List<int> benches = BenchesOf(land);
            if (benches.Count == 0)
            {
                continue;
            }

            foreach (HavenPointOfInterest rule in Recipe.lands[land].places)
            {
                int top = Recipe.lands[land].firstLevel + Recipe.lands[land].levels - 1;
                for (int n = 0; rule != null && n < rule.count; n++)
                {
                    int end = rule.atRoadEnd ? roadEndPlaces.FindIndex(road => road.land == land && !Places.Exists(place => (place.At - road.at).sqrMagnitude < 1f)) : -1;
                    if (end >= 0)
                    {
                        Vector2 at = roadEndPlaces[end].at;
                        Places.Add(new HavenWorldPlan.Poi { Rule = rule, At = at, Turn = Range(0f, 360f), Land = Height(at) });
                        PlaceLands.Add(land);
                        continue;
                    }

                    for (int tries = 0; tries < 200; tries++)
                    {
                        Vector2 at = rule.onShore ? ByALake(land, rule.clearing + 7f) : BenchMiddle(benches[random.Next(benches.Count)]) + Random2(Recipe.cellSpacing * 0.3f);
                        // A high place looks for the land's top bench first, then takes any.
                        if ((!rule.high || tries >= 140 || Level(at) >= top) && PlaceFits(rule, land, at))
                        {
                            Places.Add(new HavenWorldPlan.Poi { Rule = rule, At = at, Turn = Range(0f, 360f), Land = Height(at) });
                            PlaceLands.Add(land);
                            break;
                        }
                    }
                }
            }
        }
    }

    // A point some metres out from the shore of one of a land's lakes; the portal (where nothing fits) when it has none.
    private Vector2 ByALake(int land, float off)
    {
        List<Lake> lakes = Lakes.Where(lake => lake.Land == land && !lake.Spring && lake.Shore.Count > 0).ToList();
        if (lakes.Count == 0)
        {
            return Vector2.zero;
        }

        Lake by = lakes[random.Next(lakes.Count)];
        Vector2 shore = by.Shore[random.Next(by.Shore.Count)];
        return shore + (shore - by.Centre).normalized * off;
    }

    private bool PlaceFits(HavenPointOfInterest rule, int land, Vector2 at, float spacing = 90f, bool anywhere = false) =>
        LandOf(at) == land && KeepWeight(at) <= 0f && Playable(at, rule.clearing + 12f) && (anywhere || InBand(rule.distance, at)) && Reachable(at)
        && CliffDistance(at) >= rule.clearing + 4f && WaterDistance(at) >= rule.clearing + 5f && !NearWays(at, rule.clearing + 6f)
        && !Places.Exists(other => (other.At - at).sqrMagnitude < spacing * spacing)
        && !Stones.Exists(stone => (stone.at - at).sqrMagnitude < 40f * 40f);

    private static bool InBand(Vector2 distance, Vector2 at) => distance.y <= 0f || (at.magnitude >= distance.x && at.magnitude <= distance.y);

    // The benches of a land that are not in the keep mask.
    private List<int> BenchesOf(int land)
    {
        var list = new List<int>();
        for (int k = 0; k < Benches.Length; k++)
        {
            if (Benches[k].Land == land && Usable(k))
            {
                list.Add(k);
            }
        }

        return list;
    }

    private Vector2 Random2(float radius) => HavenWorldPlan.Dir(Range(0f, 360f)) * Mathf.Sqrt(Range(0f, 1f)) * radius;

    // A glade on each glade bench that can be walked to, on its flat middle (beside the water where some lies there), clear of the places
    // and stones.
    private void PlaceGlades()
    {
        for (int k = 0; k < Benches.Length; k++)
        {
            if (!Benches[k].Glade || Benches[k].Land < 0)
            {
                continue;
            }

            Vector2 centre = BesideWater(BenchMiddle(k), Benches[k].Level);
            float radius = Range(Recipe.gladeRadius.x, Recipe.gladeRadius.y);
            radius = Mathf.Min(radius, Mathf.Min(CliffDistance(centre) * 0.9f, WaterDistance(centre) - 3f));
            if (radius < Recipe.gladeRadius.x * 0.7f || KeepWeight(centre) > 0f || !Playable(centre, radius + 10f) || !Reachable(centre)
                || Places.Exists(place => Vector2.Distance(place.At, centre) < place.Rule.clearing + radius + 20f)
                || Stones.Exists(stone => Vector2.Distance(stone.at, centre) < radius + 20f))
            {
                continue;
            }

            Glades.Add(NewGlade(centre, radius));
        }
    }

    private HavenWorldPlan.Glade NewGlade(Vector2 centre, float radius)
    {
        float roll = Range(0f, 1f);
        var glade = new HavenWorldPlan.Glade
        {
            Centre = centre,
            Radius = radius,
            Kind = roll < 0.35f ? HavenWorldPlan.GladeKind.Meadow : roll < 0.55f ? HavenWorldPlan.GladeKind.Rocky : roll < 0.8f ? HavenWorldPlan.GladeKind.Lair : HavenWorldPlan.GladeKind.Wet,
            Wobble = new float[8],
        };
        for (int i = 0; i < glade.Wobble.Length; i++)
        {
            glade.Wobble[i] = Range(0.75f, 1.15f);
        }

        return glade;
    }

    // The point of a bench with the most room from its cliffs and its water; its middle when no water is near.
    private Vector2 BesideWater(Vector2 middle, int level)
    {
        float Room(Vector2 point) => Mathf.Min(CliffDistance(point) * 0.9f, WaterDistance(point) - 3f);
        if (WaterDistance(middle) >= Recipe.gladeRadius.y + 3f)
        {
            return middle;
        }

        Vector2 best = middle;
        float most = Room(middle);
        for (int i = 0; i < 24; i++)
        {
            Vector2 at = middle + HavenWorldPlan.Dir(i * 30f) * Recipe.cellSpacing * (i < 12 ? 0.18f : 0.32f);
            float room = Level(at) == level ? Room(at) : 0f;
            if (room > most)
            {
                most = room;
                best = at;
            }
        }

        return best;
    }

    // A spur to each place and a trail to each glade from the nearest way; some glades a second trail on to the next glade.
    private void LinkPlaces()
    {
        foreach (HavenWorldPlan.Poi place in Places)
        {
            // Today's stones at a road's end keep a road to them.
            Link(place.At, place.Rule.atRoadEnd && Todays.ContainsKey(place) ? WayKind.Road : WayKind.Spur);
        }

        foreach (HavenWorldPlan.Glade glade in Glades)
        {
            if (!NearWays(glade.Centre, glade.Radius * 0.8f))
            {
                Link(glade.Centre, WayKind.Trail);
            }
        }

        foreach (HavenWorldPlan.Glade glade in Glades)
        {
            if (Range(0f, 1f) >= Recipe.gladeLinks)
            {
                continue;
            }

            int land = LandOf(glade.Centre);
            HavenWorldPlan.Glade next = Glades.Where(other => other != glade && Vector2.Distance(other.Centre, glade.Centre) < 260f && LandOf(other.Centre) == land)
                                              .OrderBy(other => (other.Centre - glade.Centre).sqrMagnitude).FirstOrDefault();
            if (next != null && !TrailBetween(glade, next))
            {
                List<Vector2> line = RouteNear(glade.Centre, next.Centre);
                if (line != null)
                {
                    Ways.Add(line);
                    WayKinds.Add(WayKind.Trail);
                }
            }
        }
    }

    // A way to a point from the nearest way of its own land, else from the nearest of any land (over a crossing, if one is near).
    private void Link(Vector2 to, WayKind kind)
    {
        foreach (int land in new[] { LandOf(to), -1 })
        {
            Vector2 from = NearestOnWays(to, land, out float distance);
            if (distance < 4f)
            {
                return;
            }

            List<Vector2> line = distance < float.MaxValue ? RouteNear(from, to) : null;
            if (line != null)
            {
                Ways.Add(line);
                WayKinds.Add(kind);
                return;
            }
        }
    }

    // True when a trail already runs from one glade to the other.
    private bool TrailBetween(HavenWorldPlan.Glade a, HavenWorldPlan.Glade b) =>
        Ways.Exists(way => (Vector2.Distance(way[0], a.Centre) < a.Radius && Vector2.Distance(way[way.Count - 1], b.Centre) < b.Radius)
                           || (Vector2.Distance(way[0], b.Centre) < b.Radius && Vector2.Distance(way[way.Count - 1], a.Centre) < a.Radius));

    // Each land's creatures: hostile ones in its lairs first, game in its open glades, the rest on its benches.
    private void PlaceZones()
    {
        for (int land = 0; land < Recipe.lands.Count; land++)
        {
            List<int> benches = BenchesOf(land);
            foreach (HavenCreatureBand band in Recipe.lands[land].creatures)
            {
                if (band == null || band.bogOnly || benches.Count == 0)
                {
                    continue;
                }

                for (int z = 0; z < band.zones; z++)
                {
                    HavenWorldPlan.Glade glade = Glades.FirstOrDefault(g => !g.HasZone && LandOf(g.Centre) == land && InBand(band.distance, g.Centre)
                                                                           && (band.peaceful ? g.Kind == HavenWorldPlan.GladeKind.Meadow || g.Kind == HavenWorldPlan.GladeKind.Wet
                                                                                             : g.Kind == HavenWorldPlan.GladeKind.Lair)
                                                                           && ZoneFits(g.Centre, land, band));
                    if (glade != null)
                    {
                        glade.HasZone = true;
                        glade.HasGame = band.peaceful;
                        Zones.Add(new HavenWorldPlan.Zone { Band = band, At = glade.Centre, Radius = Mathf.Min(glade.Radius * 0.8f, Range(10f, 16f)), Glade = glade });
                        continue;
                    }

                    for (int tries = 0; tries < 400; tries++)
                    {
                        Vector2 at = BenchMiddle(benches[random.Next(benches.Count)]) + Random2(Recipe.cellSpacing * 0.4f);
                        if (ZoneFits(at, land, band))
                        {
                            Zones.Add(new HavenWorldPlan.Zone { Band = band, At = at, Radius = Range(10f, 16f) });
                            break;
                        }
                    }
                }
            }
        }
    }

    private bool ZoneFits(Vector2 at, int land, HavenCreatureBand band) =>
        LandOf(at) == land && KeepWeight(at) <= 0f && Playable(at, 20f) && InBand(band.distance, at) && Reachable(at) && CliffDistance(at) >= 8f && WaterDistance(at) >= 6f
        && !Zones.Exists(zone => (zone.At - at).sqrMagnitude < 70f * 70f)
        && !Places.Exists(place => Vector2.Distance(place.At, at) < place.Rule.clearing + 20f)
        && !Sources.Exists(source => (source.At - at).sqrMagnitude < SourceCalm * SourceCalm)
        && !Stones.Exists(stone => (stone.at - at).sqrMagnitude < 50f * 50f);

    // Each land's resources, in clusters off the ways.
    private void PlaceNodes()
    {
        for (int land = 0; land < Recipe.lands.Count; land++)
        {
            List<int> benches = BenchesOf(land);
            WorldLand rules = Recipe.lands[land];
            foreach (HavenResourceBand band in rules.resources)
            {
                if (band == null || band.bogOnly || benches.Count == 0)
                {
                    continue;
                }

                // Mountain ore keeps to the land's upper benches.
                List<int> pool = band.mountainOnly ? benches.Where(k => Benches[k].Level >= rules.firstLevel + rules.levels / 2).ToList() : benches;
                for (int c = 0; c < band.clusters && pool.Count > 0; c++)
                {
                    for (int tries = 0; tries < 60; tries++)
                    {
                        Vector2 centre = BenchMiddle(pool[random.Next(pool.Count)]) + Random2(Recipe.cellSpacing * 0.35f);
                        if (!NodeFits(centre, land, band.distance))
                        {
                            continue;
                        }

                        AddCluster(band, centre, land);
                        break;
                    }
                }
            }
        }
    }

    // A band's points round a spot that fits.
    private void AddCluster(HavenResourceBand band, Vector2 centre, int land)
    {
        int count = random.Next(band.perCluster.x, Mathf.Max(band.perCluster.x, band.perCluster.y) + 1);
        for (int n = 0; n < count; n++)
        {
            Vector2 at = n == 0 ? centre : centre + Random2(8f);
            if (n == 0 || (NodeFits(at, land, band.distance) && !Nodes.Exists(node => (node.At - at).sqrMagnitude < 9f)))
            {
                Nodes.Add(new HavenWorldPlan.Node { Band = band, At = at });
            }
        }
    }

    private bool NodeFits(Vector2 at, int land, Vector2 distance) =>
        LandOf(at) == land && KeepWeight(at) <= 0f && Playable(at, 12f) && InBand(distance, at) && Reachable(at) && CliffDistance(at) >= 4f && WaterDistance(at) >= 2f
        && !NearWays(at, 6f) && !Places.Exists(place => Vector2.Distance(place.At, at) < place.Rule.clearing + 6f)
        && !Sources.Exists(source => (source.At - at).sqrMagnitude < 64f) && !Signs.Exists(sign => (sign.At - at).sqrMagnitude < 16f);

    // Along every way outside the Haven, a scene beside the tread wherever a walk has passed nothing for a while, sides taking turns,
    // from the land's own kit. Near home they stand closer, as they always have.
    private void PlaceScenes()
    {
        const float nearHome = 0.7f;
        const float sample = 4f;
        for (int w = 0; w < Ways.Count; w++)
        {
            if (WayKinds[w] == WayKind.Kept)
            {
                continue;
            }

            List<Vector2> line = Ways[w];
            float next = Range(Recipe.trailSceneSpacing.x, Recipe.trailSceneSpacing.y) * (OfTheHaven(LandOf(line[line.Count / 2])) ? nearHome * 0.6f : 0.6f);
            float since = 0f;
            float side = Range(0f, 1f) < 0.5f ? 1f : -1f;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                float length = Vector2.Distance(line[i], line[i + 1]);
                Vector2 along = (line[i + 1] - line[i]) / Mathf.Max(length, 0.001f);
                for (float d = 0f; d < length; d += sample)
                {
                    Vector2 on = line[i] + along * d;
                    if (Interesting(on, w))
                    {
                        since = 0f;
                        continue;
                    }

                    since += sample;
                    int land = LandOf(on);
                    if (since < next || Land(land) == null || Land(land).trailScenes.Count == 0)
                    {
                        continue;
                    }

                    foreach (float turn in new[] { side, -side })
                    {
                        Vector2 at = on + Vector2.Perpendicular(along) * turn * Range(5f, 7f);
                        if (!SceneFits(at))
                        {
                            continue;
                        }

                        Scenes.Add(new HavenWorldPlan.Placed { Kind = random.Next(Land(land).trailScenes.Count), Set = land, At = at, Turn = HavenWorldPlan.BearingOf(on - at) + Range(-25f, 25f) });
                        side = -turn;
                        since = 0f;
                        next = Range(Recipe.trailSceneSpacing.x, Recipe.trailSceneSpacing.y) * (OfTheHaven(land) ? nearHome : 1f);
                        break;
                    }
                }
            }
        }
    }

    private bool SceneFits(Vector2 at) =>
        !NearWays(at, 3.5f) && KeepWeight(at) <= 0f && Playable(at, 4f) && Reachable(at) && CliffDistance(at) >= 4f && WaterDistance(at) >= 3f
        && !Glades.Exists(glade => glade.Open(at) > 0.05f)
        && !Places.Exists(place => Vector2.Distance(place.At, at) < place.Rule.clearing + 8f)
        && !Nodes.Exists(node => (node.At - at).sqrMagnitude < 25f)
        && !Sources.Exists(source => (source.At - at).sqrMagnitude < 100f) && !Signs.Exists(sign => (sign.At - at).sqrMagnitude < 100f)
        && !Scenes.Exists(scene => (scene.At - at).sqrMagnitude < 400f);
}
