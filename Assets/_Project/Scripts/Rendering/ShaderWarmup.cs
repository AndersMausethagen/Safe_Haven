using UnityEngine;

/// <summary>
/// Compiles the game's shaders behind the first loading screen instead of the first time each is seen, which hitched
/// in play (the first rain, fire, night or raid). Warms RenderingSettings › Warmup Variants, recorded by playing through
/// those moments (AgentScripts/RecordShaderWarmup.cs), a few variants a frame so the loading screen keeps moving.
/// SceneTransition holds its screen until it is done, once a session, for at most Most Seconds. Builds only: the Editor
/// compiles shaders its own way.
/// </summary>
public static class ShaderWarmup
{
    private const int PerFrame = 24;
    private static bool finished;
    private static float startedAt = -1f;

    /// <summary>How long the warm-up took this session (0 until it has run in a build). FrameBenchmark reports it: on a cold
    /// DirectX 12 driver cache it can be most of the first load.</summary>
    public static float Seconds { get; private set; }

    /// <summary>True when Most Seconds stopped it before every variant was warmed: the rest compile in play.</summary>
    public static bool GaveUp { get; private set; }

    /// <summary>Variants warmed when it finished, out of <see cref="Total"/> (a cut-short warm-up shows here, not only in the log).</summary>
    public static int Warmed { get; private set; }

    public static int Total { get; private set; }

    /// <summary>Nothing (more) to warm: done, nothing recorded, or in the Editor.</summary>
    public static bool Done
    {
        get
        {
            if (finished)
            {
                return true;
            }

            RenderingSettings settings = RenderingSettings.Current;
            if (Application.isEditor || settings == null || settings.WarmupVariants == null)
            {
                finished = true;
            }

            return finished;
        }
    }

    /// <summary>One frame's share. Gives up after Most Seconds, so a huge collection never keeps the player out.</summary>
    public static void Step()
    {
        if (Done)
        {
            return;
        }

        RenderingSettings settings = RenderingSettings.Current;
        if (startedAt < 0f)
        {
            startedAt = Time.realtimeSinceStartup;
        }

        bool all = settings.WarmupVariants.WarmUpProgressively(PerFrame);
        float took = Time.realtimeSinceStartup - startedAt;
        GaveUp = !all && took > settings.WarmupMostSeconds;
        finished = all || GaveUp;
        if (finished)
        {
            Seconds = took;
            Warmed = settings.WarmupVariants.warmedUpVariantCount;
            Total = settings.WarmupVariants.variantCount;
            // A cut-short warm-up said "warmed" before (2026-12-10): on DirectX 12 the 20 s cap may stop it, and the log must say so.
            Debug.Log(GaveUp
                ? $"[ShaderWarmup] gave up after {took:0.0} s: {Warmed}/{Total} variants warmed"
                : $"[ShaderWarmup] {Total} variants warmed in {took:0.0} s");
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        finished = false;
        startedAt = -1f;
        Seconds = 0f;
        GaveUp = false;
        Warmed = 0;
        Total = 0;
    }
}
