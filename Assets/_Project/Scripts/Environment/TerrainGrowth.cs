using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Grows a terrain's grass, bushes and Nordic plants from what it is painted with: patchy, by ground layer. Both the editor's
/// Grass and Plants tool and maps generated while a raid loads use it, so a generated forest grows the way a painted one does.
/// Needs a TerrainData that already has the detail prototypes (Short Grass, Tall Grass, Bush and the plants).
/// </summary>
public static class TerrainGrowth
{
    /// <summary>How much of each kind grows on a ground layer, from 0 to 1, and the colour grass takes from it.</summary>
    [Serializable]
    public struct Ground
    {
        public TerrainLayer layer;
        [Range(0f, 1f)] public float shortGrass;
        [Range(0f, 1f)] public float tallGrass;
        [Tooltip("How much of this ground the tall grass's patches cover: 0, the patches a lawn has always had (about half of it); 1, a " +
                 "meadow nearly everywhere, its patches only thicker and thinner (Troll Valley, the user 2026-12-02: \"the valley should " +
                 "be covered in swaying grass\"). Where tall grass stands the short lawn under it gives way, as it can't be seen there, " +
                 "so a meadow costs little more than a lawn.")]
        [Range(0f, 1f)] public float tallCover;
        [Range(0f, 1f)] public float bushes;
        [Tooltip("Ferns, berry shrubs, heather and wild flowers, in patches.")]
        [Range(0f, 1f)] public float plants;
        [Tooltip("Growth is gone at this share of the layer, so paths and rock stay bare, and thins just before it: terrain blending keeps a layer hidden under about this much. 0: no limit.")]
        [Range(0f, 1f)] public float bareAt;
        [Tooltip("The layer's average colour. Grass takes it on, and a map made while loading can't read it from the texture.")]
        public Color colour;
        [Tooltip("Extra grass where this layer meets another, thickest half way: a grassy verge along a path's edges (the user, " +
                 "2026-11-17: \"add some more green grass between the path and the moss\"). 0: none.")]
        [Range(0f, 1f)] public float verge;
    }

    /// <summary>One kind of plant grown in patches of its own, over whatever ground grows plants (Ground.plants).</summary>
    [Serializable]
    public sealed class Plant
    {
        [Tooltip("The detail prototype on the terrain, by name.")]
        public string prototype;
        [Tooltip("Off: none of this plant grows.")]
        public bool enabled = true;
        [Tooltip("How wide its patches are, in metres.")]
        [Min(1f)] public float patchSize = 7f;
        [Tooltip("How rare the patches are: 0.5 covers much of the ground, 0.8 only a few spots.")]
        [Range(0.3f, 0.95f)] public float rarity = 0.68f;
        [Tooltip("How thickly it grows inside a patch.")]
        [Range(0f, 1f)] public float thickness = 0.5f;
        [Tooltip("How many cells around it it clears of grass, so it isn't drowned in the lawn.")]
        [Range(0, 3)] public int clearing;
        [Tooltip("How much it loves the wet: towards water and in damp ground its patches spread and thicken. 0: it doesn't care.")]
        [Range(0f, 1f)] public float loveOfWet;
        [Tooltip("On: it grows only within Above Water of the nearest water's surface (a pond's, a river's or the fen's), on a generated " +
                 "map. Off, or on a map without that knowledge: wherever its patches say.")]
        public bool byWater;
        [Tooltip("With By Water: metres of ground above the water's surface it grows in, least and most. Below zero stands in the " +
                 "shallows (reeds -0.5 to 0.35, horsetail -0.3 to 0.4, sedge -0.1 to 0.6, marigold 0 to 0.3, cotton grass 0.05 to 0.8).")]
        public Vector2 aboveWater = new Vector2(0f, 0.5f);
        [Tooltip("How much it thickens where two kinds of ground meet (a path's verge, the moss's edge, a rock face's foot). 0: it doesn't care.")]
        [Range(0f, 1f)] public float atEdges;
        [Tooltip("How much it thickens within 1.5 m of a rock or a boulder, on a generated map. 0: it doesn't care.")]
        [Range(0f, 1f)] public float nearRocks;

