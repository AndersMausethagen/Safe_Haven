using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.Rendering;
using Rule = TerrainVariantStripper.Rule;

/// <summary>
/// The build-time checks behind <see cref="TerrainVariantStripper"/>'s rules: each says why its rule must stay off for this build, or
/// nothing. They read what the build holds without opening a scene: the build scenes' and the Resources folders' dependencies
/// (AssetDatabase.GetDependencies), the text of the scenes, prefabs, lighting settings and terrain materials among them, the TerrainData
/// assets among them, and the player scripts' source. <see cref="Evaluate"/> is a plain function of those inputs, so each guard can be
/// given a bad case in a test.
/// <para>What they can't see: a terrain or light that reaches the player another way (an AssetBundle, a file read at run time, a package's
/// Resources); a script that changes drawInstanced or holes through reflection, a package or a precompiled DLL; an Editor script that
/// changes a scene during the build. RaidMapBaker (Editor only) turns drawInstanced on when it rebakes a raid map: that reaches a build as
/// the saved scene's m_DrawInstanced: 1, which S1's guard reads.</para>
/// </summary>
internal static class TerrainVariantGuards
{
    private const string TerrainClass = "218";
    private const string LightClass = "108";
    private const string MaterialClass = "21";

    // An assignment of anything but the literal false (a comparison is not one).
    private static readonly Regex DrawInstancedSet = new Regex(@"\bdrawInstanced\s*=(?!=)(?!\s*false\b)");

    // Unity 6.7's ways to write holes (UnityEngine.TerrainModule.xml): TerrainData.SetHoles and SetHolesDelayLOD on the CPU;
    // TerrainPaintUtility.EndPaintHoles and PaintContext.ScatterHoles on the GPU; and the holes texture by name, TerrainData.HolesTextureName
    // (CopyActiveRenderTextureToTexture, DirtyTextureRegion, SyncTexture), or its value "holes" written out.
    private static readonly Regex HolesSet = new Regex(@"\b(?:SetHoles|SetHolesDelayLOD|EndPaintHoles|ScatterHoles)\s*\(|\bHolesTextureName\b"
                                                       + @"|\b(?:CopyActiveRenderTextureToTexture|DirtyTextureRegion|SyncTexture)\s*\(\s*""holes""");
    private static readonly Regex LineComment = new Regex(@"^\s*//.*$", RegexOptions.Multiline);

    /// <summary>What the guards read. Each list is the build's (<see cref="Gather"/>) or a test's.</summary>
    internal sealed class Inputs
    {
        public readonly List<string> Scenes = new List<string>();

        /// <summary>Every asset path the build reaches.</summary>
        public readonly List<string> Dependencies = new List<string>();

        /// <summary>Scenes, prefabs, lighting settings and materials among them, line by line.</summary>
        public readonly List<(string path, IEnumerable<string> lines)> Text = new List<(string path, IEnumerable<string> lines)>();

        public readonly List<(string path, bool holes)> TerrainData = new List<(string path, bool holes)>();
        public readonly List<(string path, string source)> PlayerCode = new List<(string path, string source)>();

        /// <summary>The asset GUIDs of the three terrain shaders, to tell their materials.</summary>
        public readonly HashSet<string> TerrainShaderGuids = new HashSet<string>();

        /// <summary>Whether the game would let Surface Cache GI run on Direct3D 11.</summary>
        public bool SurfaceCacheGIOnD3D11;
    }

    /// <summary>Each rule's reason to stay off (null: its guard is clear), and how much was read.</summary>
    internal sealed class Verdicts
    {
        public string Instancing;
        public string Lightmaps;
        public string AlphaTest;
        public string Irradiance;
        public int Scenes, TextAssets, Terrains, Lights, TerrainDataAssets, Scripts;

        public static Verdicts AllKept(string why) => new Verdicts { Instancing = why, Lightmaps = why, AlphaTest = why, Irradiance = why };

        /// <summary>The rules whose guards are clear.</summary>
        public Rule Clear => (Instancing == null ? Rule.Instancing : Rule.None) | (Lightmaps == null ? Rule.Lightmaps : Rule.None)
                             | (AlphaTest == null ? Rule.AlphaTest : Rule.None) | (Irradiance == null ? Rule.IrradianceOnD3D11 : Rule.None);

