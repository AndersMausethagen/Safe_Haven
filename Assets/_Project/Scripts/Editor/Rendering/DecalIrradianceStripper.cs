using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds with Surface Cache GI (URP 17.7's ray-traced indirect light) leave out the decal variants that would read its light: URP's
/// own decal pass doesn't compile with _SCREEN_SPACE_IRRADIANCE on (ShaderPassDecal.hlsl's SAMPLE_GI calls an
/// IsSurfaceTypeTransparent() that URP 17.7 declares only for its own lit shaders; Docs/Unity67UpgradePlan_2026-12-10.md, phase 3).
/// Every decal in the game (paths, blood, footprints, the rune and site rings) is on URP's Decal Shader Graph. With the variant gone,
/// a decal drawn while the light runs takes the nearest variant kept (strict variant matching is off in the player settings), so it
/// still draws, lit by the ambient probe as before rather than by the ray-traced light. A build without Surface Cache GI loses these
/// variants to URP's own stripping first, and this finds none.
/// </summary>
public sealed class DecalIrradianceStripper : IPreprocessShaders, IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    private const string Keyword = "_SCREEN_SPACE_IRRADIANCE";
    private static readonly ShaderTagId LightMode = new ShaderTagId("LightMode");
    private static readonly HashSet<string> Stripped = new HashSet<string>();
    private static int removed;

    // After URP's own stripping (0), and before ShaderVariantReport (int.MaxValue), so its counts show what really compiles.
    public int callbackOrder => 100;

    public void OnPreprocessBuild(BuildReport report)
    {
        removed = 0;
        Stripped.Clear();
    }

    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        if (shader == null || data.Count == 0 || !IsDecalPass(shader, snippet))
        {
            return;
        }

        var irradiance = new ShaderKeyword(shader, Keyword);
        for (int i = data.Count - 1; i >= 0; i--)
        {
            if (data[i].shaderKeywordSet.IsEnabled(irradiance))
            {
                data.RemoveAt(i);
                removed++;
                Stripped.Add($"{shader.name}: {snippet.passName}");
            }
        }
    }

    // Once a build, whatever it found: 0 says the build had no Surface Cache GI variants to begin with.
    public void OnPostprocessBuild(BuildReport report)
    {
        string where = Stripped.Count > 0 ? " (" + string.Join(", ", Stripped) + ")" : "";
        Debug.Log($"[DecalIrradianceStripper] left out {removed} decal variants with {Keyword}{where}");
    }

    /// <summary>A pass of URP's decal system, by the light mode it draws in (DecalScreenSpaceProjector and the like; its pass name
    /// when the tag can't be read), so a decal Shader Graph of our own is covered as URP's Decal is.</summary>
    internal static bool IsDecalPass(Shader shader, ShaderSnippetData snippet)
    {
        int subshader = (int)snippet.pass.SubshaderIndex;
        int pass = (int)snippet.pass.PassIndex;
        string lightMode = subshader < shader.subshaderCount && pass < shader.GetPassCountInSubshader(subshader)
            ? shader.FindPassTagValue(subshader, pass, LightMode).name
            : null;
        string name = string.IsNullOrEmpty(lightMode) ? snippet.passName : lightMode;
        return name != null && name.StartsWith("Decal", System.StringComparison.Ordinal);
    }
}
