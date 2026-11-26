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
        readonly GameSession session;
        readonly RectTransform root;

        TextMeshProUGUI turnText, fullControlTag;
        readonly Dictionary<(bool myTurn, string phase), Image> stopMarkers = new Dictionary<(bool myTurn, string phase), Image>();
        RectTransform historyContent;
        ScrollRect historyScroll;
        RectTransform opponentsArea;
        RectTransform myInfoBar, myBattlefieldMain, myBattlefieldLands, myHand;

        RectTransform stackContent, stackBox, gearMenu, historyPanel, myHero;
        readonly Dictionary<int, CardState> portraits = new Dictionary<int, CardState>();
        TextMeshProUGUI promptText;
        Button okButton, cancelButton, resolveAllButton;
        RectTransform yieldPill;
        TextMeshProUGUI yieldPillText;
        YieldOptionsPanel yieldOptions;
        RequestDialog requestDialog;
        RectTransform noticeLayer, picker;
        Arrows arrows;
        CardPool pool;
        BoardView view = BoardView.Focus;
        RectTransform centreArea, myBoard, tableViewport, tableContent, windowsLayer, viewTools;
        PanZoom panZoom;
        readonly Dictionary<BoardView, Image> viewButtons = new Dictionary<BoardView, Image>();
        RectTransform spotlight, fxLayer, promptBanner, decision, banner, gameOverPanel;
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
            session.Emote += ShowEmote;
            session.IncorrectAction += () =>
            {
                Sfx.Play("error");
                var w = pool.Find(lastClickedId);
                if (w != null) w.Shake();
                else flashUntil = Time.time + 0.25f;
            };
        }

        public bool RequestOpen => requestDialog.IsOpen;

        // ------------------------------------------------------------------
        //  Layout (built once)
        // ------------------------------------------------------------------

        void Build()
        {
            // Faint motes of light drifting over the table, behind everything.
            var motes = Ui.Stretch(Ui.Rect(root, "Motes")).gameObject.AddComponent<Motes>();
            motes.Count = 28;
            motes.Tint = new Color(1f, 0.88f, 0.6f, 0.22f);

            // History: faint, on the left edge.
            var left = Ui.Round(Ui.Panel(root, "History", Theme.Glass)).rectTransform;
            Ui.Anchor(left, 0, 0.3f, 0, 1);
            left.offsetMin = new Vector2(12, 0);
            left.offsetMax = new Vector2(272, -64);
            historyPanel = left;
            var histTitle = Ui.Text(left, "HISTORY", 12, Theme.TextDim);
            histTitle.characterSpacing = 8;
            histTitle.rectTransform.anchorMin = new Vector2(0, 1);
            histTitle.rectTransform.anchorMax = new Vector2(1, 1);
            histTitle.rectTransform.offsetMin = new Vector2(10, -30);
            histTitle.rectTransform.offsetMax = new Vector2(-8, -8);
            historyContent = Ui.ScrollList(left, "History List", out historyScroll);
            Ui.Stretch((RectTransform)historyContent.parent, 0, 0, 0, 32);
            historyContent.parent.GetComponent<Image>().color = Color.clear;
            left.gameObject.SetActive(false);

            // Centre
            var centre = Ui.Rect(root, "Centre");
            Ui.Stretch(centre, 0, 0, 0, 0);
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
            myBattlefieldMain = Grid(me, "Battlefield", 0.4f, 1, 2, 1.3f);
            myBattlefieldLands = Grid(me, "Lands", 0, 0.4f, 0, 1.0f);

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
            // Your hero badge at the hand's left end, then the command zone: your commander on a pedestal.
            myInfoBar = Ui.Rect(hand, "Hero");
            myInfoBar.anchorMin = myInfoBar.anchorMax = myInfoBar.pivot = new Vector2(0, 0.5f);
            myInfoBar.sizeDelta = new Vector2(HeroWidth, HeroHeight);
            myInfoBar.anchoredPosition = new Vector2(16, 6);
            myHero = myInfoBar;
            var cz = Ui.Rect(hand, "Command Zone");
            cz.anchorMin = cz.anchorMax = cz.pivot = new Vector2(0, 0.5f);
            cz.sizeDelta = new Vector2(130, 190);
            cz.anchoredPosition = new Vector2(16 + HeroWidth + 8, 0);
            var pedestal = Ui.Panel(cz, "Pedestal", new Color(0, 0, 0, 0.7f), false);
            pedestal.sprite = Theme.Soft;
            pedestal.type = Image.Type.Sliced;
            pedestal.rectTransform.anchorMin = new Vector2(0, 0);
            pedestal.rectTransform.anchorMax = new Vector2(1, 0);
            pedestal.rectTransform.sizeDelta = new Vector2(20, 40);
            pedestal.rectTransform.anchoredPosition = new Vector2(0, 14);
            var rim = Ui.Panel(cz, "Rim", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.7f), false);
            rim.sprite = Theme.Seam;
            rim.rectTransform.anchorMin = new Vector2(0, 0);
            rim.rectTransform.anchorMax = new Vector2(1, 0);
            rim.rectTransform.sizeDelta = new Vector2(10, 3);
            rim.rectTransform.anchoredPosition = new Vector2(0, 12);
            var crown = Ui.Text(cz, Icons.Game(Icons.Crown), 40, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.25f), TextAlignmentOptions.Center, "Empty");
            Ui.Stretch(crown.rectTransform);
            commandZone = Ui.Rect(cz, "Cards");
            Ui.Stretch(commandZone, 0, 14, 0, 0);
            Ui.HRow(commandZone, -40, 0, TextAnchor.MiddleCenter);

            // Cards sit low: the bottom quarter is off-screen, as if held.
            myHand = Ui.Rect(hand, "Cards");
            Ui.Stretch(myHand, 16 + HeroWidth + 150, -8, 270, 8);
            Ui.HRow(myHand, 4, 2, TextAnchor.MiddleCenter);

            // Main action (bottom-right): one big warm button; Forge's second button small above it.
            var actions = Ui.Rect(root, "Actions");
            actions.anchorMin = actions.anchorMax = actions.pivot = new Vector2(1, 0);
            actions.sizeDelta = new Vector2(230, 164);
            actions.anchoredPosition = new Vector2(-24, 26);
            Ui.VCol(actions, 8, 0).childAlignment = TextAnchor.LowerCenter; // hidden buttons collapse downward
            // Forge's "yield until the stack resolves": only with priority and 2+ items on the stack.
            resolveAllButton = Ui.Button(actions, "Resolve all", () => session.PassUntilStackEmpty(), 15, "Resolve All");
            Ui.Size(resolveAllButton, -1, 36);
            Theme.Ghost(resolveAllButton);
            Tooltip.Attach(resolveAllButton.GetComponent<Image>(), "<b>Resolve all</b>\nPass until the stack is empty. You still stop if an opponent responds (see Yield options).");
            resolveAllButton.gameObject.SetActive(false);
            // Forge relabels this button by context: Cancel / End Turn / Mulligan / Undo / No blocks...
            // (Z also sends Forge's undo; see FabricApp.HandleKeyboard.)
            cancelButton = Ui.Button(actions, "Cancel", () => session.PressCancel(), 16, "Cancel");
            Ui.Size(cancelButton, -1, 40);
            Theme.Ghost(cancelButton);
            okButton = Ui.Primary(Ui.Button(actions, "OK", () => session.PressOk(), 24, "OK"));
            Ui.Size(okButton, -1, 68);
            Ui.Glow((RectTransform)okButton.transform, new Color(0, 0, 0, 0.6f), 12, new Vector2(0, -4));

            // While Forge passes for you (end of turn / until the stack is empty): what it's doing, click to stop.
            yieldPill = Ui.Round(Ui.Panel(root, "Yield Pill", Theme.Glass)).rectTransform;
            yieldPill.anchorMin = yieldPill.anchorMax = yieldPill.pivot = new Vector2(1, 0);
            yieldPill.sizeDelta = new Vector2(230, 34);
            yieldPill.anchoredPosition = new Vector2(-24, 26 + 164 + 10);
            yieldPillText = Ui.Text(yieldPill, "", 15, Theme.Gold, TextAlignmentOptions.Center);
            yieldPillText.raycastTarget = false;
            Ui.Stretch(yieldPillText.rectTransform, 10, 0, 10, 0);
            Ui.Clickable(yieldPill.gameObject, () => session.CancelYield());
            Tooltip.Attach(yieldPill.GetComponent<Image>(), "<b>Stop passing</b>\nClick to take priority back at the next chance.");
            yieldPill.gameObject.SetActive(false);

            // Forge's instructions, every one in the same place: a wide banner in the middle of the table, just under
            // the phase ladder (where Arena puts them), clear of the hand and the lands.
            promptBanner = Ui.Round(Ui.Panel(root, "Prompt Banner", new Color(0.03f, 0.04f, 0.06f, 0.88f), false)).rectTransform;
            promptBanner.anchorMin = promptBanner.anchorMax = new Vector2(0.5f, SeamY);
            promptBanner.pivot = new Vector2(0.5f, 1);
            promptBanner.anchoredPosition = new Vector2(0, -34);
            var bannerEdge = promptBanner.gameObject.AddComponent<Outline>();
            bannerEdge.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f);
            bannerEdge.effectDistance = new Vector2(1, -1);
            promptText = Ui.Text(promptBanner, "", 23, Theme.Text, TextAlignmentOptions.Center);
            Ui.Stretch(promptText.rectTransform, 24, 10, 24, 10);
            promptText.overflowMode = TextOverflowModes.Overflow;
            promptBanner.gameObject.SetActive(false);

            // The stack: floats at the right edge, only while something is on it.
            stackBox = Ui.Round(Ui.Panel(root, "Stack", Theme.Glass)).rectTransform;
            stackBox.anchorMin = stackBox.anchorMax = stackBox.pivot = new Vector2(1, 1);
            stackBox.sizeDelta = new Vector2(250, 300);
            stackBox.anchoredPosition = new Vector2(-12, -66);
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

            var historyButton = Ui.Button(root, Icons.Game(Icons.Scroll), () =>
            {
                historyPanel.gameObject.SetActive(!historyPanel.gameObject.activeSelf);
                historyPanel.SetAsLastSibling();
            }, 22, "History Toggle");
            var hb = (RectTransform)historyButton.transform;
            hb.anchorMin = hb.anchorMax = hb.pivot = new Vector2(0, 1);
            hb.sizeDelta = new Vector2(44, 44);
            hb.anchoredPosition = new Vector2(12, -10);
            Theme.Ghost(historyButton);

            // Settings corner: board views and leaving the game behind one gear.
            var gear = Ui.Button(root, Icons.Game(Icons.Cog), ToggleGearMenu, 22, "Settings");
            Theme.Ghost(gear);
            var gearRt = (RectTransform)gear.transform;
            gearRt.anchorMin = gearRt.anchorMax = gearRt.pivot = new Vector2(1, 1);
            gearRt.sizeDelta = new Vector2(44, 44);
            gearRt.anchoredPosition = new Vector2(-12, -10);
            var helpButton = Ui.Button(root, "?", () => ToggleHelp(), 24, "Help");
            Theme.Ghost(helpButton);
            var helpRt = (RectTransform)helpButton.transform;
            helpRt.anchorMin = helpRt.anchorMax = helpRt.pivot = new Vector2(1, 1);
            helpRt.sizeDelta = new Vector2(44, 44);
            helpRt.anchoredPosition = new Vector2(-64, -10);
            gearMenu = Ui.Round(Ui.Panel(root, "Settings Menu", Theme.Glass)).rectTransform;
            gearMenu.anchorMin = gearMenu.anchorMax = gearMenu.pivot = new Vector2(1, 1);
            gearMenu.sizeDelta = new Vector2(200, 7 * 44 + 16);
            gearMenu.anchoredPosition = new Vector2(-12, -60);
            Ui.VCol(gearMenu, 4, 8);
            foreach (BoardView v in System.Enum.GetValues(typeof(BoardView)))
            {
                var mode = v;
                var b = Ui.Button(gearMenu, v + " view", () => { SetView(mode); ToggleGearMenu(); }, 16, "View " + v);
                Ui.Size(b, -1, 40);
                viewButtons[v] = b.GetComponent<Image>();
            }
            // Concede (Forge's own): the first click asks, the second concedes.
            Button concede = null;
            concede = Ui.Button(gearMenu, "Concede", () =>
            {
                var label = concede.GetComponentInChildren<TextMeshProUGUI>();
                if (label.text != "Really concede?") { label.text = "Really concede?"; return; }
                label.text = "Concede";
                session.Concede();
                ToggleGearMenu();
            }, 16, "Concede");
            Ui.Size(concede, -1, 40);
            Ui.Size(Ui.Button(gearMenu, "Yield options", () => { ToggleGearMenu(); yieldOptions.Open(); }, 16, "Yield Options"), -1, 40);
            Button mute = null;
            mute = Ui.Button(gearMenu, "Mute emotes", () =>
            {
                session.MuteEmotes = !session.MuteEmotes;
                Ui.SetLabel(mute, session.MuteEmotes ? "Unmute emotes" : "Mute emotes");
            }, 16, "Mute Emotes");
            Ui.Size(mute, -1, 40);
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
            Ui.Anchor(spotlight, 1, 0.4f, 1, 0.4f);
            spotlight.pivot = new Vector2(1, 0.5f);
            spotlight.sizeDelta = new Vector2(CardWidget.BaseWidth * 2.4f + 24, CardWidget.BaseHeight * 2.4f + 70);
            spotlight.anchoredPosition = new Vector2(-24, 30); // its own place: right side, above the action button
            spotlight.gameObject.SetActive(false);
            picker = Stage.Layer(Ui.Stretch(Ui.Panel(root, "Card Picker", new Color(0, 0, 0, Stage.DimAlpha)).rectTransform));
            picker.gameObject.SetActive(false);
            requestDialog = new RequestDialog(root, session, Inspect);
            noticeLayer = Ui.Rect(root, "Notices");
            Ui.Stretch(noticeLayer);
            Stage.Layer(noticeLayer, Stage.ToastLayer);
            yieldOptions = new YieldOptionsPanel(root, session);
            ApplyView();
            preview = HoverPreview.Create(root);
            CardWidget.HoverStarted += ShowPreview;
            CardWidget.HoverEnded += HidePreview;
        }

        // Layout fractions of the screen height: the hand below HandTop, the seam (phase strip) at SeamY.
        const float HandTop = 0.2f, SeamY = 0.555f, HeroWidth = 236, HeroHeight = 118;

        void ToggleGearMenu()
        {
            gearMenu.gameObject.SetActive(!gearMenu.gameObject.activeSelf);
            gearMenu.SetAsLastSibling();
        }

        // Every step Forge can stop at gets its own pip (Arena's phase ladder); untap, first-strike damage and cleanup
        // ride with their neighbours because no one gets priority there.
        static readonly (string label, string icon, string[] steps)[] PhaseGroups =
        {
            ("Upkeep", Icons.Sun, new[] { "UNTAP", "UPKEEP" }),
            ("Draw", Icons.Book, new[] { "DRAW" }),
            ("Main", Icons.Cards, new[] { "MAIN1" }),
            ("Combat", Icons.CrossedSwords, new[] { "COMBAT_BEGIN" }),
            ("Attack", Icons.Sword, new[] { "COMBAT_DECLARE_ATTACKERS" }),
            ("Block", Icons.Shield, new[] { "COMBAT_DECLARE_BLOCKERS" }),
            ("Damage", Icons.Skull, new[] { "COMBAT_FIRST_STRIKE_DAMAGE", "COMBAT_DAMAGE" }),
            ("End combat", Icons.Hourglass, new[] { "COMBAT_END" }),
            ("Main 2", Icons.Cards, new[] { "MAIN2" }),
            ("End", Icons.MoonSun, new[] { "END_OF_TURN", "CLEANUP" }),
        };
        const float PipWidth = 82;
        readonly List<(Image pip, TextMeshProUGUI icon, TextMeshProUGUI label)> pips = new List<(Image, TextMeshProUGUI, TextMeshProUGUI)>();

        /// <summary>
        /// The turn as a ladder of pips on the seam, one per step, the current one gold. The upper half of a pip toggles stopping there on opponents' turns, the lower half on yours.
        /// </summary>
        void BuildPhaseStrip(RectTransform centre)
        {
            var strip = Ui.Rect(centre, "Phases");
            strip.anchorMin = strip.anchorMax = new Vector2(0.5f, SeamY);
            strip.sizeDelta = new Vector2(PhaseGroups.Length * PipWidth + 110, 44);
            Ui.HRow(strip, 0, 0, TextAnchor.MiddleCenter);
            turnText = Ui.Text(strip, "", 15, Theme.TextDim, TextAlignmentOptions.MidlineRight);
            if (Theme.Display != null) turnText.font = Theme.Display;
            turnText.characterSpacing = 4;
            Ui.Size(turnText, 110);
            fullControlTag = Ui.Text(centre, "", 13, Theme.AutoTap, TextAlignmentOptions.Bottom, "Full Control");
            fullControlTag.rectTransform.anchorMin = fullControlTag.rectTransform.anchorMax = new Vector2(0.5f, SeamY);
            fullControlTag.rectTransform.pivot = new Vector2(0.5f, 0);
            fullControlTag.rectTransform.sizeDelta = new Vector2(400, 20);
            fullControlTag.rectTransform.anchoredPosition = new Vector2(0, 24);
            fullControlTag.characterSpacing = 6;
            fullControlTag.fontStyle = FontStyles.Bold;
            foreach (var group in PhaseGroups)
            {
                var cell = Ui.Rect(strip, "Phase " + group.label);
                Ui.Size(cell, PipWidth, 44);
                var pip = Ui.Panel(cell, "Pip", Theme.Steel);
                pip.sprite = Theme.Circle;
                pip.rectTransform.anchorMin = pip.rectTransform.anchorMax = new Vector2(0.5f, 1);
                pip.rectTransform.pivot = new Vector2(0.5f, 1);
                pip.rectTransform.sizeDelta = new Vector2(28, 28);
                var icon = Ui.Text(pip.transform, Icons.Game(group.icon), 15, Theme.TextDim, TextAlignmentOptions.Center);
                Ui.Stretch(icon.rectTransform);
                icon.overflowMode = TextOverflowModes.Overflow;
                var label = Ui.Text(cell, group.label.ToUpperInvariant(), 11, Theme.TextDim, TextAlignmentOptions.Bottom);
                label.characterSpacing = 2;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Overflow;
                Ui.Stretch(label.rectTransform, 0, -6, 0, 0);
                pips.Add((pip, icon, label));
                var steps = group.steps.Where(st => System.Array.IndexOf(GameSession.StopPhases, st) >= 0).ToArray();
                if (steps.Length == 0) continue;
                stopMarkers[(false, group.label)] = StopMarker(pip.rectTransform, true, () => ToggleGroupStop(false, steps));
                stopMarkers[(true, group.label)] = StopMarker(pip.rectTransform, false, () => ToggleGroupStop(true, steps));
            }
        }

        /// <summary>A pip's stop covers its steps: on if any was off, else all off.</summary>
        void ToggleGroupStop(bool myTurn, string[] steps)
        {
            var set = myTurn ? session.MyTurnStops : session.OpponentTurnStops;
            bool turnOn = steps.Any(st => !set.Contains(st));
            foreach (var st in steps)
                if (set.Contains(st) != turnOn) session.ToggleStop(myTurn, st);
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
            bar.rectTransform.sizeDelta = new Vector2(7, 7);
            bar.rectTransform.anchoredPosition = new Vector2(0, top ? 5 : -5);
            return bar;
        }

        /// <summary>
        /// The largest card scale (up to <paramref name="max"/>) at which <paramref name="count"/> square cells fit
        /// the grid's area, so a board is as big as its space allows and shrinks only when it would overflow.
        /// Sets the grid's cell size and returns the scale.
        /// </summary>
        static float FitScale(RectTransform grid, int count, float max)
        {
            var size = grid.rect.size;
            float scale = max;
            if (size.x > 1 && size.y > 1)
                for (; scale > 0.4f; scale -= 0.04f)
                {
                    float cell = CardWidget.BaseHeight * scale + 2;
                    if (Mathf.Floor(size.x / cell) * Mathf.Floor(size.y / cell) >= Mathf.Max(1, count)) break;
                }
            grid.GetComponent<GridLayoutGroup>().cellSize = new Vector2(CardWidget.BaseHeight * scale, CardWidget.BaseHeight * scale);
            return scale;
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
            // Every frame (a question opens after the table's redraw): a view over a card being previewed drops the
            // preview, which belongs to the table underneath. A preview placed at the pointer (dialog rows) stays.
            var view = TopView();
            var anchor = preview.Anchor;
            if (view != null && anchor != null && anchor != preview.transform.parent && !anchor.IsChildOf(view)) preview.Hide();
        }

        // ------------------------------------------------------------------
        //  Redraw from the session
        // ------------------------------------------------------------------

        void Refresh()
        {
            var s = session.State;
            CardWidget.CounterStyles = session.CounterStyles;
            RefreshTopBar(s);
            RefreshHistory();
            RefreshPicker(); // before the prompt: the banner hides under it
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
            RefreshSpotlight(s);
            RefreshCasting(s);
            RefreshMoments(s);
            RefreshPreparing(s);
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
                // Forge's question about cards the table doesn't draw (library search, graveyard pick...): the card
                // being resolved on the left, Forge's prompt, Forge's own buttons.
                var b = session.Buttons;
                var about = session.State?.stack.FirstOrDefault()?.source;
                ShowPopup(about, session.Prompt?.message ?? "", forgeCards, row =>
                {
                    if (b.cancel.enabled || !string.IsNullOrEmpty(b.cancel.label))
                        Stage.Secondary(row, string.IsNullOrEmpty(b.cancel.label) ? "Cancel" : b.cancel.label, () => session.PressCancel()).interactable = b.cancel.enabled;
                    Stage.Primary(row, string.IsNullOrEmpty(b.ok.label) ? "OK" : b.ok.label, () => session.PressOk()).interactable = b.ok.enabled;
                });
                return;
            }

            var cards = viewZone == "exile" ? viewed.exile : viewed.graveyard;
            string title = (viewed.id == session.Me?.id ? "Your" : Short(viewed.name) + "'s") + " " + (viewZone == "exile" ? "exile" : "graveyard");
            ShowPopup(null, title + "  ·  " + cards.Count, cards, row => Stage.Primary(row, "Close", () => { viewPlayerId = -1; Refresh(); }));
        }

        /// <summary>The centre-stage look shared with Forge's questions (<see cref="Stage"/>); identical cards form a pile.</summary>
        void ShowPopup(CardState about, string title, List<CardState> cards, System.Action<RectTransform> buttons)
        {
            var col = Stage.Column(picker, about);
            Stage.Title(col, title);
            // Identical cards (same name, printing and state) form one pile; clicking it picks the next unchosen one.
            var piles = cards.GroupBy(c => $"{c.name}|{c.setCode}|{c.tapped}|{CounterKey(c)}|{session.HighlightFor(c.id)}")
                .Select(p => p.ToList()).ToList();
            if (piles.Count == 0) Stage.Note(col, "Empty.");
            else
                Stage.Cards(picker, col, piles.Select(p => p[0]).ToList(), piles.Select(p => p.Count).ToList(), (i, w, scale) =>
                {
                    var members = piles[i];
                    w.Bind(members[0], session.HighlightFor(members[0].id), scale, members.Count);
                    w.SetHandlers(Inspect, _ => ClickCard(members.FirstOrDefault(m => !session.Selection.chosenIds.Contains(m.id)) ?? members[0]));
                });
            buttons(Stage.Footer(col));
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
            turnText.text = "TURN " + s.turn + "   ";
            fullControlTag.text = session.FullControl ? (session.FullControlLocked ? "FULL CONTROL  ·  LOCKED" : "FULL CONTROL") : "";
            for (int i = 0; i < PhaseGroups.Length; i++)
            {
                var g = PhaseGroups[i];
                int step = System.Array.IndexOf(g.steps, s.phase);
                bool current = step >= 0;
                var (pip, icon, label) = pips[i];
                pip.color = current ? (mine ? Theme.Gold : Color.white) : Theme.Steel;
                icon.color = current ? Theme.Hex("#2A1606") : Theme.TextDim;
                label.color = current ? (mine ? Theme.Gold : Color.white) : new Color(0.6f, 0.65f, 0.72f, 0.75f);
                label.fontStyle = current ? FontStyles.Bold : FontStyles.Normal;
                label.text = g.label.ToUpperInvariant();
            }
            foreach (var kv in stopMarkers)
            {
                var group = PhaseGroups.First(g => g.label == kv.Key.phase);
                var set = kv.Key.myTurn ? session.MyTurnStops : session.OpponentTurnStops;
                bool on = session.FullControl || group.steps.Any(set.Contains);
                kv.Value.color = on ? (session.FullControl ? Theme.AutoTap : Theme.Text) : Color.clear;
            }
        }

        RectTransform preparing;

        /// <summary>
        /// Before the opening hand (turn 0, nothing asked yet) the table is empty: a dimmed "Shuffling up" with a
        /// spinner instead of a bare board with live buttons. Gone as soon as Forge asks something or turn 1 starts.
        /// </summary>
        void RefreshPreparing(StateMessage s)
        {
            bool show = (s == null || s.turn == 0) && session.GameOver == null && session.PendingRequest == null
                        && !Decision() && !session.Buttons.ok.enabled;
            if (preparing == null && show)
            {
                preparing = Stage.Layer(Ui.Stretch(Ui.Panel(root, "Preparing", new Color(0, 0, 0, Stage.DimAlpha)).rectTransform));
                var t = Ui.Text(preparing, "SHUFFLING UP", 30, Theme.Gold, TextAlignmentOptions.Center);
                if (Theme.Display != null) t.font = Theme.Display;
                t.characterSpacing = 12;
                Ui.Anchor(t.rectTransform, 0, 0.5f, 1, 0.6f);
                var spin = Ui.Spinner(preparing, 48);
                spin.anchorMin = spin.anchorMax = new Vector2(0.5f, 0.44f);
            }
            if (preparing != null)
            {
                preparing.gameObject.SetActive(show);
                if (show) preparing.SetAsLastSibling();
            }
        }

        int historyResets = -1;

        /// <summary>
        /// The history column: plays ("Player › Card", yours in blue), Forge's game log (lands, combat, damage, life,
        /// cards moving; quiet, with an icon per kind; turns as gold separators) and notices. New lines are appended;
        /// it is redrawn only after an undo. Lines about a card preview it on hover.
        /// </summary>
        void RefreshHistory()
        {
            if (session.HistoryVersion == lastHistoryCount && session.HistoryResets == historyResets) return;
            int added = session.HistoryVersion - lastHistoryCount;
            bool redraw = session.HistoryResets != historyResets || lastHistoryCount < 0 || added > session.History.Count;
            lastHistoryCount = session.HistoryVersion;
            historyResets = session.HistoryResets;
            if (redraw) { Ui.Clear(historyContent); added = session.History.Count; }
            foreach (var h in session.History.Skip(System.Math.Max(0, session.History.Count - System.Math.Min(added, 120))))
                HistoryLine(h);
            for (int i = 0; i < historyContent.childCount - 120; i++) Object.Destroy(historyContent.GetChild(i).gameObject);
            Canvas.ForceUpdateCanvases();
            historyScroll.verticalNormalizedPosition = 0;
        }

        void HistoryLine(HistoryEntry h)
        {
            string text;
            if (h.Player != null)
                text = "<color=" + (h.Mine ? "#5B8DEF" : "#8A93A6") + ">" + Short(h.Player) + "</color>  <b>" + h.Text + "</b>";
            else if (h.Kind == "TURN")
                text = "<color=#E2C275><size=12><cspace=2>" + ShortNames(h.Text).ToUpperInvariant() + "</cspace></size></color>";
            else if (h.Kind != null)
                text = "<color=#5D6575>" + Icons.Game(LogIcon(h.Kind)) + "</color> <color=#AEB5C2><size=13>" + Icons.Symbols(ShortNames(h.Text)) + "</size></color>";
            else
                text = h.Text;
            var t = Ui.Text(historyContent, text, 14, Theme.Text);
            t.overflowMode = TextOverflowModes.Overflow;
            if (h.Kind == "TURN") t.margin = new Vector4(0, 8, 0, 0);
            if (h.Card != null)
            {
                t.raycastTarget = true;
                var card = h.Card;
                Hover.Attach(t.gameObject, () => Inspect(card), () => Inspect(null));
            }
        }

        static string LogIcon(string kind)
        {
            switch (kind)
            {
                case "COMBAT": return Icons.Sword;
                case "DAMAGE": return Icons.CrossedSwords;
                case "LIFE": return Icons.Heart;
                case "LAND": return Icons.Cards;
                case "DISCARD": case "ZONE_CHANGE": return Icons.Tombstone;
                case "GAME_OUTCOME": return Icons.Crown;
                default: return Icons.Scroll;
            }
        }

        /// <summary>Player names in Forge's text without their deck names.</summary>
        string ShortNames(string text)
        {
            if (session.State == null) return text;
            foreach (var p in session.State.players) text = text.Replace(p.name, Short(p.name));
            return text;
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
            if (text.StartsWith("Priority:") || text.StartsWith("Waiting for")) text = ""; // status, not an instruction
            // Declaring attackers / blockers needs no words: the creatures that can attack or block carry a sword or
            // shield medallion, and the main button says what will happen.
            bool attacking = (p?.message ?? "").StartsWith("Select creatures to attack");
            bool blocking = (p?.message ?? "").StartsWith("Select creatures to block");
            if (attacking || blocking) text = "";
            CardWidget.SelectableIcon = attacking ? Icons.Game(Icons.Sword) : blocking ? Icons.Game(Icons.Shield) : null;

            text = text.Replace("card(s)", "cards");
            // Forge's prompts are "Card - what it does\n\nInstruction": the card is on screen, the instruction is the prompt.
            var blocks = System.Text.RegularExpressions.Regex.Split(text, @"\n\s*\n");
            if (blocks.Length > 1 && System.Text.RegularExpressions.Regex.IsMatch(blocks[0], @"^[^.\n]{2,60}? - "))
                text = string.Join("\n", blocks.Skip(1));
            var lines = System.Text.RegularExpressions.Regex.Replace(text, @" \(\d+\)", "")
                .Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            // Forge's "Card - what it does" line repeats the card that is already on screen (casting / stack): with an
            // instruction after it, the instruction alone is the prompt.
            if (lines.Count > 1 && System.Text.RegularExpressions.Regex.IsMatch(lines[0], @"^[^.]{2,60}? - ")) lines.RemoveAt(0);
            text = string.Join("  ·  ", lines);
            text = Icons.Symbols(text);
            if (session.GameOver != null)
                text = session.GameOver.draw ? "Game over: draw." : $"Game over: {session.GameOver.winner} won after {session.GameOver.turns} turns.";
            else if (text.Length > 0 && session.Selection.max > 1 && !text.Contains("can be targeted")) // Forge's own count otherwise
            {
                var sel = session.Selection; // how many, in words (nothing for the usual "exactly one")
                string count = sel.min == sel.max ? $"choose {sel.max}" : sel.min == 0 ? $"up to {sel.max}" : $"{sel.min} to {sel.max}";
                text += $"  <color=#8A93A6>({count} · {sel.chosenIds.Count} chosen)</color>";
            }
            promptText.text = text;
            promptBanner.gameObject.SetActive(text.Length > 0 && session.GameOver == null && !Decision() && !picker.gameObject.activeSelf);
            promptBanner.SetSiblingIndex(spotlight.GetSiblingIndex()); // above the board, below popups
            // At most 960 wide, wrapped, never cut: the box grows upward to fit.
            float width = Mathf.Clamp(promptText.GetPreferredValues(text, 9999, 0).x + 52, 320, 960);
            promptBanner.sizeDelta = new Vector2(width, promptText.GetPreferredValues(text, width - 48, 0).y + 22);

            var b = session.Buttons;
            bool live = session.IsConnected && session.GameOver == null && !requestDialog.IsOpen;
            Ui.SetLabel(okButton, ContextLabel(p?.message ?? "", b.ok.label));
            okButton.interactable = live && b.ok.enabled;
            Ui.SetLabel(cancelButton, string.IsNullOrEmpty(b.cancel.label) ? "Cancel"
                : b.cancel.label == "Alpha Strike" ? Icons.Game(Icons.Sword) + "  All attack" : b.cancel.label);
            cancelButton.interactable = live && b.cancel.enabled;

            var st = session.State;
            bool priority = (p?.message ?? "").StartsWith("Priority:") && b.ok.enabled;
            resolveAllButton.gameObject.SetActive(live && priority && st != null && st.stack.Count >= 2);
            string y = st?.yield;
            yieldPill.gameObject.SetActive(live && y != null);
            if (y != null)
                yieldPillText.text = Icons.Game(Icons.Hourglass) + "  " + (y == "turn" ? "Passing to end of turn" : y == "stack" ? "Resolving the stack" : "Passing to your stop") + "   <color=#8A93A6>×</color>";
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
                panel.Root.color = session.IsOpponent(p) ? new Color(1, 1, 1, 0.035f) : new Color(0.35f, 0.9f, 0.85f, 0.05f);
                panel.Outline.effectColor = targetable ? Theme.Selectable : Color.clear;
                Ui.Clear(panel.Info);
                PlayerInfo(panel.Info, p, targetable);
                // Cards fill from the seam upward: creatures nearest you, lands at the back.
                var piles = Piles(p.battlefield.Where(c => !Tucked(c)).OrderBy(c => c.IsLand ? 1 : 0)).ToList();
                float scale = FitScale(panel.Grid, piles.Count, others.Count == 1 ? 1.15f : 1.0f);
                foreach (var group in piles)
                {
                    var w = pool.Get(group[0].id, panel.Grid);
                    HandCard.Detach(w);
                    BattlefieldDrag.Detach(w);
                    w.Bind(group[0], session.HighlightFor(group[0].id), scale * 0.94f, group.Count, session.CombatNote(group[0].id));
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
            // A faintly lit plate (soft-edged) under each opponent, their badge top-centre, their board below it.
            var plate = Ui.Panel(opponentsArea, "Opponent " + playerId, Color.clear);
            plate.sprite = Theme.Soft;
            plate.type = Image.Type.Sliced;
            var panel = new OpponentPanel { Root = plate };
            Ui.Size(panel.Root, -1, -1, 1, 1);
            panel.Outline = panel.Root.gameObject.AddComponent<Outline>();
            panel.Outline.effectDistance = new Vector2(2, -2);
            panel.Info = Ui.Rect(panel.Root.transform, "Hero");
            panel.Info.anchorMin = panel.Info.anchorMax = panel.Info.pivot = new Vector2(0.5f, 1);
            panel.Info.sizeDelta = new Vector2(HeroWidth, HeroHeight);
            panel.Info.anchoredPosition = new Vector2(0, -4);
            panel.Grid = Grid((RectTransform)panel.Root.transform, "Battlefield", 0, 1, HeroHeight + 6, 0.7f);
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
            if (session.State.players.Any(p => p.battlefield.Any(c => c.id == cardId))) Landed(cardId);
            var card = session.FindCard(cardId);
            return card == null ? null : Get(playerAnchors, card.controllerId);
        }

        /// <summary>A card changed place on the table: entering the battlefield (e.g. from the hand) makes a sound.</summary>
        void Moved(int cardId)
        {
            if (session.State.players.Any(p => p.battlefield.Any(c => c.id == cardId)) && !landedRecently.Contains(cardId)) Landed(cardId);
        }

        readonly HashSet<int> landedRecently = new HashSet<int>();

        /// <summary>A permanent arrives: it slams down as its slide ends, and a gold ring bursts out under it.</summary>
        void Landed(int cardId)
        {
            Sfx.Play("play");
            if (!cardAnchors.TryGetValue(cardId, out var at) || at == null) return;
            landedRecently.Add(cardId);
            var w = at.GetComponent<CardWidget>();
            if (w != null) Juice.Punch(w.Motion, 0.22f);
            ImpactRing.Spawn(fxLayer, at.position, Mathf.Max(at.rect.width, 80) * 1.6f, 0.18f);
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

        void ShowPreview(CardWidget w)
        {
            // Under an open view (a question, a pick, a page) only that view's cards preview: a hand card the pointer
            // still rests on must not cover the question it just opened.
            var top = TopView();
            if (top != null && !w.transform.IsChildOf(top)) { preview.Hide(); return; }
            preview.Show(w.Card, (RectTransform)w.transform, LiveInfo(w.Card), w.GetComponent<HandCard>() != null);
        }

        /// <summary>The centre-stage view currently over the table (topmost first), or null.</summary>
        RectTransform TopView()
        {
            if (help != null && help.IsOpen) return help.Root;
            if (yieldOptions != null && yieldOptions.IsOpen) return yieldOptions.Root;
            if (requestDialog != null && requestDialog.IsOpen) return requestDialog.Root;
            if (picker != null && picker.gameObject.activeSelf) return picker;
            if (decision != null && decision.gameObject.activeSelf) return decision;
            return null;
        }
        void HidePreview(CardWidget w) => preview.Hide();

        /// <summary>The game's screen is going away: stop listening to the card-wide events.</summary>
        public void Dispose()
        {
            CardWidget.HoverStarted -= ShowPreview;
            CardWidget.HoverEnded -= HidePreview;
        }

        /// <summary>The "How to play" page (Help button, F1).</summary>
        public void ToggleHelp()
        {
            if (help == null) help = new HelpOverlay(root);
            help.Toggle();
        }

        HelpOverlay help;

        /// <summary>Esc: close an open page or zone popup, else press Forge's Cancel (e.g. stop casting and untap what was tapped).</summary>
        public void Cancel()
        {
            if (help != null && help.IsOpen) { help.Hide(); return; }
            if (yieldOptions != null && yieldOptions.IsOpen) { yieldOptions.Close(); return; }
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
                pool.anchoredPosition = new Vector2(0, -20); // just under the badge
                Ui.HRow(pool, 4, 0, TextAnchor.MiddleCenter);
                foreach (var kv in me.manaPool)
                {
                    string color = kv.Key;
                    var b = Ui.Button(pool, kv.Value + " " + Icons.ManaCost("{" + color + "}"), () => session.UseMana(color), 16);
                    Ui.Size(b, 48);
                }
            }

            var creatures = Piles(me.battlefield.Where(c => !c.IsLand && !Tucked(c))).ToList();
            float mainScale = FitScale(myBattlefieldMain, creatures.Count, 1.3f);
            foreach (var group in creatures)
            {
                var mine = pool.Get(group[0].id, myBattlefieldMain);
                HandCard.Detach(mine);
                mine.Bind(group[0], session.HighlightFor(group[0].id), mainScale * 0.96f, group.Count, session.CombatNote(group[0].id));
                Anchor(group, mine);
                int id = group[0].id;
                if (group[0].IsCreature) BattlefieldDrag.Attach(mine, arrows, target => DropOn(id, target));
                else BattlefieldDrag.Detach(mine);
            }
            // Identical lands in the same state form one pile (×N); a click uses the pile's first land, and the
            // tapped one then joins the tapped pile.
            var lands = me.battlefield.Where(c => c.IsLand && !Tucked(c))
                .GroupBy(c => $"{c.name}|{c.setCode}|{c.tapped}|{CounterKey(c)}|{session.HighlightFor(c.id)}|{c.keywords?.Count}")
                .Select(g => g.ToList()).ToList();
            float landScale = FitScale(myBattlefieldLands, lands.Count, 1.0f);
            foreach (var group in lands)
            {
                var w = pool.Get(group[0].id, myBattlefieldLands);
                HandCard.Detach(w);
                BattlefieldDrag.Detach(w);
                w.Bind(group[0], session.HighlightFor(group[0].id), landScale * 0.95f, group.Count);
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
                w.Bind(c, session.HighlightFor(c.id), commanders.Count > 1 ? 0.62f : 0.8f);
                me.commanderCasts.TryGetValue(c.id.ToString(), out int casts);
                if (casts > 0) TaxBadge(w, 2 * casts);
            }

            // Hand: overlapping fan (each card shows ~70% of its width), tighter when it would not fit.
            float cell = CardWidget.BaseHeight * HandScale, width = myHand.rect.width;
            int total = me.hand.Count;
            float overlapStep = CardWidget.BaseWidth * HandScale * 0.66f;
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
                group.alpha = anyPlayable && session.HighlightFor(c.id) == CardHighlight.None ? 0.75f : 1f;
                int handSize = me.hand.Count;
                HandCard.Attach(widget, (RectTransform)myHand.parent, i, total, () => ClickCard(c),
                    index => session.ReorderHand(c.id, Mathf.Min(index, handSize - 1)), session.HighlightFor(c.id) == CardHighlight.Playable);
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
            const float size = 80;

            // Portrait in a ring (left), life on a plate across its foot.
            var ringColor = chosen ? Color.white : targetable ? Theme.Selectable : active ? Theme.Gold : Theme.Steel;
            var ring = Ui.Panel(col, "Ring " + id, ringColor);
            ring.sprite = Theme.Circle;
            var ringRt = ring.rectTransform;
            ringRt.anchorMin = ringRt.anchorMax = ringRt.pivot = new Vector2(0, 1);
            ringRt.sizeDelta = new Vector2(size + 8, size + 8);
            ringRt.anchoredPosition = new Vector2(0, 0);
            if (active || targetable) Ui.Glow(ringRt, new Color(ringColor.r, ringColor.g, ringColor.b, 0.55f), 18);
            var face = Ui.Panel(ring.transform, "Portrait", new Color(0.1f, 0.12f, 0.16f), false);
            face.sprite = Theme.Circle;
            face.rectTransform.anchorMin = face.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            face.rectTransform.sizeDelta = new Vector2(size, size);
            face.gameObject.AddComponent<Mask>();
            var portrait = Portrait(p);
            // Under the art: the commander's colours as mana symbols (shown when its image can't be found).
            string colours = portrait == null ? "" : System.Text.RegularExpressions.Regex.Replace(portrait.manaCost ?? "", @"\{\d+\}|\{X\}", "");
            string sigil = colours.Length > 0 ? Icons.ManaCost(colours) : Short(p.name).Substring(0, 1);
            var mark = Ui.Text(face.transform, sigil, sigil.Length > 1 ? size * 0.28f : size * 0.5f, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Stretch(mark.rectTransform, 6, 6, 6, 6);
            mark.overflowMode = TextOverflowModes.Overflow;
            if (Theme.Display != null && sigil.Length == 1) mark.font = Theme.Display;
            var art = Ui.Rect(face.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(art.rectTransform);
            art.raycastTarget = false;
            art.enabled = false;
            if (portrait != null)
            {
                CardImages.Instance.Get(portrait.name, portrait.Printing, tex =>
                {
                    if (art == null) return;
                    art.texture = tex;
                    art.uvRect = new Rect(0.19f, 0.445f, 0.62f, 0.445f); // a square from the card's art box
                    art.enabled = true;
                });
            }
            // Your own portrait opens the emotes (as in Arena), unless Forge is asking you to pick a player.
            Ui.Clickable(ring.gameObject, () =>
            {
                if (id == session.Me?.id && !session.Selection.selectablePlayerIds.Contains(id)) ToggleEmotes();
                else session.ClickPlayer(id);
            });
            if (p.id != session.Me?.id && !session.IsOpponent(p))
            {
                var ally = Ui.Text(ring.transform, Icons.Game(Icons.Shield, "#5EEAD4"), 18, Color.white, TextAlignmentOptions.Center);
                ally.rectTransform.anchorMin = ally.rectTransform.anchorMax = new Vector2(1, 1);
                ally.rectTransform.sizeDelta = new Vector2(24, 24);
            }
            playerAnchors[id] = ringRt;

            bool low = p.life <= 10;
            var plate = Ui.Round(Ui.Panel(col, "Life " + id, low ? new Color(0.5f, 0.08f, 0.1f, 0.96f) : new Color(0.04f, 0.05f, 0.07f, 0.94f), false));
            var plateRt = plate.rectTransform;
            plateRt.anchorMin = plateRt.anchorMax = plateRt.pivot = new Vector2(0, 1);
            plateRt.sizeDelta = new Vector2(size, 36);
            plateRt.anchoredPosition = new Vector2(4, -size + 8);
            var plateOutline = plate.gameObject.AddComponent<Outline>();
            plateOutline.effectColor = active ? new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.85f) : new Color(1, 1, 1, 0.14f);
            plateOutline.effectDistance = new Vector2(1, -1);
            var life = Ui.Text(plate.transform, p.life.ToString(), 28, Color.white, TextAlignmentOptions.Center);
            if (Theme.Display != null) life.font = Theme.Display;
            life.fontStyle = FontStyles.Bold;
            life.textWrappingMode = TextWrappingModes.NoWrap;
            life.overflowMode = TextOverflowModes.Overflow; // Cinzel's tall line box is larger than the plate
            Ui.Stretch(life.rectTransform, 0, 0, 0, 2);

            // Right of the portrait: name, counts, then zones and the command zone. The text is a click target too.
            float x = size + 18;
            var sb = new StringBuilder();
            sb.Append("<b>").Append(p.id == session.Me?.id ? "You" : Short(p.name)).Append("</b>\n<size=15><color=#AEB6C4>");
            sb.Append(Icons.Game(Icons.Cards)).Append(' ').Append(p.handCount).Append("    ");
            sb.Append(Icons.Game(Icons.Book)).Append(' ').Append(p.libraryCount).Append("</color></size>");
            foreach (var kv in p.counters)
            {
                if (kv.Key == "POISON") sb.Append("    ").Append(Icons.Game(Icons.Poison, "#A3E635")).Append(" <b>").Append(kv.Value).Append("</b>");
                else sb.Append("    ").Append(kv.Key.ToLowerInvariant()).Append(' ').Append(kv.Value);
            }
            foreach (var kv in p.commanderCasts)
                if (kv.Value > 0) sb.Append("    ").Append(Icons.Game(Icons.Crown, "#E2C275")).Append(" +").Append(2 * kv.Value);
            foreach (var cd in p.commanderDamageTaken)
                sb.Append("    ").Append(Icons.Game(Icons.CrossedSwords, "#F87171")).Append(' ').Append(cd.damage);
            var t = Ui.Text(col, sb.ToString(), 18, Theme.Text, TextAlignmentOptions.TopLeft, "Player " + id);
            t.rectTransform.anchorMin = new Vector2(0, 1);
            t.rectTransform.anchorMax = new Vector2(1, 1);
            t.rectTransform.pivot = new Vector2(0, 1);
            t.rectTransform.offsetMin = new Vector2(x, -58);
            t.rectTransform.offsetMax = new Vector2(0, -4);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = true; // the text itself receives the click (a GameObject can hold only one Graphic)
            Ui.Clickable(t.gameObject, () => session.ClickPlayer(id));

            var row = Ui.Rect(col, "Zones");
            row.anchorMin = new Vector2(0, 1);
            row.anchorMax = new Vector2(1, 1);
            row.pivot = new Vector2(0, 1);
            row.offsetMin = new Vector2(x, -94);
            row.offsetMax = new Vector2(0, -62);
            Ui.HRow(row, 6, 0, TextAnchor.MiddleLeft);
            foreach (var (zone, label, icon, count) in new[] { ("graveyard", "Graveyard", Icons.Tombstone, p.graveyard.Count), ("exile", "Exile", Icons.Exile, p.exile.Count) })
            {
                var b = Ui.Button(row, Icons.Game(icon) + " " + count, () => { viewPlayerId = id; viewZone = zone; Refresh(); }, 15, label + " " + id);
                Ui.Size(b, 58, 30);
                Theme.Ghost(b);
                zoneAnchors[(id, zone)] = (RectTransform)b.transform;
                if (count == 0) Ui.GetOrAdd<CanvasGroup>(b.gameObject).alpha = 0.35f; // empty: quiet, but still the anchor for cards going there
            }
            if (p.id != session.Me?.id && p.command.Count > 0)
            {
                // Their command zone as one medallion: a crown (commanders) with a count, the first card on hover.
                var first = p.command[0];
                int commanders = p.command.Count(c => p.commanderIds.Contains(c.id));
                string text = commanders > 0 ? Icons.Game(Icons.Crown, "#E2C275") + (commanders > 1 ? " " + commanders : "") : Icons.Game(Icons.Skull, "#F87171");
                var chip = Ui.Button(row, text, null, 16, "Command " + first.id);
                Ui.Size(chip, commanders > 1 ? 50 : 32, 30).minWidth = 32;
                chip.GetComponent<Image>().color = new Color(0.3f, 0.23f, 0.08f, 0.95f);
                Hover.Attach(chip.gameObject, () => Inspect(first), () => Inspect(null));
                chip.onClick.AddListener(() => ClickCard(first)); // e.g. an opponent's commander as a target
            }
        }

        /// <summary>The card whose art is the player's portrait: one of their commanders, wherever it is now.</summary>
        CardState Portrait(PlayerState p)
        {
            if (portraits.TryGetValue(p.id, out var known)) return known;
            if (p.commanderIds.Count == 0) return null;
            // Prefer a printed card (it has a set and an image) over our custom ones.
            var all = p.commanderIds.Select(session.FindCard).Where(x => x != null).ToList();
            var c = all.FirstOrDefault(x => !string.IsNullOrEmpty(x.setCode)) ?? all.FirstOrDefault();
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
                    Hover.Attach(row.gameObject, () => Inspect(src), () => Inspect(null));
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
        /// <summary>
        /// Under the spotlighted stack item (Forge desktop's stack menu): always pass for this ability, and for an
        /// optional trigger of yours always yes / always no. Lit while on; click again to be asked again.
        /// </summary>
        void StackOptions(StackItemState top)
        {
            if (top.yieldKey == null) return;
            var row = Ui.Rect(spotlight, "Stack Options");
            row.anchorMin = new Vector2(0, 0);
            row.anchorMax = new Vector2(1, 0);
            row.pivot = new Vector2(0.5f, 1);
            row.sizeDelta = new Vector2(0, 34);
            row.anchoredPosition = new Vector2(0, -6);
            Ui.HRow(row, 6, 0, TextAnchor.MiddleCenter);
            session.AutoYields.TryGetValue(top.yieldKey, out var current);
            bool mine = session.MyPlayerIds.Contains(top.controllerId);
            void Option(string mode, string label, string tip)
            {
                bool on = current == mode;
                var b = Ui.Button(row, label, () =>
                {
                    session.AutoYield(top, on ? "off" : mode);
                    spotlightItemId = -1; // redraw the options lit / unlit
                }, 14, "Yield " + mode);
                Theme.Ghost(b);
                if (on) b.GetComponent<Image>().color = new Color(0.36f, 0.27f, 0.1f, 0.95f);
                Ui.Size(b, 104, 32);
                Tooltip.Attach(b.GetComponent<Image>(), tip);
            }
            Option("yield", "Always pass", "<b>Always pass</b>\nDon't stop for this ability again this game (Forge's auto-yield).");
            if (top.optionalTrigger && mine)
            {
                Option("yes", "Always yes", "<b>Always yes</b>\nAnswer this \"you may\" trigger with yes from now on, without asking.");
                Option("no", "Always no", "<b>Always no</b>\nAnswer this \"you may\" trigger with no from now on, without asking.");
            }
        }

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
                Sfx.Play("spell"); // something new on the stack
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
                var card = top.source?.Face() ?? new CardState { id = -top.id, name = FirstLine(top.text) };
                var w = CardWidget.Create(holder, card, CardHighlight.None, 2.4f, Inspect, _ => session.ClickStackItem(top.id));
                StackOptions(top);
                // The spell we were casting flies from where it hovered onto the stack.
                if (casting != null && top.sourceCardId == casting.id && castingHolder != null && castingHolder.gameObject.activeSelf)
                    w.SlideFrom(castingHolder.position);
                var rt = (RectTransform)w.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(CardWidget.BaseHeight * 2.4f, CardWidget.BaseHeight * 2.4f);
                spotlight.gameObject.SetActive(true);
                Juice.Appear(spotlight.gameObject, 0.85f); // grows in (per frame, not per state message)
                spotlight.GetComponent<AppearOnEnable>().Play();
            }
            spotlight.gameObject.SetActive(true);
            spotlight.SetAsLastSibling();
            picker.SetAsLastSibling();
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
            return session.PendingRequest == null && (session.Buttons.ok.enabled && (ok == "Keep" || ok == "Play") || Tucking());
        }

        /// <summary>Putting cards on the bottom after a mulligan (Forge's mulligan flag while we have a live prompt).</summary>
        bool Tucking() =>
            session.State != null && session.State.mulligan && session.Me != null && session.Buttons.ok.label != "Keep" &&
            (session.Buttons.ok.enabled || session.Buttons.cancel.enabled);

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
            // The table dims for a moment so the ribbon never sits on top of lit cards.
            var scrim = Ui.Panel(root, "Turn Banner", new Color(0, 0, 0, 0.55f), false);
            Ui.Stretch(scrim.rectTransform);
            var band = Ui.Panel(scrim.transform, "Ribbon", new Color(0.02f, 0.03f, 0.04f, 0.9f), false);
            band.sprite = Theme.Seam;
            banner = band.rectTransform;
            banner.anchorMin = new Vector2(0, 0.62f);
            banner.anchorMax = new Vector2(1, 0.62f);
            banner.sizeDelta = new Vector2(0, 104);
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
            scrim.gameObject.AddComponent<FadeOut>().Duration = 1.3f;
            banner = scrim.rectTransform;
        }

        void RefreshDecision()
        {
            bool show = Decision();
            if (decision == null)
            {
                decision = Stage.Layer(Ui.Stretch(Ui.Panel(root, "Decision", new Color(0, 0, 0, Stage.DimAlpha)).rectTransform));
                Juice.Appear(decision.gameObject);
                decision.gameObject.SetActive(false);
            }
            decision.gameObject.SetActive(show);
            if (!show) return;
            decision.SetAsLastSibling();
            Ui.Clear(decision);
            var b = session.Buttons;
            bool tucking = Tucking();
            bool mulligan = b.ok.label == "Keep" || tucking;
            string heading = b.ok.label == "Keep" ? "Keep this hand?"
                : System.Text.RegularExpressions.Regex.Replace((session.Prompt?.message ?? "").Split('\n')[0], @"card\(s\)", "cards");
            var title = Ui.Text(decision, heading, 34, Color.white, TextAlignmentOptions.Center);
            Ui.Anchor(title.rectTransform, 0.1f, 0.78f, 0.9f, 0.9f);
            title.fontStyle = FontStyles.Bold;
            if (Theme.Display != null) title.font = Theme.Display;
            if (mulligan && session.Me != null)
            {
                var cards = Ui.Rect(decision, "Hand");
                Ui.Anchor(cards, 0.05f, 0.32f, 0.95f, 0.76f);
                // Big and overlapping like a held hand; hovering lifts a card and shows it large.
                float scale = root.rect.height * 0.4f / CardWidget.BaseHeight;
                Ui.HRow(cards, -CardWidget.BaseHeight * scale * 0.45f, 0, TextAnchor.MiddleCenter);
                foreach (var c in session.Me.hand)
                {
                    var w = CardWidget.Create(cards, c, tucking ? session.HighlightFor(c.id) : CardHighlight.None, scale, _ => { },
                        tucking ? card => session.ClickCard(card.id) : (System.Action<CardState>)(_ => { }));
                    w.gameObject.AddComponent<HoverLift>().Lowered = tucking && session.Selection.chosenIds.Contains(c.id);
                }
            }
            var row = Ui.Rect(decision, "Choices");
            Ui.Anchor(row, 0.3f, 0.14f, 0.7f, 0.24f);
            Ui.HRow(row, 20, 0, TextAnchor.MiddleCenter);
            // Same order as every view: the dark answer left, the gold one right.
            if (b.cancel.enabled)
            {
                var cancelB = Ui.Button(row, b.cancel.label, () => session.PressCancel(), 26, "Decision Cancel");
                Theme.Ghost(cancelB);
                Ui.Size(cancelB, 340);
            }
            var okB = Ui.Primary(Ui.Button(row, b.ok.label, () => session.PressOk(), 26, "Decision OK"));
            okB.interactable = b.ok.enabled;
            Ui.Size(okB, 340);
        }

        void RefreshGameOver()
        {
            var over = session.GameOver;
            if (over == null || gameOverPanel != null) return;
            gameOverPanel = Stage.Layer(Ui.Stretch(Ui.Panel(root, "Game Over", new Color(0, 0, 0, 0.7f)).rectTransform));
            Juice.Appear(gameOverPanel.gameObject, 0.9f);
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
            Theme.Ghost(Ui.Button(row, "Menu", () => onMenu(), 24, "Game Over Menu"));
            Ui.Primary(Ui.Button(row, "Rematch", () => onRematch(), 24, "Rematch"));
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
            string zone = MyZoneOf(c.id);
            if (zone == "hand" || zone == "command")
            {
                casting = c;
                castingZone = zone;
                castingFrom = cardAnchors.TryGetValue(c.id, out var at) && at != null ? at.position : (Vector3?)null;
            }
            session.ClickCard(c.id);
        }

        CardState casting;     // the card we last played from hand or command zone, until Forge puts it somewhere
        string castingZone;
        Vector3? castingFrom;

        /// <summary>Which of my zones holds the card ("hand", "command", "battlefield"...), or null.</summary>
        string MyZoneOf(int id)
        {
            var me = session.Me;
            if (me == null) return null;
            if (me.hand.Any(x => x.id == id)) return "hand";
            if (me.command.Any(x => x.id == id)) return "command";
            if (me.battlefield.Any(x => x.id == id)) return "battlefield";
            return session.FindCard(id) != null ? "elsewhere" : null;
        }
        RectTransform castingHolder;
        int castingShownId = -1;

        /// <summary>
        /// While a spell is being cast (costs, targets) Forge has taken it out of the hand but not yet put it on the
        /// stack. Arena keeps it in view: it hovers above the hand until it lands on the stack, or goes back.
        /// </summary>
        void RefreshCasting(StateMessage s)
        {
            if (castingHolder == null)
            {
                castingHolder = Ui.Rect(root, "Casting");
                castingHolder.anchorMin = castingHolder.anchorMax = new Vector2(0.76f, (HandTop + SeamY) / 2);
                castingHolder.pivot = new Vector2(0.5f, 0.5f);
                castingHolder.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            }
            string zone = casting == null ? null : MyZoneOf(casting.id);
            bool onStack = casting != null && s != null && s.stack.Any(i => i.sourceCardId == casting.id);
            bool limbo = casting != null && s != null && zone == null && !onStack;
            if (casting != null && (onStack || (zone != null && zone != castingZone)))
                casting = null; // it arrived somewhere (still in its own zone = not played yet, keep waiting)
            castingHolder.gameObject.SetActive(limbo);
            if (!limbo) { castingShownId = -1; return; }
            castingHolder.SetSiblingIndex(spotlight.GetSiblingIndex());
            if (castingShownId == casting.id) return;
            castingShownId = casting.id;
            Ui.Clear(castingHolder);
            float scale = 1.9f;
            castingHolder.sizeDelta = new Vector2(CardWidget.BaseHeight * scale, CardWidget.BaseHeight * scale);
            var glow = Ui.Panel(castingHolder, "Glow", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f), false);
            glow.sprite = Theme.Soft;
            glow.type = Image.Type.Sliced;
            glow.rectTransform.sizeDelta = new Vector2(CardWidget.BaseWidth * scale + 40, CardWidget.BaseHeight * scale + 40);
            glow.gameObject.AddComponent<Pulse>();
            var w = CardWidget.Create(castingHolder, casting, CardHighlight.None, scale, _ => { }, _ => { });
            var rt = (RectTransform)w.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            if (castingFrom.HasValue) w.SlideFrom(castingFrom.Value);
        }

        /// <summary>Preview for things that are not card widgets (stack rows, dialog options, chips): at the pointer.</summary>
        void Inspect(CardState c)
        {
            if (c == null) preview.Hide(); // the pointer left what it was over
            else preview.ShowAtPointer(c, LiveInfo(c));
        }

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
            if (c.counters != null) foreach (var kv in c.counters) live.Append(kv.Value).Append(' ').Append(kv.Key).Append(kv.Value == 1 ? " counter. " : " counters. ");
            return live.ToString().Trim();
        }

        static readonly (string key, string text)[] Emotes =
        {
            ("hello", "Hello!"), ("gg", "Good game"), ("nice", "Nice!"), ("thinking", "Thinking…"), ("oops", "Oops"), ("wow", "Wow!"),
        };

        RectTransform emoteMenu;

        /// <summary>The emote chips above your portrait; picking one sends it to everyone at the table.</summary>
        void ToggleEmotes()
        {
            if (emoteMenu != null) { Object.Destroy(emoteMenu.gameObject); emoteMenu = null; return; }
            var me = session.Me;
            if (me == null || !playerAnchors.TryGetValue(me.id, out var at) || at == null) return;
            emoteMenu = Ui.Round(Ui.Panel(noticeLayer, "Emotes", Theme.Glass)).rectTransform;
            emoteMenu.pivot = new Vector2(0, 0);
            emoteMenu.anchorMin = emoteMenu.anchorMax = new Vector2(0.5f, 0.5f);
            emoteMenu.position = at.position;
            emoteMenu.anchoredPosition += new Vector2(-20, at.rect.height * 0.6f);
            emoteMenu.sizeDelta = new Vector2(190, Emotes.Length * 40 + 16);
            Ui.VCol(emoteMenu, 4, 8);
            Juice.Appear(emoteMenu.gameObject, 0.92f);
            foreach (var (key, text) in Emotes)
            {
                string k = key;
                var b = Ui.Button(emoteMenu, text, () => { session.SendEmote(k); ToggleEmotes(); }, 16, "Emote " + key);
                Theme.Ghost(b);
                Ui.Size(b, -1, 36);
            }
        }

        /// <summary>A speech bubble by the player's portrait for a few seconds.</summary>
        void ShowEmote(int playerId, string key)
        {
            if (!playerAnchors.TryGetValue(playerId, out var at) || at == null) return;
            string text = Emotes.FirstOrDefault(e => e.key == key).text;
            if (text == null) return;
            var bubble = Ui.Round(Ui.Panel(noticeLayer, "Emote Bubble", new Color(0.97f, 0.94f, 0.86f, 0.97f), false)).rectTransform;
            bubble.anchorMin = bubble.anchorMax = new Vector2(0.5f, 0.5f);
            bubble.pivot = new Vector2(0, 0);
            bubble.position = at.position;
            bubble.anchoredPosition += new Vector2(at.rect.width * 0.35f, at.rect.height * 0.35f);
            var t = Ui.Text(bubble, text, 20, Theme.Hex("#2A1606"), TextAlignmentOptions.Center);
            t.fontStyle = FontStyles.Bold;
            t.raycastTarget = false;
            bubble.sizeDelta = new Vector2(t.GetPreferredValues(text).x + 36, 44);
            Ui.Stretch(t.rectTransform);
            bubble.gameObject.AddComponent<FadeOut>().Duration = 3.2f;
            Sfx.Play("click");
        }

        RectTransform toasts;

        /// <summary>
        /// Forge's notes (an opponent's choice, "X picked {W}", errors) as small toasts under the top-right buttons:
        /// dark glass with a gold edge (red for errors), Forge's ids removed, mana symbols as icons. They stack (newest
        /// on top, at most four), fade after a few seconds, and a click dismisses one. Never over the board's middle.
        /// </summary>
        void ShowNotice(NoticeMessage n)
        {
            if (toasts == null)
            {
                toasts = Ui.Rect(noticeLayer, "Toasts");
                toasts.anchorMin = toasts.anchorMax = toasts.pivot = new Vector2(1, 1);
                toasts.anchoredPosition = new Vector2(-16, -76);
                toasts.sizeDelta = new Vector2(380, 0);
                var col = Ui.VCol(toasts, 8, 0);
                col.childControlHeight = true;
                col.childForceExpandHeight = false;
                toasts.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            string Clean(string x) => string.IsNullOrEmpty(x) ? "" : Icons.Symbols(System.Text.RegularExpressions.Regex.Replace(x, @" \(\d+\)", "").Trim());
            string title = Clean(n.title), message = Clean(n.message);
            if (title == message || message.StartsWith(title + " ")) title = ""; // Forge often repeats the card name

            bool error = n.type == "error";
            var box = Ui.Round(Ui.Panel(toasts, "Notice", Theme.Glass));
            box.transform.SetAsFirstSibling();
            var pad = box.gameObject.AddComponent<VerticalLayoutGroup>();
            pad.padding = new RectOffset(18, 14, 10, 10);
            pad.spacing = 2;
            pad.childControlHeight = pad.childControlWidth = true;
            pad.childForceExpandHeight = false;
            var edge = Ui.Panel(box.transform, "Edge", error ? Theme.Danger : Theme.Gold, false);
            edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            edge.rectTransform.anchorMin = new Vector2(0, 0);
            edge.rectTransform.anchorMax = new Vector2(0, 1);
            edge.rectTransform.pivot = new Vector2(0, 0.5f);
            edge.rectTransform.sizeDelta = new Vector2(4, -12);
            edge.rectTransform.anchoredPosition = new Vector2(6, 0);
            if (title.Length > 0)
            {
                var t = Ui.Text(box.transform, title.ToUpperInvariant(), 12, error ? Theme.Danger : Theme.Gold);
                t.characterSpacing = 3;
                t.raycastTarget = false;
            }
            var m = Ui.Text(box.transform, message, 16, Theme.Text);
            m.raycastTarget = false;
            Ui.Clickable(box.gameObject, () => Object.Destroy(box.gameObject)); // click to dismiss
            box.gameObject.AddComponent<FadeOut>().Duration = error ? 9f : 6f;
            for (int i = toasts.childCount - 1; i >= 4; i--) Object.Destroy(toasts.GetChild(i).gameObject);
        }
    }
}
