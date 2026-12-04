// Prologue: the ravine by the forest (world review 2026-12-04, designer P2 "the river": "drop it 3-4 m off a terrace step into a
// short ravine: walls with rock layers ... a waterfall visible from the road near the wolves. Keep the rim 8 m or more from the
// road"). The river already falls ~7 m just inside the forest (x -100..-86); upstream of that it now drops ~3 m over a fall at
// x -125 into a rock-walled gorge ("The Ravine by the Forest", a RavineFeature along the river from x -124 to -94: layered walls,
// moss on the shaded ones, a mud floor, rubble) that runs on to that descent. The road runs 14-16 m north of the river here, so the
// rim stays ~8 m from it and the fall is seen from the road by the forest's threshold.
// The river: a knot added at x -121.5 under the fall (its width and depth values inserted with it), the next two lowered into the
// gorge. Idempotent (the ravine is remade; the knot is added once). Rebuilds both terrains; rebake the NavMesh afterwards.
RiverFeature river = null; foreach (var f in UnityEngine.Object.FindObjectsByType<RiverFeature>(UnityEngine.FindObjectsInactive.Include)) if (f.name == "River to the Forest") river = f;
var sp = river.Spline;
var sb = new System.Text.StringBuilder();
UnityEngine.Vector3 W(int i) => river.transform.TransformPoint((UnityEngine.Vector3)sp[i].Position);
UnityEngine.Vector3 L(UnityEngine.Vector3 w) => river.transform.InverseTransformPoint(w);
// Find the knot at x -125 (the fall's lip) and whether the one under the fall is there yet.
int lip = -1; for (int i = 0; i < sp.Count; i++) if (UnityEngine.Mathf.Abs(W(i).x - (-125f)) < 2f) lip = i;
if (lip < 0) return "no knot at x -125";
var rso = new UnityEditor.SerializedObject(river);
if (UnityEngine.Mathf.Abs(W(lip + 1).x - (-121.5f)) > 1f)
{
    var a = W(lip); var b = W(lip + 1);
    var under = new UnityEngine.Vector3(-121.5f, 0f, UnityEngine.Mathf.Lerp(a.z, b.z, (-121.5f - a.x) / (b.x - a.x)));
    sp.Insert(lip + 1, new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(L(under))), UnityEngine.Splines.TangentMode.AutoSmooth);
    foreach (var arr in new[] { "widthAtKnots", "depthAtKnots" })
    {
        var v = rso.FindProperty(arr).FindPropertyRelative("values");
        if (v.arraySize > lip + 1) { v.InsertArrayElementAtIndex(lip + 1); v.GetArrayElementAtIndex(lip + 1).floatValue = 0.9f; }
    }
    rso.ApplyModifiedProperties();
    sb.Append("knot added under the fall; ");
}
// Heights: the lip stays; under the fall and on through the gorge ~3 m lower, easing into the descent at x -93 (8 m).
float[] gorgeY = { 8.9f, 8.7f, 8.45f };
for (int k = 0; k < gorgeY.Length; k++)
{
    int i = lip + 1 + k; var p = W(i); p.y = gorgeY[k];
    var knot = sp[i]; knot.Position = new Unity.Mathematics.float3(L(p)); sp.SetKnot(i, knot);
}
// The ravine along the river from just under the lip to the descent.
UnityEngine.Transform world = river.transform.parent;
var old = world.Find("The Ravine by the Forest"); if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
var go = new UnityEngine.GameObject("The Ravine by the Forest"); go.transform.SetParent(world, false);
var container = go.AddComponent<UnityEngine.Splines.SplineContainer>();
var ravine = go.AddComponent<RavineFeature>();
var spline = container.Spline; spline.Clear();
var ground = new System.Collections.Generic.List<float>();
float G(float x, float z) { float best = -999; foreach (var t in UnityEngine.Terrain.activeTerrains) { var p = t.transform.position; var s = t.terrainData.size; if (x >= p.x && x <= p.x + s.x && z >= p.z && z <= p.z + s.z) best = UnityEngine.Mathf.Max(best, t.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + p.y); } return best; }
float[] xs = { -124f, -116f, -108f, -101f, -95f };
var depths = new System.Collections.Generic.List<float>();
for (int k = 0; k < xs.Length; k++)
{
    // Along the river: the river's own line at this x.
    float best = 1e9f; UnityEngine.Vector3 at = UnityEngine.Vector3.zero;
    for (float t = 0; t <= 1; t += 0.0005f) { var p = river.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(sp, t)); if (UnityEngine.Mathf.Abs(p.x - xs[k]) < best) { best = UnityEngine.Mathf.Abs(p.x - xs[k]); at = p; } }
    // The meadow's height beside the river (its banks, not the bed), and the floor a little under the water there.
    float bank = UnityEngine.Mathf.Max(G(at.x, at.z + 9f), G(at.x, at.z - 9f));
    float water = UnityEngine.Mathf.Lerp(8.9f, 8.2f, k / (float)(xs.Length - 1));
    depths.Add(UnityEngine.Mathf.Max(1.5f, bank - (water - 0.3f)));
    spline.Add(new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(at.x, bank, at.z)), UnityEngine.Splines.TangentMode.AutoSmooth);
}
var so = new UnityEditor.SerializedObject(ravine);
var it = so.GetIterator(); bool enter = true;
while (it.NextVisible(enter)) { enter = false; if (it.propertyType == UnityEditor.SerializedPropertyType.ObjectReference && it.objectReferenceValue == null && it.type.Contains("SplineContainer")) it.objectReferenceValue = container; }
so.FindProperty("order").intValue = 8;
so.FindProperty("depth").floatValue = 3.5f;
so.FindProperty("floorWidth").floatValue = 6.5f;
so.FindProperty("wallRun").floatValue = 1.4f;
so.FindProperty("raggedness").floatValue = 0.4f;
so.FindProperty("wallNoise").floatValue = 0.45f;
so.FindProperty("ledges").intValue = 3;
so.FindProperty("ledgeStrength").floatValue = 0.6f;
var dv = so.FindProperty("depthAtKnots").FindPropertyRelative("values"); dv.arraySize = depths.Count;
for (int k = 0; k < depths.Count; k++) dv.GetArrayElementAtIndex(k).floatValue = depths[k] / 3.5f;
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
UnityEngine.TerrainLayer Layer(string n) { foreach (var l in meadow.terrainData.terrainLayers) if (l.name == n) return l; return null; }
so.FindProperty("wallLayer").objectReferenceValue = Layer("Cliff Rock");
so.FindProperty("mossLayer").objectReferenceValue = Layer("Haven Lush Moss");
so.FindProperty("northMoss").floatValue = 0.55f;
so.FindProperty("floorLayer").objectReferenceValue = Layer("Muddy Bank");
so.FindProperty("rubble").objectReferenceValue = UnityEditor.AssetDatabase.LoadAssetAtPath<ScatterPalette>(UnityEditor.AssetDatabase.GUIDToAssetPath(UnityEditor.AssetDatabase.FindAssets("Haven Lake Rubble t:ScatterPalette")[0]));
so.FindProperty("rubblePer10m").floatValue = 2f;
so.FindProperty("seed").intValue = 121204;
so.ApplyModifiedProperties();
sb.Append("ravine depths " + string.Join(", ", depths.ConvertAll(d => d.ToString("F1"))) + "; ");
foreach (var t in new[] { meadow, UnityEngine.GameObject.Find("Raid Terrain").GetComponent<UnityEngine.Terrain>() }) WorldBuilder.RebuildTerrain(t);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);
return sb.ToString();
