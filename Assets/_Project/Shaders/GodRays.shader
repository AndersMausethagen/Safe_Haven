// God rays over a raid's places (SiteLight; the user, 2026-12-01: "some light beams or god rays coming from above, making it easier to
// see from afar"): an open cone of soft light, narrow up high and wider where it lands, drawn additively. Soft at its silhouette (a
// face seen edge-on fades out), streaked by slow drifting rays round it, and clear over the place itself: it fades in only above
// Clear Below (a share of its height), so the player looks down at the place, not at a bright blur over it. The mesh's UV runs u round
// the cone and v up it (0 on the ground, 1 at the top). Colour and Fade come per place (a MaterialPropertyBlock: its kind, its state,
// how far the player is).
Shader "Safe Haven/God Rays"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1, 0.9, 0.68, 1)
        _Intensity ("Intensity", Range(0, 16)) = 1
        _Fade ("Fade (per place)", Range(0, 1)) = 1
        _ClearBelow ("Clear Below (share of height)", Range(0, 0.8)) = 0.2
        _FadeIn ("Fade In (share of height above Clear Below)", Range(0.01, 0.6)) = 0.25
        _Streaks ("Streaks Round", Range(1, 40)) = 9
        _StreakDrift ("Streak Drift", Range(0, 1)) = 0.04
        _EdgeSoftness ("Edge Softness", Range(0.5, 6)) = 2
        _FromLevel ("Strength Seen From Level (action camera)", Range(0, 1)) = 0.3
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "God Rays"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
                half _Fade;
                half _ClearBelow;
                half _FadeIn;
                half _Streaks;
                half _StreakDrift;
                half _EdgeSoftness;
                half _FromLevel;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 toCamera = normalize(GetCameraPositionWS() - input.positionWS);
                // Seen face-on the cone's wall is bright, edge-on it fades: a soft column, not a tube with hard sides.
                half facing = pow(saturate(abs(dot(normalize(input.normalWS), toCamera))), _EdgeSoftness);

                float u = input.uv.x;
                float v = input.uv.y;
                float t = _Time.y * _StreakDrift;
                // Rays round the cone, two drifting sets crossing, so the light breaks up into shafts that slowly shift.
                half a = sin((u + t) * 6.2831853 * _Streaks) * 0.5 + 0.5;
                half b = sin((u - t * 0.7) * 6.2831853 * (_Streaks * 1.73) + 1.7) * 0.5 + 0.5;
                // Wispy, mostly see-through between the rays (the user, 2026-12-01: "way more transparent").
                half streaks = lerp(0.12, 1.0, saturate(a * b * 1.2 + 0.15 * a));

                // Clear over the place, fading in above it; fading out at the top; a little brighter high up, where it comes from.
                half rise = smoothstep(_ClearBelow, _ClearBelow + _FadeIn, v);
                half top = 1.0 - smoothstep(0.8, 1.0, v);
                half along = rise * top * lerp(0.7, 1.0, v);

                // Gone right by the camera: at the place the gameplay camera stands inside the leaning cone, whose walls would wash
                // the screen (review 2026-12-01).
                half nearCamera = saturate((distance(GetCameraPositionWS(), input.positionWS) - 4.0) / 6.0);
                // Seen from low and level (the action camera) the whole column stands in view: much fainter then; from above (the
                // gameplay view) it is seen down its length and keeps more (the user, 2026-12-01: "way too strong when looking directly
                // at them with the action camera").
                half fromAbove = lerp(_FromLevel, 1.0, saturate(toCamera.y * 1.4));
                half amount = facing * streaks * along * nearCamera * fromAbove * _Intensity * _Fade;
                return half4(_Color.rgb * amount, 0);
            }
            ENDHLSL
        }
    }
}
