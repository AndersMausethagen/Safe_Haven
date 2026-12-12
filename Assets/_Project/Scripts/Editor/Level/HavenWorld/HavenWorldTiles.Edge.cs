using System;
using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The forest wall round the whole world (Docs/HavenWorldMapPlan_2026-12-11.md §6, step 4), along the map's one line (WorldEdgeLine), from
/// the playable ground outwards: a strip of open ground, a fringe of young trees on a lobed edge, a thicket of trunks, stumps and shrubs,
/// and deep forest with thick mist to the world's edge. The kinds are the first stretch's (LandTileWall). The player is kept inside a line
/// among the thicket's trunks by WorldEdge; everything that walks the NavMesh by Not-Walkable volumes from that line outwards. On the
/// Haven's own tile, whose rim is old woods already, only the thicket is laid, so nobody is stopped by empty air.
/// </summary>
public static partial class HavenWorldTiles
{
    public const string EdgeName = "World Edge";
    private const float StopShare = 0.7f;     // how far into the thicket from the wall line the player is stopped: at its trunks
    public const float VolumeDepth = 30f;     // metres outwards that the volumes along the line reach, over its bends
    private const float VolumeColumn = 30f;   // metres along the world's edge of each volume over the deep forest
    private const float MistDepth = 40f;      // metres past the line where its mist is thickest

    /// <summary>The line the player is stopped at: among the thicket's trunks.</summary>
    public static List<Vector2> StopLine(HavenWorldMap map, WorldEdgeLine edge) => edge.Inside(map.Recipe.thicketDepth * StopShare);

    /// <summary>How far in from the wall line the fringe reaches at a point: bays and headlands.</summary>
    public static float FringeReach(HavenWorldMap map, Vector2 point) =>
        map.Recipe.thicketDepth + map.Recipe.fringeDepth * Mathf.Lerp(0.55f, 1.4f, Noise(point, 45f, map.Seed * 0.011f));

    /// <summary>How far in from the wall line the land's own woods give way: the fringe, and a strip of open ground before it.</summary>
    public static float ClearReach(HavenWorldMap map, Vector2 point) =>
        FringeReach(map, point) + Mathf.Lerp(3f, 14f, Noise(point, 31f, map.Seed * 0.007f + 41.9f));

    /// <summary>Whether the land's own woods stay at a point: everywhere but from the open strip outwards, and never far from the line.</summary>
    public static bool KeepsItsWoods(HavenWorldMap map, WorldEdgeLine edge, Vector2 point)
    {
        float depth = edge.Depth(point);
        return depth >= WorldEdgeLine.Known || depth >= ClearReach(map, point);
    }

    // Not under 0 or over 1, as Perlin noise now and then is.
    private static float Noise(Vector2 point, float scale, float salt) =>
        Mathf.Clamp01(Mathf.PerlinNoise(point.x / scale + salt % 500f + 100f, point.y / scale + 57.3f));

    // The mist the wall asks for, from a point's depth inside its line: none inside, thick outside and thicker deeper in.
    private static float WallMist(float depth) => depth >= 0f ? 0f : Mathf.Lerp(0.7f, 1f, -depth / MistDepth);

    // The wall's bands on a tile, on the tile's own trees, after taking the woods' away from the deep forest to the open strip. clearing:
    // as Woods left it. What stands on either side of a seam is the same wall: each piece of the line has its own random numbers, and
    // draws as many of them whether or not the thing lands on this tile.
    private static string PlantEdge(HavenWorldMap map, WorldEdgeLine edge, Terrain terrain, byte[] clearing)
    {
        TerrainData data = terrain.terrainData;
        Vector3 origin = terrain.GetPosition(), size = data.size;
        return PlantEdge(map, edge, terrain, true, point =>
        {
            int x = Mathf.Clamp(Mathf.FloorToInt((point.x - origin.x) / size.x * WoodsResolution), 0, WoodsResolution - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt((point.y - origin.z) / size.z * WoodsResolution), 0, WoodsResolution - 1);
            return clearing[y * WoodsResolution + x];
        });
    }

    // The thicket alone on the Haven's own tile, round whatever stands there; laid again it takes the place of the one before.
    private static string PlantHavenThicket(HavenWorldMap map, WorldEdgeLine edge, Terrain haven)
    {
        Physics.SyncTransforms();
        var hits = new Collider[16];
        return PlantEdge(map, edge, haven, false, point =>
        {
            if (map.Ways.Any(way => Enumerable.Range(1, Mathf.Max(0, way.Count - 1)).Any(i => HavenLandTile.DistanceToSegment(point, way[i - 1], way[i]) < 4f)))
            {
                return 255;
            }

            var spot = new Vector3(point.x, 0f, point.y);
            spot.y = haven.SampleHeight(spot) + haven.GetPosition().y + 1f;
            int found = Physics.OverlapSphereNonAlloc(spot, 2f, hits, ~0, QueryTriggerInteraction.Ignore);
            return Enumerable.Range(0, found).Any(i => !(hits[i] is TerrainCollider)) ? 255 : 0;
        });
    }

