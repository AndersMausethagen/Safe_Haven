using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// A terrain stamp (World Tools research item 3, after Unreal's Landscape Patch and MicroVerse's height stamps): a hill,
/// mound, crater, mesa, ridge or flat pad, or any height texture, that shapes the ground under it and can be moved,
/// turned and resized with the normal Move, Rotate and Scale tools; the ground follows on the next build and goes back
/// as it was where the stamp leaves. Built before every other feature, so paths, rivers and cliffs shape on top of it.
/// <para>Its outline (a loop around the footprint, kept by the stamp itself) is what the World Builder reads for its
/// place and bounds, as for any other area.</para>
/// </summary>
public sealed class StampFeature : WorldFeature
{
    public enum Shape { Hill, Mound, Crater, Mesa, Ridge, FlatPad, Texture }

    public enum Blend
    {
        [Tooltip("Only raises: the ground stays where it is already higher")] Raise,
        [Tooltip("Only lowers: the ground stays where it is already lower")] Lower,
        [Tooltip("Adds the shape on top of the ground as it is")] Add,
        [Tooltip("Sets the ground to the shape (a flat pad levels it)")] Set,
    }

    [Tooltip("The shape it stamps; Texture uses the height map below (white high, black low).")]
    [SerializeField] private Shape shape = Shape.Hill;
    [Tooltip("A height map (white high, black low) for the Texture shape: a captured or painted landform. Import it with " +
             "Read/Write on and sRGB off; 16-bit (R16) for smooth slopes (8-bit steps show as terraces on a big stamp).")]
    [SerializeField] private Texture2D heightMap;
    [Tooltip("Footprint, metres across (x) and deep (z), before the object's own scale. It turns with the object's yaw only.")]
    [SerializeField] private Vector2 size = new Vector2(40f, 40f);
    [Tooltip("Metres from its lowest to its highest point (negative digs: a crater with Add).")]
    [SerializeField] private float height = 8f;
    [Tooltip("How it meets the ground: only raise, only lower, add on top, or set.")]
    [SerializeField] private Blend blend = Blend.Add;
    [Tooltip("The share of the footprint, from its edge in, over which it fades into the ground around it.")]
    [SerializeField, Range(0.02f, 1f)] private float falloff = 0.35f;
    [Tooltip("A rounder footprint (1) or a squarer one (0).")]
    [SerializeField, Range(0f, 1f)] private float roundness = 1f;
    [Tooltip("Ground layer painted where the stamp shapes the ground (empty: no paint).")]
    [SerializeField] private TerrainLayer paint;

    public Shape Kind => shape;
    public Texture2D HeightMap => heightMap;
    public Vector2 Size => size;
    public float Height => height;
    public Blend Mode => blend;
    public float Falloff => falloff;
    public float Roundness => roundness;
    public TerrainLayer Paint => paint;

    public override float Reach => 0f;
    public override bool IsArea => true;

    /// <summary>Before cliffs (0), paths, rivers and areas: the land itself, which the others shape on.</summary>
    protected override int DefaultOrder => -10;

    /// <summary>Sets up a new stamp (World Tools › Build, a preset).</summary>
    public void Configure(Shape kind, Vector2 footprint, float metres, Blend mode)
    {
        shape = kind;
        size = footprint;
        height = metres;
        blend = mode;
        if (kind == Shape.Crater)
        {
            blend = Blend.Add; // a bowl dug into the ground, its rim raised
            height = -Mathf.Abs(metres);
        }

        if (kind == Shape.FlatPad)
        {
            blend = Blend.Set;
            height = 0f;
        }

        KeepOutline();
    }

    /// <summary>
    /// The shape's height share (0-1) at a point of the footprint, x and z from -1 to 1 (the edges), with the fade into the
    /// ground (the weight, 0-1) beside it. The share times Height is the stamp's height above its own position.
    /// </summary>
    public (float Share, float Weight) Sample(float x, float z)
    {
        // Distance to the edge: a circle (roundness 1) or a square (0).
        float round = Mathf.Sqrt(x * x + z * z), square = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
        float d = Mathf.Lerp(square, round, roundness);
        if (d >= 1f)
        {
            return (0f, 0f);
        }

        float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - d) / Mathf.Max(0.02f, falloff)));
        float share = shape switch
        {
            Shape.Hill => Mathf.SmoothStep(0f, 1f, 1f - d),
            Shape.Mound => Mathf.Sqrt(Mathf.Clamp01(1f - d * d)),
            Shape.Crater => Mathf.Clamp01(1f - d * 1.25f) - 0.35f * Mathf.Exp(-Mathf.Pow((d - 0.85f) / 0.12f, 2f)), // a rim round a bowl
            Shape.Mesa => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - d) / 0.25f)),
            Shape.Ridge => Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(x)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - Mathf.Abs(z)) * 3f)),
            Shape.FlatPad => 0f,
            Shape.Texture => TextureHeight((x + 1f) * 0.5f, (z + 1f) * 0.5f),
            _ => 0f,
        };
        return (share, weight);
    }

    // A one-channel map (R16, R8, RFloat: a captured one) keeps its height in red; a colour map in its brightness.
    private float TextureHeight(float u, float v)
    {
        if (heightMap == null || !heightMap.isReadable)
        {
            return 0f; // the Inspector says why
        }

        Color c = heightMap.GetPixelBilinear(u, v);
        switch (heightMap.format)
        {
            case TextureFormat.R16:
            case TextureFormat.R8:
            case TextureFormat.RFloat:
            case TextureFormat.RHalf:
                return c.r;
            case TextureFormat.Alpha8:
                return c.a;
            default:
                return c.grayscale;
        }
    }

    /// <summary>Keeps the outline (the loop the World Builder reads) around the footprint.</summary>
    public void KeepOutline()
    {
        SplineContainer container = Container;
        if (container == null)
        {
            return;
        }

        Spline spline = container.Spline;
        const int corners = 16;
        bool same = spline.Count == corners && spline.Closed;
        for (int i = 0; i < corners && same; i++)
        {
            same = math.distance(spline[i].Position, Corner(i, corners)) < 0.01f;
        }

        if (same)
        {
            return;
        }

        spline.Clear();
        for (int i = 0; i < corners; i++)
        {
            spline.Add(new BezierKnot(Corner(i, corners)), TangentMode.Linear);
        }

        spline.Closed = true;
    }

    private float3 Corner(int i, int count)
    {
        float angle = i * Mathf.PI * 2f / count;
        float cx = Mathf.Cos(angle), cz = Mathf.Sin(angle);
        // On the footprint's edge: the circle, pulled out toward the square's corners as it gets squarer.
        float toSquare = 1f / Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz));
        float r = Mathf.Lerp(toSquare, 1f, roundness);
        return new float3(cx * r * size.x * 0.5f, 0f, cz * r * size.y * 0.5f);
    }

    protected override void OnValidate()
    {
        size = new Vector2(Mathf.Max(1f, size.x), Mathf.Max(1f, size.y));
#if UNITY_EDITOR
        // The outline is changed after the Inspector's own change (not during OnValidate, which Unity warns about).
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null)
            {
                KeepOutline();
            }
        };
#endif
        base.OnValidate();
    }
}
