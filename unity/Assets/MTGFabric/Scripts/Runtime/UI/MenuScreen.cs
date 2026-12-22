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
        TextMeshProUGUI modeLine;
        RectTransform overlordPane, bossSeat, alliesRow, allies, deckChooser;
        readonly PopupNavigation deckPopupNav = new PopupNavigation();
        Button deckChooserBack, libraryImportCancel;
        bool deckPopupWasTyping;
        readonly List<string> allyDecks = new List<string>();
        RectTransform testPane, boardList;
        string board; // Test table: the chosen board file (null = an empty table)
        RectTransform aiPane, onlinePane, hostFriendsRow, hostAiRow, hostDifficultyRow;
        TextMeshProUGUI soloEncounterSummary, onlineHostSummary, onlineJoinLabel;
        RectTransform standardPage;
        StandardQuickPlayPage standardQuickPlay;
        internal Func<bool> StandardAvailable;
        internal Func<string, string, (bool accepted, string notice)> StartStandard;
        TMP_InputField inviteField, nameField;
        TextMeshProUGUI joinStatus;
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
            if (personalize != null && !EscapeMenu.HasKeyboard)
            {
                bool typing = Ui.Typing();
                if (!typing && !personalizeWasTyping && UnityEngine.Input.GetKeyDown(KeyCode.Escape)) personalize.Close();
                personalizeWasTyping = typing; // the first Esc only leaves the text field
            }
            else if (overlay == null && !editorPopup && !PrintingPicker.IsOpen && !CardDetails.IsOpen && !EscapeMenu.HasKeyboard) TickPlayNavigation();
            // A gold dot on Settings while an update is waiting.
            bool update = Engine.Updater.GameNew || Engine.Updater.EngineNew;
            if (update != settingsDot && navButtons.TryGetValue("Settings", out var nav))
            {
                settingsDot = update;
                var label = nav.GetComponentInChildren<TextMeshProUGUI>();
                label.text = label.text.Replace("  <color=#6FDCA8>●</color>", "") + (update ? "  <color=#6FDCA8>●</color>" : "");
            }
        }

        bool settingsDot;
        PersonalizeScreen personalize; // over the whole menu while it's open
        bool personalizeWasTyping;
        RectTransform opponents, countRow, difficultyRow, playPage, decksPage, tiles, importPopup;
        RawImage backdrop;
        bool useCommanderArt;
        readonly Dictionary<string, DeckModel> models = new Dictionary<string, DeckModel>();
        readonly Dictionary<string, Button> navButtons = new Dictionary<string, Button>();
        DeckEditor editor;
        bool overlord => mode.Mode == PlayKind.Overlord;
        string difficulty = "Normal";
        TMP_InputField importName, importText;
        TextMeshProUGUI importStatus;

        readonly Transform canvasRoot;
        RectTransform campaignDifficultyRow;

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

        public void Show()
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Reload();
            ShowPage(audienceHub); // start with who is playing
            RefreshRejoinBox();
        }

        // ------------------------------------------------------------------
        //  Rejoin: a game you left (or that a crash closed) is still going
        // ------------------------------------------------------------------

        /// <summary>Set by the app: the game you can rejoin (the saved seat), or null.</summary>
        public Func<RejoinTicket> SavedGame;
        /// <summary>Set by the app: take the saved seat back.</summary>
        public Action Rejoin;
        /// <summary>Set by the app: give the saved game up (a game this PC runs is stopped).</summary>
        public Action ForgetGame;
        RectTransform rejoinBox;
        TextMeshProUGUI rejoinLine;
        Button forgetButton;

        /// <summary>Under the navigation: "GAME IN PROGRESS", what it is, REJOIN, and Forget (asks once).</summary>
        void BuildRejoinBox(RectTransform rail)
        {
            rejoinBox = Ui.Round(Ui.Panel(rail, "Rejoin", new Color(0.063f, 0.071f, 0.067f, 0.9f))).rectTransform;
            Ui.Anchor(rejoinBox, 0, 0.1f, 1, 0.38f, 24);
            var hairline = rejoinBox.gameObject.AddComponent<Outline>();
            hairline.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f);
            hairline.effectDistance = new Vector2(1, -1);
            Ui.VCol(rejoinBox, 8, 14);
            var head = Ui.Text(rejoinBox, "GAME IN PROGRESS", 14, Theme.Gold, TextAlignmentOptions.Center);
            head.characterSpacing = 6;
            Ui.Size(head, -1, 22, -1, 0);
            rejoinLine = Ui.Text(rejoinBox, "", 14, Theme.TextDim, TextAlignmentOptions.Center, "What");
            Ui.Size(rejoinLine, -1, 40, -1, 0);
            var rejoin = Ui.Primary(Ui.Button(rejoinBox, "REJOIN", () => Rejoin?.Invoke(), 20, "Rejoin game"));
            Ui.Size(rejoin, -1, 48, -1, 0);
            forgetButton = Ui.Button(rejoinBox, "Forget it", () =>
            {
                // The first click asks (the game you left ends for you), the second forgets it.
                if (forgetButton.GetComponentInChildren<TextMeshProUGUI>().text != "Really forget it?")
                {
                    Ui.SetLabel(forgetButton, "Really forget it?");
                    return;
                }
                ForgetGame?.Invoke();
                RefreshRejoinBox();
            }, 14, "Forget game");
            Ui.Size(forgetButton, -1, 34, -1, 0);
            var note = Ui.Text(rejoinBox, "Starting another game ends this one for you.", 12, Theme.TextDim, TextAlignmentOptions.Center, "Note");
            Ui.Size(note, -1, 32, -1, 0);
            rejoinBox.gameObject.SetActive(false);
        }

        /// <summary>Shows the box while there is a saved game to rejoin.</summary>
        public void RefreshRejoinBox()
        {
            if (rejoinBox == null) return;
            var saved = SavedGame?.Invoke();
            rejoinBox.gameObject.SetActive(saved != null);
            if (saved == null) return;
            rejoinLine.text = saved.Describe() + (saved.LocalEngine ? "\non this PC" : "\nat a friend's");
            Ui.SetLabel(forgetButton, "Forget it");
        }

        /// <summary>Closes the deck editor and the popups (another page or the menu itself is being shown).</summary>
        void CloseOverlays()
        {
            editor?.Hide();
            personalize?.Close();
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
            if (!modeHub.gameObject.activeInHierarchy) return;
            if (!OffersStandard())
            {
                RefreshModeHub();
                return;
            }
            if (standardPage == null)
            {
                standardPage = Ui.Stretch(Ui.Rect(root, "Standard Play page"), 320, 0, 40, 0);
                standardBack = AddModeBack(standardPage);
                var content = Ui.Anchor(Ui.Rect(standardPage, "Standard setup"), 0, 0, 1, .875f);
                standardQuickPlay = new StandardQuickPlayPage(content,
                    () => StandardQuickPlayDeckFiles.Read(DeckLibrary.UserFolder),
                    (human, ai) => standardPage.gameObject.activeInHierarchy && OffersStandard()
                        ? StartStandard(human, ai)
                        : (false, "The local Standard engine is not available."),
                    RecheckStandardBeforeRefresh);
            }
            ShowPage(standardPage);
            standardQuickPlay.Show();
            FocusModeControl(standardQuickPlay.InitialFocus);
        }

        bool RecheckStandardBeforeRefresh()
        {
            if (OffersStandard()) return true;
            ShowPage(modeHub);
            return false;
        }

        /// <summary>A chooser over the page (Esc closes it, not the app menu).</summary>
        public bool OverlayOpen => root != null && root.gameObject.activeInHierarchy &&
            (personalize != null || deckChooser != null || (importPopup != null && importPopup.gameObject.activeSelf) || EditorOwnsPopupInput);
        bool EditorOwnsPopupInput => editor != null && (editor.OverlayOpen || editor.PersonalPageOpen);

        static Sprite leftShade;

        /// <summary>Obsidian at the left edge (behind the navigation) falling off to clear by the middle of the screen.</summary>
        static Sprite LeftShade()
        {
            if (leftShade != null) return leftShade;
            const int w = 256;
            var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < w; x++)
            {
                float u = x / (w - 1f), a = Mathf.Lerp(0.85f, 0.5f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.12f, 0.62f, u))); // enough for text on the sunlit side
                tex.SetPixel(x, 0, new Color(0.02f, 0.03f, 0.025f, a));
            }
            tex.Apply(false, true);
            return leftShade = Sprite.Create(tex, new Rect(0, 0, w, 1), Vector2.one * .5f);
        }

        void Build()
        {
            // Backdrop (ECLIPSE): the sunlit eclipse hall (Resources/UI/EclipseHome, replaceable). Its dark left carries
            // the navigation; a shade falls from the left so the menu reads, and the sunlit right stays clear.
            backdrop = Ui.Rect(root, "Backdrop").gameObject.AddComponent<RawImage>();
            Ui.Stretch(backdrop.rectTransform);
            backdrop.raycastTarget = false;
            backdrop.texture = Resources.Load<Texture2D>("UI/EclipseHome");
            backdrop.enabled = backdrop.texture != null;
            var shade = Ui.Panel(root, "Shade", Color.white, false);
            shade.sprite = backdrop.enabled ? LeftShade() : Theme.TableSurface();
            shade.color = new Color(1, 1, 1, backdrop.enabled ? 1 : 0.78f);
            Ui.Stretch(shade.rectTransform);
            useCommanderArt = !backdrop.enabled;
            if (useCommanderArt) backdrop.gameObject.AddComponent<KenBurns>();
            else
            {
                var fit = backdrop.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectRatio = (float)backdrop.texture.width / backdrop.texture.height;
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            }
            Ui.Stretch(Ui.Rect(root, "Motes")).gameObject.AddComponent<Motes>();

            // Navigation rail: obsidian glass over the hall's dark left, the name in carved ivory capitals.
            var rail = Ui.Panel(root, "Nav", new Color(0.047f, 0.053f, 0.05f, 0.62f)).rectTransform;
            Ui.Anchor(rail, 0, 0, 0, 1);
            rail.offsetMax = new Vector2(280, 0);
            var divider = Ui.Panel(rail, "Divider", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f), false).rectTransform;
            Ui.Anchor(divider, 1, 0, 1, 1);
            divider.sizeDelta = new Vector2(1, 0);
            Ui.Anchor(MenuTrim.Add(rail, MenuTrim.Style.Seal).rectTransform, .05f, .855f, .95f, .97f);
            var title = Ui.Text(rail, "<size=23>MTG</size>\nFABRIC", 40, Theme.Text, TextAlignmentOptions.Center);
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 8;
            title.lineSpacing = -20;
            title.overflowMode = TextOverflowModes.Overflow;
            Ui.Anchor(title.rectTransform, 0, 0.744f, 1, 0.852f);
            title.fontStyle = FontStyles.Bold;
            var nav = Ui.Rect(rail, "Buttons");
            Ui.Anchor(nav, 0, 0.36f, 1, 0.72f, 18);
            Ui.VCol(nav, 10, 0);
            NavButton(nav, "Play", Icons.CrossedSwords, () => ShowPage(audienceHub));
            NavButton(nav, "Decks", Icons.Cards, () => ShowPage(decksPage));
            NavButton(nav, "Personalize", Icons.Crown, OpenPersonalize);
            NavButton(nav, "Settings", Icons.Cog, () => ShowPage(settingsPage));
            BuildRejoinBox(rail);
            FpsCounter.SetMenuRail(rail);

            BuildModeHub();
            playPage = Ui.Stretch(Ui.Rect(root, "Play page"), 320, 0, 40, 0);
            Juice.Appear(playPage.gameObject, 0.985f);
            BuildSetupHeading();

            // VS AI: how many opponents, then their seats (big, click one to choose its deck).
            aiPane = Ui.Stretch(Ui.Rect(playPage, "VS AI"));
            CentredHeading(aiPane, "Opponents", 0.777f, setup: true);
            countRow = Strip(aiPane, 0.694f, 0.747f, 0.39f, 0.61f);
            countRow.name = "Commander opponent count";
            opponents = Ui.Rect(aiPane, "Opponent seats");
            Ui.Anchor(opponents, 0, 0.15f, 1, 0.67f);
            Ui.HRow(opponents, 22, 0, TextAnchor.MiddleCenter).childForceExpandHeight = false;
            // The hint lives in the action bar, beside the button it leads to (BigButton).
            var instruction = Ui.Text(aiPane, "Select a portrait to change its deck.", 21, Theme.Text, TextAlignmentOptions.MidlineLeft, "Action Summary");
            Ui.Anchor(instruction.rectTransform, 0, 0, 1, 0);
            instruction.rectTransform.offsetMin = new Vector2(24, 40);
            instruction.rectTransform.offsetMax = new Vector2(-340, 124);
            var start = Ui.Primary(Ui.Button(aiPane, "Start match", Start, 30, "Start game"));
            BigButton(start);
            start.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 0;

            // OVERLORD: the boss (always the Overlord deck), its difficulty, and your allies.
            overlordPane = Ui.Stretch(Ui.Rect(playPage, "Overlord"));
            soloEncounterSummary = Ui.Text(overlordPane, "", 24, Theme.Text,
                TextAlignmentOptions.Center, "Encounter teams");
            soloEncounterSummary.fontStyle = FontStyles.Bold;
            Ui.Anchor(soloEncounterSummary.rectTransform, .075f, .649f, .925f, .693f);
            var encounter = Ui.Panel(overlordPane, "Encounter tray", Theme.Hex("#1E2A26"), false).rectTransform;
            Ui.Anchor(encounter, .075f, .215f, .925f, .645f);
            CommanderUiMaterial.Apply(encounter.GetComponent<Image>(), inset: 9);
            var split = Ui.Panel(encounter, "Encounter divider", Theme.Hex("#46544F"), false).rectTransform;
            Ui.Anchor(split, .44f, .12f, .44f, .88f);
            split.sizeDelta = new Vector2(2, 0);
            EncounterSide(overlordPane, "Opposing boss", .083f, .442f);
            EncounterSide(overlordPane, "Your side", .455f, .917f);
            bossSeat = Ui.Rect(overlordPane, "Boss");
            Ui.Anchor(bossSeat, .083f, .222f, .442f, .635f);
            Ui.HRow(bossSeat, 0, 0, TextAnchor.MiddleCenter).childForceExpandHeight = false;
            CentredHeading(overlordPane, "Boss difficulty", .786f, .10f, .57f, setup: true);
            difficultyRow = Strip(overlordPane, .702f, .756f, .10f, .57f);
            difficultyRow.name = "Overlord difficulty";
            CentredHeading(overlordPane, "AI ally count", .786f, .63f, .90f, setup: true);
            alliesRow = Strip(overlordPane, .702f, .756f, .63f, .90f);
            allies = Ui.Rect(overlordPane, "Ally seats");
            Ui.Anchor(allies, .455f, .222f, .917f, .635f);
            Ui.HRow(allies, 24, 0, TextAnchor.MiddleCenter).childForceExpandHeight = false;
            var fight = Ui.Primary(Ui.Button(overlordPane, "Start battle", Start, 28, "Start Overlord"));
            BigButton(fight);
            fight.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 0;

            // ONLINE: host (mode, friends, AI) on the left, join (invite code, name) on the right.
            onlinePane = Ui.Stretch(Ui.Rect(playPage, "Online"));
            var host = Card(onlinePane, "Host", 0, 0.485f);
            Ui.Anchor(host, 0, 0.22f, 0.485f, 0.74f);
            CardText(host, "HOST", null);
            hostFriendsRow = CardRow(host, 64);
            hostFriendsRow.name = "Online friend seats";
            hostAiRow = CardRow(host, 120);
            hostDifficultyRow = CardRow(host, 176);
            var hostB = Ui.Primary(Ui.Button(host, "Host table", Host, 25, "Host game")); // decks are picked in the lobby
            SetupOnlineAction(hostB);
            onlineHostSummary = Ui.Text(host, "", 21, Theme.Hex("#DFE6EF"),
                TextAlignmentOptions.MidlineLeft, "Host configuration");
            Ui.Anchor(onlineHostSummary.rectTransform, 0, 1, 1, 1);
            onlineHostSummary.rectTransform.offsetMin = new Vector2(24, -290);
            onlineHostSummary.rectTransform.offsetMax = new Vector2(-24, -234);
            onlineHostLabel = hostB.GetComponentInChildren<TextMeshProUGUI>();
            var join = Card(onlinePane, "Join", 0.515f, 1);
            Ui.Anchor(join, 0.515f, 0.22f, 1, 0.74f);
            CardText(join, "JOIN A FRIEND", null);
            SetupFieldLabel(join, "Invite link", 65);
            inviteField = Input(join, "Paste the link from your friend", false);
            Field(inviteField, 92);
            SetupFieldLabel(join, "Display name", 149);
            nameField = Input(join, "Enter your name", false);
            Field(nameField, 176);
            inviteField.textComponent.fontSize = nameField.textComponent.fontSize = 22;
            ((TextMeshProUGUI)inviteField.placeholder).color = ((TextMeshProUGUI)nameField.placeholder).color =
                Theme.Hex("#BBC7D1");
            nameField.text = PlayerPrefs.GetString("PlayerName", "");
            joinStatus = Ui.Text(join, "", 21, Theme.TextDim, TextAlignmentOptions.TopLeft, "Status");
            Ui.Anchor(joinStatus.rectTransform, 0, 1, 1, 1);
            joinStatus.rectTransform.offsetMin = new Vector2(24, -293);
            joinStatus.rectTransform.offsetMax = new Vector2(-24, -229);
            var joinB = Ui.Primary(Ui.Button(join, "Join table", Join, 25, "Join game")); // decks are picked in the lobby
            SetupOnlineAction(joinB);
            onlineJoinLabel = joinB.GetComponentInChildren<TextMeshProUGUI>();
            var onlineHelp = HowToConnect(join);
            onlineHelp.anchorMin = onlineHelp.anchorMax = onlineHelp.pivot = new Vector2(1, 1);
            onlineHelp.anchoredPosition = new Vector2(-24, -15);
            onlineHelp.GetComponentInChildren<TextMeshProUGUI>().fontSize = 21;

            // TEST (Developer mode): pick a saved board (content/devtests) and start a table with the tools on.
            testPane = Ui.Stretch(Ui.Rect(playPage, "Test table"));
            var boards = Card(testPane, "Boards", 0, 0.7f);
            Ui.Anchor(boards, 0, 0.15f, 1, 0.8f);
            boardList = Ui.ScrollList(boards, "Board list", out _);
            Ui.Stretch((RectTransform)boardList.parent, 16, 16, 16, 16);
            boardList.parent.GetComponent<Image>().color = Color.clear;
            var test = Ui.Primary(Ui.Button(testPane, "TEST", () => ChooseDeck("TEST", StartTest), 34, "Start test table"));
            BigButton(test);

            // Campaign page: selecting a save is separate from creating or joining a friend's adventure.
            campaignPage = Ui.Rect(root, "Campaign page");
            Juice.Appear(campaignPage.gameObject, 0.985f);
            Ui.Stretch(campaignPage, 320, 0, 40, 0);
            campaignTitle = Ui.Text(campaignPage, "CAMPAIGN", 30, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) campaignTitle.font = Theme.Display;
            campaignTitle.characterSpacing = 10;
            Ui.Anchor(campaignTitle.rectTransform, .205f, .865f, .795f, .972f);
            Ui.Flourishes(campaignTitle, 200);
            campaignBack = AddModeBack(campaignPage);

            var library = Card(campaignPage, "Adventure saves", 0, 0.54f);
            Ui.Anchor(library, 0, 0.06f, 0.54f, 0.83f);
            CardText(library, "ADVENTURE SAVES", null);
            var refreshSaves = Ui.Button(library, "Refresh", DrawCampaignSaves, 16, "Refresh adventure saves");
            Theme.Ghost(refreshSaves);
            var refreshRect = (RectTransform)refreshSaves.transform;
            Ui.Anchor(refreshRect, 1, 1, 1, 1);
            refreshRect.offsetMin = new Vector2(-138, -54);
            refreshRect.offsetMax = new Vector2(-20, -16);
            campaignSaveList = Ui.ScrollList(library, "Saved adventures", out var savedScroll);
            Ui.Stretch(savedScroll.viewport, 20, 65, 20, 64);
            campaignSaveList.GetComponent<VerticalLayoutGroup>().spacing = 8;
            campaignLibraryNotice = Ui.Text(library, "", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Save library status");
            campaignLibraryNotice.richText = false;
            Ui.Anchor(campaignLibraryNotice.rectTransform, 0, 0, 1, 0);
            campaignLibraryNotice.rectTransform.offsetMin = new Vector2(24, 12);
            campaignLibraryNotice.rectTransform.offsetMax = new Vector2(-24, 58);

            var hostRun = Card(campaignPage, "Host", 0.565f, 1);
            Ui.Anchor(hostRun, 0.565f, 0.48f, 1, 0.83f);
            campaignAbout = CardText(hostRun, "NEW ADVENTURE", " ");
            var difficultyTitle = Ui.Text(hostRun, "Difficulty", 20, Theme.Text, TextAlignmentOptions.MidlineLeft, "Difficulty");
            Ui.Anchor(difficultyTitle.rectTransform, 0, 1, 1, 1);
            difficultyTitle.rectTransform.offsetMin = new Vector2(24, -164);
            difficultyTitle.rectTransform.offsetMax = new Vector2(-24, -124);
            Tooltip.Attach(difficultyTitle, Tip("Difficulty", "Starting health for every hero and the number of fights the team can lose. A lost fight gives no reward. Saved runs keep their difficulty."));
            campaignDifficultyRow = CardRow(hostRun, 174);
            campaignDifficultyRow.offsetMin = new Vector2(24, -230);
            FillCampaignDifficulty();
            newRun = Ui.Primary(Ui.Button(hostRun, "CREATE RUN", () =>
            {
                if (newRun.interactable) CampaignHost?.Invoke(null);
            }, 23, "New run"));
            CardButton(newRun);

            campaignJoinPanel = Card(campaignPage, "Join", 0.565f, 1);
            var joinRun = campaignJoinPanel;
            Ui.Anchor(joinRun, 0.565f, 0.06f, 1, 0.42f);
            CardText(joinRun, "JOIN A FRIEND", null);
            campaignInvite = Input(joinRun, "Invite code from your friend", false);
            Field(campaignInvite, 60);
            campaignName = Input(joinRun, "Your name", false);
            Field(campaignName, 112);
            campaignName.text = PlayerPrefs.GetString("PlayerName", "");
            campaignStatus = Ui.Text(joinRun, "", 15, Theme.TextDim, TextAlignmentOptions.TopLeft, "Status");
            Ui.Anchor(campaignStatus.rectTransform, 0, 1, 1, 1);
            campaignStatus.rectTransform.offsetMin = new Vector2(24, -206);
            campaignStatus.rectTransform.offsetMax = new Vector2(-24, -164);
            var joinRunB = Ui.Primary(Ui.Button(joinRun, "JOIN", JoinCampaign, 24, "Join run"));
            CardButton(joinRunB);
            campaignConnectHelp = HowToConnect(campaignPage, 0.42f);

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
            Ui.Stretch(settingsPage, 300, 0, 20, 0);
            settings = new SettingsPage(settingsPage, navButtons["Settings"]);
            settings.DevModeChanged += () => { Reload(); RedrawTiles(); }; // dev test decks show only in developer mode

            ShowPage(audienceHub);
        }

        const float TileWidth = 180;

        /// <summary>Your name, picture and banner, before you join anyone (the lobby opens the same screen).</summary>
        void OpenPersonalize()
        {
            CloseOverlays();
            string Commander(string file)
            {
                try { return file == null ? null : Model(file).Commanders.FirstOrDefault()?.Name; }
                catch (Exception) { return null; } // a deck that can't be read has no picture to offer
            }
            personalizeWasTyping = false;
            personalize = new PersonalizeScreen(root, Commander(myDeck), decks.Select(Commander),
                () => { nameField.text = MyProfile.Name; campaignName.text = MyProfile.Name; }, () => personalize = null);
        }

        void NavButton(RectTransform nav, string label, string icon, Action onClick)
        {
            var b = Ui.Button(nav, Icons.Game(icon) + "   " + label.ToUpperInvariant(), () => onClick(), 22, "Nav " + label);
            Ui.Size(b, -1, 64, -1, 0);
            MenuTrim.Add(b.transform, MenuTrim.Style.Current);
            b.GetComponent<Image>().color = Color.clear;
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.characterSpacing = 3;
            t.rectTransform.offsetMin = new Vector2(28, 0);
            navButtons[label] = b;
        }

        /// <summary>Small-caps section heading at a height of the page.</summary>
        static void Heading(RectTransform page, string text, float y)
        {
            var t = Ui.Text(page, text, 14, Theme.TextDim, TextAlignmentOptions.BottomLeft, "Heading");
            t.characterSpacing = 10;
            Ui.Anchor(t.rectTransform, 0, y, 1, y);
            t.rectTransform.sizeDelta = new Vector2(0, 24);
        }

        /// <summary>A section heading centred over part of the page (x0-x1).</summary>
        static void CentredHeading(RectTransform page, string text, float y, float x0 = 0, float x1 = 1, bool setup = false)
        {
            var t = Ui.Text(page, text, setup ? 24 : 17, Theme.Hex("#E6DECB"), TextAlignmentOptions.Bottom, "Heading");
            t.characterSpacing = setup ? 1 : 10;
            Ui.Anchor(t.rectTransform, x0, y, x1, y);
            t.rectTransform.sizeDelta = new Vector2(0, setup ? 32 : 24);
        }

        /// <summary>A row for a segmented choice, placed by fractions of the page.</summary>
        static RectTransform Strip(RectTransform page, float y0, float y1, float x0, float x1)
        {
            var row = Ui.Rect(page, "Row");
            Ui.Anchor(row, x0, y0, x1, y1);
            Ui.HRow(row, 6, 0, TextAnchor.MiddleLeft, true);
            return row;
        }

        /// <summary>A horizontally scrolling row (deck tiles).</summary>
        static RectTransform HScroll(RectTransform page, string name, float y0, float y1)
        {
            var view = Ui.Rect(page, name + " View");
            Ui.Anchor(view, 0, y0, 1, y1);
            view.gameObject.AddComponent<RectMask2D>();
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var hit = view.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var content = Ui.Rect(view, name);
            content.anchorMin = new Vector2(0, 0);
            content.anchorMax = new Vector2(0, 1);
            content.pivot = new Vector2(0, 0.5f);
            Ui.HRow(content, 18, 8, TextAnchor.MiddleLeft);
            content.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            return content;
        }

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
            var label = Ui.Text(cell, "<b>" + model.Name + "</b>" + NLS + "<size=14><color=#BDB7A8>" + (commander?.Name ?? "no commander") + "</color>"
                + (tag.Length > 0 ? NLS + tag : "") + "</size>",
                17, selected ? Theme.Gold : Theme.Text, TextAlignmentOptions.Top, "Label");
            if (legal == true && !dev) Tooltip.Attach(label, CommanderBracket.Estimate(model).reason);
            if (legal == false && !dev)
                Tooltip.Attach(label, "<b>Forge: not a legal Commander deck</b>\n" + string.Join("\n", DeckLegality.Problems(file)));
            // A solid caption plate: names stay readable over any painting.
            var plate = Ui.Panel(cell, "Caption", Theme.Panel, false).rectTransform;
            plate.SetSiblingIndex(label.transform.GetSiblingIndex());
            plate.anchorMin = plate.anchorMax = new Vector2(0.5f, 0.5f);
            plate.pivot = new Vector2(0.5f, 1);
            plate.sizeDelta = new Vector2(w, 78);
            plate.anchoredPosition = new Vector2(0, TileY(false) - h / 2 - 3);
            label.rectTransform.anchorMin = new Vector2(0, 0.5f);
            label.rectTransform.anchorMax = new Vector2(1, 0.5f);
            label.rectTransform.pivot = new Vector2(0.5f, 1);
            label.rectTransform.sizeDelta = new Vector2(-28, 70);
            label.overflowMode = TextOverflowModes.Ellipsis;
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
        void MatchPortrait(string role, string file, Action choose)
        {
            bool mine = role == "You";
            var model = file == null ? null : Model(file);
            var commander = model?.Commanders.FirstOrDefault();
            float width = aiDecks.Count == 1 ? 460 : aiDecks.Count == 2 ? 388 : 318;
            float height = width * 0.74f + 108;
            var portrait = Ui.Button(opponents, "", () => choose(), 18, "Seat " + role);
            Ui.Size(portrait, width, height, 0, 0);
            portrait.GetComponent<Image>().color = Theme.Panel;
            var cell = (RectTransform)portrait.transform;
            var frame = Ui.Round(Ui.Panel(cell, "Commander", Theme.PanelLight, false));
            Ui.Stretch(frame.rectTransform, 8, 108, 8, 8);
            MenuTrim.Add(cell, MenuTrim.Style.Frame);
            frame.gameObject.AddComponent<Mask>();
            if (commander != null)
            {
                var art = Ui.Rect(frame.transform, "Art").gameObject.AddComponent<RawImage>();
                Ui.Stretch(art.rectTransform);
                art.raycastTarget = false;
                art.enabled = false;
                CardImages.Instance.Get(commander.Name, commander.Printing, tex =>
                {
                    if (!art || !tex) return;
                    art.texture = tex;
                    art.uvRect = new Rect(0.095f, 0.465f, 0.81f, 0.396f);
                    art.enabled = true;
                });
            }
            else Ui.Stretch(Ui.Text(frame.transform, "Choose deck", 24, Theme.Text, TextAlignmentOptions.Center).rectTransform);

            Color accent = mine ? Theme.Accent : Theme.Gold;
            var stripe = Ui.Panel(cell, "Side", accent, false).rectTransform;
            Ui.Anchor(stripe, 0, 0, 1, 0);
            stripe.offsetMin = new Vector2(10, 106);
            stripe.offsetMax = new Vector2(-10, 109);
            var tag = Ui.Round(Ui.Panel(cell, "Role", Theme.Glass, false));
            Ui.Anchor(tag.rectTransform, 0, 1, 0, 1);
            tag.rectTransform.offsetMin = new Vector2(14, -52);
            tag.rectTransform.offsetMax = new Vector2(100, -14);
            Ui.Stretch(Ui.Text(tag.transform, "<b>" + role.ToUpperInvariant() + "</b>", 18, accent, TextAlignmentOptions.Center).rectTransform);
            var name = Ui.Text(cell, "<b>" + (model?.Name ?? "Select a deck") + "</b>", 25, Theme.Text, TextAlignmentOptions.Center);
            Ui.Anchor(name.rectTransform, 0, 0, 1, 0);
            name.rectTransform.offsetMin = new Vector2(10, 62);
            name.rectTransform.offsetMax = new Vector2(-10, 100);
            var legend = Ui.Text(cell, commander?.Name ?? "", 19, Theme.TextDim, TextAlignmentOptions.Center);
            legend.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Anchor(legend.rectTransform, 0, 0, 1, 0);
            legend.rectTransform.offsetMin = new Vector2(10, 36);
            legend.rectTransform.offsetMax = new Vector2(-10, 63);
            if (model == null) return;
            var estimate = CommanderBracket.Estimate(model);
            var bracket = Ui.Text(cell, CommanderBracket.Label(estimate.level), 19, accent, TextAlignmentOptions.Center);
            Ui.Anchor(bracket.rectTransform, 0, 0, 1, 0);
            bracket.rectTransform.offsetMin = new Vector2(10, 10);
            bracket.rectTransform.offsetMax = new Vector2(-10, 34);
            Tooltip.Attach(portrait.GetComponent<Image>(), estimate.reason + "\nClick to change decks");
        }

        static float TileY(bool selected) => 30 + (selected ? 14 : 0);

        /// <summary>
        /// A seat at the table: its commander's portrait in a ring, the role and deck below. Click it to choose the
        /// deck (it grows under the pointer to say so); the boss's seat is fixed (red ring, larger).
        /// </summary>
        void Seat(RectTransform parent, string role, string file, bool boss, Action onClick, bool sharedAllyCaptions = false)
        {
            var model = file == null ? null : Model(file);
            float ringSize = boss ? 260 : 200;
            var cell = Ui.Rect(parent, "Seat " + role);
            Ui.Size(cell, ringSize + 50, ringSize + 90);
            var ring = Ui.Panel(cell, "Ring", boss ? Theme.Hex("#B83A2E") : Theme.Gold);
            ring.sprite = Theme.Circle;
            var r = ring.rectTransform;
            // Ring and name as one group in the middle of the seat (the row may make the cell taller).
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(ringSize, ringSize);
            float ringCenterY = boss ? 55 : 25;
            r.anchoredPosition = new Vector2(0, ringCenterY);
            Ui.Glow(r, new Color(0, 0, 0, 0.6f), 18, new Vector2(0, -6)).sprite = Theme.Dot; // a round shadow
            var face = Ui.Panel(ring.transform, "Face", new Color(0.11f, 0.126f, 0.117f), false);
            face.sprite = Theme.Circle;
            face.rectTransform.anchorMin = face.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            face.rectTransform.sizeDelta = new Vector2(ringSize - 8, ringSize - 8);
            face.gameObject.AddComponent<Mask>();
            var art = Ui.Rect(face.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform);
            art.raycastTarget = false;
            art.enabled = false;
            var commander = model?.Commanders.FirstOrDefault();
            if (commander != null)
                CardImages.Instance.Get(commander.Name, commander.Printing, tex =>
                {
                    if (art == null) return;
                    art.texture = tex;
                    art.uvRect = new Rect(0.19f, 0.445f, 0.62f, 0.445f);
                    art.enabled = true;
                });
            var label = Ui.Text(cell, "<b>" + role.ToUpperInvariant() + "</b>" + NLS + "<size=24><color=#F4EFE3>" + (model?.Name ?? "-") + "</color></size>"
                + (commander != null ? NLS + "<size=21><color=#D6CEBF>" + commander.Name + "</color></size>" : ""),
                24, boss ? Theme.Hex("#F87171") : Theme.Gold, TextAlignmentOptions.Top, "Label");
            label.characterSpacing = .5f;
            label.rectTransform.anchorMin = new Vector2(0, 0.5f);
            label.rectTransform.anchorMax = new Vector2(1, 0.5f);
            label.rectTransform.pivot = new Vector2(0.5f, 1);
            // In the two-ally formation the existing 24-unit seat gap accommodates
            // these slightly wider captions without enlarging either clickable portrait.
            label.rectTransform.sizeDelta = sharedAllyCaptions ? new Vector2(14, 100) : new Vector2(0, 89);
            label.rectTransform.anchoredPosition = new Vector2(0, ringCenterY - ringSize / 2 - 10);
            if (onClick == null) return;
            Juice.HoverGrow(cell.gameObject, 1.05f);
            var hit = cell.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            Ui.Clickable(cell.gameObject, onClick);
            Tooltip.Attach(hit, Tip(role, "Click to choose this player's deck."));
        }

        void ShowPage(RectTransform page)
        {
            CloseOverlays();
            audienceHub.gameObject.SetActive(page == audienceHub);
            modeHub.gameObject.SetActive(page == modeHub);
            playPage.gameObject.SetActive(page == playPage);
            decksPage.gameObject.SetActive(page == decksPage);
            settingsPage.gameObject.SetActive(page == settingsPage);
            campaignPage.gameObject.SetActive(page == campaignPage);
            if (standardPage != null) standardPage.gameObject.SetActive(page == standardPage);
            if (page == audienceHub) FocusModeControl(InitialPlayFocus(audienceHub));
            if (page == modeHub) RefreshModeHub();
            foreach (var kv in navButtons)
            {
                bool on = (kv.Key == "Play" && (page == audienceHub || page == modeHub || page == playPage || page == campaignPage || page == standardPage)) || (kv.Key == "Decks" && page == decksPage)
                          || (kv.Key == "Settings" && page == settingsPage);
                // STRUCTURE: the current page is a flat jade row with an emerald bar on its left edge (the rail
                // reads as a list of places, the bar says where you are), not a raised plate.
                var plate = kv.Value.GetComponent<Image>();
                plate.sprite = null;
                plate.color = on ? new Color(0.08f, 0.3f, 0.21f, 0.55f) : Color.clear;
                var bar = kv.Value.transform.Find("Current Bar");
                if (bar == null)
                {
                    var img = Ui.Panel(kv.Value.transform, "Current Bar", Theme.Gold, false);
                    Ui.Anchor(img.rectTransform, 0, 0, 0, 1);
                    img.rectTransform.sizeDelta = new Vector2(4, 0);
                    img.rectTransform.anchoredPosition = new Vector2(2, 0);
                    img.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                    bar = img.transform;
                }
                bar.gameObject.SetActive(on);
                kv.Value.GetComponentInChildren<MenuTrim>(true).enabled = false; // the bar is the cue now
                kv.Value.GetComponentInChildren<TextMeshProUGUI>().color = on ? Theme.Hex("#F4EFE3") : Theme.Hex("#CCD4D6");
            }
            if (page == decksPage) RedrawTiles();
            if (page == settingsPage) settings.Redraw();
            if (page == campaignPage)
            {
                campaignTitle.text = mode.WithFriends ? "MULTIPLAYER CAMPAIGN" : "SINGLE PLAYER CAMPAIGN";
                campaignAbout.text = mode.WithFriends
                    ? "Create an adventure, then invite up to three friends. Other saves aren't replaced."
                    : "Start an adventure on your own. Your other adventures are not replaced.";
                campaignJoinPanel.gameObject.SetActive(mode.WithFriends);
                campaignConnectHelp.gameObject.SetActive(mode.WithFriends);
                PrepareBoosters?.Invoke();
                DrawCampaignSaves();
            }
        }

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
            Metalwork.Apply(b, selected ? Metalwork.Finish.Jade : Metalwork.Finish.Iron);
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            t.color = selected ? Theme.Hex("#96F4DE") : encounter ? Theme.Hex("#E0E8EF") : Theme.TextDim;
            if (selected)
            {
                t.fontStyle = FontStyles.Bold;
                MenuTrim.Add(b.transform, MenuTrim.Style.Current);
            }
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
            // Dark glass field with light text, like the rest of the UI (Unity's default is a white box).
            var bg = go.GetComponent<Image>();
            bg.sprite = Metalwork.Plate(Metalwork.Finish.Iron);
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 1.5f;
            bg.color = new Color(0.726f, 0.698f, 0.649f);
            input.textComponent.color = Theme.Text;
            ph.color = new Color(Theme.TextDim.r, Theme.TextDim.g, Theme.TextDim.b, 0.7f);
            ph.fontStyle = FontStyles.Normal;
            input.caretColor = Theme.Gold;
            input.customCaretColor = true;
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
            if (opponents == null) return;
            // Behind everything: the eclipse hall (ECLIPSE); without it, your deck's commander as before.
            var mine = myDeck == null ? null : Model(myDeck).Commanders.FirstOrDefault();
            if (mine != null && useCommanderArt)
                CardImages.Instance.Get(mine.Name, mine.Printing, tex =>
                {
                    backdrop.texture = tex;
                    backdrop.color = new Color(0.578f, 0.556f, 0.517f);
                    backdrop.enabled = true;
                });

            DrawModeSetup();
            UpdateSetupSummaries();

            // VS AI: 1-3 opponents, each a seat you can click to choose its deck.
            Ui.Clear(countRow);
            for (int n = 1; n <= 3; n++)
            {
                int count = n;
                Choice(countRow, n.ToString(), aiDecks.Count == n, () => SetOpponents(count), Tip(n + (n == 1 ? " opponent" : " opponents"), "Computer players at the table."));
            }
            Ui.Clear(opponents);
            MatchPortrait("You", myDeck, () => ChooseSeatDeck("Your", myDeck, d =>
            {
                myDeck = d;
                PlayerPrefs.SetString("MyDeck", d);
                Redraw();
            }));
            var badge = Ui.Panel(opponents, "Versus", Theme.Glass, false);
            Ui.Size(badge, 72, 64, 0, 0);
            var versus = Ui.Text(badge.transform, "VS", 30, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) versus.font = Theme.Display;
            Ui.Stretch(versus.rectTransform);
            for (int i = 0; i < aiDecks.Count; i++)
            {
                int index = i;
                MatchPortrait("AI " + (i + 1), aiDecks[i], () => ChooseSeatDeck("AI " + (index + 1), aiDecks[index], d => { aiDecks[index] = d; Redraw(); }));
            }

            // OVERLORD: the boss always plays its own deck; difficulty; 0-2 allies.
            Ui.Clear(bossSeat);
            Seat(bossSeat, "The Overlord", BossDeck, true, null);
            Ui.Clear(difficultyRow);
            foreach (string d in GameSetup.OverlordDifficulties.Keys)
            {
                string level = d;
                Choice(difficultyRow, level, difficulty == level, () => { difficulty = level; Redraw(); }, TipDifficulty(level), encounter: true);
            }
            Ui.Clear(alliesRow);
            for (int n = 0; n <= 2; n++)
            {
                int count = n;
                Choice(alliesRow, n == 0 ? "None" : n == 1 ? "1 ally" : "2 allies",
                    allyDecks.Count == n, () => { SetAllies(count); Redraw(); }, encounter: true, controlName: "Button " + n);
            }
            Ui.Clear(allies);
            EncounterPlayerMarker(allies, solo: allyDecks.Count == 0);
            for (int i = 0; i < allyDecks.Count; i++)
            {
                int index = i;
                Seat(allies, "Ally " + (i + 1), allyDecks[i], false,
                    () => ChooseSeatDeck("Ally " + (index + 1), allyDecks[index], d => { allyDecks[index] = d; Redraw(); }),
                    sharedAllyCaptions: allyDecks.Count == 2);
            }

            // Host: mode, friends (1-3), AI players (as many as the table has room for: 4 seats).
            // Four seats at most. In Overlord the boss takes one, so AI here are your allies.
            Ui.Clear(hostFriendsRow);
            RowLabel(hostFriendsRow, "Friends", Tip("Friends", "Seats for people joining with your invite code. Each brings their own deck. In the lobby you can start once everyone there is ready, even if a seat is still empty."), setup: true);
            for (int n = 1; n <= mode.MaxOnlineFriends; n++)
            {
                int count = n;
                Choice(hostFriendsRow, n.ToString(), mode.OnlineFriendSeats == n, () => { mode.SetOnlineFriendSeats(count); Redraw(); });
            }
            Ui.Clear(hostAiRow);
            RowLabel(hostAiRow, overlord ? "AI allies" : "AI players", overlord
                ? Tip("AI allies", "Computer players on your team. The Overlord is added on top.")
                : Tip("AI players", "Computer players filling the other seats. They use decks from your list."), setup: true);
            for (int n = 0; n <= mode.MaxOnlineAi; n++)
            {
                int count = n;
                Choice(hostAiRow, n.ToString(), mode.OnlineAiSeats == n, () => { mode.SetOnlineAiSeats(count); Redraw(); });
            }
            Ui.Clear(hostDifficultyRow);
            hostDifficultyRow.gameObject.SetActive(overlord);
            RowLabel(hostDifficultyRow, "Difficulty", Tip("Difficulty", "How strong the Overlord starts."), setup: true);
            foreach (string d in GameSetup.OverlordDifficulties.Keys)
            {
                string level = d;
                Choice(hostDifficultyRow, level, difficulty == level, () => { difficulty = level; Redraw(); }, TipDifficulty(level));
            }
            AlignHostChoices(hostFriendsRow);
            AlignHostChoices(hostAiRow);
            AlignHostChoices(hostDifficultyRow);
        }

        static void EncounterSide(RectTransform pane, string title, float left, float right)
        {
            var label = Ui.Text(pane, title, 19, Theme.Hex("#BACAD6"),
                TextAlignmentOptions.Center, title + " heading");
            label.fontStyle = FontStyles.Bold;
            Ui.Anchor(label.rectTransform, left, .606f, right, .642f);
        }

        // Identity only. No Selectable, tooltip, portrait, or synthetic deck access.
        static void EncounterPlayerMarker(RectTransform crew, bool solo)
        {
            var marker = Ui.Rect(crew, "Player role marker");
            const float diameter = 130;
            const float ringBottom = -75; // shares the actual ally portrait bottom
            Ui.Size(marker, 146, 290);
            var badge = Ui.Panel(marker, "Player token rim", Theme.Hex("#C8A66C"), false);
            badge.sprite = Theme.Circle;
            badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(.5f, .5f);
            // With no ally portraits alongside it, center the complete crest+caption
            // rather than aligning the crest alone to a nonexistent portrait baseline.
            const float captionGap = 6, captionHeight = 34;
            float soloCentering = solo ? (captionGap + captionHeight - 2 * ringBottom - diameter) * .5f : 0;
            badge.rectTransform.anchoredPosition = new Vector2(0, ringBottom + diameter * .5f + soloCentering);
            badge.rectTransform.sizeDelta = new Vector2(diameter, diameter);
            var center = Ui.Panel(badge.transform, "Player token face", Theme.Hex("#293833"), false);
            center.sprite = Theme.Circle;
            Ui.Stretch(center.rectTransform, 2, 2, 2, 2);
            var label = Ui.Text(center.transform, "YOU", 31, Theme.Hex("#F1D69A"),
                TextAlignmentOptions.Center, "Player role");
            label.fontStyle = FontStyles.Bold;
            Ui.Stretch(label.rectTransform);
            var caption = Ui.Text(marker, solo ? "Fighting solo" : "Player",
                23, Theme.Hex("#EDF1F6"), TextAlignmentOptions.Center, "Player marker caption");
            // Attach copy to the crest actual bottom so the 6-unit gap cannot drift.
            caption.rectTransform.SetParent(badge.transform, false);
            Ui.Anchor(caption.rectTransform, .5f, 0, .5f, 0);
            caption.rectTransform.pivot = new Vector2(.5f, 1);
            caption.rectTransform.sizeDelta = new Vector2(146, captionHeight);
            caption.rectTransform.anchoredPosition = new Vector2(0, -captionGap);
        }

        void UpdateSetupSummaries()
        {
            int allies = allyDecks.Count;
            soloEncounterSummary.text = allies == 0
                ? "You vs. the Overlord"
                : $"You + {allies} AI {(allies == 1 ? "ally" : "allies")} vs. the Overlord";

            int friends = mode.OnlineFriendSeats;
            int ai = mode.OnlineAiSeats;
            string aiRole = overlord ? (ai == 1 ? "AI ally" : "AI allies") : (ai == 1 ? "AI player" : "AI players");
            string seats = $"You + {friends} friend {(friends == 1 ? "seat" : "seats")} + {ai} {aiRole}";
            onlineHostSummary.text = overlord ? seats + " vs. the Overlord" : seats;
            onlineJoinLabel.text = overlord ? "Join battle" : "Join table";
        }

        static void AlignHostChoices(RectTransform row)
        {
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            for (int i = 0; i < row.childCount; i++)
            {
                var child = row.GetChild(i);
                if (child.GetComponent<Button>() != null)
                    Ui.Size(child, 44, -1, 1);
            }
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

        /// <param name="go">The confirm button's label; null = a click on a tile chooses at once.</param>
        void DeckPicker(string title, string current, string go, Action<string> chosen)
        {
            if (deckChooser != null) UnityEngine.Object.Destroy(deckChooser.gameObject);
            var dim = Ui.Panel(root, "Deck chooser", new Color(0.01f, 0.013f, 0.012f, 0.94f));
            deckChooser = Ui.Stretch(dim.rectTransform);
            Juice.Appear(deckChooser.gameObject, 0.97f);
            var sheet = PopupSurface.Style(Ui.Panel(deckChooser, "Deck gallery", Theme.Panel, false)).rectTransform;
            DeckPopupFrame.Fit(sheet, new Vector2(.92f, .91f), true);
            var t = Ui.Text(sheet, title, 34, Theme.Text, TextAlignmentOptions.MidlineLeft, "Title");
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Anchor(t.rectTransform, 0.035f, 0.895f, 0.965f, 0.975f);
            var hint = Ui.Text(sheet, go == null ? "Select a deck to use it for this seat." : "Select a deck. Confirm below, or select the highlighted deck again to continue.",
                20, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Anchor(hint.rectTransform, 0.035f, 0.835f, 0.965f, 0.895f);
            System.Action close = () => { if (deckChooser != null) UnityEngine.Object.Destroy(deckChooser.gameObject); deckChooser = null; };
            string selected = current != null && decks.Contains(current) ? current : decks.FirstOrDefault();

            var gridHolder = Ui.ScrollList(sheet, "Decks", out var scroll);
            scroll.scrollSensitivity = Ui.ScrollSpeed;
            Ui.Anchor((RectTransform)gridHolder.parent, 0.035f, 0.17f, 0.965f, 0.82f);
            gridHolder.parent.GetComponent<Image>().color = Color.clear;
            UnityEngine.Object.DestroyImmediate(gridHolder.GetComponent<VerticalLayoutGroup>());
            var grid = gridHolder.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(TileWidth + 20, TileWidth * 1.4f + 70);
            grid.spacing = new Vector2(18, 18);
            Ui.CenterGrid(grid, (RectTransform)gridHolder.parent);

            var selectedWords = SecondaryPopupChrome.ReadingPane(sheet, "Selected deck", "", 24, Theme.Text,
                TextAlignmentOptions.TopLeft, out var selectionViewport);
            selectedWords.richText = false;
            var selectionScroll = selectionViewport.GetComponent<ScrollRect>();
            DeckPopupFrame.IndicateOverflow(selectionScroll);
            Ui.Anchor(selectionViewport, 0.035f, 0.018f, 0.66f, 0.147f);
            var bar = Ui.Rect(sheet, "Buttons");
            Ui.Anchor(bar, 0.675f, 0.03f, 0.965f, 0.14f);
            Ui.HRow(bar, 16, 0, TextAnchor.MiddleRight).childForceExpandHeight = false;
            var back = Ui.Button(bar, "Back", () => close(), 20, "Deck chooser: back");
            deckChooserBack = back;
            PopupSurface.Action(back, false);
            Ui.Size(back, 150, 64);
            Button confirm = null;
            if (go != null)
            {
                confirm = Ui.Button(bar, go, () => { if (selected == null) return; close(); chosen(selected); }, 24, "Deck chooser: " + go);
                PopupSurface.Action(confirm, true);
                Ui.Size(confirm, 240, 64);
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
                foreach (string d in decks)
                {
                    string deck = d;
                    var tile = DeckTile(gridHolder, d, d == selected, () =>
                    {
                        if (go == null) { close(); chosen(deck); return; } // a seat: chosen at once
                        if (deck == selected) { close(); chosen(deck); return; } // a second click on your choice: go
                        selected = deck;
                        Fill();
                    }, "Choose " + DeckLibrary.DisplayName(d));
                    if (d == selected) selectedButton = tile.GetComponent<Button>();
                }
                if (restoreTile && selectedButton != null) es.SetSelectedGameObject(selectedButton.gameObject);
                if (confirm != null) confirm.interactable = selected != null;
                var picked = selected == null ? null : Model(selected);
                selectedWords.text = picked == null ? "" : "Selected: " + picked.Name
                    + (picked.Commanders.Count == 0 ? "" : "\n" + string.Join(" · ", picked.Commanders.Select(c => c.Name)));
                selectionScroll.StopMovement();
                selectionScroll.content.anchoredPosition = Vector2.zero;
            }
            Fill();
            if (decks.Count == 0)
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

        /// <summary>Host the exact selected checkpoint; null is an explicit request to create a separate run.</summary>
        public Action<Campaign.RunCheckpoint> CampaignHost;
        /// <summary>Read-only local save library supplied by the app.</summary>
        public Func<Campaign.RunCatalog> CampaignSaves;
        public Action PrepareBoosters;
        /// <summary>Campaign: join a friend's run (hosts, port, join code, name). Set by the app.</summary>
        public Action<string, int, string, string> CampaignJoin;
        RectTransform campaignPage, campaignSaveList, campaignJoinPanel, campaignConnectHelp;
        Button newRun, firstCampaignResume;
        TMP_InputField campaignInvite, campaignName;
        TextMeshProUGUI campaignStatus, campaignLibraryNotice, campaignTitle, campaignAbout;

        void DrawCampaignSaves()
        {
            Ui.Clear(campaignSaveList);
            firstCampaignResume = null;
            campaignLibraryNotice.text = "";
            campaignLibraryNotice.color = Theme.TextDim;
            Campaign.RunCatalog catalog = null;
            try { catalog = CampaignSaves?.Invoke(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            newRun.interactable = catalog != null && !catalog.SlotsDirectoryUnavailable;
            if (catalog == null)
            {
                campaignLibraryNotice.text = "The adventure save library is unavailable.";
                return;
            }
            if (catalog.SlotsDirectoryUnavailable)
                campaignLibraryNotice.text = "Some save slots are unavailable. Refresh to check again.";
            if (catalog.Checkpoints.Count == 0 && !catalog.SlotsDirectoryUnavailable)
                campaignLibraryNotice.text = "No saved adventures yet. Create a run to get started.";
            // Nothing saved: the line stands in the middle of the panel, not lost at its foot.
            bool none = catalog.Checkpoints.Count == 0;
            campaignLibraryNotice.alignment = none ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
            campaignLibraryNotice.fontSize = none ? 22 : 16;
            campaignLibraryNotice.rectTransform.anchorMax = new Vector2(1, none ? 1 : 0);
            foreach (var checkpoint in catalog.Checkpoints) DrawCheckpoint(checkpoint);
        }

        /// <summary>Stay in the campaign library on a failed create or resume; never start a different run automatically.</summary>
        public void CampaignHostProblem(string message)
        {
            DrawCampaignSaves();
            campaignLibraryNotice.text = message;
            campaignLibraryNotice.color = Theme.Hex("#F87171");
        }

        void DrawCheckpoint(Campaign.RunCheckpoint checkpoint)
        {
            bool resumable = checkpoint.Availability == Campaign.RunCheckpointAvailability.Resumable;
            string title = checkpoint.IsLegacy ? "Legacy adventure" : $"Adventure {checkpoint.Id.Substring(0, 8).ToUpperInvariant()}";
            var row = Ui.Round(Ui.Panel(campaignSaveList, "Adventure " + checkpoint.Id, Theme.Panel)).rectTransform;
            Ui.Size(row, -1, 142);
            SaveLine(row, title, 21, Theme.Gold, 0.72f, 0.95f);
            string detail = checkpoint.Availability == Campaign.RunCheckpointAvailability.Unavailable
                ? CheckpointProblem(checkpoint.Problem)
                : $"Act {checkpoint.Act} · {checkpoint.Floor} cleared · {checkpoint.Difficulty ?? "Original difficulty"} · {CheckpointStage(checkpoint)}";
            SaveLine(row, detail, 18, Theme.Text, 0.44f, 0.71f);
            if (checkpoint.Party.Count > 0)
                SaveLine(row, string.Join(", ", checkpoint.Party.Select(hero => hero.Name + (hero.IsAi ? " (AI)" : ""))),
                    18, Theme.TextDim, 0.25f, 0.45f);
            if (checkpoint.LastWriteUtc.HasValue)
                SaveLine(row, $"Last saved {checkpoint.LastWriteUtc.Value.ToLocalTime():g}", 16, Theme.TextDim, 0.05f, 0.25f);

            string action = resumable ? "Resume" : checkpoint.Availability == Campaign.RunCheckpointAvailability.Completed ? "Completed" : "Unavailable";
            var button = Ui.Button(row, action, () =>
            {
                if (resumable) CampaignHost?.Invoke(checkpoint);
            }, 17, "Resume adventure " + checkpoint.Id);
            Theme.Ghost(button);
            button.interactable = resumable;
            if (resumable && firstCampaignResume == null) firstCampaignResume = button;
            Ui.Anchor((RectTransform)button.transform, 0.76f, 0.27f, 0.97f, 0.73f);
        }

        static void SaveLine(RectTransform row, string line, float size, Color color, float y0, float y1)
        {
            var label = Ui.Text(row, line, size, color, TextAlignmentOptions.MidlineLeft);
            label.richText = false; // names are user-controlled save data, not styling
            label.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Anchor(label.rectTransform, 0.025f, y0, 0.74f, y1);
        }

        static string CheckpointStage(Campaign.RunCheckpoint checkpoint)
        {
            switch (checkpoint.Status)
            {
                case Campaign.RunState.Status.Lobby: return "Party setup";
                case Campaign.RunState.Status.Map: return "Adventure map";
                case Campaign.RunState.Status.Fight: return checkpoint.EncounterEnemy ?? "Fight";
                case Campaign.RunState.Status.Reward: return "Rewards";
                case Campaign.RunState.Status.Room: return checkpoint.Room == Campaign.Encounter.Kinds.Shop ? "Merchant"
                    : checkpoint.Room == Campaign.Encounter.Kinds.Campfire ? "Campfire" : "Encounter";
                case Campaign.RunState.Status.Won: return "Victory";
                case Campaign.RunState.Status.Lost: return "Defeat";
                default: return "Checkpoint";
            }
        }

        static string CheckpointProblem(Campaign.RunCheckpointProblem problem)
        {
            switch (problem)
            {
                case Campaign.RunCheckpointProblem.Unreadable: return "The save could not be read.";
                case Campaign.RunCheckpointProblem.InvalidSave: return "The save is incomplete or invalid.";
                case Campaign.RunCheckpointProblem.UnsupportedVersion: return "This save requires a newer version.";
                case Campaign.RunCheckpointProblem.UnsafeLocation: return "The save location cannot be used.";
                default: return "This save cannot be resumed.";
            }
        }


        void JoinCampaign()
        {
            if (!mode.WithFriends || !campaignJoinPanel.gameObject.activeInHierarchy) return;
            var decoded = InviteCode.Decode(InviteLink.Find(campaignInvite.text), out string error);
            if (decoded == null || decoded.Addresses.Count == 0)
            {
                campaignStatus.text = "<color=#F87171>" + (error ?? "The invite code has no address.") + "</color>";
                return;
            }
            campaignStatus.text = "";
            string name = campaignName.text.Trim().Length > 0 ? campaignName.text.Trim() : "Friend";
            PlayerPrefs.SetString("PlayerName", name);
            CampaignJoin?.Invoke(string.Join(",", decoded.Addresses.OrderBy(InviteCode.Rank).Select(a => a.ToString())),
                decoded.Port, decoded.JoinCode, name);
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
            var b = Ui.Button(boardList, "", () => { board = file; DrawBoards(); }, 16, "Board " + name);
            b.GetComponent<Image>().color = selected ? new Color(0.08f, 0.3f, 0.21f, 0.95f) : new Color(0.09f, 0.103f, 0.096f, 0.6f);
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            t.text = "<b>" + name + "</b>" + (string.IsNullOrEmpty(about) ? "" : "\n<size=14><color=#A9A297>" + about + "</color></size>");
            t.color = selected ? Theme.Gold : Theme.Text;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.rectTransform.offsetMin = new Vector2(16, 0);
            Ui.Size(b, -1, string.IsNullOrEmpty(about) ? 44 : 60);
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
            if (!mode.IsTable || !mode.WithFriends || !onlinePane.gameObject.activeInHierarchy || myDeck == null) return;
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
            if (!mode.WithFriends || !onlinePane.gameObject.activeInHierarchy) return;
            string name = nameField.text.Trim();
            if (name.Length > 0) MyProfile.Name = name;
            string error = OpenInvite?.Invoke(inviteField.text);
            joinStatus.text = error == null ? "" : "<color=#F87171>" + error + "</color>";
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

        /// <summary>The page's main button, bottom right.</summary>
        static void BigButton(Button b)
        {
            var rt = (RectTransform)b.transform;
            var bar = Ui.Panel(rt.parent, "Action Bar", new Color(Theme.Panel.r, Theme.Panel.g, Theme.Panel.b, 0.9f), false).rectTransform;
            Ui.Anchor(bar, 0, 0, 1, 0);
            bar.offsetMin = new Vector2(0, 28);
            bar.offsetMax = new Vector2(0, 136);
            var rule = Ui.Panel(bar, "Rule", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.5f), false).rectTransform;
            Ui.Anchor(rule, 0, 1, 1, 1);
            rule.sizeDelta = new Vector2(0, 1);
            bar.SetAsFirstSibling();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
            rt.sizeDelta = new Vector2(300, 76);
            rt.anchoredPosition = new Vector2(-16, 44);
            b.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 14;
        }

        /// <summary>New run's difficulty (saved): each hero's starting health. A resumed run keeps its own.</summary>
        void FillCampaignDifficulty()
        {
            Ui.Clear(campaignDifficultyRow);
            string current = PlayerPrefs.GetString("CampaignDifficulty", "Medium");
            foreach (string d in Campaign.CampaignRules.Difficulties)
            {
                string level = d;
                int hp = Campaign.CampaignRules.StartingHp(level);
                int lives = Campaign.CampaignRules.Lives(level);
                Choice(campaignDifficultyRow, level + "  " + Icons.Game(Icons.Heart) + hp + "  " + Icons.Game(Icons.Shield) + lives, current == level, () =>
                {
                    PlayerPrefs.SetString("CampaignDifficulty", level);
                    FillCampaignDifficulty();
                }, Tip(level, "Heroes start with " + hp + " health."));
            }
        }

        /// <summary>"How to connect" above the Host / Join cards: opens the online help (same Wi-Fi, Tailscale, ports).</summary>
        RectTransform HowToConnect(RectTransform page, float y = 0.71f)
        {
            var b = Ui.Button(page, "How to connect", () => OnlineHelp.Show(canvasRoot), 17, "How to connect");
            Theme.Ghost(b);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1, y);
            rt.pivot = new Vector2(1, 0);
            rt.anchoredPosition = new Vector2(0, 12);
            rt.sizeDelta = new Vector2(200, 40);
            return rt;
        }

        static RectTransform Card(RectTransform page, string title, float x0, float x1)
        {
            var plate = Ui.Panel(page, title, Color.white);
            plate.sprite = Metalwork.Plate(Metalwork.Finish.Slate);
            plate.type = Image.Type.Sliced;
            var card = plate.rectTransform;
            Ui.Anchor(card, x0, 0.29f, x1, 0.71f);
            MenuTrim.Add(card, MenuTrim.Style.Frame);
            return card;
        }

        /// <summary>A row of choices inside a card, <paramref name="top"/> px below its top.</summary>
        static RectTransform CardRow(RectTransform card, float top)
        {
            var row = Ui.Rect(card, "Row");
            Ui.Anchor(row, 0, 1, 1, 1);
            row.offsetMin = new Vector2(24, -top - 44);
            row.offsetMax = new Vector2(-24, -top);
            Ui.HRow(row, 6, 0, TextAnchor.MiddleLeft, true);
            return row;
        }

        static void RowLabel(RectTransform row, string text, string tip, bool setup = false)
        {
            var t = Ui.Text(row, text, setup ? 21 : 16, setup ? Theme.Text : Theme.TextDim,
                TextAlignmentOptions.MidlineLeft, "Label");
            if (setup) t.fontStyle = FontStyles.Bold;
            Tooltip.Attach(t, tip);
            Ui.Size(t, setup ? 124 : 80, -1, 0);
        }

        /// <summary>A card's heading (and an optional line under it), top left inside it.</summary>
        static TextMeshProUGUI CardText(RectTransform card, string title, string about)
        {
            var t = Ui.Text(card, title, 22, Theme.Hex("#EDE6D3"), TextAlignmentOptions.TopLeft, "Title");
            t.characterSpacing = 6;
            Ui.Anchor(t.rectTransform, 0, 1, 1, 1);
            t.rectTransform.offsetMin = new Vector2(24, -50);
            t.rectTransform.offsetMax = new Vector2(-24, -20);
            if (about == null) return null;
            var a = Ui.Text(card, about, 19, Theme.Text, TextAlignmentOptions.TopLeft, "About");
            Ui.Anchor(a.rectTransform, 0, 1, 1, 1);
            a.rectTransform.offsetMin = new Vector2(24, -130);
            a.rectTransform.offsetMax = new Vector2(-24, -56);
            return a;
        }

        static void Field(TMP_InputField field, float top)
        {
            var rt = (RectTransform)field.transform;
            Ui.Anchor(rt, 0, 1, 1, 1);
            rt.offsetMin = new Vector2(24, -top - 44);
            rt.offsetMax = new Vector2(-24, -top);
            field.textComponent.fontSize = 18;
            ((TextMeshProUGUI)field.placeholder).fontSize = 18;
        }

        /// <summary>A card's main button, bottom right inside it.</summary>
        static void CardButton(Button b)
        {
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
            rt.sizeDelta = new Vector2(260, 64);
            rt.anchoredPosition = new Vector2(-24, 24);
            b.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 8;
        }
    }
}