    private static string PlantEdge(HavenWorldMap map, WorldEdgeLine edge, Terrain terrain, bool allBands, Func<Vector2, int> clear)
    {
        TerrainData data = terrain.terrainData;
        HavenWorldMapRecipe recipe = map.Recipe;
        Vector3 origin = terrain.GetPosition(), size = data.size;
        var area = new Rect(origin.x, origin.z, size.x, size.z);
        if (!edge.Points.Any(area.Contains))
        {
            return "";
        }

        (int[] Index, float[] Weight) tall = LandTileWall.Pick(data, LandTileWall.Tall), logs = LandTileWall.Pick(data, LandTileWall.Logs);
        (int[] Index, float[] Weight) rubble = LandTileWall.Pick(data, LandTileWall.Rubble), young = LandTileWall.Pick(data, LandTileWall.Young);
        if (tall.Index.Length == 0 || logs.Index.Length == 0 || rubble.Index.Length == 0 || young.Index.Length == 0)
        {
            return "NO FOREST WALL: the tile's woods have none of the trees it is planted with; ";
        }

        TreeInstance[] before = data.treeInstances;
        List<TreeInstance> trees = before.AsParallel().AsOrdered().Where(tree =>
        {
            var point = new Vector2(origin.x + tree.position.x * size.x, origin.z + tree.position.z * size.z);
            if (allBands)
            {
                return KeepsItsWoods(map, edge, point);
            }

            float depth = edge.Depth(point);
            return depth < -2f || depth > recipe.thicketDepth + 1.5f || (Array.IndexOf(logs.Index, tree.prototypeIndex) < 0 && Array.IndexOf(rubble.Index, tree.prototypeIndex) < 0);
        }).ToList();
        int removed = before.Length - trees.Count, deep = 0, thicket = 0, fringe = 0;

        // mostClear: the thickest clearing it may stand in (Woods). Every number is drawn before anything is asked of the tile.
        bool Add(System.Random random, Vector2 point, (int[] Index, float[] Weight) set, float least, float most, float rotation, int mostClear, bool grows = true)
        {
            float kind = (float)random.NextDouble(), scale = Mathf.Lerp(least, most, (float)random.NextDouble());
            float height = scale * Mathf.Lerp(0.92f, 1.08f, (float)random.NextDouble());
            if (!grows || !area.Contains(point) || clear(point) > mostClear)
            {
                return false;
            }

            float u = (point.x - origin.x) / size.x, v = (point.y - origin.z) / size.z;
            trees.Add(new TreeInstance
            {
                prototypeIndex = LandTileWall.Choose(set, kind),
                position = new Vector3(u, data.GetInterpolatedHeight(u, v) / size.y, v),
                widthScale = scale,
                heightScale = height,
                rotation = rotation,
                color = Color.white,
                lightmapColor = Color.white,
            });
            return true;
        }

        float Spin(System.Random random) => (float)random.NextDouble() * Mathf.PI * 2f;
        float Jitter(System.Random random, float amount) => ((float)random.NextDouble() - 0.5f) * 2f * amount;

        // The deep forest: tall trees on a jittered grid of the world's, with young ones under them.
        float spacing = recipe.deepSpacing;
        for (int row = Mathf.FloorToInt(area.yMin / spacing) - 1; allBands && row * spacing < area.yMax + spacing; row++)
        {
            var random = new System.Random(map.Seed + 700 + row * 7919);
            for (int column = Mathf.FloorToInt(map.Bounds.xMin / spacing); column * spacing < map.Bounds.xMax; column++)
            {
                var point = new Vector2((column + 0.5f) * spacing + Jitter(random, spacing * 0.45f), (row + 0.5f) * spacing + Jitter(random, spacing * 0.45f));
                bool under = random.NextDouble() < 0.18;
                float turn = Spin(random);
                bool grows = area.Contains(point) && edge.Depth(point) < 0f;
                deep += Add(random, point, under ? young : tall, under ? 0.8f : 0.9f, under ? 1.1f : 1.25f, turn, 254, grows) ? 1 : 0;
            }
        }

        for (int i = 0; i < edge.Points.Count; i++)
        {
            Vector2 a = edge.Points[i], b = edge.Points[(i + 1) % edge.Points.Count], along = (b - a).normalized, inside = WorldEdgeLine.Inwards(a, b);
            if (!area.Overlaps(new Rect(Mathf.Min(a.x, b.x) - 50f, Mathf.Min(a.y, b.y) - 50f, Mathf.Abs(a.x - b.x) + 100f, Mathf.Abs(a.y - b.y) + 100f)))
            {
                continue;
            }

            var random = new System.Random(map.Seed + 1700 + i * 104729);
            float length = Vector2.Distance(a, b);
            // The trunks lie along their own x: turned so that it runs along the wall (a tree's rotation turns x to (cos, -sin)).
            float heading = Mathf.Atan2(-along.y, along.x);
            for (float s = 0f; s < length; s += 1.8f)
            {
                Vector2 on = a + along * s;
                for (int row = 0; row < 2; row++)
                {
                    // Two rows of trunks: one on the line, one a few metres in, crossing it now and then.
                    if (random.NextDouble() < (row == 0 ? 0.75 : 0.45))
                    {
                        float off = row == 0 ? 0.6f + Jitter(random, 0.8f) : 3f + (float)random.NextDouble() * (recipe.thicketDepth * 0.5f);
                        Vector2 point = on + inside * off;
                        float turn = heading + Jitter(random, row == 0 ? 0.25f : 0.6f);
                        thicket += Add(random, point, logs, 0.9f, 1.3f, turn, 254) ? 1 : 0;
                    }
                }

                int count = 2 + random.Next(3);
                for (int k = 0; k < count; k++)
                {
                    Vector2 point = on + inside * ((float)random.NextDouble() * recipe.thicketDepth) + along * Jitter(random, 1.2f);
                    float turn = Spin(random);
                    thicket += Add(random, point, rubble, 0.85f, 1.3f, turn, 254) ? 1 : 0;
                }
            }

            // The fringe: thick at the thicket, thinning out to the open strip; clear of ways, places and shores.
            for (float s = 0f; allBands && s < length; s += 1.2f)
            {
                Vector2 on = a + along * s;
                for (int k = 0; k < 4; k++)
                {
                    float reach = FringeReach(map, on), distance = Mathf.Lerp(recipe.thicketDepth, reach, (float)random.NextDouble());
                    Vector2 point = on + inside * distance + along * Jitter(random, 0.8f);
                    bool grows = random.NextDouble() < 0.9f - 0.75f * Mathf.InverseLerp(recipe.thicketDepth, reach, distance);
                    float turn = Spin(random);
                    fringe += Add(random, point, young, 0.75f, 1.2f, turn, 0, grows && edge.Depth(point) >= recipe.thicketDepth) ? 1 : 0;
                }
            }
        }

        data.SetTreeInstances(trees.ToArray(), true);
        terrain.Flush();
        return $"forest wall: {removed} of the woods' taken away, {deep} deep, {thicket} in the thicket, {fringe} in the fringe; ";
    }

