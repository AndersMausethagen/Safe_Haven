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

/// <summary>The world's tiles' paint: each land's rules within the layers the planner counted, and the Haven's opened rim painted to match.</summary>
public static partial class HavenWorldTiles
{
    // ----- Paint -----

    // The Haven's opened rim, painted as the tile beyond: the lands that lie just across the seam, each by its share (PaintMixed), every
    // tile's rock on the steep, all eased in by the rim's ease. Only in the layers
    // the Haven terrain holds already (it paints 14 of its 16): a rule for any other is left out and named in skipped.
    private static void PaintAcross(HavenWorldMap map, Terrain haven, HavenWorldMap.TileReport beyond, bool north, RectInt cells,
                                    Func<Vector2, float> ease, List<string> skipped)
    {
        HavenWorldMapRecipe recipe = map.Recipe;
        var held = new HashSet<TerrainLayer>(haven.terrainData.terrainLayers.Where(layer => layer != null));
        Rect area = HavenLandTile.Area(haven);
        int resolution = haven.terrainData.alphamapResolution;
        float cell = (north ? area.width : area.height) / resolution;
        float start = north ? area.xMin : area.yMin;
        var across = new int[resolution];
        for (int i = 0; i < resolution; i++)
        {
            float along = start + (i + 0.5f) * cell;
            across[i] = map.PaintLandOf(north ? new Vector2(along, area.yMax + 0.5f) : new Vector2(area.xMax + 0.5f, along));
        }

        int Along(Vector2 point) => Mathf.Clamp(Mathf.FloorToInt(((north ? point.x : point.y) - start) / cell), 0, resolution - 1);
        TerrainPaintRules Held(TerrainPaintRules rules, List<TerrainPaintRules> made)
        {
            if (rules != null)
            {
                skipped.AddRange(rules.Rules.Where(rule => rule.layer != null && !held.Contains(rule.layer)).Select(rule => rule.layer.name));
            }

            return Track(made, Filtered(rules, held));
        }

        var own = new List<TerrainPaintRules>();
        try
        {
            int radius = Mathf.Max(1, Mathf.RoundToInt(LandBlend / cell));
            var mixed = new List<LandPaint>();
            foreach ((int land, float _) in beyond.Lands)
            {
                var share = new float[resolution];
                for (int i = 0; i < resolution; i++)
                {
                    int count = 0;
                    for (int j = -radius; j <= radius; j++)
                    {
                        count += across[Mathf.Clamp(i + j, 0, resolution - 1)] == land ? 1 : 0;
                    }

                    share[i] = count / (2f * radius + 1f);
                }

                List<(TerrainPaintRules, Func<Vector2, float>)> sets = SetsOf(map, beyond, land, own)
                    .Select(set => (Held(set.rules, own), set.amount)).Where(set => set.Item1 != null).ToList();
                // Also with nothing of its own to paint here: its share keeps the ground that was there, not the neighbour's.
                mixed.Add(new LandPaint { Within = cells, Share = point => share[Along(point)], Sets = sets });
            }

            PaintMixed(haven, cells, mixed, ease);
            Apply(haven, Held(Track(own, Steep(recipe.everyTile.Where(layer => layer != null), SteepRock, 1f)), own), cells, ease);
        }
        finally
        {
            own.ForEach(DestroyMade);
        }
    }


    // Every ground's height map once for the whole world (TerrainReliefSet), not an array of them per tile: the prototype's Haven tile and
    // its overpass decks give up their own, whose files go.
    private static string ShareRelief(Scene scene)
    {
        TerrainReliefSet relief = TerrainReliefBaker.EnsureSet(ReliefPath);
        int shared = 0;
        foreach (TerrainSurface surface in Object.FindObjectsByType<TerrainSurface>(FindObjectsInactive.Include)
                     .Where(surface => surface.gameObject.scene == scene && surface.Relief != relief))
        {
            var terrain = surface.GetComponent<Terrain>();
            string data = AssetDatabase.GetAssetPath(terrain.terrainData);
            if (!data.StartsWith(Folder + "/", StringComparison.Ordinal))
            {
                continue;
            }

            surface.Relief = relief;
            if (!GroundLayerPainter.RefreshDisplacement(terrain))
            {
                surface.Relief = null;
                continue;
            }

            AssetDatabase.DeleteAsset(Path.ChangeExtension(data, null) + " Displacement Masks.asset");
            shared++;
        }

        return $"{shared} terrain(s) now read the world's one set of height maps";
    }

