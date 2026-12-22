using System;
using System.IO;
using System.Linq;
using MTGFabric.Cards;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The Test table's tools, docked on the left edge (F2 or the tab opens and closes it): find any card and put it
    /// in a player's hand, battlefield, graveyard, exile or library; change life; add mana; untap everything; reset
    /// the board or save the current one. Forge does every change (developer tools in DevTools.java).
    /// </summary>
    public sealed class DevPanel
    {
        static readonly string[] Zones = { "Hand", "Battlefield", "Graveyard", "Exile", "Library" };
        static readonly int[] Counts = { 1, 2, 3, 5 };

        readonly GameSession session;
        readonly string boardFile, saveFolder;
        readonly RectTransform panel, tab, results, playerRow, zoneRow, countRow, optionRow, lifeRow;
        readonly TMP_InputField search;
        readonly TextMeshProUGUI status;
        int playerId = -1, count = 1;
        string zone = "Battlefield", shownQuery;
        bool tapped, sick;

        public DevPanel(RectTransform root, GameSession session, string boardFile, string saveFolder, Action restart)
        {
            this.session = session;
            this.boardFile = boardFile;
            this.saveFolder = saveFolder;

            tab = Ui.Button(root, "DEV", Toggle, 13, "Dev tab").GetComponent<RectTransform>();
            tab.GetComponent<Image>().color = new Color(0.08f, 0.3f, 0.21f, 0.9f);
            tab.GetComponentInChildren<TextMeshProUGUI>().color = Theme.Gold;
            tab.anchorMin = tab.anchorMax = tab.pivot = new Vector2(0, 0.5f);
            tab.sizeDelta = new Vector2(44, 28);
            tab.anchoredPosition = new Vector2(6, 120);
            Tooltip.Attach(tab.GetComponent<Image>(), "<b>Developer tools</b>\n<color=#D6CEBF>F2</color>");

            panel = Ui.Round(Ui.Panel(root, "Dev panel", new Color(0.036f, 0.042f, 0.039f, 0.94f))).rectTransform;
            panel.anchorMin = new Vector2(0, 0.5f);
            panel.anchorMax = new Vector2(0, 0.5f);
            panel.pivot = new Vector2(0, 0.5f);
            panel.sizeDelta = new Vector2(340, 640);
            panel.anchoredPosition = new Vector2(56, 40);
            panel.gameObject.AddComponent<Outline>().effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.3f);
            Ui.VCol(panel, 6, 12);

            search = MenuScreen.Input(panel, "Find a card...", false);
            Ui.Size(search, -1, 40);
            search.onValueChanged.AddListener(_ => Search());
            search.onSubmit.AddListener(_ => { var first = results.childCount > 0 ? results.GetChild(0).GetComponent<Button>() : null; first?.onClick.Invoke(); });
            results = Ui.Rect(panel, "Results");
            Ui.VCol(results, 2, 0);
            Ui.Size(results, -1, 6 * 32);

            playerRow = Row("Player");
            zoneRow = Row("Zone");
            countRow = Row("Count");
            optionRow = Row("Options");
            lifeRow = Row("Life");

            var tools = Ui.Rect(panel, "Tools");
            Ui.Size(tools, -1, 40);
            Ui.HRow(tools, 6, 0, TextAnchor.MiddleLeft, true);
            Tool(tools, "Mana", () => session.Dev("mana", o => o["playerId"] = Player()));
            Tool(tools, "Untap all", () => session.Dev("untapAll"));
            var tools2 = Ui.Rect(panel, "Tools 2");
            Ui.Size(tools2, -1, 40);
            Ui.HRow(tools2, 6, 0, TextAnchor.MiddleLeft, true);
            // A fresh test game: the board goes in at the start of the first turn, the only safe moment in Forge.
            Tool(tools2, boardFile != null ? "Reset board" : "Restart", restart);
            Tool(tools2, "Save board", () => session.Dev("saveBoard"));

            status = Ui.Text(panel, "", 14, Theme.TextDim, TextAlignmentOptions.TopLeft, "Status");
            Ui.Size(status, -1, 40);

            session.DevBoard += Save;
            session.Changed += Redraw;
            session.Changed += SkipOpening;
            panel.gameObject.SetActive(false);
            Redraw();
        }

        /// <summary>
        /// With a saved board, the coin toss and the opening hand don't matter (the board replaces them at the start of
        /// the first turn), so the test table answers them: Play (or, with more seats, you start), Keep.
        /// </summary>
        void SkipOpening()
        {
            if (boardFile == null || session.PendingRequest != null) return;
            // With more than two seats, the toss winner picks who starts (a portrait, no OK): you start.
            var me = session.Me;
            if (me != null && (session.Prompt?.message ?? "").Contains("start this game")
                && session.Selection.selectablePlayerIds.Contains(me.id) && answered.Add("starter"))
            {
                session.ClickPlayer(me.id);
                return;
            }
            if (!session.Buttons.ok.enabled) return;
            string label = session.Buttons.ok.label;
            // Once each: the buttons stay until Forge's answer arrives, and a second OK would land on the next question.
            if ((label == "Play" || label == "Keep") && answered.Add(label)) session.PressOk();
        }

        readonly System.Collections.Generic.HashSet<string> answered = new System.Collections.Generic.HashSet<string>();

        public void Toggle()
        {
            panel.gameObject.SetActive(!panel.gameObject.activeSelf);
            panel.SetAsLastSibling();
            tab.SetAsLastSibling();
            if (panel.gameObject.activeSelf) { search.ActivateInputField(); Redraw(); }
        }

        public bool Open => panel.gameObject.activeSelf;

        RectTransform Row(string name)
        {
            var row = Ui.Rect(panel, name);
            Ui.Size(row, -1, 34);
            Ui.HRow(row, 4, 0, TextAnchor.MiddleLeft, true);
            return row;
        }

        static void Tool(RectTransform row, string label, Action onClick)
        {
            var b = Ui.Button(row, label, () => onClick(), 15);
            Theme.Ghost(b);
        }

        int Player() => playerId >= 0 ? playerId : session.Me?.id ?? 0;

        void Redraw()
        {
            if (!panel.gameObject.activeSelf || session.State == null) return;
            Ui.Clear(playerRow);
            foreach (var p in session.State.players)
            {
                int id = p.id;
                string label = session.MyPlayerIds.Contains(id) ? "Me" : Short(p.name);
                MenuScreen.Choice(playerRow, label, Player() == id, () => { playerId = id; Redraw(); });
            }
            Ui.Clear(zoneRow);
            foreach (string z in Zones)
            {
                string zz = z;
                MenuScreen.Choice(zoneRow, z == "Battlefield" ? "Field" : z == "Graveyard" ? "Grave" : z == "Library" ? "Top" : z,
                    zone == z, () => { zone = zz; Redraw(); },
                    z == "Library" ? "<b>Library</b>\n<color=#D6CEBF>On top: the next draw.</color>" : null);
            }
            Ui.Clear(countRow);
            foreach (int n in Counts)
            {
                int nn = n;
                MenuScreen.Choice(countRow, "×" + n, count == n, () => { count = nn; Redraw(); });
            }
            Ui.Clear(optionRow);
            optionRow.gameObject.SetActive(zone == "Battlefield");
            MenuScreen.Choice(optionRow, "Tapped", tapped, () => { tapped = !tapped; Redraw(); });
            MenuScreen.Choice(optionRow, "Summoning sick", sick, () => { sick = !sick; Redraw(); },
                "<b>Summoning sick</b>\n<color=#D6CEBF>Off: creatures can attack and tap right away.</color>");
            Ui.Clear(lifeRow);
            var who = session.FindPlayer(Player());
            int life = who?.life ?? 0;
            foreach (int d in new[] { -10, -1, 1, 10 })
            {
                int dd = d;
                MenuScreen.Choice(lifeRow, (d > 0 ? "+" : "−") + Math.Abs(d), false,
                    () => session.Dev("setLife", o => { o["playerId"] = Player(); o["life"] = life + dd; }));
            }
        }

        static string Short(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            int i = name.IndexOf(" (", StringComparison.Ordinal);
            return i > 0 ? name.Substring(0, i) : name;
        }

        void Search()
        {
            string text = search.text.Trim();
            if (text.Length < 2) { Ui.Clear(results); return; }
            string q = text;
            shownQuery = q;
            CardData.Instance.Search(q, found =>
            {
                if (q != shownQuery) return;
                Ui.Clear(results);
                foreach (var c in found.Take(6))
                {
                    string name = CardData.Front(c.name);
                    var b = Ui.Button(results, "", () => Add(name), 15, "Result " + name);
                    b.GetComponent<Image>().color = new Color(0.09f, 0.103f, 0.096f, 0.8f);
                    var t = b.GetComponentInChildren<TextMeshProUGUI>();
                    t.text = name + "  <color=#949B91><size=12>" + (c.type_line ?? "") + "</size></color>";
                    t.alignment = TextAlignmentOptions.MidlineLeft;
                    t.overflowMode = TextOverflowModes.Ellipsis;
                    t.rectTransform.offsetMin = new Vector2(10, 0);
                    Ui.Size(b, -1, 30);
                    HoverPreviewFor(b, c.name);
                }
                if (found.Count == 0) status.text = "No card named like \"" + text + "\".";
            });
        }

        static void HoverPreviewFor(Button b, string name)
        {
            // The card text on hover is enough to tell versions apart; the full card preview would cover the board.
            Tooltip.Attach(b.GetComponent<Image>(), "<b>" + name + "</b>");
        }

        void Add(string name)
        {
            session.Dev("addCard", o =>
            {
                o["name"] = name;
                o["playerId"] = Player();
                o["zone"] = zone;
                o["count"] = count;
                o["tapped"] = tapped;
                o["sick"] = sick;
            });
            status.text = "Added " + (count > 1 ? count + " × " : "") + name;
        }

        /// <summary>Writes the board Forge sent to content/devtests/saved/, named by the time.</summary>
        void Save(string text)
        {
            try
            {
                Directory.CreateDirectory(saveFolder);
                string file = Path.Combine(saveFolder, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".txt");
                File.WriteAllText(file, "[metadata]\nName:Saved " + DateTime.Now.ToString("MMM d, HH:mm") + "\n[state]\n" + text);
                status.text = "Saved to " + Path.GetFileName(saveFolder) + "/" + Path.GetFileName(file);
            }
            catch (Exception e)
            {
                status.text = "Couldn't save: " + e.Message;
            }
        }
    }
}
