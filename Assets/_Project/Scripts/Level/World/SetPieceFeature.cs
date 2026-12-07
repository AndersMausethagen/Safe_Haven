using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// A set piece (World Tools research: Unreal's packed level instances with a landscape patch under them): a prefab of
/// props (a camp, a ruin, one of the Haven's dressed places) placed as one, with the ground under its footprint levelled
/// and blended back into the land round it, the grass and trees there cleared, and each top-level prop settled on the
/// ground. Moved, turned and sized with the normal tools; its outline (kept by itself, from the prefab's meshes) is the
/// footprint the World Builder reads.
/// </summary>
public sealed class SetPieceFeature : WorldFeature
{
    [Tooltip("The props, as one prefab.")]
    [SerializeField] private GameObject prefab;
    [Tooltip("Other looks of the same place (a camp burnt or whole, a ruin more or less fallen): the seed picks one of " +
             "these and the prefab above, so copies of a set piece need not all look alike.")]
    [SerializeField] private System.Collections.Generic.List<GameObject> variants = new System.Collections.Generic.List<GameObject>();
    [Tooltip("The look it shows (the prefab or one of its variants): changed only by Re-roll, so adding a variant or " +
             "changing the seed never swaps a dressed set piece for another.")]
    [SerializeField, HideInInspector] private GameObject picked;
    [Tooltip("How fully the ground under the footprint is levelled (1 flat, 0 left as it is).")]
    [SerializeField, Range(0f, 1f)] private float level = 1f;
    [Tooltip("Metres of level ground kept round the props' own footprint.")]
    [SerializeField, Min(0f)] private float padding = 1f;
    [Tooltip("Metres outside that over which the ground blends back into the land.")]
    [SerializeField, Min(0.5f)] private float blend = 5f;
    [Tooltip("Level the ground to the middle height of the ground under it (on), or to this object's own height (off).")]
    [SerializeField] private bool sitOnGround = true;
    [Tooltip("Set each top-level prop down on the ground under it (where the ground is not fully level).")]
    [SerializeField] private bool settleProps = true;
    [Tooltip("Ground layer painted under the footprint (empty: none).")]
    [SerializeField] private TerrainLayer paint;
    [SerializeField] private bool clearGrass = true;
    [SerializeField] private bool removeTrees = true;
    [Tooltip("The props' footprint in this object's space (x, z), measured from the prefab's meshes.")]
    [SerializeField, HideInInspector] private Rect footprint = new Rect(-4f, -4f, 8f, 8f);

    /// <summary>The prefab it places: the look picked (Re-roll), else its own.</summary>
    public GameObject Prefab => picked != null && (picked == prefab || variants.Contains(picked)) ? picked : prefab;

    /// <summary>Picks another of its looks (never the one it shows when it has others). True when the look changed.</summary>
    public bool Reroll(System.Random random)
    {
        var looks = new System.Collections.Generic.List<GameObject> { prefab };
        looks.AddRange(variants);
        looks.RemoveAll(look => look == null || look == Prefab);
        if (looks.Count == 0)
        {
            return false;
        }

        picked = looks[random.Next(looks.Count)];
        footprint = Measure(Prefab);
        KeepOutline();
        return true;
    }

    public System.Collections.Generic.IReadOnlyList<GameObject> Variants => variants;
    public float LevelShare => level;
    public float Padding => padding;
    public float Blend => blend;
    public bool SitOnGround => sitOnGround;
    public bool SettleProps => settleProps;
    public TerrainLayer Paint => paint;
    public bool ClearGrass => clearGrass;
    public bool RemoveTrees => removeTrees;
    /// <summary>The levelled area (footprint and padding) in this object's space.</summary>
    public Rect Pad => new Rect(footprint.x - padding, footprint.y - padding, footprint.width + padding * 2f, footprint.height + padding * 2f);

    public override float Reach => blend;
    public override bool IsArea => true;

