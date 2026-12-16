using System;
using MTGFabric.Game;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>One original woven-metal print for both the settings thumbnail and the local pile.</summary>
    public static class CommanderSleeveArt
    {
        public const int Width = 252, Height = 352;
        static Sprite tideweave;

        public static Sprite For(string choice)
        {
            if (choice != CommanderSleeveChoice.Tideweave) return TableArt.CardBack;
            if (tideweave != null) return tideweave;
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, true)
                { name = "Tideweave", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            texture.SetPixels32(Raster());
            texture.Apply(true, true);
            return tideweave = Sprite.Create(texture, new Rect(0, 0, Width, Height), new Vector2(.5f, .5f));
        }

        // Match the stock 63:88 sleeve silhouette. Two contrasting bands alternate
        // over and under at the crossings; the large knot survives a 40px library.
        public static Color32[] Raster()
        {
            var pixels = new Color32[Width * Height];
            for (int y = 0; y < Height; ++y)
            for (int x = 0; x < Width; ++x)
            {
                double u = x - (Width - 1) * .5, v = y - (Height - 1) * .5;
                double qx = Math.Abs(u) - ((Width - 1) * .5 - 14);
                double qy = Math.Abs(v) - ((Height - 1) * .5 - 14);
                double dx = Math.Max(qx, 0), dy = Math.Max(qy, 0);
                double edge = 14 - Math.Sqrt(dx * dx + dy * dy) - Math.Min(0, Math.Max(qx, qy));
                byte alpha = (byte)Math.Round(Math.Min(1, Math.Max(0, edge + .5)) * 255);
                var ink = new Color32(8, 17, 27, alpha);
                var color = ink;
                if (edge >= 13)
                {
                    int grain = ((x * 19 + y * 13 + x * y) & 7) + (((x + y) / 4 ^ (x - y + 352) / 4) & 1) * 6;
                    color = new Color32((byte)(10 + grain), (byte)(38 + grain), (byte)(49 + grain), 255);
                    if (edge < 16) color = new Color32(192, 156, 94, 255);
                    else if (edge > 22 && edge < 25) color = new Color32(74, 146, 150, 255);

                    double left = Math.Abs(Math.Abs(u + 24) + Math.Abs(v) * .72 - 52);
                    double right = Math.Abs(Math.Abs(u - 24) + Math.Abs(v) * .72 - 52);
                    bool copper = v > 0 ? left < 13 : right >= 13;
                    double strand = copper ? left : right;
                    if (strand < 13)
                    {
                        if (strand > 9) color = ink;
                        else if (strand > 6) color = copper ? new Color32(157, 100, 58, 255) : new Color32(25, 113, 127, 255);
                        else color = copper ? new Color32(242, 202, 132, 255) : new Color32(86, 218, 202, 255);
                    }
                    if (Math.Abs(u) + Math.Abs(Math.Abs(v) - 109) * .7 < 10)
                        color = new Color32(215, 188, 129, 255);
                }
                pixels[y * Width + x] = color;
            }
            return pixels;
        }
    }
}
