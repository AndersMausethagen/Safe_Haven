// Prologue meadow groves (world review 2026-12-04): the meadow's groves were one maple palette shared with the Haven, spread
// evenly, and read as rows of lollipops. Makes prologue-only palettes (birch, Norway spruce, a few maples; young birch and spruce;
// shrubs), points the three meadow groves at them, clumps them harder and adds a shrub understorey. The Haven's palettes are not
// touched. Idempotent: palettes are rewritten in place, layers found by name. The terrain is rebuilt afterwards.
const string folder = "Assets/_Project/Data/World/Prologue";
UnityEngine.GameObject P(string path) { var g = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/" + path + ".prefab"); if (g == null) throw new System.Exception("missing " + path); return g; }
ScatterPalette Palette(string name, float spacing, params (string path, float weight, UnityEngine.Vector2 scale, float sink, float align)[] entries)
{
    string path = folder + "/" + name + ".asset";
    var pal = UnityEditor.AssetDatabase.LoadAssetAtPath<ScatterPalette>(path);
    if (pal == null) { pal = UnityEngine.ScriptableObject.CreateInstance<ScatterPalette>(); UnityEditor.AssetDatabase.CreateAsset(pal, path); }
    pal.spacing = spacing;
    pal.entries.Clear();
    foreach (var e in entries) pal.entries.Add(new ScatterPalette.Entry { prefab = P(e.path), weight = e.weight, scale = e.scale, sink = e.sink, alignToSlope = e.align, randomYaw = true });
    UnityEditor.EditorUtility.SetDirty(pal);
    return pal;
}
var big = new UnityEngine.Vector2(0.8f, 1.15f);
var trees = Palette("Prologue Meadow Trees", 5f,
    ("Art/Vegetation/Birch/Birch A", 1f, big, 0.1f, 0f),
    ("Art/Vegetation/Birch/Birch B", 0.9f, big, 0.1f, 0f),
    ("Prefabs/Environment/World/Norway Spruce A", 0.7f, new UnityEngine.Vector2(0.75f, 1.2f), 0.1f, 0f),
    ("Prefabs/Environment/World/Norway Spruce B", 0.6f, new UnityEngine.Vector2(0.75f, 1.2f), 0.1f, 0f),
    ("Prefabs/Environment/World/Norway Spruce C", 0.5f, new UnityEngine.Vector2(0.75f, 1.2f), 0.1f, 0f),
    ("Art/Vegetation/Safe Haven/Trees/Sugar Maple A", 0.35f, big, 0.44f, 0f),
    ("Art/Vegetation/Safe Haven/Trees/Sugar Maple C", 0.25f, big, 0.48f, 0f));
var young = Palette("Prologue Meadow Young Trees", 2.6f,
    ("Art/Vegetation/Birch/Young Birch A", 1f, new UnityEngine.Vector2(0.7f, 1.2f), 0.05f, 0f),
    ("Art/Vegetation/Birch/Young Birch B", 1f, new UnityEngine.Vector2(0.7f, 1.2f), 0.05f, 0f),
    ("Art/Vegetation/Misty Woods/Undergrowth/Young Cedar Bushy", 0.6f, new UnityEngine.Vector2(0.7f, 1.1f), 0.1f, 0f),
    ("Art/Vegetation/Misty Woods/Undergrowth/Maple Sapling A", 0.4f, new UnityEngine.Vector2(0.8f, 1.2f), 0.24f, 0f));
var shrubs = Palette("Prologue Meadow Shrubs", 1.6f,
    ("Art/Vegetation/Misty Woods/Undergrowth/Forest Shrub A", 1f, new UnityEngine.Vector2(0.7f, 1.3f), 0.05f, 0.4f),
    ("Art/Vegetation/Misty Woods/Undergrowth/Forest Shrub B", 1f, new UnityEngine.Vector2(0.7f, 1.3f), 0.05f, 0.4f),
    ("Art/Vegetation/Misty Woods/Undergrowth/Broadleaf Shrub", 0.7f, new UnityEngine.Vector2(0.7f, 1.2f), 0.05f, 0.4f),
    ("Art/Vegetation/Misty Woods/Undergrowth/Young Cedar Small", 0.5f, new UnityEngine.Vector2(0.6f, 1.1f), 0.05f, 0.2f));
UnityEditor.AssetDatabase.SaveAssets();

var sb = new System.Text.StringBuilder();
foreach (var name in new[] { "Grove in the North-West", "Grove South of the River", "Grove on the North Slope" })
{
    BiomeArea area = null;
    foreach (var b in UnityEngine.Object.FindObjectsByType<BiomeArea>(UnityEngine.FindObjectsInactive.Include)) if (b.name == name) area = b;
    if (area == null) { sb.AppendLine("no " + name); continue; }
    var so = new UnityEditor.SerializedObject(area);
    var layers = so.FindProperty("layers");
    UnityEditor.SerializedProperty shrubLayer = null;
    for (int i = 0; i < layers.arraySize; i++)
    {
        var l = layers.GetArrayElementAtIndex(i);
        var pal = l.FindPropertyRelative("palette");
        string palName = pal.objectReferenceValue != null ? pal.objectReferenceValue.name : "";
        if (palName == "Haven Lake Trees" || palName == trees.name)
        {
            pal.objectReferenceValue = trees;
            l.FindPropertyRelative("density").floatValue = 1.5f;
            l.FindPropertyRelative("clumping").floatValue = 0.8f;
            l.FindPropertyRelative("clumpSize").floatValue = 22f;
            l.FindPropertyRelative("edgeFade").floatValue = 10f;
        }
        else if (palName == "Haven Lake Young Trees" || palName == young.name)
        {
            pal.objectReferenceValue = young;
            l.FindPropertyRelative("density").floatValue = 1.1f;
            l.FindPropertyRelative("clumping").floatValue = 0.75f;
            l.FindPropertyRelative("clumpSize").floatValue = 14f;
            l.FindPropertyRelative("edgeFade").floatValue = 2f;
        }
        if (palName == shrubs.name) shrubLayer = l;
    }
    if (shrubLayer == null)
    {
        // After the young trees, before the forest floor: shrubs gather in clumps, also at the grove's edge (little edge fade).
        layers.InsertArrayElementAtIndex(2);
        shrubLayer = layers.GetArrayElementAtIndex(2);
        shrubLayer.FindPropertyRelative("name").stringValue = "Shrubs";
        shrubLayer.FindPropertyRelative("palette").objectReferenceValue = shrubs;
        shrubLayer.FindPropertyRelative("slope").vector2Value = new UnityEngine.Vector2(0f, 32f);
        shrubLayer.FindPropertyRelative("limitHeight").boolValue = false;
        shrubLayer.FindPropertyRelative("onGround").arraySize = 0;
        shrubLayer.FindPropertyRelative("groundAmount").floatValue = 0.4f;
        shrubLayer.FindPropertyRelative("awayFromWater").floatValue = 1f;
        shrubLayer.FindPropertyRelative("awayFromPaths").floatValue = 1.5f;
        shrubLayer.FindPropertyRelative("awayFromCliffs").floatValue = 0.5f;
    }
    shrubLayer.FindPropertyRelative("density").floatValue = 3f;
    shrubLayer.FindPropertyRelative("clumping").floatValue = 0.7f;
    shrubLayer.FindPropertyRelative("clumpSize").floatValue = 9f;
    shrubLayer.FindPropertyRelative("edgeFade").floatValue = 0.5f;
    so.ApplyModifiedProperties();
    sb.AppendLine(name + " layers=" + layers.arraySize);
}
return sb.ToString();