        public string Why(Rule rule)
        {
            switch (rule)
            {
                case Rule.Instancing: return Instancing;
                case Rule.Lightmaps: return Lightmaps;
                case Rule.AlphaTest: return AlphaTest;
                case Rule.IrradianceOnD3D11: return Irradiance;
                default: return null;
            }
        }

        public string Read => $"{Scenes} scenes, {TextAssets} scene/prefab/lighting/material files, {Terrains} terrains, {Lights} lights, "
                              + $"{TerrainDataAssets} TerrainData, {Scripts} player scripts";
    }

    /// <summary>What one text asset shows. Null where it shows nothing against a rule.</summary>
    internal sealed class TextFacts
    {
        public int Terrains, Lights;
        public string InstancedTerrain, BakedLight, RealtimeGI, AlphaTestMaterial;
    }

    internal static Verdicts ForBuild(IEnumerable<string> scenes) => Evaluate(Gather(scenes));

    /// <summary>GraphicsSettings' keep flags under Shader Stripping › Lightmap Modes = Custom, as the settings file names them.</summary>
    internal static readonly string[] LightmapKeepFlags =
    {
        "m_LightmapKeepPlain", "m_LightmapKeepDirCombined", "m_LightmapKeepDynamicPlain", "m_LightmapKeepDynamicDirCombined",
        "m_LightmapKeepShadowMask", "m_LightmapKeepSubtractive",
    };

    /// <summary>
    /// Whether builds leave out every lightmap variant of every shader: Lightmap Modes = Custom (m_LightmapStripping 1) with no mode
    /// ticked (2026-12-11: the game bakes no lightmaps; probe volumes light it). False when a setting can't be read.
    /// </summary>
    internal static bool StripsEveryLightmapMode()
    {
        var settings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
        SerializedProperty mode = settings.FindProperty("m_LightmapStripping");
        return mode != null && mode.intValue == 1
               && LightmapKeepFlags.All(name => settings.FindProperty(name) is SerializedProperty flag && !flag.boolValue);
    }

    /// <summary>
    /// Why the build must stop, or null: Graphics settings leave out every lightmap mode while the lightmap guard (S2's) finds a lightmap,
    /// a Mixed or Baked light or Realtime GI in the build. Those would draw unlit by their bake with no error, so the build fails instead.
    /// </summary>
    internal static string LightmapModesProblem(bool stripsEveryLightmapMode, string lightmapsWhy) =>
        stripsEveryLightmapMode && lightmapsWhy != null
            ? "Project Settings › Graphics › Shader Stripping leaves out every lightmap mode (Lightmap Modes = Custom, none ticked), but "
              + $"this build uses them: {lightmapsWhy}. Tick the modes it needs there (or set Lightmap Modes back to Automatic), or make "
              + "the lights Realtime and clear the bake."
            : null;

