// Every surface of the game: one solid colour with the texture of a material (stone or cloth), and corners that say how
// much it matters. No gradients. uv = position from the centre (xy) and half size (zw), in canvas units; see Surface.cs.
Shader "MTGFabric/UI/Surface"
{
    Properties {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _Kind ("Plain, stone, cloth, cue line", Float) = 0
        _Level ("Quiet, action, answer, rare", Float) = 0
        _Base ("Own colour", Color) = (1,1,1,1)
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

            struct Input { float4 vertex : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Output { float4 position : SV_POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; float2 world : TEXCOORD1; };
            float _Kind, _Level;
            float4 _Base;
            float4 _ClipRect;

            Output vert(Input v) {
                Output o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                o.world = v.vertex.xy;
                return o;
            }

            float hash(float2 p) {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float noise(float2 p) {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }

            // CORNERS. Distance to the edge, negative inside.
            static const float Cut = 0.18, Step = 14, Line = 3, Ornament = 46;
            float shape(float2 p, float2 h) {
                float2 a = abs(p) - h;
                float box = max(a.x, a.y);
                if (_Level < 0.5 || _Level > 2.5) return box;
                if (_Level < 1.5) return max(box, (a.x + a.y + h.y * 2 * Cut) * 0.70711);   // a 45 degree cut
                return max(box, min(a.x, a.y) + Step);                                    // a square step
            }

            // TEXTURES. How much lighter or darker the colour is here; about 1 on average.
            float stone(float2 p) {
                float2 q = p * 0.013 + noise(p * 0.02) * 1.3;
                float cloud = noise(q) * 0.6 + noise(q * 2.7 + 9) * 0.4 - 0.5;
                float vein = smoothstep(0.035, 0, abs(noise(q * 1.6 + 31) - 0.5)) * smoothstep(0.45, 0.75, noise(q * 1.1 + 60));
                return 1 + cloud * 0.16 + vein * 0.13 + (hash(floor(p)) - 0.5) * 0.06;
            }
            float cloth(float2 p, float px) {
                float2 t = p / 4;                                                   // threads 4 units wide, over and under
                float2 f = abs(frac(t) - 0.5) * 2;
                float over = fmod(floor(t.x) + floor(t.y) + 4096, 2);
                float thread = over > 0.5 ? 1 - f.y * f.y : 1 - f.x * f.x;
                float worn = noise(p * 0.017) * 0.6 + noise(p * 0.06) * 0.4 - 0.5;
                float slub = noise(float2(p.x * 0.05, floor(t.y) * 7.3)) + noise(float2(floor(t.x) * 5.1, p.y * 0.05)) - 1;
                return 1 + (thread - 0.6) * 0.20 * saturate(2 - px) + worn * 0.12 + slub * 0.10;
            }

            float4 frag(Output i) : SV_Target {
                float2 p = i.uv.xy, h = i.uv.zw;
                float d = shape(p, h), px = max(fwidth(p.x), 0.0001);
                float inside = saturate(0.5 - d / px), alpha = inside * i.color.a;
                float4 result;
                if (_Kind > 2.5) {
                    alpha *= saturate((d + 4) / px + 0.5);
                    result = float4(i.color.rgb * alpha, alpha);
                } else {
                    float2 at = p + float2(h.x, -h.y);                              // held at the top left corner while it grows
                    float3 own = i.color.rgb * _Base.rgb, c = own * (_Kind < 0.5 ? 1 : _Kind < 1.5 ? stone(at) : cloth(at, px));
                    float3 ivory = float3(0.92, 0.87, 0.77);
                    if (_Kind > 0.5 && _Level < 1.5)
                        c = lerp(c, own * 1.5 + float3(0.055, 0.085, 0.07), saturate((d + 1.5) / px + 0.5)); // a thin edge
                    if (_Level > 1.5) c = lerp(c, ivory, saturate((d + Line) / px + 0.5));
                    if (_Level > 2.5) {
                        // Each corner: an ivory angle, and a jade wedge inside it.
                        float2 a = h - abs(p);
                        float reach = max(a.x, a.y), depth = min(a.x, a.y);
                        c = lerp(c, ivory, saturate((Ornament - reach) / px + 0.5) * saturate((9 - depth) / px + 0.5));
                        float wedge = min(depth - 16, Ornament + 8 - (a.x + a.y));
                        c = lerp(c, float3(0.435, 0.863, 0.659), saturate(wedge / px + 0.5));
                    }
                    float cast = max(shape(p + float2(0, 4), h), 0);
                    float shadow = exp(-cast / 5) * 0.38 * (1 - inside) * i.color.a * saturate(1 - max(d, 0) / 24) * step(0.5, _Kind); // buttons lie flat
                    result = float4(c * alpha, alpha + shadow * (1 - alpha));
                }
                #ifdef UNITY_UI_CLIP_RECT
                result *= UnityGet2DClipping(i.world, _ClipRect);
                #endif
                return result;
            }
            ENDCG
        }
    }
}
