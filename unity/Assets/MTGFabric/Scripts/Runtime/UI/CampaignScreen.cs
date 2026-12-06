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
        string shownInvite;
        readonly Action leave;
        readonly Button deckButton;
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
            var shade = Ui.Panel(root, "Shade", new Color(0.02f, 0.03f, 0.04f, 0.55f), false);
            Ui.Stretch(shade.rectTransform);

            var back = Ui.Button(root, Icons.Game(Icons.Exile), () => leave(), 22, "Leave");
            Theme.Ghost(back);
            var brt = (RectTransform)back.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0, 1);
            brt.sizeDelta = new Vector2(52, 44);
            brt.anchoredPosition = new Vector2(16, -16);
            Tooltip.Attach(back.GetComponent<Image>(), "<b>Leave</b>" + (session.IsHost ? "\n<color=#C9CED8>Saved. Resume from the menu.</color>" : ""));

            heroBar = Ui.Rect(root, "Heroes");
            heroBar.anchorMin = new Vector2(0, 1);
            heroBar.anchorMax = new Vector2(1, 1);
            heroBar.pivot = new Vector2(0.5f, 1);
            heroBar.sizeDelta = new Vector2(-180, 64);
            heroBar.anchoredPosition = new Vector2(0, -12);
            Ui.HRow(heroBar, 12, 0, TextAnchor.MiddleCenter);

            body = Ui.Rect(root, "Body");
            Ui.Stretch(body, 40, 30, 40, 96);

            // Deck building, any time between fights: top right.
            deckButton = Ui.Button(root, "DECK", () => { deckOpen = !deckOpen; Redraw(); }, 18, "Deck");
            Theme.Ghost(deckButton);
            var drt = (RectTransform)deckButton.transform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(1, 1);
            drt.sizeDelta = new Vector2(120, 44);
            drt.anchoredPosition = new Vector2(-16, -16);
            Tooltip.Attach(deckButton.GetComponent<Image>(), "<b>Your deck</b>");
            session.Changed += Redraw;
            Redraw();
        }

        public void Hide() => root.gameObject.SetActive(false);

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
            UnityEngine.Object.Destroy(root.gameObject);
        }

        /// <summary>Called every frame: the invite code arrives late (the router answers in the background).</summary>
        public void Tick()
        {
            // Only the lobby shows the invite: elsewhere this would rebuild the screen every frame
            // (restarting every appear animation, so the reward cards never became visible).
            if (session.IsHost && session.Run?.status == RunState.Status.Lobby && inviteCode() != shownInvite) Redraw();
        }

        /// <summary>The ids of the hand last shown (to tell when the vote just picked one of them).</summary>
        HashSet<int> shownHand;

        void Redraw()
        {
            var run = session.Run;
            Tooltip.HideAll(); // the element under it may be gone
            // The vote just ended: show the chosen card for a moment.
            if (run.status != RunState.Status.Map && shownHand != null && run.Current != null && shownHand.Contains(run.Current.id)
                && run.status != RunState.Status.Lost && session.Problem == null)
                ShowReveal(run, run.Current);
            shownHand = run.status == RunState.Status.Map && run.hand.Count > 0 ? new HashSet<int>(run.hand.Select(e => e.id)) : null;
            DrawHeroes(run);
            Ui.Clear(body);
            preview?.Hide();
            bool canBuild = CampaignRules.CanBuildDecks(run) && run.Hero(session.MyHeroId) != null;
            deckButton.gameObject.SetActive(canBuild && !deckOpen);
            if (!canBuild) deckOpen = false;
            deckButton.gameObject.SetActive(canBuild && !deckOpen);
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
                var pill = Ui.Round(Ui.Panel(heroBar, "Hero " + h.name, me ? new Color(0.22f, 0.17f, 0.07f, 0.9f) : new Color(0.04f, 0.05f, 0.07f, 0.85f)));
                Ui.Size(pill, 230, 56);
                if (me) pill.gameObject.AddComponent<Outline>().effectColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.6f);
                // In the lobby you name yourself (the host also names AI allies); later the name is fixed.
                bool editable = run.status == RunState.Status.Lobby && (me || (h.ai && session.IsHost));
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
                                 $"\n<color=#C9CED8>{h.hp}/{h.maxHp} HP · {h.deck.Count}-card deck</color>" +
                                 (pathfinder ? "\n<color=#E8B85A>Pathfinder</color><color=#C9CED8>: breaks tied votes this floor.</color>" : "") +
                                 (gear.Count > 0 ? "\n\n<b>Equipment</b>\n<color=#C9CED8>" + string.Join("\n", gear.Select(i => i.name + " <color=#8A93A6>(" + i.slot + ")</color>")) + "</color>" : "");
                    Tooltip.Attach(pill, tip);
                    if (pathfinder || gear.Count > 0)
                    {
                        var badges = Ui.Text(pill.transform, (pathfinder ? Icons.Game(Icons.Target, "#E8B85A") : "") +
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
                // The team's purse and card pool.
                var purse = Ui.Round(Ui.Panel(heroBar, "Team", new Color(0.04f, 0.05f, 0.07f, 0.85f)));
                Ui.Size(purse, 150, 56);
                var t = Ui.Text(purse.transform, "<color=#E8B85A>" + run.gold + "</color> gold\n<size=14><color=#8A93A6>" +
                    run.inventory.Count + (run.inventory.Count == 1 ? " card" : " cards") + "</color></size>", 20, Theme.Text, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform);
                if (run.inventory.Count > 0)
                    Tooltip.Attach(purse, "<b>Team cards</b>\n<color=#C9CED8>" + string.Join("\n", run.inventory.GroupBy(c => c).Select(g => (g.Count() > 1 ? g.Count() + " × " : "") + g.Key)) + "</color>");
            }
        }

        // ---- Lobby ----

        static readonly Dictionary<string, string> GuildColours = new Dictionary<string, string>
        {
            ["White"] = "W", ["Blue"] = "U", ["Black"] = "B", ["Red"] = "R", ["Green"] = "G",
            ["Azorius"] = "WU", ["Dimir"] = "UB", ["Rakdos"] = "BR", ["Gruul"] = "RG", ["Selesnya"] = "GW",
            ["Orzhov"] = "WB", ["Izzet"] = "UR", ["Golgari"] = "BG", ["Boros"] = "RW", ["Simic"] = "GU",
        };

        void DrawLobby(RunState run)
        {
            // Host: the invite code to send (big, with copy); friends see nothing there.
            if (session.IsHost)
            {
                string code = shownInvite = inviteCode();
                var top = Ui.Rect(body, "Invite");
                top.anchorMin = new Vector2(0, 1);
                top.anchorMax = new Vector2(1, 1);
                top.pivot = new Vector2(0.5f, 1);
                top.sizeDelta = new Vector2(0, 70);
                Ui.HRow(top, 16, 0, TextAnchor.MiddleCenter);
                var t = Ui.Text(top, code ?? "<color=#8A93A6>…</color>", 34, Theme.Gold, TextAlignmentOptions.Center);
                if (Theme.Display != null) t.font = Theme.Display;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.enableAutoSizing = true; // long codes (several addresses) shrink instead of being cut off
                t.fontSizeMin = 18;
                t.fontSizeMax = 34;
                Ui.Size(t, 900, 60);
                if (code != null)
                {
                    Button copy = null;
                    copy = Ui.Button(top, "Copy", () => { GUIUtility.systemCopyBuffer = code; Ui.SetLabel(copy, "Copied"); }, 18);
                    Theme.Ghost(copy);
                    Ui.Size(copy, 120, 48);
                }
            }

            // Starter decks: a grid; mine in gold, the others' picks marked with their name.
            var heading = Ui.Text(body, "STARTING DECK", 15, Theme.TextDim, TextAlignmentOptions.Bottom, "Heading");
            heading.characterSpacing = 10;
            Ui.Anchor(heading.rectTransform, 0, 0.8f, 1, 0.86f);
            var grid = Ui.Rect(body, "Starters");
            Ui.Anchor(grid, 0.08f, 0.2f, 0.92f, 0.8f);
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(200, 92);
            g.spacing = new Vector2(12, 12);
            g.childAlignment = TextAnchor.MiddleCenter;
            var me = run.Hero(session.MyHeroId);
            foreach (string starter in DeckFile.Starters(contentRoot).Keys.OrderBy(k => GuildColours.TryGetValue(DeckFile.ShortName(k), out var c) ? c.Length + c : k))
            {
                string s = starter, shortName = DeckFile.ShortName(starter);
                bool mine = me?.starterDeck == s;
                var takers = run.heroes.Where(h => h.starterDeck == s && h.id != session.MyHeroId).Select(h => h.name).ToList();
                var b = Ui.Button(grid, "", () => session.ChooseStarter(s), 18, "Starter " + shortName);
                b.GetComponent<Image>().color = mine ? new Color(0.36f, 0.27f, 0.1f, 0.95f) : new Color(0.05f, 0.07f, 0.1f, 0.85f);
                var label = b.GetComponentInChildren<TextMeshProUGUI>();
                string pips = GuildColours.TryGetValue(shortName, out var col) ? string.Concat(col.Select(ch => Icons.ManaCost("{" + ch + "}"))) : "";
                label.text = pips + "\n<b>" + shortName + "</b>" + (takers.Count > 0 ? "\n<size=13><color=#9AA3B5>" + string.Join(", ", takers) + "</color></size>" : "");
                label.color = mine ? Theme.Gold : Theme.Text;
                label.alignment = TextAlignmentOptions.Center;
                Tooltip.Attach(b.GetComponent<Image>(), StarterInfo(s));
            }

            var bottom = Ui.Rect(body, "Bottom");
            bottom.anchorMin = new Vector2(0, 0);
            bottom.anchorMax = new Vector2(1, 0);
            bottom.pivot = new Vector2(0.5f, 0);
            bottom.sizeDelta = new Vector2(0, 80);
            var row = Ui.HRow(bottom, 10, 0, TextAnchor.MiddleRight);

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
                    Tooltip.Attach(start.GetComponent<Image>(), "<b>Waiting for a deck pick</b>\n<color=#C9CED8>" + string.Join(", ", host.Unready.Select(h => h.name)) + "</color>");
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
            return starterInfo[starter] = "<b>" + colours + "</b>" + (cards.Length > 0 ? "\n<color=#C9CED8>" + cards + "</color>" : "");
        }

        // ---- Rewards ----

        /// <summary>After a won fight: gold, then my three card choices (click one, or skip); then who's still choosing.</summary>
        void DrawReward(RunState run)
        {
            var gold = Ui.Text(body, "<size=15><color=#8A93A6><cspace=0.4em>HIDDEN CACHE</cspace></color></size>\n<color=#E8B85A>+" + run.lastGold + " gold</color>", 34, Theme.Text, TextAlignmentOptions.Center);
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
            if (run.room == Encounter.Kinds.Campfire && run.heroes.Any(h => h.ai)) about = "AI allies rest.";

            DrawBanner(run, node, 0.05f, 0.08f, 0.36f, 0.92f);

            var t = Ui.Text(body, title, 50, Theme.Gold, TextAlignmentOptions.BottomLeft);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Anchor(t.rectTransform, 0.41f, 0.74f, 0.98f, 0.88f);
            var a = Ui.Text(body, "<i>" + about + "</i>", 20, Theme.TextDim, TextAlignmentOptions.TopLeft);
            Ui.Anchor(a.rectTransform, 0.41f, 0.64f, 0.95f, 0.73f);

            if (!run.choices.TryGetValue(session.MyHeroId, out var options)) { Waiting(run, 0.41f, 0.3f, 0.95f, 0.6f); return; }
            var choices = Ui.Rect(body, "Choices");
            Ui.Anchor(choices, 0.41f, 0.16f, 0.9f, 0.62f);
            var col = Ui.VCol(choices, 14, 0);
            col.childAlignment = TextAnchor.UpperLeft;
            col.childControlHeight = false;
            col.childForceExpandHeight = false;
            int i = 0;
            foreach (string id in options)
            {
                var b = OptionButton(choices, run, id, -1, 92);
                var label = b.GetComponentInChildren<TextMeshProUGUI>();
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.margin = new Vector4(24, 6, 24, 6);
                ((RectTransform)b.transform).sizeDelta = new Vector2(0, 92);
                Juice.Appear(b.gameObject, 0.96f);
                i++;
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
            var text = EncounterText.For(e, run.heroes.Count, em => CampaignFight.EmblemText(contentRoot, em), run.curse);
            var card = EncounterCard.Build(slot, e, text, w);
            card.anchoredPosition = Vector2.zero;
            var glow = Ui.Panel(slot, "Glow", new Color(0, 0, 0, 0.6f), false);
            glow.sprite = Theme.Soft;
            glow.type = Image.Type.Sliced;
            var grt = glow.rectTransform;
            grt.anchorMin = grt.anchorMax = new Vector2(0.5f, 0.5f);
            grt.sizeDelta = card.sizeDelta + new Vector2(50, 50);
            grt.anchoredPosition = new Vector2(0, -10);
            glow.transform.SetAsFirstSibling();
        }

        void Waiting(RunState run, float x0 = 0, float y0 = 0, float x1 = 1, float y1 = 1)
        {
            var waiting = run.choices.Keys.Select(id => run.Hero(id)?.name).Where(n => n != null).ToList();
            var t = Ui.Text(body, "<color=#E8B85A>Done.</color>\n<size=18><color=#8A93A6>Waiting for " + string.Join(", ", waiting) + "…</color></size>",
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
            bool broke = (id == "well.wish" && run.gold < Rooms.WellPrice) || (id == "gambler.bet" && run.gold < 20) ||
                         (id == "seer.read" && run.foresight == 0 && run.gold < Rooms.SeerPrice) || (id == "heal" && run.gold < Rooms.ShopHealPrice);
            if (broke) about += "  <color=#E5A04D>not enough gold</color>";
            var b = Ui.Button(parent, "<b>" + o.title + "</b>" + (about.Length > 0 ? "\n<size=15><color=#9AA3B5>" + about + "</color></size>" : ""),
                () => session.Choose(id), 20, "Option " + o.title);
            if (id == "leave") Theme.Ghost(b);
            b.interactable = ok;
            Ui.Size(b, width, height);
            return b;
        }

        HoverPreview preview;

        /// <summary>
        /// The shop after a fight: the team's shelf of 24 cards (hover to read one, click to buy), three pieces of
        /// equipment for my hero, and Reroll / Healer / Leave. Gold is the team's.
        /// </summary>
        void DrawShop(RunState run)
        {
            if (preview == null) preview = HoverPreview.Create(root);
            preview.Hide();
            var t = Ui.Text(body, "Shop", 40, Theme.Gold, TextAlignmentOptions.TopLeft);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Anchor(t.rectTransform, 0, 0.9f, 0.5f, 1);
            string won = run.lastGold > 0 ? $"<color=#E8B85A>+{run.lastGold} gold</color>   ·   " : "";
            var a = Ui.Text(body, won + $"Cards {Rooms.ShopCardPrice} gold",
                16, Theme.TextDim, TextAlignmentOptions.BottomLeft);
            Ui.Anchor(a.rectTransform, 0, 0.86f, 0.75f, 0.92f);

            if (!run.choices.TryGetValue(session.MyHeroId, out var options)) { Waiting(run); return; }

            // Cards: 8 × 3 grid on the left.
            var shelf = Ui.Rect(body, "Shelf");
            Ui.Anchor(shelf, 0, 0.14f, 0.74f, 0.85f);
            if (run.shopCards.Count == 0)
            {
                var spin = Ui.Spinner(shelf, 40); // being stocked
                Ui.Anchor(spin, 0.5f, 0.5f, 0.5f, 0.5f);
                spin.sizeDelta = new Vector2(40, 40);
            }
            else
            {
                Canvas.ForceUpdateCanvases();
                var size = shelf.rect.size;
                float cardH = Mathf.Min((size.y - 2 * 10) / 3f, (size.x - 7 * 10) / 8f * 349f / 250f);
                var grid = shelf.gameObject.AddComponent<GridLayoutGroup>();
                grid.cellSize = new Vector2(cardH * 250f / 349f, cardH);
                grid.spacing = new Vector2(10, 10);
                grid.childAlignment = TextAnchor.MiddleCenter;
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; // 8 × 3
                grid.constraintCount = 8;
                bool afford = run.gold >= Rooms.ShopCardPrice;
                foreach (string entry in run.shopCards)
                {
                    bool sold = entry.StartsWith(Rooms.SoldPrefix);
                    string name = sold ? entry.Substring(Rooms.SoldPrefix.Length) : entry;
                    var frame = CardFrame(shelf, name, grid.cellSize.x);
                    var card = CardStateFor(name);
                    var rt = frame.rectTransform;
                    Hover.Attach(frame.gameObject, () => preview.Show(card, rt, null), () => preview.Hide());
                    if (sold)
                    {
                        Ui.GetOrAdd<CanvasGroup>(frame.gameObject).alpha = 0.25f;
                        continue;
                    }
                    if (afford) Ui.Clickable(frame.gameObject, () => { preview.Hide(); session.Buy(name); });
                    else Ui.GetOrAdd<CanvasGroup>(frame.gameObject).alpha = 0.5f;
                }
            }

            // Equipment: a column on the right.
            var gear = Ui.Rect(body, "Equipment");
            Ui.Anchor(gear, 0.76f, 0.14f, 1, 0.85f);
            Ui.VCol(gear, 10, 0);
            var head = Ui.Text(gear, "EQUIPMENT", 14, Theme.TextDim, TextAlignmentOptions.BottomLeft);
            head.characterSpacing = 8;
            Ui.Size(head, -1, 24);
            var me = run.Hero(session.MyHeroId);
            foreach (string entry in run.shopItems)
            {
                bool sold = entry.StartsWith(Rooms.SoldPrefix);
                var item = Items.Find(contentRoot, sold ? entry.Substring(Rooms.SoldPrefix.Length) : entry);
                if (item == null) continue;
                var worn = me == null ? null : Items.Of(me, contentRoot).FirstOrDefault(i => i.slot == item.slot && !item.Stacks);
                string text = $"<b>{item.name}</b>  <size=13><color=#8A93A6>{item.slot}</color></size>\n" +
                              $"<size=14><color=#C9CED8>{item.about}</color></size>" +
                              (worn != null && !sold && worn.name != item.name ? $"\n<size=13><color=#E5A04D>Replaces your {worn.name}</color></size>" : "") +
                              (sold ? "\n<size=14><color=#8A93A6>Sold</color></size>" : $"\n<size=15><color=#E8B85A>{item.price} gold</color></size>");
                string itemName = item.name;
                var b = Ui.Button(gear, text, () => session.BuyItem(itemName), 17, "Item " + item.name);
                var label = b.GetComponentInChildren<TextMeshProUGUI>();
                label.alignment = TextAlignmentOptions.TopLeft;
                label.margin = new Vector4(12, 8, 12, 8);
                b.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.1f, 0.9f);
                b.interactable = !sold && run.gold >= item.price;
                Ui.Size(b, -1, 150, 1);
            }
            if (me != null && me.items.Count > 0)
            {
                var wearing = Ui.Text(gear, "<color=#8A93A6>Wearing:</color> " + string.Join(", ", me.items), 13, Theme.Text, TextAlignmentOptions.TopLeft);
                Ui.Size(wearing, -1, 40);
            }

            // Bottom: reroll, healer, leave.
            var bar = Ui.Rect(body, "Choices");
            Ui.Anchor(bar, 0, 0, 1, 0.12f);
            Ui.HRow(bar, 16, 0, TextAnchor.MiddleCenter);
            foreach (string id in options) OptionButton(bar, run, id, 260, 70);
        }

        /// <summary>
        /// A card picture in a dark frame. Until the picture arrives the frame shows the card as text (name, cost,
        /// type, rules, power/toughness), so a card can be read and bought while Scryfall is still sending pictures.
        /// </summary>
        Image CardFrame(RectTransform parent, string name, float width)
        {
            var frame = Ui.Round(Ui.Panel(parent, "Card " + name, new Color(0.05f, 0.07f, 0.1f, 0.9f)));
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

        /// <summary>Two lists: my deck (click a card: back to the team) and the team's cards (click: into my deck).</summary>
        void DrawDeck(RunState run)
        {
            if (preview == null) preview = HoverPreview.Create(root);
            var me = run.Hero(session.MyHeroId);
            int limit = CampaignRules.DeckLimit(me);
            var t = Ui.Text(body, "Deck", 40, Theme.Gold, TextAlignmentOptions.TopLeft);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Anchor(t.rectTransform, 0, 0.9f, 0.5f, 1);
            var close = Ui.Primary(Ui.Button(body, "DONE", () => { deckOpen = false; Redraw(); }, 20, "Close deck"));
            var crt = (RectTransform)close.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1, 1);
            crt.sizeDelta = new Vector2(160, 52);

            Cards.CardData.Instance.Ensure(me.deck.Concat(run.inventory), null); // rules for the hover preview
            var problems = CampaignRules.DeckProblems(me);
            string count = $"YOUR DECK  <color={(problems.Count > 0 ? "#E5A04D" : "#E8B85A")}>{me.deck.Count}/{(me.deck.Count < CampaignRules.BaseDeckLimit ? CampaignRules.BaseDeckLimit : limit)}</color>";
            deckScroll = CardList(run, 0, 0.49f, count, me.deck, false, deckScroll, true);
            string full = me.deck.Count >= limit && run.inventory.Count > 0 ? "   <color=#8A93A6>deck full</color>" : "";
            teamScroll = CardList(run, 0.51f, 1, $"TEAM CARDS  <color=#8A93A6>{run.inventory.Count}</color>{full}", run.inventory, true,
                teamScroll, me.deck.Count < limit);
        }

        /// <summary>One column of cards grouped by name ("2× Swamp"); returns the scroll position to keep.</summary>
        float CardList(RunState run, float x0, float x1, string title, List<string> cards, bool toDeck, float scrollPos, bool canMove)
        {
            var head = Ui.Text(body, title, 15, Theme.TextDim, TextAlignmentOptions.BottomLeft);
            head.characterSpacing = 6;
            Ui.Anchor(head.rectTransform, x0, 0.8f, x1, 0.85f);
            var content = Ui.ScrollList(body, title, out var scroll);
            Ui.Anchor((RectTransform)content.parent, x0, 0, x1, 0.79f);
            content.parent.GetComponent<Image>().color = new Color(0.03f, 0.04f, 0.06f, 0.6f);
            if (cards.Count == 0)
            {
                var empty = Ui.Text(content, "Empty", 16, Theme.TextDim);
                Ui.Size(empty, -1, 40);
            }
            foreach (var g in cards.GroupBy(c => c).OrderBy(g => g.Key))
            {
                string name = g.Key;
                var row = Ui.Button(content, (g.Count() > 1 ? $"<color=#8A93A6>{g.Count()}×</color> " : "") + name +
                    (canMove ? "  <color=#8A93A6>" + (toDeck ? "← take" : "return →") + "</color>" : ""),
                    () => { preview.Hide(); session.MoveCard(name, toDeck); }, 16, "Card " + name);
                var label = row.GetComponentInChildren<TextMeshProUGUI>();
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.margin = new Vector4(12, 0, 12, 0);
                row.GetComponent<Image>().color = new Color(0.06f, 0.08f, 0.11f, 0.9f);
                row.interactable = canMove;
                Ui.Size(row, -1, 34);
                var card = CardStateFor(name);
                var rt = (RectTransform)row.transform;
                Hover.Attach(row.gameObject, () => preview.ShowAtPointer(card, null), () => preview.Hide());
            }
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = scrollPos;
            float pos = scrollPos;
            scroll.onValueChanged.AddListener(v => { if (toDeck) teamScroll = v.y; else deckScroll = v.y; });
            return pos;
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
            var t = Ui.Text(body, won ? "<color=#E8B85A>Victory</color>" : "<color=#E5484D>Defeat</color>", 76, Theme.Text, TextAlignmentOptions.Center);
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
            var tile = Ui.Round(Ui.Panel(parent, "Stat " + label, new Color(0.05f, 0.07f, 0.1f, 0.85f), false));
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
                var text = EncounterText.For(e, run.heroes.Count, em => CampaignFight.EmblemText(contentRoot, em));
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
                var col = Ui.Round(Ui.Panel(area, "Hero " + h.name, new Color(0.05f, 0.07f, 0.1f, 0.85f), false));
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
        /// The vote: the floor and a one-line rule on top, the hand of encounter cards in the middle (hover one for its
        /// details, click to vote; your vote lifts and glows; everyone's votes show as coloured chips under the cards),
        /// the journey so far along the bottom.
        /// </summary>
        void DrawCrossroads(RunState run)
        {
            if (preview == null) preview = HoverPreview.Create(root);
            var me = run.Hero(session.MyHeroId);
            var problems = me != null ? CampaignRules.DeckProblems(me) : new List<string>();
            bool boss = run.floor >= Balance.Floors;
            var humans = run.heroes.Where(h => !h.ai).ToList();

            var head = Ui.Text(body, "", 42, Theme.Gold, TextAlignmentOptions.Center, "Heading");
            if (Theme.Display != null) head.font = Theme.Display;
            bool fightFloor = !boss && EncounterDeck.IsFightFloor(run, run.floor);
            string floorLine = boss ? "THE LAST FLOOR" : $"FLOOR {run.floor + 1} OF {Balance.Floors}" + (fightFloor ? "  ·  FIGHT FLOOR" : "");
            head.text = $"<size=15><color=#8A93A6><cspace=0.4em>{floorLine}</cspace></color></size>\n" +
                        (boss ? "The boss awaits" : fightFloor ? "Choose your foe" : "Choose your road");
            Ui.Anchor(head.rectTransform, 0, 0.855f, 1, 1);

            string sub = "";
            if (problems.Count > 0) sub = "<color=#E5A04D>" + problems[0] + "</color>";
            else if (humans.Count > 1)
            {
                var pf = CampaignRules.Pathfinder(run);
                if (pf != null) sub = $"Ties go to <color=#E8B85A>{pf.name}</color>";
            }
            if (problems.Count > 0)
            {
                var fix = Ui.Button(body, sub + "  <color=#E8B85A>Fix deck</color>", () => { deckOpen = true; Redraw(); }, 17, "Deck problem");
                Theme.Ghost(fix);
                Ui.Anchor((RectTransform)fix.transform, 0.3f, 0.805f, 0.7f, 0.85f);
            }
            else
            {
                var subtitle = Ui.Text(body, sub, 17, Theme.TextDim, TextAlignmentOptions.Center);
                Ui.Anchor(subtitle.rectTransform, 0.05f, 0.81f, 0.95f, 0.855f);
            }

            DrawJourney(run, 0.0f, 0.1f);

            var area = Ui.Rect(body, "Hand");
            Ui.Anchor(area, 0, 0.155f, 1, 0.8f);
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
                var text = EncounterText.For(e, run.heroes.Count, em => CampaignFight.EmblemText(contentRoot, em), run.curse);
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
                    var tt = Ui.Text(trt, boss ? "READY" : "YOUR VOTE", 13, Theme.Hex("#2A1A05"), TextAlignmentOptions.Center);
                    Ui.Stretch(tt.rectTransform);
                    tt.fontStyle = FontStyles.Bold;
                    tt.characterSpacing = 4;
                }
                var info = EncounterCard.Info(e, text);
                var cardRt = card;
                Hover.Attach(card.gameObject, () => preview.ShowDetails(info, cardRt), () => preview.Hide());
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
                        h.id == session.MyHeroId ? Theme.Hex("#2A1A05") : Color.white, TextAlignmentOptions.Center);
                    Ui.Stretch(initial.rectTransform);
                    initial.fontStyle = FontStyles.Bold;
                    initial.raycastTarget = false;
                    Tooltip.Attach(dot, "<b>" + h.name + "</b>" + (CampaignRules.Pathfinder(run)?.id == h.id && humans.Count > 1 ? "\n<color=#C9CED8>Pathfinder</color>" : ""));
                    Juice.Appear(dot.gameObject, 0.6f);
                }
            }

            // Who we're waiting for (several heroes), or what your vote is.
            if (humans.Count > 1)
            {
                var waiting = humans.Where(h => !run.votes.ContainsKey(h.id)).Select(h => h.id == session.MyHeroId ? "you" : h.name).ToList();
                string line = waiting.Count == 0 ? "" : "Waiting for " + string.Join(", ", waiting);
                var status = Ui.Text(body, line, 16, Theme.TextDim, TextAlignmentOptions.Center);
                Ui.Anchor(status.rectTransform, 0.1f, 0.1f, 0.9f, 0.145f);
            }
        }

        /// <summary>The journey along the bottom: a pip per floor (the kind taken, the floor now, what's left), the boss.</summary>
        void DrawJourney(RunState run, float y0, float y1)
        {
            var bar = Ui.Rect(body, "Journey");
            Ui.Anchor(bar, 0.14f, y0, 0.86f, y1);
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
                var pip = Ui.Panel(bar, "Floor " + (i + 1), taken ? look.frame : now ? Theme.Hex("#3A2C12") : new Color(0.06f, 0.07f, 0.1f, 0.95f));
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
                string tip = taken ? "<b>Floor " + (i + 1) + ": " + EncounterText.For(e, run.heroes.Count).title + "</b>\n<color=#C9CED8>" + EncounterText.KindName(e.kind) + "</color>"
                    : isBoss ? "<b>Boss</b>"
                    : "<b>Floor " + (i + 1) + "</b>\n<color=#C9CED8>" + (fightFloor ? "Fight floor" : "Road") + "</color>";
                Tooltip.Attach(pip, tip);
            }
        }

        /// <summary>The chosen card, big, for a moment after the vote ("The team chose…"); click to skip.</summary>
        RectTransform reveal;
        float revealUntil;

        /// <summary>True while the chosen card is being shown (the host waits before starting a fight).</summary>
        public bool Busy => reveal != null && Time.unscaledTime < revealUntil;

        void ShowReveal(RunState run, Encounter e)
        {
            ClearReveal();
            var scrim = Ui.Panel(root, "Reveal", new Color(0.01f, 0.01f, 0.02f, 0.93f));
            reveal = Ui.Stretch(scrim.rectTransform);
            revealUntil = Time.unscaledTime + 1.7f;
            Ui.Clickable(scrim.gameObject, ClearReveal);
            var text = EncounterText.For(e, run.heroes.Count, em => CampaignFight.EmblemText(contentRoot, em), run.curse);
            int humans = run.heroes.Count(h => !h.ai);
            string lead = e.revealed ? "THE PATH REVEALS" : humans > 1 ? "THE TEAM CHOSE" : "YOU CHOSE";
            var t = Ui.Text(reveal, $"<size=16><color=#8A93A6><cspace=0.4em>{lead}</cspace></color></size>\n{text.title}", 44, Theme.Gold, TextAlignmentOptions.Center);
            if (Theme.Display != null) t.font = Theme.Display;
            Ui.Anchor(t.rectTransform, 0, 0.8f, 1, 0.95f);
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
                age += Time.unscaledDeltaTime;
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
            age += Time.unscaledDeltaTime;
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
            age += Time.unscaledDeltaTime / 0.45f;
            float k = Mathf.Clamp01(age);
            // Ease out with a little overshoot.
            float s = 1 + 0.08f * Mathf.Sin(k * Mathf.PI) * (1 - k) * 3 - 0.3f * Mathf.Pow(1 - k, 3);
            transform.localScale = new Vector3(s, s, 1);
        }
    }
}
