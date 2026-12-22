using System;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Small pieces shared by the deck screens: the deck editor, the deck library and the art picker.</summary>
    static class DeckParts
    {
        public static readonly Color Well = Theme.Hex("#0B100E"), Ink = Theme.Hex("#2E271C");
        const float CardShape = 1.395f; // height over width

        public static float CardHeight(float width) => width * CardShape;

        /// <summary>A frame of one solid colour just outside a box: what you picked.</summary>
        public static RectTransform Frame(RectTransform box, float width, Color color, string name = "Selected frame")
        {
            var frame = Ui.Stretch(Ui.Rect(box, name), -width, -width, -width, -width);
            for (int i = 0; i < 4; i++)
            {
                var side = Ui.Panel(frame, "Side", color, false).rectTransform;
                bool upright = i < 2;
                float edge = i % 2;
                side.anchorMin = upright ? new Vector2(edge, 0) : new Vector2(0, edge);
                side.anchorMax = upright ? new Vector2(edge, 1) : new Vector2(1, edge);
                side.pivot = upright ? new Vector2(edge, 0.5f) : new Vector2(0.5f, edge);
                side.sizeDelta = upright ? new Vector2(width, 0) : new Vector2(0, width);
                side.anchoredPosition = Vector2.zero;
            }
            return frame;
        }

        /// <summary>A thin bar at the right of a list, only while there is more than fits.</summary>
        public static void Thumb(ScrollRect scroll, float inset = 0)
        {
            var track = Ui.Panel(scroll.viewport, "Scroll", new Color(0, 0, 0, 0.001f)).rectTransform;
            Ui.Anchor(track, 1, 0, 1, 1);
            track.pivot = new Vector2(1, 0.5f);
            track.offsetMin = new Vector2(-14, inset);
            track.offsetMax = new Vector2(0, -inset);
            var area = Ui.Stretch(Ui.Rect(track, "Sliding area"), 6, 0, 0, 0);
            var thumb = Ui.Panel(area, "Thumb", Theme.Hex("#7C7F77"));
            Ui.Stretch(thumb.rectTransform);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.targetGraphic = thumb;
            bar.handleRect = thumb.rectTransform;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        /// <summary>A list whose rows are placed by hand (thousands of layout passes saved): give it its height yourself.</summary>
        public static RectTransform PlainScroll(Transform parent, string name, out ScrollRect scroll)
        {
            var content = Ui.ScrollList(parent, name, out scroll);
            UnityEngine.Object.DestroyImmediate(content.GetComponent<ContentSizeFitter>());
            UnityEngine.Object.DestroyImmediate(content.GetComponent<VerticalLayoutGroup>());
            return content;
        }

        /// <summary>A card-shaped place with a printed card's corners. The picture inside fades in when it is here.</summary>
        public static RawImage CardFace(Transform parent, string name, float width)
        {
            var frame = Ui.Panel(parent, name, Flat.Field);
            Ui.RoundCorners(frame, width);
            return FadeIn.Add(Ui.Rect(frame.transform, "Picture"));
        }

        /// <summary>The colours a deck may use, as mana symbols.</summary>
        public static string Pips(string identity) =>
            Icons.ManaCost(string.Concat(System.Linq.Enumerable.Select(string.IsNullOrEmpty(identity) ? "C" : identity, c => "{" + c + "}")));

        public static TextMeshProUGUI Words(Transform parent, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.TopLeft, bool bold = false, string name = "Text")
        {
            var t = Flat.Line(parent, text, size, color, align, name);
            t.raycastTarget = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            if (bold) t.fontStyle = FontStyles.Bold;
            return t;
        }

        /// <summary>Two or three choices in one sunken strip, of which one is on.</summary>
        public static void PaintSwitch(Button b, bool on)
        {
            b.GetComponent<Image>().color = on ? Flat.Raised : Color.clear;
            b.GetComponentInChildren<TextMeshProUGUI>().color = on ? Flat.Ivory : Flat.Dim;
            Underline(b, on);
        }

        /// <summary>The mark of the choice that is on: an ivory line under it.</summary>
        public static void Underline(Button b, bool on)
        {
            var line = b.transform.Find("On");
            if (line == null)
            {
                if (!on) return;
                line = Flat.AcrossBottom(Ui.Panel(b.transform, "On", Flat.Ivory, false), 0, 3);
            }
            line.gameObject.SetActive(on);
        }
    }

    /// <summary>A picture that appears softly when it arrives instead of popping in.</summary>
    [RequireComponent(typeof(RawImage))]
    sealed class FadeIn : MonoBehaviour
    {
        const float Seconds = 0.15f;
        RawImage view;
        Texture shown;
        float since;

        public static RawImage Add(RectTransform rt)
        {
            var raw = rt.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.enabled = false;
            Ui.Stretch(rt);
            rt.gameObject.AddComponent<FadeIn>();
            return raw;
        }

        void Awake() => view = GetComponent<RawImage>();

        void LateUpdate()
        {
            if (!view.enabled) { shown = null; return; }
            if (view.texture != shown)
            {
                // A new picture over an old one just replaces it; only an empty place fades.
                since = shown == null && !Anim.Reduced ? 0 : Seconds;
                shown = view.texture;
            }
            else if (since >= Seconds) return;
            var c = view.color;
            c.a = Anim.OutQuad(since / Seconds);
            view.color = c;
            since += Anim.Dt;
            if (since >= Seconds) { c.a = 1; view.color = c; }
        }
    }
}
