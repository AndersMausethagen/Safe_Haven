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
/// band. An invisible wall of boxes on the World Edge layer stands on the line (the player's stop), and NavMesh Not-Walkable
/// volumes cover the thicket, the deep band and the skirt (every agent's stop: the NavMesh ignores terrain trees).
/// </summary>
public static class LandTileWall
{
    public const string LayerName = "World Edge";
    public const string WallName = "Land Forest Wall";
    public const float WallHeight = 30f, WallThickness = 1f;
    private const float EndRun = 20f, Step = 10f, VolumeRow = 5f, VolumeCell = 2.5f;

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

    private static readonly (string Name, float Weight)[] Tall =
    {
        ("Cedar Giant A", 1f), ("Cedar Giant B", 1f), ("Cedar Tall A", 2f), ("Cedar Tall B", 2f), ("Cedar Spire", 2f), ("Cedar C", 1.5f),
        ("Cedar D", 1.5f), ("Cedar A", 1f), ("Cedar B", 1f), ("Cedar Slender", 1.5f), ("Dead Cedar", 0.4f),
    };

    private static readonly (string Name, float Weight)[] Logs =
    {
        ("Fallen Cedar A", 2f), ("Fallen Cedar B", 2f), ("Fallen Trunk", 2f), ("Rotten Log A", 1.5f), ("Rotten Log B", 1f), ("Mossy Log", 1f),
        ("Mossy Rotten Log", 0.6f),
    };

    private static readonly (string Name, float Weight)[] Rubble =
    {
        ("Stump A", 1f), ("Stump B", 1f), ("Stump C", 1f), ("Snag Stump", 0.8f), ("Mossy Boulder A", 0.8f), ("Mossy Boulder B", 0.8f),
        ("Forest Shrub A", 1.5f), ("Forest Shrub B", 1.5f), ("Broadleaf Shrub", 1.2f), ("Young Cedar Bushy", 1.5f),
    };

    private static readonly (string Name, float Weight)[] Young =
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
        bool Cleared(Vector2 point) => line.Deep(point) || (point.x > line.From - 5f && point.x < line.To + 5f && point.y >= line.EdgeZ &&
                                                            line.Distance(point) < line.ClearEnd(point.x));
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

    private static (int[] Index, float[] Weight) Pick(TerrainData data, (string Name, float Weight)[] wanted)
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

    private static int Choose((int[] Index, float[] Weight) set, System.Random random)
    {
        float total = set.Weight.Sum(), pick = (float)random.NextDouble() * total;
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
    /// The invisible wall (boxes on the World Edge layer along the line) and the Not-Walkable volumes over the thicket, the deep
    /// band and the skirt, under one object in <paramref name="parent"/>. Returns a report.
    /// </summary>
    public static string Stops(Line line, Terrain terrain, Transform parent)
    {
        int layer = EnsureLayer();
        var wall = new GameObject(WallName) { layer = layer };
        wall.transform.SetParent(parent, false);
        GameObjectUtility.SetStaticEditorFlags(wall, StaticEditorFlags.BatchingStatic);
        float Ground(Vector2 point) => terrain.SampleHeight(new Vector3(point.x, 0f, point.y)) + terrain.GetPosition().y;
        for (int i = 1; i < line.Points.Count; i++)
        {
            Vector2 a = line.Points[i - 1], b = line.Points[i], middle = (a + b) * 0.5f;
            var box = new GameObject($"Wall {i}") { layer = layer };
            box.transform.SetParent(wall.transform, false);
            float low = Mathf.Min(Ground(a), Ground(b), Ground(middle));
            box.transform.SetPositionAndRotation(new Vector3(middle.x, low - 2f + WallHeight * 0.5f, middle.y),
                Quaternion.LookRotation(new Vector3(b.x - a.x, 0f, b.y - a.y)));
            // A little longer than its segment, so neighbours overlap at the bends and leave no gap to squeeze through.
            box.AddComponent<BoxCollider>().size = new Vector3(WallThickness, WallHeight, Vector2.Distance(a, b) + WallThickness * 2f);
            GameObjectUtility.SetStaticEditorFlags(box, StaticEditorFlags.BatchingStatic);
        }

        // Not Walkable: rows of boxes over every cell past the thicket's inner edge, out over the skirt.
        int area = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");
        float bottom = terrain.GetPosition().y - 10f, height = terrain.terrainData.size.y + 60f;
        float north = line.Points.Max(p => p.y) + line.Recipe.thicketDepth, south = line.EdgeZ - line.Recipe.skirtDepth;
        bool Blocked(Vector2 point) => point.x > line.From - 1f && point.x < line.To + 1f &&
                                       (point.y < line.EdgeZ || line.Deep(point) || line.Distance(point) < line.Recipe.thicketDepth);
        int volumes = 0;
        for (float z = south; z < north; z += VolumeRow)
        {
            float centre = z + VolumeRow * 0.5f, start = float.NaN;
            for (float x = line.From - VolumeCell; x <= line.To + VolumeCell; x += VolumeCell)
            {
                bool blocked = x <= line.To + 1f && Blocked(new Vector2(x + VolumeCell * 0.5f, centre));
                if (blocked && float.IsNaN(start))
                {
                    start = x;
                }
                else if (!blocked && !float.IsNaN(start))
                {
                    var mark = new GameObject($"Not Walkable {++volumes}");
                    mark.transform.SetParent(wall.transform, false);
                    mark.transform.position = new Vector3((start + x) * 0.5f, bottom + height * 0.5f, centre);
                    var volume = mark.AddComponent<NavMeshModifierVolume>();
                    volume.center = Vector3.zero;
                    volume.size = new Vector3(x - start, height, VolumeRow);
                    volume.area = area;
                    start = float.NaN;
                }
            }
        }

        return $"wall {line.Points.Count - 1} boxes on the {LayerName} layer, {volumes} Not-Walkable volumes";
    }

    /// <summary>The World Edge layer's number, named in the first free user layer if no layer has the name yet.</summary>
    public static int EnsureLayer()
    {
        int existing = LayerMask.NameToLayer(LayerName);
        if (existing >= 0)
        {
            return existing;
        }

        var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layers = tags.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; i++)
        {
            SerializedProperty layer = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(layer.stringValue))
            {
                layer.stringValue = LayerName;
                tags.ApplyModifiedPropertiesWithoutUndo();
                return i;
            }
        }

