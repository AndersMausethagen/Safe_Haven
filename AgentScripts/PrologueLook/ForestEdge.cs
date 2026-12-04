// Prologue forest edge (world review 2026-12-04, designer P1 "the orange dusk strip", artist C2 "ecotone"): the meadow met the
// forest at a straight line behind a 35 m strip of orange forest-floor paint with banding. Halves that paint's strength (litter
// creeps out from under the trees only) and adds "Forest Edge Fringe": a grove along the edge (shrubs, young birch, some birch) with
// a lobed west side reaching 10-25 m into the meadow, so lawn steps into shrubs, birch, then the cedar wall. Idempotent.
UnityEngine.Transform worldGroup = null;
BiomeArea template = null;
foreach (var b in UnityEngine.Object.FindObjectsByType<BiomeArea>(UnityEngine.FindObjectsInactive.Include))
{
    if (b.name == "Grove in the North-West") { template = b; worldGroup = b.transform.parent; }
}
foreach (var g in UnityEngine.Object.FindObjectsByType<GroundPaintArea>(UnityEngine.FindObjectsInactive.Include))
{
    if (g.name != "Forest Floor at the Edge") continue;
    var so = new UnityEditor.SerializedObject(g);
    so.FindProperty("strength").floatValue = 0.5f;
    so.ApplyModifiedProperties();
}
var existing = worldGroup.Find("Forest Edge Fringe");
if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);
var go = new UnityEngine.GameObject("Forest Edge Fringe");
go.transform.SetParent(worldGroup, false);
UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Forest edge fringe");
var container = go.AddComponent<UnityEngine.Splines.SplineContainer>();
var area = go.AddComponent<BiomeArea>();
UnityEditor.EditorUtility.CopySerialized(template, area);
// Copying brings the template's spline container reference; point it back at this object's own.
var aso = new UnityEditor.SerializedObject(area);
var it = aso.GetIterator(); bool enter = true;
while (it.NextVisible(enter)) { enter = false; if (it.propertyType == UnityEditor.SerializedPropertyType.ObjectReference && it.objectReferenceValue is UnityEngine.Splines.SplineContainer) it.objectReferenceValue = container; }
aso.FindProperty("seed").intValue = 120412;
aso.ApplyModifiedProperties();

// The loop: a lobed west side (bays and headlands), a straight east side inside the forest's own edge.
var spline = container.Spline;
spline.Clear();
var west = new (float x, float z)[] { (-150f, -97f), (-162f, -82f), (-176f, -66f), (-160f, -50f), (-168f, -38f), (-156f, -24f),
    (-150f, -15f), (-152f, 10f), (-170f, 22f), (-184f, 34f), (-166f, 46f), (-172f, 62f), (-160f, 78f), (-152f, 97f) };
foreach (var p in west) spline.Add(new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(p.x, 20f, p.z)), UnityEngine.Splines.TangentMode.AutoSmooth);
spline.Add(new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(-136f, 20f, 97f)), UnityEngine.Splines.TangentMode.Linear);
spline.Add(new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(-136f, 20f, -97f)), UnityEngine.Splines.TangentMode.Linear);
spline.Closed = true;

// Layers: birch thin (the fringe is mostly open), young birch and spruce in clumps, shrubs thick right to the edge.
var layers = aso.FindProperty("layers");
aso.Update();
for (int i = 0; i < layers.arraySize; i++)
{
    var l = layers.GetArrayElementAtIndex(i);
    string pal = l.FindPropertyRelative("palette").objectReferenceValue != null ? l.FindPropertyRelative("palette").objectReferenceValue.name : "";
    if (pal == "Prologue Meadow Trees") { l.FindPropertyRelative("density").floatValue = 0.7f; l.FindPropertyRelative("edgeFade").floatValue = 6f; l.FindPropertyRelative("clumping").floatValue = 0.7f; }
    else if (pal == "Prologue Meadow Young Trees") { l.FindPropertyRelative("density").floatValue = 2.2f; l.FindPropertyRelative("edgeFade").floatValue = 1f; l.FindPropertyRelative("clumping").floatValue = 0.65f; l.FindPropertyRelative("clumpSize").floatValue = 10f; }
    else if (pal == "Prologue Meadow Shrubs") { l.FindPropertyRelative("density").floatValue = 6f; l.FindPropertyRelative("edgeFade").floatValue = 0f; l.FindPropertyRelative("clumping").floatValue = 0.6f; l.FindPropertyRelative("clumpSize").floatValue = 7f; l.FindPropertyRelative("awayFromPaths").floatValue = 2f; }
    l.FindPropertyRelative("awayFromPaths").floatValue = UnityEngine.Mathf.Max(l.FindPropertyRelative("awayFromPaths").floatValue, 2.5f);
}
aso.ApplyModifiedProperties();
var gen = go.transform.Find("Generated");
WorldBuilder.RebuildTerrain(UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>());
gen = go.transform.Find("Generated");
return "fringe objects " + (gen ? gen.childCount : 0);
