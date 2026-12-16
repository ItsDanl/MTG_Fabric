using System;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>A single shallow cut in the stock stone, below the vignette and all interactive layers.</summary>
    internal static class CommanderRailInlay
    {
        const int Width = 180, Height = 468, Lip = 8;
        static Sprite shared;

        internal static Image Place(Image mat, float railWidth, float seam, float keyCentreFromRight, float aboveKeys)
        {
            if (mat == null || mat.sprite == null || mat.sprite != CommanderTableSurface.Stone) return null;
            if (shared == null)
            {
                var tile = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                {
                    name = "Commander stone incision", filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
                };
                tile.SetPixels32(Paint());
                tile.Apply(false, true);
                shared = Sprite.Create(tile, new Rect(0, 0, Width, Height), Vector2.one * .5f,
                    100, 0, SpriteMeshType.FullRect);
                shared.hideFlags = HideFlags.HideAndDontSave;
            }
            var inset = Ui.Panel(mat.transform, "Stone incision", Color.white, false);
            inset.sprite = shared;
            inset.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var box = inset.rectTransform;
            box.anchorMin = new Vector2(1, 0);
            box.anchorMax = new Vector2(1, seam);
            box.offsetMin = new Vector2(-railWidth, aboveKeys);
            box.offsetMax = new Vector2(-keyCentreFromRight + Lip, Lip);
            return inset;
        }

        // One quarter ellipse tangent to the phase seam and the centre axis of the keys.
        // The two shoulders catch different amounts of light. No panel, glow or moving trace.
        internal static Color32[] Paint()
        {
            const double a = Width - Lip, b = Height - Lip;
            var pixels = new Color32[Width * Height];
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                double u = (x + .5) / a, v = (y + .5) / b;
                double level = u * u + v * v - 1;
                if (Math.Abs(level) > .1) continue;
                double d = level / (2 * Math.Sqrt(u * u / (a * a) + v * v / (b * b)));
                if (d < -4 || d > 5) continue;
                int fleck = (x * 37 + y * 73 + x * y * 17) & 31;
                pixels[y * Width + x] = d < -1 ? new Color32(4, 8, 11, (byte)(96 + fleck))
                    : d < 1 ? new Color32(174, 144, 96, (byte)(48 + fleck))
                    : d < 3 ? new Color32(98, 89, 74, (byte)(39 + fleck))
                    : new Color32(3, 6, 10, (byte)(66 + fleck));
            }
            return pixels;
        }
    }
}
