using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor.Rendering;
using UnityEngine;
using Inputs = TerrainVariantGuards.Inputs;
using Keys = TerrainVariantStripper.Keys;
using Rule = TerrainVariantStripper.Rule;
using Verdicts = TerrainVariantGuards.Verdicts;

/// <summary>
/// TerrainVariantStripper (Docs/TerrainShaderVariants_2026-12-10.md §3a, §6B): its rules touch only the three terrain shaders and never
/// their Meta pass, S1 only their ForwardLit pass, each guard turns its rule off when given a bad case (and leaves it on when given a clean
/// one), and the guards read the real build rather than nothing. A scan that matches nothing passes for ever (Docs/BugPatterns.md, sixth round), so every test counts
/// what it checked.
/// </summary>
public sealed class TerrainVariantStripperTests
{
    // Stands for a terrain shader's asset GUID in the made-up inputs.
    private const string TerrainGuid = "0123456789abcdef0123456789abcdef";

    private static readonly ShaderCompilerPlatform[] Platforms =
        { ShaderCompilerPlatform.D3D11, ShaderCompilerPlatform.D3D12, ShaderCompilerPlatform.Vulkan };

    // The three shaders' pass names (World has them all; Add has ForwardLit and GBuffer); Meta is never stripped.
    private static readonly string[] Passes = { "ForwardLit", "GBuffer", "ShadowCaster", "DepthOnly", "DepthNormals", "Meta" };

    // Where S1 must keep INSTANCING_ON: a development player drew a World variant whose only keyword is INSTANCING_ON in one of the shadow
    // or depth passes (or Meta), and no guard can see what drew it. Also passes the three don't have, and no name at all.
    private static readonly string[] InstancingKeptPasses =
        { "ShadowCaster", "DepthOnly", "DepthNormals", "GBuffer", "Meta", "SceneSelectionPass", "forwardlit", "", null };

    [Test]
    public void TheThreeShaders_ResolveByName_AndDeclareTheKeywordsTheRulesRead()
    {
        // The keywords that cost variants today (the plan's factors): one renamed by the generator would leave its rule reading nothing.
        var wanted = new Dictionary<string, string[]>
        {
            [TerrainVariantStripper.WorldShader] = new[] { "INSTANCING_ON", "LIGHTMAP_ON", "DIRLIGHTMAP_COMBINED", "_ALPHATEST_ON", "_SCREEN_SPACE_IRRADIANCE" },
            [TerrainVariantStripper.AddShader] = new[] { "INSTANCING_ON", "LIGHTMAP_ON", "DIRLIGHTMAP_COMBINED", "_ALPHATEST_ON" },
            [TerrainVariantStripper.BaseShader] = new[] { "INSTANCING_ON", "LIGHTMAP_ON", "DIRLIGHTMAP_COMBINED", "_ALPHATEST_ON" },
        };
        CollectionAssert.AreEquivalent(wanted.Keys, TerrainVariantStripper.Shaders);
        string[] ruleKeywords = TerrainVariantStripper.Keywords.Select(keyword => keyword.name).ToArray();

        int found = 0;
        foreach (KeyValuePair<string, string[]> shaderKeywords in wanted)
        {
            Shader shader = Shader.Find(shaderKeywords.Key);
            Assert.IsNotNull(shader, shaderKeywords.Key + " doesn't resolve: the stripper matches it by this exact name");
            foreach (string keyword in shaderKeywords.Value)
            {
                CollectionAssert.Contains(ruleKeywords, keyword);
                Assert.IsTrue(shader.keywordSpace.FindKeyword(keyword).isValid, $"{shader.name} no longer declares {keyword}");
                found++;
            }
        }

        Assert.AreEqual(13, found);
    }

