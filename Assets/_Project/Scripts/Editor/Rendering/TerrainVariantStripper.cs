using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds leave out the variants of the three generated terrain shaders that the game never draws (Docs/TerrainShaderVariants_2026-12-10.md
/// §3a, stage 1: a cold build spent about 5.9 of its 6.6 hours compiling them). Four rules, never in a Meta pass (Surface Cache GI renders
/// the terrain's base material through its Meta pass at run time):
/// <list type="bullet">
/// <item>S1 INSTANCING_ON, in the ForwardLit pass only: no terrain draws instanced (displacement needs expanded vertices;
/// TerrainDisplacementEditor turns it off). The shadow and depth passes keep it: a development player uploaded a World variant whose only
/// keyword is INSTANCING_ON (Warmup.shadervariants since b699f6f1b, merged from its log as pass type 13, so the pass is lost), which only
/// ShadowCaster, DepthOnly, DepthNormals or Meta can make, and no guard can see what drew it. They cost a few CPU-seconds a build;
/// ForwardLit holds the saving.</item>
/// <item>S2 LIGHTMAP_ON, DIRLIGHTMAP_COMBINED, SHADOWS_SHADOWMASK, LIGHTMAP_SHADOW_MIXING, DYNAMICLIGHTMAP_ON, every pass but Meta: no
/// lightmaps, every light Realtime, probe volumes only.</item>
/// <item>S3 _ALPHATEST_ON, every pass but Meta: no terrain has holes.</item>
/// <item>S4 _SCREEN_SPACE_IRRADIANCE on Direct3D 11, World shader only: Surface Cache GI runs only on Direct3D 12
/// (GraphicsOptions.RayTracedLightDecision).</item>
/// </list>
/// Each rule has a guard (<see cref="TerrainVariantGuards"/>) read as the build starts: one that finds a reason turns its rule off for that
/// build and says why in a warning. No shader source changes, so the variants kept keep their shader-cache entries and the picture is the
/// same. A variant left out is never an error: a draw that asks for it takes the nearest kept one (strict variant matching is off).
/// Kept for one build, nothing left out: set <see cref="KeepAllVariants"/>, or the environment variable SAFEHAVEN_KEEP_TERRAIN_VARIANTS=1
/// (as SafeHavenBuild.SkipAudits). One line after the build gives each rule's count and its guard's verdict.
/// <para>Graphics settings leave out every shader's lightmap variants too (Lightmap Modes = Custom, none ticked, 2026-12-11). S2's guard
/// backs that: a build it finds lightmaps, Mixed or Baked lights or Realtime GI in fails with the reason, even with KeepAllVariants
/// (<see cref="TerrainVariantGuards.LightmapModesProblem"/>).</para>
/// </summary>
public sealed class TerrainVariantStripper : IPreprocessShaders, IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    public const string WorldShader = "Safe Haven/Terrain (World)";
    public const string AddShader = "Hidden/Safe Haven/Terrain/Add";
    public const string BaseShader = "Hidden/Safe Haven/Terrain/Base";
    public const string KeepVariable = "SAFEHAVEN_KEEP_TERRAIN_VARIANTS";

    /// <summary>The pass S1 strips in, by its Name (as URP's own stripper tells its passes): the same in all three shaders.</summary>
    internal const string ForwardPass = "ForwardLit";

    /// <summary>The only shaders it ever strips, by exact name.</summary>
    internal static readonly string[] Shaders = { WorldShader, AddShader, BaseShader };

    /// <summary>Keeps every terrain variant in the next builds (also SAFEHAVEN_KEEP_TERRAIN_VARIANTS=1). Off by default.</summary>
    public static bool KeepAllVariants;

    [Flags]
    internal enum Rule
    {
        None = 0,
        Instancing = 1,
        Lightmaps = 2,
        AlphaTest = 4,
        IrradianceOnD3D11 = 8,
        All = Instancing | Lightmaps | AlphaTest | IrradianceOnD3D11,
    }

    /// <summary>The keywords the rules look at, as bits, so <see cref="RuleFor"/> is a plain function of a variant.</summary>
    [Flags]
    internal enum Keys
    {
        None = 0,
        Instancing = 1,
        Lightmap = 2,
        DirectionalLightmap = 4,
        ShadowMask = 8,
        ShadowMixing = 16,
        DynamicLightmap = 32,
        AlphaTest = 64,
        Irradiance = 128,
    }

    internal static readonly (Keys key, string name)[] Keywords =
    {
        (Keys.Instancing, "INSTANCING_ON"),
        (Keys.Lightmap, "LIGHTMAP_ON"),
        (Keys.DirectionalLightmap, "DIRLIGHTMAP_COMBINED"),
        (Keys.ShadowMask, "SHADOWS_SHADOWMASK"),
        (Keys.ShadowMixing, "LIGHTMAP_SHADOW_MIXING"),
        (Keys.DynamicLightmap, "DYNAMICLIGHTMAP_ON"),
        (Keys.AlphaTest, "_ALPHATEST_ON"),
        (Keys.Irradiance, "_SCREEN_SPACE_IRRADIANCE"),
    };

    internal static readonly Rule[] Rules = { Rule.Instancing, Rule.Lightmaps, Rule.AlphaTest, Rule.IrradianceOnD3D11 };

    private const Keys LightmapKeys = Keys.Lightmap | Keys.DirectionalLightmap | Keys.ShadowMask | Keys.ShadowMixing | Keys.DynamicLightmap;

    // The rules whose guards were clear when this build started; None outside a player build.
    private static Rule active;
    private static bool kept;
    private static TerrainVariantGuards.Verdicts verdicts;
    private static readonly Dictionary<Rule, int> Removed = new Dictionary<Rule, int>();
    private static readonly HashSet<string> Seen = new HashSet<string>();

    // After URP's own stripping (0), and before ShaderVariantReport (int.MaxValue), so its counts show what really compiles.
    public int callbackOrder => 100;

    public void OnPreprocessBuild(BuildReport report)
    {
        Removed.Clear();
        Seen.Clear();
        active = Rule.None;
        verdicts = null;
        kept = KeepAllVariants || Environment.GetEnvironmentVariable(KeepVariable) == "1";

        // Read even when this build keeps every terrain variant: the lightmap guard also checks Graphics' own Lightmap Modes.
        bool read = true;
        try
        {
            verdicts = TerrainVariantGuards.ForBuild(TerrainVariantGuards.BuildScenes());
        }
        catch (Exception problem)
        {
            // A guard that can't read the project can't vouch for anything: every variant stays.
            read = false;
            verdicts = TerrainVariantGuards.Verdicts.AllKept("the guards could not read the project: " + problem.Message);
        }

        bool stripsEveryLightmapMode = TerrainVariantGuards.StripsEveryLightmapMode();
        string lightmapProblem = TerrainVariantGuards.LightmapModesProblem(stripsEveryLightmapMode, read ? verdicts.Lightmaps : null);
        if (lightmapProblem == null && !read && stripsEveryLightmapMode)
        {
            // Unchecked, a lightmapped scene would ship unlit with only a console line to say so.
            lightmapProblem = "[TerrainVariantStripper] could not check this build for lightmaps, and Graphics settings leave out every "
                              + "lightmap mode (Lightmap Modes = Custom, nothing ticked): " + verdicts.Lightmaps
                              + ". Fix what stops the check, or set Lightmap Modes to Automatic for this build.";
        }

        if (lightmapProblem != null)
        {
            // The build stops here, so OnPostprocessBuild never clears the scenes it was asked for: cleared now, a check outside a
            // build (BuildScenes) does not read this failed build's list.
            TerrainVariantBuildScenes.Requested = null;
            throw new BuildFailedException(lightmapProblem);
        }

        if (kept)
        {
            return;
        }

        active = verdicts.Clear;
        foreach (Rule rule in Rules)
        {
            if ((active & rule) == 0)
            {
                Debug.LogWarning($"[TerrainVariantStripper] {Label(rule)} kept in this build: {verdicts.Why(rule)}");
            }
        }
    }

    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        if (active == Rule.None || shader == null || data.Count == 0 || !IsTerrainShader(shader.name) || IsMetaPass(snippet)
            || !BuildPipeline.isBuildingPlayer)
        {
            return;
        }

        Seen.Add(shader.name);
        // Every keyword the shader declares lives in its keyword space, built-in ones (INSTANCING_ON, LIGHTMAP_ON) too; URP's own
        // stripper reads them the same way (ShaderScriptableStripper.TryGetLocalKeyword). One it doesn't declare can't be on.
        LocalKeywordSpace space = shader.keywordSpace;
        var declared = new List<(Keys key, LocalKeyword keyword)>(Keywords.Length);
        foreach ((Keys key, string name) in Keywords)
        {
            LocalKeyword keyword = space.FindKeyword(name);
            if (keyword.isValid)
            {
                declared.Add((key, keyword));
            }
        }

        if (declared.Count == 0)
        {
            return;
        }

        for (int i = data.Count - 1; i >= 0; i--)
        {
            ShaderKeywordSet set = data[i].shaderKeywordSet;
            Keys on = Keys.None;
            foreach ((Keys key, LocalKeyword keyword) in declared)
            {
                if (set.IsEnabled(keyword))
                {
                    on |= key;
                }
            }

            Rule rule = RuleFor(shader.name, snippet.passName, false, data[i].shaderCompilerPlatform, on, active);
            if (rule != Rule.None)
            {
                data.RemoveAt(i);
                Removed[rule] = (Removed.TryGetValue(rule, out int count) ? count : 0) + 1;
            }
        }
    }

    // Once a build: each rule's count and its guard's verdict.
    public void OnPostprocessBuild(BuildReport report)
    {
        Debug.Log(Summary());
        active = Rule.None;
        verdicts = null;
        TerrainVariantBuildScenes.Requested = null;
    }

    /// <summary>
    /// The rule that leaves a variant out, or None to keep it: only the three terrain shaders (exact names), never a Meta pass, S1 only in
    /// the ForwardLit pass, and only rules in <paramref name="active"/>. Rules are tried in order S1-S4, so a variant counts once, under the
    /// first that takes it.
    /// </summary>
    internal static Rule RuleFor(string shaderName, string passName, bool metaPass, ShaderCompilerPlatform platform, Keys on, Rule active)
    {
        if (metaPass || passName == "Meta" || !IsTerrainShader(shaderName))
        {
            return Rule.None;
        }

        if ((active & Rule.Instancing) != 0 && (on & Keys.Instancing) != 0 && passName == ForwardPass)
        {
            return Rule.Instancing;
        }

        if ((active & Rule.Lightmaps) != 0 && (on & LightmapKeys) != 0)
        {
            return Rule.Lightmaps;
        }

        if ((active & Rule.AlphaTest) != 0 && (on & Keys.AlphaTest) != 0)
        {
            return Rule.AlphaTest;
        }

        // ShaderCompilerPlatform.D3D11 (4; the deprecated D3D is the same value) is DirectX 11 on Windows; D3D12 is 28.
        if ((active & Rule.IrradianceOnD3D11) != 0 && (on & Keys.Irradiance) != 0 && platform == ShaderCompilerPlatform.D3D11
            && shaderName == WorldShader)
        {
            return Rule.IrradianceOnD3D11;
        }

        return Rule.None;
    }

    internal static bool IsTerrainShader(string shaderName) => shaderName != null && Array.IndexOf(Shaders, shaderName) >= 0;

    /// <summary>The Meta pass, by its pass type (LightMode "Meta"), or its name when the type isn't set.</summary>
    internal static bool IsMetaPass(ShaderSnippetData snippet) => snippet.passType == PassType.Meta || snippet.passName == "Meta";

    internal static string Label(Rule rule)
    {
        switch (rule)
        {
            case Rule.Instancing: return "S1 INSTANCING_ON (ForwardLit)";
            case Rule.Lightmaps: return "S2 lightmaps (LIGHTMAP_ON, DIRLIGHTMAP_COMBINED, SHADOWS_SHADOWMASK, LIGHTMAP_SHADOW_MIXING, DYNAMICLIGHTMAP_ON)";
            case Rule.AlphaTest: return "S3 _ALPHATEST_ON";
            case Rule.IrradianceOnD3D11: return "S4 _SCREEN_SPACE_IRRADIANCE on D3D11";
            default: return rule.ToString();
        }
    }

    private static string Summary()
    {
        if (kept)
        {
            return $"[TerrainVariantStripper] off for this build (KeepAllVariants or {KeepVariable}=1): every terrain variant kept";
        }

        if (verdicts == null)
        {
            return "[TerrainVariantStripper] the build never reached its guards: nothing left out";
        }

        int total = Removed.Values.Sum();
        IEnumerable<string> rules = Rules.Select(rule =>
        {
            int count = Removed.TryGetValue(rule, out int n) ? n : 0;
            string why = verdicts.Why(rule);
            return why == null ? $"{Label(rule)} {count} (guard clear)" : $"{Label(rule)} kept (guard: {why})";
        });
        return $"[TerrainVariantStripper] left out {total} variants of {Seen.Count} of the 3 terrain shaders: {string.Join("; ", rules)}. "
               + $"Guards read {verdicts.Read}";
    }
}

/// <summary>
/// Keeps the scene list a build was started with, so the guards also read scenes a script's build passes beyond Build Settings'.
/// </summary>
internal sealed class TerrainVariantBuildScenes : BuildPlayerProcessor
{
    internal static string[] Requested;

    public override int callbackOrder => 100;

    public override void PrepareForBuild(BuildPlayerContext buildPlayerContext) => Requested = buildPlayerContext.BuildPlayerOptions.scenes;
}