    // The layers the planner counted for the tile, then each land's paint where it lies (eased over LandBlend, its edges past the tile's
    // own counted in, so both sides of a seam have the same shares): a land that fits whole by all its grounds, the others by their
    // border grounds, mixed by their shares (PaintMixed); every tile's rock on the steep last.
    private static string Paint(HavenWorldMap map, Terrain tile, HavenWorldMap.TileReport planned)
    {
        TerrainData data = tile.terrainData;
        HavenWorldMapRecipe recipe = map.Recipe;
        List<TerrainLayer> layers = planned.Layers.Take(TerrainLayerSlots.Max).ToList();
        data.terrainLayers = layers.ToArray();
        int holder = planned.Lands.Count > 0 ? planned.Lands[0].land : -1;
        var world = tile.gameObject.AddComponent<WorldTerrain>();
        WorldLand holding = map.Land(holder);
        world.PaintRules = Local(holding != null ? holding.paint.FirstOrDefault(rules => rules != null) : null);
        tile.gameObject.AddComponent<TerrainSurface>().Relief = TerrainReliefBaker.EnsureSet(ReliefPath);
        TerrainDisplacementEditor.Apply(tile);

        int resolution = data.alphamapResolution;
        LandGrid lands = LandsOf(map, tile);
        var full = new RectInt(0, 0, resolution, resolution);
        var painted = new List<string>();
        var made = new List<TerrainPaintRules>();
        try
        {
            var mixed = new List<LandPaint>();
            foreach ((int land, float _) in planned.Lands)
            {
                Func<Vector2, float> share = lands.ShareOf(land, out RectInt within);
                List<(TerrainPaintRules, Func<Vector2, float>)> sets = SetsOf(map, planned, land, made);
                if (within.width <= 0 || within.height <= 0 || sets.Count == 0)
                {
                    continue;
                }

                mixed.Add(new LandPaint { Within = within, Share = share, Sets = sets });
                painted.Add($"{map.LandName(land)} {(planned.Whole.Contains(land) ? "in full" : "at its border")}");
            }

            // Ground of no land, and what every land lies on.
            Apply(tile, Track(made, Generated(recipe.everyTile, recipe)), full, null);
            PaintMixed(tile, full, mixed, null);

            TerrainPaintRules cliffs = Track(made, Steep(recipe.everyTile.Where(layer => layer != null), SteepRock, 1f));
            if (cliffs != null)
            {
                Apply(tile, cliffs, full, null);
            }
        }
        finally
        {
            made.ForEach(DestroyMade);
        }

        bool[] used = TerrainLayerSlots.Painted(data);
        return $"paint {string.Join(", ", painted)}: {used.Count(u => u)} painted of {data.terrainLayers.Length} layers";
    }

    // Which land each paint cell of a terrain is, and of a margin round it (as wide as two lands' paint meet over), so both sides of a seam
    // have the same shares.
    private sealed class LandGrid
    {
        public int[] Lands;
        public int Resolution, Radius, Wide;
        public Vector3 Origin;
        public float Cell;

        // How much of each point's ground is a land's; within: the terrain's cells it reaches.
        public Func<Vector2, float> ShareOf(int land, out RectInt within)
        {
            float[] share = Share(Lands, Wide, land, Radius, out RectInt reached);
            within = Inside(reached, Radius, Resolution);
            return point => share[(Mathf.Clamp(Mathf.FloorToInt((point.y - Origin.z) / Cell), 0, Resolution - 1) + Radius) * Wide +
                                  Mathf.Clamp(Mathf.FloorToInt((point.x - Origin.x) / Cell), 0, Resolution - 1) + Radius];
        }
    }