        public Plant()
        {
        }

        public Plant(string prototype, float patchSize, float rarity, float thickness, int clearing, float loveOfWet = 0f)
        {
            this.prototype = prototype;
            this.patchSize = patchSize;
            this.rarity = rarity;
            this.thickness = thickness;
            this.clearing = clearing;
            this.loveOfWet = loveOfWet;
        }
    }

    /// <summary>
    /// What a generated map knows about each point beyond its paint, for the plants that care (Docs/WorldLookPlan_2026-11-17.md B5).
    /// Each is optional; a plant whose condition can't be asked grows as if it had none.
    /// </summary>
    public sealed class Surroundings
    {
        /// <summary>Metres of ground above the nearest water's surface (below zero: under it); NaN where no water is near.</summary>
        public Func<Vector3, float> AboveWater;
        /// <summary>True in water: nothing grows there but the plants whose water band reaches below the surface.</summary>
        public Func<Vector3, bool> InWater;
        /// <summary>0 to 1: how near a rock or boulder is (<see cref="NearRocks"/>).</summary>
        public Func<Vector3, float> NearRocks;
    }

    private const int SeedRange = 10007;
    private const float BareFrom = 0.7f;
    private const float StrayChance = 0.0015f;
    // How far Ground.tallCover moves the start of the tall grass's patches down the noise (0.5 at none, 0.05 at whole cover).
    private const float TallCoverReach = 0.45f;
    // How many more tall clumps a cell grows at whole Tall Cover.
    private const float TallCoverThickening = 0.6f;
    private const float WetSpread = 0.3f;
    private const float WetThickening = 2.5f;
    // The share of a water band at each end over which a plant thins out, so a band reads as a ragged margin rather than a contour line.
    private const float BandFade = 0.2f;
    /// <summary>Metres beyond a rock's edge over which Plant.nearRocks fades out.</summary>
    public const float RockReach = 1.5f;
    private const float RockCell = 0.5f;

    /// <summary>What a terrain grows when it says nothing else (the World tool's Fill), and what a new raid map starts from.
    /// Glowing plants aren't among them: they are painted by hand here, or named in a raid map's own list.</summary>
    public static readonly IReadOnlyList<Plant> DefaultPlants = new[]
    {
        new Plant("Fern", 1f / 0.11f, 0.64f, 0.5f, 1),
        new Plant("Blueberry", 1f / 0.15f, 0.66f, 0.6f, 1),
        new Plant("Lingonberry", 1f / 0.17f, 0.7f, 0.55f, 1),
        new Plant("Heather", 1f / 0.13f, 0.64f, 0.7f, 0),
        new Plant("White Flowers", 1f / 0.22f, 0.68f, 0.35f, 0),
        new Plant("Yellow Flowers", 1f / 0.2f, 0.74f, 0.3f, 0),
    };

