using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;
using Debug = UnityEngine.Debug;

/// <summary>
/// Safe Haven › World › Generate Haven World: turns a HavenWorldRecipe (through a HavenWorldPlan) into the Haven's world, as a baseline
/// a designer refines by hand. What the World Builder already does, it does: rivers and streams, paths, the cliffs between the terraces,
/// outcrops, ravines and maple groves are ordinary World Builder features (each copied from the scene's own tuned feature of its kind, so
/// the Haven's palettes, layers and materials carry over) and the World Builder shapes, paints and fills them. Around them it lays what
/// the World Builder has no feature for: the land's shape (the terraces, mountain, lake valley, bog, rim), the ground's paint (the Haven's
/// and the Dark Forest's paint rules, blended by distance; the bog's), the lake, meres, ponds and the bog's water, the woods as terrain
/// trees (the raids' forest and its habitats, cheap at this size and fellable), grass by ground, points of interest, creature and game
/// spawn zones, resource points and the map of where mist lies.
///
/// Three steps, each runnable alone from the command line: <see cref="Prepare"/> (everything up to the features), <see cref="Build"/>
/// (the World Builder builds them all) and <see cref="Finish"/> (what stands on the finished ground, moss, displacement, navmesh).
/// It keeps the gameplay: the portal, buildings, residents, quest and story objects (05 Gameplay, 06 Story &amp; Events) and the
/// starting overgrowth. It never saves the scene.
/// </summary>
public static class HavenWorldGenerator
{
    public const string RecipePath = "Assets/_Project/Data/World/Safe Haven/Haven World Recipe.asset";
    public const string ContentName = "Haven World";

    // The Haven's generator reads and writes the Haven's own palettes, rules, recipe and maps by their paths: never in a prototype.
    private const string PrototypeRefusal = "Haven world: not generated, a Haven prototype is open (the generator works on the Haven's own " +
                                            "palettes, rules and maps). Land tiles: Safe Haven › World › Haven Prototype › Make Land Tile.";
    private const string WorldRootName = "World";
    private static readonly string[] Regenerated = { "Tarn", "Hand-placed Trees" };
    private const float WardKeepAway = 120f;

    [MenuItem("Safe Haven/World/Generate Haven World")]
    private static void Menu()
    {
        var recipe = AssetDatabase.LoadAssetAtPath<HavenWorldRecipe>(RecipePath);
        if (recipe == null)
        {
            EditorUtility.DisplayDialog("Generate Haven World", $"No recipe at {RecipePath}.", "OK");
            return;
        }

        // A generation can't be taken back step by step (it remakes the terrain): the scene is saved first, so File > Revert can.
        UnityEngine.SceneManagement.Scene active = EditorSceneManager.GetActiveScene();
        if (active.isDirty)
        {
            if (!EditorUtility.DisplayDialog("Generate Haven World",
                    "The scene has unsaved changes. A generation can't be undone, so the scene is saved first: File > Revert then takes the " +
                    "generation back.", "Save and continue", "Cancel") || !EditorSceneManager.SaveScene(active))
            {
                return;
            }
        }

        // Features the generator didn't make (drawn by hand, or made by a generation before they were marked) stay unless asked.
        int unmarked = LiveFeatures().Count(feature => feature.GetComponent<RecipeMade>() == null);
        bool keepHand = true;
        string replaces = "This replaces the Haven's terrain, its generated World Builder features, woods, water, points of interest and spawns " +
                          "with a newly generated world. The portal, buildings, residents, quest and story objects stay.";
        if (unmarked > 0)
        {
            int choice = EditorUtility.DisplayDialogComplex("Generate Haven World",
                replaces + "\n\n" + unmarked + " World Builder feature(s) here weren't made by the generator (drawn by hand, or made before " +
                "generated features were marked). Keep them?", "Keep them", "Cancel", "Replace them too");
            if (choice == 1)
            {
                return;
            }

            keepHand = choice == 0;
        }
        else if (!EditorUtility.DisplayDialog("Generate Haven World", replaces + " Continue?", "Generate", "Cancel"))
        {
            return;
        }

        Debug.Log(Generate(recipe, keepHand));
    }

    public static string Generate(HavenWorldRecipe recipe, bool keepHandFeatures = true)
    {
        // What quests know by name in the Haven: a generation that loses one says so (QuestTargetGuard).
        UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        Dictionary<UnityEngine.Object, string> questTargets = QuestTargetGuard.Snapshot(scene);
        string done = Prepare(recipe, keepHandFeatures) + "\n" + Build() + "\n" + Finish(recipe);
        List<string> lost = QuestTargetGuard.Report(questTargets, scene, "The Haven World Generator");
        return lost.Count > 0 ? done + "\nREMOVED QUEST TARGETS: " + string.Join(", ", lost) : done;
    }

    // ----- Step 1 -----

    public static string Prepare(HavenWorldRecipe recipe, bool keepHandFeatures = true)
    {
        if (HavenPrototypeScene.InPrototype() || HavenPrototypeScene.HavenOpenBesideAPrototype())
        {
            return PrototypeRefusal;
        }

        var clock = Stopwatch.StartNew();
        var report = new System.Text.StringBuilder("Haven world: ");
        Terrain terrain = HavenLandTile.HavenTile(EditorSceneManager.GetActiveScene());
        WorldTerrain world = terrain != null ? terrain.GetComponent<WorldTerrain>() : null;
        if (terrain == null || world == null)
        {
            return "Haven world: no World Builder terrain in the scene.";
        }

        HavenWorldPlan plan = HavenWorldPlan.Make(recipe);
        report.Append($"plan {clock.ElapsedMilliseconds} ms ({plan.Paths.Count} paths, {plan.Rivers.Count} rivers and streams with {plan.Falls.Count} falls, {plan.Meres.Count} meres, " +
                      $"{plan.Ponds.Count} ponds, {plan.Islands.Count} islands, {plan.Outcrops.Count} outcrops, {plan.Cliffs.Count} cliff lines ({plan.DressedCliffMetres:0} m), " +
                      $"{plan.Scrambles.Count} scrambles, {plan.Ravines.Count} ravines, {plan.Groves.Count} groves, {plan.Pois.Count} places, " +
                      $"{plan.Glades.Count} glades, {plan.Zones.Count} spawn zones, {plan.Nodes.Count} resource points); ");

        SetBuildAutomatically(world, false);
        WorldLook.EnsureAll();
        var templates = new Templates(LiveFeatures());
        Material still = StillWater();
        Material bog = StillWater(true);
        var made = new GameObject("World (generated)").transform;
        MakeFeatures(plan, templates, made);
        foreach (WorldFeature feature in made.GetComponentsInChildren<WorldFeature>(true))
        {
            if (feature.GetComponent<RecipeMade>() == null)
            {
                feature.gameObject.AddComponent<RecipeMade>(); // the next generation replaces it; a hand-drawn one stays
            }
        }

        ClearOld(made, keepHandFeatures);
        report.Append($"features made, old cleared {clock.ElapsedMilliseconds} ms; ");

        Resize(terrain, world, recipe);
        float[,] heights = Heights(plan, terrain);
        report.Append($"terrain {clock.ElapsedMilliseconds} ms; ");
        Paint(plan, terrain, heights);
        report.Append($"paint {clock.ElapsedMilliseconds} ms; ");
        Transform content = ContentRoot();
        MakeWater(plan, terrain, still, content, bog);
        int trees = Woods(plan, terrain);
        report.Append($"woods {trees} trees {clock.ElapsedMilliseconds} ms; ");
        int grass = GrassSetup.FillByGround(terrain, GrassSetup.EnsureAssets(), GrassSetup.DefaultFill(terrain.terrainData), recipe.seed);
        report.Append($"grass {grass} cells {clock.ElapsedMilliseconds} ms; ");

        Transform root = WorldRoot();
        foreach (Transform feature in made.Cast<Transform>().ToList())
        {
            feature.SetParent(root, true);
        }

        Object.DestroyImmediate(made.gameObject);
        templates.Dispose();
        SetBuildAutomatically(world, true);
        EditorUtility.SetDirty(terrain.terrainData);
        EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
        return report.Append($"done in {clock.ElapsedMilliseconds} ms.").ToString();
    }

    private static List<WorldFeature> LiveFeatures() =>
        Object.FindObjectsByType<WorldFeature>(FindObjectsInactive.Include).Where(feature => feature.gameObject.scene.IsValid()).ToList();

