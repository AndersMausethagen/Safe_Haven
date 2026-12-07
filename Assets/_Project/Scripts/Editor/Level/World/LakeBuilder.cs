using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds a <see cref="LakeFeature"/>: the basin and bank in the heights, the bed and shore paint, grass and trees kept
/// off the water, then the sheet of still water (any outline, concave too: the shore is cut into triangles) running a
/// little past the shore under the bank and fading out there, and stones and plants along the shore.
/// </summary>
public sealed class LakeBuilder : FeatureBuilder
{
    private const float EdgeDepth = 0.3f; // the ground just inside the shore, below the water
    private const float Beach = 1.5f;     // metres outside the shore over which the bank rises to just above the water
    private const float Seal = 0.25f;     // how far above the water that is
    private const float UnderBank = 1.2f; // the water sheet runs this far past the shore, under the bank
    private const float FadeOut = 2.5f;   // and fades out by here

    private readonly LakeFeature lake;
    private float waterLevel;

    public LakeBuilder(LakeFeature lake) : base(lake)
    {
        this.lake = lake;
    }

    /// <summary>The water's level (World Y) after Prepare.</summary>
    public float WaterLevel => waterLevel;

    /// <summary>The lakes prepared in this build, for the rivers built after them (RiverBuilder: a river running into a
    /// lake goes to the level this build gives it, not the one the last build left in the scene).</summary>
    public static readonly List<LakeBuilder> ThisBuild = new List<LakeBuilder>();

    public LakeFeature Lake => lake;

    /// <summary>Metres from the shore (below zero: in the water), after Prepare.</summary>
    public float ShoreDistance(Vector2 xz)
    {
        float d = Line.Nearest(xz, out _, out _);
        return Line.Inside(xz) ? -d : d;
    }

    /// <summary>True when the outline crosses itself (no water is made: its inside is not clear).</summary>
    public bool Crosses { get; private set; }

    public override IEnumerable<TerrainLayer> PaintLayers
    {
        get
        {
            if (lake.BedLayer != null) yield return lake.BedLayer;
            if (lake.BankLayer != null) yield return lake.BankLayer;
        }
    }

    public override void Prepare(WorldSampler ground)
    {
        base.Prepare(ground);
        ThisBuild.RemoveAll(other => other == null || other.lake == null || other.lake == lake);
        ThisBuild.Add(this);
        Crosses = Line.Count >= 3 && SelfCrossing(Outline(1f));
        if (lake.FixedLevel || Line.Count < 3)
        {
            waterLevel = lake.FixedLevel ? lake.Level : lake.transform.position.y;
            return;
        }

        // The lowest ground on the outline, as it stands before the lake (what earlier features made of it): the water
        // never stands higher than its shore.
        float lowest = float.MaxValue;
        foreach (Vector3 point in Line.Points)
        {
            lowest = Mathf.Min(lowest, ground.Height(SplineLine.Flat(point)));
        }

        waterLevel = lowest - lake.BelowShore;
    }

    private const float Steepest = 0.7f; // tan 35°: the bank's slope where its width allows

    // How far from the shore the work reaches: the bed's slope inside, the bank outside. Deeper in the lake than that,
    // the bed is at full depth (filled row by row: no distances measured there).
    private float Band() => Mathf.Max(lake.ShoreSlope, lake.BankWidth) + 1f;

