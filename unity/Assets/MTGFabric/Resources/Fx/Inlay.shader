// A place cut into the board: a rounded stone lip, a contact line round it, and a dark polished floor that lies deeper.
// Lit from the upper left like everything on the table. uv0 = position from the centre (xy) and half size (zw), in canvas
// units; _Look = corner radius, lip width, 1 = only the lip and its shadow (what lies in it is drawn below). Vertex colour = the floor's colour. See Inlay.cs.
Shader "MTGFabric/UI/Inlay"
{
    Properties {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _Look ("Look", Vector) = (0,0,0,0)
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
            float4 _ClipRect, _Look;

            Output vert(Input v) {
                Output o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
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
                float2 a = abs(p) - h + r;
                return length(max(a, 0)) + min(max(a.x, a.y), 0) - r;
            }

            float4 frag(Output i) : SV_Target {
                static const float2 light = float2(-0.42, 0.91);
                float2 p = i.uv.xy, h = i.uv.zw;
                float r = min(_Look.x, min(h.x, h.y)), lip = _Look.y;
                float d = shape(p, h, r), px = max(length(float2(ddx(p.x), ddy(p.x))), 0.0001);
                float2 out_ = normalize(float2(shape(p + float2(0.5, 0), h, r) - shape(p - float2(0.5, 0), h, r),
                                               shape(p + float2(0, 0.5), h, r) - shape(p - float2(0, 0.5), h, r)) + 0.00001);
                // The floor: polished dark stone, in the shadow of the lip on the lit side.
                float grain = noise(p * 0.05 + h) * 0.6 + noise(p * 0.21 + 7) * 0.4;
                float vein = smoothstep(0.05, 0, abs(noise(p * 0.035 + h.yx) - 0.5)) * smoothstep(0.4, 0.7, noise(p * 0.02 + 60));
                float3 floor_ = i.color.rgb * (0.80 + 0.36 * grain + 0.35 * vein);
                float under = -(shape(p + light * lip * 1.5, h, r) + lip);
                floor_ *= lerp(0.28, 1, smoothstep(-1, lip * 2.2, under));
                float depth = -(d + lip);
                floor_ += 0.05 * smoothstep(lip * 0.9, 0, depth) * saturate(dot(out_, -light));      // light caught at the far foot
                // The lip: a half round of the table's pale stone.
                float k = saturate(-d / lip);
                float lit = dot(out_, light) * cos(k * 3.14159);
                float up = sin(k * 3.14159);
                float3 stone = float3(0.70, 0.645, 0.55) * (0.93 + 0.20 * (noise(p * 0.33) - 0.5) + 0.16 * (noise(p * 0.9 + 3) - 0.5));
                stone *= 0.50 + 0.30 * up + 0.42 * lit;
                stone += float3(1, 0.96, 0.86) * pow(saturate(lit * 0.75 + up * 0.35), 5) * 0.45;
                float onLip = saturate((d + lip) / px + 0.5);
                float3 c = lerp(floor_, stone, onLip);
                c *= 1 - 0.65 * saturate(1 - abs(d + lip) / (0.9 + px * 0.5));                         // the inner groove
                float inside = saturate(0.5 - d / px), outside = 1 - inside;
                if (_Look.z > 0.5) {                                                                    // a frame: shade on what it holds
                    float shade = 0.72 * exp(-max(under, 0) / (lip * 1.6));
                    c *= onLip;
                    inside *= max(onLip, shade);
                }
                // Where it meets the board: a tight dark joint, and a little shadow below.
                float joint = exp(-max(d, 0) / 1.3) * 0.55, cast = exp(-max(shape(p + light * 2.5, h, r), 0) / 3) * 0.34;
                float around = saturate(joint + cast) * outside * saturate(1 - max(d, 0) / 13);
                float4 result = float4(c * inside, inside + around * (1 - inside)) * i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                result *= UnityGet2DClipping(i.world, _ClipRect);
                #endif
                return result;
            }
            ENDCG
        }
    }
}
