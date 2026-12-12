using UnityEngine;

/// <summary>
/// Where the ground light field lies on a world larger than one field can cover (the Haven's tiles, Docs/HavenWorldMapPlan_2026-12-11.md
/// 3.5): a square window that follows the player in steps of half its side, counted from the world's corner, so the same ground always has
/// the same window and one walk back and forth over a line never moves it twice. Plain arithmetic, for SceneGroundLight.
/// </summary>
public static class GroundLightWindow
{
    /// <summary>The share of the window's side from an edge at which the next window is worked out: more than a step leaves behind (a
    /// quarter), less than the player walks while it is made.</summary>
    public const float NearShare = 0.2f;

    /// <summary>The window round a point: of the steps inside the world, the one whose middle is nearest. A world narrower than the window
    /// has it lie over the whole of that side.</summary>
    public static Rect Round(Rect world, float side, Vector2 at)
    {
        return new Rect(Along(world.xMin, world.width, side, at.x), Along(world.yMin, world.height, side, at.y), side, side);
    }

    private static float Along(float from, float length, float side, float at)
    {
        float step = side * 0.5f;
        int last = Mathf.Max(0, Mathf.CeilToInt((length - side) / step - 1e-3f));
        return from + Mathf.Clamp(Mathf.RoundToInt((at - from - step) / step), 0, last) * step;
    }

    /// <summary>Whether a point has come so near one of the window's edges, or gone past it, that the window should move: never for an
    /// edge that is the world's own.</summary>
    public static bool Outgrown(Rect world, Rect window, Vector2 at)
    {
        float near = window.width * NearShare;
        return (window.xMin > world.xMin + 1f && at.x < window.xMin + near)
            || (window.xMax < world.xMax - 1f && at.x > window.xMax - near)
            || (window.yMin > world.yMin + 1f && at.y < window.yMin + near)
            || (window.yMax < world.yMax - 1f && at.y > window.yMax - near);
    }

    /// <summary>Metres over which the field fades to open ground at each edge (x west, y south, z east, w north): none where the world
    /// ends there too, so what lies past an edge reads as open ground instead of the last cell drawn out.</summary>
    public static Vector4 OpenEdges(Rect world, Rect window, float fade)
    {
        return new Vector4(window.xMin > world.xMin + 1f ? fade : 0f, window.yMin > world.yMin + 1f ? fade : 0f,
                           window.xMax < world.xMax - 1f ? fade : 0f, window.yMax < world.yMax - 1f ? fade : 0f);
    }

    /// <summary>How much of the field shows at a point, in metres from the window's corner: 1 well inside, 0 at an open edge.</summary>
    public static float Share(float x, float z, float side, Vector4 openEdges)
    {
        float share = 1f;
        if (openEdges.x > 0f)
        {
            share = Mathf.Min(share, x / openEdges.x);
        }

        if (openEdges.y > 0f)
        {
            share = Mathf.Min(share, z / openEdges.y);
        }

        if (openEdges.z > 0f)
        {
            share = Mathf.Min(share, (side - x) / openEdges.z);
        }

        if (openEdges.w > 0f)
        {
            share = Mathf.Min(share, (side - z) / openEdges.w);
        }

        share = Mathf.Clamp01(share);
        return share * share * (3f - 2f * share);
    }
}
