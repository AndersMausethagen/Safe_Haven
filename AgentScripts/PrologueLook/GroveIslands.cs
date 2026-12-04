// Prologue: grove islands in the open meadow (world review 2026-12-04, designer P1 "trees in rows": "3-4 grove islands inside the
// meadow, each 15-30 m with a juniper skirt ... 10 m or more from every story spot"). The north side of the road is already
// wooded and the south side beyond the river is a grove; the open lawn between road and river took two, clear of the boar run
// (-272, -13..6), the wolves (-203,-4) and the lake: "Grove Island West" round (-298,-8) and "Grove Island East" round (-182,-20),
// each a lobed loop with its own closer-set palettes (Prologue Island Trees / Young Trees / Shrubs) (BiomeArea copied from "Grove in the North-West": the prologue palettes), dense in the middle with a shrub
// skirt. Idempotent: the islands are remade. The meadow terrain is rebuilt afterwards; rebake the NavMesh.
UnityEngine.Transform worldGroup = null;
BiomeArea template = null;
foreach (var b in UnityEngine.Object.FindObjectsByType<BiomeArea>(UnityEngine.FindObjectsInactive.Include))
    if (b.name == "Grove in the North-West") { template = b; worldGroup = b.transform.parent; }
var made = new System.Text.StringBuilder();
// The islands' own palettes: the meadow groves' kinds, set closer (an island is a thicket, not an open grove).
ScatterPalette Closer(string from, string to, float spacing)
{
    string src = "Assets/_Project/Data/World/Prologue/" + from + ".asset", dst = "Assets/_Project/Data/World/Prologue/" + to + ".asset";
    if (UnityEditor.AssetDatabase.LoadAssetAtPath<ScatterPalette>(dst) == null) UnityEditor.AssetDatabase.CopyAsset(src, dst);
    var pal = UnityEditor.AssetDatabase.LoadAssetAtPath<ScatterPalette>(dst); pal.spacing = spacing; UnityEditor.EditorUtility.SetDirty(pal); return pal;
}
var islandTrees = Closer("Prologue Meadow Trees", "Prologue Island Trees", 3.4f);
var islandYoung = Closer("Prologue Meadow Young Trees", "Prologue Island Young Trees", 1.9f);
var islandShrubs = Closer("Prologue Meadow Shrubs", "Prologue Island Shrubs", 1.15f);
UnityEditor.AssetDatabase.SaveAssets();
void Island(string name, float cx, float cz, float rx, float rz, int seed)
{
    var existing = worldGroup.Find(name);
    if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);
    var go = new UnityEngine.GameObject(name);
    go.transform.SetParent(worldGroup, false);
    var container = go.AddComponent<UnityEngine.Splines.SplineContainer>();
    var area = go.AddComponent<BiomeArea>();
    UnityEditor.EditorUtility.CopySerialized(template, area);
    var aso = new UnityEditor.SerializedObject(area);
    var it = aso.GetIterator(); bool enter = true;
    while (it.NextVisible(enter)) { enter = false; if (it.propertyType == UnityEditor.SerializedPropertyType.ObjectReference && it.objectReferenceValue is UnityEngine.Splines.SplineContainer) it.objectReferenceValue = container; }
    aso.FindProperty("seed").intValue = seed;
    aso.ApplyModifiedProperties();
    var spline = container.Spline; spline.Clear();
    var rnd = new System.Random(seed);
    const int Knots = 9;
    for (int i = 0; i < Knots; i++)
    {
        float a = i / (float)Knots * UnityEngine.Mathf.PI * 2f, wobble = 0.78f + (float)rnd.NextDouble() * 0.44f;
        spline.Add(new UnityEngine.Splines.BezierKnot(new Unity.Mathematics.float3(cx + UnityEngine.Mathf.Cos(a) * rx * wobble, 20f, cz + UnityEngine.Mathf.Sin(a) * rz * wobble)), UnityEngine.Splines.TangentMode.AutoSmooth);
    }
    spline.Closed = true;
    aso.Update();
    var layers = aso.FindProperty("layers");
    for (int i = 0; i < layers.arraySize; i++)
    {
        var l = layers.GetArrayElementAtIndex(i);
        string pal = l.FindPropertyRelative("palette").objectReferenceValue != null ? l.FindPropertyRelative("palette").objectReferenceValue.name : "";
        if (pal == "Prologue Meadow Trees") { l.FindPropertyRelative("palette").objectReferenceValue = islandTrees; l.FindPropertyRelative("density").floatValue = 4.5f; l.FindPropertyRelative("edgeFade").floatValue = 2f; l.FindPropertyRelative("clumping").floatValue = 0f; }
        else if (pal == "Prologue Meadow Young Trees") { l.FindPropertyRelative("palette").objectReferenceValue = islandYoung; l.FindPropertyRelative("density").floatValue = 6f; l.FindPropertyRelative("edgeFade").floatValue = 0.5f; l.FindPropertyRelative("clumping").floatValue = 0f; }
        else if (pal == "Prologue Meadow Shrubs") { l.FindPropertyRelative("palette").objectReferenceValue = islandShrubs; l.FindPropertyRelative("density").floatValue = 14f; l.FindPropertyRelative("edgeFade").floatValue = 0f; l.FindPropertyRelative("clumping").floatValue = 0.4f; l.FindPropertyRelative("clumpSize").floatValue = 5f; }
    }
    aso.ApplyModifiedProperties();
    made.Append(name + " ");
}
Island("Grove Island West", -300f, -25f, 11f, 8f, 81204); // south of the river once it hugged the road (2026-12-04)
Island("Grove Island East", -186f, -31f, 12f, 7f, 81205);
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
WorldBuilder.RebuildTerrain(meadow);
foreach (var n in new[] { "Grove Island West", "Grove Island East" }) { var g = worldGroup.Find(n)?.Find("Generated"); made.Append(n + ": " + (g ? g.childCount : 0) + " objects; "); }
return made.ToString();
