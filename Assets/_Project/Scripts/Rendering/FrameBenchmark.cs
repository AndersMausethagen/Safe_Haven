using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.IO.LowLevel.Unsafe;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// A frame-time benchmark for development builds, started with `-sh-benchmark [mode]` on the command line (never in a release
/// build or the Editor). It starts a new game in a scratch save folder (the player's saves and playtest logs are never touched)
/// and loads the Haven through the normal loading screen (so the shader warm-up runs as it would for a player). Modes:
/// `haven` stands at four places at day and dusk, then at night in rain and in a storm; `raid-day` and `raid-night` launch the
/// Misty Woods on a seed that rolls that hour and stand at four places round the arrival, in clear weather and in rain;
/// `raid-trees` (night) only weighs what costs what at the raid's fourth place; `trees` only weighs what costs what in a grown
/// Haven, so it needs `-sh-journey` (without one it measures nothing, and says so); `keeper` measures the Keeper's view at its
/// heights; `load` is the Haven load and a day raid's load with their arrivals and nothing else (for repeated DirectStorage
/// A/B runs); `dawn` runs the clock from 2:00 to 10:00 in 90 s at the portal, for hitches and shader compiles first drawn at
/// dawn; `hold` stays in the game for HitchWatch, driven from outside. An unknown mode is `haven`.
/// Each place records median, 95th and 99th percentile and worst frame, CPU main, render thread and GPU time where
/// FrameTimingManager reports them (and in how many of the frames), draw counters and GC, the ECS world's and Surface Cache
/// GI's own CPU markers, the shader programs and pipeline states made while arriving and standing there, and the worst frame of
/// arriving. The Haven load and the raid load add process uptime, the shader warm-up, what was read from disk
/// (AsyncReadManagerMetrics) and ten seconds of arrival (worst frame, hitches named by HitchWatch, when texture streaming
/// settles). The pacing is forced for the whole run, in memory only (VSync off, no frame cap, every frame drawn): the headroom,
/// not what the player sees. Writes benchmark-[tag].txt in the persistent data folder and quits; the tag is the mode, the
/// graphics API (dx11, dx12), the camera (topdown, action), -rt while Surface Cache GI runs, -ds when boot.config switches
/// DirectStorage on, and -sh-tag's word, so no run writes over another's files (nor the 6.6 runs' benchmark-[mode].txt).
/// AgentScripts/BuildBenchmark.cs builds it.
/// `-sh-journey &lt;a journey's .json&gt;` plays that save instead of a new game (copied into the scratch folder: the grown Haven
/// is what costs), and adds its buildings' middle and the saved spot to the places. `-sh-camera topdown|action` plays the run
/// in that camera without touching the player's own preference. `-sh-tag &lt;word&gt;` adds the word to every file name.
/// Afterwards each place writes a profiler capture (benchmark-[tag]-[n].raw, ProfilerDriver.LoadProfile in the Editor) of its
/// own frames, with the GPU Resident Drawer counters that are only published while the Profiler runs; `-sh-profile off` skips
/// both (repeat runs, disk space). Read elsewhere: `-sh-scgi on` and `-sh-scgi-damp off` (GraphicsOptions: Surface Cache GI,
/// only on DirectX 12 with hardware ray tracing), `-force-d3d12`, and Unity's own `-enable-file-read-metrics` (read metrics
/// from launch, so the first load's count includes the menu's; otherwise they start with the benchmark, at the menu).
/// </summary>
public sealed class FrameBenchmark : MonoBehaviour
{
    private const string Argument = "-sh-benchmark";
    private const string JourneyArgument = "-sh-journey";
    private const string CameraArgument = "-sh-camera";
    private const string TagArgument = "-sh-tag";
    private const string ProfileArgument = "-sh-profile";
    private const int Frames = 300;
    private const int ProfiledFrames = 120;
    // After a load: the first seconds standing there, and the most to wait for texture streaming to catch up.
    private const float ArrivalSeconds = 10f;
    private const float StreamingMostSeconds = 20f;
    // Surface Cache GI drops its caches after two frames unused and fills them again over many: frames before a picture or a timed step.
    private const int RayTracedSettleFrames = 150;
    // DirectX 12 makes pipeline states apart from shader programs. These are the 6.7 development player's names (the manual's
    // CreateGraphicsGraphicsPipelineImpl is not in it); any other name with CreateGraphicsPipeline or CreatePSO is looked for too.
    private static readonly string[] PipelineMarkers = { "CreateGraphicsPipelineImpl", "CreateGraphicsPipelineState", "CreateGraphicsPipelineAsync", "CreatePSO.Job" };
    // The ECS world every player has (com.unity.feature.ecs; since 6.7 NGO 3.2.1's Netcode for Entities names it "LocalWorld"). The
    // game draws nothing with Entities: its root groups, by marker "<world> Unity.Entities.<group>" (separate player-loop phases, so
    // they add up), and Entities Graphics' culling callback, which every camera and shadow view calls. Found by name, so neither the
    // world's name nor an Entities reference is needed here.
    private static readonly string[] EcsRoots =
    {
        " Unity.Entities.InitializationSystemGroup", " Unity.Entities.SimulationSystemGroup", " Unity.Entities.PresentationSystemGroup",
    };
    private static readonly (ProfilerCategory category, string name, bool time)[] Counters =
    {
        // Draw Calls Count next to Batches Count, which read 0 in every 6.6 row.
        (ProfilerCategory.Render, "Batches Count", false), (ProfilerCategory.Render, "Draw Calls Count", false), (ProfilerCategory.Render, "SetPass Calls Count", false),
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
    // The run's own words: what -sh-camera asked for (null: the player's own preference), -sh-tag's word, and -sh-profile.
    private string cameraAsked;
    private string tagAsked;
    private bool profiling = true;
    // Every output file's name: mode, API, camera, -rt, -ds and -sh-tag's word (RunTag).
    private string runTag = "haven";
    private bool rayTracedAtStart;
    private double menuUptime = -1;
    private bool readMetricsFromLaunch;
    private bool raidArrived;
    private Vector3 raidArrival;
    // Shader programs and pipeline states made after the warm-up, per marker (LateUpdate), and the frames with any of them.
    private readonly List<CompileTally> compiles = new List<CompileTally>();
    private readonly List<ProfilerRecorderSample> compileSamples = new List<ProfilerRecorderSample>(8);
    private int compileFrames;
    // Markers found by name, once in the menu (finding them makes a string of every marker the player has, about as much garbage as
    // a place's whole measurement, so never just before timed frames): the ECS world's, Surface Cache GI's and the pipeline states'.
    private readonly List<(string name, ProfilerRecorderHandle handle)> ecsMarkers = new List<(string name, ProfilerRecorderHandle handle)>();
    private readonly List<(string name, ProfilerRecorderHandle handle)> surfaceCacheMarkers = new List<(string name, ProfilerRecorderHandle handle)>();
    private readonly List<(string name, ProfilerRecorderHandle handle)> pipelineMarkers = new List<(string name, ProfilerRecorderHandle handle)>();
    private bool markersLookedAgain;

    // One marker's compiles since the Haven was reached: calls (the recorder's sample count), frames, time and the worst frame.
    private sealed class CompileTally
    {
        public string Name;
        public ProfilerRecorder Recorder;
        public long Calls;
        public int Frames;
        public double Ms;
        public double WorstMs;
    }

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
        // The menu is up: the first milestone of the first load (process start to here is the engine, the splash and the menu).
        benchmark.menuUptime = ProcessUptime();
        // Reads from here on are counted (development players); with Unity's -enable-file-read-metrics they already were from launch.
        benchmark.readMetricsFromLaunch = AsyncReadManagerMetrics.IsEnabled();
        if (!benchmark.readMetricsFromLaunch)
        {
            AsyncReadManagerMetrics.StartCollectingMetrics();
        }

        if (at + 1 < args.Length && !args[at + 1].StartsWith("-"))
        {
            benchmark.mode = args[at + 1].ToLowerInvariant();
        }

        int journeyAt = Array.IndexOf(args, JourneyArgument);
        if (journeyAt >= 0 && journeyAt + 1 < args.Length)
        {
            benchmark.journey = args[journeyAt + 1];
        }

        benchmark.tagAsked = WordAfter(args, TagArgument);
        benchmark.profiling = !string.Equals(WordAfter(args, ProfileArgument), "off", StringComparison.OrdinalIgnoreCase);
        // One camera for the whole run, set before the player spawns and kept in memory only (the player's registry preference is
        // never written): top-down first, then action, each in its own run.
        benchmark.cameraAsked = WordAfter(args, CameraArgument)?.ToLowerInvariant();
        if (benchmark.cameraAsked == "topdown" || benchmark.cameraAsked == "top-down")
        {
            CameraPreferences.UseForSession(CameraStyle.TopDown);
        }
        else if (benchmark.cameraAsked == "action")
        {
            CameraPreferences.UseForSession(CameraStyle.Action);
        }
    }

