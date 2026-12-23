// Every surface of the game: one solid colour with the texture of a material (stone or cloth), and corners that say how
// much it matters. No gradients. uv = position from the centre (xy) and half size (zw), in canvas units; see Surface.cs.
Shader "MTGFabric/UI/Surface"
{
    Properties {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _Kind ("Plain, stone, playmat, cue line", Float) = 0
        _Level ("Quiet, action, answer, rare", Float) = 0
        _Art ("Playmat picture", 2D) = "black" {}
        _Tile ("Units one repeat takes; 0: the picture fills the mat, cropped", Float) = 0
        _Wash ("Colour laid over the picture, and how strongly", Color) = (0,0,0,0)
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
            sampler2D _Art;
            float4 _Art_TexelSize, _Wash;
            float _Tile;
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
            static const float Cut = 0.18, Step = 14, Line = 3, Ornament = 46, MatCut = 26;
            float shape(float2 p, float2 h) {
                float2 a = abs(p) - h;
                float box = max(a.x, a.y);
                if (_Kind > 1.5) return max(box, (a.x + a.y + MatCut) * 0.70711);        // a mat, and the line round it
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
            // PLAYMAT. Any picture may lie in the frame, so the frame brings its own contrast: a dark line on each side of the gilt.
            float3 playmat(float2 p, float2 h, float d, float px) {
                float2 size = h * 2, uv;
                if (_Tile > 0) uv = p / _Tile;
                else {                                                              // cover: never stretched, the rest cropped evenly
                    float shape = _Art_TexelSize.z / _Art_TexelSize.w;
                    uv = p / max(size.y * float2(shape, 1), size.x * float2(1, 1 / shape)) + 0.5;
                }
                float3 c = lerp(tex2D(_Art, uv).rgb, _Wash.rgb, _Wash.a);
                c *= 1 - 0.45 * exp((d + 5) / 7);                                   // it lies a little below its frame
                float3 gilt = float3(0.72, 0.60, 0.385) * (0.86 + 0.28 * noise(p * 0.05));
                float fine = saturate((2 - abs(d + 13)) / px + 0.5);
                c *= 1 - 0.45 * fine;
                c = lerp(c, gilt, 0.6 * saturate((0.6 - abs(d + 13)) / px + 0.5));  // a hairline inside
                c = lerp(c, float3(0.02, 0.03, 0.028), saturate((d + 6.5) / px + 0.5));
                return lerp(c, gilt, saturate((d + 4.5) / px + 0.5) * saturate((-1.5 - d) / px + 0.5));
            }

            float4 frag(Output i) : SV_Target {
                float2 p = i.uv.xy, h = i.uv.zw;
                float d = shape(p, h), px = max(fwidth(p.x), 0.0001);
                float inside = saturate(0.5 - d / px), alpha = inside * i.color.a;
                float4 result;
                if (_Kind > 2.5) {
                    // A lit line on the mat's frame, and its light on the stone round it.
                    float light = saturate((d + 5) / px + 0.5) * inside + (1 - inside) * 0.5 * exp(-max(d, 0) / 6) * saturate(1 - d / 24);
                    light = max(light, inside * 0.3 * exp((d + 5) / 6));
                    alpha = saturate(light) * i.color.a;
                    result = float4(i.color.rgb * alpha, alpha);
                } else {
                    float2 at = p + float2(h.x, -h.y);                              // held at the top left corner while it grows
                    float3 own = i.color.rgb, c = own * (_Kind < 0.5 ? 1 : _Kind < 1.5 ? stone(at) : playmat(p, h, d, px));
                    float3 ivory = float3(0.92, 0.87, 0.77);
                    if (_Kind > 0.5 && _Kind < 1.5 && _Level < 1.5)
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