    private static LandGrid LandsOf(HavenWorldMap map, Terrain terrain)
    {
        TerrainData data = terrain.terrainData;
        int resolution = data.alphamapResolution;
        float cell = data.size.x / resolution;
        int radius = Mathf.Max(1, Mathf.RoundToInt(LandBlend / cell));
        var grid = new LandGrid { Resolution = resolution, Radius = radius, Wide = resolution + 2 * radius, Origin = terrain.GetPosition(), Cell = cell };
        grid.Lands = new int[grid.Wide * grid.Wide];
        Vector3 origin = grid.Origin;
        Vector2 low = new Vector2(origin.x + cell * 0.5f, origin.z + cell * 0.5f);
        Vector2 high = new Vector2(origin.x + data.size.x - cell * 0.5f, origin.z + data.size.z - cell * 0.5f);
        bool rim = !map.RemakesHaven;
        Parallel.For(0, grid.Wide, y =>
        {
            for (int x = 0; x < grid.Wide; x++)
            {
                var point = new Vector2(low.x + (x - radius) * cell, low.y + (y - radius) * cell);
                // A rim of the Haven's is painted as the land across it (PaintAcross), so there the tile's own edge goes on, as where the world ends.
                grid.Lands[y * grid.Wide + x] = map.PaintLandOf(rim && map.OnHavenTile(point) || !map.Bounds.Contains(point)
                    ? new Vector2(Mathf.Clamp(point.x, low.x, high.x), Mathf.Clamp(point.y, low.y, high.y)) : point);
            }
        });
        return grid;
    }

    /// <summary>One land's paint on a terrain: the cells it reaches, how much of each is its own, and its rules in order, each with how
    /// much of them shows where (null: all).</summary>
    public struct LandPaint
    {
        public RectInt Within;
        public Func<Vector2, float> Share;
        public List<(TerrainPaintRules rules, Func<Vector2, float> amount)> Sets;
    }

    // A land's rules on a tile: all its own when the tile has room for the land whole, its border grounds' otherwise; none for a land
    // with nothing to paint. Rules made here go in made.
    private static List<(TerrainPaintRules rules, Func<Vector2, float> amount)> SetsOf(HavenWorldMap map, HavenWorldMap.TileReport tile, int land,
                                                                                       List<TerrainPaintRules> made)
    {
        var sets = new List<(TerrainPaintRules rules, Func<Vector2, float> amount)>();
        WorldLand rules = map.Land(land);
        if (rules == null)
        {
            return sets;
        }

        if (!tile.Whole.Contains(land))
        {
            sets.Add((Track(made, BorderRules(rules, map.Recipe)), null));
        }
        else
        {
            // The first rules; a second set (the meadows' old-growth floor) where the stands are thick.
            List<TerrainPaintRules> own = rules.paint.Where(set => set != null).ToList();
            sets.Add((own.Count > 0 ? own[0] : Track(made, MainRules(rules, map.Recipe)), null));
            sets.AddRange(own.Skip(1).Select(set => (set, (Func<Vector2, float>)(point => ThickStands(point, map.Seed)))));
            if (own.Count > 0)
            {
                // Its own rock on its steep ground (a river's bed among its grounds is no rock).
                sets.Add((Track(made, Steep(rules.grounds.Where(layer => layer != null && !map.Recipe.everyTile.Contains(layer) &&
                    TerrainSurfaceProfile.RockOf(layer) != TerrainSurfaceProfile.RockKind.None), LandRock, 0.85f)), null));
            }
        }

        sets.RemoveAll(set => set.rules == null || set.rules.Rules.Count == 0);
        return sets;
    }

