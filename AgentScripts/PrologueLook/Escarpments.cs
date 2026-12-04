// Prologue escarpments, stream and falls (world review 2026-12-04, designer P1 "the waterfall as the hero view" and "the north
// escarpment reads as a wall of crates", artist B4 "rows of potatoes"). The escarpments were one crag kit piece repeated along a
// face of one height; the stream fell over the north one by the camp in a thin white step and ran on as a straight canal.
// - Both escarpments become terrain faces (no kit: the terrain's layered rock shades them), ragged, with ledges and face noise, and
//   a height that varies knot by knot (the north one highest where the stream falls, ~9.5 m). "Cliff" (the snake ridge mid-meadow)
//   gets ragged, layered and tapered too.
// - The stream meanders, with a pool under the fall.
// - Under "Prologue Dressing/Escarpments" (remade each run): an arced falls sheet with foam, spray and mist (the raids' Waterfall),
//   hero rocks of mixed sizes set into the foot of both faces (sunk about a third), spruces and birches on the rims, and stepping
//   stones where the road fords the stream.
WorldFeature F(string n) { foreach (var f in UnityEngine.Object.FindObjectsByType<WorldFeature>(UnityEngine.FindObjectsInactive.Include)) if (f.name == n) return f; throw new System.Exception("no " + n); }
void Cliff(string name, float height, float[] knots, float faceDepth)
{
    var f = F(name);
    var so = new UnityEditor.SerializedObject(f);
    so.FindProperty("kit").objectReferenceValue = null;
    so.FindProperty("height").floatValue = height;
    so.FindProperty("faceDepth").floatValue = faceDepth;
    so.FindProperty("raggedness").floatValue = 0.2f; // it scales with the face depth at a 3.5 m wavelength: deeper made saw teeth
    so.FindProperty("ledges").intValue = 4;
    so.FindProperty("ledgeStrength").floatValue = 0.7f;
    so.FindProperty("faceNoise").floatValue = 0.35f;
    so.FindProperty("rubblePer10m").floatValue = 3f;
    var values = so.FindProperty("heightAtKnots").FindPropertyRelative("values");
    values.arraySize = knots.Length;
    for (int i = 0; i < knots.Length; i++) values.GetArrayElementAtIndex(i).floatValue = knots[i];
    so.ApplyModifiedProperties();
}
// North: 12 knots west to east; the stream falls between knots 2 and 4 (x -360..-318).
Cliff("The North Escarpment", 7f, new[] { 0.65f, 0.85f, 1.15f, 1.35f, 1.2f, 0.85f, 0.7f, 0.95f, 1.15f, 1.0f, 0.8f, 0.55f }, 4.5f);
// South: 11 knots west to east.
Cliff("The South Escarpment", 5f, new[] { 0.7f, 1.1f, 1.3f, 0.9f, 0.75f, 1.2f, 1.4f, 1.0f, 0.8f, 1.1f, 0.6f }, 3.8f);
// The snake ridge: ends taper into the ground, the middle stands tallest.
Cliff("Cliff", 6f, new[] { 0.35f, 0.85f, 1.2f, 0.9f, 0.4f }, 2.2f);

// The stream meanders below the fall and pools under it; the knots by the camp's ford and the fishing spot stay.
var stream = F("Stream from the North");
var spline = stream.Spline;
var keepTop = new[] { spline[0], spline[1] };
var knots = new (float x, float z)[] { (-336.5f, 66f), (-331f, 57f), (-336f, 47f), (-342f, 36f) };
var tail = new[] { spline[spline.Count - 2], spline[spline.Count - 1] };
spline.Clear();
foreach (var k in keepTop) spline.Add(k, UnityEngine.Splines.TangentMode.AutoSmooth);
foreach (var k in knots) spline.Add(new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(k.x, 18f, k.z)), UnityEngine.Splines.TangentMode.AutoSmooth);
foreach (var k in tail) spline.Add(k, UnityEngine.Splines.TangentMode.AutoSmooth);
var sso = new UnityEditor.SerializedObject(stream);
var width = sso.FindProperty("widthAtKnots").FindPropertyRelative("values");
var depth = sso.FindProperty("depthAtKnots").FindPropertyRelative("values");
float[] w = { 1f, 1.1f, 2.3f, 1.2f, 0.85f, 1.15f, 1f, 1f };
float[] dp = { 1f, 1f, 2.2f, 1.1f, 1f, 1f, 1f, 1f };
width.arraySize = w.Length; depth.arraySize = dp.Length;
for (int i = 0; i < w.Length; i++) { width.GetArrayElementAtIndex(i).floatValue = w[i]; depth.GetArrayElementAtIndex(i).floatValue = dp[i]; }
sso.ApplyModifiedProperties();

