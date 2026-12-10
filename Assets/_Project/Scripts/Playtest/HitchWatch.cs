using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

/// <summary>
/// Finds what a hitch was, in development builds only (Docs/PerformanceResearch_2026-11-30.md, item 2: the Haven stuttered up to 65 times
/// a minute in the user's runs, never while standing still). Every frame it reads the player loop's phases and the usual suspects
/// (loading, instantiating, shader compiles, garbage collection) through ProfilerRecorders, which cost next to nothing; each frame of
/// <see cref="FrameTally.HitchMs"/> or more is kept with the phases that took its time, the window in front, the place and the hour.
/// <see cref="Capture"/> writes a full profiler capture of the next frames for the Editor (ProfilerDriver.LoadProfile).
/// Started by FrameBenchmark in every mode (its arrival windows write the report into the benchmark's text); in `hold` it is read
/// and driven from outside through the Pipeline's runtime eval.
/// </summary>
public sealed class HitchWatch : MonoBehaviour
{
    private static readonly string[] Markers =
    {
        "EarlyUpdate.UpdatePreloading", "EarlyUpdate.UpdateTextureStreamingManager", "FixedUpdate.PhysicsFixedUpdate",
        "FixedUpdate.ScriptRunBehaviourFixedUpdate", "PreUpdate.AIUpdate", "Update.ScriptRunBehaviourUpdate",
        "Update.ScriptRunDelayedDynamicFrameRate", "PreLateUpdate.AIUpdatePostScript", "PreLateUpdate.DirectorUpdateAnimationBegin",
        "PreLateUpdate.DirectorUpdateAnimationEnd", "PreLateUpdate.ScriptRunBehaviourLateUpdate", "PostLateUpdate.PlayerUpdateCanvases",
        "PostLateUpdate.UpdateAllSkinnedMeshes", "PostLateUpdate.FinishFrameRendering", "PostLateUpdate.PlayerSendFrameComplete",
        "GC.Collect", "Loading.ReadObject", "Loading.AwakeFromLoad", "Instantiate", "Shader.CreateGPUProgram", "Mesh.Bake Collider",
        "Physics.SyncColliderTransform", "Physics.Processing", "Gfx.WaitForPresentOnGfxThread", "NavMeshManager",
        // DirectX 12 makes its pipeline states apart from the shader programs (the 6.7 development player's names; 6.6 put its 42 s
        // DX12 first load down to them). A name this player lacks leaves its recorder invalid, and it reads 0.
        "CreateGraphicsPipelineImpl", "CreateGraphicsPipelineState", "CreatePSO.Job",
    };

    private static HitchWatch current;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;
    private readonly List<ProfilerRecorder> recorders = new List<ProfilerRecorder>();
    private readonly List<string> hitches = new List<string>();
    private readonly double[] values = new double[Markers.Length];
    private int frames;
    // Frames since it started, never cleared: its recorders hold no whole frame for the first two (Clear resets only what Report counts,
    // or the first frame after each Clear, an arrival's, would never be named).
    private int alive;
    private int captureLeft;
    private string captureFile;
    private string captureLabel;

    /// <summary>Starts watching (once). Development builds only.</summary>
    public static void Begin()
    {
        if (current != null || !Debug.isDebugBuild || Application.isEditor)
        {
            return;
        }

        var go = new GameObject("Hitch Watch");
        DontDestroyOnLoad(go);
        current = go.AddComponent<HitchWatch>();
    }

    /// <summary>The hitches seen since the last <see cref="Clear"/>, one line each, and how many frames were watched.</summary>
    public static string Report() =>
        current == null ? "not watching" : $"{current.frames} frames, {current.hitches.Count} hitches\n" + string.Join("\n", current.hitches);

    public static void Clear()
    {
        if (current != null)
        {
            current.hitches.Clear();
            current.frames = 0;
        }
    }

    /// <summary>Writes a profiler capture of the next <paramref name="frameCount"/> frames; returns its path.</summary>
    public static string Capture(string label, int frameCount)
    {
        if (current == null)
        {
            return "not watching";
        }

        current.captureLabel = label;
        current.captureFile = Path.Combine(Application.persistentDataPath, $"hitch-{label}.raw");
        current.captureLeft = Mathf.Max(1, frameCount);
        Profiler.logFile = current.captureFile;
        Profiler.enableBinaryLog = true;
        Profiler.enabled = true;
        return current.captureFile;
    }

    /// <summary>True while a capture is still being written.</summary>
    public static bool Capturing => current != null && current.captureLeft > 0;

