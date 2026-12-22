using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The game's controls, in one place: every button, chosen option, switch, slider, text box and scrollbar is cut
    /// from the same few materials (jade, dark stone, ivory). The pictures are in Resources/Controls and can be
    /// replaced without touching code. What each material says: jade with cut corners = the ONE main action, ivory =
    /// chosen, dark stone = everything else, red stone = ends something.
    /// </summary>
    public static class Craft
    {
        public enum Kind { Quiet, Main, Chosen, Danger }

        const float MainCorner = 0.34f; // of the button's height: the rim and its cut corner
        const float PlainCorner = 0.09f;
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        /// <summary>A picture from Resources (raw PNG or JPG bytes) as a sprite; its rim keeps its shape at any size. Null if missing.</summary>
        public static Sprite Picture(string path, float corner = 0)
        {
            if (sprites.TryGetValue(path, out var known) && known) return known;
            var tex = MTGFabric.UI.Flat.RawTexture(path, TextureWrapMode.Clamp);
            if (tex == null) return null;
            float edge = Mathf.Round(tex.height * corner);
            return sprites[path] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * .5f, 100, 0,
                SpriteMeshType.FullRect, Vector4.one * edge);
        }

        static void Face(Image face, string picture, float corner)
        {
            face.sprite = Picture("Controls/" + picture, corner);
            face.type = Image.Type.Sliced;
            face.color = Color.white;
            Ui.GetOrAdd<RimToHeight>(face.gameObject).Fit();
        }

        /// <summary>Paints a button. Only its look changes: the label's words, size and clicks stay as they are.</summary>
        public static Button Paint(Button b, Kind kind)
        {
            var face = b.GetComponent<Image>();
            face.material = null;
            // A tall one is cut from a larger block, so its stone isn't stretched.
            bool tall = (kind == Kind.Quiet || kind == Kind.Chosen) && ((RectTransform)b.transform).rect.height > 130;
            if (tall && Picture("Controls/" + (kind == Kind.Quiet ? "quiet" : "chosen") + "-tall", .02f) != null)
                Face(face, (kind == Kind.Quiet ? "quiet" : "chosen") + "-tall", .02f);
            else Face(face, kind == Kind.Main ? "main" : kind == Kind.Chosen ? "chosen" : kind == Kind.Danger ? "danger" : "quiet",
                kind == Kind.Main ? MainCorner : PlainCorner);
            var colors = b.colors;
            colors.colorMultiplier = 1.5f; // room to brighten on hover
            float rest = 1 / 1.5f;
            Color Lit(float by) => new Color(rest * by, rest * by, rest * by);
            bool dark = kind == Kind.Quiet || kind == Kind.Danger;
            colors.normalColor = Lit(1);
            colors.selectedColor = Lit(dark ? 1.35f : 1.08f);
            colors.highlightedColor = Lit(dark ? 1.5f : 1.13f);
            colors.pressedColor = Lit(0.78f);
            colors.disabledColor = new Color(rest * .62f, rest * .62f, rest * .62f, .75f);
            colors.fadeDuration = 0.09f;
            b.colors = colors;
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            if (t != null)
            {
                t.color = LabelColor(kind);
                if (Theme.Body != null) t.font = Theme.Body;
                t.fontStyle = FontStyles.Bold;
                t.characterSpacing = 0;
            }
            var sweep = b.transform.Find("Light");
            if (kind == Kind.Main && sweep == null) LightSweep.Add(b);
            else if (sweep != null) sweep.gameObject.SetActive(kind == Kind.Main);
            return b;
        }

        /// <summary>An ivory frame just inside something chosen that is too big to be ivory itself.</summary>
        public static void Frame(Transform parent, float thick)
        {
            var frame = Ui.Stretch(Ui.Rect(parent, "Chosen frame"));
            foreach (var (x0, y0, x1, y1) in new[] { (0, 0, 0, 1), (1, 0, 1, 1), (0, 0, 1, 0), (0, 1, 1, 1) })
            {
                var side = Ui.Panel(frame, "Side", Flat.Ivory, false).rectTransform;
                Ui.Anchor(side, x0, y0, x1, y1);
                side.offsetMin = new Vector2(x0 == 1 ? -thick : 0, y0 == 1 ? -thick : 0);
                side.offsetMax = new Vector2(x1 == 0 ? thick : 0, y1 == 0 ? thick : 0);
            }
        }

        static Color LabelColor(Kind kind) => kind == Kind.Main || kind == Kind.Chosen ? Flat.OnJade
            : kind == Kind.Danger ? Theme.Hex("#FFD9D3") : Flat.Ivory;

        /// <summary>One option of several: ivory when chosen, dark stone when not.</summary>
        public static Button Chosen(Button b, bool on) => Paint(b, on ? Kind.Chosen : Kind.Quiet);

        /// <summary>A main button that can't be used yet keeps its place, size and cut corners; only its colour is gone.</summary>
        public static void SetUsable(Button main, bool usable)
        {
            main.interactable = usable;
            Paint(main, Kind.Main);
            if (usable) return;
            Face(main.GetComponent<Image>(), "main-off", MainCorner);
            var colors = main.colors;
            colors.disabledColor = colors.normalColor; // the picture itself is already unlit
            main.colors = colors;
            main.transform.Find("Light")?.gameObject.SetActive(false);
            main.GetComponentInChildren<TextMeshProUGUI>().color = Theme.Hex("#B9B5A8");
        }

        /// <summary>A switch: jade with its knob to the right when on, dark with its knob to the left when off.</summary>
        public static Image Switch(Transform parent, bool on, float height = 32)
        {
            var img = Ui.Panel(parent, "Switch", Color.white, false);
            img.sprite = Picture("Controls/" + (on ? "switch-on" : "switch-off"));
            img.rectTransform.sizeDelta = new Vector2(height * 2.17f, height);
            return img;
        }

        /// <summary>A slider from 0 to 1 that fills <paramref name="area"/>: a cut groove, jade up to the knob.</summary>
        public static Slider Slide(RectTransform area, float value, Action<float> changed)
        {
            RectTransform Groove(string name, Transform parent, float height)
            {
                var rt = Ui.Rect(parent, name);
                rt.anchorMin = new Vector2(0, .5f);
                rt.anchorMax = new Vector2(1, .5f);
                rt.sizeDelta = new Vector2(0, height);
                return rt;
            }
            Ui.Stretch(Ui.Panel(area, "Reach", Color.clear).rectTransform); // the whole height takes the pointer
            var track = Groove("Track", area, 12).gameObject.AddComponent<Image>();
            track.raycastTarget = false;
            Face(track, "field", PlainCorner);
            var fillArea = Groove("Fill Area", area, 6);
            fillArea.offsetMin = new Vector2(4, -3);
            var fill = Ui.Panel(fillArea, "Fill", Flat.Jade, false);
            fill.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = Ui.Stretch(Ui.Rect(area, "Handle Area"), 16, 0, 16, 0);
            var handle = Ui.Panel(handleArea, "Handle", Color.white);
            handle.sprite = Picture("Controls/knob");
            handle.preserveAspect = true;
            handle.rectTransform.sizeDelta = new Vector2(34, 0);
            var slider = area.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = 0;
            slider.maxValue = 1;
            slider.value = value;
            slider.onValueChanged.AddListener(v => changed(v));
            return slider;
        }

        /// <summary>The one look of a box you type in.</summary>
        public static void Field(TMP_InputField input)
        {
            Face(input.GetComponent<Image>(), "field", PlainCorner);
            input.textComponent.color = Flat.Ivory;
            if (Theme.Body != null) input.fontAsset = Theme.Body;
            if (input.placeholder is TextMeshProUGUI hint)
            {
                hint.color = Theme.Hex("#A39E91");
                hint.fontStyle = FontStyles.Normal;
            }
            if (input.textViewport != null) Ui.Stretch(input.textViewport, 16, 6, 16, 6);
            input.caretColor = Flat.Jade;
            input.customCaretColor = true;
        }

        /// <summary>A thin bar at a list's right edge that shows there is more; it is gone when everything fits.</summary>
        public static void Bar(ScrollRect scroll)
        {
            var groove = Ui.Panel(scroll.transform, "Scrollbar", new Color(0, 0, 0, .35f));
            var rt = groove.rectTransform;
            rt.anchorMin = new Vector2(1, 0);
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(1, .5f);
            rt.sizeDelta = new Vector2(8, 0);
            var thumb = Ui.Panel(groove.transform, "Thumb", Theme.Hex("#7C8580"));
            thumb.rectTransform.sizeDelta = Vector2.zero;
            var bar = groove.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = thumb.rectTransform;
            bar.targetGraphic = thumb;
            bar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        /// <summary>Whatever the bottom edge of a list cuts through fades out there. Leave that much room under its last row.</summary>
        public static void FadeEnd(ScrollRect scroll, int height)
        {
            // The mask fades both ends, so its top is moved out of sight.
            var cut = scroll.GetComponent<RectMask2D>();
            cut.softness = new Vector2Int(0, height);
            cut.padding = new Vector4(0, 0, 0, -height);
        }

        /// <summary>The page you are on, in a list of pages: ivory words with a line under them. No plate.</summary>
        public static Button Tab(Transform parent, string label, float size, Action onClick, string name)
        {
            var b = Ui.Button(parent, label, () => onClick(), size, name);
            var face = b.GetComponent<Image>();
            face.sprite = null;
            face.color = Color.clear;
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            if (Theme.Display != null) t.font = Theme.Display;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            Ui.Stretch(t.rectTransform);
            Ui.GetOrAdd<TabLook>(b.gameObject);
            return b;
        }

        public static void SetTab(Button tab, bool on) => Ui.GetOrAdd<TabLook>(tab.gameObject).On = on;

        /// <summary>Keeps a picture's rim in proportion to the control's height.</summary>
        sealed class RimToHeight : MonoBehaviour
        {
            void OnEnable() => Fit();
            void OnRectTransformDimensionsChange() => Fit();
            public void Fit()
            {
                var img = GetComponent<Image>();
                float height = ((RectTransform)transform).rect.height;
                if (img == null || img.sprite == null || height <= 0) return;
                img.pixelsPerUnitMultiplier = img.sprite.rect.height / (img.sprite.border.y < img.sprite.rect.height * .05f ? height : Mathf.Min(height, 150));
            }
        }
    }

    /// <summary>Says which option of a row is chosen, for the keyboard's first stop.</summary>
    public sealed class ChosenMark : MonoBehaviour { public bool On; }

    /// <summary>A page name: dim at rest, ivory under the pointer, and a line under the one you are on.</summary>
    public sealed class TabLook : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        bool on, over, focused;
        TextMeshProUGUI label;
        Image line;
        float shown;

        public bool On { get => on; set { on = value; } }
        public void OnPointerEnter(PointerEventData e) => over = true;
        public void OnPointerExit(PointerEventData e) => over = false;
        public void OnSelect(BaseEventData e) => focused = true;
        public void OnDeselect(BaseEventData e) => focused = false;
        void OnDisable() => over = focused = false;

        void LateUpdate()
        {
            if (label == null) label = GetComponentInChildren<TextMeshProUGUI>();
            if (line == null)
            {
                line = Ui.Panel(label.transform, "Current", Flat.Ivory, false);
                var rt = line.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0, .5f);
                rt.pivot = new Vector2(0, .5f);
            }
            float want = on ? 1 : over || focused ? .35f : 0;
            shown = Anim.Reduced ? want : Mathf.MoveTowards(shown, want, Anim.Dt * 7);
            label.color = Color.Lerp(Flat.Dim, Flat.Ivory, on ? 1 : over || focused ? .8f : 0);
            float width = Mathf.Min(label.preferredWidth, label.rectTransform.rect.width);
            line.rectTransform.anchoredPosition = new Vector2(0, -label.fontSize * .78f);
            line.rectTransform.sizeDelta = new Vector2(width * shown, 3);
        }
    }

    /// <summary>Light crossing the main button's polished stone every few seconds, and at once when you point at it.</summary>
    public sealed class LightSweep : MonoBehaviour, IPointerEnterHandler
    {
        const float Every = 6.5f, Length = 0.9f;
        static Sprite streak;
        RectTransform clip, beam;
        Button button;
        float start;

        public static void Add(Button b)
        {
            var clip = Ui.Rect(b.transform, "Light");
            clip.SetAsFirstSibling();
            clip.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            clip.gameObject.AddComponent<RectMask2D>();
            var beam = Ui.Panel(clip, "Beam", new Color(1, 1, 1, .34f), false);
            beam.sprite = Streak();
            var s = Ui.GetOrAdd<LightSweep>(b.gameObject);
            s.clip = clip;
            s.beam = beam.rectTransform;
            s.button = b;
            s.start = Anim.Now + 1.5f;
        }

        public void OnPointerEnter(PointerEventData e) { if (Anim.Now - start > Length) start = Anim.Now; }

        void LateUpdate()
        {
            if (clip == null || !clip.gameObject.activeSelf) return;
            float age = Anim.Now - start;
            if (age > Every) { start = Anim.Now; age = 0; }
            bool run = age >= 0 && age < Length && !Anim.Reduced && (button == null || button.interactable);
            if (beam.gameObject.activeSelf != run) beam.gameObject.SetActive(run);
            if (!run) return;
            var size = ((RectTransform)transform).rect.size;
            float rim = size.y * .12f;
            Ui.Stretch(clip, rim, rim, rim, rim);
            float k = age / Length;
            k = k * k * (3 - 2 * k);
            beam.sizeDelta = new Vector2(size.y * 1.1f, size.y * 1.6f);
            beam.localRotation = Quaternion.Euler(0, 0, -18);
            beam.anchoredPosition = new Vector2(Mathf.Lerp(-size.x * .5f - size.y, size.x * .5f + size.y, k), 0);
        }

        static Sprite Streak()
        {
            if (streak != null) return streak;
            const int w = 64;
            var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false) { name = "Light", wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < w; x++)
            {
                float d = (x + .5f) / w * 2 - 1;
                tex.SetPixel(x, 0, new Color(1, 1, 1, Mathf.Exp(-d * d * 7) * (1 - d * d)));
            }
            tex.Apply(false, true);
            return streak = Sprite.Create(tex, new Rect(0, 0, w, 1), Vector2.one * .5f);
        }
    }
}
