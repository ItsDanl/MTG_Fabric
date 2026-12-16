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
using UnityEngine.EventSystems;
using UnityEngine.UI;
using DeckMat = MTGFabric.Game.CommanderDeckBackdrop.Mat;

namespace MTGFabric.UI
{
    /// <summary>
    /// Deck editor: the deck grouped by type (with counts, +/−, make commander), a large preview of the hovered
    /// card, and a Scryfall search to add cards (limited to the commander's colours). While you edit, a quick check
    /// (<see cref="DeckRules"/>, over Forge's card index) marks problem cards in red and counts the problems in the top
    /// bar. "Validate" runs Forge's own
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
        string path, baseline, shownQuery; // baseline: parsed deck as loaded or saved
        CommanderDeckBackdrop.FileRevision savedDeck;
        readonly CommanderDeckBackdrop.Retirements retiredPlaymats = new CommanderDeckBackdrop.Retirements();
        bool checking;
        RectTransform list, results;
        TMP_InputField nameInput, searchInput;
        TextMeshProUGUI countText, statusText, busyText;
        RectTransform busy, checkSpinner;
        Button validate;
        readonly CommanderDeckBackdrop.EditChoice playmatEdit = new CommanderDeckBackdrop.EditChoice();
        readonly Button[] playmatButtons = new Button[3];
        TextMeshProUGUI playmatHint;
        RawImage preview;
        string note; // kept in front of the status (e.g. which card became the commander)
        Image problemChip;
        TextMeshProUGUI problemText;
        List<DeckRules.Problem> problems = new List<DeckRules.Problem>();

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
            // Art picked anywhere (P, the art button): the deck's cards show it at once.
            PreferredPrintings.Changed += _ => { if (root != null && root.gameObject.activeSelf && deck != null) { Redraw(); RedrawBoard(); } };
        }

        // What the pointer is on, for P (change art): a card of the deck, or a search result.
        DeckModel.Entry hoveredEntry;
        string hoveredName;

        /// <summary>Each frame while the editor is open: P over a card opens its art (as in games).</summary>
        public void Tick()
        {
            if (root == null || !root.gameObject.activeInHierarchy) return;
            TickDeckPlaymat();
            if (!Input.GetKeyDown(KeyCode.P)) return;
            if (artPopup != null || PrintingPicker.IsOpen) return;
            // Only while actually typing in a box: after a search the box stays "selected" (clicking a card doesn't
            // take that away), which used to turn P off for good.
            if (Ui.Typing()) return;
            if (hoveredEntry != null) PickArt(hoveredEntry);
            else if (hoveredName != null) PrintingPicker.Show(root.parent, hoveredName);
        }

        /// <summary>Closes the editor without saving (the menu is being reset).</summary>
        public void Hide()
        {
            ParkToolbar(); // Unity rejects reparenting inside the hovered row's OnDisable.
            root.gameObject.SetActive(false);
        }

        /// <summary>Shows a deck. <paramref name="check"/>: also run Forge's check once the cards are looked up.</summary>
        public void Open(string file, bool check = false, string note = null)
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            this.note = note;
            var snapshot = file != null && File.Exists(file) ? CommanderDeckBackdrop.FileRevision.Read(file) : null;
            retiredPlaymats.Clear(); // opening a deck discards the old editor draft, including any failed migration
            if (deck != null && savedDeck != null &&
                savedDeck.ReuseEditor(snapshot, path, file, baseline, deck.ToText(), out string restoredName))
            {
                deck.Name = restoredName;
                nameInput.text = restoredName;
                LoadDeckPlaymat(file, true);
                Status("");
                UpdateValidate();
                if (check) Validate();
                return;
            }
            path = file;
            savedDeck = snapshot;
            deck = snapshot != null ? DeckModel.Parse(snapshot.Name, snapshot.Text) : new DeckModel { Name = "New deck" };
            baseline = deck.ToText();
            nameInput.text = deck.Name;
            LoadDeckPlaymat(file, snapshot != null);
            Status("");
            ParkToolbar();
            Ui.Clear(list);
            rows.Clear();
            headers.Clear();
            ShowPreview(false);
            filter = null; // a filter from the last deck's stats doesn't carry over
            filterLabel = null;
            PaintFilter();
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
            // Live check result: red "3 problems" (hover = the list), green when the quick check finds nothing.
            problemChip = Ui.Round(Ui.Panel(top, "Problems", Red));
            Ui.Size(problemChip, 130);
            problemText = Ui.Text(problemChip.transform, "", 16, Color.white, TextAlignmentOptions.Center);
            Ui.Stretch(problemText.rectTransform);
            problemChip.gameObject.SetActive(false);
            checkSpinner = Ui.Spinner(top, 26);
            checkSpinner.gameObject.SetActive(false);
            statusText = Ui.Text(top, "", 15, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Size(statusText, -1, -1, 1);
            var import = Ui.Button(top, "Import", OpenImport, 16, "Import into deck");
            Theme.Ghost(import);
            Ui.Size(import, 110);
            var export = Ui.Button(top, "Export", OpenExport, 16, "Export deck");
            Theme.Ghost(export);
            Ui.Size(export, 110);
            validate = Ui.Button(top, "Validate", Validate, 18, "Validate");
            Ui.Size(validate, 150);
            var save = Ui.Primary(Ui.Button(top, "Save", () => Save(), 18));
            Ui.Size(save, 120);

            var left = Glass(root, "Deck", 0, 0.36f);
            list = Ui.ScrollList(left, "Cards", out var scroll);
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            Ui.Stretch((RectTransform)list.parent, 6, 6, 6, 42);
            BuildViews(left);
            list.parent.GetComponent<Image>().color = Color.clear;
            list.GetComponent<VerticalLayoutGroup>().spacing = 3;

            var mid = Ui.Rect(root, "Preview");
            Ui.Anchor(mid, 0.36f, 0, 0.56f, 1, 10);
            mid.offsetMax = new Vector2(-10, -78);
            // The middle shows the deck's stats; pointing at a card shows that card here instead.
            stats = Ui.Stretch(Ui.Rect(mid, "Stats and personal playmat"));
            BuildDeckPlaymat(stats);
            statsContent = Ui.ScrollList(stats, "Stats", out var statsScroll);
            statsScroll.scrollSensitivity = Ui.ScrollSpeed;
            var statsViewport = (RectTransform)statsContent.parent;
            Ui.Stretch(statsViewport, 0, 0, 0, 132);
            statsViewport.GetComponent<Image>().color = Color.clear;
            statsContent.GetComponent<VerticalLayoutGroup>().spacing = 4;
            statsContent.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(8, 8, 4, 12);
            // The big preview: card-shaped, with a printed card's rounded corners (a mask around the picture).
            var previewFrame = Ui.Panel(mid, "Preview", Color.white, false);
            var fit = previewFrame.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = CardWidget.BaseWidth / CardWidget.BaseHeight;
            Ui.RoundCorners(previewFrame, 420);
            previewFrame.GetComponent<Mask>().showMaskGraphic = false;
            preview = Ui.Rect(previewFrame.transform, "Image").gameObject.AddComponent<RawImage>();
            Ui.Stretch(preview.rectTransform);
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
            searchInput.onValueChanged.AddListener(_ => SearchSoon());
            var go = Ui.Button(bar, Icons.Game(Icons.Target) + " Search", Search, 16);
            Theme.Ghost(go);
            Ui.Size(go, 130);
            BuildChips(right);
            results = Ui.ScrollList(right, "Results", out var rscroll);
            rscroll.scrollSensitivity = Ui.ScrollSpeed;
            Ui.Stretch((RectTransform)results.parent, 10, 10, 10, 136);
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

        void BuildDeckPlaymat(RectTransform parent)
        {
            var card = Ui.Round(Ui.Panel(parent, "Local Commander playmat", Theme.Panel, false)).rectTransform;
            Ui.Anchor(card, 0, 1, 1, 1);
            card.offsetMin = new Vector2(0, -125);
            card.offsetMax = Vector2.zero;
            var body = Ui.Stretch(Ui.Rect(card, "Playmat choices"));
            Ui.VCol(body, 2, 7);
            var title = Ui.Text(body, "LOCAL PLAYMAT", 18, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            title.characterSpacing = 2;
            Ui.Size(title, -1, 23);
            playmatHint = Ui.Text(body, "", 17, Theme.Text, TextAlignmentOptions.MidlineLeft, "Playmat status");
            Ui.Size(playmatHint, -1, 43);
            var choices = Ui.Rect(body, "Equip playmat");
            Ui.Size(choices, -1, 39);
            Ui.HRow(choices, 6, 0, expandWidth: true);
            for (int i = 0; i < playmatButtons.Length; i++)
            {
                int option = i;
                var button = Ui.Button(choices, "", () => ChooseDeckPlaymat(option), 18,
                    "Playmat " + MatName(MatFor(option)));
                Ui.Size(button, 0, 39, 1);
                playmatButtons[i] = button;
            }
        }

        void LoadDeckPlaymat(string file, bool saved)
        {
            var slots = CommanderDeckBackdrop.Local;
            bool local = saved && slots.IsLocalSlot(file);
            playmatEdit.Open(local, local ? slots.Read(file) : null);
            RefreshDeckPlaymat();
        }

        static DeckMat? MatFor(int option) => option == 0 ? null : option == 1 ? DeckMat.Stone : DeckMat.Astral;
        static string MatName(DeckMat? mat) => mat == DeckMat.Astral ? "Astral" : mat == DeckMat.Stone ? "Stone" : "Inherit";

        void RefreshDeckPlaymat()
        {
            if (playmatHint == null) return;
            bool stone = CommanderTableSurface.Stone != null;
            bool astral = stone && CommanderTableSurface.Astral != null;
            DeckMat? profile = CommanderDeckBackdrop.Parse(Preferences.CommanderBackdrop);
            var picked = playmatEdit.Selected;
            string selected = picked.HasValue ? MatName(picked) : "Inherit (" + MatName(profile) + ")";
            string detail = !stone ? "Built-in playmats unavailable."
                : !astral && (picked ?? profile) == DeckMat.Astral ? "Astral unavailable; using Stone."
                : "Local only · Commander Focus (3+).";
            string status = playmatEdit.Failed ? "Not saved. Press Save to retry."
                : playmatEdit.Dirty ? selected + " · Save to equip."
                : picked.HasValue ? selected + " equipped." : "Profile default: " + MatName(profile) + ".";
            playmatHint.text = !playmatEdit.Editable ? "Save locally to choose a playmat.\nUsing your profile default."
                : status + "\n" + detail;
            for (int i = 0; i < playmatButtons.Length; i++)
            {
                var button = playmatButtons[i];
                var label = button.GetComponentInChildren<TextMeshProUGUI>();
                DeckMat? mat = MatFor(i);
                bool active = playmatEdit.Editable && picked == mat;
                button.interactable = playmatEdit.Editable && (i == 0 || (i == 1 ? stone : astral));
                label.text = (i + 1) + "  " + MatName(mat);
                label.color = active ? Theme.Gold : Theme.Text;
                label.fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
                button.GetComponent<Image>().color = active ? Theme.PanelActive : Theme.Background;
            }
        }

        void ChooseDeckPlaymat(int option)
        {
            if (!root.gameObject.activeInHierarchy || !playmatButtons[option].IsInteractable()) return;
            if (!File.Exists(path)) { LoadDeckPlaymat(path, false); return; }
            if (playmatEdit.Select(MatFor(option))) RefreshDeckPlaymat();
        }

        void TickDeckPlaymat()
        {
            bool Number(KeyCode top, KeyCode keypad) => Input.GetKeyDown(top) || Input.GetKeyDown(keypad);
            bool one = Number(KeyCode.Alpha1, KeyCode.Keypad1);
            bool two = Number(KeyCode.Alpha2, KeyCode.Keypad2);
            bool three = Number(KeyCode.Alpha3, KeyCode.Keypad3);
            if ((one ? 1 : 0) + (two ? 1 : 0) + (three ? 1 : 0) != 1) return;
            if (leavePopup != null || transferPopup != null || artPopup != null || EscapeMenu.HasKeyboard ||
                CardDetails.IsOpen || PrintingPicker.IsOpen || Ui.Typing() || Input.GetKeyDown(KeyCode.Escape) ||
                Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ||
                Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) return;
            var events = EventSystem.current;
            int option = one ? 0 : two ? 1 : 2;
            var button = playmatButtons[option];
            if (events == null || !button.isActiveAndEnabled || !button.IsInteractable()) return;
            var focus = events.currentSelectedGameObject;
            if (focus != null && focus.GetComponentInParent<TMP_InputField>() != null) return;
            // Global EventSystem keyboard navigation is disabled. Only use numbered shortcuts when
            // the corresponding tile is actually visible and not behind another window.
            var rect = (RectTransform)button.transform;
            var point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            var hits = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = point }, hits);
            if (hits.Count > 0 && hits[0].gameObject == button.gameObject) ChooseDeckPlaymat(option);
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
            public GameObject warn; // the red "!" shown when this card has a problem
            public Image warnIcon;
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
            Section("Commander", Shown(deck.Commanders).ToList(), deck.Commanders);
            foreach (var group in Shown(deck.Main).GroupBy(e => GroupOf(e, deck.Main)).OrderBy(g => TypeOrder(g.Key)))
                Section(group.Key, Sorted(group).ToList(), deck.Main);
            if (filter != null && rows.Count == 0)
            {
                var none = Ui.Text(list, "No cards in this deck match <b>" + filterLabel + "</b>.", 17, Theme.TextDim, TextAlignmentOptions.TopLeft);
                Ui.Size(none, -1, 40);
            }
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
            // A holder keeps the badge round (the row's layout stretches its children to the row's height).
            var warn = Ui.Rect(row.transform, "Problem");
            Ui.Size(warn, 20);
            var warnIcon = ProblemBadge(warn, 20);
            warnIcon.rectTransform.anchorMin = warnIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            warnIcon.rectTransform.sizeDelta = new Vector2(20, 20);
            warn.gameObject.SetActive(ProblemsOf(e.Name).Any());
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
            var view = new RowView { bg = row, count = count, warn = warn.gameObject, warnIcon = warnIcon, group = group, owner = owner };
            rows[e] = view;
            Hover.Attach(row.gameObject, () =>
            {
                row.color = RowHover;
                hoveredEntry = e;
                ShowToolbar(e, view);
                ShowProblems(e.Name);
                CardImages.Instance.Get(e.Name, e.Printing, tex => { preview.texture = tex; ShowPreview(true); });
            }, () =>
            {
                row.color = Row;
                if (hoveredEntry == e) hoveredEntry = null;
                ShowPreview(false);
                if (toolbar.parent == row.transform) ParkToolbar();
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
            // Icons are wider than "−" and "+": on a narrow button they must spill over, not be cut away.
            var text = b.GetComponentInChildren<TextMeshProUGUI>();
            text.overflowMode = TextOverflowModes.Overflow;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.margin = Vector4.zero;
            text.enableAutoSizing = false;
            Ui.Size(b, 32, 30);
            Tooltip.Attach(b.GetComponent<Image>(), tip);
            return b;
        }

        /// <summary>Moves the shared toolbar onto a row and points its buttons at that entry.</summary>
        void ShowToolbar(DeckModel.Entry e, RowView view)
        {
            toolbar.SetParent(view.bg.transform, false);
            toolbar.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;
            toolbar.GetComponent<HorizontalLayoutGroup>().spacing = 4;
            foreach (var b in new[] { artButton, crownButton, minusButton, plusButton }) Ui.Size(b, 32, 30);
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
            if (filter != null) { Redraw(); return; } // the new card may not match the filter: redraw what matches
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
            CheckDeck();
            // Without the card index there is no live check, so the count says what's missing itself.
            bool noCheck = CardIndexFile.Current == null;
            countText.text = $"{Icons.Game(Icons.Cards)} {deck.Total} / 100" + (noCheck && deck.Commanders.Count == 0 ? "  <color=#F87171>no commander</color>" : "");
            foreach (var kv in headers)
            {
                int n = rows.Where(r => r.Value.group == kv.Key).Sum(r => r.Key.Count);
                kv.Value.text = (kv.Key == "Commander" ? "COMMANDER" : kv.Key.ToUpperInvariant() + "  " + n);
            }
            UpdateValidate();
            if (deckView != DeckView.List) RedrawBoard();
            RefreshStats();
        }

        // ------------------------------------------------------------------
        //  Live check: DeckRules runs after every change (it is pure C# over the card index and takes well under a
        //  millisecond, so it doesn't need to wait for typing to pause). Forge's own check stays on "Validate".
        // ------------------------------------------------------------------

        void CheckDeck()
        {
            var index = CardIndexFile.Current;
            if (index == null)
            {
                problems = new List<DeckRules.Problem>();
                problemChip.gameObject.SetActive(false);
                return;
            }
            problems = DeckRules.Check(deck, index.Find, c => index.IsLegal(c, "Commander"));
            problemChip.gameObject.SetActive(true);
            problemChip.color = problems.Count == 0 ? Green : Red;
            problemText.text = problems.Count == 0 ? "No problems" : problems.Count + (problems.Count == 1 ? " problem" : " problems");
            const int shown = 12;
            Tooltip.Attach(problemChip, problems.Count == 0
                ? "<b>Looks legal</b>\nThe quick check found nothing. <b>Validate</b> asks Forge for the final word."
                : "<b>Commander rules</b>\n" + string.Join("\n", problems.Take(shown).Select(p => "• " + p))
                  + (problems.Count > shown ? "\n…and " + (problems.Count - shown) + " more" : ""));
            foreach (var kv in rows)
            {
                var reasons = ProblemsOf(kv.Key.Name).ToList();
                kv.Value.warn.SetActive(reasons.Count > 0);
                if (reasons.Count > 0) Tooltip.Attach(kv.Value.warnIcon, ProblemTip(kv.Key.Name, reasons));
            }
        }

        /// <summary>What the live check says about one card (empty = nothing wrong).</summary>
        IEnumerable<string> ProblemsOf(string cardName) =>
            problems.Where(p => p.Card != null && string.Equals(p.Card, cardName, StringComparison.OrdinalIgnoreCase)).Select(p => p.Reason);

        static string ProblemTip(string cardName, List<string> reasons) => "<b>" + cardName + "</b>\n" + string.Join("\n", reasons);

        /// <summary>Pointing at a problem card also puts the reason in the status line (the tools can cover the badge).</summary>
        void ShowProblems(string cardName)
        {
            var reasons = ProblemsOf(cardName).ToList();
            if (reasons.Count > 0) Status("<color=#F87171>" + cardName + ": " + string.Join(" ", reasons) + "</color>");
        }

        /// <summary>A red circle with a white "!".</summary>
        static Image ProblemBadge(Transform parent, float size)
        {
            var badge = Ui.Panel(parent, "Problem Badge", Red);
            badge.sprite = Theme.Circle;
            var mark = Ui.Text(badge.transform, "!", size * 0.75f, Color.white, TextAlignmentOptions.Center);
            mark.fontStyle = FontStyles.Bold;
            Ui.Stretch(mark.rectTransform);
            return badge;
        }

        // ------------------------------------------------------------------
        //  Stats (middle column): curve, average MV, lands / spells, colour symbols vs lands that make each colour,
        //  functions and card types. Clicking a curve bar, a function or a type shows only those cards in the deck
        //  pane (click it again, or the gold chip above the deck, to show everything).
        // ------------------------------------------------------------------

        static readonly Color BarColour = Theme.Hex("#2E8CA0"), SourceColour = Theme.Hex("#C9A227");
        RectTransform stats, statsContent;
        Button filterChip;
        Func<DeckModel.Entry, bool> filter;
        string filterLabel;
        int previewVersion;

        IEnumerable<DeckModel.Entry> Shown(IEnumerable<DeckModel.Entry> entries) => filter == null ? entries : entries.Where(filter);

        /// <summary>The big card (true) or, a moment after the pointer leaves a card, the stats again (false).</summary>
        void ShowPreview(bool on)
        {
            preview.enabled = on;
            int version = ++previewVersion;
            if (stats == null) return;
            if (on) { stats.gameObject.SetActive(false); return; }
            // A short pause, so moving from one card to the next doesn't flash the stats in between.
            MainThread.After(0.15f, () => { if (version == previewVersion && stats != null) stats.gameObject.SetActive(true); });
        }

        /// <summary>Filters the deck pane to one stats bar; the same label again (or a null test) clears it.</summary>
        void SetFilter(string label, Func<DeckModel.Entry, bool> test)
        {
            bool clear = test == null || label == filterLabel;
            filter = clear ? null : test;
            filterLabel = clear ? null : label;
            PaintFilter();
            Redraw();
        }

        void PaintFilter()
        {
            if (filterChip == null) return;
            filterChip.gameObject.SetActive(filter != null);
            if (filter != null) Ui.SetLabel(filterChip, "× " + filterLabel);
        }

        static CardInfo InfoOf(DeckModel.Entry e) => CardData.Instance.Cached(e.Name);

        /// <summary>The curve's bucket: mana value rounded, 7 and up together (as <see cref="DeckStats"/> counts it).</summary>
        static int Bucket(DeckModel.Entry e) => Math.Min(7, (int)Math.Round(InfoOf(e)?.cmc ?? 0));

        void RefreshStats()
        {
            if (statsContent == null || deck == null) return;
            Ui.Clear(statsContent);
            var bracket = CommanderBracket.Estimate(deck);
            StatsHead(CommanderBracket.Label(bracket.level).ToUpperInvariant());
            Ui.Text(statsContent, bracket.reason + "\nEstimates 2-4 from known cards. Check combos, extra turns and intent with your group.", 15, Theme.TextDim);
            var names = deck.Commanders.Concat(deck.Main).SelectMany(e => Enumerable.Repeat(e.Name, e.Count));
            var st = DeckStats.Of(names, CardData.Instance.Cached);

            StatsHead("DECK STATS" + (st.unknown > 0 ? "  <color=#6B7280>" + st.unknown + " cards loading</color>" : ""));
            var summary = Ui.Text(statsContent, $"<color=#8A93A6>Average mana value</color>  {st.averageMv:0.00}\n"
                + $"<color=#8A93A6>Lands</color>  {st.lands}     <color=#8A93A6>Spells</color>  {st.spells}", 16, Theme.Text);
            summary.lineSpacing = 6;
            Ui.Size(summary, -1, 52);

            StatsHead("MANA CURVE");
            Curve(st);

            StatsHead("COLOURS  <size=12><color=#2E8CA0>symbols in costs</color>  ·  <color=#C9A227>lands that make it</color></size>");
            int pipMax = Mathf.Max(1, st.pips.Values.DefaultIfEmpty(0).Max());
            int sourceMax = Mathf.Max(1, st.sources.Values.DefaultIfEmpty(0).Max());
            foreach (char c in "WUBRG")
            {
                st.pips.TryGetValue(c, out int pips);
                st.sources.TryGetValue(c, out int sources);
                if (pips + sources > 0) ColourRow(c, pips, sources, pipMax, sourceMax);
            }

            if (st.functions.Count > 0) StatsHead("FUNCTIONS");
            int functionMax = Mathf.Max(1, st.functions.Select(f => f.count).DefaultIfEmpty(0).Max());
            foreach (var (name, count) in st.functions)
            {
                string function = name;
                BarRow(name, count, functionMax, e => DeckStats.FunctionsOf(InfoOf(e)).Contains(function));
            }

            StatsHead("CARD TYPES");
            int typeMax = Mathf.Max(1, st.types.Select(t => t.count).DefaultIfEmpty(0).Max());
            foreach (var (name, count) in st.types)
            {
                string type = name;
                BarRow(name, count, typeMax, e => DeckStats.Group(InfoOf(e)) == type);
            }
        }

        void StatsHead(string text)
        {
            var head = Ui.Text(statsContent, text, 13, Theme.TextDim, TextAlignmentOptions.BottomLeft);
            head.characterSpacing = 4;
            Ui.Size(head, -1, 30);
        }

        /// <summary>Eight bars (0 to 7+), count on top, mana value below; click a bar to show only those spells.</summary>
        void Curve(DeckStats st)
        {
            var curve = Ui.Rect(statsContent, "Curve");
            Ui.Size(curve, -1, 120);
            int max = Mathf.Max(1, st.curve.Max());
            for (int i = 0; i < 8; i++)
            {
                int mv = i;
                string label = "Mana value " + (mv == 7 ? "7+" : mv.ToString());
                float x0 = i / 8f, x1 = (i + 0.78f) / 8f, h = 0.6f * st.curve[i] / max;
                // An invisible column catches the click (the bar itself may be tiny).
                var hit = Ui.Panel(curve, "MV " + i, new Color(1, 1, 1, 0.001f));
                Ui.Anchor(hit.rectTransform, x0, 0, x1, 1);
                Ui.Clickable(hit.gameObject, () => SetFilter(label, e => GroupOf(e, deck.Main) != "Land" && Bucket(e) == mv));
                Tooltip.Attach(hit, "<b>" + label + "</b>\n" + st.curve[i] + " spells. Click to show only these.");
                var bar = Ui.Panel(curve, "Bar " + i, filterLabel == label ? Theme.Gold : BarColour, false);
                Ui.Anchor(bar.rectTransform, x0, 0.16f, x1, 0.16f + Mathf.Max(0.01f, h));
                var n = Ui.Text(curve, st.curve[i].ToString(), 13, Theme.Text, TextAlignmentOptions.Bottom);
                Ui.Anchor(n.rectTransform, x0 - 0.02f, 0.16f + h, x1 + 0.02f, 0.32f + h);
                var l = Ui.Text(curve, mv == 7 ? "7+" : mv.ToString(), 12, Theme.TextDim, TextAlignmentOptions.Top);
                Ui.Anchor(l.rectTransform, x0 - 0.02f, 0, x1 + 0.02f, 0.14f);
            }
        }

        /// <summary>"Ramp ▬▬▬▬ 9": click to show only those cards (the active one is gold).</summary>
        void BarRow(string label, int count, int max, Func<DeckModel.Entry, bool> test)
        {
            var row = Ui.Round(Ui.Panel(statsContent, "Stat " + label, new Color(1, 1, 1, 0.001f)));
            Ui.Size(row, -1, 24);
            var rt = row.rectTransform;
            var name = Ui.Text(rt, label, 14, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Anchor(name.rectTransform, 0.02f, 0, 0.42f, 1);
            var track = Ui.Panel(rt, "Track", new Color(1, 1, 1, 0.06f), false);
            Ui.Anchor(track.rectTransform, 0.44f, 0.3f, 0.86f, 0.7f);
            var fill = Ui.Panel(track.transform, "Fill", filterLabel == label ? Theme.Gold : BarColour, false);
            Ui.Anchor(fill.rectTransform, 0, 0, Mathf.Clamp01((float)count / max), 1);
            var n = Ui.Text(rt, count.ToString(), 14, Theme.Text, TextAlignmentOptions.MidlineRight);
            Ui.Anchor(n.rectTransform, 0.86f, 0, 0.98f, 1);
            Ui.Clickable(row.gameObject, () => SetFilter(label, test));
            Hover.Attach(row.gameObject, () => row.color = new Color(1, 1, 1, 0.06f), () => row.color = new Color(1, 1, 1, 0.001f));
        }

        /// <summary>One colour: its symbols in costs (blue bar) over the lands that make it (gold bar).</summary>
        void ColourRow(char colour, int pips, int sources, int pipMax, int sourceMax)
        {
            var row = Ui.Panel(statsContent, "Colour " + colour, new Color(1, 1, 1, 0.001f));
            Ui.Size(row, -1, 30);
            var rt = row.rectTransform;
            var symbol = Ui.Text(rt, Icons.ManaCost("{" + colour + "}"), 18, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Anchor(symbol.rectTransform, 0.02f, 0, 0.14f, 1);
            void Bar(float y0, float y1, float share, Color c)
            {
                var track = Ui.Panel(rt, "Track", new Color(1, 1, 1, 0.06f), false);
                Ui.Anchor(track.rectTransform, 0.16f, y0, 0.78f, y1);
                var fill = Ui.Panel(track.transform, "Fill", c, false);
                Ui.Anchor(fill.rectTransform, 0, 0, Mathf.Clamp01(share), 1);
            }
            Bar(0.56f, 0.82f, (float)pips / pipMax, BarColour);
            Bar(0.18f, 0.44f, (float)sources / sourceMax, SourceColour);
            var n = Ui.Text(rt, "<color=#2E8CA0>" + pips + "</color> · <color=#C9A227>" + sources + "</color>", 14, Theme.Text, TextAlignmentOptions.MidlineRight);
            Ui.Anchor(n.rectTransform, 0.78f, 0, 0.98f, 1);
            Tooltip.Attach(row, Icons.ManaCost("{" + colour + "}") + "  <b>" + pips + "</b> mana symbols in your costs\n<b>"
                + sources + "</b> lands that can make this colour");
        }

        // ------------------------------------------------------------------
        //  Deck views: List (rows), Grid (pictures in rows, by type), Stacks (overlapping columns by mana value).
        //  Grid and Stacks are redrawn whole after every change; hovering a card shows it large and puts the
        //  shared tools (art, commander, −, +) on it.
        // ------------------------------------------------------------------

        enum DeckView { List, Grid, Stacks }
        DeckView deckView;
        RectTransform board, boardViewport, grid;
        readonly Dictionary<DeckView, Image> viewButtons = new Dictionary<DeckView, Image>();
        const float BoardScale = 1.1f, GridScale = 1.15f, PeekHeight = 30;

        void BuildViews(RectTransform panel)
        {
            var row = Ui.Rect(panel, "Views");
            Ui.Anchor(row, 0, 1, 1, 1);
            row.offsetMin = new Vector2(8, -38);
            row.offsetMax = new Vector2(-8, -6);
            Ui.HRow(row, 4, 0);
            foreach (DeckView v in Enum.GetValues(typeof(DeckView)))
            {
                var view = v;
                var b = Ui.Button(row, v.ToString(), () => SetView(view), 14, "View " + v);
                Ui.Size(b, 80, 28);
                viewButtons[v] = b.GetComponent<Image>();
            }
            // Shown while a stats bar filters the deck; clicking it shows the whole deck again.
            filterChip = Ui.Button(row, "", () => SetFilter(filterLabel, null), 14, "Clear Filter");
            filterChip.GetComponent<Image>().color = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f);
            Ui.Size(filterChip, 170, 28);
            Tooltip.Attach(filterChip.GetComponent<Image>(), "Click to show the whole deck again.");
            filterChip.gameObject.SetActive(false);
            var viewport = Ui.Panel(panel, "Board", new Color(0, 0, 0, 0.001f));
            boardViewport = viewport.rectTransform;
            Ui.Stretch(boardViewport, 6, 6, 6, 42);
            viewport.gameObject.AddComponent<RectMask2D>();
            board = Ui.Rect(boardViewport, "Columns");
            board.anchorMin = board.anchorMax = board.pivot = new Vector2(0, 1);
            var h = board.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8;
            h.childAlignment = TextAnchor.UpperLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var fit = board.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = viewport.gameObject.AddComponent<ScrollRect>();
            sr.content = board;
            sr.viewport = boardViewport;
            sr.horizontal = sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = Ui.ScrollSpeed;
            grid = Ui.ScrollList(panel, "Grid", out var gridScroll);
            gridScroll.scrollSensitivity = Ui.ScrollSpeed;
            Ui.Stretch((RectTransform)grid.parent, 6, 6, 6, 42);
            grid.parent.GetComponent<Image>().color = Color.clear;
            grid.GetComponent<VerticalLayoutGroup>().spacing = 4;
            SetView(DeckView.Grid); // pictures by type first (user, 2026-12-08); List and Stacks a click away
        }

        void SetView(DeckView v)
        {
            ParkToolbar();
            deckView = v;
            foreach (var kv in viewButtons) kv.Value.color = kv.Key == v ? Theme.PanelActive : Theme.PanelLight;
            list.parent.gameObject.SetActive(v == DeckView.List); // the list's scroll view
            boardViewport.gameObject.SetActive(v == DeckView.Stacks);
            grid.parent.gameObject.SetActive(v == DeckView.Grid);
            if (v != DeckView.List) RedrawBoard();
        }

        void RedrawBoard()
        {
            if (deck == null || board == null) return;
            ParkToolbar();
            if (deckView == DeckView.Grid)
            {
                Ui.Clear(grid);
                Canvas.ForceUpdateCanvases();
                float width = ((RectTransform)grid.parent).rect.width - 8;
                GridSection(Icons.Game(Icons.Crown, "#E2C275"), Shown(deck.Commanders).ToList(), deck.Commanders, width);
                foreach (var group in Shown(deck.Main).GroupBy(e => GroupOf(e, deck.Main)).OrderBy(g => TypeOrder(g.Key)))
                    GridSection(Icons.TypeGlyphs.TryGetValue(group.Key, out var glyph) ? Icons.Mana(glyph) : group.Key, Sorted(group).ToList(), deck.Main, width);
                return;
            }
            Ui.Clear(board);
            Column(Icons.Game(Icons.Crown, "#E2C275"), Shown(deck.Commanders).ToList(), deck.Commanders);
            {
                // Spells by mana value (7+ together), lands in their own column at the end.
                bool IsLand(DeckModel.Entry e) => GroupOf(e, deck.Main) == "Land";
                foreach (var group in Shown(deck.Main).Where(e => !IsLand(e)).GroupBy(e => Math.Min(7, (int)(CardData.Instance.Cached(e.Name)?.cmc ?? 0))).OrderBy(g => g.Key))
                    Column(Icons.ManaCost("{" + group.Key + "}") + (group.Key == 7 ? "+" : ""), group.OrderBy(e => e.Name).ToList(), deck.Main);
                Column(Icons.Mana(Icons.TypeGlyphs["Land"]), Shown(deck.Main).Where(IsLand).OrderBy(e => e.Name).ToList(), deck.Main);
            }
        }

        /// <summary>Grid view: a section's symbol and count, then its cards in rows (×N on repeats).</summary>
        void GridSection(string symbol, List<DeckModel.Entry> entries, List<DeckModel.Entry> owner, float width)
        {
            if (entries.Count == 0) return;
            var head = Ui.Text(grid, symbol + "  " + entries.Sum(e => e.Count), 17, Theme.Gold, TextAlignmentOptions.BottomLeft);
            head.raycastTarget = false;
            Ui.Size(head, -1, 30);
            float w = CardWidget.BaseWidth * GridScale, h = CardWidget.BaseHeight * GridScale, gap = 8;
            var cells = Ui.Rect(grid, "Cards");
            var layout = cells.gameObject.AddComponent<GridLayoutGroup>();
            layout.cellSize = new Vector2(w, h);
            layout.spacing = new Vector2(gap, gap);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = Mathf.Max(1, Mathf.FloorToInt((width + gap) / (w + gap)));
            foreach (var e in entries) BoardCard(cells, e, owner, GridScale);
        }

        /// <summary>A deck card in Grid or Stacks: hover = large card + the tools on it.</summary>
        CardWidget BoardCard(RectTransform parent, DeckModel.Entry e, List<DeckModel.Entry> owner, float scale)
        {
            var info = CardData.Instance.Cached(e.Name);
            var card = new CardState { id = -1, name = e.Name, setCode = e.Set, number = e.Number, typeLine = info?.type_line, manaCost = info?.mana_cost,
                text = info?.oracle_text };
            var w = CardWidget.Create(parent, card, CardHighlight.None, scale, _ => { }, _ => { }, e.Count);
            w.gameObject.AddComponent<HoverLift>();
            var reasons = ProblemsOf(e.Name).ToList();
            if (reasons.Count > 0)
            {
                // Red "!" in the top-left corner, on the moving layer so it rises with the card.
                float size = 22 * scale;
                var badge = ProblemBadge(w.Motion, size);
                badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = badge.rectTransform.pivot = new Vector2(0, 1);
                badge.rectTransform.sizeDelta = new Vector2(size, size);
                badge.rectTransform.anchoredPosition = new Vector2(4, -4);
                Tooltip.Attach(badge, ProblemTip(e.Name, reasons));
            }
            Hover.Attach(w.gameObject, () =>
            {
                hoveredEntry = e;
                BoardTools(e, owner, w, scale);
                ShowProblems(e.Name);
                CardImages.Instance.Get(e.Name, e.Printing, tex => { preview.texture = tex; ShowPreview(true); });
            }, () =>
            {
                if (hoveredEntry == e) hoveredEntry = null;
                ShowPreview(false);
                if (toolbar.parent == w.Motion) ParkToolbar(); // the pointer left the card (its tools are inside it)
            });
            return w;
        }

        /// <summary>Stacks view: one column, its symbol and card count on top, then the cards overlapping so each name shows.</summary>
        void Column(string symbol, List<DeckModel.Entry> entries, List<DeckModel.Entry> owner)
        {
            if (entries.Count == 0) return;
            float cell = CardWidget.BaseHeight * BoardScale;
            var col = Ui.Rect(board, "Column");
            var v = col.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = -(cell - PeekHeight);
            v.childAlignment = TextAnchor.UpperCenter;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = v.childForceExpandHeight = false;
            v.padding = new RectOffset(0, 0, 0, 0);
            var head = Ui.Text(col, symbol + "  " + entries.Sum(e => e.Count), 17, Theme.Gold, TextAlignmentOptions.Center);
            head.raycastTarget = false;
            // The header's own height cancels the overlap so the first card starts below it.
            float cardW = CardWidget.BaseWidth * BoardScale; // columns as wide as a card (its cell is square)
            Ui.Size(head, cardW, cell - PeekHeight + 30);
            head.alignment = TextAlignmentOptions.Top;
            foreach (var e in entries) Ui.Size(BoardCard(col, e, owner, BoardScale), cardW, cell);
        }

        /// <summary>
        /// The shared tools on a card in Grid / Stacks: a strip across the card's top edge, exactly as wide as the card,
        /// on the card's moving layer so it rises with it on hover.
        /// </summary>
        void BoardTools(DeckModel.Entry e, List<DeckModel.Entry> owner, CardWidget w, float scale)
        {
            float cardW = CardWidget.BaseWidth * scale, cardH = CardWidget.BaseHeight * scale;
            toolbar.SetParent(w.Motion, false);
            toolbar.anchorMin = toolbar.anchorMax = toolbar.pivot = new Vector2(0.5f, 0.5f);
            toolbar.sizeDelta = new Vector2(cardW - 8, 28);
            toolbar.anchoredPosition = new Vector2(0, cardH / 2 - 18);
            var layout = toolbar.GetComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 2;
            foreach (var b in new[] { artButton, crownButton, minusButton, plusButton }) Ui.Size(b, 26, 26);
            toolbar.gameObject.SetActive(true);
            toolbar.SetAsLastSibling();
            var info = CardData.Instance.Cached(e.Name);
            bool main = owner == deck.Main;
            crownButton.gameObject.SetActive(main && (info == null || (info.type_line ?? "").Contains("Legendary")));
            plusButton.gameObject.SetActive(main);
            Bind(artButton, () => PickArt(e));
            Bind(crownButton, () => { deck.MakeCommander(e); Redraw(); });
            Bind(minusButton, () => { deck.Remove(e, owner); Redraw(); });
            Bind(plusButton, () => { e.Count++; Redraw(); });
        }

        // ------------------------------------------------------------------
        //  Art: every printing of a card, pick one (saved as "(SET) number" in the deck, used in games too)
        // ------------------------------------------------------------------

        RectTransform artPopup;

        // ------------------------------------------------------------------
        //  Import (replace the deck, or add to it) and export (with or without printings), as EDHPlay has
        // ------------------------------------------------------------------

        RectTransform transferPopup;

        /// <summary>A centred box over the editor: title, the content, a button row. A click outside closes it.</summary>
        RectTransform TransferBox(string title, float height, out RectTransform buttons)
        {
            CloseTransfer();
            var dim = Ui.Panel(root, title, new Color(0, 0, 0, 0.78f));
            transferPopup = Ui.Stretch(dim.rectTransform);
            Ui.Clickable(dim.gameObject, CloseTransfer);
            var box = Ui.Round(Ui.Panel(transferPopup, "Box", new Color(0.05f, 0.07f, 0.1f, 1f))).rectTransform;
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.sizeDelta = new Vector2(720, height);
            var edge = box.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f);
            edge.effectDistance = new Vector2(1, -1);
            Ui.VCol(box, 12, 24);
            var t = Ui.Text(box, title.ToUpperInvariant(), 26, Theme.Gold, TextAlignmentOptions.Left);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Size(t, -1, 36, -1, 0);
            buttons = Ui.Rect(box, "Buttons");
            Juice.Appear(transferPopup.gameObject);
            return box;
        }

        void CloseTransfer()
        {
            if (transferPopup != null) UnityEngine.Object.Destroy(transferPopup.gameObject);
            transferPopup = null;
        }

        void OpenImport()
        {
            var box = TransferBox("Import", 560, out var buttons);
            var input = MenuScreen.Input(box, "Paste a deck list (Moxfield, Archidekt, MTG Arena...)", true);
            Ui.Size(input.GetComponent<RectTransform>(), -1, -1, -1, 1);
            buttons.SetAsLastSibling();
            Ui.Size(buttons, -1, 52, -1, 0);
            Ui.HRow(buttons, 10, 0, TextAnchor.MiddleRight);
            Theme.Ghost(Ui.Button(buttons, "Cancel", CloseTransfer, 18));
            void Apply(bool replace)
            {
                var pasted = DeckModel.Parse(deck.Name, input.text ?? "");
                int cards = pasted.Total + pasted.Sideboard.Sum(e => e.Count);
                if (cards == 0) { Status("Nothing to import: paste a list with lines like \"1 Sol Ring\"."); return; }
                if (replace) deck.ReplaceCards(pasted); else deck.AddCards(pasted);
                CloseTransfer();
                Redraw();
                RedrawBoard();
                UpdateValidate();
                Status((replace ? "Replaced with " : "Added ") + cards + (cards == 1 ? " card." : " cards.") + " Save to keep it.");
            }
            var add = Ui.Button(buttons, "Add to deck", () => Apply(false), 18, "Import: add");
            Theme.Ghost(add);
            Ui.Size(add, 180);
            var replaceButton = Ui.Primary(Ui.Button(buttons, "Replace deck", () => Apply(true), 18, "Import: replace"));
            Ui.Size(replaceButton, 200);
            input.ActivateInputField();
        }

        void OpenExport()
        {
            var box = TransferBox("Export", 230, out var buttons);
            var note = Ui.Text(box, "Copies the list, ready to paste into Moxfield, Archidekt or a friend's MTG Fabric.", 16, Theme.TextDim, TextAlignmentOptions.TopLeft);
            Ui.Size(note, -1, 48, -1, 0);
            buttons.SetAsLastSibling();
            Ui.Size(buttons, -1, 52, -1, 0);
            Ui.HRow(buttons, 10, 0, TextAnchor.MiddleRight);
            Theme.Ghost(Ui.Button(buttons, "Cancel", CloseTransfer, 18));
            var names = Ui.Button(buttons, "Copy without printings", () =>
            {
                GUIUtility.systemCopyBuffer = deck.ToText(false);
                CloseTransfer();
                Status("Copied (names only).");
            }, 18, "Export: names");
            Theme.Ghost(names);
            Ui.Size(names, 250);
            var full = Ui.Primary(Ui.Button(buttons, "Copy with printings", () =>
            {
                GUIUtility.systemCopyBuffer = deck.ToText(true);
                CloseTransfer();
                Status("Copied with printings.");
            }, 18, "Export: printings"));
            Ui.Size(full, 250);
        }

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
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            Ui.Anchor((RectTransform)gridHolder.parent, 0.04f, 0.04f, 0.96f, 0.88f);
            gridHolder.parent.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(gridHolder.GetComponent<VerticalLayoutGroup>());
            var grid = gridHolder.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(CardWidget.BaseWidth * 2f, CardWidget.BaseHeight * 2f + 26);
            grid.spacing = new Vector2(14, 14);
            grid.childAlignment = TextAnchor.UpperCenter;
            Ui.CenterGrid(grid, (RectTransform)gridHolder.parent);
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
                    var frame = Ui.Panel(cell, "Frame", new Color(0.05f, 0.06f, 0.08f, 1));
                    frame.rectTransform.anchorMin = new Vector2(0, 0);
                    frame.rectTransform.anchorMax = new Vector2(1, 1);
                    frame.rectTransform.offsetMin = new Vector2(0, 26);
                    frame.rectTransform.offsetMax = Vector2.zero;
                    Ui.RoundCorners(frame, grid.cellSize.x);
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
                        // The art you picked is also your art for this card everywhere (a P choice made earlier would
                        // otherwise still win, and the deck showed no change); it redraws the deck's cards.
                        PreferredPrintings.Set(e.Name, e.Printing);
                        CardImages.Instance.Get(e.Name, e.Printing, tex => { preview.texture = tex; ShowPreview(true); });
                        Status("Art: " + e.Name + " (" + e.Set + ")");
                        UpdateValidate();
                    });
                }
            });
        }

        /// <summary>The big preview in the middle while the pointer is on a search result.</summary>
        void ShowOnHover(GameObject go, string cardName, string set)
        {
            Hover.Attach(go, () => { hoveredName = cardName; CardImages.Instance.Get(cardName, set, tex => { preview.texture = tex; ShowPreview(true); }); },
                () => { if (hoveredName == cardName) hoveredName = null; ShowPreview(false); });
        }

        /// <summary>
        /// Searches Forge's card index (instant, offline, every result playable) once it is loaded; Scryfall before
        /// that, and for suggestions when the box is empty (Scryfall knows what's popular in Commander).
        /// </summary>
        void Search()
        {
            string text = searchInput.text.Trim();
            if ((text.Length > 0 || ChipsOn) && CardIndexFile.Current != null) { SearchIndex(text, CardIndexFile.Current); return; }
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

        /// <summary>
        /// Local search: Commander-legal cards matching the query, best name matches first. Cards inside the
        /// commander's colour identity come first; the rest follow dimmed (they can't go in this deck).
        /// </summary>
        void SearchIndex(string text, CardIndex index)
        {
            var commanders = deck.Commanders.Select(c => index.Find(c.Name)).ToList();
            bool filter = deck.Commanders.Count > 0 && commanders.All(c => c != null);
            string identity = string.Concat(commanders.Where(c => c != null).Select(c => c.Identity));
            var test = CardSearch.Compile(text, index);
            var found = Sort(index.Cards.Where(c => test(c) && ChipsAllow(c) && index.IsLegal(c, "Commander")), text).ToList();
            bool Fits(IndexCard c) => !filter || c.Identity.All(ch => identity.IndexOf(ch) >= 0);
            var inside = found.Where(Fits).ToList();
            var outside = found.Where(c => !Fits(c)).ToList();
            shownQuery = "index:" + text + "|" + identity + "|" + ChipKey();
            ShowResults(inside.Concat(outside).Take(60).Select(c => c.ToInfo()).ToList(), info => inside.Any(c => c.Name == info.name));
            Status(found.Count == 0 ? "No cards found for \"" + text + "\"."
                : found.Count > 60 ? "<color=#8A93A6>" + found.Count + "</color>" : "");
        }

        // ------------------------------------------------------------------
        //  Search chips: colours, types, mana value, rarity (any selected in a group matches), and the sort order.
        //  Only with the card index (Scryfall's fallback search ignores them). Typing searches as you go.
        // ------------------------------------------------------------------

        readonly HashSet<string> chipColours = new HashSet<string>(), chipTypes = new HashSet<string>(), chipRarity = new HashSet<string>();
        readonly HashSet<int> chipMv = new HashSet<int>();
        readonly List<(Button button, Func<bool> on)> chips = new List<(Button, Func<bool>)>();
        static readonly string[] SortNames = { "A–Z", "MV", "WUBRG", "Type", "Rarity" };
        int sortMode, searchVersion;
        Button sortButton, clearChips;

        bool ChipsOn => chipColours.Count + chipTypes.Count + chipRarity.Count + chipMv.Count > 0;

        string ChipKey() => string.Join(",", chipColours.OrderBy(x => x)) + "/" + string.Join(",", chipTypes.OrderBy(x => x)) + "/"
            + string.Join(",", chipMv.OrderBy(x => x)) + "/" + string.Join(",", chipRarity.OrderBy(x => x)) + "/" + sortMode;

        void BuildChips(RectTransform panel)
        {
            RectTransform Row(string name, float top)
            {
                var row = Ui.Rect(panel, name);
                Ui.Anchor(row, 0, 1, 1, 1);
                row.offsetMin = new Vector2(10, -top - 32);
                row.offsetMax = new Vector2(-10, -top);
                Ui.HRow(row, 3, 0);
                return row;
            }
            var first = Row("Chips Colours Types", 62);
            foreach (string c in new[] { "W", "U", "B", "R", "G", "C" })
            {
                string colour = c;
                Chip(first, Icons.ManaCost("{" + c + "}"), () => chipColours.Contains(colour), () => Toggle(chipColours, colour));
            }
            Gap(first);
            foreach (string t in new[] { "Creature", "Instant", "Sorcery", "Artifact", "Enchantment", "Planeswalker", "Land", "Battle" })
            {
                string type = t;
                Tooltip.Attach(Chip(first, Icons.Mana(Icons.TypeGlyphs[t]), () => chipTypes.Contains(type), () => Toggle(chipTypes, type)).GetComponent<Image>(), t);
            }
            var second = Row("Chips Mana Rarity", 98);
            for (int mv = 0; mv <= 7; mv++)
            {
                int value = mv;
                Chip(second, mv < 7 ? Icons.ManaCost("{" + mv + "}") : Icons.ManaCost("{7}") + "+", () => chipMv.Contains(value), () => Toggle(chipMv, value), mv < 7 ? 32 : 44);
            }
            Gap(second);
            foreach (var (r, colour) in new[] { ("C", "#C9CDD4"), ("U", "#9FB7C9"), ("R", "#E2C275"), ("M", "#F08A3C") })
            {
                string rarity = r;
                Chip(second, "<color=" + colour + "><b>" + r + "</b></color>", () => chipRarity.Contains(rarity), () => Toggle(chipRarity, rarity));
            }
            Gap(second);
            sortButton = Ui.Button(second, Icons.Game(Icons.Scroll) + " " + SortNames[0], () =>
            {
                sortMode = (sortMode + 1) % SortNames.Length;
                Ui.SetLabel(sortButton, Icons.Game(Icons.Scroll) + " " + SortNames[sortMode]);
                SearchSoon(0);
            }, 14, "Sort");
            Theme.Ghost(sortButton);
            Ui.Size(sortButton, 96, 30);
            clearChips = Ui.Button(second, "×", () =>
            {
                chipColours.Clear(); chipTypes.Clear(); chipMv.Clear(); chipRarity.Clear();
                PaintChips();
                SearchSoon(0);
            }, 16, "Clear Chips");
            Theme.Ghost(clearChips);
            Ui.Size(clearChips, 32, 30);
            clearChips.gameObject.SetActive(false);
        }

        Button Chip(RectTransform row, string label, Func<bool> on, Action toggle, float width = 32)
        {
            Button b = null;
            b = Ui.Button(row, label, () => { toggle(); PaintChips(); SearchSoon(0); }, 17);
            Ui.Size(b, width, 30);
            chips.Add((b, on));
            PaintChip(b, false);
            return b;
        }

        static void Gap(RectTransform row) => Ui.Size(Ui.Rect(row, "Gap"), 10, 30);

        static void Toggle<T>(HashSet<T> set, T value)
        {
            if (!set.Remove(value)) set.Add(value);
        }

        void PaintChips()
        {
            foreach (var (b, on) in chips) PaintChip(b, on());
            clearChips.gameObject.SetActive(ChipsOn);
        }

        static void PaintChip(Button b, bool on) =>
            b.GetComponent<Image>().color = on ? new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f) : new Color(1, 1, 1, 0.06f);

        /// <summary>Searches once typing pauses (only with the card index; Scryfall searches on Enter).</summary>
        void SearchSoon(float delay = 0.25f)
        {
            if (CardIndexFile.Current == null) return;
            int version = ++searchVersion;
            MainThread.After(delay, () => { if (version == searchVersion && root.gameObject.activeInHierarchy) Search(); });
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

        /// <summary>Fills the results grid; cards outside the commander's colours are dimmed and can't be added.</summary>
        void ShowResults(List<CardInfo> found, bool addable) => ShowResults(found, _ => addable);

        void ShowResults(List<CardInfo> found, Func<CardInfo, bool> canAdd)
        {
            Ui.Clear(results);
            foreach (var info in found.Take(60))
            {
                var card = new CardState { id = -1, name = info.name, setCode = info.set, number = info.collector_number, typeLine = info.type_line, manaCost = info.mana_cost };
                var c = info;
                bool addable = canAdd(info);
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
            var slots = CommanderDeckBackdrop.Local;
            bool local = slots.IsLocalSlot(path);
            if (local && savedDeck != null && !DeckFileEdited)
            {
                if (playmatEdit.Dirty) return SavePlaymatOnly();
                if (!savedDeck.IsCurrent(path)) return DeckChangedExternally();
                Status("Already saved.");
                return path;
            }
            if (savedDeck != null && !savedDeck.IsCurrent(path)) return DeckChangedExternally();

            string name = nameInput.text.Trim().Length > 0 ? nameInput.text.Trim() : "New deck";
            bool copy = savedDeck != null && !local;
            string text = copy && !DeckFileEdited ? savedDeck.Text : deck.ToText();
            string target = DeckLibrary.Save(name, text, out string error, out bool existed, copyOnly: copy);
            if (target == null) { Status("<color=#F87171>" + error + "</color>"); return null; }
            var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            bool renamed = path != null && !string.Equals(path, target, comparison) &&
                Path.GetDirectoryName(path) == Path.GetDirectoryName(target) && File.Exists(path);
            if (renamed) File.Delete(path); // never delete a case-only alias of the file we just saved
            bool hasPlaymatEdit = playmatEdit.Dirty;
            DeckMat? intended = hasPlaymatEdit ? playmatEdit.Selected
                : renamed && !existed ? playmatEdit.Saved : null;
            bool savedPlaymat = slots.Saved(path, target, existed, renamed,
                hasPlaymatEdit, playmatEdit.Selected, retiredPlaymats);
            path = target;
            savedDeck = CommanderDeckBackdrop.FileRevision.Read(target);
            deck.Name = savedDeck.Name;
            nameInput.text = deck.Name;
            baseline = deck.ToText();
            if (!savedPlaymat)
            {
                playmatEdit.RetainAfterFailure(intended);
                RefreshDeckPlaymat();
                Status("Deck saved. Playmat was not saved; try Save again.");
                UpdateValidate();
                return null; // keep the editor open rather than silently discarding a failed preference write
            }
            LoadDeckPlaymat(target, true);
            Status("Saved.");
            UpdateValidate();
            return target;
        }

        string SavePlaymatOnly()
        {
            var result = CommanderDeckBackdrop.Local.SaveOnly(path, savedDeck, playmatEdit.Selected, retiredPlaymats);
            switch (result)
            {
                case CommanderDeckBackdrop.PreferenceSave.Saved:
                    LoadDeckPlaymat(path, true);
                    Status("Playmat saved. Deck file unchanged.");
                    return path;
                case CommanderDeckBackdrop.PreferenceSave.Changed:
                    return DeckChangedExternally();
                case CommanderDeckBackdrop.PreferenceSave.WriteFailed:
                    playmatEdit.RetainAfterFailure(playmatEdit.Selected);
                    RefreshDeckPlaymat();
                    Status("Playmat not saved. Press Save to retry.");
                    return null;
                default:
                    Status("Deck file unavailable. Reopen it or retry; playmat not saved.");
                    return null;
            }
        }

        string DeckChangedExternally()
        {
            Status("Deck changed outside Fabric. Reopen it; your edits were not saved.");
            return null;
        }

        bool DeckFileEdited => deck != null && (deck.ToText() != baseline ||
            nameInput.text.Trim() != (deck.Name ?? "").Trim());

        /// <summary>Cards, name or local playmat changed since opening or saving.</summary>
        bool Unsaved => deck != null && (playmatEdit.Dirty || DeckFileEdited);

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
            string change = playmatEdit.Dirty && !DeckFileEdited ? "You changed this deck's local playmat."
                : "You changed <b>" + name + "</b> since it was last saved.";
            var msg = Ui.Text(box, change, 16, Theme.TextDim, TextAlignmentOptions.TopLeft, "Message");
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
            Hide();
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