    /// <summary>After stamps and cliffs, before paths: a road runs over its levelled ground.</summary>
    protected override int DefaultOrder => 5;

    /// <summary>Sets up a new set piece of this prefab (its footprint measured).</summary>
    public void Configure(GameObject props)
    {
        prefab = props;
        footprint = Measure(Prefab);
        KeepOutline();
    }

    /// <summary>The prefab's meshes' footprint (x, z) in its own space, at its own scale (the first LOD of each group).</summary>
    public static Rect Measure(GameObject props)
    {
        if (props == null)
        {
            return new Rect(-4f, -4f, 8f, 8f);
        }

        Matrix4x4 toRoot = Matrix4x4.Scale(props.transform.localScale) * props.transform.worldToLocalMatrix;
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        // What shows: enabled renderers on active objects, and of a LOD group only its first level (collider proxies,
        // hidden variants and helper quads, and the coarser LODs, left out).
        var shown = new System.Collections.Generic.HashSet<Renderer>();
        var inGroups = new System.Collections.Generic.HashSet<Renderer>();
        foreach (LODGroup group in props.GetComponentsInChildren<LODGroup>(true))
        {
            LOD[] lods = group.GetLODs();
            for (int l = 0; l < lods.Length; l++)
            {
                foreach (Renderer r in lods[l].renderers)
                {
                    if (r == null) continue;
                    inGroups.Add(r);
                    if (l == 0) shown.Add(r);
                }
            }
        }

        foreach (Renderer r in props.GetComponentsInChildren<Renderer>(true))
        {
            if (!inGroups.Contains(r)) shown.Add(r);
        }

        foreach (Renderer renderer in shown)
        {
            if (!renderer.enabled || !ActiveInPrefab(renderer.transform, props.transform) ||
                !renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
            {
                continue;
            }

            Bounds b = filter.sharedMesh.bounds;
            Matrix4x4 m = toRoot * renderer.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
        }

        return minX > maxX ? new Rect(-4f, -4f, 8f, 8f) : Rect.MinMaxRect(minX, minZ, maxX, maxZ);
    }

    private static bool ActiveInPrefab(Transform t, Transform root)
    {
        for (; t != null; t = t.parent)
        {
            if (!t.gameObject.activeSelf) return false;
            if (t == root) return true;
        }

        return true;
    }

    /// <summary>Measures the prefab again; true when its footprint changed (the outline follows).</summary>
    public bool Remeasure()
    {
        Rect measured = Measure(Prefab);
        if (measured == footprint)
        {
            return false;
        }

        footprint = measured;
        KeepOutline();
        return true;
    }

    /// <summary>Keeps the outline (the loop the World Builder reads) round the levelled area and its blend.</summary>
    public void KeepOutline()
    {
        SplineContainer container = Container;
        if (container == null)
        {
            return;
        }

        Rect pad = Pad;
        float3[] corners =
        {
            new float3(pad.xMin, 0f, pad.yMin), new float3(pad.xMax, 0f, pad.yMin),
            new float3(pad.xMax, 0f, pad.yMax), new float3(pad.xMin, 0f, pad.yMax),
        };
        Spline spline = container.Spline;
        bool same = spline.Count == 4 && spline.Closed;
        for (int i = 0; i < 4 && same; i++)
        {
            same = math.distance(spline[i].Position, corners[i]) < 0.01f;
        }

        if (same)
        {
            return;
        }

        spline.Clear();
        foreach (float3 corner in corners)
        {
            spline.Add(new BezierKnot(corner), TangentMode.Linear);
        }

        spline.Closed = true;
    }

    protected override void OnValidate()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null)
            {
                Rect measured = Measure(Prefab);
                if (measured != footprint)
                {
                    UnityEditor.Undo.RecordObject(this, "Set Piece Footprint");
                    footprint = measured;
                }

                KeepOutline();
            }
        };
#endif
        base.OnValidate();
    }
}