    // The word after an argument, or null when the argument is missing or another argument follows it.
    private static string WordAfter(string[] args, string argument)
    {
        int at = Array.IndexOf(args, argument);
        return at >= 0 && at + 1 < args.Length && !args[at + 1].StartsWith("-") ? args[at + 1] : null;
    }

    private IEnumerator Start()
    {
        foreach (PlaytestLogger logger in FindObjectsByType<PlaytestLogger>(FindObjectsInactive.Include))
        {
            Destroy(logger); // a benchmark is not a playtest
        }

        string pacingWas = $"vSyncCount {QualitySettings.vSyncCount}, renderFrameInterval {OnDemandRendering.renderFrameInterval}, targetFrameRate {Application.targetFrameRate}";
        ForcePacing();
        // Decided by GraphicsOptions before the first scene drew (-sh-scgi): the run's tag and its SCGI pictures follow it.
        rayTracedAtStart = GraphicsOptions.RayTracedLightOn;
        string boot = BootDirectStorageLine();
        runTag = RunTag(boot);
        HitchWatch.Begin(); // every mode: the arrival windows write its report
        log.AppendLine($"Safe Haven benchmark ({mode}) {DateTime.Now:yyyy-MM-dd HH:mm}, {SystemInfo.graphicsDeviceName}, " +
                       $"{Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceType}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, " +
                       $"MSAA {QualitySettings.antiAliasing}, journey {(journey != null ? Path.GetFileName(journey) : "new game")}; vsync and cap off for the whole run");
        string cameraNote = cameraAsked == null ? "the player's own preference"
            : cameraAsked == "topdown" || cameraAsked == "top-down" || cameraAsked == "action" ? "-sh-camera, this session only"
            : $"-sh-camera '{cameraAsked}' not understood (topdown or action): the player's own preference";
        log.AppendLine($"build: {SystemInfo.graphicsDeviceType}, version {Application.version}, build GUID {Application.buildGUID}, Unity {Application.unityVersion}; " +
                       $"ray-traced light: {GraphicsOptions.RayTracedLightReport}; boot.config {boot}, dstoragecore.dll {DirectStorageCore()}; " +
                       $"pacing forced for the whole run: vSyncCount 0, renderFrameInterval 1, targetFrameRate -1 (the player's options had {pacingWas}); " +
                       $"screen {Screen.width}x{Screen.height}; camera {CameraLabel()} ({cameraNote}); run tag {runTag}; " +
                       $"profiler captures {(profiling ? "on" : "off (-sh-profile off: no .raw files, and no GPU Resident Drawer counters, which only show in that window)")}; " +
                       $"file read metrics {(readMetricsFromLaunch ? "on from launch" : "on from the menu")}");
        // The ECS world and its systems are made before the first scene, and the native markers exist from the start.
        FindMarkers(ecsMarkers, surfaceCacheMarkers, pipelineMarkers);
        yield return new WaitForSecondsRealtime(2f);
        float started = Time.realtimeSinceStartup;
        double requestUptime = ProcessUptime();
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
        double readyUptime = ProcessUptime();
        log.AppendLine($"first load, process uptime: menu ready (the benchmark starts) {Uptime(menuUptime)}, Haven asked for {Uptime(requestUptime)} " +
                       $"(after the benchmark's 2 s wait), Haven ready {Uptime(readyUptime)}");
        log.AppendLine(ShaderWarmup.Total > 0 || ShaderWarmup.Seconds > 0f
            ? $"shader warm-up: {ShaderWarmup.Warmed}/{ShaderWarmup.Total} variants in {ShaderWarmup.Seconds:0.00} s" +
              (ShaderWarmup.GaveUp ? ", gave up at its limit (the rest compile in play)" : "")
            : "shader warm-up: did not run (nothing recorded to warm)");
        log.AppendLine($"file reads, {(readMetricsFromLaunch ? "launch" : "menu")} to Haven ready: {ReadSummary()}");
        if (mode != "load" && !mode.StartsWith("raid-"))
        {
            // No later load is counted in this mode: no record of every streaming read is kept while frames are timed.
            AsyncReadManagerMetrics.StopCollectingMetrics();
        }

        // Nothing puts the options' pacing back on a scene change today (only the Options screen does), but a load must never undo it unseen.
        ForcePacing();
        // The upscaler is set as the running pipeline first draws, so only now does it say what this run really drew with.
        log.AppendLine(SettingsLine());
        LogEcsWorlds();
        StartCompileWatch();
        if (mode == "hold")
        {
            // Stays in the game, watched for hitches (HitchWatch) and driven from outside through the Pipeline's runtime eval.
            HitchWatch.Begin();
            HitchWatch.Clear(); // it ran from the menu: what is read from outside starts in the game, as before
            File.WriteAllText(Path.Combine(Application.persistentDataPath, $"benchmark-{runTag}.txt"), log + "holding\n");
            yield break;
        }

        yield return ArrivalWindow("the Haven");
        LookForRayTracedMarkers();
        if (mode == "raid-day" || mode == "raid-night" || mode == "raid-trees")
        {
            yield return Raid(mode == "raid-day" ? "Day" : "Night");
        }
        else if (mode == "load")
        {
            // Only the loads (repeated DirectStorage A/B runs): the raid launched exactly as the raid modes do, on the day seed.
            yield return LaunchRaid("Day");
        }
        else if (mode == "keeper")
        {
            yield return Keeper();
        }
        else if (mode == "dawn")
        {
            yield return Dawn();
        }
        else
        {
            yield return Haven();
        }

        Finish("done");
    }

