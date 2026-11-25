using System.Collections.Generic;
using System.Linq;
using System.Text;
using MTGFabric.Cards;
using MTGFabric.Game;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The game table (first vertical slice, a simple "Focus view"):
    ///   top bar      turn, active player, phase ladder
    ///   left         history (recent prompts and events)
    ///   centre       opponents' boards on top, your board below, your hand at the bottom
    ///   right        card inspector, stack, Forge's prompt and the OK / Cancel buttons
    /// Everything is redrawn from <see cref="GameSession"/> whenever Forge sends something new.
    /// Clicks only send actions; nothing on screen changes until Forge answers.
    /// </summary>
    public sealed class TableScreen
    {
        static readonly string[] Phases =
        {
            "UNTAP", "UPKEEP", "DRAW", "MAIN1", "COMBAT_BEGIN", "COMBAT_DECLARE_ATTACKERS", "COMBAT_DECLARE_BLOCKERS",
            "COMBAT_FIRST_STRIKE_DAMAGE", "COMBAT_DAMAGE", "COMBAT_END", "MAIN2", "END_OF_TURN", "CLEANUP",
        };
        static readonly string[] PhaseLabels =
            { "Untap", "Upkeep", "Draw", "Main 1", "Combat", "Attack", "Block", "1st Strike", "Damage", "End Combat", "Main 2", "End", "Cleanup" };

        readonly GameSession session;
        readonly RectTransform root;

        TextMeshProUGUI turnText;
        readonly List<Image> phaseChips = new List<Image>();
        readonly Dictionary<(bool myTurn, string phase), Image> stopMarkers = new Dictionary<(bool myTurn, string phase), Image>();
        RectTransform historyContent;
        ScrollRect historyScroll;
        RectTransform opponentsArea;
        RectTransform myInfoBar, myBattlefieldMain, myBattlefieldLands, myHand;
        TextMeshProUGUI inspectorText;
        RawImage inspectorArt;
        RectTransform stackContent;
        TextMeshProUGUI promptText;
        Button okButton, cancelButton;
        Image myInfoImage;
        RequestDialog requestDialog;
        RectTransform noticeLayer, picker;
        Arrows arrows;
        CardPool pool;
        BoardView view = BoardView.Focus;
        RectTransform centreArea, myBoard, tableViewport, tableContent, windowsLayer, viewTools;
        PanZoom panZoom;
        readonly Dictionary<BoardView, Image> viewButtons = new Dictionary<BoardView, Image>();
        RectTransform spotlight, zoom, fxLayer;
        int lastClickedId = -1;
        readonly Dictionary<int, int> lastLife = new Dictionary<int, int>();
        readonly HashSet<int> handIdsBefore = new HashSet<int>();
        int spotlightItemId = -1;
        RectTransform commandZone;
        readonly Dictionary<int, OpponentPanel> panels = new Dictionary<int, OpponentPanel>();
        readonly Dictionary<(int player, string zone), RectTransform> zoneAnchors = new Dictionary<(int player, string zone), RectTransform>();

        sealed class OpponentPanel
        {
            public Image Root;
            public Outline Outline;
            public RectTransform Info, Grid;
        }
        readonly Dictionary<int, RectTransform> cardAnchors = new Dictionary<int, RectTransform>();
        readonly Dictionary<int, RectTransform> playerAnchors = new Dictionary<int, RectTransform>();
        readonly Dictionary<int, RectTransform> stackAnchors = new Dictionary<int, RectTransform>();
        int inspectedId = -1, inspectorArtId = -1;
        int viewPlayerId = -1;   // zone popup opened by the player (-1 = none)
        string viewZone;
        Image flash;
        float flashUntil;
        int lastHistoryCount = -1;

        readonly System.Action onMenu;

        public TableScreen(Transform canvas, GameSession session, System.Action onMenu)
        {
            this.session = session;
            this.onMenu = onMenu;
            root = Ui.Stretch(Ui.Panel(canvas, "Table", Theme.Background).rectTransform);
            Build();
            session.Changed += Refresh;
            session.Notice += ShowNotice;
            session.IncorrectAction += () =>
            {
                Sfx.Play("error");
                var w = pool.Find(lastClickedId);
                if (w != null) w.Shake();
                else flashUntil = Time.time + 0.25f;
            };
            CardWidget.ZoomStarted += ShowZoom;
            CardWidget.ZoomEnded += () => zoom.gameObject.SetActive(false);
        }

        public bool RequestOpen => requestDialog.IsOpen;

        // ------------------------------------------------------------------
        //  Layout (built once)
        // ------------------------------------------------------------------

        void Build()
        {
            // Top bar
            var top = Ui.Panel(root, "Top Bar", Theme.Panel).rectTransform;
            Ui.Anchor(top, 0, 1, 1, 1);
            top.offsetMin = new Vector2(0, -48);
            top.offsetMax = Vector2.zero;
            Ui.HRow(top, 4, 6);
            turnText = Ui.Text(top, "", 18, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(turnText, 330);
            for (int i = 0; i < Phases.Length; i++)
            {
                var chip = Ui.Panel(top, Phases[i], Theme.PanelLight, false);
                Ui.Size(chip, 80);
                var t = Ui.Text(chip.transform, PhaseLabels[i], 14, Theme.TextDim, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform);
                phaseChips.Add(chip);
                if (System.Array.IndexOf(GameSession.StopPhases, Phases[i]) >= 0)
                {
                    string phase = Phases[i];
                    stopMarkers[(false, phase)] = StopMarker(chip.rectTransform, true, () => session.ToggleStop(false, phase));
                    stopMarkers[(true, phase)] = StopMarker(chip.rectTransform, false, () => session.ToggleStop(true, phase));
                }
            }
            foreach (BoardView v in System.Enum.GetValues(typeof(BoardView)))
            {
                var mode = v;
                var b = Ui.Button(top, v.ToString(), () => SetView(mode), 14, "View " + v);
                Ui.Size(b, 74);
                viewButtons[v] = b.GetComponent<Image>();
            }
            var menuButton = Ui.Button(top, Icons.Game(Icons.Cog), () => onMenu(), 22, "Menu");
            Ui.Size(menuButton, 56);

            // Left: history
            var left = Ui.Panel(root, "History", Theme.Panel).rectTransform;
            Ui.Anchor(left, 0, 0, 0, 1);
            left.offsetMin = new Vector2(0, 0);
            left.offsetMax = new Vector2(260, -52);
            var histTitle = Ui.Text(left, "History", 16, Theme.TextDim);
            histTitle.rectTransform.anchorMin = new Vector2(0, 1);
            histTitle.rectTransform.anchorMax = new Vector2(1, 1);
            histTitle.rectTransform.offsetMin = new Vector2(8, -28);
            histTitle.rectTransform.offsetMax = new Vector2(-8, -4);
            historyContent = Ui.ScrollList(left, "History List", out historyScroll);
            Ui.Stretch((RectTransform)historyContent.parent, 0, 0, 0, 30);

            // Right: inspector, stack, prompt + buttons
            var right = Ui.Panel(root, "Right", Theme.Panel).rectTransform;
            Ui.Anchor(right, 1, 0, 1, 1);
            right.offsetMin = new Vector2(-360, 0);
            right.offsetMax = new Vector2(0, -52);

            var inspector = Ui.Panel(right, "Inspector", Theme.PanelLight).rectTransform;
            Ui.Anchor(inspector, 0, 0.46f, 1, 1, 6);
            var artArea = Ui.Rect(inspector, "Art Area"); // the fitter below resizes within its parent
            Ui.Anchor(artArea, 0, 0.45f, 1, 1, 8);
            inspectorArt = Ui.Rect(artArea, "Art").gameObject.AddComponent<RawImage>();
            var fitter = inspectorArt.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = CardWidget.BaseWidth / CardWidget.BaseHeight;
            inspectorArt.enabled = false;
            inspectorText = Ui.Text(inspector, "Hover a card to see its details.", 15, Theme.Text);
            Ui.Stretch(inspectorText.rectTransform, 12, 10, 12, 10);
            inspectorText.overflowMode = TextOverflowModes.Truncate;

            var stackBox = Ui.Panel(right, "Stack", Theme.PanelLight).rectTransform;
            Ui.Anchor(stackBox, 0, 0.32f, 1, 0.46f, 6);
            var stackTitle = Ui.Text(stackBox, "Stack", 15, Theme.TextDim);
            stackTitle.rectTransform.anchorMin = new Vector2(0, 1);
            stackTitle.rectTransform.anchorMax = new Vector2(1, 1);
            stackTitle.rectTransform.offsetMin = new Vector2(8, -24);
            stackTitle.rectTransform.offsetMax = new Vector2(-8, -2);
            stackContent = Ui.ScrollList(stackBox, "Stack List", out _);
            Ui.Stretch((RectTransform)stackContent.parent, 0, 0, 0, 26);

            var promptBox = Ui.Panel(right, "Prompt", Theme.PanelLight).rectTransform;
            Ui.Anchor(promptBox, 0, 0, 1, 0.32f, 6);
            promptText = Ui.Text(promptBox, "", 17, Theme.Text);
            Ui.Stretch(promptText.rectTransform, 12, 128, 12, 10);
            var buttons = Ui.Rect(promptBox, "Buttons");
            Ui.Anchor(buttons, 0, 0, 1, 0);
            buttons.offsetMin = new Vector2(8, 8);
            buttons.offsetMax = new Vector2(-8, 120);
            Ui.VCol(buttons, 6, 0);
            okButton = Ui.Button(buttons, "OK", () => session.PressOk(), 20, "OK");
            Ui.Size(okButton, -1, 52);
            okButton.GetComponent<Image>().color = Theme.Accent;
            // Forge relabels this button by context: Cancel / End Turn / Mulligan / Undo / No blocks...
            // (Z also sends Forge's undo; see FabricApp.HandleKeyboard.)
            cancelButton = Ui.Button(buttons, "Cancel", () => session.PressCancel(), 18, "Cancel");
            Ui.Size(cancelButton, -1, 52);

            // Centre
            var centre = Ui.Rect(root, "Centre");
            Ui.Stretch(centre, 264, 0, 364, 52);
            centreArea = centre;

            opponentsArea = Ui.Rect(centre, "Opponents");
            Ui.Anchor(opponentsArea, 0, 0.56f, 1, 1, 2);
            Ui.HRow(opponentsArea, 6, 0, TextAnchor.UpperLeft, true);

            var me = Ui.Panel(centre, "My Board", Theme.Panel).rectTransform;
            Ui.Anchor(me, 0, 0.215f, 1, 0.56f, 2);
            myBoard = me;
            myInfoImage = me.GetComponent<Image>();
            myInfoBar = Ui.Rect(me, "Info");
            Ui.Anchor(myInfoBar, 0, 1, 1, 1);
            myInfoBar.offsetMin = new Vector2(6, -34);
            myInfoBar.offsetMax = new Vector2(-6, -2);
            Ui.HRow(myInfoBar, 10, 0);
            myBattlefieldMain = Grid(me, "Battlefield", 0.42f, 1, 36);
            myBattlefieldLands = Grid(me, "Lands", 0, 0.42f, 0);

            // Table view: every board on one pannable, zoomable table. Windows view: opponents as windows.
            var viewport = Ui.Panel(centre, "Table View", new Color(0, 0, 0, 0.001f));
            tableViewport = viewport.rectTransform;
            Ui.Anchor(tableViewport, 0, 0.215f, 1, 1, 2);
            viewport.gameObject.AddComponent<RectMask2D>();
            tableContent = Ui.Rect(tableViewport, "Table");
            Ui.Stretch(tableContent);
            var tableGrid = tableContent.gameObject.AddComponent<GridLayoutGroup>();
            tableGrid.spacing = new Vector2(8, 8);
            tableGrid.childAlignment = TextAnchor.MiddleCenter;
            panZoom = viewport.gameObject.AddComponent<PanZoom>();
            panZoom.Content = tableContent;
            tableViewport.gameObject.SetActive(false);
            windowsLayer = Ui.Rect(centre, "Windows");
            Ui.Anchor(windowsLayer, 0, 0.215f, 1, 1, 2);
            windowsLayer.gameObject.SetActive(false);
            viewTools = Ui.Rect(centre, "View Tools");
            viewTools.anchorMin = viewTools.anchorMax = viewTools.pivot = new Vector2(1, 1);
            viewTools.sizeDelta = new Vector2(150, 34);
            viewTools.anchoredPosition = new Vector2(-8, -6);
            Ui.HRow(viewTools, 6, 0, TextAnchor.MiddleRight);

            var hand = Ui.Panel(centre, "Hand", new Color(0, 0, 0, 0.25f)).rectTransform;
            Ui.Anchor(hand, 0, 0, 1, 0.215f, 2);
            // Command zone (Arena Brawl-style): its own framed slot left of the hand.
            var cz = Ui.Panel(hand, "Command Zone", new Color(0.88f, 0.76f, 0.46f, 0.10f));
            Ui.Anchor(cz.rectTransform, 0, 0, 0, 1);
            cz.rectTransform.offsetMin = new Vector2(4, 4);
            cz.rectTransform.offsetMax = new Vector2(4 + CardWidget.BaseHeight + 16, -4);
            var czOutline = cz.gameObject.AddComponent<Outline>();
            czOutline.effectColor = new Color(0.88f, 0.76f, 0.46f, 0.55f);
            czOutline.effectDistance = new Vector2(2, 2);
            var crown = Ui.Text(cz.transform, Icons.Game(Icons.Crown), 40, new Color(0.88f, 0.76f, 0.46f, 0.25f), TextAlignmentOptions.Center, "Empty");
            Ui.Stretch(crown.rectTransform);
            commandZone = Ui.Rect(cz.transform, "Cards");
            Ui.Stretch(commandZone, 4, 4, 4, 4);
            Ui.HRow(commandZone, 2, 0, TextAnchor.MiddleCenter);
            myHand = Ui.Rect(hand, "Cards");
            Ui.Stretch(myHand, CardWidget.BaseHeight + 28, 4, 4, 4);
            Ui.HRow(myHand, 4, 2, TextAnchor.MiddleCenter);

            // Overlays
            flash = Ui.Panel(root, "Incorrect Flash", new Color(Theme.Danger.r, Theme.Danger.g, Theme.Danger.b, 0.18f), false);
            Ui.Stretch(flash.rectTransform);
            flash.enabled = false;
            arrows = new Arrows(Ui.Stretch(Ui.Rect(root, "Arrows")));
            fxLayer = Ui.Stretch(Ui.Rect(root, "Card FX"));
            pool = new CardPool(fxLayer, Inspect, ClickCard);
            spotlight = Ui.Rect(root, "Stack Spotlight");
            Ui.Anchor(spotlight, 1, 0.5f, 1, 0.5f);
            spotlight.pivot = new Vector2(1, 0.5f);
            spotlight.sizeDelta = new Vector2(CardWidget.BaseWidth * 2.4f + 24, CardWidget.BaseHeight * 2.4f + 70);
            spotlight.anchoredPosition = new Vector2(-380, 40); // just left of the right-hand column
            spotlight.gameObject.SetActive(false);
            picker = Ui.Stretch(Ui.Panel(root, "Card Picker", new Color(0, 0, 0, 0.55f)).rectTransform);
            picker.gameObject.SetActive(false);
            requestDialog = new RequestDialog(root, session, Inspect);
            noticeLayer = Ui.Rect(root, "Notices");
            Ui.Stretch(noticeLayer);
            ApplyView();
        }

        /// <summary>A thin bar on the top or bottom edge of a phase chip; clicking that half toggles the stop.</summary>
        static Image StopMarker(RectTransform chip, bool top, System.Action toggle)
        {
            var half = Ui.Rect(chip, top ? "Stop opponents" : "Stop mine");
            Ui.Anchor(half, 0, top ? 0.5f : 0, 1, top ? 1 : 0.5f);
            var hit = half.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            Ui.Clickable(half.gameObject, toggle);
            var bar = Ui.Panel(half, "Marker", Color.clear, false);
            bar.rectTransform.anchorMin = new Vector2(0.2f, top ? 1 : 0);
            bar.rectTransform.anchorMax = new Vector2(0.8f, top ? 1 : 0);
            bar.rectTransform.sizeDelta = new Vector2(0, 4);
            bar.rectTransform.anchoredPosition = new Vector2(0, top ? -3 : 3);
            return bar;
        }

        static RectTransform Grid(RectTransform parent, string name, float y0, float y1, float topPad)
        {
            var rt = Ui.Rect(parent, name);
            Ui.Anchor(rt, 0, y0, 1, y1);
            rt.offsetMin = new Vector2(6, 2);
            rt.offsetMax = new Vector2(-6, -topPad);
            var g = rt.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(CardWidget.BaseHeight * 0.75f, CardWidget.BaseHeight * 0.75f);
            g.spacing = new Vector2(2, 2);
            g.childAlignment = TextAnchor.UpperLeft;
            rt.gameObject.AddComponent<RectMask2D>();
            return rt;
        }

        // ------------------------------------------------------------------
        //  Per-frame (keyboard, flash)
        // ------------------------------------------------------------------

        public void Tick()
        {
            flash.enabled = Time.time < flashUntil;
        }

        // ------------------------------------------------------------------
        //  Redraw from the session
        // ------------------------------------------------------------------

        void Refresh()
        {
            var s = session.State;
            RefreshTopBar(s);
            RefreshHistory();
            RefreshPrompt();
            cardAnchors.Clear();
            playerAnchors.Clear();
            stackAnchors.Clear();
            zoneAnchors.Clear();
            if (s != null)
            {
                pool.Begin();
                RefreshOpponents(s);
                RefreshMe(s);
                RefreshStack(s);
                PlaceAttachments(s);
                pool.End(ExitTarget, EntrySource, Moved);
                LifeChanges(s);
            }
            RefreshPicker();
            RefreshSpotlight(s);
            RefreshArrows(s);
            var inspected = session.FindCard(inspectedId);
            if (inspected != null) Inspect(inspected); // keep the inspector in sync with Forge's latest state
            else if (inspectedId >= 0) { inspectedId = inspectorArtId = -1; inspectorArt.enabled = false; inspectorText.text = "Hover a card to see its details."; inspectorText.rectTransform.anchorMax = Vector2.one; }
            requestDialog.Refresh();
        }

        /// <summary>
        /// Card popup. Forge's picks come first: Forge lets players pick cards from any zone (library search,
        /// graveyard, exile...), and cards the table doesn't draw are shown here with Forge's prompt and buttons.
        /// Otherwise it shows the zone the player opened (graveyard / exile), if any.
        /// </summary>
        void RefreshPicker()
        {
            Ui.Clear(picker);
            var forgeCards = session.Selection.selectableCardIds.Concat(session.Selection.chosenIds)
                .Distinct().Where(id => !IsOnTable(id)).Select(session.FindCard).Where(c => c != null).ToList();
            var viewed = session.FindPlayer(viewPlayerId);
            picker.gameObject.SetActive(session.GameOver == null && (forgeCards.Count > 0 || viewed != null));
            if (!picker.gameObject.activeSelf) return;

            if (forgeCards.Count > 0)
            {
                var b = session.Buttons;
                ShowPopup(session.Prompt?.message ?? "", forgeCards, row =>
                {
                    var ok = Ui.Button(row, string.IsNullOrEmpty(b.ok.label) ? "OK" : b.ok.label, () => session.PressOk(), 18);
                    Ui.Size(ok, 200);
                    ok.interactable = b.ok.enabled;
                    ok.GetComponent<Image>().color = Theme.Accent;
                    var cancel = Ui.Button(row, string.IsNullOrEmpty(b.cancel.label) ? "Cancel" : b.cancel.label, () => session.PressCancel(), 18);
                    Ui.Size(cancel, 200);
                    cancel.interactable = b.cancel.enabled;
                });
                return;
            }

            var cards = viewZone == "exile" ? viewed.exile : viewed.graveyard;
            string title = viewed.name + " — " + (viewZone == "exile" ? "Exile" : "Graveyard") + " (" + cards.Count + ")";
            ShowPopup(cards.Count == 0 ? title + "\n<color=#8A93A6>Empty.</color>" : title, cards, row =>
            {
                var close = Ui.Button(row, "Close", () => { viewPlayerId = -1; Refresh(); }, 18, "Close");
                Ui.Size(close, 200);
            });
        }

        void ShowPopup(string title, List<CardState> cards, System.Action<RectTransform> buttons)
        {
            var box = Ui.Panel(picker, "Box", Theme.Panel).rectTransform;
            Ui.Anchor(box, 0.15f, 0.15f, 0.85f, 0.85f);
            Ui.VCol(box, 8, 16);
            Ui.Text(box, title, 20, Theme.Text);
            var list = Ui.ScrollList(box, "Cards", out _);
            Ui.Size(list.parent.GetComponent<Image>(), -1, -1, -1, 1);
            Object.DestroyImmediate(list.GetComponent<VerticalLayoutGroup>()); // one layout group per object
            var grid = list.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(CardWidget.BaseHeight, CardWidget.BaseHeight);
            grid.spacing = new Vector2(6, 6);
            foreach (var c in cards)
                CardWidget.Create(list, c, session.HighlightFor(c.id), 1f, Inspect, ClickCard);

            var row = Ui.Rect(box, "Buttons");
            Ui.Size(row, -1, 52, -1, 0); // fixed height: no share of leftover space
            Ui.HRow(row, 10, 0, TextAnchor.MiddleRight);
            buttons(row);
        }

        /// <summary>True if the table already draws this card (battlefields, your hand, your commanders).</summary>
        bool IsOnTable(int id)
        {
            var me = session.Me;
            if (session.State == null) return false;
            if (session.State.players.Any(p => p.battlefield.Any(c => c.id == id))) return true;
            return me != null && (me.hand.Any(c => c.id == id) || (me.commanderIds.Contains(id) && me.command.Any(c => c.id == id)));
        }

        void RefreshTopBar(StateMessage s)
        {
            if (s == null) { turnText.text = "Waiting for the game to start..."; return; }
            var active = session.FindPlayer(s.activePlayerId);
            bool mine = active != null && session.MyPlayerIds.Contains(active.id);
            turnText.text = $"Turn {s.turn}  ·  " + (active == null ? "-" : mine ? "<color=#5B8DEF>Your turn</color>" : active.name + "'s turn");
            for (int i = 0; i < Phases.Length; i++)
            {
                bool current = s.phase == Phases[i];
                phaseChips[i].color = current ? (mine ? Theme.Accent : Theme.PanelActive) : Theme.PanelLight;
                phaseChips[i].GetComponentInChildren<TextMeshProUGUI>().color = current ? Color.white : Theme.TextDim;
            }
            foreach (var kv in stopMarkers)
            {
                bool on = session.FullControl || (kv.Key.myTurn ? session.MyTurnStops : session.OpponentTurnStops).Contains(kv.Key.phase);
                kv.Value.color = on ? (session.FullControl ? Theme.AutoTap : Theme.Text) : new Color(1, 1, 1, 0.12f);
            }
        }

        void RefreshHistory()
        {
            if (session.History.Count == lastHistoryCount) return;
            lastHistoryCount = session.History.Count;
            Ui.Clear(historyContent);
            foreach (string h in session.History.Skip(System.Math.Max(0, session.History.Count - 60)))
            {
                var t = Ui.Text(historyContent, h, 13, Theme.TextDim);
                t.overflowMode = TextOverflowModes.Overflow;
            }
            Canvas.ForceUpdateCanvases();
            historyScroll.verticalNormalizedPosition = 0;
        }

        void RefreshPrompt()
        {
            var p = session.Prompt;
            string text = p?.message ?? "";
            if (text.StartsWith("Priority:")) text = "";
            if (session.GameOver != null)
                text = session.GameOver.draw ? "Game over: draw." : $"Game over: {session.GameOver.winner} won after {session.GameOver.turns} turns.";
            else if (session.Selection.min > 0 || session.Selection.max > 0)
                text += $"\n<color=#8A93A6>(pick {session.Selection.min}–{session.Selection.max})</color>";
            promptText.text = text;

            var b = session.Buttons;
            bool live = session.IsConnected && session.GameOver == null && !requestDialog.IsOpen;
            Ui.SetLabel(okButton, ContextLabel(p?.message ?? "", b.ok.label));
            okButton.interactable = live && b.ok.enabled;
            Ui.SetLabel(cancelButton, string.IsNullOrEmpty(b.cancel.label) ? "Cancel" : b.cancel.label);
            cancelButton.interactable = live && b.cancel.enabled;
        }

        /// <summary>Arena-style label for the main button, from what Forge is waiting for; Forge's label otherwise.</summary>
        string ContextLabel(string prompt, string forgeLabel)
        {
            var s = session.State;
            if (prompt.StartsWith("Priority:")) return s != null && s.stack.Count > 0 ? "Resolve" : "Pass";
            if (prompt.StartsWith("Select creatures to attack"))
                return s != null && s.combat.Count > 0 ? "Attack" : "No attacks";
            if (prompt.StartsWith("Select creatures to block"))
                return s != null && s.combat.Any(a => a.blockerIds.Count > 0) ? "Block" : "No blocks";
            return string.IsNullOrEmpty(forgeLabel) ? "OK" : forgeLabel;
        }

        void RefreshOpponents(StateMessage s)
        {
            var others = session.Opponents.Concat(session.Allies).ToList();
            foreach (int id in panels.Keys.Where(id => others.All(p => p.id != id)).ToList())
            {
                Object.Destroy(panels[id].Root.gameObject);
                panels.Remove(id);
            }
            bool viewDirty = false;
            foreach (var p in others)
            {
                if (!panels.TryGetValue(p.id, out var panel)) { panels[p.id] = panel = CreatePanel(p.id); viewDirty = true; }
                if (view != BoardView.Windows) panel.Root.transform.SetAsLastSibling();
                bool targetable = session.Selection.selectablePlayerIds.Contains(p.id);
                panel.Root.color = p.id == s.activePlayerId ? Theme.PanelActive : session.IsOpponent(p) ? Theme.Panel : Theme.AllyPanel;
                panel.Outline.effectColor = targetable ? Theme.Selectable : Color.clear;
                Ui.Clear(panel.Info);
                PlayerInfo(panel.Info, p, targetable);
                // Non-lands first, then lands, so creatures stay visible when space runs out.
                foreach (var group in Piles(p.battlefield.Where(c => !Tucked(c)).OrderBy(c => c.IsLand ? 1 : 0)))
                {
                    var w = pool.Get(group[0].id, panel.Grid);
                    HandCard.Detach(w);
                    BattlefieldDrag.Detach(w);
                    w.Bind(group[0], session.HighlightFor(group[0].id), 0.6f, group.Count, session.CombatNote(group[0].id));
                    Anchor(group, w);
                }
            }
            if (viewDirty && view != BoardView.Focus) ApplyView();
        }

        // ------------------------------------------------------------------
        //  Views: the same boards arranged three ways
        // ------------------------------------------------------------------

        void SetView(BoardView v)
        {
            view = v;
            ApplyView();
            Refresh();
        }

        void ApplyView()
        {
            foreach (var kv in viewButtons) kv.Value.color = kv.Key == view ? Theme.PanelActive : Theme.PanelLight;
            foreach (var p in panels.Values) FloatingWindow.Unmake(p.Root.rectTransform);
            opponentsArea.gameObject.SetActive(view == BoardView.Focus);
            tableViewport.gameObject.SetActive(view == BoardView.Table);
            windowsLayer.gameObject.SetActive(view == BoardView.Windows);
            Ui.Clear(viewTools);
            var ordered = panels.OrderBy(kv => kv.Key).Select(kv => kv.Value.Root.rectTransform).ToList();

            switch (view)
            {
                case BoardView.Focus:
                    foreach (var rt in ordered) rt.SetParent(opponentsArea, false);
                    myBoard.SetParent(centreArea, false);
                    Ui.Anchor(myBoard, 0, 0.215f, 1, 0.56f, 2);
                    break;

                case BoardView.Table:
                    // Opponents first, you last (bottom right), every board the same size.
                    foreach (var rt in ordered) rt.SetParent(tableContent, false);
                    myBoard.SetParent(tableContent, false);
                    myBoard.SetAsLastSibling();
                    int n = ordered.Count + 1, cols = n <= 2 ? n : 2, rows = (n + cols - 1) / cols;
                    var size = tableViewport.rect.size;
                    tableContent.GetComponent<GridLayoutGroup>().cellSize = new Vector2((size.x - 8 * (cols - 1)) / cols, (size.y - 8 * (rows - 1)) / rows);
                    panZoom.Fit();
                    Ui.Size(Ui.Button(viewTools, "Fit", panZoom.Fit, 14), 70);
                    break;

                case BoardView.Windows:
                    myBoard.SetParent(centreArea, false);
                    Ui.Anchor(myBoard, 0, 0.215f, 1, 1, 2);
                    myBoard.SetSiblingIndex(windowsLayer.GetSiblingIndex());
                    foreach (var p in panels.Values)
                    {
                        p.Root.rectTransform.SetParent(windowsLayer, false);
                        FloatingWindow.Make(p.Root.rectTransform, p.Grid);
                    }
                    ArrangeSideBySide();
                    Ui.Size(Ui.Button(viewTools, "Side by side", ArrangeSideBySide, 14), 120);
                    break;
            }
            viewTools.SetAsLastSibling();
        }

        void ArrangeSideBySide()
        {
            var list = panels.OrderBy(kv => kv.Key).Select(kv => kv.Value.Root.rectTransform).ToList();
            if (list.Count == 0) return;
            float w = windowsLayer.rect.width / list.Count, h = windowsLayer.rect.height * 0.42f;
            for (int i = 0; i < list.Count; i++)
                list[i].GetComponent<FloatingWindow>()?.Place(new Rect(i * w + 4, -4, w - 8, h));
        }

        OpponentPanel CreatePanel(int playerId)
        {
            var panel = new OpponentPanel { Root = Ui.Panel(opponentsArea, "Opponent " + playerId, Theme.Panel) };
            Ui.Size(panel.Root, -1, -1, 1, 1);
            panel.Outline = panel.Root.gameObject.AddComponent<Outline>();
            panel.Outline.effectDistance = new Vector2(3, 3);
            panel.Info = Ui.Rect(panel.Root.transform, "Info");
            Ui.Anchor(panel.Info, 0, 1, 1, 1);
            panel.Info.offsetMin = new Vector2(6, -34);
            panel.Info.offsetMax = new Vector2(-6, -2);
            Ui.HRow(panel.Info, 10, 0);
            panel.Grid = Grid((RectTransform)panel.Root.transform, "Battlefield", 0, 1, 36);
            panel.Grid.GetComponent<GridLayoutGroup>().cellSize = new Vector2(CardWidget.BaseHeight * 0.62f, CardWidget.BaseHeight * 0.62f);
            return panel;
        }

        /// <summary>Where a card that left the table went: its owner's graveyard/exile, the stack, or the player.</summary>
        RectTransform ExitTarget(int cardId)
        {
            var s = session.State;
            if (s == null) return null;
            var onStack = s.stack.FirstOrDefault(x => x.sourceCardId == cardId);
            if (onStack != null && stackAnchors.TryGetValue(onStack.id, out var st)) return st;
            foreach (var p in s.players)
            {
                if (p.graveyard.Any(c => c.id == cardId)) return Get(zoneAnchors, (p.id, "graveyard"));
                if (p.exile.Any(c => c.id == cardId)) return Get(zoneAnchors, (p.id, "exile"));
            }
            return null; // to a hidden zone (hand, library): no way to tell whose, so it just fades
        }

        /// <summary>Where a newly shown card comes from: your library (draws) or its controller's player bar.</summary>
        RectTransform EntrySource(int cardId)
        {
            var me = session.Me;
            if (me != null && me.hand.Any(c => c.id == cardId)) { Sfx.Play("draw"); return Get(playerAnchors, me.id); }
            if (session.State.players.Any(p => p.battlefield.Any(c => c.id == cardId))) Sfx.Play("play");
            var card = session.FindCard(cardId);
            return card == null ? null : Get(playerAnchors, card.controllerId);
        }

        /// <summary>A card changed place on the table: entering the battlefield (e.g. from the hand) makes a sound.</summary>
        void Moved(int cardId)
        {
            if (session.State.players.Any(p => p.battlefield.Any(c => c.id == cardId))) Sfx.Play("play");
        }

        /// <summary>Life lost or gained floats up next to the player, with a hit sound for damage.</summary>
        void LifeChanges(StateMessage s)
        {
            foreach (var p in s.players)
            {
                if (lastLife.TryGetValue(p.id, out int before) && before != p.life && playerAnchors.TryGetValue(p.id, out var at) && at != null)
                {
                    FloatingNumber.Spawn(fxLayer, at.TransformPoint(new Vector3(at.rect.xMin + 160, at.rect.center.y)), p.life - before);
                    if (p.life < before) Sfx.Play("damage");
                }
                lastLife[p.id] = p.life;
            }
        }

        /// <summary>Right-click (hold) on any card: show it large in the middle of the screen.</summary>
        void ShowZoom(CardState c)
        {
            if (zoom == null)
            {
                zoom = Ui.Rect(root, "Zoom");
                zoom.anchorMin = zoom.anchorMax = new Vector2(0.5f, 0.5f);
                zoom.sizeDelta = new Vector2(CardWidget.BaseWidth * 4.4f, CardWidget.BaseHeight * 4.4f);
                var img = Ui.Rect(zoom, "Image").gameObject.AddComponent<RawImage>();
                Ui.Stretch(img.rectTransform);
                img.raycastTarget = false;
            }
            var image = zoom.GetComponentInChildren<RawImage>();
            image.enabled = false;
            if (!c.faceDown) CardImages.Instance.Get(c.name, c.setCode, tex => { image.texture = tex; image.enabled = true; });
            zoom.gameObject.SetActive(true);
            zoom.SetAsLastSibling();
        }

        /// <summary>Esc: close a zone popup, else press Forge's Cancel (e.g. stop casting and untap what was tapped).</summary>
        public void Cancel()
        {
            if (viewPlayerId >= 0) { viewPlayerId = -1; Refresh(); return; }
            if (session.Buttons.cancel.enabled) session.PressCancel();
        }

        static RectTransform Get(Dictionary<(int player, string zone), RectTransform> map, (int, string) key) =>
            map.TryGetValue(key, out var rt) ? rt : null;

        void RefreshMe(StateMessage s)
        {
            var me = session.Me;
            if (me == null) return;
            myInfoImage.color = me.id == s.activePlayerId ? Theme.PanelActive : Theme.Panel;
            Ui.Clear(myInfoBar);
            bool targetable = session.Selection.selectablePlayerIds.Contains(me.id);
            PlayerInfo(myInfoBar, me, targetable);
            foreach (var kv in me.manaPool)
            {
                string color = kv.Key;
                var b = Ui.Button(myInfoBar, kv.Value + " " + Icons.ManaCost("{" + color + "}"), () => session.UseMana(color), 16);
                Ui.Size(b, 64);
            }

            foreach (var group in Piles(me.battlefield.Where(c => !c.IsLand && !Tucked(c))))
            {
                var mine = pool.Get(group[0].id, myBattlefieldMain);
                HandCard.Detach(mine);
                mine.Bind(group[0], session.HighlightFor(group[0].id), 0.75f, group.Count, session.CombatNote(group[0].id));
                Anchor(group, mine);
                int id = group[0].id;
                if (group[0].IsCreature) BattlefieldDrag.Attach(mine, arrows, target => DropOn(id, target));
                else BattlefieldDrag.Detach(mine);
            }
            // Lands are never piled: each one can be tapped separately for mana.
            foreach (var land in me.battlefield.Where(c => c.IsLand && !Tucked(c)))
            {
                var w = pool.Get(land.id, myBattlefieldLands);
                HandCard.Detach(w);
                BattlefieldDrag.Detach(w);
                w.Bind(land, session.HighlightFor(land.id), 0.75f);
                cardAnchors[land.id] = (RectTransform)w.transform;
            }

            // Command zone: commanders waiting to be cast, with their tax.
            var commanders = me.command.Where(c => me.commanderIds.Contains(c.id)).ToList();
            commandZone.parent.Find("Empty").gameObject.SetActive(commanders.Count == 0);
            foreach (var c in commanders)
            {
                var w = pool.Get(c.id, commandZone);
                HandCard.Detach(w);
                BattlefieldDrag.Detach(w);
                w.Bind(c, session.HighlightFor(c.id), commanders.Count > 1 ? 0.7f : 0.95f);
                me.commanderCasts.TryGetValue(c.id.ToString(), out int casts);
                if (casts > 0) TaxBadge(w, 2 * casts);
            }

            float cell = CardWidget.BaseHeight, width = myHand.rect.width;
            int total = me.hand.Count;
            myHand.GetComponent<HorizontalLayoutGroup>().spacing =
                total <= 1 ? 4 : Mathf.Min(4, (width - total * cell) / (total - 1));
            bool anyPlayable = me.hand.Any(c => session.HighlightFor(c.id) == CardHighlight.Playable);
            for (int i = 0; i < me.hand.Count; i++)
            {
                var c = me.hand[i];
                var widget = pool.Get(c.id, myHand);
                BattlefieldDrag.Detach(widget);
                widget.Bind(c, session.HighlightFor(c.id), 1.0f);
                // While something in hand is playable, the rest is dimmed so the options stand out.
                var group = widget.Motion.GetComponent<CanvasGroup>() ?? widget.Motion.gameObject.AddComponent<CanvasGroup>();
                group.alpha = anyPlayable && session.HighlightFor(c.id) == CardHighlight.None ? 0.55f : 1f;
                int handSize = me.hand.Count;
                HandCard.Attach(widget, (RectTransform)myHand.parent, i, total, () => ClickCard(c),
                    index => session.ReorderHand(c.id, Mathf.Min(index, handSize - 1)));
            }
        }

        /// <summary>Commander tax on the card in the command zone, e.g. "+2".</summary>
        static void TaxBadge(CardWidget w, int tax)
        {
            var old = w.Motion.Find("Tax");
            if (old != null) Object.Destroy(old.gameObject);
            var badge = Ui.Panel(w.Motion, "Tax", new Color(0.12f, 0.1f, 0.05f, 0.92f), false);
            badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(0.5f, 0);
            badge.rectTransform.sizeDelta = new Vector2(64, 24);
            badge.rectTransform.anchoredPosition = new Vector2(0, 14);
            var t = Ui.Text(badge.transform, Icons.Game(Icons.Crown, "#E2C275") + " +" + tax, 16, Color.white, TextAlignmentOptions.Center);
            Ui.Stretch(t.rectTransform);
        }

        void PlayerInfo(RectTransform row, PlayerState p, bool targetable)
        {
            var sb = new StringBuilder();
            if (session.Selection.chosenPlayerIds.Contains(p.id)) sb.Append(Icons.Game(Icons.Target, "#FFFFFF")).Append(' ');
            else if (targetable) sb.Append(Icons.Game(Icons.Target, "#F43F5E")).Append(' ');
            if (p.id != session.Me?.id && !session.IsOpponent(p)) sb.Append(Icons.Game(Icons.Shield, "#5EEAD4")).Append(' '); // ally
            sb.Append("<b>").Append(p.name).Append("</b>    ");
            sb.Append(Icons.Game(Icons.Heart, "#F87171")).Append(" <b>").Append(p.life).Append("</b>    ");
            sb.Append(Icons.Game(Icons.Cards, "#8A93A6")).Append(' ').Append(p.handCount).Append("    ");
            sb.Append(Icons.Game(Icons.Book, "#8A93A6")).Append(' ').Append(p.libraryCount);
            foreach (var kv in p.counters)
            {
                if (kv.Key == "POISON") sb.Append("    ").Append(Icons.Game(Icons.Poison, "#A3E635")).Append(" <b>").Append(kv.Value).Append("</b>");
                else sb.Append("    ").Append(kv.Key.ToLowerInvariant()).Append(' ').Append(kv.Value);
            }
            foreach (var kv in p.commanderCasts)
                if (kv.Value > 0) sb.Append("    ").Append(Icons.Game(Icons.Crown, "#E2C275")).Append(" +").Append(2 * kv.Value);
            foreach (var cd in p.commanderDamageTaken)
                sb.Append("    ").Append(Icons.Game(Icons.CrossedSwords, "#F87171")).Append(' ').Append(cd.damage);
            var t = Ui.Text(row, sb.ToString(), 15, Theme.Text, TextAlignmentOptions.MidlineLeft, "Player " + p.id);
            playerAnchors[p.id] = t.rectTransform;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Size(t, -1, -1, 1);
            // Clicking the player line picks the player (targets, attack targets).
            t.raycastTarget = true; // the text itself receives the click (a GameObject can hold only one Graphic)
            int id = p.id;
            Ui.Clickable(t.gameObject, () => session.ClickPlayer(id));

            if (p.id != session.Me?.id)
                foreach (var c in p.command)
                {
                    bool isCommander = p.commanderIds.Contains(c.id);
                    var chip = Ui.Button(row, (isCommander ? Icons.Game(Icons.Crown, "#E2C275") + " " : "") + c.name.Replace("Boss Emblem - ", ""), null, 13, "Command " + c.id);
                    Ui.Size(chip, isCommander ? 150 : 120);
                    chip.GetComponent<Image>().color = isCommander ? new Color(0.88f, 0.76f, 0.46f, 0.18f) : new Color(0.6f, 0.2f, 0.25f, 0.35f);
                    var card = c;
                    var hover = chip.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                    var enter = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
                    enter.callback.AddListener(_ => Inspect(card));
                    hover.triggers.Add(enter);
                    chip.onClick.AddListener(() => ClickCard(card)); // e.g. an opponent's commander as a target
                }
            foreach (var (zone, label, icon, count) in new[] { ("graveyard", "Graveyard", Icons.Tombstone, p.graveyard.Count), ("exile", "Exile", Icons.Exile, p.exile.Count) })
            {
                var b = Ui.Button(row, Icons.Game(icon) + " " + count, () => { viewPlayerId = id; viewZone = zone; Refresh(); }, 16, label + " " + id);
                Ui.Size(b, 70);
                zoneAnchors[(id, zone)] = (RectTransform)b.transform;
            }
        }

        void RefreshStack(StateMessage s)
        {
            Ui.Clear(stackContent);
            if (s.stack.Count == 0)
            {
                Ui.Text(stackContent, "(empty)", 14, Theme.TextDim);
                return;
            }
            foreach (var item in s.stack)
            {
                bool selectable = session.Selection.selectableStackIds.Contains(item.id);
                var row = Ui.Panel(stackContent, "Stack " + item.id, selectable ? Theme.Selectable : Theme.Panel);
                stackAnchors[item.id] = row.rectTransform;
                var t = Ui.Text(row.transform, item.text, 14, Theme.Text);
                Ui.Stretch(t.rectTransform, 6, 4, 6, 4);
                Ui.Size(row, -1, 54);
                int id = item.id;
                Ui.Clickable(row.gameObject, () => session.ClickStackItem(id));
                var src = session.FindCard(item.sourceCardId);
                if (src != null)
                {
                    var trigger = row.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                    var e = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
                    e.callback.AddListener(_ => Inspect(src));
                    trigger.triggers.Add(e);
                }
            }
        }

        /// <summary>Groups identical tokens/cards (same name, state, counters) into piles, e.g. "Eldrazi Spawn ×5".</summary>
        IEnumerable<List<CardState>> Piles(IEnumerable<CardState> cards)
        {
            return cards
                .GroupBy(c => c.token
                    ? $"{c.name}|{c.tapped}|{c.power}/{c.toughness}|{c.damage}|{c.summoningSick}|{CounterKey(c)}|{CombatKey(c.id)}"
                    : "id:" + c.id)
                .Select(g => g.ToList());
        }

        /// <summary>
        /// Arena-style: the spell or ability on top of the stack is shown large, with who played it, while it waits to
        /// resolve (the server holds the game briefly so it can be read). Targeting arrows start from it.
        /// </summary>
        void RefreshSpotlight(StateMessage s)
        {
            var top = s?.stack.FirstOrDefault();
            if (top == null || session.GameOver != null)
            {
                spotlight.gameObject.SetActive(false);
                spotlightItemId = -1;
                return;
            }
            if (top.id != spotlightItemId)
            {
                spotlightItemId = top.id;
                Ui.Clear(spotlight);
                var bg = Ui.Panel(spotlight, "Background", new Color(0.04f, 0.05f, 0.07f, 0.92f), false);
                Ui.Stretch(bg.rectTransform);
                var who = session.FindPlayer(top.controllerId);
                bool mine = who != null && session.MyPlayerIds.Contains(who.id);
                var caption = Ui.Text(spotlight, (mine ? "You" : who?.name ?? "") + "\n<size=13><color=#8A93A6>" + FirstLine(top.text) + "</color></size>",
                    16, mine ? Theme.Accent : Color.white, TextAlignmentOptions.Top, "Caption");
                caption.rectTransform.anchorMin = new Vector2(0, 1);
                caption.rectTransform.anchorMax = new Vector2(1, 1);
                caption.rectTransform.offsetMin = new Vector2(10, -60);
                caption.rectTransform.offsetMax = new Vector2(-10, -6);
                var holder = Ui.Rect(spotlight, "Card");
                Ui.Anchor(holder, 0, 0, 1, 1);
                holder.offsetMin = new Vector2(12, 10);
                holder.offsetMax = new Vector2(-12, -64);
                var card = top.source ?? new CardState { id = -top.id, name = FirstLine(top.text) };
                var w = CardWidget.Create(holder, card, CardHighlight.None, 2.4f, Inspect, _ => session.ClickStackItem(top.id));
                var rt = (RectTransform)w.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(CardWidget.BaseHeight * 2.4f, CardWidget.BaseHeight * 2.4f);
                spotlight.localScale = Vector3.one * 0.85f; // grows in
            }
            spotlight.gameObject.SetActive(true);
            spotlight.SetAsLastSibling();
            picker.SetAsLastSibling();
            spotlight.localScale = Vector3.Lerp(spotlight.localScale, Vector3.one, 0.5f);
            stackAnchors[top.id] = (RectTransform)spotlight.Find("Card");
        }

        static string FirstLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int i = text.IndexOf('\n');
            return i < 0 ? text : text.Substring(0, i);
        }

        /// <summary>Equipment and auras attached to a permanent are drawn tucked behind it (Arena-style).</summary>
        bool Tucked(CardState c) =>
            c.attachedToId.HasValue && session.State.players.Any(p => p.battlefield.Any(h => h.id == c.attachedToId.Value));

        void PlaceAttachments(StateMessage s)
        {
            foreach (var host in s.players.SelectMany(p => p.battlefield))
            {
                if (!cardAnchors.TryGetValue(host.id, out var hostCell) || hostCell == null) continue;
                var attached = s.players.SelectMany(p => p.battlefield).Where(c => c.attachedToId == host.id).ToList();
                var layout = hostCell.GetComponent<LayoutElement>();
                float scale = layout != null ? layout.preferredHeight / CardWidget.BaseHeight : 0.75f;
                for (int k = 0; k < attached.Count; k++)
                {
                    // A child of the host's cell (not its visuals, which rebuild): drawn first, so behind the host.
                    var w = pool.Get(attached[k].id, hostCell);
                    HandCard.Detach(w);
                    BattlefieldDrag.Detach(w);
                    w.Bind(attached[k], session.HighlightFor(attached[k].id), scale * 0.92f);
                    var rt = (RectTransform)w.transform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = hostCell.sizeDelta;
                    rt.anchoredPosition = new Vector2(6 + 6 * k, (22 + 16 * k) * scale);
                    rt.SetAsFirstSibling();
                    cardAnchors[attached[k].id] = rt;
                }
            }
        }

        void Anchor(List<CardState> pile, CardWidget widget)
        {
            foreach (var c in pile) cardAnchors[c.id] = (RectTransform)widget.transform;
        }

        static readonly Color TargetArrow = new Color(0.96f, 0.62f, 0.04f, 0.9f);
        static readonly Color AttackArrow = new Color(0.9f, 0.28f, 0.3f, 0.9f);
        static readonly Color BlockArrow = new Color(0.45f, 0.65f, 1f, 0.9f);

        /// <summary>Targets of everything on the stack, attackers to what they attack, blockers to what they block.</summary>
        void RefreshArrows(StateMessage s)
        {
            arrows.Clear();
            if (s == null) return;
            Canvas.ForceUpdateCanvases(); // widgets were just rebuilt: lay them out before reading positions
            foreach (var item in s.stack)
            {
                stackAnchors.TryGetValue(item.id, out var from);
                foreach (int id in item.targetCardIds) arrows.Draw(from, Get(cardAnchors, id), TargetArrow);
                foreach (int id in item.targetPlayerIds) arrows.Draw(from, Get(playerAnchors, id), TargetArrow);
                foreach (int id in item.targetStackIds) arrows.Draw(from, Get(stackAnchors, id), TargetArrow);
            }
            foreach (var a in s.combat)
            {
                var attacker = Get(cardAnchors, a.attackerId);
                if (a.blockerIds.Count == 0)
                    arrows.Draw(attacker, a.defenderIsPlayer ? Get(playerAnchors, a.defenderId) : Get(cardAnchors, a.defenderId), AttackArrow);
                foreach (int b in a.blockerIds) arrows.Draw(Get(cardAnchors, b), attacker, BlockArrow);
            }
        }

        /// <summary>
        /// Dropping my creature on an attacker = block it; on a player = attack them. Forge's combat input is
        /// click-based (pick the attacker/defender, then my creature), so the drop becomes those two clicks.
        /// </summary>
        void DropOn(int myCreatureId, GameObject target)
        {
            string prompt = session.Prompt?.message ?? "";
            var card = target.GetComponentInParent<CardWidget>();
            if (prompt.StartsWith("Select creatures to block") && card != null && session.CombatOf(card.CardId)?.attackerId == card.CardId)
            {
                session.ClickCard(card.CardId);
                session.ClickCard(myCreatureId);
            }
            else if (prompt.StartsWith("Select creatures to attack"))
            {
                var player = playerAnchors.FirstOrDefault(kv => target.transform.IsChildOf(kv.Value) || target.transform == kv.Value);
                if (player.Value != null) session.ClickPlayer(player.Key);
                else if (card != null) session.ClickCard(card.CardId); // a planeswalker or battle
                session.ClickCard(myCreatureId);
            }
        }

        static RectTransform Get(Dictionary<int, RectTransform> map, int id) => map.TryGetValue(id, out var rt) ? rt : null;

        /// <summary>Tokens pile only with tokens in the same combat role against the same defender.</summary>
        string CombatKey(int id)
        {
            var a = session.CombatOf(id);
            if (a == null) return "";
            if (a.attackerId != id) return "blocks:" + a.attackerId;
            return "attacks:" + a.defenderId + (a.blockerIds.Count > 0 ? ":blocked" : "");
        }

        static string CounterKey(CardState c) =>
            c.counters == null ? "" : string.Join(",", c.counters.OrderBy(k => k.Key).Select(k => k.Key + k.Value));

        void ClickCard(CardState c)
        {
            lastClickedId = c.id;
            if (requestDialog.IsOpen) return;
            session.ClickCard(c.id);
        }

        /// <summary>
        /// Shows a card: its image (or printed text until the image is available) and, below it,
        /// what is true right now in the game (playable, combat, tapped, damage, counters).
        /// </summary>
        void Inspect(CardState c)
        {
            inspectedId = c.id;
            if (inspectorArtId != c.id)
            {
                inspectorArtId = c.id;
                inspectorArt.enabled = false;
                int id = c.id;
                if (!c.faceDown)
                    CardImages.Instance.Get(c.name, c.setCode, tex =>
                    {
                        if (inspectorArtId != id) return; // another card is inspected now
                        inspectorArt.texture = tex;
                        inspectorArt.enabled = true;
                        var current = session.FindCard(id);
                        if (current != null) Inspect(current);
                    });
            }

            var printed = new StringBuilder();
            printed.Append("<size=22><b>").Append(c.faceDown ? "Face-down card" : c.name).Append("</b></size>");
            if (!string.IsNullOrEmpty(c.manaCost) && c.manaCost != "no cost") printed.Append("   ").Append(Icons.ManaCost(c.manaCost));
            printed.Append('\n');
            if (!string.IsNullOrEmpty(c.typeLine)) printed.Append("<color=#8A93A6>").Append(c.typeLine).Append("</color>\n");
            if (!string.IsNullOrEmpty(c.text)) printed.Append('\n').Append(c.text.Replace("\r\n", "\n")).Append('\n');

            var live = new StringBuilder();
            switch (session.HighlightFor(c.id))
            {
                case CardHighlight.Playable: live.Append("<color=#3B82F6>You can play or use this now.</color>\n"); break;
                case CardHighlight.AutoTap: live.Append("<color=#F59E0B>Auto-pay would tap this.</color>\n"); break;
                case CardHighlight.Selectable: live.Append("<color=#F43F5E>You can pick this.</color>\n"); break;
                case CardHighlight.Chosen: live.Append("Chosen.\n"); break;
            }
            string combat = session.CombatDescription(c.id);
            if (combat != null) live.Append("<color=#F87171>").Append(combat).Append("</color>\n");
            if (c.IsCreature) live.Append("<b>").Append(c.power).Append('/').Append(c.toughness).Append("</b>  ");
            if (c.tapped) live.Append("Tapped. ");
            if (c.summoningSick && c.IsCreature) live.Append("Summoning sick. ");
            if (c.damage > 0) live.Append("Damage: ").Append(c.damage).Append(". ");
            if (c.counters != null) foreach (var kv in c.counters) live.Append(kv.Value).Append(' ').Append(kv.Key).Append(" counter(s). ");

            bool image = inspectorArt.enabled;
            inspectorText.text = image ? live.ToString() : printed + "\n" + live;
            inspectorText.rectTransform.anchorMax = new Vector2(1, image ? 0.45f : 1);
        }

        void ShowNotice(NoticeMessage n)
        {
            var box = Ui.Panel(noticeLayer, "Notice", n.type == "error" ? Theme.Danger : Theme.PanelActive);
            box.rectTransform.anchorMin = new Vector2(0.35f, 0.82f);
            box.rectTransform.anchorMax = new Vector2(0.65f, 0.92f);
            box.rectTransform.offsetMin = box.rectTransform.offsetMax = Vector2.zero;
            var t = Ui.Text(box.transform, (string.IsNullOrEmpty(n.title) ? "" : "<b>" + n.title + "</b>\n") + n.message, 16, Color.white, TextAlignmentOptions.Center);
            Ui.Stretch(t.rectTransform, 10, 6, 10, 6);
            Ui.Clickable(box.gameObject, () => Object.Destroy(box.gameObject)); // click to dismiss
            Object.Destroy(box.gameObject, 6f);
        }
    }
}
