// Prologue river (world review 2026-12-04, designer P2 "the river": "a canal of one width with identical white foam on both banks").
// - Width varies knot by knot, narrow runs and wide pools (5 m base: 3.5-7.5 m), a little deeper in the pools.
// - The knots in the meadow swing out by up to 4 m (more meander); the last knots by the forest's seam keep their places.
// - Under "Prologue Dressing/River" (remade each run): a boulder rapid across the narrow run near (-230, -31), rocks half in the
//   water; a gravel bar with stones on the inside of the bend near (-275, -32).
// Re-runnable: knots are set from their original places, dressing remade, gravel paint the same.
WorldFeature river = null;
foreach (var f in UnityEngine.Object.FindObjectsByType<WorldFeature>(UnityEngine.FindObjectsInactive.Include)) if (f.name == "River to the Forest") river = f;
var spline = river.Spline;
// Knots: (-325,-22) (-300,-27) (-275,-32) (-250,-29) (-228,-34) (-205,-30) (-178,-33) (-150,-27) (-125,-25) (-112,-24) (-100,-25) ...
// Set from the knots' original z (as built before 2026-12-04), so a rerun lands in the same place; irregular, not a sine.
float[] originalZ = { -22f, -27f, -32f, -29f, -34f, -30f, -33f, -27f, -25f };
float[] swing = { 0f, 1.5f, -4f, -2.5f, 2f, 3.5f, -1f, -3f, 0f };
for (int i = 1; i < swing.Length && i < spline.Count; i++)
{
    var k = spline[i];
    k.Position = new Unity.Mathematics.float3(k.Position.x, k.Position.y, originalZ[i] + swing[i]);
    spline.SetKnot(i, k);
}
var so = new UnityEditor.SerializedObject(river);
var width = so.FindProperty("widthAtKnots").FindPropertyRelative("values");
var depth = so.FindProperty("depthAtKnots").FindPropertyRelative("values");
float[] w = { 1.1f, 1.45f, 0.85f, 1.3f, 0.7f, 1.2f, 0.9f, 1.5f, 1f };
float[] dp = { 1f, 1.25f, 0.9f, 1.15f, 0.8f, 1.1f, 0.95f, 1.3f, 1f };
int n = spline.Count;
width.arraySize = n; depth.arraySize = n;
for (int i = 0; i < n; i++) { width.GetArrayElementAtIndex(i).floatValue = i < w.Length ? w[i] : 1f; depth.GetArrayElementAtIndex(i).floatValue = i < dp.Length ? dp[i] : 1f; }
so.ApplyModifiedProperties();
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
WorldBuilder.RebuildTerrain(meadow);
float Ground(float x, float z) => meadow.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + meadow.transform.position.y;

