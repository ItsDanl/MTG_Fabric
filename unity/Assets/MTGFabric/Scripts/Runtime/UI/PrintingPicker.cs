using System;
using System.Linq;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Pick the art you want to see for a card (P while hovering it): every paper printing from Scryfall, newest
    /// first; yours glows. Click one to use it everywhere from now on; "Default" goes back to the deck's / Forge's
    /// printing. Esc or a click outside closes it.
    /// </summary>
    public sealed class PrintingPicker : MonoBehaviour
    {
        static PrintingPicker open;
        readonly PopupNavigation nav = new PopupNavigation();
        Button safeClose;
        RectTransform controls;

        public static bool IsOpen => open != null;

        public static void Close()
        {
            if (open == null) return;
            var closing = open;
            open = null;
            EscapeMenu.MarkClosed(); // a keyboard selection must not also confirm a match action underneath
            closing.gameObject.SetActive(false);
            Destroy(closing.gameObject);
        }

        /// <summary>At most this many printings at first (a basic land has hundreds); "Show all" adds the rest.</summary>
        const int FirstPage = 40;

        internal static RectTransform Header(RectTransform root, string name, string hint)
        {
            var band = Ui.Panel(root, "Choose art", Theme.Panel, false).rectTransform;
            Ui.Anchor(band, 0, 0.865f, 1, 1);
            var title = SecondaryPopupChrome.ReadingPane(band, "Printing name", name, 32, Theme.Text,
                TextAlignmentOptions.TopLeft, out var titleView);
            title.richText = false;
            if (Theme.Display != null) title.font = Theme.Display;
            Ui.Anchor(titleView, 0.04f, 0.36f, 0.55f, 0.92f);
            DeckPopupFrame.IndicateOverflow(titleView.GetComponent<ScrollRect>());
            var help = Ui.Text(band, hint, 18, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Anchor(help.rectTransform, 0.04f, 0.09f, 0.55f, 0.38f);
            var edge = Ui.Panel(band, "Divider", Theme.GoldDeep, false);
            Ui.Anchor(edge.rectTransform, 0.04f, 0, 0.96f, 0);
            edge.rectTransform.offsetMax = new Vector2(0, 2);
            var bar = Ui.Rect(root, "Bar");
            Ui.Anchor(bar, 0.56f, 0.905f, 0.96f, 0.965f);
            Ui.HRow(bar, 10, 0, TextAnchor.MiddleRight, true);
            return bar;
        }

        public static void Show(Transform canvas, string cardName, bool all = false)
        {
            if (string.IsNullOrEmpty(cardName)) return;
            Close();
            string name = CardData.Front(cardName);
            var root = Ui.Stretch(Ui.Rect(canvas, "Printing Picker"));
            var c = root.gameObject.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = 250; // above the table, its decisions and hover preview (tooltips are 200)
            root.gameObject.AddComponent<GraphicRaycaster>();
            var owner = open = root.gameObject.AddComponent<PrintingPicker>();
            var scrim = Ui.Panel(root, "Dismiss backdrop", new Color(.01f,.01f,.02f,.86f));
            Ui.Stretch(scrim.rectTransform);
            DeckPopupFrame.PointerOnly(Ui.Clickable(scrim.gameObject, Close));
            Sfx.Play("open");

            var sheet = PopupSurface.Style(Ui.Panel(root, "Printing surface", Theme.Panel)).rectTransform;
            owner.controls = sheet;
            DeckPopupFrame.Fit(sheet,new Vector2(.93f,.95f),true);
            var bar = Header(sheet, name, "Choose art for this card everywhere. Default restores the original printing.");
            MenuScreen.Choice(bar, "Default", PreferredPrintings.Get(name) == null, () => { PreferredPrintings.Set(name, null); Close(); });
            MenuScreen.Choice(bar, "Close", false, Close);
            owner.safeClose = bar.GetChild(bar.childCount-1).GetComponent<Button>();

            var grid = Ui.ScrollList(sheet, "Printings", out var scroll);
            var view = (RectTransform)grid.parent;
            Ui.Anchor(view, 0.04f, 0.04f, 0.96f, 0.84f);
            view.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(grid.GetComponent<VerticalLayoutGroup>());
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(146, 204 + 26); // Scryfall's small image, shown at its own size
            g.spacing = new Vector2(16, 16);
            g.childAlignment = TextAnchor.UpperCenter;
            Ui.CenterGrid(g, view);
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            var spinner = Ui.Spinner(sheet, 56);
            Ui.Anchor(spinner, 0.5f, 0.45f, 0.5f, 0.45f);
            spinner.sizeDelta = new Vector2(56, 56);

            string mine = PreferredPrintings.Get(name);
            CardData.Instance.Printings(name, prints =>
            {
                if (grid == null || open != owner || !grid.gameObject.activeInHierarchy) return;
                spinner.gameObject.SetActive(false);
                if (prints.Count == 0)
                {
                    // In the middle of the screen (in the grid it sat in the top-left corner).
                    var none = Ui.Text(sheet, "No other printings found.", 22, Theme.TextDim, TextAlignmentOptions.Center);
                    Ui.Anchor(none.rectTransform, 0.2f, 0.4f, 0.8f, 0.5f);
                    return;
                }
                // Keep the equipped tile reachable without forcing hundreds of art requests.
                var shown = all ? prints : prints.Where((p,i) => IncludePrinting(i, FirstPage,
                    CardImages.Printing(p.set,p.collector_number),mine)).ToList();
                Button equipped = null;
                if (shown.Count < prints.Count)
                    MenuScreen.Choice(bar, "Show all " + prints.Count, false, () => Show(canvas, cardName, true));
                foreach (var p in shown)
                {
                    string printing = CardImages.Printing(p.set, p.collector_number);
                    bool current = string.Equals(printing, mine, StringComparison.OrdinalIgnoreCase);
                    var cell = Ui.Rect(grid, printing);
                    var frame = Ui.Panel(cell, "Frame", new Color(0.055f, 0.063f, 0.059f, 1));
                    frame.rectTransform.anchorMin = Vector2.zero;
                    frame.rectTransform.anchorMax = Vector2.one;
                    frame.rectTransform.offsetMin = new Vector2(0, 26);
                    frame.rectTransform.offsetMax = Vector2.zero;
                    Ui.RoundCorners(frame, g.cellSize.x); // the picture gets a printed card's rounded corners
                    var img = Ui.Rect(frame.transform, "Image").gameObject.AddComponent<RawImage>();
                    Ui.Stretch(img.rectTransform);
                    img.raycastTarget = false;
                    img.enabled = false;
                    CardImages.Instance.BindPrintingThumbnail(p, img);
                    if (current) Ui.Glow(frame.rectTransform, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.9f), 10).sprite = Theme.Soft;
                    var label = Ui.Text(cell, (current ? "Selected  ·  " : "") + p.set.ToUpperInvariant() + " · " + p.collector_number, 16, current ? Theme.Gold : Theme.TextDim, TextAlignmentOptions.Center);
                    label.rectTransform.anchorMin = Vector2.zero;
                    label.rectTransform.anchorMax = new Vector2(1, 0);
                    label.rectTransform.pivot = new Vector2(0.5f, 0);
                    label.rectTransform.sizeDelta = new Vector2(0, 24);
                    label.raycastTarget = false;
                    Juice.HoverGrow(cell.gameObject, 1.05f);
                    var choose = Ui.Clickable(frame.gameObject, () =>
                    {
                        Sfx.Play("confirm");
                        PreferredPrintings.Set(name, printing);
                        Close();
                    });
                    if (current) equipped = choose;
                }
                if (equipped != null)
                    MenuScreen.Choice(bar, "Find equipped", false, () =>
                    {
                        if (open != owner || equipped == null) return;
                        Canvas.ForceUpdateCanvases();
                        var es = UnityEngine.EventSystems.EventSystem.current;
                        if (es != null) es.SetSelectedGameObject(equipped.gameObject);
                        owner.nav.Reveal(sheet,(RectTransform)equipped.transform);
                    });
            });
        }

        internal static bool IncludePrinting(int index,int page,string printing,string equipped) =>
            index < page || (!string.IsNullOrEmpty(equipped) && string.Equals(printing,equipped,StringComparison.OrdinalIgnoreCase));

        // Called after the app handles match hotkeys. Opening/closing with Submit cannot pass in the same frame.
        void LateUpdate()
        {
            if (open != this) return;
            if (EscapeMenu.HasKeyboard) { nav.Tick(null); return; }
            if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
            nav.Tick(controls,safeClose);
        }

        void OnDestroy()
        {
            if (open == this) open = null;
        }
    }
}
