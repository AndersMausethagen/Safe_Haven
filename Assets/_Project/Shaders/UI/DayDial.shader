// The day's dial at the top of the HUD (EnvironmentDialGraphic; the user, 2026-12-07: "a nice shader with some effect that matches
// the time of day on the part of the day it symbolises", "a better painted look on the inside"). The 24 hours round a circle, noon
// up and midnight down; a ring of painted sky in which each part of the day looks like itself: night deep blue with twinkling stars
// and a crescent moon at midnight, dawn violet to rose to gold, day a soft sky with a warm sun at noon, dusk gold to ember to violet.
// Brush-like noise drifts slowly through it. The part the hand is in is lit, the rest dimmed; dark lines part them; a cream hand
// points to the hour. Drawn from the rect's UVs, anti-aliased with screen derivatives; the medallion's ring lies over its edge.
Shader "Safe Haven/UI Day Dial"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Hour ("Hour", Range(0, 24)) = 12
        _Sunrise ("Sunrise", Range(0, 24)) = 6
        _Sunset ("Sunset", Range(0, 24)) = 20
        _Face ("Face Radius (of the half-width)", Range(0.5, 1)) = 0.86
        _Dim ("Other Parts' Light", Range(0, 1)) = 0.5

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            fixed4 _Color;
            float4 _ClipRect;
            float _Hour, _Sunrise, _Sunset, _Face, _Dim;

            #define TAU 6.28318530718

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash(i), b = Hash(i + float2(1, 0)), c = Hash(i + float2(0, 1)), d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Soft brush-like strokes: a few octaves, stretched along the ring.
            float Strokes(float2 p)
            {
                float sum = 0.0, amp = 0.5;
                for (int i = 0; i < 4; i++)
                {
                    sum += Noise(p) * amp;
                    p = p * 2.03 + float2(17.1, 3.7);
                    amp *= 0.5;
                }

                return sum;
            }

            // The hour a direction points at: clockwise from the top, noon up, midnight down.
            float HourAt(float2 p)
            {
                return frac(atan2(p.x, p.y) / TAU + 0.5) * 24.0;
            }

            float2 Towards(float hour)
            {
                float a = (hour - 12.0) / 24.0 * TAU;
                return float2(sin(a), cos(a));
            }

            float Twilight() { return min(2.0, max(0.0, _Sunset - _Sunrise) * 0.25); }

            // 0 night, 1 dawn, 2 day, 3 dusk; t how far through it.
            float Part(float hour, out float t)
            {
                float tw = max(Twilight(), 0.01);
                float dayStart = _Sunrise + tw, duskStart = _Sunset - tw;
                if (hour >= _Sunrise && hour < dayStart) { t = (hour - _Sunrise) / tw; return 1.0; }
                if (hour >= dayStart && hour < duskStart) { t = (hour - dayStart) / max(duskStart - dayStart, 0.01); return 2.0; }
                if (hour >= duskStart && hour < _Sunset) { t = (hour - duskStart) / tw; return 3.0; }
                // Night: t is how deep into the night (1 at its middle, 0 at its edges).
                float intoNight = hour >= _Sunset ? hour - _Sunset : hour + 24.0 - _Sunset;
                float nightLength = max(24.0 - (_Sunset - _Sunrise), 0.01);
                t = 1.0 - abs(intoNight / nightLength * 2.0 - 1.0);
                return 0.0;
            }

            float3 Three(float3 a, float3 b, float3 c, float t)
            {
                return t < 0.5 ? lerp(a, b, t * 2.0) : lerp(b, c, t * 2.0 - 1.0);
            }

            float3 Sky(float part, float t)
            {
                if (part < 0.5) return lerp(float3(0.13, 0.16, 0.38), float3(0.04, 0.05, 0.17), t);
                if (part < 1.5) return Three(float3(0.44, 0.27, 0.56), float3(0.96, 0.5, 0.44), float3(1.0, 0.77, 0.36), t);
                if (part < 2.5)
                {
                    float noon = 1.0 - abs(t * 2.0 - 1.0);
                    return lerp(float3(0.98, 0.84, 0.55), float3(0.34, 0.62, 0.93), smoothstep(0.0, 0.4, noon));
                }

                return Three(float3(1.0, 0.65, 0.24), float3(0.9, 0.31, 0.18), float3(0.36, 0.17, 0.42), t);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = (i.texcoord - 0.5) * 2.0;
                float r = length(p) / _Face;
                float aa = max(fwidth(r), 1e-4) * 1.2;
                float hour = HourAt(p);

                float t;
                float part = Part(hour, t);
                float tNow;
                float partNow = Part(fmod(_Hour + 24.0, 24.0), tNow);

                // The painted ring of sky, from 0.44 to 0.95 of the face.
                float inner = 0.44, outer = 0.95;
                float band = smoothstep(inner - aa, inner + aa, r) * (1.0 - smoothstep(outer - aa, outer + aa, r));
                float across = saturate((r - inner) / (outer - inner));

                float3 sky = Sky(part, t);
                // Lighter toward the outer edge, as a sky is toward its horizon.
                sky *= lerp(0.78, 1.12, across);
                // Noise on a circle round the dial, so it meets itself at midnight (no seam where the hour wraps).
                float turn = hour / 24.0 * TAU;
                float2 round = float2(cos(turn), sin(turn));
                float paint = Strokes(round * 3.4 + float2(across * 2.2, _Time.y * 0.03));
                sky *= 0.8 + 0.42 * paint;

                if (part < 0.5)
                {
                    // Stars that twinkle.
                    float2 cell = p * 13.0;
                    float2 id = floor(cell);
                    float2 spot = float2(Hash(id), Hash(id + 7.3)) * 0.7 + 0.15;
                    float star = smoothstep(0.11, 0.0, length(frac(cell) - spot)) * step(0.62, Hash(id + 3.1));
                    star *= 0.55 + 0.45 * sin(_Time.y * (1.5 + Hash(id) * 2.5) + Hash(id + 1.7) * TAU);
                    sky += star * float3(1.0, 0.95, 0.82) * 0.9;
                    // A crescent at midnight.
                    float2 moonAt = Towards(0.0) * _Face * (inner + outer) * 0.5;
                    float moon = smoothstep(0.13, 0.11, length(p - moonAt)) * smoothstep(0.1, 0.12, length(p - moonAt - float2(0.06, 0.045)));
                    sky = lerp(sky, float3(0.98, 0.94, 0.8), moon);
                }
                else if (part < 2.5 && part > 1.5)
                {
                    // A warm sun at noon, its glow breathing.
                    float2 sunAt = Towards(12.0) * _Face * (inner + outer) * 0.5;
                    float d = length(p - sunAt);
                    float glow = exp(-d * d * 30.0) * (0.85 + 0.15 * sin(_Time.y * 1.3));
                    sky += float3(1.0, 0.85, 0.5) * glow * 0.7;
                    sky = lerp(sky, float3(1.0, 0.96, 0.78), smoothstep(0.1, 0.085, d));
                }
                else
                {
                    // Dawn and dusk: light catching drifting cloud.
                    float cloud = smoothstep(0.55, 0.85, Strokes(round * 6.0 + float2(across * 3.0, -_Time.y * 0.08)));
                    sky = lerp(sky, sky * 1.25 + float3(0.08, 0.05, 0.0), cloud * 0.6);
                }

                // The part the hand is in is lit; both night arcs are one night.
                bool lit = abs(part - partNow) < 0.5;
                float3 dimmed = lerp(dot(sky, float3(0.3, 0.59, 0.11)).xxx, sky, 0.7) * _Dim;
                sky = lit ? sky : dimmed;

                // Dark lines where each part begins.
                float tw = Twilight();
                float edges[4] = { _Sunrise, _Sunrise + tw, _Sunset - tw, _Sunset };
                float lineMask = 0.0;
                float pr = length(p);
                for (int e = 0; e < 4; e++)
                {
                    float2 dir = Towards(edges[e]);
                    float along = dot(p, dir);
                    float off = abs(dir.x * p.y - dir.y * p.x);
                    float w = 0.022;
                    lineMask = max(lineMask, step(0.0, along) * (1.0 - smoothstep(w - fwidth(off), w + fwidth(off), off)));
                }

                float3 face = lerp(float3(0.1, 0.085, 0.07), float3(0.045, 0.04, 0.035), saturate(r / inner));
                float3 colour = lerp(face, sky, band);
                colour = lerp(colour, float3(0.05, 0.04, 0.035), lineMask * band * 0.9);

                // The hand: from a little behind the middle to the ring's outer edge, with a dark edge and a cap.
                float2 dirNow = Towards(fmod(_Hour + 24.0, 24.0));
                float alongHand = clamp(dot(p, dirNow), -0.14 * _Face, 0.93 * _Face);
                float handDist = length(p - dirNow * alongHand);
                float hw = 0.06 * _Face;
                float px = fwidth(handDist);
                float handEdge = 1.0 - smoothstep(hw + 0.03 - px, hw + 0.03 + px, handDist);
                float hand = 1.0 - smoothstep(hw - px, hw + px, handDist);
                float cap = 1.0 - smoothstep(0.15 * _Face - px, 0.15 * _Face + px, pr);
                float capHole = 1.0 - smoothstep(0.06 * _Face - px, 0.06 * _Face + px, pr);
                colour = lerp(colour, float3(0.03, 0.025, 0.02), max(handEdge, cap) * 0.85);
                colour = lerp(colour, float3(0.98, 0.92, 0.78), max(hand, cap * (1.0 - smoothstep(0.12 * _Face - px, 0.12 * _Face + px, pr))));
                colour = lerp(colour, float3(0.2, 0.15, 0.1), capHole);

                // Painted in sRGB; the project blends in Linear.
                #ifndef UNITY_COLORSPACE_GAMMA
                colour = GammaToLinearSpace(saturate(colour));
                #endif

                float alpha = 1.0 - smoothstep(1.0 - aa, 1.0 + aa, r);
                fixed4 result = fixed4(colour, alpha) * i.color;

                #ifdef UNITY_UI_CLIP_RECT
                result.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(result.a - 0.001);
                #endif

                return result;
            }
            ENDCG
        }
    }
}
