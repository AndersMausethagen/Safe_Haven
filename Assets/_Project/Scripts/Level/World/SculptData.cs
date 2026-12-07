using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The hand sculpting a <see cref="SculptLayerFeature"/> keeps: height changes (metres) on a square grid in the layer's
/// own space (x, z from its footprint's corner), so the sculpting moves, turns and sizes with the layer. Written by its
/// Inspector's Keep (WorldTools: SculptSession), read by the World Builder.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/World/Sculpt Data", fileName = "Sculpt Data")]
public sealed class SculptData : ScriptableObject
{
    [SerializeField] private int width;
    [SerializeField] private int height;
    [SerializeField] private float spacing = 1f;
    [SerializeField] private Vector2 corner;
    [SerializeField] private List<float> deltas = new List<float>();
    [SerializeField] private string contentHash = "";

    // Paint: for each sample of a second grid (as fine as the terrain's paint), the weight each of paintLayers was painted
    // to there, or -2 for a layer left as it was (it gives way in proportion). Row by row, layers innermost.
    [SerializeField] private List<TerrainLayer> paintLayers = new List<TerrainLayer>();
    [SerializeField] private int paintWidth;
    [SerializeField] private int paintHeight;
    [SerializeField] private float paintSpacing = 1f;
    [SerializeField] private Vector2 paintCorner;
    [SerializeField] private List<float> paint = new List<float>();
    [SerializeField] private string paintHash = "";

    public IReadOnlyList<TerrainLayer> PaintLayers => paintLayers;
    public bool HasPaint => paint.Count > 0;
    public float PaintSpacing => paintSpacing;
    public int PaintWidth => paintWidth;
    public int PaintHeight => paintHeight;
    public Vector2 PaintCorner => paintCorner;

    /// <summary>Replaces the paint grid: per sample the weights <paramref name="layers"/> were painted to (-2: left as it was).</summary>
    public void SetPaint(List<TerrainLayer> layers, Vector2 gridCorner, float gridSpacing, int columns, int rows, float[] weights)
    {
        paintLayers = new List<TerrainLayer>(layers);
        paintCorner = gridCorner;
        paintSpacing = Mathf.Max(0.05f, gridSpacing);
        paintWidth = columns;
        paintHeight = rows;
        paint = new List<float>(weights);
        var bytes = new byte[weights.Length * 4];
        System.Buffer.BlockCopy(weights, 0, bytes, 0, bytes.Length);
        paintHash = Hash128.Compute(bytes).ToString() + $"{paintCorner}{paintSpacing}{paintWidth}x{paintHeight}{paintLayers.Count}";
    }

    /// <summary>The weights painted at a point of the layer's own space (nearest sample), into <paramref name="weights"/>
    /// (one per PaintLayers, -2 for a layer not painted there); false where nothing was painted.</summary>
    public bool PaintAt(Vector2 local, float[] weights)
    {
        if (paint.Count == 0)
        {
            return false;
        }

        int x = Mathf.RoundToInt((local.x - paintCorner.x) / paintSpacing), z = Mathf.RoundToInt((local.y - paintCorner.y) / paintSpacing);
        if (x < 0 || z < 0 || x >= paintWidth || z >= paintHeight)
        {
            return false;
        }

        int at = (z * paintWidth + x) * paintLayers.Count;
        bool any = false;
        for (int l = 0; l < paintLayers.Count; l++)
        {
            weights[l] = paint[at + l];
            any |= weights[l] >= 0f;
        }

        return any; // a sample with no layer painted (all -2) was not painted
    }

    public int Width => width;
    public int Height => height;
    public float Spacing => spacing;
    /// <summary>The grid's first sample in the layer's own space (metres).</summary>
    public Vector2 Corner => corner;
    /// <summary>Changes whenever the sculpting does (for the World Builder's fingerprint).</summary>
    public string ContentHash => contentHash + paintHash;
    public bool IsEmpty => deltas.Count == 0 && paint.Count == 0;
    public bool HasHeights => deltas.Count > 0;

    /// <summary>Replaces the grid (metres of change per sample, row by row from the corner).</summary>
    public void Set(Vector2 gridCorner, float gridSpacing, int columns, int rows, float[] values)
    {
        corner = gridCorner;
        spacing = Mathf.Max(0.05f, gridSpacing);
        width = columns;
        height = rows;
        deltas = new List<float>(values);
        var bytes = new byte[values.Length * 4];
        System.Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
        contentHash = Hash128.Compute(bytes).ToString() + $"{corner}{spacing}{width}x{height}";
    }

    public void Clear()
    {
        Set(Vector2.zero, 1f, 0, 0, new float[0]);
        ClearPaint();
    }

    public void ClearHeights() => Set(Vector2.zero, 1f, 0, 0, new float[0]);

    public void ClearPaint() => SetPaint(new List<TerrainLayer>(), Vector2.zero, 1f, 0, 0, new float[0]);

    /// <summary>The change at a point of the layer's own space (bilinear; 0 off the grid).</summary>
    public float At(Vector2 local)
    {
        if (deltas.Count == 0)
        {
            return 0f;
        }

        float gx = (local.x - corner.x) / spacing, gz = (local.y - corner.y) / spacing;
        if (gx < 0f || gz < 0f || gx > width - 1 || gz > height - 1)
        {
            return 0f;
        }

        int x0 = Mathf.Min((int)gx, width - 2 < 0 ? 0 : width - 2), z0 = Mathf.Min((int)gz, height - 2 < 0 ? 0 : height - 2);
        int x1 = Mathf.Min(x0 + 1, width - 1), z1 = Mathf.Min(z0 + 1, height - 1);
        float fx = gx - x0, fz = gz - z0;
        float a = deltas[z0 * width + x0], b = deltas[z0 * width + x1], c = deltas[z1 * width + x0], d = deltas[z1 * width + x1];
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
    }
}
