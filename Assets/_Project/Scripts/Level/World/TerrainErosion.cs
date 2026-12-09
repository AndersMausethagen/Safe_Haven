using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>How a stretch of ground wears: rain droplets that carry soil downhill (hydraulic, after Beyer's droplet model)
/// and slopes too steep to stand that slump (thermal). Shared by the World Builder's Erosion feature and anything else
/// that shapes ground (plain data, no Unity objects).</summary>
[Serializable]
public sealed class ErosionSettings
{
    [Tooltip("Raindrops per cell of the grid: more wears the ground deeper and joins runnels into gullies (and takes longer).")]
    [Range(0.05f, 4f)] public float rain = 1.2f;
    [Tooltip("How far a drop runs (steps of about a cell): longer cuts longer gullies.")]
    [Range(8, 120)] public int dropLife = 40;
    [Tooltip("How much a drop keeps going its own way (0 follows the slope at once, more: wider, smoother bends).")]
    [Range(0f, 0.6f)] public float inertia = 0.08f;
    [Tooltip("How much soil running water can carry: more digs deeper gullies and builds bigger fans.")]
    [Range(0.2f, 12f)] public float capacity = 1f;
    [Tooltip("How fast a drop picks soil up.")]
    [Range(0.01f, 1f)] public float erode = 0.3f;
    [Tooltip("How fast a drop drops soil it can't carry (fans and flats at the foot of slopes).")]
    [Range(0.01f, 1f)] public float deposit = 0.3f;
    [Tooltip("How fast a drop dries up: more keeps the wear near where the rain fell.")]
    [Range(0f, 0.2f)] public float evaporate = 0.02f;
    [Tooltip("Metres round a drop it wears away: wider gives broader, softer gullies.")]
    [Range(0.5f, 8f)] public float width = 2f;
    [Tooltip("Steepest slope (degrees) loose ground keeps; steeper slumps (thermal erosion). 90: none.")]
    [Range(20f, 90f)] public float slump = 50f;
    [Tooltip("Passes of slumping after the rain.")]
    [Range(0, 20)] public int slumpPasses = 4;

    /// <summary>The settings as text, for a fingerprint or a cache key.</summary>
    public string Key() =>
        $"{rain:0.###}|{dropLife}|{inertia:0.###}|{capacity:0.###}|{erode:0.###}|{deposit:0.###}|{evaporate:0.###}|{width:0.###}|{slump:0.#}|{slumpPasses}";
}

/// <summary>
/// Erodes a height grid (metres, row by row, <c>width</c> across) in place. Deterministic: the same heights, settings and
/// seed always give the same ground, so a rebuild changes nothing. Works in cell units (heights divided by the spacing)
/// so slopes are true whatever the grid's spacing.
/// </summary>
public static class TerrainErosion
{
    private const float Gravity = 4f;
    private const float MinCapacity = 0.01f;
    private const float StartSpeed = 1f;
    private const float StartWater = 1f;
    private const float MaxBrushCells = 6f;
    private const float MaxSpeed = 8f; // cells a step: a drop in a deep cut must not gather speed (and digging power) without end

    /// <summary>Rains on the grid and lets it slump. <paramref name="cells"/> holds width × height heights in metres,
    /// <paramref name="spacing"/> metres apart. Returns how many drops fell.</summary>
    public static int Erode(float[] cells, int width, int height, float spacing, ErosionSettings settings, int seed)
    {
        if (cells == null || width < 4 || height < 4 || cells.Length < width * height || spacing <= 0f || settings == null)
        {
            return 0;
        }

        float inverse = 1f / spacing;
        for (int i = 0; i < width * height; i++) cells[i] *= inverse; // to cell units

        // Per cell, not per square metre: the same look at any grid spacing (Detail).
        int drops = Mathf.Clamp(Mathf.RoundToInt(settings.rain * (width - 1) * (height - 1)), 0, 4_000_000);
        // At most 6 cells round a drop: a fine grid with a wide drop would cost far more for little more look.
        Rain(cells, width, height, settings, Mathf.Clamp(settings.width * inverse, 0.5f, MaxBrushCells), drops, seed);
        if (settings.slump < 89.9f && settings.slumpPasses > 0)
        {
            Slump(cells, width, height, Mathf.Tan(settings.slump * Mathf.Deg2Rad), settings.slumpPasses);
        }

        for (int i = 0; i < width * height; i++) cells[i] *= spacing;
        return drops;
    }

    private static void Rain(float[] h, int width, int height, ErosionSettings s, float radius, int drops, int seed)
    {
        var random = new System.Random(seed);
        int reach = Mathf.CeilToInt(radius);
        var offsets = new List<(int X, int Y, float W)>();
        for (int dy = -reach; dy <= reach; dy++)
        {
            for (int dx = -reach; dx <= reach; dx++)
            {
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                if (distance < radius) offsets.Add((dx, dy, 1f - distance / radius));
            }
        }

        int count = offsets.Count;
        var brushX = new int[count];
        var brushY = new int[count];
        var brushW = new float[count];
        float whole = 0f;
        for (int b = 0; b < count; b++)
        {
            (brushX[b], brushY[b], brushW[b]) = offsets[b];
            whole += brushW[b];
        }

        int life = Mathf.Max(1, s.dropLife);
        float inertia = Mathf.Clamp01(s.inertia);
        for (int d = 0; d < drops; d++)
        {
            // Never on the last row or column (a float rounding up to it would read past the grid).
            float x = Mathf.Min((float)(random.NextDouble() * (width - 1)), width - 1.001f);
            float y = Mathf.Min((float)(random.NextDouble() * (height - 1)), height - 1.001f);
            float dirX = 0f, dirY = 0f, speed = StartSpeed, water = StartWater, sediment = 0f;
            for (int step = 0; step < life; step++)
            {
                int nodeX = (int)x, nodeY = (int)y;
                float fx = x - nodeX, fy = y - nodeY;
                float here = Sample(h, width, x, y, out float gradX, out float gradY);

                dirX = dirX * inertia - gradX * (1f - inertia);
                dirY = dirY * inertia - gradY * (1f - inertia);
                float length = Mathf.Sqrt(dirX * dirX + dirY * dirY);
                if (length < 1e-6f)
                {
                    Lay(h, width, nodeX, nodeY, fx, fy, sediment); // a flat or a pit: it soaks in and leaves what it carried
                    break;
                }

                dirX /= length;
                dirY /= length;
                x += dirX;
                y += dirY;
                if (x < 0f || y < 0f || x >= width - 1 || y >= height - 1)
                {
                    break; // ran off the grid: what it carries leaves with it
                }

                float there = Sample(h, width, x, y, out _, out _);
                float fall = there - here; // negative: downhill
                float carry = Mathf.Max(-fall * speed * water * s.capacity, MinCapacity);
                if (sediment > carry || fall > 0f)
                {
                    // Uphill (fill the pit it is in, no higher than the rise) or carrying too much: lay soil down.
                    float amount = fall > 0f ? Mathf.Min(fall, sediment) : (sediment - carry) * s.deposit;
                    sediment -= amount;
                    Lay(h, width, nodeX, nodeY, fx, fy, amount);
                }
                else
                {
                    // Downhill with room to carry: wear the ground round it, never deeper than the drop fell, and no cell
                    // below where it landed (wearing the cut it falls into as well dug pits without end).
                    float amount = Mathf.Min((carry - sediment) * s.erode, -fall);
                    bool inside = nodeX >= reach && nodeY >= reach && nodeX < width - reach && nodeY < height - reach;
                    float total = whole;
                    if (!inside)
                    {
                        total = 0f;
                        for (int b = 0; b < count; b++)
                        {
                            int bx = nodeX + brushX[b], by = nodeY + brushY[b];
                            if (bx >= 0 && by >= 0 && bx < width && by < height) total += brushW[b];
                        }
                    }

                    float taken = 0f;
                    for (int b = 0; b < count; b++)
                    {
                        int bx = nodeX + brushX[b], by = nodeY + brushY[b];
                        if (!inside && (bx < 0 || by < 0 || bx >= width || by >= height)) continue;
                        int cell = by * width + bx;
                        float take = Mathf.Min(amount * brushW[b] / total, h[cell] - there);
                        if (take <= 0f) continue;
                        h[cell] -= take;
                        taken += take;
                    }

                    sediment += taken;
                }

                speed = Mathf.Min(MaxSpeed, Mathf.Sqrt(Mathf.Max(0f, speed * speed - fall * Gravity))); // faster downhill
                water *= 1f - s.evaporate;
            }
        }
    }

    // Soil laid at a point, shared over the four cells round it.
    private static void Lay(float[] h, int width, int nodeX, int nodeY, float fx, float fy, float amount)
    {
        h[nodeY * width + nodeX] += amount * (1f - fx) * (1f - fy);
        h[nodeY * width + nodeX + 1] += amount * fx * (1f - fy);
        h[(nodeY + 1) * width + nodeX] += amount * (1f - fx) * fy;
        h[(nodeY + 1) * width + nodeX + 1] += amount * fx * fy;
    }

    // Bilinear height and slope at a point (cell units).
    private static float Sample(float[] h, int width, float x, float y, out float gradX, out float gradY)
    {
        int cx = (int)x, cy = (int)y;
        float fx = x - cx, fy = y - cy;
        int i = cy * width + cx;
        float nw = h[i], ne = h[i + 1], sw = h[i + width], se = h[i + width + 1];
        gradX = (ne - nw) * (1f - fy) + (se - sw) * fy;
        gradY = (sw - nw) * (1f - fx) + (se - ne) * fx;
        return nw * (1f - fx) * (1f - fy) + ne * fx * (1f - fy) + sw * (1f - fx) * fy + se * fx * fy;
    }

    // Slopes steeper than `talus` (rise per cell) slump: half the excess moves to each lower neighbour, shared by how
    // much lower each is. Double-buffered, so the result doesn't depend on the order cells are visited.
    private static void Slump(float[] h, int width, int height, float talus, int passes)
    {
        var change = new float[h.Length];
        int[] ox = { 1, -1, 0, 0, 1, 1, -1, -1 };
        int[] oy = { 0, 0, 1, -1, 1, -1, 1, -1 };
        float[] reach = { 1f, 1f, 1f, 1f, 1.41421356f, 1.41421356f, 1.41421356f, 1.41421356f };
        var excess = new float[8];
        for (int pass = 0; pass < passes; pass++)
        {
            Array.Clear(change, 0, change.Length);
            for (int y = 1; y < height - 1; y++)
            {
                for (int x = 1; x < width - 1; x++)
                {
                    int i = y * width + x;
                    float sum = 0f, most = 0f;
                    for (int n = 0; n < 8; n++)
                    {
                        float over = h[i] - h[(y + oy[n]) * width + x + ox[n]] - talus * reach[n];
                        excess[n] = over > 0f ? over : 0f;
                        sum += excess[n];
                        most = Mathf.Max(most, excess[n]);
                    }

                    if (sum <= 0f)
                    {
                        continue;
                    }

                    float move = most * 0.125f; // an eighth of the steepest excess a pass (a pit fed by all 8 neighbours): settles over the passes
                    for (int n = 0; n < 8; n++)
                    {
                        if (excess[n] <= 0f) continue;
                        float part = move * excess[n] / sum;
                        change[i] -= part;
                        change[(y + oy[n]) * width + x + ox[n]] += part;
                    }
                }
            }

            for (int i = 0; i < h.Length; i++) h[i] += change[i];
        }
    }
}
