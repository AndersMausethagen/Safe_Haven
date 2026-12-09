using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The surfaces a generated prop can wear without a copy of its model: beside the prop's own material
/// (Art/World/Props/&lt;Asset&gt;/&lt;Asset&gt;.mat, which its prefabs use) each "&lt;Asset&gt; (&lt;Surface&gt;).mat" in the same
/// folder is another surface of it, such as Crag Chunk (Original) beside the grey Cliff Rock stone. World Tools' Place tab
/// puts a prop down in the chosen surface and World: Select switches placed ones; either way the placed prefab instance only
/// overrides its renderers' material, so the mesh, LODs and collider stay the prefab's.
/// </summary>
public static class PropSurfaces
{
    public const string AsMade = "As made";
    public const string Mixed = "Mixed";

    // Folder -> (the prop's own material, its other surfaces by name). Rebuilt when the project changes.
    private static readonly Dictionary<string, (Material Own, Dictionary<string, Material> Others)> folders =
        new Dictionary<string, (Material, Dictionary<string, Material>)>();

    static PropSurfaces() => EditorApplication.projectChanged += () =>
    {
        folders.Clear();
        sets = null;
    };

    /// <summary>The prop folder a material lives in and the prop's name ("Crag Chunk"), when it is one of the props'.</summary>
    private static bool PropOf(Material material, out string folder, out string asset)
    {
        folder = asset = null;
        string path = material != null ? AssetDatabase.GetAssetPath(material) : null;
        if (string.IsNullOrEmpty(path) || !path.StartsWith(PropMapImport.PropsRoot, System.StringComparison.Ordinal))
        {
            return false;
        }

        folder = Path.GetDirectoryName(path).Replace('\\', '/');
        asset = Path.GetFileName(folder);
        return true;
    }

    private static (Material Own, Dictionary<string, Material> Others) Surfaces(string folder, string asset)
    {
        if (folders.TryGetValue(folder, out var known))
        {
            return known;
        }

        var others = new Dictionary<string, Material>();
        var own = AssetDatabase.LoadAssetAtPath<Material>($"{folder}/{asset}.mat");
        string prefix = asset + " (";
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = Path.GetFileNameWithoutExtension(path);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            // A surface wears the prop's own colour map: any other "(...)" material there (a wheel's, a part's) is not one.
            if (own != null && Path.GetDirectoryName(path).Replace('\\', '/') == folder && name.StartsWith(prefix, System.StringComparison.Ordinal)
                && name.EndsWith(")") && material != null && material.HasProperty("_BaseMap") && own.HasProperty("_BaseMap")
                && material.GetTexture("_BaseMap") == own.GetTexture("_BaseMap"))
            {
                others[name.Substring(prefix.Length, name.Length - prefix.Length - 1)] = material;
            }
        }

