// A sculpted combat mark (tools/art/combat-marks.html bakes it): obsidian, jade and travertine under one moving light,
// with seams that run molten when the creature attacks and turn to gold when it is paired.
// uv0 = place in the art (xy, may leave 0..1 for the glow), seconds (z), turned over (w; 2: a broken piece, no glow round it).
// Colour = heat, gold, flash, strength. Output is premultiplied (see TableFx).
Shader "MTGFabric/UI/CombatMark"
{
    Properties {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _Shape ("Normal xy, occlusion", 2D) = "bump" {}
        _Parts ("Coverage, seams, material", 2D) = "black" {}
        _Shield ("Shield", Float) = 0
    }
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
            sampler2D _Shape, _Parts;
            float _Shield;
            Output vert(Input v) { Output o; o.position = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = v.uv; return o; }

            float hash(float2 p) { float3 q = frac(float3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
            float noise(float2 p) {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }
            float fbm(float2 p) { return noise(p) * 0.55 + noise(p * 2.03 + 17.1) * 0.29 + noise(p * 4.1 + 9.7) * 0.16; }
            // Blurred coverage and seams for the glow, which reaches past the art's frame.
            float2 blurred(float2 uv, float lod) {
                float soft = exp(-(max(-uv.x, 0) + max(uv.x - 1, 0)) * 16 - max(uv.y - 1, 0) * 7);
                return tex2Dlod(_Parts, float4(saturate(uv.x), clamp(uv.y, 0.02, 1), 0, lod)).rg * soft;
            }

            float4 frag(Output i) : SV_Target {
                float2 uv = i.uv.xy;
                float t = i.uv.z, heat = i.color.r, gold = i.color.g, flash = i.color.b, side = sign(i.uv.w), piece = step(1.5, abs(i.uv.w));
                float2 p = float2((uv.x - 0.5) * 2.5, uv.y * 1.094);
                float4 part = tex2D(_Parts, saturate(uv));
                float inside = part.r * step(0, uv.x) * step(uv.x, 1) * step(uv.y, 1);

                // Gold runs through the seams from the point of contact back to the root.
                float along = _Shield > 0.5 ? length(p) * 0.92 : uv.y;
                float front = lerp(1.25, -0.25, gold) + (fbm(p * 5) - 0.5) * 0.28;
                float gilded = smoothstep(front - 0.05, front + 0.05, along);
                float wet = exp(-pow((along - front) * 7, 2)) * step(0.001, gold) * step(gold, 0.999);

                float flow = fbm(p * float2(5, 3.4) + float2(0, -t * 0.55)) * 0.75 + noise(p * 13 + t * 0.7) * 0.25;
                float3 cold = float3(0.16, 0.46, 0.34) * 0.75;
                float3 magma = lerp(float3(0.75, 0.10, 0.015), float3(1.0, 0.50, 0.10), smoothstep(0.25, 0.60, flow));
                magma = lerp(magma, float3(1.0, 0.86, 0.50), smoothstep(0.56, 0.80, flow + flash * 0.5));
                float glint = pow(saturate(noise(p * 6 + float2(t * 0.9, -t * 0.4))), 3);
                float3 bright = lerp(float3(0.86, 0.55, 0.16), float3(1.0, 0.86, 0.50), 0.35 + glint) + glint * 0.35;
                float3 fire = lerp(lerp(cold, magma, heat), bright, gilded);
                float power = lerp(lerp(0.55, 1.0, heat), 1.0, gilded) + flash * 0.8 + wet * 1.2;
                float live = max(heat, gilded);

                float3 c = 0;
                if (inside > 0.003) {
                    float4 shape = tex2D(_Shape, saturate(uv));
                    float2 xy = shape.rg * 2 - 1;
                    float3 n = normalize(float3(xy * side, sqrt(saturate(1 - dot(xy, xy)))));
                    float ao = shape.b, m = part.b;
                    float grain = fbm(p * float2(9, 17));
                    float3 stone = m < 0.25 ? float3(0.115, 0.135, 0.140)
                        : m < 0.75 ? lerp(float3(0.045, 0.20, 0.145), float3(0.15, 0.41, 0.30), grain)
                        : lerp(float3(0.60, 0.53, 0.42), float3(0.86, 0.80, 0.68), grain);
                    float gloss = m < 0.25 ? 1.0 : m < 0.75 ? 0.5 : 0.10;
                    float3 key = normalize(float3(-0.42 + sin(t * 0.35) * 0.12, 0.74, 0.62));
                    float3 r = reflect(float3(0, 0, -1), n);
                    float rim = pow(saturate(1 - n.z), 2.5);
                    float shine = smoothstep(0.50, 0.96, dot(r, key)) + 0.45 * smoothstep(0.78, 0.98, dot(r, normalize(float3(0.8, 0.2, 0.5))));
                    // A band of light passes over the polished parts now and then.
                    float sweep = exp(-pow((p.x + p.y * 0.5 - (frac(t * 0.13 + 0.1) * 7 - 2.4)) * 4.5, 2));
                    c = stone * (0.34 + 1.05 * saturate(dot(n, key))) * lerp(0.35, 1, ao);
                    c += (float3(1.3, 1.24, 1.1) * shine * (0.42 + rim) + float3(0.34, 0.46, 0.44) * rim) * gloss * ao;
                    c += float3(0.9, 0.95, 0.85) * sweep * gloss * 0.22 * (0.3 + saturate(n.y + n.x));
                    // The molten seams light the stone round them.
                    c += fire * blurred(uv, 3.2).g * power * (0.30 + 0.5 * saturate(1 - n.z)) * lerp(0.35, 1, live);
                    c = lerp(c, fire * power * 1.12, saturate(part.g * 1.15) * lerp(0.75, 1, live));
                    c += (fire + 0.35) * flash * (0.16 + 0.55 * rim + 0.30 * shine);
                    c = pow(saturate(c), 0.86);
                }
                // Outside: a dark contact edge so it stands on pale stone, then its light.
                float2 near = blurred(uv, 2.6), wide = blurred(uv, 4.6);
                float3 glow = fire * (wide.g * 1.7 + wide.r * wide.r * 0.55) * live * (0.85 + 0.15 * flow) * (1 + flash * 1.6);
                float4 back = (1 - piece) * float4(glow, saturate(max(near.r * 0.75, dot(glow, 0.62)))); // covers as much as it lights: pale stone turns warm, not white
                return (float4(c, 1) * inside + back * (1 - inside)) * i.color.a;
            }
            ENDCG
        }
    }
}
