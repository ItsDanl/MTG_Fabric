// Light round the edge of a card, a button or a portrait: a thin hot line, a tight bloom and a long uneven falloff that
// follow its real shape. No stretched picture, so nothing smears or bands. Premultiplied, and it covers a little, so it
// also reads on pale stone. uv0 = position from the centre (xy) and half size of the lit shape (zw), in canvas units;
// uv1 = corner radius (below 0: a 45 degree cut), reach, line width, movement (0: still; below 0: no light, only a
// smooth line on the edge). See EdgeLight.cs.
Shader "MTGFabric/UI/EdgeLight"
{
    Properties {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Input { float4 vertex : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; float4 look : TEXCOORD1; };
            struct Output { float4 position : SV_POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; float4 look : TEXCOORD1; float2 world : TEXCOORD2; };
            float _FxNow;
            float4 _ClipRect;

            Output vert(Input v) {
                Output o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                o.look = v.look;
                o.world = v.vertex.xy;
                return o;
            }

            float hash(float2 p) { float3 q = frac(float3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
            float noise(float2 p) {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }

            float shape(float2 p, float2 h, float r) {
                if (r < 0) { float2 a = abs(p) - h; return max(max(a.x, a.y), (a.x + a.y - r) * 0.70711); }
                float2 a = abs(p) - h + r;
                return length(max(a, 0)) + min(max(a.x, a.y), 0) - r;
            }

            float4 frag(Output i) : SV_Target {
                float2 p = i.uv.xy, h = i.uv.zw;
                float reach = i.look.y, t = _FxNow * i.look.w;
                float d = shape(p, h, i.look.x), px = max(length(float2(ddx(p.x), ddy(p.x))), 0.0001), away = max(d, 0);
                if (i.look.w < 0) {
                    float rim = saturate((i.look.z * 0.5 - abs(d)) / px + 0.5) * i.color.a;
                    #ifdef UNITY_UI_CLIP_RECT
                    rim *= UnityGet2DClipping(i.world, _ClipRect);
                    #endif
                    return float4(i.color.rgb * rim, rim);
                }
                float drift = noise(p * 0.028 + float2(t * 0.35, -t * 0.22));                      // slow patches of brighter light
                float lick = noise(p * 0.085 - normalize(p + 0.001) * t * 0.9 + 40);               // finer, moving outward
                float width = i.look.z;
                float line_ = saturate((width - abs(d - width * 0.5) + 0.35 * width) / max(width * 0.7, px));
                float bloom = exp(-away / (reach * 0.13)) * 0.62;
                float air = exp(-away / (reach * (0.20 + 0.24 * lick))) * (0.16 + 0.42 * drift);
                float inside = saturate(1 + d / 3);                                                // nothing under the card itself
                float end = saturate(1 - away / reach); end *= end * (3 - 2 * end);
                float glow = (bloom + air) * end * inside;
                float3 tint = i.color.rgb, hot = lerp(tint, 1, 0.55 + 0.25 * drift);
                float a = saturate(glow);
                float3 c = tint * a;
                float l = line_ * inside * (0.72 + 0.28 * drift);
                c = c * (1 - l) + hot * l;
                a = a * 0.72 * (1 - l) + l;
                float4 result = float4(c + (hash(i.position.xy) - 0.5) / 255 * step(0.004, a), a) * i.color.a; // breaks up banding
                #ifdef UNITY_UI_CLIP_RECT
                result *= UnityGet2DClipping(i.world, _ClipRect);
                #endif
                return result;
            }
            ENDCG
        }
    }
}
