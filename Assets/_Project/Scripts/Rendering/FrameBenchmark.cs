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
        if (mode == "raid-day" || mode == "raid-night")
        {
            yield return Raid(mode == "raid-night" ? "Night" : "Day");
        }
        else
        {
            yield return Haven();
        }

        Finish("done");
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
        foreach ((float hour, string weather) in runs)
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
        log.AppendLine($"-- what costs what at {name} (one off at a time):");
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
        if (pipeline != null)
        {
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
        foreach (string weather in new[] { "Clear", "Rain" })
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
            for (int i = 0; i < ProfiledFrames; i++)
            {
                yield return null;
            }

            Profiler.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.logFile = "";
            log.AppendLine($"    profiled: {Path.GetFileName(file)}");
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
