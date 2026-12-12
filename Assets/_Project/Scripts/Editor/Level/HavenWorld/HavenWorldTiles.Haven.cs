using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using Object = UnityEngine.Object;

/// <summary>
/// The Haven's own tile made anew past the map's keep mask (Docs/HavenWorldMapPlan_2026-12-11.md step 5), in the world prototype only and
/// once for each prototype: what stood past the mask goes (its World Builder features cut where the mask ends, their ground given back),
/// the ground eases from the Haven's own into the map's benches, and paint, woods, grass, mist and the forest wall are made there as on
/// the world's other tiles. Inside the mask nothing changes. What the ring holds (creatures, things to gather, landmarks, dressing, rocks)
/// is stood anew each time the world's ways are laid, under "Haven Ring"; today's places past the mask are moved, not made again, so a
/// save knows them.
/// </summary>
public static partial class HavenWorldTiles
{
    public const string RingName = "Haven Ring";
    /// <summary>The prototype's own atlas (HavenWorldAtlas): what stands in for the Haven's while the prototype is played.</summary>
    public const string AtlasPath = Folder + "/Haven World R Atlas.asset";
    private const string RingMarker = "Haven Ring Made.txt";
    /// <summary>The trees a save of the old woods knew, each by where it stands now (TerrainTreeRemaps), for the Haven's move.</summary>
    public const string TreeRemapPath = Folder + "/Haven Tree Remap.asset";
    private const float Whole = 0.999f;      // ground kept this much is the Haven's own, untouched
    private const float KeptTrees = 0.15f;   // the least share of the old woods' trees to find again: two fifths of them lie inside the mask

    // What World Builder features of the Haven lie past the mask: gone, cut or whole.
    private enum Cut { Whole, Part, Gone }

    private static string RingMarkerPath => $"{Folder}/World Tiles/{RingMarker}";

    /// <summary>What of the map the ring is made from: a marker that holds another says the prototype's ring is another map's.</summary>
    internal static string RingPrint(HavenWorldMap map)
    {
        // Its lands' own rules (woods, paint, mist), then where everything stands and runs that the woods and the ground were made round.
        var print = new StringBuilder();
        map.Recipe.lands.Where(land => land.ofTheHaven).ToList().ForEach(land => print.Append(EditorJsonUtility.ToJson(land)));
        void Add(Vector2 at) => print.Append(Mathf.RoundToInt(at.x * 10f)).Append(',').Append(Mathf.RoundToInt(at.y * 10f)).Append(';');
        map.Places.Where(place => map.OnHavenTile(place.At)).ToList().ForEach(place => Add(place.At));
        foreach (HavenWorldPlan.Glade glade in map.Glades.Where(glade => map.OnHavenTile(glade.Centre)))
        {
            Add(glade.Centre);
            print.Append(Mathf.RoundToInt(glade.Radius * 10f)).Append(glade.Kind);
        }

        foreach (Vector2 point in map.Ways.SelectMany(way => way).Concat(map.Rivers.SelectMany(river => river.Line)).Concat(map.Lakes.SelectMany(lake => lake.Shore))
                     .Concat(map.Stones.Select(stone => stone.at)).Concat(map.Sources.Select(source => source.At)).Concat(map.Signs.Select(sign => sign.At))
                     .Concat(map.Scenes.Select(each => each.At)).Concat(WorldEdgeLine.Of(map).Points).Where(map.OnHavenTile))
        {
            Add(point);
        }

        for (float y = -490f; y < 500f; y += 35f)
        {
            for (float x = -490f; x < 500f; x += 35f)
            {
                print.Append(Mathf.RoundToInt(map.Height(new Vector2(x, y)) * 10f)).Append(map.LandOf(new Vector2(x, y))).Append(' ');
            }
        }

        return $"{map.Seed} {Hash128.Compute(print.ToString())}";
    }

    // Throws when the prototype's ring was made from another map, or never finished: asked before anything is taken away.
    private static void CheckRing(HavenWorldMap map)
    {
        if (map.RemakesHaven && File.Exists(RingMarkerPath) && !File.ReadAllText(RingMarkerPath).Contains(RingPrint(map)))
        {
            throw new InvalidOperationException("The Haven's ring in this prototype was made from another map, or not finished, and it is made once (the old ground is gone): " +
                                                "delete the prototype's folder, make the world prototype again and then its tiles.");
        }
    }

