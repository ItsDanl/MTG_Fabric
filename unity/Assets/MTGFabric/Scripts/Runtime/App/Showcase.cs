using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Game;
using MTGFabric.Protocol;
using UnityEngine;
using MTGFabric.UI;

namespace MTGFabric.App
{
    /// <summary>
    /// Developer capture rig (never on for players): with the environment variable MTGFABRIC_SHOWCASE set, the game
    /// skips the menu, starts a test table and plays your seat by itself, a bit like a person would (keeps the hand,
    /// plays a land, casts what it can, attacks, picks the first target). Used to record the table's animations
    /// on a machine with nobody at the keyboard (see tools/capture/README.md).
    ///   MTGFABRIC_SHOWCASE   board file (Forge game-state text, e.g. content/devtests/x.txt), or "game" for a normal game
    ///   MTGFABRIC_DECK       your deck file (default: the first test deck)
    ///   MTGFABRIC_AI_DECK    the opponent's deck file (default: the second test deck)
    ///   MTGFABRIC_SERVER_PORT  connect to a Forge server the rig already started (instead of starting one)
    ///   MTGFABRIC_OFFLINE_STANDARD_RIG=1 only connects to the separate IPv4 loopback Standard proof (explicit port/decks).
    ///   MTGFABRIC_THINK      seconds the autopilot waits before each decision (default 0.9: like a quick player)
    /// </summary>
    public static class Showcase
    {
        public static string Board => Environment.GetEnvironmentVariable("MTGFABRIC_SHOWCASE");
        /// <summary>Only the separately started loopback proof can enable this private capture rig.</summary>
        static string OfflineStandardFlag => Environment.GetEnvironmentVariable("MTGFABRIC_OFFLINE_STANDARD_RIG");
        public static bool Enabled => OfflineStandardFlag == null ? !string.IsNullOrEmpty(Board)
            : TryOfflineStandard(out _, out _);

        static bool TryOfflineStandard(out string mine, out string theirs)
        {
            mine = Environment.GetEnvironmentVariable("MTGFABRIC_DECK");
            theirs = Environment.GetEnvironmentVariable("MTGFABRIC_AI_DECK");
            return OfflineStandardFlag == "1"
                && int.TryParse(Environment.GetEnvironmentVariable("MTGFABRIC_SERVER_PORT"),
                    System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int port)
                && port >= 1 && port <= 65535 && IsLocalList(mine) && IsLocalList(theirs);
        }

