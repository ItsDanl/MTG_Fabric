using System;
using System.Collections.Generic;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The one look for every centre-stage view (Forge's questions, card picks from any zone, zone viewers): a dimmed
    /// table, the card it is about on the left, a big title with Forge's text muted below, the cards large in an
    /// overlapping row (a scrolling grid when there are many), and the answers at the bottom (gold primary, dark
    /// secondary). Built by RequestDialog and the table's card picker alike, so the two can't drift apart.
    /// </summary>
    public static class Stage
    {
        public const float DimAlpha = 0.64f;

        /// <summary>Drawing layers: table cards lifted in the hand 30, views 50, cards lifted inside a view 60, toasts 70,
        /// the hover preview 100, tooltips 200.</summary>
        public const int ViewLayer = 50, ViewCardLayer = 60, ToastLayer = 70;

        /// <summary>
        /// Puts a view (or the toasts) on its own drawing layer, so nothing from the table (a lifted hand card, a
        /// flying card) can draw over it; with its own raycaster so its buttons still get clicks.
        /// </summary>
        public static RectTransform Layer(RectTransform view, int order = ViewLayer)
        {
            var canvas = Ui.GetOrAdd<Canvas>(view.gameObject);
            canvas.overrideSorting = true;
            canvas.sortingOrder = order;
            Ui.GetOrAdd<GraphicRaycaster>(view.gameObject);
            return view;
        }

        // A transparent input shield prevents accidental game actions. The log has its own layer.
        // Keep the footer outside the scroll view so even long rules never push the choices away.
        public static RectTransform Question(RectTransform root, string title, string detail)
        {
            root.GetComponent<Image>().color = Color.clear;
            var panel = Ui.Round(Ui.Panel(root, "Question", Theme.Hex("#101E2C"))).rectTransform;
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            float width = Mathf.Min(690, root.rect.width * 0.60f);
            var body = Ui.ScrollList(panel, "Question text", out var scroll);
            Ui.Stretch(scroll.viewport, 18, 76, 18, 14);
            var heading = Ui.Text(body, Icons.Symbols(Clean(title)), 25, Color.white, TextAlignmentOptions.Center);
            heading.fontStyle = FontStyles.Bold;
            float height = heading.GetPreferredValues(heading.text, width - 48, 0).y;
            if (!string.IsNullOrWhiteSpace(detail))
            {
                var rules = Ui.Text(body, Icons.Symbols(Clean(detail)), 18, Theme.TextDim, TextAlignmentOptions.Center);
                height += rules.GetPreferredValues(rules.text, width - 48, 0).y + 8;
            }
            float limit = root.rect.height * 0.42f;
            panel.sizeDelta = new Vector2(width, Mathf.Min(height + 110, limit));
            if (height + 110 > limit)
            {
                var marker = Ui.Panel(panel, "Scroll position", Theme.Accent, false).rectTransform;
                marker.anchorMin = marker.anchorMax = new Vector2(1, 1);
                marker.pivot = new Vector2(1, 1);
                marker.sizeDelta = new Vector2(3, Mathf.Max(18, (limit - 90) * (limit - 90) / height));
                void Track(float position) => marker.anchoredPosition = new Vector2(-8, -14 - (1 - Mathf.Clamp01(position)) * (limit - 90 - marker.sizeDelta.y));
                Track(1);
                scroll.onValueChanged.AddListener(v => Track(v.y));
            }
            var line = Ui.Panel(panel, "Accent", Theme.Hex("#69DFCD"), false).rectTransform;
            Ui.Anchor(line, 0.34f, 1, 0.66f, 1);
            line.sizeDelta = new Vector2(0, 3);
            var row = Ui.Rect(panel, "Choices");
            Ui.Anchor(row, 0, 0, 1, 0);
            row.offsetMin = new Vector2(18, 14);
            row.offsetMax = new Vector2(-18, 66);
            Ui.HRow(row, 12, 0, TextAnchor.MiddleCenter, true);
            return row;
        }

        public static void Answer(Button button, bool primary)
        {
            if (primary) Ui.Primary(button); else Theme.Ghost(button);
            Ui.Size(button, 0, 52, 1, 0);
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            label.enableAutoSizing = true;
            label.fontSizeMax = 20;
            label.fontSizeMin = 13;
            if (label.text.Length > 24) Tooltip.Attach(button.GetComponent<Image>(), label.text);
        }

        /// <summary>The middle column (and the "about" card on the left when there is one).</summary>
        public static RectTransform Column(RectTransform root, CardState about)
        {
            PeekButton(root);
            if (about != null && !about.faceDown)
            {
                var holder = Ui.Rect(root, "About");
                Ui.Anchor(holder, 0.02f, 0.2f, 0.2f, 0.8f);
                float aboutScale = Mathf.Min(root.rect.height * 0.42f / CardWidget.BaseHeight, 2.6f);
                var w = CardWidget.Create(holder, about.Face(), CardHighlight.None, aboutScale, _ => { }, _ => { });
                var wr = (RectTransform)w.transform;
                wr.anchorMin = wr.anchorMax = new Vector2(0.5f, 0.5f);
            }
            var col = Ui.Rect(root, "Column");
            bool side = about != null && !about.faceDown;
            Ui.Anchor(col, side ? 0.22f : 0.08f, 0.05f, side ? 0.96f : 0.92f, 0.92f);
            Ui.VCol(col, 14, 0).childAlignment = TextAnchor.UpperCenter;
            return col;
        }

        /// <summary>
        /// An eye in the top-right corner of a centre-stage view: hold it to look at the table underneath (the view
        /// fades out, nothing on the table can be clicked), let go to come back. For a library search or a long choice
        /// when you want to check the board first.
        /// </summary>
        static void PeekButton(RectTransform root)
        {
            var group = Ui.GetOrAdd<CanvasGroup>(root.gameObject);
            group.alpha = 1; // a redraw never stays faded
            var eye = Ui.Round(Ui.Panel(root, "Peek", new Color(0.05f, 0.07f, 0.1f, 0.95f)));
            var rt = eye.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.sizeDelta = new Vector2(64, 64);
            rt.anchoredPosition = new Vector2(-24, -24);
            var rim = eye.gameObject.AddComponent<Outline>();
            rim.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.6f);
            rim.effectDistance = new Vector2(1.5f, -1.5f);
            // An eye drawn from shapes: a gold almond (a squashed ring) and a pupil.
            var white = Ui.Panel(rt, "Eye", Theme.Gold, false);
            white.sprite = Theme.Circle;
            white.rectTransform.sizeDelta = new Vector2(38, 22);
            var iris = Ui.Panel(rt, "Iris", new Color(0.05f, 0.07f, 0.1f), false);
            iris.sprite = Theme.Circle;
            iris.rectTransform.sizeDelta = new Vector2(14, 14);
            var pupil = Ui.Panel(rt, "Pupil", Theme.Gold, false);
            pupil.sprite = Theme.Circle;
            pupil.rectTransform.sizeDelta = new Vector2(5, 5);
            // The eye stays visible and clickable while the rest of the view is faded.
            Ui.GetOrAdd<CanvasGroup>(eye.gameObject).ignoreParentGroups = true;
            eye.gameObject.AddComponent<PeekHold>().view = group;
            Tooltip.Attach(eye, "<b>Look at the table</b>\n<color=#C9CED8>Hold to see the board under this choice.</color>");
        }

        /// <summary>Fades a view out while the pointer is held down on it (see <see cref="PeekButton"/>).</summary>
        sealed class PeekHold : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler
        {
            public CanvasGroup view;
            public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) => Set(true);
            public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) => Set(false);
            void OnDisable() => Set(false);
            void Set(bool peeking)
            {
                if (view == null) return;
                view.alpha = peeking ? 0 : 1;
                // Clicks stay blocked: the faded view's backdrop still covers the table (look, don't touch).
            }
        }

        /// <summary>Big title; Forge's longer text (e.g. the ability's rules) muted below it. Forge's "(123)" ids removed.</summary>
        public static void Title(RectTransform col, string title, string message = null)
        {
            title = Clean(title);
            message = message?.Replace("card(s)", "cards");
            // "Player 1 (deck) activated Archdruid's Charm - Choose a mode": the card is on the left, the question is enough.
            var who = System.Text.RegularExpressions.Regex.Match(title, @"^.+? (?:activated|cast|triggered) .+? - (.+)$");
            if (who.Success) title = who.Groups[1].Value.Trim();
            message = Clean(message);
            // Forge often packs "Card - rules text" into one string: first line big, the rest muted.
            int nl = title.IndexOf('\n');
            if (nl > 0 && string.IsNullOrEmpty(message)) { message = title.Substring(nl + 1).Trim(); title = title.Substring(0, nl).Trim(); }
            var t = Ui.Text(col, title, 34, Color.white, TextAlignmentOptions.Center);
            t.fontStyle = FontStyles.Bold;
            if (Theme.Display != null) t.font = Theme.Display;
            t.enableAutoSizing = true; // long titles shrink, then wrap
            t.fontSizeMin = 22;
            t.fontSizeMax = 34;
            t.overflowMode = TextOverflowModes.Overflow;
            if (!string.IsNullOrEmpty(message) && message != title)
                Ui.Text(col, Icons.Symbols(message), 21, Theme.TextDim, TextAlignmentOptions.Center);
        }

        /// <summary>Forge's ids "(123)" and its leading "- " (ability descriptions) removed.</summary>
        static string Clean(string s) =>
            string.IsNullOrEmpty(s) ? s ?? "" : System.Text.RegularExpressions.Regex.Replace(
                System.Text.RegularExpressions.Regex.Replace(s, @" \(\d+\)", ""), @"(?m)^\s*-\s+", "").Trim();

        /// <summary>
        /// Cards large: an overlapping row with hover lift, or a scrolling grid for more than 10. <paramref name="made"/>
        /// gets each widget (index into <paramref name="cards"/>) to wire clicks and highlights.
        /// </summary>
        public static void Cards(RectTransform root, RectTransform col, IList<CardState> cards, IList<int> counts,
            Action<int, CardWidget, float> made)
        {
            float areaH = root.rect.height * 0.5f;
            RectTransform holder;
            float scale;
            if (cards.Count > 10)
            {
                holder = Ui.ScrollList(col, "Cards", out _);
                Ui.Size(holder.parent.GetComponent<Image>(), -1, -1, -1, 1);
                holder.parent.GetComponent<Image>().color = Color.clear;
                UnityEngine.Object.DestroyImmediate(holder.GetComponent<VerticalLayoutGroup>());
                scale = 1.5f;
                var g = holder.gameObject.AddComponent<GridLayoutGroup>();
                g.cellSize = new Vector2(CardWidget.BaseHeight * scale, CardWidget.BaseHeight * scale);
                g.spacing = new Vector2(-CardWidget.BaseHeight * scale * 0.22f, 6);
                g.childAlignment = TextAnchor.UpperCenter;
            }
            else
            {
                holder = Ui.Rect(col, "Cards");
                Ui.Size(holder, -1, areaH, -1, 1);
                scale = areaH * 0.9f / CardWidget.BaseHeight;
                float cell = CardWidget.BaseHeight * scale, width = root.rect.width * 0.8f;
                float step = Mathf.Min(cell * 0.78f, cards.Count > 1 ? (width - cell) / (cards.Count - 1) : cell);
                Ui.HRow(holder, step - cell, 0, TextAnchor.MiddleCenter).childForceExpandHeight = false;
            }
            for (int i = 0; i < cards.Count; i++)
            {
                var w = CardWidget.Create(holder, cards[i], CardHighlight.None, scale, _ => { }, _ => { },
                    counts == null ? 1 : counts[i]);
                w.gameObject.AddComponent<HoverLift>();
                made(i, w, scale);
            }
        }

        /// <summary>A muted line in the middle (e.g. "Empty.").</summary>
        public static void Note(RectTransform col, string text)
        {
            var t = Ui.Text(col, text, 20, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Size(t, -1, -1, -1, 1);
        }

        /// <summary>
        /// A wide on/off row (settings): the label left, a switch right (gold track, knob right when on). Clicking
        /// anywhere on the row calls <paramref name="set"/> with the new value; the caller saves it and redraws.
        /// </summary>
        public static void Switch(RectTransform list, string label, bool on, Action<bool> set)
        {
            var row = Ui.Round(Ui.Panel(list, "Option " + label, on ? Theme.PanelActive : Theme.Panel));
            Ui.Size(row, -1, 52);
            var t = Ui.Text(row.transform, label, 20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.raycastTarget = false;
            Ui.Stretch(t.rectTransform, 20, 0, 70, 0);
            var track = Ui.Round(Ui.Panel(row.transform, "Switch", on ? Theme.Accent : Theme.Steel, false));
            track.rectTransform.anchorMin = track.rectTransform.anchorMax = track.rectTransform.pivot = new Vector2(1, 0.5f);
            track.rectTransform.sizeDelta = new Vector2(46, 24);
            track.rectTransform.anchoredPosition = new Vector2(-18, 0);
            var knob = Ui.Panel(track.transform, "Knob", on ? Theme.Hex("#2A1606") : Theme.Text, false);
            knob.sprite = Theme.Circle;
            knob.rectTransform.anchorMin = knob.rectTransform.anchorMax = knob.rectTransform.pivot = new Vector2(on ? 1 : 0, 0.5f);
            knob.rectTransform.sizeDelta = new Vector2(18, 18);
            knob.rectTransform.anchoredPosition = new Vector2(on ? -3 : 3, 0);
            Ui.Clickable(row.gameObject, () => set(!on));
        }

        /// <summary>The answer row at the bottom.</summary>
        public static RectTransform Footer(RectTransform col)
        {
            var row = Ui.Rect(col, "Footer");
            Ui.HRow(row, 16, 4, TextAnchor.MiddleCenter);
            Ui.Size(row, -1, 76, -1, 0); // fixed height: no share of leftover space
            return row;
        }

        /// <summary>The gold answer (one per view).</summary>
        public static Button Primary(Transform row, string label, Action onClick)
        {
            var b = Ui.Primary(Ui.Button(row, label, () => onClick(), 24));
            Ui.Size(b, 280);
            return b;
        }

        /// <summary>A dark answer, placed before the primary one.</summary>
        public static Button Secondary(Transform row, string label, Action onClick)
        {
            var b = Ui.Button(row, label, () => onClick(), 20);
            Ui.Size(b, 240);
            Theme.Ghost(b);
            b.transform.SetAsFirstSibling();
            return b;
        }
    }
}
