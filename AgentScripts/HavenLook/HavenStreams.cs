// The Haven's streams (world review 2026-12-04, designer P2 "the ring stream" and "canal-like streams"): their beds were pale rock
// paint that showed through the clear water as a bright canal, edged by an even pale bank band. In the Haven's TerrainData only
// (the scene untouched), along every RiverFeature:
// - the bed turns dark (silt and humus) with stony patches, a stony margin kept at the edges;
// - the pale bank band keeps to a thin ragged line at the water, moss and meadow beyond;
// - tall grass grows to the water in drifts on parts of each bank (reed-like), clear of the water itself.
// Run once (it reads the bed from the paint).
var terrain = UnityEngine.GameObject.Find("Safe Haven Terrain").GetComponent<UnityEngine.Terrain>();
var d = terrain.terrainData;
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Haven streams");
var origin = terrain.transform.position; var size = d.size;
int L(string nm) { for (int i = 0; i < d.terrainLayers.Length; i++) if (d.terrainLayers[i].name == nm) return i; return -1; }
int rock = L("Haven Rock"), bank = L("Haven Bank"), mud = L("Muddy Bank"), humus = L("Haven Humus"), lush = L("Haven Lush Moss"), meadow = L("Haven Meadow");
int aw = d.alphamapWidth, layers = d.terrainLayers.Length;
float cell = size.x / aw;
// The corridor of every stream (cells near a RiverFeature's line).
var corridor = new bool[aw, aw];
int rivers = 0;
foreach (var f in UnityEngine.Object.FindObjectsByType<RiverFeature>(UnityEngine.FindObjectsInactive.Exclude))
{
    if (terrain.GetComponent<WorldTerrain>() == null) break;
    rivers++;
    float maxW = 1f; for (int k = 0; k < f.WidthAtKnots.Count; k++) maxW = UnityEngine.Mathf.Max(maxW, f.WidthAtKnots[k]);
    float reach = f.Width * 0.5f * maxW * 1.3f + f.BankWidth + 3f;
    float len = UnityEngine.Splines.SplineUtility.CalculateLength(f.Spline, f.transform.localToWorldMatrix);
    int steps = UnityEngine.Mathf.Max(2, (int)(len / 1f));
    int rc = UnityEngine.Mathf.CeilToInt(reach / cell);
    for (int s = 0; s <= steps; s++)
    {
        var p = f.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(f.Spline, s / (float)steps));
        int cx = (int)((p.x - origin.x) / cell), cz = (int)((p.z - origin.z) / cell);
        for (int oz = -rc; oz <= rc; oz++) for (int ox = -rc; ox <= rc; ox++)
        {
            if (ox * ox + oz * oz > rc * rc) continue;
            int x = cx + ox, z = cz + oz; if (x < 0 || z < 0 || x >= aw || z >= aw) continue;
            corridor[z, x] = true;
        }
    }
}
var a = d.GetAlphamaps(0, 0, aw, aw);
// Bed cells, and the distance (cells) from each cell to the bed's edge: inside (in the bed) and outside (on the bank).
var bed = new bool[aw, aw];
for (int z = 0; z < aw; z++) for (int x = 0; x < aw; x++) bed[z, x] = corridor[z, x] && a[z, x, rock] >= 0.4f;
float[,] Chamfer(bool want)
{
    // Distance to the nearest cell where bed == want (two-pass 3-4 chamfer, in cells).
    var dist = new float[aw, aw];
    const float Big = 1e6f;
    for (int z = 0; z < aw; z++) for (int x = 0; x < aw; x++) dist[z, x] = bed[z, x] == want ? 0f : Big;
    for (int z = 0; z < aw; z++) for (int x = 0; x < aw; x++)
    {
        float v = dist[z, x];
        if (x > 0) v = UnityEngine.Mathf.Min(v, dist[z, x - 1] + 1f);
        if (z > 0) { v = UnityEngine.Mathf.Min(v, dist[z - 1, x] + 1f); if (x > 0) v = UnityEngine.Mathf.Min(v, dist[z - 1, x - 1] + 1.414f); if (x < aw - 1) v = UnityEngine.Mathf.Min(v, dist[z - 1, x + 1] + 1.414f); }
        dist[z, x] = v;
    }
    for (int z = aw - 1; z >= 0; z--) for (int x = aw - 1; x >= 0; x--)
    {
        float v = dist[z, x];
        if (x < aw - 1) v = UnityEngine.Mathf.Min(v, dist[z, x + 1] + 1f);
        if (z < aw - 1) { v = UnityEngine.Mathf.Min(v, dist[z + 1, x] + 1f); if (x < aw - 1) v = UnityEngine.Mathf.Min(v, dist[z + 1, x + 1] + 1.414f); if (x > 0) v = UnityEngine.Mathf.Min(v, dist[z + 1, x - 1] + 1.414f); }
        dist[z, x] = v;
    }
    return dist;
}
var toBed = Chamfer(true);    // on the bank: metres (cells) to the bed
var toBank = Chamfer(false);  // in the bed: cells to the bank
int bedCells = 0, bankCells = 0;
for (int z = 0; z < aw; z++)
    for (int x = 0; x < aw; x++)
    {
        if (!corridor[z, x]) continue;
        float wx = origin.x + (x + 0.5f) * cell, wz = origin.z + (z + 0.5f) * cell;
        float n = UnityEngine.Mathf.PerlinNoise(wx * 0.3f + 3f, wz * 0.3f - 11f);
        if (bed[z, x])
        {
            // Dark silt and humus with stony patches; a stony margin a metre wide at the edge.
            float inside = toBank[z, x] * cell;
            float stony = UnityEngine.Mathf.Max(1f - UnityEngine.Mathf.InverseLerp(0.6f, 1.6f, inside), UnityEngine.Mathf.InverseLerp(0.62f, 0.75f, n)) * 0.75f;
            float take = a[z, x, rock] * (1f - stony);
            a[z, x, rock] -= take;
            float silt = UnityEngine.Mathf.PerlinNoise(wx * 0.11f - 50f, wz * 0.11f + 20f);
            a[z, x, mud] += take * (0.4f + silt * 0.3f);
            a[z, x, humus] += take * (0.6f - silt * 0.3f);
            bedCells++;
        }
        else if (a[z, x, bank] > 0.05f)
        {
            float out1 = toBed[z, x] * cell;
            if (out1 > 6f) continue;
            float keep = 1f - UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(0.4f, 1.3f, out1 + (n - 0.5f) * 1.2f));
            float move = a[z, x, bank] * (1f - keep);
            a[z, x, bank] -= move;
            float wet = 1f - UnityEngine.Mathf.InverseLerp(1f, 3.5f, out1);
            // Wet bank moss is Lush Moss: Haven Mossy Ground would be a 15th painted layer, past the 14 the one-pass
            // terrain reads (TerrainSurface), and the whole Haven would fall back to four layers a pass.
            a[z, x, lush] += move * (0.5f + (1f - wet) * 0.2f + wet * 0.5f);
            a[z, x, meadow] += move * (1f - wet) * 0.3f;
            bankCells++;
        }
    }
