using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;

/// <summary>
/// A stretch of the forest wall along a land tile's south edge (Docs/HavenWorldMapPlan_2026-12-11.md §6, step 1.3), in its four
/// bands from the playable ground outwards:
/// <list type="number">
/// <item>a fringe of young cedars, saplings and shrubs on a lobed edge, with a strip of open ground before it;</item>
/// <item>a thicket at the wall line: fallen trunks lying along it, stumps, boulders and shrubs, so the stop is seen;</item>
/// <item>deep forest from the wall line to the tile's edge, dense, with the mist thicker deeper in;</item>
/// <item>a skirt past the edge: a low terrain of forest for the horizon, with no collider, no NavMesh and no shadows.</item>
/// </list>
/// The wall line wanders about its inset from the edge and turns down to the edge at both ends of the stretch, closing the deep
/// band. An invisible wall of boxes on the World Edge layer stands in the thicket, a little in from its playable side (the
/// player's stop: in among its stumps and shrubs, at its trunks), and NavMesh Not-Walkable volumes cover what lies past it, the
/// thicket, the deep band and the skirt (every agent's stop: the NavMesh ignores terrain trees). The NavMesh runs up to the stop,
/// so whatever follows the player there can reach them.
/// </summary>
public static class LandTileWall
{
    public const string LayerName = "World Edge";
    public const string WallName = "Land Forest Wall";
    public const float WallHeight = 30f, WallThickness = 1f;
    private const float EndRun = 20f, Step = 10f, VolumeCell = 2.5f;

    // How far the skirt reaches in under the tile's edge, and how far below the tile's ground it lies there: tucked under, the
    // seam never opens a crack (the two terrains are not stitched, and each lowers its detail on its own).
    private const float Tuck = 6f, TuckDrop = 1f;

    /// <summary>The wall's line and the bands about it, west to east.</summary>
    public sealed class Line
    {
        public readonly List<Vector2> Points = new List<Vector2>();
        public readonly float EdgeZ, From, To;
        public readonly LandTileRecipe Recipe;

        public Line(LandTileRecipe recipe, float edgeZ, float from, float to)
        {
            Recipe = recipe;
            EdgeZ = edgeZ;
            From = from;
            To = to;
            float salt = recipe.seed * 0.173f % 500f;
            Points.Add(new Vector2(from, edgeZ));
            for (float x = from + EndRun; x <= to - EndRun + 0.01f; x += Step)
            {
                // Broad bends and small ones on them, about the inset.
                float wander = (Mathf.PerlinNoise(x / 90f + salt, 7.3f) - 0.5f) * 2f + (Mathf.PerlinNoise(x / 23f + salt, 19.1f) - 0.5f) * 0.6f;
                Points.Add(new Vector2(x, edgeZ + recipe.wallInset + wander * recipe.wallWander));
            }

            Points.Add(new Vector2(to, edgeZ));
        }

        /// <summary>The wall line's z at x (the line runs west to east, so one z for each x in the stretch).</summary>
        public float WallZ(float x)
        {
            if (x <= From || x >= To)
            {
                return EdgeZ;
            }

            for (int i = 1; i < Points.Count; i++)
            {
                if (x <= Points[i].x)
                {
                    float t = Mathf.InverseLerp(Points[i - 1].x, Points[i].x, x);
                    return Mathf.Lerp(Points[i - 1].y, Points[i].y, t);
                }
            }

            return EdgeZ;
        }

        /// <summary>Between the wall line and the tile's edge: the deep band.</summary>
        public bool Deep(Vector2 point) => point.x > From && point.x < To && point.y >= EdgeZ && point.y < WallZ(point.x);

        /// <summary>Metres from the wall line, for a point on the playable side of it.</summary>
        public float Distance(Vector2 point)
        {
            float nearest = float.MaxValue;
            for (int i = 1; i < Points.Count; i++)
            {
                Vector2 a = Points[i - 1], ab = Points[i] - a;
                float along = Mathf.Clamp01(Vector2.Dot(point - a, ab) / ab.sqrMagnitude);
                nearest = Mathf.Min(nearest, Vector2.Distance(point, a + ab * along));
            }

            return nearest;
        }