    [Test]
    public void TheRuntimeBranches_StayBranches_AndNoTerrainShaderBorrowsAUrpPass()
    {
        // Stage 2 (2026-12-11): these run as branches inside one variant. Back as variants, the soft-shadow set alone multiplies the lit
        // passes by five; and a UsePass of URP's terrain shader put all of TerrainLit (18 MB) in every build.
        string[] branches =
        {
            "FOG_LINEAR", "FOG_EXP", "FOG_EXP2", "_SCREEN_SPACE_OCCLUSION", "_LIGHT_COOKIES",
            "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "_SHADOWS_SOFT_MEDIUM", "_SHADOWS_SOFT_HIGH",
        };
        foreach (string name in TerrainVariantStripper.Shaders)
        {
            Shader shader = Shader.Find(name);
            Assert.IsNotNull(shader, name);
            foreach (string keyword in branches)
            {
                UnityEngine.Rendering.LocalKeyword local = shader.keywordSpace.FindKeyword(keyword);
                Assert.IsTrue(local.isValid, $"{name} no longer declares {keyword}");
                Assert.IsTrue(local.isDynamic, $"{name} compiles {keyword} as variants again");
            }

            string source = System.IO.File.ReadAllText(UnityEditor.AssetDatabase.GetAssetPath(shader));
            // Any URP shader, its hidden ones too ("Hidden/Universal Render Pipeline/...").
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(source, @"UsePass\s+""[^""]*Universal Render Pipeline/"),
                $"{name} borrows a pass from a URP shader");
            // The lit and the far (Base) shaders draw the Scene view's selection outline with a pass of their own: dropping the copied
            // one would lose the outline on far terrain without a word.
            if (name != TerrainVariantStripper.AddShader)
            {
                StringAssert.Contains("Name \"SceneSelectionPass\"", source, $"{name} lost its Scene view selection pass");
            }
        }
    }

    [Test]
    public void TheRules_NeverTouchAnotherShader()
    {
        string[] others =
        {
            "Universal Render Pipeline/Terrain/Lit", "Hidden/Universal Render Pipeline/Terrain/Lit (Add Pass)",
            "Hidden/Universal Render Pipeline/Terrain/Lit (Base Pass)", SeeThroughVariantStripper.ShaderName, "Universal Render Pipeline/Lit",
            "Safe Haven/Terrain (World) ", "safe haven/terrain (world)", "Safe Haven/Terrain", "Hidden/Safe Haven/Terrain/Add 2",
            "Hidden/Safe Haven/Terrain/Basemap", "", null,
        };
        int checks = 0, controls = 0;
        foreach (ShaderCompilerPlatform platform in Platforms)
        {
            foreach (string pass in Passes)
            {
                bool meta = pass == "Meta";
                for (int mask = 0; mask < 256; mask++)
                {
                    foreach (string name in others)
                    {
                        Assert.AreEqual(Rule.None, TerrainVariantStripper.RuleFor(name, pass, meta, platform, (Keys)mask, Rule.All), $"{name} {pass}");
                        checks++;
                    }

                    // The control: the same inputs do strip the three, so this loop could have failed.
                    foreach (string name in TerrainVariantStripper.Shaders)
                    {
                        controls += TerrainVariantStripper.RuleFor(name, pass, meta, platform, (Keys)mask, Rule.All) != Rule.None ? 1 : 0;
                    }
                }
            }
        }

        Assert.AreEqual(Platforms.Length * Passes.Length * 256 * others.Length, checks);
        Assert.Greater(controls, 0);
    }

    [TestCase((int)Keys.Instancing, (int)Rule.Instancing)]
    [TestCase((int)Keys.Lightmap, (int)Rule.Lightmaps)]
    [TestCase((int)Keys.DirectionalLightmap, (int)Rule.Lightmaps)]
    [TestCase((int)Keys.ShadowMask, (int)Rule.Lightmaps)]
    [TestCase((int)Keys.ShadowMixing, (int)Rule.Lightmaps)]
    [TestCase((int)Keys.DynamicLightmap, (int)Rule.Lightmaps)]
    [TestCase((int)Keys.AlphaTest, (int)Rule.AlphaTest)]
    public void EachKeyword_IsLeftOutByItsRule_InItsPasses_OnEveryApi(int keyBit, int ruleBit)
    {
        // Ints: NUnit runs only public tests, and the enums are internal to the Editor assembly.
        var key = (Keys)keyBit;
        var rule = (Rule)ruleBit;
        int stripped = 0, kept = 0;
        foreach (string shader in TerrainVariantStripper.Shaders)
        {
            foreach (ShaderCompilerPlatform platform in Platforms)
            {
                foreach (string pass in Passes)
                {
                    // S2 and S3 in every pass but Meta; S1 in ForwardLit only.
                    bool strips = pass != "Meta" && (rule != Rule.Instancing || pass == TerrainVariantStripper.ForwardPass);
                    string where = $"{shader} {pass} {platform}";
                    Assert.AreEqual(strips ? rule : Rule.None, TerrainVariantStripper.RuleFor(shader, pass, false, platform, key, Rule.All), where);
                    Assert.AreEqual(Rule.None, TerrainVariantStripper.RuleFor(shader, pass, true, platform, key, Rule.All),
                        where + ": a Meta pass type stays whole");
                    Assert.AreEqual(Rule.None, TerrainVariantStripper.RuleFor(shader, pass, false, platform, key, Rule.All & ~rule),
                        where + ": its guard turned it off");
                    Assert.AreEqual(Rule.None, TerrainVariantStripper.RuleFor(shader, pass, false, platform, Keys.None, Rule.All),
                        where + ": none of its keywords on");
                    stripped += strips ? 1 : 0;
                    kept += strips ? 0 : 1;
                }
            }
        }

        int perShaderAndApi = rule == Rule.Instancing ? 1 : Passes.Length - 1;
        Assert.AreEqual(TerrainVariantStripper.Shaders.Length * Platforms.Length * perShaderAndApi, stripped);
        Assert.AreEqual(TerrainVariantStripper.Shaders.Length * Platforms.Length * Passes.Length, stripped + kept);
    }

    [Test]
    public void Instancing_IsKeptOutsideForwardLit_LikeThePlayerDrawnWarmupVariant()
    {
        int kept = 0, controls = 0;
        foreach (string shader in TerrainVariantStripper.Shaders)
        {
            foreach (ShaderCompilerPlatform platform in Platforms)
            {
                foreach (string pass in InstancingKeptPasses)
                {
                    bool meta = pass == "Meta";
                    // The warm-up's bare World entry: INSTANCING_ON and nothing else.
                    Assert.AreEqual(Rule.None, TerrainVariantStripper.RuleFor(shader, pass, meta, platform, Keys.Instancing, Rule.All),
                        $"{shader} {pass ?? "null"} {platform}");
                    kept++;
                }

                // Other rules still take an instanced shadow variant they cover; and the control: ForwardLit does lose it.
                Assert.AreEqual(Rule.AlphaTest,
                    TerrainVariantStripper.RuleFor(shader, "ShadowCaster", false, platform, Keys.Instancing | Keys.AlphaTest, Rule.All));
                Assert.AreEqual(Rule.Instancing,
                    TerrainVariantStripper.RuleFor(shader, TerrainVariantStripper.ForwardPass, false, platform, Keys.Instancing, Rule.All));
                controls++;
            }
        }

        Assert.AreEqual(TerrainVariantStripper.Shaders.Length * Platforms.Length * InstancingKeptPasses.Length, kept);
        Assert.AreEqual(TerrainVariantStripper.Shaders.Length * Platforms.Length, controls);
    }

    [Test]
    public void ScreenSpaceIrradiance_IsLeftOutOnlyOnD3D11_AndOnlyInTheWorldShader()
    {
        const string forward = TerrainVariantStripper.ForwardPass;
        var cases = new List<(string shader, ShaderCompilerPlatform platform, string pass, Rule active, Rule expected)>
        {
            (TerrainVariantStripper.WorldShader, ShaderCompilerPlatform.D3D11, forward, Rule.All, Rule.IrradianceOnD3D11),
            (TerrainVariantStripper.WorldShader, ShaderCompilerPlatform.D3D11, "GBuffer", Rule.All, Rule.IrradianceOnD3D11),
            (TerrainVariantStripper.WorldShader, ShaderCompilerPlatform.D3D12, forward, Rule.All, Rule.None),
            (TerrainVariantStripper.WorldShader, ShaderCompilerPlatform.Vulkan, forward, Rule.All, Rule.None),
            (TerrainVariantStripper.WorldShader, ShaderCompilerPlatform.XboxOneD3D11, forward, Rule.All, Rule.None),
            (TerrainVariantStripper.WorldShader, ShaderCompilerPlatform.D3D11, "Meta", Rule.All, Rule.None),
            (TerrainVariantStripper.WorldShader, ShaderCompilerPlatform.D3D11, forward, Rule.All & ~Rule.IrradianceOnD3D11, Rule.None),
            (TerrainVariantStripper.AddShader, ShaderCompilerPlatform.D3D11, forward, Rule.All, Rule.None),
            (TerrainVariantStripper.BaseShader, ShaderCompilerPlatform.D3D11, forward, Rule.All, Rule.None),
        };
        foreach ((string shader, ShaderCompilerPlatform platform, string pass, Rule active, Rule expected) in cases)
        {
            Assert.AreEqual(expected, TerrainVariantStripper.RuleFor(shader, pass, pass == "Meta", platform, Keys.Irradiance, active),
                $"{shader} {platform} {pass}");
        }

        Assert.AreNotEqual(ShaderCompilerPlatform.D3D11, ShaderCompilerPlatform.D3D12);
        Assert.AreEqual(9, cases.Count);
    }

    [Test]
    public void CleanInputs_KeepEveryRuleOn_AndAreAllRead()
    {
        Verdicts verdicts = TerrainVariantGuards.Evaluate(Clean());
        Assert.AreEqual(Rule.All, verdicts.Clear, $"{verdicts.Instancing} | {verdicts.Lightmaps} | {verdicts.AlphaTest} | {verdicts.Irradiance}");
        Assert.AreEqual(1, verdicts.Scenes);
        Assert.AreEqual(4, verdicts.TextAssets);
        Assert.AreEqual(1, verdicts.Terrains);
        Assert.AreEqual(1, verdicts.Lights);
        Assert.AreEqual(1, verdicts.TerrainDataAssets);
        Assert.AreEqual(1, verdicts.Scripts);
    }

    [Test]
    public void InstancingGuard_TurnsS1Off_ForAnInstancedTerrain_AnOverride_OrCode()
    {
        var bad = new List<(string what, System.Action<Inputs> plant)>
        {
            ("a scene terrain drawn instanced", inputs => inputs.Text.Add(("Assets/Bad.unity", Terrain(1)))),
            ("a prefab override", inputs => inputs.Text.Add(("Assets/Bad.prefab", Override("m_DrawInstanced", "1")))),
            ("code turning it on", inputs => inputs.PlayerCode.Add(("Assets/Bad.cs", "class A { void F(UnityEngine.Terrain t) { t.drawInstanced = true; } }"))),
            ("code setting it from a value", inputs => inputs.PlayerCode.Add(("Assets/Bad.cs", "class A { void F(UnityEngine.Terrain t, bool on) { t.drawInstanced=on; } }"))),
        };
        Assert.AreEqual(4, TurnsOnlyItsRuleOff(bad, Rule.Instancing));
    }

    [Test]
    public void LightmapGuard_TurnsS2Off_ForALightmap_AMixedOrBakedLight_OrRealtimeGI()
    {
        var bad = new List<(string what, System.Action<Inputs> plant)>
        {
            ("a lightmap among the dependencies", inputs => inputs.Dependencies.Add("Assets/Scenes/Haven/Lightmap-0_comp_light.exr")),
            ("a Mixed prefab light", inputs => inputs.Text.Add(("Assets/Bad.prefab", Light(1)))),
            ("a Baked scene light", inputs => inputs.Text.Add(("Assets/Bad.unity", Light(2)))),
            ("an override making a light Mixed", inputs => inputs.Text.Add(("Assets/Bad.unity", Override("m_Lightmapping", "1")))),
            ("Realtime GI in lighting settings", inputs => inputs.Text.Add(("Assets/Bad.lighting", new[]
            {
                "--- !u!850595691 &4890085278179872738", "LightingSettings:", "  m_EnableBakedLightmaps: 1", "  m_EnableRealtimeLightmaps: 1",
            }))),
        };
        Assert.AreEqual(5, TurnsOnlyItsRuleOff(bad, Rule.Lightmaps));
    }

    [Test]
    public void ABuildWithLightmaps_Stops_OnlyWhenGraphicsSettingsLeaveOutEveryLightmapMode()
    {
        Inputs baked = Clean();
        baked.Text.Add(("Assets/Bad.unity", Light(2)));
        string why = TerrainVariantGuards.Evaluate(baked).Lightmaps;
        Assert.IsNotNull(why);

        string problem = TerrainVariantGuards.LightmapModesProblem(true, why);
        StringAssert.Contains("Assets/Bad.unity", problem, "the build's error names what needs the lightmaps");
        StringAssert.Contains("Lightmap Modes", problem, "and the setting to change");
        Assert.IsNull(TerrainVariantGuards.LightmapModesProblem(false, why), "Automatic or a ticked mode: Unity keeps what it needs");
        Assert.IsNull(TerrainVariantGuards.LightmapModesProblem(true, TerrainVariantGuards.Evaluate(Clean()).Lightmaps),
            "no lightmaps: nothing to stop");
    }

    [Test]
    public void TheLightmapModeSettings_AreReadable()
    {
        // A Unity version that renames them would leave StripsEveryLightmapMode false, and the build guard silent.
        var settings = new UnityEditor.SerializedObject(UnityEngine.Rendering.GraphicsSettings.GetGraphicsSettings());
        Assert.IsNotNull(settings.FindProperty("m_LightmapStripping"));
        foreach (string flag in TerrainVariantGuards.LightmapKeepFlags)
        {
            Assert.IsNotNull(settings.FindProperty(flag), flag);
        }
    }

    [Test]
    public void AlphaTestGuard_TurnsS3Off_ForHoles_AnAlphaTestedTerrainMaterial_OrCode()
    {
        // Each of Unity 6.7's ways to write holes, on the CPU and the GPU (UnityEngine.TerrainModule.xml).
        var bad = new List<(string what, System.Action<Inputs> plant)>
        {
            ("a terrain with holes", inputs => inputs.TerrainData.Add(("Assets/Bad.asset", true))),
            ("a terrain material with _ALPHATEST_ON", inputs => inputs.Text.Add(("Assets/Bad.mat", Material(TerrainGuid, "_ALPHATEST_ON")))),
            ("SetHoles", PlayerCode("d.SetHoles(0, 0, new bool[1, 1]);")),
            ("SetHolesDelayLOD", PlayerCode("d.SetHolesDelayLOD (0, 0, h);")),
            ("TerrainPaintUtility.EndPaintHoles", PlayerCode("TerrainPaintUtility.EndPaintHoles(context, \"Dig\");")),
            ("PaintContext.ScatterHoles", PlayerCode("context.ScatterHoles(\"Dig\");")),
            ("a GPU copy into the holes texture", PlayerCode("d.CopyActiveRenderTextureToTexture(UnityEngine.TerrainData.HolesTextureName, 0, r, p, false);")),
            ("the holes texture's name written out", PlayerCode("d.SyncTexture( \"holes\");")),
        };
        Assert.AreEqual(8, TurnsOnlyItsRuleOff(bad, Rule.AlphaTest));
    }

    [Test]
    public void IrradianceGuard_TurnsS4Off_WhenSurfaceCacheGIMayRunOnD3D11()
    {
        var bad = new List<(string what, System.Action<Inputs> plant)> { ("SCGI allowed on DX11", inputs => inputs.SurfaceCacheGIOnD3D11 = true) };
        Assert.AreEqual(1, TurnsOnlyItsRuleOff(bad, Rule.IrradianceOnD3D11));
    }

    [Test]
    public void TheHolesCheck_ReadsARealTerrain_BandByBand()
    {
        var data = new TerrainData { heightmapResolution = 33 };
        try
        {
            int size = data.holesResolution;
            Assert.AreEqual(32, size);
            Assert.IsFalse(TerrainVariantGuards.HasHoles(data), "a new terrain has no holes");
            Assert.IsFalse(TerrainVariantGuards.HasHoles(data, 64), "nor read two rows at a time");
            data.SetHoles(size - 2, size - 1, new bool[1, 1]); // false is a hole: one, in the last row read
            Assert.IsTrue(TerrainVariantGuards.HasHoles(data));
            Assert.IsTrue(TerrainVariantGuards.HasHoles(data, 64), "found in the last band");
        }
        finally
        {
            Object.DestroyImmediate(data);
        }
    }

    [Test]
    public void TheGuards_ReadTheRealBuild()
    {
        string[] scenes = TerrainVariantGuards.BuildScenes().ToArray();
        Assert.Greater(scenes.Length, 0, "no build scenes");
        Inputs inputs = TerrainVariantGuards.Gather(scenes);
        Assert.AreEqual(3, inputs.TerrainShaderGuids.Count, "the three terrain shaders' GUIDs (their materials are told by them)");
        Verdicts verdicts = TerrainVariantGuards.Evaluate(inputs);
        Debug.Log($"[TerrainVariantStripperTests] guards read {verdicts.Read}; clear: {verdicts.Clear}");
        Assert.AreEqual(scenes.Length, verdicts.Scenes);
        Assert.GreaterOrEqual(verdicts.TextAssets, scenes.Length, "every build scene is read as text");
        Assert.Greater(verdicts.Terrains, 0, "the build's scenes hold terrains: a scan that finds none reads nothing");
        Assert.Greater(verdicts.Lights, 0, "the build's scenes hold lights");
        Assert.Greater(verdicts.TerrainDataAssets, 0, "the build's TerrainData");
        Assert.Greater(verdicts.Scripts, 100, "the player scripts");
    }

    // A player script whose one method runs the given statement.
    private static System.Action<Inputs> PlayerCode(string statement) =>
        inputs => inputs.PlayerCode.Add(("Assets/Bad.cs", $"class A\n{{\n    void F(UnityEngine.TerrainData d)\n    {{\n        {statement}\n    }}\n}}\n"));

    // Plants each bad case in clean inputs, one at a time: the guard turns its rule off and says why, the other rules stay on.
    private static int TurnsOnlyItsRuleOff(List<(string what, System.Action<Inputs> plant)> bad, Rule rule)
    {
        int turnedOff = 0;
        foreach ((string what, System.Action<Inputs> plant) in bad)
        {
            Inputs inputs = Clean();
            plant(inputs);
            Verdicts verdicts = TerrainVariantGuards.Evaluate(inputs);
            Assert.AreEqual(Rule.All & ~rule, verdicts.Clear, what);
            string why = verdicts.Why(rule);
            Assert.IsNotNull(why, what);
            StringAssert.Contains(rule == Rule.IrradianceOnD3D11 ? "GraphicsOptions" : "Assets/", why, what + ": says where");
            turnedOff++;
        }

        return turnedOff;
    }

    // A build that keeps every rule: a non-instanced terrain, a Realtime light, Realtime GI off, an override that keeps instancing off,
    // a terrain material without alpha test, no holes, code that turns instancing off and only compares it, reads holes and copies into the
    // splat maps (not the holes), and a commented-out line.
    private static Inputs Clean()
    {
        var inputs = new Inputs { SurfaceCacheGIOnD3D11 = false };
        inputs.Scenes.Add("Assets/Clean.unity");
        inputs.Dependencies.AddRange(new[] { "Assets/Clean.unity", "Assets/Ground.png", "Assets/Clean/LightingData.asset", "Assets/Clean.mat" });
        inputs.TerrainShaderGuids.Add(TerrainGuid);
        inputs.Text.Add(("Assets/Clean.unity", Terrain(0).Concat(Light(4)).Concat(new[]
        {
            "--- !u!157 &3", "LightmapSettings:", "  m_GISettings:", "    m_EnableBakedLightmaps: 1", "    m_EnableRealtimeLightmaps: 0",
        }).ToArray()));
        inputs.Text.Add(("Assets/Clean.prefab", Override("m_DrawInstanced", "0")));
        inputs.Text.Add(("Assets/Clean.mat", Material(TerrainGuid, "_NORMALMAP")));
        inputs.Text.Add(("Assets/Other.mat", Material("fedcba9876543210fedcba9876543210", "_ALPHATEST_ON")));
        inputs.TerrainData.Add(("Assets/Clean.asset", false));
        inputs.PlayerCode.Add(("Assets/Clean.cs", "class A\n{\n    void F(UnityEngine.Terrain t)\n    {\n        t.drawInstanced = false;\n"
                                                    + "        if (t.drawInstanced == true) { }\n        bool[,] h = t.terrainData.GetHoles(0, 0, 1, 1);\n"
                                                    + "        t.terrainData.CopyActiveRenderTextureToTexture(UnityEngine.TerrainData.AlphamapTextureName, 0, r, p, false);\n"
                                                    + "        t.terrainData.SyncTexture(\"alphamap\");\n"
                                                    + "        // t.drawInstanced = true; d.SetHoles(0, 0, h); c.ScatterHoles(\"Dig\");\n    }\n}\n"));
        return inputs;
    }

    private static string[] Terrain(int drawInstanced) => new[]
    {
        "--- !u!218 &470310757", "Terrain:", "  m_Enabled: 1", "  m_DrawHeightmap: 1", $"  m_DrawInstanced: {drawInstanced}", "  m_DrawTreesAndFoliage: 1",
    };

    private static string[] Light(int bakeType) => new[]
    {
        "--- !u!108 &410087040", "Light:", "  m_Type: 1", $"  m_Lightmapping: {bakeType}", "  m_BakingOutput:", "    lightmapBakeMode:",
        "      lightmapBakeType: 4",
    };

    private static string[] Override(string property, string value) => new[]
    {
        "--- !u!1001 &900", "PrefabInstance:", "  m_Modification:", "    m_Modifications:", "    - target: {fileID: 1, guid: abc, type: 3}",
        $"      propertyPath: {property}", $"      value: {value}", "      objectReference: {fileID: 0}",
        "    - target: {fileID: 1, guid: abc, type: 3}", "      propertyPath: m_Name", "      value: 1",
    };

    private static string[] Material(string shaderGuid, string keyword) => new[]
    {
        "--- !u!21 &2100000", "Material:", "  m_Name: Ground", $"  m_Shader: {{fileID: 4800000, guid: {shaderGuid}, type: 3}}", "  m_ValidKeywords:",
        $"  - {keyword}",
    };
}