    /// <summary>
    /// Several lands' paint on one terrain: each land is painted whole by itself on the ground as it was, and the cells are the lands'
    /// paint mixed by their shares. So it does not matter in which order they come or which of them holds the tile, and two tiles that
    /// meet show the same on both sides of the seam. Where no land has a share the ground stays. <paramref name="ease"/>: how much of it
    /// all shows (null: all).
    /// </summary>
    public static void PaintMixed(Terrain terrain, RectInt cells, List<LandPaint> lands, Func<Vector2, float> ease)
    {
        TerrainData data = terrain.terrainData;
        int resolution = data.alphamapResolution, count = data.alphamapLayers;
        cells.ClampToBounds(new RectInt(0, 0, resolution, resolution));
        if (lands.Count == 0 || cells.width <= 0 || cells.height <= 0)
        {
            return;
        }

        Vector3 origin = terrain.GetPosition(), size = data.size;
        Vector2 At(int x, int y) => new Vector2(origin.x + (x + 0.5f) / resolution * size.x, origin.z + (y + 0.5f) / resolution * size.z);
        float[,,] before = data.GetAlphamaps(cells.x, cells.y, cells.width, cells.height);
        var mix = new float[cells.height, cells.width, count];
        var total = new float[cells.height, cells.width];
        foreach (LandPaint land in lands)
        {
            RectInt within = land.Within;
            within.ClampToBounds(cells);
            if (within.width <= 0 || within.height <= 0)
            {
                continue;
            }

            int left = within.x - cells.x, low = within.y - cells.y;
            var ground = new float[within.height, within.width, count];
            Parallel.For(0, within.height, y =>
            {
                for (int x = 0; x < within.width; x++)
                {
                    for (int l = 0; l < count; l++)
                    {
                        ground[y, x, l] = before[low + y, left + x, l];
                    }
                }
            });
            data.SetAlphamaps(within.x, within.y, ground);
            foreach ((TerrainPaintRules rules, Func<Vector2, float> amount) in land.Sets)
            {
                Apply(terrain, rules, within, amount);
            }

            float[,,] painted = data.GetAlphamaps(within.x, within.y, within.width, within.height);
            Parallel.For(0, within.height, y =>
            {
                for (int x = 0; x < within.width; x++)
                {
                    float share = land.Share != null ? Mathf.Clamp01(land.Share(At(within.x + x, within.y + y))) : 1f;
                    if (share <= 0f)
                    {
                        continue;
                    }

                    total[low + y, left + x] += share;
                    for (int l = 0; l < count; l++)
                    {
                        mix[low + y, left + x, l] += painted[y, x, l] * share;
                    }
                }
            });
        }

        for (int y = 0; y < cells.height; y++)
        {
            for (int x = 0; x < cells.width; x++)
            {
                // A thousandth of a share is a rounding of the blur, no ground of its own.
                float shown = total[y, x] > 0.001f ? ease != null ? Mathf.Clamp01(ease(At(cells.x + x, cells.y + y))) : 1f : 0f;
                for (int l = 0; l < count; l++)
                {
                    mix[y, x, l] = shown > 0f ? Mathf.Lerp(before[y, x, l], mix[y, x, l] / total[y, x], shown) : before[y, x, l];
                }
            }
        }

        data.SetAlphamaps(cells.x, cells.y, mix);
        EditorUtility.SetDirty(data);
    }

    // The part of a grid widened by radius that lies on the tile itself, in the tile's cells.
    private static RectInt Inside(RectInt wide, int radius, int resolution)
    {
        int xMin = Mathf.Max(0, wide.xMin - radius), yMin = Mathf.Max(0, wide.yMin - radius);
        return new RectInt(xMin, yMin, Mathf.Min(resolution, wide.xMax - radius) - xMin, Mathf.Min(resolution, wide.yMax - radius) - yMin);
    }

    // The prototype's own copy of rules that lie in the Haven's folders (the scene must reach no Haven file), or the rules themselves.
    private static T Local<T>(T asset) where T : Object
    {
        string path = asset != null ? HavenPrototypeScene.CopyPath(AssetDatabase.GetAssetPath(asset), HavenPrototypeScene.FoldersFor(Folder, SceneName)) : null;
        T copy = path != null ? AssetDatabase.LoadAssetAtPath<T>(path) : null;
        if (path != null && copy == null)
        {
            Debug.LogWarning($"World tiles: the prototype has no copy of {AssetDatabase.GetAssetPath(asset)} (looked for {path}), so it uses the Haven's own. Editing it there changes the Haven.");
        }

        return copy != null ? copy : asset;
    }

