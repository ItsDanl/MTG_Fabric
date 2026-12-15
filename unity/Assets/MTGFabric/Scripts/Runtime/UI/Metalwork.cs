using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    // Fixed-size bevels, stretched enamel centre. All controls share these four textures.
    internal static class Metalwork
    {
        public enum Finish { Iron, Jade, Ember, Slate }
        static readonly Sprite[] cache = new Sprite[4];

        public static Sprite Plate(Finish finish)
        {
            int key = (int)finish;
            if (cache[key]) return cache[key];
            bool hot = finish == Finish.Ember, jade = finish == Finish.Jade, slate = finish == Finish.Slate;
            int w = slate ? 640 : 288, h = slate ? 384 : 88;
            int corner = hot ? 15 : 10;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = finish + " inlay", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            Color deep = Theme.Hex(hot ? "#571A0E" : jade ? "#082328" : "#0D1118");
            Color lit = Theme.Hex(hot ? "#C3501E" : jade ? "#216065" : slate ? "#1F2831" : "#323C46");
            Color edge = Theme.Hex(hot ? "#FFE4A0" : jade ? "#99EFE0" : "#B7AC97");
            Color metal = Theme.Hex(hot ? "#A45E21" : jade ? "#357E76" : "#515359");
            Color groove = Theme.Hex("#110F11");
            var pixels = new Color32[w*h];
            var random = new System.Random(159);
            for (int y = 0; y < h; y++)
            {
                float v = y / (h - 1f);
                float brush = 0;
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Min(x, w-1-x), dy = Mathf.Min(y, h-1-y);
                    float d = Mathf.Min(Mathf.Min(dx,dy), (dx + dy - corner) * .7071f);
                    float grain = (float)random.NextDouble() - .5f;
                    brush = brush * .92f + grain * .08f;
                    float cloud = Mathf.PerlinNoise(x * .031f, y * .074f) - .5f;
                    float glint = Mathf.Pow(Mathf.Abs(Mathf.Sin(x * .025f + y * .012f)), 8);
                    float bevel = (y > h/2 ? .62f : .08f) + glint * .43f + grain * .18f;
                    Color rim = Color.Lerp(metal, edge, bevel);
                    float light = .18f + .55f * v + .22f * Mathf.Sin(x * Mathf.PI / w);
                    light += cloud * .22f + brush * .5f;
                    Color face = Color.Lerp(deep, lit, light);
                    face *= .79f + .21f * Mathf.Clamp01((d - 6) / 9) + grain * (slate ? .13f : hot ? .15f : .26f);
                    if (d < 1) face = groove;
                    else if (d < (hot ? 4 : 3)) face = rim * (d < 2 ? 1.12f : .76f);
                    else if (d < 5) face = groove;
                    else if (d < 6.4f) face = Color.Lerp(face, rim, hot ? .9f : .38f);
                    else if (hot && dx < 35 && dy < 26)
                    {
                        // Parallel incisions that taper away from each corner.
                        float diagonal = dx + dy;
                        if (Mathf.Abs(diagonal - 30) < 1 || Mathf.Abs(diagonal - 36) < .8f)
                            face = Color.Lerp(face, rim, Mathf.Clamp01((26 - Mathf.Max(dx,dy)) / 9));
                    }
                    face.a = Mathf.Clamp01(d + 1);
                    pixels[y*w+x] = face;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0,0,w,h), Vector2.one * .5f, 100, 0,
                SpriteMeshType.FullRect, new Vector4(36,26,36,26));
            cache[key] = sprite;
            return sprite;
        }

        public static void Apply(Button button, Finish finish)
        {
            var image = button.GetComponent<Image>();
            image.sprite = Plate(finish);
            image.type = Image.Type.Sliced;
            image.color = Color.white;
            bool primary = finish == Finish.Ember;
            image.pixelsPerUnitMultiplier = primary ? 1.08f : 1.45f;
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
    }
}