    private static void SetBuildAutomatically(WorldTerrain world, bool on)
    {
        var data = new SerializedObject(world);
        data.FindProperty("buildAutomatically").boolValue = on;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    // The still water's look as the scene has it now (kept through a regeneration): the ponds' and lakes', and the bog's own (it may carry
    // duckweed and rising gas the clear ponds don't); the bog falls back to the ponds'.
    private static Material StillWater(bool bog = false)
    {
        Material any = null;
        foreach (WaterSurface water in Object.FindObjectsByType<WaterSurface>(FindObjectsInactive.Include))
        {
            if (water.IsStill && water.TryGetComponent(out MeshRenderer renderer) && renderer.sharedMaterial != null)
            {
                if ((water.name == "Bog") == bog)
                {
                    return renderer.sharedMaterial;
                }

                any = any != null ? any : renderer.sharedMaterial;
            }
        }

        return any != null ? any : AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Generated/Water/Water Still.mat");
    }

    // The world's features, its water and woods are regenerated; the gameplay stays (05 Gameplay, 06 Story & Events, the overgrowth).
    private static void ClearOld(Transform keep, bool keepHandFeatures)
    {
        foreach (WorldFeature feature in LiveFeatures())
        {
            if (feature != null && !feature.transform.IsChildOf(keep) && (!keepHandFeatures || feature.GetComponent<RecipeMade>() != null))
            {
                Object.DestroyImmediate(feature.gameObject);
            }
        }

        GameObject worldFolder = SceneFolders.Find(EditorSceneManager.GetActiveScene(), "04 World");
        if (worldFolder != null)
        {
            foreach (string name in Regenerated)
            {
                Transform old = worldFolder.transform.Find(name);
                if (old != null)
                {
                    Object.DestroyImmediate(old.gameObject);
                }
            }
        }

        GameObject content = SceneFolders.Find(EditorSceneManager.GetActiveScene(), ContentName);
        if (content != null)
        {
            Object.DestroyImmediate(content);
        }
    }

    // ----- Terrain -----

    // Centred on the portal, at the recipe's size and resolutions. The stash's cells no longer line up, so it starts over (Prepare).
    private static void Resize(Terrain terrain, WorldTerrain world, HavenWorldRecipe recipe)
    {
        TerrainData data = terrain.terrainData;
        data.heightmapResolution = recipe.heightResolution;
        data.size = new Vector3(recipe.size, recipe.depthAndHeight.y, recipe.size);
        data.alphamapResolution = recipe.paintResolution;
        data.SetDetailResolution(recipe.grassResolution, 32);
        data.SetTreeInstances(new TreeInstance[0], false);
        float half = recipe.size * 0.5f;
        terrain.transform.position = new Vector3(-half, -recipe.depthAndHeight.x, -half);
        // A fresh start every run: kept cells (and paint the World Builder would take for hand painting, so features never paint over it)
        // belong to the ground that is about to be replaced. Changing every resolution is what clears them.
        if (world.Stash != null)
        {
            world.Stash.Trees.Clear();
            world.Stash.Prepare(1, 1, data.alphamapLayers, 1);
            world.Stash.Prepare(data.heightmapResolution, data.alphamapResolution, data.alphamapLayers, data.detailResolution);
            EditorUtility.SetDirty(world.Stash);
        }

        world.BuiltFeatures.Clear();
    }

    // The plan's ground, row by row on every core, as the terrain takes it (0-1 of its height). Returns metres above the portal's ground.
    private static float[,] Heights(HavenWorldPlan plan, Terrain terrain)
    {
        TerrainData data = terrain.terrainData;
        int resolution = data.heightmapResolution;
        Vector3 origin = terrain.transform.position;
        float depth = -origin.y, height = data.size.y, size = data.size.x;
        var metres = new float[resolution, resolution];
        var scaled = new float[resolution, resolution];
        Parallel.For(0, resolution, row =>
        {
            for (int column = 0; column < resolution; column++)
            {
                var point = new Vector2(origin.x + column / (resolution - 1f) * size, origin.z + row / (resolution - 1f) * size);
                float h = plan.Height(point);
                metres[row, column] = h;
                scaled[row, column] = Mathf.Clamp01((h + depth) / height);
            }
        });
        data.SetHeights(0, 0, scaled);
        terrain.Flush();
        return metres;
    }

    // The Haven's meadow rules in the middle and the Dark Forest's in the woods, blended by distance; scree on the mountain, banks at the water.
    private static void Paint(HavenWorldPlan plan, Terrain terrain, float[,] heights)
    {
        TerrainData data = terrain.terrainData;
        TerrainPaintRules haven = WorldLook.ForestLake.Rules("Haven Meadow");
        TerrainPaintRules woods = WorldLook.MossyForest.Rules("Dark Forest");
        TerrainLayer[] layers = data.terrainLayers;
        int Index(string name) => System.Array.FindIndex(layers, layer => layer != null && layer.name == name);
        // By name: the Haven's terrain carries its own copies of the looks' grounds.
        int[] havenIndex = haven.Rules.Select(rule => rule.layer != null ? Index(rule.layer.name) : -1).ToArray();
        int[] woodsIndex = woods.Rules.Select(rule => rule.layer != null ? Index(rule.layer.name) : -1).ToArray();
        int meadow = Index("Haven Meadow"), litter = Index("Cedar Litter"), scree = Index("Gravel"), mud = Index("Muddy Bank"), bank = Index("Haven Bank");
        int moss = Index("Cedar Moss"), cliffRock = Index("Cliff Rock");
        int[] havenMoss = { Index("Haven Lush Moss"), Index("Haven Old Moss") };
        int soil = Index("Cedar Soil");
        HavenWorldRecipe recipe = plan.Recipe;
        int riverBed = WorldLook.ForestLake.RiverBed != null ? Index(WorldLook.ForestLake.RiverBed.name) : -1;
        int count = layers.Length, resolution = data.alphamapResolution, heightsCount = heights.GetLength(0);
        Vector3 origin = terrain.transform.position;
        float size = data.size.x, cell = size / (heightsCount - 1);
        var maps = new float[resolution, resolution, count];

        float HeightAt(float u, float v)
        {
            float x = Mathf.Clamp(u * (heightsCount - 1), 0f, heightsCount - 1.001f), y = Mathf.Clamp(v * (heightsCount - 1), 0f, heightsCount - 1.001f);
            int x0 = (int)x, y0 = (int)y;
            float tx = x - x0, ty = y - y0;
            return Mathf.Lerp(Mathf.Lerp(heights[y0, x0], heights[y0, x0 + 1], tx), Mathf.Lerp(heights[y0 + 1, x0], heights[y0 + 1, x0 + 1], tx), ty);
        }

        Parallel.For(0, resolution, y =>
        {
            var a = new float[count];
            var b = new float[count];
            float du = WorldPaint.HollowRadius / size;
            for (int x = 0; x < resolution; x++)
            {
                float u = (x + 0.5f) / resolution, v = (y + 0.5f) / resolution;
                var point = new Vector2(origin.x + u * size, origin.z + v * size);
                float h = HeightAt(u, v);
                float dx = HeightAt(u + cell / size, v) - HeightAt(u - cell / size, v);
                float dz = HeightAt(u, v + cell / size) - HeightAt(u, v - cell / size);
                float slope = Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz) / (2f * cell)) * Mathf.Rad2Deg;
                float around = (HeightAt(u - du, v) + HeightAt(u + du, v) + HeightAt(u, v - du) + HeightAt(u, v + du)) * 0.25f;
                float hollow = WorldPaint.Hollowness(h, around, WorldPaint.HollowRadius);
                System.Array.Clear(a, 0, count);
                System.Array.Clear(b, 0, count);
                if (meadow >= 0) a[meadow] = 1f;
                if (litter >= 0) b[litter] = 1f;
                Apply(haven, havenIndex, a, slope, h, hollow, point);
                Apply(woods, woodsIndex, b, slope, h, hollow, point);
                // The Dark Forest leaves steep ground to its tan litter, which from above reads as a path: moss the woods' banks instead.
                if (moss >= 0 && slope > 22f)
                {
                    Blend(b, moss, Mathf.SmoothStep(0f, 0.85f, Mathf.InverseLerp(22f, 34f, slope)));
                }
                // Glades open onto the Haven's lighter meadow ground: from above they read as bright rooms in the dark woods.
                float share = plan.WoodsWeight(point) * (1f - 0.8f * plan.GladeOpen(point));
                float mountain = plan.MountainWeight(point) * 0.55f;
                float lakeEdge = plan.Lake.Edge(point);
                float pondEdge = float.MaxValue;
                foreach (RaidLayoutPond pond in plan.Ponds)
                {
                    pondEdge = Mathf.Min(pondEdge, pond.Edge(point));
                }

                float total = 0f;
                for (int l = 0; l < count; l++)
                {
                    float w = Mathf.Lerp(a[l], b[l], share) * (1f - mountain);
                    if (l == scree) w += mountain;
                    a[l] = w;
                }

                // Mud at the water's edge and under it, but not on an island's dry ground: that grows over like the shore.
                bool island = plan.OnIsland(point);
                if (!island)
                {
                    Blend(a, mud, 1f - Mathf.Clamp01((lakeEdge + 1f) / 8f));
                    foreach (RaidLayoutPond mere in plan.Meres)
                    {
                        Blend(a, mud, 1f - Mathf.Clamp01((mere.Edge(point) + 1f) / 5f));
                    }
                }

                Blend(a, bank, 1f - Mathf.Clamp01((pondEdge + 0.5f) / 3f));

                // A river's gravel fans out into the water it runs into.
                Blend(a, riverBed, plan.MouthFan(point) * 0.9f);

                // The bog: moss on its hummocks, mud in and beside its pools.
                float bog = plan.BogWeight(point);
                if (bog > 0f)
                {
                    Blend(a, moss, bog * 0.85f);
                    Blend(a, mud, bog * (1f - Mathf.Clamp01((h - plan.BogLevel + 0.05f) / 0.3f)));
                }

                // A cliff's face is rock whatever grows above and below it; a scramble is loose stone, so it reads as the way up.
                Blend(a, cliffRock, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(40f, 52f, slope)));
                float ramp = plan.RampAt(point);
                if (ramp > 0.4f && slope > 9f && slope < 40f && !HavenWorldPlan.Near(plan.Paths, point, 5f))
                {
                    Blend(a, scree, 0.55f * Mathf.InverseLerp(0.4f, 0.8f, ramp) * Mathf.InverseLerp(9f, 14f, slope));
                }

                TurnMossToEarth(a, point, recipe.portalEarth, recipe.portalEarthPatch, havenMoss, soil, litter);
                for (int l = 0; l < count; l++) total += a[l];
                for (int l = 0; l < count; l++) maps[y, x, l] = total > 0f ? a[l] / total : 0f;
            }
        });
        data.SetAlphamaps(0, 0, maps);
    }

    /// <summary>
    /// The ground round the portal is brown earth, not green moss (the user, 2026-11-15: "return it to its natural brown"). The Haven's
    /// moss there turns to forest soil in slow patches with fallen leaves between, fully out to <paramref name="radii"/>.x and fading
    /// back in by .y. The meadow grass stays, so it reads as trodden forest floor: a flat brown disc reads as a path from above. Soil and
    /// leaves are layers the woods already paint, so the one-pass terrain shader binds nothing more (a layer it hasn't bound draws dark).
    /// The grass takes its colour from the ground, so it browns with it. <paramref name="point"/> is in metres from the portal.
    /// </summary>
    public static void TurnMossToEarth(float[] weights, Vector2 point, Vector2 radii, float patch, IReadOnlyList<int> moss, int soil, int leaves)
    {
        if (radii.y <= 0f || soil < 0 || leaves < 0)
        {
            return;
        }

        float t = Mathf.Clamp01((point.magnitude - radii.x) / Mathf.Max(radii.y - radii.x, 0.01f));
        float near = 1f - t * t * (3f - 2f * t);
        if (near <= 0f)
        {
            return;
        }

        float taken = 0f;
        foreach (int layer in moss)
        {
            if (layer < 0)
            {
                continue;
            }

            float part = weights[layer] * near;
            weights[layer] -= part;
            taken += part;
        }

        float toSoil = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.65f, WorldNoise2D.Fbm(point.x / patch, point.y / patch, 731)));
        weights[soil] += taken * toSoil;
        weights[leaves] += taken * (1f - toSoil);
    }

    private static void Apply(TerrainPaintRules rules, int[] index, float[] weights, float slope, float height, float hollow, Vector2 point)
    {
        for (int r = 0; r < index.Length; r++)
        {
            if (index[r] < 0)
            {
                continue;
            }

            TerrainPaintRules.Rule rule = rules.Rules[r];
            float noise = WorldNoise2D.Fbm(point.x / rule.patchSize, point.y / rule.patchSize, rules.Seed + r * 17);
            float w = WorldPaint.RuleWeight(rule, slope, height, hollow, noise);
            if (w <= 0f)
            {
                continue;
            }

            for (int l = 0; l < weights.Length; l++)
            {
                weights[l] = weights[l] * (1f - w) + (l == index[r] ? w : 0f);
            }
        }
    }

    private static void Blend(float[] weights, int layer, float amount)
    {
        if (layer < 0 || amount <= 0f)
        {
            return;
        }

        for (int l = 0; l < weights.Length; l++)
        {
            weights[l] = weights[l] * (1f - amount) + (l == layer ? amount : 0f);
        }
    }

    // ----- Water -----

    private static void MakeWater(HavenWorldPlan plan, Terrain terrain, Material material, Transform content, Material bogMaterial = null)
    {
        var holder = new GameObject("Water").transform;
        holder.SetParent(content, false);
        // Still water fades out at its mesh's edge (see Water): meshes without vertex colours count as whole, so nothing else changes.
        if (material != null && material.HasProperty("_VertexAlpha") && material.GetFloat("_VertexAlpha") < 0.5f)
        {
            material.SetFloat("_VertexAlpha", 1f);
            EditorUtility.SetDirty(material);
        }

        Water(holder, "Lake", plan.Lake, material);
        for (int i = 0; i < plan.Meres.Count; i++)
        {
            Water(holder, plan.MereNames[i], plan.Meres[i], material);
        }

        for (int i = 0; i < plan.Ponds.Count; i++)
        {
            Water(holder, $"Pond {i + 1}", plan.Ponds[i], material);
        }

        // The bog's water is one level sheet under the whole of it: its pools and channels are where the ground dips below. It
        // follows the bog's own ragged edge (the bog is a basin, so past that edge the sheet is under the ground). Not for drinking.
        if (plan.HasBog)
        {
            var shore = new Vector2[RimPoints];
            var whole = new Vector2[RimPoints];
            var gone = new Vector2[RimPoints];
            float reach = plan.Recipe.bogRadius * 1.3f;
            for (int i = 0; i < RimPoints; i++)
            {
                // Turning the way a pond's rim does (against the clock, seen from above), so the sheet faces up.
                Vector2 outward = HavenWorldPlan.Dir(-i * 360f / RimPoints);
                float far = reach;
                for (float d = 4f; d < reach; d += 1.5f)
                {
                    if (plan.BogWeight(plan.BogCentre + outward * d) < 0.5f)
                    {
                        far = d;
                        break;
                    }
                }

                shore[i] = outward * far;
                whole[i] = outward * (far + 2f);
                gone[i] = outward * (far + 4.5f);
            }

            Water(holder, "Bog", plan.BogCentre, plan.BogLevel, shore, whole, gone, bogMaterial != null ? bogMaterial : material, false);
        }
    }

    private const int RimPoints = 64;

    // The lake, a mere or a pond: its shore from its shape, the mesh running a little past it under the banks.
    private static WaterSurface Water(Transform holder, string name, RaidLayoutPond water, Material material)
    {
        var shore = new Vector2[RimPoints];
        var whole = new Vector2[RimPoints];
        var gone = new Vector2[RimPoints];
        for (int i = 0; i < RimPoints; i++)
        {
            float angle = i * Mathf.PI * 2f / RimPoints;
            shore[i] = water.Rim(angle, 0f) - water.Position;
            whole[i] = water.Rim(angle, 0.5f) - water.Position;
            gone[i] = water.Rim(angle, 2.5f) - water.Position;
        }

        return Water(holder, name, water.Position, water.Level, shore, whole, gone, material, true);
    }

    // A sheet of still water running a little past its shore, under the banks: the terrain draws the waterline (as the raids' ponds).
    // Its last metres fade out, from `whole` to `gone` (the material's Edge Fade from Vertex Alpha): under a bank that is never
    // seen, but where a river's channel comes in below the water's level the sheet's edge would lie across it as a line.
    private static WaterSurface Water(Transform holder, string name, Vector2 position, float level, Vector2[] shore, Vector2[] whole, Vector2[] gone,
                                      Material material, bool drinkable)
    {
        int points = shore.Length;
        var go = new GameObject(name);
        go.transform.SetParent(holder, false);
        go.transform.position = new Vector3(position.x, level, position.y);
        var vertices = new Vector3[points * 2 + 1];
        var normals = new Vector3[points * 2 + 1];
        var uvs = new Vector2[points * 2 + 1];
        var colours = new Color[points * 2 + 1];
        var triangles = new int[points * 9];
        float reach = 1f;
        foreach (Vector2 point in gone)
        {
            reach = Mathf.Max(reach, point.magnitude);
        }

        normals[0] = Vector3.up;
        uvs[0] = new Vector2(0.5f, 0.5f);
        colours[0] = Color.white;
        for (int i = 0; i < points; i++)
        {
            for (int ring = 0; ring < 2; ring++)
            {
                Vector2 rim = ring == 0 ? whole[i] : gone[i];
                int index = 1 + ring * points + i;
                vertices[index] = new Vector3(rim.x, 0f, rim.y);
                normals[index] = Vector3.up;
                uvs[index] = new Vector2(0.5f + rim.x * 0.5f / reach, 0.5f + rim.y * 0.5f / reach);
                colours[index] = new Color(1f, 1f, 1f, ring == 0 ? 1f : 0f);
            }

            int here = 1 + i, next = 1 + (i + 1) % points, outer = here + points, outerNext = next + points;
            triangles[i * 9] = 0;
            triangles[i * 9 + 1] = next;
            triangles[i * 9 + 2] = here;
            triangles[i * 9 + 3] = here;
            triangles[i * 9 + 4] = next;
            triangles[i * 9 + 5] = outer;
            triangles[i * 9 + 6] = outer;
            triangles[i * 9 + 7] = next;
            triangles[i * 9 + 8] = outerNext;
        }

        var mesh = new Mesh { name = name };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colours);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var surface = go.AddComponent<WaterSurface>();
        surface.IsStill = true;
        surface.Drinkable = drinkable;
        // Where the water really ends: rivers run in to this line, not to the mesh's box.
        surface.SetShoreline(shore);
        return surface;
    }

    // ----- Woods -----

    // The raids' forest painted as terrain trees: its trees, undergrowth and mineable rocks by their habitats, thick where the woods are,
    // thin in the Haven's ring, none in the buildable middle, the water or the clearings of the places.
    private static int Woods(HavenWorldPlan plan, Terrain terrain)
    {
        HavenWorldRecipe recipe = plan.Recipe;
        if (recipe.woods == null)
        {
            return 0;
        }

        TerrainData data = terrain.terrainData;
        RaidMapDefinition scaled = recipe.woods.ScaledBy(recipe.size / recipe.woods.Size);
        const int resolution = 512;
        var path = new byte[resolution * resolution];
        var forest = new byte[resolution * resolution];
        var clearing = new byte[resolution * resolution];
        Vector3 origin = terrain.transform.position;
        var verge = new byte[resolution * resolution];
        float[] thin = Corridors(plan, resolution, new Vector2(origin.x, origin.z), path, verge);
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                var point = new Vector2(origin.x + (x + 0.5f) / resolution * recipe.size, origin.z + (y + 0.5f) / resolution * recipe.size);
                // The raids' cedars only where the woods begin; the Haven's ring has its maple groves.
                float woods = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.6f, plan.WoodsWeight(point)));
                int cell = y * resolution + x;
                // The woods thin out beside the paths, so a walk along one sees into the trees and has room to fight.
                float density = Mathf.Lerp(recipe.woodsDensity.x, recipe.woodsDensity.y, Mathf.InverseLerp(recipe.haven, plan.Half, point.magnitude)) *
                                woods * (1f - plan.MountainWeight(point) * 0.55f) * (1f - 0.92f * thin[cell]) * Mathf.Lerp(1f, recipe.bogWoods, plan.BogWeight(point));
                // Islands are wooded like the shore they were cut off from.
                bool island = plan.OnIsland(point);
                bool open = point.magnitude < recipe.buildable + 20f || (!island && (plan.Lake.Edge(point) < 4f || plan.Meres.Exists(mere => mere.Edge(point) < 3f)))
                            || plan.Pois.Exists(poi => Vector2.Distance(poi.At, point) < poi.Rule.clearing);
                forest[cell] = (byte)Mathf.RoundToInt(Mathf.Clamp01(density) * 255f);
                clearing[cell] = open ? (byte)255 : (byte)Mathf.Max(verge[cell], Mathf.RoundToInt(plan.GladeOpen(point) * 255f));
                // Seen from above a crown spreads 4-6 m: a place keeps that much more free of trees (undergrowth may stay).
                if (!open && plan.Pois.Exists(poi => Vector2.Distance(poi.At, point) < poi.Rule.clearing + recipe.crownMargin))
                {
                    clearing[cell] = (byte)Mathf.Max(clearing[cell], 115);
                }

                // No tree within a few metres of a cliff, above it or below: from above its line shows through the woods, and a crown
                // never hides the drop. (Undergrowth stays.)
                if (!open && forest[cell] > 0 && !plan.OneBench(point, 4.5f))
                {
                    clearing[cell] = (byte)Mathf.Max(clearing[cell], 115);
                }

                // A scramble is open ground between two ends of cliff: no trees on it, so the way up shows from above.
                if (!open && plan.Scrambles.Exists(scramble => (scramble - point).sqrMagnitude < (recipe.scrambleRadius + 2f) * (recipe.scrambleRadius + 2f)))
                {
                    clearing[cell] = (byte)Mathf.Max(clearing[cell], 115);
                }

                // A ravine's lip is seen before it is fallen into: bare at the lip, then no trees for rimClearing metres.
                float lip = RavineLipDistance(plan, point);
                if (lip < 2f)
                {
                    clearing[cell] = (byte)Mathf.Max(clearing[cell], 200);
                }
                else if (lip < recipe.rimClearing)
                {
                    clearing[cell] = (byte)Mathf.Max(clearing[cell], 115);
                }
            }
        }

        scaled.UseGenerated(resolution, path, forest, clearing, new RaidMapMood(), recipe.seed);
        System.Func<Vector2, bool> water = local =>
        {
            Vector2 point = local + new Vector2(origin.x, origin.z);
            return (plan.InWater(point, 1f) && !plan.OnIsland(point)) || HavenWorldPlan.Near(plan.Rivers, point, 7f);
        };
        System.Func<Vector2, float> wet = local =>
        {
            Vector2 point = local + new Vector2(origin.x, origin.z);
            float damp = Mathf.Max(1f - Mathf.Clamp01(plan.Lake.Edge(point) / 25f), plan.BogWeight(point));
            foreach (RaidLayoutPond mere in plan.Meres)
            {
                damp = Mathf.Max(damp, 1f - Mathf.Clamp01(mere.Edge(point) / 15f));
            }

            return damp;
        };
        int trees = RaidMapSurface.Scatter(data, scaled, new List<RaidMapSurface.Clearing>(), out int rocks, wet, water);
        Object.DestroyImmediate(scaled);
        terrain.Flush();
        return trees + rocks;
    }

    // How much the woods thin beside each path (1 at the tread's edge, 0 past its clearing), the tread itself marked as path (no trees,
    // no undergrowth) and a verge beside it marked as open (no trees, but undergrowth): a cedar's crown spreads 4-6 m, so trunks any
    // closer would close over the path seen from above. Stamped segment by segment, so only the cells near a path are visited.
    private static float[] Corridors(HavenWorldPlan plan, int resolution, Vector2 origin, byte[] tread, byte[] verge)
    {
        HavenWorldRecipe recipe = plan.Recipe;
        float cellSize = recipe.size / resolution;
        var thin = new float[resolution * resolution];
        for (int p = 0; p < plan.Paths.Count; p++)
        {
            List<Vector2> line = plan.Paths[p];
            HavenWorldPlan.PathKind kind = plan.PathKinds[p];
            float half = PathWidth(recipe, kind) * 0.5f;
            bool trail = kind == HavenWorldPlan.PathKind.Trail || kind == HavenWorldPlan.PathKind.Spur;
            float clearingWidth = trail ? recipe.pathClearing.y : recipe.pathClearing.x;
            float reach = half + clearingWidth + 1f;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                Vector2 a = line[i], b = line[i + 1];
                int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach - origin.x) / cellSize));
                int x1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach - origin.x) / cellSize));
                int y0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - reach - origin.y) / cellSize));
                int y1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + reach - origin.y) / cellSize));
                Vector2 along = b - a;
                float squared = Mathf.Max(0.0001f, along.sqrMagnitude);
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var point = new Vector2(origin.x + (x + 0.5f) * cellSize, origin.y + (y + 0.5f) * cellSize);
                        float t = Mathf.Clamp01(Vector2.Dot(point - a, along) / squared);
                        float edge = Vector2.Distance(a + along * t, point) - half;
                        if (edge > clearingWidth)
                        {
                            continue;
                        }

                        int cell = y * resolution + x;
                        // Ragged, so the corridor's sides are not two ruled lines of trunks.
                        float ragged = clearingWidth * (0.75f + 0.5f * Mathf.PerlinNoise(point.x / 9f + 3.1f, point.y / 9f - 7.7f));
                        thin[cell] = Mathf.Max(thin[cell], 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / ragged)));
                        if (edge < 1.2f)
                        {
                            tread[cell] = 255;
                        }

                        // Clearing strength 0.45: past the scatter's "no trees" (0.3), short of its "no undergrowth" (0.6).
                        if (edge < (trail ? 3f : 4f) * (0.8f + 0.4f * Mathf.PerlinNoise(point.x / 6f - 2.3f, point.y / 6f + 5.9f)))
                        {
                            verge[cell] = (byte)Mathf.Max(verge[cell], 115);
                        }
                    }
                }
            }
        }

        return thin;
    }

    // Metres outside a ravine's lip (negative inside it): its floor's half width and the wall run, raggedness and all.
    private const float RavineWall = 2.5f * 1.6f;

    private static float RavineLipDistance(HavenWorldPlan plan, Vector2 point)
    {
        float best = float.MaxValue;
        foreach (HavenWorldPlan.Ravine ravine in plan.Ravines)
        {
            float lip = ravine.FloorWidth * 0.5f + RavineWall;
            if (!HavenWorldPlan.NearLine(ravine.Line, point, lip + 20f))
            {
                continue;
            }

            Vector2 on = HavenWorldPlan.NearestOn(new List<List<Vector2>> { ravine.Line }, point);
            best = Mathf.Min(best, Vector2.Distance(on, point) - lip);
        }

        return best;
    }

    // ----- World Builder features -----

    // One of each kind from the scene, so new features carry the Haven's tuned palettes, layers and materials.
    private sealed class Templates : System.IDisposable
    {
        private readonly List<GameObject> copies = new List<GameObject>();
        public RiverFeature River;
        public PathFeature Path;
        public CliffFeature Cliff;
        public BiomeArea Grove;

        public Templates(List<WorldFeature> features)
        {
            River = Keep(features.OfType<RiverFeature>().FirstOrDefault());
            Path = Keep(features.OfType<PathFeature>().FirstOrDefault());
            Cliff = Keep(features.OfType<CliffFeature>().FirstOrDefault());
            Grove = Keep(features.OfType<BiomeArea>().FirstOrDefault(area => area.Layers.Count > 0 && area.Biome == null)
                         ?? features.OfType<BiomeArea>().FirstOrDefault(area => area.Layers.Count > 0));
        }

        // A hidden, inactive copy (the World Builder ignores it), so the original can be cleared away.
        private T Keep<T>(T feature) where T : WorldFeature
        {
            if (feature == null)
            {
                return null;
            }

            var go = new GameObject("Template " + typeof(T).Name, typeof(SplineContainer)) { hideFlags = HideFlags.HideAndDontSave };
            go.SetActive(false);
            var copy = go.AddComponent<T>();
            EditorUtility.CopySerialized(feature, copy);
            copies.Add(go);
            return copy;
        }

        public void Dispose()
        {
            foreach (GameObject copy in copies)
            {
                Object.DestroyImmediate(copy);
            }
        }
    }

    private static void MakeFeatures(HavenWorldPlan plan, Templates templates, Transform parent)
    {
        WorldLook haven = WorldLook.ForestLake, woods = WorldLook.MossyForest;
        TerrainLayer rock = TerrainRock.CliffRock != null ? TerrainRock.CliffRock : woods.RockGround;
        int seed = plan.Recipe.seed;
        // Makes sure the rivers' material fades by its mesh (a river fades into the lake it joins).
        WorldAssets.RiverWater();
        for (int i = 0; i < plan.Rivers.Count; i++)
        {
            // A stream is a river made narrow and shallow: the same feature, so a designer widens one into the other.
            bool stream = plan.RiverWidths[i] < plan.Recipe.riverWidth.x - 0.01f;
            RiverFeature river = Make(parent, stream ? $"Stream {i + 1}" : $"River {i + 1}", templates.River,
                feature => feature.Configure(WorldAssets.RiverWater(), haven.RiverBed, haven.RiverBank, haven.Palette("River Stones"), haven.Palette("Riverbank")));
            Line(river, plan, plan.Rivers[i], false, seed + i);
            Set(river, "width", plan.RiverWidths[i]);
            Set(river, "depth", plan.RiverDepths[i]);
            // Set for both: a new feature starts as a copy of whichever river the scene held, which may have been a stream.
            Set(river, "bankWidth", stream ? 1.6f : 3f);
            Set(river, "bankPaint", stream ? 1.2f : 2f);
            Set(river, "stonesPer10m", stream ? 1f : 2f);
            Set(river, "bankScatterPer10m", stream ? 1.5f : 3f);
            if (stream)
            {
            }

            // The water follows the plan's downhill levels (the valley Height carved for it), not a running minimum of the shaped
            // ground, which a path's cutting or a bank could drag down metres for the rest of the river.
            Spline spline = river.Spline;
            for (int k = 0; k < spline.Count; k++)
            {
                BezierKnot knot = spline[k];
                knot.Position = new Unity.Mathematics.float3(knot.Position.x, plan.RiverLevel(i, k) - RiverBelow, knot.Position.z);
                spline.SetKnot(k, knot);
            }

            SetEnum(river, "surface", (int)RiverFeature.SurfaceMode.SplineHeight);
            // Fords where paths cross: broad and shallow, so a path walks through the water rather than down a bank.
            var knots = new SerializedObject(river);
            SerializedProperty depths = knots.FindProperty("depthAtKnots.values"), widths = knots.FindProperty("widthAtKnots.values");
            depths.arraySize = widths.arraySize = plan.Rivers[i].Count;
            for (int k = 0; k < plan.Rivers[i].Count; k++)
            {
                bool ford = plan.Fords.Contains((i, k));
                depths.GetArrayElementAtIndex(k).floatValue = ford ? 0.18f : 1f;
                widths.GetArrayElementAtIndex(k).floatValue = ford ? 1.5f : 1f;
            }

            knots.ApplyModifiedPropertiesWithoutUndo();
        }

        ScatterPalette verge = woods.Palette("Path Edge");
        for (int i = 0; i < plan.Paths.Count; i++)
        {
            HavenWorldPlan.PathKind kind = plan.PathKinds[i];
            PathFeature path = Make(parent, $"{kind} {i + 1}", templates.Path, feature => feature.Configure(haven.PathGround, null));
            Line(path, plan, plan.Paths[i], false, seed + 100 + i);
            // Worn, not ruled: the tread swells and pinches, the ground shows through, the edges lip and fray, stones and twigs lie by it.
            bool trail = kind == HavenWorldPlan.PathKind.Trail || kind == HavenWorldPlan.PathKind.Loop;
            // Graded over 20-30 m: up and over the woods' ridges in a cutting, not straight up their 40-degree sides.
            path.ConfigureLook(PathWidth(plan.Recipe, kind), trail ? 0.7f : 0.5f, trail ? 0.6f : 0.4f, trail ? 0.06f : 0.09f, trail ? 0.9f : 0.7f,
                               verge != null ? (trail ? 0.8f : 1.2f) : 0f, trail ? 20f : 30f);
            Set(path, "sink", trail ? 0.08f : 0.12f);
            if (verge != null)
            {
                var data = new SerializedObject(path);
                data.FindProperty("edgeScatter").objectReferenceValue = verge;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        for (int i = 0; i < plan.Outcrops.Count; i++)
        {
            HavenWorldPlan.Outcrop outcrop = plan.Outcrops[i];
            CliffFeature cliff = Make(parent, $"Outcrop {i + 1}", templates.Cliff, feature => feature.Configure(null, woods.Palette("Rubble"), rock));
            Line(cliff, plan, outcrop.Loop, true, seed + 200 + i);
            Set(cliff, "height", outcrop.Height);
            Set(cliff, "plateau", outcrop.Radius);
            // An outcrop's own settings, whatever cliff the scene's template was copied from.
            Set(cliff, "faceDepth", 1.5f);
            Set(cliff, "raggedness", 0.5f);
            Set(cliff, "ledgeStrength", 0.5f);
            Set(cliff, "faceNoise", 0f);
            Set(cliff, "overlap", 0.3f);
            Set(cliff, "rubblePer10m", 2f);
            var crag = new SerializedObject(cliff);
            crag.FindProperty("ledges").intValue = 0;
            crag.FindProperty("sizeVariation").vector2Value = new Vector2(1.05f, 1.3f);
            CliffKit outcropKit = plan.WoodsWeight(outcrop.Centre) > 0.5f ? woods.Crags : haven.Crags;
            if (outcropKit != null)
            {
                crag.FindProperty("kit").objectReferenceValue = outcropKit;
            }

            crag.ApplyModifiedPropertiesWithoutUndo();
            SetEnum(cliff, "highSide", (int)CliffFeature.HighSide.Left);
            SetEnum(cliff, "shaping", (int)CliffFeature.Shaping.Raise);
        }

        // The cliffs between the terraces, where they are walked beside. The plan has already stepped the ground: each line lies along
        // the top of its face, and Cut only sharpens what is there (the low bench is already down), paints it and stands rock along it.
        // Bigger pieces, less overlapped than an outcrop's: a metre of cliff costs about two scene objects instead of five.
        for (int i = 0; i < plan.Cliffs.Count; i++)
        {
            HavenWorldPlan.Cliff line = plan.Cliffs[i];
            bool inWoods = plan.WoodsWeight(line.Line[line.Line.Count / 2]) > 0.5f;
            CliffFeature cliff = Make(parent, $"Cliff {i + 1}", templates.Cliff, feature => feature.Configure(null, woods.Palette("Rubble"), rock));
            Line(cliff, plan, line.Line, false, seed + 300 + i);
            // A little under the step, so the cut never digs a ditch at the foot of a bench that leans.
            Set(cliff, "height", line.Height * 0.92f);
            Set(cliff, "plateau", 4f);
            Set(cliff, "faceDepth", plan.Recipe.riserWidth * 0.75f);
            Set(cliff, "raggedness", 0.6f);
            Set(cliff, "ledgeStrength", 0.45f);
            Set(cliff, "faceNoise", 0.5f);
            // Stood upright the pieces are narrow: overlapped by a third they close into a wall, with the terrain's rock only in the gaps.
            Set(cliff, "overlap", 0.32f);
            // A third of the way up the face: the pieces stand in the cliff, not at its foot.
            Set(cliff, "inset", 0.35f);
            Set(cliff, "rubblePer10m", 1f);
            SetEnum(cliff, "highSide", (int)(line.HighOnLeft ? CliffFeature.HighSide.Left : CliffFeature.HighSide.Right));
            SetEnum(cliff, "shaping", (int)CliffFeature.Shaping.Cut);
            var data = new SerializedObject(cliff);
            data.FindProperty("ledges").intValue = 2;
            // Each piece is sized to the face by its own shape (CragWall), so one range suits both kits.
            data.FindProperty("sizeVariation").vector2Value = new Vector2(0.95f, 1.2f);
            CliffKit kit = inWoods ? woods.Crags : haven.Crags;
            if (kit != null)
            {
                data.FindProperty("kit").objectReferenceValue = kit;
            }

            data.ApplyModifiedPropertiesWithoutUndo();
        }

        for (int i = 0; i < plan.Ravines.Count; i++)
        {
            HavenWorldPlan.Ravine line = plan.Ravines[i];
            RavineFeature ravine = Make<RavineFeature>(parent, $"Ravine {i + 1}", null,
                feature => feature.Configure(null, woods.Palette("Rubble"), rock, woods.Ground("Cedar Soil"), woods.Ground("Cedar Moss")));
            Line(ravine, plan, line.Line, false, seed + 400 + i);
            Set(ravine, "depth", line.Depth);
            Set(ravine, "floorWidth", line.FloorWidth);
        }

        for (int i = 0; i < plan.Groves.Count; i++)
        {
            BiomeArea grove = Make(parent, $"Grove {i + 1}", templates.Grove, feature => feature.Configure(WorldMenus.HavenGroveLayers()));
            Line(grove, plan, plan.Groves[i], true, seed + 500 + i);
        }
    }

    /// <summary>The tread's width of a kind of path, from the recipe.</summary>
    /// <summary>Metres the water of the Haven's rivers lies under the level the plan gives their ground.</summary>
    public const float RiverBelow = 0.35f;

    public static float PathWidth(HavenWorldRecipe recipe, HavenWorldPlan.PathKind kind) => kind switch
    {
        HavenWorldPlan.PathKind.Road => recipe.roadWidth,
        HavenWorldPlan.PathKind.Ring => recipe.ringWidth,
        HavenWorldPlan.PathKind.Spur => recipe.spurWidth,
        HavenWorldPlan.PathKind.Loop => recipe.loopWidth,
        _ => recipe.trailWidth,
    };

    // A new feature, copied from the template of its kind (or configured from the look when there is none), with a clean spline.
    private static T Make<T>(Transform parent, string name, T template, System.Action<T> configure) where T : WorldFeature
    {
        var go = new GameObject(name, typeof(SplineContainer));
        go.transform.SetParent(parent, false);
        go.GetComponent<SplineContainer>().Spline.Clear();
        var feature = go.AddComponent<T>();
        if (template != null)
        {
            EditorUtility.CopySerialized(template, feature);
            ClearKnotValues(feature);
        }
        else
        {
            configure(feature);
        }

        return feature;
    }

    // Copied per-knot values belong to the template's knots: the new spline starts with none (each knot counts 1).
    private static void ClearKnotValues(WorldFeature feature)
    {
        var data = new SerializedObject(feature);
        SerializedProperty property = data.GetIterator();
        while (property.NextVisible(true))
        {
            if (property.type == nameof(KnotValues))
            {
                SerializedProperty values = property.FindPropertyRelative("values");
                if (values != null)
                {
                    values.arraySize = 0;
                }
            }
        }

        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Line(WorldFeature feature, HavenWorldPlan plan, List<Vector2> points, bool closed, int seed)
    {
        Spline spline = feature.Spline;
        spline.Clear();
        foreach (Vector2 point in points)
        {
            spline.Add(new BezierKnot(new Unity.Mathematics.float3(point.x, plan.Height(point), point.y)), TangentMode.AutoSmooth);
        }

        spline.Closed = closed;
        var data = new SerializedObject(feature);
        data.FindProperty("seed").intValue = seed;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Set(Object target, string field, float value)
    {
        var data = new SerializedObject(target);
        SerializedProperty property = data.FindProperty(field);
        if (property != null)
        {
            property.floatValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void SetEnum(Object target, string field, int value)
    {
        var data = new SerializedObject(target);
        SerializedProperty property = data.FindProperty(field);
        if (property != null)
        {
            property.enumValueIndex = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static Transform WorldRoot()
    {
        GameObject found = SceneFolders.Find(EditorSceneManager.GetActiveScene(), WorldRootName);
        if (found != null)
        {
            return found.transform;
        }

        var root = new GameObject(WorldRootName);
        SceneFolders.Place(root);
        return root.transform;
    }

    private static Transform ContentRoot()
    {
        GameObject found = SceneFolders.Find(EditorSceneManager.GetActiveScene(), ContentName);
        if (found != null)
        {
            return found.transform;
        }

        var root = new GameObject(ContentName);
        SceneFolders.Place(root);
        return root.transform;
    }

    // ----- Step 2 -----

    /// <summary>The World Builder builds every feature (shapes, paints and fills the terrain, makes their objects).</summary>
    public static string Build()
    {
        var clock = Stopwatch.StartNew();
        int built = WorldBuilder.BuildChanged(true);
        return $"World Builder built {built} feature(s) in {clock.ElapsedMilliseconds} ms: {WorldBuilder.LastReport}";
    }

    // ----- Step 3 -----

    /// <summary>What stands on the finished ground (places, spawn zones, resource points), then moss, displacement and the navmesh.</summary>
    public static string Finish(HavenWorldRecipe recipe)
    {
        if (HavenPrototypeScene.InPrototype() || HavenPrototypeScene.HavenOpenBesideAPrototype())
        {
            return PrototypeRefusal;
        }

        var clock = Stopwatch.StartNew();
        Terrain terrain = HavenLandTile.HavenTile(EditorSceneManager.GetActiveScene());
        HavenWorldPlan plan = HavenWorldPlan.Make(recipe);
        Transform content = ContentRoot();
        // The still water is laid again as well: it costs nothing, and a Finish run alone then always leaves the lake, the meres, the
        // ponds and the bog with their water (they were once found gone from a saved scene).
        Transform water = content.Find("Water");
        if (water != null)
        {
            Object.DestroyImmediate(water.gameObject);
        }

        MakeWater(plan, terrain, StillWater(), content, StillWater(true));
        foreach (string name in new[] { "Points of Interest", "Spawn Zones", "Resources", "Mountain Rocks", "Glades", "Along the Way", "Wildlife" })
        {
            Transform old = content.Find(name);
            if (old != null)
            {
                Object.DestroyImmediate(old.gameObject);
            }
        }

        Vector3 Ground(Vector2 point)
        {
            var at = new Vector3(point.x, 0f, point.y);
            at.y = terrain.SampleHeight(at) + terrain.transform.position.y;
            return at;
        }

        var places = new GameObject("Points of Interest").transform;
        places.SetParent(content, false);
        foreach (HavenWorldPlan.Poi poi in plan.Pois)
        {
            var made = (GameObject)PrefabUtility.InstantiatePrefab(poi.Rule.prefab, places);
            made.name = poi.Rule.name;
            made.transform.SetPositionAndRotation(Ground(poi.At), Quaternion.Euler(0f, poi.Turn, 0f));
            foreach (Transform part in made.transform)
            {
                Vector3 position = part.position;
                position.y = Ground(new Vector2(position.x, position.z)).y + part.localPosition.y;
                part.position = position;
            }
        }

        if (recipe.landing != null)
        {
            foreach ((Vector2 at, float bearing) in plan.Landings)
            {
                var landing = (GameObject)PrefabUtility.InstantiatePrefab(recipe.landing, places);
                landing.name = "Boat Landing";
                Vector3 shore = Ground(at);
                // The deck at the bank's height, running out over the water.
                landing.transform.SetPositionAndRotation(new Vector3(shore.x, Mathf.Max(shore.y, plan.Lake.Level) - 0.3f, shore.z), Quaternion.Euler(0f, bearing, 0f));
            }
        }

        var zones = new GameObject("Spawn Zones").transform;
        zones.SetParent(content, false);
        MakeZones(plan.Zones, zones, Ground);

        var resources = new GameObject("Resources").transform;
        resources.SetParent(content, false);
        MakeResources(plan.Nodes, resources, Ground);

        var gladeRoot = new GameObject("Glades").transform;
        gladeRoot.SetParent(content, false);
        int marked = MarkGlades(recipe, plan.Glades, gladeRoot, Ground);

        var strewn = new GameObject("Mountain Rocks").transform;
        strewn.SetParent(content, false);
        var footprints = new List<Bounds>();
        StrewRocks(recipe, terrain, plan.Rocks.Select(rock => (rock.Kind, rock.At, rock.Turn, rock.Scale)), strewn, Ground, footprints);

        int along = PlaceAlongTheWay(plan, terrain, content, Ground, footprints);
        int herds = recipe.sceneryHerds ? PlaceWildlife(plan, content, Ground) : 0;
        int cleared = ClearTreesUnder(terrain, footprints);
        // The places written by hand into the atlas keep their open ground (they stand where the plan put no place).
        cleared += HavenAuthoredClearings.Clear(terrain, WorldAtlas.For("SafeHaven"));

        // Felled trees in the woods are kept in the save (TerrainTreeMemory), on the terrain's own saveable entity.
        if (!terrain.TryGetComponent(out SaveableEntity entity))
        {
            entity = terrain.gameObject.AddComponent<SaveableEntity>();
            entity.AssignNewId();
        }

        if (!terrain.TryGetComponent(out TerrainTreeMemory _))
        {
            terrain.gameObject.AddComponent<TerrainTreeMemory>();
        }

        long placed = clock.ElapsedMilliseconds;
        if (terrain.TryGetComponent(out TerrainMoss moss))
        {
            moss.Rebuild();
        }

        string mist = BakeMist(plan, terrain);
        GroundLayerPainter.RefreshDisplacement(terrain);
        GrassSetup.BakeGroundColour(terrain);
        string navmesh = WorldBuilder.RebakeNavMesh();
        EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
        return $"Placed {plan.Pois.Count} places, {plan.Zones.Count} spawn zones, {plan.Nodes.Count} resource points, {marked} glade landmarks, {along} scenes, markers, dressing and rim stones, {herds} wildlife herds, {plan.Rocks.Count} mountain rocks ({cleared} trees cleared from under them) in {placed} ms; moss, displacement, " +
               $"ground colour and navmesh ({navmesh}: it bakes on in the background, so save once it is done) in {clock.ElapsedMilliseconds - placed} ms; {mist}.";
    }

    /// <summary>The places creatures are made at, each with its band's kinds, numbers and hours.</summary>
    internal static void MakeZones(IEnumerable<HavenWorldPlan.Zone> zones, Transform parent, System.Func<Vector2, Vector3> ground)
    {
        foreach (HavenWorldPlan.Zone zone in zones)
        {
            var go = new GameObject(zone.Band.peaceful ? $"Game ({zone.Band.name})" : $"Spawn Zone ({zone.Band.name})");
            go.transform.SetParent(parent, false);
            go.transform.position = ground(zone.At);
            var spawner = go.AddComponent<MobSpawnZone>();
            var corners = new List<Vector3>();
            for (int k = 0; k < 6; k++)
            {
                Vector2 offset = HavenWorldPlan.Dir(k * 60f) * zone.Radius;
                corners.Add(new Vector3(offset.x, ground(zone.At + offset).y - go.transform.position.y, offset.y));
            }

            spawner.SetCorners(corners);
            var data = new SerializedObject(spawner);
            SerializedProperty creatures = data.FindProperty("creatures");
            creatures.arraySize = zone.Band.creatures.Count;
            for (int k = 0; k < zone.Band.creatures.Count; k++)
            {
                SerializedProperty entry = creatures.GetArrayElementAtIndex(k);
                entry.FindPropertyRelative("prefab").objectReferenceValue = zone.Band.creatures[k].prefab;
                entry.FindPropertyRelative("weight").floatValue = zone.Band.creatures[k].weight;
                entry.FindPropertyRelative("maxPerGroup").intValue = zone.Band.creatures[k].maxPerGroup;
            }

            data.FindProperty("count").vector2IntValue = zone.Band.group;
            data.FindProperty("trigger").enumValueIndex = (int)MobSpawnTrigger.PlayerNear;
            data.FindProperty("wakeDistance").floatValue = 30f;
            data.FindProperty("respawn").boolValue = zone.Band.respawnSeconds > 0f;
            data.FindProperty("respawnSeconds").floatValue = zone.Band.respawnSeconds;
            data.ApplyModifiedPropertiesWithoutUndo();
            // Home stays safe: what hunts is refilled only at night, and never within reach of the ward as it grows. Game comes back
            // by day too, and grazes right up to the ward.
            if (!zone.Band.peaceful)
            {
                spawner.ConfigureHome(true, WardKeepAway);
            }
        }
    }

    /// <summary>The spots something to gather stands at, its kind picked by each from its band.</summary>
    internal static void MakeResources(IEnumerable<HavenWorldPlan.Node> nodes, Transform parent, System.Func<Vector2, Vector3> ground)
    {
        foreach (HavenWorldPlan.Node node in nodes)
        {
            var go = new GameObject($"Resource ({node.Band.name})");
            go.transform.SetParent(parent, false);
            go.transform.position = ground(node.At);
            var point = go.AddComponent<RandomResourceNode>();
            var data = new SerializedObject(point);
            data.FindProperty("kind").enumValueIndex = (int)node.Band.kind;
            data.FindProperty("tiers").vector2IntValue = node.Band.tiers;
            data.FindProperty("stablePick").boolValue = true;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    /// <summary>The landmarks of the glades that have one, each part on the ground where it stands; how many.</summary>
    internal static int MarkGlades(HavenWorldRecipe recipe, IEnumerable<HavenWorldPlan.Glade> glades, Transform parent, System.Func<Vector2, Vector3> ground)
    {
        int marked = 0;
        foreach (HavenWorldPlan.Glade glade in glades)
        {
            GameObject mark = glade.Landmark && glade.LandmarkKind < recipe.gladeLandmarks.Count ? recipe.gladeLandmarks[glade.LandmarkKind] : null;
            if (mark == null)
            {
                continue;
            }

            var made = (GameObject)PrefabUtility.InstantiatePrefab(mark, parent);
            made.name = $"{glade.Kind} Glade Landmark";
            Vector2 at = glade.Centre + HavenWorldPlan.Dir(glade.Radius * 37f) * glade.Radius * 0.15f;
            made.transform.SetPositionAndRotation(ground(at), Quaternion.Euler(0f, glade.Radius * 53f % 360f, 0f));
            foreach (Transform part in made.transform)
            {
                Vector3 position = part.position;
                position.y = ground(new Vector2(position.x, position.z)).y + part.localPosition.y;
                part.position = position;
            }

            marked++;
        }

        return marked;
    }

    /// <summary>Rocks strewn on sloping ground, sunk a little and leaning with it; where they lie is added to the footprints.</summary>
    internal static void StrewRocks(HavenWorldRecipe recipe, Terrain terrain, IEnumerable<(int kind, Vector2 at, float turn, float scale)> rocks,
                                    Transform parent, System.Func<Vector2, Vector3> ground, List<Bounds> footprints)
    {
        var facings = new Dictionary<GameObject, Vector2>();
        foreach ((int kind, Vector2 spot, float turn, float scale) in rocks)
        {
            GameObject prefab = recipe.mountainRocks[kind];
            if (prefab == null)
            {
                continue;
            }

            if (!facings.TryGetValue(prefab, out Vector2 facing))
            {
                facings[prefab] = facing = Facing(prefab);
            }

            var made = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            Vector3 at = ground(spot);
            Vector3 normal = terrain.terrainData.GetInterpolatedNormal((spot.x - terrain.transform.position.x) / recipe.size,
                                                                       (spot.y - terrain.transform.position.z) / recipe.size);
            var downhill = new Vector2(normal.x, normal.z);
            // A face turns its open side down the slope (its back into the hill); a lump just turns at random.
            float yaw = downhill.sqrMagnitude > 0.01f && facing.sqrMagnitude > 0.09f
                ? HavenWorldPlan.BearingOf(downhill) - HavenWorldPlan.BearingOf(facing) + turn
                : turn * 5f;
            Quaternion lean = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, normal), 0.5f);
            float height = Height(prefab) * scale;
            made.transform.SetPositionAndRotation(at - normal * (height * 0.2f), lean * Quaternion.Euler(0f, yaw, 0f));
            made.transform.localScale = Vector3.one * scale;
            Renderer drawn = made.GetComponentInChildren<Renderer>();
            if (drawn != null)
            {
                footprints.Add(drawn.bounds);
            }
        }
    }

    public const string MistMapPath = "Assets/_Project/Data/World/Safe Haven/Haven World Mist.png";

    /// <summary>
    /// Where mist always lies (the Misty Woods and the bog, not the Haven's meadows): the plan's MistAt as a small picture, white for
    /// mist, set on the terrain's TerrainMist. A designer can paint over it in any picture editor; the next generation rewrites it,
    /// in the picture the mist already has (<see cref="MistMapPathFor"/>), so a copy of the Haven never writes the Haven's own.
    /// </summary>
    public static string BakeMist(HavenWorldPlan plan, Terrain terrain)
    {
        if (!terrain.TryGetComponent(out TerrainMist mist))
        {
            return "no Terrain Mist on the terrain, so no mist map";
        }

        const int size = 256;
        var pixels = new Color32[size * size];
        float world = plan.Recipe.size;
        System.Threading.Tasks.Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
            {
                byte amount = (byte)Mathf.RoundToInt(plan.MistAt(new Vector2((x + 0.5f) / size * world - plan.Half, (y + 0.5f) / size * world - plan.Half)) * 255f);
                pixels[y * size + x] = new Color32(amount, amount, amount, 255);
            }
        });
        return WriteMistMap(mist, pixels, size);
    }

    /// <summary>
    /// Writes a mist map (grey amounts, a row at a time from the south-west corner, <paramref name="size"/> square) into the mist's
    /// own picture (<see cref="MistMapPathFor"/>), imports it as a linear, uncompressed map and gives it to the mist.
    /// </summary>
    public static string WriteMistMap(TerrainMist mist, Color32[] pixels, int size)
    {
        Terrain terrain = mist.GetComponent<Terrain>();
        var picture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        picture.SetPixels32(pixels);
        var data = new SerializedObject(mist);
        Object current = data.FindProperty("regionMap").objectReferenceValue;
        bool shared = current != null && Object.FindObjectsByType<TerrainMist>(FindObjectsInactive.Include).Any(other => other != mist && other.AuthoredRegionMap == current);
        string path = MistMapPathFor(current, terrain.terrainData, shared);
        if (path == null)
        {
            Object.DestroyImmediate(picture);
            return "the terrain's data is not saved as an asset, so no mist map";
        }

        System.IO.File.WriteAllBytes(path, picture.EncodeToPNG());
        Object.DestroyImmediate(picture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(path) is TextureImporter importer
            && (importer.sRGBTexture || importer.mipmapEnabled || importer.wrapMode != TextureWrapMode.Clamp || importer.textureCompression != TextureImporterCompression.Uncompressed))
        {
            importer.sRGBTexture = false;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        data.FindProperty("regionMap").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        data.ApplyModifiedPropertiesWithoutUndo();
        return "mist map baked";
    }

    /// <summary>
    /// The picture a mist map is baked into: the one the mist has already (the Haven's own is <see cref="MistMapPath"/>) unless another
    /// terrain's mist uses it too, else one beside the terrain's data; null for a terrain whose data is no asset (nothing is baked).
    /// </summary>
    public static string MistMapPathFor(Object currentMap, TerrainData terrainData, bool mapSharedWithAnother = false)
    {
        string current = currentMap != null ? AssetDatabase.GetAssetPath(currentMap) : null;
        if (!mapSharedWithAnother && !string.IsNullOrEmpty(current) && current.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase))
        {
            return current;
        }

        string dataPath = terrainData != null ? AssetDatabase.GetAssetPath(terrainData) : null;
        return string.IsNullOrEmpty(dataPath) ? null : $"{System.IO.Path.GetDirectoryName(dataPath).Replace('\\', '/')}/{terrainData.name} Mist.png";
    }

    /// <summary>One prop or small scene, each of its parts on the ground where it stands; where it lies is added to the footprints.</summary>
    internal static bool PutDown(GameObject prefab, Vector2 at, float turn, float scale, Transform parent, System.Func<Vector2, Vector3> ground,
                                 List<Bounds> footprints, float sink = 0f)
    {
        if (prefab == null)
        {
            return false;
        }

        var made = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        made.transform.SetPositionAndRotation(ground(at) - Vector3.up * sink, Quaternion.Euler(0f, turn, 0f));
        made.transform.localScale = Vector3.one * scale;
        // Each part of a scene on the ground where it stands.
        foreach (Transform part in made.transform)
        {
            Vector3 position = part.position;
            position.y = ground(new Vector2(position.x, position.z)).y + part.localPosition.y * scale - sink;
            part.position = position;
        }

        foreach (Renderer drawn in made.GetComponentsInChildren<Renderer>())
        {
            footprints.Add(drawn.bounds);
        }

        return true;
    }

    // What makes the way between places worth walking and readable from above: scenes beside the paths, a cairn where a trail
    // turns off, each glade dressed for its kind, and stones along every ravine's lip.
    private static int PlaceAlongTheWay(HavenWorldPlan plan, Terrain terrain, Transform content, System.Func<Vector2, Vector3> ground, List<Bounds> footprints)
    {
        HavenWorldRecipe recipe = plan.Recipe;
        var root = new GameObject("Along the Way").transform;
        root.SetParent(content, false);
        int placed = 0;

        void Put(GameObject prefab, Vector2 at, float turn, float scale, Transform parent, float sink = 0f) =>
            placed += PutDown(prefab, at, turn, scale, parent, ground, footprints, sink) ? 1 : 0;

        var scenes = new GameObject("Trail Scenes").transform;
        scenes.SetParent(root, false);
        foreach (HavenWorldPlan.Placed scene in plan.TrailScenes)
        {
            List<GameObject> kit = scene.Set == 1 ? recipe.meadowScenes : recipe.trailScenes;
            Put(kit[scene.Kind % kit.Count], scene.At, scene.Turn, 1f, scenes);
        }

        var markers = new GameObject("Junction Markers").transform;
        markers.SetParent(root, false);
        foreach (HavenWorldPlan.Placed marker in plan.Junctions)
        {
            Put(recipe.junctionMarker, marker.At, marker.Turn, 1f, markers);
        }

        var dressing = new GameObject("Glade Dressing").transform;
        dressing.SetParent(root, false);
        foreach ((HavenWorldPlan.Glade glade, HavenWorldPlan.Placed prop) in plan.GladeProps)
        {
            List<GameObject> kit = plan.DressingFor(glade.Kind);
            Put(kit[prop.Kind % kit.Count], prop.At, prop.Turn, prop.Scale, dressing);
        }

        var rims = new GameObject("Ravine Rims").transform;
        rims.SetParent(root, false);
        if (recipe.rimStones.Count > 0)
        {
            var random = new System.Random(plan.Seed + 977);
            foreach (HavenWorldPlan.Ravine ravine in plan.Ravines)
            {
                for (int i = 0; i + 1 < ravine.Line.Count; i++)
                {
                    Vector2 a = ravine.Line[i], b = ravine.Line[i + 1];
                    Vector2 along = (b - a).normalized;
                    int steps = Mathf.Max(1, Mathf.RoundToInt(Vector2.Distance(a, b) / recipe.rimStoneSpacing));
                    for (int k = 0; k < steps; k++)
                    {
                        Vector2 centre = Vector2.Lerp(a, b, (k + 0.5f) / steps);
                        foreach (float side in new[] { -1f, 1f })
                        {
                            Vector2 outward = Vector2.Perpendicular(along) * side;
                            if (!FindLip(ground, centre, outward, ravine.FloorWidth * 0.5f, out Vector2 lip))
                            {
                                continue;
                            }

                            // Gaps now and then, so it reads as stones that came to rest there, not a wall.
                            if (random.NextDouble() < 0.25)
                            {
                                continue;
                            }

                            GameObject stone = recipe.rimStones[random.Next(recipe.rimStones.Count)];
                            Put(stone, lip + outward * (0.6f + (float)random.NextDouble() * 0.8f), (float)random.NextDouble() * 360f,
                                0.8f + (float)random.NextDouble() * 0.5f, rims, 0.15f);
                        }
                    }
                }
            }
        }

        return placed;
    }

    // Deer and stags graze the open glades and the Haven's groves at dawn and dusk; foxes keep to the rocky glades and lairs
    // from dusk. Each herd only makes its animals while the player is near (WildlifeHerd).
    private static int PlaceWildlife(HavenWorldPlan plan, Transform content, System.Func<Vector2, Vector3> ground)
    {
        HavenWorldRecipe recipe = plan.Recipe;
        var root = new GameObject("Wildlife").transform;
        root.SetParent(content, false);
        var random = new System.Random(plan.Seed + 433);
        var dawnAndDusk = new AnimationCurve(new Keyframe(0f, 0.15f), new Keyframe(4.5f, 0.6f), new Keyframe(6.5f, 1f), new Keyframe(9.5f, 0.5f),
                                             new Keyframe(13f, 0.3f), new Keyframe(17f, 0.6f), new Keyframe(19.5f, 1f), new Keyframe(22f, 0.4f), new Keyframe(24f, 0.15f));
        var night = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(5f, 0.8f), new Keyframe(7f, 0.1f), new Keyframe(17f, 0.1f),
                                       new Keyframe(19f, 0.9f), new Keyframe(24f, 1f));
        int made = 0;

        void Herd(string name, List<Wildlife> kinds, Vector2 at, float radius, Vector2Int count, AnimationCurve hours)
        {
            if (kinds == null || kinds.Count == 0)
            {
                return;
            }

            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = ground(at);
            var herd = go.AddComponent<WildlifeHerd>();
            herd.Configure(kinds, count, radius, hours);
            if (kinds == recipe.grazers)
            {
                herd.SetHollowed(recipe.hollowedGrazer);
            }

            made++;
        }

        foreach (HavenWorldPlan.Glade glade in plan.Glades)
        {
            // Where real game grazes (a spawn zone, to be hunted), no herd that only bolts and is gone.
            if (glade.HasGame)
            {
                continue;
            }

            if (glade.Kind == HavenWorldPlan.GladeKind.Meadow || glade.Kind == HavenWorldPlan.GladeKind.Wet)
            {
                Herd($"Grazers ({glade.Kind} Glade)", recipe.grazers, glade.Centre, glade.Radius * 0.6f, new Vector2Int(2, 4), dawnAndDusk);
            }
            else if (random.NextDouble() < 0.5)
            {
                Herd($"Fox ({glade.Kind} Glade)", recipe.foxes, glade.Centre, glade.Radius * 0.6f, new Vector2Int(1, 1), night);
            }
        }

        foreach (List<Vector2> grove in plan.Groves)
        {
            Vector2 centre = Vector2.zero;
            foreach (Vector2 point in grove)
            {
                centre += point;
            }

            Herd("Grazers (Grove)", recipe.grazers, centre / Mathf.Max(1, grove.Count), 14f, new Vector2Int(1, 3), dawnAndDusk);
        }

        return made;
    }

    // Walks out from a ravine's floor to where the ground stops falling away: its lip.
    private static bool FindLip(System.Func<Vector2, Vector3> ground, Vector2 centre, Vector2 outward, float halfFloor, out Vector2 lip)
    {
        float top = ground(centre + outward * (halfFloor + 18f)).y;
        for (float d = halfFloor; d < halfFloor + 14f; d += 0.5f)
        {
            Vector2 at = centre + outward * d;
            if (ground(at).y >= top - 0.5f)
            {
                lip = at;
                return true;
            }
        }

        lip = default;
        return false;
    }

    // The woods are painted before the rocks are placed: no terrain tree grows up through one.
    internal static int ClearTreesUnder(Terrain terrain, List<Bounds> footprints)
    {
        if (footprints.Count == 0)
        {
            return 0;
        }

        TerrainData data = terrain.terrainData;
        Vector3 origin = terrain.transform.position;
        Vector3 size = data.size;
        TreeInstance[] trees = data.treeInstances;
        var kept = new List<TreeInstance>(trees.Length);
        foreach (TreeInstance tree in trees)
        {
            var at = new Vector3(origin.x + tree.position.x * size.x, 0f, origin.z + tree.position.z * size.z);
            bool under = false;
            foreach (Bounds footprint in footprints)
            {
                if (at.x > footprint.min.x - 0.5f && at.x < footprint.max.x + 0.5f && at.z > footprint.min.z - 0.5f && at.z < footprint.max.z + 0.5f)
                {
                    under = true;
                    break;
                }
            }

            if (!under)
            {
                kept.Add(tree);
            }
        }

        if (kept.Count != trees.Length)
        {
            data.SetTreeInstances(kept.ToArray(), true);
        }

        return trees.Length - kept.Count;
    }

    // Which way a model's surface mostly faces on the ground (its area-weighted normal, x and z): long for a rock face, short for a lump.
    private static Vector2 Facing(GameObject prefab)
    {
        MeshFilter filter = prefab.GetComponentsInChildren<MeshFilter>().FirstOrDefault(f => f.sharedMesh != null);
        if (filter == null || !filter.sharedMesh.isReadable)
        {
            return Vector2.zero;
        }

        Mesh mesh = filter.sharedMesh;
        Vector3[] vertices = mesh.vertices;
        int[] triangles = mesh.triangles;
        Vector3 sum = Vector3.zero;
        float area = 0f;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 cross = Vector3.Cross(vertices[triangles[i + 1]] - vertices[triangles[i]], vertices[triangles[i + 2]] - vertices[triangles[i]]);
            sum += cross;
            area += cross.magnitude;
        }

        Vector3 local = filter.transform.rotation * (sum / Mathf.Max(area, 0.0001f));
        return new Vector2(local.x, local.z);
    }

    private static float Height(GameObject prefab)
    {
        MeshFilter filter = prefab.GetComponentsInChildren<MeshFilter>().FirstOrDefault(f => f.sharedMesh != null);
        return filter != null ? filter.sharedMesh.bounds.size.y : 1f;
    }
}
