using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // ECLIPSE (structural pass): flat, precise plates. One flat face, a single hairline edge and small faceted
    // (chamfered) corners: no bevels, grain, gradients, glints or grooves. All controls share these textures; the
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
                case Finish.Ember: return cache[key] = Flat(finish, "#5FCF9B", "#D2F7E5");
                case Finish.Jade: return cache[key] = Flat(finish, "#0D3125", "#3F9C75");
                case Finish.Slate: return cache[key] = Flat(finish, "#101412", "#2C3330");
                case Finish.Gold: return cache[key] = Flat(finish, "#5FCF9B", "#D2F7E5");
                case Finish.Steel: return cache[key] = Flat(finish, "#121715", "#6B716C");
                default: return cache[key] = Flat(finish, "#151A18", "#6B716C");
            }
        }

        static Sprite blank;
        /// <summary>The same cut-corner plate in white, for buttons that carry their own tint.</summary>
        public static Sprite Blank => blank ? blank : blank = Flat(Finish.Iron, "#D6D6D6", "#FFFFFF");

        /// <summary>A flat face with a 1 px hairline round a box whose corners are cut at 45 degrees (6 px).</summary>
        static Sprite Flat(Finish finish, string faceHex, string edgeHex)
        {
            const int w = 96, h = 64, corner = 6;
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
                    float d = Mathf.Min(Mathf.Min(dx, dy), (dx + dy - corner) * .7071f);
                    Color c = Color.Lerp(edge, face, Mathf.Clamp01(d - 1.2f));
                    c.a = Mathf.Clamp01(d + .5f);
                    pixels[y * w + x] = c;
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect,
                new Vector4(12, 12, 12, 12));
        }

        public static void Apply(Button button, Finish finish)
        {
            if (finish == Finish.Gold || finish == Finish.Steel) { ApplyTable(button, finish == Finish.Gold); return; }
            var image = button.GetComponent<Image>();
            image.sprite = Plate(finish);
            image.type = Image.Type.Sliced;
            image.color = Color.white;
            image.pixelsPerUnitMultiplier = 1f;
            var states = button.colors;
            states.colorMultiplier = 1;
            states.normalColor = new Color(.87f, .87f, .87f);
            states.highlightedColor = Color.white;
            states.selectedColor = new Color(1f, .94f, .82f);
            states.pressedColor = new Color(.62f, .59f, .58f);
            states.disabledColor = new Color(.48f, .48f, .48f, .68f);
            states.fadeDuration = .105f;
            button.colors = states;
        }

        // Hover brightens, press darkens, disabled goes grey: each state reads at a glance (no bevel needed).
        static void ApplyTable(Button button, bool gold)
        {
            var image = button.GetComponent<Image>();
            image.sprite = Plate(gold ? Finish.Gold : Finish.Steel);
            image.type = Image.Type.Sliced;
            image.color = Color.white;
            image.pixelsPerUnitMultiplier = 1f;
            var states = button.colors;
            states.colorMultiplier = 1.15f;
            states.normalColor = new Color(.87f, .87f, .87f);
            states.highlightedColor = gold ? new Color(1f, .98f, .92f) : new Color(.95f, .98f, 1f);
            states.selectedColor = states.normalColor;
            states.pressedColor = new Color(.64f, .62f, .6f);
            states.disabledColor = new Color(.42f, .43f, .46f, .55f);
            states.fadeDuration = .08f;
            button.colors = states;
        }
    }
}