    /// <summary>
    /// Replaces the grass, bush and listed plant layers with growth by ground layer. Other details are kept. Nothing grows where
    /// <paramref name="blocked"/> says so. <paramref name="plants"/> defaults to <see cref="DefaultPlants"/>; <paramref name="wetness"/>
    /// (0 to 1) thickens the plants that love the wet. <paramref name="vergeRoom"/> (0 to 1, all of it when null) is how much of a
    /// ground's verge may grow at a point: the paint alone can't tell a path's edge from other places it is half the paint (the
    /// middle of a narrow, feathered side path; leaves drifting over a trail), so a generated map says where its paths' edges are
    /// (RaidMapSurface.Paint). <paramref name="around"/> tells the plants that grow by water height, at edges or by rocks where those
    /// are; without it they grow as their patches say. Returns the number of cells with growth; 0 when the prototypes are missing.
    /// </summary>
    public static int Fill(Terrain terrain, IReadOnlyList<Ground> fills, int seed, Func<Vector3, bool> blocked = null,
        IReadOnlyList<Plant> plants = null, Func<Vector3, float> wetness = null, Func<Vector3, float> vergeRoom = null,
        Surroundings around = null)
    {
        plants ??= DefaultPlants;
        TerrainData data = terrain.terrainData;
        DetailPrototype[] prototypes = data.detailPrototypes;
        int Layer(string name) => Array.FindIndex(prototypes, p => p.prototype != null && p.prototype.name == name);
        int shortLayer = Layer("Short Grass"), tallLayer = Layer("Tall Grass"), bushLayer = Layer("Bush");
        if (shortLayer < 0 || tallLayer < 0 || bushLayer < 0)
        {
            return 0;
        }

        int resolution = data.detailResolution;
        int alphaWidth = data.alphamapWidth, alphaHeight = data.alphamapHeight;
        float[,,] weights = data.GetAlphamaps(0, 0, alphaWidth, alphaHeight);
        var amounts = new Ground[data.terrainLayers.Length];
        foreach (Ground fill in fills)
        {
            int index = Array.IndexOf(data.terrainLayers, fill.layer);
            if (index >= 0)
            {
                amounts[index] = fill;
            }
        }

        var plantLayers = new int[plants.Count];
        var plantCells = new int[plants.Count][,];
        bool anyLoveWet = false;
        Func<Vector3, float> aboveWater = around?.AboveWater;
        Func<Vector3, bool> inWater = around?.InWater;
        Func<Vector3, float> nearRocks = around?.NearRocks;
        // Only a plant that may stand in the shallows lets anything grow in water.
        bool anyInWater = false;
        for (int k = 0; k < plants.Count; k++)
        {
            plantLayers[k] = Layer(plants[k].prototype);
            plantCells[k] = new int[resolution, resolution];
            anyLoveWet |= plants[k].enabled && plants[k].loveOfWet > 0f;
            anyInWater |= plants[k].enabled && plantLayers[k] >= 0 && plants[k].byWater && aboveWater != null && plants[k].aboveWater.x < 0f;
        }

        var shortCells = new int[resolution, resolution];
        var tallCells = new int[resolution, resolution];
        var bushCells = new int[resolution, resolution];
        Vector3 origin = terrain.transform.position;
        float offset = seed % SeedRange * 17.31f;
        int grown = 0;
        for (int z = 0; z < resolution; z++)
        {
            for (int x = 0; x < resolution; x++)
            {
                float u = (x + 0.5f) / resolution, v = (z + 0.5f) / resolution;
                int ax = Mathf.Min((int)(u * alphaWidth), alphaWidth - 1), az = Mathf.Min((int)(v * alphaHeight), alphaHeight - 1);
                var point = new Vector3(origin.x + u * data.size.x, 0f, origin.z + v * data.size.z);
                float shortAmount = 0f, tallAmount = 0f, bushAmount = 0f, plantAmount = 0f, room = 1f, cover = 0f;
                // Asked once, and only where a ground has a verge.
                float edge = -1f;
                // Where two grounds meet, as a quarter of the verge term (4w(1-w) at its most): for the plants that crowd edges.
                float seam = 0f;
                for (int l = 0; l < amounts.Length; l++)
                {
                    float w = weights[az, ax, l];
                    seam = Mathf.Max(seam, w * (1f - w));
                    shortAmount += w * amounts[l].shortGrass;
                    tallAmount += w * amounts[l].tallGrass;
                    cover += w * amounts[l].tallCover;
                    if (amounts[l].verge > 0f)
                    {
                        if (edge < 0f)
                        {
                            edge = vergeRoom != null ? Mathf.Clamp01(vergeRoom(point)) : 1f;
                        }

                        // Half path, half moss: the verge, where the trodden edge greens over.
                        float verge = amounts[l].verge * 4f * w * (1f - w) * edge;
                        shortAmount += verge;
                        tallAmount += verge * 0.6f;
                    }

                    bushAmount += w * amounts[l].bushes;
                    plantAmount += w * amounts[l].plants;
                    if (amounts[l].bareAt > 0f)
                    {
                        room = Mathf.Min(room, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(amounts[l].bareAt * BareFrom, amounts[l].bareAt, w)));
                    }
                }

                shortAmount *= room;
                tallAmount *= room;
                bushAmount *= room;
                plantAmount *= room;
                if (shortAmount + tallAmount + bushAmount + plantAmount <= 0.01f)
                {
                    continue;
                }

                if (blocked != null && blocked(point))
                {
                    continue;
                }

                // In water only what stands in the shallows grows: no grass, no bushes.
                bool underWater = inWater != null && inWater(point);
                if (underWater && !anyInWater)
                {
                    continue;
                }

                // Patches: broad noise thins the lawn, a second noise gathers tall grass, rare spots grow bushes.
                float lawn = Mathf.PerlinNoise(point.x * 0.09f + offset, point.z * 0.09f);
                float tall = Mathf.PerlinNoise(point.x * 0.16f - offset, point.z * 0.16f + 3.7f);
                float bush = Mathf.PerlinNoise(point.x * 0.35f + 9.1f, point.z * 0.35f - offset);
                // Counts per cell, rounded with a little jitter so fractions still grow some clumps.
                float jitter = Mathf.Repeat(Mathf.Sin(x * 12.9898f + z * 78.233f) * 43758.547f, 1f);
                if (!underWater)
                {
                    shortCells[z, x] = Mathf.FloorToInt(2f * shortAmount * Mathf.Lerp(0.45f, 1f, lawn) + jitter);
                    // Tall Cover lowers where the patches start, from the middle of the noise down to nearly its bottom.
                    float patchFrom = 0.5f - TallCoverReach * cover;
                    // A meadow grows thicker too: up to half again as many clumps a cell.
                    float thick = 1f + TallCoverThickening * cover;
                    tallCells[z, x] = Mathf.FloorToInt(tallAmount * thick * Mathf.SmoothStep(0f, 1f, (tall - patchFrom) * 3.5f) + jitter);
                    // In a meadow the lawn under the tall grass gives way: hidden by it, it would only cost.
                    if (cover > 0f && tallCells[z, x] > 0)
                    {
                        shortCells[z, x] = Mathf.Max(0, shortCells[z, x] - Mathf.CeilToInt(cover * tallCells[z, x]));
                    }

                    bushCells[z, x] = bush > 1f - 0.12f * bushAmount && jitter < 0.15f ? 1 : 0;
                }

                float wet = anyLoveWet && wetness != null ? wetness(point) : 0f;
                // Asked once per cell, and only of the plants that care: the height over the water and the nearness of rocks.
                float above = float.NaN, rocky = -1f;
                bool askedAbove = false;
                for (int k = 0; k < plants.Count; k++)
                {
                    Plant plant = plants[k];
                    // Not on this terrain (no detail prototype for it): never drawn, so it mustn't clear the grass round it either.
                    if (!plant.enabled || plantLayers[k] < 0)
                    {
                        continue;
                    }

                    // A plant that grows by water height grows only in its band; in water nothing else does.
                    float band = 1f;
                    if (plant.byWater && aboveWater != null)
                    {
                        if (!askedAbove)
                        {
                            above = aboveWater(point);
                            askedAbove = true;
                        }

                        band = InBand(above, plant.aboveWater);
                        if (band <= 0f)
                        {
                            continue;
                        }
                    }
                    else if (underWater)
                    {
                        continue;
                    }

                    // Each plant grows in its own patches (noise), thinly, and a few strays scatter everywhere. Wet ground
                    // spreads the patches and thickens them, for the plants that love it; so do edges and rocks, for those that crowd them.
                    float scale = 1f / plant.patchSize;
                    float patch = Mathf.PerlinNoise(point.x * scale + 31.7f * (k + 1) + offset, point.z * scale - 17.3f * (k + 1));
                    float roll = Mathf.Repeat(Mathf.Sin(x * 12.9898f + z * 78.233f + (k + 1) * 3.17f) * 43758.547f, 1f);
                    float love = plant.loveOfWet * wet;
                    if (plant.atEdges > 0f || plant.nearRocks > 0f)
                    {
                        if (plant.nearRocks > 0f && rocky < 0f)
                        {
                            rocky = nearRocks != null ? Mathf.Clamp01(nearRocks(point)) : 0f;
                        }

                        // Inside a trail every layer meets another too (leaves drifting over it, the middle of a narrow side path
                        // once feathered), so the seam there is held back by the verge room, as the grassy verge is: the plants
                        // crowd the trail's edges, not its leaf drifts. Beyond the trails the room is whole and nothing changes.
                        float seamHere = 0f;
                        if (plant.atEdges > 0f)
                        {
                            if (edge < 0f)
                            {
                                edge = vergeRoom != null ? Mathf.Clamp01(vergeRoom(point)) : 1f;
                            }

                            seamHere = seam * edge;
                        }

                        float rocks = plant.nearRocks > 0f ? plant.nearRocks * rocky : 0f;
                        love = Thickening(love, plant.atEdges * 4f * seamHere, rocks);
                    }

                    float threshold = plant.rarity - love * WetSpread;
                    float thickness = plant.thickness * (1f + love * WetThickening);
                    bool inPatch = patch > threshold && roll < thickness * plantAmount * Mathf.InverseLerp(threshold, threshold + 0.12f, patch) * band;
                    plantCells[k][z, x] = inPatch || roll < StrayChance * plantAmount * band ? 1 : 0;
                }

                grown++;
            }
        }