var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
WorldBuilder.RebuildTerrain(meadow);
float Ground(float x, float z) => meadow.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + meadow.transform.position.y;

// ---- dressing ----
var dressingRoot = UnityEngine.GameObject.Find("Prologue Dressing");
// Under 04 World/NavMesh, so the prologue's NavMesh bake (collect: children) carves round what stands here.
if (dressingRoot == null) { dressingRoot = new UnityEngine.GameObject("Prologue Dressing"); dressingRoot.transform.SetParent(UnityEngine.GameObject.Find("04 World/NavMesh").transform, false); UnityEditor.Undo.RegisterCreatedObjectUndo(dressingRoot, "Dressing"); }
var oldHolder = dressingRoot.transform.Find("Escarpments");
if (oldHolder != null) UnityEngine.Object.DestroyImmediate(oldHolder.gameObject);
var holder = new UnityEngine.GameObject("Escarpments").transform;
holder.SetParent(dressingRoot.transform, false);
UnityEngine.GameObject P(string path) => UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/" + path + ".prefab");
var rnd = new System.Random(1204);
float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
UnityEngine.GameObject Place(UnityEngine.GameObject prefab, UnityEngine.Vector3 at, float yaw, float scale, float sinkShare, UnityEngine.Transform parent)
{
    var go = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, parent);
    go.transform.SetPositionAndRotation(at, UnityEngine.Quaternion.Euler(R(-6f, 6f), yaw, R(-6f, 6f)));
    go.transform.localScale = UnityEngine.Vector3.one * scale;
    var b = new UnityEngine.Bounds(at, UnityEngine.Vector3.zero); bool any = false;
    foreach (var r in go.GetComponentsInChildren<UnityEngine.Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
    if (any) go.transform.position += UnityEngine.Vector3.up * (at.y - b.min.y - b.size.y * sinkShare);
    go.isStatic = true;
    return go;
}

// The falls: find the biggest drop along the stream near the escarpment and stand the sheet there.
var rules = UnityEditor.AssetDatabase.LoadAssetAtPath<RaidLayoutRules>("Assets/_Project/Data/Raids/Maps/TrollValley Layout.asset");
UnityEngine.Vector3 bestTop = default, bestFoot = default; float bestDrop = 0f;
UnityEngine.Vector3 prev = stream.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(stream.Spline, 0f));
for (int i = 1; i <= 400; i++)
{
    var p = stream.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(stream.Spline, i / 400f));
    if (p.z > 85f || p.z < 55f) { prev = p; continue; }
    float a = Ground(prev.x, prev.z), b = Ground(p.x, p.z);
    // Over 3 m of run, the drop.
    var ahead = stream.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(stream.Spline, UnityEngine.Mathf.Min(1f, i / 400f + 0.012f)));
    float drop = a - Ground(ahead.x, ahead.z);
    if (drop > bestDrop) { bestDrop = drop; bestTop = prev; bestFoot = ahead; }
    prev = p;
}
var forward = new UnityEngine.Vector3(bestFoot.x - bestTop.x, 0f, bestFoot.z - bestTop.z).normalized;
float topY = Ground(bestTop.x, bestTop.z), footY = Ground(bestFoot.x, bestFoot.z);
var lipPoint = new UnityEngine.Vector3(bestTop.x, footY, bestTop.z);
var fall = RaidMapGenerator.MakeWaterfall(holder, rules, lipPoint + forward * 1.2f, forward, 3.4f, UnityEngine.Mathf.Max(2f, topY - footY + 0.3f), 1.2f, 1.1f);
fall.name = "Falls by the Camp";

