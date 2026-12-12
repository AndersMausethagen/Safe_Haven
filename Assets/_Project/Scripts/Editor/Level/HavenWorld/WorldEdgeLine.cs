using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The forest wall's line round the whole planned world (HavenWorldMap.WallInset, Docs/HavenWorldMapPlan_2026-12-11.md §6, step 4): one
/// closed loop against the clock, its corners rounded, and how far any point lies from it. What lies outside the loop is the deep forest;
/// the thicket and the fringe lie along its inside. Plain, for HavenWorldTiles and its tests.
/// </summary>
public sealed class WorldEdgeLine
{
    private const float Step = 10f;        // metres between its points
    private const float Deepest = 200f;    // metres in from the edge the wall is looked for
    private const float CornerReach = 24f; // metres before and after a corner that are rounded off
    private const float Bucket = 60f;     // more than the forest wall clears in from the line (HavenWorldTiles.ClearReach)

    private readonly Vector2[] points;
    private readonly WorldOutline outline;
    private readonly Dictionary<long, List<int>> buckets = new Dictionary<long, List<int>>();

    /// <summary>The line of a planned world.</summary>
    public static WorldEdgeLine Of(HavenWorldMap map) => new WorldEdgeLine(Trace(map.Bounds, map.WallInset));

    public WorldEdgeLine(IReadOnlyList<Vector2> line)
    {
        outline = new WorldOutline(line);
        points = new Vector2[line.Count];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = line[i];
        }

