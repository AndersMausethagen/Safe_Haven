// Prologue: the Morning Lake's shoreline (world review 2026-12-04, designer P2 "the lake is a blob ... make the shoreline
// irregular"). The ground in a band round the waterline (2.5 m under to 2 m over the water) is warped sideways by noise (~16 m
// coves and points, ~6 m wiggles, up to ~4.5 m) with a little lift on top, so the waterline swings in and out however steep the bank. The north shore by the
// Fishing Spot (-345,12) and the camp stream's mouth keep their line (faded out within 10 m). Newly flooded ground loses its grass;
// newly dry ground gets wet mud paint. Run once (it reads the shore from the heights). Rebuild/rebake the NavMesh afterwards.
var t = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
var d = t.terrainData; var o = t.transform.position; var size = d.size;
WaterSurface lake = null; foreach (var w in UnityEngine.Object.FindObjectsByType<WaterSurface>(UnityEngine.FindObjectsInactive.Exclude)) if (w.name == "Morning Lake") lake = w;
float level = lake.transform.position.y;
var b = lake.GetComponent<UnityEngine.Renderer>().bounds; b.Expand(new UnityEngine.Vector3(14f, 0f, 14f));
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Lake shore");
int hr = d.heightmapResolution;
int x0 = UnityEngine.Mathf.Clamp((int)((b.min.x - o.x) / size.x * (hr - 1)), 0, hr - 1), x1 = UnityEngine.Mathf.Clamp((int)((b.max.x - o.x) / size.x * (hr - 1)), 0, hr - 1);
int z0 = UnityEngine.Mathf.Clamp((int)((b.min.z - o.z) / size.z * (hr - 1)), 0, hr - 1), z1 = UnityEngine.Mathf.Clamp((int)((b.max.z - o.z) / size.z * (hr - 1)), 0, hr - 1);
var h = d.GetHeights(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
// The Fishing Spot, and both river mouths (the north stream's and the river to the forest's): warping them dammed the rivers.
var keep = new[] { new UnityEngine.Vector2(-345f, 12f), new UnityEngine.Vector2(-345f, 3f), new UnityEngine.Vector2(-320f, -22f) };
int moved = 0, flooded = 0, dried = 0;
var wasWet = new bool[z1 - z0 + 1, x1 - x0 + 1]; var isWet = new bool[z1 - z0 + 1, x1 - x0 + 1];
// The ground near the waterline is warped sideways (sampled from up to ~4.5 m away along a noise field), so the shore swings in
// coves and points however steep the bank; a little lift and drop on top roughens the line.
var src = (float[,])h.Clone();
int W = x1 - x0, Hn = z1 - z0; float cell = size.x / (hr - 1);
float Src(float fx, float fz) { fx = UnityEngine.Mathf.Clamp(fx, 0, W); fz = UnityEngine.Mathf.Clamp(fz, 0, Hn); int ix = UnityEngine.Mathf.Min((int)fx, W - 1), iz = UnityEngine.Mathf.Min((int)fz, Hn - 1); float tx = fx - ix, tz = fz - iz;
    return UnityEngine.Mathf.Lerp(UnityEngine.Mathf.Lerp(src[iz, ix], src[iz, ix + 1], tx), UnityEngine.Mathf.Lerp(src[iz + 1, ix], src[iz + 1, ix + 1], tx), tz); }
for (int zi = 0; zi <= z1 - z0; zi++)
    for (int xi = 0; xi <= x1 - x0; xi++)
    {
        float x = o.x + (x0 + xi) / (float)(hr - 1) * size.x, z = o.z + (z0 + zi) / (float)(hr - 1) * size.z;
        float y = o.y + src[zi, xi] * size.y;
        wasWet[zi, xi] = y < level; isWet[zi, xi] = wasWet[zi, xi];
        float dy = y - level;
        if (dy < -2.5f || dy > 2f) continue;
        float band = UnityEngine.Mathf.SmoothStep(0f, 1f, dy < 0f ? 1f - (-dy / 2.5f) : 1f - dy / 2f);
        float fade = 1f;
        foreach (var k in keep) fade = UnityEngine.Mathf.Min(fade, UnityEngine.Mathf.InverseLerp(5f, 14f, UnityEngine.Vector2.Distance(new UnityEngine.Vector2(x, z), k)));
        float wx = (UnityEngine.Mathf.PerlinNoise(x * 0.06f + 311f, z * 0.06f - 57f) - 0.5f) * 2f + (UnityEngine.Mathf.PerlinNoise(x * 0.17f + 7f, z * 0.17f) - 0.5f) * 0.7f;
        float wz = (UnityEngine.Mathf.PerlinNoise(x * 0.06f - 140f, z * 0.06f + 23f) - 0.5f) * 2f + (UnityEngine.Mathf.PerlinNoise(x * 0.17f, z * 0.17f + 71f) - 0.5f) * 0.7f;
        float reach = 4.5f * band * fade / cell;
        float warped = Src(xi + wx * reach, zi + wz * reach);
        float lift = (UnityEngine.Mathf.PerlinNoise(x * 0.2f - 13f, z * 0.2f + 91f) - 0.5f) * 0.5f * band * fade / size.y;
        h[zi, xi] = UnityEngine.Mathf.Clamp01(warped + lift);
        isWet[zi, xi] = o.y + h[zi, xi] * size.y < level;
        moved++;
        if (isWet[zi, xi] && !wasWet[zi, xi]) flooded++; else if (!isWet[zi, xi] && wasWet[zi, xi]) dried++;
    }
d.SetHeights(x0, z0, h);
// Grass off what went under; mud on what came up.
int aw = d.alphamapWidth, ah = d.alphamapHeight, layers = d.terrainLayers.Length;
int L(string nm) { for (int i = 0; i < layers; i++) if (d.terrainLayers[i].name == nm) return i; return -1; }
int mud = L("Muddy Bank");
int ax0 = (int)((b.min.x - o.x) / size.x * aw), ax1 = (int)((b.max.x - o.x) / size.x * aw), az0 = (int)((b.min.z - o.z) / size.z * ah), az1 = (int)((b.max.z - o.z) / size.z * ah);
var a = d.GetAlphamaps(ax0, az0, ax1 - ax0 + 1, az1 - az0 + 1);
bool Was(float x, float z, bool[,] grid) { int xi = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt((x - o.x) / size.x * (hr - 1)) - x0, 0, x1 - x0), zi = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt((z - o.z) / size.z * (hr - 1)) - z0, 0, z1 - z0); return grid[zi, xi]; }
for (int zi = 0; zi <= az1 - az0; zi++)
    for (int xi = 0; xi <= ax1 - ax0; xi++)
    {
        float x = o.x + (ax0 + xi + 0.5f) / aw * size.x, z = o.z + (az0 + zi + 0.5f) / ah * size.z;
        if (Was(x, z, wasWet) && !Was(x, z, isWet))
        {
            for (int l = 0; l < layers; l++) a[zi, xi, l] *= 0.45f;
            a[zi, xi, mud] += 0.55f;
        }
    }
