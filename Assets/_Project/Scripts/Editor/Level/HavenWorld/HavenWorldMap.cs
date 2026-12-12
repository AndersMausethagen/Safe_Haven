using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Haven's whole world planned as lands (Docs/HavenWorldMapPlan_2026-12-11.md, step 2), from a <see cref="HavenWorldMapRecipe"/>,
/// its land map and a seed, before anything touches a scene. Inside the keep mask (the Haven's middle, its lake and the ground round
/// its story objects) the world is the Haven's own plan; outside, every land climbs in benches (V Rising's cells) a terrace step apart,
/// rivers run down them through lakes into the Haven's (the land lies lowest along them), a land's border is a cliff line with a few
/// crossings, a trunk road runs from the Haven's roads to each land's boundary stone in ring
/// order, and places, glades, trails, creatures and resources fill each land. The world is closed by the forest wall, a line inside its
/// edge. Each land is measured as the Haven's planner measures it (what can be walked to, walks that pass nothing, paths that end at
/// nothing) and each tile counts its ground layers against the 14 one pass paints. Plain C#; the same recipe, picture and seed give
/// the same world.
/// <para>
/// Here: what a world holds, Make and the shared helpers. The benches are in .Benches, the water on them in .Water, its lines in
/// .Rivers and their crossings in .Fords, the ways and what stands by them in .Ways, the Traces' sources and the roads' forks in .Sources,
/// today's Haven past the keep mask in .Haven, the measures in .Measures.
/// </para>
/// </summary>
public sealed partial class HavenWorldMap
{
    /// <summary>What a way is: one of the Haven's own paths (kept), a trunk road, a spur to a place or a trail to a glade.</summary>
    public enum WayKind { Kept, Road, Spur, Trail }

    public readonly HavenWorldMapRecipe Recipe;
    /// <summary>The Haven's own plan, used inside the keep mask (null: nothing is kept).</summary>
    public readonly HavenWorldPlan Haven;
    public readonly int Seed;
    public readonly Rect Bounds;
    /// <summary>The land at the portal (the home land), or -1.</summary>
    public readonly int HomeLand;

    public readonly List<List<Vector2>> Ways = new List<List<Vector2>>();
    public readonly List<WayKind> WayKinds = new List<WayKind>();
    /// <summary>The boundary stones: where a trunk road ends, one in each stretch of a land that hangs together (none in the home land,
    /// whose roads start at the portal).</summary>
    public readonly List<(int land, Vector2 at)> Stones = new List<(int, Vector2)>();
    public readonly List<HavenWorldPlan.Poi> Places = new List<HavenWorldPlan.Poi>();
    /// <summary>The land each of <see cref="Places"/> stands in.</summary>
    public readonly List<int> PlaceLands = new List<int>();
    public readonly List<HavenWorldPlan.Glade> Glades = new List<HavenWorldPlan.Glade>();
    public readonly List<HavenWorldPlan.Zone> Zones = new List<HavenWorldPlan.Zone>();
    public readonly List<HavenWorldPlan.Node> Nodes = new List<HavenWorldPlan.Node>();
    /// <summary>Small scenes beside the ways: Kind indexes the land's Trail Scenes, Set is the land.</summary>
    public readonly List<HavenWorldPlan.Placed> Scenes = new List<HavenWorldPlan.Placed>();
    /// <summary>How long each step of Make took, in milliseconds.</summary>
    public readonly List<(string step, long milliseconds)> Timings = new List<(string, long)>();

    private readonly int[] landGrid;
    private readonly int gridWidth, gridHeight;
    private readonly Rect havenTile;
    private readonly System.Random random;
    private readonly Vector2 noise;

    private HavenWorldMap(HavenWorldMapRecipe recipe, Color32[] landPixels, int width, int height, HavenWorldPlan haven, int seed)
    {
        Recipe = recipe;
        Haven = haven;
        Seed = seed;
        Bounds = recipe.Bounds;
        random = new System.Random(seed);
        noise = new Vector2(Range(0f, 1000f), Range(0f, 1000f));
        gridWidth = Mathf.Max(1, width);
        gridHeight = Mathf.Max(1, height);
        landGrid = ReadLands(recipe, landPixels, gridWidth, gridHeight);
        Vector2Int portalTile = TileOf(Vector2.zero);
        havenTile = TileRect(portalTile);
        HomeLand = PictureLand(Vector2.zero);
    }

