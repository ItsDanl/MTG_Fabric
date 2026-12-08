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
            ("#26474D", "#132A30"), // teal
            ("#40304F", "#21172C"), // plum
            ("#4C2C30", "#2A1619"), // crimson
            ("#2C3D5C", "#161F33"), // navy
            ("#3F4A2C", "#222914"), // olive
            ("#3B4048", "#1F2329"), // slate
        };

        static readonly Dictionary<int, Sprite> mats = new Dictionary<int, Sprite>();

        /// <summary>
        /// A player's playmat: a softly lit rounded area with a dark bevel and a gold hairline, coloured by seat.
        /// 9-sliced, so it fits any board shape without stretching its corners. A picture in
        /// <c>Resources/Mats/Seat&lt;n&gt;</c> replaces it (custom mats later).
        /// </summary>
        public static Sprite Mat(int seat)
        {
            seat = Mathf.Abs(seat) % MatColours.Length;
            if (mats.TryGetValue(seat, out var cached) && cached != null) return cached;
            var custom = Resources.Load<Texture2D>("Mats/Seat" + seat);
            if (custom != null)
                return mats[seat] = Sprite.Create(custom, new Rect(0, 0, custom.width, custom.height), new Vector2(0.5f, 0.5f));

            const int size = 256, radius = 44;
            Color centre = Theme.Hex(MatColours[seat].centre), edge = Theme.Hex(MatColours[seat].edge), gold = Theme.Gold;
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
                    // Gold hairline just inside the edge.
                    float line = 1 - Mathf.Abs(d + 10f) / 1.3f;
                    if (line > 0) c = Color.Lerp(c, gold, line * 0.38f);
                    float grain = ((float)rng.NextDouble() - 0.5f) * 0.03f;
                    px[y * size + x] = new Color(c.r + grain, c.g + grain, c.b + grain, inside * 0.97f);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var border = new Vector4(radius + 14, radius + 14, radius + 14, radius + 14);
            return mats[seat] = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        }

        static Sprite cardBack;

        /// <summary>
        /// The back of a card: deep blue with a gold frame and a gold diamond in a ring. Libraries and the
        /// opponents' hands show it.
        /// </summary>
        public static Sprite CardBack
        {
            get
            {
                if (cardBack != null) return cardBack;
                const int w = 100, h = 140, radius = 7;
                Color inner = Theme.Hex("#1B2C4A"), outer = Theme.Hex("#0B1324"), gold = Theme.Gold, rim = Theme.Hex("#2A1C10");
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[w * h];
                var box = new Vector4(0.5f, 0.5f, w - 0.5f, h - 0.5f);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float fx = x + 0.5f, fy = y + 0.5f;
                        float d = RoundedBox(fx, fy, box, radius);
                        float alpha = Mathf.Clamp01(0.5f - d);
                        float u = (fx - w / 2f) / (w / 2f), v = (fy - h / 2f) / (h / 2f);
                        var c = Color.Lerp(inner, outer, Mathf.Clamp01(Mathf.Sqrt(u * u + v * v) * 0.8f));
                        if (d > -5) c = rim; // dark outer border, like a printed card's
                        float frame = 1 - Mathf.Abs(d + 8f) / 1.1f; // gold frame line
                        if (frame > 0) c = Color.Lerp(c, gold, frame * 0.8f);
                        // Centre: a ring and a diamond.
                        float r = Mathf.Sqrt(u * u * (w * w) + v * v * (h * h * 0.55f)) / w;
                        float ring = 1 - Mathf.Abs(r - 0.36f) / 0.025f;
                        if (ring > 0) c = Color.Lerp(c, gold, ring * 0.7f);
                        float diamond = Mathf.Abs(u) * 1.0f + Mathf.Abs(v) * 1.25f;
                        if (diamond < 0.24f) c = Color.Lerp(c, gold, Mathf.Clamp01((0.24f - diamond) / 0.04f) * 0.85f);
                        px[y * w + x] = new Color(c.r, c.g, c.b, alpha);
                    }
                tex.SetPixels32(px);
                tex.Apply(false, true);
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
