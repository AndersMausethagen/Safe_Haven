// Run once: the drifts are set from noise, but each run takes one more short-grass clump from every drift cell.
// Prologue meadow growth in drifts (world review 2026-12-04, artist C1 "flowers in drifts, not salt-and-pepper", designer P2 "the
// lawn"): tall grass gathers in drifts over about a quarter of the open meadow (more in hollows and round rocks, fences and walls),
// yellow and white flowers grow in clumps 4-9 m across instead of evenly, heather keeps to its patches, and the bright forest ferns
// leave the open sun (kept within 6 m of trees and in groves). Kept off the road, the water, the camp and the sparring ground.
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
var d = meadow.terrainData;
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Meadow drifts");
float x0 = meadow.transform.position.x, z0 = meadow.transform.position.z, y0 = meadow.transform.position.y;
int D(string n) { for (int i = 0; i < d.detailPrototypes.Length; i++) if (d.detailPrototypes[i].prototype != null && d.detailPrototypes[i].prototype.name == n) return i; return -1; }
int shortD = D("Short Grass"), tallD = D("Tall Grass"), fernD = D("Fern"), heatherD = D("Heather"), whiteD = D("White Flowers"), yellowD = D("Yellow Flowers");
System.Collections.Generic.List<UnityEngine.Vector3[]> Lines(params string[] names)
{
    var list = new System.Collections.Generic.List<UnityEngine.Vector3[]>();
    foreach (var f in UnityEngine.Object.FindObjectsByType<WorldFeature>(UnityEngine.FindObjectsInactive.Exclude))
    {
        if (System.Array.IndexOf(names, f.name) < 0) continue;
        var pts = new System.Collections.Generic.List<UnityEngine.Vector3>();
        for (int i = 0; i <= 120; i++) pts.Add(f.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(f.Spline, i / 120f)));
        list.Add(pts.ToArray());
    }
    return list;
}
var road = Lines("The Old Road (Meadow)");
var water = Lines("River to the Forest", "Stream from the North");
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
// Things that gather grass round their feet, and trees (shade for ferns).
var rocks = new System.Collections.Generic.List<UnityEngine.Bounds>();
var trees = new System.Collections.Generic.List<UnityEngine.Vector2>();
foreach (var r in UnityEngine.Object.FindObjectsByType<UnityEngine.Renderer>(UnityEngine.FindObjectsInactive.Exclude))
{
    var b = r.bounds;
    if (b.center.x < -400f || b.center.x > -100f || b.center.z < -100f || b.center.z > 100f) continue;
    if (r.GetComponentInParent<ChoppableTree>() != null) { trees.Add(new UnityEngine.Vector2(b.center.x, b.center.z)); continue; }
    if (r.GetComponentInParent<UnityEngine.Collider>() != null && b.size.y < 6f && b.size.x < 16f && r.GetComponentInParent<UnityEngine.Terrain>() == null && r.GetComponentInParent<WaterSurface>() == null) rocks.Add(b);
}
var treeGrid = new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<UnityEngine.Vector2>>();
long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;
foreach (var t in trees) { long k = Key(UnityEngine.Mathf.FloorToInt(t.x / 8f), UnityEngine.Mathf.FloorToInt(t.y / 8f)); if (!treeGrid.TryGetValue(k, out var l)) treeGrid[k] = l = new System.Collections.Generic.List<UnityEngine.Vector2>(); l.Add(t); }
bool NearTree(float x, float z, float r)
{
    int cx = UnityEngine.Mathf.FloorToInt(x / 8f), cz = UnityEngine.Mathf.FloorToInt(z / 8f);
    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) if (treeGrid.TryGetValue(Key(cx + i, cz + j), out var l)) foreach (var t in l) if ((t - new UnityEngine.Vector2(x, z)).sqrMagnitude < r * r) return true;
    return false;
}
float NearRock(float x, float z)
{
    float best = 0f;
    foreach (var b in rocks)
    {
        float dx = UnityEngine.Mathf.Max(b.min.x - x, 0f, x - b.max.x), dz = UnityEngine.Mathf.Max(b.min.z - z, 0f, z - b.max.z);
        float dist = UnityEngine.Mathf.Sqrt(dx * dx + dz * dz);
        if (dist < 2.5f && dist > 0.01f) best = UnityEngine.Mathf.Max(best, 1f - dist / 2.5f);
    }
    return best;
}
float Hollow(float x, float z)
{
    // How far below the ground 8 m round the point is (metres).
    float h = meadow.SampleHeight(new UnityEngine.Vector3(x, 0, z));
    float avg = 0f; for (int i = 0; i < 6; i++) { float a = i * 1.047f; avg += meadow.SampleHeight(new UnityEngine.Vector3(x + UnityEngine.Mathf.Cos(a) * 8f, 0, z + UnityEngine.Mathf.Sin(a) * 8f)); }
    return avg / 6f - h;
}
var keepClear = new (float x, float z, float r)[] { (-364f, 50f, 9f), (-353f, 45f, 6f), (-362.6f, 44.2f, 3f), (-345f, 12f, 4f) };