        for (int i = 0; i < points.Length; i++)
        {
            Vector2 a = points[i], b = points[(i + 1) % points.Length];
            int x0 = Mathf.FloorToInt(Mathf.Min(a.x, b.x) / Bucket), x1 = Mathf.FloorToInt(Mathf.Max(a.x, b.x) / Bucket);
            int y0 = Mathf.FloorToInt(Mathf.Min(a.y, b.y) / Bucket), y1 = Mathf.FloorToInt(Mathf.Max(a.y, b.y) / Bucket);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (!buckets.TryGetValue(Key(x, y), out List<int> held))
                    {
                        buckets[Key(x, y)] = held = new List<int>();
                    }

                    held.Add(i);
                }
            }
        }
    }

    public IReadOnlyList<Vector2> Points => points;
    public float Length => outline.Length;

    /// <summary>Metres from the line, less than nothing outside it (in the deep forest). Exact up to <see cref="Known"/>; farther off it is
    /// that, with its sign.</summary>
    public float Depth(Vector2 point)
    {
        int cx = Mathf.FloorToInt(point.x / Bucket), cy = Mathf.FloorToInt(point.y / Bucket);
        float nearest = Known * Known;
        for (int y = cy - 1; y <= cy + 1; y++)
        {
            for (int x = cx - 1; x <= cx + 1; x++)
            {
                if (!buckets.TryGetValue(Key(x, y), out List<int> held))
                {
                    continue;
                }

                foreach (int i in held)
                {
                    Vector2 a = points[i], ab = points[(i + 1) % points.Length] - a;
                    float along = Mathf.Clamp01(Vector2.Dot(point - a, ab) / ab.sqrMagnitude);
                    nearest = Mathf.Min(nearest, (point - a - ab * along).sqrMagnitude);
                }
            }
        }

        float distance = Mathf.Sqrt(nearest);
        return outline.Contains(point) ? distance : -distance;
    }

    /// <summary>How far off the line <see cref="Depth"/> measures.</summary>
    public const float Known = Bucket;

    /// <summary>The line moved <paramref name="metres"/> inwards (to the playable side).</summary>
    public List<Vector2> Inside(float metres)
    {
        var moved = new List<Vector2>(points.Length);
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 before = Inwards(points[(i + points.Length - 1) % points.Length], points[i]);
            Vector2 after = Inwards(points[i], points[(i + 1) % points.Length]);
            Vector2 normal = (before + after).normalized;
            moved.Add(points[i] + normal * (metres / Mathf.Max(0.5f, Vector2.Dot(normal, before)))); // a mitre
        }

        return moved;
    }

    /// <summary>The inside of a piece of the line that runs from a to b: to its left.</summary>
    public static Vector2 Inwards(Vector2 a, Vector2 b)
    {
        Vector2 along = (b - a).normalized;
        return new Vector2(-along.y, along.x);
    }

    /// <summary>
    /// The closed line that runs <paramref name="inset"/> metres (asked at the point itself) inside <paramref name="bounds"/>: each side
    /// followed every <see cref="Step"/> metres as long as no other side's wall is nearer, the corners between them rounded.
    /// </summary>
    public static List<Vector2> Trace(Rect bounds, Func<Vector2, float> inset)
    {
        var sides = new List<List<Vector2>>();
        (Vector2 from, Vector2 along, float length)[] ways =
        {
            (new Vector2(bounds.xMin, bounds.yMin), Vector2.right, bounds.width), (new Vector2(bounds.xMax, bounds.yMin), Vector2.up, bounds.height),
            (new Vector2(bounds.xMax, bounds.yMax), Vector2.left, bounds.width), (new Vector2(bounds.xMin, bounds.yMax), Vector2.down, bounds.height),
        };
        foreach ((Vector2 from, Vector2 along, float length) in ways)
        {
            var side = new List<Vector2>();
            Vector2 inwards = new Vector2(-along.y, along.x);
            for (float s = Step; s < length; s += Step)
            {
                Vector2 on = from + along * s;
                if (!Wall(on, inwards, inset, out Vector2 point))
                {
                    continue;
                }

                // Near a corner the next side's wall stands before this one.
                float wall = inset(point);
                if (s > wall && length - s > wall)
                {
                    side.Add(point);
                }
            }

            if (side.Count < 2)
            {
                throw NoRoom(bounds);
            }

            sides.Add(side);
        }

        // Where two sides' lines meet, this one's run and the next one's; both give way before it.
        var corners = new Vector2[sides.Count];
        for (int i = 0; i < sides.Count; i++)
        {
            List<Vector2> side = sides[i], next = sides[(i + 1) % sides.Count];
            Vector2 last = side[side.Count - 1], first = next[0];
            corners[i] = i % 2 == 0 ? new Vector2(first.x, last.y) : new Vector2(last.x, first.y);
        }

        for (int i = 0; i < sides.Count; i++)
        {
            Vector2 before = corners[(i + sides.Count - 1) % sides.Count], after = corners[i];
            sides[i].RemoveAll(p => Vector2.Distance(p, before) < CornerReach || Vector2.Distance(p, after) < CornerReach);
            if (sides[i].Count == 0)
            {
                throw NoRoom(bounds);
            }
        }

        var line = new List<Vector2>();
        for (int i = 0; i < sides.Count; i++)
        {
            line.AddRange(sides[i]);
            Vector2 from = sides[i][sides[i].Count - 1], to = sides[(i + 1) % sides.Count][0];
            for (int k = 1; k < 5; k++)
            {
                float t = k / 5f;
                line.Add(Vector2.Lerp(Vector2.Lerp(from, corners[i], t), Vector2.Lerp(corners[i], to, t), t));
            }
        }

        return line;
    }

    private static Exception NoRoom(Rect bounds) =>
        new InvalidOperationException($"The forest wall leaves no room along a side of {bounds}: lower the recipe's Wall Inset.");

    // The first point in from the edge that lies as far in as the wall does there.
    private static bool Wall(Vector2 on, Vector2 inwards, Func<Vector2, float> inset, out Vector2 point)
    {
        for (float t = 2f; t <= Deepest; t += 2f)
        {
            if (t < inset(on + inwards * t))
            {
                continue;
            }

            float low = t - 2f, high = t;
            for (int k = 0; k < 12; k++)
            {
                float middle = (low + high) * 0.5f;
                if (middle < inset(on + inwards * middle))
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }

            point = on + inwards * high;
            return true;
        }

        point = on;
        return false;
    }

    private static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;
}
