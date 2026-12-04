// Prologue: Wolves' Rock as an outcrop, not a crater (world review 2026-12-04, designer P2 "the outcrops": "rock on about two-thirds
// of the rim with a grassy ramp"). The closed ring painted its rock band all the way round (the feature's own paint: lowering the
// south knots left the band). The ring is opened: its south and south-west knots go, leaving an arc round the north two-thirds,
// rock tallest at the back, and the south is meadow running up to the top. Its high side stays the inside of the arc.
// Original ring (local knots, closed): (-190,18,34) (-178,17,31) (-168,17,37) (-170,17,47) (-182,16,50) (-192,17,43), heights
// 0.35 0.3 0.85 1.25 1.1 0.75. Runs after LakeThresholdRock.cs. Rebake the NavMesh afterwards.
CliffFeature rock = null; foreach (var c in UnityEngine.Object.FindObjectsByType<CliffFeature>(UnityEngine.FindObjectsInactive.Include)) if (c.name == "The Wolves' Rock") rock = c;
var sp = rock.Spline;
if (sp.Closed && sp.Count == 6)
{
    // Keep E, NE, N, W (knots 2..5), in that order: an open arc from the east round the north to the west.
    var kept = new System.Collections.Generic.List<UnityEngine.Splines.BezierKnot>();
    for (int i = 2; i < 6; i++) kept.Add(sp[i]);
    sp.Clear();
    foreach (var k in kept) sp.Add(k, UnityEngine.Splines.TangentMode.AutoSmooth);
    sp.Closed = false;
}
var so = new UnityEditor.SerializedObject(rock);
var hv = so.FindProperty("heightAtKnots").FindPropertyRelative("values");
float[] heights = { 0.6f, 1.2f, 1.1f, 0.45f };
hv.arraySize = heights.Length; for (int i = 0; i < heights.Length; i++) hv.GetArrayElementAtIndex(i).floatValue = heights[i];
so.ApplyModifiedProperties();
WorldBuilder.RebuildTerrain(UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>());
return "Wolves' Rock: open arc of " + sp.Count + " knots, high side " + so.FindProperty("highSide").intValue;
