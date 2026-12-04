// The Haven: the ring stream's stepped cascade and the middle ring's outcrops opened (world review 2026-12-04, designer P2 "the ring
// stream: a 1-1.5 m stepped cascade where it drops between shelves", P1 "outcrops: rock on about two-thirds of the rim with a grassy
// ramp"). Saved into SafeHaven.unity (the user, 2026-12-04: "yes, save the scene and do both").
// - River 2 falls ~7 m in one sheer drop off the terrace at (148,-66)..(154,-58); it now goes down in five steps of ~1.4 m, each
//   with a short pool (knots replacing the one in the middle of the drop; their width and depth values kept in step).
// - Outcrops 1 and 2: their closed rings sagged in the middle (craters). Each opens on the side facing the portal (three knots
//   go): an arc of crags round the back, the ground running up from the open side to the top, tallest at the back.
// Rebuilds what changed (World Builder). Run once: it checks the river's and the outcrops' knots before changing them.
var sb = new System.Text.StringBuilder();
T Find<T>(string n) where T : WorldFeature { foreach (var f in UnityEngine.Object.FindObjectsByType<T>(UnityEngine.FindObjectsInactive.Include)) if (f.name == n) return f; throw new System.Exception("no " + n); }
// ---- the cascade ----
var river = Find<RiverFeature>("River 2");
var sp = river.Spline;
UnityEngine.Vector3 W(int i) => river.transform.TransformPoint((UnityEngine.Vector3)sp[i].Position);
int lip = -1; for (int i = 0; i + 2 < sp.Count; i++) if ((new UnityEngine.Vector2(W(i).x, W(i).z) - new UnityEngine.Vector2(148f, -66f)).magnitude < 1.5f) lip = i;
if (lip < 0) return "no lip knot at (148,-66)";
var after = W(lip + 2); bool already = sp.Count > 76;
if (!already && (new UnityEngine.Vector2(W(lip + 1).x, W(lip + 1).z) - new UnityEngine.Vector2(151f, -62f)).magnitude < 1.5f)
{
    var a = W(lip); var b = after; // (148,-1,-66) .. (154,-8,-58)
    var dir = new UnityEngine.Vector3(b.x - a.x, 0f, b.z - a.z); float len = dir.magnitude; dir /= len;
    // Five steps: a fall face of 0.7 m along the way, then a pool of 1 m, each 1.4 m lower than the last.
    var steps = new System.Collections.Generic.List<(float s, float y)>();
    float y0 = a.y, drop = (a.y - b.y) / 5f;
    for (int k = 0; k < 5; k++) { float s0 = 0.7f + k * 1.55f; steps.Add((s0, y0 - drop * (k + 1) + 0.1f)); steps.Add((s0 + 0.85f, y0 - drop * (k + 1))); }
    var rso = new UnityEditor.SerializedObject(river);
    var wv = rso.FindProperty("widthAtKnots").FindPropertyRelative("values"); var dv = rso.FindProperty("depthAtKnots").FindPropertyRelative("values");
    float wMid = lip + 1 < wv.arraySize ? wv.GetArrayElementAtIndex(lip + 1).floatValue : 1f, dMid = lip + 1 < dv.arraySize ? dv.GetArrayElementAtIndex(lip + 1).floatValue : 1f;
    sp.RemoveAt(lip + 1);
    if (lip + 1 < wv.arraySize) wv.DeleteArrayElementAtIndex(lip + 1);
    if (lip + 1 < dv.arraySize) dv.DeleteArrayElementAtIndex(lip + 1);
    for (int k = 0; k < steps.Count; k++)
    {
        var p = a + dir * steps[k].s; p.y = steps[k].y;
        sp.Insert(lip + 1 + k, new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(river.transform.InverseTransformPoint(p))), UnityEngine.Splines.TangentMode.Linear);
        if (wv.arraySize > lip + k) { wv.InsertArrayElementAtIndex(lip + 1 + k); wv.GetArrayElementAtIndex(lip + 1 + k).floatValue = wMid * 0.85f; }
        if (dv.arraySize > lip + k) { dv.InsertArrayElementAtIndex(lip + 1 + k); dv.GetArrayElementAtIndex(lip + 1 + k).floatValue = dMid; }
    }
    rso.ApplyModifiedProperties();
    sb.Append("cascade: " + steps.Count + " knots, steps of " + drop.ToString("F2") + " m; ");
}
else sb.Append("cascade already there; ");
// ---- the outcrops ----
void Open(string name, int[] drop, float[] heights)
{
    var c = Find<CliffFeature>(name);
    var s = c.Spline;
    if (!s.Closed || s.Count != 10) { sb.Append(name + " already open; "); return; }
    // Keep the knots after the gap, in order round the back.
    var keepIdx = new System.Collections.Generic.List<int>();
    int start = (drop[drop.Length - 1] + 1) % 10;
    for (int k = 0; k < 10; k++) { int i = (start + k) % 10; if (System.Array.IndexOf(drop, i) < 0) keepIdx.Add(i); }
    var knots = new System.Collections.Generic.List<UnityEngine.Splines.BezierKnot>(); foreach (int i in keepIdx) knots.Add(s[i]);
    s.Clear(); foreach (var k in knots) s.Add(k, UnityEngine.Splines.TangentMode.AutoSmooth);
    s.Closed = false;
    var so = new UnityEditor.SerializedObject(c);
    var hv = so.FindProperty("heightAtKnots").FindPropertyRelative("values"); hv.arraySize = heights.Length;
    for (int i = 0; i < heights.Length; i++) hv.GetArrayElementAtIndex(i).floatValue = heights[i];
    so.ApplyModifiedProperties();
    sb.Append(name + " opened: knots " + string.Join(",", keepIdx) + "; ");
}
// Outcrop 1 (centre -106,-63): the portal lies east-north-east; knots 2, 3, 4 face it.
Open("Outcrop 1", new[] { 2, 3, 4 }, new[] { 0.55f, 0.9f, 1.15f, 1.2f, 1.1f, 0.85f, 0.5f });
// Outcrop 2 (centre 35,-109): the portal lies north; knots 3, 4, 5 face it.
Open("Outcrop 2", new[] { 3, 4, 5 }, new[] { 0.55f, 0.9f, 1.15f, 1.2f, 1.1f, 0.85f, 0.5f });
int built = WorldBuilder.BuildChanged(false);
var terrain = UnityEngine.GameObject.Find("Safe Haven Terrain").GetComponent<UnityEngine.Terrain>();
sb.Append("terrains rebuilt " + built + "; trees now " + terrain.terrainData.treeInstanceCount);
return sb.ToString();
