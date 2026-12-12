// Puts a creature rigged by Tools/Blender/rig_own_pose.py on its prefab (2026-12-12, OldMossTroll and TrollkjerringV2).
// Run in the Editor: unity command script eval --file AgentScripts/SetCreatureBody.cs --timeout 600
//
// The FBX rests in its own stooped pose, which keeps the mesh whole. Unity needs a T-pose to read clips, so the Avatar is told one
// (HumanDescription.skeleton): the spine tilted back, arms level, legs part straightened. The mesh itself is never bent.
// Build: texture size, Mesh LOD levels, arm raise (degrees; more keeps arms off a cape), leg straightening (0-1), spine tilt (degrees).
// Swap: the prefab's Model child gets the new body; its controller, colliders, height and FootGrounding settings stay.
// Safe to run again: a prefab whose Model already is this FBX is left alone, since a new Model gets new file IDs and breaks what
// scenes point at inside it (the prologue's SetTrigger("Attack") on the troll's Animator, 2026-12-12). After a first swap, look for
// such references (git grep the old Animator's ID) and run Safe Haven > Tools > Fit Humanoid Strides.
using System.Linq; using System.Collections.Generic; using UnityEngine; using UnityEditor;
const string Root = "Assets/_Project/Art/Enemies/Downloaded/";
var log = new System.Text.StringBuilder();
AssetDatabase.Refresh();
string P = "mixamorig:";
void Build(string name, int texSize, int lods, float armRaise, float legStraight, float back, string look)
{
    string dir = Root + name + "/", path = dir + name + ".fbx";
    foreach (string k in new[] { "BaseColor", "Normal" })
    {
        var t = (TextureImporter)AssetImporter.GetAtPath(dir + name + "_" + k + ".png");
        t.textureType = k == "Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default; t.maxTextureSize = texSize; t.streamingMipmaps = true; t.SaveAndReimport();
    }
    var imp = (ModelImporter)AssetImporter.GetAtPath(path);
    imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; imp.importCameras = false; imp.importLights = false; imp.importBlendShapes = false; imp.importAnimation = false;
    imp.generateMeshLods = true; imp.maximumMeshLod = lods; imp.animationType = ModelImporterAnimationType.Human; imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
    HumanDescription d = imp.humanDescription; d.human = new HumanBone[0]; d.skeleton = new SkeletonBone[0]; imp.humanDescription = d; imp.SaveAndReimport();
    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
    var go = Object.Instantiate(asset); go.name = asset.name; go.hideFlags = HideFlags.HideAndDontSave;
    Transform B(string n) => go.GetComponentsInChildren<Transform>().First(x => x.name == P + n);
    void Aim(string bone, string child, Vector3 to, float amount = 1f)
    { var b = B(bone); Vector3 from = (B(child).position - b.position).normalized; b.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to.normalized), amount) * b.rotation; }
    foreach (var (bone, share) in new[] { ("Spine", .4f), ("Spine1", .3f), ("Spine2", .3f) }) { var b = B(bone); b.rotation = Quaternion.Euler(-back * share, 0f, 0f) * b.rotation; }
    foreach (string s in new[] { "Left", "Right" })
    {
        float x = Mathf.Sign(B(s + "Arm").position.x); Quaternion hand = B(s + "Hand").rotation; 
        Vector3 fore0 = (B(s + "Hand").position - B(s + "ForeArm").position).normalized;
        Vector3 to = Quaternion.Euler(0f, 0f, x * armRaise) * new Vector3(x, 0f, 0f);
        Aim(s + "Arm", s + "ForeArm", to); Aim(s + "ForeArm", s + "Hand", to);
        Quaternion foot = B(s + "Foot").rotation;
        Aim(s + "UpLeg", s + "Leg", new Vector3(0.0f, -1f, 0.03f), legStraight); Aim(s + "Leg", s + "Foot", new Vector3(0f, -1f, -0.03f), legStraight);
        B(s + "Foot").rotation = foot;
    }
    var map = new Dictionary<string, string> { ["Hips"] = "Hips", ["Spine"] = "Spine", ["Chest"] = "Spine1", ["UpperChest"] = "Spine2", ["Neck"] = "Neck", ["Head"] = "Head" };
    foreach (string s in new[] { "Left", "Right" })
    { map[s + "Shoulder"] = s + "Shoulder"; map[s + "UpperArm"] = s + "Arm"; map[s + "LowerArm"] = s + "ForeArm"; map[s + "Hand"] = s + "Hand"; map[s + "UpperLeg"] = s + "UpLeg"; map[s + "LowerLeg"] = s + "Leg"; map[s + "Foot"] = s + "Foot"; map[s + "Toes"] = s + "ToeBase"; }
    d = imp.humanDescription;
    d.human = map.Select(m => new HumanBone { humanName = m.Key, boneName = P + m.Value, limit = new HumanLimit { useDefaultValues = true } }).ToArray();
    d.skeleton = go.GetComponentsInChildren<Transform>().Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray();
    imp.humanDescription = d; imp.SaveAndReimport(); Object.DestroyImmediate(go);
    var av = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault(); var sm = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<SkinnedMeshRenderer>();
    log.AppendLine($"{name}: avatar valid={av != null && av.isValid} human={av != null && av.isHuman} tris={sm.sharedMesh.triangles.Length / 3} lods={sm.sharedMesh.lodCount} verts={sm.sharedMesh.vertexCount} bounds={sm.bounds.size}");
    string mat = dir + name + ".mat";
    if (AssetDatabase.LoadAssetAtPath<Material>(mat) == null) AssetDatabase.CopyAsset(Root + "Trollkjerring/Trollkjerring Trollkjerring.mat", mat);
    var m2 = AssetDatabase.LoadAssetAtPath<Material>(mat); m2.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + name + "_BaseColor.png")); m2.SetTexture("_MainTex", m2.GetTexture("_BaseMap")); m2.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + name + "_Normal.png")); 
    // The characters' look (CharacterLook, AgentScripts/BuildCharacterLook.cs): a rim, and light through skin.
    m2.shader = Shader.Find("Safe Haven/Lit (See-Through)"); m2.DisableKeyword("_CHARACTER_SKIN"); m2.DisableKeyword("_CHARACTER_CLOTH"); m2.EnableKeyword(look); m2.EnableKeyword("_NORMALMAP");
    EditorUtility.SetDirty(m2); AssetDatabase.SaveAssetIfDirty(m2);
}
Build("OldMossTroll", 2048, 4, 5f, 0.4f, 26f, "_CHARACTER_SKIN");
Build("TrollkjerringV2", 1024, 3, 14f, 1f, 18f, "_CHARACTER_CLOTH");

