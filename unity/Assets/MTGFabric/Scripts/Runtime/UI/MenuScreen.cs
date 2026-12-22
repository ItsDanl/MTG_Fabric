using System;
using System.IO;
using MTGFabric.Game;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Engine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Start screen: pick your deck, 1–3 AI opponents and their decks, or import a deck pasted from Moxfield.
    /// Forge validates the decks when the game starts and reports unknown cards in the game.
    /// </summary>
    public sealed partial class MenuScreen
    {
        readonly RectTransform root;
        readonly string repoRoot;
        readonly Action<GameSetup> onStart;
        readonly Action<string, int, string, string, string> onJoin; // host, port, code, deck file, player name
        RectTransform deckChooser;
        readonly PopupNavigation deckPopupNav = new PopupNavigation();
        Button deckChooserBack, libraryImportCancel;
        bool deckPopupWasTyping;
        readonly List<string> allyDecks = new List<string>();
        RectTransform standardPage;
        StandardQuickPlayPage standardQuickPlay;
        internal Func<bool> StandardAvailable;
        internal Func<string, string, (bool accepted, string notice)> StartStandard;
        List<string> decks = new List<string>();    // playable: legal (Forge-checked) or development test decks
        List<string> allDecks = new List<string>(); // every deck file, for the deck editor
        string myDeck;
        readonly List<string> aiDecks = new List<string>();
        RectTransform settingsPage;
        SettingsPage settings;
        TMP_InputField deckSearch;
        TextMeshProUGUI deckCount, emptyDecks;
        Button clearDeckSearch;
        ScrollRect deckScroll;
        readonly List<(GameObject tile, DeckLibrarySearch index)> deckTiles = new List<(GameObject, DeckLibrarySearch)>();
        Action cancelDeckDelete;

        /// <summary>Every frame: lets pages finish background checks (the Settings page's firewall check).</summary>
        public void Tick()
        {
            settings?.Tick();
            bool editorPopup = EditorOwnsPopupInput;
            editor?.Tick(); // P over a card: change its art
            editorPopup |= EditorOwnsPopupInput; // an opened or synchronously closed editor surface owns this frame
            RectTransform overlay = !root.gameObject.activeInHierarchy || editorPopup || PrintingPicker.IsOpen || CardDetails.IsOpen || EscapeMenu.HasKeyboard
                ? null : deckChooser != null ? deckChooser : importPopup != null && importPopup.gameObject.activeSelf ? importPopup : null;
            bool wasTyping = deckPopupWasTyping;
            deckPopupWasTyping = overlay != null && Ui.Typing();
            deckPopupNav.Tick(overlay, overlay != null && overlay == deckChooser ? deckChooserBack : libraryImportCancel);
            if (overlay != null && !deckPopupWasTyping && !wasTyping && UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                if (overlay == deckChooser) { UnityEngine.Object.Destroy(deckChooser.gameObject); deckChooser = null; }
                else importPopup.gameObject.SetActive(false);
            }
            if (overlay == null && !editorPopup && !PrintingPicker.IsOpen && !CardDetails.IsOpen && !EscapeMenu.HasKeyboard) TickPlayNavigation();
            bool update = Engine.Updater.GameNew || Engine.Updater.EngineNew;
            if (updateReady.gameObject.activeSelf != update) updateReady.gameObject.SetActive(update);
            if (personalize != null && UnityEngine.Input.GetKeyDown(KeyCode.Escape)) personalize.Close();
        }

        RectTransform decksPage, tiles, importPopup;
        readonly Dictionary<string, DeckModel> models = new Dictionary<string, DeckModel>();
        readonly Dictionary<string, Button> navButtons = new Dictionary<string, Button>();
        DeckEditor editor;
        bool overlord => mode.Mode == PlayKind.Overlord;
        string difficulty = "Normal";
        TMP_InputField importName, importText;
        TextMeshProUGUI importStatus;

        readonly Transform canvasRoot;

        public MenuScreen(Transform canvas, string repoRoot, Action<GameSetup> onStart, Action<string, int, string, string, string> onJoin)
        {
            this.repoRoot = repoRoot;
            canvasRoot = canvas;
            this.onStart = onStart;
            this.onJoin = onJoin;
            var menu = Ui.Panel(canvas, "Menu", Color.white);
            menu.sprite = Theme.TableSurface();
            root = Ui.Stretch(menu.rectTransform);
            Build();
        }

        /// <summary>From the Esc menu, wherever you are in the menus.</summary>
        public void OpenSettings() => ShowPage(settingsPage);

        public void Show()
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Reload();
            ShowPage(hallPage);
            RefreshRejoinBox();
        }

        /// <summary>Closes the deck editor and the popups (another page or the menu itself is being shown).</summary>
        void CloseOverlays()
        {
            editor?.Hide();
            importPopup?.gameObject.SetActive(false);
            if (deckChooser != null) { UnityEngine.Object.Destroy(deckChooser.gameObject); deckChooser = null; }
        }

        /// <summary>
        /// A menu popup in the menu's look: dimmed page, dark glass box with a gold hairline, the title in the
        /// display face (gold capitals), an optional muted line under it. Returns the box (a column to fill).
        /// </summary>
        RectTransform Popup(string name, string title, string subtitle, float x0, float y0, float x1, float y1, out RectTransform popup)
        {
            popup = Ui.Stretch(Ui.Panel(root, name, new Color(0, 0, 0, 0.78f)).rectTransform);
            Juice.Appear(popup.gameObject);
            var box = PopupSurface.Style(Ui.Panel(popup, "Box", Theme.Panel)).rectTransform;
            Ui.Anchor(box, x0, y0, x1, y1);
            Ui.VCol(box, 12, 28);
            var t = Ui.Text(box, title, 32, Theme.Text, TextAlignmentOptions.MidlineLeft);
            if (Theme.Display != null) t.font = Theme.Display;
            t.fontStyle = FontStyles.Bold;
            Ui.Size(t, -1, 46, -1, 0);
            if (subtitle != null)
                Ui.Size(Ui.Text(box, subtitle, 20, Theme.TextDim, TextAlignmentOptions.MidlineLeft), -1, 52, -1, 0);
            return box;
        }

        public void Hide() => root.gameObject.SetActive(false);
        public bool Visible => root.gameObject.activeSelf;

        // A private local game hides this existing screen, not a new menu. Do not reload decks,
        // reset the selected tab or refresh an unrelated rejoin ticket when returning to it.
        internal bool CanStartLocalGame => root != null && root.gameObject.activeInHierarchy;
        internal void RestoreAfterLocalGame()
        {
            if (root == null) return;
            root.gameObject.SetActive(true);
            if (standardPage != null && standardPage.gameObject.activeSelf)
            {
                standardQuickPlay?.RestoreAfterLocalGame();
                FocusModeControl(standardQuickPlay?.InitialFocus);
            }
        }

        bool OffersStandard() => StartStandard != null && StandardAvailable?.Invoke() == true;

        void OpenStandard()
        {
            if (!hallPage.gameObject.activeInHierarchy) return;
            if (!OffersStandard())
            {
                RefreshHall();
                return;
            }
            if (standardPage == null)
            {
                standardPage = Ui.Stretch(Ui.Rect(root, "Standard Play page"));
                Juice.Appear(standardPage.gameObject, 0.985f);
                var slab = GateSlab(standardPage, "Standard", out standardBack);
                var content = Ui.Stretch(Ui.Rect(slab, "Standard setup"));
                standardBack.transform.SetAsLastSibling();
                standardQuickPlay = new StandardQuickPlayPage(content,
                    () => StandardQuickPlayDeckFiles.Read(DeckLibrary.UserFolder),
                    (human, ai) => standardPage.gameObject.activeInHierarchy && OffersStandard()
                        ? StartStandard(human, ai)
                        : (false, "The local Standard engine is not available."),
                    RecheckStandardBeforeRefresh,
                    (parent, path, w, h, click) => DeckPlate(parent, "Deck", path, w, h, "Change deck", false, click).GetComponent<Button>(),
                    (title, paths, now, picked) => DeckPicker(title, now, null, picked, paths));
            }
            ShowPage(standardPage);
            standardQuickPlay.Show();
            FocusModeControl(standardQuickPlay.InitialFocus);
        }

        bool RecheckStandardBeforeRefresh()
        {
            if (OffersStandard()) return true;
            ShowPage(hallPage);
            return false;
        }

        /// <summary>A chooser over the page (Esc closes it, not the app menu).</summary>
        public bool OverlayOpen => root != null && root.gameObject.activeInHierarchy &&
            (deckChooser != null || personalize != null || (importPopup != null && importPopup.gameObject.activeSelf) || EditorOwnsPopupInput);
        bool EditorOwnsPopupInput => editor != null && (editor.OverlayOpen || editor.PersonalPageOpen);

        void Build()
        {
            BuildHall();
            BuildSetup();
            BuildCampaign();

            // Decks page: tiles + import + new, and the editor
            decksPage = Ui.Rect(root, "Decks page");
            Juice.Appear(decksPage.gameObject, 0.985f);
            Ui.Stretch(decksPage, 300, 0, 20, 0);
            var head = Ui.Rect(decksPage, "Header");
            Ui.Anchor(head, 0, 1, 1, 1);
            head.offsetMin = new Vector2(16, -70);
            head.offsetMax = new Vector2(-16, -14);
            Ui.HRow(head, 12, 0, TextAnchor.MiddleLeft);
            var decksTitle = Ui.Text(head, "DECKS", 30, Theme.Text, TextAlignmentOptions.MidlineLeft);
            if (Theme.Display != null) decksTitle.font = Theme.Display;
            decksTitle.characterSpacing = 10;
            decksTitle.fontStyle = FontStyles.Bold;
            Ui.Size(decksTitle, 150);
            deckSearch = Input(head, "Search by deck, commander or card name", false);
            deckSearch.name = "Deck library search";
            deckSearch.characterLimit = 256;
            deckSearch.richText = false;
            deckSearch.textComponent.fontSize = 18;
            ((TextMeshProUGUI)deckSearch.placeholder).fontSize = 18;
            Ui.Size(deckSearch, 320, -1, 1);
            deckSearch.onValueChanged.AddListener(_ => FilterDeckTiles(true));
            clearDeckSearch = Ui.Button(head, "Clear", () => deckSearch.text = "", 18, "Clear deck search");
            Theme.Ghost(clearDeckSearch);
            Ui.Size(clearDeckSearch, 90);
            deckCount = Ui.Text(head, "", 18, Theme.TextDim, TextAlignmentOptions.Center, "Deck count");
            Ui.Size(deckCount, 120);
            var importDeck = Ui.Button(head, "Import Deck", () => { importStatus.text = ""; importPopup.gameObject.SetActive(true); importPopup.SetAsLastSibling(); }, 18);
            Theme.Ghost(importDeck);
            Ui.Size(importDeck, 230);
            var newDeck = Ui.Primary(Ui.Button(head, "New deck", () => editor.Open(null), 18));
            Ui.Size(newDeck, 160);
            emptyDecks = Ui.Text(decksPage, "", 22, Theme.TextDim, TextAlignmentOptions.Center, "Empty deck library");
            Ui.Stretch(emptyDecks.rectTransform, 16, 16, 16, 84);
            var decksRule = Ui.Panel(decksPage, "Page Rule", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f), false).rectTransform;
            Ui.Anchor(decksRule, 0, 1, 1, 1);
            decksRule.offsetMin = new Vector2(16, -78);
            decksRule.offsetMax = new Vector2(-16, -77);
            tiles = Ui.ScrollList(decksPage, "Tiles", out deckScroll);
            Ui.Stretch((RectTransform)tiles.parent, 16, 16, 16, 84);
            tiles.parent.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(tiles.GetComponent<VerticalLayoutGroup>()); // one layout group per object
            var grid = tiles.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(TileWidth + 20, TileWidth * 1.4f + 70);
            grid.spacing = new Vector2(14, 14);
            BuildImportPopup();
            editor = new DeckEditor(root, () => ForgeServerSettings.CreateDefault(Application.dataPath), () => { Reload(); ShowPage(decksPage); });

            // Settings page: sound, opponent speed, passing, window.
            settingsPage = Ui.Rect(root, "Settings page");
            Juice.Appear(settingsPage.gameObject, 0.985f);
            Ui.Stretch(settingsPage);
            var sheet = Slab(settingsPage, "Sheet");
            sheet.anchorMin = sheet.anchorMax = sheet.pivot = new Vector2(.5f, .5f);
            sheet.anchoredPosition = new Vector2(RailWidth / 2, 0);
            sheet.sizeDelta = new Vector2(1300, SlabHeight);
            settings = new SettingsPage(sheet);
            settings.DevModeChanged += () => { Reload(); RedrawTiles(); }; // dev test decks show only in developer mode

            BuildRail();
            ShowPage(hallPage);
        }

        const float TileWidth = 180;

        DeckModel Model(string file)
        {
            if (!models.TryGetValue(file, out var m)) models[file] = m = DeckModel.Load(file);
            return m;
        }

        /// <summary>
        /// A deck as a card-shaped tile: the commander's card, the deck name on a plate below. The selected one is
        /// lifted with a gold glow.
        /// </summary>
        RectTransform DeckTile(RectTransform parent, string file, bool selected, Action onClick, string name)
        {
            var model = Model(file);
            float w = TileWidth, h = TileWidth * 1.4f;
            var cell = Ui.Rect(parent, name);
            Juice.HoverGrow(cell.gameObject, 1.04f);
            Ui.Size(cell, w + 20, h + 70);
            if (selected) Ui.Glow(Holder(cell, w, h, selected), new Color(0.37f, 0.86f, 0.80f, 0.52f), 12).sprite = Theme.Soft;
            var shadow = Ui.Glow(Holder(cell, w, h, selected), new Color(0, 0, 0, 0.7f), 14, new Vector2(4, -8));
            var frame = Ui.Round(Ui.Panel(cell, "Frame", new Color(0.11f, 0.126f, 0.117f)));
            frame.pixelsPerUnitMultiplier = 2.5f;
            var rt = frame.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(0, TileY(selected));
            shadow.rectTransform.anchoredPosition = rt.anchoredPosition + new Vector2(4, -8);
            frame.gameObject.AddComponent<Mask>();
            var art = Ui.Rect(frame.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform);
            art.raycastTarget = false;
            art.enabled = false;
            var commander = model.Commanders.FirstOrDefault();
            var initial = Ui.Text(frame.transform, model.Name.Substring(0, 1).ToUpperInvariant(), 72, Theme.TextDim, TextAlignmentOptions.Center);
            if (Theme.Display != null) initial.font = Theme.Display;
            Ui.Stretch(initial.rectTransform);
            initial.overflowMode = TextOverflowModes.Overflow;
            if (commander != null)
                CardImages.Instance.Get(commander.Name, commander.Printing, tex =>
                {
                    if (art == null) return;
                    art.texture = tex;
                    art.enabled = true;
                    initial.gameObject.SetActive(false);
                });
            if (!selected) art.color = new Color(0.72f, 0.72f, 0.75f);
            // Forge's verdict: development decks and unchecked or illegal decks say so; legal decks need no tag.
            bool dev = DeckLegality.IsDevDeck(file, repoRoot);
            bool? legal = DeckLegality.IsLegal(file);
            string tag = dev ? "<color=#BDB7A8>DEV TEST DECK</color>"
                : legal == false ? "<color=#F87171>Not legal</color>"
                : legal == null ? "<color=#8A93A6>Checking with Forge…</color>" : $"<color=#80E3D2>{CommanderBracket.Label(CommanderBracket.Estimate(model).level)}</color>";
            var label = Ui.Text(cell, "<b>" + model.Name + "</b>" + NLS + "<size=13><color=#8A93A6>" + (commander?.Name ?? "no commander") + "</color>"
                + (tag.Length > 0 ? NLS + tag : "") + "</size>",
                17, selected ? Theme.Gold : Theme.Text, TextAlignmentOptions.Top, "Label");
            if (legal == true && !dev) Tooltip.Attach(label, CommanderBracket.Estimate(model).reason);
            if (legal == false && !dev)
                Tooltip.Attach(label, "<b>Forge: not a legal Commander deck</b>\n" + string.Join("\n", DeckLegality.Problems(file)));
            label.rectTransform.anchorMin = new Vector2(0, 0.5f);
            label.rectTransform.anchorMax = new Vector2(1, 0.5f);
            label.rectTransform.pivot = new Vector2(0.5f, 1);
            label.rectTransform.sizeDelta = new Vector2(0, 74);
            label.rectTransform.anchoredPosition = new Vector2(0, TileY(false) - h / 2 - 8);
            var hit = cell.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            Ui.Clickable(cell.gameObject, onClick);
            return cell;
        }

        const string NLS = "\n";

        /// <summary>A placeholder rect the size and place of a tile's card (for its glow and shadow).</summary>
        static RectTransform Holder(RectTransform cell, float w, float h, bool selected)
        {
            var rt = Ui.Rect(cell, "Holder");
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(0, TileY(selected));
            return rt;
        }

        /// <summary>A tile's card sits above its label; the selected one is lifted.</summary>
        static float TileY(bool selected) => 30 + (selected ? 14 : 0);

        /// <summary>One tile per deck: commander art, name, card count. Click to edit.</summary>
        void RedrawTiles()
        {
            cancelDeckDelete = null;
            deckTiles.Clear();
            Ui.Clear(tiles);
            foreach (string file in allDecks.Where(d => Preferences.DevMode || !DeckLegality.IsDevDeck(d, repoRoot))) // test decks: developer mode only
            {
                string f = file;
                var tile = DeckTile(tiles, f, false, () => editor.Open(f), "Tile " + DeckLibrary.DisplayName(f));
                deckTiles.Add((tile.gameObject, new DeckLibrarySearch(Model(f))));
                if (f.StartsWith(DeckLibrary.UserFolder))
                {
                    var del = Ui.Button(tile, "", null, 14, "Delete");
                    var rt = (RectTransform)del.transform;
                    rt.anchorMin = rt.anchorMax = new Vector2(1, 1);
                    rt.sizeDelta = new Vector2(30, 30);
                    rt.anchoredPosition = new Vector2(-20, -20);
                    var bin = Ui.Panel(del.transform, "Trash", new Color(0.902f, 0.867f, 0.807f), false);
                    bin.sprite = Theme.Trash;
                    bin.preserveAspect = true;
                    Ui.Stretch(bin.rectTransform, 6, 6, 6, 6);
                    Tooltip.Attach(del.GetComponent<Image>(), "<b>Delete deck</b>");
                    del.onClick.AddListener(() =>
                    {
                        // Two clicks: the first arms the button, the second deletes the file.
                        var t = del.GetComponentInChildren<TextMeshProUGUI>();
                        if (t.text != "Delete?")
                        {
                            cancelDeckDelete?.Invoke();
                            t.text = "Delete?";
                            bin.enabled = false;
                            rt.sizeDelta = new Vector2(80, 30);
                            cancelDeckDelete = () => { t.text = ""; bin.enabled = true; rt.sizeDelta = new Vector2(30, 30); };
                            return;
                        }
                        var forgetSleeve = CommanderDeckSleeve.Local.UponRetirement(f);
                        System.IO.File.Delete(f);
                        forgetSleeve?.Invoke();
                        CommanderDeckBackdrop.Local.Set(f, null);
                        Reload();
                        RedrawTiles();
                    });
                }
            }
            FilterDeckTiles(false); // keep the query and scroll position on return from the editor
        }

        void FilterDeckTiles(bool changed)
        {
            // Reuse the existing tiles; typing must not repeat file hashes, art requests or Forge checks.
            var matches = DeckLibrarySearch.Compile(deckSearch.text);
            int shown = 0;
            if (changed)
            {
                cancelDeckDelete?.Invoke(); // a hidden/revealed tile must not still be armed
                cancelDeckDelete = null;
                deckScroll.StopMovement();
                tiles.anchoredPosition = Vector2.zero;
            }
            foreach (var (tile, index) in deckTiles)
            {
                bool visible = matches(index);
                if (tile.activeSelf != visible) tile.SetActive(visible);
                if (visible) shown++;
            }
            clearDeckSearch.interactable = deckSearch.text.Length != 0;
            deckCount.text = string.IsNullOrWhiteSpace(deckSearch.text)
                ? shown + (shown == 1 ? " deck" : " decks") : shown + " of " + deckTiles.Count;
            emptyDecks.gameObject.SetActive(shown == 0);
            if (shown == 0) emptyDecks.text = deckTiles.Count == 0
                ? "No decks yet. Import a deck or create a new one."
                : "No matching decks. Try another name or clear the search.";
        }

        void BuildImportPopup()
        {
            var box = Popup("Import popup", "Import Deck",
                "Paste a deck list to review it. Import saves it to your library and can replace a deck with the same name.", 0.26f, 0.14f, 0.74f, 0.86f, out importPopup);
            DeckPopupFrame.Fit(box, new Vector2(900, 715));
            importName = Input(box, "Deck name", false);
            Ui.Size(importName.GetComponent<RectTransform>(), -1, 40, -1, 0);
            importText = DeckPasteControl.Build(box, "Paste or type a deck list", out importStatus);
            var row = Ui.Rect(box, "Buttons");
            Ui.Size(row, -1, 48, -1, 0);
            Ui.HRow(row, 10, 0, TextAnchor.MiddleRight);
            var cancelImport = Ui.Button(row, "Cancel", () => importPopup.gameObject.SetActive(false), 18);
            libraryImportCancel = cancelImport;
            PopupSurface.Action(cancelImport, false);
            Ui.Size(cancelImport, 160);
            var save = Ui.Button(row, "Import", SaveImport, 20);
            PopupSurface.Action(save, true);
            Ui.Size(save, 200);
            importPopup.gameObject.SetActive(false);
        }

        static RectTransform Row(RectTransform column, float top)
        {
            var row = Ui.Rect(column, "Row");
            Ui.Anchor(row, 0, 1, 1, 1);
            row.offsetMin = new Vector2(8, -top - 48);
            row.offsetMax = new Vector2(-8, -top);
            Ui.HRow(row, 8, 0, TextAnchor.MiddleLeft, true);
            return row;
        }

        /// <summary>One segment of a choice row (the menu's chip style; also used by the Settings page).</summary>
        internal static void Choice(RectTransform row, string label, bool selected, Action onClick, string tip = null, bool encounter = false, string controlName = null)
        {
            var b = Ui.Button(row, label, () => onClick(), encounter ? 24 : 18, controlName ?? "Button " + label);
            if (tip != null) Tooltip.Attach(b.GetComponent<Image>(), tip);
            Craft.Chosen(b, selected);
            Ui.GetOrAdd<ChosenMark>(b.gameObject).On = selected;
        }

        static RectTransform Column(RectTransform page, string title, float x0, float x1)
        {
            var panel = Ui.Panel(page, title, Theme.Panel).rectTransform;
            Ui.Anchor(panel, x0, 0.13f, x1, 0.96f);
            var t = Ui.Text(panel, title, 20, Theme.Text);
            t.rectTransform.anchorMin = new Vector2(0, 1);
            t.rectTransform.anchorMax = new Vector2(1, 1);
            t.rectTransform.offsetMin = new Vector2(12, -40);
            t.rectTransform.offsetMax = new Vector2(-12, -8);
            t.fontStyle = FontStyles.Bold;
            return panel;
        }

        public static TMP_InputField Input(Transform parent, string placeholder, bool multiline)
        {
            var go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
            go.transform.SetParent(parent, false);
            var input = go.GetComponent<TMP_InputField>();
            input.lineType = multiline ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
            if (multiline) input.scrollSensitivity = 6; // lines per wheel notch (Unity's 1: a pasted deck took ages)
            input.textComponent.alignment = multiline ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;
            input.textComponent.fontSize = 14;
            var ph = (TextMeshProUGUI)input.placeholder;
            ph.text = placeholder;
            ph.fontSize = 14;
            ph.alignment = input.textComponent.alignment;
            Craft.Field(input);
            input.selectionColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.35f);
            return input;
        }

        void Reload()
        {
            allDecks = DeckLibrary.List(repoRoot);
            // Developer test decks only in developer mode (the Overlord still finds its own deck in allDecks).
            decks = allDecks.Where(d => DeckLegality.Playable(d, repoRoot) && (Preferences.DevMode || !DeckLegality.IsDevDeck(d, repoRoot))).ToList();
            models.Clear(); // decks may have been edited or imported
            // Decks Forge hasn't judged yet (new, imported or edited) are checked in the background, then appear.
            DeckLegality.CheckUnchecked(allDecks.Where(d => !DeckLegality.IsDevDeck(d, repoRoot)),
                ForgeServerSettings.CreateDefault(Application.dataPath), () =>
                {
                    if (root == null || !root.gameObject.activeInHierarchy) return;
                    Reload();
                    if (decksPage.gameObject.activeSelf) RedrawTiles();
                });
            if (myDeck == null) myDeck = PlayerPrefs.GetString("MyDeck", null); // the deck you played last time
            if (myDeck == null || !decks.Contains(myDeck)) myDeck = decks.FirstOrDefault();
            if (aiDecks.Count == 0) SetOpponents(1);
            for (int i = 0; i < aiDecks.Count; i++) if (!decks.Contains(aiDecks[i])) aiDecks[i] = Pick(i + 1);
            for (int i = 0; i < allyDecks.Count; i++) if (!decks.Contains(allyDecks[i])) allyDecks[i] = Pick(i + 1);
            Redraw();
        }

        string Pick(int offset) => decks.Count == 0 ? null : decks[(decks.IndexOf(myDeck) + offset + decks.Count) % decks.Count];

        /// <summary>Number of AI decks: opponents (Commander), or the boss plus allies (Overlord).</summary>
        void SetOpponents(int n)
        {
            while (aiDecks.Count > n) aiDecks.RemoveAt(aiDecks.Count - 1);
            while (aiDecks.Count < n) aiDecks.Add(Pick(aiDecks.Count + 1));
            Redraw();
        }

        void Redraw()
        {
            if (setupBody == null) return;
            DrawSetup();
        }

        /// <summary>The Overlord's deck: always the three-commander Overlord deck (a developer deck, so it is found among
        /// all decks, shown or not).</summary>
        string BossDeck => allDecks.FirstOrDefault(d => DeckLibrary.DisplayName(d) == "eldrazi-overlord") ?? Pick(1);

        void SetAllies(int n)
        {
            while (allyDecks.Count > n) allyDecks.RemoveAt(allyDecks.Count - 1);
            while (allyDecks.Count < n) allyDecks.Add(Pick(allyDecks.Count + 1));
        }

        // ---- Choosing decks: yours (after the big button) and a computer seat's ----

        /// <summary>
        /// Which of your decks to bring: every deck as a tile (the last one you played is chosen), then the button
        /// that starts (PLAY, HOST, JOIN, TEST). Back closes it. No decks yet: a way to the Decks page.
        /// </summary>
        void ChooseDeck(string go, Action then)
        {
            DeckPicker("Choose your deck", myDeck, go, d => { myDeck = d; PlayerPrefs.SetString("MyDeck", d); Redraw(); then(); });
        }

        /// <summary>A computer seat's deck: click a tile and it's chosen.</summary>
        void ChooseSeatDeck(string seat, string current, Action<string> set)
        {
            DeckPicker(seat == "Your" ? "Choose your deck" : "Choose a deck for " + seat, current, null, set);
        }

        /// <summary>A deck's last line in the chooser: its strength, or why it can't be used as it is.</summary>
        void DeckNote(Image plate, string file)
        {
            var hover = plate.GetComponent<SeatHover>();
            hover.NoteAnswers = false;
            bool? legal = DeckLegality.IsLegal(file);
            bool dev = DeckLegality.IsDevDeck(file, repoRoot);
            var strength = CommanderBracket.Estimate(Model(file));
            hover.Note.text = dev ? "Test deck" : legal == false ? "Not legal" : legal == null ? "Checking…" : CommanderBracket.Label(strength.level);
            hover.Note.color = !dev && legal == false ? Flat.Problem : Flat.Dim;
            if (dev || legal == null) return;
            Tooltip.Attach(plate, legal == true ? strength.reason : "<b>Forge: not a legal Commander deck</b>\n" + string.Join("\n", DeckLegality.Problems(file)));
        }

        /// <param name="go">The confirm button's label; null = a click on a tile chooses at once.</param>
        /// <param name="only">A Standard game offers just these; no Commander rules are told about them. Null = every deck.</param>
        void DeckPicker(string title, string current, string go, Action<string> chosen, IReadOnlyList<string> only = null)
        {
            IReadOnlyList<string> offered = only ?? decks;
            if (deckChooser != null) UnityEngine.Object.Destroy(deckChooser.gameObject);
            var dim = Ui.Panel(root, "Deck chooser", new Color(0.01f, 0.013f, 0.012f, 0.94f));
            deckChooser = Ui.Stretch(dim.rectTransform);
            Juice.Appear(deckChooser.gameObject, 0.97f);
            var sheet = Slab(deckChooser, "Deck gallery");
            sheet.anchorMin = sheet.anchorMax = sheet.pivot = new Vector2(.5f, .5f);
            const float width = 1500, plate = 337, gap = 18;
            sheet.sizeDelta = new Vector2(width, SlabHeight);
            Head(sheet, title, 46, Pad, 34, width - 2 * Pad, 64, "Title");
            Flat.Rule(sheet, 118, SlabWidth - 2 * Pad);
            System.Action close = () => { if (deckChooser != null) UnityEngine.Object.Destroy(deckChooser.gameObject); deckChooser = null; };
            string selected = current != null && offered.Contains(current) ? current : only != null ? null : offered.FirstOrDefault();

            var gridHolder = Ui.ScrollList(sheet, "Decks", out var scroll);
            Put(scroll, Pad, 152, width - 2 * Pad + 24, SlabHeight - 152 - 134); // the bar stands in the margin
            UnityEngine.Object.DestroyImmediate(gridHolder.GetComponent<VerticalLayoutGroup>());
            var grid = gridHolder.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(plate, 318);
            grid.spacing = new Vector2(gap, gap);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;

            var back = Flat.Quiet(sheet, "Back", () => close(), "Deck chooser: back");
            deckChooserBack = back;
            Put(back, Pad, SlabHeight - 100, 150, 60);
            Button confirm = null;
            if (go != null)
            {
                confirm = Flat.Main(sheet, go, () => { if (selected == null) return; close(); chosen(selected); }, "Deck chooser: " + go);
                confirm.GetComponentInChildren<TextMeshProUGUI>().fontSize = 32;
                Put(confirm, width - Pad - 320, SlabHeight - 110, 320, 76);
            }

            void Fill()
            {
                // A selected grid tile is rebuilt immediately. Preserve keyboard focus on that tile,
                // rather than allowing the next keystroke to activate the footer.
                var es = UnityEngine.EventSystems.EventSystem.current;
                bool restoreTile = es != null && es.currentSelectedGameObject != null &&
                    es.currentSelectedGameObject.transform.IsChildOf(gridHolder);
                Button selectedButton = null;
                Ui.Clear(gridHolder);
                foreach (string d in offered.OrderBy(d => only != null ? Model(d).Commanders.Count : DeckLegality.IsDevDeck(d, repoRoot) ? 1 : 0)) // yours first; for Standard the decks without a commander
                {
                    string deck = d;
                    var tile = DeckPlate(gridHolder, "Choose " + DeckLibrary.DisplayName(d), d, plate, 318, "", d == selected, () =>
                    {
                        if (go == null || deck == selected) { close(); chosen(deck); return; } // a seat, or a second click: chosen at once
                        selected = deck;
                        Fill();
                    });
                    if (only == null) DeckNote(tile, d);
                    if (d == selected) selectedButton = tile.GetComponent<Button>();
                }
                if (restoreTile && selectedButton != null) es.SetSelectedGameObject(selectedButton.gameObject);
                if (confirm != null) Craft.SetUsable(confirm, selected != null);
            }
            Fill();
            if (offered.Count == 0)
            {
                var none = Ui.Button(sheet, "No decks yet. Import or build one on the Decks page", () => { close(); ShowPage(decksPage); }, 20, "No decks");
                Theme.Ghost(none);
                var rt = (RectTransform)none.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(640, 70);
            }
        }

        void SaveImport()
        {
            // Saved in our own format, so Forge and the editor read the same thing whatever Moxfield export was pasted.
            var parsed = DeckModel.Parse(importName.text, importText.text);
            string error = null;
            if (parsed.Main.Count + parsed.Commanders.Count == 0) error = "No cards found. Paste the list Moxfield exports.";
            bool guessed = parsed.ApplyCommanderImportFallback();
            string path = error == null ? DeckLibrary.SaveImport(importName.text, parsed.ToText(), out error,
                CommanderDeckSleeve.Local.UponRetirement) : null;
            if (path == null) { importStatus.text = "<color=#F87171>" + error + "</color>"; return; }
            CommanderDeckBackdrop.Local.Set(path, null); // a replacement import is a new deck, not a rename
            importStatus.text = "";
            myDeck = path;
            importText.text = "";
            importPopup.gameObject.SetActive(false);
            Reload();
            RedrawTiles();
            editor.Open(path, check: true, note: guessed ? "Commander: " + parsed.Commanders[0].Name + " (first card). Change it with the crowns." : null);
        }

        void Start()
        {
            if (!mode.IsTable || mode.WithFriends || !playPage.gameObject.activeInHierarchy) return;
            if (string.IsNullOrEmpty(myDeck) || !File.Exists(myDeck))
            {
                Reload();
                ChooseDeck("PLAY", Start);
                return;
            }
            PlayerPrefs.SetString("MyDeck", myDeck);
            if (overlord)
            {
                if (BossDeck == null || allyDecks.Any(d => d == null)) return;
                onStart(GameSetup.Overlord(myDeck, allyDecks, BossDeck, difficulty));
            }
            else
            {
                if (aiDecks.Any(d => d == null)) return;
                onStart(GameSetup.Commander(myDeck, aiDecks));
            }
        }

        /// <summary>Test table: you and one AI with developer tools on, from the chosen board (or an empty table).</summary>
        void StartTest()
        {
            if (myDeck == null) return;
            onStart(GameSetup.TestTable(myDeck, Pick(1), board));
        }

        /// <summary>The saved boards: content/devtests/*.txt, then your own saves (devtests/saved), newest first.</summary>
        void DrawBoards()
        {
            Ui.Clear(boardList);
            BoardRow(null, "Empty table", "Your deck against one AI. Add cards with the tools (F2).");
            string folder = Path.Combine(repoRoot, "content", "devtests");
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.txt").OrderBy(f => f).ToList() : new List<string>();
            string saved = Path.Combine(folder, "saved");
            if (Directory.Exists(saved)) files.AddRange(Directory.GetFiles(saved, "*.txt").OrderByDescending(f => f));
            foreach (string f in files)
            {
                BoardInfo(f, out string name, out string about);
                BoardRow(f, name, about);
            }
        }

        void BoardRow(string file, string name, string about)
        {
            bool selected = board == file;
            var b = Ui.Button(boardList, "", () => { board = file; DrawBoards(); }, 22, "Board " + name);
            Craft.Chosen(b, selected);
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            t.text = "<b>" + name + "</b>" + (string.IsNullOrEmpty(about) ? "" : "\n<size=18><color=" + (selected ? "#3A342A" : "#D6CEBF") + ">" + about + "</color></size>");
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.rectTransform.offsetMin = new Vector2(16, 0);
            Ui.Size(b, -1, string.IsNullOrEmpty(about) ? 52 : 76);
        }

        /// <summary>Name: / Description: from the board's [metadata] block; the file name otherwise.</summary>
        static void BoardInfo(string file, out string name, out string about)
        {
            name = Path.GetFileNameWithoutExtension(file).Replace('-', ' ');
            about = "";
            foreach (string line in File.ReadLines(file))
            {
                if (line.StartsWith("[state]", StringComparison.OrdinalIgnoreCase)) break;
                if (line.StartsWith("Name:")) name = line.Substring(5).Trim();
                else if (line.StartsWith("Description:")) about = line.Substring(12).Trim();
            }
        }

        /// <summary>Hosts an online game: you, your friends (their decks come with them) and AI players.</summary>
        void Host()
        {
            if (!mode.IsTable || !mode.WithFriends || !playPage.gameObject.activeInHierarchy) return;
            if (myDeck == null) { ShowPage(decksPage); return; } // a table needs a deck: this is where they come from
            var ai = Enumerable.Range(1, mode.OnlineAiSeats).Select(Pick).Where(d => d != null).ToList();
            if (overlord)
            {
                onStart(GameSetup.Overlord(myDeck, ai, BossDeck, difficulty, mode.OnlineFriendSeats));
            }
            else onStart(GameSetup.Commander(myDeck, ai, mode.OnlineFriendSeats));
        }

        /// <summary>Set by the app: shows who sent this invite link (or code), with a button to join. Returns what is wrong with it, or null.</summary>
        public Func<string, string> OpenInvite;

        /// <summary>Shows the invite that was pasted.</summary>
        void Join()
        {
            if (!mode.WithFriends || !playPage.gameObject.activeInHierarchy) return;
            string error = OpenInvite?.Invoke(inviteField.text);
            joinStatus.text = error ?? "";
        }

        // ---- Play page pieces ----

        /// <summary>Tooltip text: a bold name, then one short line on what it does.</summary>
        static string Tip(string title, string body) => "<b>" + title + "</b>\n<color=#D6CEBF>" + body + "</color>";

        /// <summary>What a difficulty actually changes: the boss emblems it starts with.</summary>
        static string TipDifficulty(string level)
        {
            var emblems = GameSetup.OverlordDifficulties.TryGetValue(level, out var e) ? e : new string[0];
            return Tip(level, emblems.Length == 0
                ? "The Overlord starts with no emblems."
                : "The Overlord starts with: " + string.Join(", ", emblems.Select(x => x.Replace("Boss Emblem - ", ""))) + ".");
        }

    }
}
