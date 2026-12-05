using UnityEngine;

/// <summary>
/// The gust fronts rolling over the land (Shaders/WindGusts.hlsl), worked out on the CPU so what isn't drawn can follow them too:
/// the wind's sound swells as a front passes the listener (WorldAudio) while the grass round them bends and the trees sway harder.
/// The arithmetic mirrors the shader's (keep the two the same); time is the shaders' _Time.y (seconds since the scene loaded).
/// Plain C#.
/// </summary>
public static class WindGusts
{
    /// <summary>The meadow grass's numbers, which the trees use too: front size (m), speed (m/s), calm patches.</summary>
    public const float Scale = 8f;
    public const float Speed = 5f;
    public const float Calm = 0.65f;
    private const float Period = 256f;

    private static readonly int WindId = Shader.PropertyToID("_SafeHavenWind");

    /// <summary>The gust at a point (world x, z) now, the wind blowing as the scene's Moss Wind has it: 0 still, 1 in a front.</summary>
    public static float Now(Vector3 at)
    {
        Vector4 wind = Shader.GetGlobalVector(WindId);
        var direction = new Vector2(wind.x, wind.y);
        direction = direction.sqrMagnitude > 1e-8f ? direction.normalized : new Vector2(0.7071f, 0.7071f);
        // The shaders' clock: _Time.y runs with Time.time, not from the scene's load (measured 2026-12-05 after a load: 9.9 against 0.0;
        // the wind's sound swelled on a field tens of seconds off the grass it was drawn on after every Haven-raid load).
        return Front(new Vector2(at.x, at.z), direction, Scale, Speed, Calm, Time.time);
    }

    /// <summary>The gust at a point (world XZ) at a time, the wind along <paramref name="direction"/> (unit).</summary>
    public static float Front(Vector2 xz, Vector2 direction, float scale, float speed, float calm, float time)
    {
        var across = new Vector2(-direction.y, direction.x);
        scale = Mathf.Max(scale, 1f);
        float travelled = time * speed;
        float a = Mod(travelled, Period), b = Mod(travelled + Period * 0.5f, Period);
        float weightA = 1f - Mathf.Abs(a / Period * 2f - 1f);
        return Phase(xz, direction, across, scale, a, calm) * weightA + Phase(xz + new Vector2(97.3f, 97.3f), direction, across, scale, b, calm) * (1f - weightA);
    }

    private static float Phase(Vector2 xz, Vector2 direction, Vector2 across, float scale, float travelled, float calm)
    {
        var p = new Vector2((Vector2.Dot(xz, direction) - travelled) / scale, Vector2.Dot(xz, across) / (scale * 2.2f));
        float n = Noise(p) * 0.65f + Noise(p * 2.3f + new Vector2(7.31f, 7.31f)) * 0.35f;
        float front = SmoothStep(0.42f, 0.78f, n);
        float patch = Noise(xz / (scale * 3.5f) - direction * (travelled * 0.08f / scale) + new Vector2(3.17f, 3.17f));
        return front * Mathf.Lerp(1f, SmoothStep(0.3f, 0.7f, patch), calm);
    }

    private static float Hash(Vector2 p)
    {
        p = new Vector2(Frac(p.x * 123.34f), Frac(p.y * 456.21f));
        float d = Vector2.Dot(p, p + new Vector2(45.32f, 45.32f));
        p += new Vector2(d, d);
        return Frac(p.x * p.y);
    }

    private static float Noise(Vector2 p)
    {
        var i = new Vector2(Mathf.Floor(p.x), Mathf.Floor(p.y));
        var f = new Vector2(p.x - i.x, p.y - i.y);
        f = new Vector2(f.x * f.x * (3f - 2f * f.x), f.y * f.y * (3f - 2f * f.y));
        return Mathf.Lerp(Mathf.Lerp(Hash(i), Hash(i + Vector2.right), f.x), Mathf.Lerp(Hash(i + Vector2.up), Hash(i + Vector2.one), f.x), f.y);
    }

    private static float Frac(float x) => x - Mathf.Floor(x);

    // HLSL's fmod keeps the sign of x (time is never negative here).
    private static float Mod(float x, float y) => x - y * Mathf.Floor(x / y);

    private static float SmoothStep(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }
}