        var found = (own, others);
        folders[folder] = found;
        return found;
    }

    /// <summary>The prop folder whose surfaces this material belongs to (the own material or one of the others).</summary>
    private static bool Family(Material material, out (Material Own, Dictionary<string, Material> Others) surfaces)
    {
        surfaces = default;
        if (!PropOf(material, out string folder, out string asset))
        {
            return false;
        }

        surfaces = Surfaces(folder, asset);
        return surfaces.Own != null && (material == surfaces.Own || surfaces.Others.ContainsValue(material));
    }

    /// <summary>The surfaces these prefabs (one catalogue entry's looks) can wear: As made first, then the others by name.
    /// Just As made for anything without other surfaces.</summary>
    public static string[] Choices(IEnumerable<GameObject> prefabs)
    {
        var names = new SortedSet<string>(System.StringComparer.Ordinal);
        foreach (GameObject prefab in prefabs.Where(p => p != null))
        {
            foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (Family(material, out var surfaces))
                    {
                        names.UnionWith(surfaces.Others.Keys);
                    }
                }
            }
        }

        return new[] { AsMade }.Concat(names).ToArray();
    }

    /// <summary>The material for a slot now wearing this one in the named surface (itself when the prop has no such surface).</summary>
    public static Material Swap(Material material, string surface)
    {
        if (!Family(material, out var surfaces))
        {
            return material;
        }

        if (surface == AsMade)
        {
            return surfaces.Own;
        }

        return surfaces.Others.TryGetValue(surface, out Material other) ? other : material;
    }

    /// <summary>A surface for one placement: the chosen one, or for Mixed one of the choices at random.</summary>
    public static string Pick(string setting, IReadOnlyList<string> choices)
    {
        if (setting == Mixed)
        {
            return choices.Count > 0 ? choices[Random.Range(0, choices.Count)] : AsMade;
        }

        return choices.Contains(setting) ? setting : AsMade;
    }

    /// <summary>Puts a placed prop in the named surface (one Undo step with the caller's); returns how many renderers changed.
    /// As made takes the override away again, so the instance follows its prefab.</summary>
    public static int Apply(GameObject instance, string surface)
    {
        int changed = 0;
        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            Material[] swapped = materials.Select(m => Swap(m, surface)).ToArray();
            if (materials.SequenceEqual(swapped))
            {
                continue;
            }

            Undo.RecordObject(renderer, "Prop surface");
            renderer.sharedMaterials = swapped;
            changed++;
            if (surface == AsMade && PrefabUtility.IsPartOfPrefabInstance(renderer))
            {
                // Only the slots this changed go back to the prefab: an override on another slot is someone's own.
                var serialized = new SerializedObject(renderer);
                for (int i = 0; i < materials.Length; i++)
                {
                    SerializedProperty slot = materials[i] != swapped[i] ? serialized.FindProperty($"m_Materials.Array.data[{i}]") : null;
                    if (slot != null && slot.prefabOverride)
                    {
                        PrefabUtility.RevertPropertyOverride(slot, InteractionMode.UserAction);
                    }
                }
            }
        }

        return changed;
    }

    public const string OriginalSurface = "Original";
    public const string StoneSurface = "Grey Stone";

    // The grey stone the cliff kit wears (2026-12-06, commit 4c3f5f4c5): Crag Chunk's Layer 1, the world's Cliff Rock
    // terrain layer laid over everything. Its layer settings are copied to give any rock the same surface.
    internal const string StoneReference = PropMapImport.PropsRoot + "Crag Chunk/Crag Chunk.mat";
    private static readonly string[] LayerFloats =
    {
        "Amount", "Source", "Upward", "Patchiness", "PatchScale", "HeightBlend", "Sharpness", "Tiling", "NormalScale", "NormalOver",
        "Metallic", "Smoothness", "HeightChannel",
    };
    private static readonly string[] LayerTextures = { "Color", "Normal", "MetallicGloss", "Height" };

    /// <summary>Whether a material's Layer 1 is the grey stone (the reference's Layer 1 colour, grown everywhere).</summary>
    internal static bool WearsStone(Material material, Material reference) =>
        material.GetFloat("_L1Amount") > 0.5f && material.GetFloat("_L1Source") > 3.5f
        && material.GetTexture("_L1Color") == reference.GetTexture("_L1Color");

    private static void CopyLayer(Material from, string fromLayer, Material to, string toLayer)
    {
        foreach (string name in LayerFloats)
        {
            to.SetFloat(toLayer + name, from.GetFloat(fromLayer + name));
        }

        foreach (string name in LayerTextures)
        {
            to.SetTexture(toLayer + name, from.GetTexture(fromLayer + name));
        }

        to.SetColor(toLayer + "Tint", from.GetColor(fromLayer + "Tint"));
    }

    // The LocalSpawn props' manifest names each prop's set; plain rock and cliff pieces get the grey stone as their other surface.
    internal const string Manifest = "Tools/LocalSpawn/props_manifest.json";
    internal static readonly HashSet<string> StoneSets = new HashSet<string> { "rock", "cliff" };
    private static Dictionary<string, string> sets;

    [System.Serializable]
    private sealed class ManifestFile
    {
        public ManifestEntry[] assets;
    }

    [System.Serializable]
    private sealed class ManifestEntry
    {
        public string asset;
        public string set;
    }

    /// <summary>The prop's set in the props' manifest ("rock", "cliff", "peaks"...), or "" when it has none.</summary>
    internal static string SetOf(string asset)
    {
        if (sets == null)
        {
            sets = new Dictionary<string, string>();
            if (File.Exists(Manifest))
            {
                foreach (ManifestEntry entry in JsonUtility.FromJson<ManifestFile>(File.ReadAllText(Manifest)).assets ?? new ManifestEntry[0])
                {
                    if (!string.IsNullOrEmpty(entry.asset))
                    {
                        sets[entry.asset] = entry.set ?? "";
                    }
                }
            }
        }

        return sets.TryGetValue(asset, out string set) ? set : "";
    }

    /// <summary>Gives every generated rock its other surface beside its own: a rock in the grey stone gets "(Original)", its
    /// own texture with the stone layer off; a plain rock or cliff piece (the manifest's rock and cliff sets) gets "(Grey Stone)",
    /// the stone laid over it as the crags have it (its own Layer 1, moss, moved to Layer 2 when that is free). Made once; an existing one is left as it is, so hand
    /// tuning stays. Returns the materials made.</summary>
    [MenuItem("Tools/Safe Haven/Props/Make Original And Grey Stone Surfaces")]
    public static List<string> MakeRockSurfaces()
    {
        var made = new List<string>();
        var reference = AssetDatabase.LoadAssetAtPath<Material>(StoneReference);
        if (reference == null || !WearsStone(reference, reference))
        {
            Debug.LogWarning($"Prop surfaces: {StoneReference} no longer wears the grey stone; nothing made.");
            return made;
        }

        foreach (string directory in Directory.GetDirectories(PropMapImport.PropsRoot))
        {
            string folder = directory.Replace('\\', '/');
            string asset = Path.GetFileName(folder);
            var own = AssetDatabase.LoadAssetAtPath<Material>($"{folder}/{asset}.mat");
            if (own == null || !own.HasProperty("_L1Amount")
                || PrefabCatalog.CategoryOf($"{folder}/{asset}.prefab", asset) != PrefabCatalog.Categories[0]
                || own.GetTexture("_EmissionMap") != null)
            {
                continue; // not a generated rock, or a carved one whose runes glow (Rune Stone, Waystone)
            }

            bool stone = WearsStone(own, reference);
            if (!stone && !StoneSets.Contains(SetOf(asset)))
            {
                continue; // a carved stone, a troll, a flowering or icy rock: the grey stone would hide what it is
            }

            if (!stone && !Mathf.Approximately(own.GetFloat("_LayerTriplanar"), reference.GetFloat("_LayerTriplanar")))
            {
                // The stone needs the reference's projection, which both layers share: the rock's own moss would change.
                Debug.LogWarning($"Prop surfaces: {asset} projects its layers differently from the grey stone; no grey stone made for it.");
                continue;
            }

            string path = $"{folder}/{asset} ({(stone ? OriginalSurface : StoneSurface)}).mat";
            if (File.Exists(path))
            {
                continue;
            }

            var other = new Material(own) { name = Path.GetFileNameWithoutExtension(path) };
            if (stone)
            {
                other.SetFloat("_L1Amount", 0f);
            }
            else
            {
                if (own.GetFloat("_L2Amount") > 0f)
                {
                    Debug.LogWarning($"Prop surfaces: {asset} uses both layers; no grey stone made for it.");
                    Object.DestroyImmediate(other);
                    continue;
                }

                CopyLayer(own, "_L1", other, "_L2");
                CopyLayer(reference, "_L1", other, "_L1");
            }

            AssetDatabase.CreateAsset(other, path);
            made.Add(path);
        }

        folders.Clear();
        AssetDatabase.SaveAssets();
        Debug.Log($"Prop surfaces: made {made.Count}: {string.Join(", ", made.Select(Path.GetFileNameWithoutExtension))}");
        // New rocks' creases, and their new surfaces' (copies of an own material made before it was darkened).
        DarkenCreases();
        return made;
    }

    public const string RealisticSurface = "Realistic";

    // The browner realistic stone (2026-12-09, the user: "prøv en litt brunere variant også"): the same stone's colour moved
    // towards brown in Lab (realistic_stone.py brown), on the same normal and mask.
    public const string RealisticBrownSurface = "Realistic Brown";

    // The realistic stone (2026-12-08, the user: the generated rocks' texture "looks a bit too cartoonish ... only generate a more
    // realistic texture that we can use as an alternative"): a seamless photo-like stone made by LocalSpawn (Z-Image, blended tileable; its
    // normal, roughness and height from CHORD: Tools/LocalSpawn/Surfaces/realistic_stone.py), packed as the terrain layers are
    // (Color; Normal; Mask: R metallic, G occlusion, B height, A smoothness), laid on as the grey stone is.
    internal const string RealisticFolder = "Assets/_Project/Art/World/Surfaces/Realistic Stone/";

    /// <summary>Gives every generated rock and cliff piece a "(Realistic)" and a "(Realistic Brown)" surface: the grey stone's
    /// layer (its projection, tiling and blend) with the realistic stone's maps. <paramref name="remake"/> makes them again over
    /// those there (while the stone is tuned). Returns the materials made.</summary>
    [MenuItem("Tools/Safe Haven/Props/Make Realistic Stone Surfaces")]
    public static void MakeRealisticSurfacesMenu() => MakeRealisticSurfaces(true);

    public static List<string> MakeRealisticSurfaces(bool remake)
    {
        var made = MakeRealisticSurfaces(RealisticSurface, "Realistic Stone_Color.png", remake);
        made.AddRange(MakeRealisticSurfaces(RealisticBrownSurface, "Realistic Stone Brown_Color.png", remake));
        return made;
    }

    private static List<string> MakeRealisticSurfaces(string surface, string colorFile, bool remake)
    {
        var made = new List<string>();
        var reference = AssetDatabase.LoadAssetAtPath<Material>(StoneReference);
        var color = AssetDatabase.LoadAssetAtPath<Texture2D>(RealisticFolder + colorFile);
        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(RealisticFolder + "Realistic Stone_Normal.png");
        var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(RealisticFolder + "Realistic Stone_Mask.png");
        if (reference == null || !WearsStone(reference, reference) || color == null || normal == null || mask == null)
        {
            Debug.LogWarning($"Prop surfaces: the grey stone reference or the realistic stone's maps ({RealisticFolder}) are missing; nothing made.");
            return made;
        }

        foreach (string directory in Directory.GetDirectories(PropMapImport.PropsRoot))
        {
            string folder = directory.Replace('\\', '/');
            string asset = Path.GetFileName(folder);
            var own = AssetDatabase.LoadAssetAtPath<Material>($"{folder}/{asset}.mat");
            if (own == null || !own.HasProperty("_L1Amount")
                || PrefabCatalog.CategoryOf($"{folder}/{asset}.prefab", asset) != PrefabCatalog.Categories[0]
                || own.GetTexture("_EmissionMap") != null)
            {
                continue;
            }

            bool stone = WearsStone(own, reference);
            if (!stone && !StoneSets.Contains(SetOf(asset)))
            {
                continue;
            }

            string path = $"{folder}/{asset} ({surface}).mat";
            if ((File.Exists(path) && !remake) || (!stone && own.GetFloat("_L2Amount") > 0f)
                || (!stone && !Mathf.Approximately(own.GetFloat("_LayerTriplanar"), reference.GetFloat("_LayerTriplanar"))))
            {
                continue;
            }

            var other = new Material(own) { name = Path.GetFileNameWithoutExtension(path) };
            if (!stone)
            {
                // The rock's own Layer 1 (its moss) moves to Layer 2, as for the grey stone.
                CopyLayer(own, "_L1", other, "_L2");
                CopyLayer(reference, "_L1", other, "_L1");
            }

            other.SetTexture("_L1Color", color);
            other.SetTexture("_L1Normal", normal);
            other.SetTexture("_L1MetallicGloss", mask);
            other.SetTexture("_L1Height", mask);
            other.SetColor("_L1Tint", Color.white);
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.CopyPropertiesFromMaterial(other);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(other);
            }
            else
            {
                AssetDatabase.CreateAsset(other, path);
            }

            made.Add(path);
        }

        folders.Clear();
        AssetDatabase.SaveAssets();
        Debug.Log($"Prop surfaces: {surface} stone on {made.Count} props.");
        return made;
    }

    // The creases (2026-12-08, the user: the rocks "has a lot of deep creases ... add some darkness to the creases in the rocks?
    // Making them look less flat"): Layered Lit darkens the colour by the Blend Mask's cavity (thin, deep cracks) and by the baked
    // occlusion (the broad dark inside a crease), compared in LocalSpawnPreview renders of Crag Chunk, Cliff Buttress, Bedded
    // Outcrop and Layered Cliff Face at 0.5 / 0.8.
    internal const float CreaseCavity = 0.5f;
    internal const float CreaseOcclusion = 0.8f;

    /// <summary>Darkens the creases of every generated rock and cliff piece (the same props that get the stone surfaces) and of
    /// all their surfaces. A material whose crease darkening was already set is left as it is, so hand tuning stays; new props get
    /// it when Make Original And Grey Stone Surfaces runs after an ingest. Returns the materials changed.</summary>
    [MenuItem("Tools/Safe Haven/Props/Darken Rock Creases")]
    public static List<string> DarkenCreases()
    {
        var changed = new List<string>();
        var reference = AssetDatabase.LoadAssetAtPath<Material>(StoneReference);
        foreach (string directory in Directory.GetDirectories(PropMapImport.PropsRoot))
        {
            string folder = directory.Replace('\\', '/');
            string asset = Path.GetFileName(folder);
            var own = AssetDatabase.LoadAssetAtPath<Material>($"{folder}/{asset}.mat");
            if (own == null || !own.HasProperty("_OcclusionDarken")
                || PrefabCatalog.CategoryOf($"{folder}/{asset}.prefab", asset) != PrefabCatalog.Categories[0]
                || own.GetTexture("_EmissionMap") != null
                || (!(reference != null && WearsStone(own, reference)) && !StoneSets.Contains(SetOf(asset))))
            {
                continue; // not a generated rock or cliff piece (the stone surfaces' rule)
            }

            folders.Remove(folder);
            var (mine, others) = Surfaces(folder, asset);
            foreach (Material material in others.Values.Prepend(mine))
            {
                if (material == null || material.GetFloat("_CavityDarken") > 0f || material.GetFloat("_OcclusionDarken") > 0f)
                {
                    continue;
                }

                material.SetFloat("_CavityDarken", CreaseCavity);
                material.SetFloat("_OcclusionDarken", CreaseOcclusion);
                EditorUtility.SetDirty(material);
                changed.Add(AssetDatabase.GetAssetPath(material));
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"Prop surfaces: creases darkened on {changed.Count} materials.");
        return changed;
    }

    /// <summary>The surface a placed prop wears (As made when it wears its prefab's, or it isn't a prop with surfaces).</summary>
    public static string Current(GameObject instance)
    {
        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material material in renderer.sharedMaterials)
            {
                if (Family(material, out var surfaces) && material != surfaces.Own)
                {
                    return surfaces.Others.First(o => o.Value == material).Key;
                }
            }
        }

        return AsMade;
    }
}
