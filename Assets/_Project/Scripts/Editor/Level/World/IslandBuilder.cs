using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds an <see cref="IslandFeature"/>: from the level of the lake it stands in (this build's, LakeBuilder.ThisBuild),
/// the ground inside rising from a shore just above the water to its top, outside sloping under the water to the bed;
/// its shore painted and dressed. Registered (ThisBuild) so the lake keeps its grass, trees and bed paint off it.
/// </summary>
public sealed class IslandBuilder : FeatureBuilder
{
    private const float Seal = 0.25f;       // its shore stands this far above the water
    private const float UnderWater = 0.35f; // how steeply it goes down under the water outside its shore

    private readonly IslandFeature island;
    private float level;

    public IslandBuilder(IslandFeature island) : base(island)
    {
        this.island = island;
    }

    /// <summary>The islands prepared in this build (the lake's grass, trees and paint keep off them).</summary>
    public static readonly List<IslandBuilder> ThisBuild = new List<IslandBuilder>();

    public IslandFeature Island => island;

    /// <summary>The water level it rises from (after Prepare; the ground's own lowest point on its outline when it is in
    /// no lake).</summary>
    public float Level => level;

    private Rect bounds;

    /// <summary>True when a point is far enough off it that its shore need not be measured (beyond its outline's box by
    /// more than <paramref name="margin"/> metres).</summary>
    public bool FarFrom(Vector2 xz, float margin) =>
        xz.x < bounds.xMin - margin || xz.x > bounds.xMax + margin || xz.y < bounds.yMin - margin || xz.y > bounds.yMax + margin;

    /// <summary>Metres from its shore (below zero: on the island).</summary>
    public float ShoreDistance(Vector2 xz)
    {
        float d = Line.Nearest(xz, out _, out _);
        return Line.Inside(xz) ? -d : d;
    }

    public override IEnumerable<TerrainLayer> PaintLayers
    {
        get
        {
            if (island.ShoreLayer != null) yield return island.ShoreLayer;
        }
    }

    public override void Prepare(WorldSampler ground)
    {
        base.Prepare(ground);
        ThisBuild.RemoveAll(other => other == null || other.island == null || other.island == island);
        ThisBuild.Add(this);
        bounds = Line.Count > 0 ? Line.FlatBounds(0f) : new Rect();
        level = float.NaN;
        if (Line.Count < 3)
        {
            return;
        }

        Vector2 middle = Vector2.zero;
        foreach (Vector3 p in Line.Points) middle += SplineLine.Flat(p);
        middle /= Line.Count;
        foreach (LakeBuilder lake in LakeBuilder.ThisBuild)
        {
            if (lake.Lake != null && lake.Lake.gameObject.scene == island.gameObject.scene && !lake.Crosses && lake.ShoreDistance(middle) < 0f)
            {
                level = lake.WaterLevel;
                return;
            }
        }

        // In no lake: from the lowest ground on its outline (a hill rising from wherever it is).
        float lowest = float.MaxValue;
        foreach (Vector3 p in Line.Points) lowest = Mathf.Min(lowest, ground.Height(SplineLine.Flat(p)));
        level = lowest - Seal;
    }

    private float Band() => island.Slope + (Seal + 6f) / UnderWater;

    /// <summary>The ground's height at a signed distance from its shore (below zero: on the island), from the ground there.</summary>
    public float Shape(float signed, float ground)
    {
        float profile = signed < 0f
            ? level + Seal + (island.Height - Seal) * Mathf.SmoothStep(0f, 1f, -signed / island.Slope)
            : level + Seal - signed * UnderWater;
        return Mathf.Max(ground, profile);
    }

    public override void Heights(HeightLayer layer)
    {
        if (Line.Count < 3 || float.IsNaN(level))
        {
            return;
        }

        ForArea(layer.Grid, layer.Rect, Band(), (x, y, signed) =>
        {
            float now = layer.Get(x, y);
            float after = Shape(signed, now);
            if (after > now + 1e-4f)
            {
                layer.Set(x, y, after);
            }
        });
    }

    public override void Paint(PaintLayer layer)
    {
        int index = layer.LayerIndex(island.ShoreLayer);
        if (index < 0 || Line.Count < 3)
        {
            return;
        }

        ForArea(layer.Grid, layer.Rect, 3f, (x, y, signed) =>
        {
            if (signed > -2.5f && signed < 1.5f)
            {
                layer.Paint(x, y, index, signed < -1f ? 1f - Mathf.InverseLerp(-1f, -2.5f, signed) : 1f);
            }
        });
    }

    public override void Objects(Transform root, BuildContext context)
    {
        if (Line.Count < 3 || float.IsNaN(level))
        {
            return;
        }

        ScatterAlong(island.Shore, island.ShorePer10m, root, context,
            (s, f) => (Random.NextDouble() < 0.5 ? -1f : 1f) * (0.4f + (float)Random.NextDouble() * 1.6f),
            ground => Line.Inside(SplineLine.Flat(ground)) && ground.y > level + 0.05f);
    }
}
