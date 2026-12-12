using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A closed line round a piece of the world, seen from above (x and z), against the clock: what lies inside it, the nearest point on it,
/// and a point brought back to it. Plain C#, for WorldEdge and the editor that draws it.
/// </summary>
public sealed class WorldOutline
{
    private readonly Vector2[] line;
    private readonly Rect within; // wholly inside the line

    /// <param name="points">The corners, against the clock seen from above, the last joined to the first.</param>
    public WorldOutline(IReadOnlyList<Vector2> points)
    {
        line = new Vector2[points.Count];
        Vector2 low = Vector2.positiveInfinity, high = Vector2.negativeInfinity;
        for (int i = 0; i < line.Length; i++)
        {
            line[i] = points[i];
            low = Vector2.Min(low, points[i]);
            high = Vector2.Max(high, points[i]);
        }

        Bounds = line.Length > 0 ? Rect.MinMaxRect(low.x, low.y, high.x, high.y) : default;
        // How far in the line comes from its own box: a box that much smaller, and the longest piece, holds none of it.
        float deepest = 0f, longest = 0f;
        for (int i = 0; i < line.Length; i++)
        {
            Vector2 p = line[i];
            deepest = Mathf.Max(deepest, Mathf.Min(Mathf.Min(p.x - low.x, high.x - p.x), Mathf.Min(p.y - low.y, high.y - p.y)));
            longest = Mathf.Max(longest, Vector2.Distance(p, line[(i + 1) % line.Length]));
        }

        float shrink = deepest + longest;
        within = Bounds.width > shrink * 2f && Bounds.height > shrink * 2f
            ? Rect.MinMaxRect(low.x + shrink, low.y + shrink, high.x - shrink, high.y - shrink) : default;
    }

    public IReadOnlyList<Vector2> Points => line;

    public Rect Bounds { get; }

    /// <summary>Metres round it.</summary>
    public float Length
    {
        get
        {
            float length = 0f;
            for (int i = 0; i < line.Length; i++)
            {
                length += Vector2.Distance(line[i], line[(i + 1) % line.Length]);
            }

            return length;
        }
    }

    /// <summary>Whether a point lies inside the line. Cheap far from it (the middle of a world), the whole line otherwise.</summary>
    public bool Contains(Vector2 point)
    {
        if (line.Length < 3 || within.Contains(point))
        {
            return true; // no line holds everything
        }

        if (!Bounds.Contains(point))
        {
            return false;
        }

        bool inside = false;
        for (int i = 0, j = line.Length - 1; i < line.Length; j = i++)
        {
            Vector2 a = line[i], b = line[j];
            if (a.y > point.y != b.y > point.y && point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>The nearest point on the line, and how far off it is.</summary>
    public Vector2 Nearest(Vector2 point, out float distance)
    {
        Vector2 best = point;
        float nearest = float.MaxValue;
        for (int i = 0; i < line.Length; i++)
        {
            Vector2 a = line[i], ab = line[(i + 1) % line.Length] - a;
            float length = ab.sqrMagnitude;
            Vector2 at = length > 0f ? a + ab * Mathf.Clamp01(Vector2.Dot(point - a, ab) / length) : a;
            float away = (point - at).sqrMagnitude;
            if (away < nearest)
            {
                nearest = away;
                best = at;
            }
        }

        distance = line.Length > 0 ? Mathf.Sqrt(nearest) : float.MaxValue;
        return best;
    }

    /// <summary>The point itself inside the line, else the nearest on it.</summary>
    public Vector2 Keep(Vector2 point) => Contains(point) ? point : Nearest(point, out _);
}