    /// <summary>
    /// Profiles all the time in stretches of <paramref name="framesPerStretch"/> frames and keeps only the stretches with a hitch
    /// (hitch-hunt-N-MMms.raw, at most <paramref name="keep"/>): hitches come with the hour or the play, not on demand, and a
    /// capture of every frame is about a megabyte. 0 stops.
    /// </summary>
    public static string Hunt(int framesPerStretch, int keep)
    {
        if (current == null)
        {
            return "not watching";
        }

        current.huntFrames = framesPerStretch;
        current.huntKeep = keep;
        current.EndStretch(false);
        if (framesPerStretch > 0)
        {
            current.StartStretch();
        }

        return framesPerStretch > 0 ? $"hunting in stretches of {framesPerStretch} frames" : "stopped hunting";
    }

    private int huntFrames;
    private int huntKeep;
    private int huntKept;
    private int stretchFrames;
    private int stretchCount;
    private float stretchWorst;
    private string stretchFile;

    private void StartStretch()
    {
        stretchFrames = 0;
        stretchWorst = 0f;
        stretchFile = Path.Combine(Application.persistentDataPath, $"hitch-stretch-{++stretchCount}.raw");
        Profiler.logFile = stretchFile;
        Profiler.enableBinaryLog = true;
        Profiler.enabled = true;
    }

    private void EndStretch(bool andNext)
    {
        if (stretchFile == null)
        {
            return;
        }

        Profiler.enabled = false;
        Profiler.enableBinaryLog = false;
        Profiler.logFile = "";
        string file = stretchFile;
        stretchFile = null;
        try
        {
            if (stretchWorst >= FrameTally.HitchMs && huntKept < huntKeep)
            {
                huntKept++;
                string kept = Path.Combine(Application.persistentDataPath, $"hitch-hunt-{huntKept}-{stretchWorst:0}ms.raw");
                File.Delete(kept);
                File.Move(file, kept);
                hitches.Add($"(kept {Path.GetFileName(kept)})");
            }
            else
            {
                File.Delete(file);
            }
        }
        catch (IOException exception)
        {
            hitches.Add($"(stretch file: {exception.Message})");
        }

        if (andNext)
        {
            StartStretch();
        }
    }

    private void Awake()
    {
        foreach (string marker in Markers)
        {
            recorders.Add(ProfilerRecorder.StartNew(ProfilerCategory.Internal, marker, 1));
        }
    }

    private void OnDestroy()
    {
        foreach (ProfilerRecorder recorder in recorders)
        {
            recorder.Dispose();
        }
    }

    // The frame that just ended: its length and its phases (a recorder's last value is the last whole frame).
    private void LateUpdate()
    {
        frames++;
        alive++;
        float ms = Time.unscaledDeltaTime * 1000f;
        if (stretchFile != null)
        {
            stretchWorst = Mathf.Max(stretchWorst, stretchFrames > 1 ? ms : 0f); // the stretch's first frames pay for starting it
            if (++stretchFrames >= huntFrames)
            {
                EndStretch(true);
            }
        }

        if (captureLeft > 0 && --captureLeft == 0)
        {
            Profiler.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.logFile = "";
            hitches.Add($"(capture '{captureLabel}' written: {captureFile})");
        }

        if (ms < FrameTally.HitchMs || alive < 3)
        {
            return;
        }

        for (int i = 0; i < recorders.Count; i++)
        {
            values[i] = recorders[i].Valid ? recorders[i].LastValue / 1e6 : 0;
        }

        var order = new List<int>(Markers.Length);
        for (int i = 0; i < Markers.Length; i++)
        {
            if (values[i] >= 2.0)
            {
                order.Add(i);
            }
        }

        order.Sort((a, b) => values[b].CompareTo(values[a]));
        var line = new StringBuilder();
        CultureInfo c = CultureInfo.InvariantCulture;
        line.Append(string.Format(c, "{0:0.0} s {1:0} ms", Time.realtimeSinceStartup, ms));
        UIWindow front = UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen ? UIStateManager.Current.Front : null;
        line.Append($" [{SceneManager.GetActiveScene().name}{(front != null ? ", " + front.name : "")}, hour {AtmosphereConditions.Hour:0.0}]");
        for (int k = 0; k < Mathf.Min(5, order.Count); k++)
        {
            line.Append(string.Format(c, " {0} {1:0.0}", Markers[order[k]], values[order[k]]));
        }

        hitches.Add(line.ToString());
    }
}
