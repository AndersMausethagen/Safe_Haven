using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// A frame-time benchmark for development builds, started with `-sh-benchmark [haven|raid-day|raid-night]` on the command
/// line (never in a release build or the Editor). It starts a new game in a scratch save folder (the player's saves and
/// playtest logs are never touched) and loads the Haven through the normal loading screen (so the shader warm-up runs as
/// it would for a player). `haven` stands at four places at day and dusk, then at night in rain and in a storm; `raid-day`
/// and `raid-night` launch the Misty Woods on a seed that rolls that hour and stand at four places round the arrival, in
/// clear weather and in rain. Each place records median, 95th and 99th percentile and worst frame, CPU and GPU time where
/// the platform reports them, and the worst frame of arriving there. Writes benchmark-[mode].txt in the persistent data
/// folder and quits. AgentScripts/BuildBenchmark.cs builds it.
/// `-sh-journey &lt;a journey's .json&gt;` plays that save instead of a new game (copied into the scratch folder: the grown Haven
/// is what costs), and adds its buildings' middle and the saved spot to the places. Frames are measured with vsync and the
/// frame cap off (the headroom, not the 60 Hz the player sees), with the draw counters and GC per frame; afterwards each
/// place writes a profiler capture (benchmark-[mode]-[n].raw, ProfilerDriver.LoadProfile in the Editor) of its own frames.
/// </summary>
public sealed class FrameBenchmark : MonoBehaviour
{
    private const string Argument = "-sh-benchmark";
    private const string JourneyArgument = "-sh-journey";
    private const int Frames = 300;
    private const int ProfiledFrames = 120;
    private static readonly (ProfilerCategory category, string name, bool time)[] Counters =
    {
        (ProfilerCategory.Render, "Batches Count", false), (ProfilerCategory.Render, "SetPass Calls Count", false),
        (ProfilerCategory.Render, "Triangles Count", false), (ProfilerCategory.Render, "Shadow Casters Count", false),
        (ProfilerCategory.Render, "Visible Skinned Meshes Count", false), (ProfilerCategory.Memory, "GC Allocated In Frame", false),
        (ProfilerCategory.Internal, "Update.ScriptRunBehaviourUpdate", true), (ProfilerCategory.Internal, "PreLateUpdate.ScriptRunBehaviourLateUpdate", true),
        (ProfilerCategory.Internal, "FixedUpdate.PhysicsFixedUpdate", true), (ProfilerCategory.Internal, "GC.Collect", true),
    };
    // Unity 6.7's GPU Resident Drawer publishes these only while the Profiler runs with its category on, so they are read in the
    // profiled window. Snapshot: its last value (which renderers it draws, and why it leaves the rest to the SRP Batcher).
    // PerFrame: the mean. Time: the mean and in how many frames it ran (re-lighting every instance for a new ambient probe).
    private enum DrawerValue { Snapshot, PerFrame, Time }
    private static readonly ProfilerCategory ResidentDrawer = new ProfilerCategory("GPU Resident Drawer");
    private static readonly (ProfilerCategory category, string name, DrawerValue value)[] DrawerCounters =
    {
        (ResidentDrawer, "GRD Renderers", DrawerValue.Snapshot), (ResidentDrawer, "Excluded Renderers", DrawerValue.Snapshot),
        (ResidentDrawer, "Coverage %", DrawerValue.Snapshot), (ResidentDrawer, "Excl: Missing DOTS Instancing", DrawerValue.Snapshot),
        (ResidentDrawer, "Excl: Custom MaterialPropertyBlock", DrawerValue.Snapshot),
        (ResidentDrawer, "Excl: LOD Animate CrossFading", DrawerValue.Snapshot), (ResidentDrawer, "Visible Instances", DrawerValue.PerFrame),
        (ResidentDrawer, "GPU Occlusion Culled", DrawerValue.PerFrame), (ResidentDrawer, "Probe Dispatch", DrawerValue.Time),
        (ProfilerCategory.Render, "InterpolateProbesAndUpdateTetrahedronCache", DrawerValue.Time),
    };
    private static readonly (string name, Vector3 at)[] HavenSpots =
    {
        ("portal", new Vector3(0f, 0f, -16f)),
        ("ring", new Vector3(35f, 0f, 25f)),
        ("forest", new Vector3(120f, 0f, -90f)),
        ("far", new Vector3(260f, 0f, 180f)),
    };
    private static readonly Vector3[] RaidOffsets =
    {
        Vector3.zero, new Vector3(40f, 0f, 30f), new Vector3(-60f, 0f, 50f), new Vector3(20f, 0f, -70f),
    };

