// A round window onto the painted map (MinimapMap): scrolled and turned with the player, ground not yet explored lost in fog,
// the ward's edge drawn on top. Everything happens here, so moving the map costs a few uniforms and no render of the world.
Shader "Safe Haven/UI/Minimap"
{
    Properties
    {
        [PerRendererData] _MainTex ("Map", 2D) = "white" {}
        _Explored ("Explored (R)", 2D) = "white" {}
        _Fog ("Unexplored", Color) = (0.05, 0.045, 0.04, 1)
        _Rim ("Rim", Color) = (0.85, 0.65, 0.35, 1)
        _Ward ("Ward Edge", Color) = (0.85, 0.65, 0.35, 1)
        _Centre ("Centre (map UV)", Vector) = (0.5, 0.5, 0, 0)
        _Span ("Radius (map UV)", Vector) = (0.1, 0.1, 0, 0)
        _Area ("Map Size (metres)", Vector) = (400, 400, 0, 0)
        _Turn ("Turn (radians)", Float) = 0
        _RingCentre ("Ward Centre (map UV)", Vector) = (0.5, 0.5, 0, 0)
        _RingRadius ("Ward Radius (metres)", Float) = 0
        _Paper ("Parchment", Color) = (0.86, 0.74, 0.53, 1)
        _PaperAmount ("Parchment Amount", Range(0, 1)) = 0.3
        _Tint ("Ground Tint", Color) = (1, 1, 1, 1)

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "False"
        }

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
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            sampler2D _Explored;
            fixed4 _Fog;
            fixed4 _Rim;
            fixed4 _Ward;
            float4 _Centre;
            float4 _Span;
            float4 _Area;
            float4 _RingCentre;
            float _Turn;
            float _RingRadius;
            fixed4 _Paper;
            float _PaperAmount;
            fixed4 _Tint;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 disc = (i.texcoord - 0.5) * 2.0;
                float radius = length(disc);
                float edge = fwidth(radius);
                float shape = 1.0 - smoothstep(1.0 - edge * 1.5, 1.0, radius);

                // Up on the screen is where the camera looks: the same turn as MinimapHud.Project, the other way round.
                float s = sin(_Turn);
                float c = cos(_Turn);
                float2 world = float2(disc.x * c + disc.y * s, disc.y * c - disc.x * s);
                float2 uv = _Centre.xy + world * _Span.xy;
                float inside = step(0.0, uv.x) * step(0.0, uv.y) * step(uv.x, 1.0) * step(uv.y, 1.0);

                fixed4 map = tex2D(_MainTex, uv);
                // The UI review of 2026-12-07: the ground read muddy and the unexplored as black holes. The ground is warmed toward ink on
                // parchment (a painted map, as Gord's and Valheim's), the fog is hatched and feathered, and where the explored ends is inked.
                float luma = dot(map.rgb, float3(0.3, 0.59, 0.11));
                fixed3 ground = lerp(map.rgb, _Paper.rgb * (0.35 + luma * 1.1), _PaperAmount);
                float seen = smoothstep(0.12, 0.88, tex2D(_Explored, uv).r) * inside;
                float stripes = 0.5 + 0.5 * sin((disc.x - disc.y) * 60.0);
                fixed3 fog = lerp(_Fog.rgb, _Paper.rgb * 0.3, 0.6) * (0.85 + 0.3 * stripes);
                fixed3 colour = lerp(fog, ground, seen);
                colour = lerp(colour, _Rim.rgb * 0.45, seen * (1.0 - seen) * 1.2);
                colour *= _Tint.rgb; // a raid at night: the ground cooler and darker, so it doesn't glare (the ring and markers stay bright)

                if (_RingRadius > 0.0)
                {
                    float away = abs(length((uv - _RingCentre.xy) * _Area.xy) - _RingRadius);
                    colour = lerp(colour, _Ward.rgb, (1.0 - smoothstep(0.0, fwidth(away) * 1.2, away)) * 0.7);
                }

                // A shade just inside the rim (the disc sits in its ring), then the ring: gold with a dark outer line.
                colour *= lerp(1.0, 0.7, smoothstep(0.72, 1.0, radius));
                float rim = smoothstep(1.0 - edge * 5.0, 1.0 - edge * 4.0, radius);
                colour = lerp(colour, _Rim.rgb, rim);
                float outer = smoothstep(1.0 - edge * 2.2, 1.0 - edge * 1.4, radius);
                colour = lerp(colour, _Rim.rgb * 0.3, outer);
                return fixed4(colour, shape * i.color.a);
            }
            ENDCG
        }
    }
}
