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
    /// One clash per attacker and damage step, even when Forge reorders or removes other attackers.
    public sealed class CombatStrikes
    {
        readonly HashSet<int> early = new HashSet<int>();
        readonly HashSet<int> regular = new HashSet<int>();

        public void Clear() { early.Clear(); regular.Clear(); }

        public bool Start(CombatEntry attack, bool first, System.Func<int, CardState> find)
        {
            bool Participates(int id)
            {
                var card = find(id);
                if (card == null) return false;
                if (card.HasKeyword("Double Strike")) return true;
                if (first) return card.HasKeyword("First Strike");
                // Both damage steps can be coalesced into a single snapshot.
                return !early.Contains(attack.attackerId) || !card.HasKeyword("First Strike");
            }
            if (!Participates(attack.attackerId) && !attack.blockerIds.Any(Participates)) return false;
            return (first ? early : regular).Add(attack.attackerId);
        }
    }

    /// <summary>
    /// The game table. One continuous surface: opponents across the top, you below the glowing seam (with the phase
    /// strip on it), your hand fanned along the bottom, the main action button bottom-right, the stack floating at
    /// the right edge only while something is on it, history faint on the left. Each player has a hero badge
    /// (commander portrait, life). Cards preview beside the pointer.
    /// Everything is redrawn from <see cref="GameSession"/> whenever Forge sends something new.
    /// Clicks only send actions; nothing on screen changes until Forge answers.
    /// </summary>
    public sealed class TableScreen : IPacing, IStateVisualBoundary
    {
        /// <summary>Plays a card from hand as if clicked on the table (used by the capture autopilot).</summary>
        public static System.Action<int> PlayFromHand;

        readonly GameSession session;
        readonly RectTransform root;

        Image turnBadge;
        TextMeshProUGUI turnText, fullControlTag;
        readonly Dictionary<(bool myTurn, string phase), Image> stopMarkers = new Dictionary<(bool myTurn, string phase), Image>();
        RectTransform historyContent;
        ScrollRect historyScroll;
        Image historyGrain;
        bool triedHistoryGrain;
        RectTransform opponentsArea;
        RectTransform myInfoBar, myHand, myPiles;
        CommanderHeroIcon myHeroIcon;
        BoardRows myRows;

        RectTransform stackContent, stackBox, gearMenu, historyPanel, myHero;
        readonly Dictionary<int, CardState> portraits = new Dictionary<int, CardState>();
        TextMeshProUGUI promptText;
        Button okButton, cancelButton, resolveAllButton, payLifeButton;
        TextMeshProUGUI primaryActionLabel, secondaryActionLabel;
        Image okGlow;
        RectTransform yieldPill;
        TextMeshProUGUI yieldPillText;
        YieldOptionsPanel yieldOptions;
        GameSettingsPanel gameSettings;
        RequestDialog requestDialog;
        RectTransform noticeLayer, picker;
        Arrows arrows;
        CardPool pool;
        BoardView view = BoardView.Focus;
        RectTransform centreArea, myBoard, tableViewport, tableContent, windowsLayer, viewTools;
        PanZoom panZoom;
        readonly Dictionary<BoardView, Image> viewButtons = new Dictionary<BoardView, Image>();
        RectTransform spotlightCardSpot;
        RectTransform spotlight, spotlightHolder, fxLayer, promptBanner, decision, banner, gameOverPanel;
        Image vignette;
        Outline bannerEdge;
        RawImage promptArt;
        RectTransform handArea, actionDock;
        GameObject historyCorner; // stands over questions (look back while you decide), not over pages and the result
        readonly List<RectTransform> cornerButtons = new List<RectTransform>();
        Image promptStripe;
        string promptArtKey;
        bool awaitingMe;
        string lastBannerText = "";
        int bannerTurn = -1;
        HoverPreview preview;
        int lastClickedId = -1;
        readonly Dictionary<int, int> lastLife = new Dictionary<int, int>();
        // Cards that just died: when their graveyard pile may show them (after the death has played).
        readonly Dictionary<int, float> graveHold = new Dictionary<int, float>();
        // Life totals held during an effect that removes a card, then changes life.
        readonly Dictionary<int, int> shownLife = new Dictionary<int, int>();
        // Each creature's last power/toughness seen, so a pump or a shrink shows as "+2/+2" over the card.
        readonly Dictionary<int, (int p, int t)> lastPt = new Dictionary<int, (int, int)>();
        readonly List<(int id, string label, bool bad, float at)> ptPops = new List<(int, string, bool, float)>();
        readonly Dictionary<int, TextMeshProUGUI> lifeLabels = new Dictionary<int, TextMeshProUGUI>();
        readonly HashSet<int> handIdsBefore = new HashSet<int>();
        int spotlightItemId = -1;
        // Building the holder assigns its display identity. Options can invalidate spotlightItemId
        // to request a redraw without changing which live card the arrow belongs to.
        (int itemId, RectTransform holder) commanderSpotlightAnchor;
        RectTransform commandZone;
        readonly Dictionary<int, OpponentPanel> panels = new Dictionary<int, OpponentPanel>();
        string lastSides = ""; // which other players were opponents/allies when the boards were last arranged
        readonly Dictionary<(int player, string zone), RectTransform> zoneAnchors = new Dictionary<(int player, string zone), RectTransform>();

        sealed class OpponentPanel
        {
            public Image Root;
            public CommanderTableSurface.Seat Surface;
            public RemoteSeatCosmeticPaint Cosmetics;
            public Outline Outline;
            public RectTransform Info;
            /// <summary>Everything under the badge (minimized together in the Windows view).</summary>
            public RectTransform Board;
            /// <summary>The battlefield in Arena's rows (see <see cref="FillRows"/>).</summary>
            public BoardRows Rows;
            /// <summary>Library and graveyard piles (top-right corner), and their hand as card backs along the top edge.</summary>
            public RectTransform Piles, HandBacks;
        }
        readonly Dictionary<int, RectTransform> cardAnchors = new Dictionary<int, RectTransform>();
        readonly Dictionary<int, RectTransform> previousAnchors = new Dictionary<int, RectTransform>();
        readonly Dictionary<int, RectTransform> playerAnchors = new Dictionary<int, RectTransform>();
        readonly Dictionary<int, RectTransform> libraryAnchors = new Dictionary<int, RectTransform>();
        readonly Dictionary<int, RectTransform> stackAnchors = new Dictionary<int, RectTransform>();

        int viewPlayerId = -1;   // zone popup opened by the player (-1 = none)
        string viewZone;
        Image flash;
        float flashUntil;
        int lastHistoryCount = -1;

        readonly System.Action onMenu;

        readonly System.Action onRematch;
        readonly AwayBanner awayBanner;

        public TableScreen(Transform canvas, GameSession session, System.Action onMenu, System.Action onRematch)
        {
            this.session = session;
            // The capture autopilot plays cards from hand through the table, exactly like a player's click.
            PlayFromHand = id => { var c = session.FindCard(id); if (c != null) ClickCard(c); else session.ClickCard(id); };
            this.onMenu = onMenu;
            this.onRematch = onRematch;
            var table = Ui.Panel(canvas, "Table", Color.white);
            tableRoot = table.rectTransform;
            table.sprite = Theme.TableSurface();
            root = Ui.Stretch(table.rectTransform);
            Build();
            awayBanner = new AwayBanner(root, session); // "Waiting for Ana to rejoin" (online games)
            session.Changed += Refresh;
            session.Changed += () =>
            {
                HandCard.Answered(); // a card played from the hand stops waiting where it was dropped
                // The main buttons come back up only when Forge says something about its question (new buttons, a
                // prompt, a request). A state or highlight update in between used to lift a pressed "Attack" back
                // up, live-looking, for the moment until Forge cleared it (see ButtonJuice.Sent).
                if (session.QuestionVersion == questionWhenSent) return;
                if (okButton != null) okButton.GetComponent<ButtonJuice>()?.Answered();
                if (cancelButton != null) cancelButton.GetComponent<ButtonJuice>()?.Answered();
            };
            session.Pace = this; // combat reads: swings play before damage lands, and the board holds a moment after
            session.Notice += ShowNotice;
            session.Emote += ShowEmote;
            session.Fx += ShowFx;
            session.GameLogAdded += ShowPlayerEvent;
            session.IncorrectAction += () =>
            {
                Sfx.Play("error");
                var w = pool.Find(lastClickedId);
                if (w != null) w.Shake();
                else flashUntil = Time.time + 0.25f;
            };
        }

        readonly PopupNavigation popupKeys = new PopupNavigation();
        internal void ResetPopupKeyboard() => popupKeys.Tick(null);

        // Ui.Clear deactivates children immediately but destroys them later. Only use the current built sheet,
        // never the inactive sibling that used to display another Forge choice in the same persistent layer.
        static RectTransform ActiveSheet(RectTransform parent, string a, string b = null)
        {
            for (int i=parent.childCount-1; i>=0; --i)
            {
                var child=parent.GetChild(i);
                if (child.gameObject.activeInHierarchy && (child.name==a || child.name==b)) return child as RectTransform;
            }
            return null;
        }

        internal enum PopupInput { Match, Shield, Scoped, LegacyDecision }

        internal static PopupInput PopupKeyboardMode(bool present, bool shielded, bool legacyDecision, bool hasSheet) =>
            !present ? PopupInput.Match : shielded ? PopupInput.Shield :
            legacyDecision ? PopupInput.LegacyDecision : hasSheet ? PopupInput.Scoped : PopupInput.Shield;

        // Called before FabricApp's Enter/Space pass / PressOk path. A rendered popup remains an
        // input owner during Peek (its pointer shield remains too) or if its controls cannot accept focus.
        internal static bool BlocksMatchKeyboard(PopupInput mode, bool gesture, bool escape, bool dispatched) =>
            dispatched || (gesture && mode != PopupInput.Match && (mode != PopupInput.LegacyDecision || escape));

        static bool Visible(RectTransform layer) => layer != null && layer.gameObject.activeInHierarchy;
        bool GearOpen => Visible(gearMenu);

        internal bool HandlePopupKeyboard()
        {
            var top = TopView();
            // Modal layers first, then the gear dropdown, then the active centre-stage layer. An
            // external modal already owns the whole desktop frame at the FabricApp call site.
            bool end = Visible(endTurnAsk);
            bool finished = Visible(gameOverPanel);
            bool page = top != null && (top == help?.Root || top == gameSettings?.Root || top == yieldOptions?.Root);
            bool gear = !end && !finished && !page && GearOpen;
            var layer = end ? endTurnAsk : finished ? gameOverPanel : gear ? gearMenu : top;
            // The grip owns input through the drop. Keyboard focus may not scroll the destination
            // or activate a reply during the gesture. The grip itself handles Escape without replying.
            if (requestDialog != null && layer == requestDialog.Root && requestDialog.DraggingAbility) return true;
            bool legacy = layer != null && layer == decision;
            bool shielded = layer != null && (HandCard.Held || finished || page ||
                (layer.TryGetComponent<CanvasGroup>(out var shade) && shade.alpha <= .001f));
            var scope = shielded || layer == null ? null :
                end ? ActiveSheet(layer, "Question") : gear ? gearMenu :
                layer == requestDialog.Root && session.PendingRequest != null ? ActiveSheet(layer, "Question", "Column") :
                layer == picker ? ActiveSheet(layer, "Column") :
                legacy && ForgeQuestion() ? ActiveSheet(layer, "Question") : null;
            var mode = PopupKeyboardMode(layer != null, shielded, legacy, scope != null);

            bool escape = mode != PopupInput.Match && Input.GetKeyDown(KeyCode.Escape);
            if (escape && !Ui.Typing())
            {
                if (end) { ResetPopupKeyboard(); CloseEndTurn(); return true; }
                if (gear) { ResetPopupKeyboard(); ToggleGearMenu(); return true; }
                if (page || !RequestOpen) { ResetPopupKeyboard(); Cancel(); return true; }
                // Keep Forge pending requests on their own existing Cancel/Close controls.
            }
            bool dispatched = PopupNavigation.ClaimedThisFrame ||
                popupKeys.Tick(mode == PopupInput.Scoped || mode == PopupInput.LegacyDecision ? scope : null,
                    preserveDirectDefault: mode == PopupInput.LegacyDecision);
            return BlocksMatchKeyboard(mode, mode != PopupInput.Match && PopupNavigation.HasNavigationGesture, escape, dispatched);
        }

        public bool RequestOpen => requestDialog.IsOpen;
        /// <summary>A page over the table (Settings, auto-pass options): it owns the keyboard, only Esc and F1 reach the game.</summary>
        public bool PageOpen => (gameSettings != null && gameSettings.IsOpen) || (yieldOptions != null && yieldOptions.IsOpen);

        /// <summary>Set by the app: opens the Esc menu (what Esc does when there's nothing to cancel or close).</summary>
        public System.Action OpenMenu;
        /// <summary>For the Esc menu: Auto-pass settings, conceding (while you're still in), leaving.</summary>
        public void ShowAutoPass() => yieldOptions.Open();
        /// <summary>The Settings page over the game (gear › Settings, Esc › Settings).</summary>
        public void ShowSettings() => gameSettings.Open();
        public bool CanConcede => session.IsConnected && session.GameOver == null && session.Me != null && !session.Me.lost;
        public void Concede() => session.Concede();
        public void Leave() => onMenu();

        // ------------------------------------------------------------------
        //  Layout (built once)
        // ------------------------------------------------------------------

        void Build()
        {
            // Faint motes of light drifting over the table, behind everything.
            var motes = Ui.Stretch(Ui.Rect(root, "Motes")).gameObject.AddComponent<Motes>();
            motes.Count = 28;
            motes.Tint = new Color(0.86f, 0.98f, 0.9f, 0.22f); // ECLIPSE: pale jade motes

            // Keep the log usable while a question owns the input layer.
            var left = Ui.Round(Ui.Panel(root, "History", new Color(0.056f, 0.063f, 0.059f, 0.98f))).rectTransform;
            Ui.Anchor(left, 0, 0.3f, 0, 1);
            left.offsetMin = new Vector2(12, 0);
            left.offsetMax = new Vector2(332, -64);
            historyPanel = Stage.Layer(left, Stage.ViewLayer + 2);
            var histTitle = Ui.Text(left, "MATCH LOG", 15, Theme.Text);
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
            // The playmat under everything (drawn for the screen's shape in Tick, once the size is known).
            playmat = Ui.Panel(root, "Playmat", Color.white, false);
            Ui.Stretch(playmat.rectTransform);
            playmat.enabled = false;
            // Depth: the mat's edges sink into shadow (under the boards, so no card is darkened).
            vignette = Ui.Panel(root, "Vignette", new Color(0, 0, 0, 0.5f), false);
            vignette.sprite = Theme.Vignette;
            Ui.Stretch(vignette.rectTransform);

            // The battlefields stop short of the right edge: that rail (M2.1) is kept for the stack and the actions, so
            // a spell or a decision never covers a board. The hand row below still runs the full width.
            var hand0 = Ui.Rect(root, "Centre");
            Ui.Stretch(hand0, 0, 0, 0, 0);
            var centre = Ui.Rect(hand0, "Battlefield");
            Ui.Stretch(centre, 0, 0, StackRail, 0);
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
            mySeatSurface = MatUnder(me, 0); // your own playmat (each player has one)
            myRows = CreateRows(me);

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

            var hand = Ui.Panel(hand0, "Hand", Color.clear).rectTransform;
            Ui.Anchor(hand, 0, 0, 1, HandTop, 2);
            handArea = hand;
            // Your hero badge at the hand's left end, then the command zone: your commander on a pedestal.
            myInfoBar = Ui.Rect(hand, "Hero");
            myInfoBar.anchorMin = myInfoBar.anchorMax = myInfoBar.pivot = new Vector2(0, 0.5f);
            myInfoBar.sizeDelta = new Vector2(HeroWidth, HeroHeight);
            myInfoBar.anchoredPosition = new Vector2(24, 4);
            myInfoBar.localScale = Vector3.one * MyHeroScale;
            myHero = myInfoBar;
            // Your library (a stack you can see the thickness of) and graveyard, between the badge and the hand.
            myPiles = Ui.Rect(hand, "Piles");
            myPiles.anchorMin = myPiles.anchorMax = myPiles.pivot = new Vector2(0, 0.5f);
            myPiles.anchoredPosition = new Vector2(24 + HeroWidth * MyHeroScale + 12, 4);
            // The command zone: your commander right of the hand, with a gap. It sits as low as the hand cards and acts
            // like one (hover lifts it, drag it up to cast it). Only an empty dock keeps the pedestal light.
            var cz = Ui.Rect(hand, "Command Zone");
            cz.anchorMin = cz.anchorMax = cz.pivot = new Vector2(1, 0);
            cz.sizeDelta = new Vector2(HandCell, HandCell);
            cz.anchoredPosition = new Vector2(-CommandRight, -HandCell * HandHidden);
            Inlay.Well(cz, new Vector2(HandCell * CardWidget.BaseWidth / CardWidget.BaseHeight, HandCell), 6);
            var emptyDock = Ui.Rect(cz, "Empty");
            Ui.Stretch(emptyDock);
            var czGlow = Ui.Panel(emptyDock, "Glow", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.3f), false);
            EdgeLight.On(czGlow, 6, 16);
            Ui.Anchor(czGlow.rectTransform, 0.12f, HandHidden - 0.05f, 0.88f, 1.06f);
            var crown = Ui.Text(emptyDock, Icons.Game(Icons.Crown), 34, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.3f), TextAlignmentOptions.Center, "Crown");
            Ui.Anchor(crown.rectTransform, 0, HandHidden, 1, 1);
            commandZone = Ui.Rect(cz, "Cards");
            Ui.Stretch(commandZone);
            Ui.HRow(commandZone, -HandCell * 0.5f, 0, TextAnchor.MiddleCenter);

            // Cards sit fully on screen, a little above its bottom edge and just under your playmat (the user: cards
            // sunk into the edge were hard to read). HandHidden is negative: the share of a card the hand is raised by.
            myHand = Ui.Rect(hand, "Cards");
            myHand.anchorMin = Vector2.zero;
            myHand.anchorMax = new Vector2(1, 0);
            myHand.pivot = new Vector2(0.5f, 0);
            myHand.offsetMin = new Vector2(HandLeft, -HandCell * HandHidden);
            myHand.offsetMax = new Vector2(-(CommandRight + HandCell + CommandGap), HandCell * (1 - HandHidden));
            Ui.HRow(myHand, 4, 2, TextAnchor.MiddleCenter);

            // Main action (bottom-right): one large gold action; Forge's second button small above it.
            var actions = Ui.Rect(root, "Actions");
            actions.anchorMin = actions.anchorMax = actions.pivot = new Vector2(1, 0);
            actions.sizeDelta = new Vector2(ActionWidth, ActionHeight);
            actions.anchoredPosition = new Vector2(-24, 26);
            actions.localScale = Vector3.one * ActionScale;
            actionDock = actions;
            Ui.VCol(actions, 8, 0).childAlignment = TextAnchor.LowerCenter; // hidden buttons collapse downward
            // Forge's "yield until the stack resolves": only with priority and 2+ items on the stack.
            resolveAllButton = Ui.Button(actions, "Pass stack", () => session.PassUntilStackEmpty(), 15, "Resolve All");
            Ui.Size(resolveAllButton, -1, 36);
            Ui.TableAction(resolveAllButton, false);
            Tooltip.Attach(resolveAllButton.GetComponent<Image>(), "<b>Pass stack</b>\nPass until the stack is empty. You still stop if an opponent responds (gear › Auto-pass).");
            resolveAllButton.gameObject.SetActive(false);
            // Phyrexian mana (and "pay life instead of black"): Forge pays 2 life when you click your own life total,
            // which nothing on screen says (and the portrait opens emotes). A button while that payment is possible.
            payLifeButton = Ui.Button(actions, Icons.Game(Icons.Heart, "#F87171") + "  Pay 2 life", () =>
            {
                if (session.Me != null) session.ClickPlayer(session.Me.id);
            }, 16, "Pay Life");
            Ui.Size(payLifeButton, -1, 40);
            Ui.TableAction(payLifeButton, false);
            Tooltip.Attach(payLifeButton.GetComponent<Image>(), "<b>Pay 2 life</b>\nInstead of one Phyrexian mana symbol. Click again for the next one.");
            payLifeButton.gameObject.SetActive(false);
            // Forge relabels this button by context: Cancel / End Turn / Mulligan / Undo / No blocks...
            // (Z also sends Forge's undo; see FabricApp.HandleKeyboard.)
            cancelButton = Ui.Button(actions, "Cancel", () =>
            {
                if (DeclaringBlocks) ClearBlocks(); // Forge's button is off while blocking: ours clears the blocks
                else if (string.Equals(session.Buttons.cancel.label?.Trim(), "End Turn", System.StringComparison.OrdinalIgnoreCase)) AskEndTurn(); // easy to hit by mistake: ask first
                else if (cancelButton.GetComponent<ButtonJuice>()?.Waiting == true) return; // a double click
                else if (session.PressCancel()) { questionWhenSent = session.QuestionVersion; cancelButton.GetComponent<ButtonJuice>()?.Sent(); }
            }, NormalTurnType, "Cancel");
            Ui.Size(cancelButton, -1, TurnButtonHeight);
            Ui.TableAction(cancelButton, false);
            secondaryActionLabel = cancelButton.GetComponentInChildren<TextMeshProUGUI>();
            okButton = Ui.TableAction(Ui.Button(actions, "OK", () => { if (okButton.GetComponent<ButtonJuice>()?.Waiting == true) return; if (session.PressOk()) { questionWhenSent = session.QuestionVersion; okButton.GetComponent<ButtonJuice>()?.Sent(); } }, 25, "OK"), true);
            Ui.Size(okButton, -1, 68);
            var actionLabel = primaryActionLabel = okButton.GetComponentInChildren<TextMeshProUGUI>();
            actionLabel.enableAutoSizing = true;
            actionLabel.fontSizeMin = 16;
            actionLabel.fontSizeMax = NormalActionType;
            Ui.Stretch(actionLabel.rectTransform, 14, 5, 14, 5);
            // Its drop shadow follows it (the layout places the button after this line runs).
            var okShadow = Ui.Glow((RectTransform)okButton.transform, new Color(0, 0, 0, 0.6f), 12, new Vector2(0, -4)).gameObject.AddComponent<FollowRect>();
            okShadow.Target = (RectTransform)okButton.transform;
            okShadow.Padding = new Vector2(12, 12);
            okShadow.Offset = new Vector2(0, -4);
            // Arena-like: a warm glow pulses behind the button while the game waits for you; off otherwise.
            // A sibling drawn just before the button (a child would be drawn over it), following its place.
            okGlow = Ui.Panel(actions, "Your Move Glow", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.55f), false);
            EdgeLight.On(okGlow, EdgeLight.Cut, 26);
            okGlow.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            okGlow.transform.SetSiblingIndex(okButton.transform.GetSiblingIndex());
            var follow = okGlow.gameObject.AddComponent<FollowRect>();
            follow.Target = (RectTransform)okButton.transform;
            follow.Padding = new Vector2(26, 26);

            // While Forge passes for you (end of turn / until the stack is empty): what it's doing, click to stop.
            yieldPill = Ui.Round(Ui.Panel(root, "Yield Pill", Theme.Glass)).rectTransform;
            yieldPill.anchorMin = yieldPill.anchorMax = yieldPill.pivot = new Vector2(1, 0);
            yieldPill.sizeDelta = new Vector2(230, 34);
            yieldPill.anchoredPosition = new Vector2(-24, YieldBottom);
            yieldPillText = Ui.Text(yieldPill, "", 15, Theme.Gold, TextAlignmentOptions.Center);
            yieldPillText.raycastTarget = false;
            Ui.Stretch(yieldPillText.rectTransform, 10, 0, 10, 0);
            Ui.Clickable(yieldPill.gameObject, () => session.CancelYield());
            Tooltip.Attach(yieldPill.GetComponent<Image>(), "<b>Stop passing</b>\nClick to take priority back at the next chance.");
            yieldPill.gameObject.SetActive(false);

            // Forge's instructions, every one in the same panel: one compact dark plate placed near the seam where it
            // covers no phase step, hand, stack, button or legal target (PlacePrompt). It never takes the pointer.
            promptBanner = Ui.Panel(root, "Prompt Banner", PromptFace, false).rectTransform; // flat: no rounded plate
            promptBanner.anchorMin = promptBanner.anchorMax = promptBanner.pivot = Vector2.zero;
            bannerEdge = promptBanner.gameObject.AddComponent<Outline>();
            bannerEdge.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.45f);
            bannerEdge.effectDistance = new Vector2(1, -1);
            // Your decision: an emerald rule across the top and the source's art beside the instruction.
            promptStripe = Ui.Panel(promptBanner, "Stripe", Theme.Gold, false);
            Ui.Anchor(promptStripe.rectTransform, 0, 1, 1, 1);
            promptStripe.rectTransform.offsetMin = new Vector2(0, -2);
            promptStripe.rectTransform.offsetMax = Vector2.zero;
            var artFrame = Ui.Panel(promptBanner, "Source frame", Theme.Background, false);
            artFrame.rectTransform.anchorMin = artFrame.rectTransform.anchorMax = artFrame.rectTransform.pivot = new Vector2(0, 0.5f);
            artFrame.rectTransform.sizeDelta = new Vector2(PromptArt, PromptArt);
            artFrame.rectTransform.anchoredPosition = new Vector2(PromptPad, 0);
            artFrame.gameObject.AddComponent<Mask>();
            promptArt = Ui.Rect(artFrame.transform, "Source art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(promptArt.rectTransform, 1, 1, 1, 1);
            promptArt.raycastTarget = false;
            artFrame.gameObject.SetActive(false);
            promptText = Ui.Text(promptBanner, "", 22, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Stretch(promptText.rectTransform, PromptPad, PromptPadY, PromptPad, PromptPadY);
            promptText.textWrappingMode = TextWrappingModes.Normal;
            promptText.overflowMode = TextOverflowModes.Ellipsis;
            promptText.raycastTarget = false;
            promptBanner.gameObject.SetActive(false);

            // The stack: floats at the right edge, only while something is on it.
            stackBox = Inlay.On(Ui.Panel(root, "Stack", Color.white), Inlay.Floor, 10, 4).rectTransform; // the same stone as the spotlight
            stackBox.anchorMin = stackBox.anchorMax = stackBox.pivot = new Vector2(1, 1);
            stackBox.sizeDelta = new Vector2(StackRail - 24, 292);
            stackBox.anchoredPosition = new Vector2(-12, -66);
            stackTitle = Ui.Text(stackBox, "", 16, Theme.Text, TextAlignmentOptions.MidlineLeft, "Stack order");
            stackTitle.characterSpacing = 3;
            stackTitle.fontStyle = FontStyles.Bold;
            Ui.Anchor(stackTitle.rectTransform, 0, 1, 1, 1);
            stackTitle.rectTransform.offsetMin = new Vector2(14, -38);
            stackTitle.rectTransform.offsetMax = new Vector2(-102, -4);
            stackToggle = Ui.TableAction(Ui.Button(stackBox, "Details", ToggleStackDetails, 15, "Stack details"), false);
            stackJump = Ui.Button(stackBox, "", JumpToStackChoice, 14, "Find stack target");
            var jump = (RectTransform)stackJump.transform;
            jump.anchorMin = jump.anchorMax = jump.pivot = Vector2.one;
            jump.anchoredPosition = new Vector2(-100, -6);
            jump.sizeDelta = new Vector2(90, 30);
            stackJump.GetComponentInChildren<TextMeshProUGUI>().color = Theme.Selectable;
            Tooltip.Attach(stackJump.GetComponent<Image>(), "Show the next legal stack target without choosing it.");
            var toggle = (RectTransform)stackToggle.transform;
            toggle.anchorMin = toggle.anchorMax = toggle.pivot = Vector2.one;
            toggle.anchoredPosition = new Vector2(-8, -6);
            toggle.sizeDelta = new Vector2(88, 30);
            stackContent = Ui.ScrollList(stackBox, "Stack List", out stackScroll);
            Ui.Stretch((RectTransform)stackContent.parent, 4, 5, 4, 40);
            stackContent.GetComponent<VerticalLayoutGroup>().spacing = 5;
            stackScroll.onValueChanged.AddListener(_ => { stackArrowsDirty = true; UpdateStackEdges(); });
            stackAbove = StackBoundary(1);
            stackBelow = StackBoundary(0);
            stackMoreAbove = StackEdgeChip(true);
            stackMoreBelow = StackEdgeChip(false);
            stackContent.parent.GetComponent<Image>().color = Color.clear;
            stackBox.gameObject.SetActive(false);

            var historyButton = Ui.Button(root, Icons.Game(Icons.Scroll), () =>
            {
                historyPanel.gameObject.SetActive(!historyPanel.gameObject.activeSelf);
                historyPanel.SetAsLastSibling();
                UpdateHistoryGrain();
            }, 22, "History Toggle");
            var hb = (RectTransform)historyButton.transform;
            hb.anchorMin = hb.anchorMax = hb.pivot = new Vector2(0, 1);
            hb.sizeDelta = new Vector2(44, 44);
            hb.anchoredPosition = new Vector2(12, -10);
            Theme.Ghost(historyButton);
            cornerButtons.Add(hb);
            Stage.Layer(hb, Stage.ViewLayer + 3);
            historyCorner = hb.gameObject;

            // Settings corner: board views and leaving the game behind one gear.
            var gear = Ui.Button(root, Icons.Game(Icons.Cog), ToggleGearMenu, 22, "Settings");
            Theme.Ghost(gear);
            var gearRt = (RectTransform)gear.transform;
            gearRt.anchorMin = gearRt.anchorMax = gearRt.pivot = new Vector2(1, 1);
            gearRt.sizeDelta = new Vector2(44, 44);
            gearRt.anchoredPosition = new Vector2(-12, -10);
            cornerButtons.Add(gearRt);
            var helpButton = Ui.Button(root, "?", () => ToggleHelp(), 24, "Help");
            Theme.Ghost(helpButton);
            var helpRt = (RectTransform)helpButton.transform;
            helpRt.anchorMin = helpRt.anchorMax = helpRt.pivot = new Vector2(1, 1);
            helpRt.sizeDelta = new Vector2(44, 44);
            helpRt.anchoredPosition = new Vector2(-64, -10);
            cornerButtons.Add(helpRt);
            gearMenu = Flat.Textured(Ui.Panel(root, "Settings Menu", Theme.Glass), Flat.PanelColor).rectTransform;
            MenuScreen.Marble(gearMenu, 10);
            gearMenu.anchorMin = gearMenu.anchorMax = gearMenu.pivot = new Vector2(1, 1);
            gearMenu.sizeDelta = new Vector2(RailWidth - 8, 8 * 44 + 3 * 36 + 24);
            gearMenu.anchoredPosition = new Vector2(-20, -72);
            Ui.VCol(gearMenu, 4, 12);
            void Section(string label, Color ink)
            {
                var title = Ui.Text(gearMenu, label, 17, ink, TextAlignmentOptions.BottomLeft, "Heading");
                title.fontStyle = FontStyles.Bold;
                title.characterSpacing = 4;
                Ui.Size(title, -1, 32);
            }
            Section("TABLE VIEW", Theme.Accent);
            foreach (BoardView v in System.Enum.GetValues(typeof(BoardView)))
            {
                var mode = v;
                var b = Ui.Button(gearMenu, v + " view", () => { SetView(mode); ToggleGearMenu(); }, 16, "View " + v);
                Ui.Size(b, -1, 40);
                viewButtons[v] = b.GetComponent<Image>();
            }
            // Concede (Forge's own): the first click asks, the second concedes.
            Section("PREFERENCES", Theme.Accent);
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
            Ui.Size(Ui.Button(gearMenu, "Auto-pass", () => { ToggleGearMenu(); yieldOptions.Open(); }, 16, "Yield Options"), -1, 40);
            Ui.Size(Ui.Button(gearMenu, "Settings", () => { ToggleGearMenu(); gameSettings.Open(); }, 16, "Game Settings"), -1, 40);
            Button mute = null;
            mute = Ui.Button(gearMenu, "Mute emotes", () =>
            {
                session.MuteEmotes = !session.MuteEmotes;
                Ui.SetLabel(mute, session.MuteEmotes ? "Unmute emotes" : "Mute emotes");
            }, 16, "Mute Emotes");
            Ui.Size(mute, -1, 40);
            Section("END SESSION", Theme.Danger);
            concede.transform.SetAsLastSibling();
            Ui.Size(Ui.Button(gearMenu, "Leave game", () => onMenu(), 16, "Menu"), -1, 40);
            foreach (var b in gearMenu.GetComponentsInChildren<Button>())
            {
                if (!viewButtons.ContainsValue(b.GetComponent<Image>())) Craft.Paint(b, b == concede || b.name == "Menu" ? Craft.Kind.Danger : Craft.Kind.Quiet);
                b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 20;
            }
            gearMenu.gameObject.SetActive(false);

            // Overlays
            flash = Ui.Panel(root, "Incorrect Flash", new Color(Theme.Danger.r, Theme.Danger.g, Theme.Danger.b, 0.18f), false);
            Ui.Stretch(flash.rectTransform);
            flash.enabled = false;
            arrows = new Arrows(Ui.Stretch(Ui.Rect(root, "Arrows")));
            fxLayer = Ui.Stretch(Ui.Rect(root, "Card FX"));
            CombatFx.Layer = fxLayer;
            pool = new CardPool(fxLayer, _ => { }, ClickCard); // widgets preview through HoverStarted
            // DECISION COLUMN (structural redesign): the right rail is one column, top to bottom: what resolves now
            // (this holder: source, effect, targets, who must answer), what resolves after it (the stack list), your
            // instruction or question (prompt), then the action dock. Nothing in it floats over the board.
            spotlightHolder = Ui.Rect(root, "Stack Spotlight Holder");
            spotlightHolder.anchorMin = spotlightHolder.anchorMax = spotlightHolder.pivot = Vector2.one;
            spotlightHolder.sizeDelta = new Vector2(RailWidth, 240);
            spotlightHolder.anchoredPosition = new Vector2(-12, -RailTop);
            spotlight = Ui.Stretch(Ui.Rect(spotlightHolder, "Stack Spotlight"));
            // Where the spotlight sits at rest: the area that makes it slide away (it never moves itself).
            var spotlightHome = Ui.Rect(root, "Stack Spotlight Home");
            spotlightHome.anchorMin = spotlightHolder.anchorMin;
            spotlightHome.anchorMax = spotlightHolder.anchorMax;
            spotlightHome.pivot = spotlightHolder.pivot;
            spotlightHome.sizeDelta = spotlightHolder.sizeDelta;
            spotlightHome.anchoredPosition = spotlightHolder.anchoredPosition;
            spotlightHome.localScale = spotlightHolder.localScale;
            // Where the spotlight's card stands (its right part): mana and effects aim at the card, not the panel.
            spotlightCardSpot = Ui.Rect(root, "Stack Spotlight Card Spot");
            spotlightCardSpot.anchorMin = spotlightCardSpot.anchorMax = spotlightCardSpot.pivot = new Vector2(0.5f, 1);
            spotlightCardSpot.sizeDelta = new Vector2(SpotCardWidth, SpotCardHeight);
            spotlightCardSpot.SetParent(spotlightHolder, false);
            spotlightCardSpot.anchoredPosition = new Vector2(0, -SpotCardTop);
            // In the rail it covers no card: it is always solid (inspect the source, pick it when Forge allows).
            spotlightSeeThrough = spotlightHolder.gameObject.AddComponent<SeeThrough>();
            spotlightSeeThrough.Area = spotlightHome;
            spotlightSeeThrough.Solid = true;
            spotlight.gameObject.SetActive(false);
            picker = Stage.Layer(Ui.Stretch(Ui.Panel(root, "Card Picker", new Color(0, 0, 0, Stage.DimAlpha)).rectTransform));
            picker.gameObject.SetActive(false);
            requestDialog = new RequestDialog(root, session, Inspect, (c, row) =>
            {
                if (c == null) preview.Hide();
                else preview.ShowBeside(c, row, LiveInfo(c));
            }, () => QuietCommanderActions, () => requestDialog != null && TopView() == requestDialog.Root &&
                !CardDetails.IsOpen && !PrintingPicker.IsOpen && !EscapeMenu.HasKeyboard && endTurnAsk == null && !GearOpen &&
                !Visible(gameOverPanel));
            requestDialog.Keyboard = popupKeys;
            noticeLayer = Ui.Rect(root, "Notices");
            Ui.Stretch(noticeLayer);
            Stage.Layer(noticeLayer, Stage.ToastLayer);
            yieldOptions = new YieldOptionsPanel(root, session);
            gameSettings = new GameSettingsPanel(root, session);
            ApplyView();
            preview = HoverPreview.Create(root);
            CardWidget.HoverStarted += ShowPreview;
            CardWidget.DetailsRequested += ShowDetails; // right-click: full details and rulings
            CardWidget.HoverEnded += HidePreview;
            Cards.PreferredPrintings.Changed += ArtChanged;
        }

        // Layout fractions of the screen height: the hand below HandTop, the seam (phase strip) at SeamY.
        const float HandTop = 0.176f, SeamY = 0.58f, HeroWidth = 236, HeroHeight = 118, CombatLane = 34;
        /// <summary>Width of the right rail kept free of boards for the stack (288) plus its gutter (24), M2.1.</summary>
        const float StackRail = 312;
        const float ActionWidth = 284, ActionHeight = 210, ActionScale = 0.82f;
        const float YieldBottom = 26 + ActionHeight * ActionScale + 10;
        // Only reserve rows the player can see. A Forge request supplies its own answers.
        float FeedBottom => requestDialog != null && requestDialog.IsOpen ? Stage.DockBottom :
            yieldPill.gameObject.activeSelf ? YieldBottom + 44 :
            Mathf.Max(root.rect.height * HandTop, actionDock.anchoredPosition.y + actionDock.sizeDelta.y * actionDock.localScale.y) + 8;
        /// <summary>
        /// Size of the table's own things (cards, badges, the main button) against their first design: 0.7 = 30%
        /// smaller, which leaves room for big boards. Popups and menus keep their size.
        /// </summary>
        const float TableScale = 0.7f;
        /// <summary>A hand card's cell (square: fits a card upright or tapped) and the share of it below the screen's edge
        /// (negative = raised that share above the edge).</summary>
        const float HandCell = CardWidget.BaseHeight * HandScale, HandHidden = -0.04f;
        /// <summary>Library and graveyard piles: card size, and the gap between them.</summary>
        const float PileScale = 0.6f, OpponentPileScale = 0.45f, PileGap = 18, PileLip = 4;
        /// <summary>The hand starts after your badge and piles; your commander ends it, left of the main button.</summary>
        const float MyHeroScale = 0.92f; // your own life and counts are read most: larger than an opponent's
        const float HandLeft = 24 + HeroWidth * MyHeroScale + 12 + CardWidget.BaseWidth * PileScale * 2 + PileGap + 20;
        const float CommandRight = 24 + ActionWidth * ActionScale + 20, CommandGap = 36;

        void ToggleGearMenu()
        {
            // Never carry a half-confirmed concession into the next visit.
            Ui.SetLabel(gearMenu.Find("Concede").GetComponent<Button>(), "Concede");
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
        const float TurnWidth = 206, PipWidth = 82, PipDiameter = 30, StopDiameter = 7;
        static readonly Color PhaseBase = new Color(0.036f, 0.042f, 0.039f, 0.92f);
        // Compact idle labels still clear 4.5:1 over the quiet strip.
        static readonly Color QuietPhaseLabel = new Color32(142, 152, 144, 255), PhaseIdle = new Color32(31, 42, 38, 255);
        Image phaseFace, phaseShadow;
        Outline phaseRim;
        bool? quietPhasePaint = false; bool goldActionPaint = true;
        bool QuietCommanderActions => CommanderSeats && view == BoardView.Focus;
        readonly List<(Image pip, TextMeshProUGUI icon, TextMeshProUGUI label)> pips = new List<(Image, TextMeshProUGUI, TextMeshProUGUI)>();

        /// <summary>
        /// The turn as a ladder of pips on the seam, one per step, the current one gold. The upper half of a pip toggles stopping there on opponents' turns, the lower half on yours.
        /// </summary>
        void BuildPhaseStrip(RectTransform centre)
        {
            // One bar on the seam: whose turn it is, joined to the steps, the pair centred on the boards.
            // Apart, the turn number had no counterweight and the bar looked off centre.
            float width = PhaseGroups.Length * PipWidth + 24, height = 62;
            phaseFace = Ui.Round(Ui.Panel(centre, "Phases", PhaseBase, false));
            var strip = phaseFace.rectTransform;
            phaseStrip = strip;
            strip.anchorMin = strip.anchorMax = strip.pivot = new Vector2(0.5f, SeamY);
            strip.pivot = new Vector2(0.5f, 0.5f);
            strip.sizeDelta = new Vector2(width, height);
            strip.anchoredPosition = new Vector2(TurnWidth / 2, 0);
            phaseRim = phaseFace.gameObject.AddComponent<Outline>();
            phaseRim.effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.35f);
            phaseRim.effectDistance = new Vector2(1, -1);
            phaseShadow = Ui.Glow(strip, new Color(0, 0, 0, 0.55f), 16, new Vector2(0, -4));
            var row = Ui.Rect(strip, "Pips");
            Ui.Stretch(row, 12, 0, 12, 0);
            pipRow = row.gameObject.AddComponent<CanvasGroup>();
            stripGroup = strip.gameObject.AddComponent<CanvasGroup>();
            stepText = Ui.Text(strip, "", 30, Theme.Hex("#FFF3D6"), TextAlignmentOptions.Center, "Step");
            if (Theme.Display != null) stepText.font = Theme.Display;
            stepText.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Stretch(stepText.rectTransform);
            // Lines between fighters pass behind the strip, never across its words.
            threads = Ui.Stretch(Ui.Rect(centre, "Threads"));
            threads.SetSiblingIndex(strip.GetSiblingIndex());
            Ui.HRow(row, 0, 0, TextAnchor.MiddleCenter);

            turnBadge = Ui.Round(Ui.Panel(centre, "Turn owner", Theme.Panel, false));
            var badge = turnBadge.rectTransform;
            badge.anchorMin = badge.anchorMax = new Vector2(0.5f, SeamY);
            badge.pivot = new Vector2(1, 0.5f);
            badgeGroup = badge.gameObject.AddComponent<CanvasGroup>();
            badge.sizeDelta = new Vector2(TurnWidth, height);
            badge.anchoredPosition = new Vector2(-width / 2 + TurnWidth / 2, 0);
            turnText = Ui.Text(badge, "", 19, Theme.Text, TextAlignmentOptions.Center, "Turn");
            if (Theme.Display != null) turnText.font = Theme.Display;
            turnText.characterSpacing = 1;
            turnText.enableAutoSizing = true;
            turnText.fontSizeMin = 13;
            turnText.fontSizeMax = 19;
            turnText.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Stretch(turnText.rectTransform, 6, 2, 6, 2);
            turnText.enableAutoSizing = true;
            turnText.fontSizeMax = 20;
            turnText.fontSizeMin = 10;

            fullControlTag = Ui.Text(centre, "", 13, Theme.AutoTap, TextAlignmentOptions.Bottom, "Full Control");
            fullControlTag.rectTransform.anchorMin = fullControlTag.rectTransform.anchorMax = new Vector2(0.5f, SeamY);
            fullControlTag.rectTransform.pivot = new Vector2(0.5f, 0);
            fullControlTag.rectTransform.sizeDelta = new Vector2(400, 20);
            fullControlTag.rectTransform.anchoredPosition = new Vector2(0, height / 2 + 6);
            fullControlTag.characterSpacing = 6;
            fullControlTag.fontStyle = FontStyles.Bold;
            foreach (var group in PhaseGroups)
            {
                var cell = Ui.Rect(row, "Phase " + group.label);
                Ui.Size(cell, PipWidth, height);
                // Large signs; only the step we are in stands with its name under it (RefreshTopBar). Pointing names the others.
                var pip = Ui.Panel(cell, "Pip", Theme.Steel);
                pip.sprite = Theme.Circle;
                pip.rectTransform.anchorMin = pip.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                pip.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                pip.rectTransform.sizeDelta = new Vector2(PipDiameter, PipDiameter);
                pip.rectTransform.anchoredPosition = new Vector2(0, 8);
                var icon = Ui.Text(pip.transform, Icons.Game(group.icon), 16, Theme.TextDim, TextAlignmentOptions.Center);
                Ui.Stretch(icon.rectTransform);
                icon.overflowMode = TextOverflowModes.Overflow;
                icon.raycastTarget = false;
                var label = Ui.Text(cell, group.label.ToUpperInvariant(), 17, Theme.TextDim, TextAlignmentOptions.Center);
                label.characterSpacing = 2;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Overflow;
                label.raycastTarget = false;
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                label.rectTransform.sizeDelta = new Vector2(PipWidth, 20);
                label.rectTransform.anchoredPosition = new Vector2(0, -19);
                pips.Add((pip, icon, label));
                int place = pips.Count - 1;
                var area = cell.gameObject.AddComponent<Image>(); // the whole cell, so naming a step can't move it off the pointer
                area.color = Color.clear;
                Hover.Attach(cell.gameObject, () => { pointedStep = place; RefreshTopBar(session.State); },
                    () => { if (pointedStep == place) pointedStep = -1; RefreshTopBar(session.State); });
                var steps = group.steps.Where(st => System.Array.IndexOf(GameSession.StopPhases, st) >= 0).ToArray();
                if (steps.Length == 0) continue;
                stopMarkers[(false, group.label)] = StopMarker(pip.rectTransform, true, group.label, () => ToggleGroupStop(false, steps));
                stopMarkers[(true, group.label)] = StopMarker(pip.rectTransform, false, group.label, () => ToggleGroupStop(true, steps));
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

        // Opponent above, local below. Tuck each Focus dot into the outer corner of its own
        // clickable half; the legacy centred lower dot crosses the phase name's text box.
        static Vector2 StopMarkerOffset(bool focus, bool top)
        {
            float side = top ? 1 : -1;
            return focus ? new Vector2((PipDiameter - StopDiameter) / 2, -side * StopDiameter / 2)
                : new Vector2(0, side * 5);
        }

        /// <summary>Clicking the top or bottom half of a phase chip toggles its stop.</summary>
        static Image StopMarker(RectTransform chip, bool top, string step, System.Action toggle)
        {
            var half = Ui.Rect(chip, top ? "Stop opponents" : "Stop mine");
            Ui.Anchor(half, 0, top ? 0.5f : 0, 1, top ? 1 : 0.5f);
            var hit = half.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            Ui.Clickable(half.gameObject, toggle);
            Tooltip.Attach(hit, "<b>" + step + "</b>\n<color=#D6CEBF>Click to stop here on " + (top ? "opponents' turns" : "your turns") + "</color>");
            var bar = Ui.Panel(half, "Marker", Color.clear, false);
            bar.sprite = Theme.Circle;
            bar.rectTransform.anchorMin = bar.rectTransform.anchorMax = new Vector2(0.5f, top ? 1 : 0);
            bar.rectTransform.sizeDelta = new Vector2(StopDiameter, StopDiameter);
            bar.rectTransform.anchoredPosition = StopMarkerOffset(false, top);
            return bar;
        }

        /// <summary>Identical lands in the same state as one pile (xN); see <see cref="BoardGroups"/> for what must match.</summary>
        List<List<CardState>> LandPiles(IEnumerable<CardState> lands) =>
            BoardGroups.Piles(lands, _ => true, c => session.HighlightFor(c.id).ToString(), AttachmentHosts());

        // Keep every pooled widget live. Move whole columns behind a mask so paging never
        // changes a Forge choice, splits a tapped card, or starts a new table animation.
        const float BoardCardInset = 0.95f;
        /// <summary>ECLIPSE: how far cards keep inside a seat's band edges (the mat's shadow, lip and inner line).</summary>
        const float EclipseCardInset = 16; // inside the slab's rim and inlay

        // Each direction counts real cards, not pages. Keep the separate legal/combat
        // cue and give the + prefix room within the same 42-wide button.
        static (string text, int inset, bool dim) BoardPageLabel(bool focusCommander, string arrow, int count, int legal, bool marked)
        {
            string hidden = count > 0 ? (focusCommander ? "\n+" : "\n") + count : "";
            string cue = legal > 0 ? "\n!" + legal : marked ? "\n!" : "";
            return (arrow + hidden + cue, focusCommander ? 2 : 6, focusCommander && count == 0);
        }

        static (int legal, bool marked) AddBoardPageAttachmentCues(int start, int end, int legal, bool marked,
            Dictionary<int, (int legal, bool marked)> attachments)
        {
            if (attachments != null)
                foreach (var cue in attachments)
                    if (cue.Key >= start && cue.Key < end)
                    {
                        legal += cue.Value.legal;
                        marked |= cue.Value.marked;
                    }
            return (legal, marked);
        }

        sealed class BoardBand
        {
            const float Gap = 2, ButtonWidth = 42, FanWidth = 100;
            const float BadgeRoom = 0.26f; // combat marks stand on the card's edge
            public readonly RectTransform Area, Content;
            readonly RectTransform viewport;
            readonly RectMask2D mask;
            readonly BattleGrid grid;
            readonly Button previous, next;
            readonly System.Action redraw;
            int first, columns, visible, rows;
            float stride, gap;
            List<List<CardState>> piles;
            GameSession session;
            /// <summary>The cards lie over each other like a hand: only their left edge shows, except the last one's.</summary>
            public bool Fanned { get; private set; }
            bool stacked; // both page buttons at the right end: a narrow mat has no room for one at each
            bool paging, focusCommander, attachmentHostInteractive;
            Dictionary<int, (int legal, bool marked)> attachmentCues;

            public BoardBand(RectTransform parent, string name, System.Action redraw)
            {
                this.redraw = redraw;
                Area = Ui.Rect(parent, name);
                viewport = Ui.Rect(Area, "Viewport");
                mask = viewport.gameObject.AddComponent<RectMask2D>();
                Content = Ui.Rect(viewport, "Cards");
                grid = Content.gameObject.AddComponent<BattleGrid>();
                previous = MakeButton(0, "Earlier cards", -1);
                next = MakeButton(1, "More cards", 1);
            }

            Button MakeButton(int edge, string name, int direction)
            {
                var button = Ui.Button(Area, "", () =>
                {
                    Move(first + direction * visible);
                    RefreshPageLabels();
                    UpdateVisibility();
                    redraw();
                }, 16, name);
                var rt = (RectTransform)button.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(edge, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(ButtonWidth, 66);
                // What waits there is cards: a small pile of them.
                button.GetComponent<Image>().color = Color.clear;
                Image top = null;
                for (int i = 2; i >= 0; i--)
                {
                    var rim = Ui.CardShape(Ui.Panel(button.transform, "Pile edge", Theme.Hex("#A9967A"), false));
                    Ui.Stretch(rim.rectTransform, 2 + i * 3, 2 + (2 - i) * 3, 8 - i * 3, 2 + i * 3);
                    top = Ui.CardShape(Ui.Panel(rim.transform, "Pile card", Theme.Hex("#101815"), false));
                    Ui.Stretch(top.rectTransform, 1.5f, 1.5f, 1.5f, 1.5f);
                    rim.transform.SetSiblingIndex(2 - i);
                }
                button.targetGraphic = top;
                return button;
            }

            public float Fit(List<List<CardState>> groups, float min, float max, TextAnchor alignment,
                bool bottom, GameSession game, bool focusCommander, bool hostInteractive, TextAnchor? unpagedAlignment = null, bool close = false)
            {
                piles = groups;
                session = game;
                this.focusCommander = focusCommander;
                attachmentHostInteractive = hostInteractive;
                attachmentCues?.Clear();
                grid.Clear();
                float width = Area.rect.width, height = Area.rect.height;
                // Focus Commander seats: a card never grows past its band's height, even below the usual minimum,
                // so a crowded mat keeps every card (and a tapped one's square) inside its edges.
                if (focusCommander && height > 0) min = Mathf.Min(min, height / CardWidget.BaseHeight);
                float scale = Mathf.Max(min, Mathf.Min(max, height / CardWidget.BaseHeight));
                // Close rows (the opponents' narrow mats): an upright card takes its own width, only a tapped one its height.
                stacked = close;
                const float Upright = CardWidget.BaseWidth / CardWidget.BaseHeight * 1.03f;
                grid.Widths.Clear();
                grid.Overlap = 0;
                gap = Gap;
                Fanned = false;
                // Rather than shrink below this, they lie over each other; each keeps a strip with its name and strength.
                float leaf = groups.Any(g => g[0].IsCreature) ? 40 : 26; // a creature's strip also holds its strength
                float comfort = close ? Mathf.Clamp(FanWidth / (CardWidget.BaseWidth * BoardCardInset), min, scale) : min;
                while (true)
                {
                    float cell = CardWidget.BaseHeight * scale;
                    stride = cell + Gap;
                    rows = Mathf.Max(1, Mathf.FloorToInt((height + Gap) / stride));
                    columns = Mathf.CeilToInt((float)groups.Count / rows);
                    bool packed = close && rows == 1;
                    float need = packed ? groups.Sum(g => cell * (g[0].tapped ? 1 : Upright) + Gap) - Gap : columns * stride - Gap;
                    if (need <= width)
                    {
                        if (packed) grid.Widths.AddRange(groups.Select(g => cell * (g[0].tapped ? 1 : Upright)));
                        break;
                    }
                    if (packed && scale <= comfort)
                    {
                        float over = (need - width) / (groups.Count - 1);
                        if (cell * Upright + Gap - over >= leaf)
                        {
                            grid.Widths.AddRange(groups.Select(g => cell * (g[0].tapped ? 1 : Upright)));
                            grid.Overlap = over;
                            Fanned = true;
                        }
                        break;
                    }
                    if (scale <= comfort) break;
                    scale = Mathf.Max(comfort, scale - 0.025f);
                }
                bool fits = grid.Widths.Count > 0;
                float shape = close && !fits && groups.All(g => !g[0].tapped) ? Upright : 1;
                if (stacked && !fits && rows == 1 && columns > 1)
                {
                    // Too many even for that: a fan of as many as fit, the rest a page away.
                    float cell = CardWidget.BaseHeight * scale * shape, room = width - ButtonWidth - 6 - cell;
                    float strip = shape == 1 ? leaf + cell * 0.13f : leaf; // a tapped card reaches further to the left
                    int behind = Mathf.Max(1, Mathf.FloorToInt(room / strip));
                    gap = Mathf.Min(Gap, room / behind - cell - 0.01f);
                    Fanned = gap < 0;
                }
                float across = CardWidget.BaseHeight * scale * shape;
                stride = across + gap;
                grid.spacing = new Vector2(gap, Gap);
                grid.cellSize = new Vector2(across, CardWidget.BaseHeight * scale);
                // The mask hides other pages (left and right). Attackers step out of the row up or down: leave them room.
                float step = CardWidget.BaseHeight * scale * (AttackStep + BadgeRoom);
                mask.padding = new Vector4(0, -step, 0, -step);
                paging = !fits && columns * stride - gap > width && columns > 1;
                previous.gameObject.SetActive(paging);
                next.gameObject.SetActive(paging);
                grid.constraint = paging || fits ? GridLayoutGroup.Constraint.FixedRowCount : GridLayoutGroup.Constraint.Flexible;
                grid.constraintCount = rows;
                grid.startAxis = paging ? GridLayoutGroup.Axis.Vertical : GridLayoutGroup.Axis.Horizontal;
                bool right = !paging && (alignment == TextAnchor.LowerRight || alignment == TextAnchor.UpperRight);
                grid.startCorner = bottom
                    ? (right ? GridLayoutGroup.Corner.LowerRight : GridLayoutGroup.Corner.LowerLeft)
                    : (right ? GridLayoutGroup.Corner.UpperRight : GridLayoutGroup.Corner.UpperLeft);
                grid.childAlignment = paging ? alignment : unpagedAlignment ?? alignment;
                Ui.Anchor(viewport, 0, 0, 1, 1);
                Ui.Anchor(Content, 0, 0, 1, 1);
                if (paging)
                {
                    float buttons = stacked ? ButtonWidth + 6 : ButtonWidth * 2;
                    visible = Mathf.Max(1, Mathf.FloorToInt((width - buttons + gap) / stride));
                    viewport.sizeDelta = new Vector2(visible * stride - gap - width, 0);
                    viewport.anchoredPosition = new Vector2(stacked ? -buttons / 2 : 0, 0);
                    var back = (RectTransform)previous.transform;
                    var on = (RectTransform)next.transform;
                    back.anchorMin = back.anchorMax = back.pivot = new Vector2(stacked ? 1 : 0, stacked ? 1 : 0.5f);
                    on.anchorMin = on.anchorMax = on.pivot = new Vector2(1, stacked ? 0 : 0.5f);
                    back.sizeDelta = on.sizeDelta = new Vector2(ButtonWidth, stacked ? Mathf.Min(66, height / 2 - 2) : 66);
                    Move(first);
                    // Focus labels wait for the actual tucked cards to be placed under their host slots.
                    if (!focusCommander) RefreshPageLabels();
                }
                else first = 0;
                return scale;
            }

            /// <summary>
            /// Combat stands in a line: whoever attacks or blocks steps to the front of the mat, and a blocker stands
            /// across from its attacker (<paramref name="across"/>: world x to stand at, or null for its own place).
            /// </summary>
            public void Line(System.Func<int, bool> fights, System.Func<int, float?> across, bool up)
            {
                if (paging || piles == null || piles.Count == 0) return;
                var slots = new List<CardWidget>();
                for (int i = 0; i < piles.Count && i < Content.childCount; i++)
                    if (Content.GetChild(i).TryGetComponent<CardWidget>(out var w)) slots.Add(w);
                if (slots.Count != piles.Count || !piles.Any(p => fights(p[0].id))) return;
                float cell = grid.cellSize.x;
                var area = Content.rect;
                var home = slots.Select(w => (Vector2)Content.InverseTransformPoint(w.transform.position)).ToList();
                var places = piles.Select((p, i) =>
                {
                    float? x = across(p[0].id);
                    return new BattleLine.Place
                    {
                        Want = x.HasValue ? Content.InverseTransformPoint(new Vector3(x.Value, 0, 0)).x : home[i].x,
                        Half = cell * (p[0].tapped ? 0.5f : 0.39f), Holds = x.HasValue
                    };
                }).ToList();
                var line = rows == 1 && !Fanned && places.Any(p => p.Holds) ? BattleLine.Solve(places, area.xMin, area.xMax) : null;
                grid.Shift(piles.Select((p, i) =>
                {
                    float x = line != null ? line[i] - home[i].x : 0;
                    if (!fights(p[0].id)) return new Vector2(x, 0);
                    // Its mark reaches the mat's edge, whatever the card's size; a tapped card is lower, so it goes further.
                    float half = cell * (p[0].tapped ? 0.36f : 0.5f);
                    float room = (up ? area.yMax - home[i].y : home[i].y - area.yMin) + CombatLane + 4 - half - cell * CardWidget.MarkReach;
                    float step = Mathf.Clamp(room, cell * 0.1f, cell * AttackStep);
                    return new Vector2(x, up ? step : -step);
                }));
            }

            public bool Holds(System.Func<int, bool> card) => piles != null && piles.Any(p => card(p[0].id));

            void Move(int start)
            {
                first = Mathf.Clamp(start, 0, columns - visible);
                Content.offsetMin = new Vector2(-first * stride, 0);
                Content.offsetMax = new Vector2((columns - visible - first) * stride, 0);
            }

            public void NoteAttachmentCue(RectTransform hostSlot, CardHighlight highlight)
            {
                // A paged host intentionally has no raycasts. Validate its live seat and exact grid slot,
                // not the mask/CanvasGroup that keeps the off-page widget out of the way.
                if (!paging || !focusCommander || !attachmentHostInteractive || !hostSlot.gameObject.activeInHierarchy) return;
                int slot = hostSlot.GetSiblingIndex();
                if (slot >= piles.Count || !hostSlot.TryGetComponent<CardWidget>(out var host) ||
                    !ReferenceEquals(host.Card, piles[slot][0])) return;

                attachmentCues ??= new Dictionary<int, (int legal, bool marked)>();
                attachmentCues.TryGetValue(slot, out var cue);
                if (highlight == CardHighlight.Selectable) cue.legal++;
                else cue.marked = true;
                attachmentCues[slot] = cue;
            }

            public void ClearAttachmentCues()
            {
                if (attachmentCues == null || attachmentCues.Count == 0) return;
                attachmentCues.Clear();
                RefreshPageLabels();
            }

            public void RefreshPageLabels()
            {
                if (!paging) return;
                Label(previous, "<", 0, first * rows);
                Label(next, ">", (first + visible) * rows, piles.Count);
            }

            void Label(Button button, string arrow, int start, int end)
            {
                button.interactable = end > start;
                Ui.GetOrAdd<CanvasGroup>(button.gameObject).alpha = end > start ? 1 : 0; // nothing that way: no button
                int count = 0, legal = 0;
                bool marked = false;
                for (int i = start; i < end; i++)
                    foreach (var c in piles[i])
                    {
                        count++;
                        var highlight = session.HighlightFor(c.id);
                        if (highlight == CardHighlight.Selectable) legal++;
                        else if (highlight != CardHighlight.None || session.CombatNote(c.id) != null) marked = true;
                    }
                if (attachmentCues?.Count > 0 && session.HasFreshBoardHighlights &&
                    AttachmentPageCuesAllowed(session.State, session.Me, session.GameOver))
                    (legal, marked) = AddBoardPageAttachmentCues(start, end, legal, marked, attachmentCues);
                var label = button.GetComponentInChildren<TMP_Text>();
                label.enableAutoSizing = true;
                label.fontSizeMin = 11;
                label.fontSizeMax = 16;
                var caption = BoardPageLabel(focusCommander, arrow, count, legal, marked);
                if (label.rectTransform.offsetMin.x != caption.inset)
                    Ui.Stretch(label.rectTransform, caption.inset, 2, caption.inset, 2);
                // Choices on that page: lit like the cards that can be picked, with how many of the hidden cards they are.
                label.text = stacked && legal == 0 && !marked ? "<b>+" + count + "</b>" : legal > 0 ? $"{arrow}\n<b>{legal}</b>\n<size=75%>of {count}</size>" : caption.text;
                label.color = legal > 0 ? Color.white : caption.dim ? Theme.TextDim : Theme.Text;
                var lit = button.transform.Find("Choices")?.GetComponent<Image>();
                if (lit == null && legal > 0)
                {
                    lit = Ui.Panel(button.transform, "Choices", Theme.Selectable, false);
                    EdgeLight.On(lit, 0, 12, 2);
                    Ui.Stretch(lit.rectTransform, -12, -12, -12, -12);
                }
                if (lit != null) lit.enabled = legal > 0;
            }

            // The pool assigns grid siblings in pile order. Use those slots even before
            // Unity's layout pass, including for attachments nested inside a host.
            public RectTransform Edge(RectTransform slot, RectTransform card)
            {
                if (!paging) return card;
                int column = slot.GetSiblingIndex() / rows;
                if (column < first) return (RectTransform)previous.transform;
                if (column >= first + visible) return (RectTransform)next.transform;
                return card;
            }

            public void UpdateVisibility()
            {
                // A lifted or animated card can draw outside a RectMask2D. Disable the
                // entire off-page widget, retaining its grid slot and event identity.
                for (int i = 0; i < piles.Count; i++)
                {
                    var slot = (RectTransform)Content.GetChild(i);
                    bool shown = Edge(slot, slot) == slot;
                    if (shown && !slot.TryGetComponent<CanvasGroup>(out _)) continue;
                    var group = Ui.GetOrAdd<CanvasGroup>(slot.gameObject);
                    group.alpha = shown ? 1 : 0;
                    group.blocksRaycasts = shown;
                }
            }
        }

        // ------------------------------------------------------------------
        //  Per-frame (keyboard, flash)
        // ------------------------------------------------------------------

        bool wasAsking;

        /// <summary>
        /// Forge changed a creature's power/toughness (a pump, a counter, an anthem leaving): queue a "+2/+2" over it.
        /// Shown a moment later, once the layout has put the card in its place.
        /// </summary>
        void NotePtChange(CardState c)
        {
            if (!c.IsCreature || c.faceDown || !c.power.HasValue || !c.toughness.HasValue) { lastPt.Remove(c.id); return; }
            var now = (c.power.Value, c.toughness.Value);
            if (lastPt.TryGetValue(c.id, out var was) && was != now)
            {
                int dp = now.Item1 - was.p, dt = now.Item2 - was.t;
                string Signed(int v) => (v >= 0 ? "+" : "") + v;
                ptPops.RemoveAll(x => x.id == c.id); // one number per card: the latest change
                ptPops.Add((c.id, Signed(dp) + "/" + Signed(dt), dp + dt < 0, Anim.Now + 0.15f));
            }
            lastPt[c.id] = now;
        }

        readonly Dictionary<int, Dictionary<string, int>> lastCounters = new Dictionary<int, Dictionary<string, int>>();
        readonly List<(int id, string label, bool bad, float at)> counterPops = new List<(int, string, bool, float)>();

        /// <summary>
        /// Forge changed a permanent's counters that don't show as power/toughness (loyalty, charge, lore, time...):
        /// queue "+1 loyalty" over it, like the P/T pop. +1/+1 and -1/-1 counters already pop as P/T.
        /// </summary>
        void NoteCounterChange(CardState c)
        {
            var now = c.counters ?? new Dictionary<string, int>();
            if (lastCounters.TryGetValue(c.id, out var was))
            {
                var parts = new List<string>();
                bool bad = false;
                foreach (var key in now.Keys.Union(was.Keys))
                {
                    if (key == "P1P1" || key == "M1M1" || key == "+1/+1" || key == "-1/-1") continue; // shown as P/T
                    now.TryGetValue(key, out int n);
                    was.TryGetValue(key, out int b);
                    if (n == b) continue;
                    parts.Add((n > b ? "+" : "") + (n - b) + " " + key.ToLowerInvariant().Replace('_', ' '));
                    bad |= n < b;
                }
                if (parts.Count > 0)
                {
                    counterPops.RemoveAll(x => x.id == c.id);
                    counterPops.Add((c.id, string.Join("  ", parts), bad, Anim.Now + 0.15f));
                }
            }
            lastCounters[c.id] = new Dictionary<string, int>(now);
        }

        void ShowPtPops()
        {
            for (int i = counterPops.Count - 1; i >= 0; i--)
            {
                var (id, label, bad, at) = counterPops[i];
                if (Anim.Now < at) continue;
                counterPops.RemoveAt(i);
                var w = pool.Find(id);
                if (w == null || !w.isActiveAndEnabled) continue;
                var rt = (RectTransform)w.transform;
                // A little lower than a P/T pop, so both can show at once.
                Vector3 mid = rt.TransformPoint(new Vector3(0, -rt.rect.height * 0.05f, 0));
                FloatingNumber.Spawn(noticeLayer, mid, label, bad, 24, Anim.Reduced ? 0 : 30).Lasting(1.4f);
                Juice.Punch(w.transform, Anim.Reduced ? 0 : 0.06f);
            }
            for (int i = ptPops.Count - 1; i >= 0; i--)
            {
                var (id, label, bad, at) = ptPops[i];
                if (Anim.Now < at) continue;
                ptPops.RemoveAt(i);
                var w = pool.Find(id);
                if (w == null || !w.isActiveAndEnabled) continue;
                var rt = (RectTransform)w.transform;
                // On the art, rising only a little: it used to drift up over the card's name.
                Vector3 top = rt.TransformPoint(new Vector3(0, rt.rect.height * 0.1f, 0));
                FloatingNumber.Spawn(noticeLayer, top, label, bad, 30, Anim.Reduced ? 0 : 22).Lasting(1.4f);
                Juice.Punch(w.transform, Anim.Reduced ? 0 : 0.08f);
                Sfx.Play(bad ? "damage" : "resolve");
            }
        }

        public void Tick()
        {
            historyCorner.SetActive(gameOverPanel == null && help?.IsOpen != true && !PageOpen);
            flash.enabled = Time.time < flashUntil;
            ShowPtPops();
            AnimateYourMove();
            RefreshGameOver();
            CheckBlock();
            FadeSeam();
            UpdatePlaymat();
            UpdateHistoryGrain();
            UpdateLibrarySleeve();
            UpdateRemoteSeatPaint();
            awayBanner.Tick();
            if (commanderLifePaint.HasBaseline && !commanderLifePaint.Matches(
                session.Hello, LiveCommanderLifeBoard(session.State), this.view, commanderLifePaint.Generation))
                ClearCommanderLifePaint();
            // The socket can close before a paced queue triggers Session.Changed.
            if (pageAttachmentHighlights.Count > 0 && !CanPaintPageAttachmentCues)
                ClearPageAttachmentCues();
            UpdatePriorityMark();
            UpdateHeroIcon();
            if (stackArrowsDirty)
            {
                stackArrowsDirty = false;
                RefreshArrows(session.State);
            }
            if (stackBox.gameObject.activeSelf && lastRailHeight != root.rect.height)
            {
                LayoutStackRail();
                Canvas.ForceUpdateCanvases();
                UpdateStackEdges(); // the list's height changed: recount what is out of view
            }
            // The OK / Cancel buttons are off while a question is open. When it closes (answered, e.g. after an undo
            // asked "are you sure?") Forge may send nothing new, so nothing would turn them back on: Space still
            // passed, the button didn't. Redraw the buttons whenever a question opens or closes.
            bool asking = requestDialog.IsOpen;
            if (asking != wasAsking) { wasAsking = asking; RefreshPrompt(); }
            SyncDecisionLayers();
            // Placed again once the frame's layout has settled (cards and targets laid out after the redraw), and
            // when the window changes shape.
            if (promptBanner.gameObject.activeSelf && (promptDirty || root.rect.size != promptViewport)) PlacePrompt();
            // Every frame (a question opens after the table's redraw): a view over a card being previewed drops the
            // preview, which belongs to the table underneath. A preview placed at the pointer (dialog rows) stays.
            var view = TopView();
            var anchor = preview.Anchor;
            if (view != null && anchor != null && anchor != preview.transform.parent && !anchor.IsChildOf(view)) preview.Hide();
            // A centre-stage view just closed (e.g. a pick that answered on click): ignore table clicks for a moment,
            // so a quick second click (on an OK that is no longer there) doesn't land on the hand or board underneath.
            if (lastTopView != null && view == null) clicksBlockedUntil = Anim.Now + 0.45f;
            lastTopView = view;
            RefreshRailInlay(view != null || anchor != null);
            RefreshSkyInlay(view != null);
            if (responseHandCard != null)
            {
                var card = responseHandCard;
                bool available = QuietCommanderActions && view == null && !CardDetails.IsOpen && !EscapeMenu.HasKeyboard
                    && endTurnAsk == null && !gearMenu.gameObject.activeSelf && session.IsConnected && okButton.interactable
                    && okButton.GetComponent<ButtonJuice>()?.Waiting != true
                    && card.gameObject.activeInHierarchy && card.transform.parent == myHand && !card.Flying;
                bool playHeld = card.TryGetComponent<HandCard>(out var hand) && hand.PlayHeld;
                card.SetResponseEdge(CommanderHandResponse.CanShowEdge(available, PrintingPicker.IsOpen, HandCard.Held,
                    playHeld, Anim.Now, clicksBlockedUntil));
            }
        }

        Image skyInlay;
        StateMessage staleSky;

        void RefreshSkyInlay(bool covered)
        {
            var s = session.State;
            if (s?.dayTime == null && skyInlay == null) return;
            // Reconnect keeps the old board until Forge supplies a fresh one. Do not replay a stale sky.
            if (!session.IsConnected) staleSky = s;
            else if (!ReferenceEquals(s, staleSky)) staleSky = null;
            var mat = mySeatSurface?.LocalFrame;
            bool visible = mat != null && staleSky == null && sharedStone && view == BoardView.Focus &&
                playmat != null && playmat.isActiveAndEnabled && playmat.sprite != null &&
                (playmat.sprite == CommanderTableSurface.Stone || playmat.sprite == CommanderTableSurface.Astral) &&
                session.GameOver == null &&
                !covered && endTurnAsk == null && !CardDetails.IsOpen && !EscapeMenu.HasKeyboard && !PrintingPicker.IsOpen;
            var mark = CommanderSkyInlay.Select(session.Hello, s, session.MyPlayerIds, visible);
            skyInlay = CommanderSkyInlay.Place(skyInlay, mat, mark);
        }

        Image railInlay;

        void RefreshRailInlay(bool covered)
        {
            // The stock stone already spans the whole screen. Don't paint over another
            // backdrop, compete with a real stack, or add a second signal while waiting.
            bool show = brushedPass && !covered && sharedStone && !eclipse && QuietCommanderActions &&
                playmat.enabled && playmat.sprite != null && playmat.sprite == CommanderTableSurface.Stone &&
                session.IsConnected && session.GameOver == null && session.PendingRequest == null &&
                session.State?.stack.Count == 0 && !stackBox.gameObject.activeSelf && !spotlight.gameObject.activeSelf &&
                !gearMenu.gameObject.activeSelf && !historyPanel.gameObject.activeSelf && endTurnAsk == null && !EscapeMenu.HasKeyboard &&
                !CardDetails.IsOpen && !PrintingPicker.IsOpen && !HandCard.Held &&
                !yieldPill.gameObject.activeSelf && !payLifeButton.gameObject.activeSelf &&
                (eventFeed == null || eventFeed.childCount == 0) && okButton.IsInteractable() &&
                okButton.GetComponent<ButtonJuice>()?.Waiting != true && cancelButton.GetComponent<ButtonJuice>()?.Waiting != true;
            if (show && railInlay == null)
            {
                const float aboveKeys = 26 + (68 + 8 + TurnButtonHeight) * ActionScale + 18;
                railInlay = CommanderRailInlay.Place(playmat, StackRail, SeamY, 24 + ActionWidth * ActionScale / 2, aboveKeys);
            }
            if (railInlay != null)
            {
                bool visible = show && railInlay.sprite != null && railInlay.sprite.texture != null;
                if (railInlay.enabled != visible) railInlay.enabled = visible;
            }
        }

        Image priorityGlow;
        RectTransform priorityBadge;
        static Color PriorityColor => Tokens.Main(UiState.Priority);
        bool CommanderSeats => CommanderSeatInlay.Applies(session.Hello, session.State);

        /// <summary>
        /// Who Forge is waiting on right now (state.priorityPlayerId): a pulsing blue halo around that player's
        /// portrait and an hourglass on its corner. Gold still marks whose turn it is; blue moves to each player who
        /// gets the chance to respond to a spell or trigger. Rebuilt whenever the portraits are redrawn.
        /// </summary>
        static int PriorityMarkerSeat(bool commander, bool liveView, StateMessage state, bool over)
        {
            if (state == null || state.turn <= 0 || over) return -1;
            if (!commander) return state.priorityPlayerId;
            return liveView && !state.gameOver && state.priorityPlayerId > 0 &&
                state.players?.Any(p => p != null && p.id == state.priorityPlayerId && !p.lost) == true
                ? state.priorityPlayerId : -1;
        }

        void UpdatePriorityMark()
        {
            var s = session.State;
            int id = PriorityMarkerSeat(CommanderSeats, session.HasLivePublicSeatView, s, session.GameOver != null);
            RectTransform at = null;
            if (id >= 0) playerAnchors.TryGetValue(id, out at);
            bool show = at != null && at.gameObject.activeInHierarchy;
            if (!show)
            {
                if (priorityGlow != null) priorityGlow.gameObject.SetActive(false);
                if (priorityBadge != null) priorityBadge.gameObject.SetActive(false);
                return;
            }
            if (priorityGlow == null || priorityGlow.transform.parent != at)
            {
                if (priorityGlow != null) Object.Destroy(priorityGlow.gameObject);
                if (priorityBadge != null) Object.Destroy(priorityBadge.gameObject);
                priorityGlow = Ui.Panel(at, "Priority Glow", PriorityColor, false);
                CommanderSeatInlay.PortraitHalo(priorityGlow);
                Ui.Stretch(priorityGlow.rectTransform, -18, -18, -18, -18);
                priorityGlow.transform.SetAsFirstSibling(); // under the portrait
                var badge = Ui.Round(Ui.Panel(at, "Priority Badge", new Color(0.075f, 0.085f, 0.08f, 0.96f)));
                priorityBadge = badge.rectTransform;
                priorityBadge.anchorMin = priorityBadge.anchorMax = new Vector2(0, 1);
                priorityBadge.sizeDelta = new Vector2(28, 28);
                var outline = badge.gameObject.AddComponent<Outline>();
                outline.effectColor = PriorityColor;
                outline.effectDistance = new Vector2(1, -1);
                CommanderSeatInlay.PriorityBadge(badge);
                var icon = Ui.Text(priorityBadge, Icons.Game(Icons.Hourglass, null),
                    16, Theme.OnGold, TextAlignmentOptions.Center);
                Ui.Stretch(icon.rectTransform);
                Tooltip.Attach(badge, "<b>Priority</b>\nThe game is waiting for this player to act, or to respond to what is on the stack.");
            }
            priorityGlow.gameObject.SetActive(true);
            priorityBadge.gameObject.SetActive(true);
            priorityBadge.SetAsLastSibling(); // over the portrait
            float wave = Anim.Reduced ? 0.5f : 0.5f + 0.5f * Mathf.Sin(Anim.Now * 3.2f);
            priorityGlow.color = new Color(PriorityColor.r, PriorityColor.g, PriorityColor.b, 0.35f + 0.35f * wave);
        }

        void AnimateYourMove()
        {
            if (bannerEdge == null) return;
            // A crisp, steady edge: the gold accent and the action line carry the call to act, not a pulse.
            bannerEdge.effectColor = awaitingMe ? new Color(PriorityColor.r, PriorityColor.g, PriorityColor.b, 0.62f)
                : new Color(1, 1, 1, 0.10f);
        }

        Image playmat;
        Vector2 playmatFor;
        CommanderTableSurface.Seat mySeatSurface;
        bool sharedStone, playmatWasShared;

        // Count all rendered seats, including AI and eliminated players whose seats remain on the table.
        static bool UsesOrreryStyle(BoardView view, string mode, int seats) =>
            view == BoardView.Focus && mode == "Commander" && seats >= 3;

        float wide; // 0 = 16:9 or narrower, 1 = room for a left margin as wide as the stack rail

        /// <summary>
        /// Wider than 16:9: cards are limited by height, so extra width only emptied the mats and pushed the play
        /// off centre. The boards take a left margin to match the stack rail, and boards, hand and dialogs share the
        /// screen's own centre line.
        /// </summary>
        void FitWide(float width)
        {
            float want = view == BoardView.Focus ? Mathf.Clamp01((width - 1920) / StackRail) : 0;
            if (Mathf.Abs(want - wide) < 0.004f) return;
            wide = want;
            centreArea.offsetMin = new Vector2(wide * StackRail, 0);
            const float right = CommandRight + HandCell + CommandGap;
            myHand.offsetMin = new Vector2(Mathf.Lerp(HandLeft, right, wide), myHand.offsetMin.y);
            Canvas.ForceUpdateCanvases();
            if (session.State != null) Refresh(); // the rows are fitted to the boards' width
        }

        /// <summary>The playmat matches the Focus view's layout (your side below the seam, theirs above); redrawn when the
        /// screen's shape changes. The Table and Windows views keep the plain surface.</summary>
        void UpdatePlaymat()
        {
            bool orreryStyle = UsesOrreryStyle(view, session.Hello?.gameType, session.State?.players?.Count ?? 0);
            arrows.UseOrreryTracers = session.Hello?.gameType == "Commander"; // same visual grammar in every Commander view
            var backdrop = orreryStyle
                ? CommanderTableSurface.Backdrop(CommanderDeckBackdrop.Resolve(session, Preferences.CommanderBackdrop))
                : view == BoardView.Focus ? CommanderTableSurface.Stone : null;
            // Standard Focus tables share the artwork, without the multiplayer Commander frame or tracers.
            bool showSharedStone = orreryStyle && backdrop != null;
            if (sharedStone != showSharedStone)
            {
                sharedStone = showSharedStone;
                mySeatSurface.UseSharedStone(sharedStone);
                foreach (var panel in panels.Values) panel.Surface.UseSharedStone(sharedStone);
            }
            FitWide(root.rect.width);
            bool on = view == BoardView.Focus;
            if (playmat.gameObject.activeSelf != on) playmat.gameObject.SetActive(on);
            var size = root.rect.size;
            if (!on || size.x < 10 || size.y < 10) return;
            // A new local surface invalidates only the paint, even at an unchanged viewport size.
            if (playmat.enabled && playmatWasShared == sharedStone && (backdrop == null || playmat.sprite == backdrop) &&
                Mathf.Abs(size.x - playmatFor.x) < 4 && Mathf.Abs(size.y - playmatFor.y) < 4) return;
            playmatFor = size;
            playmatWasShared = sharedStone;
            playmat.sprite = backdrop ?? Theme.Playmat(Mathf.RoundToInt(size.x), Mathf.RoundToInt(size.y), SeamY, HandTop, zones: false);
            playmat.enabled = true;
        }

        RectTransform lastTopView;
        float clicksBlockedUntil;
        string lastPromptMessage;

        // ------------------------------------------------------------------
        //  Redraw from the session
        // ------------------------------------------------------------------

        StateMessage markedState;

        void Refresh()
        {
            var s = session.State;
            bool commanderLife = CommanderSeats;
            bool animateLife = !commanderLife || ObserveCommanderLifeBoard(s);
            CardWidget.CounterStyles = session.CounterStyles;
            comparison.TryGetPinned(session.Hello, s, out _); // the pin goes when its card is no longer public
            { var sw = MTGFabric.Game.Latency.Clock; RefreshTopBar(s); MTGFabric.Game.Latency.Section("RefreshTopBar", sw); }
            { var sw = MTGFabric.Game.Latency.Clock; RefreshHistory(); MTGFabric.Game.Latency.Section("RefreshHistory", sw); }
            { var sw = MTGFabric.Game.Latency.Clock; RefreshPicker(); MTGFabric.Game.Latency.Section("RefreshPicker", sw); } // before the prompt: the banner hides under it
            { var sw = MTGFabric.Game.Latency.Clock; RefreshPrompt(); MTGFabric.Game.Latency.Section("RefreshPrompt", sw); }
            // Where each card was shown last state: a card that splits off a pile (one of two lands tapped) comes out
            // of that pile, not in from the player's portrait as if it had just been played.
            previousAnchors.Clear();
            foreach (var kv in cardAnchors) previousAnchors[kv.Key] = kv.Value;
            cardAnchors.Clear();
            playerAnchors.Clear();
            stackAnchors.Clear();
            zoneAnchors.Clear();
            if (s != null && !ReferenceEquals(s, markedState))
            {
                markedState = s;
                Anim.Mark("st " + s.phase + " t" + s.turn + " c" + s.combat.Count + " b" + s.combat.Sum(c => c.blockerIds.Count) + " k" + s.stack.Count);
            }
            if (s != null)
            {
                drawnNow.Clear();
                revealIndex = 0;
                ArrivedOnBattlefield(int.MinValue); // remember which cards were on the battlefield before this state
                { var sw = MTGFabric.Game.Latency.Clock; pool.Begin(VisibleAnchor); MTGFabric.Game.Latency.Section("pool.Begin", sw); }
                { var sw = MTGFabric.Game.Latency.Clock; RefreshOpponents(s); MTGFabric.Game.Latency.Section("RefreshOpponents", sw); }
                { var sw = MTGFabric.Game.Latency.Clock; RefreshMe(s); MTGFabric.Game.Latency.Section("RefreshMe", sw); }
                { var sw = MTGFabric.Game.Latency.Clock; RefreshStack(s); MTGFabric.Game.Latency.Section("RefreshStack", sw); }
                { var sw = MTGFabric.Game.Latency.Clock; PlaceAttachments(s); MTGFabric.Game.Latency.Section("PlaceAttachments", sw); }
                // What resolved leaves the spotlight first; then its effect plays on the table (one thing at a time).
                pool.LaidOut = () => LineUpCombat(s);
                pool.LeaveDelay = spotlightItemId != -1 && !s.stack.Any(i => i.id == spotlightItemId) ? 0.22f : 0f;
                { var sw = MTGFabric.Game.Latency.Clock; pool.End(ExitTarget, EntrySource, Moved, Entered, ExitStyle); MTGFabric.Game.Latency.Section("pool.End", sw); }
                pool.LeaveDelay = 0f;
                { var sw = MTGFabric.Game.Latency.Clock; LifeChanges(s, commanderLife, animateLife); MTGFabric.Game.Latency.Section("LifeChanges", sw); }
                { var sw = MTGFabric.Game.Latency.Clock; DamageChanges(s); MTGFabric.Game.Latency.Section("DamageChanges", sw); }
                { var sw = MTGFabric.Game.Latency.Clock; MillChanges(s); MTGFabric.Game.Latency.Section("MillChanges", sw); }
            }
            { var sw = MTGFabric.Game.Latency.Clock; RefreshCasting(s); MTGFabric.Game.Latency.Section("RefreshCasting", sw); }
            if (s != null) ManaChanges(s); // before the spotlight: the spell waits for its mana to arrive
            { var sw = MTGFabric.Game.Latency.Clock; RefreshSpotlight(s); MTGFabric.Game.Latency.Section("RefreshSpotlight", sw); }
            { var sw = MTGFabric.Game.Latency.Clock; RefreshMoments(s); MTGFabric.Game.Latency.Section("RefreshMoments", sw); }
            { var sw = MTGFabric.Game.Latency.Clock; RefreshPreparing(s); MTGFabric.Game.Latency.Section("RefreshPreparing", sw); }
            { var sw = MTGFabric.Game.Latency.Clock; RefreshArrows(s); MTGFabric.Game.Latency.Section("RefreshArrows", sw); }
            requestDialog.Refresh();
            SyncDecisionLayers();
            if (stackBox.gameObject.activeSelf) LayoutStackRail(); // a docked Forge question came or went
            PlacePrompt(); // with this redraw's targets; again next frame once their layout has settled
            promptDirty = true;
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
                }, cardKeys:true);
                return;
            }

            var cards = viewZone == "exile" ? viewed.exile : viewZone == "command" ? viewed.command : viewZone == "hand" ? viewed.hand : viewed.graveyard;
            string zoneName = viewZone == "exile" ? "exile" : viewZone == "command" ? "command zone" : viewZone == "hand" ? "hand" : "graveyard";
            string title = (viewed.id == session.Me?.id ? "Your" : Short(viewed.name) + "'s") + " " + zoneName;
            ShowPopup(null, title + "  ·  " + cards.Count, cards, row => Stage.Primary(row, "Close", () => { viewPlayerId = -1; Refresh(); }), viewZone == "command");
        }

        /// <summary>The centre-stage look shared with Forge's questions (<see cref="Stage"/>); identical cards form a pile.</summary>
        void ShowPopup(CardState about, string title, List<CardState> cards, System.Action<RectTransform> buttons, bool namedCommandZone = false, bool cardKeys = false)
        {
            var col = Stage.Column(picker, about, open: !namedCommandZone);
            var ask = Stage.Ask(title, null, about);
            Stage.Title(col, ask.title, ask.detail);
            // Identical cards (same name, printing and state) form one pile; clicking it picks the next unchosen one.
            var piles = cards.GroupBy(c => $"{c.name}|{c.setCode}|{c.tapped}|{CounterKey(c)}|{session.HighlightFor(c.id)}")
                .Select(p => p.ToList()).ToList();
            if (piles.Count == 0) Stage.Note(col, "Empty.");
            else
            {
                var shown = piles.Select(p => p[0]).ToList();
                var counts = piles.Select(p => p.Count).ToList();
                void Bind(int i, CardWidget w, float scale)
                {
                    var members = piles[i];
                    w.Bind(members[0], session.HighlightFor(members[0].id), scale, members.Count);
                    w.SetHandlers(Inspect, _ => ClickCard(members.FirstOrDefault(m => !session.Selection.chosenIds.Contains(m.id)) ?? members[0]));
                    if (cardKeys) PopupCardControl.Bind(w);
                }
                if (namedCommandZone) Stage.ZoneCards(col, shown, counts, Bind, i =>
                {
                    if (TopView()!=picker || !session.HasLivePublicSeatView || session.GameOver!=null ||
                        endTurnAsk!=null || GearOpen || CardDetails.IsOpen || PrintingPicker.IsOpen || EscapeMenu.HasKeyboard ||
                        (picker.TryGetComponent<CanvasGroup>(out var peek) && peek.alpha <= .001f)) return;
                    var visible=shown[i];
                    if (viewZone=="command" && visible!=null && !visible.faceDown &&
                        session.FindPlayer(viewPlayerId)?.command.Any(c=>ReferenceEquals(c,visible) && !c.faceDown)==true)
                        ShowDetails(visible);
                });
                else Stage.Cards(picker, col, shown, counts, Bind);
            }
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

        CanvasGroup pipRow, stripGroup;
        TextMeshProUGUI stepText;
        RectTransform threads;

        CanvasGroup badgeGroup;
        bool seamChoosing, seamLines;

        /// <summary>The bar on the seam steps aside while fighters are being joined across it: open stone, clear lines.</summary>
        void FadeSeam()
        {
            bool open = seamChoosing || seamLines || Anim.Now < swingingUntil; // blows are struck across it
            float to = open ? 0 : 1;
            if (stripGroup.alpha == to) return;
            stripGroup.alpha = badgeGroup.alpha = Anim.Reduced ? to : Mathf.MoveTowards(stripGroup.alpha, to, Anim.Dt * 8);
            stripGroup.blocksRaycasts = badgeGroup.blocksRaycasts = !open;
        }

        /// <summary>While you declare, the seam between the sides says what to do (null: the turn's steps). Once the
        /// first fighter is chosen it is empty (""): open stone between the marks.</summary>
        void ShowStep(string text)
        {
            bool on = text != null;
            seamChoosing = text == "";
            if (on && stepText.text != text) Juice.Punch(stepText.rectTransform, 0.06f);
            stepText.text = text ?? "";
            pipRow.alpha = on ? 0 : 1;
            pipRow.blocksRaycasts = !on;
        }

        string phaseOverride;
        StateMessage phaseOverrideFor;
        int lastTurnCue = -1, pointedStep = -1;

        static string TurnCaption(StateMessage s, bool mine, bool focus, string activeName)
        {
            string sky = s.dayTime == "day" ? "DAY   " : s.dayTime == "night" ? "NIGHT   " : "";
            // Keep Forge's round when present; only the legacy local fallback repeated TURN.
            if (focus && mine && s.round <= 0) return sky + "<b>YOUR TURN</b> · " + s.turn;
            string owner = mine ? "YOUR TURN" : Short(activeName ?? "");
            string cycle = s.round > 0 ? "ROUND " + s.round : "TURN " + s.turn;
            return sky + (owner.Length > 0 ? "<b>" + owner + "</b>   " : "") + cycle;
        }

        /// <summary>Whose turn it is in large letters, the round small beneath.</summary>
        static string TurnPlate(StateMessage s, bool mine, string activeName)
        {
            string sky = s.dayTime == "day" ? " · Day" : s.dayTime == "night" ? " · Night" : "";
            return "<b>" + (mine ? "YOUR TURN" : Short(activeName ?? "")) + "</b>\n<size=62%><color=#BDB7A8>" +
                (s.round > 0 ? "Round " + s.round : "Turn " + s.turn) + sky + "</color></size>";
        }

        void RefreshTopBar(StateMessage s)
        {
            if (s == null) { turnText.text = ""; return; }
            var active = session.FindPlayer(s.activePlayerId);
            bool mine = active != null && session.MyPlayerIds.Contains(active.id);
            bool quiet = QuietCommanderActions;
            turnText.text = eclipse ? TurnPlate(s, mine, active?.name) : TurnCaption(s, mine, quiet, active?.name);
            if (quietPhasePaint != quiet)
            {
                quietPhasePaint = quiet;
                phaseFace.color = eclipse ? Inlay.Floor : quiet ? Theme.Panel : PhaseBase;
                phaseRim.effectColor = quiet ? Theme.Steel : new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.35f);
                phaseShadow.color = new Color(0, 0, 0, quiet ? 0.16f : 0.55f);
                if (eclipse)
                {
                    // Two plates of the same stone as the names and piles.
                    phaseRim.enabled = phaseShadow.enabled = false;
                    Inlay.On(phaseFace, Inlay.Floor, 8, 4);
                    Inlay.On(turnBadge, Inlay.Floor, 8, 4);
                    phaseStrip.sizeDelta = new Vector2(phaseStrip.sizeDelta.x, 56);
                    turnBadge.rectTransform.sizeDelta = new Vector2(TurnWidth - 6, 56);
                    Ui.Stretch((RectTransform)pipRow.transform, 12, 0, 12, -5); // the names clear the lip
                    Ui.Stretch(turnText.rectTransform, 10, 3, 10, 3);
                    turnText.fontSizeMax = 27;
                    turnText.lineSpacing = -22;
                }
                turnText.characterSpacing = quiet ? 0 : 1;
                foreach (var (_, _, label) in pips) label.characterSpacing = quiet ? 0 : 2;
                foreach (var kv in stopMarkers)
                    kv.Value.rectTransform.anchoredPosition = StopMarkerOffset(true, !kv.Key.myTurn);
            }
            PaintMyMatRim(mine && eclipse && session.GameOver == null);
            turnBadge.color = eclipse ? (mine ? Theme.Hex("#8A6527") : Inlay.Floor) : quiet ? Theme.Panel : mine ? Tokens.Main(UiState.ActiveTurn) : Theme.PanelLight;
            turnText.color = eclipse ? (mine ? Theme.Hex("#FFDF8D") : Theme.Text) : quiet ? (mine ? Theme.Text : Theme.TextDim) : mine ? Theme.OnGold : Theme.Gold;
            // "YOUR TURN" arrives with a small punch, once per turn, so the start of your turn is noticed.
            if (mine && lastTurnCue != s.turn && turnText.gameObject.activeInHierarchy) Juice.Punch(turnBadge.rectTransform, 0.2f);
            lastTurnCue = mine ? s.turn : -1;
            fullControlTag.text = session.FullControl ? (session.FullControlLocked ? "FULL CONTROL  ·  LOCKED" : "FULL CONTROL") : "";
            // The blows of combat play before Forge's damage-step state arrives: the strip says DAMAGE as they land.
            if (!ReferenceEquals(s, phaseOverrideFor)) phaseOverride = null;
            string phase = phaseOverride ?? s.phase;
            // Named: the step we are in, the next one that waits for you, and the one you point at.
            int now = System.Array.FindIndex(PhaseGroups, g => System.Array.IndexOf(g.steps, phase) >= 0);
            var stops = mine ? session.MyTurnStops : session.OpponentTurnStops;
            int next = now < 0 || session.FullControl ? -1 : System.Array.FindIndex(PhaseGroups, now + 1, g => g.steps.Any(stops.Contains));
            for (int i = 0; i < PhaseGroups.Length; i++)
            {
                var g = PhaseGroups[i];
                int step = System.Array.IndexOf(g.steps, phase);
                bool current = step >= 0;
                var (pip, icon, label) = pips[i];
                Color currentInk = mine ? Tokens.Main(UiState.ActiveTurn) : Color.white;
                pip.color = current ? (quiet ? Theme.PanelActive : currentInk) : PhaseIdle;
                icon.color = current ? (quiet ? currentInk : Theme.Hex("#06120D")) : Theme.TextDim;
                label.color = current ? currentInk : i == pointedStep ? Theme.Text : QuietPhaseLabel;
                label.fontStyle = current ? FontStyles.Bold : FontStyles.Normal;
                bool named = current || i == next || i == pointedStep;
                label.enabled = named;
                pip.rectTransform.anchoredPosition = new Vector2(0, named ? 9 : 0);
                pip.rectTransform.localScale = Vector3.one * (named ? 1.1f : 1.3f);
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
            string asked = session.Prompt?.message ?? "";
            // Only once the game has a state: before that the waiting screen and the online lobby are showing, and
            // this (on a higher layer) covered them, so the lobby's buttons (Copy invite, READY) couldn't be clicked.
            bool show = s != null && s.turn == 0 && session.GameOver == null && session.PendingRequest == null
                        && !Decision() && !session.Buttons.ok.enabled && !WaitingMulligan()
                        && (asked.Length == 0 || asked.StartsWith("Waiting")); // never over a question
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

        void UpdateHistoryGrain()
        {
            bool visible = historyPanel.gameObject.activeInHierarchy && QuietCommanderActions;
            if (visible && !triedHistoryGrain)
            {
                triedHistoryGrain = true;
                historyGrain = CommanderUiMaterial.ApplyMatchLog(historyPanel.GetComponent<Image>());
            }
            if (historyGrain != null && historyGrain.enabled != visible) historyGrain.enabled = visible;
        }

        /// <summary>
        /// The history column: plays ("Player › Card", yours in blue), Forge's game log (lands, combat, damage, life,
        /// cards moving; quiet, with an icon per kind; turns as gold separators) and notices. New lines are appended;
        /// it is redrawn only after an undo. Lines about a card preview it on hover.
        /// </summary>
        void RefreshHistory()
        {
            if (session.HistoryVersion == lastHistoryCount && session.HistoryResets == historyResets) return;
            bool follow = !historyPanel.gameObject.activeSelf || historyScroll.verticalNormalizedPosition <= 0.03f
                || historyContent.rect.height <= ((RectTransform)historyContent.parent).rect.height;
            int added = session.HistoryVersion - lastHistoryCount;
            bool redraw = session.HistoryResets != historyResets || lastHistoryCount < 0 || added > session.History.Count;
            lastHistoryCount = session.HistoryVersion;
            historyResets = session.HistoryResets;
            if (redraw) { Ui.Clear(historyContent); added = session.History.Count; }
            foreach (var h in session.History.Skip(System.Math.Max(0, session.History.Count - System.Math.Min(added, 120))))
                HistoryLine(h);
            for (int i = 0; i < historyContent.childCount - 120; i++) Object.Destroy(historyContent.GetChild(i).gameObject);
            Canvas.ForceUpdateCanvases();
            if (follow || redraw) historyScroll.verticalNormalizedPosition = 0;
        }

        void HistoryLine(HistoryEntry h)
        {
            string text;
            string clean = System.Text.RegularExpressions.Regex.Replace(ShortNames(h.Text ?? ""), @" \(\d+\)", "")
                .Replace("was put into Graveyard from Battlefield.", "went to the graveyard.")
                .Replace("was put into Battlefield from Hand.", "entered the battlefield.");
            if (h.Kind == "STACK_RESOLVE")
            {
                string targets = StackText.TargetsNote(clean);
                clean = StackText.Clean(clean) + (string.IsNullOrEmpty(targets) ? "" : "\n" + targets);
                if (h.Card != null && !clean.StartsWith(h.Card.name)) clean = "<b>" + h.Card.name + "</b>  " + clean;
            }
            if (h.Player != null)
                text = "<color=" + (h.Mine ? "#5B8DEF" : "#8A93A6") + ">" + Short(h.Player) + "</color>  <b>" + Icons.Symbols(clean) + "</b>";
            else if (h.Kind == "TURN")
                text = "<color=#6FDCA8><size=12><cspace=2>" + ShortNames(h.Text).ToUpperInvariant() + "</cspace></size></color>";
            else if (h.Kind != null)
            {
                string color = h.Kind == "DAMAGE" ? "#FF9885" : h.Kind == "LIFE" ? "#77E6B4" : "#92C2F9";
                string kind = h.Kind == "STACK_RESOLVE" ? "RESOLVED" : h.Kind.Replace('_', ' ');
                text = $"<color={color}><size=12><b>{Icons.Game(LogIcon(h.Kind))}  {kind}</b></size></color>\n{Icons.Symbols(ShortNames(MTGFabric.Game.LogText.Rewrite(h.Kind, clean, h.Card?.name)))}";
            }
            else text = clean;
            var t = Ui.Text(historyContent, text, 16, Theme.Text);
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

        string floatTriedFor = "";

        /// <summary>
        /// Floating mana pays first, as in Arena, when that takes no choice away (<see cref="FloatingMana.Pick"/>):
        /// one mana per step, through Forge's own pool action, which refuses what doesn't fit. Before, floating mana
        /// sat in a small button under your portrait that was easy to miss, so spells tapped fresh lands or seemed
        /// unpayable. Ambiguous spends stay with the player (the pool's chips).
        /// </summary>
        void SpendFloatingMana()
        {
            var me = session.Me;
            string msg = session.Prompt?.message ?? "";
            int at = msg.IndexOf("Pay Mana Cost:", System.StringComparison.Ordinal);
            if (me == null || at < 0 || me.manaPool.Count == 0 || !session.IsConnected || session.GameOver != null) return;
            if (session.Prompt.playerId >= 0 && !session.MyPlayerIds.Contains(session.Prompt.playerId)) return;
            string cost = msg.Substring(at);
            // Try each pool colour once per (cost, pool) situation: a refusal changes nothing, so it is not repeated.
            string situation = cost + "|" + string.Join(",", me.manaPool.Select(kv => kv.Key + kv.Value));
            if (situation == floatTriedFor) return;
            string pick = FloatingMana.Pick(cost, me.manaPool);
            floatTriedFor = situation;
            if (pick != null) session.UseMana(pick);
        }

        // The instruction panel (every prompt): sizes, look and where it was put (PlacePrompt).
        const float PromptPad = 14, PromptPadY = 9, PromptArt = 46, PromptMaxWidth = 600, PromptMaxText = 104, DockedPromptText = 180;
        /// <summary>The question grows up into what the column has free (the stack keeps its place), so it is read whole.</summary>
        float PromptRoom => Mathf.Max(DockedPromptText, root.rect.height - RailTop - FeedBottom - 40 -
            (spotlight.gameObject.activeSelf ? spotHeight + (stackBox.gameObject.activeSelf ? 112 : 8) : 0));
        // The fallback line (no slot shows every legal target): text only, beside the phase strip.
        // The action keeps its normal size and the gold accent; the line is as tall as the phase strip beside it.
        const float PromptCompactType = 22, PromptCompactPad = 10, PromptCompactPadY = 3, PromptCompactInset = 15;
        string promptMain = "", promptSub = "", promptMana = "", promptHover = "", promptFull = "", promptCompactText = "";
        Vector2 promptFullSize, promptCompactSize;
        bool promptShowArt, promptCompact, promptFullClipped, promptCompactClipped;
        static readonly Color PromptFace = new Color(0.053f, 0.06f, 0.056f, 0.96f);
        readonly Vector3[] promptCorners = new Vector3[4];
        readonly List<Rect> promptHard = new List<Rect>(), promptSoft = new List<Rect>(), promptAvoid = new List<Rect>();
        Vector2 promptSize, promptViewport;
        Rect? promptSlot;
        string promptSlotKey;
        bool promptDirty;

        void RefreshPrompt()
        {
            var p = session.Prompt;
            string text = p?.message ?? "";
            if (session.Me != null && session.Me.lost && session.GameOver == null) text = "You're out. Spectating the remaining players.";
            // A new question ("Do you want to pay 1 life?") must not sit behind the preview of the card just clicked.
            if (text != lastPromptMessage && text.Length > 0 && !text.StartsWith("Priority:") && !text.StartsWith("Waiting for"))
                preview.Hide();
            lastPromptMessage = text;
            if (text.StartsWith("Priority:") || text.StartsWith("Waiting for")) text = ""; // status, not an instruction
            // Declaring attackers / blockers: a short line on the seam, between the two sides (ShowStep).
            bool attacking = (p?.message ?? "").StartsWith("Select creatures to attack");
            bool blocking = (p?.message ?? "").StartsWith("Select creatures to block");
            if (attacking || blocking) text = "";
            if (blocking && pendingBlocker >= 0)
            {
                var held = session.FindCard(pendingBlocker);
                if (held != null && held.blockCapacity > 1)
                    text = "Choose an attacker to block or select an assigned attacker to remove that block";
            }
            // The question is still the last one heard when the blows are already falling.
            bool over = session.GameOver != null || IsDamageStep(session.State?.phase) || session.State?.phase == "COMBAT_END" || Anim.Now < swingingUntil;
            // Answered: the fight has moved on, only Forge's next question is not here yet. Its button goes quiet.
            bool answered = attacking && (over || session.State?.phase == "COMBAT_DECLARE_BLOCKERS") || blocking && over;
            ShowStep(over || answered ? null : attacking ? session.State?.combat.Count > 0 ? "" : "Choose attackers"
                : blocking ? pendingBlocker >= 0 ? "Who does it block?" : MyBlockers().Count > 0 ? "" : "Choose blockers" : null);

            // The commander rule's long question ("Apply replacement effect of X to X? If a commander would be put into
            // its owner's graveyard or exile..."): one plain line.
            if (text.StartsWith("Apply replacement effect") && text.IndexOf("command zone", System.StringComparison.OrdinalIgnoreCase) >= 0)
                text = QuestionText.Describe(text).Title;
            text = text.Replace("card(s)", "cards");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\b1 cards\b", "1 card"); // Forge: "Select 1 cards"
            // The Pay 2 life button says it: Forge's "click on your life total" sentence goes.
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\s*Click on your life total[^.]*\.", "");
            // Forge's prompts are "Card - what it does\n\nInstruction": the card is on screen, the instruction is the prompt.
            string sourceName = p?.sourceName;
            if (string.IsNullOrEmpty(sourceName) && p?.cardId != null)
                sourceName = session.FindCard(p.cardId.Value)?.name ??
                    session.State?.stack.FirstOrDefault(i => i.sourceCardId == p.cardId.Value)?.source?.name;
            if (string.IsNullOrEmpty(sourceName) && session.State?.stack.FirstOrDefault() is StackItemState resolving && resolving.resolving)
                sourceName = resolving.source?.name;
            (text, sourceName) = PromptText.Banner(text, sourceName);
            string actor = p == null || p.playerId < 0 ? null : session.MyPlayerIds.Contains(p.playerId)
                ? "You" : Short(session.FindPlayer(p.playerId)?.name ?? "");
            // The action first, large and bright; whose it is and what it comes from under it, small and dim.
            var sub = new List<string>();
            if (!string.IsNullOrWhiteSpace(sourceName) && text.IndexOf(sourceName, System.StringComparison.OrdinalIgnoreCase) < 0)
                sub.Add(string.IsNullOrEmpty(actor) ? sourceName : sourceName + "  \u00b7  " + actor);
            if (session.GameOver != null)
                text = session.GameOver.draw ? "Game over: draw." : $"Game over: {session.GameOver.winner} won after {session.GameOver.turns} turns.";
            else if (text.Length > 0 && session.Selection.max > 1)
            {
                var sel = session.Selection; // how many, in words (nothing for the usual "exactly one")
                string count = sel.min == sel.max ? $"choose {sel.max}" : sel.min == 0 ? $"up to {sel.max}" : $"{sel.min} to {sel.max}";
                sub.Add($"<color=#6FDCA8><b>{sel.chosenIds.Count} chosen</b></color>  \u00b7  {count}");
            }
            promptMain = text;
            promptSub = text.Length > 0 ? string.Join("\n", sub) : ""; // the count on its own line
            promptMana = text.Length > 0 && p?.payingMana == true && session.Me?.manaPool.Count > 0
                ? "Spend floating mana below your portrait or select a source" : "";
            text = text.Length > 0 ? Icons.Symbols(text) + PromptTail() : "";
            promptHover = text;
            promptBanner.gameObject.SetActive(text.Length > 0 && session.GameOver == null && !Decision() &&
                session.PendingRequest == null && !requestDialog.IsOpen && !picker.gameObject.activeSelf);
            // Waiting on you: a real instruction (not a priority stop or "Waiting for..."), or declaring attackers / blocks.
            string asked = p?.message ?? "";
            bool forMe = session.IsConnected && session.GameOver == null && session.Me?.lost != true
                && (session.Buttons.ok.enabled || session.Buttons.cancel.enabled || session.Selection.max > 0);
            awaitingMe = forMe && asked.Length > 0 && !asked.StartsWith("Priority:") && !asked.StartsWith("Waiting for");
            promptText.color = awaitingMe ? Color.white : Theme.Text;
            // A new instruction drops in with a small bounce, so it is noticed even at the edge of your view.
            if (awaitingMe && promptBanner.gameObject.activeSelf && text != lastBannerText) { Juice.Punch(promptBanner, 0.04f); Sfx.Play("open"); }
            lastBannerText = promptBanner.gameObject.activeSelf ? text : "";
            promptBanner.SetSiblingIndex(spotlightHolder.GetSiblingIndex()); // above the board, below popups
            CardState source = p?.cardId == null ? null : session.FindCard(p.cardId.Value)
                ?? session.State?.stack.FirstOrDefault(i => i.sourceCardId == p.cardId.Value)?.source;
            // A spell being cast is in no zone the state lists yet: fall back to the name the banner already shows.
            string artName = source != null ? (source.faceDown ? null : source.name) : sourceName;
            // Every question shows who is asking, also while the same card stands large above it.
            bool showArt = awaitingMe && !string.IsNullOrEmpty(artName);
            promptShowArt = showArt;
            MeasurePrompt();
            ApplyPromptLayout(promptCompact);
            string artPrinting = source?.Printing;
            string artKey = showArt ? artName + "|" + artPrinting : null;
            if (artKey != promptArtKey)
            {
                promptArtKey = artKey;
                promptArt.texture = null;
                promptArt.enabled = false;
                if (artKey != null)
                    CardImages.Instance.Get(artName, artPrinting, tex =>
                    {
                        if (promptArt == null || promptArtKey != artKey) return; // the question changed meanwhile
                        promptArt.texture = tex;
                        promptArt.enabled = tex != null;
                    }, art: true);
            }
            PlacePrompt();

            SpendFloatingMana();
            var b = session.Buttons;
            bool live = session.IsConnected && session.GameOver == null && !requestDialog.IsOpen && session.Me?.lost != true;
            // A yes/no question uses the same action dock as an ordinary prompt.
            var question = live && ForgeQuestion() ? CurrentQuestion(out _) : null;
            Ui.SetLabel(okButton, question != null ? Icons.Symbols(question.Yes) : answered ? "OK" : ContextLabel(p?.message ?? "", b.ok.label));
            okButton.interactable = live && b.ok.enabled && !answered;
            // A routine pass remains a full-size, enabled action, but only a real response lights up the dock.
            // A docked question is answered here: its yes is the lit action.
            bool gold = question != null || !answered && okButton.interactable && (!QuietCommanderActions || awaitingMe ||
                (asked.StartsWith("Priority:") && (session.State?.stack.Count > 0 || !AnythingToPlay()))); // nothing left to do: Pass is the way on
            if (goldActionPaint != gold)
            {
                goldActionPaint = gold;
                Ui.TableAction(okButton, gold); // reuse the original face and label, without touching its action
                if (!gold)
                {
                    var colors = okButton.colors;
                    colors.selectedColor = new Color(0.63f, 0.90f, 1f);
                    okButton.colors = colors;
                }
            }
            primaryActionLabel.color = gold ? Flat.OnJade : okButton.interactable ? Flat.Ivory : new Color(Theme.TextDim.r, Theme.TextDim.g, Theme.TextDim.b, .5f);
            FitPrimaryActionLabel();
            okGlow.enabled = gold;
            okGlow.gameObject.SetActive(okButton.interactable);
            okGlow.color = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.85f);
            if (endTurnAsk != null && (session.State?.turn != passTurnNumber || !b.cancel.enabled ||
                !string.Equals(b.cancel.label?.Trim(), "End Turn", System.StringComparison.OrdinalIgnoreCase)))
            {
                Object.Destroy(endTurnAsk.gameObject);
                endTurnAsk = null;
            }
            if (DeclaringBlocks)
            {
                Ui.SetLabel(cancelButton, "Take back");
                cancelButton.interactable = live && !answered && (MyBlockers().Count > 0 || pendingBlocker >= 0);
            }
            else
            {
                Ui.SetLabel(cancelButton, question != null ? Icons.Symbols(question.No) : SecondLabel(b.cancel.label));
                cancelButton.interactable = live && b.cancel.enabled && !answered;
            }
            // Nothing to take back or refuse (a forced choice, someone else's move): no button that looks like a way out.
            Ui.GetOrAdd<CanvasGroup>(cancelButton.gameObject).alpha = cancelButton.interactable ? 1 : 0;
            payLifeButton.gameObject.SetActive(live && CanPayLife());

            var st = session.State;
            bool priority = (p?.message ?? "").StartsWith("Priority:") && b.ok.enabled;
            resolveAllButton.gameObject.SetActive(live && priority && st != null && st.stack.Count >= 2);
            RefreshPriorityFinish(priority, gold, b.cancel.label);
            // A binary decision has two equally legible answers. Keep the normal pass/turn
            // typography and shortcut semantics when the decision closes.
            bool binary = question != null;
            secondaryActionLabel.enableAutoSizing = binary;
            if (binary)
            {
                secondaryActionLabel.fontSizeMin = 16;
                secondaryActionLabel.fontSizeMax = 23;
                secondaryActionLabel.characterSpacing = 0;
                Ui.Stretch(secondaryActionLabel.rectTransform, 10, 3, 10, 3);
            }
            else if (wasBinary)
            {
                PaintPriorityPair(okButton.GetComponent<Image>(), secondaryActionLabel, brushedPass, fittedTurnCopy != null);
            }
            wasBinary = binary;
            bool docked = binary || promptBanner.gameObject.activeSelf;
            float secondHeight = binary ? 64 : docked ? 52 : TurnButtonHeight;
            cancelButton.GetComponent<LayoutElement>().preferredHeight = secondHeight;
            float height = 68 + 8 + secondHeight + (resolveAllButton.gameObject.activeSelf ? 44 : 0)
                + (payLifeButton.gameObject.activeSelf ? 48 : 0);
            // Keep both keys immediately beneath the prompt, inside the gutter beside the commander.
            actionDock.localScale = Vector3.one * (docked ? 1 : ActionScale);
            actionDock.sizeDelta = new Vector2(docked ? CommandRight - 28 : ActionWidth, height);
            actionDock.anchoredPosition = new Vector2(docked ? -16 : -24,
                docked ? Mathf.Max(12, root.rect.height * HandTop - height) : 26);
            string y = st?.yield;
            yieldPill.gameObject.SetActive(live && y != null);
            if (y != null)
            {
                bool myTurn = st != null && session.Me != null && st.activePlayerId == session.Me.id;
                yieldPillText.text = Icons.Game(Icons.Hourglass) + "  " + (y == "turn" ? (myTurn ? "Ending your turn" : "Passing this turn")
                    : y == "stack" ? "Passing priority on the stack" : "Passing to your stop") + "   <color=#8A93A6>×</color>";
            }
        }

        /// <summary>Something of mine is lit as playable: a card in hand, a permanent's ability, my commander.</summary>
        bool AnythingToPlay()
        {
            var me = session.Me;
            return me != null && new[] { me.hand, me.battlefield, me.command, me.graveyard, me.exile }
                .Any(zone => zone.Any(c => session.HighlightFor(c.id) == CardHighlight.Playable));
        }

        bool wasBinary;
        const float NormalTurnType = 16, LargerTurnType = 22, TurnButtonHeight = 40;

        void SyncDecisionLayers()
        {
            bool request = requestDialog.IsOpen;
            bool modal = request || picker.gameObject.activeSelf ||
                (decision != null && decision.gameObject.activeSelf && dockedQuestion == null);
            var shown = picker.gameObject.activeSelf ? picker : request ? requestDialog.Root : null;
            bool twice = shown != null && shown.Find("About") != null;
            if (spotlightSeeThrough.Hidden != twice)
            {
                spotlightSeeThrough.Hidden = twice;
                // A spell still settling draws on its own terms: it goes with the rest.
                foreach (var g in spotlightHolder.GetComponentsInChildren<CanvasGroup>(true)) if (twice) g.ignoreParentGroups = false;
                if (castingHolder != null) castingHolder.GetComponent<CanvasGroup>().alpha = twice ? 0 : 1;
            }
            if (actionDock.gameObject.activeSelf == modal) actionDock.gameObject.SetActive(!modal);
            if (modal && promptBanner.gameObject.activeSelf) promptBanner.gameObject.SetActive(false);
            // The news lane is on a higher canvas for ordinary play. Keep its timers running
            // behind modal choices, without covering selectable cards or swallowing clicks.
            if (newsGroup == null) return;
            newsGroup.alpha = modal || PageOpen || (help != null && help.IsOpen) ? 0 : 1;
            if (!modal && toasts.childCount > 0) LayoutNews();
        }

        void LayoutNews()
        {
            Rect lane = PromptReserve();
            toasts.anchoredPosition = lane.min - root.rect.min;
            toasts.sizeDelta = new Vector2(Mathf.Max(0, lane.width), Mathf.Max(28, lane.height));
        }
        bool brushedPass;
        string fittedTurnCopy;

        // Only a live priority stop gets the pair. The smaller key is also Cancel, Undo, Mulligan,
        // Clear blocks, etc.; only Forge's actual turn shortcut may borrow the larger setting.
        static (bool brushed, bool turn) PriorityFinish(bool focus, bool priority, bool gold,
            bool okEnabled, bool cancelEnabled, string command)
        {
            if (!focus || !priority || !okEnabled) return default;
            return (!gold, cancelEnabled && string.Equals(command?.Trim(), "End Turn", System.StringComparison.OrdinalIgnoreCase));
        }

        void RefreshPriorityFinish(bool priority, bool gold, string command)
        {
            var (brushed, turn) = PriorityFinish(QuietCommanderActions, priority, gold,
                okButton.IsInteractable(), cancelButton.IsInteractable(), command);
            string copy = turn ? secondaryActionLabel.text : null;
            if (brushedPass == brushed && fittedTurnCopy == copy) return;
            brushedPass = brushed;
            fittedTurnCopy = copy;
            PaintPriorityPair(okButton.GetComponent<Image>(), secondaryActionLabel, brushed, turn);
        }

        static void PaintPriorityPair(Image primary, TextMeshProUGUI secondary, bool brushed, bool turn)
        {
            // A matte panel inside the routine Pass key, behind the lettering. Leave the decision
            // gold, selected/disabled tints, hover, press feedback and both hit rectangles alone.
            if (brushed)
            {
                var grain = CommanderUiMaterial.Apply(primary, inset: 9);
                if (grain != null) grain.color = new Color(1, 1, 1, 0.10f);
            }
            else CommanderUiMaterial.Clear(primary);

            if (turn)
            {
                // Alegreya Sans at natural pair spacing. Check the complete local or remote wording
                // before using the wider insets; the fixed-height slot can be measured before layout.
                secondary.fontSize = LargerTurnType;
                secondary.characterSpacing = 0;
                var ink = secondary.GetPreferredValues(secondary.text, 8192, 8192);
                if (ink.x > 0 && ink.y > 0 && ink.x + 36 <= ActionWidth && ink.y + 12 <= TurnButtonHeight)
                {
                    Ui.Stretch(secondary.rectTransform, 14, 4, 14, 6);
                    return;
                }
            }
            secondary.fontSize = NormalTurnType;
            secondary.characterSpacing = 1;
            Ui.Stretch(secondary.rectTransform, 6, 2, 6, 2);
        }

        const float NormalActionType = 25, LargerActionType = 29;
        static readonly char[] ActionLabelBreaks = { '\r', '\n', '\t', '\v', '\f', '\u0085', '\u2028', '\u2029', '\\' };
        Vector2 fittedActionBounds;
        string fittedActionCopy;
        FontStyles fittedActionStyle;

        void FitPrimaryActionLabel()
        {
            var label = primaryActionLabel;
            if (!QuietCommanderActions || !okButton.IsInteractable())
            {
                label.fontSizeMax = NormalActionType;
                fittedActionCopy = null;
                return;
            }

            string copy = label.text;
            Vector2 bounds = label.rectTransform.rect.size; // already inset on both axes
            if (copy == fittedActionCopy && bounds == fittedActionBounds && label.fontStyle == fittedActionStyle) return;
            fittedActionCopy = copy;
            fittedActionBounds = bounds;
            fittedActionStyle = label.fontStyle;

            // Measure the original copy, unwrapped at the candidate size, with the face actually in use.
            label.fontSizeMax = NormalActionType;
            if (string.IsNullOrEmpty(copy) || copy.IndexOfAny(ActionLabelBreaks) >= 0 ||
                copy.IndexOf("<br", System.StringComparison.OrdinalIgnoreCase) >= 0) return;
            label.fontSizeMax = LargerActionType;
            var ink = label.GetPreferredValues(copy, 8192, 8192);
            if (!(ink.x > 0 && ink.y > 0 && ink.x + 8 <= bounds.x && ink.y + 4 <= bounds.y))
                label.fontSizeMax = NormalActionType;
        }

        /// <summary>
        /// Puts the instruction panel in the nearest free place to just under the phase strip (PromptPlacement): never
        /// over the phase strip, the hand, the stack and its spotlight or a button, and over no legal target when any
        /// place allows it. The same prompt keeps its place while that stays clear, so it doesn't wander.
        /// </summary>
        void PlacePrompt()
        {
            promptDirty = false;
            if (!promptBanner.gameObject.activeSelf) { promptSlot = null; if (stackBox.gameObject.activeSelf) LayoutStackRail(); return; }
            Rect view = root.rect;
            if (view.size != promptViewport) { promptViewport = view.size; MeasurePrompt(); }
            if (promptCompact) ApplyPromptLayout(false);
            // DECISION COLUMN: the instruction is docked in the rail, right over the action buttons that answer it.
            // The rail is kept free of boards, so it never covers a card, a target or the phase strip, and it never
            // moves around: no placement search and no compact fallback any more.
            var slot = new Rect(view.xMax - 12 - RailWidth, view.yMin + FeedBottom, promptFullSize.x, promptFullSize.y);
            promptSlotKey = promptFull + "|" + promptFullSize;
            promptSlot = slot;
            promptBanner.anchoredPosition = slot.min - view.min;
            if (stackBox.gameObject.activeSelf) LayoutStackRail();
        }

        /// <summary>Beside the phase strip, as tall as it (the boards stop short of the seam on both sides), up to the stack rail.</summary>
        Rect PromptReserve()
        {
            Rect view = root.rect, strip = Bounds(phaseStrip);
            return Rect.MinMaxRect(strip.xMax + PromptPlacement.Gap, strip.yMin,
                view.xMax - StackRail - PromptPlacement.Gap, strip.yMax);
        }

        // Whose it is and how many: smaller than the action, but bright enough to read at 720p.
        const string PromptSubStyle = "<size=18><color=#E6DECB>", PromptManaStyle = "<size=18><color=#C5BEB1>";
        // A shortened instruction says where the rest is (the whole text is the panel's hover tooltip).
        const string PromptMore = "\n<size=17><color=#89E5C0>hover for full text</color></size>";

        string PromptTail() =>
            (promptSub.Length > 0 ? "\n" + PromptSubStyle + promptSub + "</color></size>" : "") +
            (promptMana.Length > 0 ? "\n" + PromptManaStyle + promptMana + "</color></size>" : "");

        /// <summary>
        /// Both forms of the instruction. The panel: sized to its words up to a readable measure, then wrapped. The
        /// fallback line: text only, at most two lines (the action, then whose it is and how many), as wide as the
        /// space kept for it. Either way only the action is shortened (whole on hover), never the counts under it.
        /// </summary>
        void MeasurePrompt()
        {
            promptFullClipped = promptCompactClipped = false;
            promptFull = promptCompactText = "";
            promptFullSize = promptCompactSize = new Vector2(200, 40);
            if (promptMain.Length == 0) return;
            float inset = promptShowArt ? PromptPad + PromptArt + 12 : PromptPad + (awaitingMe ? 4 : 0);
            promptText.fontSize = awaitingMe ? 22 : 17;
            string tail = PromptTail();
            // Docked in the decision column: always the column's width, wrapped, the action shortened only past
            // PromptRoom (the whole text on hover).
            float width = RailWidth;
            float room = width - inset - PromptPad;
            promptFull = FitPrompt(tail, room, PromptRoom, out promptFullClipped);
            float textHeight = promptText.GetPreferredValues(promptFull, room, 0).y;
            promptFullSize = new Vector2(width, Mathf.Max(promptShowArt ? PromptArt + 16 : 0,
                Mathf.Ceil(Mathf.Min(PromptRoom, textHeight)) + PromptPadY * 2 + 4));

            promptText.fontSize = PromptCompactType;
            string line2 = promptSub.Length > 0 && promptMana.Length > 0 ? promptSub + "  \u00b7  " + promptMana : promptSub + promptMana;
            string compactTail = line2.Length > 0 ? "\n" + PromptSubStyle + line2 + "</color></size>" : "";
            Rect reserve = PromptReserve();
            float space = Mathf.Max(160, reserve.width);
            float lines = Mathf.Max(promptText.GetPreferredValues("Ag", 9999, 0).y, reserve.height - PromptCompactPadY * 2);
            float cwidth = Mathf.Min(space, Mathf.Ceil(promptText.GetPreferredValues(Icons.Symbols(promptMain) + compactTail, 9999, 0).x)
                + PromptCompactInset + PromptCompactPad + 2);
            float croom = cwidth - PromptCompactInset - PromptCompactPad;
            promptCompactText = FitPrompt(compactTail, croom, lines, out promptCompactClipped);
            promptCompactSize = new Vector2(cwidth, Mathf.Ceil(Mathf.Min(lines,
                promptText.GetPreferredValues(promptCompactText, croom, 0).y)) + PromptCompactPadY * 2);
        }

        /// <summary>The action, shortened at a word (with "…") until it and <paramref name="tail"/> fit.</summary>
        string FitPrompt(string tail, float room, float maxHeight, out bool clipped)
        {
            string whole = Icons.Symbols(promptMain) + tail;
            clipped = promptText.GetPreferredValues(whole, room, 0).y > maxHeight;
            if (!clipped) return whole;
            int lo = 0, hi = promptMain.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (promptText.GetPreferredValues(Shorten(promptMain, mid) + PromptMore + tail, room, 0).y <= maxHeight) lo = mid;
                else hi = mid - 1;
            }
            return Shorten(promptMain, lo) + PromptMore + tail;
        }

        static string Shorten(string text, int length)
        {
            int word = length > 0 ? text.LastIndexOf(' ', length - 1) : -1;
            if (word > length / 2) length = word;
            return Icons.Symbols(text.Substring(0, length).TrimEnd(' ', ',', ';', ':', '.', '-')) + "\u2026";
        }

        /// <summary>Shows the panel (art, accent, edge) or the fallback line (text on a soft dark backing).</summary>
        void ApplyPromptLayout(bool compact)
        {
            promptCompact = compact;
            bool art = promptShowArt && !compact;
            float inset = compact ? PromptCompactInset : art ? PromptPad + PromptArt + 12 : PromptPad + (awaitingMe ? 4 : 0);
            float padX = compact ? PromptCompactPad : PromptPad, padY = compact ? PromptCompactPadY : PromptPadY;
            promptText.fontSize = compact ? PromptCompactType : awaitingMe ? 22 : 17;
            promptText.rectTransform.offsetMin = new Vector2(inset, padY);
            promptText.rectTransform.offsetMax = new Vector2(-padX, -padY);
            promptText.text = compact ? promptCompactText : promptFull;
            promptSize = compact ? promptCompactSize : promptFullSize;
            promptBanner.sizeDelta = promptSize;
            promptStripe.enabled = awaitingMe;
            promptStripe.color = eclipse ? EclipseEmerald : Theme.Gold; // ECLIPSE: obsidian plate, emerald accent
            promptArt.transform.parent.gameObject.SetActive(art);
            bannerEdge.enabled = false; // flat: no outline rim
            var surface = promptBanner.GetComponent<Image>();
            var plate = eclipse ? EclipseInk : PromptFace;
            surface.color = new Color(plate.r, plate.g, plate.b, compact ? 0.78f : awaitingMe ? plate.a : 0.84f);
            if (eclipse) // the same stone as the buttons under it; the jade line lies inside its lip
            {
                Inlay.On(surface, Inlay.Floor, 5, 3);
                promptStripe.rectTransform.offsetMin = new Vector2(4, -6);
                promptStripe.rectTransform.offsetMax = new Vector2(-4, -4);
            }
            // It takes no clicks (what's under it stays playable), unless it was shortened: then it shows it all on hover.
            bool clipped = compact ? promptCompactClipped : promptFullClipped;
            surface.raycastTarget = clipped;
            if (clipped) Tooltip.Attach(surface, promptHover);
            else if (surface.TryGetComponent<Tooltip>(out var tip)) tip.Text = "";
        }

        /// <summary>Just under the phase strip, centred on the battlefields (the stack rail is on the right).</summary>
        Vector2 PromptHome(Rect view) => new Vector2(view.center.x - StackRail / 2,
            view.yMin + view.height * SeamY - phaseStrip.rect.height / 2 - PromptPlacement.Gap);

        /// <summary>
        /// What a prompt or question must leave visible, in the table's units. Hard: the phase strip and turn badge,
        /// the hand, the stack rail with the pile and spotlight, and the buttons. Soft: the legal targets.
        /// </summary>
        void ProtectedZones(List<Rect> hard, List<Rect> soft, bool targets)
        {
            hard.Clear();
            soft.Clear();
            Rect view = root.rect;
            AddZone(hard, phaseStrip);
            AddZone(hard, turnBadge.rectTransform);
            AddZone(hard, fullControlTag.rectTransform, fullControlTag.text.Length > 0);
            AddZone(hard, handArea);
            AddZone(hard, actionDock);
            AddZone(hard, yieldPill);
            AddZone(hard, endTurnAsk);
            foreach (var corner in cornerButtons) AddZone(hard, corner);
            // The stack's pile and spotlight come and go with the stack: their rail stays free either way.
            hard.Add(Rect.MinMaxRect(view.xMax - StackRail, view.yMin, view.xMax, view.yMax));
            AddZone(hard, stackBox);
            AddZone(hard, spotlightHolder, spotlight.gameObject.activeSelf);
            if (!targets) return;
            var sel = session.Selection;
            foreach (int id in sel.selectableCardIds) AddZone(soft, VisibleAnchor(id)); // a paged card: its paging button
            foreach (int id in sel.selectablePlayerIds) AddZone(soft, Get(playerAnchors, id));
            foreach (int id in sel.selectableStackIds) AddZone(soft, Get(stackAnchors, id));
        }

        /// <summary>Everything else on the table worth not covering when there is room: cards, portraits, piles.</summary>
        void OtherCards(List<Rect> zones)
        {
            zones.Clear();
            foreach (var card in cardAnchors.Values) AddZone(zones, VisibleAnchor(card));
            foreach (var portrait in playerAnchors.Values) AddZone(zones, portrait);
            foreach (var zone in zoneAnchors.Values) AddZone(zones, zone);
        }

        void AddZone(List<Rect> zones, RectTransform item, bool shown = true)
        {
            if (!shown || item == null || !item.gameObject.activeInHierarchy) return;
            zones.Add(Bounds(item));
        }

        /// <summary>Where <paramref name="item"/> is, in the table's units.</summary>
        Rect Bounds(RectTransform item)
        {
            item.GetWorldCorners(promptCorners);
            Vector2 low = root.InverseTransformPoint(promptCorners[0]), high = low;
            for (int i = 1; i < promptCorners.Length; i++)
            {
                Vector2 corner = root.InverseTransformPoint(promptCorners[i]);
                low = Vector2.Min(low, corner);
                high = Vector2.Max(high, corner);
            }
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        RectTransform endTurnAsk;

        /// <summary>"End turn" sits where Cancel was a moment ago: a popup asks before it passes the whole turn.</summary>
        int passTurnNumber;
        void AskEndTurn()
        {
            if (endTurnAsk != null) return;
            passTurnNumber = session.State?.turn ?? -1;
            bool mine = session.State != null && session.Me != null && session.State.activePlayerId == session.Me.id;
            var dim = Ui.Panel(root, "End Turn?", new Color(0, 0, 0, 0.55f));
            endTurnAsk = Stage.Layer(Ui.Stretch(dim.rectTransform), 85);
            Ui.Clickable(dim.gameObject, CloseEndTurn); // a click outside: no
            // Keep the original outside-click cancellation and layer. Only the inner presentation is shared.
            var row = PopupQuestionSheet.Create(endTurnAsk, mine ? "Pass to end step?" : "Pass the rest of this turn?", "", null, null);
            var box = row.GetComponentInParent<PopupQuestionSheet>();
            var no = Ui.Button(row, "Keep playing", CloseEndTurn, 22, "End turn: no");
            var yes = Ui.Button(row, mine ? "End turn" : "Pass", () => { CloseEndTurn(); session.PressCancel(); }, 22, "End turn: yes");
            Stage.Answer(no, false);
            Stage.Answer(yes, true);
            Juice.Appear(box.gameObject, 0.96f);
            Sfx.Play("open");
        }

        void CloseEndTurn()
        {
            if (endTurnAsk == null) return;
            endTurnAsk.gameObject.SetActive(false);
            Object.Destroy(endTurnAsk.gameObject);
            endTurnAsk = null;
        }

        /// <summary>Forge is taking a payment that can use life (Phyrexian mana): its prompt says so.</summary>
        bool CanPayLife()
        {
            string m = session.Prompt?.message ?? "";
            return m.IndexOf("life total to pay life", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// The small button's label. Forge calls its pass-until-the-turn-ends "End Turn" on every turn, but on someone
        /// else's turn nothing ends: you just stop acting for the rest of it (still stopping if they act at you).
        /// </summary>
        string SecondLabel(string forgeLabel)
        {
            if (string.IsNullOrEmpty(forgeLabel)) return "Cancel";
            if (forgeLabel == "Alpha Strike") return Icons.Game(Icons.Sword) + "  All attack";
            if (forgeLabel == "Call Back") return "Take back"; // Forge: take back every declared attacker
            if (string.Equals(forgeLabel.Trim(), "End Turn", System.StringComparison.OrdinalIgnoreCase))
            {
                bool mine = session.State != null && session.Me != null && session.State.activePlayerId == session.Me.id;
                return StackText.ActionLabel(forgeLabel, mine);
            }
            return forgeLabel;
        }

        /// <summary>What comes after this click, small under the action.</summary>
        static string Next(string what) => "\n<size=58%>" + what + "</size>";

        /// <summary>Arena-style label for the main button, from what Forge is waiting for; Forge's label otherwise.</summary>
        string ContextLabel(string prompt, string forgeLabel)
        {
            var s = session.State;
            if (prompt.StartsWith("Priority:")) return s != null && s.stack.Count > 0 ? "Pass priority" : "Pass";
            if (s != null) forgeLabel = StackText.ActionLabel(forgeLabel, s.activePlayerId == session.Me?.id);
            if (prompt.StartsWith("Select creatures to attack"))
                return s != null && s.combat.Count > 0 ? "Attack with " + s.combat.Count + Next("then their blocks") : "No attacks" + Next("then main phase 2");
            if (prompt.StartsWith("Select creatures to block"))
                return (MyBlockers().Count > 0 ? "Block with " + MyBlockers().Count : "No blocks") + Next("then damage");
            if (forgeLabel == "Auto" || session.Prompt?.payingMana == true && forgeLabel == "OK") return "Pay"; // Forge's auto-payment: it pays (the gold-marked lands)
            if (forgeLabel == "OK" && session.Selection.max > 1) return "OK" + Next(session.Selection.chosenIds.Count + " chosen");
            return string.IsNullOrEmpty(forgeLabel) ? "OK" : forgeLabel;
        }

        void RefreshOpponents(StateMessage s)
        {
            var others = session.Opponents.Concat(session.Allies).ToList();
            foreach (int id in panels.Keys.Where(id => others.All(p => p.id != id)).ToList())
            {
                var rows = panels[id].Rows;
                foreach (var band in new[] { rows.Front, rows.Lands, rows.Other, rows.Walkers })
                    boardBands.Remove(band.Content);
                Object.Destroy(panels[id].Root.gameObject);
                panels.Remove(id);
            }
            bool viewDirty = false;
            foreach (var p in others)
                if (!panels.ContainsKey(p.id)) { panels[p.id] = CreatePanel(p.id); viewDirty = true; }
            string sides = string.Join(",", others.Select(x => (session.IsOpponent(x) ? "o" : "a") + x.id));
            if (sides != lastSides) { lastSides = sides; viewDirty = true; }
            if (viewDirty)
            {
                ApplyView();
                Canvas.ForceUpdateCanvases();
            }
            foreach (var p in others)
            {
                var panel = panels[p.id];
                if (view != BoardView.Windows) panel.Root.transform.SetAsLastSibling();
                bool targetable = !p.lost && session.Selection.selectablePlayerIds.Contains(p.id);
                panel.Root.color = Color.white; // their own playmat (CreatePanel); ECLIPSE: the Eclipse mat or their own art
                var cue = targetable ? Theme.Selectable : // one sign for everything that can be chosen: cards and players
                    s.activePlayerId == p.id && !p.lost ? Tokens.Main(UiState.ActiveTurn) : Color.clear;
                // ECLIPSE: a solid rim on the mat itself (active-turn gold: their turn; emerald: a legal target), not an
                // Outline, which a soft-edged or translucent mat would wash out. Other layouts keep the Outline.
                panel.Outline.effectColor = eclipse ? Color.clear : cue;
                PaintSeatRim(panel.Root.transform, eclipse ? cue : Color.clear);
                panel.Surface.ShowCuePerimeter(CommanderTableSurface.NeedsCuePerimeter(
                    p.lost, cue.a > 0, session.Selection.chosenPlayerIds.Contains(p.id)));
                var playerGroup = Ui.GetOrAdd<CanvasGroup>(panel.Root.gameObject);
                playerGroup.alpha = p.lost ? 0.35f : 1f;
                playerGroup.blocksRaycasts = !p.lost;
                var sw0 = MTGFabric.Game.Latency.Clock;
                // Rebuilt only when something it shows has changed: rebuilding every opponent's badge for every
                // message from Forge was most of a redraw, and the table fell seconds behind the game.
                if (!Unchanged(panel.Info, InfoKey(p, targetable)))
                {
                    Ui.Clear(panel.Info);
                    PlayerInfo(panel.Info, p, targetable);
                }
                else Reanchor(panel.Info, p.id);
                MTGFabric.Game.Latency.Section("  opp.PlayerInfo", sw0); sw0 = MTGFabric.Game.Latency.Clock;
                if (p.lost) playerAnchors.Remove(p.id);
                RefreshPiles(panel.Piles, p, OpponentPileScale);
                MTGFabric.Game.Latency.Section("  opp.Piles", sw0); sw0 = MTGFabric.Game.Latency.Clock;
                PlaceBadge(panel);
                MTGFabric.Game.Latency.Section("  opp.Badge", sw0); sw0 = MTGFabric.Game.Latency.Clock;
                // Arena's rows, mirrored: creatures in front (at the bottom of their mat, by the middle of the table);
                // behind them lands on the left, other permanents on the right; planeswalkers at the right end.
                // Allies sit beside you, so their rows run like yours (creatures on top).
                bool ally = !session.IsOpponent(p) && view == BoardView.Focus;
                // Opponents' cards as large as their mat allows (height-limited): readable without hovering.
                FillRows(panel.Rows, p, false, ally, (others.Count == 1 ? 2.2f : 1.9f) * TableScale);
                MTGFabric.Game.Latency.Section("  opp.FillRows", sw0); sw0 = MTGFabric.Game.Latency.Clock;
                RefreshHandBacks(panel, p);
                MTGFabric.Game.Latency.Section("  opp.HandBacks", sw0);
            }
        }

        // ------------------------------------------------------------------
        //  Views: the same boards arranged three ways
        // ------------------------------------------------------------------

        // Keep ephemeral visible decoration tied to THIS public player and mounted panel. A closed
        // socket can precede the next state redraw; never carry a remote preset through that gap.
        void UpdateRemoteSeatPaint()
        {
            if (panels.Count == 0) return;
            bool show = Preferences.ShowOpponentCosmetics;
            var players = session.State?.players;
            foreach (var entry in panels)
            {
                PlayerState current = null;
                if (show && players != null)
                    for (int i = 0; i < players.Count; i++)
                        if (players[i] != null && players[i].id == entry.Key) { current = players[i]; break; }
                var style = current == null ? null : session.OtherSeatCosmetics(current);
                entry.Value.Cosmetics.Apply(current, style);
            }
        }

        void UpdateHeroIcon() =>
            myHeroIcon?.Refresh(view, session.HasLivePublicSeatView, session.Hello, session.State,
                session.MyPlayerIds, Preferences.HeroIconProfile.Selected);

        void SetView(BoardView v)
        {
            view = v;
            ApplyView();
            Refresh();
            UpdateHistoryGrain();
            UpdateHeroIcon();
        }

        void ApplyView()
        {
            foreach (var kv in viewButtons) Craft.Chosen(kv.Value.GetComponent<Button>(), kv.Key == view);
            seatsLeft = null; // LayoutSides sets it
            foreach (var p in panels.Values) FloatingWindow.Unmake(p.Root.rectTransform);
            eclipse = view == BoardView.Focus;
            PlaceSeam();
            opponentsArea.gameObject.SetActive(view == BoardView.Focus);
            if (view != BoardView.Focus) Ui.Anchor(myBoard, 0, HandTop, 1, SeamY - 0.025f, 2); // undo Focus's side split
            tableViewport.gameObject.SetActive(view == BoardView.Table);
            windowsLayer.gameObject.SetActive(view == BoardView.Windows);
            Ui.Clear(viewTools);
            var ordered = panels.OrderBy(kv => kv.Key).Select(kv => kv.Value.Root.rectTransform).ToList();

            switch (view)
            {
                case BoardView.Focus:
                    LayoutSides();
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
                        FloatingWindow.Make(p.Root.rectTransform, p.Board);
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

        /// <summary>
        /// An opponent's badge: on the left of their area when it is wide (1 vs 1, or a wide window), so their cards get
        /// the full height; on top, centred, when areas are narrow (several opponents side by side) or in other views.
        /// </summary>
        /// <summary>
        /// Focus view: two sides of one table. Opponents across the top; you and your allies along the bottom.
        /// One or two allies flank you (one on your right, two on either side); three or more are docked in a
        /// column on the right so your own board keeps most of the room.
        /// </summary>
        void LayoutSides()
        {
            if (EclipseSeats(out var seats))
            {
                // ECLIPSE (Dan's choice, 2026-12-21): three equal mats in a straight row, in Forge's seat order, above
                // your full-width mat. The row's outer edges match yours; the stack rail stays clear on the right.
                myBoard.SetParent(centreArea, false);
                foreach (var rt in seats) rt.SetParent(centreArea, false);
                seatsLeft = seats[0];
                for (int i = 0; i < 3; i++)
                {
                    Ui.Anchor(seats[i], i / 3f, SeamY + 0.025f, (i + 1) / 3f, 1, 0);
                    // Equal widths: each gives up two thirds of a gap, split so every gap is the same.
                    seats[i].offsetMin = new Vector2(2 + i * EclipseGap / 3, 6); // clear of the phase strip
                    seats[i].offsetMax = new Vector2(-2 - (2 - i) * EclipseGap / 3, -4);
                }
                Ui.Anchor(myBoard, 0, HandTop, 1, SeamY - 0.025f, 2);
                myBoard.offsetMax = new Vector2(-2, -6); // clear of the phase strip
                opponentsArea.gameObject.SetActive(false);
                return;
            }
            var allyIds = new HashSet<int>(session.Allies.Select(p => p.id));
            foreach (var kv in panels.OrderBy(kv => kv.Key))
                if (!allyIds.Contains(kv.Key)) kv.Value.Root.rectTransform.SetParent(opponentsArea, false);
            opponentsArea.gameObject.SetActive(panels.Keys.Any(id => !allyIds.Contains(id)) || allyIds.Count == 0);

            var allies = panels.Where(kv => allyIds.Contains(kv.Key)).OrderBy(kv => kv.Key).Select(kv => kv.Value.Root.rectTransform).ToList();
            float bottom = HandTop, top = SeamY - 0.025f;
            myBoard.SetParent(centreArea, false);
            foreach (var rt in allies) rt.SetParent(centreArea, false);

            if (allies.Count == 0)
                Ui.Anchor(myBoard, 0, bottom, 1, top, 2);
            else if (allies.Count == 1)
            {
                Ui.Anchor(myBoard, 0, bottom, 0.66f, top, 2);
                Ui.Anchor(allies[0], 0.665f, bottom, 1, top, 4);
            }
            else if (allies.Count == 2)
            {
                Ui.Anchor(allies[0], 0, bottom, 0.25f, top, 4);
                Ui.Anchor(myBoard, 0.255f, bottom, 0.745f, top, 2);
                Ui.Anchor(allies[1], 0.75f, bottom, 1, top, 4);
            }
            else
            {
                // Docked: a narrow column of small boards on the right, top to bottom.
                Ui.Anchor(myBoard, 0, bottom, 0.76f, top, 2);
                float step = (top - bottom) / allies.Count;
                for (int i = 0; i < allies.Count; i++)
                    Ui.Anchor(allies[i], 0.765f, top - step * (i + 1), 1, top - step * i, 3);
            }
        }

        // ECLIPSE (docs/ui_review/eclipse): four-player Commander in the Focus view. Every seat keeps a visible mat.
        const float EclipseGap = 14, EclipseHeader = 104; // between the three opponent mats; their row of portrait and piles
        RectTransform seatsLeft; // the mat at the screen's corner (null: not three mats in a row)
        static readonly Color EclipseEmerald = new Color(0.2f, 0.82f, 0.48f), EclipseInk = new Color(0.025f, 0.03f, 0.03f, 0.97f),
            EclipseIvory = new Color(0.97f, 0.94f, 0.86f);
        bool eclipse;

        /// <summary>Four-player Commander, you and three opponents: their panels in Forge's seat order after you, left to right.</summary>
        bool EclipseSeats(out List<RectTransform> seats)
        {
            seats = null;
            var s = session.State;
            var me = session.Me;
            if (view != BoardView.Focus || me == null || s?.players == null || s.players.Count != 4 || panels.Count != 3 ||
                session.Allies.Any() || !UsesOrreryStyle(view, session.Hello?.gameType, s.players.Count)) return false;
            int at = s.players.FindIndex(p => p.id == me.id);
            if (at < 0) return false;
            seats = new List<RectTransform>();
            for (int i = 1; i < 4; i++)
            {
                if (!panels.TryGetValue(s.players[(at + i) % 4].id, out var panel)) return false;
                seats.Add(panel.Root.rectTransform);
            }
            return true;
        }

        /// <summary>ECLIPSE: your mat takes the same active-turn rim as an opponent's on your turn.</summary>
        void PaintMyMatRim(bool on)
        {
            var mat = myBoard.Find("Mat");
            if (mat != null) PaintSeatRim(mat, on ? Tokens.Main(UiState.ActiveTurn) : Color.clear);
        }

        /// <summary>The cue rim drawn on a seat's mat (first child: over the mat, under everything on it).</summary>
        static void PaintSeatRim(Transform mat, Color colour)
        {
            var rim = mat.Find("Seat Rim")?.GetComponent<Image>();
            if (rim == null)
            {
                if (colour.a <= 0) return;
                rim = Ui.Panel(mat, "Seat Rim", Color.clear, false);
                EdgeLight.On(rim, 1, 22, 2.5f);
                Ui.Stretch(rim.rectTransform, -22, -22, -22, -22);
                rim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            }
            rim.transform.SetSiblingIndex(mat.Find("Mat rim") != null ? 1 : 0); // on the stone lip, under the cards
            rim.color = colour;
            rim.enabled = colour.a > 0;
        }

        /// <summary>The phase strip and turn badge on the seam; ECLIPSE hides the old gold seam line and swaps the mats.</summary>
        void PlaceSeam()
        {
            float y = SeamY;
            foreach (var rt in new[] { phaseStrip, phaseShadow.rectTransform, turnBadge.rectTransform, fullControlTag.rectTransform })
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, y);
            var seam = centreArea.Find("Seam");
            if (seam != null) seam.gameObject.SetActive(!eclipse);
            // Every player keeps a visible mat: under ECLIPSE stock seats take the Eclipse mat, custom art stays.
            mySeatSurface?.UseEclipse(eclipse);
            foreach (var panel in panels.Values) panel.Surface.UseEclipse(eclipse);
            quietPhasePaint = null; // repaint the strip (ink under ECLIPSE)
        }

        void PlaceBadge(OpponentPanel panel)
        {
            float width = panel.Root.rectTransform.rect.width;
            bool side = view == BoardView.Focus && width > HeroWidth * TableScale * 3.4f;
            var info = panel.Info;
            float centre = 0;
            if (seatsLeft != null)
            {
                // One row along the top: who it is on the left, their piles on the right. The cards get all the rest.
                info.anchorMin = info.anchorMax = info.pivot = new Vector2(0, 1);
                bool corner = seatsLeft == panel.Root.rectTransform; // clear of the history button
                info.anchoredPosition = new Vector2(corner ? 62 : 14, -8);
                panel.Piles.anchoredPosition = new Vector2(-14, -8);
                panel.Rows.BackLeft = panel.Rows.BackRight = 0;
                panel.Board.offsetMin = Vector2.zero;
                panel.Board.offsetMax = new Vector2(0, -EclipseHeader);
                centre = (info.anchoredPosition.x + HeroWidth * TableScale - panel.Piles.sizeDelta.x * 1.5f - 14) / 2;
            }
            else if (side)
            {
                info.anchorMin = info.anchorMax = info.pivot = new Vector2(0, 1);
                // Clear of the history button when the mat reaches the screen's corner.
                bool corner = wide < 0.2f && panel.Root.rectTransform.anchorMin.x < 0.01f;
                info.anchoredPosition = new Vector2(corner ? 64 : 24, -18);
                panel.Piles.anchoredPosition = new Vector2(-24, eclipse ? -20 : -60);
                // Badge and piles flank the back row only: the creatures in front have the mat's whole width.
                panel.Rows.BackLeft = info.anchoredPosition.x + HeroWidth * TableScale + 8;
                panel.Rows.BackRight = 32 + panel.Piles.sizeDelta.x;
                panel.Board.offsetMin = Vector2.zero;
                panel.Board.offsetMax = new Vector2(0, -6);
            }
            else
            {
                info.anchorMin = info.anchorMax = info.pivot = new Vector2(0.5f, 1);
                info.anchoredPosition = new Vector2(0, -4);
                panel.Rows.BackLeft = panel.Rows.BackRight = 0;
                panel.Board.offsetMin = Vector2.zero;
                // Narrow seats share a header. Below its lowest edge both rows have the full width.
                float header = Mathf.Max(HeroHeight * TableScale, panel.Piles.sizeDelta.y - panel.Piles.anchoredPosition.y);
                panel.Board.offsetMax = new Vector2(0, -header - 6);
            }
            panel.HandBacks.anchoredPosition = new Vector2(centre, 0);
        }

        OpponentPanel CreatePanel(int playerId)
        {
            // Each player's own playmat, their badge top-centre (or top-left when wide), their board below it.
            var plate = Ui.Panel(opponentsArea, "Opponent " + playerId, Color.white);
            int seat = 1 + Mathf.Abs(playerId) % 5;
            plate.sprite = TableArt.Mat(seat);
            plate.type = Image.Type.Sliced;
            var panel = new OpponentPanel { Root = plate };
            Ui.Size(panel.Root, -1, -1, 1, 1);
            var light = Ui.Panel(plate.transform, "Light", Color.white, false);
            light.sprite = TableArt.MatLight;
            light.raycastTarget = false;
            Ui.Stretch(light.rectTransform, 6, 6, 6, 6);
            panel.Surface = new CommanderTableSurface.Seat(plate, light, seat);
            panel.Cosmetics = new RemoteSeatCosmeticPaint(plate.rectTransform);
            panel.Surface.UseSharedStone(sharedStone);
            panel.Outline = panel.Root.gameObject.AddComponent<Outline>();
            panel.Outline.effectDistance = new Vector2(2, -2);
            // Their hand as card backs peeking down from the top edge (drawn first: the badge sits over them).
            panel.HandBacks = Ui.Rect(panel.Root.transform, "Hand");
            panel.HandBacks.anchorMin = panel.HandBacks.anchorMax = new Vector2(0.5f, 1);
            panel.HandBacks.sizeDelta = Vector2.zero;
            panel.Info = Ui.Rect(panel.Root.transform, "Hero");
            panel.Info.anchorMin = panel.Info.anchorMax = panel.Info.pivot = new Vector2(0.5f, 1);
            panel.Info.sizeDelta = new Vector2(HeroWidth, HeroHeight);
            panel.Info.anchoredPosition = new Vector2(0, -4);
            panel.Info.localScale = Vector3.one * TableScale;
            panel.Piles = Ui.Rect(panel.Root.transform, "Piles");
            panel.Piles.anchorMin = panel.Piles.anchorMax = panel.Piles.pivot = new Vector2(1, 1);
            panel.Piles.anchoredPosition = new Vector2(-12, -60); // under the help and settings buttons
            panel.Piles.sizeDelta = PilesSize(OpponentPileScale);
            panel.Board = Ui.Rect(panel.Root.transform, "Board");
            panel.Board.anchorMin = Vector2.zero;
            panel.Board.anchorMax = Vector2.one;
            panel.Board.offsetMin = Vector2.zero;
            panel.Board.offsetMax = new Vector2(0, -(HeroHeight * TableScale + 6));
            panel.Rows = CreateRows(panel.Board);
            return panel;
        }

        // ------------------------------------------------------------------
        //  Boards in Arena's rows, playmats, library and graveyard piles
        // ------------------------------------------------------------------

        /// <summary>A player's battlefield, in rows (see <see cref="FillRows"/>).</summary>
        sealed class BoardRows
        {
            public BoardBand Front, Lands, Other, Walkers;
            public float BackLeft, BackRight; // kept clear beside the back row (badge, piles)
        }

        readonly Dictionary<Transform, BoardBand> boardBands = new Dictionary<Transform, BoardBand>();

        BoardRows CreateRows(RectTransform parent)
        {
            BoardBand Create(string name)
            {
                var band = new BoardBand(parent, name, RedrawBoardPage);
                boardBands[band.Content] = band;
                return band;
            }
            return new BoardRows { Front = Create("Battlefield"), Lands = Create("Lands"),
                Other = Create("Other Permanents"), Walkers = Create("Planeswalkers") };
        }

        // Paging bypasses Refresh(). Place the prompt again after the usual arrow/layout update,
        // so a newly revealed card or paging endpoint cannot sit under stale prompt geometry.
        void RedrawBoardPage()
        {
            RefreshArrows(session.State);
            promptDirty = true;
        }

        RectTransform VisibleAnchor(int id) => VisibleAnchor(Get(cardAnchors, id));

        RectTransform VisibleAnchor(RectTransform card)
        {
            for (var t = card; t != null && t.parent != null; t = t.parent as RectTransform)
                if (boardBands.TryGetValue(t.parent, out var band)) return band.Edge(t, card);
            return card;
        }

        static bool IsWalker(CardState c) => c.typeLine != null && c.typeLine.Contains("Planeswalker");

        /// <summary>
        /// A player's battlefield the Arena way: creatures in front, by the middle of the table; behind them lands on
        /// the left and the other permanents (artifacts, enchantments...) on the right; planeswalkers in a column at
        /// the right end. A row only takes room when it has cards. Lands and the rest are full cards, a bit smaller
        /// than creatures (not cropped, so every printing looks right).
        /// </summary>
        /// <param name="mine">Your own board: creatures can be dragged to attack and block; the held blocker is lit.</param>
        /// <param name="frontOnTop">Creatures above the back row (you and allies); opponents face you, so theirs are below.</param>
        /// <param name="max">The largest card scale (cards shrink as the board fills up).</param>
        void FillRows(BoardRows r, PlayerState p, bool mine, bool frontOnTop, float max)
        {
            var cards = p.battlefield.Where(c => !Tucked(c)).ToList();
            var front = Piles(cards.Where(c => !c.IsLand && c.IsCreature)).ToList();
            var walkers = Piles(cards.Where(c => !c.IsLand && !c.IsCreature && IsWalker(c))).ToList();
            var other = Piles(cards.Where(c => !c.IsLand && !c.IsCreature && !IsWalker(c))).ToList();
            var lands = LandPiles(cards.Where(c => c.IsLand));

            bool close = seatsLeft != null && !mine; // three narrow mats
            float minimum = (mine ? 72f : close ? 64f : 56f) / (CardWidget.BaseWidth * BoardCardInset);
            float cell = CardWidget.BaseHeight * minimum;
            float width = ((RectTransform)r.Front.Area.parent).rect.width;
            // Share the support lane when separate columns would strand space or clip a walker.
            float right = walkers.Count > 0 ? 0.84f : 1f;
            if (walkers.Count > 1 || r.BackRight > 0 || width * (1 - right) < cell + 12)
            {
                other.AddRange(walkers);
                walkers.Clear();
                right = 1;
            }
            float backLeft = width > 0 ? r.BackLeft / width : 0, backRight = width > 0 ? right - r.BackRight / width : right;
            float backShare = backRight - backLeft;
            int back = lands.Count + other.Count;
            if (lands.Count > 0 && other.Count > 0 && width * backShare < back * (cell + 2) + 24)
            {
                lands.AddRange(other);
                other.Clear();
            }
            float landW = other.Count == 0 ? backRight : backLeft + backShare * lands.Count / back;
            // Room to spare: lands and the rest meet so that the whole row sits on the board's centre line.
            float full = CardWidget.BaseHeight * max * 0.85f;
            bool centred = back > 0 && back * full + 40 < width * backShare;
            if (centred && other.Count > 0 && lands.Count > 0) landW = (backLeft + backRight) * 0.5f + (lands.Count - other.Count) * full * 0.5f / width;
            // Count real support cards, not piles: a Forge target marking one card in a
            // pile must not flip the lane between centered and edge-aligned.
            int sparseSupport = !mine && !frontOnTop && right == 1f && view == BoardView.Focus && CommanderSeats
                ? lands.Sum(group => group.Count) + other.Sum(group => group.Count) : 0;
            bool splitSupport = lands.Count != 0 && other.Count != 0;
            // Fixed: rows never jump in size when the last creature or land leaves. On a low mat the back row gets
            // the height of the smallest readable card, or its lands would shrink below it.
            float tall = ((RectTransform)r.Front.Area.parent).rect.height, edge = eclipse ? EclipseCardInset : 0;
            float share = close ? 0.44f : eclipse ? 0.4f : tall > 0 ? Mathf.Clamp((cell + 3 + 2 * edge) / tall, 0.34f, 0.45f) : 0.34f;
            float b0 = frontOnTop ? 0 : 1 - share, b1 = frontOnTop ? share : 1;
            float f0 = frontOnTop ? share : 0, f1 = frontOnTop ? 1 : 1 - share;

            void Fill(BoardBand band, List<List<CardState>> groups, float x0, float y0, float x1, float y1,
                TextAnchor align, bool bottom, float limit)
            {
                var area = band.Area;
                Ui.Anchor(area, x0, y0, x1, y1);
                bool creatures = band == r.Front;
                // ECLIPSE seats: every card (tapped extent, P/T plate, counters, attachment tags) stays inside the
                // mat's inner line, so nothing spills over its edge.
                // Only towards the rim: between the two rows, and under an opponent's portrait, there is no edge to keep clear of.
                float low = y0 <= 0 ? edge : 0, high = y1 >= 1 && !close ? edge : 0;
                area.offsetMin = new Vector2(6 + edge, creatures && !frontOnTop ? CombatLane + low / 2 : 2 + low);
                area.offsetMax = new Vector2(-6 - edge, creatures && frontOnTop ? -CombatLane - high / 2 : -high);
                var supportAlignment = groups.Count > 0 && (band == r.Lands || band == r.Other)
                    ? SparseSupportAlignment(sparseSupport, splitSupport, band == r.Lands) : null;
                float scale = band.Fit(groups, minimum, limit, align, bottom, session,
                    view == BoardView.Focus && CommanderSeats, !p.lost, supportAlignment, close);
                foreach (var group in groups)
                {
                    PlacePile(band.Content, group, scale, mine, frontOnTop, band.Fanned);
                }
                // CardPool.Get has now put every live pile first, ahead of departing slots.
                band.UpdateVisibility();
            }

            Fill(r.Front, front, 0, f0, right, f1, frontOnTop ? TextAnchor.MiddleCenter : TextAnchor.LowerCenter, !frontOnTop, max);
            var rowEdge = frontOnTop ? TextAnchor.LowerCenter : TextAnchor.UpperCenter;
            var landAlign = !centred ? rowEdge - 1 : other.Count == 0 ? rowEdge : rowEdge + 1; // left, centre, right
            var otherAlign = !centred ? rowEdge + 1 : lands.Count == 0 ? rowEdge : rowEdge - 1;
            Fill(r.Lands, lands, backLeft, b0, landW, b1, landAlign, frontOnTop, max * 0.85f);
            Fill(r.Other, other, landW, b0, backRight, b1, otherAlign, frontOnTop, max * 0.85f);
            Fill(r.Walkers, walkers, right, 0, 1, 1, TextAnchor.MiddleCenter, false, max * 0.85f);
        }

        // Keep each support lane's bounds and traversal order. The two single-card
        // halves meet at the portrait axis instead of gathering on opposite edges.
        static TextAnchor? SparseSupportAlignment(int count, bool split, bool lands)
        {
            if (count < 1 || count > 2) return null;
            return !split ? TextAnchor.UpperCenter : lands ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
        }

        CombatMark MarkFor(CardState c, bool mine, CardHighlight lit)
        {
            switch (session.CombatNote(c.id))
            {
                case "ATTACKING": // blocked stays blocked when the blocker is gone
                    var now = session.State;
                    return now != null && (IsDamageStep(now.phase) || now.phase == "COMBAT_END") && !travelBlocks.AllowsDirect(c.id)
                        ? CombatMark.Blocked : CombatMark.Attacking;
                case "BLOCKED": return CombatMark.Blocked;
                case "BLOCKING": return CombatMark.Blocking;
            }
            if (!mine || !c.IsCreature) return CombatMark.None;
            if (DeclaringAttacks) return lit != CardHighlight.None ? CombatMark.CanAttack : CombatMark.None;
            if (!DeclaringBlocks) return CombatMark.None;
            return session.State.combat.Any(a => a.legalBlockerIds != null ? a.legalBlockerIds.Contains(c.id) : lit != CardHighlight.None)
                ? CombatMark.CanBlock : CombatMark.None;
        }

        /// <summary>One pile (a card, or identical cards as ×N) on the battlefield.</summary>
        CardWidget PlacePile(RectTransform row, List<CardState> group, float scale, bool mine, bool frontOnTop, bool fanned)
        {
            var w = pool.Get(group[0].id, row);
            HandCard.Detach(w);
            int id = group[0].id;
            NotePtChange(group[0]);
            NoteCounterChange(group[0]);
            if (mine && group[0].IsCreature)
            {
                if (!w.TryGetComponent<BattlefieldDrag>(out _))
                    BattlefieldDrag.Attach(w, arrows, target => DropOn(id, target), () => BeginCombatDrag(id), EndCombatDrag);
            }
            else BattlefieldDrag.Detach(w);
            var lit = session.HighlightFor(id);
            var mark = MarkFor(group[0], mine, lit);
            // While you declare, the mark is the sign: a glow stays only on the blocker in hand.
            bool held = mine && id == pendingBlocker;
            if (mark != CombatMark.None && Declaring) lit = held ? CardHighlight.Playable : CardHighlight.None;
            w.FacesUp = frontOnTop;
            w.Fanned = fanned;
            w.Bind(group[0], lit, scale * BoardCardInset, group.Count, mark,
                battlefield: true, commanderSeats: CommanderSeats);
            w.Lean = held ? new Vector2(0, w.CardHeight * 0.12f) : Vector2.zero;
            Anchor(group, w);
            return w;
        }

        /// <summary>A player's own playmat under their board (seat 0 is you; custom mats later).</summary>
        static CommanderTableSurface.Seat MatUnder(RectTransform board, int seat)
        {
            var mat = Ui.Panel(board, "Mat", Color.white, false);
            mat.sprite = TableArt.Mat(seat);
            mat.type = Image.Type.Sliced;
            Ui.Stretch(mat.rectTransform, -2, -2, -2, 4);
            mat.transform.SetAsFirstSibling();
            // Light pooled over the middle of the mat and a darker rim: a lit table, not a flat panel.
            var light = Ui.Panel(mat.transform, "Light", Color.white, false);
            light.sprite = TableArt.MatLight;
            light.raycastTarget = false;
            Ui.Stretch(light.rectTransform, 6, 6, 6, 6);
            return new CommanderTableSurface.Seat(mat, light, seat);
        }

        // Keep the exact image reference: a same-frame pile rebuild can leave an
        // inactive sibling waiting for Destroy. A sleeve never redraws the layout.
        Image myLibraryBack;
        int myLibraryOwner;

        void UpdateLibrarySleeve()
        {
            if (myLibraryBack == null) return;
            var id = session.ResolveLocalLibrarySleeve(myLibraryOwner, Preferences.SleeveProfile.Selected);
            var next = CommanderSleeveArt.For(id);
            if (myLibraryBack.sprite != next) myLibraryBack.sprite = next;
        }

        static Vector2 PilesSize(float scale) =>
            new Vector2(CardWidget.BaseWidth * scale * 2 + PileGap, CardWidget.BaseHeight * scale + 12);

        /// <summary>
        /// A player's library and graveyard as piles on the table: the library is a stack of card backs whose edge
        /// grows with the number of cards (Arena's tabletop look), the graveyard shows its top card. Click the
        /// graveyard to look through it. Drawn cards come out of the library; dying cards fly to the graveyard.
        /// </summary>
        void RefreshPiles(RectTransform piles, PlayerState p, float scale)
        {
            // Only when the piles would look different (see Unchanged): a redraw used to rebuild every pile.
            if (Unchanged(piles, PilesKey(p, scale)))
            {
                var keptLibrary = piles.Find("Library/Back");
                if (keptLibrary != null) libraryAnchors[p.id] = (RectTransform)keptLibrary;
                var keptGrave = piles.Find("Graveyard");
                if (keptGrave != null) zoneAnchors[(p.id, "graveyard")] = (RectTransform)keptGrave;
                return;
            }
            Ui.Clear(piles);
            piles.sizeDelta = PilesSize(scale);
            float w = CardWidget.BaseWidth * scale, h = CardWidget.BaseHeight * scale;
            int id = p.id;
            // Another player's commanders stand left of their library, face up, always (no hovering to find out who
            // they're playing). Dimmed while not in the command zone; their tax and the commander damage each one
            // has dealt to me on small plates.
            float shift = p.id != session.Me?.id ? CommanderPiles(piles, p, scale) : 0;
            piles.sizeDelta += new Vector2(shift, 0);

            // Library: one edge per 6 cards (up to 12), each a little higher, then the back on top.
            var lib = Ui.Rect(piles, "Library");
            lib.anchorMin = lib.anchorMax = lib.pivot = Vector2.zero;
            lib.sizeDelta = new Vector2(w, h);
            lib.anchoredPosition = new Vector2(shift, 0);
            Inlay.Well(lib, new Vector2(w, h), PileLip);
            var shadow = Ui.Panel(lib, "Shadow", new Color(0, 0, 0, 0.55f), false);
            shadow.sprite = Theme.Soft;
            shadow.type = Image.Type.Sliced;
            shadow.rectTransform.anchorMin = shadow.rectTransform.anchorMax = Vector2.zero; // it stood off the pile's corner
            shadow.rectTransform.sizeDelta = new Vector2(w + 12, h + 12);
            shadow.rectTransform.anchoredPosition = new Vector2(w / 2 + 3, h / 2 - 4);
            int layers = p.libraryCount <= 0 ? 0 : Mathf.Clamp(p.libraryCount / 6, 1, 12);
            const float rise = 1.7f; // px per edge: a full library stands ~20 px tall
            for (int i = 0; i < layers; i++)
            {
                var edge = Ui.Panel(lib, "Edge", i % 2 == 0 ? new Color(0.16f, 0.12f, 0.08f) : new Color(0.26f, 0.2f, 0.13f), false);
                edge.sprite = Theme.CardRounded;
                edge.type = Image.Type.Sliced;
                edge.pixelsPerUnitMultiplier = 3f;
                var ert = edge.rectTransform;
                ert.anchorMin = ert.anchorMax = ert.pivot = Vector2.zero;
                ert.sizeDelta = new Vector2(w, h);
                ert.anchoredPosition = new Vector2(i * 0.3f, i * rise);
            }
            var top = Ui.Panel(lib, "Back", Color.white, layers > 0);
            top.sprite = TableArt.CardBack;
            var trt = top.rectTransform;
            trt.anchorMin = trt.anchorMax = trt.pivot = Vector2.zero;
            trt.sizeDelta = new Vector2(w, h);
            trt.anchoredPosition = new Vector2(layers * 0.3f, layers * rise);
            if (layers == 0) top.color = new Color(1, 1, 1, 0.12f); // empty: only a ghost of where it was
            else Tooltip.Attach(top, "<b>Library</b>  " + p.libraryCount);
            PileCount(lib, p.libraryCount, w);
            libraryAnchors[id] = trt;
            // A top card this player may see (revealed to all, or "look at the top card any time"): face up on the
            // pile, glowing when it can be played from there (Future Sight, Bolas's Citadel...); click to play it.
            var revealed = p.libraryTopId.HasValue ? p.library.FirstOrDefault(c => c.id == p.libraryTopId.Value) : null;
            if (revealed != null && layers > 0)
            {
                var holder = Ui.Rect(lib, "Top Card");
                holder.anchorMin = holder.anchorMax = holder.pivot = Vector2.zero;
                holder.sizeDelta = new Vector2(w, h);
                holder.anchoredPosition = trt.anchoredPosition;
                var cw = CardWidget.Create(holder, revealed, session.HighlightFor(revealed.id), scale, _ => { }, _ => ClickCard(revealed));
                var crt = (RectTransform)cw.transform;
                crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
                crt.anchoredPosition = Vector2.zero;
                top.gameObject.SetActive(false);
            }

            if (piles == myPiles)
            {
                myLibraryBack = layers > 0 && revealed == null ? top : null;
                myLibraryOwner = id;
                UpdateLibrarySleeve();
            }
            else if (panels.TryGetValue(id, out var peer) && piles == peer.Piles)
                peer.Cosmetics.BindConcealedLibrary(layers > 0 && revealed == null && !p.libraryTopId.HasValue ? top : null);

            // Graveyard: the top card, face up, with a thin stack under it.
            var gy = Ui.Rect(piles, "Graveyard");
            gy.anchorMin = gy.anchorMax = gy.pivot = Vector2.zero;
            gy.anchoredPosition = new Vector2(shift + w + PileGap, 0);
            gy.sizeDelta = new Vector2(w, h);
            Inlay.Well(gy, new Vector2(w, h), PileLip);
            System.Action open = () => { viewPlayerId = id; viewZone = "graveyard"; Refresh(); };
            var topCard = p.graveyard.Count > 0 ? p.graveyard[p.graveyard.Count - 1] : null;
            TextMeshProUGUI count = null;
            if (topCard == null)
            {
                var slot = Ui.Panel(gy, "Empty", Color.clear);
                Ui.Stretch(slot.rectTransform);
                var icon = Ui.Text(slot.transform, Icons.Game(Icons.Tombstone), h * 0.36f, new Color(0.93f, 0.88f, 0.78f, 0.20f), TextAlignmentOptions.Center);
                Ui.Stretch(icon.rectTransform);
                icon.raycastTarget = false;
                Ui.Clickable(slot.gameObject, open);
            }
            else
            {
                int under = Mathf.Clamp(p.graveyard.Count / 6, 0, 6);
                for (int i = 0; i < under; i++)
                {
                    var edge = Ui.Panel(gy, "Edge", new Color(0.2f, 0.18f, 0.16f), false);
                    edge.sprite = Theme.CardRounded;
                    edge.type = Image.Type.Sliced;
                    edge.pixelsPerUnitMultiplier = 3f;
                    var ert = edge.rectTransform;
                    ert.anchorMin = ert.anchorMax = ert.pivot = Vector2.zero;
                    ert.sizeDelta = new Vector2(w, h);
                    ert.anchoredPosition = new Vector2(0, i * rise);
                }
                var holder = Ui.Rect(gy, "Top");
                holder.anchorMin = holder.anchorMax = holder.pivot = Vector2.zero;
                holder.sizeDelta = new Vector2(w, h);
                holder.anchoredPosition = new Vector2(0, under * rise);
                bool playable = p.graveyard.Any(c => session.HighlightFor(c.id) == CardHighlight.Playable);
                var cw = CardWidget.Create(holder, topCard, playable ? CardHighlight.Playable : CardHighlight.None, scale, _ => { }, _ => open());
                var crt = (RectTransform)cw.transform;
                crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
                crt.anchoredPosition = Vector2.zero;
                // A creature that just died is still crumbling on the table: the pile must not show it yet (it
                // spoiled the death). It appears with a pulse when its last ember arrives.
                if (!graveHold.ContainsKey(topCard.id) && battlefieldBefore.Contains(topCard.id) && !battlefieldNow.Contains(topCard.id))
                {
                    var st = session.State;
                    bool spotlightLeaves = st != null && spotlightItemId != -1 && !st.stack.Any(i => i.id == spotlightItemId);
                    graveHold[topCard.id] = Anim.Now + (spotlightLeaves ? 0.22f : 0f) + 0.58f;
                }
                if (graveHold.TryGetValue(topCard.id, out float until) && until > Anim.Now)
                {
                    var hide = holder.gameObject.AddComponent<CanvasGroup>();
                    hide.alpha = 0f;
                    MainThread.After(until - Anim.Now, () =>
                    {
                        if (hide == null) return;
                        hide.alpha = 1f;
                        count.text = p.graveyard.Count.ToString(); // nothing else may redraw the pile for a while
                        Juice.Punch(holder, 0.25f);
                    });
                }
            }
            // While the newest card's death still plays, the count waits too (it gave the death away).
            bool holding = topCard != null && graveHold.TryGetValue(topCard.id, out float holdEnd) && holdEnd > Anim.Now;
            count = PileCount(gy, p.graveyard.Count - (holding ? 1 : 0), w);
            zoneAnchors[(id, "graveyard")] = gy;
        }

        readonly Dictionary<Transform, string> builtKeys = new Dictionary<Transform, string>();

        /// <summary>
        /// True when <paramref name="part"/> was last built from the same inputs (<paramref name="key"/>) and still
        /// has its contents: the caller can keep it. Otherwise records the key; the caller rebuilds.
        /// </summary>
        bool Unchanged(Transform part, string key)
        {
            if (builtKeys.TryGetValue(part, out var was) && was == key && part.childCount > 0) return true;
            builtKeys[part] = key;
            return false;
        }

        /// <summary>Everything an opponent's badge (<see cref="PlayerInfo"/>) shows, as one string.</summary>
        string InfoKey(PlayerState p, bool targetable)
        {
            var sb = new StringBuilder();
            var st = session.State;
            sb.Append(p.id).Append('|').Append(session.Me?.id).Append('|').Append(st?.activePlayerId == p.id).Append(targetable)
              .Append(session.Selection.chosenPlayerIds.Contains(p.id)).Append(session.IsOpponent(p)).Append('|')
              .Append(DisplayedLife(p)).Append('|').Append(p.life).Append('|').Append(p.name)
              .Append('|').Append(p.handCount).Append('|').Append(p.libraryCount).Append('|').Append(p.handLimit).Append(p.landsPlayed)
              .Append(p.landLimit).Append(p.drawnThisTurn).Append('|').Append(p.graveyard.Count).Append('|').Append(p.exile.Count)
              .Append('|').Append(p.hand.Count).Append('|').Append(Portrait(p)?.name);
            if (CommanderSeats) sb.Append("|inlay");
            foreach (var kv in p.counters) sb.Append('|').Append(kv.Key).Append(kv.Value);
            foreach (var kv in p.commanderCasts) sb.Append("|c").Append(kv.Key).Append(kv.Value);
            foreach (var cd in p.commanderDamageTaken) sb.Append("|d").Append(cd.commanderId).Append(':').Append(cd.damage);
            foreach (var c in p.command) sb.Append("|m").Append(c.id).Append(session.HighlightFor(c.id));
            sb.Append(p.graveyard.Any(c => session.HighlightFor(c.id) == CardHighlight.Playable))
              .Append(p.exile.Any(c => session.HighlightFor(c.id) == CardHighlight.Playable));
            return sb.ToString();
        }

        /// <summary>A kept badge's portrait and zone buttons are still where cards fly to and from.</summary>
        void Reanchor(Transform info, int id)
        {
            if (info.Find("Ring " + id) is RectTransform ring) playerAnchors[id] = ring;
            if (info.Find("Zones/Exile " + id) is RectTransform b) zoneAnchors[(id, "exile")] = b;
        }

        /// <summary>Everything a player's piles (<see cref="RefreshPiles"/>) show, as one string.</summary>
        string PilesKey(PlayerState p, float scale)
        {
            var sb = new StringBuilder();
            sb.Append(scale).Append('|').Append(session.Me?.id).Append('|').Append(p.libraryCount).Append('|').Append(p.libraryTopId);
            if (p.libraryTopId.HasValue) sb.Append(session.HighlightFor(p.libraryTopId.Value));
            var top = p.graveyard.Count > 0 ? p.graveyard[p.graveyard.Count - 1] : null;
            sb.Append('|').Append(p.graveyard.Count).Append('|').Append(top?.id).Append('|')
              .Append(p.graveyard.Any(c => session.HighlightFor(c.id) == CardHighlight.Playable));
            // A death still crumbling hides the pile's top for a moment (graveHold): always rebuilt meanwhile.
            if (top != null && (graveHold.ContainsKey(top.id) ? graveHold[top.id] > Anim.Now : battlefieldBefore.Contains(top.id) && !battlefieldNow.Contains(top.id)))
                sb.Append("|hold").Append(Anim.Now);
            foreach (int cid in p.commanderIds)
            {
                var c = session.FindCard(cid);
                if (c == null) continue;
                p.commanderCasts.TryGetValue(c.id.ToString(), out int casts);
                sb.Append("|c").Append(c.id).Append(c.Face().name).Append(c.faceDown).Append(p.command.Any(x => x.id == c.id))
                  .Append(session.HighlightFor(c.id)).Append(casts)
                  .Append(session.Me?.commanderDamageTaken.FirstOrDefault(d => d.commanderId == c.id)?.damage ?? 0);
            }
            return sb.ToString();
        }

        /// <summary>
        /// A player's commanders as cards at the left of their piles. Returns the width they take.
        /// </summary>
        float CommanderPiles(RectTransform piles, PlayerState p, float scale)
        {
            var commanders = p.commanderIds.Select(session.FindCard).Where(x => x != null && !x.faceDown).ToList();
            if (commanders.Count == 0) return 0;
            float w = CardWidget.BaseWidth * scale, h = CardWidget.BaseHeight * scale;
            var me = session.Me;
            for (int i = 0; i < commanders.Count; i++)
            {
                var c = commanders[i];
                var holder = Ui.Rect(piles, "Commander " + c.id);
                holder.anchorMin = holder.anchorMax = holder.pivot = Vector2.zero;
                holder.sizeDelta = new Vector2(w, h);
                holder.anchoredPosition = new Vector2(i * (w + PileGap), 0);
                Inlay.Well(holder, new Vector2(w, h), PileLip);
                bool home = p.command.Any(x => x.id == c.id);
                var shown = c.Face();
                var cw = CardWidget.Create(holder, shown, session.HighlightFor(c.id), scale, _ => { }, _ =>
                {
                    if (session.HighlightFor(c.id) == CardHighlight.Selectable) ClickCard(c);
                    else { viewPlayerId = p.id; viewZone = "command"; Refresh(); }
                });
                var crt = (RectTransform)cw.transform;
                crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
                crt.anchoredPosition = Vector2.zero;
                if (!home) Ui.GetOrAdd<CanvasGroup>(cw.gameObject).alpha = 0.55f; // on the battlefield, in a graveyard...
                // Plates under the card: tax (gold) and the damage it has dealt to me (red).
                p.commanderCasts.TryGetValue(c.id.ToString(), out int casts);
                int toMe = me?.commanderDamageTaken.FirstOrDefault(d => d.commanderId == c.id)?.damage ?? 0;
                var notes = new List<string>();
                if (casts > 0) notes.Add("<color=#6FDCA8>+" + 2 * casts + "</color>");
                if (toMe > 0) notes.Add(Icons.Game(Icons.CrossedSwords, "#F87171") + "<color=#F87171>" + toMe + "</color>");
                if (notes.Count > 0)
                {
                    var plate = Ui.Round(Ui.Panel(holder, "Notes", new Color(0.04f, 0.04f, 0.05f, 0.95f), false));
                    plate.rectTransform.anchorMin = plate.rectTransform.anchorMax = new Vector2(0.5f, 0);
                    plate.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    plate.rectTransform.sizeDelta = new Vector2(Mathf.Max(w * 0.9f, 44), 20);
                    var t = Ui.Text(plate.rectTransform, string.Join("  ", notes), 14, Color.white, TextAlignmentOptions.Center);
                    Ui.Stretch(t.rectTransform);
                    t.fontStyle = FontStyles.Bold;
                    t.raycastTarget = false;
                    if (toMe > 0)
                        Tooltip.Attach(plate, "<b>" + c.name + "</b>\n<color=#D6CEBF>Has dealt you " + toMe + " commander damage (21 loses).</color>");
                    plate.raycastTarget = toMe > 0;
                }
            }
            return commanders.Count * (w + PileGap);
        }

        /// <summary>The number of cards in a pile, on a small plate at its foot.</summary>
        static TextMeshProUGUI PileCount(RectTransform pile, int count, float width)
        {
            var plate = Ui.Panel(pile, "Count", Color.white, false);
            var rt = plate.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(Mathf.Max(36, width * 0.5f), 24);
            rt.anchoredPosition = new Vector2(0, -6);
            Inlay.On(plate, Inlay.Floor, 6, 2.5f); // set in the well's lower lip
            var t = Ui.Text(plate.transform, count.ToString(), 16, Theme.Text, TextAlignmentOptions.Center);
            Ui.Stretch(t.rectTransform);
            t.raycastTarget = false;
            return t;
        }

        /// <summary>
        /// An opponent's hand as card backs along the top edge of their mat (half off the screen in the Focus view),
        /// fanned and upside down as if they were holding them, so you can count them at a glance.
        /// </summary>
        void RefreshHandBacks(OpponentPanel panel, PlayerState p)
        {
            var row = panel.HandBacks;
            Ui.Clear(row);
            bool show = view == BoardView.Focus && session.IsOpponent(p);
            row.gameObject.SetActive(show);
            if (!show) return;
            int n = Mathf.Min(Mathf.Max(p.handCount, p.hand.Count), 12);
            const float scale = 0.42f;
            float w = CardWidget.BaseWidth * scale, h = CardWidget.BaseHeight * scale;
            float step = Mathf.Min(w * 0.62f, 220f / Mathf.Max(1, n));
            for (int i = 0; i < n; i++)
            {
                float k = i - (n - 1) / 2f;
                var back = Ui.Panel(row, "Back", Color.white, false);
                back.sprite = TableArt.CardBack;
                var rt = back.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(w, h);
                // Upside down (held by the player across the table), fanned the other way round, edges a bit lower.
                rt.localRotation = Quaternion.Euler(0, 0, 180 + k * 3f);
                rt.anchoredPosition = new Vector2(-k * step, -k * k * 0.6f - h * 0.12f); // a bit more than half shows
            }
        }

        /// <summary>Where a card that left the table went: its owner's graveyard/exile, the stack, or the player.</summary>
        RectTransform ExitTarget(int cardId)
        {
            var s = session.State;
            if (s == null) return null;
            // Where it went first: a card exiled or put into a graveyard goes there (and dies, is exiled or warps
            // where it stood), even while an ability of its own is still on the stack.
            foreach (var p in s.players)
            {
                if (p.graveyard.Any(c => c.id == cardId)) return Get(zoneAnchors, (p.id, "graveyard"));
                if (p.exile.Any(c => c.id == cardId)) return Get(zoneAnchors, (p.id, "exile"));
            }
            var onStack = s.stack.FirstOrDefault(x => x.sourceCardId == cardId);
            // The new top of the stack: the spotlight's card flies in from where this card was (RefreshSpotlight).
            if (onStack != null && ReferenceEquals(onStack, s.stack[0])) return null;
            if (onStack != null && stackAnchors.TryGetValue(onStack.id, out var st)) return st;
            // A permanent that went to a hidden zone: its owner's hand or library, when that one just grew (Forge
            // puts a bounced or tucked card in its owner's zone). It was public on the table, so showing where it
            // goes reveals nothing; a card in your own hand is the same card and moves there by itself.
            TrackBattlefield(s);
            if (battlefieldBefore.Contains(cardId) && ownerBefore.TryGetValue(cardId, out int owner)
                && countsBefore.TryGetValue(owner, out var was) && countsNow.TryGetValue(owner, out var now))
            {
                if (now.library > was.library) return Get(libraryAnchors, owner);
                if (now.hand > was.hand)
                    return panels.TryGetValue(owner, out var panel) && panel.HandBacks.gameObject.activeInHierarchy
                        ? panel.HandBacks : Get(playerAnchors, owner);
            }
            // A creature token leaves no card behind, but it dies like any other creature.
            if (tokensBefore.TryGetValue(cardId, out int its)) return Get(zoneAnchors, (its, "graveyard"));
            return null; // somewhere else hidden: it just goes
        }

        /// <summary>How a card that left the table goes: a permanent that died, was exiled or warped away, or plain.</summary>
        FlyingCard.Style ExitStyle(int cardId)
        {
            var s = session.State;
            if (s == null || !battlefieldBefore.Contains(cardId)) return FlyingCard.Style.Plain; // from the hand, the stack...
            foreach (var p in s.players)
            {
                if (p.graveyard.Any(c => c.id == cardId)) return FlyingCard.Style.Dies;
                var exiled = p.exile.FirstOrDefault(c => c.id == cardId);
                if (exiled != null) return IsWarp(exiled) ? FlyingCard.Style.Warped : FlyingCard.Style.Exiled;
            }
            if (tokensBefore.ContainsKey(cardId)) return FlyingCard.Style.Dies;
            return FlyingCard.Style.Plain;
        }

        /// <summary>A card with warp (exiled at the end step after a warp cast, cast again later from exile).</summary>
        static bool IsWarp(CardState c) =>
            (c.keywords != null && c.keywords.Any(k => k.StartsWith("Warp"))) || (c.text != null && c.text.Contains("Warp {"));

        /// <summary>
        /// A new card's flight is set up: a draw starts face down, takes a little longer (you follow it into your
        /// hand), and at the start of a turn waits for the turn banner to finish its entrance.
        /// </summary>
        void Entered(CardWidget w)
        {
            if (!drawnNow.Contains(w.CardId)) return;
            w.FlipOnTheWay();
            w.FlightLength(Anim.Draw);
            var s = session.State;
            // A new turn: the draw comes as the banner closes (one moment at a time).
            if (s != null && s.turn != bannerTurn) w.DelayFlight((Anim.BusyLeft > 0 ? Anim.BusyLeft + 0.1f : 0f) + BannerLength - 0.12f);
            else if (bannerEnd - Anim.Now > 0.12f) w.DelayFlight(bannerEnd - Anim.Now - 0.12f); // banner still up
            // A creature dying or leaving in this same state plays out first: the drawn card never lands on it.
            else if (battlefieldBefore.Any(id => !battlefieldNow.Contains(id))) w.DelayFlight(pool.LeaveDelay + 0.45f);
            // One or two cards drawn: each stops big above the hand to be read, then drops into its slot.
            // The opening hand (cards arriving one after another, or before the first turn has really begun) and
            // big draws just deal in.
            bool dealing = Anim.Now - lastDrawAt < 0.5f || firstBannerAt < 0 || Anim.Now < firstBannerAt + BannerLength + 1.2f;
            lastDrawAt = Anim.Now;
            if (dealing) Anim.Mark("deal " + w.CardId);
            if (!dealing && drawnNow.Count <= 2 && myHand != null)
            {
                int index = revealIndex++;
                Canvas.ForceUpdateCanvases();
                // Its bottom edge just above the hand: over the land row at most, not over your creatures.
                float want = Screen.height * 0.28f;
                Vector3 handTopWorld = myHand.TransformPoint(new Vector2(myHand.rect.center.x, myHand.rect.yMax));
                float side = drawnNow.Count == 2 ? (index == 0 ? -1 : 1) * want * 0.42f : 0f;
                Vector3 at = handTopWorld + new Vector3(side, want * 0.5f + Screen.height * 0.01f, 0);
                at.x = root.TransformPoint(root.rect.center).x + side; // centred on the table, whatever the hand's width
                float height = w.CardHeight * w.transform.lossyScale.y;
                w.RevealOnTheWay(at, Mathf.Clamp(want / Mathf.Max(1f, height), 1.2f, 3.2f), 0.42f, 0.22f);
                // Nothing moves on (and you can't play it) until it has been shown and is in your hand.
                drawHoldUntil = Mathf.Max(drawHoldUntil, Anim.Now + w.FlightLeft);
                Anim.Busy(Anim.Draw + 0.5f);
            }
        }

        int revealIndex;
        float lastDrawAt = -10f, firstBannerAt = -1f, drawHoldUntil;

        /// <summary>Cards drawn in this refresh (they fly off the library face down and turn over).</summary>
        readonly HashSet<int> drawnNow = new HashSet<int>();

        /// <summary>Where a newly shown card comes from: your library (draws) or its controller's player bar.</summary>
        RectTransform EntrySource(int cardId)
        {
            var me = session.Me;
            if (me != null && me.hand.Any(c => c.id == cardId))
            {
                Sfx.Play("draw");
                var library = Get(libraryAnchors, me.id);
                if (library != null) drawnNow.Add(cardId); // turns face up on the way
                Anim.Mark("draw");
                return library ?? Get(playerAnchors, me.id);
            }
            // A permanent spell resolving: it comes down from the spotlight, where it was shown on the stack.
            if (cardId == spotlightSourceId && spotlight.gameObject.activeSelf)
            {
                var shown = spotlight.Find("Card");
                if (shown != null) return (RectTransform)shown;
            }
            if (battlefieldBefore.Contains(cardId) && previousAnchors.TryGetValue(cardId, out var pile) && pile != null && pile.gameObject.activeInHierarchy)
                return pile;
            var card = session.FindCard(cardId); // (landing: see Moved, called once its flight has started)
            // Back from a public zone (reanimated, returned from exile, flickered): it rises from that pile, which
            // Forge's state says it was in a moment ago. It used to fly out of its controller's portrait.
            TrackBattlefield(session.State);
            if (card != null && battlefieldNow.Contains(cardId) && zonesBefore.TryGetValue(cardId, out var from)
                && Get(zoneAnchors, from) is RectTransform pileAnchor && pileAnchor.gameObject.activeInHierarchy)
                return pileAnchor;
            // A token made by what just resolved: it comes out of that spell or ability in the spotlight.
            if (card != null && card.token && battlefieldNow.Contains(cardId) && !battlefieldBefore.Contains(cardId)
                && spotlight.gameObject.activeSelf && spotlight.Find("Card") is RectTransform maker)
                return maker;
            return card == null ? null : Get(playerAnchors, card.controllerId);
        }

        StateMessage millSeen;
        bool millOwnerClosed;
        bool MillOwnerAlive() => !millOwnerClosed && session.GameOver == null && session.State?.gameOver != true;
        readonly HashSet<int> millVisible = new HashSet<int>();
        readonly Dictionary<int, int> millLibrary = new Dictionary<int, int>();

        /// <summary>
        /// Milling: cards that reach a graveyard straight from the library (never seen anywhere before, and the
        /// library got smaller by as many) fly off the library, turn over and land on the graveyard, one after another.
        /// </summary>
        void MillChanges(StateMessage s)
        {
            if (ReferenceEquals(s, millSeen)) return; // the same state redrawn (a viewer opened...): nothing moved
            bool first = millSeen == null;
            millSeen = s;
            if (!first)
            {
                float delay = 0;
                foreach (var p in s.players)
                {
                    if (!millLibrary.TryGetValue(p.id, out int before)) continue;
                    int fewer = before - p.libraryCount;
                    if (fewer <= 0) continue;
                    var milled = p.graveyard.Where(c => !millVisible.Contains(c.id)).Take(Mathf.Min(fewer, 8)).ToList();
                    if (milled.Count == 0) continue;
                    var from = Get(libraryAnchors, p.id) ?? Get(playerAnchors, p.id);
                    var to = Get(zoneAnchors, (p.id, "graveyard"));
                    foreach (var c in milled)
                    {
                        MillFlight.Spawn(fxLayer, c, from, to, delay, CommanderSeats ? MillOwnerAlive : null);
                        delay += 0.12f;
                    }
                }
            }
            // What was seen this time (every zone but the library), for the next state.
            millVisible.Clear();
            millLibrary.Clear();
            foreach (var p in s.players)
            {
                millLibrary[p.id] = p.libraryCount;
                foreach (var zone in new[] { p.hand, p.battlefield, p.graveyard, p.exile, p.command })
                    foreach (var c in zone) millVisible.Add(c.id);
            }
            foreach (var item in s.stack) if (item.source != null) millVisible.Add(item.source.id);
        }

        /// <summary>A card changed place on the table: entering the battlefield (e.g. from the hand) makes a sound.</summary>
        void Moved(int cardId)
        {
            if (ArrivedOnBattlefield(cardId)) Landed(cardId);
        }

        readonly HashSet<int> landedRecently = new HashSet<int>();
        StateMessage battlefieldSeen;
        HashSet<int> battlefieldBefore = new HashSet<int>(), battlefieldNow = new HashSet<int>();

        // Who owned each permanent, and each player's hand and library sizes, one state back: where a permanent went
        // when it left for a hidden zone (bounced to an opponent's hand, tucked into a library).
        Dictionary<int, int> ownerBefore = new Dictionary<int, int>(), ownerNow = new Dictionary<int, int>();
        Dictionary<int, (int, string)> zonesBefore = new Dictionary<int, (int, string)>(), zonesNow = new Dictionary<int, (int, string)>();
        Dictionary<int, (int hand, int library)> countsBefore = new Dictionary<int, (int, int)>(), countsNow = new Dictionary<int, (int, int)>();

        // Creature tokens one state back, with their owner.
        Dictionary<int, int> tokensBefore = new Dictionary<int, int>(), tokensNow = new Dictionary<int, int>();

        void TrackBattlefield(StateMessage s)
        {
            if (ReferenceEquals(s, battlefieldSeen)) return;
            battlefieldSeen = s;
            battlefieldBefore = battlefieldNow;
            battlefieldNow = new HashSet<int>(s.players.SelectMany(p => p.battlefield).Select(c => c.id));
            landedRecently.Clear();
            ownerBefore = ownerNow;
            ownerNow = new Dictionary<int, int>();
            foreach (var c in s.players.SelectMany(p => p.battlefield)) ownerNow[c.id] = c.ownerId;
            tokensBefore = tokensNow;
            tokensNow = s.players.SelectMany(p => p.battlefield).Where(c => c.token && c.IsCreature).GroupBy(c => c.id).ToDictionary(g => g.Key, g => g.First().ownerId);
            countsBefore = countsNow;
            countsNow = s.players.ToDictionary(p => p.id, p => (Mathf.Max(p.handCount, p.hand.Count), p.libraryCount));
            zonesBefore = zonesNow;
            zonesNow = new Dictionary<int, (int, string)>();
            foreach (var p in s.players)
            {
                foreach (var c in p.graveyard) zonesNow[c.id] = (p.id, "graveyard");
                foreach (var c in p.exile) zonesNow[c.id] = (p.id, "exile");
            }
        }

        /// <summary>
        /// The card is on the battlefield now and wasn't in the state before, and hasn't landed yet: only then it
        /// slams down. A widget made again for a card already there (a pile splitting, an equipment attaching, the
        /// view changing) used to land again each time: cards bounced and jiggled over and over.
        /// </summary>
        bool ArrivedOnBattlefield(int cardId)
        {
            var s = session.State;
            if (s == null) return false;
            TrackBattlefield(s);
            return battlefieldNow.Contains(cardId) && !battlefieldBefore.Contains(cardId) && !landedRecently.Contains(cardId);
        }

        /// <summary>A permanent arrives: it slams down as its slide ends, and a gold ring bursts out under it.</summary>
        void Landed(int cardId)
        {
            if (!cardAnchors.TryGetValue(cardId, out var at) || at == null) return;
            landedRecently.Add(cardId);
            var w = at.GetComponent<CardWidget>();
            if (w == null) return;
            // The slam, ring and sound come when the card actually touches down, not when it leaves the hand.
            w.DropOnArrival();
            w.OnArrive(() =>
            {
                if (w == null || at == null) return;
                w.Slam();
                Anim.Mark("land");
                var source = session.FindCard(cardId);
                var tint = source == null ? Theme.Gold : SpellColor(source, Theme.Gold);
                // Light runs up the card's own edge as it settles (the quad is 1.9 times the card).
                float high = w.CardHeight * w.transform.lossyScale.y / Mathf.Max(0.0001f, fxLayer.lossyScale.y) * 1.9f;
                FxQuad.Play(fxLayer, FxShape.Aura, w.Motion.position, new Vector2(high * 0.716f, high), tint, 0.6f, 0, w.ShownTapAngle);
                Sfx.Play("play");
            });
        }

        // ------------------------------------------------------------------
        //  Combat pacing: you can see who hit whom
        // ------------------------------------------------------------------

        static bool IsDamageStep(string phase) => phase == "COMBAT_DAMAGE" || phase == "COMBAT_FIRST_STRIKE_DAMAGE";

        /// <summary>Combat is behind us this turn (end of combat, second main, end step, cleanup).</summary>
        static bool PastCombat(string phase) =>
            phase == "COMBAT_END" || phase == "MAIN2" || phase == "END_OF_TURN" || phase == "CLEANUP";

        /// <summary>
        /// Before combat damage is applied: every attacker swings at what it hits (its first blocker, else the
        /// player or planeswalker it attacks), one after another, and blockers swing back. The damage state is applied
        /// as the last swing lands, so the numbers and deaths come with the hits.
        /// </summary>
        public float Before(StateMessage current, StateMessage next)
        {
            // The top of the stack is resolving: it gets its reading time first, then its effect.
            bool topLeaves = current != null && next != null && current.stack.Count > 0 && !next.stack.Any(x => x.id == current.stack[0].id);
            float read = topLeaves ? Mathf.Max(0f, spotlightReadable - Anim.Now) : 0f;
            // Not even drawn yet (its state and its resolution arrived back to back): give it its full showcase.
            if (topLeaves && spotlightItemId != current.stack[0].id)
                read = Anim.Flight + (session.MyPlayerIds.Contains(current.stack[0].controllerId) ? 0.12f : 0.55f + 0.05f);
            float strike = ResolveStrike(current, next, read);
            if (strike <= 0) FlushVerdicts();
            // A verdict stamped on it or on what it countered is read before the cards leave.
            if (topLeaves && stampReadable > Anim.Now) read = Mathf.Max(read, stampReadable - Anim.Now);
            float resolve = Mathf.Max(read, strike);
            travelContact.Begin(next);
            float combat = CombatBefore(current, next);
            // A new turn waits until cards still leaving (a warp exile at end of turn, a death) have landed,
            // then a short breath, so the turn banner never plays on top of them.
            float turn = current != null && next != null && next.turn != current.turn ? Anim.BusyLeft + (Anim.BusyLeft > 0 ? 0.12f : 0) : 0;
            // A new spell or ability takes the spotlight only after the last one has finished leaving it.
            int curTop = current != null && current.stack.Count > 0 ? current.stack[0].id : -1;
            int nextTop = next != null && next.stack.Count > 0 ? next.stack[0].id : -1;
            float stack = nextTop >= 0 && nextTop != curTop && Anim.BusyLeft > 0 ? Anim.BusyLeft + 0.1f : 0;
            float lead = Mathf.Max(Mathf.Max(resolve, combat), Mathf.Max(turn, stack));
            if (lead > 0)
                MTGFabric.Game.Latency.Reason(lead == resolve ? (read >= resolve ? "before:read-spotlight" : "before:resolve-strike")
                    : lead == combat ? "before:combat-swing" : lead == turn ? "before:turn-waits-busy" : "before:stack-waits-busy", lead);
            return lead;
        }

        int lastStrikeItem = -1;

        /// <summary>
        /// A spell or ability with targets is about to resolve (it is gone from the next state): its effect shoots
        /// from the spotlight to each target first, and the result is applied as it hits. Cause, then effect.
        /// </summary>
        float ResolveStrike(StateMessage current, StateMessage next, float read)
        {
            if (current == null || current.stack.Count == 0) return 0;
            var top = current.stack[0];
            if (top.id == lastStrikeItem || session.Outcome(top.id) != "resolved") return 0;
            if (top.targetCardIds.Count + top.targetPlayerIds.Count + top.targetStackIds.Count == 0) { Anim.Mark("strike-skip-notargets"); return 0; }
            if (!stackAnchors.TryGetValue(top.id, out var from) || from == null || !from.gameObject.activeInHierarchy) { Anim.Mark("strike-skip-noanchor"); return 0; }
            lastStrikeItem = top.id;
            var color = KindColor(StackText.KindOf(top));
            if (top.source != null) color = SpellColor(top.source, color);
            var origin = from.TransformPoint(from.rect.center);
            int n = 0;
            // A creature this spell kills is gone before DamageChanges could show its number: show it at the hit.
            var alive = new HashSet<int>(next.players.SelectMany(p => p.battlefield).Select(c => c.id));
            var dealt = System.Text.RegularExpressions.Regex.Match((top.text ?? "") + " " + (top.source?.text ?? ""), @"deals (\d+) damage");
            int amount = dealt.Success ? int.Parse(dealt.Groups[1].Value) : 0;
            // A damage spell flies as a hot ember; anything else as a saturated bolt of its own colour
            // (the pale card tint read as a soft pink dot).
            Color.RGBToHSV(color, out float hue, out _, out _);
            var bolt = amount > 0 ? new Color(1f, 0.42f, 0.12f, 1f) : Color.HSVToRGB(hue, 0.75f, 1f);
            foreach (int id in top.targetCardIds)
            {
                var to = VisibleAnchor(id);
                if (to == null) continue;
                var w = to.GetComponent<CardWidget>();
                bool kills = amount > 0 && !alive.Contains(id);
                ManaOrb.Spawn(fxLayer, origin, to, bolt, read + n++ * 0.05f, 62, () =>
                {
                    if (w == null) return;
                    w.HitFlash();
                    w.Shake();
                    arrows.Clear(); // the arrow has done its job: the hit replaces it
                    Sparks.Burst(fxLayer, w.Motion.position, bolt, 14, 36f, 40f, 15f);
                    if (kills && fxLayer != null) FloatingNumber.Spawn(fxLayer, w.Motion.position, -amount, 84, 22f).Lasting(0.6f).Follow(w.Motion);
                    Sfx.Play("hit");
                });
            }
            foreach (int id in top.targetPlayerIds)
            {
                var to = Get(playerAnchors, id);
                if (to == null) continue;
                ManaOrb.Spawn(fxLayer, origin, to, bolt, read + n++ * 0.05f, 62, () =>
                {
                    if (to == null) return;
                    Juice.Punch(to, 0.2f);
                    Sparks.Burst(fxLayer, to.TransformPoint(to.rect.center), bolt, 14, 36f, 40f, 15f);
                    Sfx.Play("hit");
                });
            }
            // A spell or ability it targets on the stack (a counterspell's target): the bolt hits its card in the pile,
            // and what happened to it (COUNTERED) shows as it lands.
            bool verdicts = false;
            foreach (int id in top.targetStackIds)
            {
                var to = StackAnchor(id);
                if (to == null || !to.gameObject.activeInHierarchy || !stackRows.TryGetValue(id, out var row)) continue;
                verdicts |= pendingVerdicts.ContainsKey(id);
                int target = id;
                ManaOrb.Spawn(fxLayer, origin, to, bolt, read + n++ * 0.05f, 62, () =>
                {
                    if (row.Surface == null) return;
                    Sparks.Burst(fxLayer, row.Surface.rectTransform.TransformPoint(row.Surface.rectTransform.rect.center), bolt, 12, 36f, 40f, 15f);
                    Sfx.Play("hit");
                    if (pendingVerdicts.TryGetValue(target, out var v)) { pendingVerdicts.Remove(target); ShowRowVerdict(row, v.text, v.countered); }
                    else Juice.Punch(row.Surface.transform, 0.12f);
                });
            }
            if (n == 0) return 0;
            Anim.Mark("resolve-strike");
            // + a beat to see the hit before the result (longer when a verdict lands with it)
            return read + 0.09f + Anim.Strike + 0.05f * (n - 1) + (verdicts ? 0.6f : 0.06f);
        }

        /// <summary>The colour of a spell's effect: its own colour (red for Lightning Bolt...), else the kind's.</summary>
        static Color SpellColor(CardState c, Color fallback)
        {
            string cost = c.manaCost ?? "";
            foreach (char m in "RWBUG")
                if (cost.Contains("{" + m + "}") || cost.Contains(m + "}")) return ManaOrb.ColorOf(m);
            return fallback;
        }

        float CombatBefore(StateMessage current, StateMessage next)
        {
            // Forge often sends no state for the damage step itself (nobody stops there): the next state can already
            // be after combat. So: the last state with a combat, followed by the damage step or by no combat at all.
            // Never while attackers are still being declared ("Clear attackers" empties the combat too), and only
            // when the next state is damage or past combat.
            if (current == null || next == null) return 0;
            if (current.combat.Count == 0 || current.phase == "COMBAT_DECLARE_ATTACKERS")
            {
                strikes.Clear();
                travelBlocks.Clear();
                swingingUntil = 0;
                blows.Clear();
                if (current.combat.Count == 0) return 0;
            }
            // The blows land with the damage, not with the step: Forge may enter the damage step first and only deal
            // the damage after a question (a trampler's damage assignment, a replacement choice). Swinging at the
            // bare step showed hits, then the question, then the results.
            travelBlocks.Observe(current);
            if (current.turn == next.turn) travelBlocks.Observe(next);
            bool damage = IsDamageStep(next.phase) && DamageDealt(current, next);
            bool over = next.combat.Count == 0 && (next.turn != current.turn || PastCombat(next.phase));
            if (!damage && !over) return 0;
            bool first = next.phase == "COMBAT_FIRST_STRIKE_DAMAGE";
            int blowIndex = 0, i = 0;
            float gap = Mathf.Min(StrikeGap, 1.2f / Mathf.Max(1, current.combat.Count - 1));
            var lunging = new HashSet<int>();
            bool hitsPlayer = false;
            foreach (var a in current.combat)
            {
                if (a.defenderIsPlayer && !current.players.Any(p => p.id == a.defenderId && !p.lost)) continue;
                if (a.blockerIds.Count == 0 && current.phase == "COMBAT_DECLARE_ATTACKERS")
                {
                    var before = current.players.FirstOrDefault(p => p.id == a.defenderId);
                    var afterP = next.players.FirstOrDefault(p => p.id == a.defenderId);
                    if (a.defenderIsPlayer ? before == null || afterP == null || afterP.life >= before.life :
                        !CombatCardTravel.DirectPermanentHit(CombatCardTravel.Battlefield(current,a.defenderId), CombatCardTravel.Battlefield(next,a.defenderId))) continue;
                }
                if (!strikes.Start(a, first, session.FindCard)) continue;
                var attacker = VisibleAnchor(a.attackerId);
                RectTransform target = a.blockerIds.Count > 0 ? VisibleAnchor(a.blockerIds[0])
                    : a.defenderIsPlayer ? Get(playerAnchors, a.defenderId) : VisibleAnchor(a.defenderId);
                if (attacker == null || target == null) continue;
                float delay = i * gap;
                bool atPlayer = a.blockerIds.Count == 0 && a.defenderIsPlayer;
                if (CombatCardTravel.Direct(a) || (a.blockerIds.Count == 1 && CombatCardTravel.OneBlock(a,a.blockerIds[0])))
                {
                    int order = atPlayer ? blowIndex++ : 0;
                    bool eligible = a.blockerIds.Count == 1 || travelBlocks.AllowsDirect(a.attackerId);
                    var travel = i < CombatCardTravel.Limit && eligible ?
                        TravelAttack(current, a, attacker, target, delay, order) : null;
                    if (travel != null && !atPlayer)
                        travelContact.Add(frame => travel != null && travel.ArriveBeforeBoard(frame));
                    if (travel == null && eligible) FlashVisibleAttacker(current, a.attackerId, attacker, delay);
                }
                else Swing(attacker, target, 0.6f, delay);
                RememberBlow(a.attackerId, a.defenderIsPlayer ? a.defenderId : -1, a.blockerIds.Count > 0);
                foreach (int b in a.blockerIds) RememberBlow(b, -1, true);
                // One creature may block several attackers. Its second Strike used to
                // replace the first one before the first collision even happened.
                foreach (int b in a.blockerIds)
                    if (lunging.Add(b)) Swing(VisibleAnchor(b), attacker, 0.4f, delay);
                if (atPlayer) hitsPlayer = true;
                i++;
            }
            if (i == 0) return 0;
            holdAfterSwing = true;
            arrows.Clear(); // the arrows said who attacks whom; now the cards themselves show it
            phaseOverride = first ? "COMBAT_FIRST_STRIKE_DAMAGE" : "COMBAT_DAMAGE";
            phaseOverrideFor = current;
            RefreshTopBar(current);
            swingingUntil = Anim.Now + CardWidget.StrikeLength + gap * (i - 1) + DamageHold;
            blowsUntil = swingingUntil + 0.5f;
            RefreshPrompt(); // the attack or block button has done its work
            Anim.Mark("combat-damage");
            // Power is not damage (prevention, infect, replacement effects, trample).
            // Only LifeChanges and DamageChanges report numbers, from actual Forge deltas.
            return CardWidget.StrikeHit + gap * (i - 1) + (hitsPlayer ? 0.14f : 0f);
        }

        /// <summary>Did anything combat damage changes happen between two states: a life total or player counter
        /// (poison), marked damage, counters (infect, wither) or a permanent leaving the battlefield.</summary>
        static bool DamageDealt(StateMessage current, StateMessage next)
        {
            foreach (var p in next.players)
            {
                var q = current.players.FirstOrDefault(x => x.id == p.id);
                if (q == null) continue;
                if (q.life != p.life || CounterKey(q.counters) != CounterKey(p.counters)) return true;
            }
            var before = current.players.SelectMany(p => p.battlefield).ToDictionary(c => c.id);
            var after = next.players.SelectMany(p => p.battlefield).ToDictionary(c => c.id);
            foreach (var kv in before)
            {
                if (!after.TryGetValue(kv.Key, out var c)) return true;
                if (c.damage != kv.Value.damage || CounterKey(c.counters) != CounterKey(kv.Value.counters)) return true;
            }
            return false;
        }

        static string CounterKey(Dictionary<string, int> counters) =>
            counters == null ? "" : string.Join(",", counters.OrderBy(kv => kv.Key).Select(kv => kv.Key + kv.Value));

        /// <summary>After a state: hold a moment when attackers were just declared (see them come in) and after
        /// combat damage (see the numbers and what died) before the game moves on.</summary>
        public float After(StateMessage before, StateMessage now)
        {
            float hold = AfterHold(before, now, out string why);
            MTGFabric.Game.Latency.Reason(why, hold);
            return hold;
        }

        public bool Quiet(StateMessage current, StateMessage next) =>
            next.turn == current.turn && !next.gameOver && !current.gameOver && BoardKey(next) == BoardKey(current);

        /// <summary>Everything a state shows that can move or animate: cards in every zone (and their tapped state,
        /// numbers, counters, attachments), life, the stack and combat. Phase, priority and highlights are left out.</summary>
        static string BoardKey(StateMessage s)
        {
            var sb = new StringBuilder();
            foreach (var p in s.players)
            {
                sb.Append('P').Append(p.id).Append(':').Append(p.life).Append(',').Append(p.handCount).Append(',').Append(p.libraryCount)
                  .Append(',').Append(p.lost);
                if (p.counters != null) foreach (var kv in p.counters) sb.Append(kv.Key).Append(kv.Value);
                foreach (var kv in p.manaPool) sb.Append('m').Append(kv.Key).Append(kv.Value);
                foreach (var c in p.hand) sb.Append('h').Append(c.id);
                foreach (var c in p.battlefield)
                {
                    sb.Append('b').Append(c.id).Append(c.tapped ? 't' : 'u').Append(c.power).Append('/').Append(c.toughness)
                      .Append('d').Append(c.damage).Append('a').Append(c.attachedToId).Append(c.faceDown ? 'f' : 'o');
                    if (c.counters != null) foreach (var kv in c.counters) sb.Append(kv.Key).Append(kv.Value);
                }
                foreach (var c in p.graveyard) sb.Append('g').Append(c.id);
                foreach (var c in p.exile) sb.Append('x').Append(c.id);
                foreach (var c in p.command) sb.Append('c').Append(c.id);
            }
            foreach (var item in s.stack) sb.Append('s').Append(item.id);
            foreach (var a in s.combat)
            {
                sb.Append('k').Append(a.attackerId).Append('>').Append(a.defenderId);
                foreach (int b in a.blockerIds) sb.Append('B').Append(b);
            }
            return sb.ToString();
        }

        float AfterHold(StateMessage before, StateMessage now, out string why)
        {
            why = null;
            if (holdAfterSwing)
            {
                // Forge may send a damage-step state before the damage itself: no hold for that one (the blows would
                // land, then a second of nothing, then the results). The hold follows the state with the results.
                // (Likewise damage marked before the deaths it causes: the deaths come next, then the hold.)
                if (before != null && now.combat.Count > 0 && !now.gameOver && !before.players.SelectMany(p => p.battlefield).Any(c => !now.players.SelectMany(p => p.battlefield).Any(d => d.id == c.id))) return 0;
                holdAfterSwing = false;
                if (!now.gameOver) { why = "after:damage"; return DamageHold; }
            }
            if (before == null || now.gameOver) return 0;
            if (drawHoldUntil > Anim.Now) { why = "after:draw-reveal"; return drawHoldUntil - Anim.Now; }
            // A new turn: the banner gets the stage. Nothing else moves until it has been read (it is closing
            // by the time the game goes on).
            if (now.turn != before.turn && now.turn > 0) { why = "after:turn-banner"; return BannerHold + bannerDelay; }
            // Their attack comes in: a beat to see the attackers lean in before anything else (your own clicks
            // while declaring attackers are never held).
            bool theirs = session.Me != null && now.activePlayerId != session.Me.id;
            if (theirs && before.combat.Count == 0 && now.combat.Count > 0) { why = "after:their-attack"; return AttackHold; }
            // Their blocks: see who stands in front of whom before the blows fall (your own blocks are your clicks).
            var blocking = new HashSet<int>(before.combat.SelectMany(a => a.blockerIds));
            if (now.combat.SelectMany(a => a.blockerIds).Any(b => !blocking.Contains(b) && session.FindCard(b)?.controllerId != session.Me?.id))
            { why = "after:their-blocks"; return BlockHold; }
            return 0;
        }

        float bannerDelay, bannerEnd, swingingUntil;
        RectTransform phaseStrip;
        const float BannerLength = 0.82f;
        const float BannerHold = 0.74f, StrikeGap = 0.18f, DamageHold = 1.1f, AttackHold = 0.55f, BlockHold = 0.75f;
        readonly CombatStrikes strikes = new CombatStrikes();
        readonly CombatCardTravel.BlockHistory travelBlocks = new CombatCardTravel.BlockHistory();
        readonly CombatCardTravel.ContactFrame travelContact = new CombatCardTravel.ContactFrame();
        bool holdAfterSwing;

        public bool YieldBeforeApplying(StateMessage next) => travelContact.Yield(next,Time.frameCount);

        // Dense/cropped tables retain a small source cue if the exact public attacker is visible;
        // no proxy and no guessed destination effect.
        void FlashVisibleAttacker(StateMessage board, int id, RectTransform from, float delay)
        {
            if (!from || !fxLayer || Get(cardAnchors,id)!=from || !from.TryGetComponent<CardWidget>(out var w) ||
                !CombatCardTravel.PublicFace(w.Card,id,w.PileIds.Count) || !w.Turn ||
                !(w.Turn.Find("Frame") is RectTransform face)) return;
            var clip=new CombatCardTravel.Anchor(face,fxLayer);
            var hello=session.Hello;
            MainThread.After(delay,() =>
            {
                if (!w || !w.Turn || !face || face.parent!=w.Turn || !session.HasLivePublicSeatView || session.GameOver!=null ||
                    hello==null || !ReferenceEquals(hello,session.Hello) || !ReferenceEquals(board,session.State) ||
                    Get(cardAnchors,id)!=from || VisibleAnchor(id)!=from || !CombatCardTravel.PublicFace(w.Card,id,w.PileIds.Count) ||
                    CombatCardTravel.Battlefield(board,id)?.faceDown!=false || !clip.Visible()) return;
                w.HitFlash();
            });
        }

        // A direct attack or single assigned blocker gets a copy of the displayed face on
        // the effects layer. No real card is detached and no interaction travels with it.
        CombatCardTravel TravelAttack(StateMessage board, CombatEntry attack, RectTransform from, RectTransform target, float delay, int order)
        {
            var w=from ? from.GetComponent<CardWidget>() : null;
            bool blocker=attack.blockerIds.Count==1;
            bool atPlayer=!blocker && attack.defenderIsPlayer;
            var other=!atPlayer && target ? target.GetComponent<CardWidget>() : null;
            var hello=session.Hello;
            var originalView=view;
            int sourceId=attack.attackerId, targetId=blocker ? attack.blockerIds[0] : attack.defenderId;
            if (!w || !w.Turn || (!atPlayer && (!other || !other.Turn))) return null;
            var face=w.Turn.Find("Frame") as RectTransform;
            var dest=atPlayer ? target : other.Turn.Find("Frame") as RectTransform;
            if (!face || !dest) return null;
            string shown=w.Card?.name, set=w.Card?.setCode, number=w.Card?.number;
            bool Valid()
            {
                var live=session.State;
                if (root == null || !root.gameObject.activeInHierarchy || !session.HasLivePublicSeatView || hello == null ||
                    !ReferenceEquals(hello,session.Hello) || session.GameOver!=null || live==null || live.gameOver ||
                    view!=originalView || live.turn!=board.turn || !w || !face || !w.Turn || face.parent!=w.Turn ||
                    VisibleAnchor(sourceId)!=from || Get(cardAnchors,sourceId)!=from ||
                    !CombatCardTravel.PublicFace(w.Card, sourceId, w.PileIds.Count)) return false;
                var publicCard=CombatCardTravel.Battlefield(live,sourceId);
                if (publicCard == null || publicCard.faceDown || publicCard.name!=shown || publicCard.setCode!=set || publicCard.number!=number) return false;
                if (!CombatCardTravel.Tracks(live,board.turn,sourceId,targetId,atPlayer,blocker)) return false;
                if (atPlayer) return target && Get(playerAnchors,targetId)==target && session.FindPlayer(targetId)?.lost==false;
                var publicTarget=CombatCardTravel.Battlefield(live,targetId);
                return other && dest && other.Turn && dest.parent==other.Turn && publicTarget!=null && !publicTarget.faceDown &&
                    Get(cardAnchors,targetId)==target && VisibleAnchor(targetId)==target &&
                    CombatCardTravel.PublicFace(other.Card,targetId,other.PileIds.Count);
            }
            return CombatCardTravel.Show(fxLayer,face,dest,shown,atPlayer,delay,Valid,at =>
            {
                if (atPlayer) Juice.Punch(target,.23f); else other.HitFlash();
                Sfx.Play("hit");
                if (Anim.Reduced) return;
                if (!atPlayer)
                {
                    CombatFx.Clash(at,(dest.position-face.position).normalized,w.CardHeight*.6f);
                    ScreenShake.Play(tableRoot,5f);
                    return;
                }
                int power=Mathf.Max(1,w.Card?.power ?? 1);
                CombatFx.Struck(at,dest.TransformPoint(dest.rect.center),face.position,w.CardHeight*.6f,power);
                ScreenShake.Play(tableRoot,Mathf.Lerp(3f,9f,power/10f));
            });
        }

        // Blockers still meet their attacker as a reciprocal clash. Do not redirect a blocked
        // attack onto a portrait or permanent: assignment/trample are separate Forge events.
        void Swing(RectTransform from, RectTransform to, float share, float delay)
        {
            var w = from != null ? from.GetComponent<CardWidget>() : null;
            if (w == null || to == null) return;
            var tw = to.GetComponent<CardWidget>();
            Vector3 fromWorld = w.Motion.position;
            Vector3 toWorld = tw != null ? tw.Motion.position : to.TransformPoint(to.rect.center);
            float lossy = Mathf.Max(0.0001f, from.lossyScale.y);
            Vector3 d = toWorld - fromWorld;
            float len = d.magnitude;
            float stop = (HalfExtent(w, d) + (tw != null ? HalfExtent(tw, d) : Mathf.Min(to.rect.width, to.rect.height) * 0.5f * to.lossyScale.y / lossy)) * lossy + 8f * root.lossyScale.y;
            float gap = Mathf.Max(0f, len - stop);
            Vector3 world = len > 0.01f ? d / len * Mathf.Min(gap * share, 2f * w.CardHeight * lossy) : Vector3.zero;
            Vector3 direction = (toWorld - fromWorld).normalized;
            world = KeepOffStrip(w, fromWorld, world);
            Vector3 back = -direction * w.CardHeight * lossy * (share > .5f ? .23f : .13f);
            w.Strike(from.InverseTransformVector(world), delay, from.InverseTransformVector(back), share > .5f);
            Ui.GetOrAdd<DrawOnTop>(w.gameObject).For(delay + CardWidget.StrikeLength);
            {
                // Both sides of a clash flash at the moment of contact.
                MainThread.After(delay + CardWidget.StrikeHit, () =>
                {
                    if (w == null) return;
                    w.HitFlash();
                    if (share > 0.5f && fxLayer != null) // once per clash (the attacker's side)
                    {
                        Sfx.Play("hit");
                        // Where the two cards meet, not on the attacker's art.
                        var contact = tw != null ? Vector3.Lerp(w.Motion.position, tw.Motion.position, 0.5f) : w.Motion.position;
                        CombatFx.Clash(contact, direction, w.CardHeight * 0.6f);
                        ScreenShake.Play(tableRoot, 4f);
                    }
                });
            }
        }

        /// <summary>Half the card's size along a direction (wider when tapped sideways).</summary>
        static float HalfExtent(CardWidget w, Vector3 dir)
        {
            float h = w.CardHeight * 0.5f, wd = w.CardHeight * (CardWidget.BaseWidth / CardWidget.BaseHeight) * 0.5f;
            bool sideways = Mathf.Abs(Mathf.DeltaAngle(w.ShownTapAngle, 0)) > 45f;
            if (sideways) { float t = h; h = wd; wd = t; }
            Vector2 n = ((Vector2)dir).normalized;
            return Mathf.Abs(n.y) > Mathf.Abs(n.x) ? h : wd;
        }

        /// <summary>
        /// Cuts a move short so the card never covers the phase strip (or the turn number left of it): a blow stops at
        /// its edge.
        /// </summary>
        Vector3 KeepOffStrip(CardWidget w, Vector3 at, Vector3 move)
        {
            if (phaseStrip == null || Mathf.Abs(move.y) < 0.01f) return move;
            var c = new Vector3[4];
            phaseStrip.GetWorldCorners(c);
            // A blow may just touch the strip's edge at its peak (it is there for a few frames, then recoils).
            float margin = -12f * root.lossyScale.y;
            float bottom = c[0].y - margin, top = c[1].y + margin;
            float left = c[0].x - 160f * root.lossyScale.x, right = c[2].x; // the turn number stands left of the strip
            float lossy = w.transform.lossyScale.y;
            float half = HalfExtent(w, Vector3.up) * lossy, halfX = HalfExtent(w, Vector3.right) * lossy;
            if (at.x + move.x + halfX < left || at.x + move.x - halfX > right) return move;
            if (at.y > top + half - 0.5f && move.y < 0)
            {
                float allowed = Mathf.Min(0f, top + half - at.y); // how far down it may go (negative)
                if (move.y < allowed) move *= allowed / move.y;
            }
            else if (at.y < bottom - half + 0.5f && move.y > 0)
            {
                float allowed = Mathf.Max(0f, bottom - half - at.y);
                if (move.y > allowed) move *= allowed / move.y;
            }
            return move;
        }

        static readonly Color BlowLight = new Color(1f, 0.62f, 0.28f); // steel on steel: warm, never the jade of your own actions
        const float AttackStep = 0.36f; // the most a fighter steps forward, as a share of its height

        /// <summary>Life lost or gained floats up next to the player, with a hit sound for damage.</summary>
        /// <summary>
        /// Attackers and blockers step to the front of their mats, and each blocker stands across from the attacker it
        /// blocks, so who fights whom reads from where the cards are. Attackers first: blockers line up on them.
        /// </summary>
        void LineUpCombat(StateMessage s)
        {
            if (s.combat.Count == 0) return;
            var attackers = new HashSet<int>(s.combat.Select(a => a.attackerId));
            // A creature blocking several stands across from the first.
            var blocks = new Dictionary<int, CombatEntry>();
            foreach (var a in s.combat)
                foreach (int b in a.blockerIds)
                    if (!blocks.ContainsKey(b)) blocks[b] = a;
            float? Across(int id)
            {
                if (!blocks.TryGetValue(id, out var a)) return null;
                var attacker = VisibleAnchor(a.attackerId);
                var me = Get(cardAnchors, id);
                if (attacker == null || me == null) return null;
                // Several blockers of one attacker stand side by side, centred on it.
                var side = a.blockerIds.Where(b => blocks[b] == a).ToList();
                return attacker.position.x + (side.IndexOf(id) - (side.Count - 1) / 2f) * me.rect.width * 0.8f * me.lossyScale.x;
            }
            foreach (var (rows, up) in CombatRows())
                rows.Front.Line(attackers.Contains, _ => null, up);
            foreach (var (rows, up) in CombatRows())
                if (rows.Front.Holds(blocks.ContainsKey)) rows.Front.Line(id => attackers.Contains(id) || blocks.ContainsKey(id), Across, up);
        }

        IEnumerable<(BoardRows rows, bool up)> CombatRows()
        {
            yield return (myRows, true);
            foreach (var kv in panels) yield return (kv.Value.Rows, session.Allies.Any(p => p.id == kv.Key));
        }

        readonly Dictionary<int, int> lastDamage = new Dictionary<int, int>();

        /// <summary>A creature that takes damage shakes, flashes and shows the amount floating up ("-3").</summary>
        void DamageChanges(StateMessage s)
        {
            var seen = new HashSet<int>();
            foreach (var c in s.players.SelectMany(p => p.battlefield))
            {
                seen.Add(c.id);
                lastDamage.TryGetValue(c.id, out int before);
                if (c.damage > before && cardAnchors.TryGetValue(c.id, out var at) && at != null)
                {
                    // The power/toughness box changes live (toughness left, in red) and pops; no floating number.
                    var w = at.GetComponent<CardWidget>();
                    if (w != null)
                    {
                        w.Shake();
                        w.PopPowerToughness();
                        w.HitFlash();
                    }
                    // On the card that was hit, where it is drawn (a blocker may still be mid-swing), above its stats.
                    Vector3 hitAt = w != null ? w.Motion.position : at.TransformPoint(at.rect.center);
                    FloatingNumber.Spawn(fxLayer, hitAt + Vector3.up * (w != null ? w.CardHeight * w.transform.lossyScale.y * 0.12f : 0f), before - c.damage, 84, 22f).Lasting(0.5f).Follow(w != null ? w.Motion : null);
                    Anim.Mark("damage");
                    // The blow or spell that did it already threw the shockwave: only a glint where it bites.
                    FxQuad.Play(fxLayer, FxShape.Flare, hitAt, Vector2.one * Mathf.Max(at.rect.width, 80) * 1.8f, BlowLight, 0.24f);
                    Sfx.Play("damage");
                }
                lastDamage[c.id] = c.damage;
            }
            foreach (var id in lastDamage.Keys.Where(id => !seen.Contains(id)).ToList()) lastDamage.Remove(id);
        }

        StateMessage manaSeen;
        readonly HashSet<int> tappedBefore = new HashSet<int>();

        /// <summary>
        /// Mana travelling: every mana source that was just tapped sends an orb of its colour to what it pays for:
        /// the spell being cast, else the spell or ability on top of the stack, else its controller's mana pool.
        /// </summary>
        void ManaChanges(StateMessage s)
        {
            if (ReferenceEquals(s, manaSeen)) return;
            bool first = manaSeen == null;
            manaSeen = s;
            float delay = 0;
            var tappedNow = new HashSet<int>();
            int restored = 0;
            foreach (var p in s.players)
                foreach (var c in p.battlefield)
                {
                    if (!c.tapped)
                    {
                        if (!first && c.IsCreature && tappedBefore.Contains(c.id) && restored < 12
                            && cardAnchors.TryGetValue(c.id, out var ready) && ready != null)
                        {
                            restored++;
                            SpellPulse.Play(fxLayer, ready.position, Theme.Hex("#52E3D1"), 78, SpellPulse.Style.Restore);
                        }
                        continue;
                    }
                    tappedNow.Add(c.id);
                    if (first || tappedBefore.Contains(c.id) || !IsManaSource(c)) continue;
                    if (s.combat.Any(a => a.attackerId == c.id)) continue; // tapped to attack, not for mana
                    if (!cardAnchors.TryGetValue(c.id, out var at) || at == null) continue;
                    RectTransform target = null;
                    if ((casting != null || castingLingers) && castingHolder != null && castingHolder.gameObject.activeInHierarchy && session.MyPlayerIds.Contains(p.id))
                        target = castingHolder;
                    else if (s.stack.Count > 0 || session.MyPlayerIds.Contains(p.id))
                        target = spotlightCardSpot; // the spell is (or is about to be) in the spotlight: the mana goes to its card
                    else
                        target = Get(playerAnchors, p.id);
                    if (target == null) continue;
                    var color = ManaOrb.ColorOf(ManaColor(c));
                    var source = at.TransformPoint(at.rect.center);
                    ImpactRing.Spawn(fxLayer, source, Mathf.Max(at.rect.width, 60) * 1.1f, delay, color); // the land flares as it gives its mana
                    if (delay == 0) Anim.Mark("mana");
                    // The target card answers each orb: a flash and a little punch as the mana merges in.
                    var hit = target;
                    ManaOrb.Spawn(fxLayer, source, target, color, delay, Mathf.Clamp(at.rect.width * 0.6f, 44, 52), null, () =>
                    {
                        if (hit == null || fxLayer == null) return;
                        var card = (hit == spotlightCardSpot ? spotlight : hit).GetComponentInChildren<CardWidget>();
                        if (card != null) { card.HitFlash(Color.Lerp(color, Color.white, 0.55f)); Juice.Punch(card.transform, 0.06f); }
                    }, Icons.ManaGlyph(ManaColor(c).ToString()));
                    manaLandsAt = Mathf.Max(manaLandsAt, Anim.Now + delay + 0.06f + Anim.ManaFlight);
                    delay += 0.06f;
                }
            tappedBefore.Clear();
            tappedBefore.UnionWith(tappedNow);
        }

        /// <summary>A permanent that makes mana when tapped (lands, mana creatures and rocks).</summary>
        static bool IsManaSource(CardState c) =>
            c.IsLand || (c.text != null && System.Text.RegularExpressions.Regex.IsMatch(c.text, @"\{T\}[^.]*: Add"));

        /// <summary>The colour a mana source makes, as a mana letter (W U B R G, C for colourless).</summary>
        static char ManaColor(CardState c)
        {
            string t = (c.typeLine ?? "") + " " + c.name;
            if (t.Contains("Forest")) return 'G';
            if (t.Contains("Island")) return 'U';
            if (t.Contains("Swamp")) return 'B';
            if (t.Contains("Mountain")) return 'R';
            if (t.Contains("Plains")) return 'W';
            var m = c.text == null ? null : System.Text.RegularExpressions.Regex.Match(c.text, @"Add \{([WUBRGC])\}");
            return m != null && m.Success ? m.Groups[1].Value[0] : 'C';
        }

        readonly Dictionary<int, (FloatingNumber number, int total, float at)> lifeRuns = new Dictionary<int, (FloatingNumber, int, float)>();
        readonly Dictionary<int, (FloatingNumber number, int total, float at)> commanderLifeRuns = new Dictionary<int, (FloatingNumber, int, float)>();
        readonly CommanderLifePaint commanderLifePaint = new CommanderLifePaint();
        readonly List<GameObject> commanderLifeFlashes = new List<GameObject>();
        RectTransform commanderLifeFxLayer;
        bool lifePaintDisposed;

        // A reconnect leaves the old board in Session until a new one is applied. The first
        // live board from a new connection sets the counter baseline, not a replayed effect.
        sealed class CommanderLifePaint
        {
            internal sealed class Cue
            {
                internal readonly int Life;
                internal Cue(int life) { Life = life; }
            }

            readonly Dictionary<int, Cue> pending = new Dictionary<int, Cue>();
            readonly List<int> staleSeats = new List<int>();
            System.WeakReference<HelloMessage> connection;
            int wireSeat;
            BoardView boardView;
            internal bool HasBaseline => connection != null;
            internal int Generation { get; private set; }

            internal bool Matches(HelloMessage hello, bool live, BoardView currentView, int generation) =>
                live && hello != null && hello.seat == wireSeat && currentView == boardView && generation == Generation &&
                connection != null && connection.TryGetTarget(out var before) && ReferenceEquals(before, hello);

            internal bool Observe(HelloMessage hello, bool live, BoardView currentView)
            {
                if (Matches(hello, live, currentView, Generation)) return true;
                Forget();
                if (live && hello != null)
                {
                    wireSeat = hello.seat;
                    boardView = currentView;
                    connection = new System.WeakReference<HelloMessage>(hello);
                }
                return false;
            }

            internal bool HasCue(int id) => pending.ContainsKey(id);
            internal Cue QueueCue(int id, int life) => pending[id] = new Cue(life);

            internal static bool RawSeatMatches(PlayerState current, int id, int life) =>
                current != null && current.id == id && id >= 0 && !current.lost && current.life == life;

            internal void PruneCues(List<PlayerState> players)
            {
                if (pending.Count == 0) return;
                staleSeats.Clear();
                foreach (var entry in pending)
                    if (players == null || !players.Exists(p => RawSeatMatches(p, entry.Key, entry.Value.Life)))
                        staleSeats.Add(entry.Key);
                foreach (int id in staleSeats) pending.Remove(id);
            }

            internal bool ConsumeCue(int id, Cue expected, PlayerState current)
            {
                if (!pending.TryGetValue(id, out var cue) || !ReferenceEquals(cue, expected)) return false;
                pending.Remove(id);
                return RawSeatMatches(current, id, cue.Life);
            }

            internal void Forget()
            {
                pending.Clear();
                if (connection == null) return;
                connection = null;
                Generation++;
            }
        }

        bool LiveCommanderLifeBoard(StateMessage state) =>
            !lifePaintDisposed && CommanderSeats && session.HasLivePublicSeatView &&
            state?.gameOver == false && session.GameOver == null;

        bool ObserveCommanderLifeBoard(StateMessage state)
        {
            bool live = LiveCommanderLifeBoard(state);
            bool same = commanderLifePaint.Observe(session.Hello, live, view);
            if (same) commanderLifePaint.PruneCues(state.players);
            else ClearCommanderLifeVisuals();
            return same;
        }

        void ClearCommanderLifePaint()
        {
            commanderLifePaint.Forget();
            ClearCommanderLifeVisuals();
        }

        void ClearCommanderLifeVisuals()
        {
            if (commanderLifeFxLayer != null)
            {
                HideLifeEffect(commanderLifeFxLayer.gameObject);
                commanderLifeFxLayer = null;
            }
            foreach (var flash in commanderLifeFlashes) HideLifeEffect(flash);
            commanderLifeFlashes.Clear();
            commanderLifeRuns.Clear();
        }

        static void HideLifeEffect(GameObject effect)
        {
            if (effect == null) return;
            effect.SetActive(false);
            Object.Destroy(effect);
        }

        // A display-only child with the same bounds. All life-only numbers and echoes (including
        // replaced runs and shared Sparks for this child) disappear together, not other table FX.
        RectTransform LifeEffectLayer(bool commander)
        {
            if (!commander) return fxLayer;
            if (commanderLifeFxLayer == null)
                commanderLifeFxLayer = Ui.Stretch(Ui.Rect(fxLayer, "Commander life effects"));
            return commanderLifeFxLayer;
        }

        // Commander labels are always the current public snapshot, even while an FX cue is
        // delayed. Only other formats keep the older held-count presentation.
        static int LifeBadgeValue(bool commander, int life, int? legacyHeld) =>
            !commander && legacyHeld.HasValue ? legacyHeld.Value : life;

        int DisplayedLife(PlayerState p) =>
            LifeBadgeValue(CommanderSeats, p.life, shownLife.TryGetValue(p.id, out int held) ? held : (int?)null);

        void LifeChanges(StateMessage s, bool commander, bool animate)
        {
            // Keep the ordinary per-snapshot life record and the other formats' presentation intact.
            var runs = commander ? commanderLifeRuns : lifeRuns;
            int generation = commanderLifePaint.Generation;
            bool MayShow() => commander
                ? commanderLifePaint.Matches(session.Hello, LiveCommanderLifeBoard(session.State), view, generation)
                : !CommanderSeats;
            foreach (var p in s.players)
            {
                if (animate && lastLife.TryGetValue(p.id, out int before) && before != p.life &&
                    playerAnchors.TryGetValue(p.id, out var at) && at != null)
                {
                    // Big, on the portrait (art, not information), never over the name or the life total itself.
                    // Yours (at the bottom) rises off the portrait; one at the top edge only drifts a little.
                    bool top = at.position.y > root.position.y;
                    int id = p.id, life = p.life;
                    System.Action show = () =>
                    {
                        // Looked up again: a delayed change (below) outlives the badge it was seen on, which is
                        // rebuilt as soon as its life differs. The old portrait made the number silently vanish.
                        if (!MayShow() || commander && !CommanderLifePaint.RawSeatMatches(session.FindPlayer(id), id, life)) return;
                        var portrait = Get(playerAnchors, id);
                        if (portrait == null) return;
                        var effects = LifeEffectLayer(commander);
                        CombatEcho(id, portrait, life - before, effects, commander ? MayShow : (System.Func<bool>)null);
                        // A quick run of gains or losses (twelve Soul Warden triggers) counts up on one number,
                        // +1, +2, +3..., instead of a pile of numbers over each other.
                        int delta = life - before;
                        if (runs.TryGetValue(id, out var run) && run.number != null && Anim.Now - run.at < 1.0f
                            && System.Math.Sign(run.total) == System.Math.Sign(delta))
                        {
                            run.total += delta;
                            run.number.Retext((run.total > 0 ? "+" : "") + run.total);
                            run.at = Anim.Now;
                            runs[id] = run;
                        }
                        else runs[id] = (FloatingNumber.Spawn(effects, LifeNumberAt(portrait), delta, 92, top ? 10f : 40f), delta, Anim.Now);
                        if (!commander && lifeLabels.TryGetValue(id, out var label) && label != null) label.text = life.ToString();
                        // The life plate punches and flashes: red for damage, green for life gained.
                        var plate = portrait.parent != null ? portrait.parent.Find("Life " + id) : null;
                        if (plate != null)
                        {
                            Juice.Punch(plate, 0.35f);
                            var flashImg = Ui.Panel(plate, "Life Flash", life < before ? new Color(1f, 0.25f, 0.25f, 0.7f) : new Color(0.3f, 1f, 0.5f, 0.6f), false);
                            Ui.Round(flashImg);
                            Ui.Stretch(flashImg.rectTransform);
                            flashImg.gameObject.AddComponent<FadeOut>().Duration = 0.6f;
                            if (commander)
                            {
                                commanderLifeFlashes.RemoveAll(f => f == null);
                                commanderLifeFlashes.Add(flashImg.gameObject);
                            }
                        }
                        if (life < before) Sfx.Play("damage");
                        else if (life > before) SpellPulse.Play(effects, portrait.position, Theme.Hex("#5CE89C"), 112, SpellPulse.Style.Restore);
                    };
                    // If a removal and life change arrive together, its visual can play first (not in a fight: there
                    // the blow that costs life has just been seen to land).
                    // In Commander that delays only the feedback, never the authoritative total.
                    bool pending = commander ? commanderLifePaint.HasCue(id) : shownLife.ContainsKey(id);
                    if (MayShow() && !pending && Anim.Now > blowsUntil && battlefieldBefore.Any(c => !battlefieldNow.Contains(c)) &&
                        (!commander || CommanderLifePaint.RawSeatMatches(p, id, life)))
                    {
                        var token = commander ? commanderLifePaint.QueueCue(id, life) : null;
                        if (!commander)
                        {
                            shownLife[id] = before;
                            if (lifeLabels.TryGetValue(id, out var held) && held != null) held.text = before.ToString();
                        }
                        MainThread.After(0.5f, () =>
                        {
                            if (commander)
                            {
                                if (!MayShow() || !commanderLifePaint.ConsumeCue(id, token, session.FindPlayer(id))) return;
                            }
                            else if (shownLife.TryGetValue(id, out int v) && v == before) shownLife.Remove(id);
                            show();
                        });
                    }
                    else show();
                }
                lastLife[p.id] = p.life;
            }
        }

        /// <summary>A creature that swung in the last damage step, and what its keywords may show when a life total
        /// actually changes (never predicted: the echo only plays on a confirmed life change).</summary>
        struct Blow
        {
            public int card, controller, defender;
            public bool blocked, lifelink, trample, commander;
        }

        readonly List<Blow> blows = new List<Blow>();
        float blowsUntil;

        void RememberBlow(int cardId, int defenderPlayer, bool blocked)
        {
            var c = session.FindCard(cardId);
            if (c == null || blows.Any(b => b.card == cardId)) return;
            blows.Add(new Blow
            {
                card = cardId, controller = c.controllerId, defender = defenderPlayer, blocked = blocked,
                lifelink = c.HasKeyword("Lifelink"), trample = c.HasKeyword("Trample"), commander = c.commander
            });
        }

        /// <summary>
        /// Combat keywords, shown by what they did (GDD 4.3): a life total that just changed in the damage step is
        /// traced back to the creatures that can explain it. Lifelink: a gold mote flies from the creature to its
        /// controller as the life comes in. Trample: a blocked trampler's blow carries on past the blocker to the
        /// player who lost life. Commander damage: a gold crown flare on the portrait. Decoration only: the number
        /// and life total come from Forge, and nothing plays without a real change.
        /// </summary>
        void CombatEcho(int playerId, RectTransform portrait, int delta, RectTransform effects, System.Func<bool> mayContinue)
        {
            if (Anim.Reduced || effects == null || Anim.Now > blowsUntil || delta == 0) return;
            foreach (var b in blows)
            {
                var from = VisibleAnchor(b.card);
                var w = from != null ? from.GetComponent<CardWidget>() : null;
                Vector3 at = w != null ? w.Motion.position : from != null ? from.TransformPoint(from.rect.center) : Vector3.zero;
                if (delta > 0 && b.lifelink && b.controller == playerId && from != null)
                    ManaOrb.Spawn(effects, at, portrait, new Color(1f, 0.84f, 0.36f), 0f, 34f, () =>
                    {
                        if (portrait == null || mayContinue?.Invoke() == false) return;
                        SpellPulse.Play(effects, portrait.TransformPoint(portrait.rect.center), Theme.Hex("#8FE8BF"), 70, SpellPulse.Style.Restore);
                    });
                if (delta < 0 && b.defender == playerId && b.trample && b.blocked && from != null)
                    Slash.Spawn(effects, at, portrait, new Color(1f, 0.55f, 0.2f), () =>
                    {
                        if (portrait == null || mayContinue?.Invoke() == false) return;
                        CombatFx.Struck(portrait.TransformPoint(portrait.rect.center), portrait.TransformPoint(portrait.rect.center), at, 100f, 2);
                    });
                if (delta < 0 && b.defender == playerId && b.commander && !b.blocked)
                {
                    Vector3 p = portrait.TransformPoint(portrait.rect.center);
                    SpellPulse.Play(effects, p, Theme.Hex("#6FDCA8"), 120, SpellPulse.Style.Restore);
                    Sparks.Burst(effects, p, new Color(0.62f, 0.95f, 0.78f), 10, 50f, 50f, 12f);
                }
            }
        }

        /// <summary>
        /// Where a life change number pops: beside the portrait, toward the table (the portrait sits in a corner: on
        /// it, half the number was off screen or lost on the art).
        /// </summary>
        Vector3 LifeNumberAt(RectTransform at)
        {
            // Off the portrait toward the table (above yours, below theirs): clear of the name and counts beside it.
            bool top = at.position.y > root.position.y;
            // Up and to the right of it: clear of the attack badge on its top edge and the name beside it.
            float up = at.rect.height * at.lossyScale.y * 1.05f + 20f * root.lossyScale.y;
            return at.TransformPoint(at.rect.center) + new Vector3(at.rect.width * at.lossyScale.x * 0.9f, top ? -up : up, 0);
        }

        /// <summary>The card under the pointer (P picks its art), or null.</summary>
        public string HoveredCardName { get; private set; }

        int lastHoverSoundId = int.MinValue;
        float lastHoverSoundAt;

        void ShowPreview(CardWidget w)
        {
            // The same card "entered" again because it was redrawn under the pointer: no second sound.
            int id = w.Card?.id ?? int.MinValue;
            if (id != lastHoverSoundId || Anim.Now - lastHoverSoundAt > 0.4f) Sfx.Play("hover");
            lastHoverSoundId = id;
            lastHoverSoundAt = Anim.Now;
            HoveredCardName = w.Card != null && !w.Card.faceDown ? w.Card.name : null;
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
            if (gameSettings != null && gameSettings.IsOpen) return gameSettings.Root;
            if (yieldOptions != null && yieldOptions.IsOpen) return yieldOptions.Root;
            if (requestDialog != null && requestDialog.IsOpen) return requestDialog.Root;
            if (picker != null && picker.gameObject.activeSelf) return picker;
            if (decision != null && decision.gameObject.activeSelf) return decision;
            return null;
        }
        void HidePreview(CardWidget w)
        {
            preview.HideSoon(); // a moment's grace: a redrawn card re-enters at once and the preview just stays
            if (w != null && w.Card != null && w.Card.name == HoveredCardName) HoveredCardName = null;
        }

        void ArtChanged(string cardName) => Refresh(); // widgets redraw (their key includes the art version)

        /// <summary>The game's screen is going away: stop listening to the card-wide events.</summary>
        void ShowDetails(CardState c)
        {
            preview.Hide();
            var st = session.State;
            var hello = session.Hello;
            var compare = new CardDetails.Compare { CanPin = MTGFabric.Game.CardComparison.CanPin(hello, st, c) };
            compare.IsPinned = comparison.TryGetPinned(hello, st, out var pinned) && pinned.Id == c.id;
            if (!compare.IsPinned && comparison.TryCompare(hello, st, c, out var reference, out _)) compare.Pinned = reference;
            compare.TogglePin = () =>
            {
                if (compare.IsPinned) comparison.Clear();
                else comparison.TryPin(session.Hello, session.State, c);
            };
            CardDetails.Show(tableRoot.parent, c, LiveInfo(c), compare);
        }

        /// <summary>The card pinned for comparison (GDD D70): revalidated on every board, gone when the card is.</summary>
        readonly MTGFabric.Game.CardComparison comparison = new MTGFabric.Game.CardComparison();

        public void Dispose()
        {
            millOwnerClosed = true;
            lifePaintDisposed = true;
            ClearCommanderLifePaint();
            comparison.Clear();
            CardWidget.HoverStarted -= ShowPreview;
            CardWidget.HoverEnded -= HidePreview;
            CardWidget.DetailsRequested -= ShowDetails;
            CardDetails.Close();
            Cards.PreferredPrintings.Changed -= ArtChanged;
        }

        /// <summary>The "How to play" page (Help button, F1).</summary>
        DevPanel devPanel;

        /// <summary>Test table: the developer tools panel (F2). Only for local games started from the Test table.</summary>
        public void EnableDevTools(string boardFile, string saveFolder) =>
            devPanel = new DevPanel(root, session, boardFile, saveFolder, () => onRematch());

        public void ToggleDevTools() => devPanel?.Toggle();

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
            if (gameSettings != null && gameSettings.IsOpen) { gameSettings.Close(); return; }
            if (yieldOptions != null && yieldOptions.IsOpen) { yieldOptions.Close(); return; }
            if (viewPlayerId >= 0) { viewPlayerId = -1; Refresh(); return; }
            if (gearMenu.gameObject.activeSelf) { ToggleGearMenu(); return; }
            // Something in progress (a spell being cast, a choice): Forge's Cancel. Otherwise the menu, as in Arena.
            if (session.Buttons.cancel.enabled && session.Prompt?.message?.StartsWith("Priority:") != true) session.PressCancel();
            else if (OpenMenu != null) OpenMenu();
            else ToggleGearMenu();
        }

        static RectTransform Get(Dictionary<(int player, string zone), RectTransform> map, (int, string) key) =>
            map.TryGetValue(key, out var rt) ? rt : null;

        void RefreshMe(StateMessage s)
        {
            var me = session.Me;
            if (me == null) return;
            bool targetable = session.Selection.selectablePlayerIds.Contains(me.id);
            // Rebuilt only when something it shows changed (like the opponents' badges): your badge and mana pool
            // were rebuilt for every message from Forge.
            bool paying = session.Prompt?.payingMana == true;
            string myKey = InfoKey(me, targetable) + "|pool" + paying + string.Join(",", me.manaPool.Select(kv => kv.Key + kv.Value));
            if (Unchanged(myInfoBar, myKey)) Reanchor(myInfoBar, me.id);
            else
            {
            Ui.Clear(myInfoBar);
            myHeroIcon = null;
            PlayerInfo(myInfoBar, me, targetable);
            if (me.manaPool.Count > 0)
            {
                var pool = Ui.Rect(myInfoBar, "Mana Pool");
                Ui.Anchor(pool, 0, 0, 1, 0);
                pool.sizeDelta = new Vector2(0, 30);
                pool.anchoredPosition = new Vector2(0, -16); // just under the badge
                Ui.HRow(pool, 4, 0, TextAnchor.MiddleLeft);
                foreach (var kv in me.manaPool)
                {
                    string color = kv.Key;
                    var b = Ui.Button(pool, kv.Value + " " + Icons.ManaCost("{" + color + "}"), () => session.UseMana(color), 16, "Spend " + color);
                    Ui.Size(b, 48, 30, 0, 0);
                    b.interactable = paying;
                    if (paying)
                    {
                        b.GetComponent<Image>().color = Theme.PanelActive;
                        Ui.GetOrAdd<Outline>(b.gameObject).effectColor = Tokens.Main(UiState.Playable);
                    }
                    Tooltip.Attach(b.GetComponent<Image>(), paying
                        ? "Spend one mana. Source restrictions still apply."
                        : "Choose a spell or ability first. Spend this mana when paying its cost.");
                }
            }
            }

            FillRows(myRows, me, true, true, 2.1f * TableScale);
            RefreshPiles(myPiles, me, PileScale);

            // Command zone: commanders waiting to be cast, with their tax.
            var commanders = me.command.Where(c => me.commanderIds.Contains(c.id)).ToList();
            commandZone.parent.Find("Empty").gameObject.SetActive(commanders.Count == 0);
            // No commanders at this table (Campaign, other formats): no pedestal at all.
            commandZone.parent.gameObject.SetActive(s.players.Any(x => x.commanderIds.Count > 0));
            var taxes = new List<string>();
            foreach (var c in commanders)
            {
                var w = pool.Get(c.id, commandZone);
                BattlefieldDrag.Detach(w);
                var lit = session.HighlightFor(c.id);
                w.Bind(c, lit, commanders.Count > 1 ? HandScale * 0.85f : HandScale, commandDock: true);
                // Like a hand card: hover lifts it into view, dragging it up casts it.
                HandCard.Attach(w, (RectTransform)myHand.parent, 0, 1, () => ClickCard(c), _ => { }, lit == CardHighlight.Playable);
                me.commanderCasts.TryGetValue(c.id.ToString(), out int casts);
                if (casts > 0) taxes.Add("+" + 2 * casts);
            }
            TaxBadge((RectTransform)commandZone.parent, string.Join(" ", taxes));

            RefreshHand(me);
        }

        const float HandStep = CardWidget.BaseWidth * HandScale * 0.86f;

        // MiddleCenter moves the fan left by half the extra right padding. Spend only unused
        // space, never change the card step, and keep the existing two-unit gutters for a full hand.
        static int HandRightPadding(bool align, int count, float width)
        {
            const int gutter = 2;
            if (!align || count < 1) return gutter;
            const float right = CommandRight + HandCell + CommandGap;
            // Refresh is state-driven. Cap slack at AspectScaler's narrowest canvas (less the
            // hand's two 2-unit margins) so shrinking an ultrawide before the next state is safe.
            const float narrowest = 1080f * (16f / 9f - 0.01f) - 4 - HandLeft - right;
            float spare = Mathf.Min(width, narrowest) - 2 * gutter - HandCell - (count - 1) * HandStep;
            return gutter + Mathf.Clamp(Mathf.FloorToInt(spare), 0, Mathf.RoundToInt(StackRail + HandLeft - right));
        }

        CardWidget responseHandCard;

        void RefreshHand(PlayerState me)
        {
            // Hand: overlapping fan (each card shows ~70% of its width), tighter when it would not fit.
            float cell = HandCell, width = myHand.rect.width;
            int total = me.hand.Count;
            var row = myHand.GetComponent<HorizontalLayoutGroup>();
            bool focusCommander = view == BoardView.Focus && CommanderSeats;
            int right = Mathf.RoundToInt(Mathf.Lerp(HandRightPadding(focusCommander, total, width), 2, wide));
            var pad = row.padding;
            if (pad.right != right) row.padding = new RectOffset(pad.left, right, pad.top, pad.bottom);
            row.spacing = total <= 1 ? 0 : Mathf.Min(HandStep - cell, (width - total * cell) / (total - 1));
            var previousResponse = responseHandCard;
            responseHandCard = null;
            int? responseId = CommanderHandResponse.EligibleCard(QuietCommanderActions,
                session.IsConnected && session.GameOver == null && session.PendingRequest == null && session.Buttons.ok.enabled && !Decision(),
                session.State, me, session.Prompt, session.Selection);
            bool anyPlayable = me.hand.Any(c => session.HighlightFor(c.id) == CardHighlight.Playable);
            for (int i = 0; i < me.hand.Count; i++)
            {
                var c = me.hand[i];
                var widget = pool.Get(c.id, myHand);
                BattlefieldDrag.Detach(widget);
                widget.Bind(c, session.HighlightFor(c.id), HandScale);
                if (responseId == c.id) responseHandCard = widget;
                // While something in hand is playable, the rest is dimmed so the options stand out.
                var group = Ui.GetOrAdd<CanvasGroup>(widget.Motion.gameObject);
                group.alpha = anyPlayable && session.HighlightFor(c.id) == CardHighlight.None ? 0.75f : 1f;
                int handSize = me.hand.Count;
                HandCard.Attach(widget, (RectTransform)myHand.parent, i, total, () => ClickCard(c),
                    index => session.ReorderHand(c.id, Mathf.Min(index, handSize - 1)),
                    session.HighlightFor(c.id) == CardHighlight.Playable, fitFan: focusCommander);
            }
            if (previousResponse != null && previousResponse != responseHandCard) previousResponse.SetResponseEdge(false);
        }

        const float HandScale = 1.75f * TableScale; // a big hand: cards read without hovering

        /// <summary>Commander tax over the command zone, e.g. "+2" (above the card, which sits partly below the screen).</summary>
        static void TaxBadge(RectTransform zone, string tax)
        {
            var old = zone.Find("Tax");
            if (old != null) Object.Destroy(old.gameObject);
            if (string.IsNullOrEmpty(tax)) return;
            var badge = Ui.Panel(zone, "Tax", new Color(0.12f, 0.1f, 0.05f, 0.92f), false);
            badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(0.5f, 1);
            badge.rectTransform.pivot = new Vector2(0.5f, 0);
            badge.rectTransform.sizeDelta = new Vector2(64, 22);
            badge.rectTransform.anchoredPosition = new Vector2(0, 2);
            var t = Ui.Text(badge.transform, Icons.Game(Icons.Crown, "#6FDCA8") + " " + tax, 15, Color.white, TextAlignmentOptions.Center);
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
            const float size = 76; // in a carved border, 88 over all

            CommanderSeatInlay.Name(col);

            // Portrait in a ring (left), life on a plate across its foot.
            var ringColor = chosen ? Tokens.Main(UiState.Selected) : targetable ? Theme.Selectable
                : active ? Theme.Gold : eclipse ? EclipseInk : Theme.Steel;
            var ring = Ui.Panel(col, "Ring " + id, ringColor);
            ring.sprite = Theme.Circle;
            var ringRt = ring.rectTransform;
            ringRt.anchorMin = ringRt.anchorMax = ringRt.pivot = new Vector2(0, 1);
            ringRt.sizeDelta = new Vector2(size + 12, size + 12);
            ringRt.anchoredPosition = new Vector2(0, 0);
            if (active || targetable)
            {
                var glow = new Color(ringColor.r, ringColor.g, ringColor.b, 0.55f);
                CommanderSeatInlay.Aura(ringRt, glow); // The underlying portrait is circular at every table size.
            }
            var face = Ui.Panel(ring.transform, "Portrait", new Color(0.11f, 0.126f, 0.117f), false);
            face.sprite = Theme.Circle;
            face.rectTransform.anchorMin = face.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            face.rectTransform.sizeDelta = new Vector2(size, size);
            face.gameObject.AddComponent<Mask>();
            // Their border from Personalize, carved: it also covers the mask's stair-steps.
            var border = Ui.Rect(ring.transform, "Border").gameObject.AddComponent<RawImage>();
            border.raycastTarget = false;
            border.texture = ProfileLook.Border(BorderOf(p));
            border.enabled = border.texture != null;
            border.rectTransform.sizeDelta = Vector2.one * (size * ProfileLook.BorderScale);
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
            if (panels.TryGetValue(id, out var remotePanel) && col == remotePanel.Info)
                remotePanel.Cosmetics.BindPortrait(face.rectTransform);
            // Your own portrait opens the emotes (as in Arena), unless Forge is asking you to pick a player.
            Ui.Clickable(ring.gameObject, () =>
            {
                if (id == session.Me?.id && !session.Selection.selectablePlayerIds.Contains(id) && !CanPayLife()) ToggleEmotes();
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
            var plate = Ui.Panel(col, "Life " + id, Color.white, false);
            var plateRt = plate.rectTransform;
            plateRt.anchorMin = plateRt.anchorMax = plateRt.pivot = new Vector2(0, 1);
            plateRt.sizeDelta = new Vector2(size + 12, 44); // life is the number you read most: big
            plateRt.anchoredPosition = new Vector2(-2, -size + 6);
            CommanderSeatInlay.Life(plate, low);
            var life = Ui.Text(plate.transform, DisplayedLife(p).ToString(), eclipse ? 40 : 36, eclipse ? EclipseIvory : Color.white, TextAlignmentOptions.Center);
            if (Theme.Display != null) life.font = Theme.Display;
            lifeLabels[id] = life;
            life.fontStyle = FontStyles.Bold;
            life.textWrappingMode = TextWrappingModes.NoWrap;
            life.overflowMode = TextOverflowModes.Overflow; // Cinzel's tall line box is larger than the plate
            Ui.Stretch(life.rectTransform, 0, 0, 0, 2);

            CommanderSeatType.Life(life);

            // Right of the portrait: name, counts, then zones and the command zone. The text is a click target too.
            float x = size + 18;
            string nameOnSeat = p.id == session.Me?.id ? "You" : Short(p.name);
            const string gap = CommanderSeatType.Gap;
            var sb = new StringBuilder();
            sb.Append("<color=#BCB5A8>");
            sb.Append(Icons.Game(Icons.Cards)).Append(' ').Append(p.handCount).Append("</color>"); // the library's count is on the library
            foreach (var kv in p.counters)
            {
                if (kv.Key == "POISON") { sb.Append(gap).Append(Icons.Game(Icons.Poison, "#A3E635")).Append(" <b>").Append(kv.Value).Append("</b>"); continue; }
                // Energy, experience, rad, tickets...: the counter's symbol where the Mana font has one, else its name.
                string name = kv.Key.Length > 0 ? kv.Key.Substring(0, 1) + kv.Key.Substring(1).ToLowerInvariant() : kv.Key;
                string glyph = name == "Energy" ? "\ue907" : Icons.CounterGlyph(name); // {E}: the Mana font's energy symbol
                sb.Append(gap).Append(glyph != null ? Icons.Mana(glyph, "#6FDCA8") : name.ToLowerInvariant()).Append(' ').Append(kv.Value);
            }
            foreach (var kv in p.commanderCasts)
                if (kv.Value > 0) sb.Append(gap).Append(Icons.Game(Icons.Crown, "#6FDCA8")).Append(" +").Append(2 * kv.Value);
            // Commander damage taken, by whom: "⚔ 7 Ana" (the commander's owner; with two commanders, the commander).
            foreach (var cd in p.commanderDamageTaken)
            {
                var source = session.FindCard(cd.commanderId);
                var owner = source == null ? null : session.FindPlayer(source.ownerId);
                bool partners = owner != null && owner.commanderIds.Count > 1;
                string from = source == null ? "" : partners ? source.name.Split(',', ' ')[0]
                    : owner == null ? "" : owner.id == session.Me?.id ? "you" : Short(owner.name);
                sb.Append(gap).Append(Icons.Game(Icons.CrossedSwords, "#F87171")).Append(" <b>").Append(cd.damage).Append("</b>")
                  .Append(from.Length > 0 ? " <size=80%><color=#F8A1A1>" + from + "</color></size>" : "");
            }
            var t = Ui.Text(col, sb.ToString(), CommanderSeatType.CountSize, active ? Theme.Gold : Theme.Text, TextAlignmentOptions.TopLeft, "Player " + id);
            t.rectTransform.anchorMin = new Vector2(0, 1);
            t.rectTransform.anchorMax = new Vector2(1, 1);
            t.rectTransform.pivot = new Vector2(0, 1);
            t.rectTransform.offsetMin = new Vector2(x, -58);
            t.rectTransform.offsetMax = new Vector2(0, -4);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            var seatName = CommanderSeatType.Badge(t, nameOnSeat);
            if (col == myInfoBar) myHeroIcon = new CommanderHeroIcon(t, seatName, id);
            t.raycastTarget = true; // the text itself receives the click (a GameObject can hold only one Graphic)
            Ui.Clickable(t.gameObject, () => session.ClickPlayer(id));
            // This turn's limits, as Forge's player panel has them: hand size, lands played, cards drawn.
            Tooltip.Attach(t, "<b>" + (p.id == session.Me?.id ? "You" : Short(p.name)) + "</b>\n<color=#D6CEBF>" +
                Icons.Game(Icons.Cards) + " hand limit " + p.handLimit + "\n" +
                "Lands this turn " + p.landsPlayed + " / " + p.landLimit + "\n" +
                "Cards drawn this turn " + p.drawnThisTurn + "</color>");

            var row = Ui.Rect(col, "Zones");
            row.anchorMin = new Vector2(0, 1);
            row.anchorMax = new Vector2(1, 1);
            row.pivot = new Vector2(0, 1);
            row.offsetMin = new Vector2(x, -94);
            row.offsetMax = new Vector2(0, -62);
            Ui.HRow(row, 6, 0, TextAnchor.MiddleLeft);
            foreach (var (zone, label, icon, count) in new[] { ("exile", "Exile", Icons.Exile, p.exile.Count) }) // the graveyard is a pile
            {
                var b = Ui.Button(row, Icons.Game(icon) + " " + count, () => { viewPlayerId = id; viewZone = zone; Refresh(); }, 15, label + " " + id);
                Ui.Size(b, 58, 30);
                SeatChip(b);
                // Something in it can be played (flashback, cards exiled "you may play this turn"...): it glows blue.
                if (p.exile.Any(c => session.HighlightFor(c.id) == CardHighlight.Playable))
                {
                    var lit = b.gameObject.AddComponent<Outline>();
                    lit.effectColor = new Color(0.23f, 0.51f, 0.96f, 0.95f);
                    lit.effectDistance = new Vector2(2, -2);
                }
                zoneAnchors[(id, zone)] = (RectTransform)b.transform;
                if (count == 0) Ui.GetOrAdd<CanvasGroup>(b.gameObject).alpha = 0; // empty: nothing to say, but still the anchor for cards going there
            }
            // An opponent's hand cards I may see (Telepathy, "play with your hand revealed", a card looked at): a chip.
            if (session.IsOpponent(p) && p.hand.Count > 0)
            {
                var seen = Ui.Button(row, Icons.Game(Icons.Cards, "#93C5FD") + " " + p.hand.Count, () => { viewPlayerId = id; viewZone = "hand"; Refresh(); }, 15, "Hand " + id);
                Ui.Size(seen, 58, 30);
                SeatChip(seen);
                Tooltip.Attach(seen.GetComponent<Image>(), "<b>Revealed hand</b>\n<color=#D6CEBF>Cards in their hand you can see.</color>");
            }
            // The command zone: everything in it (commanders, emblems, the Monarch, the Initiative, dungeons, the Ring...).
            // The commanders already stand by the piles (mine on the pedestal): only what else is there.
            var shown = p.command.Where(c => !p.commanderIds.Contains(c.id)).ToList();
            if (shown.Count > 0)
            {
                var first = shown[0];
                string text = Icons.Game(Icons.Book, "#6FDCA8") + (shown.Count > 1 ? " " + shown.Count : "");
                var chip = Ui.Button(row, text, null, 16, "Command " + first.id);
                Ui.Size(chip, shown.Count > 1 ? 50 : 32, 30).minWidth = 32;
                SeatChip(chip);
                Hover.Attach(chip.gameObject, () => Inspect(first), () => Inspect(null));
                chip.onClick.AddListener(() =>
                {
                    // A card in it being asked for (e.g. an opponent's commander as a target): pick it. Otherwise look.
                    var wanted = shown.FirstOrDefault(c => session.HighlightFor(c.id) == CardHighlight.Selectable);
                    if (wanted != null) ClickCard(wanted);
                    else { viewPlayerId = id; viewZone = "command"; Refresh(); }
                });
            }
        }

        /// <summary>A small plate in the board under the name.</summary>
        static void SeatChip(Button b)
        {
            Theme.Ghost(b);
            CommanderSeatType.Zone(b);
            Inlay.On(b.GetComponent<Image>(), Inlay.Floor, 7, 2.5f);
            var states = b.colors;
            states.normalColor = states.selectedColor = new Color(.85f, .85f, .85f);
            states.highlightedColor = Color.white;
            states.pressedColor = new Color(.65f, .65f, .65f);
            b.colors = states;
        }

        /// <summary>Mine from Personalize, a friend's from the lobby; plain metal for the computer.</summary>
        string BorderOf(PlayerState p) => p.id == session.Me?.id ? MyProfile.Load().border
            : session.SeatBorders.TryGetValue(p.name ?? "", out var border) ? border : ProfileLook.Steel;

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

        sealed class StackRow
        {
            public Image Surface, Stripe, Frame, Shade;
            public RawImage Art;
            public TextMeshProUGUI Status, Name, Detail;
            public string Printing;
            public Shadow Drop;
            public Outline Edge;
            public Color Base, Accent;
            public bool Marked; // a legal or picked choice keeps its outline
        }

        // Hover lifts the row (brighter face, deeper shadow, accent edge). Picked and legal rows keep a softer edge.
        static void PaintStackRow(StackRow row, bool hovered)
        {
            if (row.Surface == null) return;
            row.Surface.color = hovered ? Color.Lerp(row.Base, row.Accent, 0.1f) * 1.12f : row.Base;
            row.Edge.effectColor = hovered ? new Color(row.Accent.r, row.Accent.g, row.Accent.b, 0.95f)
                : row.Marked ? new Color(row.Accent.r, row.Accent.g, row.Accent.b, 0.6f) : Color.clear;
            row.Drop.effectColor = Color.clear; // flat: no drop shadow
        }

        readonly Dictionary<int, StackRow> stackRows = new Dictionary<int, StackRow>();
        readonly HashSet<int> presented = new HashSet<int>();
        TextMeshProUGUI stackTitle;
        Button stackToggle, stackJump;
        RectTransform stackAbove, stackBelow;
        Button stackMoreAbove, stackMoreBelow;
        int lastStackChoice = -1;
        bool stackArrowsDirty;
        float stackHeight, lastRailHeight;
        int lastFeedCount;

        RectTransform StackBoundary(float y)
        {
            var edge = Ui.Rect(stackScroll.viewport, "Stack edge");
            edge.anchorMin = edge.anchorMax = new Vector2(0.5f, y);
            edge.sizeDelta = Vector2.zero;
            edge.anchoredPosition = Vector2.zero;
            return edge;
        }

        // The footer stays outside the scrolling surface so it cannot intercept a stack choice.
        // Navigation only, like Find: it never chooses an entry.
        Button StackEdgeChip(bool above)
        {
            var b = Ui.Button(stackBox, "", () => PageStack(above ? 1 : -1), 13, above ? "Stack above" : "Stack below");
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(above ? 0 : 1, 0);
            rt.anchoredPosition = new Vector2(above ? 8 : -8, 6);
            rt.sizeDelta = new Vector2(132, 28);
            b.GetComponent<Image>().color = Theme.PanelLight;
            var shadow = b.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.6f);
            shadow.effectDistance = new Vector2(0, above ? -3 : 3);
            b.GetComponentInChildren<TextMeshProUGUI>().color = Theme.Text;
            b.gameObject.SetActive(false);
            return b;
        }

        void PageStack(int direction)
        {
            Canvas.ForceUpdateCanvases();
            stackScroll.StopMovement();
            float range = Mathf.Max(0, stackContent.rect.height - stackScroll.viewport.rect.height);
            float step = Mathf.Max(1, stackScroll.viewport.rect.height - 24);
            float y = Mathf.Clamp(stackContent.anchoredPosition.y - direction * step, 0, range);
            stackContent.anchoredPosition = new Vector2(0, y);
            stackArrowsDirty = true;
            UpdateStackEdges();
        }

        void UpdateStackEdges()
        {
            if (stackMoreAbove == null) return;
            int above = 0, below = 0;
            bool targetAbove = false, targetBelow = false;
            var viewport = stackScroll.viewport;
            var choices = session.Selection.selectableStackIds;
            foreach (var kv in stackRows)
            {
                var at = kv.Value.Surface == null ? null : kv.Value.Surface.rectTransform;
                if (at == null || !at.gameObject.activeSelf) continue;
                // A single expanded ability can span both edges. Use layout coordinates
                // so the hover animation cannot change an entry's navigation state.
                float top = stackContent.anchoredPosition.y + at.localPosition.y + at.rect.yMax;
                if (top > .5f) { above++; targetAbove |= choices.Contains(kv.Key); }
                if (top - at.rect.height < -viewport.rect.height - .5f)
                {
                    below++;
                    targetBelow |= choices.Contains(kv.Key);
                }
            }
            void Show(Button chip, int count, string where, bool target)
            {
                chip.gameObject.SetActive(count > 0);
                if (count == 0) return;
                Ui.SetLabel(chip, count + " " + where + (target ? "  ·  target" : ""));
                chip.GetComponentInChildren<TextMeshProUGUI>().color = target ? Theme.Selectable : Theme.Text;
            }
            Show(stackMoreAbove, above, "above", targetAbove);
            Show(stackMoreBelow, below, "below", targetBelow);
        }

        RectTransform StackAnchor(int id)
        {
            var at = Get(stackAnchors, id);
            if (CommanderSeats && at != null && !at.gameObject.activeInHierarchy) return null;
            if (at == null || at.parent != stackContent) return at;
            var viewport = stackScroll.viewport;
            float y = viewport.InverseTransformPoint(at.TransformPoint(at.rect.center)).y;
            if (y > viewport.rect.yMax) return stackAbove;
            if (y < viewport.rect.yMin) return stackBelow;
            return at;
        }

        // Navigation only. Choosing an item still requires clicking the entry itself.
        void JumpToStackChoice()
        {
            var state = session.State;
            if (state == null) return;
            var choices = state.stack.Where(item => session.Selection.selectableStackIds.Contains(item.id))
                .Select(item => item.id).ToList();
            if (choices.Count == 0) return;
            lastStackChoice = choices[(choices.IndexOf(lastStackChoice) + 1) % choices.Count];
            // The top object is the section above the list: show it there.
            if (lastStackChoice == state.stack[0].id) { Juice.Punch(spotlight, .035f); return; }
            if (!stackRows.TryGetValue(lastStackChoice, out var row)) return;
            Canvas.ForceUpdateCanvases();
            stackScroll.StopMovement();
            float range = Mathf.Max(0, stackContent.rect.height - stackScroll.viewport.rect.height);
            float top = -stackContent.InverseTransformPoint(row.Surface.rectTransform.TransformPoint(
                new Vector2(0, row.Surface.rectTransform.rect.yMax))).y;
            stackContent.anchoredPosition = new Vector2(0, Mathf.Clamp(top - 4, 0, range));
            Juice.Punch(row.Surface.rectTransform, .035f);
            stackArrowsDirty = true;
        }

        ScrollRect stackScroll;
        bool stackExpanded;
        int hoveredStackId = -1;

        // Destroy is deferred: finding "Card" by name can return the previous, disabled holder
        // throughout this frame. A Details row must not stand in for a missing spotlight either.
        void BindCommanderSpotlight(int id)
        {
            var (ownerId, holder) = commanderSpotlightAnchor;
            if (id == ownerId && holder != null && holder.parent == spotlight
                && holder.gameObject.activeInHierarchy)
                stackAnchors[id] = holder;
            else
                stackAnchors.Remove(id);
        }

        void ToggleStackDetails()
        {
            var state = session.State;
            if (state == null || state.stack.Count == 0) return;
            float position = stackContent.rect.height <= stackScroll.viewport.rect.height
                ? 1 : stackScroll.verticalNormalizedPosition;
            stackExpanded = !stackExpanded;
            Ui.SetLabel(stackToggle, stackExpanded ? "Compact" : "Details");
            if (CommanderSeats) stackAnchors.Clear(); // compact drops deeper and grouped rows
            RefreshStack(state);
            Canvas.ForceUpdateCanvases();
            stackScroll.StopMovement();
            stackScroll.verticalNormalizedPosition = Mathf.Clamp01(position);
            if (CommanderSeats) BindCommanderSpotlight(state.stack[0].id);
            else if (spotlightItemId == state.stack[0].id && spotlight.Find("Card") is RectTransform card)
                stackAnchors[spotlightItemId] = card;
            RefreshArrows(state);
        }

        /// <summary>What makes two stack objects look and act the same in the pile (never their ids).</summary>
        static string PileKey(StackItemState x) =>
            x.controllerId + "|" + x.kind + "|" + x.copy + "|" + (x.source?.faceDown == true ? "?" : x.source?.name) + "|" + x.text
            + "|" + string.Join(",", x.targetCardIds) + "|" + string.Join(",", x.targetPlayerIds) + "|" + string.Join(",", x.targetStackIds);

        /// <summary>The compact stack is a pile above the spotlight (see RefreshStack), not a list.</summary>
        bool stackPile;
        /// <summary>How many objects under the top one the pile shows (the rest: "+N deeper", Details lists all).</summary>
        const int MaxPile = 5;
        /// <summary>A waiting item's height in the compact list: a slice of its card.</summary>
        const float PileSlice = 52;

        /// <summary>A row as a card in the pile (art and name, the order line above) or as a list entry.</summary>
        static void PileShape(StackRow row, bool pile)
        {
            // Pile: a card seen edge-on, its art across the whole strip (the band of the art box), text on a shade.
            // List: a thumbnail at the left.
            var frame = row.Frame.rectTransform;
            if (pile) { Ui.Anchor(frame, 0, 0, 1, 1); frame.offsetMin = new Vector2(6, 3); frame.offsetMax = new Vector2(-3, -3); }
            else { Ui.Anchor(frame, 0, 1, 0, 1); frame.offsetMin = new Vector2(10, -72); frame.offsetMax = new Vector2(56, -8); }
            row.Art.uvRect = pile ? new Rect(0.1f, 0.72f, 0.8f, 0.1f) : new Rect(0, 0, 1, 1);
            row.Shade.gameObject.SetActive(pile && row.Art.enabled);
            if (pile) row.Shade.transform.SetSiblingIndex(row.Frame.transform.GetSiblingIndex() + 1);
            float x = pile ? 16 : 66;
            row.Status.rectTransform.offsetMin = new Vector2(x, pile ? -21 : -25);
            row.Status.rectTransform.offsetMax = new Vector2(-8, pile ? -3 : -5);
            row.Status.fontSize = pile ? 12 : 14;
            if (pile)
            {
                row.Name.rectTransform.offsetMin = new Vector2(x, -45);
                row.Name.rectTransform.offsetMax = new Vector2(-8, -21);
            }
            else row.Name.rectTransform.offsetMax = new Vector2(-8, -25);
            row.Name.fontSize = pile ? 17 : 18;
        }

        StackRow CreateStackRow(int id)
        {
            var row = new StackRow { Surface = Ui.Panel(stackContent, "Stack " + id, Theme.Panel) }; // flat row
            var root = row.Surface.rectTransform;
            // Depth: a drop shadow under each row, a faint lit top edge, and an outline for hover and choices.
            row.Drop = root.gameObject.AddComponent<Shadow>();
            row.Edge = root.gameObject.AddComponent<Outline>();
            row.Edge.effectDistance = new Vector2(1.5f, -1.5f);
            row.Base = row.Accent = Theme.Panel;
            row.Stripe = Ui.Panel(root, "State", Theme.Steel, false);
            Ui.Anchor(row.Stripe.rectTransform, 0, 0, 0, 1);
            row.Stripe.rectTransform.offsetMin = new Vector2(1, 6);
            row.Stripe.rectTransform.offsetMax = new Vector2(4, -6);
            var frame = row.Frame = Ui.Panel(root, "Source", Theme.Background, false);
            Ui.Anchor(frame.rectTransform, 0, 1, 0, 1);
            frame.rectTransform.offsetMin = new Vector2(10, -72);
            frame.rectTransform.offsetMax = new Vector2(56, -8);
            frame.raycastTarget = false;
            row.Art = Ui.Rect(frame.transform, "Printing").gameObject.AddComponent<RawImage>();
            Ui.Stretch(row.Art.rectTransform, 2, 2, 2, 2); // the frame's colour shows as a rim: spell or ability
            row.Art.raycastTarget = false;
            row.Art.enabled = false;
            // In the pile the art fills the card and the text sits on this shade (see PileShape).
            row.Shade = Ui.Panel(root, "Shade", new Color(0.036f, 0.042f, 0.039f, 0.92f), false);
            row.Shade.sprite = Theme.FadeRight;
            Ui.Stretch(row.Shade.rectTransform);
            row.Shade.raycastTarget = false;
            row.Shade.gameObject.SetActive(false);

            TextMeshProUGUI Line(string name, int size, int top, int height)
            {
                var text = Ui.Text(root, "", size, Theme.Text, TextAlignmentOptions.MidlineLeft, name);
                Ui.Anchor(text.rectTransform, 0, 1, 1, 1);
                text.rectTransform.offsetMin = new Vector2(66, -top - height);
                text.rectTransform.offsetMax = new Vector2(-8, -top);
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.overflowMode = TextOverflowModes.Ellipsis;
                text.richText = false;
                text.raycastTarget = false;
                return text;
            }
            row.Status = Line("Order and controller", 14, 5, 20);
            row.Status.characterSpacing = 1;
            row.Name = Line("Source name", 18, 25, 24);
            row.Name.fontStyle = FontStyles.Bold;
            row.Detail = Line("Effect", 15, 49, 24);
            row.Detail.color = Theme.TextDim;
            Ui.Clickable(root.gameObject, () => SelectStackItem(id));
            // Hover lifts it a little out of the pile (instant under Reduced Motion); its arrows show its targets.
            Juice.HoverGrow(root.gameObject, 1.02f);
            Hover.Attach(root.gameObject, () =>
            {
                var item = session.StackItem(id);
                if (item == null) return;
                hoveredStackId = id;
                Sfx.Play("hover");
                PaintStackRow(row, true);
                if (item.source != null && !item.source.faceDown)
                    preview.ShowAtPointer(item.source, StackText.Clean(item.text) + "\n" + TargetNames(item));
                stackArrowsDirty = true;
            }, () =>
            {
                PaintStackRow(row, false);
                if (hoveredStackId != id) return;
                hoveredStackId = -1;
                Inspect(null);
                stackArrowsDirty = true;
            });
            return row;
        }

        void SelectStackItem(int id)
        {
            if (session.StackItem(id) != null && session.Selection.selectableStackIds.Contains(id))
                session.ClickStackItem(id);
        }

        static string VisibleStackLink(StackItemState item, StateMessage state)
        {
            if (state.stack.Any(parent => parent.id == item.causeId && parent.source?.faceDown == true))
                return item.triggerMode == "BecomesTarget" ? "Targeted by a face-down card" : "Triggered by a face-down card";
            return StackText.Link(item, state.stack);
        }

        static void BindStackArt(StackRow row, CardState source)
        {
            // Never look up a concealed source. A delayed image may arrive after a row changed.
            string key = source == null || source.faceDown || string.IsNullOrEmpty(source.name)
                ? null : source.name + "|" + source.Printing;
            if (row.Printing == key) return;
            row.Printing = key;
            row.Art.enabled = false;
            row.Art.texture = null;
            if (key == null) return;
            CardImages.Instance.Get(source.name, source.Printing, tex =>
            {
                if (row.Art == null || row.Printing != key) return;
                row.Art.texture = tex;
                row.Art.enabled = tex != null;
                if (row.Shade != null) row.Shade.gameObject.SetActive(tex != null && row.Art.uvRect.height < 0.5f); // in the pile
            });
        }

        void RefreshStack(StateMessage s)
        {
            var liveIds = new HashSet<int>(s.stack.Select(x => x.id));
            foreach (int id in stackRows.Keys.Where(id => !liveIds.Contains(id)).ToArray())
            {
                if (hoveredStackId == id) { hoveredStackId = -1; Inspect(null); }
                var old = stackRows[id].Surface.gameObject;
                old.SetActive(false);
                Object.Destroy(old);
                stackRows.Remove(id);
            }
            int choices = s.stack.Count(item => session.Selection.selectableStackIds.Contains(item.id));
            // The living stack (GDD §5): compact, it is one physical pile. The top object is the spotlight's big
            // card; what waits under it peeks out above it as overlapping cards, the next to resolve in front.
            // A single object is the spotlight alone (no list repeating it). Details, or a stack object to pick
            // (a counterspell's target), opens the full ordered list at the top right.
            stackPile = !stackExpanded && choices == 0; // grouping runs; the top object is always the section above
            // Long stacks (GDD D86): in the pile, consecutive equivalent objects (ten Soul Warden triggers) share one
            // card marked "×10". Each stays its own object: Details lists and inspects every one.
            var pileCount = new Dictionary<int, int>(); // first object of a run -> how many in the run
            var pileShown = new HashSet<int>();
            if (stackPile)
            {
                string lastKey = null;
                int runStart = -1;
                for (int i = 1; i < s.stack.Count; i++)
                {
                    string key = PileKey(s.stack[i]);
                    if (key == lastKey && runStart >= 0) { pileCount[runStart]++; continue; }
                    lastKey = key;
                    runStart = s.stack[i].id;
                    pileCount[runStart] = 1;
                    if (pileShown.Count < MaxPile) pileShown.Add(runStart);
                }
            }
            int hiddenDeeper = stackPile ? s.stack.Skip(1).Count() - pileShown.Sum(id => pileCount[id]) : 0;
            stackBox.gameObject.SetActive(s.stack.Count > 1);
            stackTitle.text = "THEN   " + (s.stack.Count - 1)
                + (hiddenDeeper > 0 ? "   <color=#BDB7A8>+" + hiddenDeeper + " deeper</color>" : "");
            stackTitle.richText = true;
            stackContent.GetComponent<VerticalLayoutGroup>().spacing = 4;
            stackJump.gameObject.SetActive(choices > 0);
            if (choices > 0) Ui.SetLabel(stackJump, "Find  " + choices);
            else lastStackChoice = -1;
            stackTitle.rectTransform.offsetMax = new Vector2(choices > 0 ? -194 : -102, -4);
            if (s.stack.Count == 0)
            {
                stackScroll.StopMovement();
                stackContent.anchoredPosition = Vector2.zero;
                // (The news lane lives in the seam: nothing to move.)
                stackMoreAbove.gameObject.SetActive(false);
                stackMoreBelow.gameObject.SetActive(false);
                return;
            }
            float total = 8;
            int shownRows = 0;
            for (int i = 0; i < s.stack.Count; i++)
            {
                var item = s.stack[i];
                int id = item.id;
                bool selectable = session.Selection.selectableStackIds.Contains(id);
                bool chosen = session.Selection.chosenStackIds.Contains(id);
                if (!stackRows.TryGetValue(id, out var row))
                {
                    stackRows.Add(id, row = CreateStackRow(id));
                    // Pending entries must remain readable when an inactive top row re-enters the list.
                }
                var surface = row.Surface;
                // In the pile the top object is the spotlight itself, and the deepest ones beyond MaxPile wait behind
                // the "+N deeper" count (Details lists them all).
                // The top object is the section above (never listed twice); runs share a row in the compact list.
                bool inList = i > 0 && (!stackPile || pileShown.Contains(id));
                if (surface.gameObject.activeSelf != inList) surface.gameObject.SetActive(inList);
                // The pile is drawn bottom-up: deepest first (behind), the next to resolve last (in front, nearest
                // the spotlight). The list reads top-down in resolution order.
                int sibling = i;
                if (surface.transform.GetSiblingIndex() != sibling) surface.transform.SetSiblingIndex(sibling);
                if (!inList) continue;
                stackAnchors[id] = surface.rectTransform;
                BindStackArt(row, item.source);
                string player = session.MyPlayerIds.Contains(item.controllerId) ? "You" : Short(session.FindPlayer(item.controllerId)?.name ?? "?");
                string order = item.resolving ? "RESOLVING" : i == 0 ? "NEXT" : "#" + (i + 1);
                string pick = chosen ? "PICKED" : selectable ? "TARGET" : "";
                Color accent = chosen ? Tokens.Main(UiState.Selected) : selectable ? Theme.Selectable : i == 0 ? PriorityColor : Theme.TextDim;
                row.Base = chosen || selectable ? Color.Lerp(Theme.Panel, accent, 0.16f) : i == 0 ? Theme.PanelActive : Theme.Panel;
                row.Accent = accent;
                row.Marked = chosen || selectable;
                PaintStackRow(row, hoveredStackId == id);
                row.Stripe.color = row.Status.color = accent;
                // Keep gold for the active player and primary action. Dim deeper art only.
                row.Frame.color = StackText.KindOf(item) == StackText.Kind.Spell ? Theme.Steel : Theme.TextDim;
                row.Art.color = Color.Lerp(Color.white, new Color(0.768f, 0.738f, 0.687f), Mathf.Clamp01(i / 4f));
                row.Status.text = order + "   " + (pick.Length == 0 ? StackText.TypeLabel(item) : pick) + "   /   " + player
                    + (stackPile && pileCount.TryGetValue(id, out int same) && same > 1 ? "   ×" + same : "");
                row.Name.text = item.source?.faceDown == true ? "Face-down card" : item.source?.name ?? FirstLine(StackText.Clean(item.text));
                string targets = TargetNames(item);
                string link = VisibleStackLink(item, s);
                string effect = StackText.Clean(item.text);
                string summary = targets == null ? link ?? effect : "Target  ·  " + targets;
                row.Detail.text = stackExpanded
                    ? string.Join("\n", new[] { StackText.TypeLabel(item) + "   /   " + player, effect, link, targets == null ? null : summary }
                        .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct())
                    : FirstLine(summary);
                row.Detail.textWrappingMode = stackExpanded ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                row.Detail.gameObject.SetActive(stackExpanded);
                PileShape(row, !stackExpanded);
                float height = stackExpanded ? 80 : PileSlice;
                if (stackExpanded)
                {
                    float width = stackBox.rect.width - 40;
                    row.Name.textWrappingMode = TextWrappingModes.Normal;
                    float nameHeight = Mathf.Max(24, row.Name.GetPreferredValues(row.Name.text, width - 48, 0).y + 2);
                    row.Name.rectTransform.offsetMin = new Vector2(66, -25 - nameHeight);
                    float top = Mathf.Max(78, 30 + nameHeight);
                    height = top + row.Detail.GetPreferredValues(row.Detail.text, width, 0).y + 14;
                    row.Detail.rectTransform.offsetMin = new Vector2(12, -height + 8);
                    row.Detail.rectTransform.offsetMax = new Vector2(-12, -top);
                }
                else
                {
                    row.Name.textWrappingMode = TextWrappingModes.NoWrap;
                }
                Ui.Size(surface, -1, height);
                total += height + (shownRows++ > 0 ? 4 : 0);
            }
            stackHeight = total + 45;
            LayoutStackRail();
            Canvas.ForceUpdateCanvases();
            UpdateStackEdges();
        }

        // A target strip or optional-trigger controls can occupy the space below
        // the spotlight. In that case reserve room for the feed under the stack list.
        /// <summary>How far the compact pile rises above the spotlight (its "waiting for" line goes above it).</summary>
        float pileLift;
        TextMeshProUGUI commanderWaitingLine;
        Vector2 WaitingPosition => new Vector2(0, 4);

        void SetPileLift(float lift)
        {
            if (pileLift == lift) return;
            pileLift = lift;
            // Details/Compact and resize can reflow the rail without a Forge redraw.
            // Move only the existing label; the session still owns its wording.
            // (The "who answers" line now sits at the foot of the top section: nothing to move.)
        }

        void LayoutStackRail()
        {
            // The decision column: the top-of-stack section, then this list (what resolves after it), down to the
            // instruction docked over the action buttons. The news lane is elsewhere (the seam), never in here.
            SetPileLift(0);
            float top = RailTop + (spotlight.gameObject.activeSelf ? spotHeight + 8 : 0);
            stackBox.anchorMin = stackBox.anchorMax = stackBox.pivot = Vector2.one;
            stackBox.anchoredPosition = new Vector2(-12, -top);
            lastRailHeight = root.rect.height;
            lastFeedCount = 0;
            float available = root.rect.height - top - RailFloor() - 8;
            float height = Mathf.Min(stackHeight, Mathf.Max(96, available));
            stackBox.sizeDelta = new Vector2(RailWidth, height);
            stackScroll.viewport.offsetMin = new Vector2(4, height < stackHeight ? 38 : 5);
        }

        /// <summary>Where the column ends at the bottom: over the action dock, and over the docked instruction.</summary>
        float RailFloor()
        {
            float floor = FeedBottom;
            if (promptBanner != null && promptBanner.gameObject.activeSelf) floor += promptBanner.sizeDelta.y + 8;
            if (dockedQuestion != null && dockedQuestion.gameObject.activeInHierarchy) floor += dockedQuestion.rect.height + 8;
            // A short Forge question docks in the same place (Stage.Question): the column rises over it too.
            var forgeQuestion = requestDialog != null && requestDialog.IsOpen ? requestDialog.Root.Find("Question") as RectTransform : null;
            if (forgeQuestion != null) floor += forgeQuestion.sizeDelta.y + 8;
            return floor;
        }

        /// <summary>Groups identical tokens/cards (same name, state, counters) into piles, e.g. "Eldrazi Spawn ×5".</summary>
        IEnumerable<List<CardState>> Piles(IEnumerable<CardState> cards)
        {
            return BoardGroups.Piles(cards,
                c => (c.token || c.IsLand) && !(c.IsCreature && session.State.phase.StartsWith("COMBAT_")),
                c => CombatKey(c.id) + "|" + session.HighlightFor(c.id), AttachmentHosts());
        }

        /// <summary>Every card with an Aura or Equipment on it, whoever controls either (such a card never piles).</summary>
        HashSet<int> AttachmentHosts() => BoardGroups.Hosts(session.State.players.SelectMany(p => p.battlefield));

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
            // In the top section, under its targets: part of the same decision, never a separate panel.
            var row = Ui.Rect(spotlight, "Stack Options");
            row.anchorMin = new Vector2(0, 1);
            row.anchorMax = new Vector2(1, 1);
            row.pivot = new Vector2(0.5f, 1);
            row.offsetMin = new Vector2(SpotPad, -spotCursor - 32);
            row.offsetMax = new Vector2(-SpotPad, -spotCursor);
            spotCursor += 38;
            Ui.HRow(row, 6, 0, TextAnchor.MiddleLeft);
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
                Ui.TableAction(b, false);
                if (on)
                {
                    Ui.SetLabel(b, "• " + label);
                    b.GetComponentInChildren<TextMeshProUGUI>().color = Tokens.Main(UiState.Selected);
                }
                Ui.Size(b, 84, 32);
                Tooltip.Attach(b.GetComponent<Image>(), tip);
            }
            Option("yield", "Always pass", "<b>Always pass</b>\nDon't stop for this ability again this game (Forge's auto-yield).");
            if (top.optionalTrigger && mine)
            {
                Option("yes", "Always yes", "<b>Always yes</b>\nAnswer this \"you may\" trigger with yes from now on, without asking.");
                Option("no", "Always no", "<b>Always no</b>\nAnswer this \"you may\" trigger with no from now on, without asking.");
            }
        }

        string spotlightSignature, spotlightRunKey;
        void RefreshSpotlight(StateMessage s)
        {
            var top = s?.stack.FirstOrDefault();
            if (top == null || session.GameOver != null)
            {
                SendOffSpotlight(s);
                if (commanderWaitingLine != null)
                {
                    commanderWaitingLine.text = "";
                    commanderWaitingLine.gameObject.SetActive(false);
                }
                spotlight.gameObject.SetActive(false);
                spotlightItemId = -1;
                commanderSpotlightAnchor = default;
                if (CommanderSeats && top != null) stackAnchors.Remove(top.id);
                StopSourceBeacon();
                return;
            }
            string signature = $"{top.source?.faceDown}|{top.source?.name}|{s.stack.Count}|{top.text}" + "|" + top.copy + "|" + top.causeId + "|" + string.Join(",", top.targetCardIds)
                + "|" + string.Join(",", top.targetPlayerIds) + "|" + string.Join(",", top.targetStackIds);
            if (top.id != spotlightItemId || signature != spotlightSignature)
            {
                // One trigger or ability after another (twelve Soul Warden triggers): the spotlight swaps its contents
                // in place. Fading out and growing in again for each one left it blank most of the time.
                bool chained = spotlight.gameObject.activeSelf && spotlightItemId != -1 && !spotlightIsSpell
                    && StackText.KindOf(top) != StackText.Kind.Spell && !s.stack.Any(x => x.id == spotlightItemId);
                // The same trigger again (the next of twelve Soul Warden triggers): already read once, so it only
                // swaps and holds a short beat (GDD D86: equivalent objects read as one run, each still shown).
                string runKey = (top.source?.name ?? "") + "|" + top.controllerId + "|" + top.text;
                bool repeat = chained && runKey == spotlightRunKey;
                spotlightRunKey = runKey;
                spotlightItemId = top.id;
                spotlightSignature = signature;
                bool fresh = presented.Add(top.id);
                if (fresh) Sfx.Play(top.copy ? "copy" : top.kind == "trigger" ? "trigger" : top.kind == "ability" ? "ability" : "spell");
                // One moment at a time: a card still flying (a creature dying) lands first, and the spell that just
                // resolved clears the spotlight before the next one flies in.
                float wait = Anim.BusyLeft > 0 ? Anim.BusyLeft + 0.1f : 0f;
                bool sentOff = SendOffSpotlight(s, chained);
                if (manaLandsAt > Anim.Now) wait = Mathf.Max(wait, manaLandsAt - Anim.Now - Anim.Flight + 0.06f);
                if (sentOff) wait = Mathf.Max(wait, 0.24f);
                if (chained) wait = 0f;
                Anim.Mark("stack");
                // The Commander line belongs to the rail, not the latest card. Keep it while the
                // other children are retired (Destroy leaves inactive children until end of frame).
                Ui.Clear(spotlight, commanderWaitingLine != null ? commanderWaitingLine.transform : null);
                // On before it is filled: text measured in a switched-off panel has no height.
                if (!spotlight.gameObject.activeSelf)
                {
                    Ui.GetOrAdd<CanvasGroup>(spotlight.gameObject).alpha = 0;
                    spotlight.gameObject.SetActive(true);
                }
                BuildSpotlight(s, top, out var w);
                StackOptions(top);
                FinishSpotlightLayout();
                if (commanderWaitingLine != null) commanderWaitingLine.transform.SetAsLastSibling();
                spotlightSourceId = top.sourceCardId;
                spotlightIsSpell = StackText.KindOf(top) == StackText.Kind.Spell;
                if (!fresh)
                {
                    spotlightReadable = spotlightArrives = Anim.Now;
                    spotlight.gameObject.SetActive(true);
                    var group = spotlight.GetComponent<CanvasGroup>();
                    if (group != null) group.alpha = 1;
                }
                else
                {
                // The card flies onto the stack from where it was: the spell you were casting (hovering), your hand,
                // or the permanent whose ability this is; an opponent's spell comes from their portrait.
                Canvas.ForceUpdateCanvases();
                float myHeight = w.CardHeight * w.transform.lossyScale.y;
                if (castingLingers && top.sourceCardId == castingShownId && castingHolder != null && castingHolder.gameObject.activeSelf)
                {
                    // Leaves the casting spot once its mana has merged in; the spot empties as it goes.
                    if (manaLandsAt > Anim.Now) wait = Mathf.Max(wait, manaLandsAt - Anim.Now + 0.05f);
                    float castHeight = CardWidget.BaseHeight * castingScale * castingHolder.lossyScale.y;
                    w.SlideFrom(castingHolder.position, myHeight > 1 ? castHeight / myHeight : 1f, wait);
                    MainThread.After(wait, () => EndCastingLinger());
                }
                else if (!spotlightIsSpell && pool.Find(top.sourceCardId) is CardWidget source && source != null)
                {
                    // An ability or trigger: its permanent stays where it is and lights up (a copy flying off it to the
                    // stack read as the card itself leaving); the spotlight opens in place.
                    float at = wait;
                    MainThread.After(at, () => { if (source != null) { source.HitFlash(new Color(0.62f, 0.95f, 0.78f)); Juice.Punch(source.transform, 0.08f); } });
                }
                else if (pool.WasAt(top.sourceCardId, out var wasPos, out float wasHeight) && myHeight > 1)
                    w.SlideFrom(wasPos, wasHeight / myHeight, wait);
                else if (playerAnchors.TryGetValue(top.controllerId, out var from) && from != null && myHeight > 1)
                    w.SlideFrom(from.TransformPoint(from.rect.center), from.rect.height * from.lossyScale.y / myHeight, wait);
                // It arrives big (a showcase you can read), holds a beat, then docks to its place in the spotlight.
                // Lands at its final size in one eased flight (a second scale step read as an unexplained motion);
                // the reading time comes after it has landed.
                float shown = repeat ? 0.1f : wait + Anim.Flight;
                Anim.Busy(shown);
                spotlightArrives = Anim.Now + wait + Anim.Flight; // its target arrows grow out as it arrives
                // Nobody resolves it before you have had time to read it (an opponent passing instantly included).
                // Your own spell or ability needs no reading time (you chose it): it lands, then may resolve, so your
                // next decision isn't held back by a pause meant for news.
                bool mine = session.MyPlayerIds.Contains(top.controllerId);
                spotlightReadable = Anim.Now + shown + (repeat ? 0.12f : mine || s.stack.Count > 3 ? 0.12f : 0.42f);
                var rt = (RectTransform)w.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(SpotCardHeight, SpotCardHeight);
                spotlight.gameObject.SetActive(true);
                if (chained) Juice.Punch(spotlight, 0.06f); // the next one in the chain: a small beat, no fade
                else
                {
                    Juice.Appear(spotlight.gameObject, spotlightIsSpell ? 1f : 0.85f); // grows in (a spell's card flies to its final place: no second scale step)
                    // The panel comes in with its card (never its text alone while the card waits its turn).
                    spotlight.GetComponent<AppearOnEnable>().Play(spotlightIsSpell ? wait + Anim.Flight * 0.3f : wait);
                }
                // ...but the card itself is seen the whole way: it flies in from where it was, it never fades in.
                if (spotlightIsSpell)
                {
                    var own = Ui.GetOrAdd<CanvasGroup>(w.gameObject);
                    own.ignoreParentGroups = true;
                    own.blocksRaycasts = false; // (the panel decides what is clickable: the group goes once it has landed)
                    // Unseen until it sets off (it waits at its start, where the spell may still stand being paid for).
                    if (wait > 0.01f) { own.alpha = 0f; MainThread.After(wait, () => { if (own != null) own.alpha = 1f; }); }
                    MainThread.After(wait + Anim.Flight + 0.3f, () => { if (own != null) Object.Destroy(own); });
                }
                }
            }
            spotlight.gameObject.SetActive(true);
            spotlightHolder.SetAsLastSibling();
            picker.SetAsLastSibling();
            if (GearOpen) gearMenu.SetAsLastSibling(); // same rail: an arriving spell must not cover the open menu
            spotlightSeeThrough.Solid = true; // in the rail: nothing under it to click through to
            SpotlightWaiting(s);
            if (CommanderSeats) BindCommanderSpotlight(top.id);
            else stackAnchors[top.id] = (RectTransform)spotlight.Find("Card");
        }

        /// <summary>The card shown by the spotlight (the source of the top stack item), -1 if none.</summary>
        int spotlightSourceId = -1;
        /// <summary>When the spotlight's card lands (its target arrows grow out after that).</summary>
        float spotlightArrives, spotlightReadable;
        bool spotlightIsSpell;
        /// <summary>When the mana just paid has all arrived (the spell lands right after its mana: cause, then effect).</summary>
        float manaLandsAt;
        const float ShowcaseScale = 1f, ShowcaseHold = 0f, ShowcaseSettle = 0f;

        /// <summary>
        /// The spotlighted item left the stack. A spell that went to a graveyard or exile flies there from the
        /// spotlight (a permanent spell is flown down to the battlefield by the card pool, see EntrySource).
        /// </summary>
        bool SendOffSpotlight(StateMessage s, bool replaced = false)
        {
            int id = spotlightSourceId;
            spotlightSourceId = -1;
            if (id <= 0 || s == null || !spotlight.gameObject.activeSelf) return false;
            if (s.stack.Any(x => x.sourceCardId == id)) return false; // still on the stack (something went on top of it)
            if (!spotlightIsSpell)
            {
                // An ability or trigger is not a card going anywhere: its picture just fades where it was shown.
                var h = spotlight.Find("Card");
                var aw = h != null && h.childCount > 0 ? h.GetChild(h.childCount - 1).GetComponent<CardWidget>() : null;
                // (Unless the next trigger takes its place at once: a fading copy then sat askew beside the new one.)
                if (aw != null && !replaced)
                {
                    var ghost = aw.Motion;
                    ghost.SetParent(fxLayer, true);
                    ghost.gameObject.AddComponent<FadeAway>().Duration = 0.25f;
                }
                return false;
            }
            RectTransform target = null;
            foreach (var p in s.players)
            {
                if (p.graveyard.Any(c => c.id == id)) target = Get(zoneAnchors, (p.id, "graveyard"));
                else if (p.exile.Any(c => c.id == id)) target = Get(zoneAnchors, (p.id, "exile"));
            }
            var holder = spotlight.Find("Card");
            var w = holder != null && holder.childCount > 0 ? holder.GetChild(holder.childCount - 1).GetComponent<CardWidget>() : null;
            if (target == null || w == null) return false;
            FlyingCard.Launch(fxLayer, w, target);
            Anim.Mark("resolve-to-pile");
            return true;
        }

        /// <summary>Verdicts for pile cards that the resolving spotlight object targets: shown when its bolt hits them.</summary>
        readonly Dictionary<int, (string text, bool countered)> pendingVerdicts = new Dictionary<int, (string, bool)>();

        /// <summary>
        /// An object under the top one didn't resolve (a counterspell in the spotlight countered it): its card in the
        /// pile says so. If the resolving top object targets it, the verdict waits for that effect to hit it
        /// (cause, then effect). False when it has no visible pile card.
        /// </summary>
        bool StampPileRow(int id, string verdict, bool countered)
        {
            if (!stackRows.TryGetValue(id, out var row) || row.Surface == null || !row.Surface.gameObject.activeInHierarchy) return false;
            var top = session.State?.stack.FirstOrDefault();
            if (top != null && top.id != id && top.targetStackIds.Contains(id)) pendingVerdicts[id] = (verdict, countered);
            else ShowRowVerdict(row, verdict, countered);
            return true;
        }

        void ShowRowVerdict(StackRow row, string verdict, bool countered)
        {
            if (row.Surface == null) return;
            var color = countered ? Tokens.Main(UiState.Targeted) : Theme.TextDim;
            row.Status.text = verdict;
            row.Status.color = row.Stripe.color = color;
            row.Base = Color.Lerp(Theme.Panel, color, 0.22f);
            row.Accent = color;
            row.Marked = true;
            PaintStackRow(row, false);
            row.Art.color = new Color(0.45f, 0.45f, 0.48f);
            Juice.Punch(row.Surface.transform, 0.12f);
            stampReadable = Mathf.Max(stampReadable, Anim.Now + 0.6f);
            Anim.Mark("stack-verdict-row");
        }

        /// <summary>Verdicts still waiting for a hit that won't come (no strike): shown now.</summary>
        void FlushVerdicts()
        {
            foreach (var kv in pendingVerdicts)
                if (stackRows.TryGetValue(kv.Key, out var row)) ShowRowVerdict(row, kv.Value.text, kv.Value.countered);
            pendingVerdicts.Clear();
        }

        /// <summary>Until when the spotlight's verdict stamp (COUNTERED...) is being read: its card waits to leave.</summary>
        float stampReadable;

        /// <summary>
        /// Stamps a verdict across the spotlight's card (it was countered, lost its targets or was removed) and
        /// greys the card. The card leaves only after the stamp has been seen (see Before). False if no card is shown.
        /// </summary>
        bool StampSpotlight(string verdict, bool countered)
        {
            if (!spotlight.gameObject.activeSelf || !(spotlight.Find("Card") is RectTransform holder) || holder.childCount == 0) return false;
            var card = holder.GetChild(holder.childCount - 1);
            Ui.GetOrAdd<CanvasGroup>(card.gameObject).alpha = 0.55f;
            var color = countered ? Tokens.Main(UiState.Targeted) : Theme.TextDim;
            var band = Ui.Panel(holder, "Verdict", new Color(0.03f, 0.035f, 0.033f, 0.96f), false).rectTransform;
            band.anchorMin = band.anchorMax = new Vector2(0.5f, 0.5f);
            band.sizeDelta = new Vector2(SpotCardWidth + 16, 40);
            foreach (float y in new[] { 0f, 1f }) // flat: a hairline in the verdict's colour above and below
            {
                var rule = Ui.Panel(band, "Rule", color, false).rectTransform;
                Ui.Anchor(rule, 0, y, 1, y);
                rule.sizeDelta = new Vector2(0, 2);
            }
            var t = Ui.Text(band, verdict, 22, color, TextAlignmentOptions.Center, "Verdict Text");
            Ui.Stretch(t.rectTransform, 6, 2, 6, 2);
            t.enableAutoSizing = true;
            t.fontSizeMin = 12;
            t.fontSizeMax = 22;
            t.characterSpacing = 4;
            t.fontStyle = FontStyles.Bold;
            if (Theme.Display != null) t.font = Theme.Display;
            Juice.Punch(band, 0.25f); // (nothing under Reduced Motion: the stamp is simply there)
            stampReadable = Anim.Now + 0.6f;
            Anim.Mark("stack-verdict");
            return true;
        }

        /// <summary>The decision column: as wide as the rail kept free of boards, starting under the corner buttons.</summary>
        const float RailWidth = StackRail - 24, RailTop = 66;
        /// <summary>The source card in the column: its scale, its slot's width, where it stands, the panel's padding.</summary>
        const float SpotPad = 14, SpotCardTop = 40;
        /// <summary>A spell is read from its own card, so it stands there big. An ability is read from the plate (its card
        /// is on the table), and a long stack needs the room: smaller then.</summary>
        float SpotCardScale
        {
            get
            {
                var stack = session.State?.stack;
                bool spell = stack != null && stack.Count > 0 && StackText.KindOf(stack[0]) == StackText.Kind.Spell;
                return !spell ? 1.4f : stack.Count > 2 ? 1.7f : SpellScale;
            }
        }
        const float SpellScale = 2.4f;
        float SpotCardWidth => CardWidget.BaseWidth * SpotCardScale;
        float SpotCardHeight => CardWidget.BaseHeight * SpotCardScale;
        /// <summary>Height the current top-of-stack section takes in the column (set by BuildSpotlight / StackOptions).</summary>
        float spotHeight, spotCursor;

        /// <summary>Height of the targets list in the spotlight (0 without targets).</summary>
        float SpotTargetsHeight(StackItemState top) =>
            top.targetCardIds.Count + top.targetPlayerIds.Count + top.targetStackIds.Count == 0 ? 0
                : 24 + 30 * (top.targetCardIds.Count + top.targetPlayerIds.Count + top.targetStackIds.Count);

        /// <summary>
        /// Under the spotlight: what the spell or ability targets, big enough to see at a glance. A red TARGET label,
        /// then each targeted card as an image with a red frame (also cards in a graveyard or exile, where no arrow
        /// can point), each targeted player as a red chip, a targeted spell by name. Arrows still point at targets on
        /// the battlefield.
        /// </summary>
        void SpotlightTargets(StackItemState top)
        {
            float height = SpotTargetsHeight(top);
            if (height <= 0) return;
            var red = Tokens.Main(UiState.Targeted);
            var strip = Ui.Rect(spotlight, "Targets");
            strip.anchorMin = new Vector2(0, 1);
            strip.anchorMax = new Vector2(1, 1);
            strip.pivot = new Vector2(0.5f, 1);
            strip.offsetMin = new Vector2(SpotPad, -spotCursor - height);
            strip.offsetMax = new Vector2(-SpotPad, -spotCursor);
            spotCursor += height + 6;
            int count = top.targetCardIds.Count + top.targetPlayerIds.Count + top.targetStackIds.Count;
            var label = Ui.Text(strip, (count > 1 ? "TARGETS" : "TARGET"), 12, red, TextAlignmentOptions.MidlineLeft, "Label");
            label.fontStyle = FontStyles.Bold;
            label.characterSpacing = 4;
            label.raycastTarget = false;
            Ui.Anchor(label.rectTransform, 0, 1, 1, 1);
            label.rectTransform.offsetMin = new Vector2(0, -20);
            label.rectTransform.offsetMax = Vector2.zero;
            int line = 0;
            // One flat line per target: what it is and, off the battlefield, where it is (no arrow can point there).
            // Hover a card target to inspect it.
            void Line(string name, string text, CardState inspect)
            {
                var row = Ui.Panel(strip, name, new Color(red.r * .22f, red.g * .22f, red.b * .22f, 1f), true).rectTransform;
                Ui.Anchor(row, 0, 1, 1, 1);
                row.offsetMin = new Vector2(0, -24 - 30 * line - 26);
                row.offsetMax = new Vector2(0, -24 - 30 * line);
                line++;
                var tick = Ui.Panel(row, "Tick", red, false).rectTransform;
                Ui.Anchor(tick, 0, 0, 0, 1);
                tick.sizeDelta = new Vector2(2, 0);
                tick.anchoredPosition = new Vector2(1, 0);
                var t = Ui.Text(row, text, 15, Theme.Text, TextAlignmentOptions.MidlineLeft);
                t.richText = true;
                t.raycastTarget = false;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.overflowMode = TextOverflowModes.Ellipsis;
                Ui.Stretch(t.rectTransform, 10, 0, 8, 0);
                if (inspect != null && !inspect.faceDown)
                    Hover.Attach(row.gameObject, () => Inspect(inspect), () => Inspect(null));
            }
            string Where(string zone) => zone != null && zone != "battlefield" ? "  <color=#BDB7A8>·  " + zone + "</color>" : "";
            foreach (int id in top.targetCardIds)
            {
                var c = session.FindCard(id);
                if (c != null) Line("Target " + id, (c.faceDown ? "Face-down card" : c.name) + Where(ZoneOf(c)), c);
            }
            foreach (int id in top.targetPlayerIds)
            {
                var p = session.FindPlayer(id);
                if (p != null) Line("Target Player " + id, session.MyPlayerIds.Contains(id) ? "You" : Short(p.name), null);
            }
            foreach (int id in top.targetStackIds)
            {
                var item = session.State?.stack.FirstOrDefault(x => x.id == id);
                // A face-down spell or an ability stays a name: never reveals what is hidden.
                bool shown = item?.source != null && !item.source.faceDown;
                Line("Target Spell " + id, (shown ? item.source.name : item?.source?.faceDown == true ? "Face-down card"
                    : FirstLine(item?.text ?? "a spell")) + Where("stack"), shown ? item.source : null);
            }
        }

        /// <summary>Which zone a card is in, for any player ("graveyard", "exile", "hand", "battlefield"...), or null.</summary>
        string ZoneOf(CardState c)
        {
            foreach (var p in session.State?.players ?? new List<PlayerState>())
            {
                if (p.graveyard.Any(x => x.id == c.id)) return "graveyard";
                if (p.exile.Any(x => x.id == c.id)) return "exile";
                if (p.hand.Any(x => x.id == c.id)) return "hand";
                if (p.command.Any(x => x.id == c.id)) return "command zone";
            }
            return "battlefield";
        }

        /// <summary>
        /// Over the spotlight: who has to answer the spell or ability now ("Waiting for Bob to respond", or "You can
        /// respond" in gold). Forge gives every player priority in turn before it resolves; this says whose it is.
        /// </summary>
        void SpotlightWaiting(StateMessage s)
        {
            bool keep = CommanderSeats;
            var t = commanderWaitingLine;
            if (t == null && !keep && spotlight.Find("Waiting") is RectTransform existing)
                t = existing.GetComponent<TextMeshProUGUI>();
            if (t == null)
            {
                t = Ui.Text(spotlight, "", 15, Theme.Text, TextAlignmentOptions.MidlineLeft, "Waiting");
                if (keep) commanderWaitingLine = t;
                t.enableAutoSizing = true;
                t.fontSizeMin = 12;
                t.fontSizeMax = 15;
                t.richText = true;
                t.raycastTarget = false;
            }
            // The foot of the top section: who must answer it now.
            var foot = t.rectTransform;
            foot.anchorMin = new Vector2(0, 0);
            foot.anchorMax = new Vector2(1, 0);
            foot.pivot = new Vector2(0.5f, 0);
            foot.localScale = Vector3.one;
            foot.offsetMin = new Vector2(SpotPad, 6);
            foot.offsetMax = new Vector2(-SpotPad, 32);
            int id = s?.priorityPlayerId ?? -1;
            var who = id >= 0 ? session.FindPlayer(id) : null;
            if (s.stack[0].resolving) t.text = "Resolving  /  " + (s.stack[0].source?.faceDown == true ? "Face-down card" : s.stack[0].source?.name ?? "Effect");
            else if (session.PendingRequest != null || awaitingMe) t.text = "Decision pending";
            else if (who == null) t.text = "";
            else if (session.MyPlayerIds.Contains(id))
                t.text = Icons.Game(Icons.Hourglass, "#6FDCA8") + " <color=#6FDCA8><b>You can respond</b></color>  <color=#8A93A6>or pass priority</color>";
            else
                t.text = Icons.Game(Icons.Hourglass, "#7DD3FC") + " Waiting for <b>" + Short(who.name) + "</b> to respond";
            if (commanderWaitingLine != null && !t.gameObject.activeSelf) t.gameObject.SetActive(true);
        }

        /// <summary>The spotlight is drawn at 70% of its layout size, centred at this share of the screen height.</summary>
        const float SpotScale = 1f, SpotY = 0.5f; // drawn at full size in the decision column
        SeeThrough spotlightSeeThrough;
        GameObject sourceBeacon;

        static Color KindColor(StackText.Kind k) =>
            k == StackText.Kind.Triggered ? Theme.Hex("#F08A24") : k == StackText.Kind.Activated ? Theme.Hex("#2BB3A3") : Theme.Hex("#3B82F6");

        /// <summary>
        /// The spotlight's contents: on the left a coloured badge (CAST / ACTIVATED / TRIGGERED), the card's name,
        /// who played it, and the rules text with the ability that is happening lit up (the rest dimmed) plus its
        /// targets; on the right the card itself, with a glow over its text box when an ability is shown.
        /// </summary>
        void BuildSpotlight(StateMessage s, StackItemState top, out CardWidget w)
        {
            var kind = StackText.KindOf(top);
            Color tint = top.copy ? Theme.Hex("#9E72DD") : KindColor(kind);
            var who = session.FindPlayer(top.controllerId);
            bool mine = who != null && session.MyPlayerIds.Contains(who.id);
            bool pickable = session.Selection.selectableStackIds.Contains(top.id);
            var src = top.source?.faceDown == true
                ? new CardState { id = top.sourceCardId, name = "Face-down card", faceDown = true }
                : top.source?.Face();

            // One place cut into the stone: what it is, whose and when; the card; then words, targets and who must answer.
            float foot = SpotCardTop + SpotCardHeight;
            var bg = Inlay.On(Ui.Panel(spotlight, "Background", Color.white, false), Inlay.Floor, 10, 4);
            Ui.Stretch(bg.rectTransform);
            var head = Ui.Rect(spotlight, "Head");
            Ui.Anchor(head, 0, 1, 1, 1);
            head.offsetMin = new Vector2(0, -34);
            head.offsetMax = Vector2.zero;
            var badge = Ui.Text(head, Short(who == null ? "Someone" : mine ? "You" : who.name) + "  <size=13><color=#" + ColorUtility.ToHtmlStringRGB(Color.Lerp(tint, Color.white, .35f)) + ">"
                + StackText.TypeLabel(top) + "</color></size>", 17, mine ? Theme.Gold : Theme.Text, TextAlignmentOptions.MidlineLeft, "Kind Badge");
            badge.richText = true;
            badge.fontStyle = FontStyles.Bold;
            badge.textWrappingMode = TextWrappingModes.NoWrap;
            badge.overflowMode = TextOverflowModes.Ellipsis;
            Ui.Anchor(badge.rectTransform, 0, 0, 0.68f, 1);
            badge.rectTransform.offsetMin = new Vector2(SpotPad, 2);
            badge.rectTransform.offsetMax = Vector2.zero;
            string place = top.resolving ? "Resolving" : pickable ? "Pick to target" : s.stack.Count == 1 ? "" : "1 of " + s.stack.Count;
            var order = Ui.Text(head, place, 14, pickable ? Theme.Selectable : PriorityColor, TextAlignmentOptions.MidlineRight, "Order");
            Ui.Anchor(order.rectTransform, 0.6f, 0, 1, 1);
            order.rectTransform.offsetMin = new Vector2(0, 2);
            order.rectTransform.offsetMax = new Vector2(-SpotPad, 0);

            // The source (hover or right-click to inspect, click to pick when allowed).
            var holder = Ui.Rect(spotlight, "Card");
            commanderSpotlightAnchor = (top.id, holder);
            holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0.5f, 1);
            holder.sizeDelta = new Vector2(SpotCardWidth, SpotCardHeight);
            holder.anchoredPosition = new Vector2(0, -SpotCardTop);
            spotlightCardSpot.sizeDelta = holder.sizeDelta;
            var card = src ?? new CardState { id = -top.id, name = FirstLine(top.text) };
            w = CardWidget.Create(holder, card, pickable ? CardHighlight.Selectable : CardHighlight.None, SpotCardScale,
                Inspect, _ => SelectStackItem(top.id));

            // What it does, in words: the ability that is happening (not the whole card), or the spell's text.
            var lines = StackText.Lines(src?.text);
            string ability = kind == StackText.Kind.Spell ? null : StackText.AbilityText(top) ?? StackText.Clean(top.text);
            int lit = ability == null ? -1 : StackText.MatchLine(lines, ability, src?.name);
            var body = new StringBuilder();
            if (kind == StackText.Kind.Spell) { if (SpotCardScale < 2) body.Append(StackText.Highlight(lines, -1)); }
            else if (lit >= 0) body.Append(lines[lit]);
            else body.Append(ability); // no matching line: Forge's wording
            string now = StackText.Clean(top.text);
            if (kind == StackText.Kind.Activated && src != null && now.StartsWith(src.name + " - "))
                body.Append("\n<color=#BDB7A8>→</color> ").Append(now.Substring(src.name.Length + 3));
            string link = VisibleStackLink(top, s);
            if (link != null) body.Append(body.Length > 0 ? "\n" : "").Append("<size=13><color=#BDB7A8>").Append(link).Append("</color></size>");
            spotCursor = foot + 8;
            var text = Ui.Text(spotlight, Icons.Symbols(body.ToString()), 17, Theme.Text, TextAlignmentOptions.TopLeft, "Rules");
            text.richText = true;
            text.lineSpacing = 4;
            text.overflowMode = TextOverflowModes.Ellipsis;
            float textHeight = body.Length == 0 ? -10 : Mathf.Min(170, Mathf.Ceil(text.GetPreferredValues(text.text, RailWidth - SpotPad * 2, 0).y) + 2);
            Ui.Anchor(text.rectTransform, 0, 1, 1, 1);
            text.rectTransform.pivot = new Vector2(0.5f, 1);
            text.rectTransform.offsetMin = new Vector2(SpotPad, -spotCursor - textHeight);
            text.rectTransform.offsetMax = new Vector2(-SpotPad, -spotCursor);
            spotCursor += textHeight + 10;
            if (lit >= 0) TextBoxGlow(w, tint);
            SpotlightTargets(top);

            // The permanent the ability comes from pulses where it sits.
            StopSourceBeacon();
            if (kind != StackText.Kind.Spell && cardAnchors.TryGetValue(top.sourceCardId, out var at) && at != null)
                sourceBeacon = SourceBeacon.Begin(fxLayer, at, tint);
        }

        /// <summary>
        /// The top section's final height (after its targets and options): room for the "who answers" line at its
        /// foot. The rest of the column (stack list, prompt) is laid out under it.
        /// </summary>
        void FinishSpotlightLayout()
        {
            spotHeight = spotCursor + 34;
            spotlightHolder.sizeDelta = new Vector2(RailWidth, spotHeight);
            var home = root.Find("Stack Spotlight Home") as RectTransform;
            if (home != null)
            {
                home.anchorMin = home.anchorMax = home.pivot = Vector2.one;
                home.sizeDelta = spotlightHolder.sizeDelta;
                home.anchoredPosition = spotlightHolder.anchoredPosition;
            }
        }

        /// <summary>Places a full-width element of the left column <paramref name="top"/> px below its top.</summary>
        static void Place(RectTransform rt, float top, float height)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(0, top - height);
            rt.offsetMax = new Vector2(0, top);
        }

        /// <summary>Names of the cards and players a stack item targets, or null.</summary>
        string TargetNames(StackItemState top)
        {
            var names = top.targetPlayerIds.Select(id => session.FindPlayer(id)).Where(p => p != null).Select(p => Short(p.name))
                .Concat(top.targetCardIds.Select(id => session.FindCard(id)).Where(c => c != null).Select(c => c.faceDown ? "Face-down card" : c.name)).ToList();
            foreach (int id in top.targetStackIds)
                if (session.StackItem(id)?.source is CardState target) names.Add(target.faceDown ? "Face-down card" : target.name);
            return names.Count == 0 ? null : string.Join(", ", names);
        }

        /// <summary>Light round the card's printed text box: "this text is what's happening".</summary>
        static void TextBoxGlow(CardWidget w, Color tint)
        {
            var frame = w.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t => t.name == "Frame");
            if (frame == null) return;
            var glow = EdgeLight.On(Ui.Panel(frame, "Text Box Glow", tint, false), 2, 10);
            // Where the text box sits on a modern card frame (fractions of the card).
            glow.rectTransform.anchorMin = new Vector2(0.07f, 0.06f);
            glow.rectTransform.anchorMax = new Vector2(0.93f, 0.38f);
            glow.rectTransform.offsetMin = Vector2.one * -10;
            glow.rectTransform.offsetMax = Vector2.one * 10;
        }

        void StopSourceBeacon()
        {
            if (sourceBeacon != null) Object.Destroy(sourceBeacon);
            sourceBeacon = null;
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

        readonly Dictionary<int, CardHighlight> pageAttachmentHighlights = new Dictionary<int, CardHighlight>();

        static bool AttachmentPageCuesAllowed(StateMessage state, PlayerState local, GameOverMessage ended) =>
            state?.gameOver == false && local != null && !local.lost && ended == null;

        bool CanPaintPageAttachmentCues => session.HasFreshBoardHighlights &&
            AttachmentPageCuesAllowed(session.State, session.Me, session.GameOver);

        void ClearPageAttachmentCues()
        {
            pageAttachmentHighlights.Clear();
            foreach (var band in boardBands.Values) band.ClearAttachmentCues();
        }

        static void SetPageAttachmentHighlight(Dictionary<int, CardHighlight> cues, CardState card, int hostId, CardHighlight highlight)
        {
            if (card == null) return;
            if (card.id <= 0 || hostId <= 0 || card.id == hostId || card.attachedToId != hostId ||
                card.faceDown || card.peek || card.ownerId < 0 || card.controllerId < 0 ||
                string.IsNullOrWhiteSpace(card.name) || string.IsNullOrWhiteSpace(card.typeLine) ||
                string.Equals(card.name.Trim(), "Face-down card", System.StringComparison.OrdinalIgnoreCase) ||
                highlight == CardHighlight.None)
                cues.Remove(card.id);
            else cues[card.id] = highlight;
        }

        void PlaceAttachments(StateMessage s)
        {
            bool focusPages = view == BoardView.Focus && CommanderSeats;
            bool cuePages = focusPages && CanPaintPageAttachmentCues;
            if (!cuePages && pageAttachmentHighlights.Count > 0) ClearPageAttachmentCues();
            else pageAttachmentHighlights.Clear();
            foreach (var host in s.players.SelectMany(p => p.battlefield))
            {
                if (!cardAnchors.TryGetValue(host.id, out var hostCell) || hostCell == null) continue;
                var attached = s.players.SelectMany(p => p.battlefield).Where(c => c.attachedToId == host.id).ToList();
                var layout = hostCell.GetComponent<LayoutElement>();
                float scale = layout != null ? layout.preferredHeight / CardWidget.BaseHeight : 0.75f;
                for (int k = 0; k < attached.Count; k++)
                {
                    // A child of the host's cell (not its visuals, which rebuild): drawn first, so behind the host.
                    var card = attached[k];
                    var highlight = session.HighlightFor(card.id);
                    var w = pool.Get(card.id, hostCell);
                    HandCard.Detach(w);
                    BattlefieldDrag.Detach(w);
                    w.Bind(card, highlight, scale, battlefield: true, commanderSeats: CommanderSeats);
                    var rt = (RectTransform)w.transform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = hostCell.sizeDelta;
                    rt.anchoredPosition = new Vector2(6 + 6 * k, (22 + 16 * k) * scale);
                    rt.SetAsFirstSibling();
                    cardAnchors[card.id] = rt;
                    if (cuePages) SetPageAttachmentHighlight(pageAttachmentHighlights, card, host.id, highlight);
                }
                if (attached.Count > 0) AttachmentTags(hostCell, attached, scale);
                else // an aura or equipment left: its tag goes (on the host's body, or in its cell from before)
                {
                    var hostBody = hostCell.GetComponent<CardWidget>()?.Turn;
                    if (hostBody != null && hostBody.Find("Attachment tags") is Transform goneBody) Object.Destroy(goneBody.gameObject);
                    if (hostCell.Find("Attachment tags") is Transform gone) Object.Destroy(gone.gameObject);
                }
            }
            if (!focusPages) return;

            // Route cues via the final rendered hierarchy (including cross-seat and nested attachments).
            // No new grid entries: +N still counts independent battlefield cards only.
            foreach (var cue in pageAttachmentHighlights)
                for (var slot = cardAnchors[cue.Key]; slot != null && slot.parent != null; slot = slot.parent as RectTransform)
                    if (boardBands.TryGetValue(slot.parent, out var band))
                    {
                        band.NoteAttachmentCue(slot, cue.Value);
                        break;
                    }

            foreach (var band in boardBands.Values) band.RefreshPageLabels();
        }

        /// <summary>
        /// What is attached to a permanent, readable at a glance: one name tag per aura / equipment across the top of
        /// the host (the tucked cards themselves hardly show, which is a common Arena complaint). Hover a tag for the
        /// whole card. Tags are rebuilt with the board, as the host's own visuals are.
        /// </summary>
        void AttachmentTags(RectTransform hostCell, List<CardState> attached, float scale)
        {
            var old = hostCell.Find("Attachment tags");
            if (old != null) Object.Destroy(old.gameObject);
            // On the card's body, not its cell: the body lifts when hovered and turns when tapped, and the tags must
            // move with it (in the cell they stayed behind, so the pointer missed them and the previews fought).
            var host = hostCell.GetComponent<CardWidget>();
            var body = host != null && host.Turn != null ? host.Turn : hostCell;
            var oldOnBody = body.Find("Attachment tags");
            if (oldOnBody != null) Object.Destroy(oldOnBody.gameObject);
            var col = Ui.Rect(body, "Attachment tags");
            // Inside the card's own face (the cell can be wider than the card), under its name line.
            col.anchorMin = col.anchorMax = new Vector2(0.5f, 0.5f);
            col.pivot = new Vector2(0.5f, 1);
            col.sizeDelta = new Vector2(CardWidget.BaseWidth * scale * 0.84f, 0);
            col.anchoredPosition = new Vector2(0, CardWidget.BaseHeight * scale * (0.5f - 0.12f));
            var v = Ui.VCol(col, 2 * scale, 0);
            v.childControlHeight = true;
            v.childForceExpandHeight = false;
            col.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            col.SetAsLastSibling(); // over the host's art
            float h = Mathf.Max(16, 15 * scale);
            foreach (var a in attached)
            {
                var card = a;
                var tag = Ui.Round(Ui.Panel(col, "Tag " + a.name, new Color(0.036f, 0.042f, 0.039f, 0.9f)));
                Ui.Size(tag, -1, h);
                var edge = Ui.Panel(tag.transform, "Colour", CardWidget.FrameColor(a), false);
                edge.rectTransform.anchorMin = new Vector2(0, 0);
                edge.rectTransform.anchorMax = new Vector2(0, 1);
                edge.rectTransform.sizeDelta = new Vector2(3, 0);
                edge.rectTransform.anchoredPosition = new Vector2(1.5f, 0);
                var t = Ui.Text(tag.transform, a.name, h * 0.62f, Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Stretch(t.rectTransform, 7, 0, 3, 0);
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.overflowMode = TextOverflowModes.Ellipsis;
                t.raycastTarget = false;
                var tagRect = tag.rectTransform;
                // Beside the tag, like any card (not at the pointer); leaving the tag for the rest of the host card
                // shows the host again.
                Hover.Attach(tag.gameObject, () => { Sfx.Play("hover"); preview.Show(card, tagRect, LiveInfo(card)); }, () =>
                {
                    preview.Hide();
                    if (host != null && host.Card != null &&
                        RectTransformUtility.RectangleContainsScreenPoint(hostCell, Input.mousePosition, null))
                        ShowPreview(host);
                });
            }
        }

        void Anchor(List<CardState> pile, CardWidget widget)
        {
            foreach (var c in pile) cardAnchors[c.id] = (RectTransform)widget.transform;
            widget.PileIds = pile.Select(c => c.id).ToList();
        }

        static Color TargetArrow => Tokens.Main(UiState.Targeted);
        static Color AttackArrow => EdgeMark.Ember;

        /// <summary>How long until the card at this anchor stops moving (arrows wait for it, so they never point at
        /// where a card is going to be).</summary>
        static float Settle(RectTransform at)
        {
            var w = at != null ? at.GetComponent<CardWidget>() : null;
            return w != null ? w.FlightLeft : 0f;
        }

        /// <summary>Targets of everything on the stack, attackers to what they attack, blockers to what they block.</summary>
        void RefreshArrows(StateMessage s)
        {
            arrows.Clear();
            seamLines = false;
            if (s == null) return;
            Canvas.ForceUpdateCanvases(); // widgets were just rebuilt: lay them out before reading positions
            // Contextual target arrows (GDD D82): the object that resolves next always shows its targets; a lower one
            // only while you hover it, so a long stack never buries the board in lines. Everything shows while you
            // hold Alt (manual reveal), while you are choosing a stack object, or when the stack is short anyway.
            bool revealAll = revealArrows || session.Selection.selectableStackIds.Count > 0 || s.stack.Count <= 2;
            RingStackTargets(s);
            // What the next object answers (a counterspell's target) is the point now: its own arrows step aside
            // (an arrow from a spell being countered to its old target read as if it would still hit). Hover or Alt
            // still shows them.
            var answered = s.stack.Count > 0 ? new HashSet<int>(s.stack[0].targetStackIds) : new HashSet<int>();
            foreach (var item in s.stack)
            {
                bool hoveringOther = hoveredStackId >= 0 && item.id != hoveredStackId;
                bool shown = revealAll || item.id == hoveredStackId || (item == s.stack[0] && hoveredStackId < 0);
                if (!shown || (hoveringOther && !revealAll)) continue;
                if (answered.Contains(item.id) && item.id != hoveredStackId && !revealArrows) continue;
                var from = StackAnchor(item.id);
                foreach (int id in item.targetCardIds) arrows.Draw(from, VisibleAnchor(id), TargetArrow, 0.16f, true, Mathf.Max(Settle(VisibleAnchor(id)), Mathf.Max(0, spotlightArrives - Anim.Now)) + 0.05f);
                foreach (int id in item.targetPlayerIds) arrows.Draw(from, Get(playerAnchors, id), TargetArrow, 0.16f, true, Mathf.Max(0, spotlightArrives - Anim.Now) + 0.05f, portrait: true);
                foreach (int id in item.targetStackIds)
                    arrows.StackLink(from, StackAnchor(id), stackBox, TargetArrow, Mathf.Max(0, spotlightArrives - Anim.Now) + 0.05f);
            }
            RefreshBlockTargets();
            // Attack arrows never play under the turn banner: they grow in once it has been read.
            float afterBanner = s.turn > 0 && s.turn != bannerTurn ? (Anim.BusyLeft > 0 ? Anim.BusyLeft + 0.1f : 0f) + BannerLength
                : Mathf.Max(0, bannerEnd - Anim.Now);
            // Once the blows have landed (damage step, end of combat) the arrows have said their piece: clear them.
            bool fought = IsDamageStep(s.phase) || s.phase == "COMBAT_END" || Anim.Now < swingingUntil;
            if (!fought) IncomingDamage(s);
            bool choosingBlocks = DeclaringBlocks;
            foreach (var a in fought ? Enumerable.Empty<CombatEntry>() : s.combat)
            {
                var attacker = VisibleAnchor(a.attackerId);
                foreach (int b in a.blockerIds) Pair(b, a.attackerId, afterBanner);
                // Unblocked attackers' lines have said their piece once blocks are declared.
                if (a.blockerIds.Count > 0 || s.phase == "COMBAT_DECLARE_BLOCKERS" && !choosingBlocks) continue;
                if (a.defenderIsPlayer)
                {
                    if (attacker != null && attacker.TryGetComponent<CardWidget>(out var w)) Attack(s, a, w, Mathf.Max(afterBanner, w.FlightLeft + 0.05f));
                    continue;
                }
                // Stable across Forge snapshot order and bounded even for a large token attack.
                float bend = (a.attackerId % 2 == 0 ? 1 : -1) * (0.08f + 0.02f * (a.attackerId % 4));
                var defender = VisibleAnchor(a.defenderId);
                arrows.Draw(attacker, defender, AttackArrow, bend, true, Mathf.Max(afterBanner, Mathf.Max(Settle(attacker), Settle(defender))),
                    "atk" + a.attackerId + ">c" + a.defenderId);
            }
        }

        /// <summary>Blocker and attacker, joined tip to tip. A card on another page has no mark to join.</summary>
        void Pair(int blocker, int attacker, float after)
        {
            RectTransform b = VisibleAnchor(blocker), a = VisibleAnchor(attacker);
            if (a == null || b == null || !a.TryGetComponent<CardWidget>(out var aw) || !b.TryGetComponent<CardWidget>(out var bw)) return;
            seamLines = true;
            arrows.Thread(threads, bw.MarkTip, Out(bw), aw.MarkTip, Out(aw), EdgeMark.Gold, "blk" + blocker + ">" + attacker,
                Mathf.Max(after, Mathf.Max(aw.FlightLeft, bw.FlightLeft) + 0.05f));
        }

        /// <summary>The line from an attacker into the portrait of the player it attacks. All of them share the lane between
        /// the mats, side by side and never crossing, so no card is covered however many attack.</summary>
        void Attack(StateMessage s, CombatEntry a, CardWidget w, float delay)
        {
            var portrait = Get(playerAnchors, a.defenderId);
            if (portrait == null) return;
            float unit = root.lossyScale.y, radius = portrait.rect.width * portrait.lossyScale.x / 2;
            Vector3 centre = portrait.TransformPoint(portrait.rect.center), tip = w.MarkTip;
            bool low = centre.y < root.position.y;
            // Yours is reached from its upper right, theirs from the free edge of their mat (clear of name and life).
            float side = low ? centre.x + radius * 1.9f : centre.x - radius * 1.25f;
            // Its place among the attackers on the same player: the farther away, the farther out in the lane.
            int rank = 0, others = 0;
            foreach (var x in s.combat)
            {
                if (!x.defenderIsPlayer || x.defenderId != a.defenderId || x.blockerIds.Count > 0) continue;
                var o = VisibleAnchor(x.attackerId);
                if (o == null || !o.TryGetComponent<CardWidget>(out var ow)) continue;
                others++;
                if (Mathf.Abs(ow.MarkTip.x - side) < Mathf.Abs(tip.x - side)) rank++;
            }
            float step = Mathf.Min(6, 30f / Mathf.Max(1, others)) * unit, place = (rank - (others - 1) / 2f) * step;
            float outward = Out(w).y, turn = low ? -1 : 1, toward = Mathf.Sign(tip.x - side);
            float angle = (low ? 50 : 200) * Mathf.Deg2Rad + (others > 1 ? (rank / (others - 1f) - 0.5f) * 0.7f : 0);
            var rim = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            arrows.Trail(threads, tip, phaseStrip.position.y + outward * place, side + (outward == turn ? toward : -toward) * place * 0.5f,
                centre + (Vector3)(rim * radius), rim, EdgeMark.Ember, "atk" + a.attackerId + ">p" + a.defenderId, delay);
        }

        /// <summary>The way a card's combat mark points.</summary>
        static Vector2 Out(CardWidget w) => w.MarkTip.y < w.transform.position.y ? Vector2.down : Vector2.up;

        bool revealArrows;
        int questionWhenSent = -1;

        /// <summary>Hold Alt: every stack object shows its target arrows (the manual reveal of GDD D82).</summary>
        public void RevealArrows(bool on)
        {
            if (revealArrows == on) return;
            revealArrows = on;
            stackArrowsDirty = true;
        }

        readonly HashSet<int> ringedTargets = new HashSet<int>();

        /// <summary>Hovering a stack entry rings the permanents it targets (the arrow says where; the ring says which
        /// card, even in a crowded row). Cleared as soon as the hover ends.</summary>
        void RingStackTargets(StateMessage s)
        {
            foreach (int id in ringedTargets)
            {
                var w = pool.Find(id);
                if (w) w.TargetRing(false, default);
            }
            ringedTargets.Clear();
            var item = hoveredStackId >= 0 ? s.stack.FirstOrDefault(x => x.id == hoveredStackId) : null;
            if (item == null) return;
            foreach (int id in item.targetCardIds)
            {
                var w = pool.Find(id);
                if (!w) continue;
                w.TargetRing(true, new Color(TargetArrow.r, TargetArrow.g, TargetArrow.b, 0.85f));
                ringedTargets.Add(id);
            }
            // Its source on the table (an ability or trigger of a permanent): a gold ring, so you see what it comes
            // from as well as where it goes (GDD D71). A spell's source is the card on the stack itself: no ring.
            if (item.sourceCardId > 0 && !item.targetCardIds.Contains(item.sourceCardId) && pool.Find(item.sourceCardId) is CardWidget source
                && session.State.players.Any(p => p.battlefield.Any(c => c.id == item.sourceCardId)))
            {
                source.TargetRing(true, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.8f));
                ringedTargets.Add(item.sourceCardId);
            }
        }

        /// <summary>
        /// During combat: by each attacked player's portrait, the damage coming at them from attackers nobody blocks
        /// (all attackers, before blocks are declared), and how much of it is commander damage. No predictions about
        /// blocked creatures (the user's choice): just what is aimed at players.
        /// </summary>
        void IncomingDamage(StateMessage s)
        {
            foreach (var group in s.combat.Where(a => a.defenderIsPlayer && a.blockerIds.Count == 0).GroupBy(a => a.defenderId))
            {
                int total = 0, commander = 0;
                foreach (var a in group)
                {
                    var c = session.FindCard(a.attackerId);
                    if (c == null || !c.power.HasValue) continue;
                    int power = Mathf.Max(0, c.power.Value);
                    total += power;
                    if (c.commander) commander += power;
                }
                if (total <= 0 || !playerAnchors.TryGetValue(group.Key, out var at) || at == null) continue;
                // Icons and numbers only: crossed swords = damage coming at this player; a gold crown = commander damage.
                string text = Icons.Game(Icons.CrossedSwords) + " " + total + (commander > 0 ? "   " + Icons.Game(Icons.Crown, "#6FDCA8") + " " + commander : "");
                // Above a portrait at the bottom (yours), below one at the top (theirs): never over the name.
                float k = at.lossyScale.y / root.lossyScale.y;
                float half = at.rect.height * k / 2 + 24;
                bool bottom = at.position.y < root.position.y;
                arrows.Label(at, text, DamageFill, new Vector2(-at.rect.width * k / 2, bottom ? half : -half - 34)); // clear of the life plate under theirs
            }
        }

        static readonly Color DamageFill = new Color(0.66f, 0.24f, 0.05f, 1f);

        int draggingBlocker = -1;
        readonly HashSet<int> blockTargets = new HashSet<int>();

        bool BeginCombatDrag(int blocker)
        {
            if (requestDialog.IsOpen) return false;
            if (!DeclaringBlocks) return (session.Prompt?.message ?? "").StartsWith("Select creatures to attack");
            if (!session.State.combat.Any(e => e.blockerIds.Contains(blocker) || e.legalBlockerIds == null
                || e.legalBlockerIds.Contains(blocker))) return false;
            draggingBlocker = blocker;
            RefreshBlockTargets();
            return true;
        }

        void EndCombatDrag()
        {
            draggingBlocker = -1;
            RefreshBlockTargets();
        }

        void RefreshBlockTargets()
        {
            foreach (int id in blockTargets)
            {
                var widget = pool.Find(id);
                if (widget) widget.BlockTarget(false);
            }
            blockTargets.Clear();
            if (!DeclaringBlocks || session.State == null) pendingBlocker = draggingBlocker = -1;
            int held = draggingBlocker >= 0 ? draggingBlocker : pendingBlocker;
            // With a blocker in hand, what it may block is ringed and every other attacker steps back.
            foreach (var entry in session.State?.combat ?? new List<CombatEntry>())
            {
                var widget = pool.Find(entry.attackerId);
                if (!widget) continue;
                bool assigned = entry.blockerIds.Contains(held);
                bool may = held >= 0 && (assigned || entry.legalBlockerIds?.Contains(held) == true);
                widget.Quiet(held >= 0 && !may);
                if (!may) continue;
                blockTargets.Add(entry.attackerId);
                widget.BlockTarget(true, assigned);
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
            if (draggingBlocker >= 0)
            {
                if (!DeclaringBlocks || card == null || card.CardId == myCreatureId ||
                    session.CombatOf(card.CardId)?.attackerId != card.CardId) return;
                pendingBlocker = -1;
                AssignBlock(myCreatureId, card.CardId);
            }
            else if (prompt.StartsWith("Select creatures to attack"))
            {
                var player = playerAnchors.FirstOrDefault(kv => target.transform.IsChildOf(kv.Value) || target.transform == kv.Value);
                if (player.Value != null && session.State.players.Any(p => p.id == player.Key && !p.lost)) session.ClickPlayer(player.Key);
                else if (card != null && card.CardId != myCreatureId &&
                    session.State.players.Any(p => !p.lost && p.battlefield.Any(c => c.id == card.CardId &&
                    (IsWalker(c) || c.typeLine?.Contains("Battle") == true)))) session.ClickCard(card.CardId);
                else return;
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
            return session.PendingRequest == null && (session.Buttons.ok.enabled && (ok == "Keep" || ok == "Play") || Tucking() || ChoosingStarter()
                || ForgeQuestion());
        }

        /// <summary>
        /// Forge's yes/no questions (InputConfirm: dredge and other optional replacement effects, "may" triggers,
        /// free casts, optional payments, top or bottom...) used to sit in the prompt banner with Yes / No on the main
        /// buttons in the corner. They are asked centre-stage instead (ShowQuestion). The engine marks them
        /// (prompt.question); an older engine without the mark is recognised by Forge's Yes / No labels.
        /// </summary>
        bool ForgeQuestion()
        {
            var b = session.Buttons;
            if (session.PendingRequest != null || session.Prompt == null || !b.ok.enabled || !b.cancel.enabled) return false;
            // Play or draw and Keep have their own opening view (the coin lands between its heading and its answers);
            // in the question box the coin sat on the question.
            if (b.ok.label == "Play" || b.ok.label == "Keep") return false;
            return session.Prompt.question || (b.ok.label == "Yes" && b.cancel.label == "No");
        }

        /// <summary>
        /// With more than two players, the toss winner picks who starts ("Who would you like to start this game?
        /// (Click on the portrait)"): asked centre-stage with a button per player instead.
        /// </summary>
        bool ChoosingStarter() =>
            (session.Prompt?.message ?? "").Contains("start this game") && session.Selection.selectablePlayerIds.Count > 0;

        /// <summary>Putting cards on the bottom after a mulligan (Forge's mulligan flag while we have a live prompt).</summary>
        bool Tucking() =>
            session.State != null && session.State.mulligan && session.Me != null && session.Buttons.ok.label != "Keep" &&
            (session.Buttons.ok.enabled || session.Buttons.cancel.enabled);

        // "Simultaneous" mulligans. Forge asks Keep / Mulligan one player at a time, but every opening hand is dealt
        // before the first question. So while someone else decides you already see your hand, with "Waiting for X to
        // mulligan", and you can lock in Keep or Mulligan early: it is sent the moment Forge asks you.
        string earlyChoice; // "keep" or "mulligan" picked while waiting; null = not decided yet
        bool keptHand;      // you kept your opening hand this game (no more early buttons)

        /// <summary>Before turn 1, holding an opening hand, while Forge is asking someone else (or nobody yet).</summary>
        bool WaitingMulligan()
        {
            var s = session.State;
            return s != null && s.turn == 0 && session.GameOver == null && session.PendingRequest == null
                   && session.Me != null && session.Me.hand.Count > 0 && !session.Buttons.ok.enabled && !Decision();
        }

        /// <summary>"Waiting for Bob to mulligan" (the server names who Forge is asking), or a general line.</summary>
        string MulliganWaitText()
        {
            int id = session.State?.mulliganDeciderId ?? -1;
            var p = id >= 0 && !session.MyPlayerIds.Contains(id) ? session.FindPlayer(id) : null;
            return p != null ? "Waiting for " + Short(p.name) + " to mulligan..." : "Waiting for the other players...";
        }

        /// <summary>
        /// Sends the locked-in choice once Forge really asks us (Keep button live and its question shown).
        /// Returns true when something was sent.
        /// </summary>
        bool SendEarlyChoice()
        {
            var b = session.Buttons;
            if (earlyChoice == null || !b.ok.enabled || b.ok.label != "Keep" || !b.cancel.enabled) return false;
            if (!(session.Prompt?.message ?? "").Contains("keep your hand")) return false; // the question isn't up yet
            string choice = earlyChoice;
            earlyChoice = null;
            if (choice == "keep") { keptHand = true; session.PressOk(); }
            else session.PressCancel(); // Forge labels Cancel "Mulligan" here
            return true;
        }

        void RefreshMoments(StateMessage s)
        {
            if (s == null) return;
            // Turn banner when a new turn starts.
            if (s.turn > 0 && s.turn != bannerTurn && s.activePlayerId >= 0)
            {
                bannerTurn = s.turn;
                Sfx.Play("turn");
                var active = session.FindPlayer(s.activePlayerId);
                bool mine = active != null && session.MyPlayerIds.Contains(active.id);
                // Your turn is brass, like the turn badge; theirs is dark red: whose turn it is reads before the words.
                ShowBanner(mine ? "Your turn" : Short(active?.name ?? "") + "'s turn", EclipseIvory,
                    mine ? Theme.Hex("#8A6527") : Color.Lerp(Inlay.Floor, new Color(0.82f, 0.2f, 0.2f), 0.42f));
            }
            RefreshDecision();
            RefreshGameOver();
        }

        void ShowBanner(string text, Color color, Color side)
        {
            if (banner != null) Object.Destroy(banner.gameObject);
            // A plate of the table's own stone on the seam, its floor in the side's colour, the words in carved capitals.
            // It opens from the middle, the words settle in, holds just long enough to read, then closes: about one
            // second, and the table only dims lightly behind it (you keep seeing your cards).
            var scrim = Ui.Panel(root, "Turn Banner", new Color(0, 0, 0, 0.22f), false); // the table dims a little
            Ui.Stretch(scrim.rectTransform);
            float seam = SeamY; // over the phase strip
            var band = Inlay.On(Ui.Panel(scrim.transform, "Ribbon", Color.white, false), side, 10, 6);
            var ribbon = band.rectTransform;
            // On the seam between the two battlefields (over the phase strip), not over anyone's creatures.
            ribbon.anchorMin = ribbon.anchorMax = new Vector2(0.5f, seam);
            var sweep = Ui.Panel(ribbon, "Sweep", new Color(1f, 0.95f, 0.85f, 0f), false);
            sweep.sprite = Theme.Dot;
            sweep.raycastTarget = false;
            sweep.rectTransform.anchorMin = sweep.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            sweep.rectTransform.sizeDelta = new Vector2(120, 84); // stays on the plate
            var t = Ui.Text(ribbon, text.ToUpperInvariant(), 60, color, TextAlignmentOptions.Center);
            if (Theme.Display != null) t.font = Theme.Display;
            t.fontStyle = FontStyles.Bold;
            t.characterSpacing = TurnBannerMotion.RestTracking;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Stretch(t.rectTransform);
            ribbon.sizeDelta = new Vector2(Mathf.Max(TurnWidth + PhaseGroups.Length * PipWidth + 24, t.GetPreferredValues(t.text).x + 220), 100);
            var group = scrim.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            // Above flying cards (25) and lifted hand cards (30): nothing passes through the banner.
            var layerCanvas = scrim.gameObject.AddComponent<Canvas>();
            layerCanvas.overrideSorting = true;
            layerCanvas.sortingOrder = 40;
            group.interactable = false;
            // Cards still leaving (a warp exile at the end of the last turn) finish first: one moment at a time.
            bannerDelay = Anim.BusyLeft > 0 ? Anim.BusyLeft + 0.1f : 0f;
            bannerEnd = Anim.Now + bannerDelay + BannerLength;
            if (firstBannerAt < 0) firstBannerAt = Anim.Now;
            var motion = scrim.gameObject.AddComponent<TurnBannerMotion>();
            motion.Sweep = sweep;
            motion.Init(scrim, ribbon, t, group, bannerDelay, CommanderSeats);
            banner = scrim.rectTransform;
        }

        bool coinTossed;
        RectTransform coinLayer;

        /// <summary>
        /// The coin toss, once per game: when you won it (Forge asks "play or draw?") the coin lands on your face and
        /// stays above the buttons; when someone else won ("X is going first"), it lands on theirs and then fades,
        /// before you look at your opening hand.
        /// </summary>
        void CoinTossMoment()
        {
            var b = session.Buttons;
            if (coinLayer != null && coinStays && b.ok.label != "Play") { Object.Destroy(coinLayer.gameObject); coinLayer = null; }
            if (coinTossed || session.State == null || session.Me == null) return;
            string message = session.Prompt?.message ?? "";
            if (b.ok.enabled && b.ok.label == "Play")
            {
                coinTossed = true;
                ShowCoinToss(session.Me, true);
            }
            else if (b.ok.label == "Keep" && message.Contains("keep your hand"))
            {
                // Forge sends the Keep buttons a moment before this prompt: decide only once the prompt is here.
                coinTossed = true;
                int at = message.IndexOf(" is going first.", System.StringComparison.Ordinal);
                if (at <= 0) return; // you are going first without a toss shown to you: nothing to animate
                string name = message.Substring(0, at);
                var winner = session.State.players.FirstOrDefault(p => p.name == name || p.name.StartsWith(name + " ("))
                             ?? session.State.players.FirstOrDefault(p => Short(p.name) == Short(name));
                if (winner != null) ShowCoinToss(winner, false);
            }
        }

        bool coinStays;

        void ShowCoinToss(PlayerState winner, bool stays)
        {
            coinStays = stays;
            bool mine = session.MyPlayerIds.Contains(winner.id);
            var other = mine ? session.Opponents.FirstOrDefault() : session.Me;
            coinLayer = Stage.Layer(Ui.Stretch(Ui.Rect(root, "Coin Toss")), Stage.ViewLayer + 5);
            if (!stays)
            {
                // Its own moment over the table (the opening hand comes right after it).
                var dim = Ui.Panel(coinLayer, "Dim", new Color(0, 0, 0, 0.6f), false);
                Ui.Stretch(dim.rectTransform);
            }
            const float size = 260; // a big moment: large enough to read the art
            var holder = Ui.Rect(coinLayer, "Coin Holder");
            holder.anchorMin = holder.anchorMax = new Vector2(0.5f, stays ? 0.52f : 0.55f);
            holder.sizeDelta = new Vector2(size, size);
            var coin = Ui.Rect(holder, "Coin");
            coin.sizeDelta = new Vector2(size, size);
            var shadow = Ui.Panel(holder, "Shadow", new Color(0, 0, 0, 0.55f), false);
            shadow.sprite = Theme.Soft;
            shadow.type = Image.Type.Sliced;
            shadow.rectTransform.sizeDelta = new Vector2(size * 0.9f, size * 0.25f);
            shadow.rectTransform.anchoredPosition = new Vector2(0, -size * 0.55f);
            shadow.transform.SetAsFirstSibling();

            RectTransform Face(PlayerState p, string name)
            {
                var rim = Ui.Panel(coin, name, Theme.Gold, false);
                rim.sprite = Theme.Circle;
                Ui.Stretch(rim.rectTransform);
                var inner = Ui.Panel(rim.transform, "Inner", Theme.GoldDeep, false);
                inner.sprite = Theme.Circle;
                Ui.Stretch(inner.rectTransform, 10, 10, 10, 10);
                inner.gameObject.AddComponent<Mask>();
                var letter = Ui.Text(inner.transform, Short(p?.name ?? "?").Substring(0, 1), 80, Theme.Hex("#FFF4E0"), TextAlignmentOptions.Center);
                if (Theme.Display != null) letter.font = Theme.Display;
                Ui.Stretch(letter.rectTransform);
                var portrait = p == null ? null : Portrait(p);
                if (portrait != null)
                {
                    var art = Ui.Rect(inner.transform, "Art").gameObject.AddComponent<RawImage>();
                    Ui.Stretch(art.rectTransform);
                    art.raycastTarget = false;
                    art.enabled = false;
                    CardImages.Instance.Get(portrait.name, portrait.Printing, tex =>
                    {
                        if (art == null) return;
                        art.texture = tex;
                        art.uvRect = new Rect(0.19f, 0.445f, 0.62f, 0.445f); // a square from the card's art box
                        art.enabled = true;
                    });
                }
                var gloss = Ui.Panel(rim.transform, "Gloss", new Color(1, 1, 1, 0.12f), false);
                gloss.sprite = Theme.Circle;
                Ui.Anchor(gloss.rectTransform, 0.12f, 0.5f, 0.7f, 0.92f);
                return rim.rectTransform;
            }
            var winnerFace = Face(winner, "Winner Face");
            var otherFace = Face(other, "Other Face");

            var caption = Ui.Text(coinLayer, "", 30, mine ? Theme.Gold : Color.white, TextAlignmentOptions.Center, "Coin Caption");
            if (Theme.Display != null) caption.font = Theme.Display;
            caption.fontStyle = FontStyles.Bold;
            caption.rectTransform.anchorMin = caption.rectTransform.anchorMax = new Vector2(0.5f, stays ? 0.52f : 0.55f);
            caption.rectTransform.sizeDelta = new Vector2(700, 50);
            caption.rectTransform.anchoredPosition = new Vector2(0, -size * 0.5f - 44);

            var flip = coinLayer.gameObject.AddComponent<CoinFlip>();
            flip.Duration = 1.05f; // a quick spin: it informs, nobody waits on it
            flip.Coin = coin;
            flip.FaceA = winnerFace;
            flip.FaceB = otherFace;
            flip.LandOnA = true;
            Sfx.Play("click");
            flip.Landed = () =>
            {
                caption.text = mine ? "You won the toss!" : Short(winner.name) + " won the toss";
                Juice.Appear(caption.gameObject, 0.8f);
                Sfx.Play("play");
                if (!stays && coinLayer != null) coinLayer.gameObject.AddComponent<FadeOut>().Duration = 0.9f;
            };
        }

        void RefreshDecision()
        {
            CoinTossMoment();
            // The game has started (hand kept): a coin still showing gets out of the way at once.
            if (coinLayer != null && !coinStays && session.State != null && session.State.turn > 0 && coinLayer.GetComponent<FadeOut>() == null)
                coinLayer.gameObject.AddComponent<FadeOut>().Duration = 0.3f;
            if (session.State != null && (session.State.turn > 0 || session.GameOver != null)) { earlyChoice = null; keptHand = false; }
            bool sentEarly = SendEarlyChoice();
            bool waiting = !sentEarly && WaitingMulligan();
            bool show = !sentEarly && (Decision() || waiting);
            if (decision == null)
            {
                decision = Stage.Layer(Ui.Stretch(Ui.Panel(root, "Decision", new Color(0, 0, 0, Stage.DimAlpha)).rectTransform));
                Juice.Appear(decision.gameObject);
                decision.gameObject.SetActive(false);
            }
            decision.gameObject.SetActive(show);
            dockedQuestion = null;
            if (!show) { ShowHand(true); if (stackBox.gameObject.activeSelf) LayoutStackRail(); return; }
            decision.SetAsLastSibling();
            Ui.Clear(decision);
            // A yes/no question is a box over a visible, scrollable table; every other decision keeps the dim curtain.
            bool question = ForgeQuestion() && !waiting;
            var curtain = decision.GetComponent<Image>();
            curtain.color = question ? Color.clear : new Color(0.012f, 0.02f, 0.017f, 0.84f);
            curtain.raycastTarget = !question;
            var b = session.Buttons;
            bool tucking = Tucking();
            bool mulligan = b.ok.label == "Keep" || tucking;
            ShowHand(!mulligan && !waiting); // it is up there, big: not a second time below
            if (waiting)
            {
                ShowWaitingHand();
                return;
            }
            if (ChoosingStarter())
            {
                coinTossed = true; // the toss is already decided: you won it
                // Keep the opening curtain and the original selectable IDs. A fixed four-across row
                // cannot fit long display names, so this uses the same measured choices as a question.
                var who = PopupQuestionSheet.Create(decision, "Who goes first?", "You won the toss.", null, null);
                // You first, then the others in seat order.
                foreach (int id in session.Selection.selectablePlayerIds.OrderBy(id => session.MyPlayerIds.Contains(id) ? 0 : 1))
                {
                    int pid = id;
                    var p = session.FindPlayer(id);
                    bool me = session.MyPlayerIds.Contains(id);
                    string label = me ? "Me" : CommanderLobbyStyle.DisplayLabel(Short(p?.name ?? "?"), "?");
                    var pick = Ui.Button(who, label, () => session.ClickPlayer(pid), 24, "Starter " + pid);
                    var display = pick.GetComponentInChildren<TextMeshProUGUI>();
                    display.richText = false;
                    display.parseCtrlCharacters = false;
                    Stage.Answer(pick, me);
                }
                return;
            }
            if (ForgeQuestion())
            {
                ShowQuestion();
                return;
            }
            string heading = b.ok.label == "Keep" ? "Keep this hand?"
                : b.ok.label == "Play" ? "Play first or draw?"
                : System.Text.RegularExpressions.Regex.Replace((session.Prompt?.message ?? "").Split('\n')[0], @"card\(s\)", "cards");
            var title = Ui.Text(decision, heading, 34, Color.white, TextAlignmentOptions.Center);
            Ui.Anchor(title.rectTransform, 0.1f, 0.78f, 0.9f, 0.9f);
            title.fontStyle = FontStyles.Bold;
            if (Theme.Display != null) title.font = Theme.Display;
            if (mulligan && session.Me != null)
            {
                var cards = Ui.Rect(decision, "Hand");
                Ui.Anchor(cards, 0.05f, 0.32f, 0.95f, 0.76f);
                float scale = OpeningHand(cards, session.Me.hand.Count);
                foreach (var c in session.Me.hand)
                {
                    var w = CardWidget.Create(cards, c, tucking ? session.HighlightFor(c.id) : CardHighlight.None, scale, _ => { },
                        tucking ? card => session.ClickCard(card.id) : (System.Action<CardState>)(_ => { }));
                    w.gameObject.AddComponent<HoverLift>().Lowered = tucking && session.Selection.chosenIds.Contains(c.id);
                }
            }
            bool openingPair = OpeningHandActions.IsLivePair(b.ok.label, b.ok.enabled, b.cancel.label, b.cancel.enabled);
            var row = openingPair ? OpeningHandActions.Row(decision) : Ui.Rect(decision, "Choices");
            if (!openingPair)
            {
                Ui.Anchor(row, 0.3f, 0.14f, 0.7f, 0.24f);
                Ui.HRow(row, 20, 0, TextAnchor.MiddleCenter);
            }
            void Face(Button button, bool primary)
            {
                if (openingPair) OpeningHandActions.Dress(button, primary, waiting: false, queued: false);
                else { Ui.TableAction(button, primary); Ui.Size(button, 340); }
            }
            // Same order and callbacks as every view: Cancel left, OK right.
            if (b.cancel.enabled)
            {
                var cancelB = Ui.Button(row, b.cancel.label, () => session.PressCancel(), 26, "Decision Cancel");
                Face(cancelB, false);
            }
            string okLabel = b.ok.label;
            var okB = Ui.Button(row, okLabel, () => { if (okLabel == "Keep") keptHand = true; session.PressOk(); }, 26, "Decision OK");
            okB.interactable = b.ok.enabled;
            Face(okB, true);
        }

        void ShowHand(bool on) => Ui.GetOrAdd<CanvasGroup>(myHand.gameObject).alpha = on ? 1 : 0;

        /// <summary>
        /// One of Forge's yes/no questions, asked like a request dialog: the card it is about on the left (with the
        /// eye to peek at the table), a short question and a line on what it means (QuestionText), and the two answers
        /// right under them, named for what they do ("Draw a card" / "Dredge Golgari Thug"). OK = yes, Cancel = no.
        /// </summary>
        /// <summary>The commander a commander-zone question names (exactly one of yours), else -1.</summary>
        int CommanderAsked(string message, PlayerState me)
        {
            if (me == null || string.IsNullOrEmpty(message) ||
                message.IndexOf("command zone", System.StringComparison.OrdinalIgnoreCase) < 0) return -1;
            var named = me.commanderIds.Where(id => session.FindCard(id) is CardState c && !string.IsNullOrEmpty(c.name) &&
                message.IndexOf(c.name, System.StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            return named.Count == 1 ? named[0] : -1;
        }

        /// <summary>The yes/no question now asked, in plain words, and the card Forge says it is about (or null).</summary>
        QuestionText.Question CurrentQuestion(out CardState about)
        {
            var prompt = session.Prompt;
            // Forge's own card for the question. Without one, only the commander-zone question is known to be about a
            // card: your commander it names. Any other question shows no card rather than an unrelated one.
            about = session.FindCard(prompt.cardId ?? CommanderAsked(prompt.message, session.Me));
            return QuestionText.Describe(prompt.message, session.Buttons.ok.label, session.Buttons.cancel.label,
                prompt.sourceName ?? about?.name);
        }

        /// <summary>The docked yes/no question (null when none is shown): the column's floor rises over it.</summary>
        RectTransform dockedQuestion;

        void ShowQuestion()
        {
            var b = session.Buttons;
            var q = CurrentQuestion(out var about);
            // Forge may supply just the triggering card in the question. Repeat the effect at
            // the answers only for a visible, resolving trigger with the exact same source ID.
            if (about != null && !about.faceDown && session.Prompt.message.StartsWith("Use triggered ability of ") &&
                (string.IsNullOrEmpty(q.Detail) || q.Detail.StartsWith("Triggered by:") || q.Detail.StartsWith("Attacker:")) &&
                session.State?.stack.FirstOrDefault() is StackItemState resolving && resolving.resolving &&
                resolving.sourceCardId == session.Prompt.cardId && resolving.source?.faceDown != true &&
                StackText.KindOf(resolving) == StackText.Kind.Triggered)
            {
                string effect = StackText.AbilityText(resolving);
                if (!string.IsNullOrWhiteSpace(effect))
                    q.Detail = string.IsNullOrEmpty(q.Detail) ? effect : effect + "\n" + q.Detail;
            }
            // DECISION COLUMN: the question is docked in the rail right over the action dock, whose two buttons carry
            // its answers (named for what they do: "Draw a card" / "Dredge Golgari Thug"). One place to read, one
            // place to answer: no second pair of buttons, no box over the board, the table and log stay usable.
            var box = Ui.Panel(decision, "Question", new Color(Theme.Panel.r, Theme.Panel.g, Theme.Panel.b, 1f)).rectTransform;
            dockedQuestion = box;
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(1, 0);
            var rule = Ui.Panel(box, "Rule", Theme.Gold, false).rectTransform;
            Ui.Anchor(rule, 0, 1, 1, 1);
            Inlay.On(box.GetComponent<Image>(), Inlay.Floor, 5, 3); // the same stone as its two answers
            rule.offsetMin = new Vector2(4, -6);
            rule.offsetMax = new Vector2(-4, -4);
            rule.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var v = Ui.VCol(box, 8, 14);
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlHeight = true;
            v.childForceExpandHeight = false;
            var fit = box.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            box.sizeDelta = new Vector2(RailWidth, 0);

            // Like every instruction: the picture of the card that asks, then what to decide. Point at it to read the card.
            RectTransform words = box;
            string asking = about == null ? q.Subject : about.faceDown ? null : about.name;
            if (!string.IsNullOrEmpty(asking))
            {
                var row = Ui.Rect(box, "About");
                var beside = Ui.HRow(row, 12, 0, TextAnchor.MiddleLeft, false);
                beside.childControlHeight = beside.childControlWidth = true;
                beside.childForceExpandHeight = beside.childForceExpandWidth = false;
                var art = Ui.Rect(row, about != null ? "Card " + about.id : "Named card").gameObject.AddComponent<RawImage>();
                art.enabled = false;
                var size = Ui.GetOrAdd<LayoutElement>(art.gameObject);
                size.minWidth = size.preferredWidth = 64;
                size.minHeight = size.preferredHeight = 64;
                CardImages.Instance.Get(asking, about?.Printing, tex =>
                {
                    if (art == null || tex == null) return;
                    art.texture = tex;
                    float wide = (float)tex.width / tex.height; // its middle, square
                    art.uvRect = wide > 1 ? new Rect((1 - 1 / wide) / 2, 0, 1 / wide, 1) : new Rect(0, (1 - wide) / 2, 1, wide);
                    art.enabled = true;
                }, art: true);
                if (about != null)
                {
                    Hover.Attach(art.gameObject, () => preview.ShowBeside(about, art.rectTransform, LiveInfo(about)), () => preview.HideSoon());
                    Ui.Clickable(art.gameObject, () => Inspect(about));
                }
                words = Ui.Rect(row, "Words");
                Ui.GetOrAdd<LayoutElement>(words.gameObject).flexibleWidth = 1;
                var lines = Ui.VCol(words, 2, 0);
                lines.childControlHeight = true;
                lines.childForceExpandHeight = false;
                if (q.Title.IndexOf(asking, System.StringComparison.OrdinalIgnoreCase) < 0)
                    Ui.Text(words, asking, 18, Theme.TextDim, TextAlignmentOptions.Left, "Name");
            }
            var title = Ui.Text(words, Icons.Symbols(q.Title), 22, Theme.Text, TextAlignmentOptions.Left, "Title");
            title.fontStyle = FontStyles.Bold;
            if (!string.IsNullOrEmpty(q.Detail))
            {
                var detail = Ui.Text(box, Icons.Symbols(q.Detail), 18, Theme.TextDim, TextAlignmentOptions.Left, "Detail");
                detail.maxVisibleLines = 5;
                detail.overflowMode = TextOverflowModes.Ellipsis;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(box);
            box.anchoredPosition = new Vector2(-12, FeedBottom);
            Juice.Appear(box.gameObject, 0.96f);
            if (stackBox.gameObject.activeSelf) LayoutStackRail();
        }

        /// <summary>
        /// Your opening hand while another player decides: who we are waiting for, the hand (look, don't click),
        /// and Mulligan / Keep buttons that lock in your answer early (click the chosen one again to undo).
        /// </summary>
        void ShowWaitingHand()
        {
            var title = Ui.Text(decision, keptHand ? "You kept this hand" : "Your opening hand", 34, Color.white, TextAlignmentOptions.Center);
            Ui.Anchor(title.rectTransform, 0.1f, 0.84f, 0.9f, 0.94f);
            title.fontStyle = FontStyles.Bold;
            if (Theme.Display != null) title.font = Theme.Display;
            var wait = Ui.Text(decision, MulliganWaitText(), 22, Theme.Gold, TextAlignmentOptions.Center, "Mulligan Waiting");
            Ui.Anchor(wait.rectTransform, 0.1f, 0.78f, 0.9f, 0.84f);

            var cards = Ui.Rect(decision, "Hand");
            Ui.Anchor(cards, 0.05f, 0.32f, 0.95f, 0.76f);
            float scale = OpeningHand(cards, session.Me.hand.Count);
            foreach (var c in session.Me.hand)
            {
                var w = CardWidget.Create(cards, c, CardHighlight.None, scale, _ => { }, (System.Action<CardState>)(_ => { }));
                w.gameObject.AddComponent<HoverLift>();
            }
            if (keptHand) return; // nothing left to decide

            var row = OpeningHandActions.Row(decision);
            void Choice(string key, bool keep, string name)
            {
                bool picked = earlyChoice == key;
                var btn = Ui.Button(row, OpeningHandActions.Title(keep), () =>
                {
                    earlyChoice = picked ? null : key; // click the locked-in one again to undo
                    Sfx.Play("click");
                    RefreshDecision();
                }, 26, name);
                OpeningHandActions.Dress(btn, keep, waiting: true, queued: picked);
            }
            // Same order as the real question: Mulligan left, Keep right.
            Choice("mulligan", false, "Early Mulligan");
            Choice("keep", true, "Early Keep");
            OpeningHandActions.WaitingHint(decision, earlyChoice != null);
        }

        /// <summary>The opening hand, side by side and big enough to read; it overlaps only when the screen is too narrow.</summary>
        float OpeningHand(RectTransform cards, int count)
        {
            float width = root.rect.width * 0.9f, high = root.rect.height * 0.42f;
            high = Mathf.Min(high, Mathf.Max(root.rect.height * 0.31f, width / (0.24f + 0.76f * Mathf.Max(1, count))));
            float step = count > 1 ? Mathf.Min(high * 0.76f, (width - high) / (count - 1)) : high;
            Ui.HRow(cards, step - high, 0, TextAnchor.MiddleCenter);
            return high / CardWidget.BaseHeight;
        }

        /// <summary>Campaign fights: the game-over screen offers only Continue (back to the run's map).</summary>
        public System.Action Continue;

        /// <summary>
        /// The game's end isn't rushed: the board stays as it ended for a moment (the last hit lands, the life hits 0),
        /// then Victory / Defeat; its buttons come a beat later, so a click already on its way can't skip the moment.
        /// </summary>
        const float GameOverPause = 4f, GameOverButtonsDelay = 2.5f; // the user: 2.5 / 1 was still too fast
        float gameOverSeenAt = -1;

        static bool UseCommanderResultCaptions(string mode, bool hasContinuation, bool commanderBoard, GameOverMessage over)
        {
            if (mode != "Commander" || hasContinuation || over == null) return false;
            int finalSeats = over.seats?.Count ?? 0;
            return finalSeats >= 3 || (finalSeats == 0 && commanderBoard);
        }

        static (string winner, string turns) CommanderResultCaptions(GameOverMessage over)
        {
            if (over == null) return ("", "");
            string winner = over.draw || string.IsNullOrWhiteSpace(over.winner) ? "" :
                CommanderLobbyStyle.DisplayLabel(Short(over.winner));
            if (winner.Length > 0) winner = "Winner: " + winner;
            return (winner, over.turns > 0 ?
                "Turns: " + over.turns.ToString(System.Globalization.CultureInfo.InvariantCulture) : "");
        }

        void RefreshGameOver()
        {
            var over = session.GameOver;
            if (over == null || gameOverPanel != null) return;
            if (gameOverSeenAt < 0) gameOverSeenAt = Anim.Now;
            if (Anim.Now - gameOverSeenAt < GameOverPause) return; // Tick calls again until it's time
            gameOverPanel = Stage.Layer(Ui.Stretch(Ui.Panel(root, "Game Over", new Color(.02f, .027f, .024f, .8f)).rectTransform));
            Juice.Appear(gameOverPanel.gameObject, 1);
            bool won = !over.draw && session.Me != null && over.winner == session.Me.name;
            // Team games (Campaign): my team won when every seat of the other teams lost.
            var mine = over.seats.FirstOrDefault(x => session.Me != null && x.name == session.Me.name);
            if (mine != null && mine.team > 0) won = over.seats.Where(x => x.team != mine.team).All(x => x.lost);
            if (!over.draw) Sfx.Play(won ? "win" : "lose");
            string line = "";
            if (UseCommanderResultCaptions(session.Hello?.gameType, Continue != null, CommanderSeats, over))
            {
                var captions = CommanderResultCaptions(over);
                line = string.Join("  ·  ", new[] { over.seats.Count == 0 ? captions.winner : "", captions.turns }.Where(x => !string.IsNullOrEmpty(x)));
            }
            else if (Continue == null) line = (over.draw || over.seats.Count > 0 ? "After " : Short(over.winner) + " won after ") + over.turns + " turns";
            string Face(string seat)
            {
                var player = session.State?.players.FirstOrDefault(x => x.name == seat);
                return player == null ? null : Portrait(player)?.name; // remembered: Forge removes a beaten player's cards
            }
            var row = ResultScreen.Build(gameOverPanel, over, won, line, session.Me?.name, Short, Face);
            if (Continue != null) ResultScreen.Answer(row, "Continue", () => Continue(), "Continue", true); // Campaign: back to the map
            else
            {
                ResultScreen.Answer(row, "Menu", () => onMenu(), "Game Over Menu", false);
                ResultScreen.Answer(row, "Rematch", () => onRematch(), "Rematch", true);
            }
            Juice.Appear(row.gameObject, 0.92f);
            row.gameObject.SetActive(false);
            MainThread.After(GameOverButtonsDelay, () => { if (row != null) row.gameObject.SetActive(true); });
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
            bool blocked = Anim.Now < clicksBlockedUntil; // a view just closed under the pointer (see Tick)
            if (!blocked) lastClickedId = c.id;
            if (blocked || requestDialog.IsOpen) { pool.Find(c.id)?.GetComponent<HandCard>()?.ReleasePlay(); return; } // (a dropped card goes back)
            string zone = MyZoneOf(c.id);
            // A hand card stays where you saw it (lifted, or where it was dropped) until Forge answers, so whatever
            // Forge does next starts from there (see HandCard.PlayHeld).
            var held = zone == "hand" ? pool.Find(c.id)?.GetComponent<HandCard>() : null;
            if (held != null) held.HoldForPlay();
            if (zone == "hand" || zone == "command")
            {
                casting = c;
                castingZone = zone;
                var shown = pool.Find(c.id);
                castingFrom = shown != null ? shown.FlightPosition
                    : cardAnchors.TryGetValue(c.id, out var at) && at != null ? at.position : (Vector3?)null;
            }
            if (BlockClick(c)) { held?.ReleasePlay(); return; }
            // A card in hand you can't play right now: Forge would start a payment you can't finish. As in Arena,
            // nothing happens but a "no" (playable cards glow).
            // An empty list can also mean nothing is playable: a land is then still judged here, as its timing and
            // the land count Forge sends (extra land drops included) settle it.
            bool priority = (session.Prompt?.message ?? "").StartsWith("Priority:");
            bool landNo = zone == "hand" && c.IsLand && priority && session.Selection.actionableCardIds.Count == 0 && WhyNotNow(c) != null;
            if ((zone == "hand" || zone == "command") && priority
                && (session.Selection.actionableCardIds.Count > 0 // (empty = not known yet: let Forge decide)
                && !session.Selection.actionableCardIds.Contains(c.id) || landNo))
            {
                casting = null;
                held?.ReleasePlay();
                Sfx.Play("error");
                var no = pool.Find(c.id);
                no?.Shake();
                if (no != null) NotNowHint(no, WhyNotNow(c));
                return;
            }
            if (zone != "hand" && zone != "command") Sfx.Play("select"); // a target, attacker, blocker, ability...
            // Instant feedback: the card answers the click this very frame (a gold flash and a small kick), before
            // Forge's reply moves it. It only says the click was taken; Forge's state decides what happens.
            if (!session.ClickCard(c.id)) { held?.ReleasePlay(); return; }
            if (pool.Find(c.id) is CardWidget clicked && clicked != null)
            {
                clicked.HitFlash(new Color(0.62f, 0.95f, 0.78f));
                Juice.Punch(clicked.transform, zone == "hand" || zone == "command" ? 0.1f : 0.06f);
            }
        }

        /// <summary>
        /// Why a card in hand isn't playable now, when the rules make it plain (GDD D14: an invalid action returns
        /// with a reason where one is known). Forge alone decides; this only explains its "no". Null when unsure
        /// (most often mana or a missing target), then the card just shakes.
        /// </summary>
        string WhyNotNow(CardState c)
        {
            var s = session.State;
            var me = session.Me;
            if (s == null || me == null) return null;
            bool myTurn = s.activePlayerId == me.id;
            bool sorcerySpeed = myTurn && s.phase.StartsWith("MAIN") && s.stack.Count == 0;
            if (c.IsLand)
            {
                if (!myTurn) return "Lands only on your turn";
                if (int.TryParse(me.landLimit, out int limit) && me.landsPlayed >= limit) return "You've played your land this turn";
                if (!sorcerySpeed) return "Lands only in a main phase, with the stack empty";
                return null;
            }
            bool instantSpeed = (c.typeLine ?? "").Contains("Instant") || System.Text.RegularExpressions.Regex.IsMatch(c.text ?? "", @"(^|\n)Flash\b");
            if (!instantSpeed && !sorcerySpeed) return myTurn ? "Only in a main phase, with the stack empty" : "Only on your turn";
            return null;
        }

        GameObject notNow;

        /// <summary>A short line over the card that said no, fading out: one at a time.</summary>
        void NotNowHint(CardWidget w, string why)
        {
            if (notNow != null) Object.Destroy(notNow);
            if (string.IsNullOrEmpty(why) || noticeLayer == null) return;
            var plate = Ui.Round(Ui.Panel(noticeLayer, "Not Now", new Color(0.065f, 0.075f, 0.07f, 0.94f), false));
            notNow = plate.gameObject;
            var t = Ui.Text(plate.transform, why, 18, Theme.Text, TextAlignmentOptions.Center);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            Ui.Stretch(t.rectTransform);
            plate.rectTransform.sizeDelta = new Vector2(t.GetPreferredValues(why).x + 28, 34);
            var edge = plate.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(Theme.Danger.r, Theme.Danger.g, Theme.Danger.b, 0.8f);
            edge.effectDistance = new Vector2(1.5f, -1.5f);
            // Just above the card as drawn (its top edge, wherever the hand has lifted it).
            var corners = new Vector3[4];
            w.Motion.GetWorldCorners(corners);
            plate.transform.position = new Vector3((corners[1].x + corners[2].x) / 2, Mathf.Max(corners[1].y, corners[2].y), 0)
                + Vector3.up * 26f * plate.transform.lossyScale.y;
            plate.gameObject.AddComponent<FadeOut>().Duration = 1.6f;
        }

        int pendingBlocker = -1;      // Arena-style blocking: the creature you clicked, waiting for an attacker
        string pendingBlockerPrompt;  // ...for this prompt only

        /// <summary>
        /// Blocking the Arena way: click your creature, then the attacker it blocks. Forge's own order is the other way
        /// (it keeps one attacker selected, starting with the first, and each creature you click blocks that one), so a
        /// blocker clicked first went to whichever attacker happened to be selected. We hold your creature until you
        /// pick its attacker, then send Forge attacker + blocker (as dragging does). Returns true when handled here.
        /// </summary>
        bool BlockClick(CardState c)
        {
            string prompt = session.Prompt?.message ?? "";
            if (!prompt.StartsWith("Select creatures to block")) { pendingBlocker = -1; return false; }
            if (pendingBlockerPrompt != prompt) { pendingBlocker = -1; pendingBlockerPrompt = prompt; }
            var combat = session.State?.combat;
            bool isAttacker = combat != null && combat.Any(e => e.attackerId == c.id);
            bool isBlocking = combat != null && combat.Any(e => e.blockerIds.Contains(c.id));
            if (isAttacker)
            {
                if (pendingBlocker < 0) return false; // Forge: select this attacker for the next blockers
                AssignBlock(pendingBlocker, c.id);
                Sfx.Play("select");
                pendingBlocker = -1;
                Refresh();
                return true;
            }
            if (MyZoneOf(c.id) != "battlefield" || !c.IsCreature) return false; // not ours
            if (isBlocking && pendingBlocker == c.id)
            {
                // A second click on the same blocker clears it. The first only previews changes.
                Unblock(c.id);
                pendingBlocker = -1;
                Sfx.Play("select");
                Refresh();
                return true;
            }
            pendingBlocker = pendingBlocker == c.id ? -1 : c.id; // a second click puts it down again
            Sfx.Play("select");
            Refresh();
            return true;
        }

        // Forge toggles just the selected pair. Preserve other assignments for extra blockers.
        void AssignBlock(int blocker, int attacker)
        {
            var pairs = session.State.combat.Where(e => e.blockerIds.Contains(blocker)).ToList();
            bool removing = pairs.Any(e => e.attackerId == attacker);
            var target = session.State.combat.FirstOrDefault(e => e.attackerId == attacker);
            if (target == null) return;
            if (!removing && target.legalBlockerIds?.Contains(blocker) == false)
            {
                blockCheck = (attacker, blocker, Anim.Now - 1f);
                CheckBlock();
                return;
            }
            if (!removing && pairs.Count > 0 && session.FindCard(blocker)?.blockCapacity == 1)
                Unblock(blocker);
            session.ClickCard(attacker);
            session.ClickCard(blocker);
            blockCheck = null;
            if (!removing) blockCheck = (attacker, blocker, Anim.Now);
        }

        void Unblock(int blockerId)
        {
            foreach (var entry in session.State.combat.Where(e => e.blockerIds.Contains(blockerId)))
            {
                session.ClickCard(entry.attackerId);
                session.ClickCard(blockerId);
            }
        }

        bool DeclaringAttacks => (session.Prompt?.message ?? "").StartsWith("Select creatures to attack");
        bool Declaring => DeclaringAttacks || DeclaringBlocks;
        bool DeclaringBlocks => (session.Prompt?.message ?? "").StartsWith("Select creatures to block");

        /// <summary>My creatures that are blocking right now (while I declare blocks).</summary>
        List<int> MyBlockers() =>
            session.State?.combat == null ? new List<int>() :
            session.State.combat.SelectMany(e => e.blockerIds).Where(id => MyZoneOf(id) == "battlefield").Distinct().ToList();

        /// <summary>"Take back": every block I declared is taken back (Forge has no button for it).</summary>
        void ClearBlocks()
        {
            blockCheck = null;
            foreach (int id in MyBlockers()) Unblock(id);
            pendingBlocker = -1;
            Sfx.Play("click");
            Refresh();
        }

        (int attacker, int blocker, float at)? blockCheck;

        /// <summary>
        /// Forge refuses an illegal block without a word. Shortly after a block was sent, if the blocker isn't on that
        /// attacker, the attacker shakes (it is what stops the block, as Arena flashes the cause) and a note says why.
        /// </summary>
        void CheckBlock()
        {
            if (blockCheck == null || Anim.Now - blockCheck.Value.at < 0.6f) return;
            var (attackerId, blockerId, _) = blockCheck.Value;
            blockCheck = null;
            var entry = session.State?.combat?.FirstOrDefault(e => e.attackerId == attackerId);
            if (entry == null || entry.blockerIds.Contains(blockerId)) return;
            var attacker = session.FindCard(attackerId);
            var blocker = session.FindCard(blockerId);
            if (attacker == null || blocker == null) return;
            Sfx.Play("error");
            pool.Find(attackerId)?.Shake();
            ShowNotice(new NoticeMessage { type = "error", title = blocker.name + " can't block " + attacker.name, message = BlockReason(attacker, blocker) });
        }

        /// <summary>The likely reason, read from the two cards (Forge doesn't say). Empty when it isn't obvious.</summary>
        static string BlockReason(CardState attacker, CardState blocker)
        {
            if (blocker.tapped) return "It's tapped.";
            if (attacker.HasKeyword("Flying") && !blocker.HasKeyword("Flying") && !blocker.HasKeyword("Reach"))
                return "Flying: only creatures with flying or reach can block it.";
            if (attacker.HasKeyword("Horsemanship")) return "Horsemanship: only creatures with horsemanship can block it.";
            if (attacker.HasKeyword("Shadow")) return "Shadow: only creatures with shadow can block it.";
            string text = attacker.text ?? "";
            if (text.Contains("Protection from") || text.Contains("protection from"))
                return "Protection: it can't be blocked by creatures it has protection from.";
            if (text.Contains("can't be blocked")) return "Its text says it can't be blocked (by this creature).";
            if ((blocker.text ?? "").Contains("can't block")) return blocker.name + "'s text says it can't block.";
            return "";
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
        RectTransform tableRoot;
        RectTransform castingHolder;
        float castingScale = 1.9f;
        int castingShownId = -1;
        bool castingLingers;

        /// <summary>
        /// While a spell is being cast (costs, targets) Forge has taken it out of the hand but not yet put it on the
        /// stack. Arena keeps it in view: it hovers above the hand until it lands on the stack, or goes back.
        /// </summary>
        void EndCastingLinger()
        {
            if (!castingLingers) return;
            castingLingers = false;
            castingShownId = -1;
            if (castingHolder != null && casting == null) castingHolder.gameObject.SetActive(false);
        }

        void RefreshCasting(StateMessage s)
        {
            if (castingHolder == null)
            {
                castingHolder = Ui.Rect(root, "Casting");
                castingHolder.pivot = new Vector2(0.5f, 0.5f);
                castingHolder.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            }
            string zone = casting == null ? null : MyZoneOf(casting.id);
            bool onStack = casting != null && s != null && s.stack.Any(i => i.sourceCardId == casting.id);
            bool limbo = casting != null && s != null && zone == null && !onStack;
            // Cast: it stays where you watched it being paid for until its mana has merged in, then flies to the
            // spotlight from there (RefreshSpotlight), so the card is never gone in between.
            if (casting != null && onStack && castingShownId == casting.id && castingHolder.gameObject.activeSelf)
            {
                castingLingers = true;
                MainThread.After(1.5f, EndCastingLinger); // never left standing if the spotlight doesn't take it
            }
            if (casting != null && (onStack || (zone != null && zone != castingZone)))
                casting = null; // it arrived somewhere (still in its own zone = not played yet, keep waiting)
            if (castingLingers && !limbo) return;
            castingHolder.gameObject.SetActive(limbo);
            if (!limbo) { castingShownId = -1; return; }
            castingHolder.SetSiblingIndex(spotlightHolder.GetSiblingIndex());
            if (castingShownId == casting.id) return;
            castingShownId = casting.id;
            Ui.Clear(castingHolder);
            // It waits where it will stand on the stack, clear of the creatures you may be choosing between. With something
            // already on the stack that place is taken: beside it then.
            bool free = s.stack.Count == 0 && !spotlight.gameObject.activeSelf;
            float scale = castingScale = free ? SpellScale : 1.9f, high = CardWidget.BaseHeight * scale;
            castingHolder.sizeDelta = new Vector2(high, high);
            castingHolder.anchorMin = castingHolder.anchorMax = free ? Vector2.one : new Vector2(0.76f, (HandTop + SeamY) / 2);
            castingHolder.anchoredPosition = free ? new Vector2(-12 - RailWidth / 2, -RailTop - SpotCardTop - high / 2) : Vector2.zero;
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
                case CardHighlight.Playable: live.Append("<color=#6FDCA8>You can play or use this now.</color>\n"); break;
                case CardHighlight.AutoTap: live.Append("<color=#F59E0B>Auto-pay would tap this.</color>\n"); break;
                case CardHighlight.Selectable: live.Append("<color=#93C5FD>You can choose this.</color>\n"); break;
                case CardHighlight.Chosen: live.Append("Chosen.\n"); break;
            }
            string combat = session.CombatDescription(c.id);
            if (combat != null) live.Append("<color=#F87171>").Append(combat).Append("</color>\n");
            if (c.IsCreature)
            {
                bool changed = c.basePower.HasValue && c.baseToughness.HasValue && (c.basePower != c.power || c.baseToughness != c.toughness);
                if (changed) live.Append("Now <b>").Append(c.power).Append('/').Append(c.toughness).Append("</b>")
                    .Append($" (printed {c.basePower}/{c.baseToughness}). "); // unchanged: the card itself says it
            }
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
        /// <summary>A coin flip or dice roll from Forge, animated over the table (see <see cref="TableFx"/>).</summary>
        void ShowFx(FxMessage fx)
        {
            if (fx.fx == "stack")
            {
                if (fx.outcome == "resolved") Sfx.Play("resolve");
                else if (fx.outcome == "countered" || fx.outcome == "fizzled") Sfx.Play("counter");
                var source = session.StackItem(fx.stackId)?.source;
                string failed = fx.outcome == "countered" ? "Countered" : fx.outcome == "fizzled" ? "No valid target" : fx.outcome == "removed" ? "Removed" : null;
                // The spotlighted object didn't resolve: the verdict is stamped on its card (cause, then effect: no
                // effect flies to its targets, see ResolveStrike). Anything else gets the notice.
                bool stamped = failed != null && (fx.stackId == spotlightItemId
                    ? StampSpotlight(failed.ToUpperInvariant(), fx.outcome == "countered")
                    : StampPileRow(fx.stackId, failed.ToUpperInvariant(), fx.outcome == "countered"));
                if (failed != null && !stamped && source != null)
                    ShowNotice(new NoticeMessage { title = failed, message = source.name });
            }
            else if (fx.fx == "coin")
            {
                var p = fx.player.HasValue ? session.FindPlayer(fx.player.Value) : null;
                string who = p == null ? null : session.MyPlayerIds.Contains(p.id) ? "You" : Short(p.name);
                TableFx.Coin(noticeLayer, fx.heads, who);
            }
            else if (fx.fx == "dice" && fx.results != null && fx.results.Count > 0)
                TableFx.Dice(noticeLayer, fx.sides, fx.results);
        }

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
            var t = Ui.Text(bubble, text, 20, Theme.Hex("#06120D"), TextAlignmentOptions.Center);
            t.fontStyle = FontStyles.Bold;
            t.raycastTarget = false;
            bubble.sizeDelta = new Vector2(t.GetPreferredValues(text).x + 36, 44);
            Ui.Stretch(t.rectTransform);
            bubble.gameObject.AddComponent<FadeOut>().Duration = 3.2f;
            Sfx.Play("click");
        }

        RectTransform eventFeed;
        CanvasGroup newsGroup;

        /// <summary>Public land and zone changes: a line in the news lane (NewsLine).</summary>
        void ShowPlayerEvent(HistoryEntry e)
        {
            if (session.State == null || string.IsNullOrEmpty(e.Text)) return;
            int playerId = -1;
            string line = null;
            if (e.Kind == "LAND")
            {
                // "AI 2 (nissa) played Ancient Tomb"
                var m = System.Text.RegularExpressions.Regex.Match(e.Text, @"^(.+?) played (.+)$");
                if (!m.Success) return;
                var p = session.State.players.FirstOrDefault(x => x.name == m.Groups[1].Value);
                if (p == null || session.MyPlayerIds.Contains(p.id)) return; // you saw your own land drop
                playerId = p.id;
                line = Icons.Game(Icons.Cards) + "  " + m.Groups[2].Value;
            }
            else if (e.Kind == "ZONE_CHANGE")
            {
                // "Kozilek was put into Graveyard from Battlefield." / "... into Exile from Battlefield."
                var m = System.Text.RegularExpressions.Regex.Match(e.Text, @"^(.+?) was put into (Graveyard|Exile) from Battlefield");
                if (!m.Success || !e.CardId.HasValue) return;
                var card = session.FindCard(e.CardId.Value);
                if (card == null || card.token) return; // tokens (treasures, clues...) vanish: not worth a banner
                playerId = card.ownerId;
                bool grave = m.Groups[2].Value == "Graveyard";
                line = Icons.Game(grave ? Icons.Tombstone : Icons.Exile) + "  " + m.Groups[1].Value;
            }
            if (line == null) return;
            var owner = session.FindPlayer(playerId);
            if (owner == null) return;
            string who = session.MyPlayerIds.Contains(playerId) ? "You" : Short(owner.name);
            NewsLine("<b>" + who + "</b>   " + line, false, 3.5f);
        }

        RectTransform toasts;

        /// <summary>Forge's notes (an opponent's choice, "X picked {W}", errors): a line in the news lane (NewsLine).</summary>
        void ShowNotice(NoticeMessage n)
        {
            string Clean(string x) => string.IsNullOrEmpty(x) ? "" : Icons.Symbols(System.Text.RegularExpressions.Regex.Replace(x, @" \(\d+\)", "").Trim());
            string title = Clean(n.title), message = Clean(n.message);
            if (title == message || message.StartsWith(title + " ")) title = ""; // Forge often repeats the card name
            bool error = n.type == "error";
            string head = title.Length == 0 ? "" : "<color=" + (error ? "#F87171" : "#BDB7A8") + ">" + title.ToUpperInvariant() + "</color>   ";
            NewsLine(head + message, error, error ? 9f : 6f);
        }

        /// <summary>
        /// NEWS LANE (structural redesign): everything that only informs (Forge's notes, an opponent's land drop, a
        /// card dying or exiled, errors) shares one quiet lane in the seam right of the phase strip, where no card,
        /// portrait or decision ever sits. Text lines with a thin tick, no panel, no accent fill, so news never looks
        /// like something to answer (that is the decision column's job). Two lines at most, newest last; they fade.
        /// Clicks pass through.
        /// </summary>
        void NewsLine(string text, bool error, float seconds)
        {
            if (toasts == null)
            {
                toasts = eventFeed = Ui.Rect(noticeLayer, "News");
                toasts.anchorMin = toasts.anchorMax = toasts.pivot = Vector2.zero;
                var col = Ui.VCol(toasts, 2, 0);
                col.childControlHeight = true;
                col.childForceExpandHeight = false;
                col.childAlignment = TextAnchor.MiddleLeft;
                newsGroup = toasts.gameObject.AddComponent<CanvasGroup>();
                newsGroup.blocksRaycasts = false;
                SyncDecisionLayers();
            }
            LayoutNews();
            var item = Ui.Rect(toasts, error ? "Notice Error" : "Notice");
            Ui.Size(item, -1, 24);
            var backing = Ui.Panel(item, "Back", EclipseInk, false).rectTransform; // as long as its words, not the whole lane
            Ui.Anchor(backing, 0, 0, 0, 1);
            backing.pivot = new Vector2(0, 0.5f);
            var tick = Ui.Panel(item, "Tick", error ? Theme.Danger : new Color(Theme.TextDim.r, Theme.TextDim.g, Theme.TextDim.b, 0.7f), false).rectTransform;
            Ui.Anchor(tick, 0, 0.15f, 0, 0.85f);
            tick.sizeDelta = new Vector2(2, 0);
            tick.anchoredPosition = new Vector2(1, 0);
            var t = Ui.Text(item, Icons.Symbols(text), 15, error ? Theme.Danger : Theme.Text, TextAlignmentOptions.MidlineLeft);
            t.richText = true;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            Ui.Stretch(t.rectTransform, 10, 0, 6, 0);
            backing.sizeDelta = new Vector2(Mathf.Min(t.preferredWidth + 24, toasts.rect.width), 0);
            item.gameObject.AddComponent<FadeOut>().Duration = seconds;
            Juice.Appear(item.gameObject, 0.98f);
            for (int i = 0; i < toasts.childCount - 2; i++) Object.Destroy(toasts.GetChild(i).gameObject);
        }
    }

    /// <summary>
    /// For information panels that float over the board (the stack spotlight, the toasts): clicks pass through to the
    /// cards underneath, and the panel fades while the pointer is over it so you can see what it covers. Set Solid to
    /// make it clickable and fully visible again (the spotlighted spell can be targeted).
    /// </summary>
    public sealed class SeeThrough : MonoBehaviour
    {
        /// <summary>True: blocks clicks and never fades (it is something to click right now).</summary>
        public bool Solid;
        /// <summary>The area that counts as "over it" (default: this object).</summary>
        public RectTransform Area;
        /// <summary>How visible it stays while the pointer is over it (fade mode).</summary>
        public float HoverAlpha = 0.2f;
        /// <summary>
        /// Slide mode (the stack spotlight; the user didn't want it see-through): instead of fading, it slides right,
        /// off the screen's edge, leaving a narrow tab, and comes back when the pointer leaves. Area must then be a
        /// rectangle that does not move (where the panel sits at rest), or it would slide back and forth.
        /// </summary>
        public bool Slide;
        /// <summary>Not shown at all for now (a popup shows the same card beside its question).</summary>
        public bool Hidden;
        /// <summary>Share of its width that slides off screen (the rest stays as a tab at the edge).</summary>
        public float SlideShare = 0.88f;
        CanvasGroup group;
        Vector2 home;
        bool homeKnown;

        void Awake() => group = Ui.GetOrAdd<CanvasGroup>(gameObject);

        void Update()
        {
            group.blocksRaycasts = Solid;
            var area = Area != null ? Area : (RectTransform)transform;
            bool over = !Solid && area.gameObject.activeInHierarchy && (!Slide || HasContent())
                && RectTransformUtility.RectangleContainsScreenPoint(area, Input.mousePosition, null);
            if (Slide)
            {
                var rt = (RectTransform)transform;
                if (!homeKnown) { home = rt.anchoredPosition; homeKnown = true; }
                group.alpha = 1;
                Vector2 target = home + (over ? new Vector2(rt.rect.width * rt.localScale.x * SlideShare, 0) : Vector2.zero);
                rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, target, 1f - Mathf.Exp(-14f * Anim.Dt));
                return;
            }
            // Ease toward the target so it doesn't flicker as the pointer crosses the edge.
            float alpha = Hidden ? 0f : over ? HoverAlpha : 1f;
            group.alpha = Mathf.MoveTowards(group.alpha, alpha, Anim.Dt * 6f);
        }

        /// <summary>Something is shown in it (an empty holder doesn't move away from the pointer).</summary>
        bool HasContent()
        {
            foreach (Transform child in transform) if (child.gameObject.activeSelf) return true;
            return false;
        }
    }

    /// <summary>One turn announcement; both presentations share the same clock and lifetime.</summary>
    public sealed class TurnBannerMotion : MonoBehaviour
    {
        Image scrim;
        RectTransform ribbon;
        TextMeshProUGUI text;
        CanvasGroup group;
        public Image Sweep, Glow;
        Color glowColor = Color.clear;
        float age;
        bool commanderSeats;
        const float Open = 0.18f, Hold = 0.44f, Close = 0.2f;
        internal const float RestTracking = 6f;

        public void Init(Image scrim, RectTransform ribbon, TextMeshProUGUI text, CanvasGroup group, float delay = 0,
            bool commanderSeats = false)
        {
            this.commanderSeats = commanderSeats;
            age = -delay; // waits hidden until then
            if (delay <= 0) Anim.Mark("turn-banner");
            this.scrim = scrim;
            this.ribbon = ribbon;
            this.text = text;
            this.group = group;
            Apply(0);
        }

        void Update()
        {
            bool waiting = age < 0;
            age += Anim.Dt;
            if (waiting && age >= 0) Anim.Mark("turn-banner");
            Apply(Mathf.Max(0, age));
            if (age >= Open + Hold + Close) Destroy(gameObject);
        }

        static float StillOpacity(float a)
        {
            float t = Mathf.Clamp01(Mathf.Min(a / Open, (Open + Hold + Close - a) / Close));
            return t * t * (3f - 2f * t); // ease the whole ribbon together, not the lettering separately
        }

        void Apply(float a)
        {
            if (Glow != null && glowColor == Color.clear) glowColor = Glow.color;
            // Check the live preference on every frame: a change mid-sweep must restore the entire resting pose.
            if (commanderSeats && Anim.Reduced)
            {
                ribbon.localScale = Vector3.one;
                scrim.color = new Color(0, 0, 0, 0.32f);
                text.transform.localScale = Vector3.one;
                text.rectTransform.anchoredPosition = Vector2.zero;
                text.characterSpacing = RestTracking;
                text.alpha = 1f;
                if (Glow != null) Glow.color = glowColor;
                if (Sweep != null) Sweep.color = Color.clear;
                group.alpha = StillOpacity(a);
                return;
            }

            float open = Anim.OutCubic(a / Open);
            float close = a > Open + Hold ? Anim.InCubic((a - Open - Hold) / Close) : 0f;
            ribbon.localScale = new Vector3(open, 1f - 0.35f * close, 1);
            scrim.color = new Color(0, 0, 0, 0.32f * open * (1 - close));
            // The words arrive spaced out and draw together as they settle (then drift a touch while held).
            float settle = Anim.OutCubic(Mathf.Clamp01((a - 0.02f) / 0.24f));
            text.transform.localScale = Vector3.one * Mathf.Lerp(1.08f, 1f, settle);
            text.characterSpacing = Mathf.Lerp(28f, RestTracking, settle) + 2f * Mathf.Clamp01((a - Open) / Hold);
            // Never words without their band: they come in as it opens and are gone before it closes.
            float wordsOut = Mathf.Clamp01((a - (Open + Hold)) / Close); // words and band leave together
            text.alpha = settle * open * open * (1 - wordsOut) * (1 - wordsOut);
            // The words glide in from the left, hold, and leave to the right: the turn passes on.
            text.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-120f, 0f, settle) + 120f * Anim.InCubic(wordsOut), 0);
            if (Glow != null)
            {
                // The side's colour comes up as the band opens (at a sliver it read as a blocky plate).
                Glow.color = new Color(glowColor.r, glowColor.g, glowColor.b, glowColor.a * open * open * (1 - close));
            }
            if (Sweep != null)
            {
                // One streak of light runs across the band while it opens and settles.
                float u = Mathf.Clamp01((a - 0.04f) / 0.32f);
                float width = ribbon.rect.width;
                Sweep.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-200f, width + 200f, Anim.InOutCubic(u)), 0);
                Sweep.color = new Color(1f, 0.95f, 0.85f, 0.8f * Mathf.Sin(u * Mathf.PI));
            }
            group.alpha = Mathf.Sqrt(open) * (1 - close * close); // fades in as it opens: no dark slab first
        }
    }

    /// <summary>Draws a card above the rest of the table for a while (a swinging attacker crossing other cards).</summary>
    public sealed class DrawOnTop : MonoBehaviour
    {
        float until;
        Canvas canvas;
        GraphicRaycaster raycaster;
        int stage;

        public void For(float seconds)
        {
            until = Mathf.Max(until, Anim.Now + seconds);
            if (canvas != null || GetComponent<Canvas>() != null) return; // already drawn on its own layer
            canvas = gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 25; // under lifted hand cards (30) and the hover preview (100)
            raycaster = gameObject.AddComponent<GraphicRaycaster>(); // a nested canvas needs its own to stay clickable
        }

        void Update()
        {
            if (Anim.Now < until) return;
            // The raycaster depends on the canvas: remove it first, the canvas a frame later.
            if (stage == 0 && raycaster != null) { Destroy(raycaster); stage = 1; return; }
            if (canvas != null) Destroy(canvas);
            Destroy(this);
        }
    }
}
