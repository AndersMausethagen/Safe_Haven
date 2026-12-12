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

/// <summary>
/// Safe Haven › World › Haven Prototype › Make World Tiles (Docs/HavenWorldMapPlan_2026-12-11.md, step 3.1): the whole world the map
/// plans, as terrain tiles in a prototype of its own (Haven World R), beside a copy of the Haven's tile. That tile stays as it is
/// inside the map's keep mask, and is made anew past it (.Haven); a map with no lands of the Haven's leaves it whole, but for its rims
/// where the world now goes on, which are opened. Each other tile gets:
/// <list type="bullet">
/// <item>its ground from the map's benches, easing into the Haven's edge over at least <see cref="SeamBlend"/> m, further where the
/// Haven stands high above them (its mountain: a flank, not a wall), and one function for every tile, so neighbours share their
/// seams;</item>
/// <item>its lands' paint (the land that holds most of the tile in full, the others by their border grounds, eased over a few metres,
/// rock on the steep), within the layers the planner counted for it;</item>
/// <item>the woods of each land, clear of glades, places, scrambles, cliffs and ways;</item>
/// <item>grass by ground, and the mist of its lands, eased into the Haven's own.</item>
/// </list>
/// The map's ways become World Builder paths over all tiles, and what stands by them is stood (.Places). The forest wall
/// closes the world (.Edge). Nothing here can reach the Haven: it runs in the world prototype only, whose files are its own.
/// </summary>
public static partial class HavenWorldTiles
{
    public const string Folder = "Assets/_Project/Prototypes/Haven World R";
    public const string SceneName = "HavenWorldR";
    public static string ScenePath => $"{Folder}/{SceneName}.unity";
    public const string MapPath = "Assets/_Project/Data/World/Lands/Haven World Map.asset";
    /// <summary>Metres over which a tile's ground eases from the Haven tile's edge into the map's benches.</summary>
    public const float SeamBlend = 60f;
    public const float SeamSlope = 30f;   // degrees: the steepest the world's flank below the Haven's edge may be
    public const float MostSeamEase = 250f; // metres: the widest that flank gets
    private const float SeamSpread = 80f; // metres along the edge over which the flank's width is spread and smoothed
    public const string WaysName = "World Ways";
    private const int WoodsResolution = 512;
    private const int MistSize = 256;
    private const float LandBlend = HavenWorldMap.LandBlend;        // metres over which two lands' paint meet
    private const float SteepRock = 40f;       // degrees from which every tile's rock shows on the cliffs
    private const float LandRock = 32f;        // degrees from which a land's own rock shows
    private const float PlaceClearing = 12f;   // metres kept free of trees round a planned place or boundary stone
    private const float SourceClearing = 7f;   // the same round a Trace's source, a sign and a small scene by the way
    private const float SignClearing = 2.5f;
    private const float SceneClearing = 3.5f;
    private const float WayVerge = 3f;         // metres beside a way's tread kept free of trees
    private const float CliffClearing = 4.5f;  // metres from a cliff line kept free of trees (from above, its line shows through)
    /// <summary>The height maps the world's tiles share (named as the terrains' own, for Git LFS).</summary>
    public const string ReliefPath = Folder + "/World Displacement Masks.asset";
    private const string RimMarker = "Haven Rim Opened ({0}).txt";
    private const float StitchBand = 30f;      // metres over which a neighbour's edge is eased in
    private const float StitchWarning = 0.05f; // metres a neighbour's edge may lie off a tile's own ground before the report says so

    [MenuItem("Safe Haven/World/Haven Prototype/Make World Prototype Scene")]
    private static void MakePrototypeMenu()
    {
        if (File.Exists(ScenePath))
        {
            EditorUtility.DisplayDialog("World Prototype", $"{ScenePath} is there already; it is never overwritten. Delete its folder first to make a new one.", "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog("World Prototype",
                $"Copy the saved Haven scene to {ScenePath}, with its own copies of the Haven's terrain, maps and palettes (about 180 MB), for " +
                "the world's tiles? The Haven itself is only read; unsaved changes in it are not in the copy.", "Copy", "Cancel"))
        {
            return;
        }

        Debug.Log(MakePrototype());
    }

    [MenuItem("Safe Haven/World/Haven Prototype/Make World Tiles")]
    private static void MakeMenu()
    {
        string refusal = Refusal();
        if (refusal != null)
        {
            EditorUtility.DisplayDialog("Make World Tiles", refusal, "OK");
            return;
        }

        Vector2Int? selected = SelectedTile();
        string ask = "Make every tile of the world the Haven World Map plans, beside the Haven's, in this prototype? It replaces tiles made " +
                     "before, lays the map's ways and water again, opens the Haven tile's rims where the world goes on (once) and saves the prototype. It " +
                     "takes about four minutes (a tile alone, one and a half), writes only the prototype's files and cannot be undone: the undo " +
                     "history is cleared.";
        int choice = selected.HasValue
            ? EditorUtility.DisplayDialogComplex("Make World Tiles", ask, "Make All", "Cancel", $"Only {TileName(selected.Value)}")
            : EditorUtility.DisplayDialog("Make World Tiles", ask, "Make", "Cancel") ? 0 : 1;
        if (choice == 1)
        {
            return;
        }

        var recipe = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(MapPath);
        Debug.Log("Make World Tiles: " + (choice == 2 ? Make(recipe, new[] { selected.Value }) : Make(recipe)));
    }