int dr = d.detailResolution;
var shortL = d.GetDetailLayer(0, 0, dr, dr, shortD); var tallL = d.GetDetailLayer(0, 0, dr, dr, tallD);
var fernL = d.GetDetailLayer(0, 0, dr, dr, fernD); var heatherL = d.GetDetailLayer(0, 0, dr, dr, heatherD);
var whiteL = d.GetDetailLayer(0, 0, dr, dr, whiteD); var yellowL = d.GetDetailLayer(0, 0, dr, dr, yellowD);
int tallCells = 0, flowerCells = 0, fernsGone = 0, heatherGone = 0;
for (int zi = 0; zi < dr; zi++)
    for (int xi = 0; xi < dr; xi++)
    {
        float x = x0 + (xi + 0.5f) / dr * d.size.x, z = z0 + (zi + 0.5f) / dr * d.size.z;
        // Only where the meadow already grows grass (not on paths, water, rock).
        if (shortL[zi, xi] == 0 && tallL[zi, xi] == 0) continue;
        bool clear = false;
        foreach (var k in keepClear) if ((x - k.x) * (x - k.x) + (z - k.z) * (z - k.z) < k.r * k.r) clear = true;
        if (clear || DistTo(road, x, z) < 3.2f || DistTo(water, x, z) < 3.5f) continue;
        float j = UnityEngine.Mathf.Repeat(UnityEngine.Mathf.Sin(xi * 12.9898f + zi * 78.233f) * 43758.547f, 1f);
        // Tall-grass drifts: broad noise patches, more in hollows and round rocks, fences and walls.
        float drift = UnityEngine.Mathf.PerlinNoise(x * 0.055f + 13.1f, z * 0.055f - 4.7f) * 0.75f + UnityEngine.Mathf.PerlinNoise(x * 0.17f, z * 0.17f + 9f) * 0.25f;
        drift += UnityEngine.Mathf.Clamp01(Hollow(x, z) * 0.6f) * 0.25f + NearRock(x, z) * 0.45f;
        if (drift > 0.6f)
        {
            float amount = UnityEngine.Mathf.InverseLerp(0.6f, 0.78f, drift);
            tallL[zi, xi] = UnityEngine.Mathf.Max(tallL[zi, xi], UnityEngine.Mathf.FloorToInt(1.6f * amount + j));
            if (tallL[zi, xi] > 0) { shortL[zi, xi] = UnityEngine.Mathf.Max(0, shortL[zi, xi] - 1); tallCells++; }
        }
        // Flower clumps: yellow (buttercups) and white (anemones, daisies) in their own patches, a few strays.
        float yellow = UnityEngine.Mathf.PerlinNoise(x * 0.16f + 71f, z * 0.16f - 33f), white = UnityEngine.Mathf.PerlinNoise(x * 0.14f - 52f, z * 0.14f + 18f);
        yellowL[zi, xi] = yellow > 0.72f ? UnityEngine.Mathf.FloorToInt(1.4f * UnityEngine.Mathf.InverseLerp(0.72f, 0.85f, yellow) + j) : (j > 0.997f ? 1 : 0);
        whiteL[zi, xi] = white > 0.74f ? UnityEngine.Mathf.FloorToInt(1.3f * UnityEngine.Mathf.InverseLerp(0.74f, 0.86f, white) + j * 0.9f) : (j < 0.002f ? 1 : 0);
        if (yellowL[zi, xi] + whiteL[zi, xi] > 0) flowerCells++;
        // Heather keeps to its patches.
        if (heatherL[zi, xi] > 0 && UnityEngine.Mathf.PerlinNoise(x * 0.09f + 5f, z * 0.09f + 5f) < 0.5f) { heatherL[zi, xi] = 0; heatherGone++; }
        // Ferns leave the open sun.
        if (fernL[zi, xi] > 0 && !NearTree(x, z, 6f)) { fernL[zi, xi] = 0; fernsGone++; }
    }
d.SetDetailLayer(0, 0, shortD, shortL); d.SetDetailLayer(0, 0, tallD, tallL); d.SetDetailLayer(0, 0, fernD, fernL);
d.SetDetailLayer(0, 0, heatherD, heatherL); d.SetDetailLayer(0, 0, whiteD, whiteL); d.SetDetailLayer(0, 0, yellowD, yellowL);
UnityEditor.EditorUtility.SetDirty(d);
return "tall cells " + tallCells + ", flower cells " + flowerCells + ", ferns gone " + fernsGone + ", heather gone " + heatherGone + " (rocks " + rocks.Count + ", trees " + trees.Count + ")";
