using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Where the light of one hall picture comes from, in shares of the picture (0,0 = bottom left).
    /// The numbers are written down by tools/art/menu/temple.py.</summary>
    public sealed class HallLamps
    {
        public Vector2[] Lamps = new Vector2[0];
        public Rect[] Windows = new Rect[0];
        /// <summary>How much closer than in the big rooms the picture was taken.</summary>
        public float Scale = 1;

        /// <summary>How bright the light is at a spot right now: 0 = the dim picture, 1 = the bright one.</summary>
        public float Level(float x, float y, float time)
        {
            const float Even = .62f;
            if (Anim.Reduced) return Even;
            float sum = Even * .25f, weight = .25f; // some light has no single source
            for (int i = 0; i < Lamps.Length; i++)
            {
                float dx = (x - Lamps[i].x) * 2.39f, dy = y - Lamps[i].y; // the picture is 2.39 times as wide as high
                float w = 1.4f / (1 + 22 * (dx * dx + dy * dy));
                sum += w * Flame(i, time);
                weight += w;
            }
            for (int i = 0; i < Windows.Length; i++)
            {
                float dx = (x - Windows[i].center.x) * 2.39f, dy = Mathf.Max(0, y - Windows[i].yMin);
                float w = 1.2f / (1 + 14 * (dx * dx + dy * dy));
                sum += w * (Even + .20f * Wander(time * .16f, 40 + i));
                weight += w;
            }
            float level = sum / weight;
            // The polished floor shimmers a little, more the closer it is to you.
            float floor = Mathf.Clamp01((.10f - y) / .08f);
            if (floor > 0) level += floor * .22f * Wander(time * .5f + x * 26, 7 + y * 30);
            return Mathf.Clamp01(level);
        }

        /// <summary>A flame's brightness: it breathes slowly, trembles quickly, and now and then ducks.</summary>
        public static float Flame(int which, float time)
        {
            if (Anim.Reduced) return .62f;
            float seed = 13.7f * which;
            float duck = Mathf.Clamp01(Mathf.PerlinNoise(time * .55f, seed + 50) * 5 - 3.6f);
            return Mathf.Clamp01(.66f + .24f * Wander(time * .9f, seed) + .13f * Wander(time * 6.5f, seed + 20) - .28f * duck);
        }

        /// <summary>Smooth chance between -1 and 1.</summary>
        internal static float Wander(float t, float seed) => Mathf.PerlinNoise(t, seed) * 2 - 1;
    }

    /// <summary>
    /// The bright version of a hall picture, laid over the dim one. It is see-through by as much as each light is low
    /// at that moment, so a flickering lamp changes the stone around it, not a glow painted on top.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HallGlow : MaskableGraphic
    {
        const int Rows = 16;
        Texture picture;
        HallLamps lamps;
        Rect part = new Rect(0, 0, 1, 1); // of the whole picture

        public static HallGlow Create(Transform parent, HallLamps lamps, Rect part)
        {
            var glow = Ui.Stretch(Ui.Rect(parent, "Bright")).gameObject.AddComponent<HallGlow>();
            glow.raycastTarget = false;
            glow.lamps = lamps;
            glow.part = part;
            return glow;
        }

        public override Texture mainTexture => picture != null ? picture : s_WhiteTexture;
        public Texture Picture
        {
            get => picture;
            set { picture = value; SetMaterialDirty(); SetVerticesDirty(); }
        }
        /// <summary>Which part of the hall this shows; more than 0 to 1 lets its edges run on.</summary>
        public Rect Part { set { part = value; SetVerticesDirty(); } }
        /// <summary>The picture holds only this part of the hall (an open door), not all of it.</summary>
        public bool Cut;

        void Update() { if (picture != null && !Anim.Reduced) SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (picture == null || color.a <= 0) return;
            var r = rectTransform.rect;
            int columns = Mathf.Max(8, Mathf.RoundToInt(44 * part.width));
            float time = Anim.Now;
            var v = UIVertex.simpleVert;
            for (int i = 0; i <= columns; i++)
                for (int j = 0; j <= Rows; j++)
                {
                    float a = i / (float)columns, b = j / (float)Rows;
                    b = b * b * (3 - 2 * b) * .5f + b * .5f; // a little finer at the floor, where it shimmers
                    float x = part.x + a * part.width, y = part.y + b * part.height;
                    var c = color;
                    c.a *= lamps.Level(x, Mathf.Clamp01(y), time);
                    v.position = new Vector3(r.xMin + a * r.width, r.yMin + b * r.height);
                    v.color = c;
                    v.uv0 = Cut ? new Vector4(a, b) : new Vector4(x, y);
                    mesh.AddVert(v);
                    if (i == 0 || j == 0) continue;
                    int n = i * (Rows + 1) + j;
                    mesh.AddTriangle(n - Rows - 2, n - Rows - 1, n);
                    mesh.AddTriangle(n - Rows - 2, n, n - 1);
                }
        }
    }

    /// <summary>
    /// What moves in the light of the hall: beams through the windows, dust that shows where a beam is, the lanterns'
    /// flames with their sparks, and the light that falls out of a door as it opens. Nothing is drawn with reduced motion
    /// except the flames, which then stand still. One mesh, one draw call; it follows the picture it lies on.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HallAir : MaskableGraphic
    {
        const int Dust = 420, Sparks = 5;
        static readonly Color32 Sun = new Color32(255, 208, 140, 255), Warm = new Color32(255, 186, 104, 255);
        HallLamps lamps;
        Rect[] openings;
        float[] open;

        public static HallAir Create(Transform parent, HallLamps lamps, Rect[] openings)
        {
            var air = Ui.Stretch(Ui.Rect(parent, "Light")).gameObject.AddComponent<HallAir>();
            air.raycastTarget = false;
            air.lamps = lamps;
            air.openings = openings;
            air.open = new float[openings.Length];
            return air;
        }

        /// <summary>How far a door stands open (0 to 1).</summary>
        public void Open(int door, float share) => open[door] = share;

        static Texture2D dot;
        /// <summary>One soft round grain. Its middle is solid, which is where flames and beams take their colour from.</summary>
        static Texture2D Dot()
        {
            if (dot != null) return dot;
            const int n = 32;
            dot = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Grain", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f)) / 15.5f;
                    pixels[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Pow(Mathf.Clamp01(1.12f - d), 1.8f)));
                }
            dot.SetPixels32(pixels);
            dot.Apply(false, true);
            return dot;
        }
        public override Texture mainTexture => Dot();

        void Update() { if (!Anim.Reduced) SetVerticesDirty(); }

        static readonly Vector4 Solid = new Vector4(.5f, .5f);
        VertexHelper mesh;
        Rect r;

        Vector2 At(float x, float y) => new Vector2(r.xMin + x * r.width, r.yMin + y * r.height);

        int Point(Vector2 at, Color32 tint, float alpha, Vector4 uv)
        {
            var v = UIVertex.simpleVert;
            tint.a = (byte)(255 * Mathf.Clamp01(alpha) * color.a);
            v.position = at;
            v.color = tint;
            v.uv0 = uv;
            mesh.AddVert(v);
            return mesh.currentVertCount - 1;
        }

        void Grain(Vector2 at, float size, Color32 tint, float alpha)
        {
            if (alpha < .012f) return;
            int n = Point(at + new Vector2(-size, -size), tint, alpha, new Vector4(0, 0));
            Point(at + new Vector2(-size, size), tint, alpha, new Vector4(0, 1));
            Point(at + new Vector2(size, size), tint, alpha, new Vector4(1, 1));
            Point(at + new Vector2(size, -size), tint, alpha, new Vector4(1, 0));
            mesh.AddTriangle(n, n + 1, n + 2);
            mesh.AddTriangle(n, n + 2, n + 3);
        }

        // ---- the beam through a window: it leaves the arch, widens and ends on the floor ----

        const float Fan = 1.45f; // half its width at the floor, in window widths
        const float Lean = .012f; // how far to the right it has moved when it meets the floor

        /// <summary>Where in its beam a spot lies: across -1 to 1, down 0 (top of the window) to 1 (the floor).</summary>
        static bool InBeam(Rect w, float x, float y, out float across, out float down)
        {
            down = (w.yMax - y) / (w.yMax - .015f);
            across = (x - w.center.x - Lean * down) / (w.width * Mathf.Lerp(.40f, Fan, down));
            return down > 0 && down < 1 && across > -1 && across < 1;
        }

        /// <summary>The clouds outside let through a changing fan of rays.</summary>
        static float Rays(float across, float down, float time, int which)
        {
            float a = Mathf.PerlinNoise(across * 3.1f + time * .045f + 9 * which, time * .07f);
            float b = Mathf.PerlinNoise(across * 9.5f - time * .06f + 30, time * .11f + 9 * which);
            float ray = Mathf.Clamp01((a * .65f + b * .5f - .36f) * 2.1f);
            float edge = 1 - across * across;
            return ray * edge * edge * Mathf.SmoothStep(0, 1, (down - .34f) * 2.6f) * Mathf.Clamp01((1 - down) * 4);
        }

        void Beam(Rect w, float time, int which)
        {
            const int across = 56, down = 12;
            float strength = which == 0 ? .80f : .52f;
            int first = mesh.currentVertCount;
            for (int i = 0; i <= across; i++)
                for (int j = 0; j <= down; j++)
                {
                    float s = i / (float)across * 2 - 1, d = j / (float)down;
                    float x = w.center.x + Lean * d + s * w.width * Mathf.Lerp(.40f, Fan, d);
                    Point(At(x, w.yMax - d * (w.yMax - .015f)), Sun, strength * Rays(s, d, time, which), Solid);
                    if (i == 0 || j == 0) continue;
                    int n = first + i * (down + 1) + j;
                    mesh.AddTriangle(n - down - 2, n - down - 1, n);
                    mesh.AddTriangle(n - down - 2, n, n - 1);
                }
        }

        // ---- the light out of an open door: over the threshold, down the steps, towards you ----

        void Spill(Rect o, float share, float time)
        {
            const int across = 24, down = 6;
            int first = mesh.currentVertCount;
            float foot = Mathf.Max(0, o.yMin - .13f), breath = .9f + .1f * HallLamps.Wander(time * .7f, 3);
            for (int i = 0; i <= across; i++)
                for (int j = 0; j <= down; j++)
                {
                    float s = i / (float)across * 2 - 1, d = j / (float)down;
                    float x = o.center.x + s * o.width * Mathf.Lerp(.30f, .95f, d), edge = 1 - s * s;
                    float ray = .7f + .3f * HallLamps.Wander(s * 4 + time * .12f, 60);
                    Point(At(x, Mathf.Lerp(o.yMin + .03f, foot, d)), Warm, .40f * share * breath * ray * edge * Mathf.Sin(Mathf.PI * Mathf.Clamp01(d * .8f + .2f)), Solid);
                    if (i == 0 || j == 0) continue;
                    int n = first + i * (down + 1) + j;
                    mesh.AddTriangle(n - down - 2, n - down - 1, n);
                    mesh.AddTriangle(n - down - 2, n, n - 1);
                }
        }

        // ---- lanterns ----

        void Halo(Vector2 at, float radius, float alpha)
        {
            const int around = 28, rings = 7;
            int middle = Point(at, Warm, alpha, Solid);
            for (int k = 1; k <= rings; k++)
                for (int i = 0; i < around; i++)
                {
                    float a = i * 2 * Mathf.PI / around, share = k / (float)rings, fall = (1 - share) * (1 - share) / (1 + 5 * share);
                    Point(at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius * share, Warm, alpha * fall, Solid);
                    int n = middle + 1 + (k - 1) * around + i, next = middle + 1 + (k - 1) * around + (i + 1) % around;
                    if (k == 1) mesh.AddTriangle(middle, n, next);
                    else { mesh.AddTriangle(n - around, n, next); mesh.AddTriangle(n - around, next, next - around); }
                }
        }

        /// <summary>A tongue of fire: broad near the wick, licking and leaning more towards its tip.</summary>
        void Tongue(Vector2 foot, float high, float wide, Color32 tint, float alpha, float time, float seed)
        {
            const int steps = 14;
            int first = mesh.currentVertCount;
            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                float body = Mathf.Sin(Mathf.PI * Mathf.Pow(u * .96f + .02f, .55f)) * (1 - .35f * u);
                float lean = Anim.Reduced ? 0 : wide * u * u * (1.1f * HallLamps.Wander(time * 2.4f - u * 1.3f, seed) + .5f * HallLamps.Wander(time * 7 - u * 2.6f, seed + 5));
                var at = foot + new Vector2(lean, high * u);
                float a = alpha * Mathf.Clamp01(u * 5 + .25f) * Mathf.Clamp01((1 - u) * 2.6f);
                Point(at + new Vector2(-wide * body, 0), tint, 0, Solid);
                Point(at, tint, a, Solid);
                Point(at + new Vector2(wide * body, 0), tint, 0, Solid);
                if (i == 0) continue;
                int n = first + i * 3;
                for (int k = 0; k < 2; k++)
                {
                    mesh.AddTriangle(n - 3 + k, n + k, n + k + 1);
                    mesh.AddTriangle(n - 3 + k, n + k + 1, n - 2 + k);
                }
            }
        }

        void Lantern(Vector2 lamp, int which, float time)
        {
            float unit = r.height * lamps.Scale, level = HallLamps.Flame(which, time);
            var at = At(lamp.x, lamp.y);
            Halo(at, unit * .17f, .10f + .16f * level);
            float high = unit * (.021f + .010f * level);
            var foot = at + new Vector2(0, -unit * .014f);
            Tongue(foot, high * 1.12f, unit * .0072f, new Color32(255, 132, 34, 255), .95f, time, 13.7f * which);
            Tongue(foot + new Vector2(0, unit * .001f), high * .74f, unit * .0045f, new Color32(255, 236, 178, 255), 1, time, 13.7f * which);
            if (Anim.Reduced) return;
            for (int i = 0; i < Sparks; i++) // now and then one climbs out of the lantern's top and dies
            {
                float life = 2.2f + Hash(which * 31 + i) * 1.6f, clock = time / life + Hash(which * 17 + i * 5), age = clock % 1;
                float chance = Hash(Mathf.FloorToInt(clock) * 13 + i * 7 + which);
                if (chance < .45f) continue;
                var up = new Vector2(unit * .016f * HallLamps.Wander(clock * 2.3f, i + chance * 30) * age * 2, unit * (.026f + .10f * age * (.6f + chance * .6f)));
                Grain(at + up, unit * .0019f * (1.2f - age), Warm, Mathf.Clamp01(age * 8) * (1 - age) * (1 - age) * .9f);
            }
        }

        // ---- dust ----

        static float Hash(int n)
        {
            unchecked
            {
                uint h = (uint)n * 2654435761u;
                h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        /// <summary>Dust hangs everywhere in the hall, but you only see it where light catches it.</summary>
        void Motes(float time)
        {
            for (int i = 0; i < Dust; i++)
            {
                float a = Hash(i * 3 + 1), b = Hash(i * 3 + 2), c = Hash(i * 3 + 3);
                int source = i % (lamps.Windows.Length * 3 + openings.Length + 1);
                Rect home; // most of it hangs where a beam can reach it
                if (source < lamps.Windows.Length * 3) { var w = lamps.Windows[source / 3]; home = new Rect(w.center.x - w.width * 1.4f, 0, w.width * 2.8f, w.yMax * .8f); }
                else if (source < lamps.Windows.Length * 3 + openings.Length) { var o = openings[source - lamps.Windows.Length * 3]; home = new Rect(o.x - o.width * .4f, 0, o.width * 1.8f, o.yMax); }
                else home = new Rect(0, 0, 1, .9f);
                // Slow sinking with eddies; it wraps round where nobody sees it.
                float y = Mathf.Repeat(b - time * (.006f + .010f * c), 1), wrap = Mathf.Clamp01(Mathf.Min(y, 1 - y) * 12);
                float x = a + .10f * HallLamps.Wander(time * .07f + 7 * a, i * .37f);
                x = home.x + x * home.width;
                y = home.y + y * home.height + .020f * HallLamps.Wander(time * .11f, i * .61f);
                float light = .07f;
                for (int w = 0; w < lamps.Windows.Length; w++)
                    if (InBeam(lamps.Windows[w], x, y, out float across, out float down)) light += (w == 0 ? 1.6f : 1f) * Rays(across, down, time, w);
                for (int o = 0; o < openings.Length; o++)
                {
                    if (open[o] <= 0) continue;
                    var q = openings[o];
                    float s = Mathf.Abs(x - q.center.x) / (q.width * .8f);
                    if (s < 1 && y < q.yMax) light += open[o] * (1 - s) * .9f;
                }
                foreach (var lamp in lamps.Lamps)
                {
                    float dx = (x - lamp.x) * 2.39f, dy = y - lamp.y;
                    light += .35f * Mathf.Clamp01(1 - (dx * dx + dy * dy) * 30);
                }
                float twinkle = .55f + .45f * Mathf.Sin(time * (.6f + 1.3f * c) + 40 * a); // a flake turns and flashes
                bool close = c > .93f; // a few drift by close to the eye: bigger, softer
                Grain(At(x, y), r.height * (close ? .0060f : .0019f + .0023f * c), Sun, wrap * twinkle * Mathf.Clamp01(light) * (close ? .32f : 1));
            }
        }

        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            mesh = helper;
            r = rectTransform.rect;
            float time = Anim.Now % 3600;
            if (!Anim.Reduced)
            {
                for (int i = 0; i < lamps.Windows.Length; i++) Beam(lamps.Windows[i], time, i);
                for (int i = 0; i < openings.Length; i++) if (open[i] > 0) Spill(openings[i], open[i], time);
            }
            for (int i = 0; i < lamps.Lamps.Length; i++) if (lamps.Lamps[i].x > -.05f && lamps.Lamps[i].x < 1.05f) Lantern(lamps.Lamps[i], i, time);
            if (!Anim.Reduced) Motes(time);
            mesh = null;
        }
    }
}
