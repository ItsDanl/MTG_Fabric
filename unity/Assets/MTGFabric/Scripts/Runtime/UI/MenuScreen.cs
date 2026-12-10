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
    public sealed class MenuScreen
    {
        readonly RectTransform root;
        readonly string repoRoot;
        readonly Action<GameSetup> onStart;
        readonly Action<string, int, string, string, string> onJoin; // host, port, code, deck file, player name
        int friends = 1, onlineAi;
        bool online, testing;
        RectTransform testPane, boardList;
        string board; // Test table: the chosen board file (null = an empty table)
        RectTransform tabRow, aiPane, onlinePane, hostModeRow, hostFriendsRow, hostAiRow, hostDifficultyRow;
        TMP_InputField inviteField, nameField;
        TextMeshProUGUI joinStatus;
        List<string> decks = new List<string>();    // playable: legal (Forge-checked) or development test decks
        List<string> allDecks = new List<string>(); // every deck file, for the deck editor
        string myDeck;
        readonly List<string> aiDecks = new List<string>();
        RectTransform settingsPage;
        SettingsPage settings;

        /// <summary>Every frame: lets pages finish background checks (the Settings page's firewall check).</summary>
        public void Tick()
        {
            settings?.Tick();
            editor?.Tick(); // P over a card: change its art
            // A gold dot on Settings while an update is waiting.
            bool update = Engine.Updater.GameNew || Engine.Updater.EngineNew;
            if (update != settingsDot && navButtons.TryGetValue("Settings", out var nav))
            {
                settingsDot = update;
                var label = nav.GetComponentInChildren<TextMeshProUGUI>();
                label.text = label.text.Replace("  <color=#E8B85A>●</color>", "") + (update ? "  <color=#E8B85A>●</color>" : "");
            }
        }

        bool settingsDot;
        RectTransform deckList, opponents, modeRow, countRow, difficultyRow, playPage, decksPage, tiles, importPopup;
        RawImage backdrop;
        readonly Dictionary<string, DeckModel> models = new Dictionary<string, DeckModel>();
        readonly Dictionary<string, Button> navButtons = new Dictionary<string, Button>();
        DeckEditor editor;
        bool overlord;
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
            ShowPage(playPage); // a clean menu: Play page, no editor or popup left open
        }

        /// <summary>Closes the deck editor and the popups (another page or the menu itself is being shown).</summary>
        void CloseOverlays()
        {
            editor?.Hide();
            importPopup?.gameObject.SetActive(false);
        }

        /// <summary>
        /// A menu popup in the menu's look: dimmed page, dark glass box with a gold hairline, the title in the
        /// display face (gold capitals), an optional muted line under it. Returns the box (a column to fill).
        /// </summary>
        RectTransform Popup(string name, string title, string subtitle, float x0, float y0, float x1, float y1, out RectTransform popup)
        {
            popup = Ui.Stretch(Ui.Panel(root, name, new Color(0, 0, 0, 0.78f)).rectTransform);
            Juice.Appear(popup.gameObject);
            var box = Ui.Round(Ui.Panel(popup, "Box", new Color(0.05f, 0.07f, 0.1f, 0.96f))).rectTransform;
            Ui.Anchor(box, x0, y0, x1, y1);
            Ui.Glow(box, new Color(0, 0, 0, 0.7f), 30, new Vector2(0, -8));
            var hairline = box.gameObject.AddComponent<Outline>();
            hairline.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f);
            hairline.effectDistance = new Vector2(1, -1);
            Ui.VCol(box, 10, 24);
            var t = Ui.Text(box, title.ToUpperInvariant(), 26, Theme.Gold, TextAlignmentOptions.Left);
            if (Theme.Display != null) t.font = Theme.Display;
            t.characterSpacing = 8;
            t.fontStyle = FontStyles.Bold;
            Ui.Size(t, -1, 40, -1, 0);
            if (subtitle != null) Ui.Size(Ui.Text(box, subtitle, 15, Theme.TextDim), -1, 26, -1, 0);
            return box;
        }

        public void Hide() => root.gameObject.SetActive(false);

        void Build()
        {
            // Backdrop: the selected deck's commander art, blown up (soft) and darkened, behind everything.
            backdrop = Ui.Rect(root, "Backdrop").gameObject.AddComponent<RawImage>();
            Ui.Stretch(backdrop.rectTransform);
            backdrop.raycastTarget = false;
            backdrop.enabled = false;
            var shade = Ui.Panel(root, "Shade", Color.white, false);
            shade.sprite = Theme.TableSurface();
            shade.color = new Color(1, 1, 1, 0.78f);
            Ui.Stretch(shade.rectTransform);
            backdrop.gameObject.AddComponent<KenBurns>();
            Ui.Stretch(Ui.Rect(root, "Motes")).gameObject.AddComponent<Motes>();

            // Navigation rail: dark glass, the name in carved gold capitals.
            var rail = Ui.Panel(root, "Nav", new Color(0.02f, 0.03f, 0.04f, 0.72f)).rectTransform;
            Ui.Anchor(rail, 0, 0, 0, 1);
            rail.offsetMax = new Vector2(280, 0);
            var title = Ui.Text(rail, "MTG\nFABRIC", 40, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 12;
            title.lineSpacing = -20;
            title.overflowMode = TextOverflowModes.Overflow;
            Ui.Anchor(title.rectTransform, 0, 0.78f, 1, 0.95f);
            title.fontStyle = FontStyles.Bold;
            var nav = Ui.Rect(rail, "Buttons");
            Ui.Anchor(nav, 0, 0.42f, 1, 0.72f, 24);
            Ui.VCol(nav, 6, 0);
            NavButton(nav, "Play", Icons.CrossedSwords, () => ShowPage(playPage));
            NavButton(nav, "Campaign", Icons.Crown, () => ShowPage(campaignPage));
            NavButton(nav, "Decks", Icons.Cards, () => ShowPage(decksPage));
            NavButton(nav, "Settings", Icons.Cog, () => ShowPage(settingsPage));

            // Play page: two tabs (VS AI / ONLINE) over one shared deck row; each tab has its own options and button.
            playPage = Ui.Rect(root, "Play page");
            Juice.Appear(playPage.gameObject, 0.985f);
            Ui.Stretch(playPage, 320, 0, 40, 0);
            tabRow = Ui.Rect(playPage, "Tabs");
            Ui.Anchor(tabRow, 0.5f, 0.925f, 0.5f, 0.925f);
            tabRow.sizeDelta = new Vector2(480, 52);
            Ui.HRow(tabRow, 8, 0, TextAnchor.MiddleCenter, true);

            Heading(playPage, "YOUR DECK", 0.86f);
            var edit = Ui.Button(playPage, Icons.Game(Icons.Cards) + "  Edit", () => { if (myDeck != null) editor.Open(myDeck); }, 15, "Edit deck");
            Theme.Ghost(edit);
            var editRt = (RectTransform)edit.transform; // sits on the heading line, right edge
            editRt.anchorMin = editRt.anchorMax = editRt.pivot = new Vector2(1, 0.86f);
            editRt.pivot = new Vector2(1, 0);
            editRt.anchoredPosition = Vector2.zero;
            editRt.sizeDelta = new Vector2(110, 34);
            deckList = HScroll(playPage, "Decks", 0.47f, 0.85f);

            // VS AI: the table you know (mode, opponents, their decks, difficulty) and PLAY.
            aiPane = Ui.Stretch(Ui.Rect(playPage, "VS AI"));
            Heading(aiPane, "TABLE", 0.44f);
            modeRow = Strip(aiPane, 0.36f, 0.42f, 0, 0.5f);
            countRow = Strip(aiPane, 0.36f, 0.42f, 0.52f, 0.86f);
            opponents = Ui.Rect(aiPane, "Opponent decks");
            Ui.Anchor(opponents, 0, 0.04f, 0.7f, 0.32f);
            Ui.HRow(opponents, 22, 0, TextAnchor.MiddleLeft);
            difficultyRow = Strip(aiPane, 0.27f, 0.33f, 0.52f, 0.86f);
            var start = Ui.Primary(Ui.Button(aiPane, "PLAY", Start, 34, "Start game"));
            BigButton(start);

            // ONLINE: host (mode, friends, AI) on the left, join (invite code, name) on the right.
            onlinePane = Ui.Stretch(Ui.Rect(playPage, "Online"));
            var host = Card(onlinePane, "Host", 0, 0.485f);
            hostModeRow = CardRow(host, 24);
            hostFriendsRow = CardRow(host, 80);
            hostAiRow = CardRow(host, 136);
            hostDifficultyRow = CardRow(host, 192);
            var hostB = Ui.Primary(Ui.Button(host, "HOST", Host, 24, "Host game"));
            CardButton(hostB);
            var join = Card(onlinePane, "Join", 0.515f, 1);
            inviteField = Input(join, "Invite code", false);
            Field(inviteField, 24);
            nameField = Input(join, "Your name", false);
            Field(nameField, 80);
            nameField.text = PlayerPrefs.GetString("PlayerName", "");
            joinStatus = Ui.Text(join, "", 15, Theme.TextDim, TextAlignmentOptions.TopLeft, "Status");
            Ui.Anchor(joinStatus.rectTransform, 0, 1, 1, 1);
            joinStatus.rectTransform.offsetMin = new Vector2(24, -176);
            joinStatus.rectTransform.offsetMax = new Vector2(-24, -136);
            var joinB = Ui.Primary(Ui.Button(join, "JOIN", Join, 24, "Join game"));
            CardButton(joinB);
            HowToConnect(onlinePane);

            // TEST (Developer mode): pick a saved board (content/devtests) and start a table with the tools on.
            testPane = Ui.Stretch(Ui.Rect(playPage, "Test table"));
            var boards = Card(testPane, "Boards", 0, 0.7f);
            boardList = Ui.ScrollList(boards, "Board list", out _);
            Ui.Stretch((RectTransform)boardList.parent, 16, 16, 16, 16);
            boardList.parent.GetComponent<Image>().color = Color.clear;
            var test = Ui.Primary(Ui.Button(testPane, "TEST", StartTest, 34, "Start test table"));
            BigButton(test);

            // Campaign page: host a run (new, or resume the saved one) or join a friend's with the invite code.
            campaignPage = Ui.Rect(root, "Campaign page");
            Juice.Appear(campaignPage.gameObject, 0.985f);
            Ui.Stretch(campaignPage, 320, 0, 40, 0);
            var campaignTitle = Ui.Text(campaignPage, "CAMPAIGN", 30, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) campaignTitle.font = Theme.Display;
            campaignTitle.characterSpacing = 10;
            Ui.Anchor(campaignTitle.rectTransform, 0, 0.86f, 1, 0.96f);
            Ui.Flourishes(campaignTitle, 200);
            var hostRun = Card(campaignPage, "Host", 0, 0.485f);
            CardText(hostRun, "HOST A RUN",
                "Climb a map of fights with up to three friends. Your PC runs the game: share the invite code and they join from their own.");
            campaignDifficultyRow = CardRow(hostRun, 136);
            FillCampaignDifficulty();
            resumeRun = Ui.Button(hostRun, "RESUME", () => CampaignHost?.Invoke(true), 22, "Resume run");
            Theme.Ghost(resumeRun);
            var rrt = (RectTransform)resumeRun.transform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(0, 0);
            rrt.sizeDelta = new Vector2(200, 64);
            rrt.anchoredPosition = new Vector2(24, 24);
            var newRun = Ui.Primary(Ui.Button(hostRun, "NEW RUN", () => CampaignHost?.Invoke(false), 24, "New run"));
            CardButton(newRun);
            var joinRun = Card(campaignPage, "Join", 0.515f, 1);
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
            HowToConnect(campaignPage);

            // Decks page: tiles + import + new, and the editor
            decksPage = Ui.Rect(root, "Decks page");
            Juice.Appear(decksPage.gameObject, 0.985f);
            Ui.Stretch(decksPage, 300, 0, 20, 0);
            var head = Ui.Rect(decksPage, "Header");
            Ui.Anchor(head, 0, 1, 1, 1);
            head.offsetMin = new Vector2(16, -70);
            head.offsetMax = new Vector2(-16, -14);
            Ui.HRow(head, 12, 0, TextAnchor.MiddleLeft);
            var decksTitle = Ui.Text(head, "DECKS", 30, Theme.Gold, TextAlignmentOptions.MidlineLeft);
            if (Theme.Display != null) decksTitle.font = Theme.Display;
            decksTitle.characterSpacing = 10;
            decksTitle.fontStyle = FontStyles.Bold;
            Ui.Size(decksTitle, -1, -1, 1);
            Ui.Size(Ui.Button(head, "Import from Moxfield", () => { importPopup.gameObject.SetActive(true); importPopup.SetAsLastSibling(); }, 18), 230);
            var newDeck = Ui.Primary(Ui.Button(head, "New deck", () => editor.Open(null), 18));
            Ui.Size(newDeck, 160);
            tiles = Ui.ScrollList(decksPage, "Tiles", out _);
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
            settings = new SettingsPage(settingsPage);
            settings.DevModeChanged += Redraw;

            ShowPage(playPage);
        }

        const float TileWidth = 180;

        void NavButton(RectTransform nav, string label, string icon, Action onClick)
        {
            var b = Ui.Button(nav, Icons.Game(icon) + "   " + label.ToUpperInvariant(), () => onClick(), 19, "Nav " + label);
            Ui.Size(b, -1, 54, -1, 0);
            b.GetComponent<Image>().color = Color.clear;
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.characterSpacing = 6;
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
            if (selected) Ui.Glow(Holder(cell, w, h, selected), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.75f), 22).sprite = Theme.Soft;
            var shadow = Ui.Glow(Holder(cell, w, h, selected), new Color(0, 0, 0, 0.7f), 14, new Vector2(4, -8));
            var frame = Ui.Round(Ui.Panel(cell, "Frame", new Color(0.1f, 0.12f, 0.16f)));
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
            string tag = dev ? "<color=#B8A06A>DEV TEST DECK</color>"
                : legal == false ? "<color=#F87171>Not legal</color>"
                : legal == null ? "<color=#8A93A6>Checking with Forge…</color>" : "";
            var label = Ui.Text(cell, "<b>" + model.Name + "</b>" + NLS + "<size=13><color=#8A93A6>" + (commander?.Name ?? "no commander") + "</color>"
                + (tag.Length > 0 ? NLS + tag : "") + "</size>",
                17, selected ? Theme.Gold : Theme.Text, TextAlignmentOptions.Top, "Label");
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

        /// <summary>An AI seat: its commander's portrait in a ring, role and deck below. Click to change the deck.</summary>
        void Seat(RectTransform parent, string role, string file, Action onClick)
        {
            var model = file == null ? null : Model(file);
            var cell = Ui.Rect(parent, "Seat " + role);
            Ui.Size(cell, 150, 190);
            var ring = Ui.Panel(cell, "Ring", role == "Overlord" ? Theme.Hex("#B83A2E") : Theme.Steel);
            ring.sprite = Theme.Circle;
            var r = ring.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 1);
            r.sizeDelta = new Vector2(112, 112);
            r.anchoredPosition = new Vector2(0, -4);
            var face = Ui.Panel(ring.transform, "Face", new Color(0.1f, 0.12f, 0.16f), false);
            face.sprite = Theme.Circle;
            face.rectTransform.anchorMin = face.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            face.rectTransform.sizeDelta = new Vector2(104, 104);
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
            var label = Ui.Text(cell, "<b>" + role.ToUpperInvariant() + "</b>" + NLS + "<size=14><color=#8A93A6>" + (model?.Name ?? "-") + "</color></size>",
                15, Theme.Text, TextAlignmentOptions.Top, "Label");
            label.characterSpacing = 2;
            label.rectTransform.anchorMin = new Vector2(0, 0);
            label.rectTransform.anchorMax = new Vector2(1, 0);
            label.rectTransform.pivot = new Vector2(0.5f, 0);
            label.rectTransform.sizeDelta = new Vector2(0, 66);
            Ui.Clickable(ring.gameObject, onClick);
            Tooltip.Attach(ring, Tip(role, "Click to change this player's deck."));
        }

        void ShowPage(RectTransform page)
        {
            CloseOverlays();
            playPage.gameObject.SetActive(page == playPage);
            decksPage.gameObject.SetActive(page == decksPage);
            settingsPage.gameObject.SetActive(page == settingsPage);
            campaignPage.gameObject.SetActive(page == campaignPage);
            foreach (var kv in navButtons)
            {
                bool on = (kv.Key == "Play" && page == playPage) || (kv.Key == "Decks" && page == decksPage)
                          || (kv.Key == "Settings" && page == settingsPage) || (kv.Key == "Campaign" && page == campaignPage);
                kv.Value.GetComponentInChildren<TextMeshProUGUI>().color = on ? Theme.Gold : Theme.TextDim;
            }
            if (page == decksPage) RedrawTiles();
            if (page == settingsPage) settings.Redraw();
            if (page == campaignPage)
            {
                var saved = MTGFabric.Campaign.RunStore.Load(MTGFabric.Campaign.RunStore.DefaultPath);
                bool canResume = saved != null && saved.status != MTGFabric.Campaign.RunState.Status.Won && saved.status != MTGFabric.Campaign.RunState.Status.Lost;
                resumeRun.gameObject.SetActive(canResume);
            }
        }

        /// <summary>One tile per deck: commander art, name, card count. Click to edit.</summary>
        void RedrawTiles()
        {
            Ui.Clear(tiles);
            foreach (string file in allDecks)
            {
                string f = file;
                var tile = DeckTile(tiles, f, false, () => editor.Open(f), "Tile " + DeckLibrary.DisplayName(f));
                if (f.StartsWith(DeckLibrary.UserFolder))
                {
                    var del = Ui.Button(tile, "", null, 14, "Delete");
                    var rt = (RectTransform)del.transform;
                    rt.anchorMin = rt.anchorMax = new Vector2(1, 1);
                    rt.sizeDelta = new Vector2(30, 30);
                    rt.anchoredPosition = new Vector2(-20, -20);
                    var bin = Ui.Panel(del.transform, "Trash", new Color(0.85f, 0.87f, 0.9f), false);
                    bin.sprite = Theme.Trash;
                    bin.preserveAspect = true;
                    Ui.Stretch(bin.rectTransform, 6, 6, 6, 6);
                    Tooltip.Attach(del.GetComponent<Image>(), "<b>Delete deck</b>");
                    del.onClick.AddListener(() =>
                    {
                        // Two clicks: the first arms the button, the second deletes the file.
                        var t = del.GetComponentInChildren<TextMeshProUGUI>();
                        if (t.text != "Delete?") { t.text = "Delete?"; bin.enabled = false; rt.sizeDelta = new Vector2(80, 30); return; }
                        System.IO.File.Delete(f);
                        Reload();
                        RedrawTiles();
                    });
                }
            }
        }

        void BuildImportPopup()
        {
            var box = Popup("Import popup", "Import from Moxfield",
                "In Moxfield: Export, copy the list (any of its text exports) and paste it below.", 0.3f, 0.12f, 0.7f, 0.88f, out importPopup);
            importName = Input(box, "Deck name", false);
            Ui.Size(importName.GetComponent<RectTransform>(), -1, 40, -1, 0);
            importText = Input(box, "Paste the deck list here", true);
            Ui.Size(importText.GetComponent<RectTransform>(), -1, -1, -1, 1);
            importStatus = Ui.Text(box, "", 14, Theme.TextDim);
            Ui.Size(importStatus, -1, 24, -1, 0);
            var row = Ui.Rect(box, "Buttons");
            Ui.Size(row, -1, 48, -1, 0);
            Ui.HRow(row, 10, 0, TextAnchor.MiddleRight);
            var cancelImport = Ui.Button(row, "Cancel", () => importPopup.gameObject.SetActive(false), 18);
            Theme.Ghost(cancelImport);
            Ui.Size(cancelImport, 160);
            var save = Ui.Primary(Ui.Button(row, "Import", SaveImport, 20));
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
        internal static void Choice(RectTransform row, string label, bool selected, Action onClick, string tip = null)
        {
            var b = Ui.Button(row, label, () => onClick(), 16, "Button " + label);
            if (tip != null) Tooltip.Attach(b.GetComponent<Image>(), tip);
            b.GetComponent<Image>().color = selected ? new Color(0.36f, 0.27f, 0.1f, 0.95f) : new Color(0.08f, 0.1f, 0.13f, 0.8f);
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            t.color = selected ? Theme.Gold : Theme.TextDim;
            if (selected) t.fontStyle = FontStyles.Bold;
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
            // Dark glass field with light text, like the rest of the UI (Unity's default is a white box).
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.03f, 0.04f, 0.06f, 0.85f);
            Ui.Round(bg);
            var edge = Ui.GetOrAdd<Outline>(go);
            edge.effectColor = new Color(1, 1, 1, 0.14f);
            input.textComponent.color = Theme.Text;
            ph.color = new Color(Theme.TextDim.r, Theme.TextDim.g, Theme.TextDim.b, 0.7f);
            ph.fontStyle = FontStyles.Italic;
            input.caretColor = Theme.Gold;
            input.customCaretColor = true;
            input.selectionColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.35f);
            return input;
        }

        void Reload()
        {
            allDecks = DeckLibrary.List(repoRoot);
            decks = allDecks.Where(d => DeckLegality.Playable(d, repoRoot)).ToList();
            models.Clear(); // decks may have been edited or imported
            // Decks Forge hasn't judged yet (new, imported or edited) are checked in the background, then appear.
            DeckLegality.CheckUnchecked(allDecks.Where(d => !DeckLegality.IsDevDeck(d, repoRoot)),
                ForgeServerSettings.CreateDefault(Application.dataPath), () =>
                {
                    if (root == null || !root.gameObject.activeInHierarchy) return;
                    Reload();
                    if (decksPage.gameObject.activeSelf) RedrawTiles();
                });
            if (myDeck == null || !decks.Contains(myDeck)) myDeck = decks.FirstOrDefault();
            if (aiDecks.Count == 0) SetOpponents(1);
            for (int i = 0; i < aiDecks.Count; i++) if (!decks.Contains(aiDecks[i])) aiDecks[i] = Pick(i + 1);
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
            if (deckList == null) return;
            Ui.Clear(deckList);
            foreach (string d in decks)
            {
                string deck = d;
                DeckTile(deckList, d, d == myDeck, () => { myDeck = deck; Redraw(); }, "Deck " + DeckLibrary.DisplayName(d));
            }
            var mine = myDeck == null ? null : Model(myDeck).Commanders.FirstOrDefault();
            backdrop.enabled = false;
            if (mine != null)
                CardImages.Instance.Get(mine.Name, mine.Printing, tex =>
                {
                    backdrop.texture = tex;
                    backdrop.color = new Color(0.55f, 0.55f, 0.6f);
                    backdrop.enabled = true;
                });
            Ui.Clear(modeRow);
            Choice(modeRow, "Commander", !overlord, () => { overlord = false; SetOpponents(Math.Max(1, aiDecks.Count)); }, TipCommander);
            Choice(modeRow, "Eldrazi Overlord", overlord, () =>
            {
                overlord = true;
                // The boss plays the three-commander Overlord deck by default.
                string boss = decks.FirstOrDefault(d => DeckLibrary.DisplayName(d) == "eldrazi-overlord");
                if (boss != null && aiDecks.Count > 0) aiDecks[0] = boss;
                Redraw();
            }, TipOverlord);
            Ui.Clear(countRow);
            for (int n = 1; n <= 3; n++)
            {
                int count = n;
                string label = overlord ? (n - 1) + (n == 2 ? " ally" : " allies") : n + (n == 1 ? " opponent" : " opponents");
                Choice(countRow, label, aiDecks.Count == n, () => SetOpponents(count));
            }
            // Tabs.
            Ui.Clear(tabRow);
            if (!Preferences.DevMode) testing = false;
            Tab(tabRow, "VS AI", !online && !testing, () => { online = false; testing = false; Redraw(); }, null);
            Tab(tabRow, "ONLINE", online && !testing, () => { online = true; testing = false; Redraw(); }, null);
            if (Preferences.DevMode) Tab(tabRow, "TEST", testing, () => { testing = true; Redraw(); }, null);
            tabRow.sizeDelta = new Vector2(Preferences.DevMode ? 640 : 480, 52);
            aiPane.gameObject.SetActive(!online && !testing);
            onlinePane.gameObject.SetActive(online && !testing);
            testPane.gameObject.SetActive(testing);
            if (testing) DrawBoards();

            // Host: mode, friends (1-3), AI players (as many as the table has room for: 4 seats).
            // Four seats at most. In Overlord the boss takes one, so AI here are your allies.
            friends = Math.Min(friends, overlord ? 2 : 3);
            int maxAi = (overlord ? 2 : 3) - friends;
            onlineAi = Math.Max(0, Math.Min(onlineAi, maxAi));
            Ui.Clear(hostModeRow);
            Choice(hostModeRow, "Commander", !overlord, () => { overlord = false; Redraw(); }, TipCommander);
            Choice(hostModeRow, "Eldrazi Overlord", overlord, () => { overlord = true; Redraw(); }, TipOverlord);
            Ui.Clear(hostFriendsRow);
            RowLabel(hostFriendsRow, "Friends", Tip("Friends", "People joining with your invite code. Each brings their own deck."));
            for (int n = 1; n <= (overlord ? 2 : 3); n++)
            {
                int count = n;
                Choice(hostFriendsRow, n.ToString(), friends == n, () => { friends = count; Redraw(); });
            }
            Ui.Clear(hostAiRow);
            RowLabel(hostAiRow, "AI", overlord
                ? Tip("AI allies", "Computer players on your team. The Overlord is added on top.")
                : Tip("AI players", "Computer players filling the other seats. They use decks from your list."));
            for (int n = 0; n <= maxAi; n++)
            {
                int count = n;
                Choice(hostAiRow, n.ToString(), onlineAi == n, () => { onlineAi = count; Redraw(); });
            }
            Ui.Clear(hostDifficultyRow);
            hostDifficultyRow.gameObject.SetActive(overlord);
            foreach (string d in GameSetup.OverlordDifficulties.Keys)
            {
                string level = d;
                Choice(hostDifficultyRow, level, difficulty == level, () => { difficulty = level; Redraw(); }, TipDifficulty(level));
            }
            Ui.Clear(difficultyRow);
            difficultyRow.gameObject.SetActive(overlord);
            foreach (string d in GameSetup.OverlordDifficulties.Keys)
            {
                string level = d;
                Choice(difficultyRow, level, difficulty == level, () => { difficulty = level; Redraw(); }, TipDifficulty(level));
            }
            Ui.Clear(opponents);
            for (int i = 0; i < aiDecks.Count; i++)
            {
                int index = i;
                string role = overlord ? (i == 0 ? "Overlord" : "Ally " + i) : "AI " + (i + 1);
                Seat(opponents, role, aiDecks[i], () =>
                {
                    aiDecks[index] = decks[(decks.IndexOf(aiDecks[index]) + 1) % decks.Count];
                    Redraw();
                });
            }
        }

        void SaveImport()
        {
            // Saved in our own format, so Forge and the editor read the same thing whatever Moxfield export was pasted.
            var parsed = DeckModel.Parse(importName.text, importText.text);
            string error = null;
            if (parsed.Main.Count + parsed.Commanders.Count == 0) error = "No cards found. Paste the list Moxfield exports.";
            bool guessed = parsed.Commanders.Count == 0 && parsed.Main.Count > 0;
            if (guessed) parsed.MakeCommander(parsed.Main[0]); // plain-text exports put the commander first, without a header
            string path = error == null ? DeckLibrary.Save(importName.text, parsed.ToText(), out error) : null;
            if (path == null) { importStatus.text = "<color=#F87171>" + error + "</color>"; return; }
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
            if (myDeck == null || aiDecks.Any(d => d == null)) return;
            onStart(overlord
                ? GameSetup.Overlord(myDeck, aiDecks.Skip(1), aiDecks[0], difficulty)
                : GameSetup.Commander(myDeck, aiDecks));
        }

        /// <summary>Campaign: host a run (true = resume the saved one). Set by the app.</summary>
        public Action<bool> CampaignHost;
        /// <summary>Campaign: join a friend's run (hosts, port, join code, name). Set by the app.</summary>
        public Action<string, int, string, string> CampaignJoin;
        RectTransform campaignPage;
        Button resumeRun;
        TMP_InputField campaignInvite, campaignName;
        TextMeshProUGUI campaignStatus;

        void JoinCampaign()
        {
            var decoded = InviteCode.Decode(campaignInvite.text, out string error);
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
            b.GetComponent<Image>().color = selected ? new Color(0.36f, 0.27f, 0.1f, 0.95f) : new Color(0.08f, 0.1f, 0.13f, 0.6f);
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            t.text = "<b>" + name + "</b>" + (string.IsNullOrEmpty(about) ? "" : "\n<size=14><color=#9AA3B5>" + about + "</color></size>");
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
            if (myDeck == null) return;
            var ai = Enumerable.Range(1, onlineAi).Select(Pick).Where(d => d != null).ToList();
            if (overlord)
            {
                string boss = decks.FirstOrDefault(d => DeckLibrary.DisplayName(d) == "eldrazi-overlord") ?? Pick(1);
                onStart(GameSetup.Overlord(myDeck, ai, boss, difficulty, friends));
            }
            else onStart(GameSetup.Commander(myDeck, ai, friends));
        }

        /// <summary>Joins with the invite code: every address in it is tried, best first.</summary>
        void Join()
        {
            if (myDeck == null) return;
            var decoded = InviteCode.Decode(inviteField.text, out string error);
            if (decoded == null || decoded.Addresses.Count == 0)
            {
                joinStatus.text = "<color=#F87171>" + (error ?? "The invite code has no address.") + "</color>";
                return;
            }
            joinStatus.text = "";
            string name = nameField.text.Trim().Length > 0 ? nameField.text.Trim() : "Friend";
            PlayerPrefs.SetString("PlayerName", name);
            string hosts = string.Join(",", decoded.Addresses.OrderBy(InviteCode.Rank).Select(a => a.ToString()));
            onJoin(hosts, decoded.Port, decoded.JoinCode, myDeck, name);
        }

        // ---- Play page pieces ----

        /// <summary>Tooltip text: a bold name, then one short line on what it does.</summary>
        static string Tip(string title, string body) => "<b>" + title + "</b>\n<color=#C9CED8>" + body + "</color>";

        static readonly string TipCommander = Tip("Commander", "Free-for-all. Last player standing wins.");
        static readonly string TipOverlord = Tip("Eldrazi Overlord", "Co-op: your team shares one turn and fights a boss deck.");

        /// <summary>What a difficulty actually changes: the boss emblems it starts with.</summary>
        static string TipDifficulty(string level)
        {
            var emblems = GameSetup.OverlordDifficulties.TryGetValue(level, out var e) ? e : new string[0];
            return Tip(level, emblems.Length == 0
                ? "The Overlord starts with no emblems."
                : "The Overlord starts with: " + string.Join(", ", emblems.Select(x => x.Replace("Boss Emblem - ", ""))) + ".");
        }

        /// <summary>A big tab (VS AI / ONLINE): gold when selected.</summary>
        static void Tab(RectTransform row, string label, bool selected, Action onClick, string tip)
        {
            Choice(row, label, selected, onClick, tip);
            var t = row.GetChild(row.childCount - 1).GetComponentInChildren<TextMeshProUGUI>();
            t.fontSize = 20;
            t.characterSpacing = 10;
            if (Theme.Display != null) t.font = Theme.Display;
        }

        /// <summary>The page's main button, bottom right.</summary>
        static void BigButton(Button b)
        {
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
            rt.sizeDelta = new Vector2(300, 84);
            rt.anchoredPosition = new Vector2(0, 40);
            b.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 14;
            Ui.Glow(rt, new Color(0, 0, 0, 0.6f), 16, new Vector2(0, -6));
        }

        /// <summary>A dark glass card (host / join) across part of the lower page; its button names it.</summary>
        /// <summary>New run's difficulty (saved): each hero's starting health. A resumed run keeps its own.</summary>
        void FillCampaignDifficulty()
        {
            Ui.Clear(campaignDifficultyRow);
            string current = PlayerPrefs.GetString("CampaignDifficulty", "Medium");
            RowLabel(campaignDifficultyRow, "New run", Tip("Difficulty", "Starting health for every hero, and lives: fights the team can lose " +
                "(a lost fight gives no reward). Resuming keeps the run's own."));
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
        void HowToConnect(RectTransform page)
        {
            var b = Ui.Button(page, "How to connect", () => OnlineHelp.Show(canvasRoot), 17, "How to connect");
            Theme.Ghost(b);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1, 0.44f);
            rt.pivot = new Vector2(1, 0);
            rt.anchoredPosition = new Vector2(0, 12);
            rt.sizeDelta = new Vector2(200, 40);
        }

        static RectTransform Card(RectTransform page, string title, float x0, float x1)
        {
            var card = Ui.Round(Ui.Panel(page, title, new Color(0.03f, 0.04f, 0.06f, 0.72f))).rectTransform;
            Ui.Anchor(card, x0, 0.04f, x1, 0.44f);
            var edge = card.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.25f);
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

        static void RowLabel(RectTransform row, string text, string tip)
        {
            var t = Ui.Text(row, text, 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Label");
            Tooltip.Attach(t, tip);
            Ui.Size(t, 80, -1, 0);
        }

        /// <summary>A card's heading (and an optional line under it), top left inside it.</summary>
        static void CardText(RectTransform card, string title, string about)
        {
            var t = Ui.Text(card, title, 18, Theme.Gold, TextAlignmentOptions.TopLeft, "Title");
            t.characterSpacing = 6;
            Ui.Anchor(t.rectTransform, 0, 1, 1, 1);
            t.rectTransform.offsetMin = new Vector2(24, -50);
            t.rectTransform.offsetMax = new Vector2(-24, -20);
            if (about == null) return;
            var a = Ui.Text(card, about, 16, Theme.TextDim, TextAlignmentOptions.TopLeft, "About");
            Ui.Anchor(a.rectTransform, 0, 1, 1, 1);
            a.rectTransform.offsetMin = new Vector2(24, -130);
            a.rectTransform.offsetMax = new Vector2(-24, -56);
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
            rt.sizeDelta = new Vector2(220, 64);
            rt.anchoredPosition = new Vector2(-24, 24);
            b.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 12;
        }
    }
}