        /// <summary>How far the fringe reaches from the wall line here (lobes of bays and headlands).</summary>
        public float FringeEnd(float x) =>
            Recipe.thicketDepth + Recipe.fringeDepth * Mathf.Lerp(0.55f, 1.4f, Mathf.PerlinNoise(x / 45f + Recipe.seed * 0.011f, 3.7f));

        /// <summary>How far from the wall line the tile's own woods give way, the fringe and a strip of open ground before it.</summary>
        public float ClearEnd(float x) => FringeEnd(x) + Mathf.Lerp(3f, 14f, Mathf.PerlinNoise(x / 31f + 41.9f, Recipe.seed * 0.007f));

        /// <summary>
        /// How far the player's stop stands from the wall line, inside the thicket: the player walks in among its stumps and shrubs
        /// and is stopped at its trunks, and never stands out of reach of what follows them (the NavMesh runs up to the stop).
        /// </summary>
        public float StopDepth => Recipe.thicketDepth * 0.7f;

        /// <summary>The stop's line: the wall line moved <see cref="StopDepth"/> to the playable side, its ends on the tile's edge.</summary>
        public List<Vector2> StopPoints()
        {
            var stop = new List<Vector2>(Points.Count);
            for (int i = 0; i < Points.Count; i++)
            {
                Vector2 before = i > 0 ? Inside(Points[i - 1], Points[i]) : Vector2.zero;
                Vector2 after = i < Points.Count - 1 ? Inside(Points[i], Points[i + 1]) : Vector2.zero;
                Vector2 normal = (before + after).normalized;
                float cos = Vector2.Dot(normal, i > 0 ? before : after); // a mitre: the offset lines of both segments meet here
                stop.Add(Points[i] + normal * (StopDepth / Mathf.Max(0.5f, cos)));
            }

            // The ends slid along their segments back down onto the edge.
            stop[0] = OntoEdge(stop[1], stop[0]);
            stop[stop.Count - 1] = OntoEdge(stop[stop.Count - 2], stop[stop.Count - 1]);
            return stop;
        }

        // The normal of a to-b on the playable side: north of the main run, outwards (west or east) on the ends' segments.
        private static Vector2 Inside(Vector2 a, Vector2 b)
        {
            Vector2 along = (b - a).normalized, inside = new Vector2(-along.y, along.x);
            return inside.y < 0f ? -inside : inside;
        }

        // The point on the line from q through p where it meets the tile's edge.
        private Vector2 OntoEdge(Vector2 q, Vector2 p) =>
            Mathf.Approximately(p.y, q.y) ? new Vector2(p.x, EdgeZ) : q + (p - q) * ((EdgeZ - q.y) / (p.y - q.y));

        /// <summary>Within the wall's bands (the deep band, the thicket, the fringe and the open strip before it), or
        /// <paramref name="margin"/> metres of them.</summary>
        public bool Bands(Vector2 point, float margin) =>
            Deep(point) || (point.y >= EdgeZ - margin && Distance(point) < ClearEnd(point.x) + margin);

        /// <summary>The mist's amount the wall asks for here: thick in the deep band, thicker deeper in; none on the playable side.</summary>
        public float Mist(Vector2 point)
        {
            if (!Deep(point))
            {
                return 0f;
            }

            float wall = WallZ(point.x), depth = Mathf.Max(1f, wall - EdgeZ);
            return Mathf.Lerp(0.7f, 1f, Mathf.Clamp01((wall - point.y) / depth));
        }

        public float Length
        {
            get
            {
                float length = 0f;
                for (int i = 1; i < Points.Count; i++)
                {
                    length += Vector2.Distance(Points[i - 1], Points[i]);
                }

                return length;
            }
        }
    }

    /// <summary>The wall along a tile's south edge from the recipe, or null for none (or a stretch not on the tile).</summary>
    public static Line For(LandTileRecipe recipe, Vector2 origin, float size)
    {
        if (recipe.wallLength <= 0f)
        {
            return null;
        }

        float from = Mathf.Max(origin.x + 1f, recipe.wallFrom), to = Mathf.Min(origin.x + size - 1f, recipe.wallFrom + recipe.wallLength);
        return to - from < 2f * EndRun + Step ? null : new Line(recipe, origin.y, from, to);
    }

    // ----- Trees -----

