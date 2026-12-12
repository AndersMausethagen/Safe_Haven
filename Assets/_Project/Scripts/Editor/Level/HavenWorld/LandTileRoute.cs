using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The line a road takes over a land of benches (Docs/HavenWorldMapPlan_2026-12-11.md, step 1.2): the cheapest way across a grid of
/// cells, where a metre costs more the steeper it climbs and a cliff costs so much the road goes round by a scramble or a gentler rise
/// when there is one within reach. The World Builder's path grading (20-30 m) then cuts what climb is left into a ramp. Plain C#.
/// </summary>
public static class LandTileRoute
{
    /// <summary>How much a metre at a slope costs over one on the flat: gentle ground is nearly free, a cliff fifty times dearer.</summary>
    public static float Cost(float slope, float steepest)
    {
        float cost = 1f + 6f * slope * slope;
        return slope > steepest ? cost * 50f : cost;
    }

    /// <summary>
    /// The way from <paramref name="from"/> to <paramref name="to"/> within <paramref name="bounds"/>, over the ground
    /// <paramref name="height"/> gives (metres at a world point), as points about <paramref name="spacing"/> metres apart, the ends
    /// included. Cells are <paramref name="cell"/> metres; a rise steeper than <paramref name="steepest"/> (rise over run) is a cliff.
    /// No way enters a cell <paramref name="barred"/> says is closed (a forest wall's bands), and one where <paramref name="dearer"/> is
    /// over 1 costs that many times as much (a river but at its crossings). Null when the ends do not meet.
    /// </summary>
    public static List<Vector2> Find(Func<Vector2, float> height, Rect bounds, Vector2 from, Vector2 to, float cell = 5f,
                                     float steepest = 0.4f, float spacing = 20f, Func<Vector2, bool> barred = null,
                                     Func<Vector2, float> dearer = null)
    {
        int columns = Mathf.Max(2, Mathf.CeilToInt(bounds.width / cell) + 1);
        int rows = Mathf.Max(2, Mathf.CeilToInt(bounds.height / cell) + 1);
        var ground = new float[columns * rows];
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                ground[j * columns + i] = height(Point(bounds, cell, i, j));
            }
        }

        // Ground near a cliff costs more the nearer it is (four times on its edge, nothing extra four cells off): the road keeps to the
        // middle of a scramble and its distance from a drop, so its smoothing never cuts a corner over one.
        var away = new int[columns * rows];
        var queue = new Queue<int>();
        for (int k = 0; k < away.Length; k++)
        {
            away[k] = int.MaxValue;
            int i = k % columns, j = k / columns;
            for (int dj = -1; dj <= 1 && away[k] != 0; dj++)
            {
                for (int di = -1; di <= 1; di++)
                {
                    int ni = i + di, nj = j + dj;
                    if (ni >= 0 && nj >= 0 && ni < columns && nj < rows && (di != 0 || dj != 0) &&
                        Mathf.Abs(ground[nj * columns + ni] - ground[k]) / (cell * ((di != 0 && dj != 0) ? 1.41421356f : 1f)) > steepest)
                    {
                        away[k] = 0;
                        queue.Enqueue(k);
                        break;
                    }
                }
            }
        }

        while (queue.Count > 0)
        {
            int k = queue.Dequeue();
            if (away[k] >= NearCells)
            {
                continue;
            }

            int i = k % columns, j = k / columns;
            for (int dj = -1; dj <= 1; dj++)
            {
                for (int di = -1; di <= 1; di++)
                {
                    int ni = i + di, nj = j + dj;
                    if (ni >= 0 && nj >= 0 && ni < columns && nj < rows && away[nj * columns + ni] > away[k] + 1)
                    {
                        away[nj * columns + ni] = away[k] + 1;
                        queue.Enqueue(nj * columns + ni);
                    }
                }
            }
        }

        int start = Node(bounds, cell, columns, rows, from), goal = Node(bounds, cell, columns, rows, to);
        var cost = new float[columns * rows];
        var came = new int[columns * rows];
        for (int k = 0; k < cost.Length; k++)
        {
            cost[k] = float.MaxValue;
            came[k] = -1;
        }

        var open = new SortedSet<(float, int)>();
        cost[start] = 0f;
        open.Add((Vector2.Distance(Point(bounds, cell, start % columns, start / columns), to), start));
        Vector2 goalPoint = Point(bounds, cell, goal % columns, goal / columns);
        while (open.Count > 0)
        {
            (float _, int current) = open.Min;
            open.Remove(open.Min);
            if (current == goal)
            {
                break;
            }

            int ci = current % columns, cj = current / columns;
            for (int dj = -1; dj <= 1; dj++)
            {
                for (int di = -1; di <= 1; di++)
                {
                    int ni = ci + di, nj = cj + dj;
                    if ((di == 0 && dj == 0) || ni < 0 || nj < 0 || ni >= columns || nj >= rows)
                    {
                        continue;
                    }

                    int next = nj * columns + ni;
                    if (barred != null && next != goal && barred(Point(bounds, cell, ni, nj)))
                    {
                        continue;
                    }

                    float run = cell * ((di != 0 && dj != 0) ? 1.41421356f : 1f);
                    float slope = Mathf.Abs(ground[next] - ground[current]) / run;
                    float total = cost[current] + run * Cost(slope, steepest) * Nearness(away[next]) *
                                  (dearer != null ? Mathf.Max(1f, dearer(Point(bounds, cell, ni, nj))) : 1f);
                    if (total < cost[next])
                    {
                        if (cost[next] < float.MaxValue)
                        {
                            open.Remove((cost[next] + Vector2.Distance(Point(bounds, cell, ni, nj), goalPoint), next));
                        }

                        cost[next] = total;
                        came[next] = current;
                        open.Add((total + Vector2.Distance(Point(bounds, cell, ni, nj), goalPoint), next));
                    }
                }
            }
        }

        if (cost[goal] == float.MaxValue)
        {
            return null;
        }

        var cells = new List<Vector2>();
        for (int k = goal; k >= 0; k = came[k])
        {
            cells.Add(Point(bounds, cell, k % columns, k / columns));
            if (k == start)
            {
                break;
            }
        }

        cells.Reverse();
        cells[0] = from;
        cells[cells.Count - 1] = to;
        return Spaced(cells, spacing);
    }

    // Points about `spacing` apart along a line, its ends kept; each the average of the cells around it, so the stair of grid steps
    // becomes a smooth line.
    private static List<Vector2> Spaced(List<Vector2> line, float spacing)
    {
        var points = new List<Vector2> { line[0] };
        float walked = 0f;
        for (int i = 1; i < line.Count - 1; i++)
        {
            walked += Vector2.Distance(line[i - 1], line[i]);
            if (walked >= spacing)
            {
                int low = Mathf.Max(0, i - 2), high = Mathf.Min(line.Count - 1, i + 2);
                Vector2 sum = Vector2.zero;
                for (int k = low; k <= high; k++)
                {
                    sum += line[k];
                }

                points.Add(sum / (high - low + 1));
                walked = 0f;
            }
        }

        if (Vector2.Distance(points[points.Count - 1], line[line.Count - 1]) < spacing * 0.5f && points.Count > 1)
        {
            points.RemoveAt(points.Count - 1);
        }

        points.Add(line[line.Count - 1]);
        return points;
    }

    private const int NearCells = 4;

    // How much dearer ground is for lying this many cells from a cliff.
    private static float Nearness(int cells) => cells >= NearCells ? 1f : 1f + 3f * (1f - cells / (float)NearCells);

    private static Vector2 Point(Rect bounds, float cell, int i, int j) =>
        new Vector2(Mathf.Min(bounds.xMin + i * cell, bounds.xMax), Mathf.Min(bounds.yMin + j * cell, bounds.yMax));

    private static int Node(Rect bounds, float cell, int columns, int rows, Vector2 point)
    {
        int i = Mathf.Clamp(Mathf.RoundToInt((point.x - bounds.xMin) / cell), 0, columns - 1);
        int j = Mathf.Clamp(Mathf.RoundToInt((point.y - bounds.yMin) / cell), 0, rows - 1);
        return j * columns + i;
    }
}
