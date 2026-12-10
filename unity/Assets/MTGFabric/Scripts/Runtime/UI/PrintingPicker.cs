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

        public static bool IsOpen => open != null;

        public static void Close()
        {
            if (open != null) Destroy(open.gameObject);
            open = null;
        }

        /// <summary>At most this many printings at first (a basic land has hundreds); "Show all" adds the rest.</summary>
        const int FirstPage = 40;

        public static void Show(Transform canvas, string cardName, bool all = false)
        {
            if (string.IsNullOrEmpty(cardName)) return;
            Close();
            string name = CardData.Front(cardName);
            var scrim = Ui.Panel(canvas, "Printing Picker", new Color(0.01f, 0.01f, 0.02f, 0.86f));
            var root = Ui.Stretch(scrim.rectTransform);
            var c = scrim.gameObject.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = 250; // above the table, its decisions and hover preview (tooltips are 200)
            scrim.gameObject.AddComponent<GraphicRaycaster>();
            open = scrim.gameObject.AddComponent<PrintingPicker>();
            Ui.Clickable(scrim.gameObject, Close);
            Sfx.Play("open");

            var title = Ui.Text(root, name, 36, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) title.font = Theme.Display;
            Ui.Anchor(title.rectTransform, 0, 0.88f, 1, 0.97f);

            var bar = Ui.Rect(root, "Bar");
            Ui.Anchor(bar, 0.3f, 0.82f, 0.7f, 0.88f);
            Ui.HRow(bar, 8, 0, TextAnchor.MiddleCenter, true);
            MenuScreen.Choice(bar, "Default", PreferredPrintings.Get(name) == null, () => { PreferredPrintings.Set(name, null); Close(); });
            MenuScreen.Choice(bar, "Close", false, Close);

            var grid = Ui.ScrollList(root, "Printings", out var scroll);
            var view = (RectTransform)grid.parent;
            Ui.Anchor(view, 0.06f, 0.04f, 0.94f, 0.8f);
            view.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(grid.GetComponent<VerticalLayoutGroup>());
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(146, 204 + 26); // Scryfall's small image, shown at its own size
            g.spacing = new Vector2(16, 16);
            g.childAlignment = TextAnchor.UpperCenter;
            Ui.CenterGrid(g, view);
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            var spinner = Ui.Spinner(root, 56);
            Ui.Anchor(spinner, 0.5f, 0.45f, 0.5f, 0.45f);
            spinner.sizeDelta = new Vector2(56, 56);

            string mine = PreferredPrintings.Get(name);
            CardData.Instance.Printings(name, prints =>
            {
                if (grid == null) return;
                spinner.gameObject.SetActive(false);
                if (prints.Count == 0)
                {
                    // In the middle of the screen (in the grid it sat in the top-left corner).
                    var none = Ui.Text(root, "No other printings found.", 22, Theme.TextDim, TextAlignmentOptions.Center);
                    Ui.Anchor(none.rectTransform, 0.2f, 0.4f, 0.8f, 0.5f);
                    return;
                }
                var shown = all ? prints : prints.Take(FirstPage).ToList();
                if (shown.Count < prints.Count)
                    MenuScreen.Choice(bar, "Show all " + prints.Count, false, () => Show(canvas, cardName, true));
                foreach (var p in shown)
                {
                    string printing = CardImages.Printing(p.set, p.collector_number);
                    bool current = string.Equals(printing, mine, StringComparison.OrdinalIgnoreCase);
                    var cell = Ui.Rect(grid, printing);
                    var frame = Ui.Panel(cell, "Frame", new Color(0.05f, 0.06f, 0.08f, 1));
                    frame.rectTransform.anchorMin = Vector2.zero;
                    frame.rectTransform.anchorMax = Vector2.one;
                    frame.rectTransform.offsetMin = new Vector2(0, 26);
                    frame.rectTransform.offsetMax = Vector2.zero;
                    Ui.RoundCorners(frame, g.cellSize.x); // the picture gets a printed card's rounded corners
                    var img = Ui.Rect(frame.transform, "Image").gameObject.AddComponent<RawImage>();
                    Ui.Stretch(img.rectTransform);
                    img.raycastTarget = false;
                    img.enabled = false;
                    CardImages.Instance.Get(p.name, printing, tex => { if (img != null) { img.texture = tex; img.enabled = true; } }, exact: true, small: true);
                    if (current) Ui.Glow(frame.rectTransform, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.9f), 10).sprite = Theme.Soft;
                    var label = Ui.Text(cell, p.set.ToUpperInvariant() + " · " + p.collector_number, 13, current ? Theme.Gold : Theme.TextDim, TextAlignmentOptions.Center);
                    label.rectTransform.anchorMin = Vector2.zero;
                    label.rectTransform.anchorMax = new Vector2(1, 0);
                    label.rectTransform.pivot = new Vector2(0.5f, 0);
                    label.rectTransform.sizeDelta = new Vector2(0, 24);
                    label.raycastTarget = false;
                    Juice.HoverGrow(cell.gameObject, 1.05f);
                    Ui.Clickable(frame.gameObject, () =>
                    {
                        Sfx.Play("confirm");
                        PreferredPrintings.Set(name, printing);
                        Close();
                    });
                }
            });
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) Close();
        }

        void OnDestroy()
        {
            if (open == this) open = null;
        }
    }
}
