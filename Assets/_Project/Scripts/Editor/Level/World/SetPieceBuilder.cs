using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds a <see cref="SetPieceFeature"/>: the ground under its pad levelled (to the middle height of the ground there,
/// or the object's own) and blended back over its blend width, its paint, grass and trees cleared, then the prefab placed
/// on the pad (turned by the object's yaw) with each top-level prop that stands on the ground in the prefab set down on
/// the ground under it.
/// </summary>
public sealed class SetPieceBuilder : FeatureBuilder
{
    private readonly SetPieceFeature piece;
    private float target;

    public SetPieceBuilder(SetPieceFeature piece) : base(piece)
    {
        this.piece = piece;
    }

    /// <summary>The height (World Y) the pad is levelled to, after Prepare.</summary>
    public float Target => target;

    public override IEnumerable<TerrainLayer> PaintLayers
    {
        get
        {
            if (piece.Paint != null) yield return piece.Paint;
        }
    }

    public override void Prepare(WorldSampler ground)
    {
        base.Prepare(ground);
        target = piece.transform.position.y;
        if (!piece.SitOnGround)
        {
            return;
        }

        // The middle (median) height of the ground under the pad: a mound or a hollow at one corner does not lift or
        // sink the whole piece.
        var heights = new List<float>();
        Rect pad = Pad();
        for (int i = 0; i < 7; i++)
        {
            for (int j = 0; j < 7; j++)
            {
                Vector2 local = new Vector2(Mathf.Lerp(pad.xMin, pad.xMax, i / 6f), Mathf.Lerp(pad.yMin, pad.yMax, j / 6f));
                heights.Add(ground.Height(ToWorld(local)));
            }
        }

        heights.Sort();
        target = heights[heights.Count / 2];
    }

    // The pad in metres round the object (its scale on the ground applied), turned with it by its yaw.
    private Rect Pad()
    {
        Rect pad = piece.Pad;
        Vector3 s = piece.transform.lossyScale;
        return Rect.MinMaxRect(pad.xMin * Mathf.Abs(s.x), pad.yMin * Mathf.Abs(s.z), pad.xMax * Mathf.Abs(s.x), pad.yMax * Mathf.Abs(s.z));
    }

    private Quaternion Yaw => Quaternion.Euler(0f, piece.transform.eulerAngles.y, 0f);

    private Vector2 ToWorld(Vector2 local)
    {
        Vector3 w = piece.transform.position + Yaw * new Vector3(local.x, 0f, local.y);
        return new Vector2(w.x, w.z);
    }

    /// <summary>Metres from a world point (x, z) out to the pad's edge (0 on or inside it).</summary>
    public float Outside(Vector2 world)
    {
        Vector3 local = Quaternion.Inverse(Yaw) * new Vector3(world.x - piece.transform.position.x, 0f, world.y - piece.transform.position.z);
        Rect pad = Pad();
        float dx = Mathf.Max(pad.xMin - local.x, 0f, local.x - pad.xMax);
        float dz = Mathf.Max(pad.yMin - local.z, 0f, local.z - pad.yMax);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>How much of the levelled height a point takes (1 on the pad, fading to 0 at the blend's edge).</summary>
    public float Weight(Vector2 world)
    {
        float d = Outside(world);
        return d <= 0f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, d / piece.Blend);
    }

    private RectInt Cells(TerrainGrid grid)
    {
        Bounds b = Feature.WorldBounds();
        return grid.Cells(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z));
    }

    public override void Heights(HeightLayer layer)
    {
        if (piece.LevelShare <= 0f)
        {
            return;
        }

        RectInt cells = Cells(layer.Grid);
        for (int y = Mathf.Max(cells.yMin, layer.Rect.yMin); y < Mathf.Min(cells.yMax, layer.Rect.yMax); y++)
        {
            for (int x = Mathf.Max(cells.xMin, layer.Rect.xMin); x < Mathf.Min(cells.xMax, layer.Rect.xMax); x++)
            {
                float w = Weight(layer.Grid.World(x, y)) * piece.LevelShare;
                if (w > 0f)
                {
                    float now = layer.Get(x, y);
                    layer.Set(x, y, Mathf.Lerp(now, target, w));
                }
            }
        }
    }

    public override void Paint(PaintLayer layer)
    {
        int index = layer.LayerIndex(piece.Paint);
        if (index < 0)
        {
            return;
        }

        RectInt cells = Cells(layer.Grid);
        for (int y = Mathf.Max(cells.yMin, layer.Rect.yMin); y < Mathf.Min(cells.yMax, layer.Rect.yMax); y++)
        {
            for (int x = Mathf.Max(cells.xMin, layer.Rect.xMin); x < Mathf.Min(cells.xMax, layer.Rect.xMax); x++)
            {
                float d = Outside(layer.Grid.World(x, y));
                if (d < 1.5f)
                {
                    layer.Paint(x, y, index, 1f - d / 1.5f);
                }
            }
        }
    }

    public override void ClearDetails(ClearLayer layer)
    {
        if (!piece.ClearGrass)
        {
            return;
        }

        RectInt cells = Cells(layer.Grid);
        for (int y = Mathf.Max(cells.yMin, layer.Rect.yMin); y < Mathf.Min(cells.yMax, layer.Rect.yMax); y++)
        {
            for (int x = Mathf.Max(cells.xMin, layer.Rect.xMin); x < Mathf.Min(cells.xMax, layer.Rect.xMax); x++)
            {
                if (Outside(layer.Grid.World(x, y)) < 0.3f)
                {
                    layer.Clear[layer.IndexOf(x, y)] = true;
                }
            }
        }
    }

    public override bool ClearsTree(Vector2 xz) => piece.RemoveTrees && Outside(xz) < 1f;

    public override float EdgeDistance(Vector2 xz) => Outside(xz);

    public override void Objects(Transform root, BuildContext context)
    {
        if (piece.Prefab == null)
        {
            return;
        }

        Vector3 at = new Vector3(piece.transform.position.x, target, piece.transform.position.z);
        GameObject made = FeatureEdits.PlaceAt("S", piece.Prefab, at, Yaw, piece.Prefab.transform.localScale, root);
        if (made == null || !piece.SettleProps)
        {
            return;
        }

        // Each top-level prop the prefab stands on its ground (its bottom within 0.3 m of the prefab's base) is set down
        // on the ground under it, keeping how far it was off the base; props raised on purpose (on a table, a cart) stay.
        foreach (Transform prop in made.transform)
        {
            if (prop.GetComponentInChildren<Renderer>() == null)
            {
                continue;
            }

            float bottom = prop.position.y - GroundPlacement.BottomOffset(prop.gameObject);
            float offBase = bottom - at.y;
            if (Mathf.Abs(offBase) > 0.3f || !WorldGround.TryGround(new Vector2(prop.position.x, prop.position.z), out Vector3 ground, out _))
            {
                continue;
            }

            prop.position = new Vector3(prop.position.x, ground.y + offBase + GroundPlacement.BottomOffset(prop.gameObject), prop.position.z);
        }
    }
}
