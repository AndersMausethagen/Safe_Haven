// Prologue meadow relief (world review 2026-12-04, Docs/WorldLookReview_2026-12-04.md): the meadow read flat and olive from the
// game camera. Adds hummocks (about ±0.5 m, 9-14 m across) and broad swells (about ±2 m, 50-60 m across) to the meadow terrain,
// kept off every story spot, the lake, the stream, the river and the road, and off the terrain's edges (seams with the forest and
// the backdrop). Targeted script: run once (unity command script eval --file ...); it adds to the heights as they are, so a second
// run adds again. The World Builder takes the change as a hand edit and builds its features (paths, rivers, cliffs) on top.
var go = UnityEngine.GameObject.Find("Meadow Terrain");
var terrain = go.GetComponent<UnityEngine.Terrain>();
var data = terrain.terrainData;
UnityEditor.Undo.RegisterCompleteObjectUndo(data, "Meadow relief");
int res = data.heightmapResolution;
float[,] h = data.GetHeights(0, 0, res, res);
UnityEngine.Vector3 origin = terrain.transform.position, size = data.size;

// Story spots (x, z, radius kept level).
var spots = new (float x, float z, float r)[] {
    (-362f, 46f, 17f), (-345f, 12f, 8f), (-313f, -6f, 7f), (-262f, 17f, 15f), (-272f, 2f, 9f), (-232f, 4f, 10f),
    (-203f, -4f, 11f), (-150f, -8f, 9f), (-300f, 48f, 7f), (-225f, 8f, 6f) };
// Lines kept close to their heights: road, stream, river (distance in metres, full relief from 'far').
System.Collections.Generic.List<UnityEngine.Vector3[]> Lines(string type, params string[] names)
{
    var list = new System.Collections.Generic.List<UnityEngine.Vector3[]>();
    foreach (var f in UnityEngine.Object.FindObjectsByType<WorldFeature>(UnityEngine.FindObjectsInactive.Exclude))
    {
        if (System.Array.IndexOf(names, f.name) < 0) continue;
        var pts = new System.Collections.Generic.List<UnityEngine.Vector3>();
        int n = 80;
        for (int i = 0; i <= n; i++) pts.Add(f.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(f.Spline, i / (float)n)));
        list.Add(pts.ToArray());
    }
    return list;
}
var road = Lines("path", "The Old Road (Meadow)");
var water = Lines("river", "Stream from the North", "River to the Forest");
float DistTo(System.Collections.Generic.List<UnityEngine.Vector3[]> lines, float x, float z)
{
    float best = 1e9f;
    foreach (var pts in lines)
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            var a = new UnityEngine.Vector2(pts[i].x, pts[i].z); var b = new UnityEngine.Vector2(pts[i + 1].x, pts[i + 1].z);
            var p = new UnityEngine.Vector2(x, z); var ab = b - a; float t = UnityEngine.Mathf.Clamp01(UnityEngine.Vector2.Dot(p - a, ab) / UnityEngine.Mathf.Max(ab.sqrMagnitude, 1e-4f));
            best = UnityEngine.Mathf.Min(best, (a + ab * t - p).magnitude);
        }
    return best;
}
float Fbm(float x, float z, int oct)
{
    float s = 0, amp = 0.5f, f = 1f, norm = 0;
    for (int o = 0; o < oct; o++) { s += amp * UnityEngine.Mathf.PerlinNoise(x * f + 31.7f * o, z * f - 17.3f * o); norm += amp; amp *= 0.5f; f *= 2.03f; }
    return s / norm;
}
int changed = 0; float maxAdd = 0;
for (int zi = 0; zi < res; zi++)
{
    for (int xi = 0; xi < res; xi++)
    {
        float x = origin.x + xi / (float)(res - 1) * size.x;
        float z = origin.z + zi / (float)(res - 1) * size.z;
        // Edges: none within 12 m of the terrain's border, full from 26 m.
        float edge = UnityEngine.Mathf.Min(UnityEngine.Mathf.Min(x - origin.x, origin.x + size.x - x), UnityEngine.Mathf.Min(z - origin.z, origin.z + size.z - z));
        float mask = UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(12f, 26f, edge));
        if (mask <= 0f) continue;
        foreach (var s in spots)
        {
            float d = UnityEngine.Mathf.Sqrt((x - s.x) * (x - s.x) + (z - s.z) * (z - s.z));
            mask *= UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(s.r, s.r + 10f, d));
        }
        // The lake (an ellipse round its water) and its shore.
        float lx = (x + 349f) / 44f, lz = (z + 19f) / 36f;
        mask *= UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(1f, 1.35f, UnityEngine.Mathf.Sqrt(lx * lx + lz * lz)));
        if (mask <= 0f) continue;
        mask *= UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(7f, 16f, DistTo(water, x, z)));
        float roadMask = UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(4.5f, 11f, DistTo(road, x, z)));
        if (mask <= 0f) continue;
        // Hummocks: soft, a little ridged so they read as tussocky ground; swells: broad rises and hollows.
        float hum = (Fbm(x / 12f, z / 12f, 3) - 0.5f) * 2f * 0.55f;
        float swell = (Fbm(x / 58f + 4.1f, z / 58f - 2.3f, 2) - 0.5f) * 2f * 2.2f;
        float add = (hum * roadMask + swell * UnityEngine.Mathf.Lerp(0.35f, 1f, roadMask)) * mask;
        h[zi, xi] = UnityEngine.Mathf.Clamp01(h[zi, xi] + add / size.y);
        changed++; maxAdd = UnityEngine.Mathf.Max(maxAdd, UnityEngine.Mathf.Abs(add));
    }
}
data.SetHeights(0, 0, h);
UnityEditor.EditorUtility.SetDirty(data);
return "relief: samples " + changed + " max ±" + maxAdd.ToString("F2") + " m";
