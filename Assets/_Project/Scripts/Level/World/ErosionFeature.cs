using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Erosion (World Creator's and Gaea's erosion, as a feature): rain wears the ground under its footprint as the features
/// before it left it (stamps, sculpt layers), cutting gullies down slopes and laying fans at their feet; slopes too steep
/// to stand slump. Built again with the rest, so moving a hill under it wears the new hill. Before cliffs, paths, lakes and
/// rivers, which shape crisply on top of the worn ground. Moved, turned and sized with the normal tools.
/// </summary>
public sealed class ErosionFeature : WorldFeature
{
    [Tooltip("Footprint, metres across (x) and deep (z), before the object's own scale. It turns with the object's yaw only.")]
    [SerializeField] private Vector2 size = new Vector2(120f, 120f);
    [Tooltip("How much of the wear shows (0 none, 1 all).")]
    [SerializeField, Range(0f, 1f)] private float strength = 1f;
    [Tooltip("The share of the footprint, from its edge in, over which the wear fades out (no step at its edge).")]
    [SerializeField, Range(0.02f, 0.5f)] private float falloff = 0.15f;
    [Tooltip("Most cells across the footprint's longest side: finer is sharper but slower (a cell is never finer than the terrain's).")]
    [SerializeField, Range(64, 512)] private int detail = 320;
    [SerializeField] private ErosionSettings erosion = new ErosionSettings();
    [Tooltip("Ground layer painted where soil was laid down (fans, gully floors). Empty: none.")]
    [SerializeField] private TerrainLayer sediment;
    [Tooltip("Metres of soil laid down that paint the sediment layer fully.")]
    [SerializeField, Range(0.02f, 2f)] private float sedimentDepth = 0.3f;
    [Tooltip("Ground layer painted where water wore the ground away (gully sides, runnels). Empty: none.")]
    [SerializeField] private TerrainLayer worn;
    [Tooltip("Metres worn away that paint the worn layer fully.")]
    [SerializeField, Range(0.02f, 2f)] private float wornDepth = 0.4f;

    public Vector2 Size => size;
    public float Strength => strength;
    public float Falloff => falloff;
    public int Detail => detail;
    public ErosionSettings Settings => erosion;
    public TerrainLayer Sediment => sediment;
    public float SedimentDepth => sedimentDepth;
    public TerrainLayer Worn => worn;
    public float WornDepth => wornDepth;

    public override float Reach => 0f;
    public override bool IsArea => true;

    /// <summary>After stamps (-10) and sculpt layers (-5), before cliffs (0), paths, lakes and rivers: it wears the land,
    /// and what is built on the land stays crisp.</summary>
    protected override int DefaultOrder => -3;

    /// <summary>Sets up a new erosion feature.</summary>
    public void Configure(Vector2 footprint)
    {
        size = new Vector2(Mathf.Max(4f, footprint.x), Mathf.Max(4f, footprint.y));
        KeepOutline();
    }

    /// <summary>A point of its own space (x, z from its middle, metres, before its scale) for a world point.</summary>
    public Vector2 ToLocal(Vector2 world)
    {
        Vector3 offset = Quaternion.Euler(0f, -transform.eulerAngles.y, 0f) * new Vector3(world.x - transform.position.x, 0f, world.y - transform.position.z);
        Vector3 s = transform.lossyScale;
        return new Vector2(offset.x / Mathf.Max(0.01f, Mathf.Abs(s.x)), offset.z / Mathf.Max(0.01f, Mathf.Abs(s.z)));
    }

    /// <summary>The world point (x, z) of a point of its own space.</summary>
    public Vector2 ToWorld(Vector2 local)
    {
        Vector3 s = transform.lossyScale;
        Vector3 w = transform.position + Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * new Vector3(local.x * Mathf.Abs(s.x), 0f, local.y * Mathf.Abs(s.z));
        return new Vector2(w.x, w.z);
    }

    /// <summary>Keeps the outline (the loop the World Builder reads) round the footprint.</summary>
    public void KeepOutline()
    {
        SplineContainer container = Container;
        if (container == null)
        {
            return;
        }

        float hx = size.x * 0.5f, hz = size.y * 0.5f;
        float3[] corners = { new float3(-hx, 0f, -hz), new float3(hx, 0f, -hz), new float3(hx, 0f, hz), new float3(-hx, 0f, hz) };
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
        size = new Vector2(Mathf.Max(4f, size.x), Mathf.Max(4f, size.y));
        erosion ??= new ErosionSettings();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null) KeepOutline();
        };
#endif
        base.OnValidate();
    }
}