    // The kinds of each band, and their picking, are HavenWorldTiles.Edge's too: the whole world's wall is this one.
    internal static readonly (string Name, float Weight)[] Tall =
    {
        ("Cedar Giant A", 1f), ("Cedar Giant B", 1f), ("Cedar Tall A", 2f), ("Cedar Tall B", 2f), ("Cedar Spire", 2f), ("Cedar C", 1.5f),
        ("Cedar D", 1.5f), ("Cedar A", 1f), ("Cedar B", 1f), ("Cedar Slender", 1.5f), ("Dead Cedar", 0.4f),
    };

    internal static readonly (string Name, float Weight)[] Logs =
    {
        ("Fallen Cedar A", 2f), ("Fallen Cedar B", 2f), ("Fallen Trunk", 2f), ("Rotten Log A", 1.5f), ("Rotten Log B", 1f), ("Mossy Log", 1f),
        ("Mossy Rotten Log", 0.6f),
    };

    internal static readonly (string Name, float Weight)[] Rubble =
    {
        ("Stump A", 1f), ("Stump B", 1f), ("Stump C", 1f), ("Snag Stump", 0.8f), ("Mossy Boulder A", 0.8f), ("Mossy Boulder B", 0.8f),
        ("Forest Shrub A", 1.5f), ("Forest Shrub B", 1.5f), ("Broadleaf Shrub", 1.2f), ("Young Cedar Bushy", 1.5f),
    };

    internal static readonly (string Name, float Weight)[] Young =
    {
        ("Young Cedar", 2f), ("Young Cedar Small", 1.5f), ("Young Cedar Bushy", 1.5f), ("Cedar Sapling", 1.5f), ("Maple Sapling A", 0.5f),
        ("Maple Sapling B", 0.5f), ("Forest Shrub A", 1f), ("Forest Shrub B", 1f), ("Broadleaf Shrub", 1f),
    };

