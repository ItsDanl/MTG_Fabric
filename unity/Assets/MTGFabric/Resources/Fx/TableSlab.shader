// A seat's mat: an obsidian slab with cut corners set in a bevelled travertine rim, lit from the eclipse above.
// Worked out from its real size, so corners, rim and facets are never stretched (a sliced picture smears them).
// uv = position from the centre (xy) and half size (zw), in canvas units; see SlabMesh.
Shader "MTGFabric/UI/TableSlab"
{
    Properties {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _Cue ("Cue light only", Float) = 0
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
            float _Cue;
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

            static const float Cut = 24, Rim = 9;

            // Distance to the slab's edge (negative inside) and which way that edge faces.
            float slab(float2 p, float2 h, out float2 n) {
                float2 a = abs(p), s = float2(p.x < 0 ? -1 : 1, p.y < 0 ? -1 : 1);
                float dx = a.x - h.x, dy = a.y - h.y, dc = (dx + dy + Cut) * 0.70711;
                float d = max(max(dx, dy), dc);
                n = d == dc ? s * 0.70711 : d == dx ? float2(s.x, 0) : float2(0, s.y);
                return d;
            }

            // Broad flat facets, like knapped stone: each triangle of a skewed grid leans its own way.
            float facet(float2 p, float size) {
                float2 q = p / size;
                q.x += q.y * 0.42; q.y += q.x * 0.13;
                float2 c = floor(q), f = frac(q);
                float lean = hash(c + 3.7);
                float side = f.x * lerp(0.7, 1.4, lean) + f.y > 1.05 ? 1 : 0;
                return hash(c * 1.7 + side * 19.3) - 0.5;
            }

            float4 frag(Output i) : SV_Target {
                float2 p = i.uv.xy, h = i.uv.zw, n;
                float d = slab(p, h, n);
                float px = max(fwidth(p.x), 0.0001);
                float inside = saturate(0.5 - d / px);
                float depth = -d;
                float4 result;

                if (_Cue > 0.5) {
                    // Whose turn, or a legal target: the inlay itself lights up and spills onto the slab and the table.
                    float line1 = exp(-pow((depth - Rim - 1.5) / 1.7, 2));
                    float spill = depth > Rim + 1.5 ? exp(-(depth - Rim - 1.5) / 11) * 0.34 : exp(-(Rim + 1.5 - depth) / 5) * 0.30;
                    float a = saturate(line1 + spill) * i.color.a;
                    float3 c = i.color.rgb * a + line1 * 0.22 * i.color.a;
                    result = float4(c, a * 0.95);
                } else {
                    float up = p.y / h.y;                       // -1 bottom .. 1 top
                    float2 grain = p + h * 1.37;
                    // The slab: obsidian with a jade cast, brighter toward the light above.
                    float glow = exp(-pow(p.x / (h.x * 0.75 + 120), 2)) * saturate(up * 0.5 + 0.5);
                    float3 face = lerp(float3(0.058, 0.092, 0.083), float3(0.118, 0.182, 0.158), glow);
                    float planes = facet(grain, 260) * 0.26 + facet(grain + 71, 110) * 0.09;
                    face *= 1 + planes + (hash(floor(grain * 1.5)) - 0.5) * 0.045;
                    // Shade under the rim's lip (deep under the top edge, slight elsewhere).
                    float lip = depth - Rim - 3;
                    face *= 1 - 0.50 * exp(-max(lip, 0) / lerp(5, 15, saturate(n.y)));
                    // Inlay: polished jade, catching the light on the lower edge.
                    float inlay = smoothstep(Rim - 0.2, Rim + 0.4, depth) * smoothstep(Rim + 2.8, Rim + 2.2, depth);
                    float3 jade = float3(0.13, 0.42, 0.31) * (0.95 - 0.45 * n.y) * (0.85 + 0.3 * noise(grain * 0.03));
                    // Rim: travertine with an outer and an inner bevel, veined along its length.
                    float2 facing = depth < Rim * 0.55 ? n : -n;
                    float lit = 0.80 + 0.26 * facing.y + 0.07 * facing.x;
                    float vein = noise(float2(grain.x * 0.018 + grain.y * 0.05, grain.y * 0.21)) * 0.6 + noise(grain * 0.45) * 0.4;
                    float3 stone = float3(0.86, 0.81, 0.70) * lit * (0.90 + 0.17 * vein);
                    float crease = smoothstep(1.1, 0, abs(depth - Rim * 0.55));
                    stone += crease * 0.07 * step(0, n.y);
                    float3 c = lerp(stone, face, smoothstep(Rim - px * 0.5, Rim + px * 0.5, depth));
                    c = lerp(c, jade, inlay);
                    float a = inside * i.color.a;
                    // It rests on the table: a tight contact shadow, and a longer one away from the light.
                    float2 m;
                    float cast = slab(p + float2(0, 7), h, m);
                    float shadow = (exp(-max(cast, 0) / 5.5) * 0.42 + exp(-max(d, 0) / 1.8) * 0.30) * (1 - inside) * i.color.a;
                    shadow *= saturate(1 - max(d, 0) / 24);
                    result = float4(c * i.color.rgb * a, a + shadow * (1 - a));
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
