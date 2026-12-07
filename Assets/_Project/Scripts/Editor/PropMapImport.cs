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

    /// <summary>The mean texels per metre the import measured on the prop's looks (seen faces), or 0 without a record.</summary>
    internal static float TexelDensity(string folder)
    {
        string name = Path.GetFileName(folder);
        string path = $"{folder}/{name}_Budget.json";
        if (!File.Exists(path))
        {
            return 0f;
        }

        float sum = 0f;
        int count = 0;
        foreach (Match match in DensityPattern.Matches(File.ReadAllText(path)))
        {
            sum += float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            count++;
        }

        return count > 0 ? sum / count : 0f;
    }

    /// <summary>The parallax in UV units that reaches ParallaxDepthMetres at this density and map size; 0 (off) where that is
    /// less than a texel deep, which parallax can't show.</summary>
    internal static float ParallaxFor(float texelsPerMetre, int mapSize)
    {
        if (texelsPerMetre <= 0f || mapSize <= 0 || ParallaxDepthMetres * texelsPerMetre < 1f)
        {
            return 0f;
        }

        return ParallaxDepthMetres * texelsPerMetre / mapSize;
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
        float density = TexelDensity(folder);
        bool changed = false;
        foreach (Material material in Materials(folder))
        {
            changed |= ApplyParallax(material, density);
        }

        return changed;
    }

    private static bool ApplyParallax(Material material, float density)
    {
        if (material == null || density <= 0f || !material.HasProperty("_Parallax"))
        {
            return false;
        }

        Texture map = material.GetTexture("_BaseMap");
        float parallax = ParallaxFor(density, map != null ? map.width : 0);
        bool on = parallax > 0f && material.GetTexture("_ParallaxMap") != null;
        if (Mathf.Approximately(material.GetFloat("_Parallax"), on ? parallax : 0f) && material.IsKeywordEnabled("_PARALLAXMAP") == on)
        {
            return false;
        }

        Undo.RecordObject(material, "Prop parallax depth");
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
