using System;
using MTGFabric.Game;
using UnityEngine;

namespace MTGFabric.UI
{
    /// <summary>Original built-in prints shared by deck previews and authorized library backs.</summary>
    public static class CommanderSleeveArt
    {
        public const int Width = 252, Height = 352;
        static Sprite tideweave, emberglass, moonveil;

        public static Sprite For(string choice)
        {
            if (choice == CommanderSleeveChoice.Tideweave) return Make(ref tideweave, choice);
            if (choice == CommanderSleeveChoice.Emberglass) return Make(ref emberglass, choice);
            if (choice == CommanderSleeveChoice.Moonveil) return Make(ref moonveil, choice);
            return TableArt.CardBack;
        }

        static Sprite Make(ref Sprite cached, string choice)
        {
            if (cached != null) return cached;
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, true)
                { name = CommanderSleeveChoice.Label(choice), wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            texture.SetPixels32(choice == CommanderSleeveChoice.Tideweave ? Raster() : Sigil(choice));
            texture.Apply(true, true);
            return cached = Sprite.Create(texture, new Rect(0, 0, Width, Height), new Vector2(.5f, .5f));
        }

        // Two original stamped emblems, not recolours of the same back. The large silhouette
        // must still read at library-pile scale; no text, card identity or external artwork.
        public static Color32[] Sigil(string id)
        {
            bool ember = id == CommanderSleeveChoice.Emberglass;
            if (!ember && id != CommanderSleeveChoice.Moonveil) throw new ArgumentOutOfRangeException(nameof(id));
            var pixels = new Color32[Width * Height];
            for (int y = 0; y < Height; ++y)
            for (int x = 0; x < Width; ++x)
            {
                double u = x - (Width-1)*.5, v = y - (Height-1)*.5;
                double qx = Math.Abs(u) - (Width*.5-15), qy = Math.Abs(v) - (Height*.5-15);
                double edge = 14 - Math.Sqrt(Math.Pow(Math.Max(qx,0),2)+Math.Pow(Math.Max(qy,0),2)) - Math.Min(0,Math.Max(qx,qy));
                int g = ((x*17 ^ y*31 ^ (x*y)) & 7);
                byte alpha = (byte)(255*Math.Min(1,Math.Max(0,edge+.5)));
                var c = ember ? new Color32((byte)(43+g),(byte)(23+g),28,alpha) : new Color32(19,(byte)(23+g),(byte)(45+g),alpha);
                var bright = ember ? new Color32(246,182,95,alpha) : new Color32(215,213,238,alpha);
                var mid = ember ? new Color32(171,76,48,alpha) : new Color32(112,119,174,alpha);
                if (edge > 7 && edge < 11 || edge > 17 && edge < 19) c = mid;
                if (ember)
                {
                    double facet = Math.Abs(u)/58 + Math.Abs(v)/84;
                    if (facet < .90) c = u + v*.3 > 0 ? bright : mid;
                    if (facet < .6 && Math.Abs(u) > 6 && Math.Abs(v) < 48) c = new Color32(94,44,40,alpha);
                    if (Math.Abs(facet - 1.19)<.035 || Math.Abs(u)+Math.Abs(Math.Abs(v)-119)<8) c = bright;
                }
                else
                {
                    double r = u*u + v*v, inner = (u-18)*(u-18)+(v-12)*(v-12);
                    if (r < 60*60 && inner > 53*53) c = bright;
                    if (Math.Abs(Math.Sqrt(r)-76) < 2.5) c = mid;
                    if (Math.Abs(u-24) + Math.Abs(v-11)*.55 < 12 || Math.Abs(u)+Math.Abs(Math.Abs(v)-115)*.65 < 7) c=bright;
                }
                pixels[y*Width+x] = c;
            }
            return pixels;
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
