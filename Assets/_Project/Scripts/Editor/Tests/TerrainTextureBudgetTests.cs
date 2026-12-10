using System;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

/// <summary>
/// The World terrain's one-pass variant (all painted layers, the Haven and the prologue) must bind no more than the 64 textures a
/// D3D11 device takes. Over it, the build warns once ("uses 66 texture parameters, more than the 64 supported") and the textures
/// past the limit go unbound: the terrain went grey once (2026-11-14) and drew over the limit in the Haven's normal light
/// (2026-11-24: the sun's cookie, reflection probe blending and screen-space irradiance). Counted in the compiled D3D11 code with
/// every feature the game turns on together (GenerateWorldTerrainShader.py leaves the probe volumes and blending out of it).
/// </summary>
public sealed class TerrainTextureBudgetTests
{
    private const int Limit = 64;

    // The features on while the Haven renders on PC (checked live: the sun's cookie, Forward+, screen-space irradiance and
    // occlusion; decals are screen-space, not DBuffer), on the all-layers variant as the Haven's terrain material sets it.
    private static readonly string[] Live =
    {
        "_WORLD_ALL_LAYERS", "_TERRAIN_BLEND_HEIGHT", "_NORMALMAP", "_MASKMAP", "_TERRAIN_INSTANCED_PERPIXEL_NORMAL", "INSTANCING_ON",
        "_MAIN_LIGHT_SHADOWS_CASCADE", "_CLUSTER_LIGHT_LOOP", "_ADDITIONAL_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_SCREEN_SPACE_OCCLUSION",
        "_LIGHT_COOKIES", "_REFLECTION_PROBE_BLENDING", "_REFLECTION_PROBE_BOX_PROJECTION", "_SCREEN_SPACE_IRRADIANCE",
        "PROBE_VOLUMES_L1",
    };

    [Test]
    public void TheAllLayersTerrain_BindsNoMoreThan64Textures_WithEverythingTheGameTurnsOn()
    {
        Shader shader = Shader.Find("Safe Haven/Terrain (World)");
        Assert.IsNotNull(shader, "the World terrain shader");
        ShaderData.Subshader subshader = ShaderUtil.GetShaderData(shader).GetSerializedSubshader(0);
        ShaderData.Pass forward = null;
        for (int i = 0; i < subshader.PassCount; i++)
        {
            if (subshader.GetPass(i).Name == "ForwardLit")
            {
                forward = subshader.GetPass(i);
            }
        }

        Assert.IsNotNull(forward, "its forward pass");
        int plain = Textures(forward, new[] { "_WORLD_ALL_LAYERS", "_NORMALMAP", "_MASKMAP" });
        Assert.Greater(plain, 40, "canary: the count reads the compiled code (14 layers of three maps alone are 42)");
        int live = Textures(forward, Live);
        Assert.LessOrEqual(live, Limit, $"the Haven's terrain binds {live} textures with the game's lighting on; past {Limit} D3D11 " +
            "leaves the rest unbound. Free some in GenerateWorldTerrainShader.py (leave a feature out of _WORLD_ALL_LAYERS, as the " +
            "probe volumes and probe blending are) before adding one.");

        // A variant the build keeps and warms though the game never draws it warns as well (2026-11-29: screen-space shadows, 65):
        // every shadow variant the pass declares stays inside the limit.
        string[] screenShadows = System.Array.ConvertAll(Live, keyword => keyword == "_MAIN_LIGHT_SHADOWS_CASCADE" ? "_MAIN_LIGHT_SHADOWS_SCREEN" : keyword);
        int screen = Textures(forward, screenShadows);
        Assert.LessOrEqual(screen, Limit, $"with screen-space shadows the Haven's terrain binds {screen} textures: leave the keyword out " +
            "in GenerateWorldTerrainShader.py, as no renderer of the game makes them.");

        // URP 17.7 put volumetric fog and pre-exposure in the pass (2026-12-10). Volumetric fog still fits.
        int fog = Textures(forward, Append(Live, "_VOLUMETRIC_FOG"));
        Assert.LessOrEqual(fog, Limit, $"with URP's volumetric fog the Haven's terrain binds {fog} textures: free one in " +
            "GenerateWorldTerrainShader.py before the fog is used.");

        // Pre-exposure needs one more texture (65 on 2026-12-10). The build strips that variant while URP's Exposure setting is
        // off, so turning it on would leave the Haven's terrain past the limit without an error.
        int exposed = Textures(forward, Append(Live, "_EXPOSURE"));
        Assert.Greater(exposed, live, "canary: pre-exposure reads its multiplier from a texture");
        bool exposureOn = UnityEngine.Rendering.GraphicsSettings.TryGetRenderPipelineSettings<UnityEngine.Rendering.Universal.URPExposureSettings>(
            out var exposure) && exposure.UseExposure;
        Assert.IsTrue(!exposureOn || exposed <= Limit, $"URP's Exposure setting is on and the Haven's terrain then binds {exposed} " +
            "textures: free one in GenerateWorldTerrainShader.py, or turn Exposure off in the URP global settings.");
    }