    // Night into morning at the portal, the clock run from 2:00 to 10:00 in 90 s: where variants first drawn at dawn compiled
    // mid-play in 6.6 (Docs/PerformanceResearch_2026-11-30.md, item 2). The worst frame, the hitches and the compiles on the way.
    private IEnumerator Dawn()
    {
        var sky = FindAnyObjectByType<DayNightCycle>();
        if (sky == null)
        {
            log.AppendLine("dawn: no DayNightCycle in the Haven");
            yield break;
        }

        Player.Current.GetComponent<PlayerPersistence>().MoveTo(new PlayerPose(OnTerrain(HavenSpots[0].at), 0f));
        SetWeather("Clear");
        sky.Hour = 2f;
        yield return new WaitForSecondsRealtime(3f);
        HitchWatch.Clear();
        (long[] calls, double[] ms, int frames) before = CompileMark();
        int frames = 0, hitches = 0;
        float worst = 0f;
        float from = Time.realtimeSinceStartup;
        sky.GoToHour(10f, 90f);
        while (Time.realtimeSinceStartup - from < 92f)
        {
            yield return null;
            float ms = Time.unscaledDeltaTime * 1000f;
            frames++;
            worst = Mathf.Max(worst, ms);
            hitches += ms >= FrameTally.HitchMs ? 1 : 0;
        }

        log.AppendLine($"dawn at the portal, 2:00 -> 10:00 in 90 s (the clock now {sky.Hour:0.0}): {frames} frames, worst {worst:0.0} ms, " +
                       $"hitches (>= {FrameTally.HitchMs:0} ms) {hitches}; shader compiles {CompilesSince(before)}");
        log.AppendLine("  hitch watch: " + HitchWatch.Report().Replace("\n", "\n    "));
    }

