using System;
using MTGFabric.Cards;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// "View details" (right-click a card, GDD D14/D68): the card large, its text as Forge has it now, what is live
    /// about it in this game, and its official rulings from Scryfall (dated, with their source; cached on disk, an
    /// older copy offline). A link opens the card on Scryfall. Esc or a click outside closes it.
    /// Face-down cards are never shown here: their identity is hidden information.
    /// </summary>
    public sealed class CardDetails : MonoBehaviour
    {
        static CardDetails open;

        public static bool IsOpen => open != null;

        public static void Close()
        {
            if (open != null) Destroy(open.gameObject);
            open = null;
        }

        /// <summary>
        /// Pinned reference (GDD D70): one card pinned for the table; any other card's details show it beside them.
        /// Built by the table from <see cref="MTGFabric.Game.CardComparison"/>, which only ever returns public faces.
        /// </summary>
        public sealed class Compare
        {
            public bool CanPin, IsPinned;
            public Action TogglePin;
            public MTGFabric.Game.CardComparison.Face? Pinned; // set when comparing with another card
        }

        public static void Show(Transform canvas, CardState card, string live, Compare compare = null)
        {
            if (card == null || card.faceDown || string.IsNullOrEmpty(card.name)) return;
            Close();
            var scrim = Ui.Panel(canvas, "Card Details", new Color(0.01f, 0.013f, 0.012f, 0.84f));
            var root = Ui.Stretch(scrim.rectTransform);
            var c = scrim.gameObject.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = 250; // above the table, its decisions and hover preview (tooltips are 200)
            scrim.gameObject.AddComponent<GraphicRaycaster>();
            open = scrim.gameObject.AddComponent<CardDetails>();
            Ui.Clickable(scrim.gameObject, Close);
            Sfx.Play("open");

            // The sheet itself swallows clicks (only a click outside closes).
            var s = MenuScreen.Slab(root, "Sheet");
            // As wide as a card and a readable column of words, whatever the screen's shape.
            Ui.Anchor(s, 0.5f, 0.1f, 0.5f, 0.9f);
            s.offsetMin = new Vector2(-590, s.offsetMin.y);
            s.offsetMax = new Vector2(590, s.offsetMax.y);

            // The card, large, on the left.
            var picture = Ui.Rect(s, "Picture");
            Ui.Anchor(picture, 0.03f, 0.05f, 0.5f, 0.95f); // the card is what you came for
            var frame = Ui.Panel(picture, "Frame", new Color(0.055f, 0.063f, 0.059f, 1), false);
            var fit = frame.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 488f / 680f;
            Ui.RoundCorners(frame, 360);
            var img = Ui.Rect(frame.transform, "Image").gameObject.AddComponent<RawImage>();
            Ui.Stretch(img.rectTransform);
            img.raycastTarget = false;
            img.enabled = false;
            CardImages.Instance.Get(card.name, card.Printing, tex => { if (img != null) { img.texture = tex; img.enabled = true; } }, face: true);

            // Words on the right: name, type, text, live state, then rulings (scrolls).
            var list = Ui.ScrollList(s, "Words", out var scroll);
            var view = (RectTransform)list.parent;
            Ui.Anchor(view, 0.53f, 0.14f, 0.97f, 0.95f);
            view.GetComponent<Image>().color = Color.clear;
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            if (list.GetComponent<VerticalLayoutGroup>() is VerticalLayoutGroup column) column.spacing = 12;

            if (compare?.Pinned is MTGFabric.Game.CardComparison.Face pin) PinnedBlock(list, pin);
            var title = Line(list, card.name, 34, Theme.Text);
            title.richText = false;
            if (Theme.Display != null) title.font = Theme.Display;
            if (!string.IsNullOrEmpty(card.typeLine)) Line(list, card.typeLine, 20, Theme.TextDim);
            if (!string.IsNullOrEmpty(card.text)) Line(list, Icons.Symbols(card.text.Trim()), 23, Theme.Text);
            if (!string.IsNullOrEmpty(live)) Line(list, live.Trim(), 21, Theme.Text);

            var heading = Line(list, "Rulings", 22, Theme.Gold);
            heading.fontStyle = FontStyles.Bold;
            var waiting = Line(list, "Loading rulings from Scryfall…", 16, Theme.TextDim);
            string name = card.name;
            CardData.Instance.Rulings(name, (rulings, fetched) =>
            {
                if (list == null) return;
                if (rulings == null) { waiting.text = "Rulings are not available (offline, and none saved yet)."; return; }
                if (rulings.Count == 0) { heading.gameObject.SetActive(false); waiting.gameObject.SetActive(false); return; } // nothing to say
                waiting.text = "From Scryfall, " + (DateTime.UtcNow - fetched > TimeSpan.FromDays(1)
                    ? "saved " + fetched.ToLocalTime().ToString("yyyy-MM-dd") : "today") + ". The game itself follows Forge's rules engine.";
                foreach (var r in rulings)
                    Line(list, "<color=#C2BBAE><size=14>" + r.date + "  ·  " + (r.source == "wotc" ? "Wizards of the Coast" : "Scryfall")
                        + "</size></color>\n" + Icons.Symbols(r.text ?? ""), 16, Theme.Text);
            });

            // Bottom bar: open on Scryfall, close.
            var bar = Ui.Rect(s, "Bar");
            Ui.Anchor(bar, 0.53f, 0.04f, 0.97f, 0.11f);
            Ui.HRow(bar, 10, 0, TextAnchor.MiddleRight, true);
            MenuScreen.Choice(bar, "Open on Scryfall", false, () =>
                Application.OpenURL("https://scryfall.com/search?q=" + UnityEngine.Networking.UnityWebRequest.EscapeURL("!\"" + name + "\"")));
            if (compare != null && (compare.CanPin || compare.IsPinned) && compare.TogglePin != null)
            {
                var toggle = compare.TogglePin;
                MenuScreen.Choice(bar, compare.IsPinned ? "Unpin" : "Pin to compare", compare.IsPinned, () => { toggle(); Close(); });
            }
            MenuScreen.Choice(bar, "Close", false, Close);
        }

        /// <summary>The pinned card, compact, above this card's words: name and cost, type, P/T, text.</summary>
        static void PinnedBlock(RectTransform list, MTGFabric.Game.CardComparison.Face pin)
        {
            var box = Ui.Round(Ui.Panel(list, "Pinned", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.08f), false));
            var col = Ui.VCol(box.rectTransform, 4, 12);
            col.childControlHeight = true;
            col.childForceExpandHeight = false;
            box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var head = Line(box.rectTransform, "PINNED  ·  " + pin.Name + (string.IsNullOrEmpty(pin.ManaCost) ? "" : "  " + Icons.Symbols(pin.ManaCost)), 16, Theme.Gold);
            head.characterSpacing = 1;
            string stats = (pin.TypeLine ?? "") + (pin.Power.HasValue && pin.Toughness.HasValue ? "   " + pin.Power + "/" + pin.Toughness : "");
            if (stats.Trim().Length > 0) Line(box.rectTransform, stats, 15, Theme.TextDim);
            if (!string.IsNullOrEmpty(pin.Text)) Line(box.rectTransform, Icons.Symbols(pin.Text.Trim()), 15, Theme.Text);
        }

        static TextMeshProUGUI Line(RectTransform list, string text, float size, Color color)
        {
            var t = Ui.Text(list, text, size, color, TextAlignmentOptions.TopLeft);
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            var fitter = t.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return t;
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
