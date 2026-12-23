using System.Collections.Generic;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// Pictures for the table that are drawn in code (no image files): each player's own playmat and the card back
    /// used for libraries and the opponents' hands. An original design, not Magic's printed card back.
    /// </summary>
    public static class TableArt
    {
        // One colour pair per seat (lit centre, edge). Seat 0 is you.
        static readonly (string centre, string edge)[] MatColours =
        {
            ("#1B3B49", "#0C1C2D"), // local, deep teal
            ("#322D4A", "#17162A"), // violet
            ("#412D40", "#221626"), // garnet
            ("#223956", "#101C31"), // cobalt
            ("#233E3D", "#102426"), // jade
            ("#2E384A", "#141E2B"), // slate
        };

        static readonly Dictionary<int, Sprite> mats = new Dictionary<int, Sprite>();
        static readonly Dictionary<int, Texture2D> matSources = new Dictionary<int, Texture2D>();

        /// <summary>The whole picture of a custom mat (its sprite has cut corners).</summary>
        internal static Texture MatPicture(int seat, Sprite mat)
        {
            seat = Mathf.Abs(seat) % MatColours.Length;
            return mats.TryGetValue(seat, out var own) && own == mat && matSources.TryGetValue(seat, out var source) && source != null
                ? source : mat != null ? mat.texture : null;
        }

        internal static bool IsStockMat(int seat, Sprite candidate)
        {
            seat = Mathf.Abs(seat) % MatColours.Length;
            if (!mats.TryGetValue(seat, out var stock) || candidate != stock ||
                !matSources.TryGetValue(seat, out var source)) return false;
            return source == null || CommanderTableSurface.MatchesStockTexture(seat, source);
        }

        /// <summary>
        /// A player's playmat: a softly lit rounded area with a dark bevel and a cool double hairline, coloured by seat.
        /// 9-sliced, so it fits any board shape without stretching its corners. A picture in
        /// <c>Resources/Mats/Seat&lt;n&gt;</c> replaces it (custom mats later).
        /// </summary>
        public static Sprite Mat(int seat)
        {
            seat = Mathf.Abs(seat) % MatColours.Length;
            if (mats.TryGetValue(seat, out var cached) && cached != null) return cached;
            var custom = Resources.Load<Texture2D>("Mats/Seat" + seat);
            matSources[seat] = custom;
            if (custom != null)
            {
                // Painted mats (original art, Resources/Mats): the ornate corners stay whole and the calm middle
                // stretches to the board's shape. Corners about 120 px wide on screen, whatever the picture's size.
                var cut = new Vector4(custom.width * 0.215f, custom.height * 0.28f, custom.width * 0.215f, custom.height * 0.28f);
                custom = Rounded(custom, custom.width * 0.215f / 120f * 32f);
                return mats[seat] = Sprite.Create(custom, new Rect(0, 0, custom.width, custom.height), new Vector2(0.5f, 0.5f),
                    custom.width * 0.215f / 120f * 100f, 0, SpriteMeshType.FullRect, cut);
            }

            const int size = 256, radius = 32;
            Color centre = Theme.Hex(MatColours[seat].centre), edge = Theme.Hex(MatColours[seat].edge), rim = Color.Lerp(centre, Theme.TextDim, .6f);
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            var rng = new System.Random(17 + seat);
            var box = new Vector4(3, 3, size - 3, size - 3);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedBox(x + 0.5f, y + 0.5f, box, radius); // < 0 inside
                    float inside = Mathf.Clamp01(-d / 2.5f);
                    // Lit toward the middle (the middle stretches with the board, so the light follows its shape).
                    float u = (x - size / 2f) / (size / 2f), v = (y - size / 2f) / (size / 2f);
                    var c = Color.Lerp(centre, edge, Mathf.Clamp01(Mathf.Sqrt(u * u * 0.7f + v * v * 0.7f)));
                    // A thin darker bevel at the very edge: the mat has some thickness.
                    if (d > -5) c *= Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(-d / 5f));
                    // Keep the engraved stars inside the fixed corners of the sliced sprite.
                    float outer = Mathf.Clamp01(1 - Mathf.Abs(d + 4) / 1.2f);
                    float inner = Mathf.Clamp01(1 - Mathf.Abs(d + 9) / 1.1f);
                    c = Color.Lerp(c, rim, outer * .48f + inner * .2f);
                    float dx = Mathf.Abs(Mathf.Min(x, size - 1 - x) - 24);
                    float dy = Mathf.Abs(Mathf.Min(y, size - 1 - y) - 24);
                    float star = Mathf.Max(dx, dy) + 3 * Mathf.Min(dx, dy);
                    if (star < 9) c = Color.Lerp(c, rim, .75f * Mathf.Clamp01((9 - star) / 3));
                    float grain = ((float)rng.NextDouble() - 0.5f) * 0.018f;
                    px[y * size + x] = new Color(c.r + grain, c.g + grain, c.b + grain, inside * 0.97f);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var border = new Vector4(radius + 14, radius + 14, radius + 14, radius + 14);
            return mats[seat] = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        }

        /// <summary>
        /// A copy of a painted mat with rounded corners and a dark bevel at its edge, so neighbouring mats read as
        /// separate pieces on the table. <paramref name="radius"/> is in the picture's pixels.
        /// </summary>
        static Texture2D Rounded(Texture2D source, float radius)
        {
            if (!source.isReadable) return source; // import setting lost: the square picture still works
            int w = source.width, h = source.height;
            var px = source.GetPixels32();
            var box = new Vector4(1, 1, w - 1, h - 1);
            float bevel = radius * 0.22f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float d = RoundedBox(x + 0.5f, y + 0.5f, box, radius); // < 0 inside
                    var c = px[y * w + x];
                    float shade = d > -bevel ? Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(-d / bevel)) : 1f;
                    // A faint light hairline just inside the bevel: the mat's edge catches the light.
                    float line = Mathf.Clamp01(1 - Mathf.Abs(d + bevel * 1.4f) / 1.5f) * 0.35f;
                    c.r = (byte)Mathf.Clamp(c.r * shade + 160 * line, 0, 255);
                    c.g = (byte)Mathf.Clamp(c.g * shade + 170 * line, 0, 255);
                    c.b = (byte)Mathf.Clamp(c.b * shade + 190 * line, 0, 255);
                    c.a = (byte)(255 * Mathf.Clamp01(-d / 1.5f));
                    px[y * w + x] = c;
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        static Sprite matLight;

        /// <summary>
        /// Laid over a playmat and stretched to its shape: a soft pool of light in the middle, a faint fabric weave,
        /// and darkness gathering toward the rim. Not sliced, so the light follows the mat's full size.
        /// </summary>
        public static Sprite MatLight
        {
            get
            {
                if (matLight != null) return matLight;
                const int w = 384, h = 216;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float u = (x + 0.5f) / w * 2 - 1, v = (y + 0.5f) / h * 2 - 1;
                        float r = Mathf.Sqrt(u * u + v * v * 1.15f);
                        // Light: a soft warm pool, strongest a little above the middle.
                        float lit = Mathf.Exp(-Mathf.Pow(Mathf.Sqrt(u * u * 0.7f + (v - 0.1f) * (v - 0.1f) * 1.3f) / 0.75f, 2)) * 0.075f;
                        // Rim: shade gathering toward the edges.
                        float dark = Mathf.SmoothStep(0, 1, Mathf.Clamp01((r - 0.45f) / 0.85f)) * 0.38f;
                        float a = lit + dark;
                        // Colour blends smoothly from white (lit) to black (shade): no hard edge between them.
                        float tone = a <= 0 ? 0 : lit / a;
                        px[y * w + x] = new Color(tone, tone, tone * 0.95f, a);
                    }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                return matLight = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
            }
        }

        static Sprite cardBack;

        /// <summary>
        /// The back of a card (our own design, at a printed card's 63 × 88 mm shape and a real card's look: a thick
        /// near-black border, a warm bronze field with a fine grain, a double gold frame and a gold compass star in a
        /// ring). Libraries, opponents' hands and face-down cards show it.
        /// </summary>
        public static Sprite CardBack
        {
            get
            {
                if (cardBack != null) return cardBack;
                if (CommanderSleeveArt.Painted("default") is Sprite painted) return cardBack = painted;
                const int w = 252, h = 352, radius = 14;
                // ECLIPSE: obsidian and jade (a chosen or custom sleeve still replaces it).
                Color border = Theme.Hex("#070908"), fieldIn = Theme.Hex("#1F3A30"), fieldOut = Theme.Hex("#0B1512");
                Color gold = Theme.Hex("#8FD9B5"), goldDark = Theme.Hex("#2C5E4A");
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[w * h];
                var box = new Vector4(0.5f, 0.5f, w - 0.5f, h - 0.5f);
                var rng = new System.Random(11);
                const float borderWidth = 13; // a printed card's black border
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float fx = x + 0.5f, fy = y + 0.5f;
                        float d = RoundedBox(fx, fy, box, radius);
                        float alpha = Mathf.Clamp01(0.5f - d);
                        float u = (fx - w / 2f) / (w / 2f), v = (fy - h / 2f) / (h / 2f);
                        // The field: warm bronze, darker to the edges, with a fine grain.
                        float dist = Mathf.Sqrt(u * u * 0.9f + v * v * 0.7f);
                        var c = Color.Lerp(fieldIn, fieldOut, Mathf.Clamp01(dist * 0.95f));
                        float grain = (float)rng.NextDouble() * 0.06f - 0.03f;
                        c = new Color(c.r + grain, c.g + grain * 0.8f, c.b + grain * 0.6f);
                        // Faint diagonal weave, like a printed pattern.
                        float weave = Mathf.Sin((fx + fy) * 0.35f) * Mathf.Sin((fx - fy) * 0.35f);
                        c = Color.Lerp(c, fieldOut, Mathf.Clamp01(weave) * 0.12f);
                        if (d > -borderWidth) c = border;
                        // Two gold frame lines inside the border.
                        float line1 = 1 - Mathf.Abs(d + borderWidth + 3f) / 1.4f;
                        float line2 = 1 - Mathf.Abs(d + borderWidth + 9f) / 0.9f;
                        if (line1 > 0) c = Color.Lerp(c, gold, line1 * 0.9f);
                        if (line2 > 0) c = Color.Lerp(c, goldDark, line2 * 0.9f);
                        // Centre: a ring with a compass star in it.
                        float px0 = fx - w / 2f, py0 = fy - h / 2f;
                        float r = Mathf.Sqrt(px0 * px0 + py0 * py0);
                        float ring = 1 - Mathf.Abs(r - 70f) / 2.2f;
                        float ring2 = 1 - Mathf.Abs(r - 62f) / 1.1f;
                        if (ring2 > 0) c = Color.Lerp(c, goldDark, ring2 * 0.9f);
                        if (ring > 0) c = Color.Lerp(c, gold, ring * 0.95f);
                        // Star: 4 long points and 4 short ones (a compass rose), by angle.
                        float ang = Mathf.Atan2(py0, px0);
                        float longPt = Mathf.Pow(Mathf.Abs(Mathf.Cos(2 * ang)), 8);
                        float shortPt = Mathf.Pow(Mathf.Abs(Mathf.Sin(2 * ang)), 8);
                        float reach = 12 + 46 * longPt + 22 * shortPt;
                        if (r < reach)
                        {
                            float edge = Mathf.Clamp01((reach - r) / 2f);
                            // Lit on one side of each point, shaded on the other: a bevelled metal star.
                            float side = Mathf.Sin(4 * ang) > 0 ? 1f : 0.72f;
                            c = Color.Lerp(c, gold * side, edge);
                        }
                        // A soft dark halo around the emblem, so it stands off the field.
                        if (r > 72 && r < 92) c = Color.Lerp(c, fieldOut, (1 - Mathf.Abs(r - 82) / 10f) * 0.35f);
                        px[y * w + x] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), alpha);
                    }
                tex.SetPixels32(px);
                tex.Apply(true, true);
                return cardBack = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
            }
        }

        /// <summary>Signed distance (pixels) from (x, y) to a rounded box (x0, y0, x1, y1): negative inside.</summary>
        static float RoundedBox(float x, float y, Vector4 b, float r)
        {
            float cx = (b.x + b.z) / 2, cy = (b.y + b.w) / 2;
            float qx = Mathf.Abs(x - cx) - ((b.z - b.x) / 2 - r), qy = Mathf.Abs(y - cy) - ((b.w - b.y) / 2 - r);
            float ox = Mathf.Max(qx, 0), oy = Mathf.Max(qy, 0);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
        }
    }
}
