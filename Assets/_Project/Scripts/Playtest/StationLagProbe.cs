using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Measures the station windows in a development build (the user, 2026-11-29: the Workshop, Smithy and Cauldron lagged in the build, and
/// the Editor showed nothing): started with `-sh-station-probe &lt;a journey's .json&gt;` on the command line (never in a release build or
/// the Editor). The journey is copied into a scratch save folder (the player's saves and playtest logs are never touched) and played;
/// then, at home, the game is measured with no window open, and with each station's window open on its crafting and its Upgrade tab:
/// frame times, the CPU main and render threads and the GPU (FrameTimingManager), and the UI's own markers. Writes
/// station-probe.txt in the persistent data folder and quits. AgentScripts/BuildBenchmark.cs builds it.
/// </summary>
public sealed class StationLagProbe : MonoBehaviour
{
    private const string Argument = "-sh-station-probe";
    private const int Frames = 600;
    private static readonly string[] Stations = { "Workshop", "Smithy", "Cauldron" };
    private static readonly string[] Markers =
    {
        "PlayerLoop", "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate", "PostLateUpdate.PlayerUpdateCanvases",
        "Canvas.SendWillRenderCanvases", "UGUI.Rendering.UpdateBatches", "Canvas.BuildBatch", "Gfx.WaitForPresentOnGfxThread", "GC.Collect",
    };

    private readonly StringBuilder log = new StringBuilder();
    private string journey;

    /// <summary>True in a development build started to run this probe: nothing saves on its own meanwhile (HomeAutosave), or a save's
    /// hitch would be in the numbers.</summary>
    public static bool IsRunning => !Application.isEditor && Debug.isDebugBuild && Array.IndexOf(Environment.GetCommandLineArgs(), Argument) >= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartIfAsked()
    {
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, Argument);
        if (Application.isEditor || !Debug.isDebugBuild || at < 0 || at + 1 >= args.Length)
        {
            return;
        }

        // Before anything saves: a scratch folder, so the probe never writes over a real game.
        SaveGameService.Storage = new SaveStorage(Path.Combine(Application.temporaryCachePath, "StationProbe"));
        var go = new GameObject("Station Lag Probe");
        DontDestroyOnLoad(go);
        go.AddComponent<StationLagProbe>().journey = args[at + 1];
    }

    private IEnumerator Start()
    {
        foreach (PlaytestLogger logger in FindObjectsByType<PlaytestLogger>(FindObjectsInactive.Include))
        {
            Destroy(logger); // a probe is not a playtest
        }

        log.AppendLine($"Safe Haven station probe {DateTime.Now:yyyy-MM-dd HH:mm}, {SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height}, " +
                       $"quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, journey {Path.GetFileName(journey)}");
        yield return new WaitForSecondsRealtime(2f);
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

        var content = ContentDatabase.Current;
        if (!SaveGameService.TryPlay(data, content, "Station probe", out string problem))
        {
            Finish("could not play it: " + problem);
            yield break;
        }

        while (Player.Current == null || SceneTransition.IsBusy || SceneManager.GetActiveScene().name != "SafeHaven")
        {
            yield return null;
        }

        Player.Current.Health.AddInvulnerability(this);
        yield return new WaitForSecondsRealtime(8f);
        yield return Measure("no window");

        StationWindow window = FindAnyObjectByType<StationWindow>(FindObjectsInactive.Include);
        MethodInfo showUpgrade = typeof(StationWindow).GetMethod("ShowUpgrade", BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (string name in Stations)
        {
            CraftingStation station = Find(name);
            if (station == null || window == null)
            {
                log.AppendLine($"{name}: none in this Haven");
                continue;
            }

            window.Open(station, Player.Current.gameObject, 9999f);
            showUpgrade?.Invoke(window, new object[] { false });
            yield return Measure($"{name} crafting");
            showUpgrade?.Invoke(window, new object[] { true });
            yield return Measure($"{name} upgrade");
            window.Close();
            yield return new WaitForSecondsRealtime(1f);
        }

        yield return Measure("no window again");
        Finish("done");
    }

    private static CraftingStation Find(string name)
    {
        foreach (CraftingStation station in FindObjectsByType<CraftingStation>())
        {
            if (station.TryGetComponent(out BuildingObject building) && building.Definition != null && building.Definition.DisplayName.Contains(name))
            {
                return station;
            }
        }

        return null;
    }

    private IEnumerator Measure(string label)
    {
        var recorders = new List<ProfilerRecorder>();
        foreach (string marker in Markers)
        {
            recorders.Add(ProfilerRecorder.StartNew(ProfilerCategory.Internal, marker, Frames));
        }

        var times = new List<float>(Frames);
        var markerSum = new double[Markers.Length];
        var markerWorst = new double[Markers.Length];
        double cpu = 0, render = 0, gpu = 0;
        int timed = 0, hitches = 0;
        var timings = new FrameTiming[1];
        yield return new WaitForSecondsRealtime(1f);
        for (int i = 0; i < Frames; i++)
        {
            yield return null;
            float ms = Time.unscaledDeltaTime * 1000f;
            times.Add(ms);
            hitches += ms >= FrameTally.HitchMs ? 1 : 0;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0)
            {
                cpu += timings[0].cpuMainThreadFrameTime;
                render += timings[0].cpuRenderThreadFrameTime;
                gpu += timings[0].gpuFrameTime;
                timed++;
            }

            for (int m = 0; m < recorders.Count; m++)
            {
                double value = recorders[m].Valid ? recorders[m].LastValue / 1e6 : 0;
                markerSum[m] += value;
                markerWorst[m] = Math.Max(markerWorst[m], value);
            }
        }

        times.Sort();
        log.AppendLine($"{label}: median {times[Frames / 2]:0.0} ms, p95 {times[Frames * 95 / 100]:0.0}, p99 {times[Frames * 99 / 100]:0.0}, " +
                       $"worst {times[Frames - 1]:0.0}, hitches {hitches}" +
                       (timed > 0 ? $"; CPU main {cpu / timed:0.0}, render thread {render / timed:0.0}, GPU {gpu / timed:0.0} ms" : ""));
        for (int m = 0; m < recorders.Count; m++)
        {
            if (recorders[m].Valid && markerWorst[m] > 0.05)
            {
                log.AppendLine($"    {Markers[m]}: mean {markerSum[m] / Frames:0.00} ms, worst {markerWorst[m]:0.0} ms");
            }

            recorders[m].Dispose();
        }
    }

    private void Finish(string how)
    {
        log.AppendLine(how);
        string path = Path.Combine(Application.persistentDataPath, "station-probe.txt");
        File.WriteAllText(path, log.ToString());
        Debug.Log("[StationLagProbe]\n" + log);
        Application.Quit();
    }
}