    /// <summary>
    /// Plants the deep band, the thicket and the fringe on the tile's own trees (the woods' prototypes, found by name), after taking
    /// away the woods' trees from the deep band out to the open strip before the fringe. Returns a report.
    /// </summary>
    public static string Plant(Line line, Terrain terrain)
    {
        TerrainData data = terrain.terrainData;
        LandTileRecipe recipe = line.Recipe;
        (int[] Index, float[] Weight) tall = Pick(data, Tall), logs = Pick(data, Logs), rubble = Pick(data, Rubble), young = Pick(data, Young);
        if (tall.Index.Length == 0 || logs.Index.Length == 0)
        {
            return "no wall trees: the tile's woods have none of the cedars or logs the wall is planted with";
        }

        Vector3 origin = terrain.GetPosition(), size = data.size;
        Vector2 Point(TreeInstance tree) => new Vector2(origin.x + tree.position.x * size.x, origin.z + tree.position.z * size.z);
        // The woods give way out to the open strip along the main run; along the ends' segments, which turn down to the edge, only
        // as far as their thicket, so the clearing narrows towards the edge and the woods close in on the thicket there.
        float northmost = line.Points.Max(p => p.y) + 60f;
        bool Cleared(Vector2 point)
        {
            if (line.Deep(point))
            {
                return true;
            }

            if (point.y < line.EdgeZ || point.y > northmost || point.x < line.From - 60f || point.x > line.To + 60f)
            {
                return false;
            }

            float clear = Mathf.Lerp(recipe.thicketDepth + 2f, line.ClearEnd(point.x), Mathf.InverseLerp(line.EdgeZ, line.EdgeZ + recipe.wallInset, point.y));
            return line.Distance(point) < clear;
        }

        List<TreeInstance> trees = data.treeInstances.Where(tree => !Cleared(Point(tree))).ToList();
        int removed = data.treeInstanceCount - trees.Count;
        var random = new System.Random(recipe.seed + 700);
        int deep = 0, thicket = 0, fringe = 0;

        void Add(Vector2 point, (int[] Index, float[] Weight) set, float scaleLow, float scaleHigh, float rotation)
        {
            float u = (point.x - origin.x) / size.x, v = (point.y - origin.z) / size.z;
            if (u <= 0f || u >= 1f || v <= 0f || v >= 1f)
            {
                return;
            }

            float scale = Mathf.Lerp(scaleLow, scaleHigh, (float)random.NextDouble());
            trees.Add(new TreeInstance
            {
                prototypeIndex = Choose(set, random),
                position = new Vector3(u, data.GetInterpolatedHeight(u, v) / size.y, v),
                widthScale = scale,
                heightScale = scale * Mathf.Lerp(0.92f, 1.08f, (float)random.NextDouble()),
                rotation = rotation,
                color = Color.white,
                lightmapColor = Color.white,
            });
        }

        float Spin() => (float)random.NextDouble() * Mathf.PI * 2f;
        float Jitter(float amount) => ((float)random.NextDouble() - 0.5f) * 2f * amount;

        // 3. Deep forest: tall cedars on a jittered grid, with young ones under them.
        float spacing = recipe.deepSpacing, deepest = line.Points.Max(p => p.y);
        for (float z = line.EdgeZ + spacing * 0.5f; z < deepest; z += spacing)
        {
            for (float x = line.From + spacing * 0.5f; x < line.To; x += spacing)
            {
                var point = new Vector2(x + Jitter(spacing * 0.45f), z + Jitter(spacing * 0.45f));
                if (!line.Deep(point))
                {
                    continue;
                }

                bool under = young.Index.Length > 0 && random.NextDouble() < 0.18;
                Add(point, under ? young : tall, under ? 0.8f : 0.9f, under ? 1.1f : 1.25f, Spin());
                deep++;
            }
        }

        // 2. The thicket: along the wall line, trunks lying along it in two rows, and stumps, boulders and shrubs among them.
        for (int i = 1; i < line.Points.Count; i++)
        {
            Vector2 a = line.Points[i - 1], b = line.Points[i], along = (b - a).normalized;
            Vector2 inside = new Vector2(-along.y, along.x); // the wall runs west to east: north, the playable side, is to its left
            if (inside.y < 0f)
            {
                inside = -inside;
            }

            // The logs lie along their own x: turned so that x runs along the wall (a tree's rotation turns x to (cos, -sin)).
            float length = Vector2.Distance(a, b), heading = Mathf.Atan2(-along.y, along.x);
            for (float s = 0f; s < length; s += 1.8f)
            {
                Vector2 on = a + along * s;
                // Two rows of trunks: one on the line, one a few metres in, crossing it now and then.
                for (int row = 0; row < 2; row++)
                {
                    if (random.NextDouble() < (row == 0 ? 0.75 : 0.45))
                    {
                        float off = row == 0 ? 0.6f + Jitter(0.8f) : 3f + (float)random.NextDouble() * (recipe.thicketDepth * 0.5f);
                        Add(on + inside * off, logs, 0.9f, 1.3f, heading + Jitter(row == 0 ? 0.25f : 0.6f));
                        thicket++;
                    }
                }

                if (rubble.Index.Length > 0)
                {
                    int count = 2 + random.Next(3);
                    for (int k = 0; k < count; k++)
                    {
                        Add(on + inside * ((float)random.NextDouble() * recipe.thicketDepth) + along * Jitter(1.2f), rubble, 0.85f, 1.3f, Spin());
                        thicket++;
                    }
                }
            }
        }

        // 1. The fringe: young trees and shrubs, thick at the thicket, thinning out to the open strip, on a lobed edge.
        if (young.Index.Length > 0)
        {
            for (float x = line.From - 4f; x < line.To + 4f; x += 1.2f)
            {
                for (int k = 0; k < 4; k++)
                {
                    float reach = line.FringeEnd(x);
                    float distance = Mathf.Lerp(recipe.thicketDepth, reach, (float)random.NextDouble());
                    var point = new Vector2(x + Jitter(0.8f), line.WallZ(x) + distance);
                    float t = Mathf.InverseLerp(recipe.thicketDepth, reach, distance);
                    if (random.NextDouble() < 0.9f - 0.75f * t && line.Distance(point) >= recipe.thicketDepth)
                    {
                        Add(point, young, 0.75f, 1.2f, Spin());
                        fringe++;
                    }
                }
            }
        }

        data.SetTreeInstances(trees.ToArray(), true);
        terrain.Flush();
        return $"forest wall {line.Length:F0} m: {removed} woods trees taken away, {deep} deep, {thicket} in the thicket, {fringe} in the fringe";
    }