    // The first seconds in a place after its load, with the pacing forced: the worst frame and the hitches (HitchWatch names what took
    // them), the compiles, and when texture streaming has caught up (its loads are what a DirectStorage build would speed up).
    private IEnumerator ArrivalWindow(string place)
    {
        HitchWatch.Clear();
        (long[] calls, double[] ms, int frames) before = CompileMark();
        float from = Time.realtimeSinceStartup;
        float worst = 0f;
        float settled = -1f;
        int frames = 0, hitches = 0;
        while (true)
        {
            yield return null;
            float elapsed = Time.realtimeSinceStartup - from;
            if (elapsed <= ArrivalSeconds)
            {
                float ms = Time.unscaledDeltaTime * 1000f;
                frames++;
                worst = Mathf.Max(worst, ms);
                hitches += ms >= FrameTally.HitchMs ? 1 : 0;
            }

            if (settled < 0f && Texture.streamingTexturePendingLoadCount == 0 && Texture.streamingTextureLoadingCount == 0)
            {
                settled = elapsed;
            }

            if (elapsed >= ArrivalSeconds && (settled >= 0f || elapsed >= StreamingMostSeconds))
            {
                break;
            }
        }

        string streaming = !QualitySettings.streamingMipmapsActive ? "texture streaming off"
            : settled >= 0f ? $"texture streaming settled after {settled:0.0} s"
            : $"texture streaming still loading after {StreamingMostSeconds:0} s ({Texture.streamingTexturePendingLoadCount} waiting, {Texture.streamingTextureLoadingCount} loading)";
        log.AppendLine($"arriving in {place}, first {ArrivalSeconds:0} s: {frames} frames, worst {worst:0.0} ms, hitches (>= {FrameTally.HitchMs:0} ms) {hitches}; " +
                       $"{streaming}; shader compiles {CompilesSince(before)}");
        log.AppendLine("  hitch watch: " + HitchWatch.Report().Replace("\n", "\n    "));
    }

