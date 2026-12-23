using MTGFabric.Cards;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Arena-style card preview on hover: a large image of the card (half the screen high) and, beside it, the card's
    /// Oracle text and every keyword with its reminder text (both Forge's), then what is true right now. A hand card
    /// rises in place over the hand at once; a card on the table shows beside it after a short delay. Drawn above
    /// everything, and never blocks clicks.
    /// </summary>
    public sealed class HoverPreview : MonoBehaviour
    {
        const float Delay = 0f, HeightOfScreen = 0.5f, SideWidth = 330, Gap = 14, NoteGap = 3; // the note belongs to its card
        /// <summary>Smaller over the hand, so the neighbouring hand cards stay visible below it.</summary>
        const float HandHeightOfScreen = 0.36f;
        /// <summary>Height of the other side's picture in the text column.</summary>
        const float BackHeight = 230;
        /// <summary>Beside a question's option row: smaller, so it fits beside the question.</summary>
        const float RowHeightOfScreen = 0.42f;
        RectTransform panel, side;
        RawImage image;
        TextMeshProUGUI oracle;
        RectTransform reminders;
        TextMeshProUGUI info;
        RectTransform anchor;
        /// <summary>What the preview is shown next to (null when hidden).</summary>
        public RectTransform Anchor => panel.gameObject.activeSelf ? anchor : null;
        float showAt = -1;
        /// <summary>A pending hide (see <see cref="HideSoon"/>); -1 = none.</summary>
        float hideAt = -1;
        /// <summary>Placed at least once for this card: later frames ease toward the spot instead of jumping.</summary>
        bool placed;
        /// <summary>Which side of the card the preview took when it appeared (kept: no flipping back and forth).</summary>
        bool sideRight;
        int cardId = int.MinValue;
        string cardName;
        bool inHand, atPointer, besideRow, followSourceVisibility;
        RectTransform backHolder;
        RawImage backImage;
        TextMeshProUGUI backText;

        public static HoverPreview Create(RectTransform layer)
        {
            var root = Ui.Rect(layer, "Hover Preview");
            var hp = root.gameObject.AddComponent<HoverPreview>();
            hp.panel = root;
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 100; // above lifted hand cards (30) and popups' cards
            var group = root.gameObject.AddComponent<CanvasGroup>();
            hp.group = group;
            group.blocksRaycasts = false;
            group.interactable = false;

            var shadow = Ui.Panel(root, "Shadow", new Color(0, 0, 0, 0.7f), false);
            shadow.sprite = Theme.Soft;
            shadow.type = Image.Type.Sliced;
            hp.shadow = shadow.rectTransform;
            var frame = Ui.Panel(root, "Frame", new Color(0.055f, 0.063f, 0.059f, 1), false);
            Ui.Stretch(frame.rectTransform);
            hp.frame = frame;
            hp.image = Ui.Rect(frame.transform, "Image").gameObject.AddComponent<RawImage>();
            hp.image.raycastTarget = false;

            hp.side = Ui.Rect(root, "Text");
            hp.side.pivot = new Vector2(0, 1);
            // One note in the table's stone, as wide as its words.
            Inlay.On(hp.side.gameObject.AddComponent<Image>(), Inlay.Floor, 6, 3).raycastTarget = false;
            var col = Ui.VCol(hp.side, 0, 4);
            col.childControlHeight = true;
            col.childForceExpandHeight = false;
            hp.side.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            // The other side of a double-faced card: its picture at the top of the column, its text below the card's own.
            hp.backHolder = Ui.Rect(hp.side, "Other Side");
            Ui.Size(hp.backHolder, -1, BackHeight);
            hp.backImage = Ui.Rect(hp.backHolder, "Image").gameObject.AddComponent<RawImage>();
            hp.backImage.raycastTarget = false;
            var bi = hp.backImage.rectTransform;
            bi.anchorMin = bi.anchorMax = bi.pivot = new Vector2(0, 1);
            bi.sizeDelta = new Vector2(BackHeight * CardWidget.BaseWidth / CardWidget.BaseHeight, BackHeight);
            hp.oracle = Box(hp.side, "Oracle", 17, Theme.Text);
            hp.backText = Box(hp.side, "Other Side Text", 16, Theme.Text);
            hp.reminders = Ui.Rect(hp.side, "Keywords");
            var rcol = Ui.VCol(hp.reminders, 0, 0);
            rcol.childControlHeight = true;
            rcol.childForceExpandHeight = false;
            hp.info = Box(hp.side, "Now", 15, Theme.TextDim);
            root.gameObject.SetActive(false);
            return hp;
        }

        RectTransform shadow;
        Image frame; // the card's rounded edge: a scan's corners are white
        float sideWidth = SideWidth, roundedFor;
        CanvasGroup group; // the panel is active while pending (so Update runs) but invisible until its delay passes

        /// <summary>One paragraph of the note.</summary>
        static TextMeshProUGUI Box(RectTransform parent, string name, float size, Color color)
        {
            var bg = Ui.Rect(parent, name);
            var pad = bg.gameObject.AddComponent<VerticalLayoutGroup>();
            pad.padding = new RectOffset(12, 12, 7, 7);
            pad.childControlHeight = pad.childControlWidth = true;
            pad.childForceExpandHeight = false;
            var t = Ui.Text(bg.transform, "", size, color, TextAlignmentOptions.TopLeft);
            t.raycastTarget = false;
            return t;
        }

        /// <summary>Preview for something that is not a card widget (a stack row, a dialog option): beside the pointer.</summary>
        public void ShowAtPointer(CardState card, string liveInfo)
        {
            ShowCore(card, (RectTransform)panel.parent, liveInfo, false);
            atPointer = true;
        }

        /// <summary>Preview beside a row (e.g. a question's option), clear of the row and the rows around it.</summary>
        public void ShowBeside(CardState card, RectTransform row, string liveInfo)
        {
            ShowCore(card, row, liveInfo, false);
            besideRow = true;
        }

        /// <summary>Shows the card next to <paramref name="near"/>; a hand card rises in place over the hand.</summary>
        public void Show(CardState card, RectTransform near, string liveInfo, bool hand = false)
        {
            // A card already on screen about as big as the preview (the opening hand, a large pick) needs no copy:
            // the preview would only repeat it.
            if (near == null) { Hide(); return; }
            Rect face = PreviewSourceBounds(near), visible = CardHoverFit.VisibleWindow(near);
            if (!HasVisibleSource(near, face, visible) ||
                (face.height >= Screen.height * (hand ? HandHeightOfScreen : HeightOfScreen) * .7f
                && CardHoverFit.ContainsFace(visible, face))) { Hide(); return; }
            ShowCore(card, near, liveInfo, hand);
            followSourceVisibility = true;
        }

        static Rect PreviewSourceBounds(RectTransform source) =>
            source.TryGetComponent<CardWidget>(out var w) && w.Turn != null
                ? CardHoverFit.FaceBounds(w.Turn, w.CardHeight) : CardHoverFit.WorldBounds(source);

        // A panned-away or paged-away card is not an invitation to show its previous preview.
        static bool HasVisibleSource(RectTransform source, Rect face, Rect visible)
        {
            Rect intersection = CardHoverFit.Intersection(visible, face);
            if (intersection.width <= 0 || intersection.height <= 0) return false;
            for (var p = (Transform)source; p != null; p = p.parent)
                if (p.TryGetComponent<CanvasGroup>(out var g) && g.isActiveAndEnabled && g.alpha <= 0) return false;
            return true;
        }


        RectTransform faceHolder;
        /// <summary>Only the text column, right beside a card that is already big on screen (an encounter card).</summary>
        bool detailsOnly;

        /// <summary>
        /// The text column only (rules, keyword boxes), beside <paramref name="near"/>: for a card already shown big
        /// enough to read, where a second picture of it would only repeat it.
        /// </summary>
        public void ShowDetails(CardState info, RectTransform near)
        {
            if (info == null || near == null || HandCard.Held) { Hide(); return; }
            followSourceVisibility = false;
            atPointer = besideRow = inHand = false;
            anchor = near;
            Fill(info, null);
            if (detailsOnly && cardId == info.id && cardName == info.name) return;
            cardId = info.id;
            cardName = info.name;
            detailsOnly = true;
            image.enabled = false;
            shadow.gameObject.SetActive(false);
            if (faceHolder != null) faceHolder.gameObject.SetActive(false);
            showAt = Anim.Now;
            group.alpha = 0;
            panel.gameObject.SetActive(true);
        }

        /// <summary>
        /// Preview for a card we draw ourselves (an encounter card): <paramref name="buildFace"/> draws its face at the
        /// preview's size (holder, width); the text column beside it shows <paramref name="info"/> like any card's.
        /// </summary>
        public void ShowCustom(CardState info, System.Action<RectTransform, float> buildFace, RectTransform near)
        {
            followSourceVisibility = false;
            if (info == null || near == null || buildFace == null || HandCard.Held) { Hide(); return; }
            atPointer = false;
            besideRow = false;
            inHand = false;
            anchor = near;
            Fill(info, null);
            if (!detailsOnly && cardId == info.id && cardName == info.name) return;
            NotDetails();
            cardId = info.id;
            cardName = info.name;
            image.enabled = false;
            if (faceHolder == null)
            {
                faceHolder = Ui.Rect(panel, "Face");
                faceHolder.SetSiblingIndex(image.transform.GetSiblingIndex() + 1);
            }
            Ui.Clear(faceHolder);
            Ui.Stretch(faceHolder);
            faceHolder.gameObject.SetActive(true);
            var layer = (RectTransform)panel.parent;
            float h = layer.rect.height * HeightOfScreen;
            buildFace(faceHolder, h * CardWidget.BaseWidth / CardWidget.BaseHeight);
            foreach (var g in faceHolder.GetComponentsInChildren<UnityEngine.UI.Graphic>(true)) g.raycastTarget = false;
            showAt = Anim.Now;
            group.alpha = 0;
            panel.gameObject.SetActive(true);
        }

        void ShowCore(CardState card, RectTransform near, string liveInfo, bool hand)
        {
            followSourceVisibility = false;
            // A face-down card I may look at (my morph, a card exiled face down for me): preview what it really is.
            if (card != null && card.faceDown && card.peek && card.back != null)
            {
                var real = card.back.Copy();
                real.back = null;
                liveInfo = "<color=#93C5FD>Face down: only you can see what it is.</color>\n" + liveInfo;
                card = real;
            }
            if (card == null || near == null || card.faceDown || HandCard.Held) { Hide(); return; }
            if (faceHolder != null && faceHolder.gameObject.activeSelf && (cardId != card.id || cardName != card.name))
                faceHolder.gameObject.SetActive(false); // a real card after an encounter card
            if (detailsOnly) { NotDetails(); cardId = int.MinValue; }
            hideAt = -1; // the same card again right after leaving it (it was redrawn): keep showing, no flicker
            if (anchor != near || inHand != hand || atPointer || besideRow) placed = false;
            atPointer = false;
            besideRow = false;
            inHand = hand;
            anchor = near;
            Fill(card, liveInfo);
            if (cardId != card.id || cardName != card.name) // same id, other name: the same card flipped to its other side
            {
                cardId = card.id;
                cardName = card.name;
                image.enabled = false;
                string name = card.name;
                CardImages.Instance.Get(name, card.Printing, tex => { if (cardName == name) { image.texture = tex; image.enabled = true; } },
                    face: card.back != null);
                showAt = Anim.Now + (hand ? 0 : Delay);
                group.alpha = 0;
                placed = false;
                panel.gameObject.SetActive(true);
            }
        }

        void Fill(CardState card, string liveInfo)
        {
            oracle.text = string.IsNullOrEmpty(card.text) ? "" : Icons.Symbols(card.text);
            oracle.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(card.text));
            Ui.Clear(reminders);
            if (card.reminders != null)
                foreach (var r in card.reminders)
                {
                    var t = Box(reminders, r.title, 15, Theme.TextDim);
                    string icon = Icons.KeywordIcons.TryGetValue(r.title, out var g) ? Icons.Game(g) + " " : "";
                    t.text = "<color=#F2E6C9><b>" + icon + r.title + "</b></color>\n" + Icons.Symbols(r.text);
                }
            reminders.gameObject.SetActive(card.reminders != null && card.reminders.Count > 0);
            var back = card.back;
            backHolder.gameObject.SetActive(back != null);
            backText.transform.parent.gameObject.SetActive(back != null);
            if (back != null)
            {
                backImage.enabled = false;
                string backName = back.name;
                cardBackName = backName; // before Get: a cached picture arrives immediately
                CardImages.Instance.Get(backName, back.Printing, tex =>
                {
                    if (cardBackName == backName) { backImage.texture = tex; backImage.enabled = true; }
                }, face: true);
                backText.text = "<color=#F2E6C9><b>" + back.name + "</b></color>" +
                                (string.IsNullOrEmpty(back.manaCost) ? "" : "  " + Icons.ManaCost(back.manaCost)) +
                                "\n<color=#8A93A6>" + (back.typeLine ?? "") + "</color>" +
                                (string.IsNullOrEmpty(back.text) ? "" : "\n" + Icons.Symbols(back.text));
            }
            else cardBackName = null;
            info.text = liveInfo ?? "";
            info.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(liveInfo));
            sideWidth = back != null ? SideWidth : 0;
            side.gameObject.SetActive(true);
            foreach (var t in side.GetComponentsInChildren<TextMeshProUGUI>())
                sideWidth = Mathf.Min(SideWidth, Mathf.Max(sideWidth, t.GetPreferredValues(t.text, 9999, 9999).x + 36));
            side.gameObject.SetActive(sideWidth > 0);
        }

        string cardBackName;

        void NotDetails()
        {
            detailsOnly = false;
            shadow.gameObject.SetActive(true);
        }

        /// <summary>
        /// Hide unless the pointer comes back within a moment. A card that is redrawn under the pointer (the board
        /// changed) sends "left" then "entered" again; hiding at once made the preview flicker and jump.
        /// </summary>
        public void HideSoon(float seconds = 0.12f)
        {
            if (!panel.gameObject.activeSelf) return;
            if (hideAt < 0) hideAt = Anim.Now + seconds;
        }

        public void Hide()
        {
            hideAt = -1;
            placed = false;
            if (faceHolder != null) faceHolder.gameObject.SetActive(false);
            if (detailsOnly) NotDetails();
            cardId = int.MinValue;
            cardName = null;
            showAt = -1;
            panel.gameObject.SetActive(false);
        }

        void Update()
        {
            if (anchor == null || !anchor.gameObject.activeInHierarchy || HandCard.Held) { Hide(); return; }
            if (followSourceVisibility)
            {
                if (!HasVisibleSource(anchor, PreviewSourceBounds(anchor), CardHoverFit.VisibleWindow(anchor)))
                { Hide(); return; }
                if (anchor.TryGetComponent<CardWidget>(out var widget))
                {
                    var current = widget.Card;
                    if (current != null && current.faceDown) current = current.peek ? current.back : null;
                    if (current == null || current.faceDown || current.id != cardId || current.name != cardName)
                    { Hide(); return; } // a pooled cell changed or the identity is no longer visible
                }
            }
            if (hideAt > 0 && Anim.Now >= hideAt) { Hide(); return; }
            if (showAt < 0 || Anim.Now < showAt) return;
            if (group.alpha < 1) { group.alpha = 1; panel.SetAsLastSibling(); }
            var layer = (RectTransform)panel.parent;
            float h = layer.rect.height * (inHand ? HandHeightOfScreen : besideRow ? RowHeightOfScreen : HeightOfScreen);
            float w = h * CardWidget.BaseWidth / CardWidget.BaseHeight;
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f); // layer is centre-pivoted: local = anchored
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(w, h);
            frame.enabled = image.enabled; // no picture yet, or a face we draw ourselves
            if (roundedFor != w) Ui.RoundCorners(frame, (roundedFor = w) * 1.3f); // a little rounder than the scan, or a speck of its white corner stays
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            shadow.anchorMin = Vector2.zero;
            shadow.anchorMax = Vector2.one;
            shadow.offsetMin = new Vector2(-18, -24);
            shadow.offsetMax = new Vector2(18, 12);

            Vector2 at;
            float half;
            if (atPointer)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, Input.mousePosition, null, out at);
                half = 30;
            }
            else
            {
                at = layer.InverseTransformPoint(anchor.TransformPoint(anchor.rect.center));
                half = anchor.rect.width * anchor.lossyScale.x / layer.lossyScale.x / 2 + Gap;
            }

            // The layer is the actual table/letterbox, not necessarily the whole screen.
            var view = layer.rect;
            var window = Rect.MinMaxRect(view.xMin + 8, view.yMin + 8, view.xMax - 8, view.yMax - 8);
            Vector2 centre;
            bool textRight;
            if (detailsOnly)
            {
                // The panel sits exactly over the card on screen; the text column goes on its open side.
                at = layer.InverseTransformPoint(anchor.TransformPoint(anchor.rect.center));
                float kx = anchor.lossyScale.x / layer.lossyScale.x, ky = anchor.lossyScale.y / layer.lossyScale.y;
                w = anchor.rect.width * kx;
                h = anchor.rect.height * ky;
                panel.sizeDelta = new Vector2(w, h);
                float leftRoom = at.x - w / 2 - Gap - window.xMin;
                float rightRoom = window.xMax - at.x - w / 2 - Gap;
                textRight = rightRoom >= sideWidth || rightRoom >= leftRoom;
                panel.anchoredPosition = at;
                PlaceColumn(window, at, w, h, textRight,
                    Mathf.Clamp01(Mathf.Min(window.height / Mathf.Max(1, side.rect.height),
                        Mathf.Max(leftRoom, rightRoom) / Mathf.Max(1, sideWidth))));
                return;
            }
            if (inHand)
            {
                // Above the lifted hand card (never over the hand), so the other hand cards stay visible.
                float k = anchor.lossyScale.y / layer.lossyScale.y;
                float liftedTop = at.y + (HandCard.HoverLift + HandCard.HoverScale * anchor.rect.height / 2) * k;
                centre = new Vector2(at.x, liftedTop + Gap + h / 2);
                textRight = at.x < layer.rect.xMax - w / 2 - sideWidth - 2 * Gap;
            }
            else
            {
                if (!placed) sideRight = at.x < layer.rect.center.x; // chosen once per card: never flips while shown
                bool right = sideRight;
                centre = new Vector2(at.x + (right ? half + w / 2 : -half - w / 2), at.y);
                textRight = right;
            }
            var card = new Vector2(w, h);
            float scale = CardHoverFit.ColumnScale(window, card, new Vector2(Mathf.Max(1, sideWidth), side.rect.height), Gap);
            // Clamp the actual eased pose, not just its target: resizing or moving the anchor must never leave
            // the image or its companion hanging off a newly smaller screen during the glide.
            if (placed) centre = Vector2.Lerp(panel.anchoredPosition, centre, 1f - Mathf.Exp(-16f * Anim.Dt));
            centre = CardHoverFit.Place(window, centre, card, sideWidth * scale, Gap, textRight, out textRight);
            panel.anchoredPosition = centre;
            placed = true;
            PlaceColumn(window, centre, w, h, textRight, scale);
        }

        void PlaceColumn(Rect window, Vector2 centre, float w, float h, bool right, float scale)
        {
            side.anchorMin = side.anchorMax = new Vector2(right ? 1 : 0, 1);
            side.pivot = new Vector2(right ? 0 : 1, 1);
            side.sizeDelta = new Vector2(sideWidth, side.sizeDelta.y);
            side.localScale = Vector3.one * scale;
            float top = centre.y + h / 2;
            // Over the hand the note stands at the card's foot, clear of the turn's steps.
            float clamped = Mathf.Clamp(inHand ? centre.y - h / 2 + side.rect.height * scale : top, window.yMin + side.rect.height * scale, window.yMax);
            side.anchoredPosition = new Vector2(right ? NoteGap : -NoteGap, clamped - top);
        }
    }
}
