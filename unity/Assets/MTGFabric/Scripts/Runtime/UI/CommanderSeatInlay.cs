using System;
using MTGFabric.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Paint for the existing Commander hero badge. Nothing here is a target or owns player state.
    /// The turn cut belongs to the seat, not its ring: the ring can still mean Selected or LegalTarget.
    /// </summary>
    public static class CommanderSeatInlay
    {
        public static bool Applies(HelloMessage hello, StateMessage state) =>
            hello?.gameType == "Commander" && state?.players?.Count >= 3;

        public enum Part { Name, Turn, Life, LowLife, Halo }

        static readonly Sprite[] sprites = new Sprite[5];

        // The portrait is 88 wide. Tuck the nameplate under its centre; end before the zone buttons.
        internal static void Name(RectTransform seat, bool active)
        {
            var image = Ui.Panel(seat, "Seat enamel", Color.white, false);
            image.sprite = Art(active ? Part.Turn : Part.Name);
            var rt = image.rectTransform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(44, -60);
            rt.offsetMax = Vector2.zero;
            // The gold turn cut reaches ten units into the face. Keep it and the seams unbrushed.
            CommanderUiMaterial.Apply(image, inset: 11f);
        }

        // Preserve the original Life object's outline, flashes, numeric animation and hit behaviour.
        internal static void Life(Image plate, bool low)
        {
            var inner = Ui.Panel(plate.transform, "Life enamel", Color.white, false);
            inner.sprite = Art(low ? Part.LowLife : Part.Life);
            Ui.Stretch(inner.rectTransform, 1, 1, 1, 1);
        }

        internal static void Aura(RectTransform ring, Color color)
        {
            // Ui.Glow inherits this ring's upper-left pivot: compensate so it grows about the centre.
            var aura = Ui.Glow(ring, color, 18, new Vector2(-18, 18));
            PortraitHalo(aura);
        }

        internal static void PortraitHalo(Image glow)
        {
            glow.sprite = Art(Part.Halo);
            glow.type = Image.Type.Simple;
        }

        internal static void PriorityBadge(Image badge)
        {
            badge.sprite = Theme.Circle;
            badge.type = Image.Type.Simple;
            badge.color = Tokens.Main(UiState.Priority);
        }

        static Sprite Art(Part part)
        {
            int i = (int)part;
            if (sprites[i] != null) return sprites[i];
            var pixels = Raster(part, out int w, out int h);
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Seat " + part, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return sprites[i] = Sprite.Create(texture, new Rect(0, 0, w, h), Vector2.one * .5f,
                100, 0, SpriteMeshType.FullRect);
        }

        /// <summary>Native badge units, bottom-up. Keep the exact painted pixels testable without a GPU.</summary>
        public static Color32[] Raster(Part part, out int w, out int h)
        {
            bool halo = part == Part.Halo, turn = part == Part.Turn, low = part == Part.LowLife;
            bool name = turn || part == Part.Name;
            w = halo ? 132 : name ? 192 : 90;
            h = halo ? 132 : name ? 60 : 42;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; ++y)
            for (int x = 0; x < w; ++x)
            {
                if (halo)
                {
                    // Both glows use this annulus. Even at the larger priority size its outside edge
                    // ends before the first character at seat x=98 (portrait centre x=44).
                    double u = x + .5 - w / 2, v = y + .5 - h / 2;
                    double a = Math.Max(0, 1 - Math.Abs(Math.Sqrt(u * u + v * v) - 47) / 6);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(255 * a * a));
                    continue;
                }

                int top = h - 1 - y, dx = Math.Min(x, w - 1 - x), dy = Math.Min(y, top);
                int edge = Math.Min(Math.Min(dx, dy), dx + dy - (name ? 2 : 8)); // cut corners
                if (edge < 0) continue;

                // Flat enamel under the names; the shared tile supplies the grain. Preserve the life plate's paint.
                int light = name ? 8 : 14 * y / h + ((x * 17 + y * 43) % 7) / 3 + (y * 13 % 3);
                var paint = low
                    ? new Color32((byte)(98 + 3 * light), (byte)(12 + light), (byte)(22 + light), 255)
                    : new Color32((byte)(11 + light), (byte)(15 + light), (byte)(13 + light), 255); // ECLIPSE: obsidian
                if (edge == 1) paint = new Color32(6, 9, 8, 255);
                if (edge == 0) paint = top < 2 ? new Color32(92, 104, 98, 255) : new Color32(34, 42, 39, 255);

                // A single cut of gold, never another crown (the command zone already uses one).
                // It sits beside, not behind, the name, and survives a target ring over the portrait.
                if (turn && (top < 2 || Math.Abs(x - 41) + top < 11))
                    paint = top == 0 ? new Color32(200, 255, 225, 255) : new Color32(111, 220, 168, 255);
                pixels[y * w + x] = paint;
            }
            return pixels;
        }
    }
}