    /// <summary>The ground's height at a signed distance from the shore (below zero: in the lake), from the ground
    /// there now.</summary>
    public float Shape(float signed, float ground)
    {
        if (signed < 0f)
        {
            float t = Mathf.SmoothStep(0f, 1f, -signed / lake.ShoreSlope);
            return Mathf.Min(ground, waterLevel - EdgeDepth - (lake.Depth - EdgeDepth) * t);
        }

        if (signed >= lake.BankWidth)
        {
            return ground;
        }

        // A low shore rising to just above the water within the beach, then a bank no steeper than it must be to meet the
        // ground by the bank's edge (35° where there is room). High ground near the water comes down from the beach on;
        // low ground is raised to a crest just above the water (a dam: falling away right at the beach, the water spilled
        // over the low side) before it slopes down. At the bank's edge it is the ground itself.
        float shore = waterLevel - EdgeDepth + (EdgeDepth + Seal) * Mathf.Clamp01(signed / Beach);
        // Either 35° from the shore until it meets the ground, or, where that would not reach the ground by the bank's
        // edge, a straight blend from the shore to the ground there (no steeper than it must be).
        if (ground >= shore)
        {
            float t = Mathf.Clamp01((signed - Beach) / Mathf.Max(0.01f, lake.BankWidth - Beach));
            return Mathf.Min(ground, Mathf.Max(shore + Mathf.Max(0f, signed - Beach) * Steepest, Mathf.Lerp(shore, ground, t)));
        }

        float crest = Mathf.Min(Beach * 2f, lake.BankWidth * 0.5f);
        float u = Mathf.Clamp01((signed - crest) / Mathf.Max(0.01f, lake.BankWidth - crest));
        return Mathf.Max(ground, Mathf.Min(shore - Mathf.Max(0f, signed - crest) * Steepest, Mathf.Lerp(shore, ground, u)));
    }