    private static void Apply(Terrain tile, TerrainPaintRules rules, RectInt cells, Func<Vector2, float> amount)
    {
        if (rules == null || rules.Rules.Count == 0)
        {
            return;
        }

        WorldPaint.Apply(tile, rules, cells, amount);
        Undo.ClearAll(); // the paint records the whole terrain for undo each time
    }

    /// <summary>A land's main rules: its first paint rules, or rules made from its grounds (the first the floor, the rest in patches).</summary>
    public static TerrainPaintRules MainRules(WorldLand land, HavenWorldMapRecipe recipe)
    {
        TerrainPaintRules first = land.paint.FirstOrDefault(rules => rules != null);
        return first != null ? first : Generated(land.grounds.Count(layer => layer != null) > 0 ? land.grounds : recipe.everyTile, recipe);
    }

    /// <summary>
    /// The rules a land is painted by on a tile another land holds: its own rules for its border grounds only, on a floor of the first
    /// of them (its own floor when that is one), or rules made from its border grounds when it has none.
    /// </summary>
    public static TerrainPaintRules BorderRules(WorldLand land, HavenWorldMapRecipe recipe)
    {
        List<TerrainLayer> border = HavenWorldMap.BorderLayersOf(land).ToList();
        if (border.Count == 0)
        {
            return null;
        }

        List<TerrainPaintRules.Rule> own = land.paint.Where(rules => rules != null).SelectMany(rules => rules.Rules)
            .Where(rule => rule.layer != null && border.Contains(rule.layer)).ToList();
        if (own.Count == 0)
        {
            return Generated(border, recipe);
        }

        TerrainLayer floor = Floor(own[0]) ? own[0].layer : border.FirstOrDefault(layer => !recipe.everyTile.Contains(layer)) ?? border[0];
        var rules = new List<TerrainPaintRules.Rule> { FloorRule(floor) };
        rules.AddRange(own.Where(rule => rule.layer != floor).Select(Copy));
        TerrainPaintRules first = land.paint.First(set => set != null);
        return Made(rules, first.Seed);
    }

    // Rules from bare layers: the first that is not every tile's rock is the floor, the rest lie in patches on the gentle ground.
    private static TerrainPaintRules Generated(IEnumerable<TerrainLayer> layers, HavenWorldMapRecipe recipe)
    {
        List<TerrainLayer> list = layers.Where(layer => layer != null).Distinct().ToList();
        if (list.Count == 0)
        {
            return null;
        }

        TerrainLayer floor = list.FirstOrDefault(layer => !recipe.everyTile.Contains(layer)) ?? list[0];
        var rules = new List<TerrainPaintRules.Rule> { FloorRule(floor) };
        rules.AddRange(list.Where(layer => layer != floor && !recipe.everyTile.Contains(layer)).Select(layer => new TerrainPaintRules.Rule
        {
            layer = layer, strength = 0.6f, slope = new Vector2(0f, 30f), softness = 6f, patchiness = 0.6f, patchSize = 10f,
        }));
        return Made(rules, recipe.seed);
    }

    // Rock where the ground is steep: the cliffs between benches show it.
    private static TerrainPaintRules Steep(IEnumerable<TerrainLayer> layers, float from, float strength)
    {
        List<TerrainPaintRules.Rule> rules = layers.Distinct().Select(layer => new TerrainPaintRules.Rule
        {
            layer = layer, strength = strength, slope = new Vector2(from, 90f), softness = 6f, patchiness = 0.15f, patchSize = 6f,
        }).ToList();
        return rules.Count > 0 ? Made(rules, 11) : null;
    }

    private static TerrainPaintRules Filtered(TerrainPaintRules rules, HashSet<TerrainLayer> held)
    {
        if (rules == null)
        {
            return null;
        }

        List<TerrainPaintRules.Rule> kept = rules.Rules.Where(rule => rule.layer != null && held.Contains(rule.layer)).Select(Copy).ToList();
        return kept.Count > 0 ? Made(kept, rules.Seed) : null;
    }

    private static bool Floor(TerrainPaintRules.Rule rule) =>
        rule.strength >= 0.99f && rule.slope.x <= 0f && rule.slope.y >= 89f && rule.patchiness <= 0.01f && !rule.limitHeight;

