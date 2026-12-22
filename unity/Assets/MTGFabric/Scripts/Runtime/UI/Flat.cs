using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// How this screen's surfaces look, in one place. Ordinary things are plain squares in one solid colour; the one
    /// <see cref="Main"/> button of a screen has cut corners, so it stands out at a glance; only big panels carry a
    /// faint static obsidian texture. No gradients, rims or glows.
    /// </summary>
    public static class Flat
    {
        const float MainCut = 0.18f; // of the button's height
        const int Cut = 32;
        static Sprite stone, cut, tick;

        /// <summary>The faint obsidian texture, for a big panel (never under a list's rows or on a button).</summary>
        public static Image Textured(Image img, Color color)
        {
            if (Obsidian == null) { img.color = color; return img; }
            if (stone == null) stone = Sprite.Create(obsidian, new Rect(0, 0, obsidian.width, obsidian.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
            img.sprite = stone;
            img.type = Image.Type.Tiled;
            img.color = Tint(color);
            return img;
        }

        /// <summary>The texture itself, 512 units wide and high; it repeats without a seam. Its average colour is PanelColor.</summary>
        public static Texture2D Obsidian => obsidian != null ? obsidian : obsidian = RawTexture("UI/obsidian", TextureWrapMode.Repeat);
        static Texture2D obsidian;

        /// <summary>What to colour the texture with, to get this colour on average.</summary>
        static Color Tint(Color c) => new Color(c.r / PanelColor.r, c.g / PanelColor.g, c.b / PanelColor.b, c.a);

        /// <summary>A PNG kept as raw bytes in Resources, with smaller copies so that it stays smooth at any size. Null if missing.</summary>
        public static Texture2D RawTexture(string path, TextureWrapMode wrap)
        {
            var bytes = Resources.Load<TextAsset>(path);
            if (bytes == null) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = path, wrapMode = wrap, filterMode = FilterMode.Trilinear };
            return tex.LoadImage(bytes.bytes, true) ? tex : null;
        }

        /// <summary>The separator: fills a gap where words would say nothing. <paramref name="y"/> is its middle, from the parent's top.</summary>
        public static void Rule(Transform parent, float y, float width, string material = ProfileLook.Steel)
        {
            var line = Ui.Rect(parent, "Separator").gameObject.AddComponent<RawImage>();
            line.raycastTarget = false;
            line.texture = ProfileLook.Rule(material);
            line.enabled = line.texture != null;
            var rt = line.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1);
            rt.anchoredPosition = new Vector2(0, -y);
            rt.sizeDelta = new Vector2(width, width * 0.08f);
        }

        // A white square with its four corners cut at 45 degrees; the corners keep their shape at any size.
        static Sprite CutCorners()
        {
            const int size = Cut * 3;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fromCorner = Mathf.Min(x, size - 1 - x) + Mathf.Min(y, size - 1 - y) + 1;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01((fromCorner - Cut) * 0.7071f + 0.5f)));
                }
            return Draw("Cut corners", size, Cut, pixels, TextureWrapMode.Clamp);
        }

        static Sprite Draw(string name, int size, int border, Color32[] pixels, TextureWrapMode wrap)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = wrap };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0,
                SpriteMeshType.FullRect, Vector4.one * border);
        }

        /// <summary>Sizes a main button's cut corners to its height.</summary>
        sealed class CutToHeight : MonoBehaviour
        {
            void OnEnable() => OnRectTransformDimensionsChange();
            void OnRectTransformDimensionsChange()
            {
                float height = ((RectTransform)transform).rect.height;
                if (height > 0) GetComponent<Image>().pixelsPerUnitMultiplier = Cut / (height * MainCut);
            }
        }

        public static readonly Color PanelColor = Theme.Hex("#141A18"), Side = Theme.Hex("#101513"), Field = Theme.Hex("#202825"),
            Raised = Theme.Hex("#2A3330"), Jade = Theme.Hex("#6FDCA8"), OnJade = Theme.Hex("#06120D"),
            Ivory = Theme.Hex("#F4EFE3"), Dim = Theme.Hex("#BDB7A8"), Problem = Theme.Hex("#FF9A8F");

        public static RectTransform Panel(Transform parent, string name, Color color, bool raycast = false) =>
            Ui.Panel(parent, name, color, raycast).rectTransform;

        public static Button Quiet(Transform parent, string label, UnityAction onClick, string name = null) =>
            Paint(Ui.Button(parent, label, onClick, 24, name), false);

        public static Button Main(Transform parent, string label, UnityAction onClick, string name = null) =>
            Paint(Ui.Button(parent, label, onClick, 34, name), true);

        public static Button Paint(Button b, bool main)
        {
            var face = b.GetComponent<Image>();
            if (main && cut == null) cut = CutCorners();
            face.sprite = main ? cut : null;
            face.type = main ? Image.Type.Sliced : Image.Type.Simple;
            face.color = main ? Jade : Raised;
            if (main) Ui.GetOrAdd<CutToHeight>(b.gameObject);
            var colors = b.colors;
            colors.normalColor = colors.selectedColor = Color.white;
            colors.highlightedColor = main ? new Color(1.12f, 1.12f, 1.12f) : new Color(1.3f, 1.3f, 1.3f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f);
            colors.disabledColor = main ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.55f);
            b.colors = colors;
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            t.color = main ? OnJade : Ivory;
            t.fontStyle = FontStyles.Bold;
            return b;
        }

        /// <summary>A main button that can't be used now keeps its shape and place but loses its colour.</summary>
        public static void SetUsable(Button main, bool usable)
        {
            main.interactable = usable;
            main.GetComponent<Image>().color = usable ? Jade : Raised;
            main.GetComponentInChildren<TextMeshProUGUI>().color = usable ? OnJade : Dim;
        }

        /// <summary>A name or a screen title: the display face.</summary>
        public static TextMeshProUGUI Title(Transform parent, string text, float size, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, string name = "Title")
        {
            var t = Line(parent, text, size, Ivory, align, name);
            if (Theme.Display != null) t.font = Theme.Display;
            t.fontStyle = FontStyles.Bold;
            return t;
        }

        /// <summary>One line of plain text. Names and chat come from other players: never read as formatting.</summary>
        public static TextMeshProUGUI Line(Transform parent, string text, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, string name = "Text")
        {
            var t = Ui.Text(parent, text, size, color, align, name);
            t.richText = t.parseCtrlCharacters = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        /// <summary>A tick just before a line of centred text (our fonts have no tick of their own).</summary>
        public static void Tick(TextMeshProUGUI beside, Color color)
        {
            if (tick == null) tick = TickMark();
            var mark = Ui.Panel(beside.transform, "Tick", color, false);
            mark.sprite = tick;
            var rt = mark.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(1, 0.5f);
            float size = beside.fontSize;
            rt.sizeDelta = new Vector2(size, size);
            float words = beside.GetPreferredValues(beside.text).x;
            beside.margin = new Vector4(size + 8, 0, 0, 0); // the pair stays centred
            rt.anchoredPosition = new Vector2((size + 8) / 2 - words / 2 - 8, 0);
        }

        static Sprite TickMark()
        {
            const int size = 64;
            float Line(Vector2 p, Vector2 a, Vector2 b) =>
                (p - a - (b - a) * Mathf.Clamp01(Vector2.Dot(p - a, b - a) / (b - a).sqrMagnitude)).magnitude;
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = new Vector2(i % size + 0.5f, i / size + 0.5f);
                float d = Mathf.Min(Line(p, new Vector2(9, 32), new Vector2(25, 15)), Line(p, new Vector2(25, 15), new Vector2(55, 50)));
                pixels[i] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(5 - d)));
            }
            return Draw("Tick", size, 0, pixels, TextureWrapMode.Clamp);
        }

        /// <summary>A one-line box to type in.</summary>
        public static TMP_InputField Input(Transform parent, string placeholder, int limit)
        {
            var input = MenuScreen.Input(parent, placeholder, false);
            var face = input.GetComponent<Image>();
            face.sprite = null;
            face.color = Field;
            input.characterLimit = limit;
            input.richText = false;
            input.textComponent.fontSize = 24;
            input.textComponent.richText = input.textComponent.parseCtrlCharacters = false;
            var hint = (TextMeshProUGUI)input.placeholder;
            if (Theme.Body != null) input.fontAsset = Theme.Body;
            hint.fontSize = 24;
            hint.fontStyle = FontStyles.Normal;
            hint.color = Dim;
            Ui.Stretch(input.textViewport, 18, 6, 18, 6);
            return input;
        }

        /// <summary>Places a child from the parent's top left corner: x and y to its corner, then its size.</summary>
        public static RectTransform At(Component c, float x, float y, float width, float height)
        {
            var rt = (RectTransform)c.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        /// <summary>A strip across the parent, measured from its top, with side margins.</summary>
        public static RectTransform Across(Component c, float y, float height, float left = 0, float right = 0)
        {
            var rt = (RectTransform)c.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, -y - height);
            rt.offsetMax = new Vector2(-right, -y);
            return rt;
        }

        /// <summary>A strip across the parent, measured from its bottom, with side margins.</summary>
        public static RectTransform AcrossBottom(Component c, float y, float height, float left = 0, float right = 0)
        {
            var rt = (RectTransform)c.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(1, 0);
            rt.offsetMin = new Vector2(left, y);
            rt.offsetMax = new Vector2(-right, y + height);
            return rt;
        }
    }

    /// <summary>Shows a picture filling its box without stretching it: the overhang is cut, never the shape.</summary>
    [RequireComponent(typeof(RawImage))]
    public sealed class CoverArt : MonoBehaviour
    {
        /// <summary>Which part stays when the picture is taller than its box: 0 = the bottom, 1 = the top.</summary>
        public float Focus = 0.65f;
        RawImage view;
        Vector2 box;
        Texture shown;

        public static RawImage Create(Transform parent, string name, float focus = 0.65f)
        {
            var raw = Ui.Rect(parent, name).gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.enabled = false; // until its picture is here
            raw.gameObject.AddComponent<CoverArt>().Focus = focus;
            Ui.Stretch(raw.rectTransform);
            return raw;
        }

        void Awake() => view = GetComponent<RawImage>();

        void LateUpdate()
        {
            var size = ((RectTransform)transform).rect.size;
            if (view.texture == null || size == box && view.texture == shown) return;
            box = size;
            shown = view.texture;
            view.uvRect = Crop(shown.width, shown.height, size.x, size.y, Focus);
        }

        public static Rect Crop(float width, float height, float boxWidth, float boxHeight, float focus)
        {
            if (width <= 0 || height <= 0 || boxWidth <= 0 || boxHeight <= 0) return new Rect(0, 0, 1, 1);
            float picture = width / height, wanted = boxWidth / boxHeight;
            if (picture > wanted) { float w = wanted / picture; return new Rect((1 - w) / 2, 0, w, 1); }
            float h = picture / wanted;
            return new Rect(0, (1 - h) * Mathf.Clamp01(focus), 1, h);
        }
    }
}
