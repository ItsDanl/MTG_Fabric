using System;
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
        int friends;
        RectTransform friendsRow, joinPopup;
        List<string> decks = new List<string>();
        string myDeck;
        readonly List<string> aiDecks = new List<string>();
        RectTransform deckList, opponents, modeRow, countRow, difficultyRow, playPage, decksPage, tiles, importPopup;
        DeckEditor editor;
        bool overlord;
        string difficulty = "Normal";
        TMP_InputField importName, importText;
        TextMeshProUGUI importStatus;

        public MenuScreen(Transform canvas, string repoRoot, Action<GameSetup> onStart, Action<string, int, string, string, string> onJoin)
        {
            this.repoRoot = repoRoot;
            this.onStart = onStart;
            this.onJoin = onJoin;
            root = Ui.Stretch(Ui.Panel(canvas, "Menu", Theme.Background).rectTransform);
            Build();
        }

        public void Show()
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Reload();
        }

        public void Hide() => root.gameObject.SetActive(false);

        void Build()
        {
            // Navigation rail
            var rail = Ui.Panel(root, "Nav", Theme.Panel).rectTransform;
            Ui.Anchor(rail, 0, 0, 0, 1);
            rail.offsetMax = new Vector2(260, 0);
            var title = Ui.Text(rail, "MTG Fabric", 34, Theme.Text, TextAlignmentOptions.Center);
            Ui.Anchor(title.rectTransform, 0, 0.88f, 1, 0.97f);
            title.fontStyle = FontStyles.Bold;
            var nav = Ui.Rect(rail, "Buttons");
            Ui.Anchor(nav, 0, 0.45f, 1, 0.84f, 16);
            Ui.VCol(nav, 10, 0);
            NavButton(nav, Icons.Game(Icons.CrossedSwords) + "  Play", () => ShowPage(playPage));
            NavButton(nav, Icons.Game(Icons.Cards) + "  Decks", () => ShowPage(decksPage));
            NavButton(nav, Icons.Game(Icons.Player) + "  Join game", ShowJoin);

            // Play page: your deck + game setup
            playPage = Ui.Rect(root, "Play page");
            Ui.Stretch(playPage, 270, 0, 0, 0);
            var yourDeck = Column(playPage, "Your deck", 0.02f, 0.48f);
            deckList = Ui.ScrollList(yourDeck, "Decks", out _);
            Ui.Stretch((RectTransform)deckList.parent, 8, 8, 8, 44);

            var opp = Column(playPage, "Game", 0.5f, 0.98f);
            modeRow = Row(opp, 48);
            countRow = Row(opp, 104);
            friendsRow = Row(opp, 160);
            opponents = Ui.Rect(opp, "Opponent decks");
            Ui.Stretch(opponents, 8, 64, 8, 216);
            Ui.VCol(opponents, 8, 0);
            difficultyRow = Ui.Rect(opp, "Difficulty");
            Ui.Anchor(difficultyRow, 0, 0, 1, 0);
            difficultyRow.offsetMin = new Vector2(8, 8);
            difficultyRow.offsetMax = new Vector2(-8, 56);
            Ui.HRow(difficultyRow, 8, 0, TextAnchor.MiddleLeft, true);

            var start = Ui.Button(playPage, "Start game", Start, 24, "Start game");
            start.GetComponent<Image>().color = Theme.Accent;
            Ui.Anchor((RectTransform)start.transform, 0.38f, 0.03f, 0.62f, 0.1f);

            // Decks page: tiles + import + new, and the editor
            decksPage = Ui.Rect(root, "Decks page");
            Ui.Stretch(decksPage, 270, 0, 0, 0);
            var head = Ui.Rect(decksPage, "Header");
            Ui.Anchor(head, 0, 1, 1, 1);
            head.offsetMin = new Vector2(16, -70);
            head.offsetMax = new Vector2(-16, -14);
            Ui.HRow(head, 12, 0, TextAnchor.MiddleLeft);
            var decksTitle = Ui.Text(head, "Decks", 30, Theme.Text, TextAlignmentOptions.MidlineLeft);
            decksTitle.fontStyle = FontStyles.Bold;
            Ui.Size(decksTitle, -1, -1, 1);
            Ui.Size(Ui.Button(head, "Import from Moxfield", () => { importPopup.gameObject.SetActive(true); importPopup.SetAsLastSibling(); }, 18), 230);
            var newDeck = Ui.Button(head, "New deck", () => editor.Open(null), 18);
            newDeck.GetComponent<Image>().color = Theme.Accent;
            Ui.Size(newDeck, 160);
            tiles = Ui.ScrollList(decksPage, "Tiles", out _);
            Ui.Stretch((RectTransform)tiles.parent, 16, 16, 16, 84);
            UnityEngine.Object.DestroyImmediate(tiles.GetComponent<VerticalLayoutGroup>()); // one layout group per object
            var grid = tiles.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(250, 220);
            grid.spacing = new Vector2(16, 16);
            BuildImportPopup();
            editor = new DeckEditor(root, () => ForgeServerSettings.CreateDefault(Application.dataPath), () => { ShowPage(decksPage); Reload(); });

            BuildJoinPopup();
            ShowPage(playPage);
        }

        static void NavButton(RectTransform nav, string label, Action onClick)
        {
            var b = Ui.Button(nav, label, () => onClick(), 22);
            Ui.Size(b, -1, 58, -1, 0);
            b.GetComponentInChildren<TextMeshProUGUI>().alignment = TextAlignmentOptions.MidlineLeft;
        }

        void ShowPage(RectTransform page)
        {
            playPage.gameObject.SetActive(page == playPage);
            decksPage.gameObject.SetActive(page == decksPage);
            if (page == decksPage) RedrawTiles();
        }

        /// <summary>One tile per deck: commander art, name, card count. Click to edit.</summary>
        void RedrawTiles()
        {
            Ui.Clear(tiles);
            foreach (string file in decks)
            {
                string f = file;
                var model = DeckModel.Load(file);
                var tile = Ui.Panel(tiles, "Tile " + model.Name, Theme.PanelLight);
                var art = Ui.Rect(tile.transform, "Art").gameObject.AddComponent<RawImage>();
                Ui.Anchor(art.rectTransform, 0, 0.22f, 1, 1, 6);
                art.color = new Color(1, 1, 1, 0);
                var commander = model.Commanders.FirstOrDefault();
                if (commander != null)
                    CardImages.Instance.Get(commander.Name, commander.Set, tex =>
                    {
                        if (art == null) return;
                        art.texture = tex;
                        art.uvRect = new Rect(0.08f, 0.45f, 0.84f, 0.45f); // the art box of a card image
                        art.color = Color.white;
                    });
                var label = Ui.Text(tile.transform, "<b>" + model.Name + "</b>\n<size=13><color=#8A93A6>" +
                    (commander?.Name ?? "no commander") + " · " + model.Total + " cards</color></size>", 16, Theme.Text, TextAlignmentOptions.TopLeft);
                Ui.Anchor(label.rectTransform, 0, 0, 1, 0.22f, 6);
                Ui.Clickable(tile.gameObject, () => editor.Open(f));
                if (f.StartsWith(DeckLibrary.UserFolder))
                {
                    var del = Ui.Button(tile.transform, "x", null, 14, "Delete");
                    var rt = (RectTransform)del.transform;
                    rt.anchorMin = rt.anchorMax = new Vector2(1, 1);
                    rt.sizeDelta = new Vector2(30, 30);
                    rt.anchoredPosition = new Vector2(-20, -20);
                    del.onClick.AddListener(() =>
                    {
                        // Two clicks: the first arms the button, the second deletes the file.
                        var t = del.GetComponentInChildren<TextMeshProUGUI>();
                        if (t.text != "Delete?") { t.text = "Delete?"; rt.sizeDelta = new Vector2(80, 30); return; }
                        System.IO.File.Delete(f);
                        Reload();
                        RedrawTiles();
                    });
                }
            }
        }

        void BuildImportPopup()
        {
            importPopup = Ui.Stretch(Ui.Panel(root, "Import popup", new Color(0, 0, 0, 0.6f)).rectTransform);
            var box = Ui.Panel(importPopup, "Box", Theme.Panel).rectTransform;
            Ui.Anchor(box, 0.3f, 0.12f, 0.7f, 0.88f);
            Ui.VCol(box, 8, 16);
            Ui.Size(Ui.Text(box, "Import from Moxfield", 22, Theme.Text), -1, 34, -1, 0);
            Ui.Size(Ui.Text(box, "In Moxfield: Export, then \"Export for MTG Arena\". Copy and paste it below.", 14, Theme.TextDim), -1, 24, -1, 0);
            importName = Input(box, "Deck name", false);
            Ui.Size(importName.GetComponent<RectTransform>(), -1, 40, -1, 0);
            importText = Input(box, "Paste the deck list here", true);
            Ui.Size(importText.GetComponent<RectTransform>(), -1, -1, -1, 1);
            importStatus = Ui.Text(box, "", 14, Theme.TextDim);
            Ui.Size(importStatus, -1, 24, -1, 0);
            var row = Ui.Rect(box, "Buttons");
            Ui.Size(row, -1, 48, -1, 0);
            Ui.HRow(row, 10, 0, TextAnchor.MiddleRight);
            Ui.Size(Ui.Button(row, "Cancel", () => importPopup.gameObject.SetActive(false), 18), 140);
            var save = Ui.Button(row, "Import", SaveImport, 18);
            save.GetComponent<Image>().color = Theme.Accent;
            Ui.Size(save, 140);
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

        static void Choice(RectTransform row, string label, bool selected, Action onClick)
        {
            var b = Ui.Button(row, label, () => onClick(), 16, "Button " + label);
            b.GetComponent<Image>().color = selected ? Theme.PanelActive : Theme.PanelLight;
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
            input.textComponent.alignment = multiline ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;
            input.textComponent.fontSize = 14;
            var ph = (TextMeshProUGUI)input.placeholder;
            ph.text = placeholder;
            ph.fontSize = 14;
            ph.alignment = input.textComponent.alignment;
            return input;
        }

        void Reload()
        {
            decks = DeckLibrary.List(repoRoot);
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
                var row = Ui.Panel(deckList, "Deck " + DeckLibrary.DisplayName(d), d == myDeck ? Theme.PanelActive : Theme.PanelLight);
                Ui.Size(row, -1, 40);
                var t = Ui.Text(row.transform, DeckLibrary.DisplayName(d), 17, d == myDeck ? Color.white : Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Stretch(t.rectTransform, 10, 0, 10, 0);
                Ui.Clickable(row.gameObject, () => { myDeck = deck; Redraw(); });
            }
            Ui.Clear(modeRow);
            Choice(modeRow, "Commander", !overlord, () => { overlord = false; SetOpponents(Math.Max(1, aiDecks.Count)); });
            Choice(modeRow, "Eldrazi Overlord", overlord, () =>
            {
                overlord = true;
                // The boss plays the three-commander Overlord deck by default.
                string boss = decks.FirstOrDefault(d => DeckLibrary.DisplayName(d) == "eldrazi-overlord");
                if (boss != null && aiDecks.Count > 0) aiDecks[0] = boss;
                Redraw();
            });
            Ui.Clear(countRow);
            for (int n = 1; n <= 3; n++)
            {
                int count = n;
                string label = overlord ? (n - 1) + (n == 2 ? " ally" : " allies") : n + (n == 1 ? " opponent" : " opponents");
                Choice(countRow, label, aiDecks.Count == n, () => SetOpponents(count));
            }
            Ui.Clear(friendsRow);
            var friendsLabel = Ui.Text(friendsRow, Icons.Game(Icons.Player) + " Online", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            Ui.Size(friendsLabel, 110, -1, 0);
            for (int n = 0; n <= 3; n++)
            {
                int count = n;
                Choice(friendsRow, n.ToString(), friends == n, () => { friends = count; Redraw(); });
            }
            Ui.Clear(difficultyRow);
            difficultyRow.gameObject.SetActive(overlord);
            foreach (string d in GameSetup.OverlordDifficulties.Keys)
            {
                string level = d;
                Choice(difficultyRow, level, difficulty == level, () => { difficulty = level; Redraw(); });
            }
            Ui.Clear(opponents);
            for (int i = 0; i < aiDecks.Count; i++)
            {
                int index = i;
                string role = overlord ? (i == 0 ? "Overlord" : "Ally " + i) : "AI " + (i + 1);
                var b = Ui.Button(opponents, role + ":  " + DeckLibrary.DisplayName(aiDecks[i] ?? "-"), () =>
                {
                    aiDecks[index] = decks[(decks.IndexOf(aiDecks[index]) + 1) % decks.Count];
                    Redraw();
                }, 17);
                Ui.Size(b, -1, 48);
            }
        }

        void SaveImport()
        {
            string path = DeckLibrary.Save(importName.text, importText.text, out string error);
            if (path == null) { importStatus.text = "<color=#F87171>" + error + "</color>"; return; }
            importStatus.text = "";
            myDeck = path;
            importText.text = "";
            importPopup.gameObject.SetActive(false);
            Reload();
            RedrawTiles();
            editor.Open(path); // show what was imported (and let Forge check it)
        }

        void BuildJoinPopup()
        {
            joinPopup = Ui.Stretch(Ui.Panel(root, "Join popup", new Color(0, 0, 0, 0.6f)).rectTransform);
            var box = Ui.Panel(joinPopup, "Box", Theme.Panel).rectTransform;
            Ui.Anchor(box, 0.35f, 0.3f, 0.65f, 0.72f);
            Ui.VCol(box, 8, 16);
            Ui.Size(Ui.Text(box, "Join a friend's game", 22, Theme.Text), -1, 34, -1, 0);
            var address = Input(box, "Address (e.g. 192.168.1.20 or 192.168.1.20:7777)", false);
            var code = Input(box, "Join code", false);
            var name = Input(box, "Your name", false);
            foreach (var f in new[] { address, code, name }) Ui.Size(f.GetComponent<RectTransform>(), -1, 42, -1, 0);
            var deckHint = Ui.Text(box, "", 15, Theme.TextDim);
            Ui.Size(deckHint, -1, 24, -1, 0);
            var row = Ui.Rect(box, "Buttons");
            Ui.Size(row, -1, 48, -1, 0);
            Ui.HRow(row, 10, 0, TextAnchor.MiddleRight);
            Ui.Size(Ui.Button(row, "Cancel", () => joinPopup.gameObject.SetActive(false), 18), 140);
            var go = Ui.Button(row, "Join", () =>
            {
                string host = address.text.Trim();
                int port = ForgeServerSettings.HostPort;
                int colon = host.LastIndexOf(':');
                if (colon > 0 && int.TryParse(host.Substring(colon + 1), out int p)) { port = p; host = host.Substring(0, colon); }
                if (host.Length == 0 || myDeck == null) return;
                joinPopup.gameObject.SetActive(false);
                onJoin(host, port, code.text.Trim().ToUpperInvariant(), myDeck, name.text.Trim().Length > 0 ? name.text.Trim() : "Friend");
            }, 18);
            go.GetComponent<Image>().color = Theme.Accent;
            Ui.Size(go, 140);
            joinPopup.gameObject.AddComponent<JoinPopupDeck>().Init(() => "Your deck: " + (myDeck == null ? "-" : DeckLibrary.DisplayName(myDeck)), deckHint);
            joinPopup.gameObject.SetActive(false);
        }

        void ShowJoin()
        {
            joinPopup.gameObject.SetActive(true);
            joinPopup.SetAsLastSibling();
        }

        /// <summary>Keeps the "Your deck" line in the join popup current while it is open.</summary>
        sealed class JoinPopupDeck : MonoBehaviour
        {
            Func<string> text;
            TextMeshProUGUI label;
            public void Init(Func<string> text, TextMeshProUGUI label) { this.text = text; this.label = label; }
            void OnEnable() { if (label != null) label.text = text(); }
        }

        void Start()
        {
            if (myDeck == null || aiDecks.Any(d => d == null)) return;
            onStart(overlord
                ? GameSetup.Overlord(myDeck, aiDecks.Skip(1), aiDecks[0], difficulty, friends)
                : GameSetup.Commander(myDeck, aiDecks, friends));
        }
    }
}
