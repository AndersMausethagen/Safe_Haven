// The Haven's ring stream and outcrops (world review 2026-12-04, designer P2 "the ring stream: willow and alder", P1 "outcrops read as
// craters: ... a slab-and-moss top, and one pine"). In the Haven's TerrainData only (the scene untouched), painted trees appended:
// - along every stream 70-230 m from the portal, every 28-40 m on alternating banks, 3-6 m from the water: a riverside clump of
//   birch and young birch (the Haven has no alder or willow; birch is the waterside tree here) over a skirt of shrubs; clear of roads,
//   the farm's fields, the footbridge and stepping stones, steep ground and other trees;
// - Outcrops 1 and 2 (the middle ring's): their middles sag ~1.5 m under their rims (a crater from above); the hollow gets a Scots
//   pine, young spruce and birch and shrubs, so it reads as a wooded knoll. (Opening a rim like Wolves' Rock's needs the scene: their
//   crag pieces are scene objects, and a height edit there is the World Builder's to absorb.)
// Choppable trees are felled and saved like the rest of the woods; Resources/Terrain Tree Remaps.asset carries every save over (the
// entries composed to the new count). Run once (it guards against a second run).
var terrain = UnityEngine.GameObject.Find("Safe Haven Terrain").GetComponent<UnityEngine.Terrain>();
var d = terrain.terrainData; var o = terrain.transform.position; var size = d.size;
var protos = new System.Collections.Generic.List<UnityEngine.TreePrototype>(d.treePrototypes);
foreach (var tp in protos) if (tp.prefab != null && tp.prefab.name == "Scots Pine A") return "already run: the Haven has Scots pines";
int Existing(string n) { for (int i = 0; i < protos.Count; i++) if (protos[i].prefab != null && protos[i].prefab.name == n) return i; throw new System.Exception("no prototype " + n); }
int Add(string path) { var g = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/" + path + ".prefab"); if (g == null) throw new System.Exception("missing " + path); protos.Add(new UnityEngine.TreePrototype { prefab = g }); return protos.Count - 1; }
int birchA = Existing("Birch A"), birchB = Existing("Birch B"), youngA = Existing("Young Birch A"), youngB = Existing("Young Birch B");
int shrubBroad = Existing("Broadleaf Shrub"), shrubA = Existing("Forest Shrub A"), shrubB = Existing("Forest Shrub B"), spruceC = Existing("Norway Spruce C");
int pine = Add("Prefabs/Environment/World/Scots Pine A");
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Haven stream trees");
float H(float x, float z) => d.GetInterpolatedHeight((x - o.x) / size.x, (z - o.z) / size.z) + o.y;
float S(float x, float z) => d.GetSteepness((x - o.x) / size.x, (z - o.z) / size.z);
var rnd = new System.Random(131204);
float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
int aw = d.alphamapWidth; var al = d.GetAlphamaps(0, 0, aw, aw);
int lPath = -1; for (int i = 0; i < d.terrainLayers.Length; i++) if (d.terrainLayers[i].name == "Haven Path") lPath = i;
float PathAt(float x, float z) { int ax = UnityEngine.Mathf.Clamp((int)((x - o.x) / size.x * aw), 0, aw - 1), az = UnityEngine.Mathf.Clamp((int)((z - o.z) / size.z * aw), 0, aw - 1); return al[az, ax, lPath]; }
// Keep-outs: the farm's fields, the dressing's footbridge and stones, and every tree standing (a 3 m grid of what's taken).
var keepOut = new System.Collections.Generic.List<UnityEngine.Vector3>
{
    new UnityEngine.Vector3(10f, -195f, 30f), new UnityEngine.Vector3(48f, -197f, 26f), // the fields
    new UnityEngine.Vector3(-94f, -102f, 9f), new UnityEngine.Vector3(106f, 10f, 7f),   // footbridge, stepping stones
};
var taken = new System.Collections.Generic.HashSet<long>();
long Key(float x, float z) => ((long)UnityEngine.Mathf.FloorToInt(x / 3f) << 32) ^ (uint)UnityEngine.Mathf.FloorToInt(z / 3f);
var before = d.treeInstances;
foreach (var ti in before) { var p = d.treePrototypes[ti.prototypeIndex].prefab; if (p != null && p.GetComponent<ChoppableTree>() != null) taken.Add(Key(o.x + ti.position.x * size.x, o.z + ti.position.z * size.z)); }
bool Free(float x, float z, bool needDry = true)
{
    foreach (var k in keepOut) if ((x - k.x) * (x - k.x) + (z - k.y) * (z - k.y) < k.z * k.z) return false;
    if (S(x, z) > 18f || PathAt(x, z) > 0.4f) return false;
    if (needDry && WaterSurface.TryFind(new UnityEngine.Vector3(x, H(x, z) + 1f, z), 1.2f, out _)) return false;
    return !taken.Contains(Key(x, z));
}
var added = new System.Collections.Generic.List<UnityEngine.TreeInstance>();
void Put(int proto, float x, float z, float w, float h)
{
    added.Add(new UnityEngine.TreeInstance { prototypeIndex = proto, position = new UnityEngine.Vector3((x - o.x) / size.x, (H(x, z) - o.y) / size.y, (z - o.z) / size.z), rotation = R(0f, 6.283f), widthScale = w, heightScale = h, color = UnityEngine.Color.white, lightmapColor = UnityEngine.Color.white });
    taken.Add(Key(x, z));
}
// ---- riverside clumps ----
int clumps = 0, clumpTrees = 0;
foreach (var r in UnityEngine.Object.FindObjectsByType<RiverFeature>(UnityEngine.FindObjectsInactive.Exclude))
{
    float len = UnityEngine.Splines.SplineUtility.CalculateLength(r.Spline, r.transform.localToWorldMatrix);
    float next = R(10f, 25f); int side = rnd.NextDouble() < 0.5 ? 1 : -1;
    for (float s = 0; s < len; s += 1f)
    {
        if (s < next) continue;
        float t = s / len;
        var p = r.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(r.Spline, t));
        float rad = new UnityEngine.Vector2(p.x, p.z).magnitude;
        if (rad < 70f || rad > 230f) { next = s + 5f; continue; }
        var q = r.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(r.Spline, UnityEngine.Mathf.Min(1f, t + 1f / len)));
        var along = new UnityEngine.Vector2(q.x - p.x, q.z - p.z).normalized; var across = new UnityEngine.Vector2(-along.y, along.x) * side;
        var c = new UnityEngine.Vector2(p.x, p.z) + across * (r.Width * 0.5f + R(3f, 6f));
        if (!Free(c.x, c.y)) { next = s + 4f; continue; }
        // The clump: one or two birches, young ones round them, shrubs at the water's side.
        int trees = 0;
        int big = rnd.NextDouble() < 0.6 ? 1 : 2;
        for (int k = 0; k < big; k++) { var at = c + new UnityEngine.Vector2(R(-2f, 2f), R(-2f, 2f)); if (Free(at.x, at.y)) { Put(rnd.NextDouble() < 0.5 ? birchA : birchB, at.x, at.y, R(0.8f, 1.05f), R(0.85f, 1.15f)); trees++; } }
        int young = rnd.Next(1, 4);
        for (int k = 0; k < young; k++) { var at = c + new UnityEngine.Vector2(R(-4f, 4f), R(-4f, 4f)); if (Free(at.x, at.y)) { Put(rnd.NextDouble() < 0.5 ? youngA : youngB, at.x, at.y, R(0.7f, 1f), R(0.7f, 1.1f)); trees++; } }
        int shrubs = rnd.Next(2, 5);
        for (int k = 0; k < shrubs; k++) { var at = c - across.normalized * R(0.5f, 2.5f) + along * R(-4f, 4f); if (Free(at.x, at.y)) { int kind = rnd.Next(3); Put(kind == 0 ? shrubBroad : kind == 1 ? shrubA : shrubB, at.x, at.y, R(0.8f, 1.2f), R(0.8f, 1.2f)); trees++; } }
        if (trees > 0) { clumps++; clumpTrees += trees; }
        side = -side; next = s + R(28f, 40f);
    }
}
// ---- the outcrops' hollows ----
int knoll = 0;
foreach (var c in new[] { new UnityEngine.Vector2(35f, -109f), new UnityEngine.Vector2(-106f, -62f) })
{
    var top = c + new UnityEngine.Vector2(R(-1.5f, 1.5f), R(1f, 2.5f));
    Put(pine, top.x, top.y, R(0.95f, 1.1f), R(1f, 1.2f)); knoll++;
    for (int k = 0; k < 3; k++) { var at = c + new UnityEngine.Vector2(R(-5f, 5f), R(-5f, 5f)); if (Free(at.x, at.y, false)) { Put(k == 0 ? spruceC : (k == 1 ? youngA : youngB), at.x, at.y, R(0.6f, 0.85f), R(0.6f, 0.9f)); knoll++; } }
    for (int k = 0; k < 6; k++) { var a = R(0f, 6.283f); var at = c + new UnityEngine.Vector2(UnityEngine.Mathf.Cos(a), UnityEngine.Mathf.Sin(a)) * R(2f, 6.5f); if (Free(at.x, at.y, false)) { int kind = rnd.Next(3); Put(kind == 0 ? shrubBroad : kind == 1 ? shrubA : shrubB, at.x, at.y, R(0.9f, 1.3f), R(0.9f, 1.3f)); knoll++; } }
}
// ---- write the trees (appended: every old index keeps its place) and the remaps ----
var all = new System.Collections.Generic.List<UnityEngine.TreeInstance>(before);
all.AddRange(added);
d.treePrototypes = protos.ToArray();
d.SetTreeInstances(all.ToArray(), true);
d.RefreshPrototypes();
const string remapPath = "Assets/_Project/Resources/Terrain Tree Remaps.asset";
var remaps = UnityEditor.AssetDatabase.LoadAssetAtPath<TerrainTreeRemaps>(remapPath);
int newCount = all.Count;
var fresh = new System.Collections.Generic.List<TerrainTreeRemaps.Remap>();
foreach (var rm in remaps.Remaps)
{
    // Every entry led to the old count; nothing was removed, so each index keeps its place: only the count moves on.
    if (rm.terrain == d && rm.toCount == before.Length) fresh.Add(new TerrainTreeRemaps.Remap { terrain = d, fromCount = rm.fromCount, toCount = newCount, newIndexOf = rm.newIndexOf });
    else if (rm.terrain != d) fresh.Add(rm);
}
var identity = new int[before.Length]; for (int i = 0; i < identity.Length; i++) identity[i] = i;
fresh.Add(new TerrainTreeRemaps.Remap { terrain = d, fromCount = before.Length, toCount = newCount, newIndexOf = identity });
remaps.Remaps.Clear(); remaps.Remaps.AddRange(fresh);
UnityEditor.EditorUtility.SetDirty(remaps);
UnityEditor.EditorUtility.SetDirty(d);
UnityEditor.AssetDatabase.SaveAssets();
return "riverside clumps " + clumps + " (" + clumpTrees + " trees and shrubs); outcrop hollows " + knoll + "; trees " + before.Length + " -> " + newCount + "; remaps " + fresh.Count;
