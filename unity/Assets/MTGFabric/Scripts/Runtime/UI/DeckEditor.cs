using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Deck editor: the deck grouped by type (with counts, +/−, make commander), a large preview of the hovered
    /// card, and a Scryfall search to add cards (limited to the commander's colours). "Validate" runs Forge's own
    /// Commander rules (mtgbridge.DeckCheck): yellow = changes not validated yet, green = Forge accepted this exact
    /// deck, red = Forge found problems. Decks are Moxfield-format text files.
    /// </summary>
    public sealed class DeckEditor
    {
        static readonly Color Yellow = Theme.Hex("#C9A227"), Green = Theme.Hex("#2E8B57"), Red = Theme.Hex("#A33A3A");
        static readonly Color Row = new Color(0.07f, 0.09f, 0.12f, 0.9f), RowHover = new Color(0.14f, 0.16f, 0.2f, 0.95f);

        readonly RectTransform root;
        readonly Func<ForgeServerSettings> settings;
        readonly Action onClose;
        DeckModel deck;
        string path, savedText, baseline, shownQuery; // savedText: the file; baseline: the deck as loaded or saved
        bool checking;
        RectTransform list, results;
        TMP_InputField nameInput, searchInput;
        TextMeshProUGUI countText, statusText, busyText;
        RectTransform busy, checkSpinner;
        Button validate;
        RawImage preview;
        string note; // kept in front of the status (e.g. which card became the commander)

        public DeckEditor(Transform parent, Func<ForgeServerSettings> settings, Action onClose)
        {
            this.settings = settings;
            this.onClose = onClose;
            var bg = Ui.Panel(parent, "Deck Editor", Color.white);
            bg.sprite = Theme.TableSurface();
            root = Ui.Stretch(bg.rectTransform);
            Juice.Appear(root.gameObject, 0.99f);
            Build();
            root.gameObject.SetActive(false);
        }

        /// <summary>Closes the editor without saving (the menu is being reset).</summary>
        public void Hide() => root.gameObject.SetActive(false);

        /// <summary>Shows a deck. <paramref name="check"/>: also run Forge's check once the cards are looked up.</summary>
        public void Open(string file, bool check = false, string note = null)
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            this.note = note;
            string text = file != null && File.Exists(file) ? Normalize(File.ReadAllText(file)) : null;
            // The same deck, unchanged since it was shown: everything on screen is still right.
            if (file != null && file == path && text == savedText && deck != null && deck.ToText() == baseline)
            {
                Status("");
                UpdateValidate();
                if (check) Validate();
                return;
            }
            path = file;
            deck = text != null ? DeckModel.Load(file) : new DeckModel { Name = "New deck" };
            savedText = text;
            baseline = deck.ToText();
            nameInput.text = deck.Name;
            Status("");
            ParkToolbar();
            Ui.Clear(list);
            rows.Clear();
            headers.Clear();
            preview.enabled = false;
            var names = deck.Commanders.Concat(deck.Main).Select(e => e.Name).ToList();
            // Group by type once Scryfall's card facts are known; the overlay shows only while something is fetched.
            CardData.Instance.Ensure(names, () =>
            {
                busy.gameObject.SetActive(false);
                Redraw();
                Search(); // the commander's colours are known now
                if (check) Validate();
            }, (done, total) =>
            {
                busy.gameObject.SetActive(true);
                busyText.text = $"Looking up {total} cards on Scryfall…\n<size=16><color=#8A93A6>{done} / {total}</color></size>";
            });
        }

        static string Normalize(string text) => text.Replace("\r\n", "\n");

        void Status(string text) =>
            statusText.text = string.IsNullOrEmpty(note) ? text : note + (text.Length > 0 ? "  ·  " + text : "");

        void Build()
        {
            var shade = Ui.Panel(root, "Shade", new Color(0, 0, 0, 0.35f), false);
            Ui.Stretch(shade.rectTransform);

            var top = Ui.Panel(root, "Top", new Color(0.02f, 0.03f, 0.04f, 0.8f)).rectTransform;
            Ui.Anchor(top, 0, 1, 1, 1);
            top.offsetMin = new Vector2(0, -68);
            top.offsetMax = Vector2.zero;
            Ui.HRow(top, 12, 12, TextAnchor.MiddleLeft);
            var back = Ui.Button(top, "Back", TryClose, 18);
            Theme.Ghost(back);
            Ui.Size(back, 110);
            nameInput = MenuScreen.Input(top, "Deck name", false);
            nameInput.textComponent.fontSize = 18;
            nameInput.onValueChanged.AddListener(_ => UpdateValidate());
            Ui.Size(nameInput.GetComponent<RectTransform>(), 320);
            countText = Ui.Text(top, "", 18, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(countText, 230);
            checkSpinner = Ui.Spinner(top, 26);
            checkSpinner.gameObject.SetActive(false);
            statusText = Ui.Text(top, "", 15, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Size(statusText, -1, -1, 1);
            var copy = Ui.Button(top, "Copy text", () => { GUIUtility.systemCopyBuffer = deck.ToText(); Status("Copied."); }, 16);
            Theme.Ghost(copy);
            Ui.Size(copy, 120);
            validate = Ui.Button(top, "Validate", Validate, 18, "Validate");
            Ui.Size(validate, 150);
            var save = Ui.Primary(Ui.Button(top, "Save", () => Save(), 18));
            Ui.Size(save, 120);

            var left = Glass(root, "Deck", 0, 0.36f);
            list = Ui.ScrollList(left, "Cards", out var scroll);
            scroll.scrollSensitivity = 30;
            Ui.Stretch((RectTransform)list.parent, 6, 6, 6, 6);
            list.parent.GetComponent<Image>().color = Color.clear;
            list.GetComponent<VerticalLayoutGroup>().spacing = 3;

            var mid = Ui.Rect(root, "Preview");
            Ui.Anchor(mid, 0.36f, 0, 0.56f, 1, 10);
            mid.offsetMax = new Vector2(-10, -78);
            preview = Ui.Rect(mid, "Image").gameObject.AddComponent<RawImage>();
            var fit = preview.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = CardWidget.BaseWidth / CardWidget.BaseHeight;
            preview.raycastTarget = false;
            preview.enabled = false;

            var right = Glass(root, "Search", 0.56f, 1);
            var bar = Ui.Rect(right, "Bar");
            Ui.Anchor(bar, 0, 1, 1, 1);
            bar.offsetMin = new Vector2(10, -56);
            bar.offsetMax = new Vector2(-10, -10);
            Ui.HRow(bar, 8, 0);
            searchInput = MenuScreen.Input(bar, "Search cards (name, or Scryfall syntax like t:dragon cmc<=3)", false);
            searchInput.textComponent.fontSize = 16;
            Ui.Size(searchInput.GetComponent<RectTransform>(), -1, -1, 1);
            searchInput.onSubmit.AddListener(_ => Search());
            var go = Ui.Button(bar, Icons.Game(Icons.Target) + " Search", Search, 16);
            Theme.Ghost(go);
            Ui.Size(go, 130);
            results = Ui.ScrollList(right, "Results", out var rscroll);
            rscroll.scrollSensitivity = 30;
            Ui.Stretch((RectTransform)results.parent, 10, 10, 10, 64);
            results.parent.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(results.GetComponent<VerticalLayoutGroup>()); // one layout group per object
            var grid = results.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(CardWidget.BaseWidth * 1.25f + 6, CardWidget.BaseHeight * 1.25f + 6);
            grid.spacing = new Vector2(6, 6);

            // "Working on it" over everything below the top bar (Back stays usable).
            busy = Ui.Panel(root, "Busy", new Color(0.03f, 0.04f, 0.06f, 0.82f)).rectTransform;
            Ui.Stretch(busy, 0, 0, 0, 68);
            var spinner = Ui.Spinner(busy, 64);
            spinner.anchorMin = spinner.anchorMax = new Vector2(0.5f, 0.56f);
            spinner.sizeDelta = new Vector2(64, 64);
            busyText = Ui.Text(busy, "", 22, Theme.Text, TextAlignmentOptions.Top);
            Ui.Anchor(busyText.rectTransform, 0.2f, 0.25f, 0.8f, 0.5f);
            busy.gameObject.SetActive(false);
            BuildToolbar();
        }

        static RectTransform Glass(RectTransform parent, string name, float x0, float x1)
        {
            var panel = Ui.Round(Ui.Panel(parent, name, new Color(0.03f, 0.04f, 0.06f, 0.72f))).rectTransform;
            Ui.Anchor(panel, x0, 0, x1, 1, 10);
            panel.offsetMax = new Vector2(-10, -78);
            return panel;
        }

        // ------------------------------------------------------------------
        //  The deck list: rows are built once and then updated in place (adding or removing a card touches one
        //  row, not the whole list). One shared toolbar (art, commander, −, +) sits on the row under the pointer.
        // ------------------------------------------------------------------

        sealed class RowView
        {
            public Image bg;
            public TextMeshProUGUI count;
            public string group;
            public List<DeckModel.Entry> owner;
        }

        readonly Dictionary<DeckModel.Entry, RowView> rows = new Dictionary<DeckModel.Entry, RowView>();
        readonly Dictionary<string, TextMeshProUGUI> headers = new Dictionary<string, TextMeshProUGUI>();
        RectTransform toolbar;
        Button artButton, crownButton, minusButton, plusButton;

        void Redraw()
        {
            if (deck == null) return;
            ParkToolbar();
            Ui.Clear(list);
            rows.Clear();
            headers.Clear();
            Section("Commander", deck.Commanders, deck.Commanders);
            foreach (var group in deck.Main.GroupBy(e => GroupOf(e, deck.Main)).OrderBy(g => TypeOrder(g.Key)))
                Section(group.Key, Sorted(group).ToList(), deck.Main);
            if (deck.Commanders.Count == 0 && deck.Main.Count == 0)
            {
                // An empty deck says how to start instead of showing a blank column.
                var hint = Ui.Text(list, "<size=22><color=#E2C275>An empty deck</color></size>\n\nSearch on the right and click a card to add it.\n"
                    + "Point at a legendary creature in the list and click the crown to make it your commander.\n"
                    + "Or import a whole list from Moxfield on the Decks page.", 17, Theme.TextDim, TextAlignmentOptions.TopLeft);
                hint.raycastTarget = false;
                Ui.Size(hint, -1, 200);
            }
            UpdateTotals();
        }

        static IEnumerable<DeckModel.Entry> Sorted(IEnumerable<DeckModel.Entry> entries) =>
            entries.OrderBy(e => CardData.Instance.Cached(e.Name)?.cmc ?? 0).ThenBy(e => e.Name);

        string GroupOf(DeckModel.Entry e, List<DeckModel.Entry> owner) =>
            owner == deck.Commanders ? "Commander" : CardData.Instance.Cached(e.Name)?.MainType() ?? "Cards";

        static int TypeOrder(string t) => Array.IndexOf(new[] { "Creature", "Planeswalker", "Battle", "Instant", "Sorcery", "Artifact", "Enchantment", "Land", "Other", "Cards" }, t);

        void Section(string group, List<DeckModel.Entry> entries, List<DeckModel.Entry> owner)
        {
            if (entries.Count == 0) return;
            var header = Ui.Text(list, "", 14, Theme.Gold);
            if (Theme.Display != null) header.font = Theme.Display;
            header.characterSpacing = 4;
            header.raycastTarget = false;
            Ui.Size(header, -1, 32, -1, 0);
            headers[group] = header;
            foreach (var e in entries) MakeRow(e, owner, group);
        }

        RowView MakeRow(DeckModel.Entry e, List<DeckModel.Entry> owner, string group)
        {
            var info = CardData.Instance.Cached(e.Name);
            var row = Ui.Round(Ui.Panel(list, "Row " + e.Name, Row));
            Ui.Size(row, -1, 36, -1, 0);
            Ui.HRow(row.rectTransform, 6, 4);
            row.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(10, 8, 3, 3);
            var count = Ui.Text(row.transform, e.Count + "×", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            count.raycastTarget = false;
            Ui.Size(count, 30);
            var cardName = Ui.Text(row.transform, e.Name, 16, Theme.Text, TextAlignmentOptions.MidlineLeft);
            cardName.textWrappingMode = TextWrappingModes.NoWrap;
            cardName.overflowMode = TextOverflowModes.Ellipsis;
            cardName.raycastTarget = false;
            Ui.Size(cardName, -1, -1, 1);
            var cost = Ui.Text(row.transform, Icons.ManaCost(info?.mana_cost), 15, Theme.Text, TextAlignmentOptions.MidlineRight);
            cost.raycastTarget = false;
            Ui.Size(cost, 100);
            var view = new RowView { bg = row, count = count, group = group, owner = owner };
            rows[e] = view;
            Hover.Attach(row.gameObject, () =>
            {
                row.color = RowHover;
                ShowToolbar(e, view);
                CardImages.Instance.Get(e.Name, e.Printing, tex => { preview.texture = tex; preview.enabled = true; });
            }, () =>
            {
                row.color = Row;
                preview.enabled = false;
            });
            return view;
        }

        void BuildToolbar()
        {
            toolbar = Ui.Rect(root, "Row Tools");
            toolbar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.HRow(toolbar, 4, 0, TextAnchor.MiddleRight).childForceExpandHeight = false;
            artButton = Tool(Icons.Game(Icons.Book), "<b>Change art</b>\nPick any printing of this card.");
            crownButton = Tool(Icons.Game(Icons.Crown, "#E2C275"), "<b>Make commander</b>");
            minusButton = Tool("−", "<b>One fewer</b>");
            plusButton = Tool("+", "<b>One more</b>");
            toolbar.gameObject.SetActive(false);
        }

        Button Tool(string label, string tip)
        {
            var b = Ui.Button(toolbar, label, null, 18);
            Theme.Ghost(b);
            Ui.Size(b, 32, 30);
            Tooltip.Attach(b.GetComponent<Image>(), tip);
            return b;
        }

        /// <summary>Moves the shared toolbar onto a row and points its buttons at that entry.</summary>
        void ShowToolbar(DeckModel.Entry e, RowView view)
        {
            toolbar.SetParent(view.bg.transform, false);
            toolbar.anchorMin = new Vector2(1, 0);
            toolbar.anchorMax = new Vector2(1, 1);
            toolbar.pivot = new Vector2(1, 0.5f);
            toolbar.sizeDelta = new Vector2(150, -4);
            toolbar.anchoredPosition = new Vector2(-6, 0);
            toolbar.gameObject.SetActive(true);
            var info = CardData.Instance.Cached(e.Name);
            bool main = view.owner == deck.Main;
            crownButton.gameObject.SetActive(main && (info == null || (info.type_line ?? "").Contains("Legendary")));
            plusButton.gameObject.SetActive(main);
            Bind(artButton, () => PickArt(e));
            Bind(crownButton, () => { deck.MakeCommander(e); Redraw(); });
            Bind(minusButton, () => Minus(e, view));
            Bind(plusButton, () => Plus(e, view));
        }

        static void Bind(Button b, Action action)
        {
            b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() => action());
        }

        /// <summary>Takes the toolbar off its row before rows are destroyed.</summary>
        void ParkToolbar()
        {
            if (toolbar == null) return;
            toolbar.SetParent(root, false);
            toolbar.gameObject.SetActive(false);
        }

        void Plus(DeckModel.Entry e, RowView view)
        {
            e.Count++;
            view.count.text = e.Count + "×";
            Juice.Punch(view.count.transform);
            UpdateTotals();
        }

        void Minus(DeckModel.Entry e, RowView view)
        {
            deck.Remove(e, view.owner);
            if (view.owner.Contains(e))
            {
                view.count.text = e.Count + "×";
                Juice.Punch(view.count.transform);
            }
            else
            {
                ParkToolbar();
                rows.Remove(e);
                UnityEngine.Object.Destroy(view.bg.gameObject);
                if (rows.Values.All(r => r.group != view.group) && headers.TryGetValue(view.group, out var h))
                {
                    UnityEngine.Object.Destroy(h.gameObject);
                    headers.Remove(view.group);
                }
            }
            UpdateTotals();
        }

        /// <summary>A card from the search: one more copy, or a new row in its place in its section.</summary>
        void AddCard(CardInfo c)
        {
            var existing = deck.Main.FirstOrDefault(x => x.Name.Equals(c.name, StringComparison.OrdinalIgnoreCase));
            deck.Add(c.name, existing == null ? c.set?.ToUpperInvariant() : null, existing == null ? c.collector_number : null);
            var e = existing ?? deck.Main.Last();
            Status("Added " + c.name);
            if (existing != null && rows.TryGetValue(existing, out var known))
            {
                known.count.text = e.Count + "×";
                Juice.Punch(known.count.transform);
                Juice.Flash(known.bg);
                UpdateTotals();
                return;
            }
            string group = GroupOf(e, deck.Main);
            if (!headers.TryGetValue(group, out var header)) { Redraw(); return; } // a new section: rare, rebuild
            var view = MakeRow(e, deck.Main, group);
            // Its sorted place: before the first row of its section that sorts after it.
            var after = Sorted(rows.Where(kv => kv.Value.group == group && kv.Key != e).Select(kv => kv.Key).Append(e))
                .SkipWhile(x => x != e).Skip(1).FirstOrDefault();
            int index = after != null ? rows[after].bg.transform.GetSiblingIndex()
                : rows.Where(kv => kv.Value.group == group && kv.Key != e).Select(kv => kv.Value.bg.transform.GetSiblingIndex())
                    .DefaultIfEmpty(header.transform.GetSiblingIndex()).Max() + 1;
            view.bg.transform.SetSiblingIndex(index);
            Juice.Flash(view.bg);
            UpdateTotals();
        }

        void UpdateTotals()
        {
            countText.text = $"{Icons.Game(Icons.Cards)} {deck.Total} / 100" + (deck.Commanders.Count == 0 ? "  <color=#F87171>no commander</color>" : "");
            foreach (var kv in headers)
            {
                int n = rows.Where(r => r.Value.group == kv.Key).Sum(r => r.Key.Count);
                kv.Value.text = (kv.Key == "Commander" ? "COMMANDER" : kv.Key.ToUpperInvariant() + "  " + n);
            }
            UpdateValidate();
        }

        // ------------------------------------------------------------------
        //  Art: every printing of a card, pick one (saved as "(SET) number" in the deck, used in games too)
        // ------------------------------------------------------------------

        RectTransform artPopup;

        void PickArt(DeckModel.Entry e)
        {
            if (artPopup != null) UnityEngine.Object.Destroy(artPopup.gameObject);
            var dim = Ui.Panel(root, "Art Picker", new Color(0.01f, 0.015f, 0.02f, 0.92f));
            artPopup = Ui.Stretch(dim.rectTransform);
            Juice.Appear(artPopup.gameObject);
            Ui.Clickable(dim.gameObject, () => UnityEngine.Object.Destroy(artPopup.gameObject));
            var title = Ui.Text(artPopup, "CHOOSE ART  ·  " + e.Name.ToUpperInvariant(), 28, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 4;
            Ui.Anchor(title.rectTransform, 0.05f, 0.9f, 0.95f, 0.97f);
            var gridHolder = Ui.ScrollList(artPopup, "Printings", out var scroll);
            scroll.scrollSensitivity = 30;
            Ui.Anchor((RectTransform)gridHolder.parent, 0.04f, 0.04f, 0.96f, 0.88f);
            gridHolder.parent.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(gridHolder.GetComponent<VerticalLayoutGroup>());
            var grid = gridHolder.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(CardWidget.BaseWidth * 2f, CardWidget.BaseHeight * 2f + 26);
            grid.spacing = new Vector2(14, 14);
            grid.childAlignment = TextAnchor.UpperCenter;
            var spinner = Ui.Spinner(artPopup, 56);
            spinner.anchorMin = spinner.anchorMax = new Vector2(0.5f, 0.5f);
            CardData.Instance.Printings(e.Name, prints =>
            {
                if (artPopup == null) return;
                spinner.gameObject.SetActive(false);
                foreach (var p in prints)
                {
                    var print = p;
                    bool current = string.Equals(e.Set, p.set, StringComparison.OrdinalIgnoreCase)
                                   && (e.Number == null || e.Number == p.collector_number);
                    var cell = Ui.Rect(gridHolder, p.set + " " + p.collector_number);
                    var frame = Ui.Round(Ui.Panel(cell, "Frame", new Color(0.05f, 0.06f, 0.08f, 1)));
                    frame.rectTransform.anchorMin = new Vector2(0, 0);
                    frame.rectTransform.anchorMax = new Vector2(1, 1);
                    frame.rectTransform.offsetMin = new Vector2(0, 26);
                    frame.rectTransform.offsetMax = Vector2.zero;
                    frame.gameObject.AddComponent<Mask>();
                    var img = Ui.Rect(frame.transform, "Image").gameObject.AddComponent<RawImage>();
                    Ui.Stretch(img.rectTransform);
                    img.raycastTarget = false;
                    img.enabled = false;
                    var loading = Ui.Spinner(frame.transform, 30); // until Scryfall sends this printing's image
                    loading.anchorMin = loading.anchorMax = new Vector2(0.5f, 0.5f);
                    CardImages.Instance.Get(p.name, CardImages.Printing(p.set, p.collector_number), tex =>
                    {
                        if (loading != null) UnityEngine.Object.Destroy(loading.gameObject);
                        if (img != null) { img.texture = tex; img.enabled = true; }
                    }, exact: true);
                    if (current) Ui.Glow(frame.rectTransform, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.9f), 10).sprite = Theme.Soft;
                    var label = Ui.Text(cell, p.set.ToUpperInvariant() + " · " + p.collector_number, 13, current ? Theme.Gold : Theme.TextDim, TextAlignmentOptions.Center);
                    label.rectTransform.anchorMin = new Vector2(0, 0);
                    label.rectTransform.anchorMax = new Vector2(1, 0);
                    label.rectTransform.pivot = new Vector2(0.5f, 0);
                    label.rectTransform.sizeDelta = new Vector2(0, 24);
                    Juice.HoverGrow(cell.gameObject, 1.05f);
                    Ui.Clickable(frame.gameObject, () =>
                    {
                        e.Set = print.set.ToUpperInvariant();
                        e.Number = print.collector_number;
                        UnityEngine.Object.Destroy(artPopup.gameObject);
                        CardImages.Instance.Get(e.Name, e.Printing, tex => { preview.texture = tex; preview.enabled = true; });
                        Status("Art: " + e.Name + " (" + e.Set + ")");
                        UpdateValidate();
                    });
                }
            });
        }

        /// <summary>The big preview in the middle while the pointer is on a search result.</summary>
        void ShowOnHover(GameObject go, string cardName, string set)
        {
            Hover.Attach(go, () => CardImages.Instance.Get(cardName, set, tex => { preview.texture = tex; preview.enabled = true; }),
                () => preview.enabled = false);
        }

        /// <summary>Searches Scryfall; without text, suggests popular cards in the commander's colours.</summary>
        void Search()
        {
            string text = searchInput.text.Trim();
            var known = deck.Commanders.Select(c => CardData.Instance.Cached(c.Name)).ToList();
            // Filter by colour identity only when every commander's colours are known (unknown is not colourless).
            bool filter = deck.Commanders.Count > 0 && known.All(k => k != null);
            var identity = known.Where(k => k != null).SelectMany(k => k.color_identity).Distinct().ToList();
            string unfiltered = (text.Length == 0 ? "" : text + " ") + "legal:commander";
            string colours = (identity.Count == 0 ? "c" : string.Concat(identity)).ToLowerInvariant();
            string q = unfiltered + (filter ? " id<=" + colours : "");
            if (q == shownQuery) return; // these results are already on screen
            shownQuery = q;
            CardData.Instance.Search(q, found =>
            {
                if (q != shownQuery) return; // a newer search replaced this one
                if (found.Count > 0 || text.Length == 0 || !filter)
                {
                    ShowResults(found, true);
                    if (text.Length > 0) Status(found.Count == 0 ? "No cards found for \"" + text + "\"." : ""); // clear an old "outside your colours" note
                    return;
                }
                // Nothing in the commander's colours: say why, and show what exists outside them (dimmed, not addable).
                CardData.Instance.Search(unfiltered, outside =>
                {
                    if (q != shownQuery) return;
                    ShowResults(outside, false);
                    Status(outside.Count == 0
                        ? "No cards found for \"" + text + "\"."
                        : "<color=#E2C275>Outside your commander's colours</color> (" + colours.ToUpperInvariant() +
                          "): these can't go in this deck. Commander decks may only use cards within the commander's colour identity.");
                });
            });
        }

        /// <summary>Fills the results grid; cards outside the commander's colours are dimmed and can't be added.</summary>
        void ShowResults(List<CardInfo> found, bool addable)
        {
            Ui.Clear(results);
            foreach (var info in found.Take(60))
            {
                var card = new CardState { id = -1, name = info.name, setCode = info.set, number = info.collector_number, typeLine = info.type_line, manaCost = info.mana_cost };
                var c = info;
                var w = CardWidget.Create(results, card, CardHighlight.None, 1.25f, _ => { },
                    _ => { if (addable) AddCard(c); else Status("<color=#E2C275>" + c.name + "</color> is outside your commander's colours."); });
                w.gameObject.AddComponent<HoverLift>();
                if (!addable) Ui.GetOrAdd<CanvasGroup>(w.gameObject).alpha = 0.45f;
                ShowOnHover(w.gameObject, info.name, CardImages.Printing(info.set, info.collector_number));
            }
        }

        /// <summary>Saves to your decks folder (a repo test deck is saved as your own copy).</summary>
        string Save()
        {
            deck.Name = nameInput.text.Trim().Length > 0 ? nameInput.text.Trim() : "New deck";
            string text = deck.ToText();
            string target = DeckLibrary.Save(deck.Name, text, out string error);
            if (target == null) { Status("<color=#F87171>" + error + "</color>"); return null; }
            if (path != null && path != target && Path.GetDirectoryName(path) == Path.GetDirectoryName(target) && File.Exists(path))
                File.Delete(path); // renamed: the old file of this same deck goes
            path = target;
            savedText = Normalize(File.ReadAllText(target));
            baseline = deck.ToText();
            Status("Saved.");
            UpdateValidate();
            return target;
        }

        /// <summary>Cards or name changed since the deck was opened or last saved.</summary>
        bool Unsaved => deck != null && (deck.ToText() != baseline || nameInput.text.Trim() != (deck.Name ?? "").Trim());

        RectTransform leavePopup;

        /// <summary>Back: leave straight away, or first ask "Save changes?" when there are unsaved edits.</summary>
        void TryClose()
        {
            if (!Unsaved) { Close(); return; }
            if (leavePopup != null) UnityEngine.Object.Destroy(leavePopup.gameObject);
            leavePopup = Ui.Stretch(Ui.Panel(root, "Save Changes Popup", new Color(0, 0, 0, 0.7f)).rectTransform);
            Juice.Appear(leavePopup.gameObject);
            var box = Ui.Round(Ui.Panel(leavePopup, "Box", new Color(0.05f, 0.07f, 0.1f, 0.97f))).rectTransform;
            Ui.Anchor(box, 0.5f, 0.5f, 0.5f, 0.5f);
            box.sizeDelta = new Vector2(520, 210);
            var hairline = box.gameObject.AddComponent<Outline>();
            hairline.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f);
            hairline.effectDistance = new Vector2(1, -1);
            var title = Ui.Text(box, "SAVE CHANGES?", 26, Theme.Gold, TextAlignmentOptions.TopLeft, "Title");
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 8;
            Ui.Anchor(title.rectTransform, 0, 1, 1, 1);
            title.rectTransform.offsetMin = new Vector2(26, -64);
            title.rectTransform.offsetMax = new Vector2(-26, -22);
            string name = nameInput.text.Trim().Length > 0 ? nameInput.text.Trim() : "this deck";
            var msg = Ui.Text(box, "You changed <b>" + name + "</b> since it was last saved.", 16, Theme.TextDim, TextAlignmentOptions.TopLeft, "Message");
            Ui.Anchor(msg.rectTransform, 0, 1, 1, 1);
            msg.rectTransform.offsetMin = new Vector2(26, -110);
            msg.rectTransform.offsetMax = new Vector2(-26, -70);
            var row = Ui.Rect(box, "Buttons");
            Ui.Anchor(row, 0, 0, 1, 0);
            row.offsetMin = new Vector2(26, 22);
            row.offsetMax = new Vector2(-26, 70);
            Ui.HRow(row, 10, 0, TextAnchor.MiddleRight);
            void Dismiss() { if (leavePopup != null) UnityEngine.Object.Destroy(leavePopup.gameObject); leavePopup = null; }
            var discard = Ui.Button(row, "Don't save", () => { Dismiss(); Close(); }, 17);
            Theme.Ghost(discard);
            Ui.Size(discard, 140, 46);
            var cancel = Ui.Button(row, "Cancel", Dismiss, 17);
            Theme.Ghost(cancel);
            Ui.Size(cancel, 120, 46);
            var save = Ui.Primary(Ui.Button(row, "Save", () =>
            {
                Dismiss();
                if (Save() != null) Close(); // a failed save stays in the editor (the status line says why)
            }, 18));
            Ui.Size(save, 130, 46);
        }

        void Close()
        {
            root.gameObject.SetActive(false);
            onClose();
        }

        /// <summary>Unsaved edits, or a saved deck Forge hasn't judged in this exact form.</summary>
        bool Changed => deck == null || path == null || deck.ToText() != baseline || nameInput.text.Trim() != deck.Name;

        void UpdateValidate()
        {
            if (validate == null || deck == null) return;
            bool? legal = Changed ? null : DeckLegality.IsLegal(path);
            var img = validate.GetComponent<Image>();
            img.color = checking ? Theme.Steel : legal == true ? Green : legal == false ? Red : Yellow;
            Ui.SetLabel(validate, checking ? "Validating…" : legal == true ? "Valid" : legal == false ? "Not legal" : "Validate");
            validate.interactable = !checking;
        }

        void Validate()
        {
            string file = Save();
            if (file == null) return;
            Status("Forge is validating the deck…");
            checking = true;
            UpdateValidate();
            checkSpinner.gameObject.SetActive(true);
            var s = settings();
            ForgeTool.Run(s, "mtgbridge.DeckCheck", new[] { s.ForgeGuiDirectory + Path.DirectorySeparatorChar + "res", file }, line => MainThread.Post(() =>
            {
                checking = false;
                checkSpinner.gameObject.SetActive(false);
                try
                {
                    var r = JObject.Parse(line ?? "{}");
                    DeckLegality.Record(r); // the play menu offers only decks Forge accepted
                    var problems = r["problems"]?.Select(p => (string)p).ToList() ?? new List<string>();
                    Status((bool?)r["ok"] == true
                        ? "<color=#5CC27A>Forge: legal Commander deck</color>"
                        : "<color=#F87171>" + string.Join(" · ", problems) + "</color>");
                }
                catch (Newtonsoft.Json.JsonException)
                {
                    Status("<color=#F87171>Forge check failed: " + line + "</color>");
                }
                UpdateValidate();
            }));
        }
    }
}
