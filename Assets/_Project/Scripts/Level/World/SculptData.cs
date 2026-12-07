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

    public int Width => width;
    public int Height => height;
    public float Spacing => spacing;
    /// <summary>The grid's first sample in the layer's own space (metres).</summary>
    public Vector2 Corner => corner;
    /// <summary>Changes whenever the sculpting does (for the World Builder's fingerprint).</summary>
    public string ContentHash => contentHash;
    public bool IsEmpty => deltas.Count == 0;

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

    public void Clear() => Set(Vector2.zero, 1f, 0, 0, new float[0]);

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
