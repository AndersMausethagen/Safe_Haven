using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The photo-like stone surfaces of the generated rocks and cliff pieces, each a "&lt;Asset&gt; (&lt;Surface&gt;).mat" beside the
/// prop's own material (see <see cref="PropSurfaces"/>), chosen in World Tools like Original and Grey Stone.
///
/// The user, 2026-12-08: the rocks' texture "looks a bit too cartoonish ... only generate a more realistic texture that we can
/// use as an alternative" -> Realistic; 2026-12-09: "prøv en litt brunere variant også" -> Realistic Brown; then "forsøk alle"
/// of the variants suggested for the biomes (Marsh, Dry Lichen, Frost, Heavy Moss, Haven Granite) and the story (Scorched,
/// Mist-touched, Shore).
///
/// The stones are seamless pictures made by LocalSpawn (Z-Image, made tileable) with their normal, roughness and height from
/// CHORD (Tools/LocalSpawn/Surfaces/realistic_stone.py), packed as the terrain layers are (Color; Normal; Mask: R metallic,
/// G occlusion, B height, A smoothness), or the realistic stone's colour graded there in Lab on its own normal and mask. A
/// stone is laid on as the grey stone is (Layer 1, the reference's projection, tiling and blend), the rock's moss moving to
/// Layer 2, and a variant then tunes the layers.
/// </summary>
public static class PropStoneVariants
{
    internal const string SurfacesRoot = "Assets/_Project/Art/World/Surfaces/";
    internal const string RealisticFolder = SurfacesRoot + "Realistic Stone/";
    internal const string MossColor = "Assets/_Project/Art/Generated/SurfaceLayers/moss/moss_Color.png";

    public const string RealisticSurface = "Realistic";
    public const string RealisticBrownSurface = "Realistic Brown";
    public const string HeavyMossSurface = "Heavy Moss";
    public const string ShoreSurface = "Shore";

    // How much of the stone's turned second sample is blended in, so a picture's marks do not repeat in a grid across a big cliff
    // (the user, 2026-12-09: "vi skal ha muligheten til å endre tiling patterns på teksturer i spillet også, hvis det er et
    // problem"): Layered Lit's per-layer Hide Repetition, as the terrain's.
    internal const float StoneAntiTiling = 0.6f;

    /// <summary>A stone surface: the maps it lays on as Layer 1 (none: the rock's own look, as Heavy Moss) and how it tunes the
    /// layers after. The tuning gets the material and the prop's model height (its meshes' bounds, model units).</summary>
    public sealed class Variant
    {
        public string Surface;
        public string Color, Normal, Mask;
        public System.Action<Material, StoneContext> Tune;
        public bool OnOwnLook => Color == null;
    }

    /// <summary>What a variant's tuning may read about the prop and the stones.</summary>
    public sealed class StoneContext
    {
        public float ModelBottom, ModelHeight;
        public System.Func<string, Texture2D> Load;
    }

    private static Variant Stone(string surface, string folder, System.Action<Material, StoneContext> tune = null) => new Variant
    {
        Surface = surface,
        Color = $"{SurfacesRoot}{folder}/{folder}_Color.png",
        Normal = $"{SurfacesRoot}{folder}/{folder}_Normal.png",
        Mask = $"{SurfacesRoot}{folder}/{folder}_Mask.png",
        Tune = tune,
    };

    private static Variant Graded(string surface, string grade, System.Action<Material, StoneContext> tune = null) => new Variant
    {
        Surface = surface,
        Color = $"{RealisticFolder}Realistic Stone {grade}_Color.png",
        Normal = RealisticFolder + "Realistic Stone_Normal.png",
        Mask = RealisticFolder + "Realistic Stone_Mask.png",
        Tune = tune,
    };