    // Runs `cell` for every grid cell of the rectangle near the shore (signed distance) and for every cell deep inside
    // (signed = -infinity: full depth), the inside found row by row from the outline's crossings.
    private void ForLake(TerrainGrid grid, RectInt rect, System.Action<int, int, float> cell)
    {
        var near = new HashSet<int>();
        ForField(grid, rect, Band(), (x, y, d, s, f, side) =>
        {
            near.Add(y * grid.Resolution + x);
            cell(x, y, side > 0 ? -d : d);
        });

        List<Vector2> outline = Outline(0.5f);
        var crossings = new List<float>();
        for (int y = rect.yMin; y < rect.yMax; y++)
        {
            float z = grid.World(0, y).y;
            crossings.Clear();
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
                if ((a.y <= z) != (b.y <= z))
                {
                    crossings.Add(a.x + (z - a.y) / (b.y - a.y) * (b.x - a.x));
                }
            }

            crossings.Sort();
            for (int c = 0; c + 1 < crossings.Count; c += 2)
            {
                RectInt span = grid.Cells(Rect.MinMaxRect(crossings[c], z, crossings[c + 1], z));
                for (int x = Mathf.Max(span.xMin, rect.xMin); x < Mathf.Min(span.xMax, rect.xMax); x++)
                {
                    float wx = grid.World(x, y).x;
                    if (wx >= crossings[c] && wx <= crossings[c + 1] && !near.Contains(y * grid.Resolution + x))
                    {
                        cell(x, y, float.NegativeInfinity);
                    }
                }
            }
        }
    }

    public override void Heights(HeightLayer layer)
    {
        if (Line.Count < 3 || Crosses)
        {
            return;
        }

        ForLake(layer.Grid, layer.Rect, (x, y, signed) =>
        {
            if (signed >= lake.BankWidth)
            {
                return;
            }

            float now = layer.Get(x, y);
            float after = Shape(signed, now);
            if (!Mathf.Approximately(after, now))
            {
                layer.Set(x, y, after);
            }
        });
    }

    public override void Paint(PaintLayer layer)
    {
        int bed = layer.LayerIndex(lake.BedLayer), bank = layer.LayerIndex(lake.BankLayer);
        if ((bed < 0 && bank < 0) || Line.Count < 3 || Crosses)
        {
            return;
        }

        float reach = Mathf.Max(Beach + 0.5f, lake.BankWidth * 0.6f);
        ForLake(layer.Grid, layer.Rect, (x, y, signed) =>
        {
            if (bed >= 0 && signed < 0.5f)
            {
                layer.Paint(x, y, bed, Mathf.Clamp01(0.5f - signed));
            }

            if (bank >= 0 && signed > -1f && signed < reach)
            {
                layer.Paint(x, y, bank, signed < Beach ? 1f : 1f - Mathf.InverseLerp(Beach, reach, signed));
            }
        });
    }

    public override void ClearDetails(ClearLayer layer)
    {
        if (Line.Count < 3 || Crosses)
        {
            return;
        }

        ForLake(layer.Grid, layer.Rect, (x, y, signed) =>
        {
            if (signed < 0.8f)
            {
                layer.Clear[layer.IndexOf(x, y)] = true;
            }
        });
    }

    public override bool ClearsTree(Vector2 xz) => Line.Count >= 3 && (Line.Inside(xz) || Line.Nearest(xz, out _, out _) < Beach);

    public override float EdgeDistance(Vector2 xz) =>
        Line.Count < 3 ? float.PositiveInfinity : Line.Inside(xz) ? 0f : Line.Nearest(xz, out _, out _);

    public override void Objects(Transform root, BuildContext context)
    {
        if (Line.Count < 3)
        {
            return;
        }

        List<Vector2> shore = Outline(1f);
        if (Crosses)
        {
            Debug.LogWarning($"World Builder: {lake.name}'s shore crosses itself; no water until it is fixed (its Inspector shows where).", lake);
        }
        else if (shore.Count >= 3)
        {
            MakeWater(root, shore);
        }

        ScatterAlong(lake.Shore, lake.ShorePer10m, root, context,
            (s, f) => (Random.NextDouble() < 0.5 ? -1f : 1f) * (0.6f + (float)Random.NextDouble() * 2.4f),
            ground => !Line.Inside(SplineLine.Flat(ground)) && ground.y > waterLevel + 0.05f);
    }

    /// <summary>The shore as points about <paramref name="spacing"/> metres apart, against the clock seen from above.</summary>
    public List<Vector2> Outline(float spacing)
    {
        var points = new List<Vector2>();
        foreach (Vector3 p in Line.Points)
        {
            Vector2 flat = SplineLine.Flat(p);
            if (points.Count == 0 || Vector2.Distance(points[points.Count - 1], flat) >= spacing)
            {
                points.Add(flat);
            }
        }

        while (points.Count > 3 && Vector2.Distance(points[0], points[points.Count - 1]) < spacing * 0.5f)
        {
            points.RemoveAt(points.Count - 1); // the loop's end is its start
        }

        if (SignedArea(points) < 0f)
        {
            points.Reverse();
        }

        return points;
    }

    private void MakeWater(Transform root, List<Vector2> shore)
    {
        int n = shore.Count;
        Vector2 centre = Vector2.zero;
        foreach (Vector2 p in shore) centre += p;
        centre /= n;

        // Each point pushed out along its corner's outward direction (against the clock: outward is to the right).
        var whole = new Vector2[n];
        var gone = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 a = shore[(i + n - 1) % n], b = shore[i], c = shore[(i + 1) % n];
            Vector2 inEdge = (b - a).normalized, outEdge = (c - b).normalized;
            Vector2 outward = (new Vector2(inEdge.y, -inEdge.x) + new Vector2(outEdge.y, -outEdge.x)).normalized;
            float miter = 1f / Mathf.Max(0.5f, Vector2.Dot(outward, new Vector2(outEdge.y, -outEdge.x)));
            whole[i] = b + outward * UnderBank * miter;
            gone[i] = b + outward * FadeOut * miter;
        }

        var vertices = new List<Vector3>(n * 3);
        var colours = new List<Color>(n * 3);
        var uvs = new List<Vector2>(n * 3);
        void Ring(IList<Vector2> ring, float alpha)
        {
            foreach (Vector2 p in ring)
            {
                vertices.Add(new Vector3(p.x - centre.x, 0f, p.y - centre.y));
                colours.Add(new Color(1f, 1f, 1f, alpha));
                uvs.Add(p * 0.1f);
            }
        }

        Ring(shore, 1f);
        Ring(whole, 1f);
        Ring(gone, 0f);
        var triangles = new List<int>();
        foreach ((int a, int b, int c) in EarClip(shore))
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }

        for (int ring = 0; ring < 2; ring++)
        {
            for (int i = 0; i < n; i++)
            {
                int here = ring * n + i, next = ring * n + (i + 1) % n;
                triangles.Add(here); triangles.Add(next); triangles.Add(here + n);
                triangles.Add(next); triangles.Add(next + n); triangles.Add(here + n);
            }
        }

        // Faces up whatever the order: Unity's front faces turn with the clock seen from their front.
        for (int t = 0; t < triangles.Count; t += 3)
        {
            Vector3 a = vertices[triangles[t]], b = vertices[triangles[t + 1]], c = vertices[triangles[t + 2]];
            if (Vector3.Cross(b - a, c - a).y < 0f)
            {
                (triangles[t + 1], triangles[t + 2]) = (triangles[t + 2], triangles[t + 1]);
            }
        }

        var normals = new Vector3[vertices.Count];
        for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
        var mesh = new Mesh { name = lake.name + " Water" };
        mesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colours);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();

        var go = new GameObject("Water");
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(centre.x, waterLevel, centre.y);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = lake.Water;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var surface = go.AddComponent<WaterSurface>();
        surface.IsStill = true;
        surface.Drinkable = lake.Drinkable;
        var local = new Vector2[n];
        for (int i = 0; i < n; i++) local[i] = shore[i] - centre;
        surface.SetShoreline(local); // where the water really ends: rivers and swimmers read this line, not the mesh's box
    }

    /// <summary>True when two edges of a closed outline (not neighbours) cross.</summary>
    public static bool SelfCrossing(IList<Vector2> points)
    {
        int n = points.Count;
        for (int i = 0; i < n; i++)
        {
            Vector2 a = points[i], b = points[(i + 1) % n];
            for (int j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue; // the edge that closes the loop meets the first
                Vector2 c = points[j], d = points[(j + 1) % n];
                if (Cross(a, b, c) * Cross(a, b, d) < 0f && Cross(c, d, a) * Cross(c, d, b) < 0f)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static float SignedArea(IList<Vector2> points)
    {
        float area = 0f;
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 a = points[i], b = points[(i + 1) % points.Count];
            area += a.x * b.y - b.x * a.y;
        }

        return area * 0.5f;
    }

    /// <summary>Cuts a simple polygon (against the clock) into triangles by clipping ears; any shape without crossings.</summary>
    public static List<(int, int, int)> EarClip(IList<Vector2> points)
    {
        var result = new List<(int, int, int)>();
        var left = new List<int>();
        for (int i = 0; i < points.Count; i++) left.Add(i);
        int guard = points.Count * points.Count;
        while (left.Count > 3 && guard-- > 0)
        {
            bool clipped = false;
            for (int i = 0; i < left.Count; i++)
            {
                int a = left[(i + left.Count - 1) % left.Count], b = left[i], c = left[(i + 1) % left.Count];
                if (Cross(points[a], points[b], points[c]) <= 1e-6f)
                {
                    continue; // a reflex (or flat) corner is no ear
                }

                bool empty = true;
                foreach (int other in left)
                {
                    if (other != a && other != b && other != c && InTriangle(points[other], points[a], points[b], points[c]))
                    {
                        empty = false;
                        break;
                    }
                }

                if (empty)
                {
                    result.Add((a, b, c));
                    left.RemoveAt(i);
                    clipped = true;
                    break;
                }
            }

            if (!clipped)
            {
                break; // left with a crossing or flat piece: fanned below
            }
        }

        for (int i = 1; i + 1 < left.Count; i++)
        {
            result.Add((left[0], left[i], left[i + 1]));
        }

        return result;
    }

    private static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c) =>
        Cross(a, b, p) >= 0f && Cross(b, c, p) >= 0f && Cross(c, a, p) >= 0f;
}
