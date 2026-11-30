using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Depth priming (PC_Renderer Auto, 2026-11-30): with no MSAA the opaque pass draws only where the depth prepass wrote, so an opaque
/// material whose shader has no DepthOnly pass draws nowhere. The held weapons and tools went invisible so (the user, 2026-11-30: "My
/// weapon is invisible"): Kevin Iglesias' demo materials, a demo shader and Unlit/Texture, put on URP Lit. Third-party packs are
/// outside git here, so a reimport could bring them back: this finds any the built game uses.
/// </summary>
public sealed class DepthPrimingTests
{
    [Test]
    public void EveryOpaqueMaterialTheGameUses_HasADepthPass()
    {
        var roots = new List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene.enabled)
            {
                roots.Add(scene.path);
            }
        }

        foreach (string guid in AssetDatabase.FindAssets("", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("/Resources/") && !AssetDatabase.IsValidFolder(path))
            {
                roots.Add(path);
            }
        }

        var hasDepth = new Dictionary<Shader, bool>();
        var hidden = new List<string>();
        foreach (string path in AssetDatabase.GetDependencies(roots.ToArray(), true))
        {
            if (!path.EndsWith(".mat"))
            {
                continue;
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            // Decals and skies aren't drawn in the opaque pass.
            if (material == null || material.shader == null || material.renderQueue >= (int)RenderQueue.GeometryLast + 1
                || material.shader.name.Contains("Decal") || material.shader.name.Contains("Sky"))
            {
                continue;
            }

            if (!hasDepth.TryGetValue(material.shader, out bool depth))
            {
                hasDepth[material.shader] = depth = HasDepthPass(material.shader);
            }

            if (!depth)
            {
                hidden.Add($"{path} ({material.shader.name})");
            }
        }

        Assert.IsEmpty(hidden, "opaque materials with no DepthOnly pass draw nowhere under depth priming: put them on a URP shader");
    }

    private static bool HasDepthPass(Shader shader)
    {
        ShaderData data = ShaderUtil.GetShaderData(shader);
        for (int s = 0; s < data.SubshaderCount; s++)
        {
            ShaderData.Subshader sub = data.GetSubshader(s);
            for (int p = 0; p < sub.PassCount; p++)
            {
                if (sub.GetPass(p).FindTagValue(new ShaderTagId("LightMode")).name == "DepthOnly")
                {
                    return true;
                }
            }
        }

        return false;
    }
}
