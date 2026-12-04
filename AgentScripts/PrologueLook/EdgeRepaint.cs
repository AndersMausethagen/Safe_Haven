// Prologue forest edge, the ground (world review 2026-12-04): the meadow's base paint from x -150 to the forest seam was forest floor
// (Mossy Forest Floor, Pine Needle Floor, Muddy Bank: orange, with bands) on open ground. Repaints it toward the meadow's own mix
// (Haven Lush Moss, Haven Meadow, a little Meadow Grass, by noise), fully from x -116 west and easing to the paint as it is by x -106,
// so the seam with the forest terrain still matches. Road and river (and their banks) keep their paint. Grows short and tall grass
// in the repainted ground where none grew. Hand paint under a World Builder paint area is kept by later builds.
var terrain = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
var d = terrain.terrainData;
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Forest edge repaint");
int L(string n) { for (int i = 0; i < d.terrainLayers.Length; i++) if (d.terrainLayers[i].name == n) return i; return -1; }
int meadowL = L("Haven Meadow"), mossL = L("Haven Lush Moss"), grassL = L("Meadow Grass"), floorL = L("Mossy Forest Floor"), needleL = L("Pine Needle Floor"), muddyL = L("Muddy Bank");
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
var river = Lines("River to the Forest");
float DistTo(System.Collections.Generic.List<UnityEngine.Vector3[]> keep, float x, float z)
{
    float best = 1e9f;
    foreach (var pts in keep)
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            var a = new UnityEngine.Vector2(pts[i].x, pts[i].z); var b = new UnityEngine.Vector2(pts[i + 1].x, pts[i + 1].z);
            var p = new UnityEngine.Vector2(x, z); var ab = b - a; float t = UnityEngine.Mathf.Clamp01(UnityEngine.Vector2.Dot(p - a, ab) / UnityEngine.Mathf.Max(ab.sqrMagnitude, 1e-4f));
            best = UnityEngine.Mathf.Min(best, (a + ab * t - p).magnitude);
        }
    return best;
}
int aw = d.alphamapWidth, ah = d.alphamapHeight, layers = d.terrainLayers.Length;
float x0 = terrain.transform.position.x, z0 = terrain.transform.position.z;
int fromX = (int)((-152f - x0) / d.size.x * aw), toX = aw;
var a = d.GetAlphamaps(fromX, 0, toX - fromX, ah);
int painted = 0;
for (int zi = 0; zi < ah; zi++)
    for (int xi = 0; xi < toX - fromX; xi++)
    {
        float x = x0 + (fromX + xi + 0.5f) / aw * d.size.x, z = z0 + (zi + 0.5f) / ah * d.size.z;
        float forestFloor = a[zi, xi, floorL] + a[zi, xi, needleL] + a[zi, xi, muddyL];
        if (forestFloor < 0.15f) continue;
        // The road keeps its own edge (about 2.6 m from its middle), the river its banks.
        float keepLine = UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(2.4f, 4f, DistTo(road, x, z))) * UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(6f, 9f, DistTo(river, x, z)));
        float w = UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(-106f, -116f, x)) * keepLine;
        if (w <= 0f) continue;
        float n = UnityEngine.Mathf.PerlinNoise(x * 0.07f + 3.1f, z * 0.07f - 1.7f);
        var target = new float[layers];
        target[mossL] = UnityEngine.Mathf.Lerp(0.35f, 0.7f, n);
        target[meadowL] = UnityEngine.Mathf.Lerp(0.5f, 0.2f, n);
        target[grassL] = 1f - target[mossL] - target[meadowL];
        for (int l = 0; l < layers; l++) a[zi, xi, l] = UnityEngine.Mathf.Lerp(a[zi, xi, l], target[l], w);
        painted++;
    }
d.SetAlphamaps(fromX, 0, a);

// Grass where the ground is now meadow.
int shortD = -1, tallD = -1;
for (int i = 0; i < d.detailPrototypes.Length; i++) { var p = d.detailPrototypes[i].prototype; if (p == null) continue; if (p.name == "Short Grass") shortD = i; if (p.name == "Tall Grass") tallD = i; }
int dr = d.detailResolution, dFrom = (int)((-150f - x0) / d.size.x * dr), dTo = (int)((-108f - x0) / d.size.x * dr);
var sh = d.GetDetailLayer(dFrom, 0, dTo - dFrom, dr, shortD);
var tl = d.GetDetailLayer(dFrom, 0, dTo - dFrom, dr, tallD);
int grown = 0;
for (int zi = 0; zi < dr; zi++)
    for (int xi = 0; xi < dTo - dFrom; xi++)
    {
        float x = x0 + (dFrom + xi + 0.5f) / dr * d.size.x, z = z0 + (zi + 0.5f) / dr * d.size.z;
        if (sh[zi, xi] > 0 || tl[zi, xi] > 0 || DistTo(road, x, z) < 3f || DistTo(river, x, z) < 7f) continue;
        float n = UnityEngine.Mathf.PerlinNoise(x * 0.11f + 7f, z * 0.11f);
        float j = UnityEngine.Mathf.Repeat(UnityEngine.Mathf.Sin(xi * 12.9898f + zi * 78.233f) * 43758.547f, 1f);
        sh[zi, xi] = UnityEngine.Mathf.FloorToInt(1.6f * UnityEngine.Mathf.Lerp(0.5f, 1f, n) + j);
        tl[zi, xi] = n > 0.55f && j > 0.4f ? 1 : 0;
        grown++;
    }
d.SetDetailLayer(dFrom, 0, shortD, sh);
d.SetDetailLayer(dFrom, 0, tallD, tl);
UnityEditor.EditorUtility.SetDirty(d);
return "repainted " + painted + " cells, grass in " + grown;
