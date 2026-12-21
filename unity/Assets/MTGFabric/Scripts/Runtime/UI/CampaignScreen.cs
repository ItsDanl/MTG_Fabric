using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Campaign;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Campaign mode between fights, the same for the host and for friends: the lobby (invite code, starter decks,
    /// AI allies, Start) and the act's map (everyone's HP on top, paths, click a node to vote for it).
    /// Redrawn from the run each time it changes.
    /// </summary>
    public sealed class CampaignScreen
    {
        readonly RectTransform root, heroBar, body;
        readonly ICampaignSession session;
        readonly string contentRoot;
        readonly Func<string> inviteCode; // host: the invite code once the router answered (null until then)
        /// <summary>Host: can friends at other houses get in? Router and firewall state (rich text), or null while checking.</summary>
        public Func<string> NetStatus;
        /// <summary>Host: Windows Firewall would block friends; the lobby offers to fix it.</summary>
        public Func<bool> FirewallBlocked;
        public Action FixFirewall;
        string shownNet;
        string shownInvite;
        readonly Action leave;
        readonly Button deckButton;
        readonly Image deckBadge;
        readonly TextMeshProUGUI packStatus;
        readonly TextMeshProUGUI deckBadgeText;
        bool deckOpen;
        float deckScroll = 1, teamScroll = 1;

        public CampaignScreen(Transform canvas, ICampaignSession session, string contentRoot, Func<string> inviteCode, Action leave)
        {
            this.session = session;
            this.contentRoot = contentRoot;
            this.inviteCode = inviteCode;
            this.leave = leave;
            var bg = Ui.Panel(canvas, "Campaign", Color.white);
            bg.sprite = Theme.TableSurface();
            root = Ui.Stretch(bg.rectTransform);
            var shade = Ui.Panel(root, "Shade", new Color(0.047f, 0.053f, 0.05f, 0.62f), false);
            Ui.Stretch(shade.rectTransform);

            var masthead = Ui.Panel(root, "Campaign navigation", Theme.Background, false);
            Ui.Anchor(masthead.rectTransform, 0, 1, 1, 1);
            masthead.rectTransform.offsetMin = new Vector2(0, -96);
            Divider(masthead.rectTransform, 0);
            var back = Ui.Button(root, "Leave campaign", () => leave(), 18, "Leave");
            Theme.Ghost(back);
            var brt = (RectTransform)back.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0, 1);
            brt.sizeDelta = new Vector2(186, 48);
            brt.anchoredPosition = new Vector2(24, -20);
            Tooltip.Attach(back.GetComponent<Image>(), "<b>Leave</b>" + (session.IsHost ? "\n<color=#D6CEBF>Return to Adventure Saves.</color>" : ""));

            heroBar = Ui.Rect(root, "Heroes");
            heroBar.anchorMin = new Vector2(0, 1);
            heroBar.anchorMax = new Vector2(1, 1);
            heroBar.pivot = new Vector2(0.5f, 1);
            heroBar.sizeDelta = new Vector2(-460, 64); // room for Leave (left) and EDIT DECK (right)
            heroBar.anchoredPosition = new Vector2(0, -12);
            Ui.HRow(heroBar, 12, 0, TextAnchor.MiddleCenter);

            body = Ui.Rect(root, "Body");
            Ui.Stretch(body, 40, 48, 40, 112);

            // Deck building stays available between fights at the top right. A badge counts
            // my unopened packs (see RedrawDeckBadge).
            deckButton = Ui.Primary(Ui.Button(root, Icons.Game(Icons.Cards) + "  EDIT DECK", () => { deckOpen = !deckOpen; Redraw(); }, 20, "Deck"));
            var drt = (RectTransform)deckButton.transform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(1, 1);
            drt.sizeDelta = new Vector2(200, 54);
            drt.anchoredPosition = new Vector2(-16, -14);
            Tooltip.Attach(deckButton.GetComponent<Image>(), "<b>Edit your deck</b>\n<color=#D6CEBF>Open packs, swap cards, wear gear, and share things with the team (right-click anything).</color>");
            deckBadge = Ui.Round(Ui.Panel(deckButton.transform, "Badge", Theme.PanelActive, false));
            var bart = deckBadge.rectTransform;
            bart.anchorMin = bart.anchorMax = bart.pivot = new Vector2(1, 1);
            bart.sizeDelta = new Vector2(30, 26);
            bart.anchoredPosition = new Vector2(8, 10);
            deckBadgeText = Ui.Text(deckBadge.transform, "", 15, Color.white, TextAlignmentOptions.Center);
            Ui.Stretch(deckBadgeText.rectTransform);
            deckBadgeText.fontStyle = FontStyles.Bold;
            packStatus = Ui.Text(drt, "", 16, Theme.Accent, TextAlignmentOptions.Center, "Pack status");
            Ui.Anchor(packStatus.rectTransform, 0, 0, 1, 0);
            packStatus.rectTransform.offsetMin = new Vector2(0, -27);
            packStatus.rectTransform.offsetMax = Vector2.zero;
            session.Changed += Redraw;
            Cards.PreferredPrintings.Changed += ArtChanged;
            Redraw();
        }

        static void Divider(RectTransform parent, float y)
        {
            var edge = Ui.Panel(parent, "Divider", Theme.GoldDeep, false);
            Ui.Anchor(edge.rectTransform, 0, y, 1, y);
            edge.rectTransform.offsetMax = new Vector2(0, 2);
        }

        public void Hide()
        {
            PackOpening.Close();
            RightClickMenu.Close();
            root.gameObject.SetActive(false);
        }

        void ArtChanged(string cardName) { if (root.gameObject.activeInHierarchy) Redraw(); }

        public void Show()
        {
            ClearReveal();
            shownHand = null;
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Redraw();
        }

        public void Destroy()
        {
            session.Changed -= Redraw;
            Cards.PreferredPrintings.Changed -= ArtChanged;
            PackOpening.Close();
            UnityEngine.Object.Destroy(root.gameObject);
        }

        /// <summary>Called every frame: the invite code arrives late (the router answers in the background).</summary>
        public void Tick()
        {
            // A pack callback can pause the host during its click; close the overlay after the callback unwinds.
            if (session.IsHost && session.Problem != null && PackOpening.IsOpen) PackOpening.Close();
            // Host, after the lobby: the network state stays visible (bottom left) while something blocks friends.
            if (session.IsHost && session.Run != null && session.Run.status != RunState.Status.Lobby && NetLine() != shownNetBar)
            {
                shownNetBar = NetLine();
                DrawNetBar();
            }
            if (shopSearchAt >= 0 && Anim.Now >= shopSearchAt && shopShelf != null && root.gameObject.activeInHierarchy)
            {
                shopSearchAt = -1;
                RefreshShopShelf(session.Run);
                FillTextFaces();
            }
            if (deckOpen && root.gameObject.activeInHierarchy && !EscapeMenu.HasKeyboard) DeckKeys();
            else if (hoveredShopCard != null && Input.GetKeyDown(KeyCode.P) && !PrintingPicker.IsOpen && !Ui.Typing()) PrintingPicker.Show(root.parent, hoveredShopCard);
            // Only the lobby shows the invite: elsewhere this would rebuild the screen every frame
            // (restarting every appear animation, so the reward cards never became visible).
            if (session.IsHost && session.Run?.status == RunState.Status.Lobby &&
                (inviteCode() != shownInvite || NetLine() != shownNet)) Redraw();
        }

        /// <summary>The ids of the hand last shown (to tell when the vote just picked one of them).</summary>
        HashSet<int> shownHand;

        void Redraw()
        {
            var run = session.Run;
            bool restoreShopFocus = shopSearchInput != null && shopSearchInput.isFocused;
            int shopCaret = restoreShopFocus ? shopSearchInput.caretPosition : 0;
            shopSearchInput = null;
            shopShelf = gearDetails = null;
            shopSearchAt = -1;
            TrackShop(run);
            Tooltip.HideAll(); // the element under it may be gone
            // The vote just ended: show the chosen card for a moment.
            if (run.status != RunState.Status.Map && shownHand != null && run.Current != null && shownHand.Contains(run.Current.id)
                && run.status != RunState.Status.Lost && session.Problem == null)
                ShowReveal(run, run.Current);
            shownHand = run.status == RunState.Status.Map && run.hand.Count > 0 ? new HashSet<int>(run.hand.Select(e => e.id)) : null;
            DrawHeroes(run);
            if (session.Problem == null) AnnounceNewPacks(run);
            Ui.Clear(body);
            preview?.Hide();
            bool canBuild = session.Problem == null && CampaignRules.CanBuildDecks(run) && run.Hero(session.MyHeroId) != null;
            if (!canBuild) deckOpen = false;

            deckButton.gameObject.SetActive(canBuild && !deckOpen);
            RedrawDeckBadge(run);
            if (deckOpen) { DrawDeck(run); return; }
            if (session.Problem != null) { Centre(session.Problem, Theme.TextDim, 24); return; }
            switch (run.status)
            {
                case RunState.Status.Lobby: DrawLobby(run); break;
                case RunState.Status.Reward: DrawReward(run); break;
                case RunState.Status.Room: DrawRoom(run); break;
                case RunState.Status.Won: DrawEnd(run, true); break;
                case RunState.Status.Lost: DrawEnd(run, false); break;
                case RunState.Status.Fight: DrawFightCall(run); break;
                default: DrawCrossroads(run); break;
            }
            FillTextFaces();
            if (restoreShopFocus && shopSearchInput != null && !PackOpening.IsOpen && !PrintingPicker.IsOpen && !EscapeMenu.HasKeyboard)
            {
                shopSearchInput.ActivateInputField();
                shopSearchInput.caretPosition = Mathf.Min(shopCaret, shopSearchInput.text.Length);
            }
        }

        /// <summary>The EDIT DECK badge: how many unopened packs I have and any still being prepared.</summary>
        void RedrawDeckBadge(RunState run)
        {
            int packs = run.Hero(session.MyHeroId)?.packs.Count ?? 0;
            deckBadge.gameObject.SetActive(packs > 0);
            int pending = run.Hero(session.MyHeroId)?.packsOwed ?? 0;
            packStatus.text = pending > 0 ? $"Preparing packs ({pending})" : packs > 0 ? "Open packs in your deck" : "";
            deckBadgeText.text = packs.ToString();
        }

        void Centre(string text, Color color, float size)
        {
            var t = Ui.Text(body, text, size, color, TextAlignmentOptions.Center);
            Ui.Stretch(t.rectTransform);
            if (Theme.Display != null) t.font = Theme.Display;
        }

        // ---- Heroes: name, HP, starter colours ----

        TMP_InputField editing; // a name being typed: the hero bar isn't rebuilt under it

        void DrawHeroes(RunState run)
        {
            if (editing != null && editing.isFocused) return;
            editing = null;
            Ui.Clear(heroBar);
            foreach (var h in run.heroes)
            {
                bool me = h.id == session.MyHeroId;
                var pill = Ui.Panel(heroBar, "Hero " + h.name, me ? Theme.AllyPanel : Theme.Panel);
                Ui.Size(pill, 230, 56);
                if (me)
                {
                    var stripe = Ui.Panel(pill.transform, "You", Theme.Accent, false);
                    Ui.Anchor(stripe.rectTransform, 0, 0, 0, 1);
                    stripe.rectTransform.offsetMax = new Vector2(4, 0);
                }
                // In the lobby you name yourself (the host also names AI allies); later the name is fixed.
                bool editable = session.Problem == null && run.status == RunState.Status.Lobby && (me || (h.ai && session.IsHost));
                if (editable)
                {
                    string heroId = h.id;
                    var field = MenuScreen.Input(pill.transform, me ? "Your name" : "Ally name", false);
                    Ui.Stretch((RectTransform)field.transform, 8, 26, 60, 2);
                    field.text = h.name;
                    field.characterLimit = CampaignHost.MaxNameLength;
                    field.textComponent.fontSize = 16;
                    field.textComponent.color = me ? Theme.Gold : Theme.Text;
                    field.GetComponent<Image>().color = new Color(0, 0, 0, 0.25f);
                    field.onSelect.AddListener(_ => editing = field);
                    field.onEndEdit.AddListener(text =>
                    {
                        editing = null;
                        if (me && text.Trim().Length > 0) PlayerPrefs.SetString("PlayerName", text.Trim());
                        session.Rename(heroId, text);
                    });
                    if (h.ai)
                    {
                        var tag = Ui.Text(pill.transform, "AI", 13, Theme.TextDim, TextAlignmentOptions.TopRight);
                        Ui.Stretch(tag.rectTransform, 0, 26, 14, 8);
                    }
                }
                else
                {
                    var name = Ui.Text(pill.transform, h.name + (h.ai ? " <color=#6B7280>AI</color>" : ""), 18, me ? Theme.Gold : Theme.Text, TextAlignmentOptions.TopLeft);
                    Ui.Stretch(name.rectTransform, 14, 26, 70, 6);
                    name.overflowMode = TextOverflowModes.Ellipsis;
                    name.textWrappingMode = TextWrappingModes.NoWrap;
                }
                // Second line: the starter deck; while voting, whether this hero has voted.
                string second = DeckFile.ShortName(h.starterDeck);
                if (run.status == RunState.Status.Map && run.hand.Count > 0)
                    second += h.ai ? "" : run.votes.ContainsKey(h.id) ? "  <color=#4FB286>Voted</color>" : "  <color=#8A93A6>Choosing…</color>";
                else if (run.status == RunState.Status.Room && !h.ai)
                    second += run.choices.ContainsKey(h.id) ? "  <color=#8A93A6>Choosing…</color>" : "  <color=#4FB286>Done</color>";
                var deck = Ui.Text(pill.transform, second, 14, Theme.TextDim, TextAlignmentOptions.BottomLeft);
                Ui.Stretch(deck.rectTransform, 14, 6, 70, 26);
                deck.textWrappingMode = TextWrappingModes.NoWrap;
                if (run.status != RunState.Status.Lobby)
                {
                    // Pathfinder (breaks tied votes) and equipment, on hover.
                    bool pathfinder = !h.ai && run.heroes.Count(x => !x.ai) > 1 && CampaignRules.Pathfinder(run)?.id == h.id;
                    var gear = Items.Of(h, contentRoot).ToList();
                    string tip = "<b>" + h.name + "</b>" + (h.ai ? " <color=#8A93A6>AI ally</color>" : "") +
                                 $"\n<color=#D6CEBF>{h.hp}/{h.maxHp} HP · {h.deck.Count}-card deck · {h.gold} gold</color>" +
                                 (pathfinder ? "\n<color=#6FDCA8>Pathfinder</color><color=#D6CEBF>: breaks tied votes this floor.</color>" : "") +
                                 (gear.Count > 0 ? "\n\n<b>Equipment</b>\n<color=#D6CEBF>" + string.Join("\n", gear.Select(i => i.name + " <color=#8A93A6>(" + i.slot + ")</color>")) + "</color>" : "");
                    Tooltip.Attach(pill, tip);
                    if (pathfinder || gear.Count > 0)
                    {
                        var badges = Ui.Text(pill.transform, (pathfinder ? Icons.Game(Icons.Target, "#6FDCA8") : "") +
                            (gear.Count > 0 ? " <size=13><color=#8A93A6>" + Icons.Game(Icons.Shield) + gear.Count + "</color></size>" : ""),
                            15, Theme.Text, TextAlignmentOptions.TopRight);
                        Ui.Stretch(badges.rectTransform, 0, 30, 70, 6);
                        badges.raycastTarget = false;
                    }
                }
                if (run.status != RunState.Status.Lobby)
                {
                    var hp = Ui.Text(pill.transform, Icons.Game(Icons.Heart, "#E5484D") + " " + h.hp + "<size=14><color=#8A93A6>/" + h.maxHp + "</color></size>",
                        22, Theme.Text, TextAlignmentOptions.MidlineRight);
                    Ui.Stretch(hp.rectTransform, 0, 0, 14, 0);
                    hp.fontStyle = FontStyles.Bold;
                }
                else if (session is CampaignHost host && !host.IsConnected(h.id) && !h.ai)
                    Tooltip.Attach(pill, "<b>Disconnected</b>");
            }
            if (run.status != RunState.Status.Lobby)
            {
                // My own gold (everyone has their own purse) and the team's shared card pool.
                var purse = Ui.Round(Ui.Panel(heroBar, "Team", new Color(0.046f, 0.052f, 0.049f, 0.85f)));
                Ui.Size(purse, 150, 56);
                Tooltip.Attach(purse, "<b>Your gold</b>\n<color=#D6CEBF>Every reward pays each hero in full; you spend only your own." +
                    (CampaignRules.IsSolo(run) ? $"\nPlaying solo: gold ×{Balance.SoloGoldMultiplier}." : "") + "</color>");
                var t = Ui.Text(purse.transform, "<color=#6FDCA8>" + Rooms.Gold(run.Hero(session.MyHeroId)) + "</color> gold\n<size=14><color=#8A93A6>" +
                    run.inventory.Count + (run.inventory.Count == 1 ? " card" : " cards") + "</color></size>", 20, Theme.Text, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform);
                // Lives: fights the team can still lose (gold shields left, grey ones spent).
                int lives = CampaignRules.Lives(run.difficulty), left = CampaignRules.LivesLeft(run);
                var livesPill = Ui.Round(Ui.Panel(heroBar, "Lives", new Color(0.046f, 0.052f, 0.049f, 0.85f)));
                Ui.Size(livesPill, Mathf.Max(70, 30 * lives + 24), 56);
                var shields = new System.Text.StringBuilder();
                for (int i = 0; i < lives; i++) shields.Append(Icons.Game(Icons.Shield, i < left ? "#6FDCA8" : "#3C4440"));
                var lt = Ui.Text(livesPill.transform, shields + "\n<size=14><color=#8A93A6>" + left + (left == 1 ? " life" : " lives") + "</color></size>",
                    22, Theme.Text, TextAlignmentOptions.Center);
                Ui.Stretch(lt.rectTransform);
                Tooltip.Attach(livesPill, "<b>Lives</b>\n<color=#D6CEBF>Fights the team can lose. A lost fight costs a life and gives no reward; " +
                    "with none left, the run is over.</color>");
                if (run.inventory.Count > 0)
                    Tooltip.Attach(purse, "<b>Team cards</b>\n<color=#D6CEBF>" + string.Join("\n", run.inventory.GroupBy(c => c).Select(g => (g.Count() > 1 ? g.Count() + " × " : "") + g.Key)) + "</color>");
            }
        }

        // ---- Lobby ----

        static readonly Dictionary<string, string> GuildColours = new Dictionary<string, string>
        {
            ["White"] = "W", ["Blue"] = "U", ["Black"] = "B", ["Red"] = "R", ["Green"] = "G",
            ["Azorius"] = "WU", ["Dimir"] = "UB", ["Rakdos"] = "BR", ["Gruul"] = "RG", ["Selesnya"] = "GW",
            ["Orzhov"] = "WB", ["Izzet"] = "UR", ["Golgari"] = "BG", ["Boros"] = "RW", ["Simic"] = "GU",
        };

        RectTransform netBar;
        string shownNetBar;

        void DrawNetBar()
        {
            if (netBar == null)
            {
                netBar = Ui.Rect(root, "Network bar");
                netBar.anchorMin = netBar.anchorMax = netBar.pivot = new Vector2(0, 0);
                netBar.sizeDelta = new Vector2(1200, 40);
                netBar.anchoredPosition = new Vector2(16, 8);
                Ui.HRow(netBar, 14, 0, TextAnchor.MiddleLeft);
            }
            Ui.Clear(netBar);
            string text = NetStatus?.Invoke();
            bool problem = text != null && (text.Contains("E5A04D") || FirewallBlocked?.Invoke() == true);
            netBar.gameObject.SetActive(problem);
            if (!problem) return;
            var status = Ui.Text(netBar, text, 14, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
            status.textWrappingMode = TextWrappingModes.NoWrap;
            Ui.Size(status, -1, 36);
            if (FirewallBlocked?.Invoke() == true && FixFirewall != null)
            {
                var fix = Ui.Button(netBar, "Allow through firewall", () => FixFirewall(), 15, "Fix firewall");
                Theme.Ghost(fix);
                Ui.Size(fix, 200, 36);
            }
            netBar.SetAsLastSibling();
        }

        string NetLine() => (NetStatus?.Invoke() ?? "") + "|" + (FirewallBlocked?.Invoke() == true);

        void DrawLobby(RunState run)
        {
            var heading = Ui.Text(body, "Choose a starting deck", 34, Theme.Text, TextAlignmentOptions.MidlineLeft, "Heading");
            if (Theme.Display != null) heading.font = Theme.Display;
            Ui.Anchor(heading.rectTransform, 0, 0.89f, 0.39f, 1);
            Divider(body, 0.86f);
            // Host: the invite code to send (big, with copy); friends see nothing there.
            if (session.IsHost)
            {
                string code = shownInvite = inviteCode();
                var top = Ui.Rect(body, "Invite");
                top.anchorMin = new Vector2(0.4f, 1);
                top.anchorMax = new Vector2(1, 1);
                top.pivot = new Vector2(0.5f, 1);
                top.sizeDelta = new Vector2(0, 70);
                Ui.HRow(top, 16, 0, TextAnchor.MiddleRight);
                var t = Ui.Text(top, code ?? "<color=#8A93A6>…</color>", 34, Theme.Gold, TextAlignmentOptions.Center);
                if (Theme.Display != null) t.font = Theme.Display;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.enableAutoSizing = true; // long codes (several addresses) shrink instead of being cut off
                t.fontSizeMin = 18;
                t.fontSizeMax = 34;
                Ui.Size(t, 0, 60, 1);
                t.alignment = TextAlignmentOptions.MidlineRight;
                if (code != null)
                {
                    Button copy = null;
                    copy = Ui.Button(top, "Copy", () => { GUIUtility.systemCopyBuffer = code; Ui.SetLabel(copy, "Copied"); }, 18);
                    Theme.Ghost(copy);
                    Ui.Size(copy, 120, 48);
                }

                // Can friends at other houses get in? Router + Windows Firewall, with a fix for the firewall.
                shownNet = NetLine();
                var net = Ui.Rect(body, "Network");
                net.anchorMin = new Vector2(0, 1);
                net.anchorMax = new Vector2(1, 1);
                net.pivot = new Vector2(0.5f, 1);
                net.sizeDelta = new Vector2(0, 40);
                net.anchoredPosition = new Vector2(0, -72);
                Ui.HRow(net, 14, 0, TextAnchor.MiddleRight);
                var status = Ui.Text(net, NetStatus?.Invoke() ?? "<color=#8A93A6>Checking the router…</color>", 15, Theme.TextDim, TextAlignmentOptions.Center);
                status.textWrappingMode = TextWrappingModes.NoWrap;
                Ui.Size(status, -1, 36);
                if (FirewallBlocked?.Invoke() == true && FixFirewall != null)
                {
                    var fix = Ui.Button(net, "Allow through firewall", () => FixFirewall(), 15, "Fix firewall");
                    Theme.Ghost(fix);
                    Ui.Size(fix, 200, 36);
                    Tooltip.Attach(fix.GetComponent<Image>(), "<b>Windows Firewall</b>\n<color=#D6CEBF>Lets friends' games reach MTG Fabric and its engine on this PC. Windows asks for admin permission.</color>");
                }
            }

            // Five columns keep the five mono-colour choices together above the guilds.
            var grid = Ui.ScrollList(body, "Starters", out var starterScroll);
            Ui.Anchor(starterScroll.viewport, 0, 0.14f, 1, 0.8f);
            Canvas.ForceUpdateCanvases();
            UnityEngine.Object.DestroyImmediate(grid.GetComponent<VerticalLayoutGroup>());
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 5;
            g.cellSize = new Vector2((starterScroll.viewport.rect.width - 72) / 5, 146);
            g.spacing = new Vector2(16, 16);
            g.childAlignment = TextAnchor.UpperCenter;
            var me = run.Hero(session.MyHeroId);
            foreach (string starter in DeckFile.Starters(contentRoot).Keys.OrderBy(k => GuildColours.TryGetValue(DeckFile.ShortName(k), out var c) ? c.Length + c : k))
            {
                string s = starter, shortName = DeckFile.ShortName(starter);
                bool mine = me?.starterDeck == s;
                var takers = run.heroes.Where(h => h.starterDeck == s && h.id != session.MyHeroId).Select(h => h.name).ToList();
                var b = Ui.Button(grid, "", () => session.ChooseStarter(s), 23, "Starter " + shortName);
                b.GetComponent<Image>().color = mine ? new Color(0.08f, 0.3f, 0.21f, 0.95f) : new Color(0.063f, 0.071f, 0.067f, 0.85f);
                var label = b.GetComponentInChildren<TextMeshProUGUI>();
                string pips = GuildColours.TryGetValue(shortName, out var col) ? string.Concat(col.Select(ch => Icons.ManaCost("{" + ch + "}"))) : "";
                label.text = pips + "\n<b>" + shortName + "</b>" + (takers.Count > 0 ? "\n<size=13><color=#A9A297>" + string.Join(", ", takers) + "</color></size>" : "");
                label.color = mine ? Theme.Gold : Theme.Text;
                label.alignment = TextAlignmentOptions.Center;
                Tooltip.Attach(b.GetComponent<Image>(), StarterInfo(s));
            }

            Divider(body, 0.115f);
            var bottom = Ui.Rect(body, "Bottom");
            bottom.anchorMin = new Vector2(0, 0);
            bottom.anchorMax = new Vector2(1, 0);
            bottom.pivot = new Vector2(0.5f, 0);
            bottom.sizeDelta = new Vector2(0, 80);
            Ui.HRow(bottom, 12, 8, TextAnchor.MiddleRight);
            string selected = string.IsNullOrEmpty(me?.starterDeck) ? "Select a deck to join the adventure" : "Your deck  ·  " + DeckFile.ShortName(me.starterDeck);
            Ui.Size(Ui.Text(bottom, selected, 22, Theme.Text, TextAlignmentOptions.MidlineLeft), 0, -1, 1);

            if (session is CampaignHost host)
            {
                int humans = run.heroes.Count(h => !h.ai), allies = run.heroes.Count(h => h.ai);
                var label = Ui.Text(bottom, "AI allies", 16, Theme.TextDim, TextAlignmentOptions.MidlineRight);
                Ui.Size(label, 100, 48);
                Tooltip.Attach(label, "<b>AI allies</b>");
                for (int n = 0; n <= 4 - humans; n++)
                {
                    int count = n;
                    var chip = Ui.Rect(bottom, "Allies " + n);
                    Ui.Size(chip, 56, 48, 0); // fixed width (the chip inside would stretch it)
                    Ui.HRow(chip, 0, 0, TextAnchor.MiddleCenter, true);
                    MenuScreen.Choice(chip, n.ToString(), allies == n, () => host.SetAllies(count));
                }
                var spacer = Ui.Rect(bottom, "Space");
                Ui.Size(spacer, 40, 10);
                var start = Ui.Primary(Ui.Button(bottom, "START", () => host.StartRun(), 30, "Start run"));
                Ui.Size(start, 260, 72);
                start.interactable = !host.Unready.Any();
                if (host.Unready.Any())
                    Tooltip.Attach(start.GetComponent<Image>(), "<b>Waiting for a deck pick</b>\n<color=#D6CEBF>" + string.Join(", ", host.Unready.Select(h => h.name)) + "</color>");
            }
        }

        static readonly Dictionary<char, string> ColourNames = new Dictionary<char, string>
            { ['W'] = "White", ['U'] = "Blue", ['B'] = "Black", ['R'] = "Red", ['G'] = "Green" };
        readonly Dictionary<string, string> starterInfo = new Dictionary<string, string>();

        /// <summary>Hover text for a starter deck: its colours in words and a few of its key cards.</summary>
        string StarterInfo(string starter)
        {
            if (starterInfo.TryGetValue(starter, out string cached)) return cached;
            string shortName = DeckFile.ShortName(starter);
            string colours = GuildColours.TryGetValue(shortName, out var c) ? string.Join("-", c.Select(ch => ColourNames[ch])) : shortName;
            string cards = "";
            if (DeckFile.Starters(contentRoot).TryGetValue(starter, out string file))
                cards = string.Join("\n", DeckFile.KeyCards(DeckFile.ReadMain(file), 5));
            return starterInfo[starter] = "<b>" + colours + "</b>" + (cards.Length > 0 ? "\n<color=#D6CEBF>" + cards + "</color>" : "");
        }

        // ---- Rewards ----

        /// <summary>After a won fight: gold, then my three card choices (click one, or skip); then who's still choosing.</summary>
        void DrawReward(RunState run)
        {
            var gold = Ui.Text(body, "<size=15><color=#8A93A6><cspace=0.4em>HIDDEN CACHE</cspace></color></size>\n<color=#6FDCA8>+" + run.lastGold + " gold" + (CampaignRules.IsSolo(run) ? "" : " each") + "</color>", 34, Theme.Text, TextAlignmentOptions.Center);
            Ui.Anchor(gold.rectTransform, 0, 0.85f, 1, 0.99f);
            if (Theme.Display != null) gold.font = Theme.Display;

            if (!run.rewards.TryGetValue(session.MyHeroId, out var options))
            {
                var waiting = run.rewards.Keys.Select(id => run.Hero(id)?.name).Where(n => n != null).ToList();
                Centre("<size=20><color=#8A93A6>Waiting for " + string.Join(", ", waiting) + "</color></size>", Theme.TextDim, 20);
                return;
            }
            if (options.Count == 0) // choices still being found
            {
                var spin = Ui.Spinner(body, 48);
                Ui.Anchor(spin, 0.5f, 0.5f, 0.5f, 0.5f);
                spin.sizeDelta = new Vector2(48, 48);
                return;
            }
            Heading("PICK ONE", 0.79f);

            var row = Ui.Rect(body, "Choices");
            Ui.Anchor(row, 0.1f, 0.16f, 0.9f, 0.78f);
            var h = Ui.HRow(row, 40, 0, TextAnchor.MiddleCenter);
            h.childControlHeight = false;
            foreach (string card in options)
            {
                string name = card;
                var frame = CardFrame(row, name, 250);
                Ui.Clickable(frame.gameObject, () => session.PickReward(name));
                Juice.Appear(frame.gameObject, 0.92f);
            }
            var skip = Ui.Button(body, "Skip", () => session.PickReward(null), 20, "Skip reward");
            Theme.Ghost(skip);
            var srt = (RectTransform)skip.transform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 0);
            srt.sizeDelta = new Vector2(180, 52);
            srt.anchoredPosition = new Vector2(0, 30);
        }

        void Heading(string text, float y)
        {
            var heading = Ui.Text(body, text, 15, Theme.TextDim, TextAlignmentOptions.Bottom, "Heading");
            heading.characterSpacing = 10;
            Ui.Anchor(heading.rectTransform, 0, y, 1, y + 0.05f);
        }

        // ---- Campfire, shop, event ----

        /// <summary>
        /// A campfire or an event: the encounter card on the left (as it was on the vote), its name and words on the
        /// right, then my choices as wide buttons (greyed out when I can't afford one). Done heroes see who's left.
        /// </summary>
        void DrawRoom(RunState run)
        {
            if (Rooms.IsShop(run)) { DrawShop(run); return; }
            var node = run.Current;
            string title = "Campfire", about = "";
            if (run.room == Encounter.Kinds.Event && run.eventId != null && Rooms.Events.TryGetValue(run.eventId, out var ev))
                (title, about) = (ev.title, ev.text);
            if (run.room == Encounter.Kinds.Campfire && run.heroes.Any(h => h.ai)) about = "AI allies rest, or train when at full health.";

            var story = Ui.Panel(body, "Encounter", Theme.Glass, false);
            Ui.Anchor(story.rectTransform, 0.37f, 0.04f, 0.97f, 0.96f);
            DrawBanner(run, node, 0.02f, 0.08f, 0.35f, 0.92f);

            var t = Ui.Text(body, title, 42, Theme.Text, TextAlignmentOptions.BottomLeft);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Anchor(t.rectTransform, 0.41f, 0.74f, 0.98f, 0.88f);
            var a = Ui.Text(body, "<i>" + about + "</i>", 20, Theme.TextDim, TextAlignmentOptions.TopLeft);
            Ui.Anchor(a.rectTransform, 0.41f, 0.64f, 0.95f, 0.73f);

            if (!run.choices.TryGetValue(session.MyHeroId, out var options)) { Waiting(run, 0.41f, 0.3f, 0.95f, 0.6f); return; }
            Divider(story.rectTransform, 0.64f);
            var choices = Ui.ScrollList(body, "Choices", out var answers);
            Ui.Anchor(answers.viewport, 0.41f, 0.08f, 0.93f, 0.6f);
            var col = choices.GetComponent<VerticalLayoutGroup>();
            col.spacing = 12;
            col.childAlignment = TextAnchor.UpperLeft;
            col.childControlHeight = false;
            col.childForceExpandHeight = false;
            foreach (string id in options)
            {
                var b = OptionButton(choices, run, id, -1, 92);
                var label = b.GetComponentInChildren<TextMeshProUGUI>();
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.margin = new Vector4(24, 6, 24, 6);
                ((RectTransform)b.transform).sizeDelta = new Vector2(0, 92);
                Juice.Appear(b.gameObject, 0.96f);
            }
        }

        /// <summary>The encounter card the team chose, as big as fits in the given part of the body (rooms, treasure).</summary>
        void DrawBanner(RunState run, Encounter e, float x0, float y0, float x1, float y1)
        {
            if (e == null) return;
            var slot = Ui.Rect(body, "Banner");
            Ui.Anchor(slot, x0, y0, x1, y1);
            Canvas.ForceUpdateCanvases();
            var size = slot.rect.size;
            float w = Mathf.Min(size.x, size.y / EncounterCard.Ratio, 400);
            var text = EncounterText.For(e, run.heroes.Count, em => CampaignFight.EmblemText(contentRoot, em), run.curse, CampaignRules.IsSolo(run));
            var card = EncounterCard.Build(slot, e, text, w);
            card.anchoredPosition = Vector2.zero;
        }

        void Waiting(RunState run, float x0 = 0, float y0 = 0, float x1 = 1, float y1 = 1)
        {
            var waiting = run.choices.Keys.Select(id => run.Hero(id)?.name).Where(n => n != null).ToList();
            var t = Ui.Text(body, "<color=#6FDCA8>Done.</color>\n<size=18><color=#8A93A6>Waiting for " + string.Join(", ", waiting) + "…</color></size>",
                26, Theme.Text, x0 > 0 ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Center);
            Ui.Anchor(t.rectTransform, x0, y0, x1, y1);
            if (Theme.Display != null) t.font = Theme.Display;
        }

        Button OptionButton(RectTransform parent, RunState run, string id, float width, float height)
        {
            var o = Rooms.Option(id);
            var me = run.Hero(session.MyHeroId);
            bool ok = Rooms.CanChoose(run, me, id);
            string about = o.about;
            if (id == "reroll") about = $"{Rooms.RerollCost(run)} gold";
            if (id == "seer.read" && run.foresight > 0) about = "Already read";
            int gold = Rooms.Gold(me); // my own gold
            bool broke = (id == "well.wish" && gold < Rooms.WellPrice) || (id == "gambler.bet" && gold < 20) ||
                         (id == "seer.read" && run.foresight == 0 && gold < Rooms.SeerPrice) || (id == "heal" && gold < Rooms.ShopHealPrice);
            if (broke) about += "  <color=#E5A04D>not enough gold</color>";
            var b = Ui.Button(parent, "<b>" + o.title + "</b>" + (about.Length > 0 ? "\n<size=15><color=#A9A297>" + about + "</color></size>" : ""),
                () => session.Choose(id), 20, "Option " + o.title);
            if (id == "leave") Theme.Ghost(b);
            b.interactable = ok;
            Ui.Size(b, width, height);
            return b;
        }

        HoverPreview preview;

        /// <summary>
        /// The shop after a fight: a searchable stall per card type and an equipment stall with a separate inspection
        /// and purchase step, then Reroll / Healer / Leave. I pay with my own gold.
        /// </summary>
        void DrawShop(RunState run)
        {
            if (preview == null) preview = HoverPreview.Create(root);
            preview.Hide();
            // Slay the Spire's map peek: look at the next floor's cards, then come back to the shop.
            var peek = Ui.Button(body, peekAhead ? "‹  BACK TO SHOP" : "LOOK AHEAD  ›", () => { peekAhead = !peekAhead; Redraw(); }, 19,
                peekAhead ? "Back to shop" : "Look ahead");
            if (peekAhead) Ui.Primary(peek); else Theme.Ghost(peek);
            var prt = (RectTransform)peek.transform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(1, 1);
            prt.sizeDelta = new Vector2(230, 48);
            Tooltip.Attach(peek.GetComponent<Image>(), peekAhead ? "<b>Back to the shop</b>"
                : "<b>Look ahead</b>\n<color=#D6CEBF>See the next floor's encounters, then come back to shop.</color>");
            if (peekAhead) { DrawLookAhead(run); return; }
            var t = Ui.Text(body, "Shop", 36, Theme.Text, TextAlignmentOptions.TopLeft);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Anchor(t.rectTransform, 0, 0.9f, 0.5f, 1);
            string won = run.lastGold > 0 ? $"<color=#6FDCA8>+{run.lastGold} gold{(CampaignRules.IsSolo(run) ? "" : " each")}</color>" : "";
            string hint = shopTab == GearStall ? "equip gear in DECK › EQUIPMENT" : "";
            var a = Ui.Text(body, won + (won.Length > 0 && hint.Length > 0 ? "   ·   " : "") + hint,
                16, Theme.TextDim, TextAlignmentOptions.BottomLeft);
            Ui.Anchor(a.rectTransform, 0, 0.897f, 0.8f, 0.946f);
            Divider(body, 0.88f);

            if (!run.choices.TryGetValue(session.MyHeroId, out var options))
            {
                // I left, someone else is still shopping: I can still change my mind.
                Waiting(run, 0, 0.35f, 1, 0.75f);
                var back = Ui.Button(body, "<b>Back to shop</b>\n<size=15><color=#A9A297>Changed your mind? Shop some more</color></size>",
                    () => session.Choose("back"), 20, "Option Back to shop");
                Ui.Anchor((RectTransform)back.transform, 0.38f, 0.2f, 0.62f, 0.3f);
                return;
            }

            // Stalls: a tab per card type and one for campaign equipment.
            var tabs = Ui.Panel(body, "Stalls", Theme.Panel, false).rectTransform;
            Ui.Anchor(tabs, 0, 0.135f, 0.15f, 0.86f);
            var navigation = Ui.VCol(tabs, 8, 12);
            navigation.childForceExpandHeight = true;
            foreach (var (key, _) in Rooms.Stalls)
            {
                string k = key;
                string count = run.shelves.TryGetValue(k, out var stall) ? "  " + stall.Count(c => !c.StartsWith(Rooms.SoldPrefix)) : "";
                MenuScreen.Choice(tabs, k + "<color=#8A93A6>" + count + "</color>", shopTab == k, () => SwitchShopTab(k));
            }
            MenuScreen.Choice(tabs, GearStall + "<color=#8A93A6>  " + run.shopItems.Count(i => !i.StartsWith(Rooms.SoldPrefix)) + "</color>",
                shopTab == GearStall, () => SwitchShopTab(GearStall));

            DrawShopSearch(run);
            shopShelf = Ui.Rect(body, "Shelf");
            Ui.Anchor(shopShelf, 0.17f, 0.15f, 1, 0.775f);
            RefreshShopShelf(run);

            // Bottom: reroll, healer, leave.
            Divider(body, 0.112f);
            var bar = Ui.Rect(body, "Choices");
            Ui.Anchor(bar, 0, 0, 1, 0.1f);
            Ui.HRow(bar, 16, 8, TextAnchor.MiddleRight);
            var help = shopTab == GearStall ? "Select equipment to review its effects and price." : "Click a card to buy it. Hover to inspect it.";
            Ui.Size(Ui.Text(bar, help, 18, Theme.TextDim, TextAlignmentOptions.MidlineLeft), 0, -1, 1);
            foreach (string id in options) OptionButton(bar, run, id, 260, 70);
        }

        /// <summary>In the shop: looking at the next floor's cards instead of the stalls (only on this screen, not sent).</summary>
        bool peekAhead;

        /// <summary>
        /// The shop's look-ahead: the next floor's encounter cards (dealt when the shop opened), to read but not vote on
        /// yet; the vote starts once everyone has left the shop. The button top right goes back to the stalls.
        /// </summary>
        void DrawLookAhead(RunState run)
        {
            bool boss = run.floor >= Balance.Floors;
            bool fightFloor = !boss && EncounterDeck.IsFightFloor(run, run.floor);
            var head = Ui.Text(body, $"<size=15><color=#8A93A6><cspace=0.4em>LOOKING AHEAD  ·  FLOOR {Mathf.Min(run.floor + 1, Balance.Floors)} OF {Balance.Floors}</cspace></color></size>\n" +
                (boss ? "The boss awaits" : fightFloor ? "Your next foes" : "The roads ahead"), 42, Theme.Gold, TextAlignmentOptions.Center, "Heading");
            if (Theme.Display != null) head.font = Theme.Display;
            Ui.Anchor(head.rectTransform, 0.2f, 0.855f, 0.8f, 1);
            var sub = Ui.Text(body, "You'll vote on these once everyone has left the shop.", 17, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Anchor(sub.rectTransform, 0.05f, 0.81f, 0.95f, 0.855f);
            DrawJourney(run, 0.0f, 0.1f);

            var area = Ui.Rect(body, "Ahead");
            Ui.Anchor(area, 0, 0.155f, 1, 0.8f);
            if (run.hand.Count == 0)
            {
                var none = Ui.Text(area, "The next floor hasn't been dealt yet.", 22, Theme.TextDim, TextAlignmentOptions.Center);
                Ui.Stretch(none.rectTransform);
                return;
            }
            Canvas.ForceUpdateCanvases();
            var size = area.rect.size;
            int n = run.hand.Count;
            const float gap = 34;
            float cardH = Mathf.Min(size.y - 24, (size.x * 0.94f - gap * (n - 1)) / n * EncounterCard.Ratio, boss ? 560 : 520);
            float cardW = cardH / EncounterCard.Ratio;
            for (int i = 0; i < n; i++)
            {
                var e = run.hand[i];
                var text = EncounterText.For(e, run.heroes.Count, em => CampaignFight.EmblemText(contentRoot, em), run.curse, CampaignRules.IsSolo(run));
                var holder = Ui.Rect(area, "Ahead " + e.id);
                holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0.5f, 0.5f);
                holder.sizeDelta = new Vector2(cardW, cardH);
                holder.anchoredPosition = new Vector2((i - (n - 1) / 2f) * (cardW + gap), 0);
                var card = EncounterCard.Build(holder, e, text, cardW);
                card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
                card.anchoredPosition = Vector2.zero;
                var info = EncounterCard.Info(e, text);
                var cardRt = card;
                Hover.Attach(card.gameObject, () => { Sfx.Play("hover"); preview.ShowDetails(info, cardRt); }, () => preview.Hide());
                Juice.Appear(card.gameObject, 0.94f);
            }
        }

        const string GearStall = "Equipment";
        /// <summary>The shop tab being looked at (a card type from <see cref="Rooms.Stalls"/>, or Equipment).</summary>
        string shopTab = "Creatures";
        string shopFilter = "", inspectedGear;
        int shopRoom = int.MinValue, shopRerolls = -1;
        float shopSearchAt = -1;
        TMP_InputField shopSearchInput;
        TextMeshProUGUI shopResult;
        RectTransform shopShelf, gearDetails;

        void TrackShop(RunState run)
        {
            if (!Rooms.IsShop(run))
            {
                peekAhead = false;
                shopRoom = int.MinValue;
                shopRerolls = -1;
                shopFilter = "";
                inspectedGear = null;
                return;
            }
            if (shopRoom != run.position)
            {
                shopRoom = run.position;
                shopTab = "Creatures";
                peekAhead = false;
                shopFilter = "";
                inspectedGear = null;
            }
            if (shopRerolls != run.rerolls || !run.choices.ContainsKey(session.MyHeroId)) inspectedGear = null;
            shopRerolls = run.rerolls;
        }

        void SwitchShopTab(string tab)
        {
            if (shopTab == tab) return;
            shopTab = tab;
            inspectedGear = null;
            Redraw();
        }

        void DrawShopSearch(RunState run)
        {
            var row = Ui.Rect(body, "Stall search");
            Ui.Anchor(row, 0.17f, 0.8f, 1, 0.86f);
            var input = MenuScreen.Input(row, "Search this stall", false);
            input.gameObject.name = "Search this stall";
            input.characterLimit = 120;
            input.textComponent.fontSize = ((TextMeshProUGUI)input.placeholder).fontSize = 17;
            input.SetTextWithoutNotify(shopFilter);
            Ui.Anchor((RectTransform)input.transform, 0, 0, 0.41f, 1);
            shopSearchInput = input;
            input.onValueChanged.AddListener(value =>
            {
                if (shopSearchInput != input) return;
                shopFilter = value;
                shopSearchAt = Anim.Now + 0.12f;
            });
            var clear = Ui.Button(row, "Clear", () => { input.text = ""; input.ActivateInputField(); }, 16, "Clear stall search");
            Theme.Ghost(clear);
            Ui.Anchor((RectTransform)clear.transform, 0.42f, 0, 0.49f, 1);
            shopResult = Ui.Text(row, "", 16, Theme.TextDim, TextAlignmentOptions.MidlineLeft, "Stall results");
            Ui.Anchor(shopResult.rectTransform, 0.50f, 0, 0.78f, 1);
            var gold = Ui.Text(row, Rooms.Gold(run.Hero(session.MyHeroId)) + " gold", 20, Theme.Gold,
                TextAlignmentOptions.MidlineRight, "Your gold");
            Ui.Anchor(gold.rectTransform, 0.78f, 0, 1, 1);
        }

        void RefreshShopShelf(RunState run)
        {
            if (shopShelf == null || !Rooms.IsShop(run)) return;
            hoveredShopCard = null;
            preview.Hide();
            Tooltip.HideAll();
            Ui.Clear(shopShelf);
            gearDetails = null;
            var shelf = Ui.Stretch(Ui.Rect(shopShelf, "Stock"));
            var query = new ShopSearch(shopFilter);
            if (shopTab == GearStall) GearStallView(shelf, run, query);
            else CardStallView(shelf, run, shopTab, query);
        }

        void CountShopResults(int shown, int total, string label)
        {
            shopResult.text = shown == total ? $"{total} {label}" : $"{shown} of {total} {label}";
        }

        static bool MatchesShopCard(ShopSearch query, string name)
        {
            if (query.Matches(name)) return true;
            // Existing Forge index and card cache only: do not make search a new network request.
            var card = Cards.CardData.Instance.Cached(name);
            return query.Matches(name, card?.type_line, card?.oracle_text);
        }

        /// <summary>Display the matching cards in source order; hover and purchase are unchanged.</summary>
        void CardStallView(RectTransform shelf, RunState run, string key, ShopSearch query)
        {
            if (!run.shelves.TryGetValue(key, out var cards))
            {
                shopResult.text = "Stocking...";
                var spin = Ui.Spinner(shelf, 40); // being stocked
                Ui.Anchor(spin, 0.5f, 0.5f, 0.5f, 0.5f);
                spin.sizeDelta = new Vector2(40, 40);
                return;
            }
            var stock = new List<(string name, bool sold)>();
            int total = 0;
            foreach (string entry in cards)
                if (ShopSearch.TryReadEntry(entry, out string name, out bool sold))
                {
                    total++;
                    if (MatchesShopCard(query, name)) stock.Add((name, sold));
                }
            CountShopResults(stock.Count, total, "cards");
            if (stock.Count == 0) { EmptyShop(shelf, total == 0); return; }
            Canvas.ForceUpdateCanvases();
            var size = shelf.rect.size;
            int columns = Mathf.Clamp(Mathf.CeilToInt(stock.Count / 2f), 1, 10);
            int rows = Mathf.CeilToInt(stock.Count / (float)columns);
            const float gap = 10, tagRoom = 18; // each row leaves room for the price tags hanging under its cards
            float cardH = Mathf.Max(1, Mathf.Min((size.y - (rows - 1) * gap) / rows - tagRoom, (size.x - (columns - 1) * gap) / columns * 349f / 250f));
            var grid = shelf.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(cardH * 250f / 349f, cardH);
            grid.spacing = new Vector2(gap, gap + tagRoom);
            grid.childAlignment = TextAnchor.MiddleCenter;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
            foreach (var (name, sold) in stock)
            {
                int price = Rooms.CardPrice(run, name);
                bool afford = Rooms.Gold(run.Hero(session.MyHeroId)) >= price;
                var frame = CardFrame(shelf, name, grid.cellSize.x);
                if (!sold) PriceTag(frame.rectTransform, price, afford);
                var card = CardStateFor(name);
                var rt = frame.rectTransform;
                Hover.Attach(frame.gameObject, () => { Sfx.Play("hover"); hoveredShopCard = name; preview.Show(card, rt, null); },
                    () => { preview.Hide(); if (hoveredShopCard == name) hoveredShopCard = null; });
                if (sold)
                {
                    Ui.GetOrAdd<CanvasGroup>(frame.gameObject).alpha = 0.25f;
                    continue;
                }
                if (afford) Ui.Clickable(frame.gameObject, () => { preview.Hide(); Sfx.Play("confirm"); session.Buy(name); });
                else Ui.GetOrAdd<CanvasGroup>(frame.gameObject).alpha = 0.5f;
            }
        }

        /// <summary>
        /// A card's price: a dark pill with a gold coin, hanging from the card's bottom edge (red when the team can't
        /// afford it). Rarer cards cost more (<see cref="ShopRules"/>).
        /// </summary>
        static void PriceTag(RectTransform card, int price, bool afford)
        {
            float w = card.sizeDelta.x;
            var tag = Ui.Round(Ui.Panel(card, "Price", new Color(0.06f, 0.05f, 0.04f, 0.95f), false));
            var rt = tag.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0);
            rt.pivot = new Vector2(0.5f, 0.5f);
            float h = Mathf.Clamp(w * 0.16f, 20, 30);
            rt.sizeDelta = new Vector2(Mathf.Clamp(w * 0.46f, 56, 96), h);
            rt.anchoredPosition = new Vector2(0, -h * 0.15f);
            var rim = tag.gameObject.AddComponent<Outline>();
            rim.effectColor = afford ? Theme.GoldDeep : new Color(0.55f, 0.16f, 0.14f);
            rim.effectDistance = new Vector2(1.5f, -1.5f);
            string coin = Icons.Mana(Icons.CounterGlyph("Gold") ?? "", "#6FDCA8");
            var t = Ui.Text(rt, coin + " " + (afford ? price.ToString() : "<color=#F87171>" + price + "</color>"), h * 0.62f, Color.white, TextAlignmentOptions.Center);
            Ui.Stretch(t.rectTransform);
            t.fontStyle = FontStyles.Bold;
            t.raycastTarget = false;
        }

        /// <summary>Every equipment tile inspects, including sold and unaffordable stock. Only the detail button buys.</summary>
        void GearStallView(RectTransform shelf, RunState run, ShopSearch query)
        {
            var stock = new List<(Item item, ShopSearch.EquipmentOffer offer)>();
            int total = 0;
            foreach (string entry in run.shopItems)
            {
                if (!ShopSearch.TryReadEntry(entry, out string name, out _)) continue;
                var item = Items.Find(contentRoot, name);
                if (!ShopSearch.TryEquipmentOffer(run, session.MyHeroId, item, out var offer)) continue;
                total++;
                if (query.MatchesItem(item)) stock.Add((item, offer));
            }
            CountShopResults(stock.Count, total, "items");
            if (stock.Count == 0) { inspectedGear = null; EmptyShop(shelf, total == 0); return; }

            gearDetails = Ui.Round(Ui.Panel(shelf, "Equipment details", Theme.Panel)).rectTransform;
            Ui.Anchor(gearDetails, 0.59f, 0, 1, 1);
            var list = Ui.ScrollList(shelf, "Equipment stock", out var scroll);
            Ui.Anchor(scroll.viewport, 0, 0, 0.575f, 1);
            list.GetComponent<VerticalLayoutGroup>().spacing = 8;
            list.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(2, 8, 2, 8);
            foreach (var (item, offer) in stock)
            {
                string price = offer.Sold ? "Sold" : offer.Price + " gold";
                var tile = Ui.Button(list, "<b>" + item.name + "</b>\n<size=85%>" + item.slot + "   •   " + price + "</size>",
                    () =>
                    {
                        Sfx.Play("select");
                        inspectedGear = item.name;
                        DrawGearDetails(session.Run);
                    }, 19, "Inspect " + item.name);
                Ui.Size(tile, -1, 72);
                Theme.Ghost(tile);
                var label = tile.GetComponentInChildren<TextMeshProUGUI>();
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.margin = new Vector4(18, 5, 18, 5);
                Tooltip.Attach(tile.GetComponent<Image>(), "Inspect equipment. Does not buy.");
            }
            if (!stock.Any(entry => entry.item.name == inspectedGear)) inspectedGear = null;
            DrawGearDetails(run);
        }

        static void EmptyShop(RectTransform shelf, bool empty)
        {
            var label = Ui.Text(shelf, empty ? "This stall is empty." : "No stock matches your search.", 20, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Stretch(label.rectTransform);
        }

        void DrawGearDetails(RunState run)
        {
            if (gearDetails == null) return;
            Ui.Clear(gearDetails);
            var item = Items.Find(contentRoot, inspectedGear);
            if (!ShopSearch.TryEquipmentOffer(run, session.MyHeroId, item, out var offer))
            {
                var hint = Ui.Text(gearDetails, "Select a piece of equipment to inspect it.", 18, Theme.TextDim, TextAlignmentOptions.Center);
                Ui.Stretch(hint.rectTransform, 16, 16, 16, 16);
                return;
            }

            var words = Ui.ScrollList(gearDetails, "Equipment effects", out var scroll);
            Ui.Stretch(scroll.viewport, 14, 75, 14, 14);
            words.GetComponent<VerticalLayoutGroup>().spacing = 9;
            var heading = GearLine(words, item.name, 26, Theme.Gold);
            if (Theme.Display != null) heading.font = Theme.Display;
            string hp = item.maxHp == 0 ? "" : $"  •  {item.maxHp:+#;-#} max HP";
            GearLine(words, item.slot + (item.Stacks ? " (stacks)" : " slot") + hp, 16, Theme.TextDim);
            if (!string.IsNullOrWhiteSpace(item.about)) GearLine(words, item.about, 18, Theme.Text);
            if (item.battlefield?.Count > 0) GearLine(words, StartsWith(item.battlefield.Count, "on the battlefield"), 15, Theme.TextDim);
            if (item.command?.Count > 0) GearLine(words, StartsWith(item.command.Count, "in the command zone"), 15, Theme.TextDim);
            GearLine(words, "Purchased equipment goes to your gear. Equip it from Edit Deck.", 15, Theme.TextDim);
            if (!offer.Sold && !offer.CanBuy) GearLine(words, $"You have {offer.Gold} gold; need {offer.Price - offer.Gold} more.", 16, Theme.Gold);

            string action = offer.Sold ? "Sold" : !offer.CanBuy ? $"Need {offer.Price} gold" : $"Buy for {offer.Price} gold";
            var buy = Ui.Button(gearDetails, action, () =>
            {
                if (session.Problem != null || inspectedGear != offer.Name) return;
                if (!offer.IsStillBuyable(session.Run, session.MyHeroId, item)) { DrawGearDetails(session.Run); return; }
                // Clear the confirmation before sending, so a fast second click cannot send another order.
                inspectedGear = null;
                DrawGearDetails(session.Run);
                Sfx.Play("confirm");
                session.BuyItem(offer.Name); // the host rechecks stock and gold in Rooms.BuyItem
            }, 19, "Buy inspected equipment");
            if (offer.CanBuy) Ui.Primary(buy);
            else Theme.Ghost(buy);
            buy.interactable = offer.CanBuy;
            Ui.Anchor((RectTransform)buy.transform, 0.06f, 0, 0.94f, 0);
            ((RectTransform)buy.transform).offsetMin = new Vector2(0, 12);
            ((RectTransform)buy.transform).offsetMax = new Vector2(0, 62);
        }

        static TextMeshProUGUI GearLine(RectTransform parent, string line, float size, Color color)
        {
            var label = Ui.Text(parent, line, size, color);
            label.richText = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return label;
        }

        static string StartsWith(int count, string location) =>
            $"Starts each fight with {count} {(count == 1 ? "object" : "objects")} {location}.";

        /// <summary>
        /// A card picture in a dark frame. Until the picture arrives the frame shows the card as text (name, cost,
        /// type, rules, power/toughness), so a card can be read and bought while Scryfall is still sending pictures.
        /// </summary>
        // ---- Booster packs ----

        readonly HashSet<string> knownPacks = new HashSet<string>();
        bool packsPrimed;

        /// <summary>
        /// A pack I just got (a won fight) opens its screen by itself, sealed: tear it now, or close and open it later
        /// from my inventory. Packs I already had when the screen started (a resumed run) don't pop up.
        /// </summary>
        void AnnounceNewPacks(RunState run)
        {
            var me = run.Hero(session.MyHeroId);
            if (me == null) return;
            if (!packsPrimed)
            {
                packsPrimed = true;
                foreach (var p in me.packs) knownPacks.Add(p.id);
                return;
            }
            // Not while the fight's table is still up (this screen hidden): the pack waits for the screen to come back.
            if (!root.gameObject.activeInHierarchy || run.status == RunState.Status.Fight || PackOpening.IsOpen) return;
            var fresh = me.packs.Where(p => p.id != null && knownPacks.Add(p.id)).ToList();
            if (fresh.Count == 0) return;
            var pack = fresh[0];
            PackOpening.Show(root.parent, pack, () => session.OpenPack(pack.id));
        }

        Image CardFrame(RectTransform parent, string name, float width)
        {
            var frame = Ui.Round(Ui.Panel(parent, "Card " + name, new Color(0.063f, 0.071f, 0.067f, 0.9f)));
            float height = width * 349f / 250f;
            Ui.Size(frame, width, height);
            frame.rectTransform.sizeDelta = new Vector2(width, height);
            var art = new GameObject("Card", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            art.transform.SetParent(frame.transform, false);
            Ui.Stretch(art.rectTransform, 4, 4, 4, 4);
            art.color = new Color(1, 1, 1, 0);
            float k = width / 250f;
            var label = Ui.Text(frame.transform, "", 16 * k, Theme.Text, TextAlignmentOptions.TopLeft);
            Ui.Stretch(label.rectTransform, 10 * k, 8 * k, 10 * k, 10 * k);
            label.enableAutoSizing = true;
            label.fontSizeMin = 7;
            label.fontSizeMax = 17 * k;
            label.raycastTarget = false;
            label.text = FaceText(name);
            if (Cards.CardData.Instance.Cached(name)?.v < 2 || Cards.CardData.Instance.Cached(name) == null) textPending.Add((name, label));
            Cards.CardImages.Instance.Get(name, null, tex =>
            {
                if (art == null) return;
                art.texture = tex;
                art.color = Color.white;
                label.enabled = false;
            });
            return frame;
        }

        /// <summary>Text faces still waiting for their card's rules (filled by <see cref="FillTextFaces"/>).</summary>
        readonly List<(string name, TextMeshProUGUI label)> textPending = new List<(string, TextMeshProUGUI)>();

        /// <summary>The card as text: what a text face and the hover preview show while the picture loads.</summary>
        static string FaceText(string name)
        {
            var c = Cards.CardData.Instance.Cached(name);
            if (c == null || c.v < 2) return "<b>" + name + "</b>";
            string cost = string.IsNullOrEmpty(c.mana_cost) ? "" : "  " + Icons.ManaCost(c.mana_cost);
            string stats = c.power != null ? c.power + "/" + c.toughness : c.loyalty != null ? "Loyalty " + c.loyalty : "";
            return "<b>" + c.name + "</b>" + cost + "\n<size=85%><color=#8A93A6>" + c.type_line + "</color></size>\n\n" +
                   Icons.Symbols(c.oracle_text ?? "") + (stats.Length > 0 ? "\n\n<align=right><b>" + stats + "</b></align>" : "");
        }

        /// <summary>Fetches the rules of every card drawn as text so far (one Scryfall request for all), then fills them in.</summary>
        void FillTextFaces()
        {
            if (textPending.Count == 0) return;
            var pending = textPending.ToList();
            textPending.Clear();
            Cards.CardData.Instance.Ensure(pending.Select(p => p.name), () =>
            {
                foreach (var (name, label) in pending)
                    if (label != null && label.enabled) label.text = FaceText(name);
            });
        }

        /// <summary>A card for the hover preview, with its rules when known (the side column shows them).</summary>
        static Protocol.CardState CardStateFor(string name)
        {
            var c = Cards.CardData.Instance.Cached(name);
            var card = new Protocol.CardState { id = -1 - (name.GetHashCode() & 0xffffff), name = name };
            if (c != null && c.v >= 2)
            {
                card.manaCost = c.mana_cost;
                card.typeLine = c.type_line;
                card.text = c.oracle_text;
                if (int.TryParse(c.power, out int p)) card.power = p;
                if (int.TryParse(c.toughness, out int t)) card.toughness = t;
            }
            return card;
        }

        // ---- Deck building ----

        // ---- Deck building (EDHPlay-style) ----

        string teamFilter = "";
        string hoveredShopCard; // shop / treasure card under the pointer (P picks its art)
        string hoveredCard;      // the card under the pointer (big preview, keys act on it)
        bool hoveredInDeck;
        RawImage bigArt;
        TextMeshProUGUI bigText;
        TMP_InputField filterInput;
        ScrollRect deckScrollRect;
        readonly HashSet<string> ensured = new HashSet<string>();

        /// <summary>
        /// The deck editor, EDHPlay's way: the hovered card big on the left (with the deck's numbers under it), your
        /// deck in the middle as card pictures grouped by type (count on each section, ×N on a card, the stats panel
        /// at the end), the team's cards on the right with a filter. Click a card to move one copy across.
        /// Keys over a card: + / − one copy in / out, P its art. / filters, Tab jumps to the stats, Esc closes.
        /// </summary>
        void DrawDeck(RunState run)
        {
            if (preview == null) preview = HoverPreview.Create(root);
            var me = run.Hero(session.MyHeroId);
            int limit = CampaignRules.DeckLimit(me);
            var data = Cards.CardData.Instance;

            // Facts for every card (types, curve, rules): fetched once, then the editor redraws with them.
            var names = me.deck.Concat(run.inventory).Distinct().Where(n => !ensured.Contains(n)).ToList();
            if (names.Count > 0)
            {
                foreach (string n in names) ensured.Add(n);
                data.Ensure(names, () => { if (deckOpen) Redraw(); });
            }

            // Left: the big card, then the numbers.
            var left = Ui.Rect(body, "Preview");
            Ui.Anchor(left, 0, 0, 0.2f, 1);
            var frame = Ui.Round(Ui.Panel(left, "Big card", new Color(0.063f, 0.071f, 0.067f, 0.9f), false));
            var frt = frame.rectTransform;
            frt.anchorMin = new Vector2(0, 1);
            frt.anchorMax = new Vector2(1, 1);
            frt.pivot = new Vector2(0.5f, 1);
            Canvas.ForceUpdateCanvases();
            float bigW = Mathf.Min(left.rect.width, left.rect.height * 0.58f * 250f / 349f);
            frt.sizeDelta = new Vector2(bigW - left.rect.width, bigW * 349f / 250f);
            bigText = Ui.Text(frame.transform, "", 18, Theme.Text, TextAlignmentOptions.TopLeft);
            Ui.Stretch(bigText.rectTransform, 14, 12, 14, 12);
            bigText.enableAutoSizing = true;
            bigText.fontSizeMin = 9;
            bigText.fontSizeMax = 18;
            bigArt = Ui.Rect(frame.transform, "Art").gameObject.AddComponent<RawImage>();
            Ui.Stretch(bigArt.rectTransform, 3, 3, 3, 3);
            bigArt.raycastTarget = false;
            ShowBig(hoveredCard ?? me.deck.FirstOrDefault());

            var stats = Cards.DeckStats.Of(me.deck, data.Cached);
            var problems = CampaignRules.DeckProblems(me);
            string countColour = problems.Count > 0 ? "#E5A04D" : "#6FDCA8";
            int need = me.deck.Count < CampaignRules.BaseDeckLimit ? CampaignRules.BaseDeckLimit : limit;
            var summary = Ui.Text(left,
                $"<size=30><color={countColour}>{me.deck.Count}</color><color=#8A93A6>/{need}</color></size>  cards\n" +
                $"<color=#8A93A6>Avg mana value</color>  {stats.averageMv:0.00}\n" +
                $"<color=#8A93A6>Lands</color>  {stats.lands}    <color=#8A93A6>Spells</color>  {stats.spells}\n" +
                string.Concat("WUBRG".Where(stats.pips.ContainsKey).Select(c => Icons.ManaCost("{" + c + "}") + " " + stats.pips[c] + "   ")),
                18, Theme.Text, TextAlignmentOptions.TopLeft);
            Ui.Anchor(summary.rectTransform, 0, 0, 1, 1);
            summary.rectTransform.offsetMax = new Vector2(0, -(bigW * 349f / 250f + 16));
            summary.lineSpacing = 10;

            // Keep deck issues, shortcuts and the exit together, outside both scroll views.
            Divider(body, 0.095f);
            var done = Ui.Primary(Ui.Button(body, "DONE", () => { deckOpen = false; hoveredCard = null; Redraw(); }, 20, "Close deck"));
            var drt = (RectTransform)done.transform;
            Ui.Anchor(drt, 0.89f, 0.005f, 1, 0.075f);
            var keys = Ui.Text(body, "Click to move a card     ·     Right-click for more options     ·     Hover here for shortcuts", 18, Theme.TextDim, TextAlignmentOptions.MidlineRight);
            Ui.Anchor(keys.rectTransform, 0.39f, 0.005f, 0.87f, 0.075f);
            Tooltip.Attach(keys, "<b>Shortcuts</b>\n<color=#D6CEBF>Click  move one copy\nRight-click  share, take, open, equip...\n+ / −  one copy in / out\nP  card art\n/  filter team cards\nTab  deck stats\nEsc  done</color>");

            var deckHead = Ui.Text(body, $"YOUR DECK  <color={countColour}>{me.deck.Count}/{need}</color>" + (problems.Count > 0 ? "   <color=#E5A04D>" + problems[0] + "</color>" : ""),
                19, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Anchor(deckHead.rectTransform, 0, 0.005f, 0.38f, 0.075f);
            // DECK | EQUIPMENT: what the middle column shows.
            var modes = Ui.Rect(body, "Deck or Equipment");
            Ui.Anchor(modes, 0.22f, 0.93f, 0.52f, 1);
            Ui.HRow(modes, 6, 0, TextAnchor.MiddleRight, true);
            MenuScreen.Choice(modes, "DECK", !gearOpen, () => { gearOpen = false; Redraw(); });
            MenuScreen.Choice(modes, "EQUIPMENT  <color=#8A93A6>" + (me.items.Count + me.gear.Count) + "</color>", gearOpen, () => { gearOpen = true; Redraw(); });
            if (!gearOpen)
            {
                var jump = Ui.Button(body, "Deck stats", () => { deckScroll = 0; deckScrollRect.verticalNormalizedPosition = 0; }, 18, "Deck stats");
                Theme.Ghost(jump);
                Ui.Anchor((RectTransform)jump.transform, 0.53f, 0.93f, 0.66f, 1);
            }
            var teamHead = Ui.Text(body, "INVENTORY" + (me.deck.Count >= limit ? "   <color=#BDB7A8>deck full</color>" : ""),
                19, Theme.Text, TextAlignmentOptions.MidlineLeft);
            teamHead.characterSpacing = 5;
            Ui.Anchor(teamHead.rectTransform, 0.68f, 0.93f, 1, 1);

            // Middle: the deck by type, then its stats.
            var deckContent = Ui.ScrollList(body, "Deck", out deckScrollRect);
            var deckView = (RectTransform)deckContent.parent;
            Ui.Anchor(deckView, 0.22f, 0.11f, 0.66f, 0.92f);
            deckView.GetComponent<Image>().color = new Color(0.036f, 0.042f, 0.039f, 0.55f);
            deckContent.GetComponent<VerticalLayoutGroup>().spacing = 6;
            deckContent.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(10, 10, 8, 16);
            Canvas.ForceUpdateCanvases();
            float deckWidth = deckView.rect.width - 20;
            if (gearOpen)
            {
                EquipmentPanel(deckContent, me, deckWidth);
                // Drop gear here (mine or shared) to put it on.
                DropZone.Attach(deckView.GetComponent<Image>(), d => d.Kind == CampaignRules.Kinds.Item && d.From != From.Worn,
                    d => { if (d.From == From.Shared) session.Grab(d.Kind, d.What); else session.Equip(d.What); });
            }
            else
            {
                Sections(deckContent, me.deck, deckWidth, 6, From.Deck, canMove: true);
                // Drop a card from my things or the shared things on the deck: into the deck.
                DropZone.Attach(deckView.GetComponent<Image>(), d => d.Kind == CampaignRules.Kinds.Card && d.From != From.Deck && me.deck.Count < limit,
                    d => Move(d.What, true));
                StatsPanel(deckContent, stats, deckWidth);
            }
            Keep(deckScrollRect, () => deckScroll, v => deckScroll = v);

            // Right: my things (packs, equipment, cards), then the shared things anyone can grab. Drag between them, or
            // a card into the deck; click a card of mine to put it in the deck, a shared one to take it.
            filterInput = MenuScreen.Input(body, "Filter: name, or t:creature c:g mv<=3", false);
            var fr = (RectTransform)filterInput.transform;
            Ui.Anchor(fr, 0.68f, 0.86f, 1, 0.92f);
            fr.offsetMin = new Vector2(0, 2);
            filterInput.text = teamFilter;
            filterInput.onValueChanged.AddListener(v => { teamFilter = v; RedrawTeamSoon(); });
            var teamContent = Ui.ScrollList(body, "Inventory", out var teamScrollRect);
            var teamView = (RectTransform)teamContent.parent;
            Ui.Anchor(teamView, 0.68f, 0.11f, 1, 0.85f);
            teamView.GetComponent<Image>().color = Color.clear;
            teamContent.GetComponent<VerticalLayoutGroup>().spacing = 8;
            Canvas.ForceUpdateCanvases();
            float sideWidth = teamView.rect.width - 20;
            var mineCards = me.cards.Where(n => Matches(n, teamFilter)).ToList();
            var sharedCards = run.inventory.Where(n => Matches(n, teamFilter)).ToList();

            var mine = Zone(teamContent, "MINE", me.cards.Count + me.packs.Count + me.gear.Count,
                d => d.From != From.Mine && (d.From == From.Deck || d.From == From.Shared || d.From == From.Worn),
                d =>
                {
                    if (d.From == From.Deck) Move(d.What, false);
                    else if (d.From == From.Worn) session.Unequip(d.What);
                    else session.Grab(d.Kind, d.What);
                });
            Packs(mine, me.packs, From.Mine, sideWidth);
            ItemTiles(mine, me.gear, From.Mine);
            if (me.cards.Count == 0 && me.packs.Count == 0 && me.gear.Count == 0) Empty(mine);
            Sections(mine, mineCards, sideWidth, 3, From.Mine, canMove: me.deck.Count < limit);

            var shared = Zone(teamContent, "SHARED", run.inventory.Count + run.sharedPacks.Count + run.teamItems.Count,
                d => d.From == From.Mine || d.From == From.Deck || d.From == From.Worn,
                d => session.Share(d.Kind, d.What));
            Packs(shared, run.sharedPacks, From.Shared, sideWidth);
            ItemTiles(shared, run.teamItems, From.Shared);
            if (run.inventory.Count == 0 && run.sharedPacks.Count == 0 && run.teamItems.Count == 0) Empty(shared);
            Sections(shared, sharedCards, sideWidth, 3, From.Shared, canMove: true);
            Keep(teamScrollRect, () => teamScroll, v => teamScroll = v);
        }

        /// <summary>
        /// The right-click menu for a card, pack or piece of equipment, by where it lies: everything you can do with it
        /// (the same things a click or a drag does, plus "Put in shared"), so nobody has to discover dragging.
        /// </summary>
        List<(string label, Action act)> MenuFor(string kind, string what, string from, Pack pack = null)
        {
            var run = session.Run;
            var me = run.Hero(session.MyHeroId);
            var menu = new List<(string label, Action act)>();
            if (me == null || !CampaignRules.CanBuildDecks(run)) return menu;
            bool deckFull = me.deck.Count >= CampaignRules.DeckLimit(me);
            void Share() => session.Share(kind, what);
            void Take() => session.Grab(kind, what);
            switch (kind)
            {
                case CampaignRules.Kinds.Card:
                    if (from == From.Deck)
                    {
                        menu.Add(("Move to my cards", () => Move(what, false)));
                        // Out of the deck first, so it's the deck's copy that goes (not a spare one in my cards).
                        menu.Add(("Put in shared", () => { session.MoveCard(what, false); Share(); }));
                    }
                    else if (from == From.Mine)
                    {
                        if (!deckFull) menu.Add(("Add to deck", () => Move(what, true)));
                        menu.Add(("Put in shared", () => Share()));
                    }
                    else if (from == From.Shared)
                    {
                        menu.Add(("Take", () => Take()));
                        if (!deckFull) menu.Add(("Take into my deck", () => Move(what, true)));
                    }
                    break;
                case CampaignRules.Kinds.Pack:
                    if (from == From.Mine)
                    {
                        if (pack != null) menu.Add(("Open", () => PackOpening.Show(root.parent, pack, () => session.OpenPack(pack.id))));
                        menu.Add(("Put in shared", () => Share()));
                    }
                    else if (from == From.Shared) menu.Add(("Take", () => Take()));
                    break;
                case CampaignRules.Kinds.Item:
                    if (from == From.Mine) { menu.Add(("Equip", () => session.Equip(what))); menu.Add(("Put in shared", () => Share())); }
                    else if (from == From.Worn) { menu.Add(("Take off", () => session.Unequip(what))); menu.Add(("Put in shared", () => Share())); }
                    else if (from == From.Shared)
                    {
                        menu.Add(("Take", () => Take()));
                        menu.Add(("Take and equip", () => { session.Grab(kind, what); session.Equip(what); }));
                    }
                    break;
            }
            return menu;
        }

        /// <summary>Where a card or pack lies in the deck builder (and so what clicking or dragging it does).</summary>
        static class From
        {
            public const string Deck = "deck", Mine = "mine", Shared = "shared", Worn = "worn";
        }

        /// <summary>A titled box in the inventory column that takes drops (see <see cref="DropZone"/>).</summary>
        RectTransform Zone(RectTransform content, string title, int count, Func<Draggable, bool> accepts, Action<Draggable> dropped)
        {
            var box = Ui.Panel(content, title, title == "MINE" ? Theme.Panel : Theme.AllyPanel);
            var v = Ui.VCol(box.rectTransform, 6, 10);
            var head = Ui.Text(box.transform, title + "  <color=#8A93A6>" + count + "</color>", 15, Theme.Gold, TextAlignmentOptions.BottomLeft);
            head.characterSpacing = 6;
            head.raycastTarget = false;
            Ui.Size(head, -1, 26);
            DropZone.Attach(box, accepts, dropped);
            return box.rectTransform;
        }

        static void Empty(RectTransform zone)
        {
            var t = Ui.Text(zone, "—", 16, Theme.TextDim, TextAlignmentOptions.Center);
            t.raycastTarget = false;
            Ui.Size(t, -1, 40);
        }

        /// <summary>Unopened packs in a row: mine open on click, shared ones are taken on click; drag either way.</summary>
        void Packs(RectTransform zone, List<Pack> packs, string from, float width)
        {
            if (packs.Count == 0) return;
            var row = Ui.Rect(zone, "Packs");
            Ui.HRow(row, 8, 0);
            Ui.Size(row, -1, 130);
            foreach (var pack in packs)
            {
                var p = pack;
                var tile = PackOpening.Wrapper(row, p, 124);
                Juice.HoverGrow(tile.gameObject, 1.05f);
                Draggable.Attach(tile.gameObject, CampaignRules.Kinds.Pack, p.id, from);
                Tooltip.Attach(tile.GetComponent<Image>(), "<b>" + p.setName + "</b>  " + p.set);
                if (from == From.Mine) Ui.Clickable(tile.gameObject, () => PackOpening.Show(root.parent, p, () => session.OpenPack(p.id)));
                else Ui.Clickable(tile.gameObject, () => session.Grab(CampaignRules.Kinds.Pack, p.id));
                RightClick.Attach(tile.gameObject, () => MenuFor(CampaignRules.Kinds.Pack, p.id, from, p));
            }
        }

        /// <summary>
        /// Equipment as small tiles (name, slot, max HP). Click: my gear is put on, a worn item comes off, a shared piece
        /// goes to my gear. Drag between MINE, SHARED and the equipment panel.
        /// </summary>
        void ItemTiles(RectTransform zone, List<string> items, string from, float width = 150)
        {
            if (items.Count == 0) return;
            var row = Ui.Rect(zone, "Items");
            var grid = row.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(width, 44);
            grid.spacing = new Vector2(6, 6);
            foreach (string name in items)
            {
                var tile = ItemTile(row, name, from);
                Juice.HoverGrow(tile.gameObject, 1.04f);
            }
        }

        Image ItemTile(RectTransform parent, string name, string from)
        {
            var item = Items.Find(contentRoot, name);
            var tile = Ui.Round(Ui.Panel(parent, "Item " + name, new Color(0.11f, 0.126f, 0.117f, 0.95f)));
            string hp = item != null && item.maxHp != 0 ? "  " + Icons.Game(Icons.Heart, "#F87171") + (item.maxHp > 0 ? "+" : "") + item.maxHp : "";
            var t = Ui.Text(tile.transform, "<b>" + name + "</b>\n<size=80%><color=#8A93A6>" + (item?.slot ?? "") + "</color>" + hp + "</size>", 13, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Stretch(t.rectTransform, 8, 2, 6, 2);
            t.raycastTarget = false;
            string action = (from == From.Mine ? "Click to equip" : from == From.Worn ? "Click to take off" : "Click to take") + " · right-click for more";
            Tooltip.Attach(tile, "<b>" + name + "</b>" + (item?.about != null ? "\n" + item.about : "") + "\n<color=#8A93A6>" + action + "</color>");
            Draggable.Attach(tile.gameObject, CampaignRules.Kinds.Item, name, from);
            string n = name;
            if (from == From.Shared) Ui.Clickable(tile.gameObject, () => { Sfx.Play("select"); session.Grab(CampaignRules.Kinds.Item, n); });
            else if (from == From.Mine) Ui.Clickable(tile.gameObject, () => { Sfx.Play("confirm"); session.Equip(n); });
            else if (from == From.Worn) Ui.Clickable(tile.gameObject, () => { Sfx.Play("select"); session.Unequip(n); });
            RightClick.Attach(tile.gameObject, () => MenuFor(CampaignRules.Kinds.Item, n, from));
            return tile;
        }

        bool gearOpen;
        static readonly string[] Slots = { "Neck", "Left", "Right", "Body", "Boots" };

        /// <summary>
        /// The deck builder's EQUIPMENT view: one box per slot with what I wear (click to take it off), my bags, then my
        /// gear (click to put on; what I wore in that slot goes back to my gear), and what it all adds up to.
        /// </summary>
        void EquipmentPanel(RectTransform content, Hero me, float width)
        {
            var worn = Items.Of(me, contentRoot).ToList();
            var head = Ui.Text(content, "WEARING", 15, Theme.Gold, TextAlignmentOptions.BottomLeft);
            head.characterSpacing = 6;
            Ui.Size(head, -1, 28);
            var slots = Ui.Rect(content, "Slots");
            var grid = slots.gameObject.AddComponent<GridLayoutGroup>();
            float cell = (width - 4 * 8) / 5;
            grid.cellSize = new Vector2(cell, 86);
            grid.spacing = new Vector2(8, 8);
            foreach (string slot in Slots)
            {
                var box = Ui.Round(Ui.Panel(slots, "Slot " + slot, new Color(0.036f, 0.042f, 0.039f, 0.7f)));
                Ui.Ornament(box.rectTransform, 12, 0.35f, 2);
                var label = Ui.Text(box.transform, slot.ToUpperInvariant(), 12, Theme.TextDim, TextAlignmentOptions.TopLeft);
                Ui.Stretch(label.rectTransform, 10, 0, 10, 6);
                label.characterSpacing = 4;
                label.raycastTarget = false;
                var on = worn.FirstOrDefault(i => i.slot == slot);
                if (on == null) continue;
                var tile = ItemTile(box.rectTransform, on.name, From.Worn);
                Ui.Stretch(tile.rectTransform, 6, 6, 6, 28);
            }
            var bags = worn.Where(i => i.Stacks).Select(i => i.name).ToList();
            if (bags.Count > 0)
            {
                var bagHead = Ui.Text(content, "BAGS", 13, Theme.TextDim, TextAlignmentOptions.BottomLeft);
                bagHead.characterSpacing = 6;
                Ui.Size(bagHead, -1, 24);
                ItemTiles(content, bags, From.Worn, (width - 3 * 6) / 4);
            }
            var totals = Ui.Text(content,
                Icons.Game(Icons.Heart, "#F87171") + $"  {me.hp}/{me.maxHp}      " + Icons.Game(Icons.Cards) + $"  {CampaignRules.DeckLimit(me)} card deck",
                18, Theme.Text, TextAlignmentOptions.MidlineLeft);
            Ui.Size(totals, -1, 40);

            var gearHead = Ui.Text(content, "MY GEAR  <color=#8A93A6>" + me.gear.Count + "</color>", 15, Theme.Gold, TextAlignmentOptions.BottomLeft);
            gearHead.characterSpacing = 6;
            Ui.Size(gearHead, -1, 28);
            if (me.gear.Count == 0) { Empty(content); return; }
            ItemTiles(content, me.gear, From.Mine, (width - 3 * 6) / 4);
        }

        /// <summary>Cards grouped by type: a header per section ("CREATURE 14"), then the pictures, ×N on repeats.</summary>
        void Sections(RectTransform content, List<string> cards, float width, int columns, string from, bool canMove)
        {
            bool inDeck = from == From.Deck;
            var data = Cards.CardData.Instance;
            float gap = 8, cellW = (width - gap * (columns - 1)) / columns, cellH = cellW * 349f / 250f;
            var groups = cards.GroupBy(n => Cards.DeckStats.Group(data.Cached(n)))
                .OrderBy(g => Array.IndexOf(Cards.DeckStats.Groups, g.Key));
            foreach (var group in groups)
            {
                var head = Ui.Text(content, group.Key.ToUpperInvariant() + "  <color=#8A93A6>" + group.Count() + "</color>", 14, Theme.TextDim, TextAlignmentOptions.BottomLeft);
                head.characterSpacing = 6;
                Ui.Size(head, -1, 30);
                var gridRt = Ui.Rect(content, group.Key);
                var grid = gridRt.gameObject.AddComponent<GridLayoutGroup>();
                grid.cellSize = new Vector2(cellW, cellH);
                grid.spacing = new Vector2(gap, gap);
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount = columns;
                foreach (var copies in group.GroupBy(n => n).OrderBy(g => data.Cached(g.Key)?.cmc ?? 99).ThenBy(g => g.Key))
                {
                    string name = copies.Key;
                    var tile = CardFrame(gridRt, name, cellW);
                    if (copies.Count() > 1)
                    {
                        var badge = Ui.Round(Ui.Panel(tile.transform, "Count", new Color(0.046f, 0.052f, 0.049f, 0.92f), false));
                        var brt = badge.rectTransform;
                        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1, 1);
                        brt.sizeDelta = new Vector2(38, 24);
                        brt.anchoredPosition = new Vector2(-6, -6);
                        var bt = Ui.Text(badge.transform, "×" + copies.Count(), 15, Theme.Gold, TextAlignmentOptions.Center);
                        Ui.Stretch(bt.rectTransform);
                        bt.fontStyle = FontStyles.Bold;
                    }
                    Hover.Attach(tile.gameObject, () => { hoveredCard = name; hoveredInDeck = inDeck; Sfx.Play("hover"); ShowBig(name); },
                        () => { if (hoveredCard == name) hoveredCard = null; });
                    Juice.HoverGrow(tile.gameObject, 1.04f);
                    Draggable.Attach(tile.gameObject, CampaignRules.Kinds.Card, name, from);
                    // Deck → my cards; my card → deck; a shared card → mine.
                    if (from == From.Shared) Ui.Clickable(tile.gameObject, () => { Sfx.Play("draw"); session.Grab(CampaignRules.Kinds.Card, name); });
                    else if (canMove) Ui.Clickable(tile.gameObject, () => Move(name, !inDeck));
                    else Ui.GetOrAdd<CanvasGroup>(tile.gameObject).alpha = 0.6f;
                    RightClick.Attach(tile.gameObject, () => MenuFor(CampaignRules.Kinds.Card, name, from));
                }
            }
        }

        /// <summary>EDHPlay's stats panel, at the end of the deck: curve, types, what the cards do, colours, keywords.</summary>
        void StatsPanel(RectTransform content, Cards.DeckStats st, float width)
        {
            var head = Ui.Text(content, "DECK STATS" + (st.unknown > 0 ? $"  <color=#6B7280>{st.unknown} cards loading</color>" : ""), 14, Theme.TextDim, TextAlignmentOptions.BottomLeft);
            head.characterSpacing = 6;
            Ui.Size(head, -1, 40);
            var panel = Ui.Round(Ui.Panel(content, "Stats", new Color(0.063f, 0.071f, 0.067f, 0.9f), false));
            Ui.Size(panel, -1, 420);
            var prt = panel.rectTransform;

            // Mana curve: bars with their counts on top.
            var curve = Ui.Rect(prt, "Curve");
            Ui.Anchor(curve, 0.03f, 0.55f, 0.6f, 0.95f);
            var ct = Ui.Text(curve, "MANA CURVE", 12, Theme.TextDim, TextAlignmentOptions.TopLeft);
            ct.characterSpacing = 6;
            Ui.Stretch(ct.rectTransform);
            int max = Mathf.Max(1, st.curve.Max());
            for (int i = 0; i < 8; i++)
            {
                float x0 = i / 8f, x1 = (i + 0.72f) / 8f, h = 0.62f * st.curve[i] / max;
                var bar = Ui.Panel(curve, "Bar " + i, Theme.Hex("#2E8CA0"), false);
                Ui.Anchor(bar.rectTransform, x0, 0.14f, x1, 0.14f + Mathf.Max(0.005f, h));
                var n = Ui.Text(curve, st.curve[i].ToString(), 13, Theme.Text, TextAlignmentOptions.Bottom);
                Ui.Anchor(n.rectTransform, x0 - 0.02f, 0.14f + h, x1 + 0.02f, 0.3f + h);
                var l = Ui.Text(curve, i == 7 ? "7+" : i.ToString(), 12, Theme.TextDim, TextAlignmentOptions.Top);
                Ui.Anchor(l.rectTransform, x0 - 0.02f, 0, x1 + 0.02f, 0.13f);
            }

            // Colour pips.
            var colours = Ui.Rect(prt, "Colours");
            Ui.Anchor(colours, 0.64f, 0.55f, 0.97f, 0.95f);
            int pipTotal = Mathf.Max(1, st.pips.Values.Sum());
            Bars(colours, "COLOUR PIPS", "WUBRG".Where(st.pips.ContainsKey).Select(c => (Icons.ManaCost("{" + c + "}"), st.pips[c])).ToList(), pipTotal);

            var types = Ui.Rect(prt, "Types");
            Ui.Anchor(types, 0.03f, 0.04f, 0.33f, 0.5f);
            Bars(types, "CARD TYPES", st.types, Mathf.Max(1, st.cards));
            var functions = Ui.Rect(prt, "Functions");
            Ui.Anchor(functions, 0.36f, 0.04f, 0.66f, 0.5f);
            Bars(functions, "FUNCTIONS", st.functions, Mathf.Max(1, st.cards / 2));
            var keywords = Ui.Rect(prt, "Keywords");
            Ui.Anchor(keywords, 0.69f, 0.04f, 0.97f, 0.5f);
            var kt = Ui.Text(keywords, "TOP KEYWORDS\n\n<size=15><color=#E6E9EF>" +
                string.Join("\n", st.keywords.Select(k => k.name + "  <color=#8A93A6>" + k.count + "</color>")) + "</color></size>", 12, Theme.TextDim, TextAlignmentOptions.TopLeft);
            kt.characterSpacing = 4;
            Ui.Stretch(kt.rectTransform);
        }

        /// <summary>A titled list of horizontal bars ("Creature ▬▬▬▬ 14").</summary>
        static void Bars(RectTransform parent, string title, List<(string name, int count)> rows, int scale)
        {
            var t = Ui.Text(parent, title, 12, Theme.TextDim, TextAlignmentOptions.TopLeft);
            t.characterSpacing = 6;
            Ui.Stretch(t.rectTransform);
            float rowH = Mathf.Min(0.11f, 0.85f / Mathf.Max(1, rows.Count));
            for (int i = 0; i < rows.Count; i++)
            {
                float y1 = 0.86f - i * rowH, y0 = y1 - rowH * 0.8f;
                var label = Ui.Text(parent, rows[i].name, 14, Theme.Text, TextAlignmentOptions.MidlineLeft);
                Ui.Anchor(label.rectTransform, 0, y0, 0.42f, y1);
                var track = Ui.Panel(parent, "Track", new Color(1, 1, 1, 0.06f), false);
                Ui.Anchor(track.rectTransform, 0.44f, y0 + rowH * 0.3f, 0.86f, y1 - rowH * 0.3f);
                var fill = Ui.Panel(track.transform, "Fill", Theme.Hex("#2E8CA0"), false);
                Ui.Anchor(fill.rectTransform, 0, 0, Mathf.Clamp01((float)rows[i].count / scale), 1);
                var n = Ui.Text(parent, rows[i].count.ToString(), 14, Theme.Text, TextAlignmentOptions.MidlineRight);
                Ui.Anchor(n.rectTransform, 0.86f, y0, 1, y1);
            }
        }

        void ShowBig(string name)
        {
            if (bigArt == null) return;
            bigArt.enabled = false;
            bigText.text = name == null ? "" : FaceText(name);
            if (name == null) return;
            Cards.CardImages.Instance.Get(name, null, tex =>
            {
                if (bigArt == null || hoveredCard != null && hoveredCard != name) return;
                bigArt.texture = tex;
                bigArt.enabled = true;
            });
        }

        static string compiledFilter;
        static Func<Cards.IndexCard, bool> compiledTest;

        static bool Matches(string name, string filter)
        {
            if (string.IsNullOrWhiteSpace(filter)) return true;
            // With the card index: the deck editor's search syntax (t:creature c:g mv<=3 o:"draw a card"...).
            var index = Cards.CardIndexFile.Current;
            var card = index?.Find(name);
            if (card != null)
            {
                if (compiledFilter != filter) { compiledFilter = filter; compiledTest = Cards.CardSearch.Compile(filter, index); }
                return compiledTest(card);
            }
            var c = Cards.CardData.Instance.Cached(name);
            string hay = name + " " + c?.type_line + " " + c?.oracle_text;
            return filter.Split(' ').Where(w => w.Length > 0).All(w => hay.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        void Move(string name, bool toDeck)
        {
            preview?.Hide();
            Sfx.Play(toDeck ? "play" : "draw");
            session.MoveCard(name, toDeck);
        }

        float filterRedrawAt = -1;
        void RedrawTeamSoon() => filterRedrawAt = Anim.Now + 0.25f; // typing: redraw once it pauses

        /// <summary>Restores a list's scroll position after a redraw and remembers it as you scroll.</summary>
        static void Keep(ScrollRect scroll, Func<float> get, Action<float> set)
        {
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = get();
            scroll.onValueChanged.AddListener(v => set(v.y));
        }

        /// <summary>The deck editor's keys (from <see cref="Tick"/>).</summary>
        void DeckKeys()
        {
            if (filterRedrawAt > 0 && Anim.Now >= filterRedrawAt)
            {
                filterRedrawAt = -1;
                bool focused = filterInput != null && filterInput.isFocused;
                Redraw();
                if (focused && filterInput != null) { filterInput.ActivateInputField(); filterInput.caretPosition = filterInput.text.Length; }
            }
            if (PrintingPicker.IsOpen) return;
            if (filterInput != null && filterInput.isFocused)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) filterInput.DeactivateInputField();
                return;
            }
            var run = session.Run;
            if (Input.GetKeyDown(KeyCode.Escape)) { deckOpen = false; hoveredCard = null; Redraw(); return; }
            if (Input.GetKeyDown(KeyCode.Slash) && filterInput != null) { filterInput.ActivateInputField(); return; }
            if (Input.GetKeyDown(KeyCode.Tab) && deckScrollRect != null) { deckScroll = 0; deckScrollRect.verticalNormalizedPosition = 0; return; }
            if (hoveredCard == null) return;
            if (Input.GetKeyDown(KeyCode.P)) { PrintingPicker.Show(root.parent, hoveredCard); return; }
            bool plus = Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.Plus) || Input.GetKeyDown(KeyCode.KeypadPlus);
            bool minus = Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus);
            var mineHero = run.Hero(session.MyHeroId);
            if (plus && (mineHero?.cards.Contains(hoveredCard) == true || run.inventory.Contains(hoveredCard))) Move(hoveredCard, true);
            else if (minus && run.Hero(session.MyHeroId)?.deck.Contains(hoveredCard) == true) Move(hoveredCard, false);
        }

        // ---- The end of the run ----

        enum EndPage { Summary, Journey, Heroes }
        EndPage endPage;

        /// <summary>
        /// The end of the run, won or lost: a headline, then three pages (tabs): Summary (the numbers), Journey (every
        /// card the team took, with how each fight went) and Heroes (each hero's run).
        /// </summary>
        void DrawEnd(RunState run, bool won)
        {
            var last = run.path.LastOrDefault();
            var t = Ui.Text(body, won ? "<color=#6FDCA8>Victory</color>" : "<color=#E5484D>Defeat</color>", 76, Theme.Text, TextAlignmentOptions.Center);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Anchor(t.rectTransform, 0, 0.84f, 1, 0.98f);
            string line = won ? $"Act cleared in {run.path.Count} floors"
                : last != null && last.IsFight ? $"Fell to {last.enemy} on floor {run.path.Count}" : $"Floor {run.path.Count}";
            var sub = Ui.Text(body, line, 20, Theme.TextDim, TextAlignmentOptions.Center);
            Ui.Anchor(sub.rectTransform, 0, 0.79f, 1, 0.84f);

            var tabs = Ui.Rect(body, "Pages");
            Ui.Anchor(tabs, 0.35f, 0.72f, 0.65f, 0.78f);
            Ui.HRow(tabs, 8, 0, TextAnchor.MiddleCenter, true);
            foreach (EndPage page in Enum.GetValues(typeof(EndPage)))
            {
                var p = page;
                MenuScreen.Choice(tabs, page.ToString(), endPage == page, () => { endPage = p; Redraw(); });
            }

            var area = Ui.Rect(body, "Page");
            Ui.Anchor(area, 0.04f, 0.13f, 0.96f, 0.7f);
            switch (endPage)
            {
                case EndPage.Summary: EndSummary(run, area); break;
                case EndPage.Journey: EndJourney(run, area); break;
                case EndPage.Heroes: EndHeroes(run, area); break;
            }

            var menu = Ui.Primary(Ui.Button(body, "MAIN MENU", () => leave(), 24, "Main menu"));
            var mrt = (RectTransform)menu.transform;
            mrt.anchorMin = mrt.anchorMax = mrt.pivot = new Vector2(0.5f, 0);
            mrt.sizeDelta = new Vector2(260, 60);
            mrt.anchoredPosition = new Vector2(0, 6);
        }

        /// <summary>A number with its label under it (a stat tile).</summary>
        static void Tile(RectTransform parent, string value, string label, Color? colour = null)
        {
            var tile = Ui.Round(Ui.Panel(parent, "Stat " + label, new Color(0.063f, 0.071f, 0.067f, 0.85f), false));
            Ui.Size(tile, 190, 120);
            var v = Ui.Text(tile.transform, value, 42, colour ?? Theme.Text, TextAlignmentOptions.Center);
            if (Theme.Display != null) v.font = Theme.Display;
            Ui.Stretch(v.rectTransform, 0, 36, 0, 8);
            var l = Ui.Text(tile.transform, label.ToUpperInvariant(), 13, Theme.TextDim, TextAlignmentOptions.Center);
            l.characterSpacing = 6;
            Ui.Stretch(l.rectTransform, 0, 10, 0, 84);
            Juice.Appear(tile.gameObject, 0.9f);
        }

        void EndSummary(RunState run, RectTransform area)
        {
            var st = run.stats;
            int fightsWon = st.fights.Count(f => f.won), elites = st.fights.Count(f => f.won && f.kind == Encounter.Kinds.Elite);
            var row1 = Ui.Rect(area, "Row 1");
            Ui.Anchor(row1, 0, 0.52f, 1, 1);
            Ui.HRow(row1, 16, 0, TextAnchor.MiddleCenter);
            Tile(row1, run.path.Count + "<size=50%><color=#8A93A6>/" + (Balance.Floors + 1) + "</color></size>", "Floors");
            Tile(row1, fightsWon.ToString(), "Fights won");
            Tile(row1, elites.ToString(), "Elites");
            Tile(row1, st.heroes.Values.Sum(h => h.damageTaken).ToString(), "Damage taken", Theme.Hex("#E5484D"));
            Tile(row1, run.livesLost + "<size=50%><color=#8A93A6>/" + CampaignRules.Lives(run.difficulty) + "</color></size>", "Lives lost");
            var row2 = Ui.Rect(area, "Row 2");
            Ui.Anchor(row2, 0, 0, 1, 0.48f);
            Ui.HRow(row2, 16, 0, TextAnchor.MiddleCenter);
            Tile(row2, st.goldEarned.ToString(), "Gold earned", Theme.Gold);
            Tile(row2, st.goldSpent.ToString(), "Gold spent");
            Tile(row2, (st.cardsBought + st.heroes.Values.Sum(h => h.cardsPicked)).ToString(), "Cards gained");
            Tile(row2, st.itemsBought.ToString(), "Equipment");
        }

        /// <summary>Every card the team took, in order; fights say how they went (won, or the loss) and the HP it cost.</summary>
        void EndJourney(RunState run, RectTransform area)
        {
            if (preview == null) preview = HoverPreview.Create(root);
            if (run.path.Count == 0) { var none = Ui.Text(area, "—", 20, Theme.TextDim, TextAlignmentOptions.Center); Ui.Stretch(none.rectTransform); return; }
            Canvas.ForceUpdateCanvases();
            var size = area.rect.size;
            int n = run.path.Count, perRow = Mathf.Min(n, 7), rows = (n + perRow - 1) / perRow;
            const float gap = 14, noteH = 26;
            float cardW = Mathf.Min((size.x - gap * (perRow - 1)) / perRow, ((size.y - (rows - 1) * gap) / rows - noteH) / EncounterCard.Ratio);
            float cardH = cardW * EncounterCard.Ratio;
            for (int i = 0; i < n; i++)
            {
                var e = run.path[i];
                int r = i / perRow, c = i % perRow, inRow = Mathf.Min(perRow, n - r * perRow);
                var slot = Ui.Rect(area, "Floor " + (i + 1));
                slot.anchorMin = slot.anchorMax = slot.pivot = new Vector2(0.5f, 1);
                slot.sizeDelta = new Vector2(cardW, cardH + noteH);
                slot.anchoredPosition = new Vector2((c - (inRow - 1) / 2f) * (cardW + gap), -r * (cardH + noteH + gap));
                var text = EncounterText.For(e, run.heroes.Count, em => CampaignFight.EmblemText(contentRoot, em), solo: CampaignRules.IsSolo(run));
                var card = EncounterCard.Build(slot, e, text, cardW);
                card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 1);
                card.anchoredPosition = Vector2.zero;
                var info = EncounterCard.Info(e, text);
                var crt = card;
                Hover.Attach(card.gameObject, () => preview.ShowCustom(info, (holder, w) => EncounterCard.Build(holder, e, text, w), crt), () => preview.Hide());
                var fight = run.stats.fights.FirstOrDefault(f => f.encounterId == e.id);
                string note = "Floor " + (i + 1);
                if (fight != null)
                {
                    int lost = run.heroes.Sum(h => Mathf.Max(0, (fight.lifeBefore.TryGetValue(h.id, out int b0) ? b0 : 0) - Mathf.Max(0, fight.lifeAfter.TryGetValue(h.id, out int a0) ? a0 : 0)));
                    note = fight.won ? $"<color=#4FB286>Won</color>  <color=#8A93A6>−{lost} HP</color>" : "<color=#E5484D>Lost</color>";
                }
                var label = Ui.Text(slot, note, 14, Theme.TextDim, TextAlignmentOptions.Center);
                label.rectTransform.anchorMin = new Vector2(0, 0);
                label.rectTransform.anchorMax = new Vector2(1, 0);
                label.rectTransform.pivot = new Vector2(0.5f, 0);
                label.rectTransform.sizeDelta = new Vector2(0, noteH);
                Juice.Appear(slot.gameObject, 0.92f);
            }
        }

        /// <summary>One column per hero: their numbers, their gear, their deck size.</summary>
        void EndHeroes(RunState run, RectTransform area)
        {
            var row = Ui.HRow(area, 16, 0, TextAnchor.UpperCenter);
            row.childControlHeight = true;
            row.childForceExpandHeight = true;
            foreach (var h in run.heroes)
            {
                var st = run.stats.Of(h.id);
                bool me = h.id == session.MyHeroId;
                var col = Ui.Round(Ui.Panel(area, "Hero " + h.name, new Color(0.063f, 0.071f, 0.067f, 0.85f), false));
                Ui.Size(col, 300, -1);
                if (me) col.gameObject.AddComponent<Outline>().effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.6f);
                var name = Ui.Text(col.transform, h.name + (h.ai ? " <size=60%><color=#8A93A6>AI</color></size>" : ""), 28, me ? Theme.Gold : Theme.Text, TextAlignmentOptions.TopLeft);
                if (Theme.Display != null) name.font = Theme.Display;
                Ui.Stretch(name.rectTransform, 20, 0, 20, 16);
                var lines = new List<(string label, string value)>
                {
                    ("Deck", DeckFile.ShortName(h.starterDeck) + " · " + h.deck.Count + " cards"),
                    ("HP", h.hp + "/" + h.maxHp),
                    ("Damage taken", st.damageTaken.ToString()),
                    ("Healed", st.healed.ToString()),
                    ("Fell", st.fallen == 0 ? "never" : st.fallen + "×"),
                };
                if (!h.ai)
                {
                    lines.Add(("Cards bought", st.cardsBought.ToString()));
                    lines.Add(("Rares picked", st.cardsPicked.ToString()));
                    if (run.heroes.Count(x => !x.ai) > 1) lines.Add(("Votes that won", st.votesWon + "/" + st.votesCast));
                }
                var gear = Items.Of(h, contentRoot).Select(i => i.name).ToList();
                lines.Add(("Equipment", gear.Count == 0 ? "—" : string.Join(", ", gear)));
                var text = Ui.Text(col.transform, string.Join("\n", lines.Select(l => $"<color=#8A93A6>{l.label}</color>  {l.value}")), 18, Theme.Text, TextAlignmentOptions.TopLeft);
                text.lineSpacing = 18;
                Ui.Stretch(text.rectTransform, 20, 16, 20, 60);
                Juice.Appear(col.gameObject, 0.94f);
            }
        }

        /// <summary>Between the vote and the table (Forge starting; a friend waiting for the host's call): the foe.</summary>
        void DrawFightCall(RunState run)
        {
            var e = run.Current;
            var t = Ui.Text(body, "<size=16><color=#8A93A6><cspace=0.4em>TO BATTLE</cspace></color></size>\n" + (e?.enemy ?? "The enemy"), 46, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Anchor(t.rectTransform, 0, 0.78f, 1, 0.95f);
            if (e != null) DrawBanner(run, e, 0.35f, 0.18f, 0.65f, 0.76f);
            var spin = Ui.Spinner(body, 36);
            Ui.Anchor(spin, 0.5f, 0.08f, 0.5f, 0.08f);
            spin.sizeDelta = new Vector2(36, 36);
        }

        // ---- The crossroads: the encounter cards the team votes on ----

        /// <summary>Hero colours for vote chips (mine is always gold).</summary>
        static readonly Color[] HeroColours = { Theme.Hex("#5B8DEF"), Theme.Hex("#4FB286"), Theme.Hex("#D9667B"), Theme.Hex("#B48EF0") };

        Color HeroColour(RunState run, Hero h) =>
            h.id == session.MyHeroId ? Theme.Gold : HeroColours[Mathf.Max(0, run.heroes.IndexOf(h)) % HeroColours.Length];

        /// <summary>The hand the cards last flew in for (so a redraw after a vote doesn't deal them again).</summary>
        string dealtHand;

        /// <summary>
        /// The floor and journey sit above the encounter cards. Hover for details or click to vote.
        /// Votes appear under each card. The footer shows deck issues and pending votes.
        /// </summary>
        void DrawCrossroads(RunState run)
        {
            if (preview == null) preview = HoverPreview.Create(root);
            var me = run.Hero(session.MyHeroId);
            var problems = me != null ? CampaignRules.DeckProblems(me) : new List<string>();
            bool boss = run.floor >= Balance.Floors;
            var humans = run.heroes.Where(h => !h.ai).ToList();

            var head = Ui.Text(body, "", 36, Theme.Text, TextAlignmentOptions.MidlineLeft, "Heading");
            if (Theme.Display != null) head.font = Theme.Display;
            bool fightFloor = !boss && EncounterDeck.IsFightFloor(run, run.floor);
            string floorLine = boss ? "THE LAST FLOOR" : $"FLOOR {run.floor + 1} OF {Balance.Floors}" + (fightFloor ? "  ·  FIGHT FLOOR" : "");
            head.text = $"<size=17><color=#6FDCA8><cspace=0.18em>{floorLine}</cspace></color></size>\n" +
                        (boss ? "The boss awaits" : fightFloor ? "Choose your foe" : "Choose your road");
            Ui.Anchor(head.rectTransform, 0, 0.86f, 0.4f, 1);
            DrawJourney(run, 0.86f, 1, 0.4f, 1);
            Divider(body, 0.85f);
            Divider(body, 0.105f);

            string sub = "";
            if (problems.Count > 0) sub = "<color=#E5A04D>" + problems[0] + "</color>";
            else if (run.defeatedBy != null)
            {
                int left = CampaignRules.LivesLeft(run);
                sub = $"<color=#E5484D>Defeated by {run.defeatedBy}</color>  ·  no reward  ·  " +
                      Icons.Game(Icons.Shield, "#6FDCA8") + " " + left + (left == 1 ? " life left" : " lives left");
            }
            else if (humans.Count > 1)
            {
                var pf = CampaignRules.Pathfinder(run);
                if (pf != null) sub = $"Ties go to <color=#6FDCA8>{pf.name}</color>";
            }
            if (problems.Count > 0)
            {
                var fix = Ui.Button(body, sub + "  <color=#6FDCA8>Fix deck</color>", () => { deckOpen = true; Redraw(); }, 17, "Deck problem");
                Theme.Ghost(fix);
                Ui.Anchor((RectTransform)fix.transform, 0, 0.01f, 0.5f, 0.085f);
            }
            else
            {
                var subtitle = Ui.Text(body, sub, 19, Theme.TextDim, TextAlignmentOptions.MidlineLeft);
                Ui.Anchor(subtitle.rectTransform, 0, 0.01f, 0.5f, 0.085f);
            }

            var area = Ui.Rect(body, "Hand");
            Ui.Anchor(area, 0, 0.12f, 1, 0.81f);
            if (run.hand.Count == 0)
            {
                var spin = Ui.Spinner(area, 44); // the host is dealing
                Ui.Anchor(spin, 0.5f, 0.5f, 0.5f, 0.5f);
                spin.sizeDelta = new Vector2(44, 44);
                return;
            }
            Canvas.ForceUpdateCanvases();
            var size = area.rect.size;
            int n = run.hand.Count;
            const float gap = 34, chipH = 34;
            float cardH = Mathf.Min(size.y - chipH - 24, (size.x * 0.94f - gap * (n - 1)) / n * EncounterCard.Ratio, boss ? 560 : 520);
            float cardW = cardH / EncounterCard.Ratio;
            string handKey = string.Join(",", run.hand.Select(e => e.id));
            bool deal = handKey != dealtHand;
            dealtHand = handKey;
            int myVote = run.votes.TryGetValue(session.MyHeroId, out int v) ? v : -1;
            bool canVote = me != null && !me.ai && problems.Count == 0;

            for (int i = 0; i < n; i++)
            {
                var e = run.hand[i];
                var text = EncounterText.For(e, run.heroes.Count, em => CampaignFight.EmblemText(contentRoot, em), run.curse, CampaignRules.IsSolo(run));
                bool mine = e.id == myVote;
                var slot = Ui.Rect(area, "Slot " + e.id);
                slot.anchorMin = slot.anchorMax = slot.pivot = new Vector2(0.5f, 0.5f);
                slot.sizeDelta = new Vector2(cardW, cardH + chipH + 14);
                slot.anchoredPosition = new Vector2((i - (n - 1) / 2f) * (cardW + gap), 0);

                var holder = Ui.Rect(slot, "Holder"); // lifts and grows; the chips below stay put
                holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0.5f, 1);
                holder.sizeDelta = new Vector2(cardW, cardH);
                holder.anchoredPosition = new Vector2(0, mine ? 12 : 0);
                if (mine)
                {
                    var glow = Ui.Panel(holder, "Your vote", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.6f), false);
                    glow.sprite = Theme.Soft;
                    glow.type = Image.Type.Sliced;
                    Ui.Stretch(glow.rectTransform, -24, -24, -24, -24);
                    glow.gameObject.AddComponent<Pulse>();
                }
                var card = EncounterCard.Build(holder, e, text, cardW);
                card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
                card.anchoredPosition = Vector2.zero;
                if (mine)
                {
                    var tag = Ui.Round(Ui.Panel(card, "Voted", Theme.Gold, false));
                    var trt = tag.rectTransform;
                    trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 1);
                    trt.sizeDelta = new Vector2(boss ? 120 : 110, 26);
                    trt.anchoredPosition = new Vector2(0, 13);
                    var tt = Ui.Text(trt, boss ? "READY" : "YOUR VOTE", 13, Theme.Hex("#06120D"), TextAlignmentOptions.Center);
                    Ui.Stretch(tt.rectTransform);
                    tt.fontStyle = FontStyles.Bold;
                    tt.characterSpacing = 4;
                }
                var info = EncounterCard.Info(e, text);
                var cardRt = card;
                Hover.Attach(card.gameObject, () => { Sfx.Play("hover"); preview.ShowDetails(info, cardRt); }, () => preview.Hide());
                if (canVote)
                {
                    int id = e.id;
                    Juice.HoverGrow(holder.gameObject, 1.035f);
                    Ui.Clickable(card.gameObject, () =>
                    {
                        if (id == myVote) return;
                        Sfx.Play("play");
                        Juice.Punch(card, 0.08f);
                        session.Vote(id);
                    });
                }
                else Ui.GetOrAdd<CanvasGroup>(card.gameObject).alpha = 0.75f;
                if (deal) Ui.GetOrAdd<DealIn>(holder.gameObject).Begin(0.08f + 0.09f * i);

                // Votes: one chip per hero who picked this card.
                var chips = Ui.Rect(slot, "Votes");
                chips.anchorMin = new Vector2(0, 0);
                chips.anchorMax = new Vector2(1, 0);
                chips.pivot = new Vector2(0.5f, 0);
                chips.sizeDelta = new Vector2(0, chipH);
                var row = Ui.HRow(chips, 6, 0, TextAnchor.MiddleCenter);
                row.childControlWidth = row.childControlHeight = false;
                foreach (var h in humans.Where(h => run.votes.TryGetValue(h.id, out int c) && c == e.id))
                {
                    var dot = Ui.Panel(chips, "Vote " + h.name, HeroColour(run, h));
                    dot.sprite = Theme.Circle;
                    dot.rectTransform.sizeDelta = new Vector2(30, 30);
                    var initial = Ui.Text(dot.transform, h.name.Substring(0, 1).ToUpperInvariant(), 15,
                        h.id == session.MyHeroId ? Theme.Hex("#06120D") : Color.white, TextAlignmentOptions.Center);
                    Ui.Stretch(initial.rectTransform);
                    initial.fontStyle = FontStyles.Bold;
                    initial.raycastTarget = false;
                    Tooltip.Attach(dot, "<b>" + h.name + "</b>" + (CampaignRules.Pathfinder(run)?.id == h.id && humans.Count > 1 ? "\n<color=#D6CEBF>Pathfinder</color>" : ""));
                    Juice.Appear(dot.gameObject, 0.6f);
                }
            }

            var waiting = humans.Where(h => !run.votes.ContainsKey(h.id)).Select(h => h.id == session.MyHeroId ? "you" : h.name).ToList();
            string line = "";
            if (canVote && myVote < 0)
                line = boss ? "Select the boss when ready" : humans.Count > 1 ? "Select an encounter to vote" : "Select an encounter to continue";
            if (humans.Count > 1 && waiting.Count > 0)
                line += (line.Length > 0 ? "\n" : "") + "<color=#BDB7A8>Waiting for " + string.Join(", ", waiting) + "</color>";
            var status = Ui.Text(body, line, 19, Theme.Text, TextAlignmentOptions.MidlineRight);
            Ui.Anchor(status.rectTransform, 0.51f, 0.01f, 1, 0.085f);
        }

        /// <summary>A pip per floor, showing previous encounters, the current floor and the boss.</summary>
        void DrawJourney(RunState run, float y0, float y1, float x0 = 0.14f, float x1 = 0.86f)
        {
            var bar = Ui.Rect(body, "Journey");
            Ui.Anchor(bar, x0, y0, x1, y1);
            Canvas.ForceUpdateCanvases();
            float width = bar.rect.width;
            int steps = Balance.Floors + 1;
            float spacing = width / steps;
            var line = Ui.Panel(bar, "Line", new Color(1, 1, 1, 0.12f), false);
            var lrt = line.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0, 0.5f);
            lrt.pivot = new Vector2(0, 0.5f);
            lrt.sizeDelta = new Vector2(spacing * (steps - 1), 2);
            lrt.anchoredPosition = new Vector2(spacing / 2, 0);
            if (run.path.Count > 0)
            {
                var done = Ui.Panel(bar, "Done", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.6f), false);
                var drt = done.rectTransform;
                drt.anchorMin = drt.anchorMax = new Vector2(0, 0.5f);
                drt.pivot = new Vector2(0, 0.5f);
                drt.sizeDelta = new Vector2(spacing * Mathf.Min(run.path.Count, steps - 1), 2);
                drt.anchoredPosition = new Vector2(spacing / 2, 0);
            }
            for (int i = 0; i < steps; i++)
            {
                bool isBoss = i == steps - 1, taken = i < run.path.Count, now = i == run.floor && !taken;
                var e = taken ? run.path[i] : null;
                float size = isBoss ? 40 : now ? 30 : 24;
                var look = EncounterCard.LookOf(isBoss ? Encounter.Kinds.Boss : e?.kind);
                var pip = Ui.Panel(bar, "Floor " + (i + 1), taken ? look.frame : now ? Theme.Hex("#3A2C12") : new Color(0.065f, 0.075f, 0.07f, 0.95f));
                pip.sprite = Theme.Circle;
                var prt = pip.rectTransform;
                prt.anchorMin = prt.anchorMax = new Vector2(0, 0.5f);
                prt.sizeDelta = new Vector2(size, size);
                prt.anchoredPosition = new Vector2(spacing * (i + 0.5f), 0);
                var edge = pip.gameObject.AddComponent<Outline>();
                edge.effectColor = now ? Theme.Gold : taken ? new Color(look.trim.r, look.trim.g, look.trim.b, 0.7f) : new Color(1, 1, 1, isBoss ? 0.35f : 0.15f);
                bool fightFloor = !isBoss && EncounterDeck.IsFightFloor(run, i);
                string glyph = isBoss ? Icons.Crown : taken ? look.glyph : fightFloor ? Icons.CrossedSwords : Icons.Scroll;
                if (glyph != null)
                {
                    var t = Ui.Text(prt, Icons.Game(glyph), size * 0.5f, taken ? Color.white : now ? Theme.Gold : new Color(1, 1, 1, isBoss ? 0.6f : 0.28f), TextAlignmentOptions.Center);
                    Ui.Stretch(t.rectTransform);
                    t.raycastTarget = false;
                }
                if (now)
                {
                    var ring = Ui.Panel(prt, "Now", new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.5f), false);
                    ring.sprite = Theme.Ring;
                    Ui.Stretch(ring.rectTransform, -10, -10, -10, -10);
                    ring.gameObject.AddComponent<Pulse>();
                }
                string tip = taken ? "<b>Floor " + (i + 1) + ": " + EncounterText.For(e, run.heroes.Count).title + "</b>\n<color=#D6CEBF>" + EncounterText.KindName(e.kind) + "</color>"
                    : isBoss ? "<b>Boss</b>"
                    : "<b>Floor " + (i + 1) + "</b>\n<color=#D6CEBF>" + (fightFloor ? "Fight floor" : "Road") + "</color>";
                Tooltip.Attach(pip, tip);
            }
        }

        /// <summary>The chosen card, big, for a moment after the vote ("The team chose…"); click to skip.</summary>
        RectTransform reveal;
        float revealUntil;

        /// <summary>True while the chosen card is being shown (the host waits before starting a fight).</summary>
        public bool Busy => reveal != null && Anim.Now < revealUntil;

        /// <summary>On screen (not hidden behind a fight).</summary>
        public bool Visible => root != null && root.gameObject.activeInHierarchy;
        /// <summary>The deck builder is open: Esc closes it (its own key), not the menu.</summary>
        public bool DeckOpen => deckOpen && Visible;

        void ShowReveal(RunState run, Encounter e)
        {
            ClearReveal();
            var scrim = Ui.Panel(root, "Reveal", new Color(0.01f, 0.013f, 0.012f, 0.93f));
            reveal = Ui.Stretch(scrim.rectTransform);
            revealUntil = Anim.Now + 1.7f;
            Ui.Clickable(scrim.gameObject, ClearReveal);
            var text = EncounterText.For(e, run.heroes.Count, em => CampaignFight.EmblemText(contentRoot, em), run.curse, CampaignRules.IsSolo(run));
            int humans = run.heroes.Count(h => !h.ai);
            string lead = e.revealed ? "THE PATH REVEALS" : humans > 1 ? "THE TEAM CHOSE" : "YOU CHOSE";
            var head = SecondaryPopupChrome.Backplate(reveal, "Encounter heading", .18f, .79f, .82f, .95f);
            var t = Ui.Text(head, $"<size=16><color=#8A93A6><cspace=0.4em>{lead}</cspace></color></size>\n{text.title}", 44, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Stretch(t.rectTransform, 24, 8, 24, 8);
            var holder = Ui.Rect(reveal, "Card");
            Ui.Anchor(holder, 0.5f, 0.45f, 0.5f, 0.45f);
            var card = EncounterCard.Build(holder, e, text, 340);
            card.anchoredPosition = Vector2.zero;
            Ui.GetOrAdd<RevealPop>(holder.gameObject);
            Ui.GetOrAdd<AppearOnEnable>(scrim.gameObject).FromScale = 1;
            Sfx.Play("spell");
            reveal.gameObject.AddComponent<RevealTimer>().Done = ClearReveal;
        }

        void ClearReveal()
        {
            if (reveal != null) UnityEngine.Object.Destroy(reveal.gameObject);
            reveal = null;
        }

        /// <summary>Waits out the reveal, then calls <see cref="Done"/> (if nobody clicked it away first).</summary>
        sealed class RevealTimer : MonoBehaviour
        {
            public Action Done;
            float age;
            void Update()
            {
                age += Anim.Dt;
                if (age > 1.7f) Done?.Invoke();
            }
        }
    }

    /// <summary>Deals a card in: from below, tilted and faded, into its place after a short delay.</summary>
    public sealed class DealIn : MonoBehaviour
    {
        float delay, age = -1;
        Vector2 home;
        CanvasGroup group;
        float tilt;

        public void Begin(float after)
        {
            var rt = (RectTransform)transform;
            home = rt.anchoredPosition;
            delay = after;
            age = 0;
            tilt = UnityEngine.Random.Range(-7f, 7f);
            group = Ui.GetOrAdd<CanvasGroup>(gameObject);
            group.alpha = 0;
            rt.anchoredPosition = home + new Vector2(0, -90);
        }

        void Update()
        {
            if (age < 0) return;
            age += Anim.Dt;
            float k = Mathf.Clamp01((age - delay) / 0.38f);
            if (k <= 0) return;
            if (k > 0 && group.alpha == 0) Sfx.Play("draw");
            float e = 1 - Mathf.Pow(1 - k, 3);
            var rt = (RectTransform)transform;
            rt.anchoredPosition = Vector2.LerpUnclamped(home + new Vector2(0, -90), home, e);
            rt.localRotation = Quaternion.Euler(0, 0, tilt * (1 - e));
            group.alpha = Mathf.Max(0.01f, e);
            if (k >= 1) { age = -1; group.alpha = 1; rt.localRotation = Quaternion.identity; rt.anchoredPosition = home; }
        }
    }

    /// <summary>The chosen card pops: grows past its size and settles.</summary>
    public sealed class RevealPop : MonoBehaviour
    {
        float age;

        void OnEnable() { age = 0; transform.localScale = Vector3.one * 0.7f; }

        void Update()
        {
            if (age > 1) return;
            age += Anim.Dt / 0.45f;
            float k = Mathf.Clamp01(age);
            // Ease out with a little overshoot.
            float s = 1 + 0.08f * Mathf.Sin(k * Mathf.PI) * (1 - k) * 3 - 0.3f * Mathf.Pow(1 - k, 3);
            transform.localScale = new Vector3(s, s, 1);
        }
    }
}
