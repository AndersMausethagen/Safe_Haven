// The Haven's roads in the middle ring (world review 2026-12-04, designer P2 "paths": "the radial roads are straight red-brown stripes;
// apply the natural look in grey-brown"). In the Haven's TerrainData only (the scene untouched), within 14-240 m of the portal:
// - the road's edge goes ragged (fine noise, ~2 m) and its width wanders by about a metre either way (coarse noise, ~20 m);
// - the road paint turns grey-brown (the red Haven Path mixed with Haven Litter and a little Cliff Rock grit), with the odd grassy
//   patch on it;
// - grass grows back where the edge drew in and thins where it spread.
// Not re-runnable on top of itself (it reads the road from the paint): run once.
var terrain = UnityEngine.GameObject.Find("Safe Haven Terrain").GetComponent<UnityEngine.Terrain>();
var d = terrain.terrainData;
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Haven paths");
var origin = terrain.transform.position; var size = d.size;
int L(string n) { for (int i = 0; i < d.terrainLayers.Length; i++) if (d.terrainLayers[i].name == n) return i; return -1; }
int path = L("Haven Path"), litter = L("Haven Litter"), grit = L("Cliff Rock"), meadow = L("Haven Meadow"), lush = L("Haven Lush Moss");
int rock = L("Haven Rock"), bank = L("Haven Bank");
int aw = d.alphamapWidth, layers = d.terrainLayers.Length;
float cell = size.x / aw;
const float Reach = 240f;
int x0 = (int)((-Reach - 10f - origin.x) / cell), z0 = (int)((-Reach - 10f - origin.z) / cell);
int n = (int)((2f * Reach + 20f) / cell);
var a = d.GetAlphamaps(x0, z0, n, n);
float X(int xi) => origin.x + (x0 + xi + 0.5f) * cell;
float Z(int zi) => origin.z + (z0 + zi + 0.5f) * cell;
var road = new float[n, n];
for (int zi = 0; zi < n; zi++) for (int xi = 0; xi < n; xi++)
    road[zi, xi] = (a[zi, xi, rock] + a[zi, xi, bank]) > 0.3f ? 0f : UnityEngine.Mathf.InverseLerp(0.35f, 0.85f, a[zi, xi, path]);
// Blur ~2.5 m (two box passes each way): a gradient across the edge for the noise to cut.
float[,] Blur(float[,] src, int r)
{
    var tmp = new float[n, n]; var dst = new float[n, n];
    for (int zi = 0; zi < n; zi++) { float s = 0; int c = 0; for (int xi = -r; xi < n + r; xi++) { if (xi + r < n) { s += src[zi, xi + r]; c++; } if (xi - r - 1 >= 0) { s -= src[zi, xi - r - 1]; c--; } if (xi >= 0 && xi < n) tmp[zi, xi] = s / UnityEngine.Mathf.Max(1, c); } }
    for (int xi = 0; xi < n; xi++) { float s = 0; int c = 0; for (int zi = -r; zi < n + r; zi++) { if (zi + r < n) { s += tmp[zi + r, xi]; c++; } if (zi - r - 1 >= 0) { s -= tmp[zi - r - 1, xi]; c--; } if (zi >= 0 && zi < n) dst[zi, xi] = s / UnityEngine.Mathf.Max(1, c); } }
    return dst;
}
int br = UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(1.3f / cell));
var blurred = Blur(Blur(road, br), br);
var newRoad = new float[n, n];
int changed = 0;
for (int zi = 0; zi < n; zi++)
    for (int xi = 0; xi < n; xi++)
    {
        float x = X(xi), z = Z(zi), r = UnityEngine.Mathf.Sqrt(x * x + z * z);
        newRoad[zi, xi] = road[zi, xi];
        float b = blurred[zi, xi];
        if (b < 0.02f || r < 14f || r > Reach || (a[zi, xi, rock] + a[zi, xi, bank]) > 0.3f) continue;
        float fine = UnityEngine.Mathf.PerlinNoise(x * 0.45f + 13f, z * 0.45f - 5f);
        float wander = UnityEngine.Mathf.PerlinNoise(x * 0.05f + 100f, z * 0.05f + 31f);
        // Near the portal the roads keep their shape (a gentler edge).
        float wild = UnityEngine.Mathf.InverseLerp(14f, 40f, r);
        float th = 0.5f + ((wander - 0.5f) * 0.4f + (fine - 0.5f) * 0.5f) * wild;
        float nr = UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(th - 0.1f, th + 0.1f, b));
        // The odd grassy patch on the way.
        float patch = UnityEngine.Mathf.PerlinNoise(x * 0.22f - 40f, z * 0.22f + 9f);
        nr *= 1f - UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(0.72f, 0.85f, patch)) * 0.5f * wild;
        newRoad[zi, xi] = nr;
        float r0 = road[zi, xi];
        // The ground beside: the cell's own (without the road) where it was mostly meadow, else the meadow's usual mix.
        var baseMix = new float[layers];
        if (r0 < 0.3f)
        {
            float sum = 0f; for (int l = 0; l < layers; l++) { baseMix[l] = a[zi, xi, l]; sum += baseMix[l]; }
            for (int l = 0; l < layers; l++) baseMix[l] /= UnityEngine.Mathf.Max(1e-4f, sum);
        }
        else { baseMix[meadow] = 0.55f; baseMix[lush] = 0.25f; baseMix[path] = 0.2f; }
        // The road: grey-brown, greyer in places.
        float grey = UnityEngine.Mathf.PerlinNoise(x * 0.12f + 7f, z * 0.12f + 77f);
        float wLitter = 0.25f + grey * 0.2f, wGrit = 0.1f + grey * 0.12f, wPath = 1f - wLitter - wGrit;
        for (int l = 0; l < layers; l++) a[zi, xi, l] = (1f - nr) * baseMix[l];
        a[zi, xi, path] += nr * wPath; a[zi, xi, litter] += nr * wLitter; a[zi, xi, grit] += nr * wGrit;
        changed++;
    }