    public static readonly Variant[] Variants =
    {
        Stone(RealisticSurface, "Realistic Stone"),
        Graded(RealisticBrownSurface, "Brown"),

        // Moss Marsh: dark wet stone (a green-olive cast), glistening, its moss thick and greener.
        Graded("Marsh", "Marsh", (m, c) =>
        {
            m.SetFloat("_L1Smoothness", 0.9f);
            Moss(m, 0.55f, 0.1f, new Color(0.78f, 1f, 0.68f));
        }),

        // Troll Valley: sun-bleached granite under yellow and white lichen (in the stone's picture), the moss dried back.
        Stone("Dry Lichen", "Lichen Stone", (m, c) => Moss(m, 0.12f, 0.6f, UnityEngine.Color.white)),

        // Frost Peaks: pale frost-shattered granite with lasting snow on what faces up (the season's snow comes on top).
        Stone("Frost", "Frost Granite", (m, c) =>
        {
            PropSurfaces.CopyLayer(m, "_L1", m, "_L2");
            m.SetTexture("_L2Color", c.Load($"{SurfacesRoot}Packed Snow/Packed Snow_Color.png"));
            m.SetTexture("_L2Normal", c.Load($"{SurfacesRoot}Packed Snow/Packed Snow_Normal.png"));
            var snowMask = c.Load($"{SurfacesRoot}Packed Snow/Packed Snow_Mask.png");
            m.SetTexture("_L2MetallicGloss", snowMask);
            m.SetTexture("_L2Height", snowMask);
            m.SetFloat("_L2Source", 4f);
            m.SetFloat("_L2Amount", 0.75f);
            m.SetFloat("_L2Upward", 0.85f);
            m.SetFloat("_L2Patchiness", 0.35f);
            m.SetFloat("_L2Tiling", 0.5f);
            m.SetFloat("_L2Smoothness", 0.55f);
            m.SetFloat("_L2NormalOver", 0.5f);
        }),

        // Misty Woods: the rock's own look with the moss far up its sides, dense and close.
        new Variant
        {
            Surface = HeavyMossSurface,
            Tune = (m, c) => Moss(m, 0.62f, 0.12f, UnityEngine.Color.white),
        },

        // The Haven: warm rose granite, friendlier than the wild; its moss a little fuller.
        Stone("Haven Granite", "Haven Granite", (m, c) => Moss(m, 0.36f, 0.3f, UnityEngine.Color.white)),

        // Fire-blackened stone with soot in patches, the moss burnt away.
        Graded("Scorched", "Scorched", (m, c) =>
        {
            m.SetFloat("_L1Smoothness", 0.35f);
            PropSurfaces.CopyLayer(m, "_L1", m, "_L2");
            m.SetColor("_L2Tint", new Color(0.13f, 0.12f, 0.11f));
            m.SetFloat("_L2Source", 4f);
            m.SetFloat("_L2Amount", 0.45f);
            m.SetFloat("_L2Upward", 0f);
            m.SetFloat("_L2Patchiness", 0.85f);
            m.SetFloat("_L2PatchScale", 3f);
            m.SetFloat("_L2Smoothness", 0.15f);
        }),

        // Where the Mist has taken hold: ashen stone with cold veins, a cold blue-grey cast (so it does not read as Frost's pale
        // granite), nothing growing on it.
        Stone("Mist-touched", "Mist Stone", (m, c) =>
        {
            m.SetColor("_L1Tint", new Color(0.5f, 0.57f, 0.7f));
            m.SetFloat("_L2Amount", 0f);
        }),

        // Waterside: wet-dark stone, slick dark algae in a band up from the foot (a quarter of the rock's height).
        Graded(ShoreSurface, "Shore", (m, c) =>
        {
            m.SetFloat("_L1Smoothness", 0.8f);
            m.SetTexture("_L2Color", c.Load(MossColor));
            m.SetColor("_L2Tint", new Color(0.42f, 0.44f, 0.27f));
            m.SetFloat("_L2Source", 4f);
            m.SetFloat("_L2Amount", 0.9f);
            m.SetFloat("_L2Upward", 0f);
            m.SetFloat("_L2Patchiness", 0.3f);
            m.SetFloat("_L2Smoothness", 1f);
            m.SetFloat("_L2Below", c.ModelBottom + c.ModelHeight * 0.25f);
            m.SetFloat("_L2BelowFade", c.ModelHeight * 0.08f);
        }),
    };

    /// <summary>Sets the moss layer (whichever layer wears the moss texture): how much, how much only on what faces up, its tint.</summary>
    private static void Moss(Material material, float amount, float upward, Color tint)
    {
        foreach (string layer in new[] { "_L1", "_L2" })
        {
            if (AssetDatabase.GetAssetPath(material.GetTexture(layer + "Color")) == MossColor)
            {
                material.SetFloat(layer + "Amount", amount);
                material.SetFloat(layer + "Upward", upward);
                material.SetColor(layer + "Tint", tint);
            }
        }
    }

    /// <summary>Gives every generated rock and cliff piece each stone variant's surface. <paramref name="remake"/> makes them
    /// again over those there (while a stone is tuned). A variant whose maps are not there yet is skipped with a warning.
    /// Returns the materials made.</summary>
    [MenuItem("Tools/Safe Haven/Props/Make Stone Variant Surfaces (Realistic, biomes, story)")]
    public static void MakeAllMenu() => MakeAll(false); // only the missing ones: a variant tuned by hand is kept

