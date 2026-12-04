// Prologue: the river's old valley course grassed over (2026-12-04, after River.cs moved the river up beside the road). Its bed and
// bank paint (Muddy Bank, which RiverBed.cs had made part of the ground's own paint, and the old gravel bar's Gravel) stayed as a
// brown band and a pale patch across the meadow. South of the river's new course (more than 9 m from its line), that paint takes
// the meadow's own from 16 m further south, and grass grows there as on the meadow 12 m further south. Re-runnable.
var t = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
var d = t.terrainData; var o = t.transform.position; var size = d.size;
RiverFeature river = null; foreach (var f in UnityEngine.Object.FindObjectsByType<RiverFeature>(UnityEngine.FindObjectsInactive.Include)) if (f.name == "River to the Forest") river = f;
var line = new System.Collections.Generic.List<UnityEngine.Vector2>();
for (float s = 0f; s <= 0.6f; s += 0.001f) { var p = river.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(river.Spline, s)); line.Add(new UnityEngine.Vector2(p.x, p.z)); }
float ToRiver(float x, float z) { float best = 1e9f; var q = new UnityEngine.Vector2(x, z); foreach (var p in line) best = UnityEngine.Mathf.Min(best, (p - q).sqrMagnitude); return UnityEngine.Mathf.Sqrt(best); }
// Only south of the river's line (the old valley), within the meadow between the lake and the gorge.
float RiverZ(float x) { float best = 1e9f, z = 0f; foreach (var p in line) if (UnityEngine.Mathf.Abs(p.x - x) < best) { best = UnityEngine.Mathf.Abs(p.x - x); z = p.y; } return z; }
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Old river paint");
int L(string n) { for (int i = 0; i < d.terrainLayers.Length; i++) if (d.terrainLayers[i].name == n) return i; return -1; }
int mud = L("Muddy Bank"), gravel = L("Gravel"), soil = L("Cedar Soil"), grass = L("Meadow Grass"), haven = L("Haven Meadow"), lush = L("Haven Lush Moss");
int aw = d.alphamapWidth, ah = d.alphamapHeight, layers = d.terrainLayers.Length;
int ax0 = (int)((-312f - o.x) / size.x * aw), ax1 = (int)((-128f - o.x) / size.x * aw), az0 = (int)((-60f - o.z) / size.z * ah), az1 = (int)((5f - o.z) / size.z * ah);
var a = d.GetAlphamaps(ax0, az0, ax1 - ax0 + 1, az1 - az0 + 1);
int painted = 0;
var regrass = new System.Collections.Generic.List<UnityEngine.Vector2>();
for (int zi = 0; zi <= az1 - az0; zi++)
    for (int xi = 0; xi <= ax1 - ax0; xi++)
    {
        float x = o.x + (ax0 + xi + 0.5f) / aw * size.x, z = o.z + (az0 + zi + 0.5f) / ah * size.z;
        if (z > RiverZ(x) - 9f) continue;
        float far = UnityEngine.Mathf.InverseLerp(9f, 12f, ToRiver(x, z));
        float old = a[zi, xi, mud] + a[zi, xi, gravel] + a[zi, xi, soil];
        // The old bed and banks, and what an earlier run of this painted there (heavy Meadow Grass).
        if (far <= 0f || (old < 0.08f && a[zi, xi, grass] < 0.45f)) continue;
        // The meadow's own paint from 16 m further south (a fixed mix read brighter than the meadow round it).
        int src = zi - UnityEngine.Mathf.RoundToInt(16f / size.z * ah);
        if (src < 0) continue;
        for (int l = 0; l < layers; l++) a[zi, xi, l] = UnityEngine.Mathf.Lerp(a[zi, xi, l], a[src, xi, l], far);
        painted++;
        if (old > 0.4f) regrass.Add(new UnityEngine.Vector2(x, z));
    }
d.SetAlphamaps(ax0, az0, a);
// Grass back where the bed was: as the meadow 12 m further south has it.
int dr = d.detailResolution;
int dx0 = (int)((-312f - o.x) / size.x * dr), dx1 = (int)((-128f - o.x) / size.x * dr), dz0 = (int)((-72f - o.z) / size.z * dr), dz1 = (int)((5f - o.z) / size.z * dr);
var layersD = new int[d.detailPrototypes.Length][,];
for (int p = 0; p < layersD.Length; p++) layersD[p] = d.GetDetailLayer(dx0, dz0, dx1 - dx0 + 1, dz1 - dz0 + 1, p);
int regrown = 0; float cellZ = size.z / dr, cellX = size.x / dr;
for (int zi = 0; zi <= dz1 - dz0; zi++)
    for (int xi = 0; xi <= dx1 - dx0; xi++)
    {
        float x = o.x + (dx0 + xi + 0.5f) * cellX, z = o.z + (dz0 + zi + 0.5f) * cellZ;
        if (z > RiverZ(x) - 9.5f || ToRiver(x, z) < 10f) continue;
        int total = 0; foreach (var l in layersD) total += l[zi, xi];
        if (total > 0) continue;
        int src = zi - UnityEngine.Mathf.RoundToInt(12f / cellZ);
        if (src < 0) continue;
        for (int p = 0; p < layersD.Length; p++) layersD[p][zi, xi] = layersD[p][src, xi];
        regrown++;
    }
for (int p = 0; p < layersD.Length; p++) d.SetDetailLayer(dx0, dz0, p, layersD[p]);
UnityEditor.EditorUtility.SetDirty(d);
UnityEditor.AssetDatabase.SaveAssets();
return "repainted " + painted + " cells, grass back on " + regrown;
