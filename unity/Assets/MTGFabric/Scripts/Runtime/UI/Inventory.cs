using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Campaign;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Something in a Campaign inventory that can be dragged (a card, an unopened pack, a piece of equipment): a
    /// faded copy follows the pointer and a <see cref="DropZone"/> under it decides what happens. A drag never
    /// counts as a click.
    /// </summary>
    public sealed class Draggable : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        /// <summary>See <see cref="CampaignRules.Kinds"/>.</summary>
        public string Kind, What;
        /// <summary>Where it lies: "deck", "mine" or "shared".</summary>
        public string From;
        RectTransform ghost, canvasRect;

        public static Draggable Attach(GameObject go, string kind, string what, string from)
        {
            var d = Ui.GetOrAdd<Draggable>(go);
            d.Kind = kind;
            d.What = what;
            d.From = from;
            return d;
        }

        public void OnBeginDrag(PointerEventData e)
        {
            var canvas = GetComponentInParent<Canvas>().rootCanvas;
            canvasRect = (RectTransform)canvas.transform;
            var copy = Instantiate(gameObject, canvasRect);
            foreach (var b in copy.GetComponentsInChildren<MonoBehaviour>())
                if (!(b is Graphic) && !(b is Mask) && !(b is RectMask2D)) Destroy(b); // only the looks
            ghost = (RectTransform)copy.transform;
            ghost.anchorMin = ghost.anchorMax = new Vector2(0.5f, 0.5f);
            ghost.sizeDelta = ((RectTransform)transform).rect.size;
            var group = copy.AddComponent<CanvasGroup>();
            group.alpha = 0.8f;
            group.blocksRaycasts = false; // the drop zone under the pointer must get the drop
            ghost.localScale = Vector3.one * 0.9f;
            OnDrag(e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (ghost == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, e.position, e.pressEventCamera, out var p);
            ghost.anchoredPosition = p;
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (ghost != null) Destroy(ghost.gameObject);
            ghost = null;
        }

        void OnDisable()
        {
            if (ghost != null) Destroy(ghost.gameObject);
        }
    }

    /// <summary>
    /// Right-click on something (a card, a pack, a piece of equipment) to get a small menu of what you can do with it:
    /// "Put in shared", "Take", "Add to deck", "Open", "Equip"... The options are asked for at the moment of the click,
    /// so they always match the run as it is then. Left clicks and drags are left alone.
    /// </summary>
    public sealed class RightClick : MonoBehaviour, IPointerClickHandler
    {
        /// <summary>What the menu offers: a label and what it does. Empty or null: no menu.</summary>
        public Func<List<(string label, Action act)>> Options;

        public static RightClick Attach(GameObject go, Func<List<(string label, Action act)>> options)
        {
            var r = Ui.GetOrAdd<RightClick>(go);
            r.Options = options;
            return r;
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Right) return; // a left click is the object's own click
            var options = Options?.Invoke();
            if (options == null || options.Count == 0) return;
            RightClickMenu.Show(transform, e.position, e.pressEventCamera, options);
        }
    }

    /// <summary>
    /// The menu itself: a dark list of buttons at the pointer, over everything. Clicking an option does it and closes
    /// the menu; clicking anywhere else (left or right) just closes it. Only one is open at a time.
    /// </summary>
    public static class RightClickMenu
    {
        static RectTransform open;

        public static bool IsOpen => open != null;

        public static void Show(Transform from, Vector2 screenPos, Camera cam, List<(string label, Action act)> options)
        {
            Close();
            var canvas = from.GetComponentInParent<Canvas>().rootCanvas;
            var canvasRect = (RectTransform)canvas.transform;

            // A see-through layer over the whole screen: a click on it closes the menu.
            var blocker = Ui.Panel(canvasRect, "Right-click menu", new Color(0, 0, 0, 0.001f));
            open = Ui.Stretch(blocker.rectTransform);
            Stage.Layer(open, 150); // over views and the hover preview (100), under tooltips (200)
            open.gameObject.AddComponent<CloseOnAnyClick>();

            const float rowHeight = 48, pad = 8;
            float width = Mathf.Min(336, Mathf.Max(1, canvasRect.rect.width - 12));
            var menu = PopupSurface.Style(Ui.Panel(open, "Menu", Theme.Panel));
            var mrt = menu.rectTransform;
            mrt.anchorMin = mrt.anchorMax = new Vector2(0.5f, 0.5f);
            mrt.pivot = new Vector2(0, 1); // the top-left corner sits at the pointer
            var rows = Ui.ScrollList(mrt, "Actions", out var scroll);
            Ui.Stretch(scroll.viewport, pad, pad, pad, pad);
            scroll.viewport.GetComponent<Image>().color = Color.clear;
            var layout = rows.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(0, 0, 0, 0);
            layout.spacing = 4;
            float contentHeight = 2 * pad + Mathf.Max(0, options.Count - 1) * 4;

            foreach (var (label, act) in options)
            {
                var a = act;
                var b = Ui.Button(rows, label, () => { Close(); Sfx.Play("select"); a(); }, 18, "Menu " + label);
                PopupSurface.Action(b, false);
                var text = b.GetComponentInChildren<TextMeshProUGUI>();
                text.alignment = TextAlignmentOptions.MidlineLeft;
                float h = Mathf.Max(rowHeight, Mathf.Ceil(text.GetPreferredValues(label, Mathf.Max(1, width - 2 * pad - 32), 0).y) + 14);
                Ui.Size(b, -1, h);
                contentHeight += h;
            }
            mrt.sizeDelta = new Vector2(width, Mathf.Min(contentHeight, Mathf.Max(1, canvasRect.rect.height - 12)));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPos, cam, out var p);
            mrt.anchoredPosition = SecondaryPopupChrome.ContextOrigin(p - canvasRect.rect.center, canvasRect.rect.size, mrt.sizeDelta);
            Juice.Appear(menu.gameObject, 0.92f);
        }

        public static void Close()
        {
            if (open != null) UnityEngine.Object.Destroy(open.gameObject);
            open = null;
        }

        /// <summary>On the see-through layer: any click that misses the menu's buttons closes it.</summary>
        sealed class CloseOnAnyClick : MonoBehaviour, IPointerClickHandler
        {
            public void OnPointerClick(PointerEventData e) => Close();
        }
    }

    /// <summary>A place things can be dropped on (the deck, my things, the shared things); lights up under a drag.</summary>
    public sealed class DropZone : MonoBehaviour, IDropHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public Func<Draggable, bool> Accepts = _ => true;
        public Action<Draggable> Dropped;
        Image image;
        Color normal;

        public static DropZone Attach(Image area, Func<Draggable, bool> accepts, Action<Draggable> dropped)
        {
            var z = Ui.GetOrAdd<DropZone>(area.gameObject);
            z.image = area;
            z.normal = area.color;
            z.Accepts = accepts;
            z.Dropped = dropped;
            area.raycastTarget = true;
            return z;
        }

        static Draggable Dragged(PointerEventData e) => e.dragging && e.pointerDrag != null ? e.pointerDrag.GetComponent<Draggable>() : null;

        public void OnPointerEnter(PointerEventData e)
        {
            var d = Dragged(e);
            if (d != null && Accepts(d)) image.color = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.18f);
        }

        public void OnPointerExit(PointerEventData e) => image.color = normal;

        public void OnDrop(PointerEventData e)
        {
            image.color = normal;
            var d = e.pointerDrag != null ? e.pointerDrag.GetComponent<Draggable>() : null;
            if (d != null && Accepts(d)) Dropped?.Invoke(d);
        }
    }

    /// <summary>
    /// Opening a booster pack, Arena-style: the sealed pack in the middle (click to tear it open), then its 15 cards
    /// face down in two rows; click one to flip it, or "Open all". Rares and mythics come last, with a coloured glow.
    /// The pack is opened (its cards are the hero's) the moment it is torn; closing before that keeps it sealed.
    /// </summary>
    public static class PackOpening
    {
        static RectTransform open;

        public static bool IsOpen => open != null;

        public static void Show(Transform parent, Pack pack, Action tear)
        {
            Close();
            var dim = Ui.Panel(parent, "Pack Opening", new Color(0.01f, 0.013f, 0.012f, 0.94f));
            open = Ui.Stretch(dim.rectTransform);
            Stage.Layer(open);
            Juice.Appear(open.gameObject);

            SecondaryPopupChrome.Backplate(open, "Pack surface", .02f, .015f, .98f, .98f);
            var title = Ui.Text(open, pack.setName + "  <color=#6FDCA8>" + pack.set + "</color>", 32, Theme.Text, TextAlignmentOptions.MidlineLeft);
            if (Theme.Display != null) title.font = Theme.Display;
            Ui.Anchor(title.rectTransform, 0.04f, 0.88f, 0.86f, 1);
            var edge = Ui.Panel(open, "Divider", Theme.GoldDeep, false);
            Ui.Anchor(edge.rectTransform, 0.04f, 0.88f, 0.96f, 0.88f);
            edge.rectTransform.offsetMax = new Vector2(0, 2);

            var close = Ui.Button(open, "Close", Close, 19, "Close Pack");
            Theme.Ghost(close);
            var crt = (RectTransform)close.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1, 1);
            Ui.Anchor(crt, 0.88f, 0.915f, 0.96f, 0.965f);

            // The sealed pack: click to tear it open.
            var hint = Ui.Text(open, "Click the pack to open it", 24, Theme.Text, TextAlignmentOptions.Center);
            Ui.Anchor(hint.rectTransform, 0.2f, 0.2f, 0.8f, 0.28f);
            var sealedPack = Wrapper(open, pack, 400);
            sealedPack.anchorMin = sealedPack.anchorMax = new Vector2(0.5f, 0.5f);
            sealedPack.gameObject.AddComponent<Pulse>();
            Ui.Clickable(sealedPack.gameObject, () =>
            {
                tear();
                Sfx.Play("open");
                UnityEngine.Object.Destroy(hint.gameObject);
                UnityEngine.Object.Destroy(sealedPack.gameObject);
                Reveal(pack);
            });
        }

        public static void Close()
        {
            if (open != null) UnityEngine.Object.Destroy(open.gameObject);
            open = null;
        }

        /// <summary>A pack's wrapper: the set's colour, its code large and its name, with a gold edge.</summary>
        public static RectTransform Wrapper(RectTransform parent, Pack pack, float height)
        {
            var colour = Color.HSVToRGB(Mathf.Abs((pack.set ?? "").GetHashCode() % 360) / 360f, 0.55f, 0.42f);
            var wrap = Ui.Round(Ui.Panel(parent, "Pack " + pack.set, colour));
            var rt = wrap.rectTransform;
            rt.sizeDelta = new Vector2(height * 0.62f, height);
            Ui.Size(wrap, height * 0.62f, height);
            var edge = wrap.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.8f);
            edge.effectDistance = new Vector2(2, -2);
            var code = Ui.Text(wrap.transform, pack.set ?? "?", height * 0.17f, Color.white, TextAlignmentOptions.Center);
            if (Theme.Display != null) code.font = Theme.Display;
            Ui.Anchor(code.rectTransform, 0.05f, 0.45f, 0.95f, 0.75f);
            code.raycastTarget = false;
            var name = Ui.Text(wrap.transform, pack.setName ?? "", height * 0.065f, new Color(1, 1, 1, 0.85f), TextAlignmentOptions.Top);
            Ui.Anchor(name.rectTransform, 0.08f, 0.12f, 0.92f, 0.42f);
            name.enableAutoSizing = true;
            name.fontSizeMin = 8;
            name.fontSizeMax = height * 0.065f;
            name.raycastTarget = false;
            var count = Ui.Text(wrap.transform, Icons.Game(Icons.Cards) + " " + pack.cards.Count, height * 0.06f, Theme.Gold, TextAlignmentOptions.Center);
            Ui.Anchor(count.rectTransform, 0, 0.02f, 1, 0.12f);
            count.raycastTarget = false;
            return rt;
        }

        static int RarityOrder(string r) => r == "M" ? 3 : r == "R" ? 2 : r == "U" ? 1 : 0;

        static Color RarityGlow(string r) =>
            r == "M" ? Theme.Hex("#F08A3C") : r == "R" ? Theme.Hex("#E2C275") : r == "U" ? Theme.Hex("#B9B2A5") : new Color(1, 1, 1, 0);

        static void Reveal(Pack pack)
        {
            var rows = Ui.ScrollList(open, "Cards", out var scroll);
            Ui.Anchor(scroll.viewport, .04f, .125f, .96f, .855f);
            scroll.viewport.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(rows.GetComponent<VerticalLayoutGroup>());
            var grid = rows.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 1; // safe until the viewport is measured
            grid.childAlignment = TextAnchor.UpperCenter;
            var flips = new List<FlipCard>();
            // Commons first, the best cards last (Arena's order).
            foreach (var card in pack.cards.OrderBy(c => RarityOrder(c.rarity)))
                flips.Add(FlipCard.Create(rows, card, RarityGlow(card.rarity)));
            scroll.viewport.gameObject.AddComponent<PackRevealGrid>().Setup(grid, flips.Count);

            var footer = Ui.Panel(open, "Pack actions", Theme.Panel, false).rectTransform;
            Ui.Anchor(footer, 0, 0, 1, 0.11f);
            var row = Ui.Rect(footer, "Actions");
            Ui.Anchor(row, 0.04f, 0.25f, 0.96f, 0.75f);
            Ui.HRow(row, 14, 0);
            Ui.Size(Ui.Text(row, "Click a card to reveal it", 20, Theme.TextDim, TextAlignmentOptions.MidlineLeft), 0, -1, 1);
            var all = Ui.Primary(Ui.Button(row, "Open all", () => { foreach (var f in flips) f.Flip(); }, 20, "Open All"));
            Ui.Size(all, 210);
            var done = Ui.Button(row, "Done", Close, 20, "Pack Done");
            Theme.Ghost(done);
            Ui.Size(done, 180);
        }
    }

    /// <summary>A pack card face down; click (or "Open all") turns it over with a quick flip.</summary>
    public sealed class FlipCard : MonoBehaviour
    {
        RectTransform face, back;
        Image glow;
        float t = -1; // -1 face down, 0..1 flipping, done at 1
        Color glowColour;

        public static FlipCard Create(RectTransform parent, PackCard card, Color glow)
        {
            var cell = Ui.Rect(parent, "Card " + card.name);
            var f = cell.gameObject.AddComponent<FlipCard>();
            f.glowColour = glow;
            f.glow = Ui.Panel(cell, "Glow", new Color(glow.r, glow.g, glow.b, 0), false);
            f.glow.sprite = Theme.Soft;
            f.glow.type = Image.Type.Sliced;
            Ui.Stretch(f.glow.rectTransform, -14, -14, -14, -14);

            var frame = Ui.Round(Ui.Panel(cell, "Face", new Color(0.063f, 0.071f, 0.067f, 0.95f), false));
            f.face = Ui.Stretch(frame.rectTransform);
            var text = Ui.Text(frame.transform, "<b>" + card.name + "</b>", 15, Theme.Text, TextAlignmentOptions.TopLeft);
            Ui.Stretch(text.rectTransform, 8, 8, 8, 8);
            text.raycastTarget = false;
            var art = new GameObject("Art", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            art.transform.SetParent(frame.transform, false);
            Ui.Stretch(art.rectTransform, 3, 3, 3, 3);
            art.raycastTarget = false;
            art.enabled = false;
            Cards.CardImages.Instance.Get(card.name, null, tex =>
            {
                if (art == null) return;
                art.texture = tex;
                art.enabled = true;
                text.enabled = false;
            });
            f.face.gameObject.SetActive(false);

            var backImage = Ui.Panel(cell, "Back", Color.white);
            backImage.sprite = TableArt.CardBack;
            f.back = Ui.Stretch(backImage.rectTransform);
            Ui.Clickable(backImage.gameObject, f.Flip);
            Hover.Attach(cell.gameObject, () => { if (f.t >= 1) f.transform.localScale = Vector3.one * 1.06f; }, () => f.transform.localScale = Vector3.one);
            return f;
        }

        public void Flip()
        {
            if (t >= 0) return;
            t = 0;
            Sfx.Play("draw");
        }

        void Update()
        {
            if (t < 0 || t >= 1) return;
            t = Mathf.Min(1, t + Anim.Dt * 3.5f);
            // Squash to nothing, swap back for face, grow back.
            float s = Mathf.Abs(Mathf.Cos(t * Mathf.PI));
            if (t >= 0.5f && back.gameObject.activeSelf)
            {
                back.gameObject.SetActive(false);
                face.gameObject.SetActive(true);
                if (glowColour.a > 0) glow.color = new Color(glowColour.r, glowColour.g, glowColour.b, 0.85f);
            }
            foreach (RectTransform r in new[] { face, back }) r.localScale = new Vector3(s, 1, 1);
        }
    }
}