d.SetAlphamaps(0, 0, a);
// Tall grass to the water in drifts on part of each bank.
int dr = d.detailResolution; float dcell = size.x / dr;
int D(string nm, string folder) { for (int i = 0; i < d.detailPrototypes.Length; i++) { var p = d.detailPrototypes[i].prototype; if (p != null && p.name == nm && UnityEditor.AssetDatabase.GetAssetPath(p).Contains(folder)) return i; } return -1; }
int havenTall = D("Tall Grass", "Safe Haven/Details"), bladeTall = D("Tall Grass", "Generated/Grass");
var ht = d.GetDetailLayer(0, 0, dr, dr, havenTall);
var bt = d.GetDetailLayer(0, 0, dr, dr, bladeTall);
int grass = 0;
for (int z = 0; z < dr; z++)
    for (int x = 0; x < dr; x++)
    {
        float wx = origin.x + (x + 0.5f) * dcell, wz = origin.z + (z + 0.5f) * dcell;
        int ax = UnityEngine.Mathf.Clamp((int)((wx - origin.x) / cell), 0, aw - 1), az = UnityEngine.Mathf.Clamp((int)((wz - origin.z) / cell), 0, aw - 1);
        if (!corridor[az, ax] || bed[az, ax]) continue;
        float out1 = toBed[az, ax] * cell;
        if (out1 < 0.5f || out1 > 4.5f) continue;
        float side = UnityEngine.Mathf.PerlinNoise(wx * 0.08f + 41f, wz * 0.08f - 7f);
        if (side < 0.48f) continue;
        float j = UnityEngine.Mathf.Repeat(UnityEngine.Mathf.Sin(x * 12.9898f + z * 78.233f) * 43758.547f, 1f);
        float thick = UnityEngine.Mathf.InverseLerp(0.48f, 0.66f, side) * (1f - UnityEngine.Mathf.InverseLerp(1.5f, 4.5f, out1));
        ht[z, x] = UnityEngine.Mathf.Max(ht[z, x], UnityEngine.Mathf.FloorToInt(2.5f * thick + j));
        bt[z, x] = UnityEngine.Mathf.Max(bt[z, x], UnityEngine.Mathf.FloorToInt(2.2f * thick + j * 0.8f));
        grass++;
    }
d.SetDetailLayer(0, 0, havenTall, ht);
d.SetDetailLayer(0, 0, bladeTall, bt);
UnityEditor.EditorUtility.SetDirty(d);
UnityEditor.AssetDatabase.SaveAssets();
return "rivers " + rivers + "; bed cells " + bedCells + ", bank cells " + bankCells + ", shore grass cells " + grass;