    private static TerrainPaintRules.Rule FloorRule(TerrainLayer layer) =>
        new TerrainPaintRules.Rule { layer = layer, strength = 1f, slope = new Vector2(0f, 90f), softness = 6f, patchiness = 0f, patchSize = 8f };

    private static TerrainPaintRules.Rule Copy(TerrainPaintRules.Rule rule) => new TerrainPaintRules.Rule
    {
        layer = rule.layer, strength = rule.strength, slope = rule.slope, hollows = rule.hollows, limitHeight = rule.limitHeight,
        height = rule.height, softness = rule.softness, patchiness = rule.patchiness, patchSize = rule.patchSize,
    };

    // Rules that live only while a tile is painted, never saved.
    private static TerrainPaintRules Made(List<TerrainPaintRules.Rule> rules, int seed)
    {
        var made = ScriptableObject.CreateInstance<TerrainPaintRules>();
        made.hideFlags = HideFlags.DontSave;
        made.name = "World Tile Paint (made)";
        made.Rules.Clear();
        made.Rules.AddRange(rules);
        var serialized = new SerializedObject(made);
        serialized.FindProperty("seed").intValue = seed;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return made;
    }

    private static TerrainPaintRules Track(List<TerrainPaintRules> made, TerrainPaintRules rules)
    {
        if (rules != null && !AssetDatabase.Contains(rules))
        {
            made.Add(rules);
        }

        return rules;
    }

    private static void DestroyMade(TerrainPaintRules rules)
    {
        if (rules != null && !AssetDatabase.Contains(rules))
        {
            Object.DestroyImmediate(rules);
        }
    }

    /// <summary>
    /// How much of each paint cell is <paramref name="land"/>'s, its edge softened over <paramref name="radius"/> cells (a box blur);
    /// <paramref name="within"/> is the cells it reaches at all.
    /// </summary>
    public static float[] Share(int[] lands, int resolution, int land, int radius, out RectInt within)
    {
        var mask = new float[lands.Length];
        int xMin = resolution, yMin = resolution, xMax = -1, yMax = -1;
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                if (lands[y * resolution + x] != land)
                {
                    continue;
                }

                mask[y * resolution + x] = 1f;
                xMin = Mathf.Min(xMin, x);
                xMax = Mathf.Max(xMax, x);
                yMin = Mathf.Min(yMin, y);
                yMax = Mathf.Max(yMax, y);
            }
        }

        if (xMax < 0)
        {
            within = new RectInt(0, 0, 0, 0);
            return mask;
        }

        xMin = Mathf.Max(0, xMin - radius);
        yMin = Mathf.Max(0, yMin - radius);
        within = new RectInt(xMin, yMin, Mathf.Min(resolution - 1, xMax + radius) - xMin + 1, Mathf.Min(resolution - 1, yMax + radius) - yMin + 1);
        return Blur(Blur(mask, resolution, radius, true), resolution, radius, false);
    }

    // One pass of a box blur, along rows or columns, by running sums.
    private static float[] Blur(float[] source, int resolution, int radius, bool rows)
    {
        var result = new float[source.Length];
        Parallel.For(0, resolution, line =>
        {
            float sum = 0f;
            int Index(int i) => rows ? line * resolution + i : i * resolution + line;
            for (int i = -radius; i <= radius; i++)
            {
                sum += source[Index(Mathf.Clamp(i, 0, resolution - 1))];
            }

            for (int i = 0; i < resolution; i++)
            {
                result[Index(i)] = sum / (2 * radius + 1);
                sum += source[Index(Mathf.Min(resolution - 1, i + radius + 1))] - source[Index(Mathf.Max(0, i - radius))];
            }
        });
        return result;
    }

    // Thicker and thinner stands, so the canopy is never one even carpet (as a land tile's woods).
    private static float Stands(Vector2 point, int seed) => Mathf.Lerp(0.55f, 1f, Mathf.PerlinNoise(point.x / 70f + seed * 0.013f, point.y / 70f + 3.1f));

    // How much a land's second rules (the meadows' old-growth floor) show: where the stands are thick.
    private static float ThickStands(Vector2 point, int seed) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.85f, Stands(point, seed)));
}