// Hero rocks at the foot of the faces, and trees on the rims.
var rockKinds = new[] { P("Art/Vegetation/Misty Woods/Rocks and Logs/Rock Outcrop A"), P("Art/Vegetation/Misty Woods/Rocks and Logs/Rock Outcrop B"),
    P("Art/Vegetation/Misty Woods/Rocks and Logs/Cliff Boulder A"), P("Art/Vegetation/Misty Woods/Rocks and Logs/Cliff Boulder B"),
    P("Art/Vegetation/Misty Woods/Rocks and Logs/Cliff Boulder C"), P("Art/Vegetation/Misty Woods/Rocks and Logs/Grey Boulder"),
    P("Art/Vegetation/Misty Woods/Rocks and Logs/Mossy Boulder A") };
var rimTrees = new[] { P("Prefabs/Environment/World/Norway Spruce A"), P("Prefabs/Environment/World/Norway Spruce B"), P("Art/Vegetation/Birch/Birch A") };
int rocks = 0, trees = 0;
foreach (var name in new[] { "The North Escarpment", "The South Escarpment" })
{
    var f = F(name);
    float length = UnityEngine.Splines.SplineUtility.CalculateLength(f.Spline, f.transform.localToWorldMatrix);
    for (float s = R(4f, 12f); s < length - 4f; s += R(11f, 24f))
    {
        float t = s / length;
        var at = f.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(f.Spline, t));
        var tan = f.transform.TransformDirection((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluateTangent(f.Spline, t)); tan.y = 0; tan.Normalize();
        var side = new UnityEngine.Vector3(tan.z, 0, -tan.x);
        // The low side is where the ground is lower 6 m out.
        if (Ground(at.x + side.x * 6, at.z + side.z * 6) > Ground(at.x - side.x * 6, at.z - side.z * 6)) side = -side;
        if (UnityEngine.Vector2.Distance(new UnityEngine.Vector2(at.x, at.z), new UnityEngine.Vector2(bestTop.x, bestTop.z)) < 9f) continue;
        var foot = at + side * R(3.5f, 6f) + tan * R(-2f, 2f);
        foot.y = Ground(foot.x, foot.z);
        Place(rockKinds[rnd.Next(rockKinds.Length)], foot, R(0f, 360f), R(0.7f, 1.7f), R(0.25f, 0.4f), holder);
        rocks++;
        if (rnd.NextDouble() < 0.35)
        {
            var rim = at - side * R(1.5f, 3.5f);
            rim.y = Ground(rim.x, rim.z);
            Place(rimTrees[rnd.Next(rimTrees.Length)], rim, R(0f, 360f), R(0.75f, 1.05f), 0.02f, holder);
            trees++;
        }
    }
}

// Stepping stones across the stream where the road fords it.
var ford = new UnityEngine.Vector3(-339.5f, 0f, 16f);
var stones = new[] { P("Art/Vegetation/Safe Haven/Rocks/Lake Stone A"), P("Art/Vegetation/Safe Haven/Rocks/Lake Stone B"), P("Art/Vegetation/Safe Haven/Rocks/Lake Stone C") };
var across = new UnityEngine.Vector3(1f, 0f, 0.15f).normalized;
for (int i = -2; i <= 2; i++)
{
    var at = ford + across * (i * 1.05f) + new UnityEngine.Vector3(0f, 0f, R(-0.6f, 0.6f)) + UnityEngine.Vector3.forward * 2.5f;
    at.y = Ground(at.x, at.z);
    Place(stones[rnd.Next(stones.Length)], at, R(0f, 360f), R(0.9f, 1.3f), 0.35f, holder);
}
return "falls drop " + bestDrop.ToString("F1") + " m at " + bestTop.ToString("F0") + " sheet h " + (topY - footY).ToString("F1") + "; rocks " + rocks + " rim trees " + trees;
