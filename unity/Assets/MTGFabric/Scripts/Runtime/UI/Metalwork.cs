using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // Flat, precise plates: one solid face, straight corners, a single hairline edge. No cut or round corners,
    // bevels, grain or gradients: card art, spacing and type carry the look. All controls share these textures; the
    // names stay so every caller keeps its finish (Ember = the primary action, Gold/Steel = the table's pair).
    internal static class Metalwork
    {
        public enum Finish { Iron, Jade, Ember, Slate, Gold, Steel, Danger }
        static readonly Sprite[] cache = new Sprite[7];

        public static Sprite Plate(Finish finish)
        {
            int key = (int)finish;
            if (cache[key]) return cache[key];
            switch (finish)
            {
                case Finish.Ember: return cache[key] = Flat(finish, "#5FCF9B", "#5FCF9B");
                case Finish.Jade: return cache[key] = Flat(finish, "#0D3125", "#3F9C75");
                case Finish.Slate: return cache[key] = Flat(finish, "#101412", "#2C3330");
                case Finish.Gold: return cache[key] = Flat(finish, "#5FCF9B", "#5FCF9B");
                case Finish.Steel: return cache[key] = Flat(finish, "#121715", "#3A423F");
                default: return cache[key] = Flat(finish, "#151A18", "#3A423F");
            }
        }

        static Sprite blank;
        /// <summary>The same plate in white, for buttons that carry their own tint.</summary>
        public static Sprite Blank => blank ? blank : blank = Flat(Finish.Iron, "#D6D6D6", "#FFFFFF");

        /// <summary>A flat face with a 1 px hairline round a straight-cornered box.</summary>
        static Sprite Flat(Finish finish, string faceHex, string edgeHex)
        {
            const int w = 96, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = finish + " plate", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            Color face = Theme.Hex(faceHex), edge = Theme.Hex(edgeHex);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Min(x, w - 1 - x) + .5f, dy = Mathf.Min(y, h - 1 - y) + .5f;
                    float d = Mathf.Min(dx, dy);
                    Color c = Color.Lerp(edge, face, Mathf.Clamp01(d - 1.2f));
                    c.a = Mathf.Clamp01(d + .5f);
                    pixels[y * w + x] = c;
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect,
                new Vector4(12, 12, 12, 12));
        }

        static readonly Color JadeFace = Theme.Hex("#1D5140"), SlateFace = Theme.Hex("#101513");

        /// <summary>Paints a button: the main action (Ember, Gold) in bright jade with cut corners, the rest quiet.</summary>
        public static void Apply(Button button, Finish finish)
        {
            Craft.Paint(button, finish == Finish.Ember || finish == Finish.Gold ? Craft.Kind.Main
                : finish == Finish.Jade ? Craft.Kind.Chosen : finish == Finish.Danger ? Craft.Kind.Danger : Craft.Kind.Quiet);
        }
    }
}
