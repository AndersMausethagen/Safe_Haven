// The Haven's ponds and meres (world review 2026-12-04, designer P1 "ponds and outcrops read as craters": "pale sand halos look like
// pits"). For each still water with a shoreline, in the Haven's TerrainData only (the scene is untouched): the bed under the water
// turns to dark silt (pale sand showed through the shallows as a bright ring); the pale bank paint keeps
// to a thin ragged line at the water; past it, dark mud and lush moss take over within 6 m; tall grass (the Haven's own
// and the blade grass) grows thick to the bank in reed-like drifts on part of each shore. Re-runnable: it moves bank paint that is
// still there and sets the grass from noise.
var terrain = UnityEngine.GameObject.Find("Safe Haven Terrain").GetComponent<UnityEngine.Terrain>();
var d = terrain.terrainData;
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Haven ponds");
var origin = terrain.transform.position; var size = d.size;
int L(string n) { for (int i = 0; i < d.terrainLayers.Length; i++) if (d.terrainLayers[i].name == n) return i; return -1; }
int bank = L("Haven Bank"), damp = L("Damp Earth"), lush = L("Haven Lush Moss"), mud = L("Muddy Bank");
int D(string n, string folder) { for (int i = 0; i < d.detailPrototypes.Length; i++) { var p = d.detailPrototypes[i].prototype; if (p != null && p.name == n && UnityEditor.AssetDatabase.GetAssetPath(p).Contains(folder)) return i; } return -1; }
int havenTall = D("Tall Grass", "Safe Haven/Details"), bladeTall = D("Tall Grass", "Generated/Grass");
int aw = d.alphamapWidth, ah = d.alphamapHeight, layers = d.terrainLayers.Length, dr = d.detailResolution;
int ponds = 0, painted = 0, grass = 0;
foreach (var w in UnityEngine.Object.FindObjectsByType<WaterSurface>(UnityEngine.FindObjectsInactive.Exclude))
{
    if (!w.IsStill || !w.HasShoreline) continue;
    var r = w.GetComponent<UnityEngine.Renderer>(); if (r == null) continue;
    var b = r.bounds; b.Expand(new UnityEngine.Vector3(16f, 0f, 16f));
    if (b.max.x < origin.x || b.min.x > origin.x + size.x || b.max.z < origin.z || b.min.z > origin.z + size.z) continue;
    // Big lakes keep their beaches: only ponds and meres up to ~90 m across.
    if (r.bounds.size.x > 90f || r.bounds.size.z > 90f) continue;
    ponds++;
    int x0 = UnityEngine.Mathf.Clamp((int)((b.min.x - origin.x) / size.x * aw), 0, aw - 1), x1 = UnityEngine.Mathf.Clamp((int)((b.max.x - origin.x) / size.x * aw), 0, aw - 1);
    int z0 = UnityEngine.Mathf.Clamp((int)((b.min.z - origin.z) / size.z * ah), 0, ah - 1), z1 = UnityEngine.Mathf.Clamp((int)((b.max.z - origin.z) / size.z * ah), 0, ah - 1);
    var a = d.GetAlphamaps(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
    for (int zi = 0; zi <= z1 - z0; zi++)
        for (int xi = 0; xi <= x1 - x0; xi++)
        {
            float x = origin.x + (x0 + xi + 0.5f) / aw * size.x, z = origin.z + (z0 + zi + 0.5f) / ah * size.z;
            float dist = w.ShorelineDistance(x, z);
            if (dist > 9f) continue;
            // "Damp Earth" is a pale yellow (sRGB ~156,152,95): an earlier run of this script painted it here as the wet band and
            // brightened the ring. Turned into dark mud and moss.
            if (a[zi, xi, damp] > 0f) { float was = a[zi, xi, damp]; a[zi, xi, damp] = 0f; a[zi, xi, mud] += was * (dist < 0f ? 1f : 0.5f); a[zi, xi, lush] += dist < 0f ? 0f : was * 0.5f; }
            if (a[zi, xi, bank] < 0.05f) continue;
            float n = UnityEngine.Mathf.PerlinNoise(x * 0.35f, z * 0.35f);
            if (dist < 0f)
            {
                // The bed: dark silt, not sand (pale sand through clear shallows read as a bright ring, a crater from above); a
                // little of the bank's grit stays at the waterline.
                float silt = UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(0.3f, -0.7f, dist + (n - 0.5f) * 0.6f)) * 0.9f;
                float bed = a[zi, xi, bank] * silt;
                a[zi, xi, bank] -= bed; a[zi, xi, mud] += bed;
                painted++;
                continue;
            }
            float keepBank = 1f - UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(0.05f, 0.6f, dist + (n - 0.5f) * 0.5f));
            float move = a[zi, xi, bank] * (1f - keepBank);
            a[zi, xi, bank] -= move;
            float wet = 1f - UnityEngine.Mathf.InverseLerp(1.5f, 6f, dist);
            a[zi, xi, mud] += move * wet * 0.6f;
            a[zi, xi, lush] += move * (1f - wet * 0.6f);
            painted++;
        }
    d.SetAlphamaps(x0, z0, a);
    int dx0 = UnityEngine.Mathf.Clamp((int)((b.min.x - origin.x) / size.x * dr), 0, dr - 1), dx1 = UnityEngine.Mathf.Clamp((int)((b.max.x - origin.x) / size.x * dr), 0, dr - 1);
    int dz0 = UnityEngine.Mathf.Clamp((int)((b.min.z - origin.z) / size.z * dr), 0, dr - 1), dz1 = UnityEngine.Mathf.Clamp((int)((b.max.z - origin.z) / size.z * dr), 0, dr - 1);
    var ht = d.GetDetailLayer(dx0, dz0, dx1 - dx0 + 1, dz1 - dz0 + 1, havenTall);
    var bt = d.GetDetailLayer(dx0, dz0, dx1 - dx0 + 1, dz1 - dz0 + 1, bladeTall);
    for (int zi = 0; zi <= dz1 - dz0; zi++)
        for (int xi = 0; xi <= dx1 - dx0; xi++)
        {
            float x = origin.x + (dx0 + xi + 0.5f) / dr * size.x, z = origin.z + (dz0 + zi + 0.5f) / dr * size.z;
            float dist = w.ShorelineDistance(x, z);
            if (dist < 0.6f || dist > 5f) continue;
            // Reed-like drifts on part of each shore (noise round it), thinning away from the water.
            float side = UnityEngine.Mathf.PerlinNoise(x * 0.09f + 41f, z * 0.09f - 7f);
            if (side < 0.45f) continue;
            float j = UnityEngine.Mathf.Repeat(UnityEngine.Mathf.Sin((dx0 + xi) * 12.9898f + (dz0 + zi) * 78.233f) * 43758.547f, 1f);
            float thick = UnityEngine.Mathf.InverseLerp(0.45f, 0.65f, side) * (1f - UnityEngine.Mathf.InverseLerp(1.5f, 5f, dist));
            ht[zi, xi] = UnityEngine.Mathf.Max(ht[zi, xi], UnityEngine.Mathf.FloorToInt(2.5f * thick + j));
            bt[zi, xi] = UnityEngine.Mathf.Max(bt[zi, xi], UnityEngine.Mathf.FloorToInt(2.2f * thick + j * 0.8f));
            grass++;
        }
    d.SetDetailLayer(dx0, dz0, havenTall, ht);
    d.SetDetailLayer(dx0, dz0, bladeTall, bt);
}
UnityEditor.EditorUtility.SetDirty(d);
UnityEditor.AssetDatabase.SaveAssets();
return "ponds " + ponds + ", bank cells repainted " + painted + ", shore grass cells " + grass;