        throw new System.InvalidOperationException("No free layer for the World Edge wall.");
    }

    // ----- The skirt -----

    /// <summary>
    /// The skirt past the tile's edge along the stretch: a low terrain of its own (data in <paramref name="folder"/>) that meets the
    /// tile's edge and rises away into forested hills, painted with the woods' litter, planted with tall cedars; no collider, out of
    /// the NavMesh, casting no shadows. Returns a report.
    /// </summary>
    public static string Skirt(Line line, Terrain tile, Transform parent, string folder, string name)
    {
        LandTileRecipe recipe = line.Recipe;
        if (recipe.skirtDepth <= 0f)
        {
            return "no skirt";
        }

        TerrainData source = tile.terrainData;
        float west = line.From - 40f, width = line.To - line.From + 80f, depth = recipe.skirtDepth;
        const int resolution = 129;
        var data = new TerrainData { heightmapResolution = resolution, alphamapResolution = 128, baseMapResolution = 128 };
        data.SetDetailResolution(32, 16);
        data.size = new Vector3(width, source.size.y, depth);
        data.name = name + " Skirt";
        Vector3 corner = new Vector3(west, tile.GetPosition().y, line.EdgeZ - depth);
        var heights = new float[resolution, resolution];
        float salt = recipe.seed * 0.29f % 300f;
        for (int column = 0; column < resolution; column++)
        {
            float x = west + column / (resolution - 1f) * width;
            float edge = tile.SampleHeight(new Vector3(Mathf.Clamp(x, tile.GetPosition().x + 0.1f, tile.GetPosition().x + source.size.x - 0.1f), 0f,
                line.EdgeZ + 0.1f));
            for (int row = 0; row < resolution; row++)
            {
                float away = 1f - row / (resolution - 1f); // 0 at the tile's edge (the last row), 1 at the far side
                float z = corner.z + row / (resolution - 1f) * depth;
                float hills = Mathf.PerlinNoise(x / 140f + salt, z / 140f) * 28f + Mathf.PerlinNoise(x / 45f, z / 45f + salt) * 7f;
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(away * 1.6f)) * (8f + hills);
                heights[row, column] = Mathf.Clamp01((edge + rise) / source.size.y);
            }
        }

        data.SetHeights(0, 0, heights);
        data.terrainLayers = source.terrainLayers;
        int litter = System.Array.FindIndex(source.terrainLayers, layer => layer != null && layer.name == "Cedar Litter");
        var paint = new float[128, 128, source.terrainLayers.Length];
        for (int y = 0; y < 128; y++)
        {
            for (int x = 0; x < 128; x++)
            {
                paint[y, x, Mathf.Max(0, litter)] = 1f;
            }
        }

        data.SetAlphamaps(0, 0, paint);
        data.treePrototypes = source.treePrototypes;
        (int[] Index, float[] Weight) tall = Pick(data, Tall);
        var random = new System.Random(recipe.seed + 900);
        var trees = new List<TreeInstance>();
        float spacing = recipe.deepSpacing * 1.15f;
        for (float z = spacing * 0.5f; z < depth; z += spacing)
        {
            for (float x = spacing * 0.5f; x < width; x += spacing)
            {
                float u = Mathf.Clamp01((x + ((float)random.NextDouble() - 0.5f) * spacing * 0.9f) / width);
                float v = Mathf.Clamp01((z + ((float)random.NextDouble() - 0.5f) * spacing * 0.9f) / depth);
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
        skirt.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        skirt.allowAutoConnect = false;
        skirt.groupingID = tile.groupingID + 2000; // never stitched to the tiles (decks keep out with + 1000)
        go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
        GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(tile.gameObject));
        TerrainDisplacementEditor.Apply(skirt);
        return $"skirt {width:F0} x {depth:F0} m, {trees.Count} trees";
    }
}
