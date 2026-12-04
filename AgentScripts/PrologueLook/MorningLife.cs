// Prologue morning: life and light over the meadow (world review 2026-12-04, artist D1, D5). Under "Prologue Dressing/Morning"
// (remade each run):
// - Meadow Fluff (Troll Valley's drifting seed fluff and pollen, carried by the shared wind) round what the camera looks at;
// - Butterflies: the same drifting, as a few fluttering two-frame sprites (Art/Vegetation/Meadow Life/Butterfly.png), white, pale
//   yellow, orange and blue, low over the grass, none by night;
// - a local volume over the meadow (Prologue Meadow Morning): a slightly cooler white balance against the olive cast, a touch more
//   saturation, cool shadows and warm highlights. Local and prologue-only: the meadow's global volume is the Haven's own.
const string lifeFolder = "Assets/_Project/Art/Vegetation/Meadow Life";
var texPath = lifeFolder + "/Butterfly.png";
UnityEditor.AssetDatabase.ImportAsset(texPath, UnityEditor.ImportAssetOptions.ForceSynchronousImport);
var importer = (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(texPath);
importer.alphaIsTransparency = true; importer.mipmapEnabled = true; importer.wrapMode = UnityEngine.TextureWrapMode.Clamp; importer.SaveAndReimport();
var tex = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Texture2D>(texPath);
var fluffPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/Prefabs/Systems/Meadow Fluff.prefab");
var fluffMat = fluffPrefab.GetComponent<UnityEngine.ParticleSystemRenderer>().sharedMaterial;
var matPath = lifeFolder + "/Butterfly.mat";
var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(matPath);
if (mat == null) { mat = new UnityEngine.Material(fluffMat); UnityEditor.AssetDatabase.CreateAsset(mat, matPath); }
mat.CopyPropertiesFromMaterial(fluffMat);
mat.mainTexture = tex; mat.SetTexture("_BaseMap", tex);
UnityEditor.EditorUtility.SetDirty(mat);

var prefabPath = lifeFolder + "/Butterflies.prefab";
var temp = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(fluffPrefab);
UnityEditor.PrefabUtility.UnpackPrefabInstance(temp, UnityEditor.PrefabUnpackMode.Completely, UnityEditor.InteractionMode.AutomatedAction);
temp.name = "Butterflies";
var ps = temp.GetComponent<UnityEngine.ParticleSystem>();
var main = ps.main;
main.startSize = new UnityEngine.ParticleSystem.MinMaxCurve(0.18f, 0.28f);
main.startLifetime = new UnityEngine.ParticleSystem.MinMaxCurve(10f, 16f);
var colours = new UnityEngine.Gradient();
colours.SetKeys(new[] { new UnityEngine.GradientColorKey(new UnityEngine.Color(1f, 1f, 0.97f), 0f), new UnityEngine.GradientColorKey(new UnityEngine.Color(1f, 0.92f, 0.45f), 0.35f),
    new UnityEngine.GradientColorKey(new UnityEngine.Color(0.98f, 0.62f, 0.25f), 0.65f), new UnityEngine.GradientColorKey(new UnityEngine.Color(0.55f, 0.72f, 1f), 1f) },
    new[] { new UnityEngine.GradientAlphaKey(1f, 0f), new UnityEngine.GradientAlphaKey(1f, 1f) });
main.startColor = new UnityEngine.ParticleSystem.MinMaxGradient(colours) { mode = UnityEngine.ParticleSystemGradientMode.RandomColor };
main.maxParticles = 60;
var noise = ps.noise; noise.enabled = true; noise.strength = 1.1f; noise.frequency = 0.55f; noise.scrollSpeed = 0.8f; noise.damping = true;
var sheet = ps.textureSheetAnimation; sheet.enabled = true; sheet.numTilesX = 2; sheet.numTilesY = 1;
sheet.animation = UnityEngine.ParticleSystemAnimationType.WholeSheet;
sheet.frameOverTime = new UnityEngine.ParticleSystem.MinMaxCurve(1f, UnityEngine.AnimationCurve.Linear(0f, 0f, 1f, 1f));
sheet.cycleCount = 110; // about eight wing beats a second over a life of ~13 s
temp.GetComponent<UnityEngine.ParticleSystemRenderer>().sharedMaterial = mat;
var flutter = new UnityEditor.SerializedObject(temp.GetComponent<MeadowFluff>());
flutter.FindProperty("aloft").intValue = 9;
flutter.FindProperty("radius").floatValue = 16f;
flutter.FindProperty("height").vector2Value = new UnityEngine.Vector2(0.4f, 1.5f);
flutter.FindProperty("drift").floatValue = 0.25f;
flutter.FindProperty("stillShare").floatValue = 1f;
flutter.FindProperty("galeMultiplier").floatValue = 1f;
flutter.FindProperty("nightShare").floatValue = 0f;
flutter.ApplyModifiedPropertiesWithoutUndo();
UnityEditor.PrefabUtility.SaveAsPrefabAsset(temp, prefabPath);
UnityEngine.Object.DestroyImmediate(temp);
var butterflies = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(prefabPath);

// ---- the scene ----
var dressingRoot = UnityEngine.GameObject.Find("Prologue Dressing");
var old = dressingRoot.transform.Find("Morning");
if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
var holder = new UnityEngine.GameObject("Morning").transform;
holder.SetParent(dressingRoot.transform, false);
UnityEditor.PrefabUtility.InstantiatePrefab(fluffPrefab, holder);
UnityEditor.PrefabUtility.InstantiatePrefab(butterflies, holder);

const string profilePath = "Assets/_Project/Data/Prologue/Prologue Meadow Morning.asset";
var profile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(profilePath);
if (profile == null) { profile = UnityEngine.ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>(); UnityEditor.AssetDatabase.CreateAsset(profile, profilePath); }
foreach (var c in new System.Collections.Generic.List<UnityEngine.Rendering.VolumeComponent>(profile.components)) { profile.Remove(c.GetType()); UnityEngine.Object.DestroyImmediate(c, true); }
var wb = profile.Add<UnityEngine.Rendering.Universal.WhiteBalance>(true);
wb.temperature.Override(-6f); wb.tint.Override(0f);
var adjust = profile.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true);
adjust.saturation.Override(6f);
var split = profile.Add<UnityEngine.Rendering.Universal.SplitToning>(true);
split.shadows.Override(new UnityEngine.Color(0.47f, 0.53f, 0.62f)); split.highlights.Override(new UnityEngine.Color(0.62f, 0.55f, 0.45f)); split.balance.Override(10f);
foreach (var c in profile.components) { c.name = c.GetType().Name; if (!UnityEditor.AssetDatabase.IsSubAsset(c)) UnityEditor.AssetDatabase.AddObjectToAsset(c, profile); }
UnityEditor.EditorUtility.SetDirty(profile);
UnityEditor.AssetDatabase.SaveAssets();
var volumeGo = new UnityEngine.GameObject("Prologue Meadow Morning");
volumeGo.transform.SetParent(holder, false);
volumeGo.transform.position = new UnityEngine.Vector3(-262f, 20f, 0f);
var box = volumeGo.AddComponent<UnityEngine.BoxCollider>(); box.isTrigger = true; box.size = new UnityEngine.Vector3(270f, 140f, 200f);
var volume = volumeGo.AddComponent<UnityEngine.Rendering.Volume>();
volume.isGlobal = false; volume.blendDistance = 30f; volume.priority = 0.5f; volume.sharedProfile = profile;
volumeGo.layer = UnityEngine.LayerMask.NameToLayer("Ignore Raycast");
return "morning: fluff, butterflies, volume";
