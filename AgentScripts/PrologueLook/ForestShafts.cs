// Prologue: morning light shafts at the forest's edge (world review 2026-12-04, artist P2 "light shafts"): the morning-to-dusk door
// at the end of the meadow. A local volume, "Forest Edge Shafts", over the threshold (x -165..-85, the whole edge north to south,
// camera heights included) raises the atmosphere's shafts only: their particles (Shaft Density, independent of the fog's thickness,
// so no pale veil) and their strength, a little more glow towards the sun. Blends in over 25 m as the camera comes to the edge. The
// meadow and the forest keep their own volumes. Profile: Data/Prologue/Prologue Forest Edge Shafts.asset. Idempotent.
const string profilePath = "Assets/_Project/Data/Prologue/Prologue Forest Edge Shafts.asset";
var profile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(profilePath);
if (profile == null) { profile = UnityEngine.ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>(); UnityEditor.AssetDatabase.CreateAsset(profile, profilePath); }
if (!profile.TryGet<AtmosphericFog>(out var fog)) { fog = profile.Add<AtmosphericFog>(false); UnityEditor.AssetDatabase.AddObjectToAsset(fog, profile); }
fog.active = true;
fog.shaftDensity.Override(0.008f);
fog.shaftIntensity.Override(5f);
fog.shaftGlow.Override(0.5f);
UnityEditor.EditorUtility.SetDirty(fog); UnityEditor.EditorUtility.SetDirty(profile);
UnityEditor.AssetDatabase.SaveAssets();
// The volume beside the meadow's own (same parent).
var meadowVolume = UnityEngine.GameObject.Find("Prologue Meadow Morning");
var existing = UnityEngine.GameObject.Find("Forest Edge Shafts");
if (existing != null) UnityEngine.Object.DestroyImmediate(existing);
var go = new UnityEngine.GameObject("Forest Edge Shafts");
if (meadowVolume != null) go.transform.SetParent(meadowVolume.transform.parent, false);
go.transform.position = new UnityEngine.Vector3(-125f, 25f, 0f);
var box = go.AddComponent<UnityEngine.BoxCollider>(); box.isTrigger = true; box.size = new UnityEngine.Vector3(80f, 90f, 200f);
var volume = go.AddComponent<UnityEngine.Rendering.Volume>();
volume.isGlobal = false; volume.priority = 0.6f; volume.blendDistance = 25f; volume.weight = 1f; volume.sharedProfile = profile;
go.layer = UnityEngine.LayerMask.NameToLayer("Ignore Raycast"); // as the meadow's volume
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);
return "forest edge shafts volume at " + go.transform.position + " under " + (go.transform.parent ? go.transform.parent.name : "root");
