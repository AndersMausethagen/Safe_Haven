using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The bridge between LocalSpawn's 👕 Gear tab and the modular characters (ModularCharacter, GearLookDefinition):
/// <list type="bullet">
/// <item><b>Export Gear Mannequins</b>: the male and female bodies the game dresses, as JSON in the body's own space
/// (Unity: Y up, facing +Z, metres): every body part's vertices and triangles with the BodyCover it is, every bone's
/// rest matrix and the skin weights. LocalSpawn fits garments to these, so they are made where they will be worn.</item>
/// <item><b>Import Generated Gear</b>: a LocalSpawn gear package (gear.json + textures) as a skinned mesh per body, a
/// material from the pack's own gear material, a prefab shaped like the pack's gear prefabs (the body's skeleton with
/// the garment skinned to it) and a GearLookDefinition with the covers; GarmentCloth on pieces that swing. The skin is
/// built here, from the body's real bones (bind poses from their rest transforms), so no exporter's axis or bone-roll
/// convention can turn a garment on the body.</item>
/// </list>
/// </summary>
public static class GeneratedGear
{
    public const string MannequinFolder = "Tools/LocalSpawn/Mannequins";
    public const string ArtRoot = "Assets/_Project/Art/Characters/Generated";
    public const string LookRoot = "Assets/_Project/Data/Characters/GearLooks/Generated";
    private const string CatalogPath = "Assets/_Project/Resources/CharacterCatalog.asset";
    // The pack's own gear material: its shader and settings, with the garment's textures in it.
    private const string TemplateMaterial = "Assets/StylizedCharacter/Materials/Item/Equipment/Belt/M_Belt_Peasant_Br.mat";

    [Serializable]
    private sealed class MannequinPart
    {
        public string name;
        public string cover;
        public int firstVertex;
        public int vertexCount;
    }

    [Serializable]
    private sealed class MannequinBone
    {
        public string name;
        public int parent;
        public float[] matrix; // rest localToWorld in the body root's space, column-major (Unity's Matrix4x4 order)
    }

    [Serializable]
    private sealed class MannequinFile
    {
        public string gender;
        public float[] up = { 0, 1, 0 };
        public float[] front = { 0, 0, 1 };
        public MannequinPart[] parts;
        public MannequinBone[] bones;
        public float[] vertices;
        public float[] normals;
        public int[] triangles;
        public int[] boneIndex; // 4 per vertex, into bones
        public float[] boneWeight; // 4 per vertex
        public float[] uvs; // 2 per vertex: a skin patch needs the body's UVs
    }

    /// <summary>Skin the garment leaves showing on a body part it half covers: worn with the body's placeholder
    /// material, which ModularCharacter turns into the character's own skin (the pack's garments carry theirs).</summary>
    [Serializable]
    public sealed class SkinPatch
    {
        public string[] bones;
        public float[] vertices;
        public float[] normals;
        public float[] uvs;
        public int[] triangles;
        public int[] boneIndex;
        public float[] boneWeight;
    }

    [Serializable]
    public sealed class GearMesh
    {
        public string gender;
        public string[] bones;
        public float[] vertices;
        public float[] normals;
        public float[] uvs;
        public int[] triangles;
        public int[] boneIndex;
        public float[] boneWeight;
        public string[] covers;
        public string albedo;
        public string normal;
        public string metallicSmoothness;
        public string part; // which garment of a look this mesh is ("chest", "legs": a body armour's trousers)
        public string wornAlbedo; // the same albedo worn (grime, scratches, rust): GearSurface
        public string emissionMask; // engraved inscriptions, lit in the work's colour: GearSurface
        public bool twoSided;
        public bool cloth;
        public float pinnedAbove = 0.7f;
        public float maxSwing = 0.25f;
        public float stiffness = 0.9f;
        public float bendStiffness = 0.4f;
        public float damping = 0.2f;
        public SkinPatch skin;
    }

    /// <summary>The same garment in another colour: its own albedo, material, prefabs and Gear Look.</summary>
    [Serializable]
    public sealed class GearVariant
    {
        public string name;
        public string albedo;
        public string wornAlbedo;
    }

    [Serializable]
    public sealed class GearFile
    {
        public string name;
        public string item;
        public GearMesh[] meshes;
        public GearVariant[] variants;
    }

    // ------------------------------------------------------------------ mannequins

    [MenuItem("Safe Haven/Characters/Export Gear Mannequins (LocalSpawn)")]
    public static string ExportMannequins()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(CatalogPath);
        if (catalog == null)
        {
            throw new InvalidOperationException($"No character catalog at {CatalogPath}.");
        }

