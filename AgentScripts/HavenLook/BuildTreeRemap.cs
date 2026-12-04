// The Haven's tree remap (2026-12-04): the middle-zone edit (HavenMiddle.cs, HavenGroves.cs) thinned saplings and added groves and
// rocks to the Haven's terrain, so saves from before hold felled-tree and gathered-rock indices against the old list. Compares the
// TerrainData before the edit (put at Assets/__tmpRestore/HavenOld.asset from git: b33153bcd^) with the one in the project and
// writes the remap into Resources/Terrain Tree Remaps.asset (TerrainTreeRemaps), which TerrainTreeMemory reads.
UnityEditor.AssetDatabase.ImportAsset("Assets/__tmpRestore/HavenOld.asset", UnityEditor.ImportAssetOptions.ForceUpdate);
var before = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TerrainData>("Assets/__tmpRestore/HavenOld.asset");
var haven = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TerrainData>("Assets/_Project/Art/Terrain/SafeHaven/Haven World Terrain.asset");
if (before == null) return "no old TerrainData at Assets/__tmpRestore/HavenOld.asset";
int[] map = TerrainTreeRemaps.Build(before.treeInstances, haven.treeInstances);
int fromCount = before.treeInstanceCount, toCount = haven.treeInstanceCount;
UnityEditor.AssetDatabase.DeleteAsset("Assets/__tmpRestore");
if (map == null) return "the woods don't keep their order: no remap";
const string path = "Assets/_Project/Resources/Terrain Tree Remaps.asset";
var remaps = UnityEditor.AssetDatabase.LoadAssetAtPath<TerrainTreeRemaps>(path);
if (remaps == null) { remaps = UnityEngine.ScriptableObject.CreateInstance<TerrainTreeRemaps>(); UnityEditor.AssetDatabase.CreateAsset(remaps, path); }
remaps.Remaps.RemoveAll(r => r.terrain == haven && r.fromCount == fromCount);
remaps.Remaps.Add(new TerrainTreeRemaps.Remap { terrain = haven, fromCount = fromCount, toCount = toCount, newIndexOf = map });
UnityEditor.EditorUtility.SetDirty(remaps);
UnityEditor.AssetDatabase.SaveAssets();
int gone = 0; foreach (int m in map) if (m < 0) gone++;
return "remap " + fromCount + " -> " + toCount + ": " + gone + " removed, " + (fromCount - gone) + " kept";
