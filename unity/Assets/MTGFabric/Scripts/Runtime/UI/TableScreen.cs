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
    /// The game table. One continuous surface: opponents across the top, you below the glowing seam (with the phase
    /// strip on it), your hand fanned along the bottom, the main action button bottom-right, the stack floating at
    /// the right edge only while something is on it, history faint on the left. Each player has a hero badge
    /// (commander portrait, life). Cards preview beside the pointer.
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

        RectTransform stackContent, stackBox, gearMenu;
        readonly Dictionary<int, CardState> portraits = new Dictionary<int, CardState>();
        TextMeshProUGUI promptText;
        Button okButton, cancelButton;
        RequestDialog requestDialog;
        RectTransform noticeLayer, picker;
        Arrows arrows;
        CardPool pool;
        BoardView view = BoardView.Focus;
        RectTransform centreArea, myBoard, tableViewport, tableContent, windowsLayer, viewTools;
        PanZoom panZoom;
        readonly Dictionary<BoardView, Image> viewButtons = new Dictionary<BoardView, Image>();
        RectTransform spotlight, zoom, fxLayer, promptBanner, decision, banner, gameOverPanel;
        int bannerTurn = -1;
        HoverPreview preview;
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

        int viewPlayerId = -1;   // zone popup opened by the player (-1 = none)
        string viewZone;
        Image flash;
        float flashUntil;
        int lastHistoryCount = -1;

        readonly System.Action onMenu;

        readonly System.Action onRematch;

        public TableScreen(Transform canvas, GameSession session, System.Action onMenu, System.Action onRematch)
        {
            this.session = session;
            this.onMenu = onMenu;
            this.onRematch = onRematch;
            var table = Ui.Panel(canvas, "Table", Color.white);
            table.sprite = Theme.TableSurface();
            root = Ui.Stretch(table.rectTransform);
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
            CardWidget.ZoomEnded += HideZoom;
        }

        public bool RequestOpen => requestDialog.IsOpen;

        // ------------------------------------------------------------------
        //  Layout (built once)
        // ------------------------------------------------------------------

        void Build()
        {
            // History: faint, on the left edge.
            var left = Ui.Panel(root, "History", new Color(0.02f, 0.03f, 0.04f, 0.45f)).rectTransform;
            Ui.Anchor(left, 0, 0, 0, 1);
            left.offsetMin = new Vector2(0, 0);
            left.offsetMax = new Vector2(200, 0);
            var histTitle = Ui.Text(left, "HISTORY", 12, Theme.TextDim);
            histTitle.characterSpacing = 8;
            histTitle.rectTransform.anchorMin = new Vector2(0, 1);
            histTitle.rectTransform.anchorMax = new Vector2(1, 1);
            histTitle.rectTransform.offsetMin = new Vector2(10, -30);
            histTitle.rectTransform.offsetMax = new Vector2(-8, -8);
            historyContent = Ui.ScrollList(left, "History List", out historyScroll);
            Ui.Stretch((RectTransform)historyContent.parent, 0, 0, 0, 32);
            historyContent.parent.GetComponent<Image>().color = Color.clear;

            // Centre
            var centre = Ui.Rect(root, "Centre");
            Ui.Stretch(centre, 204, 0, 0, 0);
            centreArea = centre;

            // The seam between the two sides: a soft line of light with the phase strip on it.
            var seamLine = Ui.Panel(centre, "Seam", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.32f), false);
            seamLine.sprite = Theme.Seam;
            Ui.Anchor(seamLine.rectTransform, 0.02f, SeamY, 0.98f, SeamY);
            seamLine.rectTransform.sizeDelta = new Vector2(0, 14);

            opponentsArea = Ui.Rect(centre, "Opponents");
            Ui.Anchor(opponentsArea, 0, SeamY + 0.025f, 1, 1, 4);
            Ui.HRow(opponentsArea, 10, 0, TextAnchor.UpperLeft, true);

            var me = Ui.Panel(centre, "My Board", Color.clear).rectTransform; // invisible, but catches drops
            Ui.Anchor(me, 0, HandTop, 1, SeamY - 0.025f, 2);
            myBoard = me;
            myInfoBar = Ui.Rect(me, "Hero");
            Ui.Anchor(myInfoBar, 0, 0, 0, 1);
            myInfoBar.offsetMin = new Vector2(8, 0);
            myInfoBar.offsetMax = new Vector2(8 + HeroWidth, 0);
            myBattlefieldMain = Grid(me, "Battlefield", 0.4f, 1, 2, 1.15f);
            myBattlefieldLands = Grid(me, "Lands", 0, 0.4f, 0, 0.9f);
            foreach (var g in new[] { myBattlefieldMain, myBattlefieldLands })
                g.offsetMin = new Vector2(HeroWidth + 20, g.offsetMin.y);

            BuildPhaseStrip(centre);

            // Table view: every board on one pannable, zoomable table. Windows view: opponents as windows.
            var viewport = Ui.Panel(centre, "Table View", new Color(0, 0, 0, 0.001f));
            tableViewport = viewport.rectTransform;
            Ui.Anchor(tableViewport, 0, HandTop, 1, 1, 2);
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
            Ui.Anchor(windowsLayer, 0, HandTop, 1, 1, 2);
            windowsLayer.gameObject.SetActive(false);
            viewTools = Ui.Rect(centre, "View Tools");
            viewTools.anchorMin = viewTools.anchorMax = viewTools.pivot = new Vector2(1, 1);
            viewTools.sizeDelta = new Vector2(150, 34);
            viewTools.anchoredPosition = new Vector2(-70, -10);
            Ui.HRow(viewTools, 6, 0, TextAnchor.MiddleRight);

            var hand = Ui.Panel(centre, "Hand", Color.clear).rectTransform;
            Ui.Anchor(hand, 0, 0, 1, HandTop, 2);
            // Command zone (Arena Brawl-style): a dark-gold pedestal left of the hand.
            var cz = Ui.Round(Ui.Panel(hand, "Command Zone", new Color(0.09f, 0.07f, 0.04f, 0.85f)));
            Ui.Anchor(cz.rectTransform, 0, 0, 0, 1);
            cz.rectTransform.offsetMin = new Vector2(4, 4);
            cz.rectTransform.offsetMax = new Vector2(4 + CardWidget.BaseHeight + 16, -4);
            var czOutline = cz.gameObject.AddComponent<Outline>();
            czOutline.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f);
            czOutline.effectDistance = new Vector2(1.5f, -1.5f);
            var crown = Ui.Text(cz.transform, Icons.Game(Icons.Crown), 40, new Color(0.88f, 0.76f, 0.46f, 0.25f), TextAlignmentOptions.Center, "Empty");
            Ui.Stretch(crown.rectTransform);
            commandZone = Ui.Rect(cz.transform, "Cards");
            Ui.Stretch(commandZone, 4, 4, 4, 4);
            Ui.HRow(commandZone, 2, 0, TextAnchor.MiddleCenter);
            // Cards sit low: the bottom quarter is off-screen, as if held.
            myHand = Ui.Rect(hand, "Cards");
            Ui.Stretch(myHand, CardWidget.BaseHeight + 40, -40, 270, 40);
            Ui.HRow(myHand, 4, 2, TextAnchor.MiddleCenter);

            // Main action (bottom-right): one big warm button; Forge's second button small above it.
            var actions = Ui.Rect(root, "Actions");
            actions.anchorMin = actions.anchorMax = actions.pivot = new Vector2(1, 0);
            actions.sizeDelta = new Vector2(230, 116);
            actions.anchoredPosition = new Vector2(-24, 26);
            Ui.VCol(actions, 8, 0);
            // Forge relabels this button by context: Cancel / End Turn / Mulligan / Undo / No blocks...
            // (Z also sends Forge's undo; see FabricApp.HandleKeyboard.)
            cancelButton = Ui.Button(actions, "Cancel", () => session.PressCancel(), 16, "Cancel");
            Ui.Size(cancelButton, -1, 38);
            okButton = Ui.Primary(Ui.Button(actions, "OK", () => session.PressOk(), 24, "OK"));
            Ui.Size(okButton, -1, 68);
            Ui.Glow((RectTransform)okButton.transform, new Color(0, 0, 0, 0.6f), 12, new Vector2(0, -4));

            // Forge's instructions: a slim pill right above the action button, where the eye goes to act.
            promptBanner = Ui.Round(Ui.Panel(root, "Prompt Banner", Theme.Glass, false)).rectTransform;
            promptBanner.anchorMin = promptBanner.anchorMax = promptBanner.pivot = new Vector2(1, 0);
            promptBanner.sizeDelta = new Vector2(600, 40);
            promptBanner.anchoredPosition = new Vector2(-24, 154);
            promptText = Ui.Text(promptBanner, "", 18, Theme.Text, TextAlignmentOptions.Center);
            Ui.Stretch(promptText.rectTransform, 18, 2, 18, 2);
            promptText.textWrappingMode = TextWrappingModes.NoWrap;
            promptBanner.gameObject.SetActive(false);

            // The stack: floats at the right edge, only while something is on it.
            stackBox = Ui.Round(Ui.Panel(root, "Stack", Theme.Glass)).rectTransform;
            stackBox.anchorMin = stackBox.anchorMax = stackBox.pivot = new Vector2(1, 0.5f);
            stackBox.sizeDelta = new Vector2(250, 360);
            stackBox.anchoredPosition = new Vector2(-12, 120);
            var stackTitle = Ui.Text(stackBox, "STACK", 12, Theme.TextDim);
            stackTitle.characterSpacing = 8;
            stackTitle.rectTransform.anchorMin = new Vector2(0, 1);
            stackTitle.rectTransform.anchorMax = new Vector2(1, 1);
            stackTitle.rectTransform.offsetMin = new Vector2(12, -28);
            stackTitle.rectTransform.offsetMax = new Vector2(-8, -6);
            stackContent = Ui.ScrollList(stackBox, "Stack List", out _);
            Ui.Stretch((RectTransform)stackContent.parent, 4, 6, 4, 30);
            stackContent.parent.GetComponent<Image>().color = Color.clear;
            stackBox.gameObject.SetActive(false);

            // Settings corner: board views and leaving the game behind one gear.
            var gear = Ui.Button(root, Icons.Game(Icons.Cog), ToggleGearMenu, 22, "Settings");
            var gearRt = (RectTransform)gear.transform;
            gearRt.anchorMin = gearRt.anchorMax = gearRt.pivot = new Vector2(1, 1);
            gearRt.sizeDelta = new Vector2(44, 44);
            gearRt.anchoredPosition = new Vector2(-12, -10);
            gearMenu = Ui.Round(Ui.Panel(root, "Settings Menu", Theme.Glass)).rectTransform;
            gearMenu.anchorMin = gearMenu.anchorMax = gearMenu.pivot = new Vector2(1, 1);
            gearMenu.sizeDelta = new Vector2(180, 4 * 44 + 16);
            gearMenu.anchoredPosition = new Vector2(-12, -60);
            Ui.VCol(gearMenu, 4, 8);
            foreach (BoardView v in System.Enum.GetValues(typeof(BoardView)))
            {
                var mode = v;
                var b = Ui.Button(gearMenu, v + " view", () => { SetView(mode); ToggleGearMenu(); }, 16, "View " + v);
                Ui.Size(b, -1, 40);
                viewButtons[v] = b.GetComponent<Image>();
            }
            Ui.Size(Ui.Button(gearMenu, "Leave game", () => onMenu(), 16, "Menu"), -1, 40);
            gearMenu.gameObject.SetActive(false);

            // Overlays
            flash = Ui.Panel(root, "Incorrect Flash", new Color(Theme.Danger.r, Theme.Danger.g, Theme.Danger.b, 0.18f), false);
            Ui.Stretch(flash.rectTransform);
            flash.enabled = false;
            arrows = new Arrows(Ui.Stretch(Ui.Rect(root, "Arrows")));
            fxLayer = Ui.Stretch(Ui.Rect(root, "Card FX"));
            pool = new CardPool(fxLayer, _ => { }, ClickCard); // widgets preview through HoverStarted
            spotlight = Ui.Rect(root, "Stack Spotlight");
            Ui.Anchor(spotlight, 1, 0.5f, 1, 0.5f);
            spotlight.pivot = new Vector2(1, 0.5f);
            spotlight.sizeDelta = new Vector2(CardWidget.BaseWidth * 2.4f + 24, CardWidget.BaseHeight * 2.4f + 70);
            spotlight.anchoredPosition = new Vector2(-280, 60); // just left of the floating stack
            spotlight.gameObject.SetActive(false);
            picker = Ui.Stretch(Ui.Panel(root, "Card Picker", new Color(0, 0, 0, 0.76f)).rectTransform);
            picker.gameObject.SetActive(false);
            requestDialog = new RequestDialog(root, session, Inspect);
            noticeLayer = Ui.Rect(root, "Notices");
            Ui.Stretch(noticeLayer);
            ApplyView();
            preview = HoverPreview.Create(root);
            CardWidget.HoverStarted += ShowPreview;
            CardWidget.HoverEnded += HidePreview;
        }

        // Layout fractions of the screen height: the hand below HandTop, the seam (phase strip) at SeamY.
        const float HandTop = 0.2f, SeamY = 0.555f, HeroWidth = 150;

        void ToggleGearMenu()
        {
            gearMenu.gameObject.SetActive(!gearMenu.gameObject.activeSelf);
            gearMenu.SetAsLastSibling();
        }

        /// <summary>
        /// The turn's steps as small caps on the seam, the current one lit in gold. The half above a step toggles the
        /// stop on opponents' turns, the half below on yours (dots show which are set).
        /// </summary>
        void BuildPhaseStrip(RectTransform centre)
        {
            var strip = Ui.Rect(centre, "Phases");
            strip.anchorMin = strip.anchorMax = new Vector2(0.5f, SeamY);
            strip.sizeDelta = new Vector2(Phases.Length * 70 + 90, 30);
            Ui.HRow(strip, 0, 0, TextAnchor.MiddleCenter);
            turnText = Ui.Text(strip, "", 13, Theme.TextDim, TextAlignmentOptions.MidlineRight);
            turnText.characterSpacing = 4;
            Ui.Size(turnText, 90);
            for (int i = 0; i < Phases.Length; i++)
            {
                var chip = Ui.Panel(strip, Phases[i], Color.clear, false);
                Ui.Size(chip, 70);
                var t = Ui.Text(chip.transform, PhaseLabels[i].ToUpperInvariant(), 11, Theme.TextDim, TextAlignmentOptions.Center);
                t.characterSpacing = 3;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                Ui.Stretch(t.rectTransform);
                phaseChips.Add(chip);
                if (System.Array.IndexOf(GameSession.StopPhases, Phases[i]) >= 0)
                {
                    string phase = Phases[i];
                    stopMarkers[(false, phase)] = StopMarker(chip.rectTransform, true, () => session.ToggleStop(false, phase));
                    stopMarkers[(true, phase)] = StopMarker(chip.rectTransform, false, () => session.ToggleStop(true, phase));
                }
            }
        }

        /// <summary>A dot on the top or bottom edge of a phase chip; clicking that half toggles the stop.</summary>
        static Image StopMarker(RectTransform chip, bool top, System.Action toggle)
        {
            var half = Ui.Rect(chip, top ? "Stop opponents" : "Stop mine");
            Ui.Anchor(half, 0, top ? 0.5f : 0, 1, top ? 1 : 0.5f);
            var hit = half.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            Ui.Clickable(half.gameObject, toggle);
            var bar = Ui.Panel(half, "Marker", Color.clear, false);
            bar.sprite = Theme.Circle;
            bar.rectTransform.anchorMin = bar.rectTransform.anchorMax = new Vector2(0.5f, top ? 1 : 0);
            bar.rectTransform.sizeDelta = new Vector2(5, 5);
            bar.rectTransform.anchoredPosition = new Vector2(0, top ? -1 : 1);
            return bar;
        }

        static RectTransform Grid(RectTransform parent, string name, float y0, float y1, float topPad, float scale)
        {
            var rt = Ui.Rect(parent, name);
            Ui.Anchor(rt, 0, y0, 1, y1);
            rt.offsetMin = new Vector2(6, 2);
            rt.offsetMax = new Vector2(-6, -topPad);
            var g = rt.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(CardWidget.BaseHeight * scale, CardWidget.BaseHeight * scale);
            g.spacing = new Vector2(2, 2);
            g.childAlignment = TextAnchor.MiddleCenter;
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
            RefreshMoments(s);
            RefreshArrows(s);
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
                    var ok = Ui.Primary(Ui.Button(row, string.IsNullOrEmpty(b.ok.label) ? "OK" : b.ok.label, () => session.PressOk(), 20));
                    Ui.Size(ok, 200);
                    ok.interactable = b.ok.enabled;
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
            // Sized to its content: up to 7 large cards per row, centred, at most 3 rows before scrolling.
            const float scale = 1.45f;
            var piles = cards.GroupBy(c => $"{c.name}|{c.setCode}|{c.tapped}|{CounterKey(c)}|{session.HighlightFor(c.id)}").ToList();
            Vector2 cell = new Vector2(CardWidget.BaseWidth * scale + 28, CardWidget.BaseHeight * scale + 28);
            int cols = Mathf.Clamp(piles.Count, 1, 7), rows = Mathf.Clamp((piles.Count + cols - 1) / cols, 1, 3);
            var box = Ui.Round(Ui.Panel(picker, "Box", new Color(0.07f, 0.09f, 0.12f, 0.97f))).rectTransform;
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.sizeDelta = new Vector2(Mathf.Max(620, cols * cell.x + 60), rows * cell.y + 190);
            Ui.Glow(box, new Color(0, 0, 0, 0.7f), 30, new Vector2(0, -8));
            Ui.VCol(box, 10, 22);
            // First line large; the rest (usually the ability's rules text) muted below it.
            string clean = System.Text.RegularExpressions.Regex.Replace(title, @" \(\d+\)", "").Trim();
            int nl = clean.IndexOf('\n');
            string head = nl < 0 ? clean : clean.Substring(0, nl), rest = nl < 0 ? "" : clean.Substring(nl + 1).Trim();
            var heading = Ui.Text(box, "<b>" + head + "</b>" + (rest.Length > 0 ? "\n<size=15><color=#8A93A6>" + rest + "</color></size>" : ""), 22, Theme.Text, TextAlignmentOptions.Top);
            Ui.Size(heading, -1, rest.Length > 0 ? 70 : 34, -1, 0);
            var list = Ui.ScrollList(box, "Cards", out _);
            Ui.Size(list.parent.GetComponent<Image>(), -1, -1, -1, 1);
            list.parent.GetComponent<Image>().color = Color.clear;
            Object.DestroyImmediate(list.GetComponent<VerticalLayoutGroup>()); // one layout group per object
            var grid = list.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = cell;
            grid.spacing = new Vector2(4, 4);
            grid.childAlignment = TextAnchor.UpperCenter;
            // Identical cards (same name, printing and state) form one pile; clicking it picks the next unchosen one.
            foreach (var pile in piles)
            {
                var members = pile.ToList();
                CardWidget.Create(list, members[0], session.HighlightFor(members[0].id), scale, Inspect,
                    _ => ClickCard(members.FirstOrDefault(m => !session.Selection.chosenIds.Contains(m.id)) ?? members[0]),
                    members.Count);
            }

            var row = Ui.Rect(box, "Buttons");
            Ui.Size(row, -1, 52, -1, 0); // fixed height: no share of leftover space
            Ui.HRow(row, 12, 0, TextAnchor.MiddleCenter);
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
            if (s == null) { turnText.text = ""; return; }
            var active = session.FindPlayer(s.activePlayerId);
            bool mine = active != null && session.MyPlayerIds.Contains(active.id);
            turnText.text = "TURN " + s.turn + "  ";
            for (int i = 0; i < Phases.Length; i++)
            {
                bool current = s.phase == Phases[i];
                var label = phaseChips[i].GetComponentInChildren<TextMeshProUGUI>();
                label.color = current ? (mine ? Theme.Gold : Color.white) : new Color(0.55f, 0.6f, 0.68f, 0.7f);
                label.fontStyle = current ? FontStyles.Bold : FontStyles.Normal;
                label.fontSize = current ? 13 : 11;
            }
            foreach (var kv in stopMarkers)
            {
                bool on = session.FullControl || (kv.Key.myTurn ? session.MyTurnStops : session.OpponentTurnStops).Contains(kv.Key.phase);
                kv.Value.color = on ? (session.FullControl ? Theme.AutoTap : Theme.Text) : Color.clear;
            }
        }

        void RefreshHistory()
        {
            if (session.HistoryVersion == lastHistoryCount) return;
            lastHistoryCount = session.HistoryVersion;
            Ui.Clear(historyContent);
            foreach (var h in session.History.Skip(System.Math.Max(0, session.History.Count - 60)))
            {
                // A play: "Player › Card" (yours in blue), the card previews on hover. A notice: plain text.
                string text = h.Player == null ? h.Text
                    : "<color=" + (h.Mine ? "#5B8DEF" : "#8A93A6") + ">" + Short(h.Player) + "</color>  <b>" + h.Text + "</b>";
                var t = Ui.Text(historyContent, text, 14, Theme.Text);
                t.overflowMode = TextOverflowModes.Overflow;
                if (h.Card != null)
                {
                    t.raycastTarget = true;
                    var card = h.Card;
                    var trigger = t.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                    var enter = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
                    enter.callback.AddListener(_ => Inspect(card));
                    trigger.triggers.Add(enter);
                }
            }
            Canvas.ForceUpdateCanvases();
            historyScroll.verticalNormalizedPosition = 0;
        }

        /// <summary>"AI 2 (eldrazi-kozilek)" → "AI 2": the deck name is noise in tight places.</summary>
        static string Short(string playerName)
        {
            int i = playerName.IndexOf(" (", System.StringComparison.Ordinal);
            return i > 0 ? playerName.Substring(0, i) : playerName;
        }

        void RefreshPrompt()
        {
            var p = session.Prompt;
            string text = p?.message ?? "";
            if (text.StartsWith("Priority:")) text = "";
            text = System.Text.RegularExpressions.Regex.Replace(text, @" \(\d+\)", "").Replace("\n", "  ·  ").Trim(' ', '·');
            if (session.GameOver != null)
                text = session.GameOver.draw ? "Game over: draw." : $"Game over: {session.GameOver.winner} won after {session.GameOver.turns} turns.";
            else if (session.Selection.min > 0 || session.Selection.max > 0)
                text += $"  <color=#8A93A6>(pick {session.Selection.min}–{session.Selection.max})</color>";
            promptText.text = text;
            promptBanner.gameObject.SetActive(text.Length > 0 && session.GameOver == null && !Decision());
            promptBanner.SetSiblingIndex(spotlight.GetSiblingIndex()); // above the board, below popups
            promptBanner.sizeDelta = new Vector2(Mathf.Clamp(promptText.preferredWidth + 40, 230, 760), 40);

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
                panel.Root.color = session.IsOpponent(p) ? new Color(0, 0, 0, 0.16f) : new Color(0.1f, 0.3f, 0.3f, 0.18f);
                panel.Outline.effectColor = targetable ? Theme.Selectable : Color.clear;
                Ui.Clear(panel.Info);
                PlayerInfo(panel.Info, p, targetable);
                // Cards fill from the seam upward: creatures nearest you, lands at the back.
                float scale = others.Count == 1 ? 1.05f : others.Count == 2 ? 0.85f : 0.72f;
                panel.Grid.GetComponent<GridLayoutGroup>().cellSize = new Vector2(CardWidget.BaseHeight * scale, CardWidget.BaseHeight * scale);
                foreach (var group in Piles(p.battlefield.Where(c => !Tucked(c)).OrderBy(c => c.IsLand ? 1 : 0)))
                {
                    var w = pool.Get(group[0].id, panel.Grid);
                    HandCard.Detach(w);
                    BattlefieldDrag.Detach(w);
                    w.Bind(group[0], session.HighlightFor(group[0].id), scale * 0.95f, group.Count, session.CombatNote(group[0].id));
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
                    Ui.Anchor(myBoard, 0, HandTop, 1, SeamY - 0.025f, 2);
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
                    Ui.Anchor(myBoard, 0, HandTop, 1, 1, 2);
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
            var panel = new OpponentPanel { Root = Ui.Round(Ui.Panel(opponentsArea, "Opponent " + playerId, Color.clear)) };
            Ui.Size(panel.Root, -1, -1, 1, 1);
            panel.Outline = panel.Root.gameObject.AddComponent<Outline>();
            panel.Outline.effectDistance = new Vector2(2, -2);
            panel.Info = Ui.Rect(panel.Root.transform, "Hero");
            Ui.Anchor(panel.Info, 0, 0, 0, 1);
            panel.Info.offsetMin = new Vector2(6, 0);
            panel.Info.offsetMax = new Vector2(6 + HeroWidth - 20, 0);
            panel.Grid = Grid((RectTransform)panel.Root.transform, "Battlefield", 0, 1, 4, 0.7f);
            panel.Grid.offsetMin = new Vector2(HeroWidth - 6, 4);
            var g = panel.Grid.GetComponent<GridLayoutGroup>();
            g.startCorner = GridLayoutGroup.Corner.LowerLeft;
            g.childAlignment = TextAnchor.LowerCenter;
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
                    FloatingNumber.Spawn(fxLayer, at.TransformPoint(new Vector3(at.rect.xMax + 24, at.rect.center.y)), p.life - before);
                    if (p.life < before) Sfx.Play("damage");
                }
                lastLife[p.id] = p.life;
            }
        }

        void ShowPreview(CardWidget w) => preview.Show(w.Card, (RectTransform)w.transform, LiveInfo(w.Card));
        void HidePreview(CardWidget w) => preview.Hide();
        void HideZoom() { if (zoom != null) zoom.gameObject.SetActive(false); }

        /// <summary>The game's screen is going away: stop listening to the card-wide events.</summary>
        public void Dispose()
        {
            CardWidget.ZoomStarted -= ShowZoom;
            CardWidget.ZoomEnded -= HideZoom;
            CardWidget.HoverStarted -= ShowPreview;
            CardWidget.HoverEnded -= HidePreview;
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
            Ui.Clear(myInfoBar);
            bool targetable = session.Selection.selectablePlayerIds.Contains(me.id);
            PlayerInfo(myInfoBar, me, targetable);
            if (me.manaPool.Count > 0)
            {
                var pool = Ui.Rect(myInfoBar, "Mana Pool");
                Ui.Anchor(pool, 0, 0, 1, 0);
                pool.sizeDelta = new Vector2(0, 30);
                pool.anchoredPosition = new Vector2(0, 18);
                Ui.HRow(pool, 4, 0, TextAnchor.MiddleCenter);
                foreach (var kv in me.manaPool)
                {
                    string color = kv.Key;
                    var b = Ui.Button(pool, kv.Value + " " + Icons.ManaCost("{" + color + "}"), () => session.UseMana(color), 16);
                    Ui.Size(b, 48);
                }
            }

            foreach (var group in Piles(me.battlefield.Where(c => !c.IsLand && !Tucked(c))))
            {
                var mine = pool.Get(group[0].id, myBattlefieldMain);
                HandCard.Detach(mine);
                mine.Bind(group[0], session.HighlightFor(group[0].id), 1.1f, group.Count, session.CombatNote(group[0].id));
                Anchor(group, mine);
                int id = group[0].id;
                if (group[0].IsCreature) BattlefieldDrag.Attach(mine, arrows, target => DropOn(id, target));
                else BattlefieldDrag.Detach(mine);
            }
            // Identical lands in the same state form one pile (×N); a click uses the pile's first land, and the
            // tapped one then joins the tapped pile.
            foreach (var group in me.battlefield.Where(c => c.IsLand && !Tucked(c))
                         .GroupBy(c => $"{c.name}|{c.setCode}|{c.tapped}|{CounterKey(c)}|{session.HighlightFor(c.id)}|{c.keywords?.Count}")
                         .Select(g => g.ToList()))
            {
                var w = pool.Get(group[0].id, myBattlefieldLands);
                HandCard.Detach(w);
                BattlefieldDrag.Detach(w);
                w.Bind(group[0], session.HighlightFor(group[0].id), 0.86f, group.Count);
                Anchor(group, w);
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

            // Hand: overlapping fan (each card shows ~70% of its width), tighter when it would not fit.
            float cell = CardWidget.BaseHeight * HandScale, width = myHand.rect.width;
            int total = me.hand.Count;
            float overlapStep = CardWidget.BaseWidth * HandScale * 0.72f;
            myHand.GetComponent<HorizontalLayoutGroup>().spacing =
                total <= 1 ? 0 : Mathf.Min(overlapStep - cell, (width - total * cell) / (total - 1));
            bool anyPlayable = me.hand.Any(c => session.HighlightFor(c.id) == CardHighlight.Playable);
            for (int i = 0; i < me.hand.Count; i++)
            {
                var c = me.hand[i];
                var widget = pool.Get(c.id, myHand);
                BattlefieldDrag.Detach(widget);
                widget.Bind(c, session.HighlightFor(c.id), HandScale);
                // While something in hand is playable, the rest is dimmed so the options stand out.
                var group = Ui.GetOrAdd<CanvasGroup>(widget.Motion.gameObject);
                group.alpha = anyPlayable && session.HighlightFor(c.id) == CardHighlight.None ? 0.55f : 1f;
                int handSize = me.hand.Count;
                HandCard.Attach(widget, (RectTransform)myHand.parent, i, total, () => ClickCard(c),
                    index => session.ReorderHand(c.id, Mathf.Min(index, handSize - 1)));
            }
        }

        const float HandScale = 1.3f;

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

        /// <summary>
        /// A player's hero badge, top-down in its column: commander portrait in a ring (gold = their turn, rose = you
        /// can pick them), life on a plate across the portrait's foot, name, then counts (hand, library) and the
        /// graveyard / exile buttons, then anything special (poison, commander tax and damage, command-zone chips).
        /// </summary>
        void PlayerInfo(RectTransform col, PlayerState p, bool targetable)
        {
            int id = p.id;
            bool active = session.State != null && session.State.activePlayerId == id;
            bool chosen = session.Selection.chosenPlayerIds.Contains(id);
            float size = col.rect.height > 0 && col.rect.height < 260 ? 64 : 84;
            float y = -10;

            // Portrait ring + art.
            var ringColor = chosen ? Color.white : targetable ? Theme.Selectable : active ? Theme.Gold : Theme.Steel;
            var ring = Ui.Panel(col, "Ring " + id, ringColor);
            ring.sprite = Theme.Circle;
            var ringRt = ring.rectTransform;
            ringRt.anchorMin = ringRt.anchorMax = ringRt.pivot = new Vector2(0.5f, 1);
            ringRt.sizeDelta = new Vector2(size + 8, size + 8);
            ringRt.anchoredPosition = new Vector2(0, y);
            if (active || targetable) Ui.Glow(ringRt, new Color(ringColor.r, ringColor.g, ringColor.b, 0.55f), 18).sprite = Theme.Soft;
            var face = Ui.Panel(ring.transform, "Portrait", new Color(0.1f, 0.12f, 0.16f), false);
            face.sprite = Theme.Circle;
            face.rectTransform.anchorMin = face.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            face.rectTransform.sizeDelta = new Vector2(size, size);
            face.gameObject.AddComponent<Mask>();
            var art = Ui.Rect(face.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform);
            art.raycastTarget = false;
            // The initial sits under the art: it shows when there is no commander or its image can't be found.
            var initial = Ui.Text(face.transform, Short(p.name).Substring(0, 1), size * 0.5f, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Stretch(initial.rectTransform);
            initial.overflowMode = TextOverflowModes.Overflow;
            if (Theme.Display != null) initial.font = Theme.Display;
            initial.transform.SetAsFirstSibling();
            var portrait = Portrait(p);
            art.enabled = false;
            if (portrait != null)
            {
                CardImages.Instance.Get(portrait.name, portrait.setCode, tex =>
                {
                    if (art == null) return;
                    art.texture = tex;
                    art.uvRect = new Rect(0.19f, 0.445f, 0.62f, 0.445f); // a square from the card's art box
                    art.enabled = true;
                });
            }
            Ui.Clickable(ring.gameObject, () => session.ClickPlayer(id));
            if (p.id != session.Me?.id && !session.IsOpponent(p))
            {
                var ally = Ui.Text(ring.transform, Icons.Game(Icons.Shield, "#5EEAD4"), 18, Color.white, TextAlignmentOptions.Center);
                ally.rectTransform.anchorMin = ally.rectTransform.anchorMax = new Vector2(1, 1);
                ally.rectTransform.sizeDelta = new Vector2(24, 24);
            }
            playerAnchors[id] = ringRt;

            // Life on a plate over the portrait's foot.
            bool low = p.life <= 10;
            var plate = Ui.Round(Ui.Panel(col, "Life " + id, low ? new Color(0.5f, 0.08f, 0.1f, 0.96f) : new Color(0.04f, 0.05f, 0.07f, 0.94f), false));
            var plateRt = plate.rectTransform;
            plateRt.anchorMin = plateRt.anchorMax = plateRt.pivot = new Vector2(0.5f, 1);
            plateRt.sizeDelta = new Vector2(size * 0.95f, 38);
            plateRt.anchoredPosition = new Vector2(0, y - size + 14);
            var plateOutline = plate.gameObject.AddComponent<Outline>();
            plateOutline.effectColor = active ? new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.8f) : new Color(1, 1, 1, 0.12f);
            plateOutline.effectDistance = new Vector2(1, -1);
            var life = Ui.Text(plate.transform, p.life.ToString(), 30, Color.white, TextAlignmentOptions.Center);
            if (Theme.Display != null) life.font = Theme.Display;
            life.fontStyle = FontStyles.Bold;
            life.textWrappingMode = TextWrappingModes.NoWrap;
            life.overflowMode = TextOverflowModes.Overflow; // Cinzel's tall line box is larger than the plate
            Ui.Stretch(life.rectTransform, 0, 0, 0, 2);
            y -= size + 8 + 28;

            // Name and counts. This text is the player's click target too (attack / target them).
            var sb = new StringBuilder();
            sb.Append("<b>").Append(p.id == session.Me?.id ? "You" : Short(p.name)).Append("</b>\n<size=13><color=#8A93A6>");
            sb.Append(Icons.Game(Icons.Cards)).Append(' ').Append(p.handCount).Append("   ");
            sb.Append(Icons.Game(Icons.Book)).Append(' ').Append(p.libraryCount).Append("</color></size>");
            foreach (var kv in p.counters)
            {
                if (kv.Key == "POISON") sb.Append("\n").Append(Icons.Game(Icons.Poison, "#A3E635")).Append(" <b>").Append(kv.Value).Append("</b>");
                else sb.Append("\n").Append(kv.Key.ToLowerInvariant()).Append(' ').Append(kv.Value);
            }
            foreach (var kv in p.commanderCasts)
                if (kv.Value > 0) sb.Append("\n").Append(Icons.Game(Icons.Crown, "#E2C275")).Append(" +").Append(2 * kv.Value);
            foreach (var cd in p.commanderDamageTaken)
                sb.Append("  ").Append(Icons.Game(Icons.CrossedSwords, "#F87171")).Append(' ').Append(cd.damage);
            var t = Ui.Text(col, sb.ToString(), 15, Theme.Text, TextAlignmentOptions.Top, "Player " + id);
            t.rectTransform.anchorMin = new Vector2(0, 1);
            t.rectTransform.anchorMax = new Vector2(1, 1);
            t.rectTransform.pivot = new Vector2(0.5f, 1);
            t.rectTransform.sizeDelta = new Vector2(0, 80);
            t.rectTransform.anchoredPosition = new Vector2(0, y);
            t.raycastTarget = true; // the text itself receives the click (a GameObject can hold only one Graphic)
            Ui.Clickable(t.gameObject, () => session.ClickPlayer(id));
            y -= Mathf.Max(44, t.preferredHeight + 6);

            // Graveyard / exile (open the zone), and opponents' command zones as small medallions.
            var row = Ui.Rect(col, "Zones");
            row.anchorMin = new Vector2(0, 1);
            row.anchorMax = new Vector2(1, 1);
            row.pivot = new Vector2(0.5f, 1);
            row.sizeDelta = new Vector2(0, 30);
            row.anchoredPosition = new Vector2(0, y);
            Ui.HRow(row, 4, 0, TextAnchor.MiddleCenter);
            foreach (var (zone, label, icon, count) in new[] { ("graveyard", "Graveyard", Icons.Tombstone, p.graveyard.Count), ("exile", "Exile", Icons.Exile, p.exile.Count) })
            {
                var b = Ui.Button(row, Icons.Game(icon) + " " + count, () => { viewPlayerId = id; viewZone = zone; Refresh(); }, 14, label + " " + id);
                Ui.Size(b, 54, 28);
                zoneAnchors[(id, zone)] = (RectTransform)b.transform;
            }
            if (p.id != session.Me?.id)
                foreach (var c in p.command)
                {
                    bool isCommander = p.commanderIds.Contains(c.id);
                    var chip = Ui.Button(row, isCommander ? Icons.Game(Icons.Crown, "#E2C275") : Icons.Game(Icons.Skull, "#F87171"), null, 16, "Command " + c.id);
                    Ui.Size(chip, 28, 28).minWidth = 28;
                    var img = chip.GetComponent<Image>();
                    img.sprite = Theme.Circle;
                    img.type = Image.Type.Simple;
                    img.color = isCommander ? new Color(0.35f, 0.27f, 0.1f, 0.95f) : new Color(0.4f, 0.1f, 0.14f, 0.95f);
                    var card = c;
                    var hover = chip.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                    var enter = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
                    enter.callback.AddListener(_ => Inspect(card));
                    hover.triggers.Add(enter);
                    chip.onClick.AddListener(() => ClickCard(card)); // e.g. an opponent's commander as a target
                }
        }

        /// <summary>The card whose art is the player's portrait: their (first) commander, wherever it is now.</summary>
        CardState Portrait(PlayerState p)
        {
            if (portraits.TryGetValue(p.id, out var known)) return known;
            if (p.commanderIds.Count == 0) return null;
            var c = session.FindCard(p.commanderIds[0]);
            if (c != null && !c.faceDown && !string.IsNullOrEmpty(c.name)) portraits[p.id] = c;
            return c;
        }

        void RefreshStack(StateMessage s)
        {
            Ui.Clear(stackContent);
            stackBox.gameObject.SetActive(s.stack.Count > 1); // a single item is shown by the spotlight alone
            foreach (var item in s.stack)
            {
                bool selectable = session.Selection.selectableStackIds.Contains(item.id);
                var row = Ui.Round(Ui.Panel(stackContent, "Stack " + item.id, selectable ? Theme.Selectable : new Color(0.12f, 0.14f, 0.18f, 0.95f)));
                stackAnchors[item.id] = row.rectTransform;
                var who = session.FindPlayer(item.controllerId);
                var t = Ui.Text(row.transform, "<b>" + (item.source?.name ?? FirstLine(item.text)) + "</b>\n<size=12><color=#8A93A6>"
                    + (who == null ? "" : session.MyPlayerIds.Contains(who.id) ? "You" : Short(who.name)) + "</color></size>", 14, Theme.Text);
                Ui.Stretch(t.rectTransform, 10, 4, 6, 4);
                Ui.Size(row, -1, 48);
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
                .GroupBy(c => c.token || c.IsLand
                    ? $"{c.name}|{c.setCode}|{c.tapped}|{c.power}/{c.toughness}|{c.damage}|{c.summoningSick}|{CounterKey(c)}|{CombatKey(c.id)}|{session.HighlightFor(c.id)}"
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
                var bg = Ui.Round(Ui.Panel(spotlight, "Background", Theme.Glass, false));
                Ui.Stretch(bg.rectTransform);
                var who = session.FindPlayer(top.controllerId);
                bool mine = who != null && session.MyPlayerIds.Contains(who.id);
                var caption = Ui.Text(spotlight, (mine ? "You" : Short(who?.name ?? "")) + "\n<size=13><color=#8A93A6>"
                    + System.Text.RegularExpressions.Regex.Replace(FirstLine(top.text), @" \(\d+\)", "") + "</color></size>",
                    16, mine ? Theme.Gold : Color.white, TextAlignmentOptions.Top, "Caption");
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
            widget.PileIds = pile.Select(c => c.id).ToList();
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

        // ------------------------------------------------------------------
        //  Big moments: turn banner, opening-hand decisions, game over
        // ------------------------------------------------------------------

        /// <summary>Opening decisions shown centre-stage: play or draw, keep or mulligan.</summary>
        bool Decision()
        {
            string ok = session.Buttons.ok.label ?? "";
            return session.Buttons.ok.enabled && (ok == "Keep" || ok == "Play") && session.PendingRequest == null;
        }

        void RefreshMoments(StateMessage s)
        {
            if (s == null) return;
            // Turn banner when a new turn starts.
            if (s.turn > 0 && s.turn != bannerTurn && s.activePlayerId >= 0)
            {
                bannerTurn = s.turn;
                var active = session.FindPlayer(s.activePlayerId);
                bool mine = active != null && session.MyPlayerIds.Contains(active.id);
                ShowBanner(mine ? "Your turn" : Short(active?.name ?? "") + "'s turn", mine ? Theme.Gold : Theme.Text);
            }
            RefreshDecision();
            RefreshGameOver();
        }

        void ShowBanner(string text, Color color)
        {
            if (banner != null) Object.Destroy(banner.gameObject);
            // A dark ribbon across the table with gold hairlines, the words in carved capitals.
            var band = Ui.Panel(root, "Turn Banner", new Color(0.02f, 0.03f, 0.04f, 0.82f), false);
            band.sprite = Theme.Seam;
            banner = band.rectTransform;
            banner.anchorMin = new Vector2(0, 0.66f);
            banner.anchorMax = new Vector2(1, 0.66f);
            banner.sizeDelta = new Vector2(0, 96);
            foreach (float edge in new[] { 0f, 1f })
            {
                var line = Ui.Panel(banner, "Hairline", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.8f), false);
                line.sprite = Theme.Seam;
                line.rectTransform.anchorMin = new Vector2(0.1f, edge);
                line.rectTransform.anchorMax = new Vector2(0.9f, edge);
                line.rectTransform.sizeDelta = new Vector2(0, 3);
            }
            var t = Ui.Text(banner, text.ToUpperInvariant(), 46, color, TextAlignmentOptions.Center);
            if (Theme.Display != null) t.font = Theme.Display;
            t.fontStyle = FontStyles.Bold;
            t.characterSpacing = 6;
            Ui.Stretch(t.rectTransform);
            band.gameObject.AddComponent<FadeOut>().Duration = 1.4f;
        }

        void RefreshDecision()
        {
            bool show = Decision();
            if (decision == null)
            {
                decision = Ui.Stretch(Ui.Panel(root, "Decision", new Color(0, 0, 0, 0.6f)).rectTransform);
                decision.gameObject.SetActive(false);
            }
            decision.gameObject.SetActive(show);
            if (!show) return;
            decision.SetAsLastSibling();
            Ui.Clear(decision);
            var b = session.Buttons;
            bool mulligan = b.ok.label == "Keep";
            var title = Ui.Text(decision, mulligan ? "Keep this hand?" : (session.Prompt?.message ?? "").Split('\n')[0], 34, Color.white, TextAlignmentOptions.Center);
            Ui.Anchor(title.rectTransform, 0.1f, 0.78f, 0.9f, 0.9f);
            title.fontStyle = FontStyles.Bold;
            if (Theme.Display != null) title.font = Theme.Display;
            if (mulligan && session.Me != null)
            {
                var cards = Ui.Rect(decision, "Hand");
                Ui.Anchor(cards, 0.05f, 0.32f, 0.95f, 0.76f);
                Ui.HRow(cards, 10, 0, TextAnchor.MiddleCenter);
                foreach (var c in session.Me.hand)
                    CardWidget.Create(cards, c, CardHighlight.None, 1.6f, _ => { }, _ => { });
            }
            var row = Ui.Rect(decision, "Choices");
            Ui.Anchor(row, 0.3f, 0.14f, 0.7f, 0.24f);
            Ui.HRow(row, 20, 0, TextAnchor.MiddleCenter, true);
            Ui.Primary(Ui.Button(row, b.ok.label, () => session.PressOk(), 26, "Decision OK"));
            if (b.cancel.enabled) Ui.Button(row, b.cancel.label, () => session.PressCancel(), 26, "Decision Cancel");
        }

        void RefreshGameOver()
        {
            var over = session.GameOver;
            if (over == null || gameOverPanel != null) return;
            gameOverPanel = Ui.Stretch(Ui.Panel(root, "Game Over", new Color(0, 0, 0, 0.7f)).rectTransform);
            bool won = !over.draw && session.Me != null && over.winner == session.Me.name;
            var title = Ui.Text(gameOverPanel, over.draw ? "Draw" : won ? "Victory" : "Defeat", 96,
                won ? new Color(0.98f, 0.82f, 0.4f) : over.draw ? Color.white : new Color(0.85f, 0.35f, 0.38f), TextAlignmentOptions.Center);
            title.fontStyle = FontStyles.Bold;
            if (Theme.Display != null) title.font = Theme.Display;
            title.characterSpacing = 10;
            Ui.Anchor(title.rectTransform, 0.1f, 0.5f, 0.9f, 0.75f);
            var sub = Ui.Text(gameOverPanel, (over.draw ? "" : Short(over.winner) + " won") + " after " + over.turns + " turns", 26, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Anchor(sub.rectTransform, 0.1f, 0.42f, 0.9f, 0.5f);
            var row = Ui.Rect(gameOverPanel, "Buttons");
            Ui.Anchor(row, 0.35f, 0.26f, 0.65f, 0.35f);
            Ui.HRow(row, 20, 0, TextAnchor.MiddleCenter, true);
            Ui.Primary(Ui.Button(row, "Rematch", () => onRematch(), 24, "Rematch"));
            Ui.Button(row, "Menu", () => onMenu(), 24, "Game Over Menu");
            Sfx.Play(won ? "spell" : "damage");
        }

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

        /// <summary>Preview for things that are not card widgets (stack rows, dialog options, chips): at the pointer.</summary>
        void Inspect(CardState c) => preview.ShowAtPointer(c, LiveInfo(c));

        /// <summary>What is true about the card right now in the game (playable, combat, status, counters).</summary>
        string LiveInfo(CardState c)
        {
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
            // Keywords in plain words (Forge's own reminder text).
            if (c.keywords != null)
                foreach (string k in c.keywords)
                    if (session.Glossary.TryGetValue(k, out var text))
                        live.Append("\n").Append(Icons.KeywordIcons.TryGetValue(k, out var g) ? Icons.Game(g) + " " : "")
                            .Append("<b>").Append(k).Append("</b>  <color=#8A93A6>").Append(text.Replace("%s", "X")).Append("</color>");
            return live.ToString().Trim();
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