d.SetAlphamaps(x0, z0, a);
// Grass: back where the road drew in (as the nearest meadow beside it has), thinner where it spread.
int dr = d.detailResolution; float dcell = size.x / dr;
int dx0 = (int)((-Reach - 10f - origin.x) / dcell), dz0 = (int)((-Reach - 10f - origin.z) / dcell), dn = (int)((2f * Reach + 20f) / dcell);
int protos = d.detailPrototypes.Length;
var layersD = new int[protos][,];
for (int p = 0; p < protos; p++) layersD[p] = d.GetDetailLayer(dx0, dz0, dn, dn, p);
float RoadAt(float[,] m, float x, float z) { int xi = UnityEngine.Mathf.Clamp((int)((x - origin.x) / cell) - x0, 0, n - 1), zi = UnityEngine.Mathf.Clamp((int)((z - origin.z) / cell) - z0, 0, n - 1); return m[zi, xi]; }
int regrown = 0, thinned = 0;
int search = UnityEngine.Mathf.CeilToInt(3.5f / dcell);
for (int zi = 0; zi < dn; zi++)
    for (int xi = 0; xi < dn; xi++)
    {
        float x = origin.x + (dx0 + xi + 0.5f) * dcell, z = origin.z + (dz0 + zi + 0.5f) * dcell;
        float before = RoadAt(road, x, z), after = RoadAt(newRoad, x, z);
        if (after > before + 0.3f)
        {
            for (int p = 0; p < protos; p++) layersD[p][zi, xi] = layersD[p][zi, xi] / 4;
            thinned++;
        }
        else if (before > 0.5f && after < 0.3f)
        {
            // The nearest cell beside the old road: its grass.
            int bx = -1, bz = -1; float best = 1e9f;
            for (int s = 1; s <= search && bx < 0; s++)
                for (int oz = -s; oz <= s; oz++)
                    for (int ox = -s; ox <= s; ox++)
                    {
                        if (UnityEngine.Mathf.Max(UnityEngine.Mathf.Abs(ox), UnityEngine.Mathf.Abs(oz)) != s) continue;
                        int cx = xi + ox, cz = zi + oz; if (cx < 0 || cz < 0 || cx >= dn || cz >= dn) continue;
                        float wx = origin.x + (dx0 + cx + 0.5f) * dcell, wz = origin.z + (dz0 + cz + 0.5f) * dcell;
                        if (RoadAt(road, wx, wz) < 0.15f && RoadAt(newRoad, wx, wz) < 0.3f) { float dd = ox * ox + oz * oz; if (dd < best) { best = dd; bx = cx; bz = cz; } }
                    }
            if (bx >= 0) { for (int p = 0; p < protos; p++) layersD[p][zi, xi] = layersD[p][bz, bx]; regrown++; }
        }
    }
for (int p = 0; p < protos; p++) d.SetDetailLayer(dx0, dz0, p, layersD[p]);
UnityEditor.EditorUtility.SetDirty(d);
UnityEditor.AssetDatabase.SaveAssets();
return "road cells repainted " + changed + "; grass regrown " + regrown + ", thinned " + thinned + " (cell " + cell.ToString("F2") + " m)";
