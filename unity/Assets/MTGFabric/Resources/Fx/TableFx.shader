// Every table effect is drawn here, from noise and distance fields (original, no textures).
// Output is premultiplied: light is added, "cover" darkens what is behind it. That is what lets the same effect
// read on dark jade mats, on pale travertine and on white card faces, where plain additive glow washes out.
// uv.xy: position in the quad (0..1), uv.z: progress (0..1), uv.w: seed. Vertex colour: tint, alpha = strength.
Shader "MTGFabric/UI/TableFx"
{
    Properties {
        [PerRendererData] _MainTex ("Card picture (burn only)", 2D) = "white" {}
        _Shape ("Shape", Float) = 0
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
            float _Shape;
            float _FxNow; // seconds, set by FxQuad.Clock
            sampler2D _MainTex;

            Output vert(Input v) {
                Output o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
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
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x),
                            lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }
            float fbm(float2 p) {
                float s = noise(p) * 0.55;
                p = p * 2.03 + 17.1; s += noise(p) * 0.28;
                p = p * 2.01 + 9.7;  s += noise(p) * 0.17;
                return s;
            }
            float ease(float t) { t = 1 - saturate(t); return 1 - t * t * t; }

            // heat 0..2: deep tint, tint, then white-hot. cover: how much it hides what is behind.
            float4 light(float3 tint, float heat, float cover) {
                float h = max(heat, 0);
                float3 c = tint * lerp(0.55, 1.0, saturate(h)) * min(h, 1.15) + pow(saturate(h - 0.72), 1.5) * 1.1;
                return float4(c, saturate(max(cover, h * 0.8)));
            }

            // 0: a shockwave: sharp leading edge, torn trailing light, rays and a first-frames flash.
            float4 shock(float2 p, float t, float seed, float3 tint) {
                float r = length(p);
                float2 dir = p / max(r, 1e-3);
                float n = fbm(dir * 3.1 + seed + r * 1.7) * 0.7 + noise(p * 11 + seed) * 0.3;
                float R = lerp(0.14, 0.84, ease(t));
                float w = lerp(0.11, 0.03, t);
                float d = r - R - (n - 0.5) * 0.05;
                float ring = d > 0 ? exp(-d / (w * 0.13)) : exp(d / (w * 0.62));
                ring *= smoothstep(t * 1.15 - 0.20, t * 1.15 + 0.08, n + 0.10);
                // Splinters thrown outward: long thin rays that race the ring (noise round a circle has no seam).
                float ray = pow(noise(dir * 19 + seed * 5), 11) * 6 * (1 - t) * smoothstep(R + 0.25, R * 0.4, r) * smoothstep(0.02, 0.22, r);
                float flash = exp(-r * r * 16) * (1 - smoothstep(0.0, 0.30, t)) * 2.2;
                float fade = pow(1 - t, 0.9);
                float heat = (ring * 1.35 + ray * 1.6) * fade + flash;
                float dust = smoothstep(0.26, 0.0, abs(r - R * 0.86)) * n * (1 - t) * 0.42;
                return light(tint, heat, dust) * smoothstep(1.0, 0.88, r);
            }

            // 1: a blade cut: races in from the left, hot leading edge, torn lower edge, then thins away.
            float4 slash(float2 p, float t, float seed, float3 tint) {
                float curve = 0.42 * p.x * p.x - 0.20;
                float n = fbm(float2(p.x * 2.4 - t * 2, p.y * 9 + seed));
                float body = pow(saturate(1 - p.x * p.x), 1.15);
                float thick = 0.17 * body * (1 - 0.55 * t) + 1e-3;
                float e = (p.y - curve) / thick;
                float torn = lerp(-1.0, -3.4, n);
                float blade = smoothstep(1.0, 0.55, e) * smoothstep(torn, torn * 0.25, e);
                float core = exp(-(e - 0.25) * (e - 0.25) * 5);
                float head = lerp(-1.25, 1.35, ease(t / 0.28));
                float tail = lerp(-1.6, 1.25, saturate((t - 0.22) / 0.78));
                float seen = smoothstep(head + 0.04, head - 0.10, p.x) * smoothstep(tail - 0.25, tail + 0.55, p.x + (n - 0.5) * 0.7);
                float glow = exp(-abs(e) * 0.75) * 0.30 * body;
                float heat = (blade * 0.95 + core * 1.25 + glow) * seen;
                return light(tint, heat, blade * seen * 0.8);
            }

            // 2: a ribbon of energy (uv.x 0 = tail, 1 = head): streaming filaments round a hot thread.
            float4 ribbon(float2 uv, float t, float seed, float3 tint) {
                float y = uv.y * 2 - 1, x = uv.x;
                float n = fbm(float2(x * 7 - t * 9 + seed, y * 2.2 + seed));
                float wave = (noise(float2(x * 5 - t * 7, seed)) - 0.5) * 0.7 * (1 - x);
                float thread = exp(-pow((y - wave) * lerp(3.2, 5.5, x), 2));
                float veil = exp(-y * y * 4.2) * smoothstep(0.30, 0.75, n + x * 0.35);
                float along = smoothstep(0, 0.55, x) * x;
                float heat = (thread * 1.45 + veil * 0.75) * along;
                return light(tint, heat * smoothstep(1, 0.8, abs(y)), veil * along * 0.45);
            }

            // 3: the glint of contact: a white heart and four needles, gone in a few frames.
            float4 flare(float2 p, float t, float seed, float3 tint) {
                float s, c; sincos(seed * 6.28, s, c);
                float2 q = float2(c * p.x - s * p.y, s * p.x + c * p.y);
                float r = length(p);
                float env = smoothstep(0, 0.10, t + 0.05) * pow(1 - t, 2.2);
                float reach = lerp(5.0, 2.6, env);
                float needles = 0.010 / (abs(q.y) + 0.010) * exp(-abs(q.x) * reach) + 0.007 / (abs(q.x) + 0.007) * exp(-abs(q.y) * reach * 1.5);
                float heart = exp(-r * r * lerp(70, 16, env)) * 2.0;
                float halo = exp(-r * 4.2) * 0.45;
                return light(tint, (needles * 1.4 + heart + halo) * env * smoothstep(1.0, 0.75, r), 0);
            }

            // 4: ash or dust: a body that hides what is behind, eaten away by noise with a glowing edge.
            float4 ash(float2 p, float t, float seed, float3 tint) {
                float2 q = p * 1.9 + float2(seed * 7, seed * 3 - t * 1.6);
                float n = fbm(q + fbm(q * 1.4) * 0.8);
                float r = length(p) + (n - 0.5) * 0.7;
                float body = smoothstep(lerp(0.55, 0.95, ease(t)), 0.10, r);
                float eaten = smoothstep(t * 0.95 - 0.02, t * 0.95 + 0.20, n);
                float edge = smoothstep(0.10, 0.0, abs(n - t * 0.95 - 0.05)) * body * (1 - t);
                float a = body * eaten * (1 - t) * 0.72;
                float3 dust = lerp(float3(0.07, 0.07, 0.065), float3(0.36, 0.34, 0.30), n) * a;
                return float4(dust, a) + light(tint, edge * 0.95, 0);
            }

            // 5: a card arriving (the quad is 1.9 times the card): light runs up its edge and lifts off it.
            float4 aura(float2 p, float t, float seed, float3 tint) {
                const float aspect = 0.716;
                float2 q = p * float2(aspect, 1), b = float2(aspect, 1) * 0.526 - 0.035;
                float2 e = abs(q) - b;
                float d = length(max(e, 0)) + min(max(e.x, e.y), 0) - 0.035;
                float climb = lerp(-0.75, 1.05, ease(t * 1.15));
                float band = exp(-pow((q.y - climb) * 2.6, 2));
                float n = noise(float2(q.x * 15 + seed * 9, q.y * 2.1 - t * 6));
                float streak = pow(noise(float2(q.x * 26 + seed * 3, q.y * 1.3 - t * 4)), 3);
                float fade = pow(1 - t, 1.25);
                float rim = exp(-abs(d) * 85) * (band * 1.7 + 0.45 * fade);
                float halo = d > 0 ? exp(-d * lerp(7.5, 15, t)) * (0.20 + n * 0.55 + streak * 1.3) * (band * 0.8 + fade * 0.55) : 0;
                float2 m = max(abs(p) - 0.8, 0);
                return light(tint, (rim + halo) * smoothstep(1.0, 0.72, t) * saturate(1 - length(m) * 5), halo * 0.35);
            }

            // 6: mending or readiness: a calm ring closes in while light rises through it.
            float4 rise(float2 p, float t, float seed, float3 tint) {
                float r = length(p);
                float R = lerp(0.80, 0.44, ease(t));
                float ring = exp(-pow((r - R) * lerp(16, 34, t), 2));
                float lift = pow(noise(float2(p.x * 13 + seed * 9, p.y * 2.0 - t * 5)), 3) * exp(-p.x * p.x * 5);
                lift *= smoothstep(-0.8, -0.2, p.y) * smoothstep(0.95, 0.1, p.y);
                float env = smoothstep(0, 0.14, t + 0.03) * smoothstep(1, 0.45, t);
                return light(tint, (ring * 0.95 + lift * 1.9 + exp(-r * r * 9) * 0.20) * env * smoothstep(1.0, 0.85, r), ring * env * 0.4);
            }

            // 7: a steady orb of mana: a glassy bead with a moving inner swirl and a lit rim.
            float4 orb(float2 p, float t, float seed, float3 tint) {
                float r = length(p);
                float R = 0.40;
                float inside = smoothstep(R + 0.02, R - 0.02, r);
                float n = fbm(p * 5 + float2(seed * 5 + t * 3, t * 2));
                float shade = 0.42 + 0.35 * n + 0.45 * saturate(dot(p / R, float2(-0.45, 0.65)));
                float rim = exp(-pow((r - R + 0.03) * 26, 2)) * 0.8;
                float glint = exp(-dot(p - float2(-0.14, 0.18), p - float2(-0.14, 0.18)) * 160) * 1.3;
                float halo = r > R ? exp(-(r - R) * 9) * 0.55 : 0;
                float4 bead = float4(tint * shade + rim * tint + glint, 1) * inside;
                return bead + light(tint, halo * (1 - inside) * smoothstep(1.0, 0.7, r), 0);
            }

            // 8: a rift: a spiral of light round a dark well, opening then snapping shut.
            float4 rift(float2 p, float t, float seed, float3 tint) {
                float open = ease(t / 0.25) * (1 - smoothstep(0.72, 1.0, t));
                float r = length(p) / max(open, 0.02);
                float a = atan2(p.y, p.x);
                float2 swirl = float2(cos(a + r * 4 + t * 9), sin(a + r * 4 + t * 9));
                float n = fbm(swirl * 2.2 + seed + r);
                float well = smoothstep(0.62, 0.42, r);
                float rim = exp(-pow((r - 0.60 - (n - 0.5) * 0.16) * 9, 2));
                float arms = smoothstep(0.45, 0.8, n) * smoothstep(0.95, 0.5, r) * smoothstep(0.05, 0.5, r);
                float4 dark = float4(tint * 0.05, 1) * well * 0.92;
                float4 lit = light(tint, (rim * 1.4 + arms * 0.9) * smoothstep(1.0, 0.8, r), rim * 0.6);
                return (dark * (1 - lit.a) + lit) * smoothstep(0, 0.1, open);
            }

            // 9: a pillar of light standing on the table: streaming shafts, brightest at the foot.
            float4 pillar(float2 p, float t, float seed, float3 tint) {
                float env = smoothstep(0, 0.18, t) * smoothstep(1, 0.55, t);
                float w = lerp(0.35, 0.62, ease(t)) * lerp(1, 0.25, smoothstep(0.55, 1, t));
                float x = p.x / w, y = p.y * 0.5 + 0.5;
                float shafts = noise(float2(p.x * 9 + seed * 5, y * 1.2 - t * 5)) * 0.6 + noise(float2(p.x * 24 + seed, y * 2 - t * 8)) * 0.4;
                float column = exp(-x * x * 2.2), edge = exp(-pow((abs(x) - 0.85) * 7, 2)) * 0.5;
                float fall = smoothstep(0, 0.12, y) * pow(saturate(1 - y), 0.7);
                return light(tint, (column * (0.35 + shafts * 0.95) + edge * shafts) * fall * env * smoothstep(1, 0.8, abs(p.x)), column * fall * env * 0.3);
            }

            // 10: a card burning away (the quad is 1.6 times the card and carries its picture): a glowing front eats
            // upward through the char, and embers lift off it. One field drives all of it, so it stays one event.
            float4 burn(float2 uv, float t, float seed, float3 tint) {
                float2 q = (uv - 0.5) * 1.6 + 0.5;
                float2 e = abs(q - 0.5) * float2(0.716, 1) - float2(0.358, 0.5) + 0.035;
                float d = length(max(e, 0)) + min(max(e.x, e.y), 0) - 0.035;
                float inside = smoothstep(0.006, -0.006, d);
                float field = fbm(q * float2(4.2, 5.6) + seed * 3) * 0.75 + q.y * 0.42 + noise(q * 26 + seed) * 0.07;
                float left = field - lerp(0.08, 1.24, t); // above 0: still there
                float body = inside * smoothstep(0, 0.012, left);
                float3 card = tex2D(_MainTex, q).rgb * 0.38 + float3(0.062, 0.05, 0.05);
                card *= smoothstep(0.0, 0.20, left) * 0.9 + 0.1; // chars before the front reaches it
                float front = inside * (exp(-abs(left) * 42) * 1.5 + exp(-abs(left) * 11) * 0.38);
                // Embers: one point per cell, each with its own time and drift.
                float2 g = float2(q.x * 9 + (noise(float2(q.y * 3 - t * 3, seed)) - 0.5) * 1.2, q.y * 7 - t * 7);
                float2 cell = floor(g), f = frac(g) - 0.5;
                float pick = hash(cell + floor(seed * 13));
                f -= (float2(hash(cell + 3.1), hash(cell + 7.7)) - 0.5) * 0.6;
                float ember = pick > 0.68 ? exp(-dot(f * float2(1.5, 0.8), f * float2(1.5, 0.8)) * lerp(130, 420, hash(cell + 1.9))) : 0;
                float air = smoothstep(0.02, -0.12, left) * smoothstep(0.60, 0.25, abs(q.x - 0.5)) * smoothstep(1.28, 0.8, q.y) * smoothstep(-0.05, 0.15, q.y);
                float fade = smoothstep(1.0, 0.75, t);
                float4 lit = light(tint, front * fade + ember * air * 1.7 * fade, 0);
                return float4(card, 1) * body * (1 - lit.a) + lit;
            }

            // 11: two strands of molten gold twisted round each other between two points (seed = length in canvas units, 46 wide).
            float4 stream(float2 uv, float t, float len, float3 tint) {
                float x = uv.x * len, y = (uv.y - 0.5) * 46;
                float ends = smoothstep(0, 14, x) * smoothstep(0, 14, len - x);
                float shut = smoothstep(0, 3, x) * smoothstep(0, 3, len - x);
                float turn = x * 0.17 - t * 1.7, drift = (noise(float2(x * 0.03 - t * 0.6, 2.7)) - 0.5) * 9 * ends;
                float4 c = 0;
                float hot = pow(noise(float2(x * 0.07 - t * 2.6, 4.7)), 2);
                hot += smoothstep(len - 150, len - 12, x) * 0.7;                          // brightest where it lands
                float first = cos(turn) > 0 ? 3.1416 : 0;
                for (int n = 0; n < 2; n++) {
                    float a = turn + first + n * 3.1416;
                    float r = 2.7 * (0.8 + 0.45 * noise(float2(x * 0.10 - t * 1.6, n * 5 + 1.3))) * lerp(0.55, 1, ends);
                    float d = (y - drift - sin(a) * 4.2 * ends) / r;
                    float body = smoothstep(1.35, 0.95, abs(d)) * shut;
                    float up = sqrt(saturate(1 - d * d));                         // round in section
                    float lit = saturate(0.30 + 0.55 * up + 0.45 * d) * (n == 0 ? 0.62 : 1);
                    float3 metal = lerp(tint * float3(0.42, 0.26, 0.10), tint * float3(1.0, 0.86, 0.62), lit);
                    metal += float3(1, 0.93, 0.72) * (pow(saturate(1 - abs(d - 0.35) * 1.6), 3) * 0.65 + hot * 0.9 * up);
                    c = lerp(c, float4(saturate(metal), 1), body);
                }
                float halo = exp(-abs(y - drift) * 0.17) * (0.46 + hot * 0.55) * ends * smoothstep(1, 0.6, abs(uv.y * 2 - 1));
                return c + float4(tint * float3(1, 0.72, 0.40) * halo, halo * 0.9) * (1 - c.a);
            }

            // The same quad, for an attack on a player far off: a hair of ember light with sparks running along it.
            // Many of these end at one badge, so each stays thin.
            float4 trail(float2 uv, float t, float len, float3 tint, float seed) {
                float x = uv.x * len, y = (uv.y - 0.5) * 46;
                float ends = smoothstep(0, 24, x) * smoothstep(0, 10, len - x);
                y -= (noise(float2(x * 0.02 - t * 0.7, seed)) - 0.5) * 5 * ends;
                float hair = exp(-pow(y / 1.0, 2)) * (0.55 + 0.35 * noise(float2(x * 0.08 - t * 3, seed + 3)));
                float lane = x / 95 - t * 1.5 + seed, bead = frac(lane), id = floor(lane);
                float tail = (0.9 - bead) * 95;                                        // behind the spark's round head (below 0: in front)
                float spark = tail < 0 ? exp(-(tail * tail + y * y) / 4) : exp(-pow(y / lerp(2.0, 0.6, saturate(tail / 34)), 2)) * exp(-tail / 13);
                spark *= step(0.35, hash(float2(id, seed)));
                hair *= lerp(0.55, 1.35, uv.x);                                       // gathers toward the target
                float h = (hair * 0.75 + spark * 1.7 + exp(-abs(y) * 0.35) * 0.10) * ends * smoothstep(1, 0.7, abs(uv.y * 2 - 1));
                return light(tint, h, hair * 0.8 * ends);
            }

            // 12: what a blow leaves on a player: the plate cracks from the point of contact, white-hot, and cools.
            float4 crack(float2 p, float t, float seed, float3 tint) {
                float r = length(p), a = atan2(p.y, p.x) / 6.28318;
                float2 q = float2(a * 11, log(max(r, 0.02)) * 2.3 + 9);               // cells grow with the distance: a web
                q += (float2(noise(p * 6 + seed), noise(p * 6 + seed + 7)) - 0.5) * 0.55 * smoothstep(0.02, 0.3, r);
                float2 cell = floor(q);
                float f1 = 9, f2 = 9;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++) {
                        float2 c = cell + float2(x, y);
                        float2 key = float2(c.x - 11 * floor(c.x / 11), c.y) + floor(seed * 13);
                        float d = length(c + 0.15 + 0.7 * float2(hash(key), hash(key + 31)) - q);
                        if (d < f1) { f2 = f1; f1 = d; } else f2 = min(f2, d);
                    }
                float reach = lerp(0.62, 0.95, noise(float2(cos(a * 6.28318), sin(a * 6.28318)) * 2.1 + seed)); // uneven edge
                float front = ease(t / 0.10) * reach;
                float shown = smoothstep(front, front - 0.12, r);
                float width = lerp(0.12, 0.018, saturate(r / reach));
                float line_ = smoothstep(width, width * 0.35, f2 - f1) * shown;
                // Further out only some of the cracks go on.
                float some = lerp(1, smoothstep(0.42, 0.60, noise(p * 5.2 + seed * 3)), smoothstep(0.18, 0.55, r));
                line_ *= some;
                float around = smoothstep(width * 5, 0, f2 - f1) * shown * some;
                float heat = exp(-t * 3.4) * (1.25 - 0.7 * r) + exp(-pow((r - front) * 9, 2)) * (1 - smoothstep(0.1, 0.3, t));
                float gone = 1 - smoothstep(0.55, 1, t + r * 0.25);
                float4 dark = float4(0.02, 0.015, 0.01, 1) * line_ * 0.85 * gone;
                float4 hot = light(lerp(tint * float3(1, 0.45, 0.25), tint, saturate(heat)), (line_ * 1.5 + around * 0.30) * heat, 0) * gone;
                return dark * (1 - hot.a) + hot;
            }

            float4 frag(Output i) : SV_Target {
                float2 p = i.uv.xy * 2 - 1;
                float t = saturate(i.uv.z), seed = i.uv.w;
                float3 tint = i.color.rgb;
                float4 c;
                if (_Shape < 0.5) c = shock(p, t, seed, tint);
                else if (_Shape < 1.5) c = slash(p, t, seed, tint);
                else if (_Shape < 2.5) c = ribbon(i.uv.xy, i.uv.z, seed, tint);
                else if (_Shape < 3.5) c = flare(p, t, seed, tint);
                else if (_Shape < 4.5) c = ash(p, t, seed, tint);
                else if (_Shape < 5.5) c = aura(p, t, seed, tint);
                else if (_Shape < 6.5) c = rise(p, t, seed, tint);
                else if (_Shape < 7.5) c = orb(p, i.uv.z, seed, tint);
                else if (_Shape < 8.5) c = rift(p, t, seed, tint);
                else if (_Shape < 9.5) c = pillar(p, t, seed, tint);
                else if (_Shape < 10.5) c = burn(i.uv.xy, t, seed, tint);
                else if (_Shape > 11.5) c = crack(i.uv.xy * 2 - 1, t, seed, tint);
                else if (i.uv.w > 0) c = stream(i.uv.xy, _FxNow, i.uv.w, tint);
                else c = trail(i.uv.xy, _FxNow, -i.uv.w, tint, i.uv.z);
                return c * i.color.a;
            }
            ENDCG
        }
    }
}
