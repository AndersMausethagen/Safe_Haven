using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Safe Haven › World › Haven Prototype › Make Land Tile (Docs/HavenWorldMapPlan_2026-12-11.md, step 1.2): one land tile beside the
/// Haven's, made from a <see cref="LandTileRecipe"/> in the Haven prototype scene only. The tile is a terrain of its own, the size,
/// resolutions and settings of the Haven's, on the same grouping, so the two meet at a seam with one height. Its ground is the
/// recipe's benches (<see cref="LandTilePlan"/>), painted by its look's rules with rock on the steep, its woods are the raids' forest
/// as terrain trees (none in its glades, on its scrambles or by a cliff), then grass and its own mist map.
/// <para>
/// Where it meets the Haven's tile the Haven's rim (28 m over 45 m) is opened: on a shared edge the rim is not the world's edge any
/// more. The ground just inside it carries on to the seam (heights, paint and grass), as a hand edit the World Builder takes as built,
/// so what stood on the rim moves with the ground and no later build puts it back.
/// </para>
/// Everything made lies in the prototype's own folder (Lands/<tile>); a second make replaces it.
/// </summary>
public static class HavenLandTile
{
    public const string MistyWoodsRecipePath = "Assets/_Project/Data/World/Lands/Misty Woods Land.asset";
    private const string MistyWoodsMapPath = "Assets/_Project/Data/Raids/Maps/MistyWoods Map.asset";
    private const float RimMargin = 5f;   // metres inside the rim's foot whose ground carries on to the seam
    private const float RimEase = 15f;    // metres over which the rim gives way to that ground
    private const float SeamSpread = 40f; // metres along the edge the ground just inside is spread over by the seam
    private const int MistSize = 256;
    private const int WoodsResolution = 512;
    private const string RimMarker = "Haven Rim Opened (East).txt";

    [MenuItem("Safe Haven/World/Haven Prototype/Make Land Tile")]
    private static void MakeFromMenu()
    {
        string refusal = Refusal();
        if (refusal != null)
        {
            EditorUtility.DisplayDialog("Make Land Tile", refusal, "OK");
            return;
        }

        var selected = Selection.activeObject as LandTileRecipe;
        string named = selected != null ? $"\"{selected.name}\"" : "the Misty Woods land";
        if (!EditorUtility.DisplayDialog("Make Land Tile",
                $"Make a land tile from {named} beside the Haven's, in this prototype? It replaces one made before, opens the Haven " +
                "tile's rim where the two meet (once) and saves the prototype. It takes about a minute, writes only the prototype's files " +
                "and cannot be undone: the undo history is cleared (make it again, or make the prototype again).",
                "Make", "Cancel"))
        {
            return;
        }

        LandTileRecipe recipe = selected != null ? selected : EnsureMistyWoods();

        try
        {
            EditorUtility.DisplayProgressBar("Make Land Tile", "Ground, paint, woods, grass and mist", 0.3f);
            Debug.Log("Make Land Tile: " + Make(recipe));
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    /// <summary>Why a tile may not be made now, or null: only in a Haven prototype, never beside the Haven, never in Play mode.</summary>
    public static string Refusal()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return "Leave Play mode first.";
        }

        if (!HavenPrototypeScene.InPrototype())
        {
            return "Land tiles are made in the Haven prototype only (Safe Haven › World › Haven Prototype › Make Prototype Scene), never in the Haven.";
        }

        if (SceneManager.GetActiveScene().path == HavenWorldTiles.ScenePath)
        {
            return "The world prototype's tiles are made by Safe Haven › World › Haven Prototype › Make World Tiles.";
        }

        if (HavenPrototypeScene.HavenOpenBesideAPrototype())
        {
            return "The Haven is open beside the prototype: close it first, so nothing made here can reach it.";
        }

        if (SceneManager.GetActiveScene().isDirty)
        {
            return "Save or revert the prototype first: making a tile saves it, and would save those changes with it.";
        }

        return null;
    }

    /// <summary>The Misty Woods land recipe (tile (1, 0), the raids' Misty Woods forest), made the first time it is wanted.</summary>
    public static LandTileRecipe EnsureMistyWoods()
    {
        var recipe = AssetDatabase.LoadAssetAtPath<LandTileRecipe>(MistyWoodsRecipePath);
        if (recipe != null)
        {
            return recipe;
        }

        string folder = Path.GetDirectoryName(MistyWoodsRecipePath).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(folder))
        {
            AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
        }

