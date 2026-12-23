using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>The list view: the whole deck as rows under its commander's picture, beside a large card finder.</summary>
    public sealed partial class DeckEditor
    {
        const float FullPitch = 29, HeadHeight = 44, BannerHeight = 224, FinderTop = 188;
        float rowPitch = FullPitch; // a little tighter when that shows the whole deck at once
        float RowHeight => rowPitch - 2;

        RectTransform finderWall, deckSheet, banner, bannerArt, curve, rowRoot;
        ScrollRect rowScroll;
        string bannerShows;
        readonly Dictionary<DeckModel.Entry, RowView> rows = new Dictionary<DeckModel.Entry, RowView>();

        sealed class RowView { public RectTransform box; public TextMeshProUGUI name; public GameObject cost; public Image plate; }

        void BuildList()
        {
            deckSheet = Flat.Textured(Ui.Panel(root, "Deck list", Flat.PanelColor), Flat.PanelColor).rectTransform;
            banner = Flat.Textured(Ui.Panel(deckSheet, "Commander banner", Flat.PanelColor, false), Flat.PanelColor).rectTransform;
            banner.gameObject.AddComponent<RectMask2D>();
            bannerArt = Ui.Stretch(Ui.Rect(banner, "Art"));
            var shade = Ui.Panel(banner, "Shade", new Color(0.035f, 0.05f, 0.045f, 0.93f), false);
            shade.sprite = Theme.FadeRight;
            Ui.Anchor(shade.rectTransform, 0, 0, 0.62f, 1);
            curve = Ui.Rect(banner, "Mana curve");
            Flat.AcrossBottom(Ui.Panel(banner, "Edge", Theme.Hex("#8C7B55"), false), 0, 3);
            rowRoot = DeckParts.PlainScroll(deckSheet, "Cards", out rowScroll);
        }

        void ArrangeList()
        {
            float h = laidHeight, deckWidth = Wide ? 1004 : 724, deckX = laidWidth - deckWidth;
            float readerWidth = Wide ? 344 : 280, readerX = deckX - (Wide ? 24 : 20) - readerWidth, left = Flat.ScreenEdge;
            Flat.At(side, 0, 0, deckX, h);
            Flat.At(deckSheet, deckX, 0, deckWidth, h);
            Flat.At(banner, 0, 0, deckWidth, BannerHeight);
            Flat.At(nameInput, deckX + 28, 38, deckWidth * 0.5f, 62);
            nameInput.textComponent.enableAutoSizing = true;
            nameInput.textComponent.fontSizeMin = 24;
            nameInput.textComponent.fontSizeMax = Wide ? 46 : 38;
            Flat.At(commanderText, deckX + 28, 102, deckWidth * 0.5f, 32);
            PlaceCount(deckX + 28, 154, deckWidth * 0.5f - 20);
            float curveWidth = Wide ? 336 : 272, curveRight = Flat.ScreenEdge - 12; // the bars stand 12 inside their box
            Ui.Stretch(bannerArt, 0, 0, curveWidth + curveRight, 0); // the art runs out into the stone before the curve
            Flat.At(curve, deckWidth - curveWidth - curveRight, 8, curveWidth, BannerHeight - 11);
            Ui.Stretch(rowScroll.viewport, 20, Flat.ScreenEdge + 80, Flat.ScreenEdge - 14, BannerHeight + 12);

            Welcome(deckSheet, 620, 250);
            float small = Wide ? 122 : 100, x = deckX + 24;
            foreach (var b in new[] { editorBack, importButton, exportButton, personalEntry }) { Flat.At(b, x, h - Flat.ScreenEdge - 64, small, 64); x += small + 12; }
            Flat.At(saveButton, x + 12, h - Flat.ScreenEdge - 64, laidWidth - Flat.ScreenEdge - x - 12, 64);

            Flat.At(viewButton, readerX, Flat.ScreenEdge, readerWidth, 52);
            float card = DeckParts.CardHeight(readerWidth);
            Flat.At(readerPlace, readerX, 124, readerWidth, card);
            Flat.At(readerArt, readerX, 140 + card, readerWidth, 52);
            Flat.At(readerRule, readerX, 212 + card, readerWidth, 28);
            for (int i = 0; i < Roles.Length; i++)
                Flat.At(roleButtons[Roles[i].role].button, readerX, 258 + card + i * 42, readerWidth, 36);
            Flat.At(finderWall, 0, FinderTop, readerX - (Wide ? 24 : 18), h - FinderTop);
            ArrangeFinderAsGrid(left, readerX - (Wide ? 32 : 24) - left);
            toastAt = new Vector2(left + (readerX - left) / 2, h - 24);
        }

        static readonly string[] Plural = { "Creatures", "Planeswalkers", "Battles", "Instants", "Sorceries", "Artifacts", "Enchantments", "Lands", "Other", "Cards" };

        void DrawList()
        {
            foreach (var gone in cards.Values) UnityEngine.Object.Destroy(gone.gameObject); // the table's cards; made again on return
            cards.Clear();
            ParkToolbar();
            hoveredEntry = null;
            DrawBanner();
            Ui.Clear(rowRoot);
            rows.Clear();
            int columns = Wide ? 3 : 2;
            float width = rowScroll.viewport.rect.width - 14, gap = 12, w = (width - gap * (columns - 1)) / columns, room = rowScroll.viewport.rect.height;
            var groups = deck.Main.GroupBy(e => TypeOrder(CardData.Instance.Cached(e.Name)?.MainType() ?? "Cards")).OrderBy(g => g.Key)
                .Select(g => (name: Plural[Mathf.Max(0, g.Key)], cards: Sorted(g).ToList())).ToList();
            if (deck.Commanders.Count > 0) groups.Insert(0, (deck.Commanders.Count > 1 ? "Commanders" : "Commander", deck.Commanders));
            // The whole deck at once, column after column, if the rows can be made to fit. A longer deck scrolls: then each
            // kind of card is one block across all columns, so that you read it top to bottom without going back up.
            rowPitch = FullPitch;
            while (rowPitch > 26 && Flow(groups, room, columns, w, gap, false) > columns) rowPitch--;
            bool fits = Flow(groups, room, columns, w, gap, false) <= columns;
            if (!fits) rowPitch = FullPitch;
            float height = fits ? room : Blocks(groups, columns, w, gap) + 8;
            if (fits) Flow(groups, room, columns, w, gap, true);
            rowRoot.sizeDelta = new Vector2(0, Mathf.Max(height, room));
            rowScroll.vertical = height > room;
        }

        /// <summary>One group under another, its cards running down each column in turn. Returns the height it took.</summary>
        float Blocks(List<(string name, List<DeckModel.Entry> cards)> groups, int columns, float w, float gap)
        {
            float y = 0, whole = columns * (w + gap) - gap;
            foreach (var (name, list) in groups)
            {
                Heading(name, list.Sum(c => c.Count), 0, y, whole);
                y += HeadHeight;
                int deep = (list.Count + columns - 1) / columns;
                for (int i = 0; i < list.Count; i++) MakeRow(list[i], i / deep * (w + gap), y + i % deep * rowPitch, w);
                y += deep * rowPitch;
            }
            return y;
        }

        /// <summary>Fills columns from the top; a group that runs on repeats its name. Returns the columns it took.</summary>
        int Flow(List<(string name, List<DeckModel.Entry> cards)> groups, float height, int columns, float w, float gap, bool draw)
        {
            int column = 0;
            float y = 0;
            foreach (var (name, list) in groups)
            {
                bool open = false, continued = false;
                foreach (var e in list)
                {
                    float needs = open ? rowPitch : HeadHeight + rowPitch;
                    if (y > 0 && y + needs > height) { column++; y = 0; continued = open; open = false; }
                    if (!open)
                    {
                        if (draw) Heading(name, continued ? -1 : list.Sum(c => c.Count), column * (w + gap), y, w);
                        y += HeadHeight;
                        open = true;
                    }
                    if (draw) MakeRow(e, column * (w + gap), y, w);
                    y += rowPitch;
                }
            }
            return column + 1;
        }

        void Heading(string name, int count, float x, float y, float w)
        {
            var head = Flat.Title(rowRoot, name, 21, TextAlignmentOptions.BottomLeft, "Heading " + name);
            head.raycastTarget = false;
            if (count < 0) head.color = Flat.Dim; // the group runs on from the column before
            Flat.At(head, x, y, w - 50, HeadHeight - 6);
            if (count > 0) Flat.At(DeckParts.Words(rowRoot, count.ToString(), 21, Flat.Dim, TextAlignmentOptions.BottomRight, true, "Cards"), x + w - 50, y, 46, HeadHeight - 10);
        }

        void MakeRow(DeckModel.Entry e, float x, float y, float w)
        {
            var info = CardData.Instance.Cached(e.Name);
            var plate = Ui.Panel(rowRoot, "Row " + e.Name, RowColor);
            var box = Flat.At(plate, x, y, w, RowHeight);
            var view = rows[e] = new RowView { box = box, plate = plate };
            var art = FadeIn.Add(Ui.Rect(box, "Art"));
            Flat.At(art, 0, 0, 40, RowHeight);
            CardImages.Instance.Get(e.Name, e.Printing, tex =>
            {
                if (art == null) return;
                art.texture = tex;
                art.uvRect = new Rect(0.1f, 0.5f, 0.8f, 0.8f * RowHeight / 40 / DeckParts.CardHeight(1)); // a strip of the card's art
                art.enabled = true;
            });
            var costPlace = Ui.Stretch(Ui.Rect(box, "Cost"));
            view.cost = costPlace.gameObject;
            float cost = DeckParts.Cost(costPlace, info?.mana_cost, 19, 5, 4);
            float from = 48;
            string wrong = ProblemTip(e.Name);
            if (wrong != null)
            {
                var mark = DeckParts.ProblemMark(box, 20);
                Flat.At(mark, 46, (RowHeight - 20) / 2, 20, 20);
                Tooltip.Attach(mark, wrong);
                from = 72;
            }
            view.name = DeckParts.Words(box, "", 19, Flat.Ivory, TextAlignmentOptions.Left, false, "Name");
            view.name.richText = true;
            Flat.At(view.name, from, 0, w - from - cost - 10, RowHeight);
            view.name.enableAutoSizing = true;
            view.name.fontSizeMin = 16;
            view.name.fontSizeMax = 19;
            var nameSize = view.name.rectTransform.sizeDelta;
            NameRow(e, view);
            if (!InRole(e.Name))
            {
                view.name.color = new Color(Flat.Dim.r, Flat.Dim.g, Flat.Dim.b, 0.45f);
                art.color = new Color(0.4f, 0.4f, 0.4f, 1);
            }
            Hover.Attach(box.gameObject, () =>
            {
                hoveredEntry = e;
                plate.color = Flat.Raised;
                view.cost.SetActive(false);
                ShowTools(box, e, new Vector2(36, RowHeight), Vector2.zero);
                view.name.rectTransform.sizeDelta = new Vector2(w - from - toolbar.sizeDelta.x - 8, nameSize.y);
                Read(e.Name, e.Printing, e);
            }, () =>
            {
                plate.color = RowColor;
                view.cost.SetActive(true);
                view.name.rectTransform.sizeDelta = nameSize;
                if (hoveredEntry == e) hoveredEntry = null;
                if (toolbar.parent == box) ParkToolbar();
            });
        }

        static readonly Color RowColor = Theme.Hex("#1C2522");

        static void NameRow(DeckModel.Entry e, RowView view) =>
            view.name.text = (e.Count > 1 ? "<b>" + e.Count + "</b>  " : "") + "<noparse>" + CardData.Front(e.Name) + "</noparse>";

        void RefreshRow(DeckModel.Entry e)
        {
            if (rows.TryGetValue(e, out var view)) NameRow(e, view);
            DrawCurve();
        }

        void DrawBanner()
        {
            DrawCurve();
            var lead = deck.Commanders.FirstOrDefault();
            string shows = lead == null ? null : lead.Name + "|" + PreferredPrintings.Resolve(lead.Name, lead.Printing);
            if (shows == bannerShows) return;
            bannerShows = shows;
            Ui.Clear(bannerArt);
            if (lead != null) DeckParts.CoverArtOf(bannerArt, lead.Name, lead.Printing, 0.7f).gameObject.AddComponent<FadeOutRight>();
        }

        /// <summary>How many spells the deck has at each mana value, as bars of bone.</summary>
        void DrawCurve()
        {
            Ui.Clear(curve);
            var st = DeckStats.Of(deck.Main.SelectMany(e => Enumerable.Repeat(e.Name, e.Count)), CardData.Instance.Cached);
            int first = st.curve[0] > 0 ? 0 : 1, bars = 8 - first, most = Mathf.Max(1, st.curve.Max());
            float pitch = (curve.rect.width - 24) / 8, w = pitch - 8;
            for (int i = first; i < 8; i++)
            {
                float x = curve.rect.width - 12 - (8 - i) * pitch, h = Mathf.Max(2, 104f * st.curve[i] / most);
                var bar = Ui.Rect(curve, "Bar " + i).gameObject.AddComponent<RawImage>(); // cut from the table's stone
                bar.raycastTarget = false;
                bar.texture = DeckParts.Stone("stone");
                bar.uvRect = new Rect(i * 0.11f, 0.2f, 0.06f, 0.06f * h / w);
                Flat.At(bar, x, 166 - h, w, h);
                Flat.At(Ui.Panel(curve, "Light", new Color(1, 1, 1, 0.75f), false), x, 166 - h, w, Mathf.Min(2, h));
                Flat.At(DeckParts.Words(curve, st.curve[i].ToString(), 20, Flat.Ivory, TextAlignmentOptions.Bottom, true, "Cards"), x - 6, 166 - h - 30, w + 12, 28);
                Flat.At(DeckParts.Words(curve, i == 7 ? "7+" : i.ToString(), 20, Flat.Ivory, TextAlignmentOptions.Top, false, "Mana value"), x - 6, 172, w + 12, 28);
            }
        }
    }
}