        string folder = Path.Combine(Directory.GetCurrentDirectory(), MannequinFolder);
        Directory.CreateDirectory(folder);
        var report = new List<string>();
        foreach (CharacterBodyDefinition body in new[] { catalog.Male, catalog.Female })
        {
            if (body == null || body.Model == null)
            {
                continue;
            }

            string path = Path.Combine(folder, $"{body.Gender}.json");
            File.WriteAllText(path, JsonUtility.ToJson(Mannequin(body)));
            report.Add($"{body.Gender}: {path}");
        }

        return string.Join("\n", report);
    }

    private static MannequinFile Mannequin(CharacterBodyDefinition body)
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            GameObject model = UnityEngine.Object.Instantiate(body.Model);
            SceneManager.MoveGameObjectToScene(model, preview);
            model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Transform root = model.transform;
            List<Transform> bones = Skeleton(model);
            var index = new Dictionary<Transform, int>();
            for (int i = 0; i < bones.Count; i++)
            {
                index[bones[i]] = i;
            }

            var file = new MannequinFile { gender = body.Gender.ToString() };
            file.bones = bones.Select(b => new MannequinBone
            {
                name = b.name,
                parent = b.parent != null && index.TryGetValue(b.parent, out int p) ? p : -1,
                matrix = Flat(root.worldToLocalMatrix * b.localToWorldMatrix),
            }).ToArray();
            var verts = new List<float>();
            var normals = new List<float>();
            var uvs = new List<float>();
            var tris = new List<int>();
            var boneIndex = new List<int>();
            var boneWeight = new List<float>();
            var parts = new List<MannequinPart>();
            foreach (SkinnedMeshRenderer skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string cover = CoverName(skin.name);
                if (cover == null)
                {
                    continue; // eyes, brows: nothing a garment covers
                }

                var baked = new Mesh();
                skin.BakeMesh(baked, true);
                // With useScale the renderer's lossy scale is in the baked vertices already: only its position and
                // turn take them to the root (localToWorldMatrix would apply the scale twice on a scaled import).
                Matrix4x4 toRoot = root.worldToLocalMatrix
                                   * Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                int first = verts.Count / 3;
                foreach (Vector3 v in baked.vertices)
                {
                    Vector3 p = toRoot.MultiplyPoint3x4(v);
                    verts.Add(p.x);
                    verts.Add(p.y);
                    verts.Add(p.z);
                }

                foreach (Vector3 n in baked.normals)
                {
                    Vector3 d = toRoot.MultiplyVector(n).normalized;
                    normals.Add(d.x);
                    normals.Add(d.y);
                    normals.Add(d.z);
                }

                Vector2[] bakedUvs = baked.uv;
                for (int u = 0; u < baked.vertexCount; u++)
                {
                    Vector2 uv = u < bakedUvs.Length ? bakedUvs[u] : Vector2.zero;
                    uvs.Add(uv.x);
                    uvs.Add(uv.y);
                }

                tris.AddRange(baked.triangles.Select(t => t + first));
                BoneWeight[] weights = skin.sharedMesh.boneWeights;
                Transform[] skinBones = skin.bones;
                foreach (BoneWeight w in weights)
                {
                    foreach ((int b, float value) in new[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1),
                                 (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) })
                    {
                        Transform bone = b >= 0 && b < skinBones.Length ? skinBones[b] : null;
                        boneIndex.Add(bone != null && index.TryGetValue(bone, out int i) ? i : 0);
                        boneWeight.Add(bone != null ? value : 0f);
                    }
                }

                parts.Add(new MannequinPart { name = skin.name, cover = cover, firstVertex = first, vertexCount = baked.vertexCount });
                UnityEngine.Object.DestroyImmediate(baked);
            }

            file.parts = parts.ToArray();
            file.vertices = verts.ToArray();
            file.normals = normals.ToArray();
            file.uvs = uvs.ToArray();
            file.triangles = tris.ToArray();
            file.boneIndex = boneIndex.ToArray();
            file.boneWeight = boneWeight.ToArray();
            return file;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    [Serializable]
    private sealed class ClipFrame
    {
        public string clip;
        public float time;
        public float[] matrices; // 16 per bone, in the mannequin's bone order, column-major
    }

    [Serializable]
    private sealed class ClipFile
    {
        public string gender;
        public string[] bones;
        public ClipFrame[] frames;
    }

    /// <summary>The game's own clips sampled on each body (the frames LocalSpawn tests garments in): every clip of the
    /// body pack's animation file, framesPerClip evenly through it, each bone's localToWorld in the body root's
    /// space, the bones in the mannequin's order. Written beside the mannequins as {Gender}_clips.json.</summary>
    [MenuItem("Safe Haven/Characters/Export Gear Test Clips (LocalSpawn)")]
    public static string ExportClips() => ExportClips(6);

    public static string ExportClips(int framesPerClip)
    {
        var catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(CatalogPath);
        string folder = Path.Combine(Directory.GetCurrentDirectory(), MannequinFolder);
        Directory.CreateDirectory(folder);
        var report = new List<string>();
        foreach ((CharacterBodyDefinition body, string clipsPath) in new[]
                 {
                     (catalog.Male, CharacterLibraryBuilder.MaleClipsPath),
                     (catalog.Female, CharacterLibraryBuilder.FemaleClipsPath),
                 })
        {
            if (body == null || body.Model == null)
            {
                continue;
            }

            AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(clipsPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToArray();
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                GameObject model = UnityEngine.Object.Instantiate(body.Model);
                SceneManager.MoveGameObjectToScene(model, preview);
                model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                // Humanoid clips move a body only through an Animator with its avatar: without one every frame would
                // come out as the rest pose, and every garment would test clean.
                Animator animator = model.GetComponent<Animator>();
                if (animator == null)
                {
                    animator = model.AddComponent<Animator>();
                }

                if (animator.avatar == null)
                {
                    animator.avatar = body.Avatar;
                }

                List<Transform> bones = Skeleton(model);
                float[] rest = new float[bones.Count * 16];
                for (int b = 0; b < bones.Count; b++)
                {
                    Array.Copy(Flat(model.transform.worldToLocalMatrix * bones[b].localToWorldMatrix), 0, rest, b * 16, 16);
                }

                int moving = 0;
                var frames = new List<ClipFrame>();
                foreach (AnimationClip clip in clips)
                {
                    for (int f = 0; f < framesPerClip; f++)
                    {
                        float time = clip.length * (f + 0.5f) / framesPerClip;
                        clip.SampleAnimation(model, time);
                        model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); // root motion out
                        var values = new float[bones.Count * 16];
                        for (int b = 0; b < bones.Count; b++)
                        {
                            Array.Copy(Flat(model.transform.worldToLocalMatrix * bones[b].localToWorldMatrix), 0, values, b * 16, 16);
                        }

                        if (values.Where((value, i) => Mathf.Abs(value - rest[i]) > 1e-3f).Any())
                        {
                            moving++;
                        }

                        frames.Add(new ClipFrame { clip = clip.name, time = time, matrices = values });
                    }
                }

                var file = new ClipFile { gender = body.Gender.ToString(), bones = bones.Select(b => b.name).ToArray(), frames = frames.ToArray() };
                string path = Path.Combine(folder, $"{body.Gender}_clips.json");
                File.WriteAllText(path, JsonUtility.ToJson(file));
                report.Add($"{body.Gender}: {clips.Length} clips, {frames.Count} frames ({moving} moved the body) -> {path}"
                           + (moving == 0 && frames.Count > 0 ? "  WARNING: no frame moved the body (avatar?)" : ""));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        return string.Join("\n", report);
    }

    // The body part a mesh is, as the BodyCover a garment would hide it with (ModularCharacter.PartOf's names).
    private static string CoverName(string meshName)
    {
        string name = meshName.ToLowerInvariant();
        if (name.StartsWith("torso")) return nameof(BodyCover.Torso);
        if (name.StartsWith("bracers")) return nameof(BodyCover.Bracers);
        if (name.StartsWith("hands")) return nameof(BodyCover.Hands);
        if (name.StartsWith("pants")) return nameof(BodyCover.Legs);
        if (name.StartsWith("boots")) return nameof(BodyCover.Boots);
        if (name.StartsWith("feet")) return nameof(BodyCover.Feet);
        if (name.StartsWith("head") || name.StartsWith("ears")) return "Head";
        return null;
    }

    private static List<Transform> Skeleton(GameObject model)
    {
        var all = new HashSet<Transform>();
        foreach (SkinnedMeshRenderer skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            foreach (Transform bone in skin.bones)
            {
                for (Transform t = bone; t != null && t != model.transform; t = t.parent)
                {
                    all.Add(t);
                }
            }
        }

        // Every transform under the armature (sockets like Helmet and the Cape chain carry no body weight but take gear).
        Transform armature = all.Select(t => Top(t, model.transform)).FirstOrDefault();
        if (armature != null)
        {
            foreach (Transform t in armature.GetComponentsInChildren<Transform>(true))
            {
                all.Add(t);
            }
        }

        return all.OrderBy(t => Depth(t)).ThenBy(t => t.name, StringComparer.Ordinal).ToList();
    }

    private static Transform Top(Transform t, Transform root)
    {
        while (t.parent != null && t.parent != root)
        {
            t = t.parent;
        }

        return t;
    }

    private static int Depth(Transform t)
    {
        int d = 0;
        for (; t.parent != null; t = t.parent)
        {
            d++;
        }

        return d;
    }

    private static float[] Flat(Matrix4x4 m)
    {
        var values = new float[16];
        for (int i = 0; i < 16; i++)
        {
            values[i] = m[i];
        }

        return values;
    }

    // ------------------------------------------------------------------ import

    /// <summary>Imports a LocalSpawn gear package folder (with gear.json). Returns a summary.</summary>
    public static string Import(string packageFolder)
    {
        string json = Path.Combine(packageFolder, "gear.json");
        if (!File.Exists(json))
        {
            throw new FileNotFoundException("No gear.json in the package.", json);
        }

        GearFile gear = JsonUtility.FromJson<GearFile>(File.ReadAllText(json));
        if (gear.meshes == null || gear.meshes.Length == 0)
        {
            throw new InvalidOperationException("The package has no meshes.");
        }

        var catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(CatalogPath);
        string safe = string.Concat(gear.name.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_'));
        string art = $"{ArtRoot}/{safe}";
        Directory.CreateDirectory(art);
        Directory.CreateDirectory(LookRoot);
        var report = new List<string>();
        // The garment as packaged, then each colour variant: its own albedo, material, prefabs and Gear Look.
        var looks = new List<(string suffix, string albedo, string wornAlbedo)> { ("", null, null) };
        foreach (GearVariant variant in gear.variants ?? Array.Empty<GearVariant>())
        {
            if (!string.IsNullOrEmpty(variant.name) && !string.IsNullOrEmpty(variant.albedo))
            {
                looks.Add(("_" + string.Concat(variant.name.Where(char.IsLetterOrDigit)), variant.albedo, variant.wornAlbedo));
            }
        }

        string lookPath = null;
        GearLookDefinition look = null;
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            foreach ((string suffix, string albedo, string wornFile) in looks)
            {
                // The look first, so each worn mesh can name it (GearSurface tells an outfit's pieces apart by look).
                string path = $"{LookRoot}/{safe}{suffix}.asset";
                var made = AssetDatabase.LoadAssetAtPath<GearLookDefinition>(path);
                if (made == null)
                {
                    made = ScriptableObject.CreateInstance<GearLookDefinition>();
                    AssetDatabase.CreateAsset(made, path);
                }

                var male = new List<WornPiece>();
                var female = new List<WornPiece>();
                // A look may carry several garments (a body armour's tunic and trousers): each its own material and prefab,
                // named by its part; a colour version dyes the first garment only.
                string mainPart = gear.meshes[0].part ?? "";
                bool parts = gear.meshes.Any(m => (m.part ?? "") != mainPart);
                foreach (GearMesh source in gear.meshes)
                {
                    GearMesh piece = source;
                    if (albedo != null && (source.part ?? "") == mainPart)
                    {
                        piece = JsonUtility.FromJson<GearMesh>(JsonUtility.ToJson(source)); // a copy with its own albedo
                        piece.albedo = albedo;
                        piece.wornAlbedo = wornFile;
                    }

                    CharacterGender gender = piece.gender == "Female" ? CharacterGender.Female : CharacterGender.Male;
                    CharacterBodyDefinition body = catalog.Body(gender);
                    string tag = (parts && !string.IsNullOrEmpty(piece.part) ? piece.part + "_" : "") +
                                 (gender == CharacterGender.Female ? "F" : "M");
                    Material material = MaterialFor(piece, packageFolder, art, $"{safe}{suffix}_{tag}");
                    Texture2D wornAlbedo = WornAlbedoFor(piece, packageFolder, art, $"{safe}{suffix}_{tag}");
                    GameObject prefab = BuildPrefab(piece, body, material, preview, $"{art}/{safe}{suffix}_{tag}", out string note,
                        wornAlbedo, made);
                    var wornPiece = new WornPiece { prefab = prefab, covers = Covers(piece.covers) };
                    (gender == CharacterGender.Female ? female : male).Add(wornPiece);
                    report.Add($"{safe}{suffix} {tag}: {note}, covers {wornPiece.covers}" + (wornAlbedo != null ? ", worn look" : ""));
                }

                made.EditorSet(male, female);
                EditorUtility.SetDirty(made);
                if (suffix == "")
                {
                    lookPath = path;
                    look = made;
                }
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }

        if (!string.IsNullOrEmpty(gear.item))
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(gear.item);
            if (item == null)
            {
                report.Add($"no item at {gear.item} (look made, not assigned)");
            }
            else
            {
                var serialized = new SerializedObject(item);
                serialized.FindProperty("wornLook").objectReferenceValue = look;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                report.Add($"assigned to {item.name}");
            }
        }

        AssetDatabase.SaveAssets();
        return $"{gear.name}: {lookPath}\n" + string.Join("\n", report);
    }

    // ------------------------------------------------------------------ held weapons and tools (⚔ Armory)

    [Serializable]
    public sealed class HeldModel
    {
        public string tier;
        public string item;
        public float[] vertices;
        public float[] normals;
        public float[] uvs;
        public int[] triangles;
        public string albedo;
        public string normal;
        public string metallicSmoothness;
        public string wornAlbedo; // the same albedo worn (grime, scratches, rust): GearSurface
        public string emissionMask; // engraved inscriptions, lit in the work's colour: GearSurface
        public string icon;
        public float[] heldPosition; // set for a shield: the pose the game's shields are held in; none, zero
        public float[] heldRotation;
    }

    [Serializable]
    public sealed class HeldFile
    {
        public string name;
        public HeldModel[] models;
    }

    public const string HeldRoot = "Assets/_Project/Art/Items/Gear/Generated";

    /// <summary>Imports a LocalSpawn armory package (held.json): per tier a mesh made the game's way (handle up, grip at
    /// the origin, so no held offset), its material from the pack's gear material, "&lt;name&gt; &lt;tier&gt; Model.prefab", an
    /// icon sprite, and, when the model names an item, that item's held model (its held offset zeroed) and icon.</summary>
    public static string ImportHeld(string packageFolder)
    {
        string json = Path.Combine(packageFolder, "held.json");
        if (!File.Exists(json))
        {
            throw new FileNotFoundException("No held.json in the package.", json);
        }

        HeldFile held = JsonUtility.FromJson<HeldFile>(File.ReadAllText(json));
        string safe = string.Concat(held.name.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_'));
        string art = $"{HeldRoot}/{safe}";
        Directory.CreateDirectory(art);
        var report = new List<string>();
        foreach (HeldModel model in held.models)
        {
            string tag = $"{safe}_{model.tier}";
            var piece = new GearMesh { albedo = model.albedo, normal = model.normal, metallicSmoothness = model.metallicSmoothness };
            piece.wornAlbedo = model.wornAlbedo;
            piece.emissionMask = model.emissionMask;
            Material material = MaterialFor(piece, packageFolder, art, tag);
            Texture2D wornAlbedo = WornAlbedoFor(piece, packageFolder, art, tag);
            int count = model.vertices.Length / 3;
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var uvs = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                vertices[i] = new Vector3(model.vertices[3 * i], model.vertices[3 * i + 1], model.vertices[3 * i + 2]);
                if (model.normals != null && model.normals.Length == 3 * count)
                {
                    normals[i] = new Vector3(model.normals[3 * i], model.normals[3 * i + 1], model.normals[3 * i + 2]);
                }

                if (model.uvs != null && model.uvs.Length == 2 * count)
                {
                    uvs[i] = new Vector2(model.uvs[2 * i], model.uvs[2 * i + 1]);
                }
            }

            var mesh = new Mesh { name = tag, indexFormat = count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = model.triangles;
            if (model.normals != null && model.normals.Length == 3 * count) mesh.normals = normals; else mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            string meshPath = $"{art}/{tag}_Mesh.asset";
            mesh = SaveMesh(mesh, meshPath);

            var root = new GameObject($"{held.name} {model.tier} Model");
            try
            {
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                if (wornAlbedo != null || Inscribed(material))
                {
                    root.AddComponent<GearSurface>().EditorSet(null, BaseMapOf(material), wornAlbedo, Inscribed(material));
                }

                var collider = root.AddComponent<BoxCollider>(); // for dropping it in the world; a held one ignores it
                collider.center = mesh.bounds.center;
                collider.size = mesh.bounds.size;
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{art}/{held.name} {model.tier} Model.prefab");
                Sprite icon = IconSprite(packageFolder, model.icon, art, tag);
                string note = $"{model.tier}: {count} vertices, {model.triangles.Length / 3} triangles";
                if (!string.IsNullOrEmpty(model.item))
                {
                    var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(model.item);
                    if (item == null)
                    {
                        note += $", no item at {model.item}";
                    }
                    else
                    {
                        var serialized = new SerializedObject(item);
                        serialized.FindProperty("heldModel").objectReferenceValue = prefab;
                        serialized.FindProperty("heldPosition").vector3Value = Vector(model.heldPosition);
                        serialized.FindProperty("heldRotation").vector3Value = Vector(model.heldRotation);
                        serialized.FindProperty("heldScale").floatValue = 1f;
                        if (icon != null)
                        {
                            serialized.FindProperty("icon").objectReferenceValue = icon;
                        }

                        serialized.ApplyModifiedPropertiesWithoutUndo();
                        note += $", held by {item.name}";
                    }
                }

                report.Add(note);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        AssetDatabase.SaveAssets();
        return $"{held.name}: {art}\n" + string.Join("\n", report);
    }

    private static Sprite IconSprite(string packageFolder, string file, string art, string name)
    {
        if (string.IsNullOrEmpty(file) || !File.Exists(Path.Combine(packageFolder, file)))
        {
            return null;
        }

        string target = $"{art}/{name}_Icon.png";
        File.Copy(Path.Combine(packageFolder, file), target, true);
        AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
        if (AssetImporter.GetAtPath(target) is TextureImporter importer)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(target);
    }

    [MenuItem("Safe Haven/Characters/Import Generated Gear…")]
    private static void ImportMenu()
    {
        string folder = EditorUtility.OpenFolderPanel("A LocalSpawn gear package (with gear.json)", "Tools/LocalSpawn/Gear", "");
        if (!string.IsNullOrEmpty(folder))
        {
            Debug.Log(Import(folder));
        }
    }

    private static BodyCover Covers(string[] names)
    {
        BodyCover covers = BodyCover.None;
        foreach (string name in names ?? Array.Empty<string>())
        {
            if (Enum.TryParse(name, out BodyCover cover))
            {
                covers |= cover;
            }
        }

        return covers;
    }

    private static Texture2D CopyTexture(string packageFolder, string file, string art, string name, bool normal, bool linear)
    {
        if (string.IsNullOrEmpty(file))
        {
            return null;
        }

        string source = Path.Combine(packageFolder, file);
        if (!File.Exists(source))
        {
            return null;
        }

        string target = $"{art}/{name}{Path.GetExtension(file)}";
        File.Copy(source, target, true);
        AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
        if (AssetImporter.GetAtPath(target) is TextureImporter importer)
        {
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !linear;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(target);
    }

    // The package's worn albedo (GearSurface shows it through a property block once the item is worn down), imported
    // beside the material's own. Null when the package has none.
    private static Texture2D WornAlbedoFor(GearMesh piece, string packageFolder, string art, string name) =>
        CopyTexture(packageFolder, piece.wornAlbedo, art, name + "_Worn_Albedo", false, false);

    private static Texture BaseMapOf(Material material) =>
        material == null ? null : material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") : material.mainTexture;

    private static Material MaterialFor(GearMesh piece, string packageFolder, string art, string name)
    {
        string path = $"{art}/{name}.mat";
        var template = AssetDatabase.LoadAssetAtPath<Material>(TemplateMaterial);
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        else if (template != null)
        {
            material.shader = template.shader;
            material.CopyPropertiesFromMaterial(template);
        }

        material.name = name;
        Texture2D albedo = CopyTexture(packageFolder, piece.albedo, art, name + "_Albedo", false, false);
        Texture2D normal = CopyTexture(packageFolder, piece.normal, art, name + "_Normal", true, true);
        Texture2D mask = CopyTexture(packageFolder, piece.metallicSmoothness, art, name + "_MetallicSmoothness", false, true);
        foreach (string slot in new[] { "_BaseMap", "_MainTex" })
        {
            if (material.HasProperty(slot))
            {
                material.SetTexture(slot, albedo);
            }
        }

        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", Color.white);
        }

        if (material.HasProperty("_BumpMap"))
        {
            material.SetTexture("_BumpMap", normal);
            if (normal != null) material.EnableKeyword("_NORMALMAP"); else material.DisableKeyword("_NORMALMAP");
        }

        if (material.HasProperty("_MetallicGlossMap"))
        {
            material.SetTexture("_MetallicGlossMap", mask);
            if (mask != null) material.EnableKeyword("_METALLICSPECGLOSSMAP"); else material.DisableKeyword("_METALLICSPECGLOSSMAP");
            if (mask == null && material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", 0.25f); // the template's 1 is for its map: alone it shines like wet plastic
                material.SetFloat("_Metallic", 0f);
            }
        }

        if (piece.twoSided && material.HasProperty("_Cull"))
        {
            material.SetFloat("_Cull", 0f); // capes and skirts show their inside
        }

        // Engraved inscriptions: an emission map kept dark (black colour) until GearSurface lights it for worked gear.
        Texture2D inscriptions = CopyTexture(packageFolder, piece.emissionMask, art, name + "_Inscriptions", false, false);
        if (material.HasProperty("_EmissionMap"))
        {
            material.SetTexture("_EmissionMap", inscriptions);
            material.SetColor("_EmissionColor", Color.black);
            if (inscriptions != null) material.EnableKeyword("_EMISSION"); else material.DisableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        material.enableInstancing = true;
        EditorUtility.SetDirty(material);
        return material;
    }

    // The mesh saved at path: copied into the asset already there when it has the same vertices and triangles (its
    // GUID and every reference kept), else made anew. Copied over a mesh of another size, a skinned garment came out
    // invisible in the game (the asset kept the old mesh's skinning buffers).
    private static Mesh SaveMesh(Mesh mesh, string path)
    {
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null && old.vertexCount == mesh.vertexCount && old.subMeshCount == mesh.subMeshCount &&
            old.GetIndexCount(0) == mesh.GetIndexCount(0))
        {
            EditorUtility.CopySerialized(mesh, old);
            UnityEngine.Object.DestroyImmediate(mesh);
            return old;
        }

        if (old != null)
        {
            AssetDatabase.DeleteAsset(path);
        }

        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static Vector3 Vector(float[] xyz) => xyz != null && xyz.Length == 3 ? new Vector3(xyz[0], xyz[1], xyz[2]) : Vector3.zero;

    // The material lights engraved inscriptions (an emission map from the package).
    private static bool Inscribed(Material material) =>
        material != null && material.IsKeywordEnabled("_EMISSION") && material.HasProperty("_EmissionMap") &&
        material.GetTexture("_EmissionMap") != null;

    private static GameObject BuildPrefab(GearMesh piece, CharacterBodyDefinition body, Material material, Scene preview, string pathNoExt,
        out string note, Texture2D wornAlbedo = null, GearLookDefinition look = null)
    {
        // The body's own skeleton (the pack's gear prefabs carry the same): its rest transforms make the bind poses.
        // Unpacked, so the garment's prefab is its own and not a variant of the body FBX with its meshes removed.
        var root = (GameObject)PrefabUtility.InstantiatePrefab(body.Model);
        PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        root.name = Path.GetFileName(pathNoExt);
        SceneManager.MoveGameObjectToScene(root, preview);
        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (SkinnedMeshRenderer bodyMesh in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            UnityEngine.Object.DestroyImmediate(bodyMesh.gameObject);
        }

        foreach (Animator animator in root.GetComponentsInChildren<Animator>(true))
        {
            UnityEngine.Object.DestroyImmediate(animator);
        }

        var byName = new Dictionary<string, Transform>(StringComparer.Ordinal);
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            byName.TryAdd(t.name, t);
        }

        var missing = piece.bones.Where(b => !byName.ContainsKey(b)).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidOperationException($"The body has no bone {string.Join(", ", missing)}.");
        }

        Transform[] bones = piece.bones.Select(b => byName[b]).ToArray();
        var holder = new GameObject(Path.GetFileName(pathNoExt) + "_Mesh");
        holder.transform.SetParent(root.transform, false);
        Mesh mesh = BuildMesh(piece, bones, holder.transform, Path.GetFileName(pathNoExt));
        string meshPath = pathNoExt + "_Mesh.asset";
        mesh = SaveMesh(mesh, meshPath);

        var skin = holder.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh = mesh;
        skin.bones = bones;
        skin.rootBone = byName.TryGetValue("Pelvis", out Transform pelvis) ? pelvis : bones[0];
        skin.sharedMaterial = material;
        skin.updateWhenOffscreen = false;
        if (wornAlbedo != null || Inscribed(material))
        {
            holder.AddComponent<GearSurface>().EditorSet(look, BaseMapOf(material), wornAlbedo, Inscribed(material));
        }

        // localBounds are in the root bone's space, the mesh's in the holder's: the box moved over, or a garment is
        // culled by a box a metre off (boots under a low camera).
        Matrix4x4 toBone = skin.rootBone.worldToLocalMatrix * holder.transform.localToWorldMatrix;
        Bounds meshBox = mesh.bounds;
        var local = new Bounds(toBone.MultiplyPoint3x4(meshBox.center), Vector3.zero);
        for (int corner = 0; corner < 8; corner++)
        {
            var offset = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
            local.Encapsulate(toBone.MultiplyPoint3x4(meshBox.center + Vector3.Scale(meshBox.extents, offset)));
        }

        skin.localBounds = local;
        if (piece.cloth)
        {
            var cloth = holder.AddComponent<GarmentCloth>();
            var serialized = new SerializedObject(cloth);
            serialized.FindProperty("pinnedAbove").floatValue = piece.pinnedAbove;
            serialized.FindProperty("maxSwing").floatValue = piece.maxSwing;
            serialized.FindProperty("stiffness").floatValue = piece.stiffness;
            serialized.FindProperty("bendStiffness").floatValue = piece.bendStiffness;
            serialized.FindProperty("damping").floatValue = piece.damping;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        string patchNote = "";
        if (piece.skin != null && piece.skin.vertices != null && piece.skin.vertices.Length > 0)
        {
            var patch = new GearMesh
            {
                bones = piece.skin.bones, vertices = piece.skin.vertices, normals = piece.skin.normals,
                uvs = piece.skin.uvs, triangles = piece.skin.triangles, boneIndex = piece.skin.boneIndex,
                boneWeight = piece.skin.boneWeight,
            };
            Transform[] patchBones = patch.bones.Select(n => byName.TryGetValue(n, out Transform t) ? t : null).ToArray();
            if (patchBones.Any(t => t == null))
            {
                throw new InvalidOperationException("The body lacks a bone the skin patch uses.");
            }

            // Named "..._Body" like the pack's own skin patches.
            var patchHolder = new GameObject(Path.GetFileName(pathNoExt) + "_Body");
            patchHolder.transform.SetParent(root.transform, false);
            Mesh patchMesh = BuildMesh(patch, patchBones, patchHolder.transform, Path.GetFileName(pathNoExt) + "_Body");
            string patchPath = pathNoExt + "_Body.asset";
            patchMesh = SaveMesh(patchMesh, patchPath);

            var patchSkin = patchHolder.AddComponent<SkinnedMeshRenderer>();
            patchSkin.sharedMesh = patchMesh;
            patchSkin.bones = patchBones;
            patchSkin.rootBone = skin.rootBone;
            patchSkin.sharedMaterial = body.BodyPlaceholder;
            patchSkin.localBounds = skin.localBounds;
            patchNote = $", skin patch {patchMesh.vertexCount} vertices";
        }

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, pathNoExt + ".prefab");
        note = $"{mesh.vertexCount} vertices, {mesh.triangles.Length / 3} triangles, {bones.Length} bones"
               + (piece.cloth ? ", cloth" : "") + patchNote;
        UnityEngine.Object.DestroyImmediate(root);
        return saved;
    }

    /// <summary>The garment as a skinned mesh: its vertices are in the body root's space (Unity's, as the mannequin was
    /// exported); each bind pose is the bone's rest worldToLocal times the mesh holder's localToWorld.</summary>
    public static Mesh BuildMesh(GearMesh piece, Transform[] bones, Transform holder, string name)
    {
        int count = piece.vertices.Length / 3;
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var uvs = new Vector2[count];
        Matrix4x4 rootToHolder = holder.worldToLocalMatrix * holder.root.localToWorldMatrix;
        for (int i = 0; i < count; i++)
        {
            vertices[i] = rootToHolder.MultiplyPoint3x4(new Vector3(piece.vertices[3 * i], piece.vertices[3 * i + 1], piece.vertices[3 * i + 2]));
            if (piece.normals != null && piece.normals.Length == count * 3)
            {
                normals[i] = rootToHolder.MultiplyVector(new Vector3(piece.normals[3 * i], piece.normals[3 * i + 1], piece.normals[3 * i + 2]));
            }

            if (piece.uvs != null && piece.uvs.Length == count * 2)
            {
                uvs[i] = new Vector2(piece.uvs[2 * i], piece.uvs[2 * i + 1]);
            }
        }

        var mesh = new Mesh { name = name, indexFormat = count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = piece.triangles;
        if (piece.normals != null && piece.normals.Length == count * 3)
        {
            mesh.normals = normals;
        }
        else
        {
            mesh.RecalculateNormals();
        }

        mesh.RecalculateTangents();
        var weights = new BoneWeight[count];
        for (int i = 0; i < count; i++)
        {
            var w = new BoneWeight();
            float total = 0f;
            for (int k = 0; k < 4; k++)
            {
                total += piece.boneWeight[4 * i + k];
            }

            float scale = total > 0f ? 1f / total : 0f;
            w.boneIndex0 = piece.boneIndex[4 * i]; w.weight0 = piece.boneWeight[4 * i] * scale;
            w.boneIndex1 = piece.boneIndex[4 * i + 1]; w.weight1 = piece.boneWeight[4 * i + 1] * scale;
            w.boneIndex2 = piece.boneIndex[4 * i + 2]; w.weight2 = piece.boneWeight[4 * i + 2] * scale;
            w.boneIndex3 = piece.boneIndex[4 * i + 3]; w.weight3 = piece.boneWeight[4 * i + 3] * scale;
            weights[i] = w;
        }

        mesh.boneWeights = weights;
        mesh.bindposes = bones.Select(b => b.worldToLocalMatrix * holder.localToWorldMatrix).ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }
}
