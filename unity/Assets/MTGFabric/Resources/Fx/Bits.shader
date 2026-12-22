// Combat particles, one mesh: 0 ember, 1 spark (stretched along its flight), 2 dust, 3 chip of stone, 4 light on the table.
// uv0 = place in the bit (xy, -1..1), kind + seed (z), age 0..1 (w). Colour: tint, strength. Premultiplied, like TableFx.
Shader "MTGFabric/UI/Bits"
{
    Properties { [PerRendererData] _MainTex ("Unused", 2D) = "white" {} }
    SubShader {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        Pass {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Output { float4 position : SV_POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; };
            Output vert(Input v) { Output o; o.position = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = v.uv; return o; }
            float hash(float2 p) { float3 q = frac(float3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
            float noise(float2 p) {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }
            float4 light(float3 tint, float h) {
                return float4(tint * min(h, 1.2) + pow(saturate(h - 0.65), 1.4) * 1.1, saturate(h * 0.85));
            }
            float4 frag(Output i) : SV_Target {
                float2 p = i.uv.xy;
                float kind = floor(i.uv.z), seed = frac(i.uv.z) * 37, t = i.uv.w, r = length(p);
                float3 tint = i.color.rgb;
                float4 c;
                if (kind < 0.5) {
                    // An ember cools from white through its colour to a dull red, and gutters.
                    float gutter = 0.72 + 0.28 * sin(t * 41 + seed * 9);
                    float h = (exp(-r * r * 22) * 1.9 + exp(-r * 4.2) * 0.42) * pow(1 - t, 0.8) * gutter;
                    c = light(lerp(tint, tint * float3(0.85, 0.30, 0.18), t * t), h) * smoothstep(1, 0.8, r);
                } else if (kind < 1.5) {
                    float along = p.x * 0.5 + 0.5;                                  // 1 at the head
                    float width = lerp(0.12, 0.55, along);
                    float h = exp(-pow(p.y / width, 2) * 3.2) * pow(along, 1.6) * smoothstep(1, 0.93, along) * 2.1 * (1 - t * t);
                    c = light(tint, h);
                } else if (kind < 2.5) {
                    float2 q = p * 1.5 + seed;
                    float n = noise(q + t * 0.7) * 0.6 + noise(q * 2.3 - t * 0.5) * 0.4;
                    float body = smoothstep(1, 0.15, r + (n - 0.5) * 0.9) * smoothstep(t * 0.7, t * 0.7 + 0.35, n);
                    float a = body * (1 - t) * smoothstep(0, 0.08, t + 0.02) * 0.36;
                    c = float4(tint * (0.55 + 0.6 * n + 0.16 * p.y) * a, a);
                } else if (kind < 3.5) {
                    // A flake with three uneven sides, each a shade of its own.
                    float an = atan2(p.y, p.x) + 3.1416, side = floor(an / 2.0944);
                    float d = cos(frac(an / 2.0944) * 2.0944 - 1.0472) * r / (0.55 + 0.35 * hash(float2(side, seed)));
                    float a = smoothstep(1, 0.86, d) * smoothstep(1, 0.75, t);
                    c = float4(tint * (0.45 + 0.9 * hash(float2(side * 3.1, seed + 2))) * a, a);
                } else {
                    float h = pow(saturate(1 - r), 2.2) * pow(1 - t, 1.6);
                    c = float4(tint * h, h * 0.6); // tints pale stone instead of bleaching it
                }
                return c * i.color.a;
            }
            ENDCG
        }
    }
}
