// The Haven's middle zone, the lawn (2026-12-04): its own grass (Art/Vegetation/Safe Haven/Details) is short card tufts that read
// as ground texture from the game camera, even thickened. The Haven terrain already carries the prologue's camera-facing blade
// grass (Art/Generated/Grass, unused here); this grows it through the ring 55-230 m wherever the meadow grows grass: a lawn of
// short blades (1-2 a 1 m cell by noise) and tall blades where HavenMiddle.cs laid its drifts. Re-runnable (sets, not adds).
var terrain = UnityEngine.GameObject.Find("Safe Haven Terrain").GetComponent<UnityEngine.Terrain>();
var d = terrain.terrainData;
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Haven blade grass");
var origin = terrain.transform.position; var size = d.size;
int D(string n, string folder) { for (int i = 0; i < d.detailPrototypes.Length; i++) { var p = d.detailPrototypes[i].prototype; if (p != null && p.name == n && UnityEditor.AssetDatabase.GetAssetPath(p).Contains(folder)) return i; } return -1; }
int havenShort = D("Short Grass", "Safe Haven/Details"), havenTall = D("Tall Grass", "Safe Haven/Details");
int bladeShort = D("Short Grass", "Generated/Grass"), bladeTall = D("Tall Grass", "Generated/Grass");
const float Inner = 55f, Outer = 230f;
int dr = d.detailResolution;
int x0 = (int)((-Outer - origin.x) / size.x * dr), z0 = (int)((-Outer - origin.z) / size.z * dr), n = (int)(2 * Outer / size.x * dr);
var hs = d.GetDetailLayer(x0, z0, n, n, havenShort); var ht = d.GetDetailLayer(x0, z0, n, n, havenTall);
var bs = d.GetDetailLayer(x0, z0, n, n, bladeShort); var bt = d.GetDetailLayer(x0, z0, n, n, bladeTall);
int lawn = 0, tall = 0;
for (int zi = 0; zi < n; zi++)
    for (int xi = 0; xi < n; xi++)
    {
        float x = origin.x + (x0 + xi + 0.5f) / dr * size.x, z = origin.z + (z0 + zi + 0.5f) / dr * size.z;
        float r = UnityEngine.Mathf.Sqrt(x * x + z * z);
        if (r < Inner - 5f || r > Outer || hs[zi, xi] == 0) { continue; }
        float j = UnityEngine.Mathf.Repeat(UnityEngine.Mathf.Sin(xi * 12.9898f + zi * 78.233f) * 43758.547f, 1f);
        // Eases in from the yard and out towards the woods.
        float fade = UnityEngine.Mathf.InverseLerp(Inner - 5f, Inner + 12f, r) * UnityEngine.Mathf.InverseLerp(Outer, Outer - 25f, r);
        float patch = UnityEngine.Mathf.PerlinNoise(x * 0.07f - 20f, z * 0.07f + 9f);
        bs[zi, xi] = UnityEngine.Mathf.FloorToInt(UnityEngine.Mathf.Lerp(0.8f, 2.4f, patch) * fade + j);
        if (bs[zi, xi] > 0) lawn++;
        bt[zi, xi] = ht[zi, xi] > 0 ? UnityEngine.Mathf.FloorToInt((ht[zi, xi] * 0.8f + 0.4f) * fade + j * 0.6f) : 0;
        if (bt[zi, xi] > 0) tall++;
    }
d.SetDetailLayer(x0, z0, bladeShort, bs); d.SetDetailLayer(x0, z0, bladeTall, bt);
UnityEditor.EditorUtility.SetDirty(d);
UnityEditor.AssetDatabase.SaveAssets();
return "blade lawn cells " + lawn + ", tall blade cells " + tall;