    /// <summary>
    /// Plans the world. <paramref name="landPixels"/> is the land map, rows from the south (as Texture2D.GetPixels32 gives them),
    /// <paramref name="width"/> by <paramref name="height"/>; <paramref name="haven"/> the Haven's plan for the keep mask (null: none).
    /// </summary>
    public static HavenWorldMap Make(HavenWorldMapRecipe recipe, Color32[] landPixels, int width, int height, HavenWorldPlan haven, int? seed = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var map = new HavenWorldMap(recipe, landPixels, width, height, haven, seed ?? recipe.seed);
        void Lap(string step)
        {
            map.Timings.Add((step, clock.ElapsedMilliseconds));
            clock.Restart();
        }

        map.PlaceBenches();
        map.SampleGround();
        map.SampleWater();
        Lap("benches and water");
        map.KeepHavenWays();
        map.PlaceRoads();
        map.CrossWater(0);
        map.FordRivers();
        Lap("roads");
        // The borders close round the roads' crossings, and the ground is sampled again with their cliffs whole.
        map.CloseBorders();
        map.SampleGround();
        map.FindReachable();
        Lap("borders");
        map.StandTodaysPlaces();
        map.PlacePlaces();
        map.PlaceGlades();
        map.FillTheGlades();
        map.PlaceSources();
        int linked = map.Ways.Count;
        map.LinkKept();
        map.LinkPlaces();
        map.LinkSources();
        map.LinkHighPlaces();
        map.LinkStones();
        map.CrossWater(linked);
        map.FindReachable();
        map.MarkForks();
        Lap("places and trails");
        map.PlaceZones();
        map.PlaceNodes();
        map.KeepThePace();
        map.PlaceScenes();
        map.DressTheRing();
        map.ShapeFords();
        map.CheckShores();
        Lap("creatures, resources, scenes");
        map.Measure();
        Lap("measures");
        return map;
    }

    /// <summary>Plans the world from the recipe's own land map (read from its file, whatever its import settings).</summary>
    public static HavenWorldMap Make(HavenWorldMapRecipe recipe, HavenWorldPlan haven, int? seed = null)
    {
        ReadLandMap(recipe, out Color32[] pixels, out int width, out int height);
        return Make(recipe, pixels, width, height, haven, seed);
    }

    /// <summary>The recipe's land map as pixels, rows from the south; false (and one empty pixel) when it has none.</summary>
    public static bool ReadLandMap(HavenWorldMapRecipe recipe, out Color32[] pixels, out int width, out int height)
    {
        string path = recipe.landMap != null ? UnityEditor.AssetDatabase.GetAssetPath(recipe.landMap) : null;
        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
        {
            pixels = new Color32[1];
            width = height = 1;
            return false;
        }

        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        // LoadImage reads PNG and JPEG only; another file (TGA, PSD, EXR) would leave Unity's small stand-in picture, read as lands.
        if (!texture.LoadImage(System.IO.File.ReadAllBytes(path)))
        {
            Object.DestroyImmediate(texture);
            pixels = new Color32[1];
            width = height = 1;
            return false;
        }

        pixels = texture.GetPixels32();
        width = texture.width;
        height = texture.height;
        Object.DestroyImmediate(texture);
        return true;
    }

    // ------------------------------------------------------------------ lands

    /// <summary>The land a point lies in: the land of its bench, so a border follows the cliff lines between benches. -1: none.</summary>
    public int LandOf(Vector2 point) => KeepWeight(point) >= 0.5f ? HomeLand : SiteLand(point);

    /// <summary>The land a point of the ground is painted as: borders wander a few metres about the benches' straight edges.</summary>
    public int PaintLandOf(Vector2 point)
    {
        float Wave(float metres, float salt) => Mathf.PerlinNoise((point.x - Bounds.xMin) / metres + salt, (point.y - Bounds.yMin) / metres + salt * 0.7f) - 0.5f;
        var off = new Vector2(Wave(34f, 11.3f), Wave(34f, 47.9f)) * 22f + new Vector2(Wave(11f, 83.1f), Wave(11f, 29.7f)) * 7f;
        return LandOf(point + off * (1f - KeepWeight(point)));
    }

    /// <summary>The land under a point on the picture itself (a pixel per Metres Per Pixel from the world's south-west corner), -1
    /// where its colour is no land's or the picture does not reach. A point past the world's edge reads the edge's pixel.</summary>
    public int PictureLand(Vector2 point)
    {
        float metres = Mathf.Max(0.01f, Recipe.metresPerPixel);
        int x = Mathf.FloorToInt((Mathf.Clamp(point.x, Bounds.xMin, Bounds.xMax - 0.01f) - Bounds.xMin) / metres);
        int y = Mathf.FloorToInt((Mathf.Clamp(point.y, Bounds.yMin, Bounds.yMax - 0.01f) - Bounds.yMin) / metres);
        return x < gridWidth && y < gridHeight ? landGrid[y * gridWidth + x] : -1;
    }

    /// <summary>The land map's size in pixels, and the size the world needs at Metres Per Pixel.</summary>
    public Vector2Int PictureSize => new Vector2Int(gridWidth, gridHeight);

    public Vector2Int PictureSizeNeeded => new Vector2Int(Mathf.RoundToInt(Bounds.width / Mathf.Max(0.01f, Recipe.metresPerPixel)),
                                                          Mathf.RoundToInt(Bounds.height / Mathf.Max(0.01f, Recipe.metresPerPixel)));

    public WorldLand Land(int index) => index >= 0 && index < Recipe.lands.Count ? Recipe.lands[index] : null;

    public string LandName(int index) => Land(index) != null ? Land(index).name : "no land";

