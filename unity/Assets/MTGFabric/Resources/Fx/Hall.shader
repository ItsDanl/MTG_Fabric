// The menu's hall. Its pictures hold no light at all: _MainTex is what everything is made of, _Form is its shape
// (tools/art/menu/shape.py). Every light you see is worked out here, each frame, from lamps that flicker, an eclipse whose
// clouds drift, and doors that open: shading, highlights on the gold, shadows, and the reflection in the polished floor.
// Because the shape is known, the hall also shifts a little in depth when the mouse moves (_Eye).
// Lengths are metres of the 3D scene in temple.py: x to the right, y away from you, z up; the wall is y = 0.
// uv: xy = in the picture, zw = in the hall's whole view (0..1). uv1: x = how far a door leaf is turned (radians),
// y = how deep that point stands, z = 1 for a leaf (2 = a loose piece, like the banner: where its shape is full green there
// is nothing), w = shade. All of it is set by UI/HallSurface.cs.
Shader "MTGFabric/UI/Hall"
{
    Properties {
        [PerRendererData] _MainTex ("Materials", 2D) = "white" {}
        _Form ("Shape", 2D) = "gray" {}
        _World ("World outside", 2D) = "black" {}
        _Clouds ("Its clouds", 2D) = "black" {}
        _Gems ("Its crystal and eclipse", 2D) = "black" {}
    }
    SubShader {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        Pass {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"

            struct Input { float4 vertex : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; float4 uv1 : TEXCOORD1; };
            struct Output { float4 position : SV_POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; float4 uv1 : TEXCOORD1; float2 world : TEXCOORD2; };
            sampler2D _MainTex, _Form, _World, _Clouds, _Gems;
            float4 _View;        // the wall as seen: middle x, width, height, middle z
            float4 _Eye;         // how far your eye stands from the middle: x, z; time in seconds; shadow steps
            float4 _Part;        // where this picture lies in the hall's whole view: x, y, width, height
            float4 _Power;       // strength of: the room's own light, lamps, eclipse, doors
            float4 _Lamp[6];     // x, y, z, brightness now
            float4 _Door[3];     // middle x, half width, height, how far it is open
            float4 _Key[3];      // the light on each door: x, z, brightness now, height of the door with its arch
            float4 _Window[2];   // middle x, sill z, half width, z where the arch begins
            float4 _Rest;        // a quieter light like _Key, on whatever else should be seen: x, z, brightness
            float4 _Outside[5];  // for both windows and three doors: the painting's x and y there, direction, brightness
            float4 _ClipRect;
            float _UIMaskSoftnessX, _UIMaskSoftnessY;

            Output vert(Input v) {
                Output o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                o.uv1 = v.uv1;
                o.world = v.vertex.xy;
                return o;
            }

            //BEGIN (also read by tools/art/menu/preview.py)
            static const float Far = 15.0, High = 1.75, Floor = -0.2;   // the camera: 15 m before the wall, 1.75 m up
            static const float PixelsPerMetre = 197.26;

            float hash(float2 p) {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float noise(float2 p) {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
            }
            float clouds(float2 p) { return noise(p) * 0.6 + noise(p * 2.3 + 7.0) * 0.3 + noise(p * 5.1 + 3.0) * 0.1; }

            // Between places in the view, places on the wall, and places in the picture.
            float2 onWall(float2 hall) { return float2(_View.x + (hall.x - 0.5) * _View.y, _View.w + (hall.y - 0.5) * _View.z); }
            float2 inHall(float2 wall) { return float2((wall.x - _View.x) / _View.y + 0.5, (wall.y - _View.w) / _View.z + 0.5); }
            float2 inPicture(float2 hall) { return (hall - _Part.xy) / _Part.zw; }
            float3 place(float2 wall, float y) { float k = (Far + y) / Far; return float3(wall.x * k, y, High + (wall.y - High) * k); }
            float2 seen(float3 p) { float k = Far / (Far + p.y); return float2(p.x * k, High + (p.z - High) * k); }
            float deep(float code) { return code / 0.88 * 2.0 - 1.1; }
            float formAt(float2 uv) { return tex2Dlod(_Form, float4(uv, 0, 0)).g; }

            // How much of a light reaches p: walk towards it and see whether the carving stands in the way.
            float shadow(float3 p, float3 dir, float reach, float jitter, float soft) {
                float lit = 1.0, steps = _Eye.w;
                for (int i = 0; i < 14; i++) {
                    if (float(i) >= steps) break;
                    float s = (float(i) + jitter) / steps, t = 0.022 + reach * s * s;
                    float3 q = p + dir * t;
                    float code = formAt(inPicture(inHall(seen(q))));
                    if (code > 0.92 || code < 0.02) continue;
                    float over = q.y - deep(code) - 0.020;                 // how far under the surface the ray runs; the picture rounds a little
                    lit = min(lit, 1.0 - saturate(over / (t * soft + 0.030)) * (1.0 - s * s));
                }
                return lit;
            }

            // The light through a window's arch, thrown on whatever stands in it. Clouds outside break it into moving rays.
            float throughArch(float3 p, float4 w, float2 from, float time, float seed) {
                float3 sun = float3(w.x + from.x, 5.2, w.w + from.y);
                float3 d = sun - p;
                float t = (0.3 - p.y) / d.y;
                float2 q = p.xz + d.xz * t;
                float arch = max(abs(q.x - w.x) - w.z, w.y - q.y);
                arch = max(arch, q.y > w.w ? length(q - float2(w.x, w.w)) - w.z : -9.0);
                float edge = 0.05 + 0.05 * t * 5.0;
                float ray = clouds(float2((q.x - w.x) * 2.4 + time * 0.05 + seed, (q.y) * 0.9 - time * 0.035));
                ray = smoothstep(0.26, 0.70, ray);
                return smoothstep(edge, -edge, arch) * (0.18 + 1.15 * ray) * step(p.y, 0.3);
            }

            // What a polished surface sees in this direction: the dim room behind you, warm to one side, cool above.
            float3 room(float3 r) {
                float3 c = float3(0.20, 0.15, 0.095);
                c += float3(1.0, 0.72, 0.42) * 1.5 * pow(saturate(dot(r, normalize(float3(-0.45, -0.75, 0.50)))), 9.0);
                c += float3(0.62, 0.78, 0.86) * 0.7 * pow(saturate(dot(r, normalize(float3(0.75, -0.50, 0.42)))), 12.0);
                c += float3(1.0, 0.55, 0.25) * 0.45 * pow(saturate(dot(r, normalize(float3(0.1, -0.55, -0.80)))), 6.0);
                c *= 0.65 + 0.35 * smoothstep(-0.7, 0.3, r.z);
                return c;
            }

            float fall(float3 d, float size) { return 1.0 / (dot(d, d) + size); }

            // One light on one spot: soft shading plus the highlight.
            float3 one(float3 n, float3 v, float3 l, float3 stuff, float metal, float rough) {
                float nl = saturate(dot(n, l));
                float3 h = normalize(l + v);
                float nh = saturate(dot(n, h)), a = rough * rough, d = nh * nh * (a * a - 1.0) + 1.0;
                float spec = a * a / (3.1416 * d * d) * 0.25 / max(0.12, lerp(0.35, 1.0, saturate(dot(l, h))) * lerp(0.35, 1.0, rough));
                float3 tint = lerp(float3(0.03, 0.03, 0.03), stuff, metal);
                return (stuff * (1.0 - metal) + tint * spec) * nl;
            }

            float3 turned(float3 a, float by) { float s = sin(by), c = cos(by); return float3(a.x * c - a.y * s, a.x * s + a.y * c, a.z); }

            // The world outside: Astra's layers in neutral light (tools/art/menu/world.py), lit here. It lies far behind the wall, so it
            // shifts most when you move. Places are pixels of the 1672 x 941 picture, from its top left.
            float4 cloud(float2 pic, float2 shift) {                          // far: brightness, solid; near: brightness, solid
                float2 at = float2(frac((pic.x + shift.x) / 1672.0), (pic.y + shift.y - 290.0) / 270.0);
                return at.y > 0.0 && at.y < 1.0 ? tex2Dlod(_Clouds, float4(at.x, 1.0 - at.y, 0, 0)) : float4(0, 0, 0, 0);
            }
            float3 outside(float2 wall, int which, float2 middle, float time) {
                float4 o = _Outside[which];
                float2 pic = float2(o.x + o.z * (wall.x - middle.x) * PixelsPerMetre / 1.12, o.y - (wall.y - middle.y) * PixelsPerMetre / 1.12);
                float2 e = pic - float2(1254.5, 204.5), toSun = -e / max(length(e), 1.0);
                float r = length(e) / 146.0, off = max(r - 1.0, 0.0), near = exp(-off * 0.62), slow = time * 0.02618; // the eclipse turns once in four minutes
                float2 rim = turned(float3(-toSun, 0), slow).xy;
                float breath = 1.0 + 0.03 * sin(time * 0.571);

                // The sky glows round the eclipse; rays wander through its haze.
                float haze = clouds(float2(pic.x * 0.006 - time * 0.02, pic.y * 0.012 + 4.0));
                float rays = smoothstep(0.30, 0.80, noise(rim * 5.0 + float2(20.0, time * 0.05)) * 0.65 + noise(rim * 13.0 + float2(70.0, -time * 0.07)) * 0.35);
                float3 c = lerp(float3(0.105, 0.105, 0.135), float3(0.84, 0.36, 0.125), near) * (0.60 + 0.7 * haze);
                c += float3(1.0, 0.52, 0.20) * rays * exp(-off * 0.75) * 0.75;
                // Its corona burns: tongues run outwards from the black disc.
                float tongues = noise(rim * 3.2 + float2(20.0, r * 3.0 - time * 0.35)) * 0.6 + noise(rim * 8.0 + float2(50.0, r * 5.0 - time * 0.6)) * 0.4;
                c += float3(1.0, 0.66, 0.34) * exp(-off * 5.0) * (0.8 + 1.9 * tongues) * breath;
                float2 face = turned(float3(e, 0), slow).xy / 327.0 + 0.5;
                float3 disc = pow(tex2Dlod(_Gems, float4((344.0 + saturate(face.x) * 734.0) / 1078.0, 1.0 - saturate(face.y), 0, 0)).rgb, float3(2.2, 2.2, 2.2)) * 0.5;
                disc += float3(1.0, 0.33, 0.07) * exp(-(1.0 - min(r, 1.0)) * 17.0) * 0.55 * breath;
                c = lerp(disc, c, smoothstep(0.985, 1.015, r));

                // Two layers of clouds drift the same way, the near ones three times as fast; the light comes from behind them.
                float4 far1 = cloud(pic, float2(-time * 1.07, 0)), far2 = cloud(pic, float2(610.0 - time * 0.9, 190.0)), close = cloud(pic, float2(380.0 - time * 3.2, 20.0));
                float3 lit = float3(0.200, 0.180, 0.205) + float3(1.05, 0.52, 0.22) * near * 1.15;
                c = lerp(c, (far2.r * far2.r * 0.9 + (1.0 - far2.g) * 0.5 * near) * lit, far2.g * 0.55 * smoothstep(1.05, 1.5, r));
                c = lerp(c, (far1.r * far1.r + (1.0 - far1.g) * 0.6 * near) * lit, far1.g * 0.85);
                c = lerp(c, (close.b * close.b * 1.1 + (1.0 - close.a) * 0.7 * near) * lit, close.a * 0.9);

                // Stone: a warm sky all round, and an edge of light where it stands before the glow.
                float4 place = tex2Dlod(_World, float4(pic.x / 1672.0, 1.0 - pic.y / 941.0, 0, 0));
                float2 ahead = pic + toSun * 9.0;
                float edge = tex2Dlod(_World, float4(ahead.x / 1672.0, 1.0 - ahead.y / 941.0, 0, 2)).a;
                float streak = 0.55 + 0.75 * rays;
                float3 stone = pow(place.rgb, float3(2.4, 2.5, 2.6)) * (float3(0.170, 0.150, 0.160) + float3(1.0, 0.50, 0.21) * (0.16 + 1.05 * exp(-off * 0.42)) * streak);
                stone += float3(1.0, 0.62, 0.32) * edge * exp(-off * 0.5) * 0.75;
                c = lerp(stone, c, place.a);
                float beat = 0.5 + 0.5 * sin(time * 0.9);
                float2 foot = (pic - float2(1254, 536)) / float2(80, 28);       // the crystal's light on the stairs
                c += float3(1.0, 0.72, 0.36) * exp(-dot(foot, foot)) * (0.45 + 0.35 * beat);
                float down = pic.y - 536.0, path = (pic.x - 1254.0 + down * 0.10) / (16.0 + max(down, 0.0) * 0.34);
                c += float3(1.0, 0.60, 0.22) * exp(-path * path) * smoothstep(0.0, 14.0, down) * exp(-down / 190.0) * (0.25 + 0.55 * rays + 0.15 * beat) * (0.5 + place.r); // and down them

                c += float3(1.0, 0.50, 0.20) * exp(-off * 2.4) * smoothstep(0.9, 1.05, r) * 0.16;                 // so bright that it spills over what is before it

                // The crystal hangs in the air: 5 pixels up and down on a 720 screen, and a little sideways. Light runs through it.
                float2 gem = pic - float2(1253.5 + 2.7 * sin(time * 0.698), 371.0 + 8.9 * sin(time * 0.982)), g = gem / float2(157, 334) + 0.5;
                if (g.x > 0.0 && g.x < 1.0 && g.y > 0.0 && g.y < 1.0) {
                    float4 cut = tex2Dlod(_Gems, float4(g.x * 344.0 / 1078.0, 1.0 - g.y, 0, 1));
                    float3 body = pow(cut.rgb, float3(2.2, 2.2, 2.2));
                    float2 q = gem / float2(78, 167);
                    float core = 1.0 - saturate(abs(q.x) + abs(q.y)), run = frac(q.y * 0.35 + q.x * 0.12 - time * 0.11);
                    body = (body * 0.80 + dot(body, float3(0.3, 0.6, 0.1)) * 0.20) * float3(1.12, 1.0, 0.85);
                    body = body * (0.75 + 1.3 * smoothstep(-0.2, 1.0, q.y)) + body * float3(1.25, 1.15, 0.55) * core * (1.2 + 0.7 * beat);
                    body += float3(0.30, 0.85, 0.42) * core * smoothstep(0.0, 0.10, run) * smoothstep(0.30, 0.10, run) * 0.35;
                    body += float3(1.0, 0.72, 0.38) * smoothstep(0.16, 0.0, core) * (0.22 + 0.60 * body.g) * near; // the glow behind catches its edges
                    c = lerp(c, body, cut.a);
                }
                return c * o.w * 0.62;
            }

            // What the floor mirrors: the wall, seen upside down, with a simpler version of its light.
            float3 mirrored(float3 p, float3 v, float jitter, float time) {
                float3 r = float3(-v.x, -v.y, v.z);                          // the floor lies flat
                r.x += (noise(p.xy * 9.0) - 0.5) * 0.010; r.z += (noise(p.xy * 7.0 + 20.0) - 0.5) * 0.010;
                float t = (-0.08 - p.y) / max(r.y, 0.05);
                float3 q = p + r * t;
                float3 sum = float3(0, 0, 0);
                float blur = 0.03 + 0.10 * saturate(t * 0.25);
                for (int i = 0; i < 3; i++) {
                    float2 w = float2(q.x, q.z + (float(i) - 1.0 + jitter - 0.5) * blur);
                    float2 uv = inPicture(inHall(w));
                    float lod = 2.0 + saturate(t * 0.25) * 2.0;
                    float code = tex2Dlod(_Form, float4(uv, 0, 1)).g;
                    float3 c = pow(tex2Dlod(_MainTex, float4(uv, 0, lod)).rgb, float3(2.2, 2.2, 2.2)), light = float3(0.05, 0.05, 0.045) * _Power.x;
                    for (int k = 0; k < 6; k++) {
                        float3 d = float3(w.x, 0.0, w.y) - _Lamp[k].xyz;
                        light += float3(1.0, 0.55, 0.22) * _Lamp[k].w * _Power.y * fall(d, 0.12) * 0.35;
                    }
                    for (int j = 0; j < 3; j++) {
                        float2 d = (w - float2(_Key[j].x, _Key[j].y * 0.55)) / float2(1.6, 2.1);
                        light += float3(1.0, 0.74, 0.46) * _Key[j].z * exp(-dot(d, d) * 1.6) * 0.8;
                    }
                    if (code > 0.93) c = float3(1.0, 0.55, 0.28) * _Power.z * 0.45;
                    else c *= light;
                    sum += c * step(0.0, uv.y);
                }
                return sum / 3.0 * exp(-max(q.z - 1.5, 0.0) * 0.35);
            }

            float3 shine(float3 c) {                                          // like film: bright light goes pale, never flat
                c *= 1.25;
                c = (c * (2.51 * c + 0.03)) / (c * (2.43 * c + 0.59) + 0.14);
                return pow(saturate(c), float3(0.4545, 0.4545, 0.4545));
            }

            // view: the place in the hall's view. For a leaf: picture = its place in the closed door's picture, view = where it is now (x, z).
            float4 hall(float2 picture, float2 view, float4 leaf, float2 screen) {
                float time = _Eye.z;
                // Look from where your eye is: what stands before the wall moves against you, what lies behind it with you.
                bool door = leaf.z > 0.5;
                float2 wall = door ? onWall(_Part.xy + picture * _Part.zw) : onWall(view), at = wall;
                float code = formAt(inPicture(view));
                if (!door) {
                    for (int i = 0; i < 4; i++) {
                        float y = code > 0.93 ? 9.0 : code < 0.02 ? Far * ((Floor - High) / min(at.y - High, -0.5) - 1.0) : deep(code);
                        at = wall + _Eye.xy * y / (Far + y);
                        code = formAt(inPicture(inHall(at)));
                    }
                }
                float2 uv = leaf.z > 0.5 ? picture : inPicture(inHall(at));
                float fine = max(0.0, log2(3440.0 * (door ? fwidth(picture.x) * _Part.z : fwidth(view.x)) + 0.0001)); // on a small screen: the smaller copies, or edges fray
                float4 form = tex2Dlod(_Form, float4(uv, 0, fine));
                float jitter = hash(floor(screen));

                float open = door ? 0.0 : smoothstep(0.89, 0.985, form.g);     // the world outside, seen through a window or a door
                float3 far = float3(0, 0, 0);
                if (open > 0.0) {
                    int which = 0; float best = 99.0; float2 middle = float2(0, 0);
                    for (int i = 0; i < 2; i++) { float d = abs(at.x - _Window[i].x) / max(_Window[i].z, 0.01); if (_Window[i].z > 0.0 && d < best) { best = d; which = i; middle = float2(_Window[i].x, _Window[i].w); } }
                    for (int j = 0; j < 3; j++) { float d = abs(at.x - _Door[j].x) / max(_Door[j].y, 0.01); if (_Door[j].y > 0.0 && d < best && d < 1.6) { best = d; which = 2 + j; middle = float2(_Door[j].x, _Door[j].z * 0.5); } }
                    far = outside(wall + _Eye.xy * 9.0 / (Far + 9.0), which, middle, time);
                }

                float3 stuff = pow(tex2D(_MainTex, uv).rgb, float3(2.2, 2.2, 2.2));
                float3 n = float3(form.r * 2.0 - 1.0, 0, form.b * 2.0 - 1.0);
                n.y = -sqrt(saturate(1.0 - dot(n, n)));
                bool ground = !door && (form.g < 0.02 || (wall.y < 0.1 && form.g < 0.35 && n.z > 0.9 && at.y < -0.32));
                float depth = deep(min(form.g, 0.88));
                if (ground) { depth = Far * ((Floor - High) / min(at.y - High, -0.5) - 1.0); n = float3(0, 0, 1); }
                n = normalize(n);
                float3 p = place(at, depth), still = p, facing = n;       // still: where a leaf was while its door was closed
                if (door) { p = float3(view.x, leaf.y, view.y); n = turned(n, leaf.x); }
                float3 v = normalize(float3(_Eye.x * 1.5, -Far, High + _Eye.y) - p);
                float metal = ground ? 0.0 : smoothstep(0.50, 0.34, stuff.b / max(stuff.r, 0.004)) * smoothstep(0.006, 0.03, stuff.r) * step(stuff.g, stuff.r);
                float rough = ground ? 0.30 : lerp(0.52, 0.34, metal);

                // The hall's own quiet light: a little from above, a little warmth back from the floor.
                float3 c = stuff * (1.0 - metal) * lerp(float3(0.076, 0.062, 0.046), float3(0.062, 0.074, 0.076), n.z * 0.5 + 0.5) * _Power.x * exp(-max(p.z - 3.2, 0.0) * 0.32);
                float3 r = reflect(-v, n);
                c += metal * stuff * room(r) * _Power.x * 1.5;

                for (int k = 0; k < 6; k++) {
                    if (_Lamp[k].w <= 0.0) continue;
                    float3 d = _Lamp[k].xyz - p;
                    float far2 = dot(d, d);
                    if (far2 > 26.0) continue;
                    float3 l = d / sqrt(far2 + 0.0001);
                    float power = _Lamp[k].w * _Power.y * fall(d, 0.10) * smoothstep(26.0, 14.0, far2);
                    float dark = far2 < 16.0 && !ground && leaf.z < 1.5 ? shadow(still + facing * 0.01, turned(l, -leaf.x), min(sqrt(far2), 1.5), jitter, 0.18) : 1.0;
                    c += one(n, v, l, stuff, metal, rough) * float3(1.0, 0.52, 0.20) * power * dark;
                    c += float3(1.0, 0.50, 0.16) * _Lamp[k].w * smoothstep(0.03, 0.006, dot((p.xz - _Lamp[k].xz) * float2(1.5, 0.8), (p.xz - _Lamp[k].xz) * float2(1.5, 0.8))) * step(depth, -0.3) * stuff.r * 3.0; // the glass itself
                }
                for (int j = 0; j < 4; j++) {
                    float4 key = j < 3 ? _Key[min(j, 2)] : _Rest;
                    if (key.z <= 0.0) continue;                                // a beam from high up on the left rests on every door
                    float3 from = float3(key.x - 1.5 + 0.25 * sin(time * 0.21 + float(j)), -4.2, key.y + 0.6);
                    float3 d = from - p, l = normalize(d);
                    float2 aim = (p.xz - float2(key.x, key.y * (j < 3 ? 0.37 : 0.44))) / float2(1.75, 2.45);
                    float beam = exp(-pow(dot(aim, aim), 1.4) * 0.9);
                    if (beam < 0.002) continue;
                    float dark = leaf.z < 1.5 ? shadow(still + facing * 0.01, turned(l, -leaf.x), 0.8, jitter, 0.10) : 1.0; // threads are too thin to throw one
                    c += one(n, v, l, stuff, metal, rough) * float3(1.0, 0.76, 0.48) * key.z * beam * dark * (j < 3 ? 2.7 : 1.9);
                }
                for (int w = 0; w < 2; w++) {
                    if (_Window[w].z <= 0.0) continue;
                    float2 drift = float2(-0.3 + 0.5 * sin(time * 0.045 + float(w)), 4.6);
                    float3 sun = float3(_Window[w].x + drift.x, 5.2, _Window[w].w + drift.y);
                    float3 l = normalize(sun - p);
                    c += one(n, v, l, stuff, metal, rough) * float3(1.0, 0.62, 0.30) * throughArch(p, _Window[w], drift, time, float(w) * 9.0) * _Power.z * (ground ? 14.0 : 4.6);
                    // The pool of light on the floor shines back up at the wall.
                    float2 pool = float2((p.x - _Window[w].x) / 2.1, max(p.z, 0.0) / 1.5);
                    c += stuff * (1.0 - metal) * float3(1.0, 0.62, 0.32) * exp(-dot(pool, pool)) * (0.65 - 0.35 * n.z) * (ground ? 0.0 : 0.17) * _Power.z;
                    float3 d = float3(_Window[w].x, 1.0, clamp(p.z, _Window[w].y, _Window[w].w)) - p; // the bright opening lights its own frame
                    float glow = fall(d, 0.25) * (0.75 + 0.35 * clouds(float2(time * 0.09, float(w) * 5.0 + p.z * 0.4)));
                    c += one(n, v, normalize(d), stuff, metal, 0.6) * float3(1.0, 0.66, 0.38) * glow * _Power.z * 0.85;
                }
                for (int o = 0; o < 3; o++) {
                    if (_Door[o].w <= 0.0) continue;                           // light falls out of an open door
                    float3 d = float3(_Door[o].x, 1.9, _Door[o].z * 0.62) - p;
                    float t = (0.05 - p.y) / d.y;
                    float2 q = p.xz + d.xz * t;
                    float gap = max(abs(q.x - _Door[o].x) - _Door[o].y * _Door[o].w, max(-q.y, q.y - _Door[o].z));
                    float inside = p.y > 0.05 ? 1.0 : smoothstep(0.35, -0.25, gap);
                    c += one(n, v, normalize(d), stuff, metal, rough) * float3(1.0, 0.68, 0.36) * inside * fall(d, 0.6) * 9.0 * _Door[o].w * _Power.w;
                }
                if (ground) {
                    float look = 0.62 + 0.38 * pow(1.0 - saturate(v.z), 5.0);
                    c = c * 0.75 + mirrored(p, v, jitter, time) * look * (0.75 + 0.5 * noise(p.xy * 1.3));
                }
                return float4(lerp(c, far, open) * leaf.w, leaf.z > 1.5 ? 1.0 - smoothstep(0.88, 0.97, form.g) : 1.0);
            }
            //END

            float4 frag(Output i) : SV_Target {
                float a = i.color.a;
                float2 clip = saturate((_ClipRect.zw - _ClipRect.xy - abs(i.world * 2.0 - _ClipRect.xy - _ClipRect.zw)) / (4.0 * max(float2(_UIMaskSoftnessX, _UIMaskSoftnessY) * 0.25, 0.0001)));
                #ifdef UNITY_UI_CLIP_RECT
                a *= clip.x * clip.y;
                #endif
                if (a <= 0.002) discard;
                float4 h = hall(i.uv.xy, i.uv.zw, i.uv1, i.position.xy);
                a *= h.a;
                float3 c = shine(h.rgb) * i.color.rgb;
                return float4(c * a, a);
            }
            ENDCG
        }
    }
}