        ClearGrassAroundPlants(plants, plantCells, shortCells, tallCells, resolution);
        data.SetDetailLayer(0, 0, shortLayer, shortCells);
        data.SetDetailLayer(0, 0, tallLayer, tallCells);
        data.SetDetailLayer(0, 0, bushLayer, bushCells);
        for (int k = 0; k < plants.Count; k++)
        {
            if (plantLayers[k] >= 0)
            {
                data.SetDetailLayer(0, 0, plantLayers[k], plantCells[k]);
            }
        }

        return grown;
    }

    /// <summary>
    /// How much a plant with a water band grows at <paramref name="above"/> metres over the nearest water: 1 inside the band, thinning
    /// to 0 over the band's outer fifth at each end, and 0 outside it or where no water is near (NaN). Bands below zero stand in water.
    /// </summary>
    public static float InBand(float above, Vector2 band)
    {
        if (float.IsNaN(above) || above < band.x || above > band.y)
        {
            return 0f;
        }

        float fade = Mathf.Max(0.01f, (band.y - band.x) * BandFade);
        return Mathf.SmoothStep(0f, 1f, Mathf.Min(above - band.x, band.y - above) / fade);
    }

    // Wet, edge and rock each thicken a plant (0 to 1); together they add up as chances do, so the sum never passes 1.
    private static float Thickening(float wet, float edge, float rocks) =>
        1f - (1f - Mathf.Clamp01(wet)) * (1f - Mathf.Clamp01(edge)) * (1f - Mathf.Clamp01(rocks));

    /// <summary>
    /// How near a rock is at each point, for <see cref="Plant.nearRocks"/>: 1 at a rock's edge, easing to 0 at <paramref name="reach"/>
    /// metres beyond it. <paramref name="rocks"/> are (world x, world z, radius in metres); they are stamped once into a grid of half-metre
    /// cells over the ground from <paramref name="origin"/> across <paramref name="size"/> (x and z), so asking is one lookup. Null when
    /// there are no rocks.
    /// </summary>
    public static Func<Vector3, float> NearRocks(Vector3 origin, Vector2 size, IReadOnlyList<Vector3> rocks, float reach = RockReach)
    {
        if (rocks == null || rocks.Count == 0 || size.x <= 0f || size.y <= 0f)
        {
            return null;
        }

        int columns = Mathf.CeilToInt(size.x / RockCell), rows = Mathf.CeilToInt(size.y / RockCell);
        var near = new byte[rows * columns];
        reach = Mathf.Max(0.01f, reach);
        foreach (Vector3 rock in rocks)
        {
            float radius = Mathf.Max(0f, rock.z);
            float x = rock.x - origin.x, z = rock.y - origin.z;
            float extent = radius + reach;
            int fromColumn = Mathf.Max(0, Mathf.FloorToInt((x - extent) / RockCell)), toColumn = Mathf.Min(columns - 1, Mathf.FloorToInt((x + extent) / RockCell));
            int fromRow = Mathf.Max(0, Mathf.FloorToInt((z - extent) / RockCell)), toRow = Mathf.Min(rows - 1, Mathf.FloorToInt((z + extent) / RockCell));
            for (int row = fromRow; row <= toRow; row++)
            {
                for (int column = fromColumn; column <= toColumn; column++)
                {
                    float dx = (column + 0.5f) * RockCell - x, dz = (row + 0.5f) * RockCell - z;
                    float beyond = Mathf.Sqrt(dx * dx + dz * dz) - radius;
                    if (beyond >= reach)
                    {
                        continue;
                    }

                    var value = (byte)Mathf.RoundToInt(255f * (beyond <= 0f ? 1f : 1f - beyond / reach));
                    int index = row * columns + column;
                    if (value > near[index])
                    {
                        near[index] = value;
                    }
                }
            }
        }

        return point =>
        {
            int column = (int)((point.x - origin.x) / RockCell), row = (int)((point.z - origin.z) / RockCell);
            return column < 0 || row < 0 || column >= columns || row >= rows ? 0f : near[row * columns + column] / 255f;
        };
    }

    // True when the prefab has a collider one can't walk through (a trigger is walked through).
    private static bool Solid(GameObject prefab)
    {
        if (prefab == null)
        {
            return false;
        }

        foreach (Collider collider in prefab.GetComponentsInChildren<Collider>(true))
        {
            if (!collider.isTrigger)
            {
                return true;
            }
        }

        return false;
    }

    private static void ClearGrassAroundPlants(IReadOnlyList<Plant> plants, int[][,] plantCells, int[,] shortCells, int[,] tallCells, int resolution)
    {
        for (int k = 0; k < plants.Count; k++)
        {
            int clearing = plants[k].clearing;
            for (int z = 0; z < resolution; z++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    if (plantCells[k][z, x] == 0)
                    {
                        continue;
                    }

                    for (int dz = -clearing; dz <= clearing; dz++)
                    {
                        for (int dx = -clearing; dx <= clearing; dx++)
                        {
                            int cz = z + dz, cx = x + dx;
                            if (cz >= 0 && cx >= 0 && cz < resolution && cx < resolution)
                            {
                                shortCells[cz, cx] = 0;
                                tallCells[cz, cx] = 0;
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>A top-down colour map of the terrain's paint, for grass to take on (GrassTerrainColour). The caller owns the texture.</summary>
    public static Texture2D BakeColour(Terrain terrain, IReadOnlyList<Ground> fills) =>
        ColourTexture(terrain.terrainData, GroundColours(terrain.terrainData, fills));

    /// <summary>The colour map's texture from <see cref="GroundColours"/>' pixels. The caller owns the texture.</summary>
    public static Texture2D ColourTexture(TerrainData data, Color32[] pixels)
    {
        var texture = new Texture2D(data.alphamapWidth, data.alphamapHeight, TextureFormat.RGBA32, false) { name = data.name + " Colour", wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    /// <summary>
    /// The terrain's paint as colour, one pixel per paint texel (alphamap width × height, row by row from the terrain's corner):
    /// each layer's Ground › Colour mixed by its weight. What grass takes on, and the colour a raid's ground light throws back.
    /// </summary>
    public static Color32[] GroundColours(TerrainData data, IReadOnlyList<Ground> fills)
    {
        int width = data.alphamapWidth, height = data.alphamapHeight;
        float[,,] weights = data.GetAlphamaps(0, 0, width, height);
        TerrainLayer[] layers = data.terrainLayers;
        var colours = new Color[layers.Length];
        foreach (Ground fill in fills)
        {
            int index = Array.IndexOf(layers, fill.layer);
            if (index >= 0)
            {
                colours[index] = fill.colour;
            }
        }

        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Color mixed = Color.black;
                for (int l = 0; l < colours.Length; l++)
                {
                    mixed += colours[l] * weights[y, x, l];
                }

                mixed.a = 1f;
                pixels[y * width + x] = mixed;
            }
        }

        return pixels;
    }

    /// <summary>
    /// Where trees and rocks stand, as a test for Fill: nothing grows through a trunk or a boulder. Far cheaper than a raycast per cell.
    /// What has no collider (pebbles, twigs, a patch of forest floor: walked through) keeps no grass off: it used to keep a metre and a half
    /// round each bare, a third of Troll Valley's ground with its hundreds of pebble patches (the user, 2026-12-02: "the valley should be
    /// covered in swaying grass").
    /// </summary>
    public static Func<Vector3, bool> UnderTrees(Terrain terrain)
    {
        TerrainData data = terrain.terrainData;
        int resolution = data.detailResolution;
        var covered = new bool[resolution, resolution];
        TreePrototype[] prototypes = data.treePrototypes;
        var radii = new float[prototypes.Length];
        for (int i = 0; i < prototypes.Length; i++)
        {
            GameObject source = prototypes[i].prefab != null ? PaintedColliders.Source(prototypes[i].prefab) : null;
            CapsuleCollider shape = source != null ? source.GetComponent<CapsuleCollider>() : null;
            // (No prefab at all: kept off as before, 0.5 m.)
            radii[i] = shape != null ? (shape.direction == 1 ? shape.radius : shape.height * 0.5f) : source == null || Solid(source) ? 0.5f : -1f;
        }

        float cellsPerMetreX = resolution / data.size.x, cellsPerMetreZ = resolution / data.size.z;
        foreach (TreeInstance tree in data.treeInstances)
        {
            if (radii[tree.prototypeIndex] < 0f)
            {
                continue;
            }

            float radius = radii[tree.prototypeIndex] * tree.widthScale + 0.2f;
            int cx = (int)(tree.position.x * resolution), cz = (int)(tree.position.z * resolution);
            int reachX = Mathf.CeilToInt(radius * cellsPerMetreX), reachZ = Mathf.CeilToInt(radius * cellsPerMetreZ);
            for (int z = Mathf.Max(0, cz - reachZ); z <= Mathf.Min(resolution - 1, cz + reachZ); z++)
            {
                for (int x = Mathf.Max(0, cx - reachX); x <= Mathf.Min(resolution - 1, cx + reachX); x++)
                {
                    covered[z, x] = true;
                }
            }
        }

        Vector3 origin = terrain.transform.position;
        return point =>
        {
            int x = Mathf.Clamp((int)((point.x - origin.x) * cellsPerMetreX), 0, resolution - 1);
            int z = Mathf.Clamp((int)((point.z - origin.z) * cellsPerMetreZ), 0, resolution - 1);
            return covered[z, x];
        };
    }
}