    // The world tile selected in the hierarchy, if one is.
    private static Vector2Int? SelectedTile()
    {
        GameObject go = Selection.activeGameObject;
        if (go == null || !go.TryGetComponent(out Terrain _) || !go.name.StartsWith("World Tile ", StringComparison.Ordinal))
        {
            return null;
        }

        string[] parts = go.name.Substring("World Tile ".Length).Split(',');
        return parts.Length == 2 && int.TryParse(parts[0], out int x) && int.TryParse(parts[1], out int y) ? new Vector2Int(x, y) : (Vector2Int?)null;
    }

    /// <summary>Makes the world prototype from the saved Haven scene (the command-line way in); a report.</summary>
    public static string MakePrototype()
    {
        if (File.Exists(ScenePath))
        {
            throw new InvalidOperationException($"{ScenePath} is there already; it is never overwritten.");
        }

        return HavenPrototypeScene.Describe(HavenPrototypeScene.Make(HavenPrototypeScene.HavenScenePath, ScenePath,
                                                                     HavenPrototypeScene.FoldersFor(Folder, SceneName)));
    }

    /// <summary>Why the world's tiles may not be made now, or null: only in the world prototype, never beside the Haven, never in Play mode.</summary>
    public static string Refusal()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return "Leave Play mode first.";
        }

        if (SceneManager.GetActiveScene().path != ScenePath)
        {
            return $"The world's tiles are made in the world prototype only ({ScenePath}): Safe Haven › World › Haven Prototype › Make World " +
                   "Prototype Scene, then open it.";
        }

        if (SceneManager.loadedSceneCount > 1)
        {
            // The World Builder builds every open scene, and a path's knots take the ground of any terrain under them.
            return "Close the other open scenes first: the World Builder would build them too, without undo.";
        }

        if (SceneManager.GetActiveScene().isDirty)
        {
            return "Save or revert the world prototype first: making the tiles saves it, and would save those changes with it.";
        }

        return null;
    }

    /// <summary>The name of a world tile's terrain and of its folder: "World Tile 1,0".</summary>
    public static string TileName(Vector2Int tile) => $"World Tile {tile.x},{tile.y}";

    /// <summary>
    /// Makes the map's tiles (all but the Haven's, or only <paramref name="only"/>) in the open world prototype, replacing those made
    /// before, then lays the map's ways and water over them all again (unless <paramref name="ways"/> is false: a tile tried alone). Returns a
    /// report. Throws when it may not run here (<see cref="Refusal"/>), or the prototype's Haven tile is missing, not the prototype's
    /// own copy or not where the map puts it.
    /// </summary>
    public static string Make(HavenWorldMapRecipe recipe, IEnumerable<Vector2Int> only = null, bool ways = true)
    {
        try
        {
            return MakeTiles(recipe, only, ways);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    private static string MakeTiles(HavenWorldMapRecipe recipe, IEnumerable<Vector2Int> only, bool ways)
    {
        string refusal = Refusal();
        if (refusal != null)
        {
            throw new InvalidOperationException(refusal);
        }

        if (recipe == null)
        {
            throw new ArgumentNullException(nameof(recipe));
        }

        Scene scene = SceneManager.GetActiveScene();
        Terrain haven = HavenLandTile.HavenTile(scene);
        if (haven == null)
        {
            throw new InvalidOperationException("The prototype has no Haven tile (a terrain over the portal).");
        }

        string havenData = AssetDatabase.GetAssetPath(haven.terrainData);
        if (!havenData.StartsWith(Folder + "/", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The Haven tile's data is not the world prototype's own copy ({havenData}): make the prototype again.");
        }

        var clock = Stopwatch.StartNew();
        var report = new StringBuilder();
        Progress("The world's plan", 0.02f);
        HavenWorldPlan havenPlan = recipe.haven != null ? HavenWorldPlan.Make(recipe.haven) : null;
        HavenWorldMap map = HavenWorldMap.Make(recipe, havenPlan);
        Rect havenRect = map.TileRect(Vector2Int.zero), area = HavenLandTile.Area(haven);
        if (Vector2.Distance(havenRect.min, area.min) > 0.5f || Mathf.Abs(havenRect.width - area.width) > 0.5f || Mathf.Abs(havenRect.height - area.height) > 0.5f)
        {
            throw new InvalidOperationException($"The Haven tile covers {area}, but the map puts tile (0, 0) at {havenRect}: the map's origin and tile size must fit the Haven's terrain.");
        }

        CheckRing(map);
        report.AppendLine($"plan {clock.Elapsed.TotalSeconds:F1} s (seed {map.Seed})");
        List<Vector2Int> tiles = map.TileReports.Select(tile => tile.Tile).Where(tile => tile != Vector2Int.zero)
            .Where(tile => only == null || only.Contains(tile)).OrderBy(tile => tile.y).ThenBy(tile => tile.x).ToList();
        string tilesFolder = $"{Folder}/World Tiles";

        // What stands is taken as built (a fresh copy's features look changed: their references are the copies', and opening it pauses
        // the World Builder for that drift), so the builds below lay only the ways. The ways go first, with the ground and paint they laid (on the Haven's tile too), and every tile to be
        // made again with them, so a new tile is stitched only to ground that stays: the Haven's and the tiles not made again.
        WorldBuilder.SettleAndResume();
        try
        {
            RemoveWays(scene);
            foreach (Vector2Int at in tiles)
            {
                RemoveTile(scene, at, $"{tilesFolder}/{TileName(at)}");
            }

            report.AppendLine(ShareRelief(scene));
            WorldEdgeLine edge = WorldEdgeLine.Of(map);
            List<GameObject> grass = GrassSetup.EnsureAssets();
            var havenRecipe = AssetDatabase.LoadAssetAtPath<HavenWorldRecipe>(HavenWorldGenerator.RecipePath);
            float gladeMist = havenRecipe != null ? havenRecipe.gladeMist : 0.35f;
            // With its ring made anew the Haven's tile is the map's own ground at its seams, and nothing has to ease into it.
            bool ring = map.RemakesHaven;
            report.AppendLine(ring ? RemakeHaven(map, edge, haven, scene, grass, gladeMist) : OpenRims(map, haven, scene, tiles));
            Seam havenEdges = ring ? null : new Seam(map, new Rim(haven, HeightsOf(haven)));
            Rim havenMist = ring ? null : MistOf(haven);
            for (int i = 0; i < tiles.Count; i++)
            {
                Vector2Int at = tiles[i];
                Progress($"{TileName(at)}: ground, paint, woods, grass and mist", 0.05f + 0.75f * i / tiles.Count);
                string folder = $"{tilesFolder}/{TileName(at)}";
                var tileClock = Stopwatch.StartNew();
                try
                {
                    report.Append($"{TileName(at)}: ").Append(BuildTile(map, edge, at, haven, havenEdges, havenMist, folder, grass, gladeMist));
                }
                catch
                {
                    RemoveTile(scene, at, folder); // half a tile is worse than none
                    throw;
                }

                report.AppendLine($"; {tileClock.Elapsed.TotalSeconds:F0} s");
                // Each paint and grass pass records the whole terrain for undo: hundreds of MB a tile if kept.
                Undo.ClearAll();
            }

            if (ways)
            {
                Progress("The ways and the water", 0.85f);
                report.AppendLine(LayWaysAndWater(map, haven, scene));
                report.AppendLine(StandPlaces(map, haven, scene));
                report.AppendLine(RememberTrees(map, haven));
                report.AppendLine(BakeAtlas(map));
            }

            report.AppendLine(LayEdge(map, edge, haven)); // RemoveWays took the old one, also where only a tile is tried

            // Last: the colour the grass takes, with the ways' paint in it and nothing growing under the new water.
            Progress("The ground's colours", 0.92f);
            var colourClock = Stopwatch.StartNew();
            foreach (Terrain terrain in WorldTerrains(scene, haven))
            {
                GrassSetup.BakeGroundColour(terrain);
            }

            report.AppendLine($"ground colours in {colourClock.Elapsed.TotalSeconds:F0} s");
            // The ground light field of the Haven's own scene follows the player over the tiles.
            foreach (SceneGroundLight light in scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<SceneGroundLight>(true)))
            {
                light.Follows = true;
                EditorUtility.SetDirty(light);
            }
        }
        catch (Exception failure)
        {
            // The old tiles' files are gone and the Haven's rims may be open: a revert would leave the scene pointing at deleted data,
            // so it is saved as far as it got instead, and making the world again carries on from there.
            Save(scene, haven);
            throw new InvalidOperationException($"Make World Tiles stopped: {failure.Message} The prototype was saved as far as it got (the " +
                                                "tile being made is left out): make the world again.", failure);
        }

        Progress("Saving", 0.95f);
        List<Terrain> world = Save(scene, haven);
        report.AppendLine(Seams(world));
        TerrainReliefSet relief = TerrainReliefBaker.EnsureSet(ReliefPath);
        report.AppendLine($"height maps: {relief.Slices.Count} grounds at {relief.Resolution}, shared by {world.Count} tiles that paint " +
                          $"{world.Sum(terrain => Mathf.Min(16, terrain.terrainData.terrainLayers.Length))} layers between them");
        report.Append($"in all {clock.Elapsed.TotalSeconds:F0} s");
        return report.ToString();
    }

    // Takes what was made as built, lets no undo step hold a part of it, and saves the prototype with its files.
    private static List<Terrain> Save(Scene scene, Terrain haven)
    {
        List<Terrain> world = WorldTerrains(scene, haven).ToList();
        foreach (Terrain terrain in world)
        {
            terrain.Flush();
        }

        WorldBuilder.Settle(scene);
        foreach (Terrain terrain in world)
        {
            PaintUndoStep.Forget(terrain.terrainData);
        }

        Undo.ClearAll();
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene);
        return world;
    }

    // ----- Tiles -----

    private static string BuildTile(HavenWorldMap map, WorldEdgeLine edge, Vector2Int at, Terrain haven, Seam havenEdges, Rim havenMist, string folder,
                                    List<GameObject> grass, float gladeMist)
    {
        HavenLandTile.EnsureFolder(folder);
        var report = new StringBuilder();
        string name = TileName(at);
        TerrainData source = haven.terrainData;
        Vector3 size = source.size;
        Rect rect = map.TileRect(at);
        var corner = new Vector3(rect.xMin, haven.GetPosition().y, rect.yMin);
        int seed = map.Seed + at.x * 101 + at.y * 1009;

        // Ground: the world's one height function, then each side that has a neighbour takes its very heights.
        var data = new TerrainData
        {
            heightmapResolution = source.heightmapResolution,
            alphamapResolution = source.alphamapResolution,
            baseMapResolution = source.baseMapResolution,
        };
        data.SetDetailResolution(source.detailResolution, source.detailResolutionPerPatch);
        data.size = size;
        data.name = name;
        AssetDatabase.CreateAsset(data, $"{folder}/{name}.asset");
        data.SetHeights(0, 0, Heights(map, havenEdges, data, corner, out int clamped));
        if (clamped > 0)
        {
            report.Append($"{clamped} heights beyond the terrain's {corner.y:F0} to {corner.y + size.y:F0} m; ");
        }

        float stitched = Stitch(Neighbours(haven.gameObject.scene, haven, corner, size).ToList(), data, corner);
        report.Append(stitched > StitchWarning ? $"STITCHED A STEP: a neighbour's edge lay up to {stitched:F2} m off this tile's ground, eased " +
                                                 $"over {StitchBand:F0} m (make it again with this one); "
                                               : $"stitched (moved at most {stitched:F3} m); ");

        // The terrain, set up as the Haven's is (its material too, so the seam's relief is the same on both sides), after it in the
        // hierarchy so the Haven's stays the scene's main terrain.
        GameObject go = Terrain.CreateTerrainGameObject(data);
        go.name = name;
        go.transform.SetParent(haven.transform.parent, false);
        go.transform.SetSiblingIndex(haven.transform.GetSiblingIndex() + 1 + at.y * map.Recipe.tiles.x + at.x);
        go.transform.position = corner;
        go.layer = haven.gameObject.layer;
        GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(haven.gameObject));
        var tile = go.GetComponent<Terrain>();
        EditorUtility.CopySerialized(haven, tile);
        tile.terrainData = data;
        var collider = go.GetComponent<TerrainCollider>();
        if (haven.TryGetComponent(out TerrainCollider havenCollider))
        {
            EditorUtility.CopySerialized(havenCollider, collider);
        }

        collider.terrainData = data;
        haven.allowAutoConnect = true;
        tile.allowAutoConnect = true;
        tile.groupingID = haven.groupingID;

        HavenWorldMap.TileReport planned = map.TileReports.First(r => r.Tile == at);
        report.Append(Paint(map, tile, planned)).Append("; ");
        report.Append(Woods(map, tile, seed, out byte[] clearing)).Append("; ");
        report.Append(PlantEdge(map, edge, tile, clearing));
        int grown = GrassSetup.FillByGround(tile, grass, GrassSetup.DefaultFill(data), seed);
        HavenLandTile.Remember(tile, haven);
        report.Append($"grass {grown} cells; mist: ").Append(Mist(map, edge, tile, haven, havenMist, gladeMist));
        return report.ToString();
    }

    /// <summary>The tile's heights: the map's ground, easing from the Haven tile's edge (<see cref="WorldHeight"/>).</summary>
    internal static float[,] Heights(HavenWorldMap map, Seam haven, TerrainData data, Vector3 corner, out int clamped)
    {
        int resolution = data.heightmapResolution;
        Vector3 size = data.size;
        var heights = new float[resolution, resolution];
        int outside = 0;
        Parallel.For(0, resolution, row =>
        {
            float z = corner.z + row / (resolution - 1f) * size.z;
            int own = 0;
            for (int column = 0; column < resolution; column++)
            {
                float x = corner.x + column / (resolution - 1f) * size.x;
                float h = (WorldHeight(map, haven, new Vector2(x, z)) - corner.y) / size.y;
                if (h < 0f || h > 1f)
                {
                    own++;
                }

                heights[row, column] = Mathf.Clamp01(h);
            }

            System.Threading.Interlocked.Add(ref outside, own);
        });
        clamped = outside;
        return heights;
    }

    /// <summary>The world's ground at a point, world y: the map's benches, easing into the Haven tile's edge near it (none: the Haven's
    /// tile is the map's own ground there).</summary>
    public static float WorldHeight(HavenWorldMap map, Seam haven, Vector2 point)
    {
        if (haven == null)
        {
            return map.Height(point);
        }

        float distance = haven.Edge.Distance(point);
        float ground = map.Height(point);
        float width = haven.Ease.At(point);
        return distance >= width ? ground : Mathf.Lerp(haven.Edge.At(point), ground, Smooth(distance / width));
    }

    /// <summary>
    /// The Haven tile's edge, and how far the world eases into it at each point of it: far enough that the flank is no steeper than
    /// <see cref="SeamSlope"/> at its steepest (a smooth step's is 1.5 times its mean), at least <see cref="SeamBlend"/> m, at most
    /// <see cref="MostSeamEase"/>. Where the Haven's mountain meets the edge, 40-70 m above the benches beyond, a 60 m ease made a
    /// straight 60-degree wall of rock 420 m long (2026-12-12). The widths are spread along the edge, so the flank's foot runs smoothly.
    /// </summary>
    public sealed class Seam
    {
        public readonly Rim Edge;
        public readonly Rim Ease;

        public Seam(HavenWorldMap map, Rim edge)
        {
            Edge = edge;
            float steepest = Mathf.Tan(SeamSlope * Mathf.Deg2Rad);
            Ease = edge.Along((point, outward, height) =>
            {
                // The largest drop to the benches the flank may reach (its own width unknown yet): sampled out to the widest.
                float drop = 0f;
                for (float reach = SeamBlend; reach <= MostSeamEase; reach += SeamBlend)
                {
                    Vector2 beyond = point + outward * reach;
                    if (map.Bounds.Contains(beyond))
                    {
                        drop = Mathf.Max(drop, Mathf.Abs(height - map.Height(beyond)));
                    }
                }

                return Mathf.Clamp(1.5f * drop / steepest, SeamBlend, MostSeamEase);
            }, SeamSpread);
        }
    }

    // The terrains beside a tile's place, any side, of the same size: the Haven's and the world's.
    private static IEnumerable<Terrain> Neighbours(Scene scene, Terrain haven, Vector3 corner, Vector3 size) =>
        WorldTerrains(scene, haven).Where(terrain => terrain.terrainData.size == size && Side(terrain.GetPosition(), corner, size) != Vector2Int.zero);

    // Which side of a tile at corner another at position lies, or zero when they share no edge.
    private static Vector2Int Side(Vector3 position, Vector3 corner, Vector3 size)
    {
        float dx = (position.x - corner.x) / size.x, dz = (position.z - corner.z) / size.z;
        if (Mathf.Abs(Mathf.Abs(dx) - 1f) < 0.001f && Mathf.Abs(dz) < 0.001f)
        {
            return new Vector2Int(Mathf.RoundToInt(dx), 0);
        }

        return Mathf.Abs(Mathf.Abs(dz) - 1f) < 0.001f && Mathf.Abs(dx) < 0.001f ? new Vector2Int(0, Mathf.RoundToInt(dz)) : Vector2Int.zero;
    }

    // Each edge a neighbour shares takes the neighbour's very heights, the difference eased in over StitchBand (made from the same
    // function, it is none; a neighbour from another plan, or the Haven's own, would otherwise leave a one-sample cliff). Returns
    // how far the edges were moved, in metres.
    private static float Stitch(List<Terrain> neighbours, TerrainData data, Vector3 corner)
    {
        int resolution = data.heightmapResolution;
        float[,] heights = data.GetHeights(0, 0, resolution, resolution);
        int band = Mathf.Clamp(Mathf.RoundToInt(StitchBand / (data.size.x / (resolution - 1))), 1, resolution - 1);
        var edges = new List<(bool column, int own, float[] target)>();
        float moved = 0f;
        foreach (Terrain neighbour in neighbours.Where(n => n.terrainData.heightmapResolution == resolution))
        {
            Vector2Int side = Side(neighbour.GetPosition(), corner, data.size);
            TerrainData other = neighbour.terrainData;
            bool column = side.x != 0;
            int own = side.x < 0 || side.y < 0 ? 0 : resolution - 1, theirs = resolution - 1 - own;
            float[,] edge = column ? other.GetHeights(theirs, 0, 1, resolution) : other.GetHeights(0, theirs, resolution, 1);
            var target = new float[resolution];
            for (int i = 0; i < resolution; i++)
            {
                float world = (column ? edge[i, 0] : edge[0, i]) * other.size.y + neighbour.GetPosition().y;
                target[i] = Mathf.Clamp01((world - corner.y) / data.size.y);
                float delta = target[i] - (column ? heights[i, own] : heights[own, i]);
                moved = Mathf.Max(moved, Mathf.Abs(delta) * data.size.y);
                for (int k = 0; k <= band; k++)
                {
                    int at = own == 0 ? k : resolution - 1 - k;
                    float weight = Smooth(1f - k / (float)band);
                    if (column)
                    {
                        heights[i, at] = Mathf.Clamp01(heights[i, at] + delta * weight);
                    }
                    else
                    {
                        heights[at, i] = Mathf.Clamp01(heights[at, i] + delta * weight);
                    }
                }
            }

            edges.Add((column, own, target));
        }

        // Then the edges exactly (where two bands overlap by a corner, the second eased the first's edge a little).
        foreach ((bool column, int own, float[] target) in edges)
        {
            for (int i = 0; i < resolution; i++)
            {
                if (column)
                {
                    heights[i, own] = target[i];
                }
                else
                {
                    heights[own, i] = target[i];
                }
            }
        }

        if (edges.Count > 0)
        {
            data.SetHeights(0, 0, heights);
        }

        return moved;
    }

    /// <summary>The worst step at every seam between the world's terrains, in metres.</summary>
    private static string Seams(List<Terrain> world)
    {
        var seams = new List<string>();
        float worst = 0f;
        foreach (Terrain a in world)
        {
            foreach (Terrain b in world)
            {
                Vector2Int side = Side(b.GetPosition(), a.GetPosition(), a.terrainData.size);
                if (side != Vector2Int.right && side != Vector2Int.up || a.terrainData.heightmapResolution != b.terrainData.heightmapResolution)
                {
                    continue;
                }

                float error = SeamError(a, b, side.x != 0);
                worst = Mathf.Max(worst, error);
                seams.Add($"{a.name} | {b.name} {error:F3}");
            }
        }

        return $"seams: worst {worst:F3} m ({string.Join(", ", seams)})";
    }

    // The worst step between a terrain's east (north) edge and the next one's west (south) edge, in metres.
    public static float SeamError(Terrain a, Terrain b, bool east)
    {
        TerrainData da = a.terrainData, db = b.terrainData;
        int resolution = da.heightmapResolution;
        float[,] ea = east ? da.GetHeights(resolution - 1, 0, 1, resolution) : da.GetHeights(0, resolution - 1, resolution, 1);
        float[,] eb = east ? db.GetHeights(0, 0, 1, resolution) : db.GetHeights(0, 0, resolution, 1);
        float worst = 0f;
        for (int i = 0; i < resolution; i++)
        {
            float ha = (east ? ea[i, 0] : ea[0, i]) * da.size.y + a.GetPosition().y;
            float hb = (east ? eb[i, 0] : eb[0, i]) * db.size.y + b.GetPosition().y;
            worst = Mathf.Max(worst, Mathf.Abs(ha - hb));
        }

        return worst;
    }

    private static IEnumerable<Terrain> WorldTerrains(Scene scene, Terrain haven) =>
        new[] { haven }.Concat(HavenLandTile.Tiles(scene).Where(terrain => terrain.name.StartsWith("World Tile ", StringComparison.Ordinal)));

    private static void RemoveTile(Scene scene, Vector2Int at, string folder)
    {
        // By name in this scene, whatever its data (a tile whose files were deleted has none, and is no tile to HavenLandTile.Tiles).
        foreach (Terrain old in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                     .Where(terrain => terrain.gameObject.scene == scene && terrain.name == TileName(at)).ToList())
        {
            Object.DestroyImmediate(old.gameObject);
        }

        if (AssetDatabase.IsValidFolder(folder))
        {
            AssetDatabase.DeleteAsset(folder);
        }
    }

    // ----- The Haven's rims -----

    // The Haven tile's rims where a world tile now lies beside it are opened, once each (a marker remembers it), painted as the tile
    // beyond is painted at the seam (PaintAcross), so no straight line of other ground shows along it.
    private static string OpenRims(HavenWorldMap map, Terrain haven, Scene scene, List<Vector2Int> tiles)
    {
        var report = new StringBuilder();
        var havenRecipe = AssetDatabase.LoadAssetAtPath<HavenWorldRecipe>(HavenWorldGenerator.RecipePath);
        float rim = havenRecipe != null ? havenRecipe.rim.y : 45f;
        string lands = $"{Folder}/World Tiles";
        foreach ((Vector2Int beyond, bool north, string side) in new[] { (new Vector2Int(1, 0), false, "East"), (new Vector2Int(0, 1), true, "North") })
        {
            string marker = $"{lands}/{string.Format(RimMarker, side)}";
            if (File.Exists(marker))
            {
                report.Append($"{side.ToLowerInvariant()} rim already open; ");
                continue;
            }

            if (!map.TileReports.Exists(tile => tile.Tile == beyond) || !tiles.Contains(beyond))
            {
                continue;
            }

            HavenWorldMap.TileReport tile = map.TileReports.First(r => r.Tile == beyond);
            var skipped = new List<string>();
            report.Append(HavenLandTile.OpenRim(haven, (cells, ease) => PaintAcross(map, haven, tile, north, cells, ease, skipped), rim, north));
            report.Append(skipped.Count > 0 ? $", not in the Haven's layers: {string.Join(", ", skipped.Distinct())}; " : "; ");

            HavenLandTile.EnsureFolder(lands);
            File.WriteAllText(marker, $"The Haven tile's {side.ToLowerInvariant()} rim was opened for the world's tiles (HavenWorldTiles); it is " +
                                      "opened once. Make the world prototype again to have it back.\n");
            AssetDatabase.ImportAsset(marker);
            Undo.ClearAll();
        }

        return report.ToString().TrimEnd(' ', ';');
    }

    // ----- Ways and water -----

    private static void RemoveWays(Scene scene)
    {
        List<GameObject> old = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
            .Where(t => t.name == WaysName || t.name == WaterName || t.name == BridgesName || t.name == PlacesName || t.name == EdgeName || t.name == RingName).Select(t => t.gameObject).ToList();
        if (old.Count == 0)
        {
            return;
        }

        bool held = old.Exists(root => root.GetComponentInChildren<WorldFeature>(true) != null);
        foreach (GameObject root in old)
        {
            Object.DestroyImmediate(root);
        }

        // Their ground goes back now, before the tiles they crossed are replaced and stitched to the Haven's edge.
        BuildFeatures("the old ways' and water's ground was not given back", held);
        Undo.ClearAll();
    }

    // Builds what changed, without undo (the history is cleared after: recorded, six whole terrains overflowed the undo stack). A
    // build that paused, failed or (where something is there to build) did not run stops the making: Build itself only reports it.
    private static void BuildFeatures(string failure, bool expected)
    {
        string before = WorldBuilder.LastReport;
        using (WorldBuilder.WithoutUndo())
        {
            WorldBuilder.BuildChanged(false);
        }

        bool ran = !ReferenceEquals(before, WorldBuilder.LastReport);
        if (WorldBuilder.Paused || expected && !ran || ran && WorldBuilder.LastReport.Contains("failed: "))
        {
            throw new InvalidOperationException($"{failure} ({(WorldBuilder.Paused ? "the World Builder paused" : WorldBuilder.LastReport)}).");
        }
    }

    // The map's ways that reach past the Haven's tile (all but the kept ones, where its ring is made anew), as World Builder paths in the
    // Haven's path ground (its own ways stay its own), and its water, built together.
    private static string LayWaysAndWater(HavenWorldMap map, Terrain haven, Scene scene)
    {
        var root = new GameObject(WaysName);
        root.transform.SetParent(haven.transform.parent, false);
        int laid = 0;
        float metres = 0f;
        for (int w = 0; w < map.Ways.Count; w++)
        {
            HavenWorldMap.WayKind kind = map.WayKinds[w];
            List<Vector2> line = map.Ways[w];
            if (kind == HavenWorldMap.WayKind.Kept || line.Count < 2 || !map.RemakesHaven && line.TrueForAll(map.OnHavenTile))
            {
                continue;
            }

            HavenLandTile.MakePath(root.transform, line, $"{kind} {w + 1}", Width(map, w), map.Seed + 100 + w, kind != HavenWorldMap.WayKind.Road);
            laid++;
            for (int k = 1; k < line.Count; k++)
            {
                metres += Vector2.Distance(line[k - 1], line[k]);
            }
        }

        var clock = Stopwatch.StartNew();
        string water = LayWater(map, haven);
        BuildFeatures("the ways and the water were not built", laid > 0 || map.Lakes.Count + map.Rivers.Count > 0);
        water += ", " + LayBridges(map, haven);

        // The paths painted the Haven's path ground in, the water its beds and banks: their displacement too, or they would lie flat on
        // one tile and displaced on the next (the editor's watch on layers only knows terrains seen before).
        foreach (Terrain terrain in WorldTerrains(scene, haven))
        {
            GroundLayerPainter.RefreshDisplacement(terrain);
        }

        return $"ways: {laid} paths, {metres / 1000f:F1} km; {water}; built in {clock.Elapsed.TotalSeconds:F0} s ({WorldBuilder.LastReport})";
    }

    /// <summary>A way's width: a road's, a trail's, and a spur between the two.</summary>
    public static float Width(HavenWorldMap map, int way) => map.WayKinds[way] switch
    {
        HavenWorldMap.WayKind.Road => map.Recipe.roadWidth,
        HavenWorldMap.WayKind.Kept => map.Recipe.roadWidth,
        HavenWorldMap.WayKind.Spur => (map.Recipe.roadWidth + map.Recipe.trailWidth) * 0.5f,
        _ => map.Recipe.trailWidth,
    };

    // ----- Helpers -----

    private static void Progress(string step, float done) => EditorUtility.DisplayProgressBar("Make World Tiles", step, done);

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    /// <summary>
    /// A terrain's values along its four edges (its heights in world y, or its mist), read once on the main thread, so a point
    /// outside it can ask what lies at the nearest point of its edge from any thread.
    /// </summary>
    public sealed class Rim
    {
        public readonly Rect Rect;
        private readonly float[] west, east, south, north;

        /// <param name="values">Rows south to north, columns west to east, the first and last on the terrain's edges.</param>
        public Rim(Terrain terrain, float[,] values)
            : this(HavenLandTile.Area(terrain), values)
        {
        }

        public Rim(Rect rect, float[,] values)
        {
            Rect = rect;
            int rows = values.GetLength(0), columns = values.GetLength(1);
            west = new float[rows];
            east = new float[rows];
            south = new float[columns];
            north = new float[columns];
            for (int y = 0; y < rows; y++)
            {
                west[y] = values[y, 0];
                east[y] = values[y, columns - 1];
            }

            for (int x = 0; x < columns; x++)
            {
                south[x] = values[0, x];
                north[x] = values[rows - 1, x];
            }
        }

        /// <summary>Metres from a point to the terrain (0 on or inside it).</summary>
        public float Distance(Vector2 point)
        {
            float dx = Mathf.Max(0f, Mathf.Max(Rect.xMin - point.x, point.x - Rect.xMax));
            float dz = Mathf.Max(0f, Mathf.Max(Rect.yMin - point.y, point.y - Rect.yMax));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The value at the nearest point of the edge (a corner's beyond a corner); inside, the nearest edge's.</summary>
        public float At(Vector2 point)
        {
            float u = Mathf.InverseLerp(Rect.xMin, Rect.xMax, point.x), v = Mathf.InverseLerp(Rect.yMin, Rect.yMax, point.y);
            bool westOf = point.x <= Rect.xMin, eastOf = point.x >= Rect.xMax, southOf = point.y <= Rect.yMin, northOf = point.y >= Rect.yMax;
            if (!westOf && !eastOf && !southOf && !northOf)
            {
                // Inside: the nearest edge.
                float toWest = point.x - Rect.xMin, toEast = Rect.xMax - point.x, toSouth = point.y - Rect.yMin, toNorth = Rect.yMax - point.y;
                float least = Mathf.Min(Mathf.Min(toWest, toEast), Mathf.Min(toSouth, toNorth));
                westOf = least == toWest;
                eastOf = !westOf && least == toEast;
                southOf = !westOf && !eastOf && least == toSouth;
                northOf = !westOf && !eastOf && !southOf;
            }

            if (eastOf || westOf)
            {
                return Along(eastOf ? east : west, v);
            }

            return Along(northOf ? north : south, u);
        }

        /// <summary>
        /// A rim of other values on the same edges: <paramref name="value"/> of each edge point, the way out of the terrain there and
        /// this rim's value, then each the largest within <paramref name="spread"/> m round the rim, smoothed over as far (never
        /// below its own value). The four edges are spread as one closed ring, a corner worth the larger of its two ways out: spread
        /// each by itself, the two edges at a corner ended in different values, and the ground beyond the corner stepped between them.
        /// </summary>
        public Rim Along(Func<Vector2, Vector2, float, float> value, float spread)
        {
            int rows = west.Length - 1, columns = south.Length - 1;
            // Round it with the sun: up the west edge, along the north, down the east, back along the south.
            var ring = new float[2 * (rows + columns)];
            for (int i = 0; i < ring.Length; i++)
            {
                ring[i] = float.MinValue;
            }

            void Take(int at, Vector2 point, Vector2 outward, float own) =>
                ring[at % ring.Length] = Mathf.Max(ring[at % ring.Length], value(point, outward, own));
            for (int y = 0; y <= rows; y++)
            {
                float z = Mathf.Lerp(Rect.yMin, Rect.yMax, y / (float)rows);
                Take(y, new Vector2(Rect.xMin, z), Vector2.left, west[y]);
                Take(rows + columns + (rows - y), new Vector2(Rect.xMax, z), Vector2.right, east[y]);
            }

            for (int x = 0; x <= columns; x++)
            {
                float across = Mathf.Lerp(Rect.xMin, Rect.xMax, x / (float)columns);
                Take(rows + x, new Vector2(across, Rect.yMax), Vector2.up, north[x]);
                Take(2 * rows + columns + (columns - x), new Vector2(across, Rect.yMin), Vector2.down, south[x]);
            }

            ring = Spread(ring, Mathf.RoundToInt(spread / (Rect.height / rows)));
            float[] newWest = new float[rows + 1], newEast = new float[rows + 1], newSouth = new float[columns + 1], newNorth = new float[columns + 1];
            for (int y = 0; y <= rows; y++)
            {
                newWest[y] = ring[y];
                newEast[y] = ring[rows + columns + (rows - y)];
            }

            for (int x = 0; x <= columns; x++)
            {
                newNorth[x] = ring[rows + x];
                newSouth[x] = ring[(2 * rows + columns + (columns - x)) % ring.Length];
            }

            return new Rim(Rect, newWest, newEast, newSouth, newNorth);
        }

        private Rim(Rect rect, float[] west, float[] east, float[] south, float[] north)
        {
            Rect = rect;
            this.west = west;
            this.east = east;
            this.south = south;
            this.north = north;
        }

        // Round a closed ring: each value the largest within reach, then the mean of those within reach. At a peak every value
        // averaged is at least the peak's, so the result never falls below a value it started with.
        private static float[] Spread(float[] ring, int reach)
        {
            int count = ring.Length;
            reach = Mathf.Min(reach, (count - 1) / 2);
            var widest = new float[count];
            for (int i = 0; i < count; i++)
            {
                float most = float.MinValue;
                for (int k = -reach; k <= reach; k++)
                {
                    most = Mathf.Max(most, ring[(i + k + count) % count]);
                }

                widest[i] = most;
            }

            double sum = 0;
            for (int k = -reach; k <= reach; k++)
            {
                sum += widest[(k + count) % count];
            }

            var smooth = new float[count];
            for (int i = 0; i < count; i++)
            {
                smooth[i] = (float)(sum / (2 * reach + 1));
                sum += widest[(i + reach + 1) % count] - widest[(i - reach + count) % count];
            }

            return smooth;
        }

        private static float Along(float[] edge, float t)
        {
            float at = Mathf.Clamp01(t) * (edge.Length - 1);
            int i = Mathf.Min(edge.Length - 2, Mathf.FloorToInt(at));
            return Mathf.Lerp(edge[i], edge[i + 1], at - i);
        }
    }
}
