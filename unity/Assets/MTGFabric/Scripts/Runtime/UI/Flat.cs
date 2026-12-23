using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The lobby's and Personalize's building blocks (texts, buttons, fields, placing). Buttons and fields get the game's
    /// one finish from <see cref="Surface"/>; the full-screen backgrounds carry a faint static obsidian texture.
    /// </summary>
    public static class Flat
    {
        /// <summary>The room every menu page keeps between what you read or press and the edge of the screen. Backgrounds, walls
        /// and lists that scroll on may still reach the edge.</summary>
        public const float ScreenEdge = 48;

        static Sprite stone, tick;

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

        /// <summary>The texture itself, wider than any panel (2048 units) so that nobody sees it twice; it has no seam. Its average colour is PanelColor.</summary>
        public static Texture2D Obsidian => obsidian != null ? obsidian : obsidian = RawTexture("UI/obsidian", TextureWrapMode.Repeat);
        static Texture2D obsidian;
        public const float ObsidianSize = 2048;

        /// <summary>What to colour the texture with, to get this colour on average.</summary>
        static Color Tint(Color c) => new Color(c.r / PanelColor.r, c.g / PanelColor.g, c.b / PanelColor.b, c.a);

        /// <summary>A PNG kept as raw bytes in Resources, with smaller copies so that it stays smooth at any size. Null if missing.</summary>
        public static Texture2D RawTexture(string path, TextureWrapMode wrap)
        {
            var bytes = Resources.Load<TextAsset>(path);
            if (bytes == null) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = path, wrapMode = wrap, filterMode = FilterMode.Trilinear };
            if (!tex.LoadImage(bytes.bytes, true)) return null;
            Warm(tex);
            return tex;
        }

        static RenderTexture warm;
        /// <summary>Draws a picture once, unseen: the graphics card takes it in now, not in the frame that first shows it.</summary>
        static void Warm(Texture tex)
        {
            if (warm == null) warm = new RenderTexture(4, 4, 0) { name = "Warm", hideFlags = HideFlags.HideAndDontSave };
            var before = RenderTexture.active;
            Graphics.Blit(tex, warm);
            RenderTexture.active = before;
        }

        /// <summary>The separator: fills a gap where words would say nothing. <paramref name="y"/> is its middle, from the parent's top.</summary>
        public static RectTransform Rule(Transform parent, float y, float width, string material = ProfileLook.Steel)
        {
            var line = Ui.Rect(parent, "Separator").gameObject.AddComponent<RawImage>();
            line.raycastTarget = false;
            line.texture = ProfileLook.Rule(material);
            line.enabled = line.texture != null;
            var rt = line.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1);
            rt.anchoredPosition = new Vector2(0, -y);
            rt.sizeDelta = new Vector2(width, width * 0.08f);
            return rt;
        }

        static Sprite Draw(string name, int size, int border, Color32[] pixels, TextureWrapMode wrap)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = wrap };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0,
                SpriteMeshType.FullRect, Vector4.one * border);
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

        public static Button Paint(Button b, bool main) => Craft.Paint(b, main ? Craft.Kind.Main : Craft.Kind.Quiet);

        /// <summary>A main button that can't be used now keeps its shape and place but loses its colour.</summary>
        public static void SetUsable(Button main, bool usable) => Craft.SetUsable(main, usable);

        /// <summary>From this size on a title is cut in the display face. Headings, names and tabs under it are plain bold, so one thing leads.</summary>
        const float DisplayFrom = 40;

        /// <summary>A screen title (the display face), or a heading on it (plain bold).</summary>
        public static TextMeshProUGUI Title(Transform parent, string text, float size, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, string name = "Title")
        {
            var t = Line(parent, text, size, Ivory, align, name);
            if (Theme.Display != null && size >= DisplayFrom) t.font = Theme.Display;
            t.fontStyle = FontStyles.Bold;
            return t;
        }

        /// <summary>Screen pixels to one layout unit: 1 at 1920x1080, less on a smaller screen.</summary>
        static float PixelsPerUnit => Mathf.Clamp(Mathf.Min(Screen.width / 1920f, Screen.height / 1080f), .6f, 4);

        /// <summary>A line that is never thinner than one real pixel, or a small screen would skip some of them.</summary>
        public static float Hairline => Mathf.Max(1, 1 / PixelsPerUnit);

        /// <summary>Small words stay at least 14 real pixels high on a small screen.</summary>
        static float Readable(float size) => Mathf.Max(size, Mathf.Min(14 / PixelsPerUnit, 22));

        /// <summary>One line of plain text. Names and chat come from other players: never read as formatting.</summary>
        public static TextMeshProUGUI Line(Transform parent, string text, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, string name = "Text")
        {
            // "Midline" centres on the letters actually written, so words with a g or y would sit higher than their neighbours.
            if (align == TextAlignmentOptions.MidlineLeft) align = TextAlignmentOptions.Left;
            else if (align == TextAlignmentOptions.MidlineRight) align = TextAlignmentOptions.Right;
            else if (align == TextAlignmentOptions.Midline) align = TextAlignmentOptions.Center;
            var t = Ui.Text(parent, text, Readable(size), color, align, name);
            t.richText = t.parseCtrlCharacters = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        /// <summary>A tick just before a line of centred text (our fonts have no tick of their own).</summary>
        public static void Tick(TextMeshProUGUI beside, Color color)
        {
            var mark = Ui.Panel(beside.transform, "Tick", color, false);
            mark.sprite = TickSprite;
            var rt = mark.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(1, 0.5f);
            float size = beside.fontSize;
            rt.sizeDelta = new Vector2(size, size);
            float words = beside.GetPreferredValues(beside.text).x;
            beside.margin = new Vector4(size + 8, 0, 0, 0); // the pair stays centred
            rt.anchoredPosition = new Vector2((size + 8) / 2 - words / 2 - 8, 0);
        }

        public static Sprite TickSprite => tick != null ? tick : tick = TickMark();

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
            input.characterLimit = limit;
            input.richText = false;
            input.textComponent.fontSize = 24;
            input.textComponent.richText = input.textComponent.parseCtrlCharacters = false;
            var hint = (TextMeshProUGUI)input.placeholder;
            hint.fontSize = 24;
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
        /// <summary>The face to keep in view, if it is known (from the left, from the top).</summary>
        public Vector2? Face;
        Vector2? faced;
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
            if (view.texture == null || size == box && view.texture == shown && Nullable.Equals(Face, faced)) return;
            box = size;
            faced = Face;
            shown = view.texture;
            view.uvRect = Crop(shown.width, shown.height, size.x, size.y, Focus, Face);
        }

        public static Rect Crop(float width, float height, float boxWidth, float boxHeight, float focus, Vector2? face = null)
        {
            if (width <= 0 || height <= 0 || boxWidth <= 0 || boxHeight <= 0) return new Rect(0, 0, 1, 1);
            float picture = width / height, wanted = boxWidth / boxHeight;
            if (picture > wanted) { float w = wanted / picture; return new Rect(face == null ? (1 - w) / 2 : Mathf.Clamp(face.Value.x - w / 2, 0, 1 - w), 0, w, 1); }
            float h = picture / wanted;
            // A face sits a little above the middle of what is shown.
            return new Rect(0, face == null ? (1 - h) * Mathf.Clamp01(focus) : Mathf.Clamp(1 - face.Value.y - .6f * h, 0, 1 - h), 1, h);
        }
    }
}