    /// <summary>A development player started with `-sh-benchmark`: Steam stays off (SteamPlatform), so two copies on one machine
    /// play co-op over the direct port, not as one Steam user twice.</summary>
    public static bool IsRunning => !Application.isEditor && Debug.isDebugBuild && Array.IndexOf(Environment.GetCommandLineArgs(), Argument) >= 0;

    private readonly StringBuilder log = new StringBuilder();
    private string mode = "haven";
    private string journey;
    private int captures;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartIfAsked()
    {
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, Argument);
        if (Application.isEditor || !Debug.isDebugBuild || at < 0)
        {
            return;
        }

        // Before anything saves: a scratch folder, so a benchmark run never writes over a real game.
        SaveGameService.Storage = new SaveStorage(Path.Combine(Application.temporaryCachePath, "Benchmark"));
        var go = new GameObject("Frame Benchmark");
        DontDestroyOnLoad(go);
        var benchmark = go.AddComponent<FrameBenchmark>();
        if (at + 1 < args.Length && !args[at + 1].StartsWith("-"))
        {
            benchmark.mode = args[at + 1].ToLowerInvariant();
        }

        int journeyAt = Array.IndexOf(args, JourneyArgument);
        if (journeyAt >= 0 && journeyAt + 1 < args.Length)
        {
            benchmark.journey = args[journeyAt + 1];
        }
    }

    private IEnumerator Start()
    {
        foreach (PlaytestLogger logger in FindObjectsByType<PlaytestLogger>(FindObjectsInactive.Include))
        {
            Destroy(logger); // a benchmark is not a playtest
        }

        log.AppendLine($"Safe Haven benchmark ({mode}) {DateTime.Now:yyyy-MM-dd HH:mm}, {SystemInfo.graphicsDeviceName}, " +
                       $"{Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceType}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, " +
                       $"MSAA {QualitySettings.antiAliasing}, journey {(journey != null ? Path.GetFileName(journey) : "new game")}; vsync and cap off while measuring");
        yield return new WaitForSecondsRealtime(2f);
        float started = Time.realtimeSinceStartup;
        string problem;
        if (journey != null)
        {
            SaveData data;
            try
            {
                data = JsonUtility.FromJson<SaveData>(File.ReadAllText(journey));
            }
            catch (Exception exception)
            {
                Finish("could not read the journey: " + exception.Message);
                yield break;
            }

            if (!SaveGameService.TryPlay(data, ContentDatabase.Current, "Benchmark", out problem))
            {
                Finish("could not play it: " + problem);
                yield break;
            }
        }
        else if (!SaveGameService.TryStartNewGame("SafeHaven", out problem))
        {
            Finish("could not start: " + problem);
            yield break;
        }

        yield return Arrive("SafeHaven");
        log.AppendLine($"loading the Haven (shader warm-up included): {Time.realtimeSinceStartup - started:0.0} s");
        if (mode == "hold")
        {
            // Stays in the game, watched for hitches (HitchWatch) and driven from outside through the Pipeline's runtime eval.
            HitchWatch.Begin();
            File.WriteAllText(Path.Combine(Application.persistentDataPath, "benchmark-hold.txt"), log + "holding\n");
            yield break;
        }
        if (mode == "raid-day" || mode == "raid-night" || mode == "raid-trees")
        {
            yield return Raid(mode == "raid-day" ? "Day" : "Night");
        }
        else if (mode == "keeper")
        {
            yield return Keeper();
        }
        else
        {
            yield return Haven();
        }

        Finish("done");
    }

    // The Keeper's view at its heights (the user, 2026-12-01: measure the strategic step's heights first): as shipped (the tilt-shift
    // on, the map's lower detail past its step), the map's heights with full detail to weigh what lowering it saves, and the
    // tilt-shift off to weigh what it costs.
    private IEnumerator Keeper()
    {
        Cheats.SetNoRequirements(true);
        KeeperView view = KeeperView.Current;
        if (view == null)
        {
            log.AppendLine("keeper: no Keeper's view in the scene");
            yield break;
        }

        Vector3 middle = Player.Current.transform.position;
        Vector3 sum = Vector3.zero;
        int count = 0;
        foreach (BuildingObject building in FindObjectsByType<BuildingObject>())
        {
            sum += building.transform.position;
            count++;
        }

        if (count > 0)
        {
            middle = sum / count;
        }

        var sky = FindAnyObjectByType<DayNightCycle>();
        if (sky != null)
        {
            sky.Hour = 10f;
        }

        SetWeather("Clear");
        view.Open();
        yield return new WaitForSecondsRealtime(2f);
        view.LookAt(OnTerrain(middle));
        yield return new WaitForSecondsRealtime(3f);
        KeeperViewSettings settings = KeeperViewSettings.Current;
        log.AppendLine($"-- the Keeper's view over the buildings' middle ({count} buildings), map step from {settings.StrategicFrom:0} m:");
        float[] heights = { 30f, 50f, 65f, 80f, 100f };
        foreach (float height in heights)
        {
            view.SetDistanceNow(height);
            yield return new WaitForSecondsRealtime(2f);
            yield return Measure($"  {height:0} m as shipped{(view.IsStrategic ? " (map)" : "")}", 0f, false);
        }

        foreach (float height in heights)
        {
            if (height < settings.StrategicFrom)
            {
                continue;
            }

            // Down below the step and back up with the lower detail kept off.
            view.SetDistanceNow(40f);
            yield return new WaitForSecondsRealtime(1f);
            KeeperLook.FullDetailAtHeight = true;
            view.SetDistanceNow(height);
            yield return new WaitForSecondsRealtime(2f);
            yield return Measure($"  {height:0} m at full detail", 0f, false);
            view.SetDistanceNow(40f);
            yield return new WaitForSecondsRealtime(1f);
            KeeperLook.FullDetailAtHeight = false;
        }

        KeeperLook.BlurOff = true;
        foreach (float height in new[] { 30f, 50f })
        {
            view.SetDistanceNow(height);
            yield return new WaitForSecondsRealtime(2f);
            yield return Measure($"  {height:0} m tilt-shift off", 0f, false);
        }

        KeeperLook.BlurOff = false;
        view.SetDistanceNow(30f);
        yield return new WaitForSecondsRealtime(2f);
        yield return Measure("  30 m again (as shipped)", 0f, false);
        view.Close(null);
    }

    private IEnumerator Haven()
    {
        var sky = FindAnyObjectByType<DayNightCycle>();
        var spots = new List<(string name, Vector3 at)>(HavenSpots);
        if (journey != null)
        {
            // The grown Haven: where its buildings stand, and where the player last was.
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (BuildingObject building in FindObjectsByType<BuildingObject>())
            {
                sum += building.transform.position;
                count++;
            }

            log.AppendLine($"buildings {count}, residents' agents {FindObjectsByType<NavMeshAgent>().Length}, behaviours {FindObjectsByType<MonoBehaviour>().Length}");
            if (count > 0)
            {
                spots.Insert(0, ("buildings", sum / count));
            }

            spots.Insert(0, ("saved spot", Player.Current.transform.position));
        }

        var runs = journey != null
            ? new (float hour, string weather)[] { (10f, null), (21.5f, null), (21.5f, "Rain") }
            : new (float hour, string weather)[] { (10f, null), (18.5f, null), (23f, "Rain"), (23f, "Storm") };
        // `trees`: only the attribution at the end (what costs what, where the trees' triangles come from).
        foreach ((float hour, string weather) in mode == "trees" ? Array.Empty<(float, string)>() : runs)
        {
            SetWeather(weather ?? "Clear");
            if (sky != null)
            {
                sky.Hour = hour;
            }

            foreach ((string name, Vector3 spot) in spots)
            {
                yield return Visit(OnTerrain(spot), $"{hour:0.#}{(weather != null ? " " + weather.ToLowerInvariant() : "")} {name}");
            }
        }

        if (journey != null)
        {
            SetWeather("Clear");
            if (sky != null)
            {
                sky.Hour = 10f;
            }

            yield return Attribute("far", OnTerrain(HavenSpots[3].at));
            yield return Attribute("saved spot", OnTerrain(spots[0].at));
        }
    }

    // What each part of the picture costs at one place: the same frames with one thing off at a time (never in play: the
    // pipeline asset and terrains are changed only in this player, and put back after each step).
    private IEnumerator Attribute(string name, Vector3 at)
    {
        Player.Current.GetComponent<PlayerPersistence>().MoveTo(new PlayerPose(at, 0f));
        yield return new WaitForSecondsRealtime(3f);
        // The clock stands still while the parts are weighed: the day moved from 10:00 to dusk over one attribution, so the
        // light (and the cost) changed under the steps. Trees still sway: their wind runs on real time.
        GamePause.Request(this);
        log.AppendLine($"-- what costs what at {name} (one off at a time, time stopped):");
        foreach (Camera each in Camera.allCameras)
        {
            UniversalAdditionalCameraData data = each.GetUniversalAdditionalCameraData();
            log.AppendLine($"  camera '{each.name}' depth {each.depth}, {(data != null ? data.renderType.ToString() : "?")}, target {(each.targetTexture != null ? $"{each.targetTexture.name} {each.targetTexture.width}x{each.targetTexture.height}" : "screen")}, " +
                           $"mask {each.cullingMask:X}, fov {each.fieldOfView:0}, aspect {each.aspect:0.00}, far {each.farClipPlane:0}, {(each == Camera.main ? "main" : "")}");
        }

        TreesInView();
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        Terrain[] terrains = Terrain.activeTerrains;
        Camera camera = Camera.main;
        UniversalAdditionalCameraData cameraData = camera != null ? camera.GetUniversalAdditionalCameraData() : null;
        var steps = new List<(string label, Action off, Action on)>
        {
            ("everything", () => { }, () => { }),
            ("terrain trees off", () => Each(terrains, t => t.drawTreesAndFoliage = false), () => Each(terrains, t => t.drawTreesAndFoliage = true)),
            ("terrain tree shadows off", () => Each(terrains, t => t.shadowCastingMode = ShadowCastingMode.Off), () => Each(terrains, t => t.shadowCastingMode = ShadowCastingMode.On)),
            ("terrain ground off", () => Each(terrains, t => t.drawHeightmap = false), () => Each(terrains, t => t.drawHeightmap = true)),
            ("terrain grass off", () => Each(terrains, t => t.detailObjectDistance *= 0.0001f), () => Each(terrains, t => t.detailObjectDistance *= 10000f)),
        };
        // Where the trees' triangles come from (2026-11-30): how far they are drawn, the LOD bias, and the cascades. Diagnosis only.
        float[] treeDistances = Array.ConvertAll(terrains, t => t != null ? t.treeDistance : 0f);
        steps.Add(("trees drawn to 60 m", () => Each(terrains, t => t.treeDistance = Mathf.Min(t.treeDistance, 60f)),
            () => { for (int i = 0; i < terrains.Length; i++) if (terrains[i] != null) terrains[i].treeDistance = treeDistances[i]; }));
        steps.Add(("trees drawn to 30 m", () => Each(terrains, t => t.treeDistance = Mathf.Min(t.treeDistance, 30f)),
            () => { for (int i = 0; i < terrains.Length; i++) if (terrains[i] != null) terrains[i].treeDistance = treeDistances[i]; }));
        float bias = QualitySettings.lodBias;
        steps.Add(($"LOD bias {bias:0.##} -> {bias * 0.5f:0.##}", () => QualitySettings.lodBias = bias * 0.5f, () => QualitySettings.lodBias = bias));
        foreach (Camera other in Camera.allCameras)
        {
            if (other != camera && other.enabled)
            {
                steps.Add(($"camera '{other.name}' off", () => other.enabled = false, () => other.enabled = true));
            }
        }

        TreeMotionVectorModeOverride[] motion = Array.ConvertAll(terrains, t => t != null ? t.treeMotionVectorModeOverride : TreeMotionVectorModeOverride.InheritFromPrototype);
        steps.Add(("tree motion vectors off", () => Each(terrains, t => t.treeMotionVectorModeOverride = TreeMotionVectorModeOverride.CameraMotionOnly),
            () => { for (int i = 0; i < terrains.Length; i++) if (terrains[i] != null) terrains[i].treeMotionVectorModeOverride = motion[i]; }));
        int maxLod = QualitySettings.maximumLODLevel;
        steps.Add(("everything at LOD1 or lighter", () => QualitySettings.maximumLODLevel = 1, () => QualitySettings.maximumLODLevel = maxLod));
        steps.Add(("everything at LOD2 or lighter", () => QualitySettings.maximumLODLevel = 2, () => QualitySettings.maximumLODLevel = maxLod));
        UniversalRendererData rendererData = pipeline != null && pipeline.rendererDataList.Length > 0 ? pipeline.rendererDataList[0] as UniversalRendererData : null;
        DepthPrimingMode priming = rendererData != null ? rendererData.depthPrimingMode : DepthPrimingMode.Disabled;
        if (rendererData != null)
        {
            int soft = Shader.PropertyToID("_SafeHavenSoftLeafEdges");
            float softNow = Shader.GetGlobalFloat(soft);
            steps.Add(("as before 2026-11-30: hard leaf cut, no depth priming",
                () => { Shader.SetGlobalFloat(soft, 0f); SetPriming(rendererData, DepthPrimingMode.Disabled); },
                () => { Shader.SetGlobalFloat(soft, softNow); SetPriming(rendererData, priming); }));
        }

        if (pipeline != null)
        {
            AddFeatureSteps(pipeline, steps);
        }

        if (pipeline != null)
        {
            int cascades = pipeline.shadowCascadeCount;
            steps.Add(($"shadow cascades {cascades} -> 1 (same distance)", () => pipeline.shadowCascadeCount = 1, () => pipeline.shadowCascadeCount = cascades));
            float shadows = pipeline.shadowDistance;
            int msaa = pipeline.msaaSampleCount;
            bool occlusion = pipeline.gpuResidentDrawerEnableOcclusionCullingInCameras;
            steps.Add(("all shadows off", () => pipeline.shadowDistance = 0f, () => pipeline.shadowDistance = shadows));
            steps.Add(($"MSAA {msaa}x -> off", () => pipeline.msaaSampleCount = 1, () => pipeline.msaaSampleCount = msaa));
            steps.Add(($"GPU occlusion culling {(occlusion ? "on -> off" : "off -> on")}", () => pipeline.gpuResidentDrawerEnableOcclusionCullingInCameras = !occlusion,
                () => pipeline.gpuResidentDrawerEnableOcclusionCullingInCameras = occlusion));
        }

        if (cameraData != null)
        {
            bool post = cameraData.renderPostProcessing;
            steps.Add(("post-processing off", () => cameraData.renderPostProcessing = false, () => cameraData.renderPostProcessing = post));
        }

        steps.Add(("everything again", () => { }, () => { }));
        foreach ((string label, Action off, Action on) in steps)
        {
            off();
            yield return new WaitForSecondsRealtime(1f);
            yield return Measure("  " + label, 0f, false);
            on();
        }

        // Pictures of the same frozen moment: the game as it was (hard leaf cut in the depth passes, no priming; twice, the noise
        // floor of DLSS/TAA) against each mix of the soft cut and priming, to judge whether depth priming changes the picture.
        string shotName = name.Replace(' ', '-');
        int softEdges = Shader.PropertyToID("_SafeHavenSoftLeafEdges");
        float softWas = Shader.GetGlobalFloat(softEdges);
        log.AppendLine($"  soft leaf edges in this player: {softWas}");
        var shots = new (string label, float soft, DepthPrimingMode mode)[]
        {
            ("original-a", 0f, DepthPrimingMode.Disabled), ("original-b", 0f, DepthPrimingMode.Disabled),
            ("soft-unprimed", 1f, DepthPrimingMode.Disabled), ("soft-primed", 1f, DepthPrimingMode.Auto), ("hard-primed", 0f, DepthPrimingMode.Auto),
        };
        foreach ((string label, float soft, DepthPrimingMode mode) in shots)
        {
            Shader.SetGlobalFloat(softEdges, soft);
            if (rendererData != null)
            {
                SetPriming(rendererData, mode);
            }

            for (int i = 0; i < 90; i++)
            {
                yield return null;
            }

            string file = Path.Combine(Application.persistentDataPath, $"benchmark-shot-{shotName}-{label}.png");
            ScreenCapture.CaptureScreenshot(file);
            for (int i = 0; i < 4; i++)
            {
                yield return null;
            }

            log.AppendLine($"  picture: {Path.GetFileName(file)}");
        }

        Shader.SetGlobalFloat(softEdges, softWas);
        if (rendererData != null)
        {
            SetPriming(rendererData, priming);
        }

        GamePause.Release(this);
    }

    private static void SetPriming(UniversalRendererData data, DepthPrimingMode mode)
    {
        data.depthPrimingMode = mode;
        data.SetDirty(); // the renderer is made again from its data
    }

    // The painted trees the main camera's frustum holds, by LOD level and distance, with the level picked as Unity picks it
    // (relative height = size / (2 distance tan(fov/2)) x LOD bias): how many triangles the main view alone asks for.
    private void TreesInView()
    {
        Camera camera = Camera.main;
        if (camera == null)
        {
            return;
        }

        Plane[] planes = GeometryUtility.CalculateFrustumPlanes(camera);
        float halfTan = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float bias = QualitySettings.lodBias;
        Vector3 eye = camera.transform.position;
        float[] bands = { 30f, 60f, 120f, float.MaxValue };
        var bandTrees = new int[bands.Length];
        var bandTris = new long[bands.Length];
        var levelTrees = new int[8];
        var levelTris = new long[8];
        var byKind = new Dictionary<string, long>();
        int inView = 0;
        float ground = Terrain.activeTerrain != null ? Terrain.activeTerrain.SampleHeight(eye) + Terrain.activeTerrain.transform.position.y : 0f;
        log.AppendLine($"  main camera {eye.y - ground:0.0} m above the ground, pitch {camera.transform.eulerAngles.x:0}, lodBias {bias:0.##}");
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            TerrainData data = terrain.terrainData;
            TreePrototype[] prototypes = data.treePrototypes;
            var groups = new LODGroup[prototypes.Length];
            var lods = new LOD[prototypes.Length][];
            var tris = new long[prototypes.Length][];
            for (int p = 0; p < prototypes.Length; p++)
            {
                groups[p] = prototypes[p].prefab != null ? prototypes[p].prefab.GetComponent<LODGroup>() : null;
                if (groups[p] == null)
                {
                    continue;
                }

                lods[p] = groups[p].GetLODs();
                tris[p] = new long[lods[p].Length];
                for (int l = 0; l < lods[p].Length; l++)
                {
                    foreach (Renderer renderer in lods[p][l].renderers)
                    {
                        Mesh mesh = renderer != null && renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                        for (int s = 0; mesh != null && s < mesh.subMeshCount; s++)
                        {
                            tris[p][l] += mesh.GetIndexCount(s) / 3;
                        }
                    }
                }
            }

            foreach (TreeInstance tree in data.treeInstances)
            {
                LODGroup group = groups[tree.prototypeIndex];
                if (group == null)
                {
                    continue;
                }

                float size = group.size * tree.heightScale;
                Vector3 at = Vector3.Scale(tree.position, data.size) + terrain.transform.position + group.localReferencePoint * tree.heightScale;
                if (!GeometryUtility.TestPlanesAABB(planes, new Bounds(at, Vector3.one * size)))
                {
                    continue;
                }

                float distance = Vector3.Distance(eye, at);
                float relative = size / (2f * Mathf.Max(0.01f, distance) * halfTan) * bias;
                LOD[] levels = lods[tree.prototypeIndex];
                int level = -1;
                for (int l = 0; l < levels.Length; l++)
                {
                    if (relative >= levels[l].screenRelativeTransitionHeight)
                    {
                        level = l;
                        break;
                    }
                }

                if (level < 0 || distance > terrain.treeDistance)
                {
                    continue;
                }

                long count = tris[tree.prototypeIndex][level];
                inView++;
                levelTrees[Mathf.Min(level, 7)]++;
                levelTris[Mathf.Min(level, 7)] += count;
                int band = 0;
                while (distance > bands[band])
                {
                    band++;
                }

                bandTrees[band]++;
                bandTris[band] += count;
                string kind = prototypes[tree.prototypeIndex].prefab.name;
                byKind[kind] = (byKind.TryGetValue(kind, out long sum) ? sum : 0) + count;
            }
        }

        var text = new StringBuilder($"  trees in the main view: {inView}; by LOD: ");
        for (int l = 0; l < 8; l++)
        {
            if (levelTrees[l] > 0)
            {
                text.Append($"L{l} {levelTrees[l]} trees {levelTris[l] / 1000}k tris; ");
            }
        }

        text.Append("by distance: ");
        string[] names = { "<30 m", "30-60 m", "60-120 m", ">120 m" };
        for (int b = 0; b < bands.Length; b++)
        {
            text.Append($"{names[b]} {bandTrees[b]} trees {bandTris[b] / 1000}k; ");
        }

        var kinds = new List<KeyValuePair<string, long>>(byKind);
        kinds.Sort((a, b) => b.Value.CompareTo(a.Value));
        text.Append("heaviest: ");
        for (int k = 0; k < Mathf.Min(6, kinds.Count); k++)
        {
            text.Append($"{kinds[k].Key} {kinds[k].Value / 1000}k; ");
        }

        log.AppendLine(text.ToString());
    }

    // Each active renderer feature off on its own (outside the iterator: the list is a span).
    private static void AddFeatureSteps(UniversalRenderPipelineAsset pipeline, List<(string, Action, Action)> steps)
    {
        foreach (ScriptableRendererData renderer in pipeline.rendererDataList)
        {
            if (renderer == null)
            {
                continue;
            }

            foreach (ScriptableRendererFeature feature in renderer.rendererFeatures)
            {
                if (feature != null && feature.isActive)
                {
                    steps.Add(($"feature '{feature.name}' ({feature.GetType().Name}) off", () => feature.SetActive(false), () => feature.SetActive(true)));
                }
            }
        }
    }

    private static void Each(Terrain[] terrains, Action<Terrain> change)
    {
        foreach (Terrain terrain in terrains)
        {
            if (terrain != null)
            {
                change(terrain);
            }
        }
    }

    private IEnumerator Raid(string hour)
    {
        RaidPortal portal = FindAnyObjectByType<RaidPortal>();
        RaidDefinition raid = null;
        if (portal != null)
        {
            foreach (RaidDefinition destination in portal.Destinations)
            {
                raid = destination != null && destination.Id == "wildlands" ? destination : raid;
            }
        }

        if (raid == null)
        {
            log.AppendLine("no Misty Woods raid at the portal");
            yield break;
        }

        int seed = 1;
        while (seed < 500 && RaidTimeOfDay.For(raid, seed)?.name != hour)
        {
            seed++;
        }

        SaveGameService.TrySaveAsNew(out _);
        float started = Time.realtimeSinceStartup;
        if (!RaidLauncher.TryLaunch(raid, Player.Current.gameObject, null, out string problem, 0, seed))
        {
            log.AppendLine("could not launch: " + problem);
            yield break;
        }

        while (!Place.InRaidScene || Player.Current == null || SceneTransition.IsBusy)
        {
            yield return null;
        }

        log.AppendLine($"loading the raid ({hour.ToLowerInvariant()}, seed {seed}): {Time.realtimeSinceStartup - started:0.0} s");
        Player.Current.Health.AddInvulnerability(this);
        RaidDirector.Current.Session.AddTime(1800f);
        Vector3 arrival = Player.Current.transform.position;
        foreach (string weather in mode == "raid-trees" ? Array.Empty<string>() : new[] { "Clear", "Rain" })
        {
            SetWeather(weather);
            for (int i = 0; i < RaidOffsets.Length; i++)
            {
                Vector3 at = NavMesh.SamplePosition(arrival + RaidOffsets[i], out NavMeshHit hit, 25f, NavMesh.AllAreas) ? hit.position : arrival;
                yield return Visit(at, $"{hour.ToLowerInvariant()} {weather.ToLowerInvariant()} spot {i + 1}");
            }
        }

        log.AppendLine($"creatures awake: {MonsterAI.Active.Count}");
        SetWeather("Clear");
        Vector3 last = NavMesh.SamplePosition(arrival + RaidOffsets[3], out NavMeshHit far, 25f, NavMesh.AllAreas) ? far.position : arrival;
        yield return Attribute("raid spot 4", last);
    }

    private IEnumerator Arrive(string scene)
    {
        while (Player.Current == null || SceneTransition.IsBusy || SceneManager.GetActiveScene().name != scene)
        {
            yield return null;
        }

        Player.Current.Health.AddInvulnerability(this);
    }

    private IEnumerator Visit(Vector3 at, string label)
    {
        Player.Current.GetComponent<PlayerPersistence>().MoveTo(new PlayerPose(at, 0f));
        float worstArriving = 0f;
        float arrived = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - arrived < 3f)
        {
            yield return null;
            worstArriving = Mathf.Max(worstArriving, Time.unscaledDeltaTime * 1000f);
        }

        yield return Measure(label, worstArriving);
    }

    private static Vector3 OnTerrain(Vector3 at)
    {
        Terrain terrain = Terrain.activeTerrain;
        at.y = terrain != null ? terrain.SampleHeight(at) + terrain.transform.position.y : 0f;
        return at;
    }

    // The weathers the scene's climate knows are loaded with it; picked by asset name.
    private void SetWeather(string name)
    {
        WeatherSystem weather = WeatherSystem.Active;
        if (weather == null)
        {
            return;
        }

        foreach (WeatherDefinition definition in Resources.FindObjectsOfTypeAll<WeatherDefinition>())
        {
            if (definition.name == name)
            {
                weather.SetWeather(definition, 0f);
                return;
            }
        }

        log.AppendLine($"(no {name} weather loaded)");
    }

    private IEnumerator Measure(string label, float worstArriving, bool profile = true)
    {
        // Uncapped while measuring: with vsync every frame reads 16.7 ms and the headroom can't be seen.
        int vsyncWas = QualitySettings.vSyncCount, capWas = Application.targetFrameRate;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        var recorders = new List<ProfilerRecorder>(Counters.Length);
        foreach ((ProfilerCategory category, string name, bool _) in Counters)
        {
            recorders.Add(ProfilerRecorder.StartNew(category, name, 1));
        }

        var sums = new double[Counters.Length];
        var times = new List<float>(Frames);
        double cpu = 0, render = 0, gpu = 0;
        int timed = 0, hitches = 0;
        var timings = new FrameTiming[1];
        yield return null;
        for (int i = 0; i < Frames; i++)
        {
            yield return null;
            float ms = Time.unscaledDeltaTime * 1000f;
            times.Add(ms);
            hitches += ms >= 50f ? 1 : 0;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0)
            {
                cpu += timings[0].cpuMainThreadFrameTime;
                render += timings[0].cpuRenderThreadFrameTime;
                gpu += timings[0].gpuFrameTime;
                timed++;
            }

            for (int c = 0; c < recorders.Count; c++)
            {
                sums[c] += recorders[c].Valid ? recorders[c].LastValue : 0;
            }
        }

        times.Sort();
        string split = timed > 0 ? $", CPU main {cpu / timed:0.0} ms, render thread {render / timed:0.0} ms, GPU {gpu / timed:0.0} ms" : "";
        log.AppendLine($"{label}: median {times[Frames / 2]:0.0} ms, p95 {times[Frames * 95 / 100]:0.0}, p99 {times[Frames * 99 / 100]:0.0}, " +
                       $"worst {times[Frames - 1]:0.0}, hitches {hitches}{split}; worst arriving {worstArriving:0.0} ms");
        var counters = new StringBuilder("    ");
        for (int c = 0; c < recorders.Count; c++)
        {
            double mean = sums[c] / Frames;
            string shown = Counters[c].time ? $"{mean / 1e6:0.00} ms" : mean >= 10000 ? $"{mean / 1000:0}k" : $"{mean:0}";
            counters.Append(recorders[c].Valid ? $"{Counters[c].name} {shown}; " : $"{Counters[c].name} n/a; ");
            recorders[c].Dispose();
        }

        log.AppendLine(counters.ToString());

        // The place's own frames for the Editor's profiler, apart from the timed ones (profiling slows them).
        if (profile && Debug.isDebugBuild)
        {
            string file = Path.Combine(Application.persistentDataPath, $"benchmark-{mode}-{++captures}.raw");
            Profiler.logFile = file;
            Profiler.enableBinaryLog = true;
            Profiler.enabled = true;
            Profiler.SetCategoryEnabled(ResidentDrawer, true);
            var drawer = new List<ProfilerRecorder>(DrawerCounters.Length);
            foreach ((ProfilerCategory category, string name, DrawerValue _) in DrawerCounters)
            {
                drawer.Add(ProfilerRecorder.StartNew(category, name, 1));
            }

            var drawerSums = new double[DrawerCounters.Length];
            var drawerFrames = new int[DrawerCounters.Length];
            for (int i = 0; i < ProfiledFrames; i++)
            {
                yield return null;
                for (int c = 0; c < drawer.Count; c++)
                {
                    double value = drawer[c].Valid ? drawer[c].LastValueAsDouble : 0;
                    drawerSums[c] += value;
                    drawerFrames[c] += value > 0 ? 1 : 0;
                }
            }

            Profiler.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.logFile = "";
            log.AppendLine($"    profiled: {Path.GetFileName(file)}");
            var drawn = new StringBuilder("    GPU Resident Drawer: ");
            for (int c = 0; c < drawer.Count; c++)
            {
                (_, string name, DrawerValue value) = DrawerCounters[c];
                string shown = !drawer[c].Valid ? "n/a"
                    : value == DrawerValue.Snapshot ? $"{drawer[c].LastValueAsDouble:0.#}"
                    : value == DrawerValue.PerFrame ? $"{drawerSums[c] / ProfiledFrames:0}"
                    : $"{drawerSums[c] / ProfiledFrames / 1e6:0.000} ms, in {drawerFrames[c]}/{ProfiledFrames} frames";
                drawn.Append($"{name} {shown}; ");
                drawer[c].Dispose();
            }

            log.AppendLine(drawn.ToString());
        }

        QualitySettings.vSyncCount = vsyncWas;
        Application.targetFrameRate = capWas;
    }

    private void Finish(string how)
    {
        log.AppendLine(how);
        string path = Path.Combine(Application.persistentDataPath, $"benchmark-{mode}.txt");
        File.WriteAllText(path, log.ToString());
        Debug.Log("[FrameBenchmark]\n" + log);
        Application.Quit();
    }
}