var dressingRoot = UnityEngine.GameObject.Find("Prologue Dressing");
var old = dressingRoot.transform.Find("River");
if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
var holder = new UnityEngine.GameObject("River").transform;
holder.SetParent(dressingRoot.transform, false);
UnityEngine.GameObject Pf(string path) => UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/" + path + ".prefab");
var rnd = new System.Random(91204);
float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
void Put(string path, float x, float z, float scale, float sinkShare)
{
    var go = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(Pf(path), holder);
    float y = Ground(x, z);
    go.transform.SetPositionAndRotation(new UnityEngine.Vector3(x, y, z), UnityEngine.Quaternion.Euler(R(-8f, 8f), R(0f, 360f), R(-8f, 8f)));
    go.transform.localScale = UnityEngine.Vector3.one * scale;
    var b = new UnityEngine.Bounds(); bool any = false;
    foreach (var r in go.GetComponentsInChildren<UnityEngine.Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
    if (any) go.transform.position += UnityEngine.Vector3.up * (y - b.min.y - b.size.y * sinkShare);
    go.isStatic = true;
}
// The rapid: where the river runs narrow, rocks across it, the current's way between them.
UnityEngine.Vector3 At(float t) => river.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(river.Spline, t));
float best = 1e9f, tRapid = 0f, tBar = 0f, bestBar = 1e9f;
for (float t = 0f; t < 0.5f; t += 0.002f)
{
    var p = At(t);
    float dr = (new UnityEngine.Vector2(p.x, p.z) - new UnityEngine.Vector2(-230f, -31f)).sqrMagnitude; if (dr < best) { best = dr; tRapid = t; }
    float db = (new UnityEngine.Vector2(p.x, p.z) - new UnityEngine.Vector2(-275f, -32f)).sqrMagnitude; if (db < bestBar) { bestBar = db; tBar = t; }
}
var rapid = At(tRapid); var rapidAhead = At(tRapid + 0.004f);
var along = new UnityEngine.Vector3(rapidAhead.x - rapid.x, 0f, rapidAhead.z - rapid.z).normalized;
var across = new UnityEngine.Vector3(along.z, 0f, -along.x);
var rockKinds = new[] { "Art/Vegetation/Safe Haven/Rocks/Lake Boulder A", "Art/Vegetation/Safe Haven/Rocks/Lake Boulder B", "Art/Vegetation/Safe Haven/Rocks/Lake Boulder C", "Art/Vegetation/Safe Haven/Rocks/Lake Stone A", "Art/Vegetation/Safe Haven/Rocks/Lake Stone B" };
for (int i = -3; i <= 3; i++)
{
    var p = rapid + across * (i * 0.9f + R(-0.25f, 0.25f)) + along * R(-1.6f, 1.6f);
    Put(rockKinds[rnd.Next(rockKinds.Length)], p.x, p.z, R(0.6f, 1.2f), R(0.35f, 0.55f));
}
// The gravel bar: on the inside of the bend (the side the bend turns towards).
var bar = At(tBar); var before = At(tBar - 0.01f); var after = At(tBar + 0.01f);
var turn = (new UnityEngine.Vector3(after.x - bar.x, 0, after.z - bar.z).normalized - new UnityEngine.Vector3(bar.x - before.x, 0, bar.z - before.z).normalized);
var inside = turn.sqrMagnitude > 1e-6f ? turn.normalized : across;
for (int i = 0; i < 9; i++)
{
    var p = bar + inside * R(2.2f, 4.2f) + new UnityEngine.Vector3(R(-3f, 3f), 0f, R(-3f, 3f));
    Put(i % 3 == 0 ? "Art/Vegetation/Safe Haven/Rocks/Lake Stones A" : "Art/Vegetation/Safe Haven/Rocks/Lake Stones B", p.x, p.z, R(0.8f, 1.3f), 0.25f);
}
// The bar's ground: gravel paint under it.
var d = meadow.terrainData;
int L(string name) { for (int i = 0; i < d.terrainLayers.Length; i++) if (d.terrainLayers[i].name == name) return i; return -1; }
int gravel = L("Gravel");
var centre = bar + inside * 3.2f;
int aw = d.alphamapWidth, ah = d.alphamapHeight, layers = d.terrainLayers.Length;
int cx = (int)((centre.x - meadow.transform.position.x) / d.size.x * aw), cz = (int)((centre.z - meadow.transform.position.z) / d.size.z * ah);
int span = 12;
var a = d.GetAlphamaps(cx - span, cz - span, span * 2, span * 2);
for (int zi = 0; zi < span * 2; zi++)
    for (int xi = 0; xi < span * 2; xi++)
    {
        float x = meadow.transform.position.x + (cx - span + xi + 0.5f) / aw * d.size.x, z = meadow.transform.position.z + (cz - span + zi + 0.5f) / ah * d.size.z;
        float r = UnityEngine.Vector2.Distance(new UnityEngine.Vector2(x, z), new UnityEngine.Vector2(centre.x, centre.z)) + (UnityEngine.Mathf.PerlinNoise(x * 0.4f, z * 0.4f) - 0.5f) * 2f;
        float w2 = 1f - UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(2.5f, 4.5f, r));
        if (w2 <= 0f) continue;
        for (int l = 0; l < layers; l++) a[zi, xi, l] *= 1f - w2;
        a[zi, xi, gravel] += w2;
    }
d.SetAlphamaps(cx - span, cz - span, a);
return "river widths and meander set; rapid at " + rapid.ToString("F0") + ", gravel bar at " + centre.ToString("F0");
