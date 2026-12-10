// Lit PBR for Local Generator trees (Vegetation tab GLBs) with their baked wind: uv1 = (sway, flex),
// uv2 = (phase, flutter), animated by TreeWind.hlsl, the same formula as the generator's 3D preview.
// Trunk, leaves and vines must all use it so leaves stay on the bending branches.
// Direction and strength come from the scene's MossWind (and its WindZone): _SafeHavenWind / _SafeHavenTreeWind.
// Small plants (bushes, saplings, young trees) give way to the player and creatures as the grass does:
// their twigs bend away from GrassInteractor objects (_GrassInteractors, the grass's own list), fully under 4 m and
// fading out by 9 m; trunks and tall trees don't.
// Materials are created on import by TreeWindMaterials (Safe Haven > Environment > Apply Tree Wind Materials).
// Fast Leaf Lighting (leaves and vines): sun and ambient are lit per vertex, darker inside the canopy (the baked
// flex: 0 at the trunk, 1 at the twig tips); the pixel samples the leaf texture, one hardware shadow compare
// (no soft-shadow filtering) and a cheap Lambert for nearby point lights. Alpha-tested leaf cards overlap many times, so the
// full PBR path (normal map, specular, reflections, soft shadows) per leaf pixel was the trees' main cost.
Shader "Safe Haven/Tree Wind"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Color", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color Tint", Color) = (1, 1, 1, 1)
        [Normal][NoScaleOffset] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Float) = 1
        [NoScaleOffset] _ORMMap ("Occlusion (R) Roughness (G) Metallic (B)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1
        _Roughness ("Roughness", Range(0, 1)) = 1
        _Metallic ("Metallic", Range(0, 1)) = 0
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip (leaf cards)", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Toggle(_FAST_LEAF_LIGHTING)] _FastLeafLighting ("Fast Leaf Lighting (per vertex, no specular)", Float) = 0
        _Translucency ("Light Through Leaves", Range(0, 1)) = 0.5
        [Toggle] _Deciduous ("Deciduous (turns and falls in autumn)", Float) = 0
        [Toggle(_MASK_HDRP)] _MaskHDRP ("Mask Is HDRP Layout (metallic R, occlusion G, smoothness A)", Float) = 0
        _Smoothness ("Smoothness (HDRP mask)", Range(0, 1)) = 1
        [Header(Moss Covering)]
        [Toggle(_MOSS_COVER)] _MossCover ("Moss on Upward Surfaces", Float) = 0
        [NoScaleOffset] _MossMap ("Moss Colour", 2D) = "white" {}
        [Normal][NoScaleOffset] _MossNormal ("Moss Normal", 2D) = "bump" {}
        [NoScaleOffset] _MossMask ("Moss Mask (HDRP layout)", 2D) = "white" {}
        _MossColor ("Moss Tint", Color) = (0.75, 0.75, 0.75, 1)
        _MossTiling ("Moss Tiling (UV0)", Float) = 4
        _MossAmount ("Moss Amount", Range(0, 1)) = 1
        _MossRemap ("Moss Starts / Full (surface facing up, -1..1)", Vector) = (0, 0.5, 0, 0)
        [Header(Other Bark at the Foot)]
        [Toggle(_FOOT_BARK)] _FootBark ("Other Bark at the Foot (an old birch's black base)", Float) = 0
        [NoScaleOffset] _FootMap ("Foot Bark Colour", 2D) = "white" {}
        [Normal][NoScaleOffset] _FootNormal ("Foot Bark Normal", 2D) = "bump" {}
        _FootColor ("Foot Bark Tint", Color) = (1, 1, 1, 1)
        _FootTiling ("Foot Tiling (UV0)", Float) = 1
        _FootHeight ("Covers All Up To / Pale Cracks Clear By (object units above the root)", Vector) = (2, 5, 0, 0)
        _FootRagged ("Black Cracks Reach Higher By (object units)", Float) = 1.5
        _FootUneven ("Edge Higher on One Side Than Another By (object units)", Float) = 0
        _FootTrunk ("Only Within This Far of the Trunk's Axis (object units; 0: everywhere)", Float) = 0
        _FootDarkRange ("Foot Bark Darkest / Palest (display brightness, ~10th and 90th percentile)", Vector) = (0.07, 0.52, 0, 0)
        [Header(Wind)]
        _WindStrength ("Wind Strength", Range(0, 2)) = 1
        _TreeHeight ("Tree Height (object units)", Float) = 10
        _PushStrength ("Push Away (metres, small plants only)", Range(0, 1)) = 0.35
        [HDR] _EmissionColor ("Glow (times the surface colour; black: none)", Color) = (0, 0, 0, 1)
    }
    SubShader
    {
        // The wind moves the vertices of a tree that never moves itself: its motion vectors must be drawn every frame,
        // or TAA and STP smear the sway (the MotionVectors pass below).
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" "AlwaysRenderMotionVectors" = "true" }
        Cull [_Cull]
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Assets/_Project/Shaders/ProbeGI.hlsl"
        #include "Assets/_Project/Shaders/SeeThrough/SeeThrough.hlsl"
        #include "Assets/_Project/Models/Generated/Vegetation/TreeWind.hlsl"
        #include "Assets/_Project/Shaders/WindGusts.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_ORMMap); SAMPLER(sampler_ORMMap);
        TEXTURE2D(_MossMap); SAMPLER(sampler_MossMap);
        TEXTURE2D(_MossNormal);
        TEXTURE2D(_MossMask);
        TEXTURE2D(_FootMap); SAMPLER(sampler_FootMap);
        TEXTURE2D(_FootNormal);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _BumpScale, _OcclusionStrength, _Roughness, _Metallic, _Cutoff, _Translucency, _Deciduous;
            float _WindStrength, _TreeHeight, _PushStrength;
            half4 _MossColor;
            float4 _MossRemap;
            float _MossTiling, _MossAmount, _Smoothness;
            half4 _FootColor;
            float4 _FootHeight, _FootDarkRange;
            float _FootTiling, _FootRagged, _FootUneven, _FootTrunk;
            half4 _EmissionColor;
        CBUFFER_END
        float4 _SafeHavenWind; // horizontal direction XZ (world), moss displacement, moss speed
        #define TREE_MAX_PUSHERS 8
        float4 _GrassInteractors[TREE_MAX_PUSHERS]; // world position, radius (GrassInteractor, shared with the grass)
        float _GrassInteractorCount;
        #define TREE_MAX_BENDERS 4
        float4 _TreeBenders[TREE_MAX_BENDERS]; // x, z, radius, lean in radians (TreeBender: a giant shoving through)
        float _TreeBenderCount;
        float _SafeHavenTreeWind; // tree strength (WindZone Main), 0 = still; time is real seconds like the preview
        // 1 while MSAA is off (GraphicsOptions): the depth passes then cut leaves exactly as the colour pass draws them, so
        // depth priming (the colour pass drawing only what the depth prepass kept) shows the same leaves. 0 under MSAA.
        float _SafeHavenSoftLeafEdges;
        float4 _SafeHavenSeason; // Seasons: x autumn colour, y leaf fall, z frost (all 0 outside a season cycle)

        // A tree's own number from where it stands, so each turns its own colour and drops its leaves in its own time.
        float SeasonTreeHash()
        {
            float3 at = TransformObjectToWorld(float3(0, 0, 0));
            return frac(sin(dot(floor(at.xz * 0.5), float2(12.9898, 78.233))) * 43758.5453);
        }

        // Autumn and frost on a leaf's colour; leaf fall thins the cover (only broadleaf leaves turn and fall).
        half4 SeasonLeaf(half4 color, float2 uv)
        {
            float tree = SeasonTreeHash();
            half autumn = saturate(_SafeHavenSeason.x * (0.75 + 0.5 * tree)) * _Deciduous;
            half grey = dot(color.rgb, half3(0.3, 0.59, 0.11));
            // Gold, orange or rust by tree, keeping the leaf's own shading.
            half3 turned = lerp(half3(1.0, 0.7, 0.18), half3(0.9, 0.3, 0.08), tree) * (0.3 + grey * 1.9);
            color.rgb = lerp(color.rgb, turned, autumn);
            half fall = saturate(_SafeHavenSeason.y * (0.7 + 0.6 * tree)) * _Deciduous;
            half spot = frac(sin(dot(floor(uv * 23.0), float2(41.3, 289.1))) * 15731.743);
            color.a *= step(fall * 1.05, spot);
            color.rgb = lerp(color.rgb, half3(0.8, 0.85, 0.9) * (0.45 + grey), _SafeHavenSeason.z * 0.28);
            return color;
        }
        #include "Assets/_Project/Shaders/SurfaceWetness.hlsl"
        #include "Assets/_Project/Shaders/SeasonSnow.hlsl"
        // Snow on the tops of crowns and branches: what faces up whitens, in clumps, so the woods read wintry from above.
        half3 SnowOn(half3 albedo, half3 normalWS, float2 uv)
        {
            if (_SafeHavenSnow <= 0.001)
            {
                return albedo;
            }

            half clumps = frac(sin(dot(floor(uv * 9.0), float2(12.9, 78.2))) * 43758.5);
            half cover = _SafeHavenSnow * smoothstep(0.15, 0.65, normalWS.y) * (0.55 + 0.45 * clumps);
            return lerp(albedo, half3(0.82, 0.86, 0.92), saturate(cover * 0.8));
        }
        float3 _LightDirection;
        float3 _LightPosition;
        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            float2 wind : TEXCOORD1;
            float2 windPhase : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            half3 normalWS : TEXCOORD2;
            half4 tangentWS : TEXCOORD3;
            half fog : TEXCOORD4;
            half3 ambient : TEXCOORD5; // fast leaf lighting: ambient (per vertex); under Surface Cache GI only the canopy's share
            half3 sun : TEXCOORD6;     // fast leaf lighting: unshadowed sunlight (per vertex)
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        // A small plant's twigs pushed aside by whoever stands in it (object space): the nearer, the further, twig tips
        // most (the baked flex), nothing for a trunk or for a plant taller than about 9 m.
        float3 PushOS(float3 positionOS, float flex)
        {
            float scaleY = length(float3(UNITY_MATRIX_M._m01, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m21));
            float small = 1.0 - saturate((_TreeHeight * scaleY - 4.0) / 5.0);
            float weight = small * saturate(flex) * saturate(flex) * _PushStrength;
            int count = (int)min(_GrassInteractorCount, TREE_MAX_PUSHERS);
            if (weight <= 0.0 || count <= 0)
            {
                return float3(0.0, 0.0, 0.0);
            }

            float3 positionWS = TransformObjectToWorld(positionOS);
            float2 push = float2(0.0, 0.0);
            for (int i = 0; i < count; i++)
            {
                float4 pusher = _GrassInteractors[i];
                float radius = max(pusher.w * 1.6, 1e-3);
                float2 away = positionWS.xz - pusher.xz;
                float distance = length(away);
                float reach = saturate(1.0 - distance / radius) * step(abs(positionWS.y - pusher.y), radius + 2.0);
                push += (distance > 1e-4 ? away / distance : float2(0.0, 0.0)) * reach;
            }

            float2 aside = push * weight;
            // Bent aside, a twig also dips a little.
            return TransformWorldToObjectDir(float3(aside.x, -dot(aside, aside) * 0.3, aside.y), false);
        }

        // A whole tree leaning away from a giant shoving past (TreeBender), in object space: the trunk is pushed from its
        // base, so the crown (sway 1) moves most and the foot (sway 0) not at all, bowing on a curve and dipping a little
        // as it leans so it doesn't stretch. It trembles while shoved.
        float3 BendOS(float sway)
        {
            int count = (int)min(_TreeBenderCount, TREE_MAX_BENDERS);
            if (count <= 0 || sway <= 0.0)
            {
                return float3(0.0, 0.0, 0.0);
            }

            float3 baseWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
            float2 lean = float2(0.0, 0.0);
            for (int i = 0; i < count; i++)
            {
                float4 bender = _TreeBenders[i];
                float2 away = baseWS.xz - bender.xy;
                float distance = length(away);
                float reach = saturate(1.0 - distance / max(bender.z, 1e-3));
                reach = reach * reach * (3.0 - 2.0 * reach);
                lean += (distance > 1e-3 ? away / distance : float2(1.0, 0.0)) * reach * bender.w;
            }

            float angle = length(lean);
            if (angle < 1e-4)
            {
                return float3(0.0, 0.0, 0.0);
            }

            float scaleY = length(float3(UNITY_MATRIX_M._m01, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m21));
            float height = max(_TreeHeight * scaleY, 1.0);
            angle = min(angle, 0.75) * (1.0 + 0.12 * sin(_Time.y * 8.0 + SeasonTreeHash() * 6.2831853));
            float2 direction = lean / length(lean);
            float bow = sway * sway;
            float2 aside = direction * sin(angle) * height * bow;
            float dip = (1.0 - cos(angle)) * height * bow;
            return TransformWorldToObjectDir(float3(aside.x, -dip, aside.y), false);
        }

        // Where the wind has the vertex at a moment, in object space.
        float3 WindPositionOS(Attributes input, float time)
        {
            // No Moss Wind in the scene leaves the direction at zero, and normalising it would give NaN (an invisible tree).
            float2 windXZ = dot(_SafeHavenWind.xy, _SafeHavenWind.xy) > 1e-8 ? _SafeHavenWind.xy : float2(1.0, 0.0);
            float3 dirOS = TransformWorldToObjectDir(float3(windXZ.x, 0.0, windXZ.y));
            // The gust fronts that roll through the meadow grass reach the trees too (WindGusts.hlsl): a tree sways harder while
            // one passes over it, so the waves read across the whole land, not only in the grass.
            float2 treeXZ = GetObjectToWorldMatrix()._m03_m23;
            float gust = WindGustFront(treeXZ, normalize(windXZ), WIND_GUST_SCALE, WIND_GUST_SPEED, WIND_GUST_CALM, time);
            float3 moved;
            TreeWind_float(input.positionOS.xyz, input.normalOS, input.wind, input.windPhase,
                time, _WindStrength * _SafeHavenTreeWind * (0.85 + 0.6 * gust), _TreeHeight, dirOS, moved);
            return moved + PushOS(moved, input.wind.y) + BendOS(input.wind.x);
        }

        float3 WindPositionWS(Attributes input)
        {
            return TransformObjectToWorld(WindPositionOS(input, _Time.y));
        }
        Varyings TreeVertex(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.positionWS = WindPositionWS(input);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            VertexNormalInputs normals = GetVertexNormalInputs(input.normalOS, input.tangentOS);
            output.normalWS = normals.normalWS;
            output.tangentWS = half4(normals.tangentWS, input.tangentOS.w * GetOddNegativeScale());
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.fog = ComputeFogFactor(output.positionCS.z);
            #if defined(_FAST_LEAF_LIGHTING)
                // Leaves are lit from both sides: the facing side directly, the far side by light shining through.
                Light sun = GetMainLight();
                half facing = dot(normals.normalWS, sun.direction);
                half diffuse = saturate(abs(facing)) * (facing >= 0 ? 1.0 : _Translucency);
                half canopy = lerp(0.45, 1.0, saturate(input.wind.y)); // inner leaves get less light
                output.sun = sun.color * diffuse * canopy;
                #if defined(_SCREEN_SPACE_IRRADIANCE)
                    // Surface Cache GI's light is per pixel (FastLeafLighting): only the canopy's share goes on from here.
                    output.ambient = half3(canopy, canopy, canopy);
                #else
                    output.ambient = SampleSH(normals.normalWS) * canopy;
                #endif
            #endif
            return output;
        }
        half4 SampleBase(float2 uv)
        {
            half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor;
            #if defined(_ALPHATEST_ON)
                color = SeasonLeaf(color, uv);
                clip(color.a - _Cutoff);
            #endif
            return color;
        }
        // A leaf pixel's coverage: the cutout edge as a 0-1 ramp one pixel wide (wider where minified alpha is soft).
        half LeafCoverage(float2 uv, out half4 color)
        {
            color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor;
            color = SeasonLeaf(color, uv);
            return saturate((color.a - _Cutoff) / max(fwidth(color.a), 0.0001) + 0.5);
        }

        // A fixed 4x4 ordered threshold per screen pixel, (0.5..15.5)/16.
        half LeafDither(float2 pixel)
        {
            uint2 p = uint2(pixel) & 3u;
            static const half Bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
            return (Bayer[p.y * 4u + p.x] + 0.5h) / 16.0h;
        }

        // The colour pass's version (its Pass has AlphaToMask On). Under MSAA the ramp becomes partial sample coverage, so
        // leaf edges are smoothed instead of stepping. Without MSAA (_SafeHavenSoftLeafEdges, DLSS/TAA/Off) the driver's
        // alpha-to-coverage on one sample dithers the ramp in its own pattern, which no depth pass can repeat, and depth
        // priming then dropped or blotted the soft maple leaves (2026-11-30). So the ramp is dithered here in a fixed
        // pattern the depth passes share (ClipAsDrawn), and drawn whole; DLSS/TAA blend the dither as they did the
        // driver's. Alpha is 1 when not cut out.
        half4 SampleBaseCoverage(float2 uv, float2 pixel)
        {
            #if defined(_ALPHATEST_ON)
                half4 color;
                half coverage = LeafCoverage(uv, color);
                if (_SafeHavenSoftLeafEdges > 0.5)
                {
                    clip(coverage - LeafDither(pixel));
                    color.a = 1;
                }
                else
                {
                    color.a = coverage;
                    clip(color.a - 0.004);
                }
            #else
                half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor;
                color.a = 1;
            #endif
            return color;
        }
        // The depth passes' cut (depth, normals, motion): without MSAA exactly the colour pass's dithered cut, so depth
        // priming draws the same leaves; under MSAA the hard cutoff, as before. Shadows stay hard.
        void ClipAsDrawn(float2 uv, float2 pixel)
        {
            #if defined(_ALPHATEST_ON)
                half4 color;
                half coverage = LeafCoverage(uv, color);
                clip(_SafeHavenSoftLeafEdges > 0.5 ? coverage - LeafDither(pixel) : color.a - _Cutoff);
            #endif
        }
        // A tangent-space normal (already unpacked) on this pixel's surface.
        half3 ToWorldNormal(Varyings input, half faceSign, half3 mapped)
        {
            half3 normal = normalize(input.normalWS) * faceSign;
            half3 tangent = input.tangentWS.xyz;
            if (dot(tangent, tangent) < 1e-6)
            {
                return normal; // leaf cards without tangents: no normal map
            }
            tangent = normalize(tangent - normal * dot(normal, tangent));
            half3 bitangent = cross(normal, tangent) * input.tangentWS.w;
            return normalize(tangent * mapped.x + bitangent * mapped.y + normal * mapped.z);
        }
        half3 SurfaceNormal(Varyings input, half faceSign)
        {
            return ToWorldNormal(input, faceSign, UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale));
        }
        half3 FastLeafLighting(Varyings input, half faceSign)
        {
            half shadow = 1.0;
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                shadow = GetMainLight(ComputeScreenPos(input.positionCS)).shadowAttenuation;
            #elif defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                // One hardware compare, no soft-shadow taps: dappled light through the canopy at little cost.
                float4 coord = TransformWorldToShadowCoord(input.positionWS);
                half raw = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, coord.xyz);
                shadow = BEYOND_SHADOW_FAR(coord) ? 1.0 : LerpWhiteTo(raw, GetMainLightShadowParams().x);
                shadow = lerp(shadow, 1.0, GetMainLightShadowFade(input.positionWS));
            #endif
            #if defined(_LIGHT_COOKIES)
                shadow *= SampleMainLightCookie(input.positionWS).r; // passing cloud shadows
            #endif
            // As the lit path has it (GroundLightApply): the sky's light times the whole factor, night lift included, and the
            // thrown-back light dimmed only by its darkening part.
            half sky = SkyAmbient(input.positionWS);
            #if defined(_SCREEN_SPACE_IRRADIANCE)
                // Surface Cache GI's irradiance at this pixel, as the lit path takes it (SafeHavenAmbient), times the canopy's share the
                // vertex passed on in place of the probe's light: inner leaves stay darker, as they were.
                half3 ambient = SafeHavenAmbient(input.positionWS, input.normalWS * faceSign, input.positionCS) * input.ambient;
            #else
                half3 ambient = input.ambient;
            #endif
            half3 light = ambient * sky + GroundLightBounce(input.positionWS, input.normalWS * faceSign) * min(sky, 1.0)
                + input.sun * shadow;
            #if defined(_ADDITIONAL_LIGHTS)
                half3 normal = normalize(input.normalWS) * faceSign;
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                uint lightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                    Light extra = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
                    light += extra.color * extra.distanceAttenuation * saturate(abs(dot(normal, extra.direction)));
                }
                #endif
                LIGHT_LOOP_BEGIN(lightCount)
                    Light extra = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
                    light += extra.color * extra.distanceAttenuation * saturate(abs(dot(normal, extra.direction)));
                LIGHT_LOOP_END
            #endif
            return light;
        }
        half4 TreeFragment(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
        {
                #if defined(_ALPHATEST_ON)
                    SeeThroughCanopyClip(input.positionCS); // leaves: the canopy cutaway as well
                #else
                    SeeThroughClip(input.positionCS);
                #endif
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            half4 baseColor = SampleBaseCoverage(input.uv, input.positionCS.xy);
            #if defined(_FAST_LEAF_LIGHTING)
                half3 leaf = SnowOn(baseColor.rgb, normalize(input.normalWS) * IS_FRONT_VFACE(face, 1.0, -1.0), input.uv)
                    * FastLeafLighting(input, IS_FRONT_VFACE(face, 1.0, -1.0));
                leaf *= lerp(1.0, 0.78, (half)_SafeHavenWetness); // rain-darkened leaves
                return half4(MixFog(leaf, input.fog), baseColor.a);
            #endif
            half4 mask = SAMPLE_TEXTURE2D(_ORMMap, sampler_ORMMap, input.uv);
            half faceSign = IS_FRONT_VFACE(face, 1.0, -1.0);
            InputData lighting = (InputData)0;
            lighting.positionWS = input.positionWS;
            lighting.positionCS = input.positionCS;
            lighting.normalWS = SurfaceNormal(input, faceSign);
            lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                lighting.shadowCoord = ComputeScreenPos(input.positionCS);
            #else
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            #endif
            lighting.fogCoord = input.fog;
            lighting.bakedGI = SafeHavenAmbient(lighting.positionWS, lighting.normalWS, input.positionCS);
            lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
            lighting.shadowMask = half4(1, 1, 1, 1);
            SurfaceData surface = (SurfaceData)0;
            surface.albedo = baseColor.rgb;
            surface.alpha = 1;
            #if defined(_MASK_HDRP)
                surface.metallic = mask.r * _Metallic;
                surface.smoothness = mask.a * _Smoothness;
                surface.occlusion = lerp(1.0, mask.g, _OcclusionStrength);
            #else
                surface.metallic = mask.b * _Metallic;
                surface.smoothness = 1.0 - mask.g * _Roughness;
                surface.occlusion = lerp(1.0, mask.r, _OcclusionStrength);
            #endif
            #if defined(_FOOT_BARK)
                // Another bark at the foot of the trunk (an old birch's black, cracked plates), giving way to the tree's own
                // bark with height above the root. The foot bark's black cracks reach highest, its plates less far and its pale
                // patches end lowest, so the edge breaks up into black fissures on white bark, thinning out upwards as on a real
                // birch, instead of a line round the trunk.
                float2 footUV = input.uv * _FootTiling;
                half3 foot = SAMPLE_TEXTURE2D(_FootMap, sampler_FootMap, footUV).rgb * _FootColor.rgb;
                // How dark each texel is within the foot bark's own spread (display brightness, so the share covered falls
                // off evenly with height): its darkest tenth reaches the full Ragged height, its palest tenth ends lowest.
                half brightness = sqrt(max(dot(foot, half3(0.299, 0.587, 0.114)), 0.0));
                half footDark = saturate((_FootDarkRange.y - brightness) / max(_FootDarkRange.y - _FootDarkRange.x, 0.01));
                float3 objectPosition = TransformWorldToObject(input.positionWS);
                float aboveRoot = objectPosition.y;
                // Higher on one side of the trunk than the other (as bark weathers on the wetter side), with a gentle wave
                // round it, so the edge never runs level round the trunk.
                float2 around = objectPosition.xz / max(length(objectPosition.xz), 0.001);
                aboveRoot += (dot(around, float2(0.8, 0.6)) + 0.35 * sin(atan2(around.y, around.x) * 3.0)) * _FootUneven;
                // Limbs reaching out from the trunk keep their own bark: each unit out past the trunk counts as three higher,
                // so the cracks thin out along a limb as they do up the trunk (a fade there greyed the bark instead).
                aboveRoot += _FootTrunk > 0.0 ? max(length(objectPosition.xz) - _FootTrunk, 0.0) * 3.0 : 0.0;
                half footCover = 1.0 - smoothstep(_FootHeight.x, max(_FootHeight.y, _FootHeight.x + 0.01),
                    aboveRoot - footDark * _FootRagged);

                half3 footNormal = ToWorldNormal(input, faceSign, UnpackNormal(SAMPLE_TEXTURE2D(_FootNormal, sampler_FootMap, footUV)));
                lighting.normalWS = normalize(lerp(lighting.normalWS, footNormal, footCover));
                surface.albedo = lerp(surface.albedo, foot, footCover);
                surface.smoothness *= 1.0 - 0.6 * footCover;
            #endif
            #if defined(_MOSS_COVER)
                // Moss on whatever faces up (the tops of branches and the upper side of a leaning trunk), with a ragged
                // edge from the moss's own occlusion: the covering the SeedMesh shaders give these trees.
                float2 mossUV = input.uv * _MossTiling;
                half4 moss = SAMPLE_TEXTURE2D(_MossMap, sampler_MossMap, mossUV) * _MossColor;
                half4 mossMask = SAMPLE_TEXTURE2D(_MossMask, sampler_MossMap, mossUV);
                half up = normalize(input.normalWS).y * faceSign;
                half reach = smoothstep(_MossRemap.x, max(_MossRemap.y, _MossRemap.x + 0.01), up) * _MossAmount;
                half cover = smoothstep(0.35, 0.65, reach * (0.55 + 0.9 * mossMask.g));
                half3 mossNormal = ToWorldNormal(input, faceSign, UnpackNormal(SAMPLE_TEXTURE2D(_MossNormal, sampler_MossMap, mossUV)));
                lighting.normalWS = normalize(lerp(lighting.normalWS, mossNormal, cover));
                surface.albedo = lerp(surface.albedo, moss.rgb, cover);
                surface.metallic *= 1.0 - cover;
                surface.smoothness = lerp(surface.smoothness, mossMask.a * 0.5, cover);
                surface.occlusion = lerp(surface.occlusion, mossMask.g, cover);
            #endif
            surface.albedo = SnowOn(surface.albedo, normalize(input.normalWS) * faceSign, input.uv);
            GroundLightApply(SkyAmbient(lighting.positionWS), surface.occlusion, lighting.bakedGI);
            lighting.bakedGI += GroundLightBounce(lighting.positionWS, lighting.normalWS);
            #if defined(_ALPHATEST_ON)
                SurfaceWet(surface.albedo, surface.smoothness, lighting.normalWS, lighting.positionWS, 0.4);
            #else
                SurfaceWet(surface.albedo, surface.smoothness, lighting.normalWS, lighting.positionWS, 1.0);
            #endif
            surface.normalTS = half3(0, 0, 1);
            // A faint glow of the surface's own colour (the Elderwood tree's pale leaves and bark); black for every other tree.
            surface.emission = surface.albedo * _EmissionColor.rgb;
            half4 color = UniversalFragmentPBR(lighting, surface);
            #if defined(_ALPHATEST_ON)
                // Sunlight through the leaf from behind, as the SeedMesh foliage's transmission does.
                // Through the leaf from behind, and brightest looking towards a low sun: canopies glow at golden hour.
                Light sun = GetMainLight(lighting.shadowCoord, lighting.positionWS, lighting.shadowMask);
                half through = saturate(dot(-lighting.normalWS, sun.direction));
                half toward = pow(saturate(dot(lighting.viewDirectionWS, -sun.direction)), 3.0);
                half back = through * 0.6 + toward * 0.8;
                color.rgb += surface.albedo * sun.color * back * sun.shadowAttenuation * _Translucency;
            #endif
            color.rgb = MixFog(color.rgb, input.fog);
            return half4(color.rgb, baseColor.a);
        }
        float4 ShadowVertex(Attributes input, out float2 uv : TEXCOORD0) : SV_POSITION
        {
            UNITY_SETUP_INSTANCE_ID(input);
            uv = TRANSFORM_TEX(input.uv, _BaseMap);
            float3 positionWS = WindPositionWS(input);
            float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDirection = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirection = _LightDirection;
            #endif
            float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
            return positionCS;
        }
        half4 ClipFragment(float4 positionCS : SV_POSITION, float2 uv : TEXCOORD0) : SV_Target
        {
            SampleBase(uv);
            return 0;
        }
        half4 NormalsFragment(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input); // the tree's own matrix, as in DepthFragment
                #if defined(_ALPHATEST_ON)
                    SeeThroughCanopyClip(input.positionCS); // leaves: the canopy cutaway as well
                #else
                    SeeThroughClip(input.positionCS);
                #endif
            ClipAsDrawn(input.uv, input.positionCS.xy);
            float3 normal = SurfaceNormal(input, IS_FRONT_VFACE(face, 1.0, -1.0));
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(normal);
                return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0);
            #else
                return half4(normal, 0);
            #endif
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex TreeVertex
            #pragma fragment TreeFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _FAST_LEAF_LIGHTING
            #pragma shader_feature_local_fragment _MASK_HDRP
            #pragma shader_feature_local_fragment _MOSS_COVER
            #pragma shader_feature_local_fragment _FOOT_BARK
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_fog
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            // Surface Cache GI (URP 17.7): its screen-space irradiance replaces the ambient (ProbeGI.hlsl). In the vertex stage too,
            // unlike the other shaders: fast leaves then skip their per-vertex probe light and pass on only the canopy's share
            // (TreeVertex). URP strips these variants from a build without the feature, so others carry nothing more.
            #pragma multi_compile _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            // Forward+ supplies reflections through the probe atlas; without these, renderers drawn outside the SRP
            // batcher (any MaterialPropertyBlock, e.g. hit flashes) lose their reflections and go dark.
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVertex
            #pragma fragment ClipFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex TreeVertex
            #pragma fragment DepthFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            half4 DepthFragment(Varyings input) : SV_Target
            {
                // The tree's own matrix (SeasonTreeHash): instanced, without this every tree read the first one's, and its leaves
                // were cut unlike the colour pass's in leaf fall, which depth priming shows (review 2026-11-30).
                UNITY_SETUP_INSTANCE_ID(input);
                #if defined(_ALPHATEST_ON)
                    SeeThroughCanopyClip(input.positionCS); // leaves: the canopy cutaway as well
                #else
                    SeeThroughClip(input.positionCS);
                #endif
                ClipAsDrawn(input.uv, input.positionCS.xy);
                return input.positionCS.z;
            }
            ENDHLSL
        }
        Pass
        {
            // Where each vertex is now against where the wind had it a frame ago, so TAA and STP follow the sway.
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MotionVertex
            #pragma fragment MotionFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            struct MotionVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 now : TEXCOORD1;
                float4 before : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            MotionVaryings MotionVertex(Attributes input)
            {
                MotionVaryings output = (MotionVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 nowOS = WindPositionOS(input, _Time.y);
                float3 beforeOS = WindPositionOS(input, _Time.y - unity_DeltaTime.x);
                float3 nowWS = TransformObjectToWorld(nowOS);
                output.positionCS = TransformWorldToHClip(nowWS);
                output.now = mul(_NonJitteredViewProjMatrix, float4(nowWS, 1.0));
                output.before = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, float4(beforeOS, 1.0)));
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }
            float4 MotionFragment(MotionVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                #if defined(_ALPHATEST_ON)
                    SeeThroughCanopyClip(input.positionCS);
                #else
                    SeeThroughClip(input.positionCS);
                #endif
                ClipAsDrawn(input.uv, input.positionCS.xy);
                return float4(CalcNdcMotionVectorFromCsPositions(input.now, input.before), 0, 0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex TreeVertex
            #pragma fragment NormalsFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
        Pass
        {
            // What Surface Cache GI's rays see of a plant (URP 17.7): URP draws this pass once per material, flat over UV0 on a quad,
            // into its albedo and emission atlases (MaterialPool.EvaluateMetaPass, URP's own Meta conventions: position from
            // UnityMetaVertexPosition, the base map's tiling applied here, UnityMetaFragment's albedo or emission by
            // unity_MetaFragmentControl), and leaves a material without one out of its ray-traced world. The colour and tint without
            // the season's turn (a per-tree hash, and URP renders this only once per material), cut at the hard cutoff as the depth
            // passes do under MSAA (there is no screen pixel here for their dither). A leaf card on the Alpha Test queue is also cut
            // by URP from the base map's alpha. URP strips the pass from a build without Surface Cache GI or Enlighten
            // (ShaderScriptableStripper.StripUnusedPass_Meta), so other builds carry nothing more.
            Name "Meta"
            Tags { "LightMode" = "Meta" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex TreeMetaVertex
            #pragma fragment TreeMetaFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MetaInput.hlsl"
            // Their own names: the shared block above already declares Attributes and Varyings.
            struct TreeMetaAttributes
            {
                float4 positionOS : POSITION;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                float2 uv2 : TEXCOORD2;
            };
            struct TreeMetaVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };
            TreeMetaVaryings TreeMetaVertex(TreeMetaAttributes input)
            {
                TreeMetaVaryings output;
                output.positionCS = UnityMetaVertexPosition(input.positionOS.xyz, input.uv1, input.uv2);
                output.uv = TRANSFORM_TEX(input.uv0, _BaseMap);
                return output;
            }
            half4 TreeMetaFragment(TreeMetaVaryings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                #if defined(_ALPHATEST_ON)
                    clip(color.a - _Cutoff);
                #endif
                UnityMetaInput meta = (UnityMetaInput)0;
                meta.Albedo = color.rgb;
                // As the lit path's faint glow of the surface's own colour (black for every tree but the Elderwood).
                meta.Emission = color.rgb * _EmissionColor.rgb;
                return UnityMetaFragment(meta);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
