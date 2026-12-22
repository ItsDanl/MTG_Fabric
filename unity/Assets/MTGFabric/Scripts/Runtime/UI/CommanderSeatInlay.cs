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

        public enum Part { Name, Turn, Life, LowLife }

        static readonly Sprite[] sprites = new Sprite[4];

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
            EdgeLight.On(glow, EdgeLight.Circle, 18, 2);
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
            bool turn = part == Part.Turn, low = part == Part.LowLife;
            bool name = turn || part == Part.Name;
            w = name ? 192 : 90;
            h = name ? 60 : 42;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; ++y)
            for (int x = 0; x < w; ++x)
            {
                int top = h - 1 - y, dx = Math.Min(x, w - 1 - x), dy = Math.Min(y, top);
                int edge = Math.Min(dx, dy);

                const int light = 8; // one flat colour
                var paint = low
                    ? new Color32((byte)(98 + 3 * light), (byte)(12 + light), (byte)(22 + light), 255)
                    : new Color32((byte)(11 + light), (byte)(15 + light), (byte)(13 + light), 255); // ECLIPSE: obsidian
                if (edge == 1) paint = new Color32(6, 9, 8, 255);
                if (edge == 0) paint = new Color32(44, 54, 50, 255);

                // A single cut of gold, never another crown (the command zone already uses one).
                // It sits beside, not behind, the name, and survives a target ring over the portrait.
                if (turn && top < 3) paint = new Color32(111, 220, 168, 255);
                pixels[y * w + x] = paint;
            }
            return pixels;
        }
    }
}
