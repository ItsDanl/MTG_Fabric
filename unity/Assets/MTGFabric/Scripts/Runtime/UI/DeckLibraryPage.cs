using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Your decks: a wall of commander art to choose from, and beside it the chosen deck with what you can do to it.
    /// One click chooses a deck, a double click opens it.
    /// </summary>
    public sealed class DeckLibraryPage
    {
        const float Foot = 66, Gap = 44, Left = 40, Head = 128, Edge = 40;

        static readonly Color Slab = Theme.Hex("#26302C");

        sealed class Tile
        {
            public string file;
            public RectTransform box;
            public DeckLibrarySearch names;
            public GameObject frame;
        }

        readonly RectTransform page, panel, tileRoot, pits, newDeck, separator, cardPlace, wall;
        readonly Func<string, DeckModel> model;
        readonly Action<string> edit, delete;
        readonly Func<string, bool> canDelete, isTest;
        readonly TMP_InputField search;
        readonly Button clear, import, editButton, export, remove;
        readonly TextMeshProUGUI title, nothing, deckName, commanderName, cardCount, rating;
        readonly RawImage card;
        readonly ScrollRect scroll;
        readonly List<Tile> tiles = new List<Tile>();
        string chosen;
        float laidWidth, laidHeight;
        int shows; // the newest deck asked for: a slow picture of an earlier one is dropped
        bool deleteArmed;

        public DeckLibraryPage(RectTransform page, Func<string, DeckModel> model, Action<string> edit, Action import,
            Func<string, bool> canDelete, Action<string> delete, Func<string, bool> isTest)
        {
            this.page = page;
            this.model = model;
            this.edit = edit;
            this.canDelete = canDelete;
            this.delete = delete;
            this.isTest = isTest;

            // The ground goes on to the left, behind the menu's banner.
            Ui.Stretch(Flat.Textured(Ui.Panel(page, "Head", Flat.PanelColor), Flat.PanelColor).rectTransform, -page.offsetMin.x);
            Ui.Stretch((RectTransform)PageAir.On(page).transform, -page.offsetMin.x);
            wall = DeckParts.Wall(page, "Wall");
            DeckParts.Shade(wall, true);
            title = Flat.Title(page, "Decks", 52, TextAlignmentOptions.Left);
            title.overflowMode = TextOverflowModes.Overflow;
            search = Flat.Input(page, "Search decks and cards", 256);
            search.name = "Deck library search";
            search.onValueChanged.AddListener(_ => { Disarm(); scroll.StopMovement(); tileRoot.anchoredPosition = Vector2.zero; Lay(); ChooseVisible(); });
            clear = Flat.Quiet(page, "Clear", () => search.text = "", "Clear deck search");
            this.import = Flat.Quiet(page, "Import", () => { Disarm(); import(); }, "Button Import Deck");

            tileRoot = DeckParts.PlainScroll(page, "Tiles", out scroll);
            scroll.viewport.GetComponent<Image>().color = Color.clear;
            ((RectTransform)scroll.verticalScrollbar.transform).offsetMax = new Vector2(0, -Edge); // level with the first row
            pits = Ui.Stretch(Ui.Rect(tileRoot, "Niches"));
            var plus = Ui.Clickable(Flat.Textured(Ui.Panel(tileRoot, "Button New deck", Slab), Theme.Hex("#0D1210")).gameObject, () => edit(null));
            newDeck = (RectTransform)plus.transform;
            Light(plus);
            var cross = Ui.Rect(newDeck, "Plus");
            cross.anchorMin = cross.anchorMax = new Vector2(0.5f, 0.6f);
            foreach (var size in new[] { new Vector2(56, 7), new Vector2(7, 56) })
                Ui.Panel(cross, "Stroke", Theme.Hex("#D8CDB6"), false).rectTransform.sizeDelta = size;
            Flat.AcrossBottom(Ui.Panel(newDeck, "Lit edge", new Color(0, 0, 0, 0.5f), false), 0, 2);
            Flat.Across(Ui.Panel(newDeck, "Light edge", new Color(1, 1, 1, 0.16f), false), 0, 2);
            var words = DeckParts.Words(newDeck, "New deck", 24, Flat.Ivory, TextAlignmentOptions.Center, true);
            Flat.AcrossBottom(words, 22, 34);
            nothing = DeckParts.Words(page, "No deck has that name or card", 24, DeckParts.Ink, TextAlignmentOptions.Center, true, "Empty deck library");

            panel = Flat.Textured(Ui.Panel(page, "Chosen deck", Flat.PanelColor), Flat.PanelColor).rectTransform;
            panel.SetSiblingIndex(2); // under the marble, whose moulding lies over its edge
            card = DeckParts.CardFace(panel, "Commander", 440);
            cardPlace = (RectTransform)card.transform.parent;
            Ui.Clickable(cardPlace.gameObject, () => { if (chosen != null) edit(chosen); }).transition = Selectable.Transition.None;
            deckName = Flat.Title(panel, "", 38, TextAlignmentOptions.Center, "Deck name");
            deckName.enableAutoSizing = true;
            deckName.fontSizeMin = 26;
            deckName.fontSizeMax = 38;
            deckName.overflowMode = TextOverflowModes.Ellipsis;
            commanderName = DeckParts.Words(panel, "", 24, Flat.Dim, TextAlignmentOptions.Center, name: "Commander name");
            separator = Ui.Rect(panel, "Separator place");
            cardCount = DeckParts.Words(panel, "", 24, Flat.Ivory, TextAlignmentOptions.Left, name: "Card count");
            rating = DeckParts.Words(panel, "", 24, Flat.Ivory, TextAlignmentOptions.Right, name: "Rating");
            rating.raycastTarget = true;
            export = Flat.Quiet(panel, "Export", Copy, "Export deck");
            remove = Craft.Paint(Flat.Quiet(panel, "Delete", Delete, "Delete deck"), Craft.Kind.Danger);
            editButton = Flat.Main(panel, "Edit deck", () => { if (chosen != null) edit(chosen); }, "Edit deck");
            panel.gameObject.AddComponent<Resized>().Changed = () => { if (Resize()) Lay(); };
        }

        /// <summary>Shows these decks. The one you chose stays chosen if it is still here.</summary>
        public void Show(IEnumerable<string> files, string choose = null)
        {
            foreach (var t in tiles)
            {
                t.box.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(t.box.gameObject);
            }
            tiles.Clear();
            foreach (string file in files) tiles.Add(Build(file));
            chosen = new[] { choose, chosen, tiles.FirstOrDefault()?.file }.FirstOrDefault(f => tiles.Any(t => t.file == f));
            Resize();
            Lay();
            Choose(chosen);
        }

        Tile Build(string file)
        {
            var deck = model(file);
            var plate = Ui.Panel(tileRoot, "Tile " + DeckLibrary.DisplayName(file), Slab);
            var box = plate.rectTransform;
            var art = Ui.Panel(box, "Picture place", DeckParts.Well, false).rectTransform;
            Ui.Stretch(art, 0, Foot, 0, 0);
            var leader = deck.Commanders.FirstOrDefault() ?? deck.Main.FirstOrDefault();
            if (leader != null) DeckParts.CoverArtOf(art, leader.Name, leader.Printing, 0.6f);
            Flat.AcrossBottom(Ui.Panel(box, "Edge", Theme.Hex("#8C7B55"), false), Foot - 3, 3);
            var name = DeckParts.Words(box, deck.Title, 23, Flat.Ivory, TextAlignmentOptions.Left, true, "Label");
            name.textWrappingMode = TextWrappingModes.Normal; // a long name takes two smaller lines
            name.enableAutoSizing = true;
            name.fontSizeMin = 18;
            name.fontSizeMax = 23;
            name.lineSpacing = -12;
            var pips = Ui.Rect(box, "Colours");
            Flat.AcrossBottom(pips, 0, Foot - 3);
            void Colours()
            {
                if (box == null) return;
                Ui.Clear(pips);
                string colours = Identity(deck);
                for (int i = 0; i < colours.Length; i++)
                {
                    var pip = DeckParts.Pip(pips, colours[i].ToString(), 20);
                    pip.anchorMin = pip.anchorMax = pip.pivot = new Vector2(1, 0.5f);
                    pip.anchoredPosition = new Vector2(-12 - (colours.Length - 1 - i) * 24, 0);
                }
                Flat.AcrossBottom(name, 0, Foot - 3, 14, 20 + colours.Length * 24);
            }
            Colours();
            if (deck.Commanders.Count > 0) CardData.Instance.Ensure(deck.Commanders.Select(e => e.Name).ToList(), Colours);
            if (!isTest(file) && DeckLegality.IsLegal(file) == false)
            {
                var mark = DeckParts.ProblemMark(box, 30);
                var rt = mark.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.one;
                rt.anchoredPosition = new Vector2(-10, -10);
                rt.sizeDelta = new Vector2(30, 30);
                Tooltip.Attach(mark, string.Join("\n", DeckLegality.Problems(file)));
            }
            var frame = DeckParts.ChosenOnStone(box).gameObject;
            var tile = new Tile { file = file, box = box, names = new DeckLibrarySearch(deck), frame = frame };
            Light(Ui.Clickable(plate.gameObject, () => Choose(file)));
            plate.gameObject.AddComponent<DoubleClick>().Clicked = () => edit(file);
            return tile;
        }

        /// <summary>Under the pointer a tile grows a little; its colours stay true, so the art is never washed out.</summary>
        static void Light(Button b)
        {
            b.transition = Selectable.Transition.None;
            Juice.HoverGrow(b.gameObject, 1.025f);
        }

        static string Identity(DeckModel deck)
        {
            var known = deck.Commanders.Select(e => CardData.Instance.Cached(e.Name)).Where(c => c != null).ToList();
            if (known.Count == 0) return "";
            string all = string.Concat("WUBRG".Where(c => known.Any(k => k.color_identity.Contains(c.ToString()))));
            return all.Length == 0 ? "C" : all;
        }

        float SideWidth => laidWidth > 2000 ? 580 : 452;

        /// <summary>Places what depends on the window. True if it changed.</summary>
        bool Resize()
        {
            float w = page.rect.width, h = page.rect.height;
            if (w <= 0 || Mathf.Approximately(w, laidWidth) && Mathf.Approximately(h, laidHeight)) return false;
            laidWidth = w;
            laidHeight = h;
            bool wide = w > 2000;
            float side = SideWidth, m = 32, inner = side - m - Flat.ScreenEdge, list = w - side;
            Flat.At(title, Left, 40, 200, 68);
            float right = list - 32;
            Flat.At(import, right - 158, Flat.ScreenEdge, 158, 52);
            Flat.At(search, Left + 232, Flat.ScreenEdge, Mathf.Min(700, right - 158 - 24 - Left - 232), 52);
            Flat.At(clear, ((RectTransform)search.transform).anchoredPosition.x + ((RectTransform)search.transform).sizeDelta.x - 96, Flat.ScreenEdge + 4, 92, 44);
            Flat.At(wall, 0, Head, list, h - Head - Flat.ScreenEdge);
            Flat.At(scroll.viewport, 0, Head, list - 6, h - Head - Flat.ScreenEdge);
            Flat.At(nothing, Left, h * 0.45f, right - Left, 40);

            Flat.At(panel, list, 0, side, h);
            float cardWidth = wide ? 440 : inner, cardHeight = DeckParts.CardHeight(cardWidth), y = Flat.ScreenEdge;
            Flat.At(cardPlace, m + (inner - cardWidth) / 2, y, cardWidth, cardHeight);
            y += cardHeight + (wide ? 20 : 24);
            Flat.At(deckName, m, y, inner, 58);
            Flat.At(commanderName, m, y + 60, inner, 32);
            Flat.At(separator, m, y + 104, inner, 44);
            Ui.Clear(separator);
            Flat.Rule(separator, 22, inner, "bone");
            Flat.At(cardCount, m, h - 242, inner / 2, 36);
            Flat.At(rating, m + inner / 2, h - 242, inner / 2, 36);
            float half = (inner - 16) / 2;
            Flat.At(export, m, h - 192, half, 56);
            Flat.At(remove, m + half + 16, h - 192, half, 56);
            Flat.At(editButton, m, h - Flat.ScreenEdge - 72, inner, 72);
            return true;
        }

        /// <summary>The wall: as many columns as fit, a new deck first, then the decks that match the search.</summary>
        void Lay()
        {
            var matches = DeckLibrarySearch.Compile(search.text);
            bool searching = !string.IsNullOrWhiteSpace(search.text);
            float room = laidWidth - SideWidth - Left - 32;
            int columns = Mathf.Max(2, Mathf.RoundToInt((room + Gap) / (270 + Gap)));
            float width = (room - Gap * (columns - 1)) / columns, height = width / 1.37f + Foot;
            // Whole rows down to the foot of the wall, by making every place a little taller or shorter.
            float tall = laidHeight - Flat.ScreenEdge - Head - Edge + Gap - DeckParts.PitRim - 12;
            height = Mathf.Clamp(tall / Mathf.Max(1, Mathf.RoundToInt(tall / (height + Gap))) - Gap, height * .85f, height * 1.15f);
            int place = 0;
            Ui.Clear(pits);
            void Put(RectTransform box)
            {
                var pit = DeckParts.Pit(pits, "Niche").rectTransform;
                float x = Left + place % columns * (width + Gap), y = Edge + place / columns * (height + Gap);
                Flat.At(pit, x - DeckParts.PitRim, y - DeckParts.PitRim, width + 2 * DeckParts.PitRim, height + 2 * DeckParts.PitRim);
                place++;
                if (box == null) return;
                Flat.At(box, Left, Edge, width, height);
                box.pivot = new Vector2(0.5f, 0.5f); // grows from its middle
                box.anchoredPosition = new Vector2(x + width / 2, -y - height / 2);
            }
            newDeck.gameObject.SetActive(!searching);
            if (!searching) Put(newDeck);
            int found = 0;
            foreach (var t in tiles)
            {
                bool on = matches(t.names);
                t.box.gameObject.SetActive(on);
                if (!on) continue;
                found++;
                Put(t.box);
            }
            tileRoot.sizeDelta = new Vector2(tileRoot.sizeDelta.x, Edge + (place + columns - 1) / columns * (height + Gap));
            // The wall is carved for more decks than you have.
            int seen = Mathf.FloorToInt(tall / (height + Gap) + .01f) * columns;
            while (place < seen && !(searching && found == 0)) Put(null);
            nothing.gameObject.SetActive(searching && found == 0);
            clear.gameObject.SetActive(search.text.Length > 0);
        }

        /// <summary>What the panel's buttons act on must be on screen: a search that hides the chosen deck chooses the first it found.</summary>
        void ChooseVisible()
        {
            var found = tiles.Where(t => t.box.gameObject.activeSelf).ToList();
            if (found.Count > 0 && found.All(t => t.file != chosen)) Choose(found[0].file);
        }

        void Choose(string file)
        {
            Disarm();
            Ui.SetLabel(export, "Export");
            chosen = file;
            foreach (var t in tiles) t.frame.SetActive(t.file == file);
            foreach (var b in new[] { export, editButton }) b.interactable = file != null;
            remove.interactable = file != null && canDelete(file);
            int mine = ++shows;
            card.enabled = false;
            if (file == null)
            {
                deckName.text = commanderName.text = cardCount.text = rating.text = "";
                return;
            }
            var deck = model(file);
            deckName.text = deck.Title;
            commanderName.text = deck.Commanders.Count == 0 ? "No commander" : string.Join(" and ", deck.Commanders.Select(e => CardData.Front(e.Name)));
            cardCount.text = deck.Total == 1 ? "1 card" : deck.Total + " cards";
            bool? legal = DeckLegality.IsLegal(file);
            var (level, reason) = CommanderBracket.Estimate(deck);
            bool wrong = legal == false && !isTest(file);
            rating.text = wrong ? deck.Commanders.Count > 0 && deck.Total != DeckRules.DeckSize ? "Needs " + DeckRules.DeckSize + " cards" : "Not legal" : legal == null && DeckLegality.Checking && !isTest(file) ? "Checking" : level > 0 ? CommanderBracket.Label(level) : "";
            rating.color = wrong ? Flat.Problem : Flat.Ivory;
            Tooltip.Attach(rating, wrong ? string.Join("\n", DeckLegality.Problems(file)) : level > 0 ? reason : "");
            var leader = deck.Commanders.FirstOrDefault() ?? deck.Main.FirstOrDefault();
            if (leader == null) return;
            Standin.Load(card, Standin.Kind.Card, leader.Name, PreferredPrintings.Resolve(leader.Name, leader.Printing), () => mine == shows);
        }

        void Copy()
        {
            if (chosen == null) return;
            GUIUtility.systemCopyBuffer = model(chosen).ToText(true);
            Ui.SetLabel(export, "Copied");
        }

        /// <summary>Two clicks: the first asks on the button itself, the second deletes.</summary>
        void Delete()
        {
            if (chosen == null || !canDelete(chosen)) return;
            if (deleteArmed)
            {
                Disarm();
                int at = tiles.FindIndex(t => t.file == chosen);
                string gone = chosen, next = at + 1 < tiles.Count ? tiles[at + 1].file : at > 0 ? tiles[at - 1].file : null;
                chosen = next; // its neighbour takes over, so the wall doesn't jump
                delete(gone);
                return;
            }
            deleteArmed = true;
            Ui.SetLabel(remove, "Delete it?");
        }

        void Disarm()
        {
            if (!deleteArmed) return;
            deleteArmed = false;
            Ui.SetLabel(remove, "Delete");
        }

        sealed class DoubleClick : MonoBehaviour, IPointerClickHandler
        {
            public Action Clicked;
            public void OnPointerClick(PointerEventData e) { if (e.clickCount == 2) Clicked(); }
        }

        sealed class Resized : MonoBehaviour
        {
            public Action Changed;
            void Update() => Changed();
        }
    }
}
