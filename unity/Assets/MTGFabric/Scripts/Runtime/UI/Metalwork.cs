using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // Flat, precise plates: one solid face, straight corners, a single hairline edge. No cut or round corners,
    // bevels, grain or gradients: card art, spacing and type carry the look. All controls share these textures; the
    // names stay so every caller keeps its finish (Ember = the primary action, Gold/Steel = the table's pair).
    internal static class Metalwork
    {
        public enum Finish { Iron, Jade, Ember, Slate, Gold, Steel }
        static readonly Sprite[] cache = new Sprite[6];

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
            bool main = finish == Finish.Ember || finish == Finish.Gold;
            var image = button.GetComponent<Image>();
            image.sprite = Plate(finish);
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f;
            Surface.Plain(image, main ? Attention.Action : Attention.Quiet,
                main ? Theme.Accent : finish == Finish.Jade ? JadeFace : finish == Finish.Slate ? SlateFace : Theme.ButtonFace);
            // Hover brightens, press darkens, disabled goes grey: each state reads at a glance.
            var states = button.colors;
            states.colorMultiplier = 1.2f;
            states.normalColor = states.selectedColor = new Color(.83f, .83f, .83f);
            states.highlightedColor = main ? new Color(.92f, .92f, .92f) : Color.white;
            states.pressedColor = new Color(.62f, .62f, .62f);
            states.disabledColor = new Color(.45f, .45f, .45f, .55f);
            states.fadeDuration = .08f;
            button.colors = states;
        }
    }
}
