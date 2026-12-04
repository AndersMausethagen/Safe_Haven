// Prologue: the Morning Lake's two river mouths open again (the user, 2026-12-04: "the rivers that connect to the lake don't quite
// connect, there's terrain sticking out between them"). LakeShore.cs's sideways warp pushed meadow across the north stream's mouth
// and over the start of the river to the forest. Along each mouth (from the river's end knot ~12 m into the lake, and 8 m up the
// river) the ground is lowered under the lake's surface, as wide as the river with a soft 2.5 m bank, never raised; grass off the
// new water, mud on its edge; then the meadow is rebuilt so the rivers carve on top. LakeShore.cs now keeps both mouths too.
// Re-runnable. Rebake the NavMesh afterwards.
var t = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
var d = t.terrainData; var o = t.transform.position; var size = d.size;
WaterSurface lake = null; foreach (var w in UnityEngine.Object.FindObjectsByType<WaterSurface>(UnityEngine.FindObjectsInactive.Exclude)) if (w.name == "Morning Lake") lake = w;
float level = lake.transform.position.y;
var lakeCentre = lake.GetComponent<UnityEngine.Renderer>().bounds.center;
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Lake mouths");
var mouths = new System.Collections.Generic.List<(UnityEngine.Vector2 a, UnityEngine.Vector2 b, float half)>();
foreach (var f in UnityEngine.Object.FindObjectsByType<RiverFeature>(UnityEngine.FindObjectsInactive.Include))
{
    var sp = f.Spline; if (sp.Count < 2) continue;
    // The end that lies at the lake.
    var first = f.transform.TransformPoint((UnityEngine.Vector3)sp[0].Position); var last = f.transform.TransformPoint((UnityEngine.Vector3)sp[sp.Count - 1].Position);
    bool atStart = UnityEngine.Vector2.Distance(new UnityEngine.Vector2(first.x, first.z), new UnityEngine.Vector2(lakeCentre.x, lakeCentre.z)) < UnityEngine.Vector2.Distance(new UnityEngine.Vector2(last.x, last.z), new UnityEngine.Vector2(lakeCentre.x, lakeCentre.z));
    var end = atStart ? first : last; var next = f.transform.TransformPoint((UnityEngine.Vector3)sp[atStart ? 1 : sp.Count - 2].Position);
    var endXZ = new UnityEngine.Vector2(end.x, end.z);
    if (UnityEngine.Vector2.Distance(endXZ, new UnityEngine.Vector2(lakeCentre.x, lakeCentre.z)) > 45f) continue;
    var up = (new UnityEngine.Vector2(next.x, next.z) - endXZ).normalized;
    var into = (new UnityEngine.Vector2(lakeCentre.x, lakeCentre.z) - endXZ).normalized;
    float w = 1f; for (int k = 0; k < f.WidthAtKnots.Count; k++) if (k == (atStart ? 0 : sp.Count - 1)) w = f.WidthAtKnots[k];
    float half = f.Width * w * 0.5f + 0.5f;
    mouths.Add((endXZ + into * 12f, endXZ, half));      // into the lake
    mouths.Add((endXZ, endXZ + up * 8f, half));         // a little way up the river
}
float SegDist(UnityEngine.Vector2 p, UnityEngine.Vector2 a, UnityEngine.Vector2 b) { var ab = b - a; float tt = UnityEngine.Mathf.Clamp01(UnityEngine.Vector2.Dot(p - a, ab) / ab.sqrMagnitude); return UnityEngine.Vector2.Distance(p, a + ab * tt); }
// The meadow isn't square (300 x 200 m): a heightmap sample is a different length along x and z.
int hr = d.heightmapResolution; float cellX = size.x / (hr - 1), cellZ = size.z / (hr - 1);
var b = new UnityEngine.Bounds(lakeCentre, UnityEngine.Vector3.zero); foreach (var m in mouths) { b.Encapsulate(new UnityEngine.Vector3(m.a.x, 0, m.a.y)); b.Encapsulate(new UnityEngine.Vector3(m.b.x, 0, m.b.y)); }
b.Expand(new UnityEngine.Vector3(12f, 0f, 12f));
int x0 = UnityEngine.Mathf.Clamp((int)((b.min.x - o.x) / cellX), 0, hr - 1), x1 = UnityEngine.Mathf.Clamp((int)((b.max.x - o.x) / cellX), 0, hr - 1);
int z0 = UnityEngine.Mathf.Clamp((int)((b.min.z - o.z) / cellZ), 0, hr - 1), z1 = UnityEngine.Mathf.Clamp((int)((b.max.z - o.z) / cellZ), 0, hr - 1);
var h = d.GetHeights(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
int lowered = 0; float floor = level - 0.7f;
for (int zi = 0; zi <= z1 - z0; zi++)
    for (int xi = 0; xi <= x1 - x0; xi++)
    {
        var p = new UnityEngine.Vector2(o.x + (x0 + xi) * cellX, o.z + (z0 + zi) * cellZ);
        float pull = 0f;
        foreach (var m in mouths) pull = UnityEngine.Mathf.Max(pull, 1f - UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(m.half, m.half + 2.5f, SegDist(p, m.a, m.b))));
        if (pull <= 0f) continue;
        float y = o.y + h[zi, xi] * size.y;
        // The channel's floor under the lake's surface; its bank meets the ground.
        float want = UnityEngine.Mathf.Lerp(y, UnityEngine.Mathf.Min(y, floor), pull);
        if (want < y - 0.005f) { h[zi, xi] = (want - o.y) / size.y; lowered++; }
    }
