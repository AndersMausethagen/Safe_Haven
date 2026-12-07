using System.Collections.Generic;
using UnityEditor;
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

    private const float Steepest = 0.7f; // tan 35°

    /// <summary>The ground's height <paramref name="d"/> metres off the pad (0 on it) from the ground there now.</summary>
    public float Bank(float d, float ground)
    {
        if (d <= 0f)
        {
            return target;
        }

        float t = Mathf.Clamp01(d / piece.Blend);
        return ground >= target
            ? Mathf.Min(ground, Mathf.Max(target + d * Steepest, Mathf.Lerp(target, ground, t)))
            : Mathf.Max(ground, Mathf.Min(target - d * Steepest, Mathf.Lerp(target, ground, t)));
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
                float d = Outside(layer.Grid.World(x, y));
                if (d >= piece.Blend)
                {
                    continue;
                }

                // On the pad the target height; off it a bank no steeper than it must be (35° from the pad's edge where
                // the blend allows, else a straight blend to the ground at its edge), as a lake's bank.
                float now = layer.Get(x, y);
                float bank = Bank(d, now);
                layer.Set(x, y, Mathf.Lerp(now, bank, piece.LevelShare));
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
        // The props already standing (the last build's, in the root the World Builder set aside) are kept, not made again:
        // hand-dressed props, their overrides and their save ids (looted chests, opened doors) stay. They follow the
        // piece when it moved (and settle again); otherwise they are left exactly as they are.
        Transform previous = piece.transform.Find(WorldFeature.GeneratedName + " (previous)");
        GameObject made = null;
        if (previous != null)
        {
            foreach (Transform child in previous)
            {
                if (PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject) == piece.Prefab)
                {
                    made = child.gameObject;
                    break;
                }
            }
        }

        if (made != null)
        {
            Undo.SetTransformParent(made.transform, root, true, "Build World");
            bool handMoved = FeatureEdits.KeptAsItStands("S"); // a Stable Spots hand move of the whole piece stays
            bool moved = Vector3.Distance(made.transform.position, at) > 0.005f || Quaternion.Angle(made.transform.rotation, Yaw) > 0.05f;
            if (!moved || handMoved)
            {
                return;
            }

            Undo.RecordObject(made.transform, "Build World");
            made.transform.SetPositionAndRotation(at, Yaw);
        }
        else
        {
            made = FeatureEdits.PlaceAt("S", piece.Prefab, at, Yaw, piece.Prefab.transform.localScale, root);
        }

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

            Undo.RecordObject(prop, "Build World");
            prop.position = new Vector3(prop.position.x, ground.y + offBase + GroundPlacement.BottomOffset(prop.gameObject), prop.position.z);
        }
    }
}

/// <summary>A set piece's prefab saved or re-imported: the set pieces made of it measure their footprint again (their
/// outline follows) and build again (their fingerprint holds the prefab's dependency hash).</summary>
public sealed class SetPiecePrefabWatcher : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        var paths = new HashSet<string>(System.Array.FindAll(imported, p => p.EndsWith(".prefab", System.StringComparison.OrdinalIgnoreCase)));
        if (paths.Count == 0)
        {
            return;
        }

        EditorApplication.delayCall += () =>
        {
            bool any = false;
            foreach (SetPieceFeature piece in Object.FindObjectsByType<SetPieceFeature>(FindObjectsInactive.Include))
            {
                if (piece.Prefab == null || EditorUtility.IsPersistent(piece) || !paths.Contains(AssetDatabase.GetAssetPath(piece.Prefab)) &&
                    !System.Linq.Enumerable.Any(piece.Variants, v => v != null && paths.Contains(AssetDatabase.GetAssetPath(v))))
                {
                    continue;
                }

                Undo.RecordObject(piece, "Set Piece Prefab Changed");
                piece.Remeasure();
                EditorUtility.SetDirty(piece);
                any = true;
            }

            if (any)
            {
                WorldBuilder.Schedule(0.2);
            }
        };
    }
}