    private static string[] Append(string[] keywords, string extra)
    {
        var result = new string[keywords.Length + 1];
        keywords.CopyTo(result, 0);
        result[keywords.Length] = extra;
        return result;
    }

    // The one pass reads at most 14 painted layers; one more and TerrainSurface draws the whole terrain four layers a pass, each
    // tessellated again (2026-12-05: the stream pass's 50 cells of Haven Mossy Ground made the Haven's 15th).
    [TestCase("Assets/_Project/Art/Terrain/SafeHaven/Haven World Terrain.asset")]
    [TestCase("Assets/_Project/Data/Prologue/Vegetation/Prologue Forest Terrain.asset")]
    public void TheWorldTerrain_PaintsNoMoreLayersThanOnePassReads(string path)
    {
        TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
        Assert.IsNotNull(data, path);
        bool[] painted = TerrainSurface.PaintedLayers(data);
        var names = new System.Collections.Generic.List<string>();
        for (int i = 0; i < painted.Length; i++)
        {
            if (painted[i])
            {
                names.Add(data.terrainLayers[i] != null ? data.terrainLayers[i].name : "(missing)");
            }
        }

        Assert.Greater(names.Count, 4, "canary: the count reads the control maps (this terrain paints well over four layers)");
        Assert.LessOrEqual(names.Count, TerrainSurface.MaxSinglePassLayers, $"{data.name} paints {names.Count} layers " +
            $"({string.Join(", ", names)}): past {TerrainSurface.MaxSinglePassLayers} it is drawn four layers a pass. Fold the " +
            "least-used layer's paint into a neighbour.");
    }

    private static int Textures(ShaderData.Pass pass, string[] keywords)
    {
        ShaderData.VariantCompileInfo compiled = pass.CompileVariant(ShaderType.Fragment, keywords, ShaderCompilerPlatform.D3D,
            BuildTarget.StandaloneWindows64);
        Assert.IsTrue(compiled.Success, "the variant compiles: " + (compiled.Messages.Length > 0 ? compiled.Messages[0].message : ""));
        return DeclaredTextures(compiled.ShaderData);
    }

    /// <summary>
    /// Textures a D3D11 program declares: Unity's blob holds a DXBC container (its reflection stripped); in its SHEX chunk each
    /// dcl_resource (opcode 88) declares one texture register.
    /// </summary>
    private static int DeclaredTextures(byte[] bytes)
    {
        int dxbc = -1;
        for (int i = 0; i + 4 < bytes.Length && dxbc < 0; i++)
        {
            if (bytes[i] == 'D' && bytes[i + 1] == 'X' && bytes[i + 2] == 'B' && bytes[i + 3] == 'C')
            {
                dxbc = i;
            }
        }

        Assert.GreaterOrEqual(dxbc, 0, "a DXBC container in the compiled variant");
        int chunks = BitConverter.ToInt32(bytes, dxbc + 28);
        for (int c = 0; c < chunks; c++)
        {
            int at = dxbc + BitConverter.ToInt32(bytes, dxbc + 32 + c * 4);
            string tag = System.Text.Encoding.ASCII.GetString(bytes, at, 4);
            if (tag != "SHEX" && tag != "SHDR")
            {
                continue;
            }

            int end = at + 8 + BitConverter.ToInt32(bytes, at + 4);
            int textures = 0;
            // Past the version and length tokens: each instruction's opcode is in bits 0-10 and its length in dwords in bits 24-30;
            // custom data (53) gives its length in the next dword.
            for (int i = at + 16; i < end;)
            {
                uint token = BitConverter.ToUInt32(bytes, i);
                int opcode = (int)(token & 0x7FF);
                int length = opcode == 53 ? BitConverter.ToInt32(bytes, i + 4) : (int)((token >> 24) & 0x7F);
                if (opcode == 88)
                {
                    textures++;
                }

                if (length <= 0)
                {
                    break;
                }

                i += length * 4;
            }

            return textures;
        }

        Assert.Fail("no shader code chunk in the DXBC container");
        return 0;
    }
}
