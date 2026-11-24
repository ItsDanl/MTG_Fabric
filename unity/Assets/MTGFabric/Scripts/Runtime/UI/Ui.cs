using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Colours and sizes shared by every screen (one visual language, see docs/design/ui-ux-decisions.md).</summary>
    public static class Theme
    {
        public static readonly Color Background = Hex("#0F1218");
        public static readonly Color Panel = Hex("#181D27");
        public static readonly Color PanelLight = Hex("#222938");
        public static readonly Color PanelActive = Hex("#24324A");
        public static readonly Color AllyPanel = Hex("#16292A");
        public static readonly Color Text = Hex("#E6E9EF");
        public static readonly Color TextDim = Hex("#8A93A6");
        public static readonly Color Accent = Hex("#5B8DEF");

        // Highlight language (never colour alone: each also has a text badge on the card).
        public static readonly Color Playable = Hex("#3B82F6");   // blue: you can play/use it
        public static readonly Color AutoTap = Hex("#F59E0B");    // amber: Auto would tap it
        public static readonly Color Selectable = Hex("#F43F5E"); // rose: valid target / pick
        public static readonly Color Chosen = Hex("#FFFFFF");     // white: already chosen
        public static readonly Color Danger = Hex("#E5484D");

        // Card frame colours by colour identity of the mana cost.
        public static readonly Color CardWhite = Hex("#D9D3BE");
        public static readonly Color CardBlue = Hex("#3A6EA5");
        public static readonly Color CardBlack = Hex("#3B3640");
        public static readonly Color CardRed = Hex("#B5483A");
        public static readonly Color CardGreen = Hex("#3E7A48");
        public static readonly Color CardGold = Hex("#B8963E");
        public static readonly Color CardColorless = Hex("#8C8F96");
        public static readonly Color CardLand = Hex("#7A6650");

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }
    }

    /// <summary>Small helpers to build uGUI hierarchies from code.</summary>
    public static class Ui
    {
        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static Image Panel(Transform parent, string name, Color color, bool raycast = true)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        public static TextMeshProUGUI Text(Transform parent, string text, float size, Color? color = null,
            TextAlignmentOptions align = TextAlignmentOptions.TopLeft, string name = "Text")
        {
            var rt = Rect(parent, name);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.color = color ?? Theme.Text;
            t.alignment = align;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Ellipsis;
            return t;
        }

        public static Button Button(Transform parent, string label, UnityAction onClick, float fontSize = 18, string name = null)
        {
            var img = Panel(parent, name ?? ("Button " + label), Theme.PanelLight);
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            b.colors = colors;
            if (onClick != null) b.onClick.AddListener(onClick);
            var t = Text(img.transform, label, fontSize, Theme.Text, TextAlignmentOptions.Center, "Label");
            Stretch(t.rectTransform, 6, 2, 6, 2);
            return b;
        }

        public static void SetLabel(Button b, string label)
        {
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            if (t != null) t.text = label;
        }

        /// <summary>Fill the parent, with margins (left, bottom, right, top).</summary>
        public static RectTransform Stretch(RectTransform rt, float l = 0, float b = 0, float r = 0, float t = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        /// <summary>Anchor to a fraction of the parent (x0,y0)-(x1,y1), with a pixel margin.</summary>
        public static RectTransform Anchor(RectTransform rt, float x0, float y0, float x1, float y1, float margin = 0)
        {
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = new Vector2(margin, margin);
            rt.offsetMax = new Vector2(-margin, -margin);
            return rt;
        }

        public static HorizontalLayoutGroup HRow(RectTransform rt, float spacing = 6, int padding = 4,
            TextAnchor align = TextAnchor.MiddleLeft, bool expandWidth = false)
        {
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = new RectOffset(padding, padding, padding, padding);
            h.childAlignment = align;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = expandWidth;
            h.childForceExpandHeight = true;
            return h;
        }

        public static VerticalLayoutGroup VCol(RectTransform rt, float spacing = 4, int padding = 6)
        {
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(padding, padding, padding, padding);
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return v;
        }

        public static LayoutElement Size(Component c, float preferredWidth = -1, float preferredHeight = -1, float flexibleWidth = -1, float flexibleHeight = -1)
        {
            var le = c.gameObject.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = preferredWidth;
            le.preferredHeight = preferredHeight;
            le.flexibleWidth = flexibleWidth;
            le.flexibleHeight = flexibleHeight;
            return le;
        }

        /// <summary>A vertical scroll view; returns the content transform (which has a VerticalLayoutGroup).</summary>
        public static RectTransform ScrollList(Transform parent, string name, out ScrollRect scroll)
        {
            var viewport = Panel(parent, name, new Color(0, 0, 0, 0.001f));
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30;
            var content = Rect(viewport.transform, "Content");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            VCol(content, 2, 4);
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = (RectTransform)viewport.transform;
            scroll.content = content;
            return content;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var child = t.GetChild(i).gameObject;
                child.SetActive(false); // hide now; Destroy happens at end of frame
                UnityEngine.Object.Destroy(child);
            }
        }

        /// <summary>Adds a click handler to any UI object (uses an invisible Button).</summary>
        public static Button Clickable(GameObject go, Action onClick)
        {
            var b = go.GetComponent<Button>() ?? go.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() => onClick());
            return b;
        }
    }
}
