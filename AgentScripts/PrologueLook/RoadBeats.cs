// Prologue: things to come across along the road (world review 2026-12-04, designer P3 "pacing: a beat every 40-60 m"). Under
// "Prologue Dressing/Beats" (remade each run):
// - an old fieldstone boundary wall crossing the meadow north to south at x ~ -285 (west of the boar meadow), sunk low and broken,
//   with a gap at the road, another at the stream of creatures' paths, and others here and there, so nothing is walled off;
// - a cairn (varde) on the ridge north of the road;
// - a fallen giant spruce by the forest edge, north of the road.
// Rebake the prologue NavMesh afterwards (the wall pieces carry colliders).
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
float Ground(float x, float z) => meadow.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + meadow.transform.position.y;
var dressingRoot = UnityEngine.GameObject.Find("Prologue Dressing");
var old = dressingRoot.transform.Find("Beats");
if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
var holder = new UnityEngine.GameObject("Beats").transform;
holder.SetParent(dressingRoot.transform, false);
UnityEngine.GameObject Pf(string path) { var g = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/" + path + ".prefab"); if (g == null) throw new System.Exception("missing " + path); return g; }
var rnd = new System.Random(51204);
float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
UnityEngine.GameObject Put(string path, float x, float z, float yaw, float scale, float sinkShare, float tilt = 0f)
{
    var go = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(Pf(path), holder);
    float y = Ground(x, z);
    go.transform.SetPositionAndRotation(new UnityEngine.Vector3(x, y, z), UnityEngine.Quaternion.Euler(tilt, yaw, 0f));
    go.transform.localScale = UnityEngine.Vector3.one * scale;
    var b = new UnityEngine.Bounds(); bool any = false;
    foreach (var r in go.GetComponentsInChildren<UnityEngine.Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
    if (any) { float low = UnityEngine.Mathf.Min(Ground(b.min.x, b.min.z), Ground(b.max.x, b.max.z), Ground(b.min.x, b.max.z), Ground(b.max.x, b.min.z), y); go.transform.position += UnityEngine.Vector3.up * (low - b.min.y - b.size.y * sinkShare); }
    go.isStatic = true;
    return go;
}
// Where the road and the river cross x -285 (the wall leaves gaps there).
WorldFeature F(string n) { foreach (var f in UnityEngine.Object.FindObjectsByType<WorldFeature>(UnityEngine.FindObjectsInactive.Include)) if (f.name == n) return f; return null; }
float CrossZ(WorldFeature f, float x)
{
    float best = 1e9f, z = 0f;
    for (float t = 0f; t <= 1f; t += 0.002f) { var p = f.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(f.Spline, t)); if (UnityEngine.Mathf.Abs(p.x - x) < best) { best = UnityEngine.Mathf.Abs(p.x - x); z = p.z; } }
    return z;
}
const float WallX = -285f;
float roadZ = CrossZ(F("The Old Road (Meadow)"), WallX), riverZ = CrossZ(F("River to the Forest"), WallX);
int pieces = 0;
// The Fieldstone Wall piece runs along its local Z (~5 m). From the river's bank north to the escarpment's foot.
// Pieces are 2.9 m long: laid end to end, a stretch fallen now and then.
for (float z = riverZ + 7f; z < 56f; z += 2.75f)
{
    if (UnityEngine.Mathf.Abs(z - roadZ) < 5f) continue;          // the road's gap
    if (UnityEngine.Mathf.PerlinNoise(z * 0.12f, 3.3f) < 0.3f) continue; // fallen stretches
    float x = WallX + UnityEngine.Mathf.Sin(z * 0.11f) * 1.5f + R(-0.3f, 0.3f);
    Put(rnd.NextDouble() < 0.8 ? "Art/World/Ruins/Prefabs/Fieldstone Wall" : "Art/World/Ruins/Prefabs/Dry Stone Wall B", x, z, R(-6f, 6f), R(1f, 1.2f), R(0.12f, 0.3f), R(-3f, 3f));
    pieces++;
    if (rnd.NextDouble() < 0.15) Put("Art/World/Ruins/Prefabs/Stone Pile", x + R(-1.5f, 1.5f), z + R(1.5f, 3f), R(0f, 360f), R(0.8f, 1.1f), 0.25f);
}
// A cairn on the ridge, seen from the road.
Put("Prefabs/World/Along the Way/Cairn", -196f, 21f, R(0f, 360f), 1.7f, 0.1f);
// A fallen giant spruce by the forest edge.
Put("Art/Vegetation/Misty Woods/Rocks and Logs/Fallen Cedar A", -134f, 15f, 68f, 1.6f, 0.15f);
Put("Art/Vegetation/Misty Woods/Rocks and Logs/Stump C", -139.5f, 13f, R(0f, 360f), 1.3f, 0.1f);
return "wall pieces " + pieces + " (road gap at z " + roadZ.ToString("F0") + ", river at z " + riverZ.ToString("F0") + "), cairn, fallen spruce";
