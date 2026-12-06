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

        public CampaignScreen(Transform canvas, ICampaignSession session, string contentRoot, Func<string> inviteCode, Action leave)
        {
            this.session = session;
            this.contentRoot = contentRoot;
            this.inviteCode = inviteCode;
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
            Tooltip.Attach(back.GetComponent<Image>(), "<b>Leave</b>" + (session.IsHost ? "\n<color=#C9CED8>The run is saved; resume it from the menu.</color>" : ""));

            heroBar = Ui.Rect(root, "Heroes");
            heroBar.anchorMin = new Vector2(0, 1);
            heroBar.anchorMax = new Vector2(1, 1);
            heroBar.pivot = new Vector2(0.5f, 1);
            heroBar.sizeDelta = new Vector2(-180, 64);
            heroBar.anchoredPosition = new Vector2(0, -12);
            Ui.HRow(heroBar, 12, 0, TextAnchor.MiddleCenter);

            body = Ui.Rect(root, "Body");
            Ui.Stretch(body, 40, 30, 40, 96);
            session.Changed += Redraw;
            Redraw();
        }

        public void Hide() => root.gameObject.SetActive(false);

        public void Show()
        {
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
            if (session.IsHost && inviteCode() != shownInvite) Redraw();
        }

        void Redraw()
        {
            var run = session.Run;
            DrawHeroes(run);
            Ui.Clear(body);
            if (session.Problem != null) { Centre(session.Problem, Theme.TextDim, 24); return; }
            switch (run.status)
            {
                case RunState.Status.Lobby: DrawLobby(run); break;
                case RunState.Status.Reward: DrawReward(run); break;
                case RunState.Status.Won: Centre("<size=64><color=#E8B85A>Victory</color></size>", Theme.Text, 24); break;
                case RunState.Status.Lost: Centre("<size=64><color=#E5484D>Defeat</color></size>", Theme.Text, 24); break;
                default: DrawMap(run); break;
            }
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
                var deck = Ui.Text(pill.transform, DeckFile.ShortName(h.starterDeck), 14, Theme.TextDim, TextAlignmentOptions.BottomLeft);
                Ui.Stretch(deck.rectTransform, 14, 6, 70, 26);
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
                Tooltip.Attach(label, "<b>AI allies</b>\n<color=#C9CED8>Computer heroes on your team, filling empty seats (up to 4 heroes).</color>");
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
            var gold = Ui.Text(body, "<color=#E8B85A>+" + run.lastGold + "</color> gold", 28, Theme.Text, TextAlignmentOptions.Center);
            Ui.Anchor(gold.rectTransform, 0, 0.86f, 1, 0.96f);
            if (Theme.Display != null) gold.font = Theme.Display;

            if (!run.rewards.TryGetValue(session.MyHeroId, out var options))
            {
                var waiting = run.rewards.Keys.Select(id => run.Hero(id)?.name).Where(n => n != null).ToList();
                Centre("<size=20><color=#8A93A6>" + string.Join(", ", waiting) + "</color></size>", Theme.TextDim, 20);
                return;
            }
            if (options.Count == 0) { Ui.Spinner(body, 48); return; } // choices still being found

            var row = Ui.Rect(body, "Choices");
            Ui.Anchor(row, 0.1f, 0.2f, 0.9f, 0.82f);
            var h = Ui.HRow(row, 40, 0, TextAnchor.MiddleCenter);
            h.childControlHeight = false;
            foreach (string card in options)
            {
                string name = card;
                var frame = Ui.Round(Ui.Panel(row, "Choice " + name, new Color(0.05f, 0.07f, 0.1f, 0.9f)));
                Ui.Size(frame, 250, 349);
                frame.rectTransform.sizeDelta = new Vector2(250, 349);
                var art = new GameObject("Card", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                art.transform.SetParent(frame.transform, false);
                Ui.Stretch(art.rectTransform, 4, 4, 4, 4);
                art.color = new Color(1, 1, 1, 0);
                var label = Ui.Text(frame.transform, name, 18, Theme.Text, TextAlignmentOptions.Center);
                Ui.Stretch(label.rectTransform, 10, 10, 10, 10);
                Cards.CardImages.Instance.Get(name, null, tex =>
                {
                    if (art == null) return;
                    art.texture = tex;
                    art.color = Color.white;
                    label.enabled = false;
                });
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

        // ---- Map ----

        static readonly Dictionary<string, (string glyph, string title, string about)> Kinds = new Dictionary<string, (string, string, string)>
        {
            [MapNode.Kinds.Battle] = (Icons.CrossedSwords, "Battle", null),
            [MapNode.Kinds.Elite] = (Icons.Skull, "Elite", "A stronger enemy with a gimmick. Better rewards."),
            [MapNode.Kinds.Boss] = (Icons.Crown, "Boss", "The end of the act."),
            [MapNode.Kinds.Treasure] = (Icons.Shield, "Treasure", "Equipment or a relic."),
            [MapNode.Kinds.Campfire] = (Icons.Sun, "Campfire", "Heal, or remove a card from a deck."),
            [MapNode.Kinds.Shop] = (Icons.Scroll, "Shop", "Cards, healing and items for gold."),
            [MapNode.Kinds.Event] = (null, "Event", "Something unexpected."),
        };

        void DrawMap(RunState run)
        {
            var area = Ui.Rect(body, "Map");
            Ui.Stretch(area, 120, 10, 120, 10);
            Canvas.ForceUpdateCanvases();
            var rect = area.rect;
            var byRow = run.map.nodes.GroupBy(n => n.row).ToDictionary(gr => gr.Key, gr => gr.Count());
            Vector2 Pos(MapNode n)
            {
                // Same spread as MapGenerator (which links each node to its nearest neighbours by this position),
                // pulled in from the edges so narrow rows don't sit at the far sides.
                int count = byRow[n.row];
                float x = count <= 1 ? 0.5f : Mathf.Lerp(0.12f, 0.88f, (float)n.col / (count - 1));
                float y = run.map.rows <= 1 ? 0.5f : (float)n.row / (run.map.rows - 1);
                return new Vector2(Mathf.Lerp(rect.xMin + 40, rect.xMax - 40, x), Mathf.Lerp(rect.yMin + 30, rect.yMax - 30, y));
            }
            var reachable = new HashSet<int>(run.status == RunState.Status.Map ? run.NextNodes.Select(n => n.id) : Enumerable.Empty<int>());

            // Paths first (under the nodes): bright where the team can go next, faint elsewhere.
            foreach (var n in run.map.nodes)
                foreach (int next in n.next)
                {
                    var to = run.map.Node(next);
                    bool lit = (n.id == run.position && reachable.Contains(next)) || (n.visited && to.visited);
                    Line(area, Pos(n), Pos(to), lit ? new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.85f) : new Color(1, 1, 1, 0.12f), lit ? 4 : 2);
                }

            foreach (var n in run.map.nodes)
            {
                var node = n;
                var info = Kinds.TryGetValue(n.kind, out var k) ? k : (null, n.kind, null);
                bool here = n.id == run.position, can = reachable.Contains(n.id);
                float size = n.kind == MapNode.Kinds.Boss ? 92 : can || here ? 58 : 48;
                var circle = Ui.Panel(area, "Node " + n.id, here ? new Color(0.36f, 0.27f, 0.1f, 1) : n.visited ? new Color(0.16f, 0.14f, 0.1f, 0.95f) : new Color(0.05f, 0.07f, 0.1f, 0.95f));
                circle.sprite = Theme.Circle;
                var rt = circle.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = Pos(n);
                var edge = circle.gameObject.AddComponent<Outline>();
                edge.effectColor = here || can ? Theme.Gold : new Color(1, 1, 1, n.visited ? 0.15f : 0.3f);
                edge.effectDistance = new Vector2(2, -2);
                string glyph = info.glyph != null ? Icons.Game(info.glyph) : "?";
                var t = Ui.Text(rt, glyph, size * 0.48f, can || here ? Theme.Gold : n.visited ? Theme.TextDim : Theme.Text, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform);
                t.raycastTarget = false;
                if (can)
                {
                    Ui.Clickable(circle.gameObject, () => session.Vote(node.id));
                    Juice.Appear(circle.gameObject, 0.9f);
                }
                Tooltip.Attach(circle, "<b>" + info.title + "</b>" + (info.about != null ? "\n<color=#C9CED8>" + info.about + "</color>" : ""));

                // Votes: each hero's initial around the node they picked.
                var voters = run.votes.Where(v => v.Value == n.id).Select(v => run.Hero(v.Key)).Where(h => h != null).ToList();
                for (int i = 0; i < voters.Count; i++)
                {
                    bool mine = voters[i].id == session.MyHeroId;
                    var dot = Ui.Panel(rt, "Vote", mine ? Theme.Gold : Theme.Steel, false);
                    dot.sprite = Theme.Circle;
                    dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    dot.rectTransform.sizeDelta = new Vector2(24, 24);
                    float angle = Mathf.PI * (0.25f + 0.5f * i);
                    dot.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (size * 0.5f + 8);
                    var initial = Ui.Text(dot.transform, voters[i].name.Substring(0, 1).ToUpperInvariant(), 14, mine ? Color.black : Color.white, TextAlignmentOptions.Center);
                    Ui.Stretch(initial.rectTransform);
                    initial.fontStyle = FontStyles.Bold;
                }
            }
        }

        /// <summary>A straight line between two points (a thin rotated image).</summary>
        static void Line(RectTransform parent, Vector2 a, Vector2 b, Color color, float width)
        {
            var img = Ui.Panel(parent, "Path", color, false);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0, 0.5f);
            rt.anchoredPosition = a;
            rt.sizeDelta = new Vector2(Vector2.Distance(a, b), width);
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
        }
    }
}