    // The line the player is kept inside (WorldEdge) and the volumes that keep the NavMesh inside it, round the whole world, the Haven's
    // tile too; with a word of anything planned that lies outside it.
    private static string LayEdge(HavenWorldMap map, WorldEdgeLine edge, Terrain haven)
    {
        // With its ring made anew the Haven's tile has the whole wall, planted with its woods.
        string thicket = map.RemakesHaven ? "" : PlantHavenThicket(map, edge, haven);
        List<Vector2> stop = StopLine(map, edge);
        var root = new GameObject(EdgeName);
        root.transform.SetParent(haven.transform.parent, false);
        root.AddComponent<WorldEdge>().Lay(stop);
        var volumes = new GameObject("Not Walkable").transform;
        volumes.SetParent(root.transform, false);
        int area = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable"), count = 0;
        float floor = haven.GetPosition().y - 10f, height = haven.terrainData.size.y + 60f;

        void Volume(Vector2 middle, float width, float depth, Vector2 outwards)
        {
            var mark = new GameObject($"Not Walkable {++count}");
            mark.transform.SetParent(volumes, false);
            mark.transform.SetPositionAndRotation(new Vector3(middle.x, floor + height * 0.5f, middle.y),
                Quaternion.LookRotation(new Vector3(outwards.x, 0f, outwards.y)));
            var volume = mark.AddComponent<NavMeshModifierVolume>();
            volume.center = Vector3.zero;
            volume.size = new Vector3(width, height, depth);
            volume.area = area;
        }

        // Along the line, on its outer side, and a wedge where it bends outwards.
        for (int i = 0; i < stop.Count; i++)
        {
            Vector2 a = stop[i], b = stop[(i + 1) % stop.Count], outwards = -WorldEdgeLine.Inwards(a, b);
            Volume((a + b) * 0.5f + outwards * (VolumeDepth * 0.5f), Vector2.Distance(a, b) + 0.5f, VolumeDepth, outwards);
            Vector2 next = -WorldEdgeLine.Inwards(b, stop[(i + 2) % stop.Count]);
            float bend = Vector2.SignedAngle(outwards, next);
            if (bend > 2f)
            {
                Volume(b + (outwards + next).normalized * (VolumeDepth * 0.5f), 2f * VolumeDepth * Mathf.Sin(bend * 0.5f * Mathf.Deg2Rad) + 0.5f, VolumeDepth,
                    (outwards + next).normalized);
            }
        }

        // Over the deep forest behind them, from each side of the world in to the line where it comes nearest.
        foreach (Rect deep in DeepColumns(map.Bounds, stop))
        {
            Volume(deep.center, deep.width, deep.height, Vector2.up);
        }

        var within = new WorldOutline(stop);
        List<string> outside = map.Places.Where(place => !within.Contains(place.At)).Select(place => place.Rule.name)
            .Concat(map.Stones.Where(stone => !within.Contains(stone.at)).Select(stone => $"the stone of {map.LandName(stone.land)}"))
            .Concat(map.Sources.Where(source => !within.Contains(source.At)).Select(source => $"a source at {source.At}"))
            .Concat(map.Signs.Where(sign => !within.Contains(sign.At)).Select(sign => $"a sign at {sign.At}"))
            .Concat(map.Scenes.Where(scene => !within.Contains(scene.At)).Select(scene => $"a scene at {scene.At}")).ToList();
        int ways = map.Ways.Count(way => way.Exists(point => !within.Contains(point)));
        return $"{(thicket.Length > 0 ? "on the Haven's tile " + thicket : "")}forest wall {edge.Length:F0} m round the world, {count} Not-Walkable volumes" +
               (outside.Count + ways > 0 ? $"; OUTSIDE IT: {ways} ways{string.Concat(outside.Select(thing => ", " + thing))}" : "; everything planned lies inside it");
    }