    [MenuItem("Tools/Safe Haven/Props/Remake Stone Variant Surfaces (overwrites tuning)")]
    public static void RemakeAllMenu()
    {
        if (EditorUtility.DisplayDialog("Remake stone variant surfaces",
                                        "Makes every stone variant material again from the table, over those there. " +
                                        "Anything tuned by hand on them is lost.", "Remake", "Cancel"))
        {
            MakeAll(true);
        }
    }

    public static List<string> MakeAll(bool remake)
    {
        var made = new List<string>();
        foreach (Variant variant in Variants)
        {
            made.AddRange(Make(variant, remake));
        }

        PropSurfaces.ForgetFolders();
        AssetDatabase.SaveAssets();
        return made;
    }

    private static List<string> Make(Variant variant, bool remake)
    {
        var made = new List<string>();
        var reference = AssetDatabase.LoadAssetAtPath<Material>(PropSurfaces.StoneReference);
        Texture2D color = null, normal = null, mask = null;
        if (!variant.OnOwnLook)
        {
            color = AssetDatabase.LoadAssetAtPath<Texture2D>(variant.Color);
            normal = AssetDatabase.LoadAssetAtPath<Texture2D>(variant.Normal);
            mask = AssetDatabase.LoadAssetAtPath<Texture2D>(variant.Mask);
        }

        if (reference == null || !PropSurfaces.WearsStone(reference, reference)
            || !variant.OnOwnLook && (color == null || normal == null || mask == null))
        {
            Debug.LogWarning($"Prop surfaces: the grey stone reference or {variant.Surface}'s maps ({variant.Color}) are missing; it was skipped.");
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

            bool stone = PropSurfaces.WearsStone(own, reference);
            if (!stone && !PropSurfaces.StoneSets.Contains(PropSurfaces.SetOf(asset)))
            {
                continue;
            }

            string path = $"{folder}/{asset} ({variant.Surface}).mat";
            if ((File.Exists(path) && !remake) || (!stone && own.GetFloat("_L2Amount") > 0f)
                || (!stone && !Mathf.Approximately(own.GetFloat("_LayerTriplanar"), reference.GetFloat("_LayerTriplanar"))))
            {
                continue;
            }

            var other = new Material(own) { name = Path.GetFileNameWithoutExtension(path) };
            if (variant.OnOwnLook)
            {
                // The rock as it was made: a rock wearing the grey stone takes it off (as its Original surface does).
                if (stone)
                {
                    other.SetFloat("_L1Amount", 0f);
                }
            }
            else
            {
                if (!stone)
                {
                    // The rock's own Layer 1 (its moss) moves to Layer 2, as for the grey stone.
                    PropSurfaces.CopyLayer(own, "_L1", other, "_L2");
                    PropSurfaces.CopyLayer(reference, "_L1", other, "_L1");
                }

                other.SetTexture("_L1Color", color);
                other.SetTexture("_L1Normal", normal);
                other.SetTexture("_L1MetallicGloss", mask);
                other.SetTexture("_L1Height", mask);
                other.SetColor("_L1Tint", Color.white);
                other.SetFloat("_L1AntiTiling", StoneAntiTiling);
            }

            // Two copies of a rock side by side wear different stone, moss and patches.
            other.SetFloat("_LayerShiftPerCopy", 1f);

            variant.Tune?.Invoke(other, Context(folder, asset));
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

        Debug.Log($"Prop surfaces: {variant.Surface} on {made.Count} props.");
        return made;
    }

    /// <summary>The prop's model bottom and height in model units: the median over its looks' meshes, so a band up from the foot
    /// fits each of them about as well.</summary>
    internal static StoneContext Context(string folder, string asset)
    {
        var bounds = new List<Bounds>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            MeshFilter filter = prefab == null ? null : prefab.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh != null);
            if (filter != null)
            {
                bounds.Add(filter.sharedMesh.bounds);
            }
        }

        bounds.Sort((a, b) => a.size.y.CompareTo(b.size.y));
        Bounds middle = bounds.Count > 0 ? bounds[bounds.Count / 2] : new Bounds(Vector3.up * 0.5f, Vector3.one);
        return new StoneContext
        {
            ModelBottom = middle.min.y,
            ModelHeight = middle.size.y,
            Load = AssetDatabase.LoadAssetAtPath<Texture2D>,
        };
    }
}
