using System;
using System.Collections.Generic;
using System.Linq;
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

        /// <summary>Where the table's decision column sits (TableScreen's rail): width and the action dock's top.</summary>
        public const float DockWidth = 288, DockBottom = 26;

        // A transparent input shield prevents accidental game actions. The log has its own layer.
        // Keep the footer outside the scroll view so even long rules never push the choices away.
        public static RectTransform Question(RectTransform root, string title, string detail, string commander = null,
            Action<RectTransform,float> addArt = null)
        {
            root.GetComponent<Image>().color = Color.clear;
            return PopupQuestionSheet.Create(root, Clean(title), Clean(detail), commander, addArt);
        }

        // DECISION COLUMN (structural pass): a short Forge question (two or three answers) docks in the table's
        // right rail over the action dock, exactly where the table's own questions and instructions sit: one place
        // to read and answer, flat, left aligned, the answers stacked full width (long labels stay whole). The text
        // scrolls inside its own block so the answers never move.
        public static RectTransform DockQuestion(RectTransform root, string title, string detail)
        {
            root.GetComponent<Image>().color = Color.clear;
            var panel = Ui.Panel(root, "Question", new Color(Theme.Panel.r, Theme.Panel.g, Theme.Panel.b, 1f)).rectTransform;
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1, 0);
            float width = DockWidth;
            var body = Ui.ScrollList(panel, "Question text", out var scroll);
            body.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.UpperLeft;
            var kind = Ui.Text(body, "YOUR DECISION", 12, Theme.Gold, TextAlignmentOptions.Left, "Kind");
            kind.characterSpacing = 5;
            kind.fontStyle = FontStyles.Bold;
            var heading = Ui.Text(body, Icons.Symbols(Clean(title)), 21, Color.white, TextAlignmentOptions.Left);
            heading.fontStyle = FontStyles.Bold;
            float height = 22 + heading.GetPreferredValues(heading.text, width - 28, 0).y;
            if (!string.IsNullOrWhiteSpace(detail))
            {
                var rules = Ui.Text(body, Icons.Symbols(Clean(detail)), 16, Theme.TextDim, TextAlignmentOptions.Left);
                height += rules.GetPreferredValues(rules.text, width - 28, 0).y + 8;
            }
            float textLimit = Mathf.Max(120, root.rect.height - DockBottom - 120 - 3 * 56 - 40);
            float textHeight = Mathf.Min(height, textLimit);
            var row = Ui.Rect(panel, "Choices");
            Ui.Anchor(row, 0, 0, 1, 0);
            row.offsetMin = new Vector2(14, 14);
            var v = Ui.VCol(row, 8, 0);
            v.childForceExpandHeight = false;
            v.childControlHeight = true;
            // Three answers at most: room for each, stacked.
            row.offsetMax = new Vector2(-14, 14 + 3 * 60);
            panel.sizeDelta = new Vector2(width, textHeight + 28 + 3 * 60 + 14);
            Ui.Stretch(scroll.viewport, 14, 3 * 60 + 28, 14, 14);
            if (height > textLimit)
            {
                var marker = Ui.Panel(panel, "Scroll position", Theme.Accent, false).rectTransform;
                marker.anchorMin = marker.anchorMax = new Vector2(1, 1);
                marker.pivot = new Vector2(1, 1);
                marker.sizeDelta = new Vector2(3, Mathf.Max(18, textLimit * textLimit / height));
                void Track(float position) => marker.anchoredPosition = new Vector2(-4, -14 - (1 - Mathf.Clamp01(position)) * (textLimit - marker.sizeDelta.y));
                Track(1);
                scroll.onValueChanged.AddListener(p => Track(p.y));
            }
            var line = Ui.Panel(panel, "Accent", Tokens.Main(UiState.Priority), false).rectTransform;
            Ui.Anchor(line, 0, 1, 1, 1);
            line.sizeDelta = new Vector2(0, 2);
            line.anchoredPosition = new Vector2(0, -1);
            panel.anchoredPosition = new Vector2(-12, DockBottom);
            row.gameObject.AddComponent<FitQuestion>().panel = panel;
            return row;
        }

        /// <summary>Shrinks the docked question to the answers it really has (two leave a gap otherwise).</summary>
        sealed class FitQuestion : MonoBehaviour
        {
            public RectTransform panel;
            bool done;
            void LateUpdate()
            {
                if (done || panel == null) return;
                done = true;
                int n = 0;
                foreach (Transform c in transform) if (c.gameObject.activeSelf) n++;
                float spare = (3 - Mathf.Clamp(n, 1, 3)) * 60;
                if (spare <= 0) return;
                var rt = (RectTransform)transform;
                rt.offsetMax -= new Vector2(0, spare);
                panel.sizeDelta -= new Vector2(0, spare);
                var view = panel.GetComponentInChildren<ScrollRect>()?.viewport;
                if (view != null) view.offsetMin -= new Vector2(0, spare);
            }
        }

        public static void Answer(Button button, bool primary)
        {
            if (button.GetComponentInParent<FitQuestion>() != null)
            {
                Ui.TableAction(button, primary);
                Ui.Size(button, -1, 52, 1, 0);
            }
            else PopupSurface.Action(button, primary);
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            Ui.Stretch(label.rectTransform, 16, 7, 16, 7);
            if (label.richText && label.text.Length > 24) Tooltip.Attach(button.GetComponent<Image>(), label.text);
            button.GetComponentInParent<PopupQuestionSheet>()?.Arrange(true);
        }

        /// <summary>The middle column (and the "about" card on the left when there is one).</summary>
        /// <param name="open">Cards to choose from: no panel, they lie on the darkened table and get the light.</param>
        public static RectTransform Column(RectTransform root, CardState about, bool compact = false, bool open = false)
        {
            if (root.TryGetComponent<Image>(out var dim)) dim.color = open ? new Color(0.012f, 0.02f, 0.017f, 0.9f) : new Color(0, 0, 0, DimAlpha);
            bool side = about != null && !about.faceDown;
            if (!compact) PeekButton(root);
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
            if (compact)
            {
                float dock = side ? 0.87f : 0.5f;
                Ui.Anchor(col, side ? 0.22f : 0.21f, dock, side ? 0.87f : 0.79f, dock);
                col.pivot = new Vector2(0.5f, side ? 1f : 0.5f);
                PeekButton(root, col);
                col.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            else
            {
                Ui.Anchor(col, side ? 0.22f : 0.08f, 0.05f, side ? (open ? 0.78f : 0.96f) : 0.92f, 0.92f); // open: centred on the table

                col.gameObject.AddComponent<ColumnFit>();
            }
            if (!open)
            {
                var stone = col.gameObject.AddComponent<Image>();
                stone.raycastTarget = false;
                Surface.Panel(stone, Attention.Answer);
            }
            Ui.VCol(col, compact ? 22 : 14, 30).childAlignment = TextAnchor.UpperCenter;
            return col;
        }

        static bool IsOpen(RectTransform col) => !col.TryGetComponent<Image>(out _);

        /// <summary>
        /// The question alone. Forge sends "Cultivate / its rules / Select up to 2 cards": the card stands beside the
        /// question, so its name and its own rules are not repeated.
        /// </summary>
        internal static (string title, string detail) Ask(string title, string message, CardState about)
        {
            string Plain(string s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", @"[^\p{L}\p{N}+/]+", " ").Trim().ToLowerInvariant();
            var lines = ((title ?? "") + "\n" + (message ?? "")).Split('\n').Select(Clean).Where(x => x.Length > 0).Distinct().ToList();
            if (about != null && !about.faceDown)
            {
                string name = Plain(about.name), rules = Plain(about.text);
                var own = lines.Where(x => Plain(x) != name && !(rules.Length > 0 && Plain(x).Length > 12 && rules.Contains(Plain(x)))).ToList();
                if (own.Count > 0) lines = own;
            }
            return lines.Count == 0 ? ("", null) : (lines[0], lines.Count > 1 ? string.Join("\n", lines.Skip(1)) : null);
        }

        /// <summary>The order a card was picked in, on its lower edge, clear of its name (0: not picked).</summary>
        public static void PickMark(CardWidget w, float scale, int number)
        {
            var mark = w.transform.Find("Pick")?.GetComponent<Image>();
            if (mark == null)
            {
                if (number == 0) return;
                mark = Ui.Panel(w.transform, "Pick", Tokens.Main(UiState.Selected), false);
                mark.sprite = Theme.Circle;
                mark.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                mark.rectTransform.anchorMin = mark.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                mark.rectTransform.sizeDelta = new Vector2(48, 48);
                mark.rectTransform.anchoredPosition = new Vector2(0, -CardWidget.BaseHeight * scale / 2);
                var t = Ui.Text(mark.transform, "", 28, Theme.OnGold, TextAlignmentOptions.Center, "Number");
                t.fontStyle = FontStyles.Bold;
                Ui.Stretch(t.rectTransform);
            }
            var label = mark.GetComponentInChildren<TextMeshProUGUI>(true);
            if (number > 0 && (!mark.gameObject.activeSelf || label.text.Length == 0)) Juice.Punch(mark.rectTransform, 0.3f);
            mark.gameObject.SetActive(number > 0);
            mark.transform.SetAsLastSibling();
            label.text = number.ToString();
        }

        /// <summary>A narrower panel, still centred, for questions that are only text or a number.</summary>
        public static void Narrow(RectTransform col, float width)
        {
            float spare = Mathf.Max(0, col.rect.width - width) / 2;
            col.offsetMin += new Vector2(spare, 0);
            col.offsetMax -= new Vector2(spare, 0);
        }

        /// <summary>
        /// Makes a centre-stage panel exactly as tall as what it holds (a one-line question used to open a near full
        /// screen panel), centred, never taller than the room it was given; longer lists scroll as before.
        /// </summary>
        sealed class ColumnFit : MonoBehaviour
        {
            float low, high;

            void Awake()
            {
                var rt = (RectTransform)transform;
                low = rt.anchorMin.y;
                high = rt.anchorMax.y;
            }

            void LateUpdate()
            {
                var rt = (RectTransform)transform;
                var layout = GetComponent<VerticalLayoutGroup>();
                float room = ((RectTransform)rt.parent).rect.height * (high - low);
                if (layout == null || room <= 0) return;
                float need = layout.padding.vertical;
                int shown = 0;
                foreach (RectTransform child in rt)
                {
                    if (!child.gameObject.activeSelf || child.TryGetComponent<LayoutElement>(out var e) && e.ignoreLayout) continue;
                    float height = LayoutUtility.GetPreferredHeight(child);
                    if (child.TryGetComponent<ScrollRect>(out var scroll) && scroll.content != null)
                        height = scroll.vertical ? scroll.content.rect.height + 2
                            : Mathf.Max(height, LayoutUtility.GetPreferredHeight(scroll.content)); // a sideways strip
                    // Something that only says "give me the rest" (no size of its own): keep the full height.
                    if (height < 1 && LayoutUtility.GetFlexibleHeight(child) > 0) { need = room; shown = 0; break; }
                    need += height;
                    shown++;
                }
                need = Mathf.Min(room, need + Mathf.Max(0, shown - 1) * layout.spacing);
                float middle = (low + high) / 2;
                if (rt.anchorMin.y == middle && Mathf.Abs(rt.rect.height - need) < 1) return;
                rt.anchorMin = new Vector2(rt.anchorMin.x, middle);
                rt.anchorMax = new Vector2(rt.anchorMax.x, middle);
                rt.offsetMin = new Vector2(rt.offsetMin.x, -need / 2);
                rt.offsetMax = new Vector2(rt.offsetMax.x, need / 2);
            }
        }

        /// <summary>
        /// An eye in the top-right corner of a centre-stage view: hold it to look at the table underneath (the view
        /// fades out, nothing on the table can be clicked), let go to come back. For a library search or a long choice
        /// when you want to check the board first.
        /// </summary>
        static void PeekButton(RectTransform root, RectTransform header = null)
        {
            var group = Ui.GetOrAdd<CanvasGroup>(root.gameObject);
            group.alpha = 1; // a redraw never stays faded
            bool compact = header != null;
            var eye = Ui.Round(Ui.Panel((Transform)header ?? root, "Peek", new Color(0.05f, 0.07f, 0.062f, 0.95f)));
            var rt = eye.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.sizeDelta = new Vector2(64, 64);
            rt.anchoredPosition = new Vector2(-24, -24);
            TextMeshProUGUI peekLabel = null;
            if (compact)
            {
                // Ignore column layout; title reserves the upper-right utility area.
                // The existing CanvasGroup override still keeps Peek visible while held.
                eye.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                rt.sizeDelta = new Vector2(144, 48);
                rt.anchoredPosition = new Vector2(-24, -18);
                // A secondary toolbar button: opaque enough to read over the frame,
                // but quieter than the full-width effect plates.
                eye.color = Theme.Hex("#26342F");
                var border = eye.gameObject.AddComponent<Outline>();
                border.effectColor = new Color(.65f, .73f, .79f, .68f);
                border.effectDistance = new Vector2(1, -1);
                peekLabel = Ui.Text(rt, "Peek at table", 21, Theme.Hex("#E1E8EF"), TextAlignmentOptions.Center);
                peekLabel.raycastTarget = false;
                Ui.Stretch(peekLabel.rectTransform, 8, 0, 8, 0);
            }
            else
            {
                Inlay.On(eye, Inlay.Floor, 8, 3);
                rt.sizeDelta = new Vector2(150, 50);
                peekLabel = Ui.Text(rt, "View table", 20, Theme.Hex("#E1E8EF"), TextAlignmentOptions.Center);
                peekLabel.raycastTarget = false;
                Ui.Stretch(peekLabel.rectTransform);
            }
            // The eye stays visible and clickable while the rest of the view is faded.
            Ui.GetOrAdd<CanvasGroup>(eye.gameObject).ignoreParentGroups = true;
            var hold = eye.gameObject.AddComponent<PeekHold>();
            hold.view = group;
            hold.caption = peekLabel;
            Tooltip.Attach(eye, "<b>Look at the table</b>\n<color=#C9CED8>Hold to see the board under this choice.</color>");
        }

        /// <summary>Fades a view out while the pointer is held down on it (see <see cref="PeekButton"/>).</summary>
        sealed class PeekHold : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler,
            UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
        {
            public CanvasGroup view;
            public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) => Set(true);
            public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) => Set(false);
            public TextMeshProUGUI caption;
            public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) => SetCaption(true);
            public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) => SetCaption(false);
            void OnDisable() { Set(false); SetCaption(false); }
            void SetCaption(bool over)
            {
                if (caption != null) caption.color = over ? Theme.Text : Theme.Hex("#E1E8EF");
            }
            void Set(bool peeking)
            {
                if (view == null) return;
                view.alpha = peeking ? 0 : 1;
                // Clicks stay blocked: the faded view's backdrop still covers the table (look, don't touch).
            }
        }

        /// <summary>Big title; Forge's longer text (e.g. the ability's rules) muted below it. Forge's "(123)" ids removed.</summary>
        public static void Title(RectTransform col, string title, string message = null, RectTransform budget = null)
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
            // A tall instruction scrolls within its own heading well instead of pushing controls offscreen.
            var paper = Ui.ScrollList(col, "Heading", out var scroll);
            int reserve = budget == null ? 0 : 160;
            paper.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(0,reserve,0,0);
            var t = Ui.Text(paper, title, 31, Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.fontStyle = FontStyles.Bold;
            t.overflowMode = TextOverflowModes.Overflow;
            bool open = IsOpen(col);
            if (open)
            {
                t.alignment = TextAlignmentOptions.Midline;
                t.fontSize = 36;
                if (Theme.Display != null) { t.font = Theme.Display; t.fontStyle = FontStyles.Normal; }
            }
            TextMeshProUGUI detail = null;
            if (!string.IsNullOrEmpty(message) && message != title)
            {
                detail = Ui.Text(paper, Icons.Symbols(message), 21, budget == null ? Theme.TextDim : Theme.Hex("#CBD5DF"), TextAlignmentOptions.MidlineLeft);
                detail.overflowMode = TextOverflowModes.Overflow;
                if (open) detail.alignment = TextAlignmentOptions.Midline;
            }
            var measure = scroll.gameObject.AddComponent<PopupHeaderFit>();
            measure.Setup(budget != null ? budget : (RectTransform)col.parent, t, detail, reserve);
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
            bool open = IsOpen(col);
            float areaH = root.rect.height * (open ? 0.56f : 0.5f);
            RectTransform holder;
            float scale;
            float contentWidth = Mathf.Max(120,col.rect.width - col.GetComponent<VerticalLayoutGroup>().padding.horizontal);
            if (cards.Count > 10 || (cards.Count >= 5 && contentWidth / cards.Count < 125))
            {
                holder = Ui.ScrollList(col, "Cards", out _);
                Ui.Size(holder.parent.GetComponent<Image>(), -1, -1, -1, 1);
                holder.parent.GetComponent<Image>().color = Color.clear;
                UnityEngine.Object.DestroyImmediate(holder.GetComponent<VerticalLayoutGroup>());
                scale = open ? 1.8f : 1.5f;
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
                // Side by side as long as they stay readable; only then do they overlap.
                if (open) scale = Mathf.Min(scale, Mathf.Max(1.9f, contentWidth / (0.22f + 0.78f * cards.Count) / CardWidget.BaseHeight));
                float cell = CardWidget.BaseHeight * scale, width = contentWidth;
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

        // Command-zone contents can be emblems, tokens or partners. Put full visible names alongside the art;
        // emit only the same visible CardState and pile quantity passed by the caller. No name on a hidden face.
        internal static string ZoneCaption(CardState c) =>
            c == null || c.faceDown ? "Face-down card" : string.IsNullOrWhiteSpace(c.name) ? "Card" : c.name;

        internal static void ZoneCards(RectTransform col, IList<CardState> cards, IList<int> counts,
            Action<int, CardWidget, float> made, Action<int> inspectVisible = null)
        {
            var list = Ui.ScrollList(col, "Cards", out var scroll);
            Ui.Size(scroll,-1,-1,1,1);
            var layout = list.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            const float scale = 1.55f, cell = CardWidget.BaseHeight * scale;
            for (int i=0; i<cards.Count; i++)
            {
                var row = Ui.Round(Ui.Panel(list, "Zone item", Theme.PanelLight, false));
                var flow = Ui.HRow(row.rectTransform,16,10,TextAnchor.MiddleLeft);
                flow.childForceExpandHeight = false;
                Ui.Size(row,-1,-1,1,0).minHeight = cell+20;
                var holder = Ui.Rect(row.transform,"Thumbnail");
                Ui.Size(holder,cell,cell,0,0);
                var w = CardWidget.Create(holder,cards[i],CardHighlight.None,scale,_ => {},_ => {},counts[i]);
                var rt = (RectTransform)w.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.one*.5f;
                rt.anchoredPosition = Vector2.zero;
                // The explicit read-only action is distinct from the thumbnail's Forge selection handler.
                var identity = Ui.Rect(row.transform, "Identity");
                Ui.VCol(identity, 4, 0);
                Ui.Size(identity, 0, -1, 1, 0);
                var text = Ui.Text(identity, ZoneCaption(cards[i]), 25, Theme.Text, TextAlignmentOptions.MidlineLeft, "Card name");
                text.richText = false;
                text.parseCtrlCharacters = false;
                text.fontStyle = FontStyles.Bold;
                text.overflowMode = TextOverflowModes.Overflow;
                var prompt = cards[i].faceDown ? null : Ui.Text(identity, "Hover card to preview. Right-click for details.",
                    17, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Thumbnail controls");
                if (prompt != null) prompt.overflowMode = TextOverflowModes.Overflow;
                bool canRead = !cards[i].faceDown && inspectVisible!=null;
                if (canRead)
                {
                    int index=i;
                    var read=Ui.Button(row.transform, "View card", () => inspectVisible(index), 19, "View card");
                    PopupSurface.Action(read,false);
                    Ui.Size(read,116,48);
                }
                row.gameObject.AddComponent<PopupRowFit>().Setup(text, cell + 36 + (canRead ? 132 : 0), cell + 20, 20, prompt, setChildHeights: true);
                made(i,w,scale);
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
            var knob = Ui.Panel(track.transform, "Knob", on ? Theme.Hex("#06120D") : Theme.Text, false);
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
            Ui.HRow(row, 16, 4, IsOpen(col) ? TextAnchor.MiddleCenter : TextAnchor.MiddleRight);
            Ui.Size(row, -1, 76, -1, 0); // fixed height: no share of leftover space
            return row;
        }

        /// <summary>The gold answer (one per view).</summary>
        public static Button Primary(Transform row, string label, Action onClick)
        {
            var b = Ui.Button(row, label, () => onClick(), 24);
            PopupSurface.Action(b, true);
            Ui.Size(b, 280);
            return b;
        }

        /// <summary>A dark answer, placed before the primary one.</summary>
        public static Button Secondary(Transform row, string label, Action onClick)
        {
            var b = Ui.Button(row, label, () => onClick(), 20);
            Ui.Size(b, 240);
            PopupSurface.Action(b, false);
            b.transform.SetAsFirstSibling();
            return b;
        }
    }
}
