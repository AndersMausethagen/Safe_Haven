// Prologue road as an old cart track (world review 2026-12-04): the road painted the shared "Trodden Path" layer (sRGB ~161,156,145),
// which read near white beside the meadow, with a 1.6 m airbrushed edge and no natural look. Makes a prologue-only copy, "Prologue
// Cart Track", darker and warmer (remap max 0.68/0.62/0.54: ~110,97,78), adds it to both prologue terrains, points both road
// features at it, turns on the PathFeature natural look (wander, patches, shoulder, ragged grass) with a narrower edge and edge
// stones, refreshes displacement (the new layer's profile copies Trodden Path's) and rebuilds. Idempotent.
const string layerPath = "Assets/_Project/Data/Prologue/Vegetation/Prologue Cart Track.terrainlayer";
const string sourcePath = "Assets/_Project/Art/Terrain/World/Trodden Path/Trodden Path.terrainlayer";
var source = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TerrainLayer>(sourcePath);
var track = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TerrainLayer>(layerPath);
if (track == null) { UnityEditor.AssetDatabase.CopyAsset(sourcePath, layerPath); track = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TerrainLayer>(layerPath); }
// 0.68/0.62/0.54 first; still pale beige in Play (2026-12-04), so darker and browner.
track.diffuseRemapMax = new UnityEngine.Vector4(0.56f, 0.5f, 0.42f, 1f);
UnityEditor.EditorUtility.SetDirty(track);
var sb = new System.Text.StringBuilder();
var terrains = new[] { UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>(), UnityEngine.GameObject.Find("Raid Terrain").GetComponent<UnityEngine.Terrain>() };
foreach (var t in terrains)
{
    var d = t.terrainData;
    if (System.Array.IndexOf(d.terrainLayers, track) < 0)
    {
        UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Cart track layer");
        var list = new System.Collections.Generic.List<UnityEngine.TerrainLayer>(d.terrainLayers) { track };
        d.terrainLayers = list.ToArray();
        UnityEditor.EditorUtility.SetDirty(d);
    }
    TerrainDisplacementEditor.Apply(t);
    var profile = t.GetComponent<TerrainSurface>().Profile;
    var from = profile.Find(source); var to = profile.Find(track);
    if (from != null && to != null)
    {
        to.heightMap = from.heightMap; to.channel = from.channel; to.amplitude = from.amplitude; to.midpoint = from.midpoint;
        to.contrast = from.contrast; to.footprintResponse = from.footprintResponse; to.rock = from.rock;
        UnityEditor.EditorUtility.SetDirty(profile);
        TerrainDisplacementEditor.Apply(t);
    }
    sb.AppendLine(t.name + " layers=" + d.terrainLayers.Length + " profile copied=" + (from != null && to != null));
}
var edge = UnityEditor.AssetDatabase.LoadAssetAtPath<ScatterPalette>("Assets/_Project/Data/World/Safe Haven/Haven Lake River Stones.asset");
foreach (var f in UnityEngine.Object.FindObjectsByType<PathFeature>(UnityEngine.FindObjectsInactive.Include))
{
    if (f.name != "The Old Road (Meadow)" && f.name != "The Old Road (Forest)") continue;
    var so = new UnityEditor.SerializedObject(f);
    so.FindProperty("layer").objectReferenceValue = track;
    if (f.name == "The Old Road (Meadow)")
    {
        so.FindProperty("softEdge").floatValue = 0.9f;
        so.FindProperty("widthWander").floatValue = 0.3f;
        so.FindProperty("patchiness").floatValue = 0.35f;
        so.FindProperty("shoulder").floatValue = 0.25f;
        so.FindProperty("raggedGrass").floatValue = 0.6f;
        so.FindProperty("edgeScatter").objectReferenceValue = edge;
        so.FindProperty("edgeScatterPer10m").floatValue = 1.2f;
    }
    so.ApplyModifiedProperties();
    sb.AppendLine("road " + f.name);
}
UnityEditor.AssetDatabase.SaveAssets();
foreach (var t in terrains) WorldBuilder.RebuildTerrain(t);
return sb.ToString();
