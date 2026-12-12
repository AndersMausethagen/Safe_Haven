using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

/// <summary>The world's tiles' woods (each land's forest, merged) and mist (each land's, eased into the Haven's).</summary>
public static partial class HavenWorldTiles
{
    // ----- Woods -----

    // Each land's forest, scattered on the tile with its forest only where the land lies, its trees and rocks kept where they fell in
    // it; none in the glades, round places and stones, on the scrambles, by the cliffs and the water or on the ways (undergrowth stays by
    // the cliffs, shores, scrambles and verges); thick past the wall line.
    // clearing: what is kept clear of trees (255) or of all but undergrowth (115), by cells of the tile, for the forest wall after it.
    private static string Woods(HavenWorldMap map, Terrain terrain, int seed, out byte[] clearing)
    {
        TerrainData data = terrain.terrainData;
        const int resolution = WoodsResolution;
        Vector3 origin = terrain.GetPosition();
        float size = data.size.x, cell = size / resolution;
        var lands = new int[resolution * resolution];
        var forest = new float[resolution * resolution];
        var path = new byte[resolution * resolution];
        var clear = new byte[resolution * resolution];
        clearing = clear;
        Parallel.For(0, resolution, y =>
        {
            for (int x = 0; x < resolution; x++)
            {
                var point = new Vector2(origin.x + (x + 0.5f) * cell, origin.z + (y + 0.5f) * cell);
                int i = y * resolution + x;
                lands[i] = map.LandOf(point);
                bool deep = map.EdgeDistance(point) < map.WallInset(point);
                WorldLand land = map.Land(lands[i]);
                forest[i] = deep ? 1f : land != null ? land.woodsDensity * Stands(point, map.Seed) : 0f;
                float water = map.WaterDistance(point);
                if (water < 0f)
                {
                    clear[i] = 255;
                }
                else if (!deep && (map.CliffDistance(point) < CliffClearing || water < WaterClearing * (0.5f + Stands(point, map.Seed + 7))))
                {
                    clear[i] = 115;
                }
            }
        });

        void Stamp(Vector2 centre, float radius, Func<Vector2, byte> value)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt((centre.x - radius - origin.x) / cell)), x1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((centre.x + radius - origin.x) / cell));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((centre.y - radius - origin.z) / cell)), y1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((centre.y + radius - origin.z) / cell));
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    var point = new Vector2(origin.x + (x + 0.5f) * cell, origin.z + (y + 0.5f) * cell);
                    if ((point - centre).sqrMagnitude <= radius * radius)
                    {
                        int i = y * resolution + x;
                        clear[i] = (byte)Mathf.Max(clear[i], value(point));
                    }
                }
            }
        }

        foreach (HavenWorldPlan.Glade glade in map.Glades)
        {
            Stamp(glade.Centre, glade.Radius * 1.5f + 2f, point => glade.Open(point) > 0.15f ? (byte)255 : (byte)0);
        }

        foreach (HavenWorldPlan.Poi place in map.Places)
        {
            Stamp(place.At, PlaceClearing, _ => 255);
        }

        foreach ((int _, Vector2 at) in map.Stones)
        {
            Stamp(at, PlaceClearing, _ => 255);
        }

        // What a traveller is to see from the road: a source wide enough for its surroundings to show it, signs and small scenes their own room.
        foreach (HavenWorldMap.Source source in map.Sources)
        {
            Stamp(source.At, SourceClearing, _ => 255);
        }

        foreach (HavenWorldMap.WaySign sign in map.Signs)
        {
            Stamp(sign.At, SignClearing, _ => 255);
        }

        foreach (HavenWorldPlan.Placed scene in map.Scenes)
        {
            Stamp(scene.At, SceneClearing, _ => 255);
        }

        foreach (Vector2 scramble in map.Scrambles)
        {
            Stamp(scramble, map.Recipe.scrambleWidth * 0.5f + 2f, _ => 115);
        }

        for (int w = 0; w < map.Ways.Count; w++)
        {
            float tread = Width(map, w) * 0.5f + 1f, reach = tread + WayVerge;
            List<Vector2> line = map.Ways[w];
            for (int k = 0; k + 1 < line.Count; k++)
            {
                Vector2 a = line[k], b = line[k + 1];
                int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach - origin.x) / cell));
                int x1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach - origin.x) / cell));
                int y0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - reach - origin.z) / cell));
                int y1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + reach - origin.z) / cell));
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var point = new Vector2(origin.x + (x + 0.5f) * cell, origin.z + (y + 0.5f) * cell);
                        float distance = HavenLandTile.DistanceToSegment(point, a, b);
                        int i = y * resolution + x;
                        if (distance < tread)
                        {
                            path[i] = 255;
                            clear[i] = 255;
                        }
                        else if (distance < reach)
                        {
                            clear[i] = (byte)Mathf.Max(clear[i], 115);
                        }
                    }
                }
            }
        }

        var prototypes = new List<TreePrototype>();
        var trees = new List<TreeInstance>();
        var report = new List<string>();
        foreach (int land in lands.Distinct().Where(land => land >= 0).OrderBy(land => land))
        {
            WorldLand rules = map.Land(land);
            if (rules == null || rules.woods == null)
            {
                report.Add($"{(rules != null ? rules.name : "no land")}: no woods");
                continue;
            }

            var own = new byte[forest.Length];
            for (int i = 0; i < own.Length; i++)
            {
                own[i] = lands[i] == land ? (byte)Mathf.RoundToInt(Mathf.Clamp01(forest[i]) * 255f) : (byte)0;
            }

            RaidMapDefinition scaled = rules.woods.ScaledBy(size / rules.woods.Size);
            try
            {
                scaled.UseGenerated(resolution, path, own, clear, new RaidMapMood(), seed + land * 31);
                RaidMapSurface.Scatter(data, scaled, new List<RaidMapSurface.Clearing>(), out _);
                TreePrototype[] these = data.treePrototypes;
                var index = new int[these.Length];
                for (int p = 0; p < these.Length; p++)
                {
                    index[p] = prototypes.FindIndex(prototype => prototype.prefab == these[p].prefab);
                    if (index[p] < 0)
                    {
                        index[p] = prototypes.Count;
                        prototypes.Add(these[p]);
                    }
                }

                int kept = 0;
                foreach (TreeInstance tree in data.treeInstances)
                {
                    int x = Mathf.Clamp(Mathf.FloorToInt(tree.position.x * resolution), 0, resolution - 1);
                    int y = Mathf.Clamp(Mathf.FloorToInt(tree.position.z * resolution), 0, resolution - 1);
                    if (lands[y * resolution + x] != land)
                    {
                        continue; // undergrowth and rocks fall everywhere: each land keeps its own
                    }

                    TreeInstance copy = tree;
                    copy.prototypeIndex = index[tree.prototypeIndex];
                    trees.Add(copy);
                    kept++;
                }

                report.Add($"{rules.name} {kept}");
            }
            finally
            {
                Object.DestroyImmediate(scaled);
            }
        }

        data.treePrototypes = prototypes.ToArray();
        data.RefreshPrototypes();
        data.SetTreeInstances(trees.ToArray(), true);
        terrain.Flush();
        return $"woods {trees.Count} trees, undergrowth and rocks ({string.Join(", ", report)}), {prototypes.Count} kinds";
    }

    // ----- Mist -----

    // The Haven's mist settings, with a map of the tile's own: each land's mist in patches, thinner in the glades, easing into the
    // Haven's own map at its edge, and thick in the deep forest past the wall (WallMist).
    private static string Mist(HavenWorldMap map, WorldEdgeLine edge, Terrain tile, Terrain haven, Rim havenMist, float gladeMist)
    {
        if (!haven.TryGetComponent(out TerrainMist source))
        {
            return "the Haven tile has no mist";
        }

        var mist = tile.gameObject.AddComponent<TerrainMist>();
        EditorUtility.CopySerialized(source, mist);
        var pixels = new Color32[MistSize * MistSize];
        Vector3 origin = tile.GetPosition();
        float size = tile.terrainData.size.x;
        List<HavenWorldPlan.Glade> glades = map.Glades.Where(glade => Overlaps(glade, origin, size)).ToList();
        Parallel.For(0, MistSize, y =>
        {
            for (int x = 0; x < MistSize; x++)
            {
                var point = new Vector2(origin.x + (x + 0.5f) / MistSize * size, origin.z + (y + 0.5f) / MistSize * size);
                float amount = MistAt(map, edge, point, glades, gladeMist);
                if (havenMist != null)
                {
                    amount = Mathf.Lerp(havenMist.At(point), amount, Smooth(havenMist.Distance(point) / SeamBlend));
                }

                byte grey = (byte)Mathf.RoundToInt(Mathf.Clamp01(amount) * 255f);
                pixels[y * MistSize + x] = new Color32(grey, grey, grey, 255);
            }
        });

        return HavenWorldGenerator.WriteMistMap(mist, pixels, MistSize);
    }

    // The mist of the lands at a point: in patches (the same on both sides of a seam), thin in the glades, thick past the forest wall's line.
    private static float MistAt(HavenWorldMap map, WorldEdgeLine edge, Vector2 point, List<HavenWorldPlan.Glade> glades, float gladeMist)
    {
        WorldLand land = map.Land(map.LandOf(point));
        float patches = 0.7f + 0.6f * Mathf.PerlinNoise((point.x + map.Seed * 0.137f % 1000f) / 95f + 20f, (point.y + map.Seed * 0.291f % 1000f) / 95f + 20f);
        float amount = (land != null ? land.mist : 0.5f) * patches * (glades.Exists(glade => glade.Open(point) > 0.15f) ? gladeMist : 1f);
        return Mathf.Max(amount, WallMist(edge.Depth(point)));
    }

    private static bool Overlaps(HavenWorldPlan.Glade glade, Vector3 origin, float size) =>
        glade.Centre.x + glade.Radius * 2f > origin.x && glade.Centre.x - glade.Radius * 2f < origin.x + size &&
        glade.Centre.y + glade.Radius * 2f > origin.z && glade.Centre.y - glade.Radius * 2f < origin.z + size;

    // The Haven's mist map along its edges, or null when it has none.
    private static Rim MistOf(Terrain haven)
    {
        if (!haven.TryGetComponent(out TerrainMist mist))
        {
            return null;
        }

        Texture2D map = HavenLandTile.Readable(mist.AuthoredRegionMap);
        if (map == null)
        {
            return null;
        }

        try
        {
            int n = Mathf.Max(map.width, map.height);
            var values = new float[n, n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    values[y, x] = map.GetPixelBilinear((x + 0.5f) / n, (y + 0.5f) / n).r;
                }
            }

            return new Rim(haven, values);
        }
        finally
        {
            Object.DestroyImmediate(map);
        }
    }

    private static float[,] HeightsOf(Terrain terrain)
    {
        TerrainData data = terrain.terrainData;
        int resolution = data.heightmapResolution;
        float[,] heights = data.GetHeights(0, 0, resolution, resolution);
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                heights[y, x] = heights[y, x] * data.size.y + terrain.GetPosition().y;
            }
        }

        return heights;
    }
}
