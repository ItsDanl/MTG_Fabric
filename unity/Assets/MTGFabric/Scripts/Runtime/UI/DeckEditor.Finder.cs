using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Finding cards to add: the search box, the filters and what they find.</summary>
    public sealed partial class DeckEditor
    {
        const int MostFound = 1000;
        static readonly (string name, string[] types)[] MainTypes =
        {
            ("Creatures", new[] { "Creature" }), ("Spells", new[] { "Instant", "Sorcery" }), ("Artifacts", new[] { "Artifact" }), ("Lands", new[] { "Land" }),
        };
        static readonly string[] SortNames = { "Best match", "Mana value", "Colour", "Type", "Rarity" };

        readonly HashSet<string> chipColours = new HashSet<string>(), chipTypes = new HashSet<string>(), chipRarity = new HashSet<string>();
        readonly HashSet<int> chipMv = new HashSet<int>();
        readonly List<(string colour, Button button)> colourButtons = new List<(string, Button)>();
        readonly List<(string[] types, Button button)> typeButtons = new List<(string[], Button)>();
        CardFinder finder;
        TMP_InputField searchInput;
        Button filtersButton;
        RectTransform filterSheet, nothingFound;
        TextMeshProUGUI nothingText;
        string role, shownQuery;
        int sortMode, searchVersion;
        bool finderDirty;

        bool ChipsOn => chipColours.Count + chipTypes.Count + chipRarity.Count + chipMv.Count > 0;

        void BuildFinder()
        {
            // Under the shared column and controls, over both views' backgrounds.
            var layer = Ui.Stretch(Ui.Rect(root, "Card finder"));
            finder = new CardFinder(layer)
            {
                InDeck = name => deck != null && InDeck(name),
                Entered = c =>
                {
                    hoveredName = c.name;
                    Read(c.name, CardImages.Printing(c.set, c.collector_number), null);
                    SetGhost(c);
                },
                Left = c =>
                {
                    if (c == null || hoveredName == c.name) hoveredName = null;
                    SetGhost(null);
                },
                Clicked = (c, card, allowed) =>
                {
                    if (EditorModalOpen) return;
                    if (allowed) AddCard(c, card);
                    else { Sfx.Play("error"); Status(Wrong(CardData.Front(c.name) + " is outside your commander's colours")); }
                },
            };
            nothingFound = Ui.Rect(layer, "Nothing found");
            nothingText = Flat.Title(nothingFound, "No cards found", 30, TextAlignmentOptions.Center);
            Ui.Stretch(nothingText.rectTransform);
            nothingFound.gameObject.SetActive(false);

            searchInput = Flat.Input(root, "Search cards", 200);
            searchInput.name = "Search cards";
            searchInput.textComponent.fontSize = 22;
            ((TextMeshProUGUI)searchInput.placeholder).fontSize = 22;
            searchInput.onSubmit.AddListener(_ => Search());
            searchInput.onValueChanged.AddListener(_ =>
            {
                if (role != null) { role = null; PaintRoles(); PaintRoleInDeck(); }
                SearchSoon();
            });
            foreach (string c in new[] { "W", "U", "B", "R", "G", "C" })
            {
                string colour = c;
                var b = Ui.Clickable(Ui.Panel(root, "Colour " + c, new Color(0, 0, 0, 0.001f)).gameObject, () => { Toggle(chipColours, colour); FiltersChanged(); });
                var ring = Ui.Panel(b.transform, "On", Flat.Ivory, false);
                ring.sprite = Theme.Circle;
                Centre(ring.rectTransform, 44);
                var gap = Ui.Panel(ring.transform, "Gap", Flat.PanelColor, false);
                gap.sprite = Theme.Circle;
                Ui.Stretch(gap.rectTransform, 3, 3, 3, 3);
                Centre(DeckParts.Pip(b.transform, c, 32), 32);
                colourButtons.Add((c, b));
            }
            foreach (var (name, types) in MainTypes)
            {
                var kinds = types;
                var b = Small(Flat.Quiet(root, name, () =>
                {
                    bool on = kinds.All(chipTypes.Contains);
                    foreach (string t in kinds) if (on) chipTypes.Remove(t); else chipTypes.Add(t);
                    FiltersChanged();
                }, "Type " + name));
                typeButtons.Add((types, b));
            }
            filtersButton = Small(Flat.Quiet(root, "Filters", ToggleFilters, "Filters"));
            viewButton = Small(Flat.Quiet(root, "List", () => { if (!EditorModalOpen) ShowListView(!listView); }, "Switch view"));
            PaintFilters();
        }

        static void Centre(RectTransform rt, float size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(size, size);
        }

        static void Toggle<T>(HashSet<T> set, T value)
        {
            if (!set.Remove(value)) set.Add(value);
        }

        void ArrangeFinderInTray(float left)
        {
            float y = laidHeight - TrayHeight + 16, x = left + (Wide ? 36 : 28), right = laidWidth - (Wide ? 36 : 24), gap = Wide ? 14 : 8;
            float view = Wide ? 120 : 84, filters = Wide ? 120 : 92, type = Wide ? 130 : 106;
            Flat.At(viewButton, right - view, y, view, 52);
            Flat.At(filtersButton, right - view - gap - filters, y, filters, 52);
            float types = MainTypes.Length * (type + gap), colours = colourButtons.Count * 50 + gap * 2;
            float search = Mathf.Min(620, right - view - filters - 3 * gap - types - colours - x);
            Flat.At(searchInput, x, y, search, 52);
            x += search + gap * 2;
            foreach (var (_, b) in colourButtons) { Flat.At(b, x, y, 50, 52); x += 50; }
            x += gap;
            foreach (var (_, b) in typeButtons) { Flat.At(b, x, y, type, 52); x += type + gap; }
            Flat.At(finder.View, left, laidHeight - TrayHeight + 72, laidWidth - left, TrayHeight - 72);
            finder.AsRow(Wide ? 212 : 184, Wide ? 20 : 16);
            Flat.At(nothingFound, left, laidHeight - TrayHeight + 80, laidWidth - left, 180);
        }

        void ArrangeFinderAsGrid(float left, float width)
        {
            const float filters = 120, gap = 10;
            Flat.At(searchInput, left, 32, width - filters - gap, 52);
            Flat.At(filtersButton, left + width - filters, 32, filters, 52);
            float x = left - 6;
            foreach (var (_, b) in colourButtons) { Flat.At(b, x, 100, 50, 52); x += 50; }
            x += 20;
            float type = Mathf.Min(150, (left + width - x - 3 * gap) / MainTypes.Length);
            foreach (var (_, b) in typeButtons) { Flat.At(b, x, 100, type, 52); x += type + gap; }
            Flat.At(finder.View, left - 6, 172, width + 16, laidHeight - 172);
            finder.AsGrid(Wide ? 4 : 3, 20);
            Flat.At(nothingFound, left, 300, width, 180);
        }

        // ---- the filter sheet ----

        void ToggleFilters()
        {
            if (filterSheet != null) CloseFilters(); else OpenFilters();
        }

        void CloseFilters()
        {
            if (filterSheet == null) return;
            UnityEngine.Object.Destroy(filterSheet.gameObject);
            filterSheet = null;
            PaintFilters();
        }

        void OpenFilters()
        {
            const float w = 640, h = 400;
            filterSheet = Ui.Stretch(Ui.Rect(root, "Filter sheet"));
            DeckPopupFrame.PointerOnly(Ui.Clickable(Ui.Stretch(Ui.Panel(filterSheet, "Outside", new Color(0, 0, 0, 0.001f)).rectTransform).gameObject, CloseFilters));
            var box = Flat.Textured(Ui.Panel(filterSheet, "Box", Flat.PanelColor), Theme.Hex("#1B2320")).rectTransform;
            DeckParts.Frame(box, 1, Theme.Hex("#4B544F"), "Edge");
            var from = ((RectTransform)filtersButton.transform).anchoredPosition;
            float x = Mathf.Min(from.x, laidWidth - w - 24);
            Flat.At(box, x, listView ? -from.y + 60 : -from.y - h - 8, w, h);
            void Heading(string text, float y) => Flat.At(DeckParts.Words(box, text, 20, Flat.Dim, name: "Heading"), 24, y, 300, 26);
            Button Option(string label, float ox, float y, float width, Func<bool> on, Action pick)
            {
                Button b = null;
                b = Small(Flat.Quiet(box, label, () =>
                {
                    pick();
                    FiltersChanged();
                    CloseFilters();
                    OpenFilters(); // paints every choice again
                }, "Filter " + label));
                Flat.At(b, ox, y, width, 44);
                Craft.Chosen(b, on());
                return b;
            }
            PaintFilters();
            Heading("Mana value", 18);
            for (int i = 0; i < 8; i++) { int mv = i; Option(i == 7 ? "7+" : i.ToString(), 24 + i * 74.5f, 48, 68, () => chipMv.Contains(mv), () => Toggle(chipMv, mv)); }
            Heading("More types", 108);
            string[] more = { "Enchantment", "Planeswalker", "Battle" };
            for (int i = 0; i < 3; i++) { string t = more[i]; Option(t, 24 + i * 199, 138, 192, () => chipTypes.Contains(t), () => Toggle(chipTypes, t)); }
            Heading("Rarity", 198);
            var rarities = new[] { ("C", "Common"), ("U", "Uncommon"), ("R", "Rare"), ("M", "Mythic") };
            for (int i = 0; i < 4; i++) { string r = rarities[i].Item1; Option(rarities[i].Item2, 24 + i * 149, 228, 143, () => chipRarity.Contains(r), () => Toggle(chipRarity, r)); }
            Flat.At(Small(Flat.Quiet(box, SortNames[sortMode], () =>
            {
                sortMode = (sortMode + 1) % SortNames.Length;
                FiltersChanged();
                CloseFilters();
                OpenFilters();
            }, "Sort")), 24, 318 + 12, 292, 48);
            Heading("Sort by", 292);
            var clear = Small(Flat.Quiet(box, "Clear", () =>
            {
                chipColours.Clear(); chipTypes.Clear(); chipMv.Clear(); chipRarity.Clear();
                sortMode = 0;
                FiltersChanged();
                CloseFilters();
            }, "Clear filters"));
            clear.interactable = ChipsOn || sortMode != 0;
            Flat.At(clear, 324, 330, 292, 48);
        }

        void FiltersChanged()
        {
            if (role != null) { role = null; PaintRoles(); PaintRoleInDeck(); }
            PaintFilters();
            Search();
        }

        void PaintFilters()
        {
            foreach (var (colour, b) in colourButtons)
            {
                bool on = chipColours.Contains(colour);
                b.transform.Find("On").gameObject.SetActive(on);
                Ui.GetOrAdd<CanvasGroup>(b.transform.GetChild(1).gameObject).alpha = on || chipColours.Count == 0 ? 1 : 0.5f;
            }
            foreach (var (types, b) in typeButtons) Craft.Chosen(b, types.All(chipTypes.Contains));
            int hidden = chipMv.Count + chipRarity.Count + chipTypes.Count(t => !MainTypes.Any(m => m.types.Contains(t))) + (sortMode != 0 ? 1 : 0);
            Ui.SetLabel(filtersButton, hidden == 0 ? "Filters" : "Filters " + hidden);
            Craft.Chosen(filtersButton, hidden > 0 || filterSheet != null);
        }

        // ---- searching ----

        /// <summary>Searches once typing pauses (only with the card index; Scryfall searches on Enter).</summary>
        void SearchSoon()
        {
            if (CardIndexFile.Current == null) return;
            int version = ++searchVersion;
            MainThread.After(0.2f, () => { if (version == searchVersion && root.gameObject.activeInHierarchy) Search(); });
        }

        /// <summary>
        /// Searches Forge's card index (instant, offline, every result playable) once it is loaded; Scryfall before that,
        /// and for what players use most: popular commanders for a new deck, popular cards in your colours, or in a role.
        /// </summary>
        void Search()
        {
            searchVersion++;
            string text = searchInput.text.Trim();
            var index = CardIndexFile.Current;
            if (role == null && (text.Length > 0 || ChipsOn || sortMode != 0) && index != null) { SearchIndex(text, index, null); return; }
            var known = deck.Commanders.Select(c => CardData.Instance.Cached(c.Name)).ToList();
            // Filter by colour identity only when every commander's colours are known (unknown is not colourless).
            bool colours = deck.Commanders.Count > 0 && known.All(k => k != null);
            string identity = colours ? string.Concat(known.SelectMany(k => k.color_identity).Distinct()).ToLowerInvariant() : "";
            string q = (text.Length > 0 ? text + " " : role != null ? RoleQuery(role) + " " : deck.Commanders.Count == 0 ? "is:commander " : "")
                + "legal:commander" + (colours ? " id<=" + (identity.Length == 0 ? "c" : identity) : "");
            if (q == shownQuery) return; // these results are already on screen
            shownQuery = q;
            string wanted = role;
            CardData.Instance.Search(q, found =>
            {
                if (q != shownQuery) return; // a newer search replaced this one
                if (found.Count == 0 && index != null) { SearchIndex("", index, wanted); return; } // offline
                // Only cards Forge can play, and Forge's own facts for them.
                ShowResults(index == null ? found : found.Where(c => index.Find(c.name) != null).ToList(), _ => true);
            });
        }

        /// <summary>Scryfall's players sort cards by what they do (its "oracle tags").</summary>
        static string RoleQuery(string role) => role switch
        {
            "Ramp" => "otag:ramp -t:land",
            "Card draw" => "otag:draw -t:land",
            "Removal" => "otag:removal -t:land",
            "Tutor" => "otag:tutor -otag:ramp",
            "Protection" => "otag:protection -t:land",
            _ => "o:create o:token -t:land",
        };

        /// <summary>
        /// Local search: Commander-legal cards matching the query, best name matches first. Cards inside the
        /// commander's colour identity come first; the rest follow dimmed (they can't go in this deck).
        /// </summary>
        void SearchIndex(string text, CardIndex index, string wanted)
        {
            var commanders = deck.Commanders.Select(c => index.Find(c.Name)).ToList();
            bool colours = deck.Commanders.Count > 0 && commanders.All(c => c != null);
            string identity = string.Concat(commanders.Where(c => c != null).Select(c => c.Identity));
            bool Fits(IndexCard c) => !colours || c.Identity.All(ch => identity.IndexOf(ch) >= 0);
            var test = CardSearch.Compile(text, index);
            var found = Sort(index.Cards.Where(c => test(c) && ChipsAllow(c) && index.IsLegal(c, "Commander")
                && (wanted == null || Fits(c) && DeckStats.FunctionsOf(c.ToInfo()).Contains(wanted))), text).ToList();
            shownQuery = null;
            var inside = found.Where(Fits).ToList();
            var fits = new HashSet<string>(inside.Select(c => c.Name));
            ShowResults(inside.Concat(found.Where(c => !Fits(c))).Take(MostFound).Select(c => c.ToInfo()).ToList(), c => fits.Contains(c.name));
        }

        void ShowResults(List<CardInfo> found, Func<CardInfo, bool> allowed)
        {
            nothingFound.gameObject.SetActive(found.Count == 0);
            finder.Show(found, allowed);
        }

        bool ChipsAllow(IndexCard c)
        {
            if (chipColours.Count > 0 && !chipColours.Any(x => x == "C" ? c.Colors.Length == 0 : c.Colors.Contains(x))) return false;
            if (chipTypes.Count > 0 && !chipTypes.Any(t => (c.TypeLine ?? "").Contains(t))) return false;
            if (chipMv.Count > 0 && !chipMv.Contains(Math.Min(7, (int)c.ManaValue))) return false;
            if (chipRarity.Count > 0 && !chipRarity.Contains(c.Rarity ?? "")) return false;
            return true;
        }

        IEnumerable<IndexCard> Sort(IEnumerable<IndexCard> cards, string text)
        {
            switch (sortMode)
            {
                case 1: return cards.OrderBy(c => c.ManaValue).ThenBy(c => c.Name);
                case 2: return cards.OrderBy(c => ColourOrder(c.Colors)).ThenBy(c => c.ManaValue).ThenBy(c => c.Name);
                case 3: return cards.OrderBy(c => TypeOrder(new CardInfo { type_line = c.TypeLine }.MainType())).ThenBy(c => c.ManaValue).ThenBy(c => c.Name);
                case 4: return cards.OrderBy(c => RarityOrder(c.Rarity)).ThenBy(c => c.Name);
                default: return cards.OrderBy(c => NameRank(c.Name, text)).ThenBy(c => c.Name);
            }
        }

        /// <summary>Mythic, rare, uncommon, common, then anything else.</summary>
        static int RarityOrder(string r)
        {
            int i = "MRUC".IndexOf(r ?? "?", StringComparison.Ordinal);
            return i < 0 ? 9 : i;
        }

        /// <summary>Mono colours in WUBRG order, then multicolour, then colourless.</summary>
        static int ColourOrder(string colours) =>
            colours.Length == 0 ? 7 : colours.Length > 1 ? 6 : "WUBRG".IndexOf(colours[0]);

        /// <summary>0 = exact name, 1 = name starts with the text, 2 = a word starts with it, 3 = anything else.</summary>
        static int NameRank(string name, string text)
        {
            if (text.Length == 0) return 0;
            if (string.Equals(name, text, StringComparison.OrdinalIgnoreCase)) return 0;
            if (name.StartsWith(text, StringComparison.OrdinalIgnoreCase)) return 1;
            return name.IndexOf(" " + text, StringComparison.OrdinalIgnoreCase) >= 0 ? 2 : 3;
        }

        /// <summary>A card from the finder: into the deck, or one more copy if the rules allow another.</summary>
        void AddCard(CardInfo c, DeckCard from)
        {
            var known = CardIndexFile.Current?.Find(c.name);
            var have = deck.Main.Concat(deck.Commanders).FirstOrDefault(e =>
                string.Equals(CardData.Front(e.Name), CardData.Front(c.name), StringComparison.OrdinalIgnoreCase));
            if (have != null && (deck.Commanders.Contains(have) || known != null && have.Count >= DeckRules.MaxCopies(known)))
            {
                Status(CardData.Front(c.name) + " is already in the deck");
                return;
            }
            Sfx.Play("confirm");
            if (have != null) { have.Count++; Changed1(have); return; }
            bool leads = BecomesCommander(c);
            deck.Add(c.name, c.set?.ToUpperInvariant(), c.collector_number);
            var added = deck.Main.Last();
            if (leads) { deck.MakeCommander(added); added = deck.Commanders.Last(); }
            flying = (added.Name, from.transform.TransformPoint(from.Rect.rect.min.x, from.Rect.rect.max.y, 0), from.Width);
            Redraw();
            if (leads) { shownQuery = null; Search(); } // now in this commander's colours
        }
    }
}
