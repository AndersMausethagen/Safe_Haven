using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Every generated prop in Art/World/Props has its own Layered Lit material, which the prefabs that show it use, and maps
/// imported as what they are. The 2026-11-26 props had neither: they drew with the FBX's plain Lit and a colour-imported
/// normal map, nearly black in patches.
/// </summary>
public sealed class PropMaterialTests
{
    private static string[] Props() => Directory.GetDirectories(PropMapImport.PropsRoot)
        .Select(d => d.Replace('\\', '/'))
        .Where(d => File.Exists($"{d}/{Path.GetFileName(d)}.fbx") && File.Exists($"{d}/{Path.GetFileName(d)}_Albedo.png"))
        .ToArray();

    [Test]
    public void EveryPropHasItsOwnMaterial_WithItsMapsImportedAsWhatTheyAre()
    {
        string[] props = Props();
        Assert.IsNotEmpty(props);
        foreach (string folder in props)
        {
            string name = Path.GetFileName(folder);
            var material = AssetDatabase.LoadAssetAtPath<Material>($"{folder}/{name}.mat");
            Assert.IsNotNull(material, $"{name}: its own material");
            Assert.AreEqual("Safe Haven/Layered Lit", material.shader.name, $"{name}: the props' shader");
            Assert.AreEqual($"{folder}/{name}_Albedo.png", AssetDatabase.GetAssetPath(material.GetTexture("_BaseMap")), $"{name}: its own colour");

            var normal = (TextureImporter)AssetImporter.GetAtPath($"{folder}/{name}_Normal.png");
            if (normal != null)
            {
                Assert.AreEqual(TextureImporterType.NormalMap, normal.textureType, $"{name}_Normal: imported as a normal map");
                Assert.AreEqual($"{folder}/{name}_Normal.png", AssetDatabase.GetAssetPath(material.GetTexture("_BumpMap")), $"{name}: its own normal map");
            }

            foreach (string map in new[] { "_ORM", "_BlendMask" })
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath($"{folder}/{name}{map}.png");
                if (importer != null)
                {
                    Assert.IsFalse(importer.sRGBTexture, $"{name}{map}: data, not colour");
                }
            }
        }
    }

    /// <summary>Parallax reaches a few centimetres into the prop, whatever its atlas' texel density: 0.012 UV units on every
    /// prop was 0.9 m on Crag Chunk's shared atlas (2026-12-07).</summary>
    [Test]
    public void EveryPropsParallax_IsAFewCentimetresDeep()
    {
        int measured = 0;
        foreach (string folder in Props())
        {
            string name = Path.GetFileName(folder);
            var material = AssetDatabase.LoadAssetAtPath<Material>($"{folder}/{name}.mat");
            PropMapImport.Measure m = PropMapImport.Measured(folder);
            if (material == null || m.UvPerMetre <= 0f)
            {
                continue;
            }

            measured++;
            if (!material.IsKeywordEnabled("_PARALLAXMAP") || material.GetFloat("_Parallax") <= 0f)
            {
                continue;
            }

            // UV units over UV units a metre: metres, whatever size the maps ship at (a 4096 bake shipped at 2048 reached
            // twice as deep when this divided by the shipped width).
            float parallax = material.GetFloat("_Parallax");
            Assert.LessOrEqual(parallax / m.UvPerMetre, 0.03f, $"{name}: parallax {parallax / m.UvPerMetre:0.000} m deep");
            Assert.LessOrEqual(parallax * m.BakeSize, m.MarginTexels * 0.5f + 1e-3f,
                $"{name}: parallax shifts {parallax * m.BakeSize:0.0} baked texels, past half the {m.MarginTexels}-texel gap between charts");
        }

        Assert.Greater(measured, 0, "props with a measured texel density (their _Budget.json)");
    }

    /// <summary>A layer that covers a prop everywhere lays its normal over the baked one: the cliff kit's Cliff Rock layer
    /// (Amount 0.75, from everywhere) replaced it, and the shapes the game-ready mesh had moved into the normal map were gone.
    /// The lowest weight is LayeredLit.shader's LayerWeight at the weakest patch and height.</summary>
    [Test]
    public void ALayerCoveringAPropEverywhere_KeepsItsBakedNormal()
    {
        foreach (string folder in Props())
        {
            string name = Path.GetFileName(folder);
            var material = AssetDatabase.LoadAssetAtPath<Material>($"{folder}/{name}.mat");
            if (material == null || material.GetTexture("_BumpMap") == null)
            {
                continue;
            }

            foreach (string layer in new[] { "_L1", "_L2" })
            {
                float amount = material.GetFloat(layer + "Amount");
                if (amount <= 0f || material.GetFloat(layer + "Source") < 3.5f || material.GetFloat(layer + "Upward") > 0f)
                {
                    continue; // grows from a mask, or only on upward faces: there are places it leaves bare
                }

                // The shader skips the patches at full amount (patch = 1).
                bool patches = amount < 0.999f && material.GetFloat(layer + "Patchiness") > 0f;
                float grow = (patches ? Mathf.Lerp(1f, 0f, material.GetFloat(layer + "Patchiness")) : 1f)
                    - 0.5f * 0.35f * material.GetFloat(layer + "HeightBlend");
                float least = Mathf.Clamp01((Mathf.Clamp01(grow) - (1f - amount)) * material.GetFloat(layer + "Sharpness"));
                if (least >= 0.99f)
                {
                    Assert.GreaterOrEqual(material.GetFloat(layer + "NormalOver"), 0.99f,
                        $"{name}{layer}: covers it everywhere, so its normal must go over the baked one");
                }
            }
        }
    }

    [Test]
    public void EveryPrefabShowingAPropUsesItsMaterial()
    {
        var own = Props().ToDictionary(f => $"{f}/{Path.GetFileName(f)}.fbx", f => $"{f}/{Path.GetFileName(f)}.mat");
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Raids" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                Mesh mesh = renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                if (mesh == null ||!own.TryGetValue(AssetDatabase.GetAssetPath(mesh), out string materialPath))
                {
                    continue;
                }

                Assert.AreEqual(materialPath, AssetDatabase.GetAssetPath(renderer.sharedMaterial), $"{path} › {renderer.name}: the prop's own material, not the FBX's");
            }
        }
    }
}
