// Prologue river (world review 2026-12-04, designer P2 "the river": "a canal of one width with identical white foam on both banks";
// the user, 2026-12-04: "move the river upwards so it can be seen from the player's camera while walking down the road ... most of
// the content should be close to the road" - kept south of the road, hugging it).
// - The prologue camera looks north and shows only ~8 m below the player: the meadow's knots now follow the road 6.5-10 m to its
//   south (the water's near edge 4-6 m from the road's middle), meandering in and out. It leaves the lake as before, south of the
//   Old Stone by the Lake (-313,-6), rises to the road east of x -300, and falls back to the gorge's lip at x -125 (ForestRavine.cs).
//   Banks 3 m wide (5 reached across the road).
// - Width varies knot by knot, narrow runs and wide pools (5 m base: 4-5.5 m), a little deeper in the pools.
// - Under "Prologue Dressing/River" (remade each run): a boulder rapid across the narrow run near x -230, rocks half in the water;
//   a gravel bar with stones on the inside of the bend near x -275.
// Re-runnable: knots are set from the road, dressing remade, gravel paint the same.
WorldFeature river = null;
foreach (var f in UnityEngine.Object.FindObjectsByType<WorldFeature>(UnityEngine.FindObjectsInactive.Include)) if (f.name == "River to the Forest") river = f;
var spline = river.Spline;
// The road's line, to follow: its z where it crosses each knot's x.
WorldFeature road = null;
foreach (var f in UnityEngine.Object.FindObjectsByType<WorldFeature>(UnityEngine.FindObjectsInactive.Include)) if (f.name == "The Old Road (Meadow)") road = f;
float RoadZ(float x)
{
    float best = 1e9f, z = 0f;
    for (float t = 0f; t <= 1f; t += 0.001f) { var p = road.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(road.Spline, t)); if (UnityEngine.Mathf.Abs(p.x - x) < best) { best = UnityEngine.Mathf.Abs(p.x - x); z = p.z; } }
    return z;
}
// Knots 1-7 (x -300 .. -150): metres south of the road's middle, in and out (knot 0 at the lake and 8, the gorge's lip, stay).
float[] south = { 0f, 12.5f, 6f, 5.5f, 6.5f, 6f, 5.5f, 8f }; // the camera shows only ~6-7 m below the player: the water starts at the road's south edge
for (int i = 1; i < south.Length && i < spline.Count; i++)
{
    var k = spline[i];
    var w0 = river.transform.TransformPoint((UnityEngine.Vector3)k.Position);
    var target = new UnityEngine.Vector3(w0.x, w0.y, RoadZ(w0.x) - south[i]);
    k.Position = new Unity.Mathematics.float3(river.transform.InverseTransformPoint(target));
    spline.SetKnot(i, k);
}
var so = new UnityEditor.SerializedObject(river);
var width = so.FindProperty("widthAtKnots").FindPropertyRelative("values");
var depth = so.FindProperty("depthAtKnots").FindPropertyRelative("values");
float[] w = { 1.1f, 1.2f, 1.25f, 1.4f, 1.15f, 1.35f, 1.2f, 1.2f, 1f };
float[] dp = { 1f, 1.25f, 0.9f, 1.15f, 0.8f, 1.1f, 0.95f, 1.3f, 1f };
int n = spline.Count;
width.arraySize = n; depth.arraySize = n;
for (int i = 0; i < n; i++) { width.GetArrayElementAtIndex(i).floatValue = i < w.Length ? w[i] : 1f; depth.GetArrayElementAtIndex(i).floatValue = i < dp.Length ? dp[i] : 1f; }
so.FindProperty("bankWidth").floatValue = 3f;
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
    float dr = (new UnityEngine.Vector2(p.x, p.z) - new UnityEngine.Vector2(-230f, RoadZ(-230f) - 8.5f)).sqrMagnitude; if (dr < best) { best = dr; tRapid = t; }
    float db = (new UnityEngine.Vector2(p.x, p.z) - new UnityEngine.Vector2(-275f, RoadZ(-275f) - 8f)).sqrMagnitude; if (db < bestBar) { bestBar = db; tBar = t; }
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
