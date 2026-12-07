using System.Collections.Generic;
using UnityEngine;

/// <summary>Builds a <see cref="StampFeature"/>: its shape into the terrain heights under its footprint (turned and
/// sized with its object), blended with the ground as it is, and its paint layer where it shapes.</summary>
public sealed class StampBuilder : FeatureBuilder
{
    private readonly StampFeature stamp;

    public StampBuilder(StampFeature stamp) : base(stamp)
    {
        this.stamp = stamp;
    }

    public override IEnumerable<TerrainLayer> PaintLayers
    {
        get
        {
            if (stamp.Paint != null) yield return stamp.Paint;
        }
    }

    /// <summary>The stamp at a world point: its height share and fade weight (both 0 outside the footprint).</summary>
    public (float Share, float Weight) At(Vector2 world)
    {
        Vector3 local = stamp.transform.InverseTransformPoint(new Vector3(world.x, stamp.transform.position.y, world.y));
        float x = local.x / Mathf.Max(0.5f, stamp.Size.x * 0.5f), z = local.z / Mathf.Max(0.5f, stamp.Size.y * 0.5f);
        return stamp.Sample(x, z);
    }

    /// <summary>The ground's new height at a point from its height now (the blend), for the build and the drag preview.</summary>
    public static float Blend(StampFeature stamp, float ground, float share, float weight)
    {
        if (weight <= 0f)
        {
            return ground;
        }

        float rise = stamp.Height * stamp.transform.lossyScale.y * share;
        float top = stamp.transform.position.y + rise;
        float target = stamp.Mode switch
        {
            StampFeature.Blend.Add => ground + rise,
            StampFeature.Blend.Raise => Mathf.Max(ground, top),
            StampFeature.Blend.Lower => Mathf.Min(ground, top),
            _ => top,
        };
        return Mathf.Lerp(ground, target, weight);
    }

    public override void Heights(HeightLayer layer)
    {
        RectInt cells = layer.Grid.Cells(FootprintRect());
        for (int y = Mathf.Max(cells.yMin, layer.Rect.yMin); y < Mathf.Min(cells.yMax, layer.Rect.yMax); y++)
        {
            for (int x = Mathf.Max(cells.xMin, layer.Rect.xMin); x < Mathf.Min(cells.xMax, layer.Rect.xMax); x++)
            {
                (float share, float weight) = At(layer.Grid.World(x, y));
                if (weight <= 0f)
                {
                    continue;
                }

                float h = layer.Get(x, y);
                float after = Blend(stamp, h, share, weight);
                if (!Mathf.Approximately(after, h))
                {
                    layer.Set(x, y, after);
                }
            }
        }
    }

    public override void Paint(PaintLayer layer)
    {
        int index = layer.LayerIndex(stamp.Paint);
        if (index < 0)
        {
            return;
        }

        RectInt cells = layer.Grid.Cells(FootprintRect());
        for (int y = Mathf.Max(cells.yMin, layer.Rect.yMin); y < Mathf.Min(cells.yMax, layer.Rect.yMax); y++)
        {
            for (int x = Mathf.Max(cells.xMin, layer.Rect.xMin); x < Mathf.Min(cells.xMax, layer.Rect.xMax); x++)
            {
                (_, float weight) = At(layer.Grid.World(x, y));
                if (weight > 0f)
                {
                    layer.Paint(x, y, index, weight);
                }
            }
        }
    }

    /// <summary>The footprint's box on the ground (world x, z).</summary>
    public Rect FootprintRect()
    {
        Bounds b = Feature.WorldBounds();
        return Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
    }
}