    /// <summary>The deep forest behind a closed line, in columns from each side of the world in to where the line comes nearest that side
    /// within the column (the corners by the columns nearest them).</summary>
    public static List<Rect> DeepColumns(Rect bounds, IReadOnlyList<Vector2> line)
    {
        var columns = new List<Rect>();
        for (int side = 0; side < 4; side++)
        {
            bool upright = side % 2 == 0; // south and north: columns along x
            float Inset(Vector2 p) => side == 0 ? p.y - bounds.yMin : side == 1 ? bounds.xMax - p.x : side == 2 ? bounds.yMax - p.y : p.x - bounds.xMin;
            float Along(Vector2 p) => upright ? p.x - bounds.xMin : p.y - bounds.yMin;
            float length = upright ? bounds.width : bounds.height;
            int count = Mathf.CeilToInt(length / VolumeColumn);
            var nearest = Enumerable.Repeat(float.MaxValue, count).ToArray();
            foreach (Vector2 point in line)
            {
                float least = Mathf.Min(Mathf.Min(point.x - bounds.xMin, bounds.xMax - point.x), Mathf.Min(point.y - bounds.yMin, bounds.yMax - point.y));
                if (Inset(point) > least + 0.01f)
                {
                    continue; // nearer another side
                }

                // Into its own column and both beside it: the line runs on between two points.
                int at = Mathf.Clamp(Mathf.FloorToInt(Along(point) / length * count), 0, count - 1);
                for (int k = Mathf.Max(0, at - 1); k <= Mathf.Min(count - 1, at + 1); k++)
                {
                    nearest[k] = Mathf.Min(nearest[k], Inset(point));
                }
            }

            int first = Array.FindIndex(nearest, n => n < float.MaxValue), last = Array.FindLastIndex(nearest, n => n < float.MaxValue);
            for (int k = 0; k < count && first >= 0; k++)
            {
                float inset = nearest[Mathf.Clamp(k, first, last)], from = k * length / count, wide = length / count;
                if (inset >= float.MaxValue)
                {
                    continue;
                }

                columns.Add(side == 0 ? new Rect(bounds.xMin + from, bounds.yMin, wide, inset) : side == 1 ? new Rect(bounds.xMax - inset, bounds.yMin + from, inset, wide)
                    : side == 2 ? new Rect(bounds.xMin + from, bounds.yMax - inset, wide, inset) : new Rect(bounds.xMin, bounds.yMin + from, inset, wide));
            }
        }

        return columns;
    }
}