d.SetHeights(x0, z0, h);
// Grass off what is under water now; mud at the edges.
int dr = d.detailResolution; int cleared = 0;
int dx0 = (int)((b.min.x - o.x) / size.x * dr), dx1 = (int)((b.max.x - o.x) / size.x * dr), dz0 = (int)((b.min.z - o.z) / size.z * dr), dz1 = (int)((b.max.z - o.z) / size.z * dr);
for (int pI = 0; pI < d.detailPrototypes.Length; pI++)
{
    var layer = d.GetDetailLayer(dx0, dz0, dx1 - dx0 + 1, dz1 - dz0 + 1, pI);
    for (int zi = 0; zi <= dz1 - dz0; zi++)
        for (int xi = 0; xi <= dx1 - dx0; xi++)
        {
            float x = o.x + (dx0 + xi + 0.5f) / dr * size.x, z = o.z + (dz0 + zi + 0.5f) / dr * size.z;
            if (layer[zi, xi] > 0 && t.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + o.y < level - 0.05f) { layer[zi, xi] = 0; cleared++; }
        }
    d.SetDetailLayer(dx0, dz0, pI, layer);
}
int aw = d.alphamapWidth, layers = d.terrainLayers.Length; int mud = -1; for (int i = 0; i < layers; i++) if (d.terrainLayers[i].name == "Muddy Bank") mud = i;
int ax0 = (int)((b.min.x - o.x) / size.x * aw), ax1 = (int)((b.max.x - o.x) / size.x * aw), az0 = (int)((b.min.z - o.z) / size.z * d.alphamapHeight), az1 = (int)((b.max.z - o.z) / size.z * d.alphamapHeight);
var a = d.GetAlphamaps(ax0, az0, ax1 - ax0 + 1, az1 - az0 + 1);
for (int zi = 0; zi <= az1 - az0; zi++)
    for (int xi = 0; xi <= ax1 - ax0; xi++)
    {
        var p = new UnityEngine.Vector2(o.x + (ax0 + xi + 0.5f) / aw * size.x, o.z + (az0 + zi + 0.5f) / d.alphamapHeight * size.z);
        float near = 0f; foreach (var m in mouths) near = UnityEngine.Mathf.Max(near, 1f - UnityEngine.Mathf.InverseLerp(m.half, m.half + 3f, SegDist(p, m.a, m.b)));
        if (near <= 0f) continue;
        float add = near * 0.7f;
        for (int l = 0; l < layers; l++) a[zi, xi, l] *= 1f - add;
        a[zi, xi, mud] += add;
    }
d.SetAlphamaps(ax0, az0, a);
UnityEditor.EditorUtility.SetDirty(d);
WorldBuilder.RebuildTerrain(t);
UnityEditor.AssetDatabase.SaveAssets();
var sb = new System.Text.StringBuilder("mouths " + mouths.Count / 2 + ", ground lowered at " + lowered + " samples, grass cleared " + cleared + ": ");
foreach (var m in mouths) sb.Append(m.b.ToString("F0") + " half " + m.half.ToString("F1") + "; ");
return sb.ToString();
