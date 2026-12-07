using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// A sculpt layer (World Tools research: Unreal's landscape edit layers): hand sculpting kept apart from the ground and
/// from every other feature. Sculpt into it with Unity's terrain tools (its Inspector's Sculpt here, then Keep); the
/// change is kept in its <see cref="SculptData"/> and the World Builder lays it on the ground at its order. Switched
/// off, the sculpting is gone; Strength weakens it; moving, turning or sizing the layer carries it along.
/// </summary>
public sealed class SculptLayerFeature : WorldFeature
{
    [Tooltip("Footprint, metres across (x) and deep (z): where it can be sculpted and where its sculpting lies.")]
    [SerializeField] private Vector2 size = new Vector2(40f, 40f);
    [Tooltip("How much of its sculpting shows (0 none, 1 all, more: exaggerated).")]
    [SerializeField, Range(0f, 2f)] private float strength = 1f;
    [Tooltip("The sculpting (Data/World/Sculpts), made by Keep.")]
    [SerializeField] private SculptData data;

    public Vector2 Size => size;
    public float Strength => strength;
    public SculptData Data => data;

    public override float Reach => 0f;
    public override bool IsArea => true;

    /// <summary>After stamps (the land), before cliffs, set pieces, lakes, paths and rivers: hand-shaped ground they work on.</summary>
    protected override int DefaultOrder => -5;

    public void Configure(Vector2 footprint, SculptData sculpt)
    {
        size = new Vector2(Mathf.Max(2f, footprint.x), Mathf.Max(2f, footprint.y));
        data = sculpt;
        KeepOutline();
    }

    /// <summary>A point of the layer's own space (x, z from its middle, metres, before its scale) for a world point.</summary>
    public Vector2 ToLocal(Vector2 world)
    {
        Vector3 offset = Quaternion.Euler(0f, -transform.eulerAngles.y, 0f) * new Vector3(world.x - transform.position.x, 0f, world.y - transform.position.z);
        Vector3 s = transform.lossyScale;
        return new Vector2(offset.x / Mathf.Max(0.01f, Mathf.Abs(s.x)), offset.z / Mathf.Max(0.01f, Mathf.Abs(s.z)));
    }

    /// <summary>The world point (x, z) of a point of the layer's own space.</summary>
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
        size = new Vector2(Mathf.Max(2f, size.x), Mathf.Max(2f, size.y));
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null) KeepOutline();
        };
#endif
        base.OnValidate();
    }
}
