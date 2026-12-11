#ifndef SAFE_HAVEN_MESH_SURFACE_INPUT
#define SAFE_HAVEN_MESH_SURFACE_INPUT
// Supply the material contract used by URP's stock lighting passes.
#define UNIVERSAL_LIT_INPUT_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/SurfaceType.hlsl"
// Since URP 17.7 (Unity 6.7) the Lit passes ask the material through these helpers (UseNormalMap(), SampleBaseMap() ...)
// instead of reading the keywords and textures themselves; the getters they need are defined below.
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/NormalMap.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/DetailMap.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/ParallaxMap.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/MetallicSpecGloss.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/OcclusionMap.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/ClearCoat.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/Emission.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
float4 _BaseMap_TexelSize;
float4 _BaseColor;
float4 _EmissionColor;
float4 _HeightChannel;
float4 _HeightMap_TexelSize;
float _Metallic;
float _Smoothness;
float _BumpScale;
float _OcclusionStrength;
float _Cutoff;
float _HeightStrength;
float _HeightMidpoint;
float _HeightMip;
float _HeightNormalStrength;
float _TessellationFactor;
float _TessellationEdgeLength;
float _TessellationNear;
float _TessellationFar;
float _AlphaClip;
float _Cull;
float _ReceiveShadows;
float _SpecularHighlights;
float _EnvironmentReflections;
float _SeeThroughOccluder;
CBUFFER_END

TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);
TEXTURE2D(_HeightMap); SAMPLER(sampler_HeightMap);

// URP 17.7's material contract. What this shader has, from its own maps; what it hasn't (detail maps, parallax, clear coat, the
// specular setup) the neutral value, and URP's Use...() checks keep those paths off.
half4 GetBaseColor()            { return _BaseColor; }
half4 GetEmissionColor()        { return _EmissionColor; }
half GetCutoff()                { return _Cutoff; }
half GetSmoothness()            { return _Smoothness; }
half GetMetallic()              { return _Metallic; }
half GetBumpScale()             { return _BumpScale; }
half GetOcclusionStrength()     { return _OcclusionStrength; }
float4 GetBaseMapST()           { return _BaseMap_ST; }
float4 GetBaseMapTexelSize()    { return _BaseMap_TexelSize; }
half4 SampleBaseMap(float2 uv)          { return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv); }
half4 SampleBumpMap(float2 uv)          { return SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv); }
half4 SampleEmissionMap(float2 uv)      { return SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv); }
half4 SampleOcclusionMap(float2 uv)     { return SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uv); }
half4 SampleMetallicGlossMap(float2 uv) { return SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv); }
half4 GetSpecColor()                    { return half4(0, 0, 0, 1); }
half4 SampleSpecGlossMap(float2 uv)     { return half4(0, 0, 0, 1); }
half GetParallax()                      { return 0; }
half4 SampleParallaxMap(float2 uv)      { return 0; }
half4 SampleDetailMask(float2 uv)       { return 0; }
half4 SampleDetailAlbedoMap(float2 uv)  { return half4(0.5, 0.5, 0.5, 1); }
half4 SampleDetailNormalMap(float2 uv)  { return half4(0.5, 0.5, 1, 1); }
half GetDetailAlbedoMapScale()          { return 0; }
half GetDetailNormalMapScale()          { return 0; }
float4 GetDetailAlbedoMapST()           { return float4(1, 1, 0, 0); }
half4 SampleClearCoatMap(float2 uv)     { return 1; }
half GetClearCoatMask()                 { return 0; }
half GetClearCoatSmoothness()           { return 0; }

void InitializeStandardLitSurfaceData(float2 uv, out SurfaceData surface)
{
    surface = (SurfaceData)0;
    half4 base = SampleAlbedoAlpha(uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
    surface.alpha = Alpha(base.a, _BaseColor, _Cutoff);
    surface.albedo = base.rgb * _BaseColor.rgb;
    half4 metal = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv);
    surface.metallic = metal.r * _Metallic;
    surface.smoothness = metal.a * _Smoothness;
    surface.normalTS = SampleNormal(uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
    surface.occlusion = lerp(1, SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uv).g, _OcclusionStrength);
    surface.emission = SampleEmission(uv, _EmissionColor.rgb, TEXTURE2D_ARGS(_EmissionMap, sampler_EmissionMap));
}
#endif
