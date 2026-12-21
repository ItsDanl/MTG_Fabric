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
    /// (<see cref="DeckRules"/>, over Forge's card index) marks problem cards in red and counts the problems in the
    /// footer. "Validate" runs Forge's Commander check (mtgbridge.DeckCheck) on the saved deck.
    /// Decks are Moxfield-format text files.
    /// </summary>
    public sealed partial class DeckEditor
    {
        static readonly Color Green = Theme.GoldDeep, Red = Theme.Hex("#A33A3A");
        static readonly Color Row = new Color(0.081f, 0.093f, 0.086f, 0.9f), RowHover = new Color(0.147f, 0.168f, 0.157f, 0.95f);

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
        Button validate, saveButton;
        RectTransform emptyDeckGuide, deckPane, inspectorPane;
        TextMeshProUGUI searchEmptyHint;
        RectTransform emptyFilterTray, searchBar;
        TextMeshProUGUI searchTitle, deckNameTitle, workspaceTitle;
        Button searchButton, advancedFilters;
        bool advancedOpen;
        readonly Dictionary<Button, (string compact, string friendly)> typeLabels =
            new Dictionary<Button, (string, string)>();
        readonly RectTransform[] filterRows = new RectTransform[4];
        readonly List<RectTransform>[] tailFamilies = { new List<RectTransform>(), new List<RectTransform>() };
        Image[] fileTools;
        TextMeshProUGUI[] barLabels;
        Color[] fileToolColours;
        Color compactSearchFace, compactSearchLabel;
        Outline emptySearchKeyline;
        bool expandedFilterLayout;
        bool searchHasResults;
        readonly CommanderDeckBackdrop.EditChoice playmatEdit = new CommanderDeckBackdrop.EditChoice();
        readonly Button[] playmatButtons = new Button[3];
        TextMeshProUGUI playmatHint;
        readonly Button[] sleeveButtons = new Button[5];
        TextMeshProUGUI sleeveHint;
        string savedSleeve, selectedSleeve;
        bool localSleeveFile, sleeveEditable, retrySleeve, unconfirmedSleeve;
        bool SleeveDirty => sleeveEditable && (savedSleeve != selectedSleeve || retrySleeve);
        static readonly string[] Sleeves = { null, CommanderSleeveChoice.Compass, CommanderSleeveChoice.Tideweave, CommanderSleeveChoice.Emberglass, CommanderSleeveChoice.Moonveil };
        static readonly string[] SleeveLabels = { "Inherit", "Compass", "Tideweave", "Emberglass", "Moonveil" };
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
            PreferredPrintings.Changed += RefreshPrinting;
        }

        // What the pointer is on, for P (change art): a card of the deck, or a search result.
        DeckModel.Entry hoveredEntry;
        string hoveredName;

        /// <summary>Each frame while the editor is open: P over a card opens its art (as in games).</summary>
        public void Tick()
        {
            if (root == null || !root.gameObject.activeInHierarchy) return;
            // The visible dialog owns this frame; do not send its keys through to Personalize or the cards.
            if (TickDeckPopup()) return;
            if (PersonalPageOpen) { TickPersonalPage(); return; }
            if (TickPersonalEntry()) return;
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
            previewGeneration++;
            hoveredEntry = null;
            hoveredName = null;
            ClosePersonalPage(false);
            ParkToolbar(); // Unity rejects reparenting inside the hovered row's OnDisable.
            root.gameObject.SetActive(false);
        }

        /// <summary>Shows a deck. <paramref name="check"/>: also run Forge's check once the cards are looked up.</summary>
        public void Open(string file, bool check = false, string note = null)
        {
            ClosePersonalPage(false);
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
            var shade = Ui.Panel(root, "Shade", Theme.Glass, false);
            Ui.Stretch(shade.rectTransform);

            var top = Ui.Panel(root, "Top", Theme.Background).rectTransform;
            Ui.Anchor(top, 0, 1, 1, 1);
            top.offsetMin = new Vector2(0, -76);
            top.offsetMax = Vector2.zero;
            Ui.HRow(top, 16, 6, TextAnchor.MiddleLeft);
            var pageTitle = Ui.Text(top, "DECK EDITOR", 26, Theme.Text, TextAlignmentOptions.MidlineLeft);
            if (Theme.Display != null) pageTitle.font = Theme.Display;
            pageTitle.characterSpacing = 5;
            Ui.Size(pageTitle, 220);
            var nameField = Ui.Rect(top, "Deck name field");
            Ui.Size(nameField, 398, 64);
            Ui.VCol(nameField, 2, 0);
            deckNameTitle = FilterLabel(nameField, "Deck name", 15);
            Ui.Size(deckNameTitle, -1, 18);
            nameInput = MenuScreen.Input(nameField, "Untitled deck", false);
            InsetField(nameInput);
            nameInput.textComponent.fontSize = 18;
            nameInput.onValueChanged.AddListener(_ => { UpdateValidate(); RefreshSleeve(); });
            Ui.Size(nameInput.GetComponent<RectTransform>(), -1, 44);
            countText = Ui.Text(top, "", 18, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(countText, 235, -1, 1);

            var footer = Ui.Panel(root, "Deck actions", Theme.Panel).rectTransform;
            Ui.Anchor(footer, 0, 0, 1, 0);
            footer.offsetMax = new Vector2(0, 76);
            Ui.HRow(footer, 14, 12);
            statusText = Ui.Text(footer, "", 18, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(statusText, 0, -1, 1);
            // Live check result: red "3 problems" (hover = the list), green when the quick check finds nothing.
            problemChip = Ui.Round(Ui.Panel(footer, "Problems", Red));
            Ui.Size(problemChip, 130);
            problemText = Ui.Text(problemChip.transform, "", 16, Color.white, TextAlignmentOptions.Center);
            Ui.Stretch(problemText.rectTransform);
            problemChip.gameObject.SetActive(false);
            checkSpinner = Ui.Spinner(footer, 26);
            checkSpinner.gameObject.SetActive(false);
            personalEntry = Ui.Button(top, "Personalize", TogglePersonalPage, 18, "Personalize deck");
            PopupSurface.Action(personalEntry, false);
            Ui.Size(personalEntry, 142, 44);
            var transfer = Ui.Rect(top, "Deck transfer actions");
            Ui.Size(transfer, 206, 44);
            Ui.HRow(transfer, 6, 0);
            var import = Ui.Button(transfer, "Import", OpenImport, 17, "Import into deck");
            PopupSurface.Action(import, false);
            Ui.Size(import, 100, 44);
            var export = Ui.Button(transfer, "Export", OpenExport, 17, "Export deck");
            PopupSurface.Action(export, false);
            Ui.Size(export, 100, 44);
            editorBack = Ui.Button(top, "Back", TryClose, 18);
            PopupSurface.Action(editorBack, false);
            Ui.Size(editorBack, 146, 44);
            validate = Ui.Button(footer, "Validate", Validate, 18, "Validate");
            PopupSurface.Action(validate, false);
            Tooltip.Attach(validate.GetComponent<Image>(), "Saves the deck and checks it with Forge.");
            Ui.Size(validate, 160, 44);
            saveButton = Ui.Button(footer, "Save", () => { if (!EditorModalOpen) Save(); }, 18);
            PopupSurface.Action(saveButton, true);
            Ui.Size(saveButton, 180, 44);
            fileTools = new[] { personalEntry, import, export, validate }.Select(b => b.GetComponent<Image>()).ToArray();
            fileToolColours = fileTools.Select(f => f.color).ToArray();
            barLabels = new[] { editorBack, personalEntry, import, export, validate, saveButton }
                .Select(b => b.GetComponentInChildren<TextMeshProUGUI>()).ToArray();

            var left = deckPane = Glass(root, "Deck", 0, 0.38f);
            list = Ui.ScrollList(left, "Cards", out var scroll);
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            AddDeckVerticalThumb(scroll);
            Ui.Stretch((RectTransform)list.parent, 6, 6, 6, 60);
            BuildViews(left);
            emptyDeckGuide = Ui.Round(Ui.Panel(left, "Empty deck guide", Theme.Hex("#142027"), false)).rectTransform;
            Ui.Anchor(emptyDeckGuide, .10f, .55f, .90f, .55f);
            emptyDeckGuide.offsetMin = new Vector2(0, -178);
            emptyDeckGuide.offsetMax = new Vector2(0, 178);
            Ui.VCol(emptyDeckGuide, 7, 17);
            CommanderUiMaterial.Apply(emptyDeckGuide.GetComponent<Image>(), inset: 9);
            var rule = Ui.Panel(emptyDeckGuide, "Felt inset stitching", Theme.Hex("#3C555B"), false);
            rule.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Anchor(rule.rectTransform, .04f, 1, .96f, 1);
            rule.rectTransform.offsetMin = new Vector2(0, -2);
            rule.rectTransform.offsetMax = Vector2.zero;
            var cradle = Ui.Rect(emptyDeckGuide, "Empty deck cradle");
            Ui.Size(cradle, -1, 161);
            foreach (int i in new[] { -1, 1, 0 })
            {
                // Recessed setup silhouettes, not cards already in the deck.
                var plate = Ui.Round(Ui.Panel(cradle, "Empty card outline", Theme.Hex("#597772"), false)).rectTransform;
                Ui.Anchor(plate, .5f, .5f, .5f, .5f);
                plate.anchoredPosition = new Vector2(i * 69, -Mathf.Abs(i) * 2);
                plate.sizeDelta = new Vector2(92, 129);
                plate.localRotation = Quaternion.Euler(0, 0, -i * 12);
                var inset = Ui.Round(Ui.Panel(plate, "Felt recess", Theme.Hex("#1D3035"), false));
                Ui.Stretch(inset.rectTransform, 2, 2, 2, 2);
                CommanderUiMaterial.Apply(inset);
                if (i == 0)
                {
                    plate.GetComponent<Image>().color = Theme.Hex("#A69068");
                    var engraving = Ui.Round(Ui.Panel(inset.transform, "Empty deck seal", Theme.Hex("#648986"), false));
                    Ui.Anchor(engraving.rectTransform, .5f, .5f, .5f, .5f);
                    engraving.rectTransform.sizeDelta = new Vector2(54, 54);
                    engraving.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                    var field = Ui.Round(Ui.Panel(engraving.transform, "Engraved field", Theme.Hex("#253640"), false));
                    Ui.Stretch(field.rectTransform, 2, 2, 2, 2);
                    var suit = Ui.Text(field.transform, Icons.Game(Icons.Cards), 26,
                        Theme.Hex("#BDAE8F"), TextAlignmentOptions.Center, "Deck emblem");
                    Ui.Stretch(suit.rectTransform);
                    suit.rectTransform.localRotation = Quaternion.Euler(0, 0, -45);
                    suit.overflowMode = TextOverflowModes.Overflow;
                }
            }
            var title = FilterLabel(emptyDeckGuide, "Your deck is empty", 30);
            title.alignment = TextAlignmentOptions.Center;
            if (Theme.Display != null) title.font = Theme.Display;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Overflow;
            Ui.Size(title, -1, 46);
            var start = Ui.Text(emptyDeckGuide, "Already have a decklist? Import it here.",
                22, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Size(start, -1, 42);
            var actions = Ui.Rect(emptyDeckGuide, "Empty deck actions");
            Ui.Size(actions, -1, 42);
            Ui.HRow(actions, 12, 0, TextAnchor.MiddleCenter);
            var importList = Ui.Button(actions, "Import decklist", () =>
            {
                if (!PersonalInputBlocked() && !PersonalPageOpen && emptyDeckGuide.gameObject.activeInHierarchy)
                    OpenImport();
            }, 18);
            PopupSurface.Action(importList, false);
            importList.GetComponent<Image>().color = Theme.Hex("#1F343D");
            Ui.Size(importList, 174, 41);
            emptyDeckGuide.gameObject.SetActive(false);
            list.parent.GetComponent<Image>().color = Color.clear;
            list.GetComponent<VerticalLayoutGroup>().spacing = 3;

            // Keep the two card grids adjacent. Hovering either grid replaces the analysis rail.
            var mid = inspectorPane = Glass(root, "Preview", 0.78f, 1);
            stats = Ui.Stretch(Ui.Rect(mid, "Deck stats"));

            statsContent = Ui.ScrollList(stats, "Stats", out var statsScroll);
            statsScroll.scrollSensitivity = Ui.ScrollSpeed;
            var statsViewport = (RectTransform)statsContent.parent;
            Ui.Stretch(statsViewport, 0, 0, 0, 0);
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

            var right = Glass(root, "Search", 0.38f, 0.78f);
            var header = searchTitle = FilterLabel(right, "Card Search", 19);
            Ui.Anchor(header.rectTransform, 0, 1, 1, 1);
            header.rectTransform.offsetMin = new Vector2(12, -34);
            header.rectTransform.offsetMax = new Vector2(-12, -6);
            var bar = searchBar = Ui.Rect(right, "Bar");
            Ui.Anchor(bar, 0, 1, 1, 1);
            bar.offsetMin = new Vector2(10, -78);
            bar.offsetMax = new Vector2(-10, -36);
            Ui.HRow(bar, 8, 0);
            searchInput = MenuScreen.Input(bar, "Card name or Scryfall query", false);
            InsetField(searchInput);
            searchInput.textComponent.fontSize = 17;
            Ui.Size(searchInput.GetComponent<RectTransform>(), -1, -1, 1);
            searchInput.onSubmit.AddListener(_ => Search());
            searchInput.onValueChanged.AddListener(_ => { PaintSearchEmptyHint(); SearchSoon(); });
            var go = searchButton = Ui.Button(bar, Icons.Game(Icons.Target) + " Search", Search, 16, "Search cards");
            PopupSurface.Action(go, false);
            compactSearchFace = go.GetComponent<Image>().color;
            compactSearchLabel = go.GetComponentInChildren<TextMeshProUGUI>().color;
            emptySearchKeyline = searchInput.GetComponent<Image>().gameObject.AddComponent<Outline>();
            emptySearchKeyline.effectColor = Theme.Hex("#8CB4BD");
            emptySearchKeyline.effectDistance = new Vector2(1.2f,-1.2f);
            emptySearchKeyline.enabled = false;
            Ui.Size(go, 108, 36);
            emptyFilterTray = Ui.Round(Ui.Panel(right, "Empty Search filter tray", Theme.Hex("#111E28"), false)).rectTransform;
            Ui.Anchor(emptyFilterTray, 0, 1, 1, 1);
            emptyFilterTray.offsetMin = new Vector2(8, -322);
            emptyFilterTray.offsetMax = new Vector2(-8, -129);
            CommanderUiMaterial.Apply(emptyFilterTray.GetComponent<Image>());
            emptyFilterTray.gameObject.SetActive(false);
            advancedFilters = Ui.Button(right, "More filters", ToggleAdvancedFilters, 19, "Advanced card filters");
            PopupSurface.Action(advancedFilters, false);
            var more = advancedFilters.GetComponent<RectTransform>();
            Ui.Anchor(more, 0, 1, 0, 1);
            more.offsetMin = new Vector2(20, -279);
            more.offsetMax = new Vector2(300, -238);
            advancedFilters.gameObject.SetActive(false);
            BuildChips(right, bar);
            results = Ui.ScrollList(right, "Results", out var rscroll);
            rscroll.scrollSensitivity = Ui.ScrollSpeed;
            Ui.Stretch((RectTransform)results.parent, 10, 10, 10, 168);
            searchEmptyHint = Ui.Text(right, "Find a card by name or use the filters to explore.",
                20, Theme.Text, TextAlignmentOptions.MidlineLeft, "Search starter hint");
            Ui.Anchor(searchEmptyHint.rectTransform, 0, 1, 1, 1);
            searchEmptyHint.rectTransform.offsetMin = new Vector2(20, -394);
            searchEmptyHint.rectTransform.offsetMax = new Vector2(-20, -336);
            searchEmptyHint.gameObject.SetActive(false);
            results.parent.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(results.GetComponent<VerticalLayoutGroup>()); // one layout group per object
            var grid = results.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(CardWidget.BaseWidth * 1.25f + 6, CardWidget.BaseHeight * 1.25f + 6);
            grid.spacing = new Vector2(6, 6);

            // "Working on it" over everything below the top bar (Back stays usable).
            busy = Ui.Panel(root, "Busy", new Color(0.036f, 0.042f, 0.039f, 0.82f)).rectTransform;
            Ui.Stretch(busy, 0, 0, 0, 76);
            var spinner = Ui.Spinner(busy, 64);
            spinner.anchorMin = spinner.anchorMax = new Vector2(0.5f, 0.56f);
            spinner.sizeDelta = new Vector2(64, 64);
            busyText = Ui.Text(busy, "", 22, Theme.Text, TextAlignmentOptions.Top);
            Ui.Anchor(busyText.rectTransform, 0.2f, 0.25f, 0.8f, 0.5f);
            busy.gameObject.SetActive(false);
            BuildToolbar();
            personalHidden = new GameObject[] { left.gameObject, mid.gameObject, right.gameObject, import.gameObject, export.gameObject, validate.gameObject, saveButton.gameObject };
        }

        void BuildDeckPlaymat(RectTransform parent)
        {
            var card = Ui.Round(Ui.Panel(parent, "Deck playmat", Theme.Panel, false)).rectTransform;
            Ui.Size(card, -1, 144);
            var body = Ui.Stretch(Ui.Rect(card, "Playmat choices"));
            Ui.VCol(body, 2, 7);
            var title = Ui.Text(body, "PLAYMAT", 18, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            title.characterSpacing = 2;
            Ui.Size(title, -1, 23);
            playmatHint = Ui.Text(body, "", 17, Theme.Text, TextAlignmentOptions.MidlineLeft, "Playmat status");
            Ui.Size(playmatHint, -1, 43);
            var choices = Ui.Rect(body, "Equip playmat");
            Ui.Size(choices, -1, 52);
            Ui.HRow(choices, 6, 0, expandWidth: true);
            for (int i = 0; i < playmatButtons.Length; i++)
            {
                int option = i;
                var button = Ui.Button(choices, "", () => ChooseDeckPlaymat(option), 18,
                    "Playmat " + MatName(MatFor(option)));
                Ui.Size(button, 0, 52, 1);
                playmatButtons[i] = button;
            }
        }

        void BuildDeckSleeve(RectTransform parent)
        {
            var card = Ui.Round(Ui.Panel(parent, "Deck library sleeve", Theme.Panel, false)).rectTransform;
            Ui.Size(card, -1, 148);
            var body = Ui.Stretch(Ui.Rect(card, "Sleeve choices"));
            Ui.VCol(body, 3, 6);
            sleeveHint = Ui.Text(body, "", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Sleeve status");
            Ui.Size(sleeveHint, -1, 26);
            var row = Ui.Rect(body, "Equip library sleeve");
            Ui.Size(row, -1, 103);
            Ui.HRow(row, 4, 0, expandWidth: true);
            for (int i = 0; i < sleeveButtons.Length; i++)
            {
                int index = i;
                var button = Ui.Button(row, SleeveLabels[i], () =>
                {
                    if (!sleeveEditable || !PersonalPageOpen || PersonalInputBlocked()) return;
                    selectedSleeve = Sleeves[index];
                    RefreshSleeve();
                }, 16, "Sleeve " + SleeveLabels[i]);
                Ui.Size(button, 0, 101, 1);
                if (index != 0)
                {
                    var sample = Ui.Panel(button.transform, "Sleeve swatch", Color.white, false);
                    sample.sprite = CommanderSleeveArt.For(Sleeves[index]);
                    sample.preserveAspect = true;
                    Ui.Stretch(sample.rectTransform, 8, 29, 8, 5);
                }
                var label = button.GetComponentInChildren<TextMeshProUGUI>();
                Ui.Anchor(label.rectTransform, 0,0,1,index == 0 ? 1 : 0);
                label.rectTransform.offsetMin = new Vector2(4,2);
                label.rectTransform.offsetMax = new Vector2(-4,index == 0 ? -2 : 29);
                label.enableAutoSizing = true;
                label.fontSizeMin = 13;
                label.fontSizeMax = 16;
                sleeveButtons[i] = button;
            }
        }

        void RefreshSleeve()
        {
            if (sleeveHint == null) return;
            string profile = CommanderSleeveChoice.Label(Preferences.SleeveProfile.Selected);
            bool renameBecomesCopy = localSleeveFile && savedDeck?.SleeveIdentity == null &&
                !DeckLibrary.SameTarget(path, nameInput.text);
            sleeveHint.text = !sleeveEditable ? (renameBecomesCopy ? "New name saves a copy here"
                : localSleeveFile ? "Sleeve unavailable on this drive" : "Sleeve: save a local copy first")
                : unconfirmedSleeve ? "Sleeve save uncertain; retry"
                : retrySleeve ? "Sleeve not saved; retry Save"
                : SleeveDirty ? "Choose Save to equip this sleeve." : selectedSleeve == null ? "Sleeve: profile (" + profile + ")" : "Equipped on this deck: " + CommanderSleeveChoice.Label(selectedSleeve);
            for (int i = 0; i < sleeveButtons.Length; i++)
            {
                bool on = sleeveEditable && selectedSleeve == Sleeves[i];
                sleeveButtons[i].interactable = sleeveEditable;
                var label = sleeveButtons[i].GetComponentInChildren<TextMeshProUGUI>();
                label.text = SleeveLabels[i] + (on ? " · Selected" : "");
                label.color = on ? Theme.Gold : Theme.Text;
                label.fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
                sleeveButtons[i].GetComponent<Image>().color = on ? Theme.PanelActive : Theme.Background;
            }
        }

        void LoadDeckPlaymat(string file, bool saved)
        {
            var slots = CommanderDeckBackdrop.Local;
            bool local = saved && slots.IsLocalSlot(file);
            playmatEdit.Open(local, local ? slots.Read(file) : null);
            localSleeveFile = local;
            sleeveEditable = local && savedDeck?.SleeveIdentity != null;
            var sleeves = CommanderDeckSleeve.Local;
            savedSleeve = selectedSleeve = sleeveEditable ? sleeves.Read(file, savedDeck) : null;
            retrySleeve = unconfirmedSleeve = sleeveEditable && sleeves.HasUnconfirmedSave(savedDeck);
            RefreshSleeve();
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
                : "Your table in Commander Focus (3+ seats). Online, others see a small seat accent.";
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
                label.text = MatName(mat) + (active ? "  (selected)" : "");
                label.color = active ? Theme.Gold : Theme.Text;
                label.fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
                button.GetComponent<Image>().color = active ? Theme.PanelActive : Theme.Background;
            }
        }

        void ChooseDeckPlaymat(int option)
        {
            if (!PersonalPageOpen || PersonalInputBlocked() || !playmatButtons[option].IsInteractable()) return;
            if (!File.Exists(path)) { LoadDeckPlaymat(path, false); return; }
            if (playmatEdit.Select(MatFor(option))) RefreshDeckPlaymat();
        }

        static RectTransform Glass(RectTransform parent, string name, float x0, float x1)
        {
            var panel = Ui.Panel(parent, name, Theme.Panel).rectTransform;
            Ui.Anchor(panel, x0, 0, x1, 1);
            panel.offsetMin = new Vector2(6, 86);
            panel.offsetMax = new Vector2(-6, -86);
            var line = Ui.Panel(panel, "Divider", Theme.GoldDeep, false);
            Ui.Anchor(line.rectTransform, 0, 1, 1, 1);
            line.rectTransform.offsetMin = new Vector2(0, -2);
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
            var header = Ui.Text(list, "", 17, Theme.Text);
            if (Theme.Display != null) header.font = Theme.Display;
            header.characterSpacing = 1;
            header.margin = new Vector4(10, 0, 0, 0);
            header.raycastTarget = false;
            Ui.Size(header, -1, 32, -1, 0);
            headers[group] = header;
            foreach (var e in entries) MakeRow(e, owner, group);
        }

        RowView MakeRow(DeckModel.Entry e, List<DeckModel.Entry> owner, string group)
        {
            var info = CardData.Instance.Cached(e.Name);
            var row = Ui.Round(Ui.Panel(list, "Row " + e.Name, Row));
            Ui.Size(row, -1, 40, -1, 0);
            Ui.HRow(row.rectTransform, 6, 4);
            row.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(10, 8, 3, 3);
            var count = Ui.Text(row.transform, e.Count + " x", 19, Theme.Hex("#D9C395"), TextAlignmentOptions.MidlineRight);
            count.raycastTarget = false;
            Ui.Size(count, 48);
            var cardName = Ui.Text(row.transform, e.Name, 19, Theme.Text, TextAlignmentOptions.MidlineLeft);
            cardName.textWrappingMode = TextWrappingModes.NoWrap;
            cardName.overflowMode = TextOverflowModes.Ellipsis;
            cardName.raycastTarget = false;
            Ui.Size(cardName, -1, -1, 1);
            // A holder keeps the badge round (the row's layout stretches its children to the row's height).
            var warn = Ui.Rect(row.transform, "Problem");
            Ui.Size(warn, 20);
            var warnIcon = ProblemBadge(warn, 20);
            warnIcon.rectTransform.anchorMin = warnIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            warnIcon.rectTransform.sizeDelta = new Vector2(20, 20);
            warn.gameObject.SetActive(ProblemsOf(e.Name).Any());
            var cost = Ui.Text(row.transform, Icons.ManaCost(info?.mana_cost), 16, Theme.Text, TextAlignmentOptions.MidlineRight);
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
                PreviewEntry(e);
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
            crownButton = Tool(Icons.Game(Icons.Crown, "#6FDCA8"), "<b>Make commander</b>");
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
            view.count.text = e.Count + " x";
            Juice.Punch(view.count.transform);
            UpdateTotals(e);
        }

        void Minus(DeckModel.Entry e, RowView view)
        {
            deck.Remove(e, view.owner);
            if (view.owner.Contains(e))
            {
                view.count.text = e.Count + " x";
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
            UpdateTotals(e);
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
                known.count.text = e.Count + " x";
                Juice.Punch(known.count.transform);
                Juice.Flash(known.bg);
                UpdateTotals(e);
                return;
            }
            if (existing != null) { UpdateTotals(e); return; } // already present but filtered out
            if (filter != null) { Redraw(); return; }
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

        void UpdateTotals(DeckModel.Entry countChange = null)
        {
            CheckDeck();
            // Without the card index there is no live check, so the count says what's missing itself.
            bool noCheck = CardIndexFile.Current == null;
            bool freshEmpty = path == null && deck.Commanders.Count == 0 && deck.Main.Count == 0;
            countText.text = freshEmpty ? "0 / 100 cards" : $"{Icons.Game(Icons.Cards)} {deck.Total} / 100" +
                (noCheck && deck.Commanders.Count == 0 ? "  <color=#F87171>no commander</color>" : "");
            foreach (var kv in headers)
            {
                int n = rows.Where(r => r.Value.group == kv.Key).Sum(r => r.Key.Count);
                kv.Value.text = kv.Key + "   <size=85%><color=#CAB789>" + n + "</color></size>";
            }
            UpdateValidate();
            bool empty = deck.Commanders.Count == 0 && deck.Main.Count == 0;
            if (emptyDeckGuide != null) emptyDeckGuide.gameObject.SetActive(empty);
            // Establish the loaded width before Grid measures its column count on the first card.
            SyncWorkspace(empty, preview != null && preview.enabled);
            PaintSearchEmptyHint();
            if (deckView != DeckView.List)
            {
                if (countChange == null) RedrawBoard();
                else RefreshBoardCount(countChange);
            }
            if (saveButton != null)
            {
                saveButton.GetComponent<Image>().color = empty ? Theme.PanelActive : Theme.Accent;
                saveButton.GetComponentInChildren<TextMeshProUGUI>().color = empty ? Theme.Text : Theme.OnGold;
            }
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
        //  Stats (right column): curve, average MV, lands / spells, colour symbols vs lands that make each colour,
        //  functions and card types. Clicking a curve bar, a function or a type shows only those cards in the deck
        //  pane (click it again, or the gold chip above the deck, to show everything).
        // ------------------------------------------------------------------

        static readonly Color BarColour = Theme.TextDim, SourceColour = Theme.Hex("#4FBF8C");
        RectTransform stats, statsContent;
        Button filterChip;
        Func<DeckModel.Entry, bool> filter;
        string filterLabel;
        int previewVersion;

        IEnumerable<DeckModel.Entry> Shown(IEnumerable<DeckModel.Entry> entries) => filter == null ? entries : entries.Where(filter);

        // Keep Search fixed while entering/leaving a card preview so its hovered result never moves.
        void SyncWorkspace(bool empty, bool showingCard)
        {
            if (deckPane == null || inspectorPane == null || PersonalPageOpen) return;
            bool wideDeck = empty && !showingCard;
            var anchor = deckPane.anchorMax;
            anchor.x = wideDeck ? .56f : .38f;
            if (deckPane.anchorMax != anchor) deckPane.anchorMax = anchor;
            // The expanded empty-deck filters keep their full width even during a preview.
            // Once a card is added, the inspector moves to the right of the compact search.
            var search = (RectTransform)searchBar.parent;
            search.anchorMin = new Vector2(empty ? .56f : .38f, 0);
            search.anchorMax = new Vector2(empty ? 1 : .78f, 1);
            inspectorPane.anchorMin = new Vector2(empty ? .38f : .78f, 0);
            inspectorPane.anchorMax = new Vector2(empty ? .56f : 1, 1);
            SyncSearchLayout(empty);
            if (inspectorPane.gameObject.activeSelf == wideDeck)
                inspectorPane.gameObject.SetActive(!wideDeck);
            if (viewButtons.TryGetValue(deckView, out var view))
                PaintDeckView(deckView, view, true);
        }

        void SyncSearchLayout(bool empty)
        {
            if (emptyFilterTray == null || results == null || empty == expandedFilterLayout) return;
            expandedFilterLayout = empty;
            emptyFilterTray.gameObject.SetActive(empty);
            // On a blank ledger the filter families deserve distinct lines. Move the SAME controls;
            // on first card restore their original parents, order, dimensions, and compact two rows.
            for (int n = 0; n < 2; n++)
            {
                var host = empty ? filterRows[n + 2] : filterRows[n];
                if (empty) host.gameObject.SetActive(true);
                foreach (var control in tailFamilies[n]) control.SetParent(host, false);
                filterRows[n + 2].gameObject.SetActive(empty);
                var gap = filterRows[n].Find("Gap");
                if (gap != null) gap.gameObject.SetActive(!empty);
            }
            for (int n = 0; n < 4; n++)
            {
                var row = filterRows[n];
                int top = empty ? new[] { 143, 286, 190, 333 }[n] : n == 0 ? 85 : 126;
                row.offsetMin = new Vector2(empty ? 20 : 10, -top - (empty ? 40 : 36));
                row.offsetMax = new Vector2(empty ? -20 : -10, -top);
                row.GetComponent<HorizontalLayoutGroup>().spacing = empty ? 5 : 3;
                for (int i = 0; i < row.childCount; i++)
                {
                    var child = row.GetChild(i);
                    var label = child.GetComponent<TextMeshProUGUI>();
                    if (label != null)
                    {
                        label.fontSize = empty ? 20 : 17;
                        Ui.Size(label, empty ? 86 : (label.text == "Color" || label.text == "Mana" ? 58 : 57), 34);
                    }
                    var btn = child.GetComponent<Button>();
                    if (btn != null)
                    {
                        var body = btn.GetComponentInChildren<TextMeshProUGUI>();
                        bool isType = typeLabels.TryGetValue(btn, out var wording);
                        body.fontSize = empty ? (isType ? 20 : 21) : 18;
                        if (isType)
                        {
                            body.text = empty ? wording.friendly : wording.compact;
                            body.enableAutoSizing = empty;
                            body.fontSizeMin = 15;
                            body.fontSizeMax = 20;
                            body.overflowMode = TextOverflowModes.Overflow;
                        }
                        var size = child.GetComponent<LayoutElement>();
                        if (size != null && n != 3 && (empty || label == null))
                        {
                            // Use a wider tile with larger icons in the empty ledger. The
                            // final mana chip's original compact width includes its plus.
                            bool manaCap = n == 1 && i == 8;
                            if (n == 0 || n == 2 || n == 1 && i <= 8)
                                size.preferredWidth = empty ? (manaCap ? 58 : isType ? 72 : 50) : (manaCap ? 44 : 32);
                            if (isType)
                            {
                                if (empty)
                                {
                                    float typeWidth = wording.friendly == "Planeswalker" ? 116 :
                                        wording.friendly == "Enchantment" ? 106 :
                                        wording.friendly == "Land" ? 56 : 70;
                                    size.preferredWidth = typeWidth;
                                    size.minWidth = typeWidth - 4;
                                }
                                else size.minWidth = -1;
                            }
                        }
                    }
                }
            }
            workspaceTitle.text = empty ? "Deck workspace" : "Deck";
            workspaceTitle.fontSize = empty ? 29 : 20;
            Ui.Size(workspaceTitle, empty ? 230 : 84, 36);
            nameInput.textComponent.fontSize = empty ? 23 : 18;
            ((TextMeshProUGUI)nameInput.placeholder).fontSize = empty ? 23 : 18;
            deckNameTitle.fontSize = empty ? 16 : 15;
            deckNameTitle.overflowMode = empty ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            countText.fontSize = empty ? 21 : 18;
            searchTitle.fontSize = empty ? 29 : 19;
            searchTitle.text = empty ? "Find cards" : "Card Search";
            searchInput.textComponent.fontSize = empty ? 21 : 17;
            var searchPlaceholder = (TextMeshProUGUI)searchInput.placeholder;
            searchPlaceholder.fontSize = empty ? 23 : 17;
            searchPlaceholder.text = empty ? "Card name, e.g. Sol Ring" : "Card name or Scryfall query";
            for (int i = 0; i < barLabels.Length; i++)
                barLabels[i].fontSize = empty ? 20 : (i == 2 || i == 3 ? 17 : 18);
            foreach (var control in new[] { searchBar.Find("Search cards"), sortButton.transform })
            {
                if (control != null)
                    control.GetComponentInChildren<TextMeshProUGUI>().fontSize =
                        control == sortButton.transform ? (empty ? 17 : 14) : (empty ? 19 : 16);
            }
            searchTitle.rectTransform.offsetMin = new Vector2(empty ? 16 : 12, empty ? -48 : -34);
            searchTitle.rectTransform.offsetMax = new Vector2(-12, -6);
            searchBar.offsetMin = new Vector2(empty ? 14 : 10, empty ? -116 : -78);
            searchBar.offsetMax = new Vector2(empty ? -14 : -10, empty ? -57 : -36);
            var searchLabel=searchButton.GetComponentInChildren<TextMeshProUGUI>();
            searchButton.GetComponent<Image>().color = empty ? Theme.Hex("#344C55") : compactSearchFace;
            searchLabel.color = empty ? Theme.Hex("#E6EEF0") : compactSearchLabel;
            emptySearchKeyline.enabled = empty;
            PaintAdvancedFilters();
            for (int i = 0; i < fileTools.Length; i++)
                fileTools[i].color = empty ? Theme.Hex("#192831") : fileToolColours[i];
        }

        void ToggleAdvancedFilters()
        {
            if (!expandedFilterLayout || EditorModalOpen || PersonalInputBlocked() || PersonalPageOpen) return;
            advancedOpen = !advancedOpen;
            PaintAdvancedFilters();
        }

        void PaintAdvancedFilters()
        {
            bool reveal = expandedFilterLayout && advancedOpen;
            var selection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (expandedFilterLayout) advancedFilters.gameObject.SetActive(true);
            if (selection != null && !reveal &&
                (selection.transform.IsChildOf(filterRows[1]) || selection.transform.IsChildOf(filterRows[3])))
            {
                if (expandedFilterLayout) advancedFilters.Select();
            }
            if (!expandedFilterLayout && selection == advancedFilters.gameObject) searchButton.Select();
            if (!expandedFilterLayout) advancedFilters.gameObject.SetActive(false);
            filterRows[1].gameObject.SetActive(!expandedFilterLayout || reveal);
            filterRows[3].gameObject.SetActive(reveal);
            if (expandedFilterLayout)
            {
                int count = chipMv.Count + chipRarity.Count;
                Ui.SetLabel(advancedFilters, (reveal ? "Hide mana & rarity" : "Show mana & rarity") +
                    (count > 0 ? $" ({count} active)" : ""));
                int bottom = reveal ? 384 : 286;
                emptyFilterTray.offsetMin = new Vector2(8, -bottom);
                searchEmptyHint.rectTransform.offsetMin = new Vector2(20, -bottom - 66);
                searchEmptyHint.rectTransform.offsetMax = new Vector2(-20, -bottom - 14);
                Ui.Stretch((RectTransform)results.parent, 10, 10, 10, bottom + 6);
            }
            else Ui.Stretch((RectTransform)results.parent, 10, 10, 10, 168);
        }

        /// <summary>The big card (true) or, a moment after the pointer leaves a card, the stats again (false).</summary>
        void ShowPreview(bool on)
        {
            preview.enabled = on;
            if (deck != null) SyncWorkspace(deck.Commanders.Count == 0 && deck.Main.Count == 0, on);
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
            StatsHead("DECK INSPECTOR");
            if (deck.Commanders.Count == 0 && deck.Main.Count == 0)
            {
                var help = Ui.Text(statsContent, "Hover a search result to preview its card.\n\nAfter you add cards, your mana curve and deck breakdown appear here.",
                    18, Theme.Text, TextAlignmentOptions.TopLeft);
                help.raycastTarget = false;
                Ui.Size(help, -1, 112);
                return;
            }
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

            StatsHead("COLOURS");
            var legend = Ui.Rect(statsContent, "Colour legend");
            Ui.Size(legend, -1, 30);
            Ui.HRow(legend, 7, 1);
            void LegendEntry(string label, Color color, float width)
            {
                var well = Ui.Rect(legend, label + " swatch");
                Ui.Size(well, 14, 28);
                var chip = Ui.Round(Ui.Panel(well, "Legend swatch", color, false));
                Ui.Anchor(chip.rectTransform, .5f, .5f, .5f, .5f);
                chip.rectTransform.sizeDelta = new Vector2(12, 9);
                var note = Ui.Text(legend, label, 15, Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Size(note, width, 28);
            }
            LegendEntry("Mana symbols", BarColour, 108);
            LegendEntry("Land sources", SourceColour, 108);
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
            var head = Ui.Text(statsContent, text, 16, Theme.Accent, TextAlignmentOptions.BottomLeft);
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
            var n = Ui.Text(rt, "<color=#BDB7A8>" + pips + "</color> · <color=#4FBF8C>" + sources + "</color>", 16, Theme.Text, TextAlignmentOptions.MidlineRight);
            Ui.Anchor(n.rectTransform, 0.78f, 0, 0.98f, 1);
            Tooltip.Attach(row, Icons.ManaCost("{" + colour + "}") + "  <b>" + pips + "</b> mana symbols in your costs\n<b>"
                + sources + "</b> lands that can make this colour");
        }

        // ------------------------------------------------------------------
        //  Deck views: List (rows), Grid (pictures in rows, by type), Stacks (overlapping columns by mana value).
        //  Grid and Stacks retain their cards when counts or printings change; hovering a card shows it large and puts the
        //  shared tools (art, commander, −, +) on it.
        // ------------------------------------------------------------------

        enum DeckView { List, Grid, Stacks }
        DeckView deckView;
        RectTransform board, boardViewport, grid;
        RectTransform stackScrollTrack;
        readonly Dictionary<DeckView, Image> viewButtons = new Dictionary<DeckView, Image>();
        const float BoardScale = 1.1f, GridScale = 1.15f, PeekHeight = 64;

        void BuildViews(RectTransform panel)
        {
            var row = Ui.Rect(panel, "Views");
            Ui.Anchor(row, 0, 1, 1, 1);
            row.offsetMin = new Vector2(12, -52);
            row.offsetMax = new Vector2(-12, -10);
            Ui.HRow(row, 6, 0);
            Ui.Size(workspaceTitle = FilterLabel(row, "Deck", 20), 84, 36);
            foreach (DeckView v in Enum.GetValues(typeof(DeckView)))
            {
                var view = v;
                var b = Ui.Button(row, v.ToString(), () => SetView(view), 17, "View " + v);
                PopupSurface.Action(b, false);
                Ui.Size(b, 98, 36);
                var border = b.gameObject.AddComponent<Outline>();
                border.effectColor = Theme.Accent;
                border.effectDistance = new Vector2(1.5f, 1.5f);
                border.enabled = false;
                var key = Ui.Panel(b.transform, "Active view keyline", Theme.Accent, false).rectTransform;
                Ui.Anchor(key, 0, 0, 0, 1);
                key.offsetMin = new Vector2(3, 6);
                key.offsetMax = new Vector2(6, -6);
                key.gameObject.SetActive(false);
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
            Ui.Stretch(boardViewport, 6, 24, 6, 60);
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
            var track = Ui.Round(Ui.Panel(panel, "Scroll mana piles", Theme.Hex("#1A2831")));
            stackScrollTrack = Ui.Anchor(track.rectTransform, 0, 0, 1, 0);
            stackScrollTrack.offsetMin = new Vector2(8, 5);
            stackScrollTrack.offsetMax = new Vector2(-8, 19);
            var path = Ui.Stretch(Ui.Rect(stackScrollTrack, "Sliding area"), 3, 4, 3, 4);
            var thumb = Ui.Round(Ui.Panel(path, "Handle", Theme.Hex("#738B92")));
            Ui.Stretch(thumb.rectTransform);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.LeftToRight;
            bar.targetGraphic = thumb;
            bar.handleRect = thumb.rectTransform;
            sr.horizontalScrollbar = bar;
            sr.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            Tooltip.Attach(track, "Drag to see more mana piles.");
            stackScrollTrack.gameObject.SetActive(false);
            grid = Ui.ScrollList(panel, "Grid", out var gridScroll);
            gridScroll.scrollSensitivity = Ui.ScrollSpeed;
            AddDeckVerticalThumb(gridScroll);
            Ui.Stretch((RectTransform)grid.parent, 6, 6, 6, 60);
            grid.parent.GetComponent<Image>().color = Color.clear;
            grid.GetComponent<VerticalLayoutGroup>().spacing = 4;
            SetView(DeckView.Grid); // pictures by type first (user, 2026-12-08); List and Stacks a click away
        }

        // An overlay in the existing viewport gutter. AutoHide (not AutoHideAndExpandViewport)
        // leaves the content position, Grid width and column breakpoints untouched.
        static void AddDeckVerticalThumb(ScrollRect scroll)
        {
            var track = Ui.Round(Ui.Panel(scroll.viewport, "Scroll deck cards", Theme.Hex("#182630")));
            Ui.Anchor(track.rectTransform, 1, 0, 1, 1);
            track.rectTransform.offsetMin = new Vector2(-8, 7);
            track.rectTransform.offsetMax = new Vector2(-1, -7);
            var trackInset = Ui.Stretch(Ui.Rect(track.transform, "Sliding area"), 1, 1, 1, 1);
            var thumb = Ui.Round(Ui.Panel(trackInset, "Thumb", Theme.Hex("#54717D")));
            Ui.Stretch(thumb.rectTransform);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.targetGraphic = thumb;
            bar.handleRect = thumb.rectTransform;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            Tooltip.Attach(track, "Scroll deck cards.");
        }

        void SetView(DeckView v)
        {
            ParkToolbar();
            deckView = v;
            foreach (var kv in viewButtons) PaintDeckView(kv.Key, kv.Value, kv.Key == v);
            list.parent.gameObject.SetActive(v == DeckView.List); // the list's scroll view
            boardViewport.gameObject.SetActive(v == DeckView.Stacks);
            stackScrollTrack.gameObject.SetActive(v == DeckView.Stacks);
            grid.parent.gameObject.SetActive(v == DeckView.Grid);
            if (v != DeckView.List) RedrawBoard();
        }

        void PaintDeckView(DeckView mode, Image face, bool selected)
        {
            bool empty = deck != null && deck.Commanders.Count == 0 && deck.Main.Count == 0;
            face.color = !selected ? Theme.PanelLight : empty ? Theme.AllyPanel : Theme.Accent;
            var border = face.GetComponent<Outline>();
            if (border != null) border.enabled = selected && empty;
            var text = face.GetComponentInChildren<TextMeshProUGUI>();
            text.color = selected && !empty ? Theme.OnGold : Theme.Text;
            text.text = mode.ToString();
            var key = face.transform.Find("Active view keyline");
            if (key != null)
            {
                key.GetComponent<Image>().color = empty ? Theme.Accent : Theme.OnGold;
                key.gameObject.SetActive(selected);
            }
        }

        sealed class BoardSection
        {
            public string symbol;
            public TextMeshProUGUI head;
            public RectTransform container;
            public List<DeckModel.Entry> entries;
        }

        sealed class BoardSlot
        {
            public CardWidget widget;
            public float scale;
            public BoardSection section;
            public Image warning;
            public string tip;
        }

        readonly Dictionary<DeckModel.Entry, BoardSlot> slots = new Dictionary<DeckModel.Entry, BoardSlot>();

        static CardState BoardState(DeckModel.Entry e)
        {
            var info = CardData.Instance.Cached(e.Name);
            return new CardState { id = -1, name = e.Name, setCode = e.Set, number = e.Number,
                typeLine = info?.type_line, manaCost = info?.mana_cost, text = info?.oracle_text };
        }

        void RefreshPrinting(string name)
        {
            if (root == null || !root.gameObject.activeSelf || deck == null) return;
            if (deckView != DeckView.List)
                foreach (var pair in slots)
                    if (string.Equals(pair.Key.Name, name, StringComparison.OrdinalIgnoreCase))
                        RebindSlot(pair.Key, pair.Value);
            if (hoveredEntry != null && string.Equals(hoveredEntry.Name, name, StringComparison.OrdinalIgnoreCase))
                PreviewEntry(hoveredEntry);
        }

        int previewGeneration;
        void PreviewEntry(DeckModel.Entry e)
        {
            int generation = ++previewGeneration;
            CardImages.Instance.Get(e.Name, e.Printing, tex => {
                if (root != null && root.gameObject.activeInHierarchy && generation == previewGeneration && hoveredEntry == e)
                { preview.texture = tex; ShowPreview(true); }
            });
        }

        void RebindSlot(DeckModel.Entry e, BoardSlot slot)
        {
            bool hadToolbar = toolbar.parent == slot.widget.Motion;
            if (hadToolbar) ParkToolbar();
            slot.widget.Bind(BoardState(e), CardHighlight.None, slot.scale, e.Count);
            // Bind replaced the moving face, including its validation badge.
            slot.warning = null;
            slot.tip = null;
            RefreshWarning(e, slot);
            if (hadToolbar && rows.TryGetValue(e, out var row)) BoardTools(e, row.owner, slot.widget, slot.scale);
        }

        void RefreshBoardCount(DeckModel.Entry e)
        {
            if (slots.TryGetValue(e, out var slot))
            {
                var section = slot.section;
                if (e.Count > 0) slot.widget.SetDeckQuantity(e.Count, slot.scale);
                else
                {
                    if (hoveredEntry == e) { hoveredEntry = null; ShowPreview(false); }
                    slots.Remove(e);
                    section.entries.Remove(e);
                    Retire(slot.widget.gameObject);
                }
                if (section.entries.Count != 0)
                    section.head.text = deckView == DeckView.Stacks
                        ? PileHeading(section.symbol, section.entries.Sum(entry => entry.Count))
                        : section.symbol + "  " + section.entries.Sum(entry => entry.Count);
                else
                {
                    Retire(section.head.gameObject);
                    Retire(section.container.gameObject);
                }
            }
            foreach (var pair in slots)
                RefreshWarning(pair.Key, pair.Value);
        }

        static void Retire(GameObject go)
        {
            go.SetActive(false);
            UnityEngine.Object.Destroy(go);
        }

        void RedrawBoard()
        {
            if (deck == null || board == null) return;
            slots.Clear();
            ParkToolbar();
            if (deckView == DeckView.Grid)
            {
                // Measure before clearing: laying out an empty content rect clamps back to the top.
                Canvas.ForceUpdateCanvases();
                Ui.Clear(grid);
                float width = ((RectTransform)grid.parent).rect.width - 8;
                GridSection(Icons.Game(Icons.Crown, "#6FDCA8") + "  Commander", Shown(deck.Commanders).ToList(), deck.Commanders, width);
                foreach (var group in Shown(deck.Main).GroupBy(e => GroupOf(e, deck.Main)).OrderBy(g => TypeOrder(g.Key)))
                    GridSection(Icons.TypeGlyphs.TryGetValue(group.Key, out var glyph) ? Icons.Mana(glyph) + "  " + group.Key : group.Key, Sorted(group).ToList(), deck.Main, width);
                return;
            }
            Ui.Clear(board);
            Column("Commander", Shown(deck.Commanders).ToList(), deck.Commanders);
            {
                // Spells by mana value (7+ together), lands in their own column at the end.
                bool IsLand(DeckModel.Entry e) => GroupOf(e, deck.Main) == "Land";
                foreach (var group in Shown(deck.Main).Where(e => !IsLand(e)).GroupBy(e => Math.Min(7, (int)(CardData.Instance.Cached(e.Name)?.cmc ?? 0))).OrderBy(g => g.Key))
                    Column("Mana value " + group.Key + (group.Key == 7 ? "+" : ""), group.OrderBy(e => e.Name).ToList(), deck.Main);
                Column("Lands", Shown(deck.Main).Where(IsLand).OrderBy(e => e.Name).ToList(), deck.Main);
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
            var section = new BoardSection { symbol = symbol, head = head, entries = entries, container = cells };
            foreach (var e in entries) BoardCard(cells, e, owner, GridScale, section);
        }

        /// <summary>A deck card in Grid or Stacks: hover = large card + the tools on it.</summary>
        CardWidget BoardCard(RectTransform parent, DeckModel.Entry e, List<DeckModel.Entry> owner, float scale, BoardSection section)
        {
            var w = CardWidget.Create(parent, BoardState(e), CardHighlight.None, scale, _ => { }, _ => { }, e.Count);
            w.gameObject.AddComponent<HoverLift>();
            var slot = new BoardSlot { widget = w, scale = scale, section = section };
            slots[e] = slot;
            RefreshWarning(e, slot);
            Hover.Attach(w.gameObject, () =>
            {
                hoveredEntry = e;
                BoardTools(e, owner, w, scale);
                ShowProblems(e.Name);
                PreviewEntry(e);
            }, () =>
            {
                if (hoveredEntry == e) hoveredEntry = null;
                ShowPreview(false);
                if (toolbar.parent == w.Motion) ParkToolbar(); // the pointer left the card (its tools are inside it)
            });
            return w;
        }

        void RefreshWarning(DeckModel.Entry e, BoardSlot slot)
        {
            var reasons = ProblemsOf(e.Name).ToList();
            string tip = reasons.Count == 0 ? null : ProblemTip(e.Name, reasons);
            if (tip == slot.tip) return;
            slot.tip = tip;
            if (tip == null)
            {
                if (slot.warning != null) Retire(slot.warning.gameObject);
                slot.warning = null;
                return;
            }
            if (slot.warning == null)
            {
                var badge = ProblemBadge(slot.widget.Motion, 22 * slot.scale);
                badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = badge.rectTransform.pivot = new Vector2(0, 1);
                badge.rectTransform.sizeDelta = Vector2.one * (22 * slot.scale);
                badge.rectTransform.anchoredPosition = new Vector2(4, -4);
                slot.warning = badge;
            }
            Tooltip.Attach(slot.warning, tip);
        }

        static string PileHeading(string title, int count) => title + "\n" + count + (count == 1 ? " card" : " cards");

        /// <summary>Stacks show the mana bucket and total, with two title lines clear above the next card.</summary>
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
            var head = Ui.Text(col, PileHeading(symbol, entries.Sum(e => e.Count)), 19, Theme.Gold, TextAlignmentOptions.Center);
            head.raycastTarget = false;
            // The header's own height cancels the overlap so the first card starts below it.
            float cardW = CardWidget.BaseWidth * BoardScale; // columns as wide as a card (its cell is square)
            Ui.Size(head, cardW, cell - PeekHeight + 62);
            head.alignment = TextAlignmentOptions.Top;
            var section = new BoardSection { symbol = symbol, head = head, entries = entries, container = col };
            foreach (var e in entries) Ui.Size(BoardCard(col, e, owner, BoardScale, section), cardW, cell);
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
            Bind(minusButton, () => { if (rows.TryGetValue(e, out var row)) Minus(e, row); });
            Bind(plusButton, () => { if (rows.TryGetValue(e, out var row)) Plus(e, row); });
        }

        // ------------------------------------------------------------------
        //  Art: every printing of a card, pick one (saved as "(SET) number" in the deck, used in games too)
        // ------------------------------------------------------------------

        RectTransform artPopup;

        // ------------------------------------------------------------------
        //  Import (replace the deck, or add to it) and export (with or without printings), as EDHPlay has
        // ------------------------------------------------------------------

        RectTransform transferPopup;
        readonly PopupNavigation deckPopupNav = new PopupNavigation();
        Button transferCancel, leaveCancel, galleryBack;
        bool popupWasTyping;
        internal bool OverlayOpen => root != null && root.gameObject.activeInHierarchy
            && ((artPopup != null && artPopup.gameObject.activeInHierarchy)
                || (transferPopup != null && transferPopup.gameObject.activeInHierarchy)
                || (leavePopup != null && leavePopup.gameObject.activeInHierarchy));

        bool TickDeckPopup()
        {
            RectTransform scope = !OverlayOpen || EscapeMenu.HasKeyboard || PrintingPicker.IsOpen || CardDetails.IsOpen
                ? null : leavePopup != null && leavePopup.gameObject.activeInHierarchy ? leavePopup
                : artPopup != null && artPopup.gameObject.activeInHierarchy ? artPopup : transferPopup;
            Button first = scope == leavePopup ? leaveCancel : scope == artPopup ? galleryBack : transferCancel;
            bool wasTyping = popupWasTyping;
            popupWasTyping = scope != null && Ui.Typing();
            bool cancelPersonalLeave = scope != null && scope == leavePopup && PersonalPageOpen &&
                Application.isFocused && Input.GetButtonDown("Cancel");
            if (scope != null && !popupWasTyping && !wasTyping &&
                (Input.GetKeyDown(KeyCode.Escape) || cancelPersonalLeave))
            {
                PopupNavigation.ClaimFrame();
                if (scope == transferPopup) CloseTransfer();
                else if (scope == artPopup) { UnityEngine.Object.Destroy(artPopup.gameObject); artPopup = null; }
                else leaveCancel.onClick.Invoke(); // the same safe path as the visible Cancel button
                return true;
            }
            deckPopupNav.Tick(scope, first);
            return scope != null || PrintingPicker.IsOpen || EscapeMenu.HasKeyboard || CardDetails.IsOpen;
        }

        /// <summary>A centred box over the editor: title, the content, a button row. A click outside closes it.</summary>
        RectTransform TransferBox(string title, float height, out RectTransform buttons)
        {
            CloseTransfer();
            transferPopup = BuildTransferPopup(root, title, height, CloseTransfer, out var box, out buttons);
            return box;
        }

        static RectTransform DismissibleBackdrop(Transform parent, string name, Color color, Action dismiss)
        {
            var overlay = Ui.Stretch(Ui.Rect(parent, name));
            // Only this sibling owns dismissal. Surfaces inside the box never bubble to it.
            var scrim = Ui.Panel(overlay, "Dismiss backdrop", color);
            Ui.Stretch(scrim.rectTransform);
            DeckPopupFrame.PointerOnly(Ui.Clickable(scrim.gameObject, dismiss));
            return overlay;
        }

        internal static RectTransform BuildTransferPopup(Transform parent, string title, float height, Action dismiss,
                                               out RectTransform box, out RectTransform buttons)
        {
            var overlay = DismissibleBackdrop(parent, title, new Color(0, 0, 0, 0.78f), dismiss);
            box = PopupSurface.Style(Ui.Panel(overlay, "Box", Theme.Panel)).rectTransform;
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.sizeDelta = new Vector2(840, height);
            DeckPopupFrame.Fit(box, new Vector2(840, height));
            Ui.VCol(box, 12, 28);
            var t = Ui.Text(box, title + " deck", 32, Theme.Text, TextAlignmentOptions.MidlineLeft);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Size(t, -1, 44, -1, 0);
            buttons = Ui.Rect(box, "Buttons");
            Juice.Appear(overlay.gameObject);
            return overlay;
        }

        void CloseTransfer()
        {
            if (transferPopup != null) UnityEngine.Object.Destroy(transferPopup.gameObject);
            transferPopup = null;
        }

        void OpenImport()
        {
            var box = TransferBox("Import", 640, out var buttons);
            var help = Ui.Text(box, "Add to the deck or replace its contents. Your changes stay in the editor until you save.", 20, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Size(help, -1, 50, -1, 0);
            var input = DeckPasteControl.Build(box, "Paste or type a deck list (Moxfield, Archidekt, MTG Arena...)", out var importStatus);
            buttons.SetAsLastSibling();
            Ui.Size(buttons, -1, 52, -1, 0);
            Ui.HRow(buttons, 10, 0, TextAnchor.MiddleRight);
            var cancel = Ui.Button(buttons, "Cancel", CloseTransfer, 18);
            PopupSurface.Action(cancel, false);
            Ui.Size(cancel, 128);
            Ui.Size(Ui.Rect(buttons, "Separate cancel from import"), 16, -1, 1, 0);
            void Apply(bool replace)
            {
                var pasted = DeckModel.Parse(deck.Name, input.text ?? "");
                int cards = pasted.Total + pasted.Sideboard.Sum(e => e.Count);
                if (cards == 0) { importStatus.text = "Nothing to import. Use card lines such as \"1 Sol Ring\"."; return; }
                if (replace)
                {
                    note = pasted.ApplyCommanderImportFallback() ? "First deck card set as commander." : null;
                    deck.ReplaceCards(pasted);
                }
                else deck.AddCards(pasted);
                CloseTransfer();
                Redraw();
                RedrawBoard();
                UpdateValidate();
                Status((replace ? "Replaced with " : "Added ") + cards + (cards == 1 ? " card." : " cards.") + " Save to keep it.");
            }
            transferCancel = cancel;
            var add = Ui.Button(buttons, "Add to deck", () => Apply(false), 18, "Import: add");
            PopupSurface.Action(add, true);
            Ui.Size(add, 180);
            var replaceButton = Ui.Button(buttons, "Replace deck", () => Apply(true), 18, "Import: replace");
            PopupSurface.Action(replaceButton, false);
            Ui.Size(replaceButton, 200);
            input.ActivateInputField();
        }

        void OpenExport()
        {
            var box = TransferBox("Export", 220, out var buttons);
            var note = Ui.Text(box, "Exact editions include the set and collector number for each card.",
                20, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(note, -1, 44, -1, 0);
            buttons.SetAsLastSibling();
            Ui.Size(buttons, -1, 52, -1, 0);
            Ui.HRow(buttons, 10, 0, TextAnchor.MiddleRight);
            var cancel = Ui.Button(buttons, "Cancel", CloseTransfer, 18);
            PopupSurface.Action(cancel, false);
            Ui.Size(cancel, 128);
            transferCancel = cancel;
            var names = Ui.Button(buttons, "Copy card names", () =>
            {
                GUIUtility.systemCopyBuffer = deck.ToText(false);
                CloseTransfer();
                Status("Copied (names only).");
            }, 18, "Export: names");
            PopupSurface.Action(names, false);
            Ui.Size(names, 250);
            var full = Ui.Button(buttons, "Copy exact editions", () =>
            {
                GUIUtility.systemCopyBuffer = deck.ToText(true);
                CloseTransfer();
                Status("Copied with printings.");
            }, 18, "Export: printings");
            PopupSurface.Action(full, true);
            Ui.Size(full, 250);
        }

        void PickArt(DeckModel.Entry e)
        {
            if (artPopup != null) UnityEngine.Object.Destroy(artPopup.gameObject);
            RectTransform openedGallery = null;
            void DismissGallery() { if (openedGallery != null) UnityEngine.Object.Destroy(openedGallery.gameObject); }
            openedGallery = DismissibleBackdrop(root, "Art Picker", new Color(0.01f, 0.013f, 0.012f, 0.92f), DismissGallery);
            artPopup = openedGallery;
            Juice.Appear(artPopup.gameObject);
            var sheet = PopupSurface.Style(Ui.Panel(artPopup, "Printing gallery", Theme.Panel)).rectTransform;
            DeckPopupFrame.Fit(sheet, new Vector2(.92f, .93f), true);
            var heading = Ui.Text(sheet, "Choose art for this deck and everywhere you play", 21, Theme.Gold, TextAlignmentOptions.MidlineLeft, "Gallery heading");
            Ui.Anchor(heading.rectTransform, 0.035f, 0.926f, 0.78f, 0.978f);
            var closeArt = Ui.Button(sheet, "Back", DismissGallery, 19, "Close art picker");
            galleryBack = closeArt;
            PopupSurface.Action(closeArt, false);
            Ui.Anchor((RectTransform)closeArt.transform, 0.842f, 0.911f, 0.965f, 0.973f);
            var title = SecondaryPopupChrome.ReadingPane(sheet, "Card name", e.Name, 30, Theme.Text,
                TextAlignmentOptions.TopLeft, out var titleViewport);
            title.richText = false;
            if (Theme.Display != null) title.font = Theme.Display;
            Ui.Anchor(titleViewport, 0.035f, 0.825f, 0.965f, 0.911f);
            DeckPopupFrame.IndicateOverflow(titleViewport.GetComponent<ScrollRect>());
            var gridHolder = Ui.ScrollList(sheet, "Printings", out var scroll);
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            Ui.Anchor((RectTransform)gridHolder.parent, 0.035f, 0.03f, 0.965f, 0.81f);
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
                if (openedGallery == null || artPopup != openedGallery) return;
                spinner.gameObject.SetActive(false);
                if (prints.Count == 0)
                {
                    var none = Ui.Text(artPopup, "No other printings found.", 22, Theme.TextDim, TextAlignmentOptions.Center);
                    Ui.Anchor(none.rectTransform, 0.2f, 0.4f, 0.8f, 0.5f);
                }
                foreach (var p in prints)
                {
                    var print = p;
                    bool current = string.Equals(e.Set, p.set, StringComparison.OrdinalIgnoreCase)
                                   && (e.Number == null || e.Number == p.collector_number);
                    var cell = Ui.Rect(gridHolder, p.set + " " + p.collector_number);
                    var frame = Ui.Panel(cell, "Frame", new Color(0.055f, 0.063f, 0.059f, 1));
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
                    CardImages.Instance.BindPrintingThumbnail(p, img, () =>
                    {
                        if (loading != null) UnityEngine.Object.Destroy(loading.gameObject);
                    });
                    if (current) Ui.Glow(frame.rectTransform, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.9f), 10).sprite = Theme.Soft;
                    var label = Ui.Text(cell, (current ? "Selected  ·  " : "") + p.set.ToUpperInvariant() + " · " + p.collector_number, 16, current ? Theme.Gold : Theme.TextDim, TextAlignmentOptions.Center);
                    label.rectTransform.anchorMin = new Vector2(0, 0);
                    label.rectTransform.anchorMax = new Vector2(1, 0);
                    label.rectTransform.pivot = new Vector2(0.5f, 0);
                    label.rectTransform.sizeDelta = new Vector2(0, 24);
                    Juice.HoverGrow(cell.gameObject, 1.05f);
                    Ui.Clickable(frame.gameObject, () =>
                    {
                        if (!root.gameObject.activeInHierarchy || openedGallery == null || artPopup != openedGallery ||
                            (!deck.Main.Contains(e) && !deck.Commanders.Contains(e))) return;
                        e.Set = print.set.ToUpperInvariant();
                        e.Number = print.collector_number;
                        UnityEngine.Object.Destroy(artPopup.gameObject);
                        // The art you picked is also your art for this card everywhere (a P choice made earlier would
                        // otherwise still win, and the deck showed no change); only matching mounted cards refresh.
                        PreferredPrintings.Set(e.Name, e.Printing);
                        // RefreshPrinting updates any still-hovered preview.
                        Status("Art: " + e.Name + " (" + e.Set + ")");
                        UpdateValidate();
                    });
                }
            });
        }

        /// <summary>The preview in the inspector while the pointer is on a search result.</summary>
        void ShowOnHover(GameObject go, string cardName, string set)
        {
            Hover.Attach(go, () => { hoveredName = cardName; int generation = ++previewGeneration;
                CardImages.Instance.Get(cardName, set, tex => {
                    if (root != null && root.gameObject.activeInHierarchy && generation == previewGeneration && hoveredName == cardName)
                    { preview.texture = tex; ShowPreview(true); }
                }); },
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
                        : "<color=#6FDCA8>Outside your commander's colours</color> (" + colours.ToUpperInvariant() +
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

        static void InsetField(TMP_InputField field)
        {
            var face = field.GetComponent<Image>();
            face.color = new Color(.44f, .48f, .54f);
            var placeholder = (TextMeshProUGUI)field.placeholder;
            placeholder.color = Theme.TextDim;
            placeholder.fontStyle = FontStyles.Normal;
        }

        static TextMeshProUGUI FilterLabel(Transform parent, string label, int size)
        {
            var text = Ui.Text(parent, label, size, Theme.Text, TextAlignmentOptions.MidlineLeft);
            text.fontStyle = FontStyles.Bold;
            text.characterSpacing = 0;
            return text;
        }

        void BuildChips(RectTransform panel, RectTransform searchBar)
        {
            RectTransform Row(string name, float top)
            {
                var row = Ui.Rect(panel, name);
                Ui.Anchor(row, 0, 1, 1, 1);
                row.offsetMin = new Vector2(10, -top - 36);
                row.offsetMax = new Vector2(-10, -top);
                Ui.HRow(row, 3, 0);
                return row;
            }
            var first = filterRows[0] = Row("Chips Colours Types", 85);
            Ui.Size(FilterLabel(first, "Color", 17), 58, 34);
            foreach (string c in new[] { "W", "U", "B", "R", "G", "C" })
            {
                string colour = c;
                var name = c == "W" ? "White" : c == "U" ? "Blue" : c == "B" ? "Black" :
                    c == "R" ? "Red" : c == "G" ? "Green" : "Colorless";
                Tooltip.Attach(Chip(first, FilterGlyph(Icons.ManaGlyph(c), Icons.ManaCost("{" + c + "}"), c),
                    () => chipColours.Contains(colour), () => Toggle(chipColours, colour)).GetComponent<Image>(), name);
            }
            Gap(first);
            int typeStart = first.childCount;
            Ui.Size(FilterLabel(first, "Type", 17), 57, 34);
            foreach (string t in new[] { "Creature", "Instant", "Sorcery", "Artifact", "Enchantment", "Planeswalker", "Land", "Battle" })
            {
                string type = t;
                string glyph = Icons.TypeGlyphs[t];
                string fallback = t == "Artifact" ? "Ar" : t == "Battle" ? "Bt" : t.Substring(0, 1);
                string compact = FilterGlyph(glyph, Icons.Mana(glyph), fallback);
                string friendly = t;
                var button = Chip(first, compact, () => chipTypes.Contains(type), () => Toggle(chipTypes, type));
                typeLabels.Add(button, (compact, friendly));
                Tooltip.Attach(button.GetComponent<Image>(), t);
            }
            for (int i = typeStart; i < first.childCount; i++) tailFamilies[0].Add((RectTransform)first.GetChild(i));
            var second = filterRows[1] = Row("Chips Mana Rarity", 126);
            Ui.Size(FilterLabel(second, "Mana", 17), 58, 34);
            for (int mv = 0; mv <= 7; mv++)
            {
                int value = mv;
                string number = mv.ToString();
                string plus = mv == 7 ? "+" : "";
                Chip(second, FilterGlyph(Icons.ManaGlyph(number), Icons.ManaCost("{" + number + "}"), number) + plus, () => chipMv.Contains(value), () => Toggle(chipMv, value), mv < 7 ? 32 : 44);
            }
            Gap(second);
            int rarityStart = second.childCount;
            Ui.Size(FilterLabel(second, "Rarity", 17), 57, 34);
            foreach (var (r, colour) in new[] { ("C", "#D5CDBE"), ("U", "#B9B2A5"), ("R", "#E2C275"), ("M", "#F08A3C") })
            {
                string rarity = r;
                string title = r == "C" ? "Common" : r == "U" ? "Uncommon" : r == "R" ? "Rare" : "Mythic";
                int width = r == "C" ? 88 : r == "U" ? 110 : r == "R" ? 58 : 76;
                Chip(second, "<color=" + colour + ">" + title + "</color>",
                    () => chipRarity.Contains(rarity), () => Toggle(chipRarity, rarity), width);
            }
            for (int i = rarityStart; i < second.childCount; i++) tailFamilies[1].Add((RectTransform)second.GetChild(i));
            filterRows[2] = Row("Empty filter types", 174);
            filterRows[3] = Row("Empty filter rarity", 270);
            filterRows[2].gameObject.SetActive(false);
            filterRows[3].gameObject.SetActive(false);
            sortButton = Ui.Button(searchBar, "Sort: " + SortNames[0], () =>
            {
                sortMode = (sortMode + 1) % SortNames.Length;
                Ui.SetLabel(sortButton, "Sort: " + SortNames[sortMode]);
                SearchSoon(0);
            }, 14, "Sort");
            PopupSurface.Action(sortButton, false);
            Ui.Size(sortButton, 122, 36);
            clearChips = Ui.Button(searchBar, "Clear filters", () =>
            {
                chipColours.Clear(); chipTypes.Clear(); chipMv.Clear(); chipRarity.Clear();
                PaintChips();
                SearchSoon(0);
            }, 16, "Clear Chips");
            PopupSurface.Action(clearChips, false);
            Ui.Size(clearChips, 108, 36);
            clearChips.gameObject.SetActive(false);
        }

        static string FilterGlyph(string glyph, string formatted, string fallback)
        {
            var font = Icons.ManaFont;
            return font != null && !string.IsNullOrEmpty(glyph) && glyph.All(ch => font.HasCharacter(ch, false, true))
                ? "<font=\"Mana\">" + formatted + "</font>" : fallback;
        }

        Button Chip(RectTransform row, string label, Func<bool> on, Action toggle, float width = 32)
        {
            Button b = null;
            b = Ui.Button(row, label, () => { toggle(); PaintChips(); SearchSoon(0); }, 18);
            Ui.Size(b, width, 34);
            var text = b.GetComponentInChildren<TextMeshProUGUI>();
            Ui.Stretch(text.rectTransform, 2, 0, 2, 0);
            // Single mana glyphs can exceed the body-font line metrics: never swallow an
            // entire icon behind TMP ellipsis. The known one-line labels are width bounded.
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            var mark = Ui.Panel(b.transform, "Selected mark", Theme.Hex("#F4D99E"), false).rectTransform;
            Ui.Anchor(mark, 0, 0, 1, 0);
            mark.offsetMin = new Vector2(5, 2);
            mark.offsetMax = new Vector2(-5, 5);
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
            if (expandedFilterLayout)
            {
                int count = chipMv.Count + chipRarity.Count;
                Ui.SetLabel(advancedFilters, (advancedOpen ? "Hide mana & rarity" : "Show mana & rarity") +
                    (count > 0 ? $" ({count} active)" : ""));
            }
            PaintSearchEmptyHint();
        }

        static void PaintChip(Button b, bool on)
        {
            b.GetComponent<Image>().color = on ? Theme.Hex("#695532") : Theme.Hex("#2A3946");
            b.transform.Find("Selected mark").gameObject.SetActive(on);
        }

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

        void PaintSearchEmptyHint()
        {
            if (searchEmptyHint == null || deck == null) return;
            bool empty = deck.Commanders.Count == 0 && deck.Main.Count == 0;
            searchEmptyHint.gameObject.SetActive(!searchHasResults && string.IsNullOrWhiteSpace(searchInput.text) && !ChipsOn);
            if (!searchEmptyHint.gameObject.activeSelf) return;
            searchEmptyHint.text = empty
                ? "Search for a card name, like <b>Sol Ring</b>, or narrow your results with the filters above."
                : "Find a card by name, such as <b>Sol Ring</b>, or filter by color, type, mana or rarity.";
            searchEmptyHint.color = empty ? Theme.Text : Theme.TextDim;
            if (!empty)
            {
                searchEmptyHint.rectTransform.offsetMin = new Vector2(18, -240);
                searchEmptyHint.rectTransform.offsetMax = new Vector2(-18, -180);
            }
        }

        void ShowResults(List<CardInfo> found, Func<CardInfo, bool> canAdd)
        {
            searchHasResults = found.Count > 0;
            PaintSearchEmptyHint();
            Ui.Clear(results);
            foreach (var info in found.Take(60))
            {
                var card = new CardState { id = -1, name = info.name, setCode = info.set, number = info.collector_number, typeLine = info.type_line, manaCost = info.mana_cost };
                var c = info;
                bool addable = canAdd(info);
                var w = CardWidget.Create(results, card, CardHighlight.None, 1.25f, _ => { },
                    _ => { if (addable) AddCard(c); else Status("<color=#6FDCA8>" + c.name + "</color> is outside your commander's colours."); });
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
                bool wroteSleeve = SleeveDirty;
                if (wroteSleeve && !SaveSleeveOnly()) return null;
                if (playmatEdit.Dirty) return SavePlaymatOnly();
                if (wroteSleeve) { Status("Sleeve saved. Deck file unchanged."); return path; }
                if (!savedDeck.IsCurrent(path)) return DeckChangedExternally();
                Status("Already saved.");
                return path;
            }
            if (savedDeck != null && !savedDeck.IsCurrent(path)) return DeckChangedExternally();

            string name = nameInput.text.Trim().Length > 0 ? nameInput.text.Trim() : "New deck";
            bool copy = savedDeck != null && !local;
            string text = copy && !DeckFileEdited ? savedDeck.Text : deck.ToText();
            // Changing names, a new deck, or copying a built-in is never permission
            // to replace an occupied local deck or its cosmetics.
            bool fresh = !local || savedDeck == null || !DeckLibrary.SameTarget(path, name);
            string target = DeckLibrary.SaveEditor(name, text, fresh, savedDeck,
                out string error, out bool existed, out var newRevision);
            if (target == null) { Status("<color=#F87171>" + error + "</color>"); return null; }
            bool renameRequested = local && savedDeck != null && fresh;
            bool equipped = SleeveDirty;
            var sleeves = CommanderDeckSleeve.Local;
            // A just-saved filename may already name a different file. Treat the source
            // as retired only while the exact destination is held against write and delete.
            // Storage without provable identities can save a copy, never remove the source.
            bool canProveDestination = newRevision?.SleeveIdentity != null;
            using var destination = canProveDestination ? sleeves.HoldDestination(target, newRevision) : null;
            if ((canProveDestination && destination == null) ||
                (!canProveDestination && (newRevision == null || !newRevision.IsCurrent(target))))
            {
                Status(renameRequested ? "New file could not be verified; original kept. Reopen the deck."
                    : "Destination could not be verified. Reopen the deck.");
                return null;
            }
            bool renameSupported = renameRequested && savedDeck.SleeveIdentity != null && destination != null;
            bool renamed = renameSupported;
            string intendedSleeve = equipped ? selectedSleeve : renamed && !existed ? savedSleeve : null;
            var sleeveResult = equipped ? sleeves.SaveOnly(target, newRevision, intendedSleeve) :
                sleeves.CarryTo(savedSleeve, target, newRevision, renamed, existed);
            bool sleeveFailed = sleeveResult != CommanderDeckSleeve.Result.Saved;
            // If the preference could not migrate, preserve the original deck and its sleeve.
            // Never retire an old-name file edited or replaced after the initial save check.
            bool retired = renamed && !sleeveFailed && destination.TryRetireSource(path, savedDeck);
            bool keptSource = renameRequested && !retired;
            if (renamed && keptSource && !equipped && intendedSleeve != null && !sleeveFailed)
            {
                // It became a copy. A copy never inherits a pin from a different file.
                intendedSleeve = null;
                sleeveResult = sleeves.SaveOnly(target, newRevision, null);
                sleeveFailed = sleeveResult != CommanderDeckSleeve.Result.Saved;
            }
            renamed = retired;
            bool hasPlaymatEdit = playmatEdit.Dirty;
            DeckMat? intended = hasPlaymatEdit ? playmatEdit.Selected
                : renamed && !existed ? playmatEdit.Saved : null;
            bool savedPlaymat = slots.Saved(path, target, existed, renamed,
                hasPlaymatEdit, playmatEdit.Selected, retiredPlaymats);
            path = target;
            savedDeck = newRevision;
            deck.Name = savedDeck.Name;
            nameInput.text = deck.Name;
            baseline = deck.ToText();
            LoadDeckPlaymat(target, true);
            if (sleeveFailed)
            {
                selectedSleeve = intendedSleeve;
                retrySleeve = true;
                unconfirmedSleeve = sleeveResult == CommanderDeckSleeve.Result.WriteUnconfirmed;
                RefreshSleeve();
            }
            if (!savedPlaymat)
            {
                playmatEdit.RetainAfterFailure(intended);
                RefreshDeckPlaymat();
                Status(sleeveFailed ? "Deck saved; retry playmat and sleeve." : "Deck saved. Playmat not saved; retry Save.");
                UpdateValidate();
                return null; // keep the editor open rather than silently discarding a failed preference write
            }
            if (sleeveFailed)
            {
                string warning = unconfirmedSleeve ? "Sleeve save uncertain; retry Save." : "Sleeve not saved; retry Save.";
                Status((keptSource ? "Copy saved; original kept. " : "Deck saved. ") + warning);
                UpdateValidate();
                return null;
            }
            Status(!keptSource ? "Saved." : !renameSupported
                ? "Copy saved; original kept on this drive."
                : "Copy saved; original could not be retired.");
            UpdateValidate();
            return target;
        }

        bool SaveSleeveOnly()
        {
            var result = CommanderDeckSleeve.Local.SaveOnly(path, savedDeck, selectedSleeve);
            if (result == CommanderDeckSleeve.Result.Saved)
            {
                savedSleeve = selectedSleeve;
                retrySleeve = unconfirmedSleeve = false;
                RefreshSleeve();
                return true;
            }
            retrySleeve = true;
            unconfirmedSleeve = result == CommanderDeckSleeve.Result.WriteUnconfirmed;
            RefreshSleeve();
            if (result == CommanderDeckSleeve.Result.Changed) DeckChangedExternally();
            else if (unconfirmedSleeve) Status("Sleeve disk save uncertain. Keeping the previous look; retry Save.");
            else Status("Sleeve not saved. Reopen the deck or retry Save.");
            return false;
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
        bool Unsaved => deck != null && (playmatEdit.Dirty || SleeveDirty || DeckFileEdited);

        RectTransform leavePopup;

        /// <summary>Back: leave straight away, or first ask "Save changes?" when there are unsaved edits.</summary>
        void TryClose()
        {
            if (!Unsaved) { Close(); return; }
            if (leavePopup != null) UnityEngine.Object.Destroy(leavePopup.gameObject);
            leavePopup = Ui.Stretch(Ui.Panel(root, "Save Changes Popup", new Color(0, 0, 0, 0.7f)).rectTransform);
            Juice.Appear(leavePopup.gameObject);
            var box = PopupSurface.Style(Ui.Panel(leavePopup, "Box", Theme.Panel)).rectTransform;
            Ui.Anchor(box, 0.5f, 0.5f, 0.5f, 0.5f);
            box.sizeDelta = new Vector2(660, 280);
            DeckPopupFrame.Fit(box, new Vector2(660, 280));
            var title = Ui.Text(box, "Save changes?", 32, Theme.Text, TextAlignmentOptions.MidlineLeft, "Title");
            if (Theme.Display != null) title.font = Theme.Display;
            Ui.Anchor(title.rectTransform, 0, 1, 1, 1);
            title.rectTransform.offsetMin = new Vector2(30, -76);
            title.rectTransform.offsetMax = new Vector2(-30, -22);
            var changes = new List<string>(3);
            if (DeckFileEdited) changes.Add("deck list or name");
            if (playmatEdit.Dirty) changes.Add("deck playmat");
            if (SleeveDirty) changes.Add(unconfirmedSleeve ? "unconfirmed sleeve save" : "deck sleeve");
            string change = "Still open: " + string.Join(", ", changes) + ".";
            var msg = Ui.Text(box, change, 21, Theme.TextDim, TextAlignmentOptions.TopLeft, "Message");
            Ui.Anchor(msg.rectTransform, 0, 1, 1, 1);
            msg.rectTransform.offsetMin = new Vector2(30, -184);
            msg.rectTransform.offsetMax = new Vector2(-30, -92);
            var row = Ui.Rect(box, "Buttons");
            Ui.Anchor(row, 0, 0, 1, 0);
            row.offsetMin = new Vector2(30, 24);
            row.offsetMax = new Vector2(-30, 82);
            Ui.HRow(row, 10, 0, TextAnchor.MiddleRight);
            void Dismiss()
            {
                if (leavePopup != null)
                {
                    leavePopup.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(leavePopup.gameObject);
                }
                leavePopup = null;
                if (PersonalPageOpen) RestorePersonalScopeFocus();
            }
            var discard = Ui.Button(row, "Don't save", () => { Dismiss(); Close(); }, 17);
            PopupSurface.Action(discard, false);
            Ui.Size(discard, 140, 52);
            var cancel = Ui.Button(row, "Cancel", Dismiss, 17);
            PopupSurface.Action(cancel, false);
            Ui.Size(cancel, 120, 52);
            leaveCancel = cancel;
            var save = Ui.Button(row, "Save", () =>
            {
                Dismiss();
                if (Save() != null) Close(); // a failed save stays in the editor (the status line says why)
            }, 18);
            PopupSurface.Action(save, true);
            Ui.Size(save, 130, 52);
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
            img.color = checking ? Theme.Steel : legal == true ? Green : legal == false ? Red : Theme.PanelLight;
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