    // The player's options pace the game (DisplayOptions.ApplyPacing): the user's VSync on with a limit of 30 on a 240 Hz screen gives
    // vSyncCount 4 and every other frame not drawn (renderFrameInterval 2), which mixed drawn and undrawn frames into every figure
    // before 2026-12-10 (Measure only turned vsync and the cap off). Forced for the whole run, in memory only: nothing is saved.
    private static void ForcePacing()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        OnDemandRendering.renderFrameInterval = 1;
    }

    private static double ProcessUptime()
    {
        try
        {
            using (System.Diagnostics.Process process = System.Diagnostics.Process.GetCurrentProcess())
            {
                return (DateTime.Now - process.StartTime).TotalSeconds;
            }
        }
        catch (Exception)
        {
            return -1;
        }
    }

    private static string Uptime(double seconds) => seconds >= 0 ? $"{seconds:0.0} s" : "unknown";

    // The player's DirectStorage switch is boot.config's enable-directstorage line (the 6.7 build writes True or False; a copy of the
    // build with the line set to True is the DirectStorage build), so it is quoted as it stands.
    private static string BootDirectStorageLine()
    {
        try
        {
            string path = Path.Combine(Application.dataPath, "boot.config");
            if (!File.Exists(path))
            {
                return "missing";
            }

            foreach (string line in File.ReadAllLines(path))
            {
                if (line.StartsWith("enable-directstorage", StringComparison.OrdinalIgnoreCase))
                {
                    return line.Trim();
                }
            }

            return "enable-directstorage missing";
        }
        catch (Exception exception)
        {
            return "unreadable (" + exception.Message + ")";
        }
    }

    private static bool DirectStorageOn(string bootLine)
    {
        int equals = bootLine.IndexOf('=');
        string value = equals >= 0 ? bootLine.Substring(equals + 1).Trim() : "";
        return bootLine.StartsWith("enable-directstorage", StringComparison.OrdinalIgnoreCase)
               && (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1");
    }

    // dstorage.dll is always loaded (UnityPlayer.dll imports it) and proves nothing; dstoragecore.dll is loaded only when DirectStorage
    // starts.
    private static string DirectStorageCore()
    {
        try
        {
            using (System.Diagnostics.Process process = System.Diagnostics.Process.GetCurrentProcess())
            {
                foreach (System.Diagnostics.ProcessModule module in process.Modules)
                {
                    if (string.Equals(module.ModuleName, "dstoragecore.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        return "loaded";
                    }
                }
            }

            return "not loaded";
        }
        catch (Exception exception)
        {
            return "unknown (" + exception.Message + ")";
        }
    }

    // What the run's files are called after: no two runs of different APIs, cameras, SCGI or DirectStorage states write over each other.
    private string RunTag(string bootLine)
    {
        GraphicsDeviceType device = SystemInfo.graphicsDeviceType;
        string api = device == GraphicsDeviceType.Direct3D11 ? "dx11" : device == GraphicsDeviceType.Direct3D12 ? "dx12" : "other";
        var tag = new StringBuilder($"{mode}-{api}-{CameraLabel()}");
        if (rayTracedAtStart)
        {
            tag.Append("-rt");
        }

        if (DirectStorageOn(bootLine))
        {
            tag.Append("-ds");
        }

        if (!string.IsNullOrEmpty(tagAsked))
        {
            tag.Append('-').Append(tagAsked);
        }

        foreach (char bad in Path.GetInvalidFileNameChars())
        {
            tag.Replace(bad, '-');
        }

        return tag.ToString();
    }

    private static string CameraLabel() => CameraPreferences.Chosen == CameraStyle.Action ? "action" : "topdown";

    // Short form of what TreesInView logs: the camera, how high over the ground and how steep (the framing changes the cost).
    private static string CameraPose()
    {
        Camera camera = Camera.main;
        if (camera == null)
        {
            return $"camera {CameraLabel()}, no main camera";
        }

        Vector3 eye = camera.transform.position;
        float ground = Terrains.LandHeight(eye, out float land) ? land : 0f;
        return $"camera {CameraLabel()} {eye.y - ground:0.0} m above the ground, pitch {camera.transform.eulerAngles.x:0}";
    }

    // What the running pipeline really does (the options' MSAA is not what runs under a temporal upscaler) and every graphics option.
    private static string SettingsLine()
    {
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        var text = new StringBuilder("settings in the Haven: ");
        if (pipeline != null)
        {
            string upscaler = string.IsNullOrEmpty(GraphicsOptions.ActiveUpscaler) ? "none set" : GraphicsOptions.ActiveUpscaler;
            text.Append($"upscaler {upscaler}, MSAA {pipeline.msaaSampleCount}x, render scale {pipeline.renderScale:0.##}, " +
                        $"render size {Mathf.RoundToInt(Screen.width * pipeline.renderScale)}x{Mathf.RoundToInt(Screen.height * pipeline.renderScale)} of {Screen.width}x{Screen.height}");
        }
        else
        {
            text.Append("no Universal pipeline running");
        }

        text.Append($"; dstoragecore.dll {DirectStorageCore()}; options: ");
        AppendOptions(text, GameOptions.Graphics);
        AppendOptions(text, GameOptions.Look);
        text.Append($"{GameOptions.VSync.Label}={GameOptions.VSync.ValueText}, {GameOptions.FrameLimit.Label}={GameOptions.FrameLimit.ValueText} (both overruled by the forced pacing)");
        return text.ToString();
    }

    private static void AppendOptions(StringBuilder text, IReadOnlyList<GameOption> options)
    {
        foreach (GameOption option in options)
        {
            text.Append($"{option.Label}={option.ValueText}, ");
        }
    }

    // What AsyncReadManager read since the last summary (development players), all of it and the textures' and meshes' share (what
    // DirectStorage carries in 6.7), and what was read other ways. Clears the counts for the next load.
    private static string ReadSummary()
    {
        if (!AsyncReadManagerMetrics.IsEnabled())
        {
            return "not collected";
        }

        AsyncReadManagerSummaryMetrics textures = AsyncReadManagerMetrics.GetCurrentSummaryMetrics(
            new AsyncReadManagerMetricsFilters(AssetLoadingSubsystem.Texture), AsyncReadManagerMetrics.Flags.None);
        AsyncReadManagerSummaryMetrics meshes = AsyncReadManagerMetrics.GetCurrentSummaryMetrics(
            new AsyncReadManagerMetricsFilters(AssetLoadingSubsystem.Mesh), AsyncReadManagerMetrics.Flags.None);
        AsyncReadManagerSummaryMetrics all = AsyncReadManagerMetrics.GetCurrentSummaryMetrics(AsyncReadManagerMetrics.Flags.ClearOnRead);
        ulong other = AsyncReadManagerMetrics.GetTotalSizeOfNonASRMReadsBytes(true);
        return $"{Reads(all)}; textures {Reads(textures)}; meshes {Reads(meshes)}; read other ways {other / 1048576.0:0.0} MB";
    }

    private static string Reads(AsyncReadManagerSummaryMetrics reads) =>
        $"{reads.TotalBytesRead / 1048576.0:0.0} MB in {reads.NumberOfCompletedRequests} requests ({reads.NumberOfCachedReads} cached, " +
        $"{reads.NumberOfFailedRequests} failed, {reads.NumberOfInProgressRequests} still running), bandwidth {reads.AverageBandwidthMBPerSecond:0} MB/s, " +
        $"throughput {reads.AverageThroughputMBPerSecond:0} MB/s, mean read {reads.AverageReadTimeMicroseconds / 1000f:0.00} ms, longest {reads.LongestReadTimeMicroseconds / 1000f:0.0} ms";

    // Surface Cache GI makes its markers as it first draws, after the menu's search: looked for once more after the Haven's arrival
    // window (about ten seconds of it running), whatever was found before, and the search's garbage collected before anything is timed.
    private void LookForRayTracedMarkers()
    {
        if (markersLookedAgain || !GraphicsOptions.RayTracedLightOn)
        {
            return;
        }

        markersLookedAgain = true;
        FindMarkers(ecsMarkers, surfaceCacheMarkers, new List<(string name, ProfilerRecorderHandle handle)>());
        var names = new StringBuilder();
        foreach ((string name, ProfilerRecorderHandle _) in surfaceCacheMarkers)
        {
            names.Append(names.Length > 0 ? ", " : "").Append(name);
        }

        log.AppendLine($"Surface Cache GI markers: {(names.Length > 0 ? names.ToString() : "none found")}");
        GC.Collect();
    }

    // The markers found by name in this player: the ECS world's root groups and Entities Graphics' culling, Surface Cache GI's own,
    // and DirectX 12's pipeline-state ones (any name with CreateGraphicsPipeline or CreatePSO). Each list is filled afresh.
    private static void FindMarkers(List<(string name, ProfilerRecorderHandle handle)> ecs, List<(string name, ProfilerRecorderHandle handle)> surfaceCache,
        List<(string name, ProfilerRecorderHandle handle)> pipeline)
    {
        ecs.Clear();
        surfaceCache.Clear();
        pipeline.Clear();
        var handles = new List<ProfilerRecorderHandle>();
        ProfilerRecorderHandle.GetAvailable(handles);
        var seen = new HashSet<string>();
        foreach (ProfilerRecorderHandle handle in handles)
        {
            string name = ProfilerRecorderHandle.GetDescription(handle).Name;
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            bool isEcs = name == "OnPerformCulling";
            for (int r = 0; r < EcsRoots.Length && !isEcs; r++)
            {
                isEcs = name.EndsWith(EcsRoots[r], StringComparison.Ordinal);
            }

            if (isEcs && seen.Add(name))
            {
                ecs.Add((name, handle));
            }
            else if (name.StartsWith("SurfaceCache.", StringComparison.Ordinal) && seen.Add(name))
            {
                surfaceCache.Add((name, handle));
            }
            else if ((name.Contains("CreateGraphicsPipeline") || name.Contains("CreatePSO")) && seen.Add(name))
            {
                pipeline.Add((name, handle));
            }
        }
    }

    private static List<ProfilerRecorder> StartRecorders(List<(string name, ProfilerRecorderHandle handle)> markers)
    {
        var recorders = new List<ProfilerRecorder>(markers.Count);
        foreach ((string _, ProfilerRecorderHandle handle) in markers)
        {
            recorders.Add(new ProfilerRecorder(handle, 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately));
        }

        return recorders;
    }

    // Each marker's mean ms a frame and their sum. Surface Cache GI's markers nest (its world update holds the instance updates), so
    // its sum counts those twice: read its parts.
    private static string MarkerLine(string title, List<(string name, ProfilerRecorderHandle handle)> markers, List<ProfilerRecorder> recorders, double[] sums)
    {
        var line = new StringBuilder("    " + title);
        double total = 0;
        for (int m = 0; m < markers.Count; m++)
        {
            double ms = sums[m] / Frames / 1e6;
            total += recorders[m].Valid ? ms : 0;
            line.Append(recorders[m].Valid ? $"{markers[m].name.Replace("Unity.Entities.", "")} {ms:0.000} ms; " : $"{markers[m].name} n/a; ");
        }

        return line.Append($"total {total:0.000} ms").ToString();
    }

    private static void DisposeAll(List<ProfilerRecorder> recorders)
    {
        for (int r = 0; r < recorders.Count; r++)
        {
            recorders[r].Dispose();
        }
    }

    // The world names, once, from the markers its system groups carry ("LocalWorld" since 6.7; none if the world is ever turned off).
    private void LogEcsWorlds()
    {
        var worlds = new StringBuilder();
        foreach ((string name, ProfilerRecorderHandle _) in ecsMarkers)
        {
            if (name.EndsWith(EcsRoots[1], StringComparison.Ordinal))
            {
                worlds.Append(worlds.Length > 0 ? ", " : "").Append(name.Substring(0, name.Length - EcsRoots[1].Length));
            }
        }

        log.AppendLine($"ECS worlds: {(worlds.Length > 0 ? worlds.ToString() : "none")}");
    }

    // From here every shader program and pipeline state made is mid-play: the warm-up is over. Player.log gets a separator line, so
    // its "Uploaded shader variant" lines (builds with Log Shader Compilation) split into warm-up and play the same way.
    private void StartCompileWatch()
    {
        Debug.Log("[FrameBenchmark] shader warm-up done: compiles from here are mid-play");
        var found = new List<string>();
        foreach ((string name, ProfilerRecorderHandle handle) in pipelineMarkers)
        {
            found.Add(name);
            // By its handle: whatever category it is in.
            compiles.Add(new CompileTally { Name = name, Recorder = new ProfilerRecorder(handle, 8, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately) });
        }

        // By name (as HitchWatch): the recorder starts counting if the marker turns up later; a name this player never has stays invalid.
        var byName = new List<string> { "Shader.CreateGPUProgram" };
        byName.AddRange(PipelineMarkers);
        foreach (string name in byName)
        {
            if (!found.Contains(name))
            {
                compiles.Add(new CompileTally { Name = name, Recorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, name, 8) });
            }
        }

        var watched = new StringBuilder();
        foreach (CompileTally tally in compiles)
        {
            watched.Append(watched.Length > 0 ? ", " : "").Append(tally.Name).Append(tally.Recorder.Valid ? "" : " (invalid)");
        }

        log.AppendLine($"compile markers watched from here: {watched}; pipeline-state markers this player has: {(found.Count > 0 ? string.Join(", ", found) : "none found")}");
    }

    // Each recorder hands over the frames it has collected and starts again, so a frame is counted once whether or not the marker ran.
    private void LateUpdate()
    {
        bool any = false;
        for (int i = 0; i < compiles.Count; i++)
        {
            CompileTally tally = compiles[i];
            if (!tally.Recorder.Valid || tally.Recorder.Count == 0)
            {
                continue;
            }

            compileSamples.Clear();
            tally.Recorder.CopyTo(compileSamples, true);
            for (int s = 0; s < compileSamples.Count; s++)
            {
                ProfilerRecorderSample sample = compileSamples[s];
                if (sample.Value <= 0 && sample.Count <= 0)
                {
                    continue;
                }

                double ms = sample.Value / 1e6;
                tally.Calls += sample.Count > 0 ? sample.Count : 1;
                tally.Frames++;
                tally.Ms += ms;
                tally.WorstMs = Math.Max(tally.WorstMs, ms);
                any = true;
            }
        }

        if (any)
        {
            compileFrames++;
        }
    }

    private void OnDestroy()
    {
        foreach (CompileTally tally in compiles)
        {
            tally.Recorder.Dispose();
        }

        compiles.Clear();
    }

    private (long[] calls, double[] ms, int frames) CompileMark()
    {
        var calls = new long[compiles.Count];
        var ms = new double[compiles.Count];
        for (int i = 0; i < compiles.Count; i++)
        {
            calls[i] = compiles[i].Calls;
            ms[i] = compiles[i].Ms;
        }

        return (calls, ms, compileFrames);
    }

    // The compiles since a mark, per marker that had any ("none" when nothing compiled).
    private string CompilesSince((long[] calls, double[] ms, int frames) mark)
    {
        if (compiles.Count == 0)
        {
            return "not watched";
        }

        var text = new StringBuilder();
        for (int i = 0; i < compiles.Count && i < mark.calls.Length; i++)
        {
            long calls = compiles[i].Calls - mark.calls[i];
            double ms = compiles[i].Ms - mark.ms[i];
            if (calls > 0 || ms > 0.0005)
            {
                text.Append($"{compiles[i].Name} {calls} ({ms:0.0} ms); ");
            }
        }

        return text.Length == 0 ? "none" : text.Append($"in {compileFrames - mark.frames} frames").ToString();
    }

    private string CompileTotals()
    {
        if (compiles.Count == 0)
        {
            return "mid-play shader compiles: not watched (the Haven was never reached)";
        }

        var text = new StringBuilder($"mid-play shader compiles since the Haven was reached ({compileFrames} frames with any): ");
        foreach (CompileTally tally in compiles)
        {
            text.Append(tally.Recorder.Valid
                ? $"{tally.Name} {tally.Calls} in {tally.Frames} frames, {tally.Ms:0} ms, worst frame {tally.WorstMs:0.0} ms; "
                : $"{tally.Name} n/a; ");
        }

        return text.ToString();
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
        if (mode == "trees" && journey == null)
        {
            // It only weighs what costs what in a grown Haven: a run without one used to print "done" over nothing at all.
            log.AppendLine("WARNING: trees without -sh-journey measures nothing (it weighs a grown Haven): run it with -sh-journey <a journey's .json>");
        }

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
        bool[] treesDrawn = Array.ConvertAll(terrains, t => t != null && t.drawTreesAndFoliage); // TileTrees hides the far tiles' and must find them so
        var steps = new List<(string label, Action off, Action on)>
        {
            ("everything", () => { }, () => { }),
            ("terrain trees off", () => Each(terrains, t => t.drawTreesAndFoliage = false), () => { for (int i = 0; i < terrains.Length; i++) if (terrains[i] != null) terrains[i].drawTreesAndFoliage = treesDrawn[i]; }),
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
            // Surface Cache GI's caches go when it is off for two frames, and when the renderer is made again (the depth-priming
            // step's SetDirty disposes and re-creates every feature on PC_Renderer): filled again before a step is timed, or it pays.
            bool remakesRayTraced = label.Contains("SurfaceCache") || label.Contains("depth priming");
            off();
            yield return new WaitForSecondsRealtime(1f);
            if (remakesRayTraced)
            {
                yield return SettleRayTraced();
            }

            yield return Measure("  " + label, 0f, false);
            on();
            if (remakesRayTraced)
            {
                yield return SettleRayTraced();
            }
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

            yield return SettleRayTraced(); // SetPriming made the renderer again
            yield return Shot(shotName, label);
        }

        Shader.SetGlobalFloat(softEdges, softWas);
        if (rendererData != null)
        {
            SetPriming(rendererData, priming);
        }

        if (rayTracedAtStart && GraphicsOptions.RayTracedLightBuilt)
        {
            // The same frozen moment without Surface Cache GI, with it and none of the game's own indirect-light tricks giving way,
            // and with them damped as shipped: does it look better, and is the damping right? Each after its cache has filled.
            bool rayTracedWas = GraphicsOptions.RayTracedLightOn;
            Vector4 dampWas = GraphicsOptions.RayTracedLightDamp;
            log.AppendLine($"  ray-traced light pictures, {RayTracedSettleFrames} frames each to fill its cache (damping as shipped {GraphicsOptions.DefaultRayTracedLightDamp}):");
            // rt-bounce-only: only the ground bounce gives way. Relief and canopy damping (x, z) also lift those shades off the
            // reflections (they go into occlusion, which URP puts on reflections too), so this one shows the diffuse change alone.
            Vector4 bounceOnly = new Vector4(0f, GraphicsOptions.DefaultRayTracedLightDamp.y, 0f, 0f);
            var lights = new (string label, bool on, Vector4 damp)[]
            {
                ("rt-off", false, dampWas), ("rt-undamped", true, Vector4.zero), ("rt-bounce-only", true, bounceOnly),
                ("rt-damped", true, GraphicsOptions.DefaultRayTracedLightDamp),
            };
            foreach ((string label, bool on, Vector4 damp) in lights)
            {
                GraphicsOptions.RayTracedLightDamp = damp;
                if (GraphicsOptions.RayTracedLightOn != on)
                {
                    GraphicsOptions.SetRayTracedLight(on); // the renderer is made again
                }

                for (int i = 0; i < RayTracedSettleFrames; i++)
                {
                    yield return null;
                }

                yield return Shot(shotName, label);
            }

            GraphicsOptions.RayTracedLightDamp = dampWas;
            if (GraphicsOptions.RayTracedLightOn != rayTracedWas)
            {
                GraphicsOptions.SetRayTracedLight(rayTracedWas);
            }
        }

        GamePause.Release(this);
    }

    // A picture of this moment, named after the place, what it shows and the run (no run writes over another's).
    private IEnumerator Shot(string place, string label)
    {
        string file = Path.Combine(Application.persistentDataPath, $"benchmark-shot-{place}-{label}-{runTag}.png");
        ScreenCapture.CaptureScreenshot(file);
        for (int i = 0; i < 4; i++)
        {
            yield return null;
        }

        log.AppendLine($"  picture: {Path.GetFileName(file)}");
    }

    // Frames for Surface Cache GI to fill its caches again after the renderer was made again or it was switched (nothing without it).
    private static IEnumerator SettleRayTraced()
    {
        for (int i = 0; GraphicsOptions.RayTracedLightOn && i < RayTracedSettleFrames; i++)
        {
            yield return null;
        }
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
        float ground = Terrains.LandHeight(eye, out float land) ? land : 0f;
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
        yield return LaunchRaid(hour);
        if (!raidArrived)
        {
            yield break;
        }

        Vector3 arrival = raidArrival;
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
        log.AppendLine(CompileTotals());
        SetWeather("Clear");
        Vector3 last = NavMesh.SamplePosition(arrival + RaidOffsets[3], out NavMeshHit far, 25f, NavMesh.AllAreas) ? far.position : arrival;
        yield return Attribute("raid spot 4", last);
    }

    // The Misty Woods on the first seed that rolls the hour, launched from the Haven as a player would (without the briefing's
    // layout prefetch, as the 6.6 numbers were), timed from the launch to standing there, then its arrival window.
    private IEnumerator LaunchRaid(string hour)
    {
        raidArrived = false;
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
        // Only the raid's own reads and compiles: what standing in the Haven read and made is left out.
        AsyncReadManagerMetrics.ClearCompletedMetrics();
        AsyncReadManagerMetrics.GetTotalSizeOfNonASRMReadsBytes(true);
        (long[] calls, double[] ms, int frames) beforeLoad = CompileMark();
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
        raidArrival = Player.Current.transform.position;
        raidArrived = true;
        log.AppendLine($"file reads, raid launch to arrival: {ReadSummary()}");
        // Nothing later reads them: no record of every streaming read is kept while the raid's frames are timed.
        AsyncReadManagerMetrics.StopCollectingMetrics();
        ForcePacing();
        yield return ArrivalWindow("the raid");
        log.AppendLine($"shader compiles loading the raid and arriving: {CompilesSince(beforeLoad)}");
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
        (long[] calls, double[] ms, int frames) before = CompileMark();
        Player.Current.GetComponent<PlayerPersistence>().MoveTo(new PlayerPose(at, 0f));
        float worstArriving = 0f;
        float arrived = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - arrived < 3f)
        {
            yield return null;
            worstArriving = Mathf.Max(worstArriving, Time.unscaledDeltaTime * 1000f);
        }

        string pose = CameraPose();
        yield return Measure(label, worstArriving);
        log.AppendLine($"    {pose}; shader compiles arriving and here: {CompilesSince(before)}");
    }

    private static Vector3 OnTerrain(Vector3 at)
    {
        at.y = Terrains.LandHeight(at, out float land) ? land : 0f;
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
        // Uncapped, every frame drawn (forced for the whole run, and again here in case anything put the options' pacing back): with
        // vsync every frame reads 16.7 ms and the headroom can't be seen. Not put back afterwards, or the next place would be paced.
        ForcePacing();
        var recorders = new List<ProfilerRecorder>(Counters.Length);
        foreach ((ProfilerCategory category, string name, bool _) in Counters)
        {
            recorders.Add(ProfilerRecorder.StartNew(category, name, 1));
        }

        // The ECS world's groups and Surface Cache GI's own markers: found in the menu, SCGI's again after the Haven's arrival
        // (LookForRayTracedMarkers), never here just before timed frames.
        List<(string name, ProfilerRecorderHandle handle)> ecs = ecsMarkers;
        List<(string name, ProfilerRecorderHandle handle)> surfaceCache = surfaceCacheMarkers;
        List<ProfilerRecorder> ecsRecorders = StartRecorders(ecs);
        List<ProfilerRecorder> surfaceRecorders = StartRecorders(surfaceCache);
        var ecsSums = new double[ecs.Count];
        var surfaceSums = new double[surfaceCache.Count];
        var sums = new double[Counters.Length];
        var times = new List<float>(Frames);
        double cpu = 0, render = 0, gpu = 0;
        int timed = 0, gpuTimed = 0, hitches = 0;
        var timings = new FrameTiming[1];
        yield return null;
        for (int i = 0; i < Frames; i++)
        {
            yield return null;
            float ms = Time.unscaledDeltaTime * 1000f;
            times.Add(ms);
            hitches += ms >= 50f ? 1 : 0;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
            {
                // The CPU split from every frame whose CPU side was timed, the GPU apart: a player that reports no GPU time still
                // shows its main and render threads (they went with it before 2026-12-10), and the counts say what was missing.
                if (timings[0].cpuFrameTime > 0)
                {
                    cpu += timings[0].cpuMainThreadFrameTime;
                    render += timings[0].cpuRenderThreadFrameTime;
                    timed++;
                }

                if (timings[0].gpuFrameTime > 0)
                {
                    gpu += timings[0].gpuFrameTime;
                    gpuTimed++;
                }
            }

            for (int c = 0; c < recorders.Count; c++)
            {
                sums[c] += recorders[c].Valid ? recorders[c].LastValue : 0;
            }

            for (int e = 0; e < ecsRecorders.Count; e++)
            {
                ecsSums[e] += ecsRecorders[e].Valid ? ecsRecorders[e].LastValue : 0;
            }

            for (int s = 0; s < surfaceRecorders.Count; s++)
            {
                surfaceSums[s] += surfaceRecorders[s].Valid ? surfaceRecorders[s].LastValue : 0;
            }
        }

        times.Sort();
        string split = (timed > 0 ? $", CPU main {cpu / timed:0.0} ms, render thread {render / timed:0.0} ms" : "")
                       + (gpuTimed > 0 ? $", GPU {gpu / gpuTimed:0.0} ms" : "")
                       + $", timed {timed}/{Frames} (GPU {gpuTimed}/{Frames})";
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
        log.AppendLine(ecs.Count > 0 ? MarkerLine("ECS: ", ecs, ecsRecorders, ecsSums) : "    ECS: no world markers");
        if (surfaceCache.Count > 0)
        {
            log.AppendLine(MarkerLine("SCGI CPU (nested markers count twice in the total): ", surfaceCache, surfaceRecorders, surfaceSums));
        }

        DisposeAll(ecsRecorders);
        DisposeAll(surfaceRecorders);

        // The place's own frames for the Editor's profiler, apart from the timed ones (profiling slows them).
        if (profile && Debug.isDebugBuild && !profiling)
        {
            log.AppendLine("    profiled: off (-sh-profile off), so no GPU Resident Drawer counters either");
        }
        else if (profile && Debug.isDebugBuild)
        {
            string file = Path.Combine(Application.persistentDataPath, $"benchmark-{runTag}-{++captures}.raw");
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
    }

    private void Finish(string how)
    {
        log.AppendLine(CompileTotals());
        log.AppendLine(how);
        string path = Path.Combine(Application.persistentDataPath, $"benchmark-{runTag}.txt");
        File.WriteAllText(path, log.ToString());
        Debug.Log("[FrameBenchmark]\n" + log);
        Application.Quit();
    }
}