    /// <summary>The scenes this build holds: Build Settings' (the active build profile's) enabled scenes, and any a script's build asked for.</summary>
    internal static IEnumerable<string> BuildScenes() => EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path)
        .Concat(TerrainVariantBuildScenes.Requested ?? Array.Empty<string>()).Where(path => !string.IsNullOrEmpty(path) && File.Exists(path))
        .Distinct();

    internal static Verdicts Evaluate(Inputs inputs)
    {
        var verdicts = new Verdicts { Scenes = inputs.Scenes.Count };
        var instancing = new List<string>();
        var lightmaps = new List<string>();
        var alphaTest = new List<string>();

        foreach (string path in inputs.Dependencies)
        {
            if (Path.GetFileName(path).StartsWith("Lightmap-", StringComparison.OrdinalIgnoreCase))
            {
                lightmaps.Add($"{path} is a baked lightmap in the build");
            }
        }

        foreach ((string path, IEnumerable<string> lines) in inputs.Text)
        {
            TextFacts facts = Scan(lines, inputs.TerrainShaderGuids);
            verdicts.TextAssets++;
            verdicts.Terrains += facts.Terrains;
            verdicts.Lights += facts.Lights;
            AddIf(instancing, path, facts.InstancedTerrain);
            AddIf(lightmaps, path, facts.BakedLight);
            AddIf(lightmaps, path, facts.RealtimeGI);
            AddIf(alphaTest, path, facts.AlphaTestMaterial);
        }

        foreach ((string path, bool holes) in inputs.TerrainData)
        {
            verdicts.TerrainDataAssets++;
            if (holes)
            {
                alphaTest.Add($"{path}: the terrain has holes");
            }
        }

        foreach ((string path, string source) in inputs.PlayerCode)
        {
            verdicts.Scripts++;
            string code = LineComment.Replace(source, string.Empty);
            AddIf(instancing, path, Found(code, DrawInstancedSet, "sets Terrain.drawInstanced to something other than false"));
            AddIf(alphaTest, path, Found(code, HolesSet, "makes terrain holes"));
        }

        verdicts.Instancing = Reason(instancing);
        verdicts.Lightmaps = Reason(lightmaps);
        verdicts.AlphaTest = Reason(alphaTest);
        verdicts.Irradiance = inputs.SurfaceCacheGIOnD3D11
            ? "GraphicsOptions.RayTracedLightDecision lets Surface Cache GI run on Direct3D 11, which would turn _SCREEN_SPACE_IRRADIANCE on there"
            : null;
        return verdicts;
    }

    /// <summary>
    /// One pass over a YAML asset: terrains drawn instanced, Mixed or Baked lights (their authored bake type, m_Lightmapping 1 or 2;
    /// Realtime is 4), Realtime GI switched on (Enlighten, DYNAMICLIGHTMAP_ON), and a material on a terrain shader with _ALPHATEST_ON.
    /// Prefab overrides count as the component's own values.
    /// </summary>
    internal static TextFacts Scan(IEnumerable<string> lines, ICollection<string> terrainShaderGuids)
    {
        var facts = new TextFacts();
        string document = null;
        string property = null;
        // Within one Material document: on a terrain shader, and naming _ALPHATEST_ON.
        bool terrainMaterial = false;
        bool alphaTest = false;
        int number = 0;
        foreach (string raw in lines)
        {
            number++;
            string line = raw.Trim();
            if (line.StartsWith("--- !u!", StringComparison.Ordinal))
            {
                MaterialEnds(facts, terrainMaterial, alphaTest, number);
                terrainMaterial = alphaTest = false;
                int end = line.IndexOf(' ', 7);
                document = end > 7 ? line.Substring(7, end - 7) : line.Substring(7);
                property = null;
                facts.Terrains += document == TerrainClass ? 1 : 0;
                facts.Lights += document == LightClass ? 1 : 0;
                continue;
            }

            if (document == TerrainClass && line == "m_DrawInstanced: 1")
            {
                facts.InstancedTerrain ??= $"line {number}: a terrain with m_DrawInstanced: 1";
            }
            else if (document == LightClass && (line == "m_Lightmapping: 1" || line == "m_Lightmapping: 2"))
            {
                facts.BakedLight ??= $"line {number}: a {(line.EndsWith("1") ? "Mixed" : "Baked")} light";
            }

            if (line == "m_EnableRealtimeLightmaps: 1")
            {
                facts.RealtimeGI ??= $"line {number}: Realtime GI on";
            }

            if (line.StartsWith("propertyPath: ", StringComparison.Ordinal))
            {
                property = line.Substring("propertyPath: ".Length);
            }
            else if (property != null && line.StartsWith("value: ", StringComparison.Ordinal))
            {
                string value = line.Substring("value: ".Length);
                if (property == "m_DrawInstanced" && value == "1")
                {
                    facts.InstancedTerrain ??= $"line {number}: a prefab override with m_DrawInstanced: 1";
                }
                else if (property == "m_Lightmapping" && (value == "1" || value == "2"))
                {
                    facts.BakedLight ??= $"line {number}: a prefab override making a light {(value == "1" ? "Mixed" : "Baked")}";
                }

                property = null;
            }

            if (document == MaterialClass)
            {
                terrainMaterial |= line.StartsWith("m_Shader:", StringComparison.Ordinal) && terrainShaderGuids.Any(guid => line.Contains(guid));
                alphaTest |= line.Contains("_ALPHATEST_ON");
            }
        }

        MaterialEnds(facts, terrainMaterial, alphaTest, number);
        return facts;
    }

    private static void MaterialEnds(TextFacts facts, bool terrainMaterial, bool alphaTest, int line)
    {
        if (terrainMaterial && alphaTest)
        {
            facts.AlphaTestMaterial ??= $"by line {line}: a terrain material with _ALPHATEST_ON among its keywords";
        }
    }

    /// <summary>Whether any sample of the terrain is a hole (GetHoles gives true for ground, false for a hole), read a band of rows at a time.</summary>
    internal static bool HasHoles(TerrainData data, int samplesPerRead = 1 << 20)
    {
        int size = data.holesResolution;
        int rows = Mathf.Max(1, samplesPerRead / Mathf.Max(1, size));
        for (int y = 0; y < size; y += rows)
        {
            bool[,] ground = data.GetHoles(0, y, size, Mathf.Min(rows, size - y));
            foreach (bool solid in ground)
            {
                if (!solid)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The build's inputs, read from the project: nothing is opened in the Editor's scenes.</summary>
    internal static Inputs Gather(IEnumerable<string> scenes)
    {
        var inputs = new Inputs();
        inputs.Scenes.AddRange(scenes);
        // Everything in a Resources folder ships (and what it references), whether or not a scene uses it.
        IEnumerable<string> resources = AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith("Assets/", StringComparison.Ordinal)
            && path.Contains("/Resources/") && !path.Contains("/Editor/") && File.Exists(path));
        string[] roots = inputs.Scenes.Concat(resources).Distinct().ToArray();
        inputs.Dependencies.AddRange(AssetDatabase.GetDependencies(roots, true));

        foreach (string name in TerrainVariantStripper.Shaders)
        {
            Shader shader = Shader.Find(name);
            string guid = shader != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(shader)) : null;
            if (!string.IsNullOrEmpty(guid))
            {
                inputs.TerrainShaderGuids.Add(guid);
            }
        }

        foreach (string path in inputs.Dependencies)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".unity" || extension == ".prefab" || extension == ".lighting" || extension == ".mat")
            {
                // A package's assets ("Packages/...") live elsewhere on disk (Library/PackageCache).
                string file = FileUtil.GetPhysicalPath(path);
                if (File.Exists(file))
                {
                    inputs.Text.Add((path, File.ReadLines(file)));
                }
            }
            else if (extension == ".asset" && AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(TerrainData))
            {
                var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
                if (data != null)
                {
                    inputs.TerrainData.Add((path, HasHoles(data)));
                }
            }
        }

        var seen = new HashSet<string>();
        string project = Path.GetFullPath(".").Replace('\\', '/').TrimEnd('/') + "/";
        foreach (UnityEditor.Compilation.Assembly assembly in CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies))
        {
            foreach (string file in assembly.sourceFiles)
            {
                string path = file.Replace('\\', '/');
                if (Path.IsPathRooted(path) && path.StartsWith(project, StringComparison.OrdinalIgnoreCase))
                {
                    path = path.Substring(project.Length);
                }

                if (path.StartsWith("Assets/", StringComparison.Ordinal) && seen.Add(path) && File.Exists(path))
                {
                    inputs.PlayerCode.Add((path, File.ReadAllText(path)));
                }
            }
        }

        // Its own decision, asked with everything else in its favour: only the graphics API can hold it back.
        inputs.SurfaceCacheGIOnD3D11 = GraphicsOptions.RayTracedLightDecision(true, GraphicsDeviceType.Direct3D11, true, true, true, true, out _);
        return inputs;
    }

    private static string Found(string code, Regex pattern, string what)
    {
        Match match = pattern.Match(code);
        if (!match.Success)
        {
            return null;
        }

        int line = 1;
        for (int i = 0; i < match.Index; i++)
        {
            line += code[i] == '\n' ? 1 : 0;
        }

        return $"line {line} {what}";
    }

    private static void AddIf(List<string> reasons, string path, string fact)
    {
        if (fact != null)
        {
            reasons.Add($"{path} {fact}");
        }
    }

    private static string Reason(List<string> reasons) => reasons.Count == 0
        ? null
        : string.Join("; ", reasons.Take(3)) + (reasons.Count > 3 ? $" (and {reasons.Count - 3} more)" : string.Empty);
}
