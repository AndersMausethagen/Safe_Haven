using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Maps that Tools/Blender/ingest_generated.py writes next to a prop in Art/World/Props: the normal map imported as one, and the
/// data maps (ORM, height, blend mask) linear. Unity's defaults (sRGB colour) shade a prop nearly black in patches: the Stone
/// Head and White Hart of 2026-11-26. The prop's material is its own "&lt;name&gt;.mat" (Safe Haven/Layered Lit), see
/// PropMaterialTests.
/// When the import's &lt;name&gt;_Budget.json comes in, the material's parallax depth is set in metres from the texels per metre
/// it records (ApplyParallax).
/// </summary>
public sealed class PropMapImport : AssetPostprocessor
{
    internal const string PropsRoot = "Assets/_Project/Art/World/Props/";

    /// <summary>How deep the parallax reaches, in metres. Layered Lit's _Parallax is in UV units, so one value meant 0.9 m on
    /// a big crag's shared atlas (27 texels a metre) and 0.23 m on a boulder's (108): far past the island margins.</summary>
    internal const float ParallaxDepthMetres = 0.018f;

    private static readonly Regex DensityPattern = new Regex(@"""texel_density"":\s*([0-9.]+)", RegexOptions.Compiled);

    private void OnPreprocessTexture()
    {
        string path = assetPath.Replace('\\', '/');
        if (!path.StartsWith(PropsRoot, StringComparison.Ordinal))
        {
            return;
        }

        string stem = Path.GetFileNameWithoutExtension(path);
        var importer = (TextureImporter)assetImporter;
        if (stem.EndsWith("_Normal", StringComparison.Ordinal))
        {
            importer.textureType = TextureImporterType.NormalMap;
        }
        else if (stem.EndsWith("_ORM", StringComparison.Ordinal) || stem.EndsWith("_Height", StringComparison.Ordinal) || stem.EndsWith("_BlendMask", StringComparison.Ordinal))
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
        }
    }

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        var folders = new HashSet<string>();
        foreach (string path in imported)
        {
            string normalised = path.Replace('\\', '/');
            if (normalised.StartsWith(PropsRoot, StringComparison.Ordinal) && normalised.EndsWith("_Budget.json", StringComparison.Ordinal))
            {
                folders.Add(Path.GetDirectoryName(normalised).Replace('\\', '/'));
            }
        }

        if (folders.Count == 0)
        {
            return;
        }

        // Editing assets inside an import callback is unsafe; once the batch has finished.
        EditorApplication.delayCall += () =>
        {
            foreach (string folder in folders)
            {
                ApplyParallax(folder);
            }
        };
    }

    /// <summary>What the import measured: the mean texels per metre on the looks' seen faces, the mean UV units per metre,
    /// the size the maps were baked at and the gap between charts in baked texels. Zeros without a record.</summary>
    internal readonly struct Measure
    {
        public readonly float TexelsPerMetre, UvPerMetre;
        public readonly int BakeSize, MarginTexels;

        public Measure(float texels, float uv, int size, int margin)
        {
            TexelsPerMetre = texels;
            UvPerMetre = uv;
            BakeSize = size;
            MarginTexels = margin;
        }
    }

    private static readonly Regex UvPattern = new Regex(@"""uv_per_metre"":\s*([0-9.eE-]+)", RegexOptions.Compiled);
    private static readonly Regex SizePattern = new Regex(@"""bake_size"":\s*([0-9]+)", RegexOptions.Compiled);
    private static readonly Regex MarginPattern = new Regex(@"""margin_texels"":\s*([0-9]+)", RegexOptions.Compiled);

    private static float Mean(Regex pattern, string text)
    {
        float sum = 0f;
        int count = 0;
        foreach (Match match in pattern.Matches(text))
        {
            sum += float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            count++;
        }

        return count > 0 ? sum / count : 0f;
    }

    internal static Measure Measured(string folder)
    {
        string name = Path.GetFileName(folder);
        string path = $"{folder}/{name}_Budget.json";
        if (!File.Exists(path))
        {
            return default;
        }

        string text = File.ReadAllText(path);
        Match size = SizePattern.Match(text), margin = MarginPattern.Match(text);
        // Records from before 2026-12-08 carry no bake size or UV units: those maps were baked at 2048.
        int bake = size.Success ? int.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture) : 2048;
        float texels = Mean(DensityPattern, text);
        float uv = Mean(UvPattern, text);
        return new Measure(texels, uv > 0f ? uv : texels / bake, bake,
            margin.Success ? int.Parse(margin.Groups[1].Value, CultureInfo.InvariantCulture) : 4);
    }

    /// <summary>The mean texels per metre the import measured on the prop's looks (seen faces), or 0 without a record.</summary>
    internal static float TexelDensity(string folder) => Measured(folder).TexelsPerMetre;

    /// <summary>The parallax in UV units: ParallaxDepthMetres deep, but never shifting further than half the gap between
    /// charts (a further shift samples the neighbouring chart: seam streaks), and 0 (off) where it would be less than one
    /// baked texel deep. UV units are the same at any size the maps ship at.</summary>
    internal static float ParallaxFor(Measure m)
    {
        if (m.UvPerMetre <= 0f || m.BakeSize <= 0 || ParallaxDepthMetres * m.UvPerMetre * m.BakeSize < 1f)
        {
            return 0f;
        }

        return Mathf.Min(ParallaxDepthMetres * m.UvPerMetre, 0.5f * m.MarginTexels / m.BakeSize);
    }

    /// <summary>The prop's own material and its other surfaces ("&lt;name&gt; (Original).mat", see PropSurfaces).</summary>
    internal static IEnumerable<Material> Materials(string folder)
    {
        string name = Path.GetFileName(folder);
        foreach (string path in Directory.GetFiles(folder, "*.mat"))
        {
            string stem = Path.GetFileNameWithoutExtension(path);
            if (stem == name || stem.StartsWith(name + " (", StringComparison.Ordinal))
            {
                yield return AssetDatabase.LoadAssetAtPath<Material>(path.Replace('\\', '/'));
            }
        }
    }

    /// <summary>Sets the parallax depth of the prop's materials from its measured texel density. Returns whether one changed.</summary>
    internal static bool ApplyParallax(string folder)
    {
        Measure measure = Measured(folder);
        bool changed = false;
        foreach (Material material in Materials(folder))
        {
            changed |= ApplyParallax(material, measure);
        }

        return changed;
    }

    // Set from the import's measurement on every import of its record (a hand-set depth is replaced): no Undo entry, it is
    // an import step, not an edit. A material without a height map is left as it is.
    private static bool ApplyParallax(Material material, Measure measure)
    {
        if (material == null || measure.UvPerMetre <= 0f || !material.HasProperty("_Parallax") || material.GetTexture("_ParallaxMap") == null)
        {
            return false;
        }

        float parallax = ParallaxFor(measure);
        bool on = parallax > 0f;
        if (Mathf.Approximately(material.GetFloat("_Parallax"), on ? parallax : 0f) && material.IsKeywordEnabled("_PARALLAXMAP") == on)
        {
            return false;
        }

        material.SetFloat("_Parallax", on ? parallax : 0f);
        if (on)
        {
            material.EnableKeyword("_PARALLAXMAP");
        }
        else
        {
            material.DisableKeyword("_PARALLAXMAP");
        }

        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return true;
    }

    [MenuItem("Tools/Safe Haven/Props/Set Parallax Depth From Texel Density")]
    private static void ApplyAll()
    {
        int changed = 0;
        foreach (string folder in Directory.GetDirectories(PropsRoot))
        {
            if (ApplyParallax(folder.Replace('\\', '/')))
            {
                changed++;
            }
        }

        Debug.Log($"Prop parallax: {changed} materials set from their texel density.");
    }
}