        static bool IsLocalList(string path) => !string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path)
            && !path.StartsWith(@"\\", StringComparison.Ordinal) // no UNC or device paths in the fixture
            && !path.StartsWith("//", StringComparison.Ordinal)
            && string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase)
            && File.Exists(path);

        /// <summary>MTGFABRIC_SERVER_PORT: Forge is already running on this port (the rig started it); 0 = start it as usual.</summary>
        public static int Port => int.TryParse(Environment.GetEnvironmentVariable("MTGFABRIC_SERVER_PORT"), out int p) ? p : 0;

        /// <summary>The test table this run starts with, or null to show the menu as usual.</summary>
        public static Engine.GameSetup Setup(string root)
        {
            if (OfflineStandardFlag != null)
            {
                // FabricApp connects externally only when Port > 0 and always uses literal 127.0.0.1.
                // With a malformed flag or missing files, do not fall back to starting Commander.
                if (!TryOfflineStandard(out string playerDeck, out string aiDeck)) return null;
                return new Engine.GameSetup
                {
                    mode = "Standard",
                    seats = new List<Engine.GameSetup.Seat>
                    {
                        new Engine.GameSetup.Seat { deck = playerDeck, human = true },
                        new Engine.GameSetup.Seat { deck = aiDeck },
                    },
                };
            }
            if (!Enabled) return null;
            string decks = Path.Combine(root, "bridge", "test-decks");
            string mine = Environment.GetEnvironmentVariable("MTGFABRIC_DECK");
            string theirs = Environment.GetEnvironmentVariable("MTGFABRIC_AI_DECK");
            if (string.IsNullOrEmpty(mine)) mine = Path.Combine(decks, "green-omnath.txt");
            if (string.IsNullOrEmpty(theirs)) theirs = Path.Combine(decks, "eldrazi-kozilek.txt");
            string board = Board == "game" ? null : Board;
            return Engine.GameSetup.TestTable(mine, theirs, board);
        }
    }

    /// <summary>Plays the local seat through the same actions the table's buttons send (see <see cref="Showcase"/>).</summary>
    public sealed class Autopilot
    {
        readonly GameSession session;
        readonly float think;
        object decidedFor;           // the prompt/request object already answered
        float changedAt;
        object lastPrompt, lastRequest, lastSelection;
        readonly HashSet<string> tried = new HashSet<string>();
        int landTurn = -1;
        int nudges;
        static readonly bool Float = Environment.GetEnvironmentVariable("MTGFABRIC_FLOAT") == "1";

        public Autopilot(GameSession session)
        {
            this.session = session;
            float.TryParse(Environment.GetEnvironmentVariable("MTGFABRIC_THINK") ?? "",
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out think);
            if (think <= 0) think = 0.9f;
        }

        // Rig only: MTGFABRIC_DETAILS=<card name> opens that card's details window once, from round 2 on, as a
        // right-click would (the rig can't reliably right-click under Wine).
        static readonly string DetailsOf = Environment.GetEnvironmentVariable("MTGFABRIC_DETAILS")?.Replace('_', ' '); // _ for spaces
        bool detailsShown;

        public void Tick()
        {
            if (session.GameOver != null) return;
            float now = Anim.Now;
            if (DetailsOf != null && !detailsShown && session.State?.turn >= 2)
            {
                var card = session.State.players.SelectMany(p => p.battlefield).FirstOrDefault(c => c.name == DetailsOf);
                if (card != null) { detailsShown = true; UI.CardWidget.RequestDetails(card); }
            }
            if (!ReferenceEquals(session.Prompt, lastPrompt) || !ReferenceEquals(session.PendingRequest, lastRequest)
                || !ReferenceEquals(session.Selection, lastSelection))
            {
                lastPrompt = session.Prompt;
                lastRequest = session.PendingRequest;
                lastSelection = session.Selection;
                changedAt = now;
                nudges = 0;
            }
            if (now - changedAt < think) return;
            var request = session.PendingRequest;
            if (request != null)
            {
                if (ReferenceEquals(decidedFor, request)) return;
                decidedFor = request;
                Answer(request);
                return;
            }
            if (session.Prompt == null || session.Prompt.playerId >= 0 && !session.MyPlayerIds.Contains(session.Prompt.playerId)) return;
            object key = session.Selection; // a new selection message comes with every new input
            if (ReferenceEquals(decidedFor, key))
            {
                // Nothing came back: nudge with OK (or Cancel) a few times, like a player pressing Space.
                if (now - changedAt > think + 3f && nudges < 3)
                {
                    nudges++;
                    changedAt = now;
                    if (session.Buttons.ok.enabled) session.PressOk();
                    else if (session.Buttons.cancel.enabled) session.PressCancel();
                }
                return;
            }
            decidedFor = key;
            Decide();
        }

        bool MyMain()
        {
            var s = session.State;
            if (s == null) return false;
            return session.MyPlayerIds.Contains(s.activePlayerId) && (s.phase == "MAIN1" || s.phase == "MAIN2") && session.State.stack.Count == 0;
        }

        void Decide()
        {
            var s = session.State ?? new StateMessage();
            var sel = session.Selection;
            string text = (session.Prompt?.message ?? "").ToLowerInvariant();
            string ok = (session.Buttons.ok.label ?? "").ToLowerInvariant();
            if (text.Contains("mulligan") || ok.Contains("keep")) { session.PressOk(); return; }
            if (text.Contains("declare attackers") || text.Contains("to attack"))
            {
                var me = session.Me;
                bool any = me != null && me.battlefield.Any(c => c.power != null && !c.tapped && !c.summoningSick);
                if (any && !tried.Contains("attack" + s.turn)) { tried.Add("attack" + s.turn); session.AlphaStrike(); decidedFor = null; return; }
                session.PressOk();
                return;
            }
            if (text.Contains("declare blockers"))
            {
                // Block the biggest attacker with the first untapped creature once per turn, so blocks get filmed too.
                var me = session.Me;
                if (me != null && !tried.Contains("block" + s.turn) && s.combat.Count > 0)
                {
                    var blocker = me.battlefield.FirstOrDefault(c => c.power != null && !c.tapped && sel.selectableCardIds.Contains(c.id));
                    var attacker = s.combat.FirstOrDefault(a => a.blockerIds.Count == 0);
                    if (blocker != null && attacker != null)
                    {
                        tried.Add("block" + s.turn);
                        session.ClickCard(attacker.attackerId);
                        session.ClickCard(blocker.id);
                        decidedFor = null;
                        return;
                    }
                }
                session.PressOk();
                return;
            }
            if (ok == "auto" || text.StartsWith("pay ") || text.Contains("pay the mana"))
            {
                // (Unambiguous floating mana is spent by the table itself before this: see FloatingMana.Pick.)
                session.PressOk();
                return;
            }
            var cards = sel.selectableCardIds.Where(id => !sel.chosenIds.Contains(id)).ToList();
            var players = sel.selectablePlayerIds;
            if (sel.min > 0 || (cards.Count > 0 || players.Count > 0) && !MyMain())
            {
                int chosen = sel.chosenIds.Count + sel.chosenPlayerIds.Count;
                if (chosen >= sel.min && session.Buttons.ok.enabled && (chosen > 0 || sel.min == 0)) { session.PressOk(); return; }
                // Targets: an opponent's creature first (so removal hits something), then an opponent, then anything.
                var me = session.Me;
                var theirCard = cards.FirstOrDefault(id => me == null || !me.battlefield.Any(c => c.id == id) && !me.hand.Any(c => c.id == id));
                var opponent = players.Where(p => !session.MyPlayerIds.Contains(p)).DefaultIfEmpty(players.FirstOrDefault()).First();
                if (theirCard != 0 && cards.Contains(theirCard)) { session.ClickCard(theirCard); return; }
                if (players.Count > 0) { session.ClickPlayer(opponent); return; }
                if (cards.Count > 0) { session.ClickCard(cards[0]); return; }
            }
            if (MyMain())
            {
                var me = session.Me;
                var hand = new HashSet<int>(me.hand.Select(c => c.id));
                var options = sel.actionableCardIds.Where(id => hand.Contains(id) && !tried.Contains(s.turn + ":" + id)).Distinct().ToList();
                var lands = options.Where(id => (session.FindCard(id)?.typeLine ?? "").Contains("Land")).ToList();
                var spells = options.Except(lands).ToList();
                int pick = 0;
                if (lands.Count > 0 && landTurn != s.turn) { pick = lands[0]; landTurn = s.turn; }
                else if (spells.Count > 0 && Float && !tried.Contains("float" + s.turn))
                {
                    // Float mana first (tap a land with priority), then cast: the pool must pay for it.
                    tried.Add("float" + s.turn);
                    var land = me.battlefield.FirstOrDefault(c => !c.tapped && (c.typeLine ?? "").Contains("Land"));
                    if (land != null) { session.ClickCard(land.id); decidedFor = null; return; }
                    pick = spells[0];
                }
                else if (spells.Count > 0) pick = spells[0];
                if (pick != 0) { tried.Add(s.turn + ":" + pick); if (UI.TableScreen.PlayFromHand != null) UI.TableScreen.PlayFromHand(pick); else session.ClickCard(pick); return; }
            }
            if (session.Buttons.ok.enabled) session.PressOk();
            else if (session.Buttons.cancel.enabled) session.PressCancel();
        }

        void Answer(RequestMessage r)
        {
            string reply;
            switch (r.kind)
            {
                case "confirm":
                case "option":
                    reply = ProtocolParser.ReplyIndex(r.requestId, r.@default);
                    break;
                case "order":
                    reply = ProtocolParser.ReplyIndices(r.requestId, Enumerable.Range(0, r.options.Count));
                    break;
                case "chooseAbility" when r.options.Any(o => (o.label ?? "").Contains("Warp")):
                    // The showcase films warp: prefer a warp cast when Forge offers one.
                    reply = ProtocolParser.ReplyIndices(r.requestId, new[] { r.options.FindIndex(o => (o.label ?? "").Contains("Warp")) });
                    break;
                case "choose":
                case "chooseEntity":
                case "chooseAbility":
                    int n = Math.Max(r.min, 0);
                    if (r.kind == "chooseAbility" || r.kind == "chooseEntity" && n == 0 && r.max >= 1) n = 1;
                    n = Math.Min(n, r.options.Count);
                    reply = ProtocolParser.ReplyIndices(r.requestId, Enumerable.Range(0, n));
                    break;
                case "number":
                case "text":
                    reply = ProtocolParser.ReplyValue(r.requestId, string.IsNullOrEmpty(r.initial) ? "0" : r.initial);
                    break;
                default:
                    reply = ProtocolParser.ReplyDefault(r.requestId);
                    break;
            }
            session.Reply(reply);
        }
    }
}