    // Each pixel's land: its colour's nearest key, if near enough (a painter's soft brush or a saved JPEG shifts colours a little).
    private static int[] ReadLands(HavenWorldMapRecipe recipe, Color32[] pixels, int width, int height)
    {
        var grid = new int[width * height];
        var known = new Dictionary<int, int>();
        for (int i = 0; i < grid.Length; i++)
        {
            Color32 c = pixels != null && i < pixels.Length ? pixels[i] : new Color32(0, 0, 0, 0);
            int packed = (c.r << 16) | (c.g << 8) | c.b | (c.a < 128 ? 1 << 24 : 0);
            if (!known.TryGetValue(packed, out int land))
            {
                land = -1;
                int best = 40 * 40 * 3;
                for (int k = 0; c.a >= 128 && k < recipe.lands.Count; k++)
                {
                    Color32 key = recipe.lands[k].key;
                    int dr = c.r - key.r, dg = c.g - key.g, db = c.b - key.b;
                    int distance = dr * dr + dg * dg + db * db;
                    if (distance < best)
                    {
                        best = distance;
                        land = k;
                    }
                }

                known[packed] = land;
            }

            grid[i] = land;
        }

        return grid;
    }

    // ------------------------------------------------------------------ tiles

    public Vector2Int TileOf(Vector2 point) => new Vector2Int(Mathf.FloorToInt((point.x - Recipe.origin.x) / Recipe.tileSize),
                                                              Mathf.FloorToInt((point.y - Recipe.origin.y) / Recipe.tileSize));

    public Rect TileRect(Vector2Int tile) => new Rect(Recipe.origin + (Vector2)tile * Recipe.tileSize, Vector2.one * Recipe.tileSize);

    /// <summary>True on the Haven's own tile, the one the portal stands on.</summary>
    public bool OnHavenTile(Vector2 point) => havenTile.Contains(point);

    // ------------------------------------------------------------------ the keep mask

    /// <summary>How much of the Haven is kept at a point: 1 inside the keep mask, easing to 0 over Keep Blend, and to 0 at the Haven
    /// tile's seams with other tiles (the next tile's benches meet the Haven's tile there, so no step is left at a seam).</summary>
    public float KeepWeight(Vector2 point)
    {
        if (Haven == null || !havenTile.Contains(point))
        {
            return 0f;
        }

        float seam = float.MaxValue;
        if (havenTile.xMin > Bounds.xMin + 0.5f)
        {
            seam = point.x - havenTile.xMin;
        }

        if (havenTile.xMax < Bounds.xMax - 0.5f)
        {
            seam = Mathf.Min(seam, havenTile.xMax - point.x);
        }

        if (havenTile.yMin > Bounds.yMin + 0.5f)
        {
            seam = Mathf.Min(seam, point.y - havenTile.yMin);
        }

        if (havenTile.yMax < Bounds.yMax - 0.5f)
        {
            seam = Mathf.Min(seam, havenTile.yMax - point.y);
        }

        float weight = 1f - Smooth(KeepOutside(point) / Recipe.keepBlend);
        return seam < float.MaxValue ? weight * Smooth(seam / Recipe.keepBlend) : weight;
    }

    // ------------------------------------------------------------------ the forest wall

    /// <summary>Metres from a point to the world's edge (negative outside it).</summary>
    public float EdgeDistance(Vector2 point) =>
        Mathf.Min(Mathf.Min(point.x - Bounds.xMin, Bounds.xMax - point.x), Mathf.Min(point.y - Bounds.yMin, Bounds.yMax - point.y));

    /// <summary>How far inside the edge the forest wall runs at a point: today's rim on the Haven's tile, the wall's own inset elsewhere,
    /// easing over 100 m, wandering either way.</summary>
    public float WallInset(Vector2 point)
    {
        float fromHaven = Mathf.Max(0f, Mathf.Max(havenTile.xMin - point.x, point.x - havenTile.xMax));
        fromHaven = Mathf.Max(fromHaven, Mathf.Max(havenTile.yMin - point.y, point.y - havenTile.yMax));
        float inset = Mathf.Lerp(Recipe.havenWallInset, Recipe.wallInset, Smooth(fromHaven / 100f));
        return inset + (Perlin(point, 90f, 7.3f) - 0.5f) * 2f * Recipe.wallWander;
    }

    /// <summary>True on ground the player can walk: inside the forest wall, on a land.</summary>
    public bool Playable(Vector2 point, float margin = 0f) =>
        EdgeDistance(point) > WallInset(point) + margin && (KeepWeight(point) >= 0.5f || SiteLand(point) >= 0);

    // ------------------------------------------------------------------ ground

    /// <summary>The ground, in metres above the portal's ground: the Haven's plan inside the keep mask, the benches outside.</summary>
    public float Height(Vector2 point)
    {
        float ground = BenchHeight(point);
        float keep = KeepWeight(point);
        return keep <= 0f ? ground : Mathf.Lerp(ground, Haven.Height(point), keep);
    }

    // ------------------------------------------------------------------ helpers

    private float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);

    private float Perlin(Vector2 point, float scale, float salt) =>
        Mathf.PerlinNoise((point.x + noise.x + salt) / scale, (point.y + noise.y - salt) / scale);

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
