using System;
using System.Collections.Generic;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>
    /// The built-in borders and titles a player can pick, by the ids that travel to the others. Everything is free.
    /// Borders are drawn here (no image files): flat shapes in one colour, around a round picture.
    /// </summary>
    public static class ProfileLook
    {
        public static readonly IReadOnlyList<(string id, string label)> Borders = new[]
        {
            ("ivory", "Ivory"), ("jade", "Jade"), ("laurel", "Laurel"), ("eclipse", "Eclipse"),
        };

        public static readonly IReadOnlyList<(string id, string label)> Titles = new[]
        {
            ("keeper", "Keeper of the Grove"), ("wings", "Wings of War"), ("tactician", "Table Tactician"),
            ("brewer", "Deck Brewer"), ("stormcaller", "Stormcaller"), ("gravewalker", "Gravewalker"),
            ("dragonfriend", "Friend of Dragons"), ("lastone", "Last One Standing"),
        };

        /// <summary>A title's words, or "" for none or one from a newer version.</summary>
        public static string Title(string id)
        {
            foreach (var t in Titles) if (t.id == id) return t.label;
            return "";
        }

        /// <summary>The border sprite is this much wider than the picture inside it.</summary>
        public const float BorderScale = 1.36f;

        const int Size = 512;
        static readonly Dictionary<string, Sprite> drawn = new Dictionary<string, Sprite>();

        /// <summary>The border's drawing (ivory for none or an unknown one).</summary>
        public static Sprite Border(string id)
        {
            return Drawn(id == "jade" || id == "laurel" || id == "eclipse" ? id : "ivory");
        }

        /// <summary>A thin white ring to tint, the size of a border.</summary>
        public static Sprite Edge => Drawn("edge");

        static Sprite Drawn(string id)
        {
            if (drawn.TryGetValue(id, out var sprite) && sprite != null) return sprite;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
                { name = "Border " + id, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            tex.SetPixels32(Raster(id));
            tex.Apply(true, true);
            return drawn[id] = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f));
        }

        // Every shape is a signed distance in pixels (below 0 = inside), which gives smooth edges at any size.
        internal static Color32[] Raster(string id)
        {
            const float c = Size / 2f;
            float r = c / BorderScale, w = r * 0.085f; // the picture's radius, the ring's width
            Color ivory = Theme.Hex("#E9DFC8"), jade = Flat.Jade, sun = Theme.Hex("#F0C986"), dark = Theme.Hex("#0B0806");
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float px = x + 0.5f - c, py = y + 0.5f - c, d = Mathf.Sqrt(px * px + py * py);
                    if (d < r - w * 0.4f) { pixels[y * Size + x] = new Color32(0, 0, 0, 0); continue; } // the picture's place
                    // Rays and leaves repeat (and mirror) around the ring: fold the point into one of them.
                    float angle = Mathf.Atan2(px, -py); // 0 = straight down, positive to the right
                    Color colour; float dist;
                    if (id == "eclipse")
                    {
                        const int rays = 24;
                        float step = 2 * Mathf.PI / rays;
                        int i = Mathf.RoundToInt(angle / step);
                        float off = (angle - i * step) * d; // sideways from the ray's middle
                        float foot = r + w * 1.15f, tip = r + w * (i % 3 == 0 ? 3.7f : 2.4f);
                        float half = w * 0.72f * Mathf.Clamp01((tip - d) / (tip - foot));
                        float ray = Mathf.Max(Mathf.Max(foot - d, d - tip), (Mathf.Abs(off) - half) * 0.93f);
                        float ring = Mathf.Abs(d - (r + w * 0.45f)) - w * 0.55f;
                        bool onRay = ray < ring;
                        colour = onRay ? sun : dark;
                        dist = Mathf.Min(ray, ring);
                    }
                    else if (id == "laurel")
                    {
                        float ring = Mathf.Abs(d - (r + w * 0.3f)) - w * 0.3f;
                        float leaf = float.MaxValue, side = Mathf.Abs(angle);
                        for (int i = 0; i < 9; i++)
                        {
                            float a = 0.3f + i * 0.275f;
                            if (Mathf.Abs(side - a) > 0.35f) continue;
                            // The leaf's own axes: it leans up along the ring, away from the stem at the bottom.
                            float mid = r + w * 1.95f;
                            float dx = Mathf.Sin(side) * d - Mathf.Sin(a) * mid, dy = -Mathf.Cos(side) * d + Mathf.Cos(a) * mid;
                            float lean = a + 0.62f;
                            float outward = dx * Mathf.Sin(lean) - dy * Mathf.Cos(lean), along = dx * Mathf.Cos(lean) + dy * Mathf.Sin(lean);
                            leaf = Mathf.Min(leaf, Vesica(outward, along, w * 1.55f, w * 0.62f));
                        }
                        dist = Mathf.Min(ring, leaf);
                        colour = jade;
                    }
                    else if (id == "edge")
                    {
                        dist = Mathf.Abs(d - r) - w * 0.25f;
                        colour = Color.white;
                    }
                    else
                    {
                        dist = Mathf.Abs(d - (r + w * 0.5f)) - w * 0.5f;
                        colour = id == "jade" ? jade : ivory;
                    }
                    colour.a = Mathf.Clamp01(0.5f - dist);
                    pixels[y * Size + x] = colour;
                }
            return pixels;
        }

        /// <summary>Distance to a leaf: where two circles overlap. Half its length along <paramref name="along"/>, half its width across.</summary>
        static float Vesica(float across, float along, float halfLength, float halfWidth)
        {
            float shift = (halfLength * halfLength - halfWidth * halfWidth) / (2 * halfWidth), radius = shift + halfWidth;
            across = Mathf.Abs(across) + shift;
            return Mathf.Sqrt(across * across + along * along) - radius;
        }
    }
}