d.SetAlphamaps(ax0, az0, a);
int dr = d.detailResolution;
int dx0 = (int)((b.min.x - o.x) / size.x * dr), dx1 = (int)((b.max.x - o.x) / size.x * dr), dz0 = (int)((b.min.z - o.z) / size.z * dr), dz1 = (int)((b.max.z - o.z) / size.z * dr);
int cleared = 0;
for (int p = 0; p < d.detailPrototypes.Length; p++)
{
    var layer = d.GetDetailLayer(dx0, dz0, dx1 - dx0 + 1, dz1 - dz0 + 1, p);
    for (int zi = 0; zi <= dz1 - dz0; zi++)
        for (int xi = 0; xi <= dx1 - dx0; xi++)
        {
            float x = o.x + (dx0 + xi + 0.5f) / dr * size.x, z = o.z + (dz0 + zi + 0.5f) / dr * size.z;
            if (layer[zi, xi] > 0 && Was(x, z, isWet) && t.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + o.y < level - 0.05f) { layer[zi, xi] = 0; cleared++; }
        }
    d.SetDetailLayer(dx0, dz0, p, layer);
}
UnityEditor.EditorUtility.SetDirty(d);
UnityEditor.AssetDatabase.SaveAssets();
return "shore cells moved " + moved + " (flooded " + flooded + ", dried " + dried + "); grass cleared " + cleared;