        recipe = ScriptableObject.CreateInstance<LandTileRecipe>();
        recipe.woods = AssetDatabase.LoadAssetAtPath<RaidMapDefinition>(MistyWoodsMapPath);
        AssetDatabase.CreateAsset(recipe, MistyWoodsRecipePath);
        AssetDatabase.SaveAssets();
        return recipe;
    }

    /// <summary>The Haven's own tile in a scene: the largest terrain over the portal (an overpass deck is a small terrain).</summary>
    public static Terrain HavenTile(Scene scene) => Tiles(scene)
        .Where(terrain => Area(terrain).Contains(Vector2.zero))
        .OrderByDescending(terrain => terrain.terrainData.size.x)
        .FirstOrDefault();

    /// <summary>The name of a tile's terrain and of its folder: "Land Tile 1,0".</summary>
    public static string TileName(Vector2Int tile) => $"Land Tile {tile.x},{tile.y}";

    /// <summary>
    /// Makes the recipe's tile in the open prototype, replacing one made before. Returns a report. Throws when it may not run here
    /// (<see cref="Refusal"/>) or the prototype's Haven tile is missing or not the prototype's own copy.
    /// </summary>
    public static string Make(LandTileRecipe recipe)
    {
        string refusal = Refusal();
        if (refusal != null)
        {
            throw new System.InvalidOperationException(refusal);
        }

        if (recipe == null)
        {
            throw new System.ArgumentNullException(nameof(recipe));
        }

        if (recipe.tile == Vector2Int.zero)
        {
            throw new System.ArgumentException("Tile (0, 0) is the Haven's own.");
        }

        Scene scene = SceneManager.GetActiveScene();
        Terrain haven = HavenTile(scene);
        if (haven == null)
        {
            throw new System.InvalidOperationException("The prototype has no Haven tile (a terrain over the portal).");
        }

        string havenData = AssetDatabase.GetAssetPath(haven.terrainData);
        if (!havenData.StartsWith(HavenPrototypeScene.PrototypesRoot, System.StringComparison.Ordinal))
        {
            throw new System.InvalidOperationException($"The Haven tile's data is not the prototype's own copy ({havenData}): make the prototype again.");
        }

        TerrainData source = haven.terrainData;
        Vector3 size = source.size;
        Vector3 corner = haven.GetPosition() + new Vector3(recipe.tile.x * size.x, 0f, recipe.tile.y * size.z);
        Terrain west = Tiles(scene).FirstOrDefault(terrain => terrain.terrainData.size == size &&
                                                             Vector3.Distance(terrain.GetPosition(), corner - new Vector3(size.x, 0f, 0f)) < 0.5f);
        if (west != haven)
        {
            // Only a seam on the west is shaped and stitched today (the multi-tile generator, step 3, does every side).
            throw new System.ArgumentException($"Tile {recipe.tile} has no Haven tile to its west: only (1, 0) can be made in this prototype.");
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var report = new System.Text.StringBuilder();
        string name = TileName(recipe.tile);
        string folder = $"{Path.GetDirectoryName(scene.path).Replace('\\', '/')}/Lands/{name}";
        if (!folder.StartsWith(HavenPrototypeScene.PrototypesRoot, System.StringComparison.Ordinal))
        {
            throw new System.InvalidOperationException("A land tile's files go in the prototype's folder only: " + folder);
        }

        RemoveTile(scene, recipe.tile, folder);
        try
        {
            Build(recipe, scene, haven, folder, corner, report);
        }
        catch
        {
            // Half a tile is worse than none: the scene is left unsaved without it. The Haven's rim, if it was being opened, may be
            // half done: then make the prototype again (its marker is written only once the rim is open).
            RemoveTile(scene, recipe.tile, folder);
            throw;
        }

        Terrain tile = Tiles(scene).First(terrain => terrain.name == name);
        tile.Flush();
        WorldBuilder.Settle(scene);
        // Not undoable (its files are made and replaced whole), so no undo step may hold a part of it: a Ctrl+Z took the tile's own
        // material back to the Haven's it was copied from (its last recorded state) and left the rest. The paint's and grass's
        // whole-terrain undo steps also hold hundreds of MB.
        PaintUndoStep.Forget(tile.terrainData);
        PaintUndoStep.Forget(haven.terrainData);
        Undo.ClearAll();
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene); // the prototype's own scene: its new files and the scene that holds them are kept together
        report.Append($"seam error {SeamError(haven, tile):F3} m; {clock.Elapsed.TotalSeconds:F0} s");
        return $"{name} at {corner}: " + report;
    }

    private static void RemoveTile(Scene scene, Vector2Int at, string folder)
    {
        foreach (Terrain old in Tiles(scene).Where(terrain => terrain.name == TileName(at)).ToList())
        {
            Object.DestroyImmediate(old.gameObject);
        }

        List<GameObject> features = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
            .Where(t => t.name == FeaturesName(at)).Select(t => t.gameObject).ToList();
        foreach (GameObject old in features)
        {
            Object.DestroyImmediate(old);
        }

        if (features.Count > 0)
        {
            // The road laid on the Haven's side goes with them now, not at the next build: a new tile is stitched to the Haven's
            // edge as it stands, and the old road's ground taken back after that left a step at the seam.
            WorldBuilder.BuildChanged(false);
        }

        if (AssetDatabase.IsValidFolder(folder))
        {
            AssetDatabase.DeleteAsset(folder);
        }
    }

    private static void Build(LandTileRecipe recipe, Scene scene, Terrain haven, string folder, Vector3 corner, System.Text.StringBuilder report)
    {
        EnsureFolder(folder);
        string name = TileName(recipe.tile);
        TerrainData source = haven.terrainData;
        Vector3 size = source.size;
        WorldLook look = WorldLook.All.FirstOrDefault(l => l.Name == recipe.look) ?? WorldLook.MossyForest;
        WorldAssets.EnsureAll();
        string marker = $"{Path.GetDirectoryName(scene.path).Replace('\\', '/')}/Lands/{RimMarker}";
        if (File.Exists(marker))
        {
            report.Append("Haven rim already open; ");
        }
        else
        {
            var havenRecipe = AssetDatabase.LoadAssetAtPath<HavenWorldRecipe>(HavenWorldGenerator.RecipePath);
            report.Append(OpenRim(haven, look.Rules(look.PaintLooks[0]), havenRecipe != null ? havenRecipe.rim.y : 45f)).Append("; ");
            EnsureFolder(Path.GetDirectoryName(marker).Replace('\\', '/'));
            File.WriteAllText(marker, "The Haven tile's east rim was opened for a land tile (HavenLandTile.OpenRim); it is opened once. " +
                                      "Make the prototype again to have it back.\n");
            AssetDatabase.ImportAsset(marker);
        }

        // Ground.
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
        var plan = new LandTilePlan(recipe, new Vector2(corner.x, corner.z), size.x, EastEdge(haven));
        data.SetHeights(0, 0, Heights(plan, data, corner));
        StitchWest(haven, data, corner.y);

        // The terrain, set up as the Haven's is (its material too, so the seam's relief is the same on both sides), after it in the
        // hierarchy so the Haven's stays the scene's main terrain.
        GameObject go = Terrain.CreateTerrainGameObject(data);
        go.name = name;
        go.transform.SetParent(haven.transform.parent, false);
        go.transform.SetSiblingIndex(haven.transform.GetSiblingIndex() + 1);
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

        // Paint: the look's rules, then its rock on the steep.
        var world = go.AddComponent<WorldTerrain>();
        TerrainPaintRules rules = look.Rules(look.PaintLooks[0]);
        world.PaintRules = rules;
        data.terrainLayers = rules.Rules.Where(rule => rule.layer != null).Select(rule => rule.layer).Distinct().Take(14).ToArray();
        TerrainDisplacementEditor.Apply(tile);
        WorldPaint.Apply(tile, rules);
        report.Append($"paint {look.Name}: {data.terrainLayers.Length} layers; rock: {TerrainRock.PaintSteepGround(tile, look)}; ");

        // The road's line first, so the woods keep clear of it, and kept out of the forest wall's bands (else trunks, the stop and
        // the Not-Walkable ground would lie across it).
        LandTileWall.Line wall = LandTileWall.For(recipe, new Vector2(corner.x, corner.z), size.x);
        List<Vector2> road = Route(recipe, plan, haven, corner, size, wall);
        Crossing crossing = FindCrossing(plan, road, wall);
        int trees = Woods(plan, tile, road);
        report.Append($"woods {trees} trees and rocks; ");
        if (wall != null)
        {
            report.Append(LandTileWall.Plant(wall, tile)).Append("; ");
        }

        List<GameObject> grass = GrassSetup.EnsureAssets();
        int grown = GrassSetup.FillByGround(tile, grass, GrassSetup.DefaultFill(data), recipe.seed);
        report.Append($"grass {grown} cells; ");
        var features = new GameObject(FeaturesName(recipe.tile));
        features.transform.SetParent(tile.transform.parent, false);
        features.transform.SetSiblingIndex(tile.transform.GetSiblingIndex() + 1);
        report.Append(BuildRoad(recipe, road, crossing, look, features.transform)).Append("; ");
        // The road's build painted the Haven's path, bank and rock layers in: their displacement too, or the road would lie flat on
        // the tile and displaced on the Haven, a step at the seam (the editor's watch on layers only knows terrains seen before).
        GroundLayerPainter.RefreshDisplacement(tile);
        if (wall != null)
        {
            report.Append(LandTileWall.Stops(wall, tile, features.transform)).Append("; ");
            report.Append(LandTileWall.Skirt(wall, tile, features.transform, folder, name)).Append("; ");
        }

        report.Append("mist: ").Append(Mist(plan, tile, haven, true, wall)).Append("; ");
        GrassSetup.BakeGroundColour(tile); // with the road's paint in it
        Remember(tile, haven);
    }

    // What the Haven's ground remembers each land remembers of its own: trees felled, rocks gathered, saplings planted. The same save id
    // each time the tile is made, so a save of the prototype still finds it.
    internal static void Remember(Terrain tile, Terrain haven)
    {
        var entity = tile.gameObject.AddComponent<SaveableEntity>();
        if (haven.TryGetComponent(out SaveableEntity havens))
        {
            EditorUtility.CopySerialized(havens, entity);
        }

        var fields = new SerializedObject(entity);
        fields.FindProperty("id").stringValue = SaveId(tile.name);
        fields.ApplyModifiedPropertiesWithoutUndo();
        tile.gameObject.AddComponent<TerrainTreeMemory>();
        tile.gameObject.AddComponent<PlantedTrees>();
    }

    /// <summary>A land tile's id in saves: "world-tile-1-0" for World Tile 1,0.</summary>
    public static string SaveId(string tileName) => tileName.ToLowerInvariant().Replace(' ', '-').Replace(',', '-');

    // ----- Ground -----

    private static float[,] Heights(LandTilePlan plan, TerrainData data, Vector3 corner)
    {
        int resolution = data.heightmapResolution;
        Vector3 size = data.size;
        var heights = new float[resolution, resolution];
        System.Threading.Tasks.Parallel.For(0, resolution, row =>
        {
            float z = corner.z + row / (resolution - 1f) * size.z;
            for (int column = 0; column < resolution; column++)
            {
                float x = corner.x + column / (resolution - 1f) * size.x;
                heights[row, column] = Mathf.Clamp01((plan.Height(new Vector2(x, z)) - corner.y) / size.y);
            }
        });
        return heights;
    }

    // The west neighbour's east column, in metres above the portal's ground, south to north.
    private static float[] EastEdge(Terrain west)
    {
        TerrainData data = west.terrainData;
        int resolution = data.heightmapResolution;
        float[,] column = data.GetHeights(resolution - 1, 0, 1, resolution);
        var edge = new float[resolution];
        for (int row = 0; row < resolution; row++)
        {
            edge[row] = column[row, 0] * data.size.y + west.GetPosition().y;
        }

        return edge;
    }

    // The seam takes the neighbour's very heights, so the two terrains share one edge.
    private static void StitchWest(Terrain west, TerrainData data, float bottom)
    {
        float[] edge = EastEdge(west);
        var column = new float[edge.Length, 1];
        for (int row = 0; row < edge.Length; row++)
        {
            column[row, 0] = Mathf.Clamp01((edge[row] - bottom) / data.size.y);
        }

        data.SetHeights(0, 0, column);
    }

    private static float SeamError(Terrain west, Terrain tile)
    {
        if (west == null)
        {
            return 0f;
        }

        TerrainData a = west.terrainData, b = tile.terrainData;
        int resolution = b.heightmapResolution;
        float[,] east = a.GetHeights(resolution - 1, 0, 1, resolution), own = b.GetHeights(0, 0, 1, resolution);
        float worst = 0f;
        for (int row = 0; row < resolution; row++)
        {
            worst = Mathf.Max(worst, Mathf.Abs(east[row, 0] * a.size.y + west.GetPosition().y - own[row, 0] * b.size.y - tile.GetPosition().y));
        }

        return worst;
    }

    /// <summary>
    /// Opens the Haven tile's east rim (north: its north rim), from a little inside its foot to the edge, as the land beside it carries
    /// on: the ground just inside runs out to the seam, its rises spreading into slopes on the way (so a bench's cliff never runs on as
    /// a straight step); the woods' paint by <paramref name="rules"/>, eased in (world-placed, so it meets the tile's own paint); the
    /// undergrowth and trees of the band just inside, moved out over the rim. Done as a hand edit, so the World Builder moves what
    /// stood there with the ground and takes it as built. Returns a summary.
    /// </summary>
    public static string OpenRim(Terrain haven, TerrainPaintRules rules, float rimWidth, bool north = false)
    {
        TerrainData data = haven.terrainData;
        int layers = data.terrainLayers.Union(rules.Rules.Where(rule => rule.layer != null).Select(rule => rule.layer)).Count();
        if (layers > data.terrainLayers.Length && layers > 16)
        {
            // Checked before anything changes: the paint would add the woods' layers past the 16 the ground's displacement reads.
            throw new System.InvalidOperationException($"The woods' rules would give the Haven tile {layers} ground layers; past 16 its displacement does not read them.");
        }

        return OpenRim(haven, (cells, ease) => WorldPaint.Apply(haven, rules, cells, ease), rimWidth, north);
    }

    /// <summary>The same, the opened ground painted by <paramref name="paint"/>: given the paint cells and how much to paint at a world
    /// point (the rim's ease, 0 inside the rim's foot to 1 by the seam), as the world's tiles paint it to match the land beyond.</summary>
    internal static string OpenRim(Terrain haven, System.Action<RectInt, System.Func<Vector2, float>> paint, float rimWidth, bool north)
    {
        TerrainData data = haven.terrainData;
        Vector3 size = data.size;
        Vector3 corner = haven.GetPosition();
        float across = north ? size.z : size.x;
        float from = across - rimWidth - RimMargin; // metres from the terrain's west (south) edge
        float band = across - from;
        if (band > from)
        {
            throw new System.ArgumentException($"A rim of {rimWidth} m is wider than half the {across} m tile.");
        }

        float Ease(float x) => Mathf.SmoothStep(0f, 1f, (x - from) / RimEase);

        // Heights: the ground at the rim's foot, spread along the edge more the nearer the seam. Indexed along the edge and across it
        // (towards the edge): a heightmap's row and column on the east, its column and row on the north.
        HandEdits.See(haven);
        int resolution = data.heightmapResolution;
        float cell = (north ? size.x : size.z) / (resolution - 1);
        float[,] heights = data.GetHeights(0, 0, resolution, resolution);
        float Get(int along, int at) => north ? heights[at, along] : heights[along, at];
        void Put(int along, int at, float value)
        {
            if (north)
            {
                heights[at, along] = value;
            }
            else
            {
                heights[along, at] = value;
            }
        }

        int inner = Mathf.FloorToInt(from / across * (resolution - 1));
        var sums = new double[resolution + 1];
        for (int along = 0; along < resolution; along++)
        {
            sums[along + 1] = sums[along] + Get(along, inner);
        }

        float lowered = 0f;
        for (int at = inner + 1; at < resolution; at++)
        {
            float d = at / (resolution - 1f) * across;
            int reach = Mathf.RoundToInt(Mathf.Clamp01((d - from) / band) * SeamSpread / cell);
            float ease = Ease(d);
            for (int along = 0; along < resolution; along++)
            {
                int low = Mathf.Max(0, along - reach), high = Mathf.Min(resolution - 1, along + reach);
                float ground = (float)((sums[high + 1] - sums[low]) / (high - low + 1));
                float opened = Mathf.Lerp(Get(along, at), ground, ease);
                lowered = Mathf.Max(lowered, (Get(along, at) - opened) * size.y);
                Put(along, at, opened);
            }
        }

        data.SetHeights(0, 0, heights);
        // Told to the World Builder as a hand edit itself: right after a build (or an undo) it lets heightmap changes pass unnoted.
        HandEdits.Note(haven, north ? new RectInt(0, inner, resolution, resolution - inner) : new RectInt(inner, 0, resolution - inner, resolution));

        // Paint: the woods' rules over the opened ground, by world position as the tile's own.
        int cellsAcross = data.alphamapResolution;
        int innerPaint = Mathf.FloorToInt(from / across * cellsAcross);
        paint(north ? new RectInt(0, innerPaint, cellsAcross, cellsAcross - innerPaint) : new RectInt(innerPaint, 0, cellsAcross - innerPaint, cellsAcross),
            point => Ease(north ? point.y - corner.z : point.x - corner.x));

        // Undergrowth: the band just inside, moved out over the rim.
        int detail = data.detailResolution;
        int innerDetail = Mathf.FloorToInt(from / across * detail);
        int width = detail - innerDetail;
        for (int layer = 0; layer < data.detailPrototypes.Length; layer++)
        {
            if (north)
            {
                data.SetDetailLayer(0, innerDetail, layer, data.GetDetailLayer(0, innerDetail - width, detail, width, layer));
            }
            else
            {
                data.SetDetailLayer(innerDetail, 0, layer, data.GetDetailLayer(innerDetail - width, 0, width, detail, layer));
            }
        }

        // Trees: the rim's go, and the band's just inside are moved out over it (the woods carry on to the seam).
        float edge = from / across, shift = band / across;
        var trees = new List<TreeInstance>(data.treeInstances.Length);
        int moved = 0;
        foreach (TreeInstance tree in data.treeInstances)
        {
            float position = north ? tree.position.z : tree.position.x;
            if (position <= edge)
            {
                trees.Add(tree);
            }

            if (position > edge - shift && position <= edge)
            {
                TreeInstance copy = tree;
                copy.position = north ? new Vector3(tree.position.x, tree.position.y, tree.position.z + shift)
                                      : new Vector3(tree.position.x + shift, tree.position.y, tree.position.z);
                trees.Add(copy);
                moved++;
            }
        }

        int gone = data.treeInstances.Length + moved - trees.Count;
        data.SetTreeInstances(trees.ToArray(), true);
        EditorUtility.SetDirty(data);
        string followed = HandEdits.FinishAll() ? $"{HandEdits.LastMoved} objects moved with the ground" : "the World Builder saw no edit: nothing moved with the ground";
        GroundLayerPainter.RefreshDisplacement(haven);
        return $"Haven {(north ? "north" : "east")} rim opened over its last {band:F0} m (lowered up to {lowered:F1} m; {gone} rim trees and rocks gone, {moved} woods trees carried out; {followed})";
    }

    // ----- Woods -----

    // The raids' forest as terrain trees: dense on the benches, none in the glades, on the scrambles or within a few metres of a cliff
    // (from above its line shows through the woods, and a crown never hides the drop); undergrowth stays by the cliffs and scrambles.
    private static int Woods(LandTilePlan plan, Terrain terrain, List<Vector2> road)
    {
        LandTileRecipe recipe = plan.Recipe;
        if (recipe.woods == null)
        {
            return 0;
        }

        TerrainData data = terrain.terrainData;
        const int resolution = WoodsResolution;
        var path = new byte[resolution * resolution];
        var forest = new byte[resolution * resolution];
        var clearing = new byte[resolution * resolution];
        Vector3 origin = terrain.GetPosition();
        float scramble = recipe.scrambleWidth * 0.5f + 2f;
        List<Vector2> scrambles = plan.Scrambles().ToList();
        System.Threading.Tasks.Parallel.For(0, resolution, y =>
        {
            for (int x = 0; x < resolution; x++)
            {
                var point = new Vector2(origin.x + (x + 0.5f) / resolution * plan.Size, origin.z + (y + 0.5f) / resolution * plan.Size);
                int cell = y * resolution + x;
                // Thicker and thinner stands, so the canopy is never one even carpet.
                float stands = Mathf.Lerp(0.55f, 1f, Mathf.PerlinNoise(point.x / 70f + recipe.seed * 0.013f, point.y / 70f + 3.1f));
                forest[cell] = (byte)Mathf.RoundToInt(recipe.woodsDensity * stands * 255f);
                if (plan.InGlade(point))
                {
                    clearing[cell] = 255;
                }
                else if (plan.CliffDistance(point) < recipe.cliffClearing || scrambles.Exists(s => (s - point).sqrMagnitude < scramble * scramble))
                {
                    clearing[cell] = 115;
                }
            }
        });

        // The road: its tread bare, its verges free of trees (undergrowth stays).
        float cellSize = plan.Size / resolution, tread = recipe.roadWidth * 0.5f + 1f, reach = tread + recipe.roadClearing;
        for (int i = 0; road != null && i + 1 < road.Count; i++)
        {
            Vector2 a = road[i], b = road[i + 1];
            int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach - origin.x) / cellSize));
            int x1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach - origin.x) / cellSize));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - reach - origin.z) / cellSize));
            int y1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + reach - origin.z) / cellSize));
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    var point = new Vector2(origin.x + (x + 0.5f) * cellSize, origin.z + (y + 0.5f) * cellSize);
                    float distance = DistanceToSegment(point, a, b);
                    int cell = y * resolution + x;
                    if (distance < tread)
                    {
                        path[cell] = 255;
                        clearing[cell] = 255;
                    }
                    else if (distance < reach)
                    {
                        clearing[cell] = (byte)Mathf.Max(clearing[cell], 115);
                    }
                }
            }
        }

        RaidMapDefinition scaled = recipe.woods.ScaledBy(plan.Size / recipe.woods.Size);
        try
        {
            scaled.UseGenerated(resolution, path, forest, clearing, new RaidMapMood(), recipe.seed);
            int trees = RaidMapSurface.Scatter(data, scaled, new List<RaidMapSurface.Clearing>(), out int rocks);
            terrain.Flush();
            return trees + rocks;
        }
        finally
        {
            Object.DestroyImmediate(scaled);
        }
    }

    // ----- Road -----

    // The road's line, from the Haven's path end over the seam and across the tile's benches by their gentlest ways, on the ground as
    // it is before the road is built (the tile's from its plan, the Haven's from its terrain). Null for no road.
    private static List<Vector2> Route(LandTileRecipe recipe, LandTilePlan plan, Terrain haven, Vector3 corner, Vector3 size,
                                       LandTileWall.Line wall)
    {
        if (recipe.roadFrom == recipe.roadTo)
        {
            return null;
        }

        float Ground(Vector2 point) => point.x >= corner.x
            ? plan.Height(point)
            : haven.SampleHeight(new Vector3(point.x, 0f, point.y)) + haven.GetPosition().y;
        float west = Mathf.Max(haven.GetPosition().x, Mathf.Min(recipe.roadFrom.x, recipe.roadTo.x) - 40f);
        float east = Mathf.Min(corner.x + size.x, Mathf.Max(recipe.roadFrom.x, recipe.roadTo.x) + 40f);
        Rect bounds = Rect.MinMaxRect(west, corner.z + 2f, east, corner.z + size.z - 2f);
        if (!bounds.Contains(recipe.roadFrom) || !bounds.Contains(recipe.roadTo))
        {
            Debug.LogWarning($"Make Land Tile: the road's ends {recipe.roadFrom} and {recipe.roadTo} must lie on the Haven tile and this one: no road.");
            return null;
        }

        System.Func<Vector2, bool> barred = null;
        if (wall != null)
        {
            barred = point => wall.Bands(point, RoadClear);
        }

        List<Vector2> road = LandTileRoute.Find(Ground, bounds, recipe.roadFrom, recipe.roadTo, barred: barred);
        if (road == null)
        {
            Debug.LogWarning($"Make Land Tile: no way for the road from {recipe.roadFrom} to {recipe.roadTo} outside the forest wall's bands: no road.");
        }

        return road;
    }

    // How far the road keeps from the forest wall's open strip (its half width and a margin for the smoothing of its line).
    private const float RoadClear = 12f;

    // The road as a World Builder path, graded as the Haven's roads are (cut and filled over 30 m, so a bench's rise becomes a ramp),
    // in the Haven's path ground so it carries on from the Haven's path; built at once, across the seam.
    /// <summary>Where a ravine crosses the road, under an overpass.</summary>
    private sealed class Crossing
    {
        public int Index;                 // the road point it crosses at
        public List<Vector2> Line;        // the ravine's line, across the road
    }

    /// <summary>
    /// The road point nearest the recipe's share along the road on this tile where the road runs straightest and the ground along
    /// the ravine's own (bending) line is flattest, with the ravine's walls well clear of cliff lines and of the forest wall, its
    /// reach inside the tile and road enough either side to find both banks. Null for none.
    /// </summary>
    private static Crossing FindCrossing(LandTilePlan plan, List<Vector2> road, LandTileWall.Line wall)
    {
        LandTileRecipe recipe = plan.Recipe;
        if (road == null || recipe.overpassAt <= 0f)
        {
            return null;
        }

        var travelled = new float[road.Count];
        for (int i = 1; i < road.Count; i++)
        {
            travelled[i] = travelled[i - 1] + Vector2.Distance(road[i - 1], road[i]);
        }

        float margin = recipe.ravineReach + 20f, total = travelled[road.Count - 1];
        var inside = new Rect(plan.Origin.x + margin, plan.Origin.y + margin, plan.Size - 2f * margin, plan.Size - 2f * margin);
        List<int> on = Enumerable.Range(1, Mathf.Max(0, road.Count - 2))
            .Where(i => inside.Contains(road[i]) && travelled[i] >= WalkReach && total - travelled[i] >= WalkReach).ToList();
        if (on.Count == 0)
        {
            return null;
        }

        // The ravine's walls run out to about half its floor and most of its depth from its middle line.
        float halfWidth = recipe.ravineFloor * 0.5f + recipe.ravineDepth * 0.7f;
        int target = on[Mathf.Clamp(Mathf.RoundToInt(recipe.overpassAt * (on.Count - 1)), 0, on.Count - 1)];
        Crossing best = null;
        float bestScore = float.MaxValue;
        foreach (int i in on.Where(i => Mathf.Abs(i - target) <= 4))
        {
            List<Vector2> line = RavineLine(road, i, recipe);
            float low = float.MaxValue, high = float.MinValue;
            bool clear = true;
            for (int k = 1; k < line.Count && clear; k++)
            {
                float length = Vector2.Distance(line[k - 1], line[k]);
                for (float s = 0f; s <= length && clear; s += 2f)
                {
                    Vector2 point = Vector2.Lerp(line[k - 1], line[k], s / length);
                    float height = plan.Height(point);
                    low = Mathf.Min(low, height);
                    high = Mathf.Max(high, height);
                    // A ravine cutting a cliff line leaves a notch in it; one in the forest wall's bands breaks the wall.
                    clear = plan.CliffDistance(point) >= 8f + halfWidth &&
                            (wall == null || (!wall.Deep(point) && wall.Distance(point) >= wall.ClearEnd(point.x) + halfWidth + 10f));
                }
            }

            if (!clear)
            {
                continue;
            }

            float turn = Vector2.Angle(road[i] - road[i - 1], road[i + 1] - road[i]);
            float score = high - low + turn * 0.2f + Mathf.Abs(i - target);
            if (score < bestScore)
            {
                bestScore = score;
                best = new Crossing { Index = i, Line = line };
            }
        }

        return best;
    }

    /// <summary>The ravine's line across the road at one of its points: straight where the road crosses (so the overpass's banks
    /// face each other), bending more the farther it runs from it, so it reads as worn by water, not cut.</summary>
    private static List<Vector2> RavineLine(List<Vector2> road, int at, LandTileRecipe recipe)
    {
        Vector2 forward = (road[at + 1] - road[at - 1]).normalized, side = new Vector2(-forward.y, forward.x);
        var line = new List<Vector2>();
        var random = new System.Random(recipe.seed + 300);
        for (int k = 0; k <= 6; k++)
        {
            float d = Mathf.Lerp(-recipe.ravineReach, recipe.ravineReach, k / 6f);
            float bend = ((float)random.NextDouble() - 0.5f) * recipe.ravineReach * 0.6f * Mathf.Abs(k - 3) / 3f;
            line.Add(road[at] + side * d + forward * bend);
        }

        return line;
    }

    private static string BuildRoad(LandTileRecipe recipe, List<Vector2> line, Crossing crossing, WorldLook look, Transform features)
    {
        if (line == null || line.Count < 2)
        {
            return "no road";
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var report = new System.Text.StringBuilder();
        var parts = new List<List<Vector2>> { line };
        if (crossing == null && recipe.overpassAt > 0f)
        {
            report.Append("no overpass: no road point near its share has the ravine's walls 8 m from a cliff line and clear of the " +
                          "forest wall, its reach inside the tile and road enough either side; ");
        }

        if (crossing != null)
        {
            // The ravine is cut first, then the road stops at its banks and an overpass carries it over: a road laid across a
            // ravine would follow the ground down into it.
            List<(Vector2 Point, int Segment, float Before)> back = Walk(line, crossing.Index, -1), ahead = Walk(line, crossing.Index, 1);
            GameObject ravine = MakeRavine(features, recipe, crossing, look);
            WorldBuilder.BuildChanged(false);
            report.Append($"ravine cut in {clock.Elapsed.TotalSeconds:F1} s; ");
            (Vector2 Point, int Segment)? west = Bank(back), east = Bank(ahead);
            if (west.HasValue && east.HasValue)
            {
                // A bank on a road point itself would give the part two knots in one place: the bank stands for it.
                List<Vector2> before = line.Take(west.Value.Segment).Where(p => Vector2.Distance(p, west.Value.Point) > 0.3f)
                    .Append(west.Value.Point).ToList();
                List<Vector2> after = new[] { east.Value.Point }
                    .Concat(line.Skip(east.Value.Segment + 1).Where(p => Vector2.Distance(p, east.Value.Point) > 0.3f)).ToList();
                parts = new List<List<Vector2>> { before, after };
                MakeOverpass(features, recipe, west.Value.Point, east.Value.Point);
                report.Append($"overpass {Vector2.Distance(west.Value.Point, east.Value.Point):F0} m; ");
            }
            else
            {
                // No ravine without its overpass: the last build takes its ground back, and the road runs on as one.
                Object.DestroyImmediate(ravine);
                report.Append($"no ravine: no bank found {(west.HasValue ? "east" : east.HasValue ? "west" : "either side")} of it within " +
                              $"{WalkReach:F0} m; ");
            }
        }

        float length = 0f;
        for (int p = 0; p < parts.Count; p++)
        {
            if (parts[p].Count >= 2)
            {
                MakeRoad(features, recipe, parts[p], parts.Count == 1 ? "Land Road" : $"Land Road {p + 1}");
            }

            for (int i = 1; i < parts[p].Count; i++)
            {
                length += Vector2.Distance(parts[p][i - 1], parts[p][i]);
            }
        }

        var build = System.Diagnostics.Stopwatch.StartNew();
        WorldBuilder.BuildChanged(false);
        return report + $"road {length:F0} m in {parts.Count} part(s), {line.Count} knots, built in {build.Elapsed.TotalSeconds:F1} s ({WorldBuilder.LastReport})";
    }

    private static void MakeRoad(Transform parent, LandTileRecipe recipe, List<Vector2> line, string name) =>
        MakePath(parent, line, name, recipe.roadWidth, recipe.seed + 100, false);

    /// <summary>A World Builder path on the ground as it is, in the Haven's path ground, worn as the Haven's: a road graded over 30 m,
    /// a trail narrower, frayed and graded over 20 m (as HavenWorldGenerator's).</summary>
    internal static PathFeature MakePath(Transform parent, List<Vector2> line, string name, float width, int seed, bool trail)
    {
        var go = new GameObject(name, typeof(UnityEngine.Splines.SplineContainer));
        go.transform.SetParent(parent, false);
        UnityEngine.Splines.Spline spline = go.GetComponent<UnityEngine.Splines.SplineContainer>().Spline;
        spline.Clear();
        var road = go.AddComponent<PathFeature>();
        road.Configure(WorldLook.ForestLake.PathGround, null);
        road.ConfigureLook(width, trail ? 0.7f : 0.5f, trail ? 0.6f : 0.4f, trail ? 0.06f : 0.09f, trail ? 0.9f : 0.7f, trail ? 0.8f : 1.2f, trail ? 20f : 30f);
        var data = new SerializedObject(road);
        data.FindProperty("edgeScatter").objectReferenceValue = WorldLook.MossyForest.Palette("Path Edge");
        data.FindProperty("sink").floatValue = trail ? 0.08f : 0.12f;
        data.FindProperty("seed").intValue = seed;
        data.ApplyModifiedPropertiesWithoutUndo();
        foreach (Vector2 point in line)
        {
            spline.Add(new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(point.x, Ground(point), point.y)),
                UnityEngine.Splines.TangentMode.AutoSmooth);
        }

        return road;
    }

    private static GameObject MakeRavine(Transform parent, LandTileRecipe recipe, Crossing crossing, WorldLook look)
    {
        var go = new GameObject("Land Ravine", typeof(UnityEngine.Splines.SplineContainer));
        go.transform.SetParent(parent, false);
        UnityEngine.Splines.Spline spline = go.GetComponent<UnityEngine.Splines.SplineContainer>().Spline;
        spline.Clear();
        var ravine = go.AddComponent<RavineFeature>();
        // As the Haven's ravines are set up (HavenWorldGenerator): no crag pieces, the woods' rubble on the floor.
        ravine.Configure(null, look.Palette("Rubble"), TerrainRock.CliffRock != null ? TerrainRock.CliffRock : look.RockGround,
            look.Ground("Cedar Soil"), look.Ground("Cedar Moss"));
        var data = new SerializedObject(ravine);
        data.FindProperty("depth").floatValue = recipe.ravineDepth;
        data.FindProperty("floorWidth").floatValue = recipe.ravineFloor;
        data.FindProperty("seed").intValue = recipe.seed + 300;
        data.ApplyModifiedPropertiesWithoutUndo();
        foreach (Vector2 point in crossing.Line)
        {
            spline.Add(new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(point.x, Ground(point), point.y)),
                UnityEngine.Splines.TangentMode.AutoSmooth);
        }

        return go;
    }

    private static void MakeOverpass(Transform parent, LandTileRecipe recipe, Vector2 from, Vector2 to)
    {
        var go = new GameObject("Land Overpass", typeof(UnityEngine.Splines.SplineContainer));
        go.transform.SetParent(parent, false);
        UnityEngine.Splines.Spline spline = go.GetComponent<UnityEngine.Splines.SplineContainer>().Spline;
        spline.Clear();
        var overpass = go.AddComponent<OverpassFeature>();
        // The road's own ground on the deck, the woods' rubble along its edges (as the Overpass menu sets one up).
        overpass.Configure(WorldLook.ForestLake.PathGround, null, null, WorldLook.MossyForest.Palette("Rubble"));
        var data = new SerializedObject(overpass);
        data.FindProperty("width").floatValue = recipe.roadWidth;
        data.ApplyModifiedPropertiesWithoutUndo();
        foreach (Vector2 point in new[] { from, to })
        {
            spline.Add(new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(point.x, Ground(point), point.y)),
                UnityEngine.Splines.TangentMode.Linear);
        }
    }

    private const float WalkStep = 1f, WalkReach = 60f;

    /// <summary>Points along the road from one of its points, a metre apart, one way, with the ground's height under each now.</summary>
    private static List<(Vector2 Point, int Segment, float Before)> Walk(List<Vector2> line, int from, int direction)
    {
        var walked = new List<(Vector2, int, float)>();
        float travelled = 0f;
        for (int i = from; i + direction >= 0 && i + direction < line.Count && travelled < WalkReach; i += direction)
        {
            Vector2 a = line[i], b = line[i + direction];
            float segment = Vector2.Distance(a, b);
            for (float s = WalkStep; s <= segment && travelled + s <= WalkReach; s += WalkStep)
            {
                Vector2 point = Vector2.Lerp(a, b, s / segment);
                // The segment's near point (index; i, or i - 1 walking back): a road cut here keeps the points beyond it.
                walked.Add((point, direction < 0 ? i + direction + 1 : i, Ground(point)));
            }

            travelled += segment;
        }

        return walked;
    }

    /// <summary>
    /// Where a walk out of the ravine first reaches ground it left unchanged (within 0.3 m for 3 samples on end), at the third of them: the overpass's
    /// end and the road's. Its segment: in a walk back along the road, the road keeps its points before it; ahead, after it.
    /// </summary>
    private static (Vector2 Point, int Segment)? Bank(List<(Vector2 Point, int Segment, float Before)> walk)
    {
        bool entered = false;
        for (int i = 0; i < walk.Count; i++)
        {
            bool cut = walk[i].Before - Ground(walk[i].Point) > 0.3f;
            entered |= cut;
            if (!entered || cut)
            {
                continue;
            }

            int steady = 0;
            while (i + steady < walk.Count && walk[i + steady].Before - Ground(walk[i + steady].Point) <= 0.3f && steady < 3)
            {
                steady++;
            }

            if (steady >= 3)
            {
                return (walk[i + 2].Point, walk[i + 2].Segment); // 2 m past the edge, on ground the ravine left as it was
            }
        }

        return null;
    }

    /// <summary>The ground's height at a point: a tile's, never an overpass deck's over it.</summary>
    internal static float Ground(Vector2 point) => TryGround(point, out float ground) ? ground : 0f;

    /// <summary>The ground's height at a point, or false where no terrain lies (a tile not made yet).</summary>
    internal static bool TryGround(Vector2 point, out float ground)
    {
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (!WorldBuilder.NotGround(terrain) && Area(terrain).Contains(point))
            {
                ground = terrain.SampleHeight(new Vector3(point.x, 0f, point.y)) + terrain.GetPosition().y;
                return true;
            }
        }

        ground = 0f;
        return false;
    }

    internal static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector2.Distance(point, a + ab * t);
    }

    /// <summary>The name of the object holding a tile's World Builder features (its road).</summary>
    public static string FeaturesName(Vector2Int tile) => $"{TileName(tile)} Features";

    // ----- Mist -----

    // The Haven's mist settings, with a map of the tile's own: the woods' mist in patches, thinner in the glades (as the Haven's
    // woods), easing into the Haven's own map's amounts at the seam.
    private static string Mist(LandTilePlan plan, Terrain tile, Terrain haven, bool besideHaven, LandTileWall.Line wall)
    {
        if (!haven.TryGetComponent(out TerrainMist havenMist))
        {
            return "the Haven tile has no mist";
        }

        var mist = tile.gameObject.AddComponent<TerrainMist>();
        EditorUtility.CopySerialized(havenMist, mist);
        var havenRecipe = AssetDatabase.LoadAssetAtPath<HavenWorldRecipe>(HavenWorldGenerator.RecipePath);
        float woodsMist = havenRecipe != null ? havenRecipe.woodsMist : 0.55f;
        float gladeMist = havenRecipe != null ? havenRecipe.gladeMist : 0.35f;
        Texture2D seam = besideHaven ? Readable(havenMist.AuthoredRegionMap) : null;
        float[] seamColumn = null;
        if (seam != null)
        {
            seamColumn = new float[MistSize];
            for (int y = 0; y < MistSize; y++)
            {
                seamColumn[y] = seam.GetPixelBilinear(1f - 0.5f / seam.width, (y + 0.5f) / MistSize).r;
            }

            Object.DestroyImmediate(seam);
        }

        LandTileRecipe recipe = plan.Recipe;
        var pixels = new Color32[MistSize * MistSize];
        var salt = new Vector2(recipe.seed * 0.137f % 1000f, recipe.seed * 0.291f % 1000f);
        System.Threading.Tasks.Parallel.For(0, MistSize, y =>
        {
            for (int x = 0; x < MistSize; x++)
            {
                var offset = new Vector2((x + 0.5f) / MistSize * plan.Size, (y + 0.5f) / MistSize * plan.Size);
                Vector2 point = plan.Origin + offset;
                float patches = 0.7f + 0.6f * Mathf.PerlinNoise((point.x + salt.x) / 95f, (point.y + salt.y) / 95f);
                float amount = woodsMist * patches * (plan.InGlade(point) ? gladeMist : 1f);
                if (seamColumn != null)
                {
                    amount = Mathf.Lerp(seamColumn[y], amount, Mathf.SmoothStep(0f, 1f, offset.x / recipe.seamBlend));
                }

                if (wall != null)
                {
                    amount = Mathf.Max(amount, wall.Mist(point)); // thicker in the deep forest past the wall
                }

                byte grey = (byte)Mathf.RoundToInt(Mathf.Clamp01(amount) * 255f);
                pixels[y * MistSize + x] = new Color32(grey, grey, grey, 255);
            }
        });

        return HavenWorldGenerator.WriteMistMap(mist, pixels, MistSize);
    }

    // A readable copy of a picture (its file read again), or null.
    internal static Texture2D Readable(Texture2D map)
    {
        string path = map != null ? AssetDatabase.GetAssetPath(map) : null;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return null;
        }

        var copy = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        return copy.LoadImage(File.ReadAllBytes(path)) ? copy : null;
    }

    // ----- Helpers -----

    internal static IEnumerable<Terrain> Tiles(Scene scene) => Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include)
        .Where(terrain => terrain.gameObject.scene == scene && terrain.terrainData != null && !WorldBuilder.NotGround(terrain));

    internal static Rect Area(Terrain terrain)
    {
        Vector3 position = terrain.GetPosition(), size = terrain.terrainData.size;
        return new Rect(position.x, position.z, size.x, size.z);
    }

    internal static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder))
        {
            return;
        }

        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }
}
