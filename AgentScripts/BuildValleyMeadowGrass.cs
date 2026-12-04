// Troll Valley meadow grass (the user, 2026-12-04: "the grass in Troll valley looks way to thin and small. I want it to be much
// longer and denser and wind shall move through it like waves in the ocean in patches").
// Targeted script (not a bulk builder): makes the long-blade clump mesh and its material, and points the valley's own
// Tall Grass prefab (Art/Vegetation/Troll Valley) at them. Run: unity command script eval --file AgentScripts/BuildValleyMeadowGrass.cs
const string folder = "Assets/_Project/Art/Vegetation/Troll Valley";
string meshPath = folder + "/Valley Meadow Grass.asset";
string matPath = folder + "/Troll Valley Meadow Grass.mat";
// 24 long blades of 5 pieces each (240 triangles), arching over at the tips, in a clump about 0.6 m across.
UnityEngine.Mesh mesh = GrassSetup.BuildClump(24, 0.3f, 1.0f, 1204, 0.6f, 1.5f, 5);
mesh.name = "Valley Meadow Grass";
var oldMesh = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(meshPath);
if (oldMesh != null) { UnityEditor.EditorUtility.CopySerialized(mesh, oldMesh); mesh = oldMesh; }
else UnityEditor.AssetDatabase.CreateAsset(mesh, meshPath);

var source = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Material>("Assets/_Project/Art/Generated/Grass/Tall Grass.mat");
var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(matPath);
if (mat == null) { mat = new UnityEngine.Material(source); UnityEditor.AssetDatabase.CreateAsset(mat, matPath); }
else mat.CopyPropertiesFromMaterial(source);
mat.name = "Troll Valley Meadow Grass";
mat.SetFloat("_FacingBlades", 1f);
mat.SetFloat("_Cutoff", 0.4f);
// A drier, lighter valley green than the Haven's (art direction: yellows, whites and greens, lighter but not the Haven).
mat.SetColor("_BottomColor", new UnityEngine.Color(0.14f, 0.17f, 0.07f));
mat.SetColor("_TopColor", new UnityEngine.Color(0.50f, 0.52f, 0.27f));
mat.SetColor("_DryColor", new UnityEngine.Color(0.68f, 0.60f, 0.38f));
mat.SetFloat("_DryAmount", 0.42f);
mat.SetFloat("_PatchScale", 9f);
mat.SetFloat("_GroundColor", 0.25f);
mat.SetFloat("_GroundTip", 0.1f);
mat.SetFloat("_BladeVariation", 0.35f);
mat.SetFloat("_ClumpScale", 2.2f);
mat.SetFloat("_ClumpHeight", 0.3f);
mat.SetFloat("_Translucency", 0.4f);
mat.SetFloat("_NormalUp", 0.65f);
mat.SetFloat("_FarEnd", 50f);
mat.SetFloat("_FarDensity", 0.45f);
// Values as tuned by eye in a launched raid (seed 1101). Wind: a soft sway, gust fronts that lay the meadow over in rolling bands, calm patches between.
mat.SetFloat("_WindStrength", 0.16f);
mat.SetFloat("_WindSpeed", 0.9f);
mat.SetFloat("_Flutter", 0.25f);
mat.SetFloat("_WindWaves", 0.8f);
mat.SetFloat("_GustStrength", 0.45f);
mat.SetFloat("_GustScale", 7f);
mat.SetFloat("_GustSpeed", 5.5f);
mat.SetFloat("_GustSheen", 0.3f);
mat.SetColor("_SheenColor", new UnityEngine.Color(0.70f, 0.71f, 0.52f));
mat.SetFloat("_CalmPatches", 0.7f);
mat.SetFloat("_PushStrength", 0.45f);
mat.SetFloat("_Flatten", 0.55f);
UnityEditor.EditorUtility.SetDirty(mat);

string prefabPath = folder + "/Tall Grass.prefab";
var root = UnityEditor.PrefabUtility.LoadPrefabContents(prefabPath);
root.GetComponent<UnityEngine.MeshFilter>().sharedMesh = mesh;
root.GetComponent<UnityEngine.MeshRenderer>().sharedMaterial = mat;
UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
UnityEditor.PrefabUtility.UnloadPrefabContents(root);
UnityEditor.AssetDatabase.SaveAssets();
return "mesh tris=" + (mesh.triangles.Length / 3) + " bounds=" + mesh.bounds;
