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
        Button deckChooserBack;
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
        DeckLibraryPage deckLibrary;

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
            deckPopupNav.Tick(overlay, overlay != null && overlay == deckChooser ? deckChooserBack : importBox?.Cancel);
            if (overlay != null && !deckPopupWasTyping && !wasTyping && UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                if (overlay == deckChooser) { UnityEngine.Object.Destroy(deckChooser.gameObject); deckChooser = null; }
                else CloseImport();
            }
            if (overlay == null && !editorPopup && !PrintingPicker.IsOpen && !CardDetails.IsOpen && !EscapeMenu.HasKeyboard) TickPlayNavigation();
            bool update = Engine.Updater.GameNew || Engine.Updater.EngineNew;
            if (updateReady.gameObject.activeSelf != update) updateReady.gameObject.SetActive(update);
            if (personalize != null)
            {
                bool typing = Ui.Typing();
                if (!typing && !personalizeWasTyping && !EscapeMenu.HasKeyboard && UnityEngine.Input.GetKeyDown(KeyCode.Escape)) personalize.Close();
                personalizeWasTyping = typing; // the first Esc only leaves the text field
            }
        }

        RectTransform decksPage, importPopup;
        readonly Dictionary<string, DeckModel> models = new Dictionary<string, DeckModel>();
        readonly Dictionary<string, Button> navButtons = new Dictionary<string, Button>();
        DeckEditor editor;
        bool overlord => mode.Mode == PlayKind.Overlord;
        string difficulty = "Normal";
        DeckImportBox importBox;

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

        /// <summary>A deck is open in the editor: going to another page would drop its unsaved changes.</summary>
        public bool EditingDeck => editor != null && editor.IsOpen;
        public bool HasUnsavedDeck => editor != null && editor.HasUnsavedChanges;

        /// <summary>From the Esc menu, on any menu page but the deck editor.</summary>
        public void OpenSettings() => ShowPage(settingsPage);

        public void Show()
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Reload();
            ShowPage(startPage);
            RefreshRejoinBox();
        }

        /// <summary>Closes the deck editor and the popups (another page or the menu itself is being shown).</summary>
        void CloseOverlays()
        {
            editor?.Hide();
            personalize?.Close();
            CloseImport();
            if (deckChooser != null) { UnityEngine.Object.Destroy(deckChooser.gameObject); deckChooser = null; }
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
                    (title, paths, now, picked) => DeckPicker(title, now, null, picked, paths),
                    () => { ShowPage(decksPage); OpenImport(); });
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
            Ui.Stretch(decksPage, 281, 0, 0, 0);
            deckLibrary = new DeckLibraryPage(decksPage, Model, file => editor.Open(file), OpenImport,
                file => file.StartsWith(DeckLibrary.UserFolder), DeleteDeck, file => DeckLegality.IsDevDeck(file, repoRoot));
            editor = new DeckEditor(root, () => ForgeServerSettings.CreateDefault(Application.dataPath), () => { Reload(); ShowPage(decksPage); RedrawTiles(editor.OpenedFile); });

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
            ShowPage(startPage);
        }

        DeckModel Model(string file)
        {
            if (!models.TryGetValue(file, out var m)) models[file] = m = DeckModel.Load(file);
            return m;
        }


        /// <summary>The deck library, freshly read. Test decks show only in developer mode.</summary>
        void RedrawTiles(string choose = null) =>
            deckLibrary.Show(allDecks.Where(d => Preferences.DevMode || !DeckLegality.IsDevDeck(d, repoRoot)), choose);

        void DeleteDeck(string file)
        {
            var forgetSleeve = CommanderDeckSleeve.Local.UponRetirement(file);
            File.Delete(file);
            forgetSleeve?.Invoke();
            CommanderDeckBackdrop.Local.Set(file, null);
            Reload();
            RedrawTiles();
        }

        void OpenImport()
        {
            CloseImport();
            importBox = new DeckImportBox(root, FreeName, CloseImport, ("Import", "Button Import", true, SaveImport));
            importPopup = importBox.Root;
        }

        static bool HasDeck(string name) => DeckLibrary.List(null).Any(f => f.StartsWith(DeckLibrary.UserFolder) && DeckLibrary.SameTarget(f, name));

        static string FreeName(string name)
        {
            string free = name;
            for (int i = 2; HasDeck(free); i++) free = name + " " + i;
            return free;
        }

        string importReplaces;

        void CloseImport()
        {
            if (importPopup != null) UnityEngine.Object.Destroy(importPopup.gameObject);
            importPopup = null;
            importReplaces = null;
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
            if (Theme.Body != null) input.fontAsset = Theme.Body; // the game's own face, not Unity's default
            input.textComponent.fontSize = 14;
            var ph = (TextMeshProUGUI)input.placeholder;
            if (Theme.Body != null) ph.font = Theme.Body;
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
            string name = importBox.Name.text.Trim();
            var parsed = importBox.Read(name, out bool guessed);
            string error = null;
            if (parsed.Main.Count + parsed.Commanders.Count == 0) error = "No cards found";
            else if (name.Length == 0) name = parsed.Name = FreeName(CardData.Front((parsed.Commanders.FirstOrDefault() ?? parsed.Main[0]).Name));
            else if (HasDeck(name) && importReplaces != name)
            {
                importReplaces = name; // the next click means it
                error = "You already have \"" + name + "\". Import again to replace it.";
            }
            string path = error == null ? DeckLibrary.SaveImport(name, parsed.ToText(), out error,
                CommanderDeckSleeve.Local.UponRetirement) : null;
            if (path == null) { importBox.Problem(error); return; }
            CommanderDeckBackdrop.Local.Set(path, null); // a replacement import is a new deck, not a rename
            myDeck = path;
            CloseImport();
            Reload();
            RedrawTiles(path);
            editor.Open(path, check: true, note: guessed ? CardData.Front(parsed.Commanders[0].Name) + " leads this deck." : null);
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
            if (!mode.WithFriends || !hallPage.gameObject.activeInHierarchy) return;
            JoinProblem(OpenInvite?.Invoke(inviteField.text) ?? "");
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
