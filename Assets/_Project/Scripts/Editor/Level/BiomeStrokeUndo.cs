using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One Biome Brush stroke's ground and plants on one terrain tile, for Ctrl+Z, kept as the rectangle it changed
/// (<see cref="PaintUndoStep"/>) in place of the whole terrain. Measured on the Haven (1024² paint of 18 layers, 21 plants,
/// 131 000 trees): the whole record was some 20 MB a stroke, and reading all of it up front 107 ms and 156 MB. So the
/// cells a dab may change are kept as they were the first time the stroke reaches them, in 64² blocks, and the stroke's
/// end records the rectangle round them, before and after. Only the preset's own plants are kept. A stroke that has to
/// add a ground layer or a plant to the terrain records it whole as before (the brush decides; see BiomeBrush.Reach).
/// </summary>
internal sealed class BiomeStrokeUndo
{
    private const int Block = 64;

    private readonly TerrainData data;
    private readonly int[] plants; // the detail layers the stroke may change
    private readonly Dictionary<Vector2Int, float[,,]> ground = new Dictionary<Vector2Int, float[,,]>();
    private readonly Dictionary<Vector2Int, int[][,]> grown = new Dictionary<Vector2Int, int[][,]>();

    public BiomeStrokeUndo(TerrainData data, int[] plants)
    {
        this.data = data;
        this.plants = plants;
    }

    /// <summary>Before a dab: the cells it may change (paint and plant cells, each in its own resolution) kept as they
    /// are, where the stroke has not been yet.</summary>
    public void Touch(RectInt paintCells, RectInt plantCells)
    {
        foreach (Vector2Int block in Blocks(paintCells))
        {
            if (!ground.ContainsKey(block))
            {
                RectInt r = BlockRect(block, data.alphamapWidth, data.alphamapHeight);
                ground[block] = data.GetAlphamaps(r.x, r.y, r.width, r.height);
            }
        }

        if (plants.Length == 0) return;
        foreach (Vector2Int block in Blocks(plantCells))
        {
            if (!grown.ContainsKey(block))
            {
                RectInt r = BlockRect(block, data.detailWidth, data.detailHeight);
                var layers = new int[plants.Length][,];
                for (int i = 0; i < plants.Length; i++) layers[i] = data.GetDetailLayer(r.x, r.y, r.width, r.height, plants[i]);
                grown[block] = layers;
            }
        }
    }

    /// <summary>Bytes kept so far (for tests and the cap).</summary>
    public long Kept
    {
        get
        {
            long bytes = 0;
            foreach (float[,,] each in ground.Values) bytes += each.Length * sizeof(float);
            foreach (int[][,] each in grown.Values) foreach (int[,] layer in each) bytes += layer.Length * sizeof(int);
            return bytes;
        }
    }

    /// <summary>At the stroke's end: one undo step for what it changed here (nothing when it touched nothing).</summary>
    public void Record(string name)
    {
        if (ground.Count == 0 && grown.Count == 0) return;
        float[,,] paintBefore = null, paintAfter = null;
        RectInt paintArea = default;
        if (ground.Count > 0)
        {
            paintArea = Bounds(ground.Keys, data.alphamapWidth, data.alphamapHeight);
            paintAfter = data.GetAlphamaps(paintArea.x, paintArea.y, paintArea.width, paintArea.height);
            paintBefore = (float[,,])paintAfter.Clone(); // where the stroke never reached, before is as it is now
            foreach (KeyValuePair<Vector2Int, float[,,]> kept in ground)
            {
                RectInt r = BlockRect(kept.Key, data.alphamapWidth, data.alphamapHeight);
                int layers = Mathf.Min(kept.Value.GetLength(2), paintBefore.GetLength(2));
                for (int y = 0; y < r.height; y++)
                    for (int x = 0; x < r.width; x++)
                        for (int l = 0; l < layers; l++)
                            paintBefore[r.y - paintArea.y + y, r.x - paintArea.x + x, l] = kept.Value[y, x, l];
            }
        }

        int[][,] plantsBefore = null, plantsAfter = null;
        RectInt plantArea = default;
        if (grown.Count > 0)
        {
            plantArea = Bounds(grown.Keys, data.detailWidth, data.detailHeight);
            plantsAfter = new int[plants.Length][,];
            plantsBefore = new int[plants.Length][,];
            for (int i = 0; i < plants.Length; i++)
            {
                plantsAfter[i] = data.GetDetailLayer(plantArea.x, plantArea.y, plantArea.width, plantArea.height, plants[i]);
                plantsBefore[i] = (int[,])plantsAfter[i].Clone();
            }

            foreach (KeyValuePair<Vector2Int, int[][,]> kept in grown)
            {
                RectInt r = BlockRect(kept.Key, data.detailWidth, data.detailHeight);
                for (int i = 0; i < plants.Length; i++)
                    for (int y = 0; y < r.height; y++)
                        for (int x = 0; x < r.width; x++)
                            plantsBefore[i][r.y - plantArea.y + y, r.x - plantArea.x + x] = kept.Value[i][y, x];
            }
        }

        PaintUndoStep.Record(data, paintArea, paintBefore, paintAfter, plantArea, grown.Count > 0 ? plants : null, plantsBefore, plantsAfter, name);
        ground.Clear();
        grown.Clear();
    }

    private static IEnumerable<Vector2Int> Blocks(RectInt cells)
    {
        if (cells.width <= 0 || cells.height <= 0) yield break;
        for (int by = cells.yMin / Block; by <= (cells.yMax - 1) / Block; by++)
            for (int bx = cells.xMin / Block; bx <= (cells.xMax - 1) / Block; bx++)
                yield return new Vector2Int(bx, by);
    }

    private static RectInt BlockRect(Vector2Int block, int width, int height)
    {
        int x = block.x * Block, y = block.y * Block;
        return new RectInt(x, y, Mathf.Min(Block, width - x), Mathf.Min(Block, height - y));
    }

    private static RectInt Bounds(IEnumerable<Vector2Int> blocks, int width, int height)
    {
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = 0, y1 = 0;
        foreach (Vector2Int block in blocks)
        {
            RectInt r = BlockRect(block, width, height);
            x0 = Mathf.Min(x0, r.xMin);
            y0 = Mathf.Min(y0, r.yMin);
            x1 = Mathf.Max(x1, r.xMax);
            y1 = Mathf.Max(y1, r.yMax);
        }

        return new RectInt(x0, y0, x1 - x0, y1 - y0);
    }
}