    internal static (int[] Index, float[] Weight) Pick(TerrainData data, (string Name, float Weight)[] wanted)
    {
        TreePrototype[] prototypes = data.treePrototypes;
        var index = new List<int>();
        var weight = new List<float>();
        foreach ((string name, float w) in wanted)
        {
            int found = System.Array.FindIndex(prototypes, p => p.prefab != null && p.prefab.name == name);
            if (found >= 0)
            {
                index.Add(found);
                weight.Add(w);
            }
        }

        return (index.ToArray(), weight.ToArray());
    }

    internal static int Choose((int[] Index, float[] Weight) set, System.Random random) => Choose(set, (float)random.NextDouble());

    internal static int Choose((int[] Index, float[] Weight) set, float share)
    {
        float total = set.Weight.Sum(), pick = share * total;
        for (int i = 0; i < set.Index.Length; i++)
        {
            pick -= set.Weight[i];
            if (pick <= 0f)
            {
                return set.Index[i];
            }
        }

        return set.Index[set.Index.Length - 1];
    }

    // ----- The stops -----

    /// <summary>
    /// The invisible wall (boxes on the World Edge layer along the stop's line) and the Not-Walkable volumes over everything past the
    /// stop (the thicket's far side, the deep band and the skirt), under one object in <paramref name="parent"/>. Returns a report.
    /// </summary>
    public static string Stops(Line line, Terrain terrain, Transform parent)
    {
        int layer = Layer();
        var wall = new GameObject(WallName) { layer = layer };
        wall.transform.SetParent(parent, false);
        GameObjectUtility.SetStaticEditorFlags(wall, StaticEditorFlags.BatchingStatic);
        float Ground(Vector2 point) => terrain.SampleHeight(new Vector3(point.x, 0f, point.y)) + terrain.GetPosition().y;
        List<Vector2> stop = line.StopPoints();
        int boxes = 0;
        for (int i = 1; i < stop.Count; i++)
        {
            // Boxes at most a step long (the ends' segments run some 70 m down to the edge), each from 2 m under the lowest ground
            // along it to the wall's height over the highest, the ground read every metre: no dip lets a walker under a box, no
            // rise lets them over it.
            int pieces = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(stop[i - 1], stop[i]) / Step));
            for (int k = 0; k < pieces; k++)
            {
                Vector2 a = Vector2.Lerp(stop[i - 1], stop[i], k / (float)pieces), b = Vector2.Lerp(stop[i - 1], stop[i], (k + 1f) / pieces);
                float length = Vector2.Distance(a, b), low = float.MaxValue, high = float.MinValue;
                int samples = Mathf.CeilToInt(length) + 1;
                for (int s = 0; s <= samples; s++)
                {
                    float ground = Ground(Vector2.Lerp(a, b, s / (float)samples));
                    low = Mathf.Min(low, ground);
                    high = Mathf.Max(high, ground);
                }

                float bottom = low - 2f, top = high + WallHeight - 2f;
                var box = new GameObject($"Wall {++boxes}") { layer = layer };
                box.transform.SetParent(wall.transform, false);
                Vector2 middle = (a + b) * 0.5f;
                box.transform.SetPositionAndRotation(new Vector3(middle.x, (bottom + top) * 0.5f, middle.y),
                    Quaternion.LookRotation(new Vector3(b.x - a.x, 0f, b.y - a.y)));
                // A little longer than its piece, so neighbours overlap at the bends and leave no gap to squeeze through.
                box.AddComponent<BoxCollider>().size = new Vector3(WallThickness, top - bottom, length + WallThickness * 2f);
                GameObjectUtility.SetStaticEditorFlags(box, StaticEditorFlags.BatchingStatic);
            }
        }

        // Not Walkable: cells of 2.5 m wholly past the stop, and the skirt's ground. Cells the stop's line crosses stay walkable: the
        // boxes stand in the NavMesh as a wall, so it runs right up to the stop on the playable side.
        int area = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");
        float floor = terrain.GetPosition().y - 10f, height = terrain.terrainData.size.y + 60f;
        float west = stop.Min(p => p.x) - VolumeCell, east = stop.Max(p => p.x) + VolumeCell;
        float north = stop.Max(p => p.y) + VolumeCell, behind = line.StopDepth - VolumeCell * 0.71f;
        bool Blocked(Vector2 point) => point.y >= line.EdgeZ && (line.Deep(point) || line.Distance(point) < behind);
        int volumes = 0;

        void Volume(float x0, float x1, float z0, float z1)
        {
            var mark = new GameObject($"Not Walkable {++volumes}");
            mark.transform.SetParent(wall.transform, false);
            mark.transform.position = new Vector3((x0 + x1) * 0.5f, floor + height * 0.5f, (z0 + z1) * 0.5f);
            var volume = mark.AddComponent<NavMeshModifierVolume>();
            volume.center = Vector3.zero;
            volume.size = new Vector3(x1 - x0, height, z1 - z0);
            volume.area = area;
        }

        for (float z = line.EdgeZ; z < north; z += VolumeCell)
        {
            float centre = z + VolumeCell * 0.5f, start = float.NaN;
            for (float x = west; x <= east + VolumeCell; x += VolumeCell)
            {
                bool blocked = x <= east && Blocked(new Vector2(x + VolumeCell * 0.5f, centre));
                if (blocked && float.IsNaN(start))
                {
                    start = x;
                }
                else if (!blocked && !float.IsNaN(start))
                {
                    Volume(start, x, z, z + VolumeCell);
                    start = float.NaN;
                }
            }
        }

        Volume(west, east, line.EdgeZ - line.Recipe.skirtDepth - Tuck, line.EdgeZ);
        return $"wall {boxes} boxes on the {LayerName} layer, {line.StopDepth:0.#} m into the thicket; {volumes} Not-Walkable volumes";
    }

    /// <summary>
    /// The World Edge layer's number (layer 9, named in Project Settings › Tags and Layers). Never picked here from the layers
    /// without a name: an unnamed layer may still be in use (the player's Starter Assets prefabs stand on unnamed layer 8).
    /// </summary>
    public static int Layer()
    {
        int layer = LayerMask.NameToLayer(LayerName);
        if (layer < 0)
        {
            throw new System.InvalidOperationException(
                $"No '{LayerName}' layer: name an unused layer so in Project Settings › Tags and Layers (the project uses layer 9).");
        }

        return layer;
    }

    // ----- The skirt -----

    /// <summary>
    /// The skirt past the tile's edge along the stretch: a low terrain of its own (data in <paramref name="folder"/>) tucked under
    /// the tile's edge, rising away into forested hills, painted with the woods' litter, planted with tall cedars; no collider, out of
    /// the NavMesh and of light bakes, casting no shadows, and never the World Builder's ground (<see cref="TerrainSkirt"/>). Only
    /// along the stretch: past its ends the tile's edge is open, and a skirt there would look like ground to walk on. Returns a report.
    /// </summary>
    public static string Skirt(Line line, Terrain tile, Transform parent, string folder, string name)
    {
        LandTileRecipe recipe = line.Recipe;
        if (recipe.skirtDepth <= 0f)
        {
            return "no skirt";
        }

        TerrainData source = tile.terrainData;
        float west = line.From, width = line.To - line.From, depth = recipe.skirtDepth;
        const int resolution = 129;
        var data = new TerrainData { heightmapResolution = resolution, alphamapResolution = 128, baseMapResolution = 128 };
        data.SetDetailResolution(32, 16);
        data.size = new Vector3(width, source.size.y, depth + Tuck);
        data.name = name + " Skirt";
        Vector3 corner = new Vector3(west, tile.GetPosition().y, line.EdgeZ - depth);
        float step = Mathf.Max(width, depth + Tuck) / (resolution - 1f);

        // The tile's lowest ground about a point (inside the tile), so the skirt's coarser samples never rise through it.
        float Lowest(float x, float z)
        {
            float lowest = float.MaxValue;
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    var at = new Vector3(x + dx * step * 0.5f, 0f, Mathf.Max(line.EdgeZ + 0.05f, z + dz * step * 0.5f));
                    lowest = Mathf.Min(lowest, tile.SampleHeight(at));
                }
            }

            return lowest;
        }

        var heights = new float[resolution, resolution];
        float salt = recipe.seed * 0.29f % 300f;
        for (int column = 0; column < resolution; column++)
        {
            float x = west + column / (resolution - 1f) * width;
            float edge = Lowest(x, line.EdgeZ) - TuckDrop;
            for (int row = 0; row < resolution; row++)
            {
                float z = corner.z + row / (resolution - 1f) * (depth + Tuck);
                if (z >= line.EdgeZ)
                {
                    heights[row, column] = Mathf.Clamp01((Lowest(x, z) - TuckDrop) / source.size.y); // under the tile's ground
                    continue;
                }

                float away = (line.EdgeZ - z) / depth; // 0 at the tile's edge, 1 at the far side
                float hills = Mathf.PerlinNoise(x / 140f + salt, z / 140f) * 28f + Mathf.PerlinNoise(x / 45f, z / 45f + salt) * 7f;
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(away * 1.6f)) * (8f + hills);
                heights[row, column] = Mathf.Clamp01((edge + rise) / source.size.y);
            }
        }

        data.SetHeights(0, 0, heights);
        // One layer, the woods' litter: the displacement keeps a 1024² height map per layer, so the tile's eight cost 42.7 MB here
        // for a horizon painted with one.
        TerrainLayer litter = System.Array.Find(source.terrainLayers, layer => layer != null && layer.name == "Cedar Litter");
        if (litter == null)
        {
            litter = System.Array.Find(source.terrainLayers, layer => layer != null);
        }

        data.terrainLayers = new[] { litter };
        var paint = new float[128, 128, 1];
        for (int y = 0; y < 128; y++)
        {
            for (int x = 0; x < 128; x++)
            {
                paint[y, x, 0] = 1f;
            }
        }

        data.SetAlphamaps(0, 0, paint);
        data.treePrototypes = source.treePrototypes;
        (int[] Index, float[] Weight) tall = Pick(data, Tall);
        var random = new System.Random(recipe.seed + 900);
        var trees = new List<TreeInstance>();
        float spacing = recipe.deepSpacing * 1.15f;
        for (float z = spacing * 0.5f; z < depth - 1f; z += spacing) // none on the part under the tile
        {
            for (float x = spacing * 0.5f; x < width; x += spacing)
            {
                float u = Mathf.Clamp01((x + ((float)random.NextDouble() - 0.5f) * spacing * 0.9f) / width);
                float v = Mathf.Clamp01((z + ((float)random.NextDouble() - 0.5f) * spacing * 0.9f) / (depth + Tuck));
                if (tall.Index.Length == 0)
                {
                    break;
                }

                float scale = Mathf.Lerp(0.95f, 1.3f, (float)random.NextDouble());
                trees.Add(new TreeInstance
                {
                    prototypeIndex = Choose(tall, random),
                    position = new Vector3(u, data.GetInterpolatedHeight(u, v) / data.size.y, v),
                    widthScale = scale, heightScale = scale, rotation = (float)random.NextDouble() * Mathf.PI * 2f,
                    color = Color.white, lightmapColor = Color.white,
                });
            }
        }

        data.SetTreeInstances(trees.ToArray(), true);
        AssetDatabase.CreateAsset(data, $"{folder}/{data.name}.asset");

        GameObject go = Terrain.CreateTerrainGameObject(data);
        go.name = data.name;
        go.transform.SetParent(parent, false);
        go.transform.position = corner;
        Object.DestroyImmediate(go.GetComponent<TerrainCollider>()); // the horizon only: nothing walks or lands on it
        var skirt = go.GetComponent<Terrain>();
        EditorUtility.CopySerialized(tile, skirt);
        skirt.terrainData = data;
        skirt.lightmapIndex = -1; // the copy brought the tile's lightmap place: the skirt is out of light bakes
        skirt.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        skirt.allowAutoConnect = false;
        skirt.groupingID = tile.groupingID + 2000; // never stitched to the tiles (decks keep out with + 1000)
        go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
        go.AddComponent<TerrainSkirt>();
        GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(tile.gameObject) & ~StaticEditorFlags.ContributeGI);
        TerrainDisplacementEditor.Apply(skirt);
        return $"skirt {width:F0} x {depth:F0} m, {trees.Count} trees";
    }
}