    // Makes the ring when this prototype's Haven has none yet.
    private static string RemakeHaven(HavenWorldMap map, WorldEdgeLine edge, Terrain haven, Scene scene, List<GameObject> grass, float gladeMist)
    {
        string print = RingPrint(map);
        if (File.Exists(RingMarkerPath))
        {
            return "the Haven's ring is made already";
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var report = new StringBuilder("the Haven's ring: ");
        TerrainData data = haven.terrainData;
        // From here on the old ring is gone: a making that stops half-way leaves a marker that names no map, so it is never gone on with.
        MarkRing("The Haven tile's ring was begun and not finished.");

        Progress("The Haven's ring: what stood there", 0.03f);
        report.Append(ClearRing(map, scene)).Append("; ").Append(CutFeatures(map, haven, scene)).Append("; ");
        BuildFeatures("the Haven's features past the kept ground did not give it back", true);
        Undo.ClearAll();

        Progress("The Haven's ring: its ground", 0.04f);
        report.Append(ShapeRing(map, haven, scene)).Append("; ");

        Progress("The Haven's ring: paint, woods, grass and mist", 0.05f);
        report.Append(PaintRing(map, haven)).Append("; ");
        report.Append(RingWoods(map, haven, data.treeInstances, out byte[] clearing)).Append("; ");
        report.Append(PlantEdge(map, edge, haven, clearing));
        report.Append(RingGrass(map, haven, grass)).Append("; mist: ").Append(RingMist(map, edge, haven, gladeMist));
        if (haven.TryGetComponent(out TerrainMoss moss))
        {
            moss.Rebuild();
        }

        GroundLayerPainter.RefreshDisplacement(haven);
        EditorUtility.SetDirty(data);
        MarkRing($"The Haven tile's ring was made anew from the map {print} (HavenWorldTiles.Haven); it is made once. Make the world " +
                 "prototype again to have the old one back.");
        Undo.ClearAll();
        return report.Append($"; {clock.Elapsed.TotalSeconds:F0} s").ToString();
    }

    private static void MarkRing(string words)
    {
        HavenLandTile.EnsureFolder(Path.GetDirectoryName(RingMarkerPath).Replace('\\', '/'));
        File.WriteAllText(RingMarkerPath, words + "\n");
        AssetDatabase.ImportAsset(RingMarkerPath);
    }

    // ----- What stood there -----

    private static Transform HavenContent(Scene scene)
    {
        GameObject content = SceneFolders.Find(scene, HavenWorldGenerator.ContentName);
        if (content == null)
        {
            throw new InvalidOperationException($"The prototype has no \"{HavenWorldGenerator.ContentName}\": the Haven's places and creatures stand under it.");
        }

        return content.transform;
    }

    // The least a thing's ground is kept: at its middle, and for water at the corners of what it draws.
    private static float LeastKept(HavenWorldMap map, Transform thing, bool whole)
    {
        float least = map.KeepWeight(Flat(thing.position));
        foreach (Renderer drawn in whole ? thing.GetComponentsInChildren<Renderer>() : Array.Empty<Renderer>())
        {
            Bounds box = drawn.bounds;
            foreach (Vector2 corner in new[] { new Vector2(-1f, -1f), new Vector2(-1f, 1f), new Vector2(1f, -1f), new Vector2(1f, 1f) })
            {
                least = Mathf.Min(least, map.KeepWeight(Flat(box.center) + corner * new Vector2(box.extents.x, box.extents.z)));
            }
        }

        return least;
    }

    // The generator's content past the mask: all of it but the places, which move (StandRing). A pond goes when any of its ground does.
    private static string ClearRing(HavenWorldMap map, Scene scene)
    {
        int gone = 0;
        void Clear(Transform group, float least)
        {
            foreach (Transform child in group.Cast<Transform>().ToList())
            {
                if (child.childCount > 0 && child.GetComponents<Component>().Length == 1 && !PrefabUtility.IsAnyPrefabInstanceRoot(child.gameObject)
                    && child.position.sqrMagnitude < 1f)
                {
                    Clear(child, least); // a folder
                }
                else if (map.OnHavenTile(Flat(child.position)) && LeastKept(map, child, least >= Whole) < least)
                {
                    Object.DestroyImmediate(child.gameObject);
                    gone++;
                }
            }
        }

        foreach (Transform group in HavenContent(scene))
        {
            if (group.name != "Points of Interest" && group.name != RingName)
            {
                Clear(group, group.name == "Water" ? Whole : 0.5f);
            }
        }

        return $"{gone} things of the old ring gone";
    }

    // The World Builder's features on the Haven's tile end where the mask does: paths as the map keeps them, rivers from where their new
    // upper course comes in, the rest where less than half of their ground is kept.
    private static string CutFeatures(HavenWorldMap map, Terrain haven, Scene scene)
    {
        var counts = new Dictionary<Cut, int> { [Cut.Whole] = 0, [Cut.Part] = 0, [Cut.Gone] = 0 };
        foreach (WorldFeature feature in Object.FindObjectsByType<WorldFeature>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                     .Where(feature => feature.gameObject.scene == scene && feature.Spline != null && feature.Spline.Count > 0).ToList())
        {
            List<Vector2> knots = Enumerable.Range(0, feature.Spline.Count).Select(k => Flat(feature.transform.TransformPoint(feature.Spline[k].Position))).ToList();
            if (!knots.Exists(map.OnHavenTile))
            {
                continue;
            }

            Cut cut = feature switch
            {
                PathFeature _ => CutPath(map, feature, knots),
                RiverFeature _ => CutRiver(map, feature, knots),
                _ => CutLine(map, feature, knots),
            };
            counts[cut]++;
            if (cut == Cut.Gone)
            {
                Object.DestroyImmediate(feature.gameObject);
            }
        }

        return $"features: {counts[Cut.Whole]} whole, {counts[Cut.Part]} cut, {counts[Cut.Gone]} gone";
    }

    // A path inside the mask stays; a road of the Haven's ends where the map's trunk road goes on from it; any other goes, for the map
    // lays its own to all it led to.
    private static Cut CutPath(HavenWorldMap map, WorldFeature path, List<Vector2> knots)
    {
        if (knots.TrueForAll(knot => map.KeepWeight(knot) >= Whole))
        {
            return Cut.Whole;
        }

        int inside = knots.FindIndex(knot => map.KeepWeight(knot) < Whole);
        List<Vector2> kept = map.Ways.Where((way, w) => map.WayKinds[w] == HavenWorldMap.WayKind.Kept && Vector2.Distance(way[0], knots[0]) < 4f)
            .FirstOrDefault(way => HavenWorldPlan.Near(new List<List<Vector2>> { way }, knots[Mathf.Max(0, inside - 1)], 3f));
        if (inside < 2 || kept == null)
        {
            return Cut.Gone;
        }

        Keep(path.Spline, 0, inside - 1);
        Vector2 end = kept[kept.Count - 1];
        if (Vector2.Distance(end, knots[inside - 1]) > 1.5f)
        {
            Vector3 local = path.transform.InverseTransformPoint(HavenLandTile.TryGround(end, out float y) ? new Vector3(end.x, y, end.y) : new Vector3(end.x, 0f, end.y));
            path.Spline.Add(new BezierKnot(local), TangentMode.AutoSmooth);
        }

        return Cut.Part;
    }

    private static Cut CutRiver(HavenWorldMap map, WorldFeature river, List<Vector2> knots)
    {
        // Named by their place in the Haven's plan, from 1 ("River 2", "Stream 5").
        if (!int.TryParse(river.name.Split(' ').Last(), out int number) || map.Haven == null || number < 1 || number > map.Haven.Rivers.Count)
        {
            return CutLine(map, river, knots);
        }

        Vector2 from = map.Haven.Rivers[number - 1][map.KeptFrom(number - 1)];
        int first = Enumerable.Range(0, knots.Count).OrderBy(k => (knots[k] - from).sqrMagnitude).First();
        if (map.KeptFrom(number - 1) == 0 || first == 0)
        {
            return Cut.Whole;
        }

        if (knots.Count - first < 2)
        {
            return Cut.Gone;
        }

        Keep(river.Spline, first, knots.Count - 1);
        return Cut.Part;
    }

    // A cliff, a ravine, a wall or an area: the longest run of it on ground kept by half. A ravine or an area is no use as a stump.
    private static Cut CutLine(HavenWorldMap map, WorldFeature feature, List<Vector2> knots)
    {
        List<bool> kept = knots.Select(knot => map.KeepWeight(knot) >= 0.5f).ToList();
        int count = kept.Count(k => k);
        if (count == knots.Count)
        {
            return Cut.Whole;
        }

        if (feature.IsArea || feature is LakeFeature || feature is IslandFeature || feature is StampFeature || feature is RavineFeature || feature is SetPieceFeature)
        {
            return count * 2 >= knots.Count ? Cut.Whole : Cut.Gone;
        }

        int best = 0, length = 0;
        for (int start = 0; start < knots.Count; start++)
        {
            int end = start;
            while (end < knots.Count && kept[end])
            {
                end++;
            }

            if (end - start > length)
            {
                best = start;
                length = end - start;
            }

            start = Mathf.Max(start, end);
        }

        if (length < 2)
        {
            return Cut.Gone;
        }

        feature.Spline.Closed = false;
        Keep(feature.Spline, best, best + length - 1);
        return Cut.Part;
    }

    // Knot by knot: the World Builder moves a feature's knot values along with each.
    private static void Keep(Spline spline, int first, int last)
    {
        for (int k = spline.Count - 1; k > last; k--)
        {
            spline.RemoveAt(k);
        }

        for (int k = 0; k < first; k++)
        {
            spline.RemoveAt(0);
        }
    }

    // ----- Its ground -----

    // The ground as it stands, easing into the map's benches past the mask; what stands between the two follows it.
    private static string ShapeRing(HavenWorldMap map, Terrain haven, Scene scene)
    {
        TerrainData data = haven.terrainData;
        Vector3 origin = haven.GetPosition(), size = data.size;
        int resolution = data.heightmapResolution;
        List<(Transform thing, float off)> standing = Standing(map, scene).Select(thing => (thing, thing.position.y - haven.SampleHeight(thing.position) - origin.y)).ToList();
        HandEdits.See(haven);
        float[,] heights = data.GetHeights(0, 0, resolution, resolution);
        int outside = 0;
        Parallel.For(0, resolution, row =>
        {
            int own = 0;
            for (int column = 0; column < resolution; column++)
            {
                var point = new Vector2(origin.x + column / (resolution - 1f) * size.x, origin.z + row / (resolution - 1f) * size.z);
                float keep = map.KeepWeight(point);
                if (keep >= 1f)
                {
                    continue;
                }

                // The map's ground is the plan's Haven eased into its benches: what the Haven's own ground differs from its plan by
                // (its features, what was sculpted by hand) eases out with it.
                float now = heights[row, column] * size.y + origin.y;
                float h = (map.Height(point) + (keep > 0f ? (now - map.Haven.Height(point)) * keep : 0f) - origin.y) / size.y;
                own += h < 0f || h > 1f ? 1 : 0;
                heights[row, column] = Mathf.Clamp01(h);
            }

            System.Threading.Interlocked.Add(ref outside, own);
        });
        data.SetHeights(0, 0, heights);
        HandEdits.Note(haven, new RectInt(0, 0, resolution, resolution));
        HandEdits.FinishAll();
        foreach ((Transform thing, float off) in standing)
        {
            Vector3 at = thing.position;
            at.y = haven.SampleHeight(at) + origin.y + off;
            thing.position = at;
        }

        return $"ground made{(outside > 0 ? $" ({outside} heights beyond the terrain's)" : "")}, {standing.Count} things moved with it";
    }

    // What was placed by hand or by the generator on ground that changes, each the smallest thing that stands by itself.
    private static List<Transform> Standing(HavenWorldMap map, Scene scene)
    {
        var found = new List<Transform>();
        void Walk(Transform parent)
        {
            foreach (Transform child in parent)
            {
                if (child.TryGetComponent(out Terrain _) || child.TryGetComponent(out WorldFeature _))
                {
                    continue;
                }

                bool folder = child.childCount > 0 && child.GetComponents<Component>().Length == 1 && !PrefabUtility.IsAnyPrefabInstanceRoot(child.gameObject);
                if (folder)
                {
                    Walk(child);
                }
                else if (map.OnHavenTile(Flat(child.position)) && map.KeepWeight(Flat(child.position)) < Whole && Mathf.Abs(child.position.x) + Mathf.Abs(child.position.z) > 1f)
                {
                    found.Add(child);
                }
            }
        }

        foreach (GameObject root in scene.GetRootGameObjects().Where(root => root.transform.childCount > 0))
        {
            Walk(root.transform);
        }

        return found;
    }

    // ----- Paint -----

    // The ring's lands painted as on the world's other tiles, in the layers the Haven's terrain holds (the planner counted them), eased in
    // by the mask.
    private static string PaintRing(HavenWorldMap map, Terrain haven)
    {
        TerrainData data = haven.terrainData;
        HavenWorldMap.TileReport planned = map.TileReports.First(tile => tile.Tile == map.TileOf(Vector2.zero));
        var held = new HashSet<TerrainLayer>(data.terrainLayers.Where(layer => layer != null));
        int resolution = data.alphamapResolution;
        var full = new RectInt(0, 0, resolution, resolution);
        var made = new List<TerrainPaintRules>();
        var skipped = new List<string>();
        TerrainPaintRules Held(TerrainPaintRules rules)
        {
            if (rules != null)
            {
                skipped.AddRange(rules.Rules.Where(rule => rule.layer != null && !held.Contains(rule.layer)).Select(rule => rule.layer.name));
            }

            return Track(made, Filtered(rules, held));
        }

        float Ease(Vector2 point) => 1f - map.KeepWeight(point);
        try
        {
            LandGrid lands = LandsOf(map, haven);
            var mixed = new List<LandPaint>();
            foreach ((int land, float _) in planned.Lands)
            {
                Func<Vector2, float> share = lands.ShareOf(land, out RectInt within);
                if (within.width <= 0 || within.height <= 0)
                {
                    continue;
                }

                // A land with nothing to paint keeps the ground that was there, and so does all the mask keeps (Ease).
                List<(TerrainPaintRules, Func<Vector2, float>)> sets = SetsOf(map, planned, land, made).Select(set => (Held(set.rules), set.amount)).Where(set => set.Item1 != null).ToList();
                mixed.Add(new LandPaint { Within = within, Share = share, Sets = sets });
            }

            PaintMixed(haven, full, mixed, Ease);
            Apply(haven, Held(Track(made, Steep(map.Recipe.everyTile.Where(layer => layer != null), SteepRock, 1f))), full, Ease);
        }
        finally
        {
            made.ForEach(DestroyMade);
        }

        return $"paint of {planned.Lands.Count} lands{(skipped.Count > 0 ? $", NOT in the Haven's layers: {string.Join(", ", skipped.Distinct())}" : "")}";
    }

    // ----- Woods, grass and mist -----

    // The map's woods past the mask and the Haven's own trees inside it, the Haven's kinds first, so a save's trees are found again.
    private static string RingWoods(HavenWorldMap map, Terrain haven, TreeInstance[] old, out byte[] clearing)
    {
        TerrainData data = haven.terrainData;
        Vector3 origin = haven.GetPosition(), size = data.size;
        TreePrototype[] oldKinds = data.treePrototypes;
        string woods = Woods(map, haven, map.Seed, out clearing);
        TreePrototype[] newKinds = data.treePrototypes;
        TreeInstance[] fresh = data.treeInstances;
        List<TreePrototype> kinds = oldKinds.ToList();
        var index = new int[newKinds.Length];
        for (int k = 0; k < newKinds.Length; k++)
        {
            index[k] = kinds.FindIndex(kind => kind.prefab == newKinds[k].prefab);
            if (index[k] < 0)
            {
                index[k] = kinds.Count;
                kinds.Add(newKinds[k]);
            }
        }

        data.SetTreeInstances(Array.Empty<TreeInstance>(), false);
        data.treePrototypes = kinds.ToArray();
        data.RefreshPrototypes();
        var tall = new HashSet<int>(LandTileWall.Pick(data, LandTileWall.Tall).Index);
        Vector2 At(TreeInstance tree) => new Vector2(origin.x + tree.position.x * size.x, origin.z + tree.position.z * size.z);
        byte[] clear = clearing;
        // Between the two, the new ways, places and shores clear the old trees as they do their own.
        List<TreeInstance> trees = old.AsParallel().AsOrdered().Where(tree =>
        {
            float keep = map.KeepWeight(At(tree));
            if (keep >= Whole || keep < 0.5f)
            {
                return keep >= Whole;
            }

            int x = Mathf.Clamp(Mathf.FloorToInt(tree.position.x * WoodsResolution), 0, WoodsResolution - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(tree.position.z * WoodsResolution), 0, WoodsResolution - 1);
            byte kept = clear[y * WoodsResolution + x];
            return kept < 100 || kept < 200 && !tall.Contains(tree.prototypeIndex);
        }).ToList();
        int kept = trees.Count;
        foreach (TreeInstance tree in fresh.Where(tree => map.KeepWeight(At(tree)) < 0.5f))
        {
            TreeInstance copy = tree;
            copy.prototypeIndex = index[tree.prototypeIndex];
            trees.Add(copy);
        }

        data.SetTreeInstances(trees.ToArray(), true);
        haven.Flush();
        return $"{kept} of {old.Length} trees and rocks kept, {trees.Count - kept} new, {kinds.Count} kinds ({kinds.Count - oldKinds.Length} of them new; {woods})";
    }

    // Grass by the ground's paint past the mask, the Haven's own inside it as it grows today.
    private static string RingGrass(HavenWorldMap map, Terrain haven, List<GameObject> grass)
    {
        TerrainData data = haven.terrainData;
        Vector3 origin = haven.GetPosition(), size = data.size;
        int resolution = data.detailResolution, layers = data.detailPrototypes.Length;
        var keep = new bool[resolution * resolution];
        Parallel.For(0, resolution, y =>
        {
            for (int x = 0; x < resolution; x++)
            {
                keep[y * resolution + x] = map.KeepWeight(new Vector2(origin.x + (x + 0.5f) / resolution * size.x, origin.z + (y + 0.5f) / resolution * size.z)) >= 0.5f;
            }
        });
        var own = new int[layers][,];
        for (int layer = 0; layer < layers; layer++)
        {
            own[layer] = data.GetDetailLayer(0, 0, resolution, resolution, layer);
            data.SetDetailLayer(0, 0, layer, new int[resolution, resolution]);
        }

        int grown = GrassSetup.FillByGround(haven, grass, GrassSetup.DefaultFill(data), map.Seed);
        for (int layer = 0; layer < data.detailPrototypes.Length; layer++)
        {
            int[,] cells = data.GetDetailLayer(0, 0, resolution, resolution, layer);
            int[,] before = layer < layers ? own[layer] : null;
            Parallel.For(0, resolution, y =>
            {
                for (int x = 0; x < resolution; x++)
                {
                    if (keep[y * resolution + x])
                    {
                        cells[y, x] = before != null ? before[y, x] : 0;
                    }
                }
            });
            data.SetDetailLayer(0, 0, layer, cells);
        }

        return $"grass grown ({grown} cells, the Haven's own kept inside the mask)";
    }

    private static string RingMist(HavenWorldMap map, WorldEdgeLine edge, Terrain haven, float gladeMist)
    {
        if (!haven.TryGetComponent(out TerrainMist mist))
        {
            return "the Haven has none";
        }

        if (!AssetDatabase.GetAssetPath(mist.AuthoredRegionMap).StartsWith(Folder + "/", StringComparison.Ordinal))
        {
            return "NOT made: the mist map is not the prototype's own copy";
        }

        Texture2D own = HavenLandTile.Readable(mist.AuthoredRegionMap);
        if (own == null)
        {
            return "the Haven's mist has no map";
        }

        try
        {
            int size = own.width;
            Color32[] old = own.height == size ? own.GetPixels32() : null;
            if (old == null)
            {
                return "the Haven's mist map is not square, left as it is";
            }

            Rect area = HavenLandTile.Area(haven);
            List<HavenWorldPlan.Glade> glades = map.Glades.Where(glade => Overlaps(glade, haven.GetPosition(), area.width)).ToList();
            var pixels = new Color32[size * size];
            Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    var point = new Vector2(area.xMin + (x + 0.5f) / size * area.width, area.yMin + (y + 0.5f) / size * area.height);
                    float keep = map.KeepWeight(point), amount = keep < 1f ? MistAt(map, edge, point, glades, gladeMist) : 0f;
                    byte grey = (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Clamp01(amount) * 255f, old[y * size + x].r, keep));
                    pixels[y * size + x] = new Color32(grey, grey, grey, 255);
                }
            });
            return HavenWorldGenerator.WriteMistMap(mist, pixels, size);
        }
        finally
        {
            Object.DestroyImmediate(own);
        }
    }

    // ----- What it holds -----

    // Today's places past the mask moved to where the map stands them, and the ring's creatures, things to gather, landmarks, dressing and
    // rocks; after the ways and the water, on the ground they left.
    private static string StandRing(HavenWorldMap map, Terrain haven, Scene scene, Func<Vector2, Vector3> ground)
    {
        Transform content = HavenContent(scene);
        bool Ring(Vector2 at) => map.OnHavenTile(at) && !map.KeepsHaven(at);
        var missing = new List<string>();
        int moved = 0;
        List<Transform> places = content.Cast<Transform>().Where(group => group.name == "Points of Interest").SelectMany(group => group.Cast<Transform>()).ToList();
        foreach (KeyValuePair<HavenWorldPlan.Poi, WorldAtlas.Place> pair in map.Todays)
        {
            if (pair.Key.Rule.prefab == null)
            {
                continue; // stood by the story from the atlas (HavenPlaceScenes)
            }

            // Where it stood, or where an earlier making moved it.
            Transform place = places.Where(each => Vector2.Distance(Flat(each.position), pair.Value.at) < 4f || Vector2.Distance(Flat(each.position), pair.Key.At) < 0.1f)
                .OrderBy(each => Vector2.Distance(Flat(each.position), pair.Key.At)).FirstOrDefault();
            if (place == null)
            {
                missing.Add(pair.Value.name);
                continue;
            }

            Vector3 spot = ground(pair.Key.At), was = place.position;
            List<(Transform part, float off)> parts = place.Cast<Transform>().Select(part => (part, part.position.y - ground(Flat(part.position)).y)).ToList();
            bool first = Vector2.Distance(Flat(was), pair.Key.At) > 0.1f;
            place.position = spot;
            foreach ((Transform part, float off) in parts)
            {
                // Its parts stand on the ground as they are made (its prefab's heights), whatever the ground was like before.
                GameObject made = PrefabUtility.GetCorrespondingObjectFromSource(part.gameObject);
                Vector3 at = part.position;
                at.y = ground(Flat(at)).y + (made != null ? made.transform.localPosition.y : first ? 0f : off);
                part.position = at;
            }

            moved++;
        }

        var root = new GameObject(RingName).transform;
        root.SetParent(content, false);
        Transform Group(string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(root, false);
            return group;
        }

        HavenWorldRecipe own = map.Haven.Recipe;
        var footprints = new List<Bounds>();
        List<HavenWorldPlan.Zone> zones = map.Zones.Where(zone => Ring(zone.At)).ToList();
        HavenWorldGenerator.MakeZones(zones, Group("Spawn Zones"), ground);
        List<HavenWorldPlan.Node> nodes = map.Nodes.Where(node => Ring(node.At)).ToList();
        HavenWorldGenerator.MakeResources(nodes, Group("Resources"), ground);
        int marks = HavenWorldGenerator.MarkGlades(own, map.Glades.Where(glade => Ring(glade.Centre)), Group("Glades"), ground);
        Transform dressing = Group("Glade Dressing");
        int props = 0;
        foreach ((HavenWorldPlan.Glade glade, HavenWorldPlan.Placed prop) in map.GladeProps.Where(pair => Ring(pair.prop.At)))
        {
            props += HavenWorldGenerator.PutDown(map.Haven.DressingFor(glade.Kind)[prop.Kind], prop.At, prop.Turn, prop.Scale, dressing, ground, footprints) ? 1 : 0;
        }

        HavenWorldGenerator.StrewRocks(own, haven, map.Rocks.Where(rock => Ring(rock.At)).Select(rock => (rock.Kind, rock.At, rock.Turn, rock.Scale)), Group("Mountain Rocks"),
            ground, footprints);
        int cleared = HavenWorldGenerator.ClearTreesUnder(haven, footprints) + ClearRound(haven, map.Todays.Select(pair => (pair.Key.At, Mathf.Max(pair.Key.Rule.clearing, pair.Value.clearing))));
        return $"the Haven's ring: {moved} of today's places moved{(missing.Count > 0 ? $" (NOT FOUND: {string.Join(", ", missing)})" : "")}, {zones.Count} zones, " +
               $"{nodes.Count} things to gather, {marks} landmarks, {props} pieces of dressing, {map.Rocks.Count} rocks ({cleared} trees cleared)";
    }

    // No terrain tree inside these circles.
    private static int ClearRound(Terrain terrain, IEnumerable<(Vector2 at, float radius)> circles)
    {
        List<(Vector2 at, float radius)> round = circles.Where(circle => circle.radius > 0f).ToList();
        TerrainData data = terrain.terrainData;
        Vector3 origin = terrain.GetPosition(), size = data.size;
        TreeInstance[] trees = data.treeInstances;
        TreeInstance[] left = trees.Where(tree =>
        {
            var at = new Vector2(origin.x + tree.position.x * size.x, origin.z + tree.position.z * size.z);
            return !round.Exists(circle => (circle.at - at).sqrMagnitude < circle.radius * circle.radius);
        }).ToArray();
        if (left.Length != trees.Length)
        {
            data.SetTreeInstances(left, true);
        }

        return trees.Length - left.Length;
    }

    // ----- Saves -----

    // Where each tree of today's woods stands now, beside the prototype: what the Haven's move puts in TerrainTreeRemaps, so a felled tree
    // inside the mask stays felled. Each time the ways are laid, for they clear trees.
    private static string RememberTrees(HavenWorldMap map, Terrain haven)
    {
        if (!map.RemakesHaven)
        {
            return "";
        }

        if (map.Recipe.havenTerrain == null)
        {
            return "TREE REMAP: none made, the map's recipe names no Haven terrain to know the old trees by";
        }

        TreeInstance[] old = map.Recipe.havenTerrain.treeInstances;
        TreeInstance[] now = haven.terrainData.treeInstances;
        int[] stand = TerrainTreeRemaps.Build(old, now, KeptTrees);
        if (stand == null)
        {
            return "TREE REMAP: too few of the old trees were found again, none made";
        }

        // And where a save's trees that an older remap led to the old woods stand now.
        var remaps = ScriptableObject.CreateInstance<TerrainTreeRemaps>();
        var shipped = Resources.Load<TerrainTreeRemaps>(TerrainTreeRemaps.ResourcePath);
        foreach (TerrainTreeRemaps.Remap older in shipped != null ? shipped.Remaps : new List<TerrainTreeRemaps.Remap>())
        {
            if (older.toCount == old.Length && older.fromCount != old.Length)
            {
                remaps.Remaps.Add(new TerrainTreeRemaps.Remap
                {
                    terrain = haven.terrainData, fromCount = older.fromCount, toCount = now.Length,
                    newIndexOf = older.newIndexOf.Select(index => index >= 0 ? stand[index] : -1).ToArray(),
                });
            }
        }

        remaps.Remaps.Add(new TerrainTreeRemaps.Remap { terrain = haven.terrainData, fromCount = old.Length, toCount = now.Length, newIndexOf = stand });
        AssetDatabase.DeleteAsset(TreeRemapPath);
        AssetDatabase.CreateAsset(remaps, TreeRemapPath);
        return $"tree remap: {stand.Count(index => index >= 0)} of {old.Length} old trees found among {now.Length}";
    }

    // The prototype's atlas, baked from today's that the map was planned with.
    private static string BakeAtlas(HavenWorldMap map)
    {
        if (!map.RemakesHaven || map.Recipe.atlas == null)
        {
            return "";
        }

        var atlas = AssetDatabase.LoadAssetAtPath<WorldAtlas>(AtlasPath);
        if (atlas == null)
        {
            atlas = ScriptableObject.CreateInstance<WorldAtlas>();
            AssetDatabase.CreateAsset(atlas, AtlasPath);
        }

        string report = HavenWorldAtlas.Bake(map, map.Recipe.atlas, atlas);
        AssetDatabase.SaveAssetIfDirty(atlas);
        return report;
    }

    private static Vector2 Flat(Vector3 point) => new Vector2(point.x, point.z);
}
