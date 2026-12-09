using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bends a straight piece (a wall or fence section laid by <c>WallBuilder</c>) to follow its line, as Unreal's spline meshes
/// do: each of its meshes (every LOD, and a mesh collider using one) is copied and its vertices moved across the line, up
/// and down, and turned with the line, from a few samples along the piece's length.
///
/// The samples are in the piece's line frame (the frame its builder laid it in: +z along the line, +y up), in metres:
/// x across the line, y up, z the line's turn there in degrees (positive turns +z towards +x). The piece's own meshes are
/// kept (<see cref="sources"/>) and given back whenever the bend is taken off, so a scene is always saved with them (the
/// Editor's save hook takes the bends off while saving) and a lost reference is mended when the piece is enabled again.
/// The bent copies are never saved: they are made again each time the piece is enabled.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class BendAlongLine : MonoBehaviour
{
    [Tooltip("Turns the piece's own space (scaled) into its line frame (+z along the line).")]
    [SerializeField] private Quaternion turn = Quaternion.identity;
    [Tooltip("Evenly along the piece, start to end: x across the line (m), y up (m), z the line's turn (degrees).")]
    [SerializeField] private Vector3[] samples = new Vector3[0];
    [Tooltip("The piece's own meshes, by its mesh filters in hierarchy order (then its mesh colliders').")]
    [SerializeField] private Mesh[] sources = new Mesh[0];

    private readonly List<Mesh> bent = new List<Mesh>();
    private static readonly HashSet<BendAlongLine> live = new HashSet<BendAlongLine>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => live.Clear(); // with domain reload off, left from the last session

    /// <summary>Every enabled bend (the Editor's save hook takes them off while a scene is saved).</summary>
    public static IReadOnlyCollection<BendAlongLine> Live => live;

    public bool IsBent => bent.Count > 0;
    public IReadOnlyList<Vector3> Samples => samples;

    /// <summary>Sets the bend (its builder, once the piece is laid) and puts it on.</summary>
    public void Set(Quaternion lineTurn, Vector3[] bendSamples)
    {
        Unbend();
        turn = lineTurn;
        samples = bendSamples ?? new Vector3[0];
        var meshes = new List<Mesh>();
        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>(true)) meshes.Add(filter.sharedMesh);
        foreach (MeshCollider collider in GetComponentsInChildren<MeshCollider>(true)) meshes.Add(collider.sharedMesh);
        sources = meshes.ToArray();
        Bend();
    }

    private void OnEnable()
    {
        live.Add(this);
        Bend();
    }

    private void OnDisable()
    {
        live.Remove(this);
        Unbend();
    }

    /// <summary>Puts the bend on: each own mesh copied and bent (nothing when the samples are all straight).</summary>
    public void Bend()
    {
        Unbend();
        MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);
        MeshCollider[] colliders = GetComponentsInChildren<MeshCollider>(true);
        if (sources.Length != filters.Length + colliders.Length || samples.Length < 2 || Straight())
        {
            return;
        }

        // The piece's extent along and across its line, over all its meshes, in the line frame.
        Transform root = transform;
        Vector3 scale = root.localScale;
        float zMin = float.PositiveInfinity, zMax = float.NegativeInfinity, xMin = float.PositiveInfinity, xMax = float.NegativeInfinity;
        for (int i = 0; i < filters.Length; i++)
        {
            if (sources[i] == null) continue;
            Matrix4x4 toRoot = root.worldToLocalMatrix * filters[i].transform.localToWorldMatrix;
            Bounds b = sources[i].bounds;
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                Vector3 line = turn * Vector3.Scale(scale, toRoot.MultiplyPoint3x4(corner));
                zMin = Mathf.Min(zMin, line.z); zMax = Mathf.Max(zMax, line.z);
                xMin = Mathf.Min(xMin, line.x); xMax = Mathf.Max(xMax, line.x);
            }
        }

        if (!(zMax - zMin > 1e-4f))
        {
            return;
        }

        var frame = new Frame(turn, scale, zMin, zMax, (xMin + xMax) * 0.5f, samples);
        var made = new Dictionary<(Mesh, Matrix4x4), Mesh>();
        for (int i = 0; i < filters.Length; i++)
        {
            Mesh copy = BentCopy(sources[i], root.worldToLocalMatrix * filters[i].transform.localToWorldMatrix, frame, made);
            if (copy != null) filters[i].sharedMesh = copy;
        }

        for (int i = 0; i < colliders.Length; i++)
        {
            Mesh copy = BentCopy(sources[filters.Length + i], root.worldToLocalMatrix * colliders[i].transform.localToWorldMatrix, frame, made);
            if (copy != null) colliders[i].sharedMesh = copy;
        }
    }

    /// <summary>Takes the bend off: the own meshes back on, the bent copies gone.</summary>
    public void Unbend()
    {
        MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);
        MeshCollider[] colliders = GetComponentsInChildren<MeshCollider>(true);
        if (sources.Length == filters.Length + colliders.Length)
        {
            for (int i = 0; i < filters.Length; i++)
            {
                if (filters[i].sharedMesh != sources[i] && sources[i] != null) filters[i].sharedMesh = sources[i];
            }

            for (int i = 0; i < colliders.Length; i++)
            {
                Mesh own = sources[filters.Length + i];
                if (colliders[i].sharedMesh != own && own != null) colliders[i].sharedMesh = own;
            }
        }

        foreach (Mesh mesh in bent)
        {
            if (mesh == null) continue;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        }

        bent.Clear();
    }

    private bool Straight()
    {
        foreach (Vector3 s in samples)
        {
            if (Mathf.Abs(s.x) > 1e-4f || Mathf.Abs(s.y) > 1e-4f || Mathf.Abs(s.z) > 1e-3f) return false;
        }

        return true;
    }

    private Mesh BentCopy(Mesh source, Matrix4x4 toRoot, Frame frame, Dictionary<(Mesh, Matrix4x4), Mesh> made)
    {
        if (source == null || !source.isReadable)
        {
            return null;
        }

        // The same mesh under the same transform (a collider using its LOD 0) shares one copy.
        if (made.TryGetValue((source, toRoot), out Mesh known))
        {
            return known;
        }

        var copy = Instantiate(source);
        copy.name = source.name + " (bent)";
        copy.hideFlags = HideFlags.HideAndDontSave;
        Vector3[] vertices = copy.vertices;
        Vector3[] normals = copy.normals;
        Vector4[] tangents = copy.tangents;
        Matrix4x4 fromRoot = toRoot.inverse;
        // Normals go through each step's inverse transpose.
        Matrix4x4 normalToRoot = fromRoot.transpose, normalFromRoot = toRoot.transpose;
        for (int v = 0; v < vertices.Length; v++)
        {
            Vector3 rootPoint = toRoot.MultiplyPoint3x4(vertices[v]);
            Quaternion spin = frame.Move(ref rootPoint);
            vertices[v] = fromRoot.MultiplyPoint3x4(rootPoint);
            if (v < normals.Length) normals[v] = frame.TurnNormal(normalToRoot, normalFromRoot, normals[v], spin);
            if (v < tangents.Length)
            {
                Vector3 t = frame.TurnDirection(toRoot, fromRoot, tangents[v], spin);
                tangents[v] = new Vector4(t.x, t.y, t.z, tangents[v].w);
            }
        }

        copy.vertices = vertices;
        if (normals.Length > 0) copy.normals = normals;
        if (tangents.Length > 0) copy.tangents = tangents;
        copy.RecalculateBounds();
        bent.Add(copy);
        made[(source, toRoot)] = copy;
        return copy;
    }

    /// <summary>The bend worked out in the line frame: the piece's own space scaled, turned to run along +z.</summary>
    private sealed class Frame
    {
        private readonly Quaternion turn, back;
        private readonly Vector3 scale, inverseScale;
        private readonly float zMin, length, middle;
        private readonly Vector3[] samples;

        public Frame(Quaternion turn, Vector3 scale, float zMin, float zMax, float middle, Vector3[] samples)
        {
            this.turn = turn;
            back = Quaternion.Inverse(turn);
            this.scale = scale;
            inverseScale = new Vector3(Safe(scale.x), Safe(scale.y), Safe(scale.z));
            this.zMin = zMin;
            length = zMax - zMin;
            this.middle = middle;
            this.samples = samples;
        }

        private static float Safe(float s) => Mathf.Abs(s) < 1e-6f ? 0f : 1f / s;

        /// <summary>Moves a point (the piece's own space) by the bend; returns the turn it was given.</summary>
        public Quaternion Move(ref Vector3 rootPoint)
        {
            Vector3 line = turn * Vector3.Scale(scale, rootPoint);
            Vector3 s = Sample((line.z - zMin) / length);
            // Turned about the line's middle (across) at this point's place along it, then moved across and up.
            Quaternion spin = Quaternion.Euler(0f, s.z, 0f);
            Vector3 fromMiddle = new Vector3(line.x - middle, 0f, 0f);
            Vector3 turned = spin * fromMiddle;
            line = new Vector3(middle + turned.x + s.x, line.y + s.y, line.z + turned.z);
            rootPoint = Vector3.Scale(inverseScale, back * line);
            return spin;
        }

        public Vector3 TurnNormal(Matrix4x4 normalToRoot, Matrix4x4 normalFromRoot, Vector3 normal, Quaternion spin)
        {
            Vector3 n = turn * Vector3.Scale(inverseScale, normalToRoot.MultiplyVector(normal));
            n = Vector3.Scale(scale, back * (spin * n));
            return normalFromRoot.MultiplyVector(n).normalized;
        }

        public Vector3 TurnDirection(Matrix4x4 toRoot, Matrix4x4 fromRoot, Vector3 direction, Quaternion spin)
        {
            Vector3 d = turn * Vector3.Scale(scale, toRoot.MultiplyVector(direction));
            d = Vector3.Scale(inverseScale, back * (spin * d));
            return fromRoot.MultiplyVector(d).normalized;
        }

        private Vector3 Sample(float u)
        {
            float at = Mathf.Clamp01(u) * (samples.Length - 1);
            int i = Mathf.Min(Mathf.FloorToInt(at), samples.Length - 2);
            return Vector3.Lerp(samples[i], samples[i + 1], at - i);
        }
    }
}
