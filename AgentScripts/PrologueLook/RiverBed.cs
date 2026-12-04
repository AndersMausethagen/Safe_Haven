// Prologue river and stream beds (world review 2026-12-04, designer P2 "the river is a canal"): the beds painted the shared pale
// Gravel (sRGB ~148,130,107), which showed through the clear water as a bright channel. Both rivers' bed now paints the meadow's
// own dark Muddy Bank (~106,89,53), as their banks do: a darker bed with no new layer (a prologue-only copy of Gravel was tried
// first: a 13th layer gave every prologue terrain a fourth splat map, ~5 MB, for a bed under water). The bed is the feature's own
// paint, so the terrains are rebuilt. Also takes that tried layer back off any terrain that has it. Idempotent.
const string triedPath = "Assets/_Project/Data/Prologue/Vegetation/Prologue River Bed.terrainlayer";
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
UnityEngine.TerrainLayer mud = null;
foreach (var l in meadow.terrainData.terrainLayers) if (l.name == "Muddy Bank") mud = l;
var sb = new System.Text.StringBuilder();
foreach (var f in UnityEngine.Object.FindObjectsByType<RiverFeature>(UnityEngine.FindObjectsInactive.Include))
{
    var so = new UnityEditor.SerializedObject(f);
    so.FindProperty("bedLayer").objectReferenceValue = mud;
    so.ApplyModifiedProperties();
    sb.Append(f.name + " bed Muddy Bank; ");
}
var tried = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TerrainLayer>(triedPath);
var terrains = UnityEngine.Object.FindObjectsByType<UnityEngine.Terrain>(UnityEngine.FindObjectsInactive.Include);
if (tried != null)
{
    foreach (var t in terrains)
    {
        var d = t.terrainData; int at = System.Array.IndexOf(d.terrainLayers, tried);
        if (at < 0) continue;
        // Its weight goes to Muddy Bank (the bed's paint now) before the layer goes.
        int mudAt = System.Array.IndexOf(d.terrainLayers, mud);
        var a = d.GetAlphamaps(0, 0, d.alphamapWidth, d.alphamapHeight);
        if (mudAt >= 0) for (int z = 0; z < d.alphamapHeight; z++) for (int x = 0; x < d.alphamapWidth; x++) { a[z, x, mudAt] += a[z, x, at]; a[z, x, at] = 0f; }
        d.SetAlphamaps(0, 0, a);
        var list = new System.Collections.Generic.List<UnityEngine.TerrainLayer>(d.terrainLayers); list.RemoveAt(at);
        d.terrainLayers = list.ToArray();
        UnityEditor.EditorUtility.SetDirty(d);
        TerrainDisplacementEditor.Apply(t);
        sb.Append(t.name + " layers " + d.terrainLayers.Length + (mudAt < 0 ? " (no Muddy Bank: weight dropped)" : "") + "; ");
    }
}
foreach (var t in new[] { meadow, UnityEngine.GameObject.Find("Raid Terrain").GetComponent<UnityEngine.Terrain>() }) WorldBuilder.RebuildTerrain(t);
UnityEditor.AssetDatabase.SaveAssets();
if (tried != null) UnityEditor.AssetDatabase.DeleteAsset(triedPath);
return sb.ToString();