void Swap(string creature, string model, float height)
{
    string pp = "Assets/_Project/Prefabs/Enemies/" + creature + ".prefab"; string mp = Root + model + "/" + model + ".fbx";
    GameObject root = PrefabUtility.LoadPrefabContents(pp);
    Transform old = root.transform.Find("Model");
    if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(old.gameObject) == mp) { log.AppendLine(creature + ": already on this body"); PrefabUtility.UnloadPrefabContents(root); return; } var oa = old.GetComponent<Animator>(); var of = old.GetComponent<FootGrounding>();
    var ctl = oa.runtimeAnimatorController; var cull = oa.cullingMode; int index = old.GetSiblingIndex(); int layer = old.gameObject.layer; var olds = old.GetComponentInChildren<SkinnedMeshRenderer>();
    uint rl = olds.renderingLayerMask; int rlayer = olds.gameObject.layer; bool off = olds.updateWhenOffscreen; string extra = string.Join(",", old.GetComponents<Component>().Select(c => c.GetType().Name));
    string ofj = of != null ? EditorJsonUtility.ToJson(of) : null;
    var eyes = old.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Eye").Select(r => r.sharedMaterial).ToArray();
    Object.DestroyImmediate(old.gameObject);
    var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(mp), root.transform); go.name = "Model"; go.transform.SetSiblingIndex(index); go.layer = layer;
    var skin = go.GetComponentInChildren<SkinnedMeshRenderer>(); skin.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Root + model + "/" + model + ".mat"); skin.renderingLayerMask = rl; skin.gameObject.layer = rlayer; skin.updateWhenOffscreen = off;
    var baked = new Mesh(); skin.BakeMesh(baked, true); var pts = baked.vertices.Select(v => skin.transform.TransformPoint(v)).ToArray(); float lo = pts.Min(v => v.y), hi = pts.Max(v => v.y);
    float scale = height / (hi - lo); go.transform.localScale = Vector3.one * scale; go.transform.localPosition = new Vector3(0f, -lo * scale, 0f); go.transform.localRotation = Quaternion.identity;
    var an = go.GetComponent<Animator>(); an.runtimeAnimatorController = ctl; an.applyRootMotion = false; an.cullingMode = cull;
    var fg = go.AddComponent<FootGrounding>(); if (ofj != null) EditorJsonUtility.FromJsonOverwrite(ofj, fg);
    Transform L = go.GetComponentsInChildren<Transform>().First(x => x.name == P + "LeftFoot"), R = go.GetComponentsInChildren<Transform>().First(x => x.name == P + "RightFoot");
    fg.Configure(L.position.y - root.transform.position.y, R.position.y - root.transform.position.y); fg.MeasuredAt(go.transform.lossyScale.y);
    Object.DestroyImmediate(baked);
    log.AppendLine($"{creature}: old parts [{extra}] scale={scale} ctl={ctl.name} soles={L.position.y - root.transform.position.y:0.000}/{R.position.y - root.transform.position.y:0.000} eyes={eyes.Length} layer={layer}/{rlayer}");
    if (eyes.Length > 0)
    {
        Transform head = go.GetComponentsInChildren<Transform>().First(x => x.name == P + "Head");
        foreach (float sx in new[] { -1f, 1f })
        {
            var e = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.DestroyImmediate(e.GetComponent<Collider>()); e.name = "Eye"; e.layer = rlayer; var r = e.GetComponent<MeshRenderer>(); r.sharedMaterial = eyes[0]; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.renderingLayerMask = rl;
            e.transform.position = root.transform.position + new Vector3(0.337f * sx, 3.243f, 1.14f); e.transform.localScale = Vector3.one * 0.075f; e.transform.SetParent(head, true);
        }
    }
    PrefabUtility.SaveAsPrefabAsset(root, pp); PrefabUtility.UnloadPrefabContents(root);
}
Swap("OldMossTroll", "OldMossTroll", 5.3f);
Swap("Trollkjerring", "TrollkjerringV2", 1.9f);
return log.ToString();
