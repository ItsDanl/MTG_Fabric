using System;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Engine;
using MTGFabric.Protocol;

namespace MTGFabric.Game
{
    /// <summary>
    /// The client-side picture of one game, built ONLY from what Forge sends.
    ///
    /// Forge is the authority: nothing here changes because the player clicked something. A click sends an action;
    /// the board changes when Forge answers with new state/prompt/selection messages. The UI reads this object
    /// and listens to <see cref="Changed"/>; it never edits it.
    ///
    /// Call <see cref="Pump"/> once per frame on the main thread.
    /// </summary>
    public sealed class GameSession
    {
        ForgeConnection connection;

        // A paint-only local slot. It is never part of a Forge command, snapshot or rejoin ticket.
        [Newtonsoft.Json.JsonIgnore] internal CommanderDeckBackdrop.Mat? LocalDeckBackdrop;
        [Newtonsoft.Json.JsonIgnore] internal string LocalHostDeckSlot;
        [Newtonsoft.Json.JsonIgnore] internal string LocalDeckSleeve { get; private set; }
        [Newtonsoft.Json.JsonIgnore] internal CommanderDeckBackdrop.FileRevision LocalHostSleeveRevision;
        bool localSleeveLaunchDependent;
        internal void DiscardUnconfirmedLaunchSleeve()
        {
            LocalHostSleeveRevision = null;
            if (!localSleeveLaunchDependent) return;
            localLobbyBackdrop?.DiscardLaunchSleeve();
            BindDeckSleeve(null, 0);
        }
        int localSleeveSeat;
        int? localSleeveOwner;
        string localSleeveGame;
        bool appliedHelloOnConnection;
        bool cosmeticViewAfterHello, cosmeticBoardAfterView;
        // Game namespace for the exact board currently retained, not an owner or a lobby seat.
        string cosmeticBoardGameId;
        [Newtonsoft.Json.JsonIgnore] internal Func<PublicSeatCosmetics> VerifiedJoinAppearance;
        internal PublicSeatCosmetics OtherSeatCosmetics(PlayerState player) =>
            PublicSeatCosmetics.ForOtherSeat(State, MyPlayerIds, player, IsConnected && appliedOpenViewOnConnection &&
                appliedHelloOnConnection && cosmeticBoardAfterView && Hello?.seatCosmeticsV1 == true &&
                !string.IsNullOrEmpty(cosmeticBoardGameId) && cosmeticBoardGameId == Hello.gameId && GameOver == null);
        CommanderDeckBackdrop.LobbyChoice localLobbyBackdrop;

        internal void ClearLocalLobbyBackdrop()
        {
            LocalDeckBackdrop = null;
            BindDeckSleeve(null, 0);
            localLobbyBackdrop?.Clear();
        }

        internal void QueueLocalLobbyBackdrop(LobbyMessage current, string name, CommanderDeckBackdrop.Mat? choice,
            bool sent, double queuedAt, bool sameHostSlot, string sleeve = null, bool sameHostRevision = true)
        {
            ClearLocalLobbyBackdrop();
            if (sent && State == null && ReferenceEquals(current, Lobby))
            {
                LocalDeckBackdrop = (localLobbyBackdrop ??= new CommanderDeckBackdrop.LobbyChoice())
                    .Queue(current, name, choice, sent, queuedAt, sameHostSlot, sleeve, sameHostRevision);
                BindDeckSleeve(localLobbyBackdrop.AcceptedSleeve, current?.you ?? 0, launchDependent: true);
            }
        }

        // A local file slot was proved by setup/lobby, not inferred from a name on the board.
        // Only this game's first proven owned player may show that pin, even across reconnects.
        internal void BindDeckSleeve(string pin, int seat, bool launchDependent = false)
        {
            localSleeveLaunchDependent = launchDependent;
            LocalDeckSleeve = seat > 0 && CommanderSleeveChoice.IsKnown(pin)
                ? pin : null;
            localSleeveSeat = seat;
            localSleeveOwner = null;
            localSleeveGame = LocalDeckSleeve != null ? Hello?.gameId : null;
        }

        internal void ObserveLocalView(OpenViewMessage ov)
        {
            MyPlayerIds.Clear();
            foreach (int id in ov.myPlayerIds) MyPlayerIds.Add(id);
            appliedOpenViewOnConnection = true;
            if (LocalDeckSleeve == null || localSleeveOwner.HasValue || !appliedHelloOnConnection ||
                Hello.seat != localSleeveSeat || string.IsNullOrWhiteSpace(localSleeveGame) ||
                Hello.gameId != localSleeveGame || MyPlayerIds.Count != 1) return;
            foreach (int owned in MyPlayerIds) if (owned >= 0) localSleeveOwner = owned;
        }

        internal string ResolveLocalLibrarySleeve(int owner, string profile)
        {
            if (!CommanderSleeveChoice.Applies(Hello, State, MyPlayerIds, owner,
                HasLivePublicSeatView, GameOver != null)) return CommanderSleeveChoice.Compass;
            if (LocalDeckSleeve == null)
                return CommanderSleeveChoice.IsKnown(profile) ? profile : CommanderSleeveChoice.Compass;
            return appliedHelloOnConnection && Hello.seat == localSleeveSeat &&
                !string.IsNullOrWhiteSpace(localSleeveGame) && Hello.gameId == localSleeveGame && localSleeveOwner == owner
                ? LocalDeckSleeve : CommanderSleeveChoice.Compass;
        }

        public HelloMessage Hello { get; private set; }
        /// <summary>Keyword → Forge's reminder text, for explaining keywords on hover.</summary>
        public Dictionary<string, string> Glossary { get; private set; } = new Dictionary<string, string>();
        /// <summary>Forge's label and colour per counter name.</summary>
        public Dictionary<string, CounterInfo> CounterStyles { get; private set; } = new Dictionary<string, CounterInfo>();
        /// <summary>Sent right after hello when set: {"type":"join","name","code","deckText"} (online games).</summary>
        public Newtonsoft.Json.Linq.JObject JoinMessage;
        public StateMessage State { get; private set; }
        public PromptMessage Prompt { get; private set; }
        public ButtonsMessage Buttons { get; private set; } = new ButtonsMessage();
        public SelectionMessage Selection { get; private set; } = new SelectionMessage();
        /// <summary>The question Forge is waiting on (null = none). Forge blocks until we reply.</summary>
        public RequestMessage PendingRequest { get; private set; }
        public GameOverMessage GameOver { get; private set; }
        public HashSet<int> MyPlayerIds { get; } = new HashSet<int>();
        /// <summary>Set when something makes the game unplayable (wrong protocol version, lost connection).</summary>
        public string FatalError { get; private set; }

        /// <summary>Recent prompts, popups and errors, newest last (shown as the history rail).</summary>
        public List<HistoryEntry> History { get; } = new List<HistoryEntry>();
        /// <summary>Changes on every new entry (the count stops changing once the history is full).</summary>
        public int HistoryVersion { get; private set; }
        readonly HashSet<int> seenStackIds = new HashSet<int>();
        readonly Dictionary<int, string> outcomes = new Dictionary<int, string>();
        readonly Dictionary<int, StackItemState> recentStack = new Dictionary<int, StackItemState>();
        public string Outcome(int id) => outcomes.TryGetValue(id, out var value) ? value : null;
        public StackItemState StackItem(int id) => recentStack.TryGetValue(id, out var item) ? item : null;
        const int MaxHistory = 200;

        /// <summary>Raised on the main thread after one or more messages were applied in a frame.</summary>
        public event Action Changed;

        /// <summary>Counts what Forge says about its question (prompt, buttons, a request). An answer is only
        /// "answered" once this moves: a state or highlight update alone doesn't say the old buttons are over.</summary>
        public int QuestionVersion { get; private set; }
        /// <summary>Popups that should be shown to the player (message / error), main thread.</summary>
        public event Action<NoticeMessage> Notice;
        /// <summary>A player sent an emote (player id, emote key); not raised while emotes are muted.</summary>
        public event Action<int, string> Emote;
        /// <summary>A coin flip or dice roll to show (see <see cref="FxMessage"/>).</summary>
        public event Action<FxMessage> Fx;
        public bool MuteEmotes { get; set; }
        /// <summary>Forge rejected a click (flashIncorrectAction).</summary>
        public event Action IncorrectAction;
        /// <summary>Forge wants the player's attention (it's their priority).</summary>
        public event Action AlertUser;
        /// <summary>Connection diagnostics and message summaries only, never a raw protocol trace.</summary>
        public event Action<string> Log;
        /// <summary>A new line of Forge's game log (not on an undo reset): lands played, cards dying, damage...</summary>
        public event Action<HistoryEntry> GameLogAdded;
        /// <summary>Test table: the board Forge saved (game-state text).</summary>
        public event Action<string> DevBoard;

        public GameSession(ForgeConnection connection)
            : this(connection, Preferences.Yields, Preferences.AutoPass, Preferences.PassAfterCast) { }

        // Lets deterministic queue tests exercise the real Pump without reading a Unity profile.
        internal GameSession(ForgeConnection connection, YieldOptions yields, bool autoPass, bool passAfterCast)
        {
            this.connection = connection;
            Yields = yields;
            AutoPass = autoPass;
            PassAfterCast = passAfterCast;
        }

        public bool IsConnected => connection.Status == ConnectionStatus.Connected && FatalError == null;

        // Presentation may keep drawing the last board during rejoin, but a personalized
        // local-seat ornament needs ownership and a board applied from the current connection.
        bool appliedOpenViewOnConnection, appliedBoardOnConnection;
        [Newtonsoft.Json.JsonIgnore]
        internal bool HasLivePublicSeatView => IsConnected && appliedOpenViewOnConnection && appliedBoardOnConnection;

        // Paint-only: the old State and Selection remain available while rejoining, but new attachment
        // hints must wait until this connection has applied both. Does not change replay or pacing.
        TableHighlightFreshness tableHighlightFreshness;
        internal bool HasFreshBoardHighlights => tableHighlightFreshness.IsReady(IsConnected);

        /// <summary>The connection dropped during the game, and the server gave this seat a token to come back with.</summary>
        /// <summary>Messages received but not applied yet (the table is pacing them).</summary>
        public bool HasUnread => !connection.Incoming.IsEmpty;
        public bool CanRejoin => connection.Status == ConnectionStatus.Closed && GameOver == null && Hello?.token != null;

        /// <summary>The message that takes this seat back on a new connection.</summary>
        public string RejoinMessage => new Newtonsoft.Json.Linq.JObject
        {
            ["type"] = "rejoin", ["seat"] = Hello.seat, ["token"] = Hello.token,
        }.ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>Continues the same game on a new connection; the server re-sends the board and open questions.</summary>
        public void Reconnect(ForgeConnection newConnection)
        {
            connection.Dispose();
            connection = newConnection;
            appliedHelloOnConnection = cosmeticViewAfterHello = cosmeticBoardAfterView = false;
            appliedOpenViewOnConnection = appliedBoardOnConnection = false;
            tableHighlightFreshness.Reset();
            FatalError = null;
            AddHistory("[connection] reconnected");
        }

        public PlayerState Me => State?.players.FirstOrDefault(p => MyPlayerIds.Contains(p.id));
        /// <summary>Every other player, opponents and allies.</summary>
        public IEnumerable<PlayerState> Others => State == null ? Enumerable.Empty<PlayerState>() : State.players.Where(p => !MyPlayerIds.Contains(p.id));
        public IEnumerable<PlayerState> Opponents => Others.Where(IsOpponent);
        public IEnumerable<PlayerState> Allies => Others.Where(p => !IsOpponent(p));
        /// <summary>Without team data (older server), everyone else counts as an opponent.</summary>
        public bool IsOpponent(PlayerState p) => Me == null || Me.opponentIds.Count == 0 || Me.opponentIds.Contains(p.id);

        /// <summary>The table's pacing (see <see cref="Pump"/>); null = apply everything at once.</summary>
        public IPacing Pace;
        float holdUntil;
        ServerMessage leadPlayedFor;

        /// <summary>Drains everything the network thread received. Main thread only.</summary>
        public void Pump()
        {
            bool changed = false;
            while (connection.Diagnostics.TryDequeue(out string diag))
            {
                AddHistory("[connection] " + diag);
                Log?.Invoke(diag);
                changed = true;
            }
            // Pacing: the table can hold the next game state for a moment so a big moment reads (attackers swinging
            // in, combat damage landing) instead of everything arriving in one frame. Holds never drop a message.
            // Only what changes the board waits (states, the game's end, coin/dice/stack effects): a question for
            // the player (prompt, buttons, playable cards, a choice) belongs to the state already on screen, so it is
            // shown at once, also during a hold. Questions used to queue behind every hold and animation pause, so a
            // click could take seconds to get its answer on screen.
            float now = Pace != null ? MTGFabric.UI.Anim.Now : 0;
            Latency.Seen(connection.Incoming, MTGFabric.UI.Anim.Now);
            bool appliedState = false;
            while (connection.Incoming.TryPeek(out ServerMessage next))
            {
                if (Paced(next))
                {
                    // One game state per frame: each one is drawn (and animated) before the next is applied. Applying
                    // a burst at once skipped states, e.g. your spell on the stack when the opponent passed at once.
                    // A hold keeps the next board change off the screen while a moment is read. A state that moves
                    // nothing (only the phase, priority or highlights change, e.g. your main phase after the draw)
                    // can't disturb that moment, so it isn't held: your next decision comes with it.
                    if (appliedState || now < holdUntil && !(Pace != null && next is StateMessage calm && State != null && Pace.Quiet(State, calm))) break;
                    // The same board again (an older server sends the state before every question): nothing to show.
                    if (next is StateMessage same && State != null && same.Line != null && same.Line == State.Line)
                    {
                        connection.Incoming.TryDequeue(out _);
                        Latency.Skipped();
                        // An identical replay is still a fresh receipt after hello/view for the same
                        // game. Leave actual game state, pacing and UI events for the board unchanged.
                        if (!cosmeticBoardAfterView && cosmeticViewAfterHello && appliedOpenViewOnConnection &&
                            PublicSeatCosmetics.CanReuseVerifiedBoard(cosmeticBoardGameId, Hello, State.Line, same.Line))
                        {
                            cosmeticBoardAfterView = true;
                            changed = true;
                        }
                        continue;
                    }
                    if (next is StateMessage upcoming && Pace != null && !ReferenceEquals(next, leadPlayedFor))
                    {
                        float lead = Pace.Before(State, upcoming);
                        leadPlayedFor = next;
                        if (lead > 0) { holdUntil = now + lead; Latency.Lead += lead; Latency.LeadCount++; break; } // the screen plays its wind-up first
                    }
                }
                if (next is StateMessage presenting && Pace is IStateVisualBoundary visual &&
                    visual.YieldBeforeApplying(presenting)) break;
                if (!connection.Incoming.TryDequeue(out ServerMessage msg)) break;
                var before = State;
                if (msg != null) Latency.Applied(msg);
                Apply(msg);
                changed = true;
                if (msg is StateMessage applied)
                {
                    appliedState = true;
                    float hold = Pace != null ? Pace.After(before, applied) : 0;
                    // (Max: a quiet state applied during a hold must not cut that hold short.)
                    if (hold > 0) { holdUntil = Math.Max(holdUntil, now + hold); Latency.Hold += hold; Latency.HoldCount++; }
                }
                else if (msg != null && Paced(msg)) break;
            }
            // A closed socket is only a lost connection once everything it delivered has been shown. The server sends
            // "gameOver" and exits half a second later; while the table is still pacing the last combat, that message
            // waits in the queue, and calling the closed socket "lost" then kicked players out of a game they had won.
            if (connection.Status == ConnectionStatus.Closed && FatalError == null && GameOver == null && !HasUnread)
            {
                FatalError = connection.CloseReason ?? "Disconnected from the Forge server.";
                PendingRequest = null;
                changed = true;
            }
            if (changed)
            {
                double t0 = Latency.Clock;
                Changed?.Invoke();
                Latency.Redraw(Latency.Clock - t0);
            }
        }

        /// <summary>
        /// Messages that change what the board shows, in order with the table's pacing (see <see cref="Pump"/>):
        /// game states, the game's end (the last blow is seen first) and effects (a coin flip, a stack outcome).
        /// Everything else (questions, the log, notices, presence) is shown as soon as it arrives.
        /// </summary>
        static bool Paced(ServerMessage m) => m is StateMessage || m is GameOverMessage || m is FxMessage;

        void Apply(ServerMessage msg)
        {
            switch (msg)
            {
                case HelloMessage h:
                    Hello = h;
                    cosmeticViewAfterHello = cosmeticBoardAfterView = false;
                    appliedHelloOnConnection = true;
                    if (LocalDeckSleeve != null && h.seat == localSleeveSeat && localSleeveGame == null)
                        localSleeveGame = h.gameId;
                    if (JoinMessage != null)
                    {
                        PublicSeatCosmetics.AddJoinAppearance(JoinMessage, h, VerifiedJoinAppearance, PublicCosmeticSelection.Defaults);
                        Send(JoinMessage.ToString(Newtonsoft.Json.Formatting.None));
                    }
                    JoinMessage = null; // a rejoined seat must not join a second time
                    VerifiedJoinAppearance = null;
                    if (h.protocolVersion != ProtocolParser.SupportedProtocolVersion)
                        FatalError = "The Forge server speaks protocol version " + h.protocolVersion +
                                     ", but this client understands version " + ProtocolParser.SupportedProtocolVersion + ".";
                    break;
                case OpenViewMessage ov:
                    cosmeticViewAfterHello = appliedHelloOnConnection;
                    cosmeticBoardAfterView = false;
                    ObserveLocalView(ov);
                    // The player's settings for this game (Settings page): yields, opponent speed, auto-pass.
                    SendYieldOptions();
                    Send(ProtocolParser.Action("setPacing", o => o["readTimeMs"] = Preferences.ReadTimeMs));
                    SendStops(notify: false); // part of this batch's single Changed
                    break;
                case StateMessage s:
                    foreach (var item in s.stack)
                    {
                        if (recentStack.TryGetValue(item.id, out var earlier) && item.source == null)
                            item.source = earlier.source;
                        recentStack[item.id] = item;
                    }
                    State = s;
                    cosmeticBoardAfterView = cosmeticViewAfterHello && appliedHelloOnConnection && appliedOpenViewOnConnection;
                    cosmeticBoardGameId = cosmeticBoardAfterView && Hello?.seatCosmeticsV1 == true ? Hello.gameId : null;
                    appliedBoardOnConnection = true;
                    tableHighlightFreshness.ObserveState();
                    // History = what was played: every spell or ability the first time it appears on the stack.
                    foreach (var item in s.stack)
                        if (seenStackIds.Add(item.id))
                            AddEntry(new HistoryEntry
                            {
                                Player = FindPlayer(item.controllerId)?.name ?? "?",
                                Mine = MyPlayerIds.Contains(item.controllerId),
                                Card = item.source,
                                Text = StackText.TypeLabel(item) + "  " + (item.source?.name ?? FirstLine(item.text))
                                    + (StackText.Link(item, s.stack) is string cause ? "  /  " + cause : ""),
                            });
                    break;
                case LogMessage lm:
                    // Forge's game log: lands played, combat, damage, life, cards moving, turns... (plays come from the stack).
                    if (lm.reset) { History.RemoveAll(h => h.Kind != null); HistoryResets++; }
                    foreach (var e in lm.entries)
                    {
                        var entry = new HistoryEntry
                        {
                            Kind = e.kind,
                            Text = System.Text.RegularExpressions.Regex.Replace(e.text ?? "", @" \(\d+\)", ""),
                            Card = e.cardId.HasValue ? FindCard(e.cardId.Value)?.Face() : null,
                            CardId = e.cardId,
                        };
                        AddEntry(entry);
                        if (!lm.reset) GameLogAdded?.Invoke(entry);
                    }
                    break;
                case PromptMessage p:
                    Prompt = p;
                    QuestionVersion++;
                    break;
                case ButtonsMessage b:
                    Buttons = b;
                    QuestionVersion++;
                    break;
                case SelectionMessage sel:
                    Selection = sel;
                    tableHighlightFreshness.ObserveSelection();
                    break;
                case RequestMessage r:
                    PendingRequest = r;
                    QuestionVersion++;
                    break;
                case GameOverMessage go:
                    GameOver = go;
                    AddHistory(go.draw ? "Game over: draw" : "Game over: " + go.winner + " won (turn " + go.turns + ")");
                    break;
                case NoticeMessage n:
                    switch (n.type)
                    {
                        case "flashIncorrectAction": IncorrectAction?.Invoke(); break;
                        case "alertUser": AlertUser?.Invoke(); break;
                        case "message":
                        case "error":
                            if (n.type == "error") LastError = n;
                            AddHistory((n.type == "error" ? "Error: " : "") + n.message);
                            Notice?.Invoke(n);
                            break;
                    }
                    break;
                case DevBoardMessage db:
                    DevBoard?.Invoke(db.text);
                    break;
                case FxMessage fx:
                    if (fx.fx == "stack")
                    {
                        if (fx.stackId < 0 || outcomes.ContainsKey(fx.stackId)) break;
                        outcomes[fx.stackId] = fx.outcome;
                        var finished = StackItem(fx.stackId);
                        if (finished == null) break;
                        if (fx.outcome != "resolved") // Forge already logs normal resolutions
                            AddEntry(new HistoryEntry { Kind = fx.outcome == "fizzled" ? "NO VALID TARGET" :
                                fx.outcome == "countered" ? "COUNTERED" : "REMOVED",
                                Text = finished.source?.name ?? FirstLine(finished.text), Card = finished.source });
                    }
                    Fx?.Invoke(fx);
                    break;
                case LobbyMessage lobby:
                    Lobby = lobby;
                    foreach (var seat in lobby.seats)
                        if (!seat.ai && !string.IsNullOrEmpty(seat.name)) SeatBorders[seat.name] = seat.profile?.border;
                    if (State == null && localLobbyBackdrop != null)
                    {
                        LocalDeckBackdrop = localLobbyBackdrop.Receive(lobby);
                        // A later ready/roster echo must not rebind a previously confirmed pin.
                        if (LocalDeckSleeve != localLobbyBackdrop.AcceptedSleeve)
                            BindDeckSleeve(localLobbyBackdrop.AcceptedSleeve, lobby.you);
                    }
                    break;
                case LobbyChatMessage _:
                case LobbyNoteMessage _:
                    lobbyTalk.Add(msg);
                    break;
                case LobbyFriendMessage friend:
                    LobbyFriend?.Invoke(friend);
                    break;
                case LobbyFriendSeenMessage seen:
                    LobbyFriendSeen?.Invoke(seen.key);
                    break;
                case LobbyDeckCheckMessage check:
                    lobbyDeckChecks[check.seat] = check;
                    break;
                case PresenceMessage presence:
                    Presence = presence;
                    PresenceReceivedAt = UnityEngine.Time.realtimeSinceStartup;
                    break;
                case EmoteMessage em:
                    if (!MuteEmotes || MyPlayerIds.Contains(em.playerId)) Emote?.Invoke(em.playerId, em.emote);
                    break;
                case GlossaryMessage g:
                    Glossary = g.keywords;
                    CounterStyles = g.counters;
                    break;
                case DeckReportMessage dr:
                    foreach (var d in dr.decks.Where(d => d.problems.Count > 0))
                    {
                        string text = "Deck " + d.name + ": " + string.Join(" ", d.problems);
                        AddHistory(text);
                        Notice?.Invoke(new NoticeMessage { type = "message", title = "Deck " + d.name, message = string.Join("\n", d.problems) });
                    }
                    break;
                case UnknownMessage _:
                    Log?.Invoke("Unknown Forge message (ignored).");
                    break;
            }
        }

        void AddHistory(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            line = System.Text.RegularExpressions.Regex.Replace(line, @" \(\d+\)", ""); // Forge's card ids
            if (History.Count > 0 && History[History.Count - 1].Text == line) return; // Forge repeats messages
            AddEntry(new HistoryEntry { Text = line });
        }

        /// <summary>Bumped when entries were removed (undo); the UI then redraws the history instead of appending.</summary>
        public int HistoryResets { get; private set; }

        void AddEntry(HistoryEntry e)
        {
            HistoryVersion++;
            History.Add(e);
            if (History.Count > MaxHistory) History.RemoveAt(0);
        }

        static string FirstLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            int i = s.IndexOf('\n');
            return i < 0 ? s : s.Substring(0, i);
        }

        // ------------------------------------------------------------------
        //  Lookups used by the UI
        // ------------------------------------------------------------------

        public CardState FindCard(int id)
        {
            if (State == null) return null;
            foreach (var p in State.players)
            {
                foreach (var zone in new[] { p.hand, p.battlefield, p.graveyard, p.exile, p.command, p.library })
                    foreach (var c in zone)
                        if (c.id == id) return c;
            }
            return null;
        }

        public PlayerState FindPlayer(int id) => State?.players.FirstOrDefault(p => p.id == id);

        public CombatEntry CombatOf(int cardId) =>
            State?.combat.FirstOrDefault(a => a.attackerId == cardId || a.blockerIds.Contains(cardId));

        /// <summary>Short combat label for a card on the battlefield, or null if it isn't in combat.</summary>
        public string CombatNote(int cardId)
        {
            var a = CombatOf(cardId);
            if (a == null) return null;
            if (a.attackerId != cardId) return "BLOCKING";
            return a.blockerIds.Count > 0 ? "BLOCKED" : "ATTACKING"; // shown as icons by CardWidget
        }

        /// <summary>Full sentence for the inspector, e.g. "Attacking AI 2. Blocked by Llanowar Elves."</summary>
        public string CombatDescription(int cardId)
        {
            var a = CombatOf(cardId);
            if (a == null) return null;
            string Name(int id) => FindCard(id)?.name ?? "#" + id;
            if (a.attackerId != cardId) return "Blocking " + Name(a.attackerId) + ".";
            string defender = a.defenderIsPlayer ? FindPlayer(a.defenderId)?.name ?? "a player" : Name(a.defenderId);
            string text = "Attacking " + defender + ".";
            if (a.blockerIds.Count > 0) text += " Blocked by " + string.Join(", ", a.blockerIds.Select(Name)) + ".";
            return text;
        }

        /// <summary>How Forge currently lets the player interact with a card (drives the highlight colour).</summary>
        public CardHighlight HighlightFor(int cardId)
        {
            if (Selection.chosenIds.Contains(cardId)) return CardHighlight.Chosen;
            if (Selection.selectableCardIds.Contains(cardId)) return CardHighlight.Selectable;
            int actionable = Selection.actionableCardIds.Count(id => id == cardId);
            if (actionable >= 2) return CardHighlight.AutoTap;
            if (actionable == 1) return CardHighlight.Playable;
            return CardHighlight.None;
        }

        // ------------------------------------------------------------------
        //  Player actions: these only SEND. Forge's answer updates the state.
        // ------------------------------------------------------------------

        public bool PressOk() => Send(ProtocolParser.Ok());
        public bool PressCancel() => Send(ProtocolParser.Cancel());
        public bool ClickCard(int cardId) => Send(ProtocolParser.SelectCard(cardId));
        public bool ClickPlayer(int playerId) => Send(ProtocolParser.SelectPlayer(playerId));
        public bool ClickStackItem(int stackId) => Send(ProtocolParser.SelectStackItem(stackId));
        public bool UseMana(string color) => Send(ProtocolParser.UseMana(color));
        public bool AlphaStrike() => Send(ProtocolParser.AlphaStrike());
        public bool Undo() => Send(ProtocolParser.Undo());
        public bool SendLobbyDeck(string deckText, string deckName, string commander, int bracket = 0, PublicSeatCosmetics cosmetics = null) =>
            Send(ProtocolParser.LobbyDeck(deckText, deckName, commander, bracket, IsConnected && appliedHelloOnConnection && Hello?.seatCosmeticsV1 == true && Hello.protocolVersion == ProtocolParser.SupportedProtocolVersion ? cosmetics : null));
        public bool SendReady(bool ready) => Send(ProtocolParser.Ready(ready));
        public bool SendLobbyStart() => Send(ProtocolParser.LobbyStart());

        // An older host's engine doesn't know these: nothing is sent, and the screen hides what they're for.
        readonly List<ServerMessage> lobbyTalk = new List<ServerMessage>();
        readonly Dictionary<int, LobbyDeckCheckMessage> lobbyDeckChecks = new Dictionary<int, LobbyDeckCheckMessage>();
        /// <summary>What was said in the lobby and who came or went, in order (it can start before the lobby is shown).</summary>
        public IReadOnlyList<ServerMessage> LobbyTalk => lobbyTalk;
        /// <summary>What Forge last said about the deck you picked for this seat (yours, or the computer's); null if nothing.</summary>
        public LobbyDeckCheckMessage LobbyDeckCheck(int seat) => lobbyDeckChecks.TryGetValue(seat, out var c) ? c : null;
        public bool LobbyV2 => Hello?.lobbyV2 == true;
        public bool SendLobbyProfile(PlayerProfile profile, string name) => LobbyV2 && Send(ProtocolParser.LobbyProfile(profile, name));
        /// <summary>For the host: a player who can be invited by name; a friend whose game is open.</summary>
        public event Action<LobbyFriendMessage> LobbyFriend;
        public event Action<string> LobbyFriendSeen;
        public bool SendLobbyFriend(string key) => LobbyV2 && Send(ProtocolParser.LobbyFriend(key));
        public bool SendLobbyFriends(IEnumerable<string> known, IEnumerable<string> invited) => LobbyV2 && Send(ProtocolParser.LobbyFriends(known, invited));
        public bool SendLobbyChat(string text) => LobbyV2 && Send(ProtocolParser.LobbyChat(text));
        public bool SendLobbySeat(int seat, string to) => LobbyV2 && Send(ProtocolParser.LobbySeatTo(seat, to));
        public bool SendLobbyComputer(int seat, string deckText, string deckName, string commander, int bracket) =>
            LobbyV2 && Send(ProtocolParser.LobbySeatComputer(seat, deckText, deckName, commander, bracket));

        /// <summary>Who is at the table and who is away (null until the server says).</summary>
        public PresenceMessage Presence { get; private set; }
        /// <summary>When <see cref="Presence"/> arrived (Time.realtimeSinceStartup), to count the away time up from it.</summary>
        public float PresenceReceivedAt { get; private set; }
        /// <summary>Concede an away player's seat, so the game stops waiting for them (the server checks who may).</summary>
        public bool ConcedeFor(int seat) => Send(ProtocolParser.ConcedeFor(seat));
        /// <summary>The last "error" the server sent (e.g. "The host left" before the lobby closes).</summary>
        public NoticeMessage LastError { get; private set; }

        /// <summary>The lobby before an online game (null otherwise, and once the game has a state).</summary>
        public LobbyMessage Lobby { get; private set; }

        /// <summary>The portrait border each person picked, by name: the match shows it too.</summary>
        public readonly Dictionary<string, string> SeatBorders = new Dictionary<string, string>();
        public bool Concede() => Send(ProtocolParser.Concede());
        public bool ReorderHand(int cardId, int index) =>
            Send(ProtocolParser.Action("reorderHand", o => { o["cardId"] = cardId; o["index"] = index; }));
        /// <summary>Pass to the end of the turn; it stops when your yield interrupts fire unless told to ignore them.</summary>
        public bool PassUntilEndOfTurn(bool ignoreInterrupts = false) =>
            Send(ProtocolParser.Action("passUntilEndOfTurn", o => { if (ignoreInterrupts) o["ignoreInterrupts"] = true; }));
        /// <summary>Sends one of the fixed emotes to every player at the table.</summary>
        public bool SendEmote(string emote) => Send(ProtocolParser.Action("emote", o => o["emote"] = emote));
        /// <summary>Forge's "yield until the stack resolves" (stops again if something interrupts it).</summary>
        public bool PassUntilStackEmpty() => Send(ProtocolParser.Action("passUntilStackEmpty"));
        /// <summary>Ends this seat's active yield (Forge's Cancel on its waiting prompt).</summary>
        public bool CancelYield() => Send(ProtocolParser.Action("cancelYield"));

        /// <summary>
        /// Test table developer tool (the server only accepts these in a Test table game): addCard, setLife, mana,
        /// untapAll, loadBoard, saveBoard. <paramref name="args"/> fills in the rest (name, zone, playerId, ...).
        /// </summary>
        public bool Dev(string op, Action<Newtonsoft.Json.Linq.JObject> args = null) =>
            Send(ProtocolParser.Action("dev", o => { o["op"] = op; args?.Invoke(o); }));

        /// <summary>Forge's yield interrupts: what stops an end-of-turn / stack yield. Saved between games.</summary>
        public sealed class YieldOptions
        {
            public bool attackers = true, opponentSpell = true, targeting = true, triggers, reveal, massRemoval = true;
            public bool disableAutoYields;
        }

        public YieldOptions Yields { get; private set; }

        public void SetYieldOptions(YieldOptions o, bool clearAutoYields = false)
        {
            Yields = o;
            Preferences.Yields = o;
            if (clearAutoYields) AutoYields.Clear();
            SendYieldOptions(clearAutoYields);
            Changed?.Invoke();
        }

        void SendYieldOptions(bool clearAutoYields = false)
        {
            var y = Yields;
            Send(ProtocolParser.Action("setYieldOptions", o =>
            {
                o["interrupts"] = new Newtonsoft.Json.Linq.JObject
                {
                    ["attackers"] = y.attackers, ["opponentSpell"] = y.opponentSpell, ["targeting"] = y.targeting,
                    ["triggers"] = y.triggers, ["reveal"] = y.reveal, ["massRemoval"] = y.massRemoval,
                };
                o["disableAutoYields"] = y.disableAutoYields;
                if (clearAutoYields) o["clearAutoYields"] = true;
            }));
        }

        /// <summary>The auto-yield keys this player turned on (Forge keeps the real list; this is for showing it).</summary>
        public readonly Dictionary<string, string> AutoYields = new Dictionary<string, string>();

        /// <summary>
        /// Forge's stack-item options: mode "yield" (always pass for this ability), "yes" / "no" (an optional trigger
        /// of yours: always answer so, and pass), "off" (ask again).
        /// </summary>
        public bool AutoYield(StackItemState item, string mode)
        {
            if (item?.yieldKey == null) return false;
            if (mode == "off") AutoYields.Remove(item.yieldKey); else AutoYields[item.yieldKey] = mode;
            bool sent = Send(ProtocolParser.Action("autoYield", o => { o["stackId"] = item.id; o["mode"] = mode; }));
            Changed?.Invoke();
            return sent;
        }

        // ------------------------------------------------------------------
        //  Stops (Arena-style). Forge auto-passes phases without a stop, and with auto-pass on it also passes
        //  whenever the player has nothing they could do. Full control stops everywhere and never auto-passes.
        // ------------------------------------------------------------------

        public static readonly string[] StopPhases =
        {
            "UPKEEP", "DRAW", "MAIN1", "COMBAT_BEGIN", "COMBAT_DECLARE_ATTACKERS", "COMBAT_DECLARE_BLOCKERS",
            "COMBAT_FIRST_STRIKE_DAMAGE", "COMBAT_DAMAGE", "COMBAT_END", "MAIN2", "END_OF_TURN",
        };
        public HashSet<string> MyTurnStops { get; } = new HashSet<string> { "MAIN1", "MAIN2" };
        public HashSet<string> OpponentTurnStops { get; } = new HashSet<string> { "END_OF_TURN" };
        public bool AutoPass { get; private set; }
        public bool PassAfterCast { get; private set; }
        public bool FullControl { get; private set; }

        public void ToggleStop(bool myTurn, string phase)
        {
            var set = myTurn ? MyTurnStops : OpponentTurnStops;
            if (!set.Remove(phase)) set.Add(phase);
            SendStops();
        }

        public void SetAutoPass(bool enabled)
        {
            AutoPass = enabled;
            SendStops();
        }

        /// <summary>Arena-style: pass right after your own spell or ability goes on the stack (Settings › Passing).</summary>
        public void SetPassAfterCast(bool enabled)
        {
            PassAfterCast = enabled;
            SendStops();
        }

        /// <summary>How long the engine pauses after each opponent action (Settings › Opponents), changed mid-game.</summary>
        public void SetPacing(int readTimeMs) => Send(ProtocolParser.Action("setPacing", o => o["readTimeMs"] = readTimeMs));

        /// <summary>Full control locked on (Ctrl+Shift) rather than held (Ctrl).</summary>
        public bool FullControlLocked { get; set; }

        public void SetFullControl(bool enabled)
        {
            if (FullControl == enabled) return;
            FullControl = enabled;
            SendStops();
            Changed?.Invoke();
        }

        void SendStops(bool notify = true)
        {
            Send(FullControl
                ? ProtocolParser.SetPhaseStops(StopPhases, StopPhases)
                : ProtocolParser.SetPhaseStops(MyTurnStops, OpponentTurnStops));
            Send(ProtocolParser.Action("setAutoPass", o => o["enabled"] = AutoPass && !FullControl));
            Send(ProtocolParser.Action("setPassAfterCast", o => o["enabled"] = PassAfterCast && !FullControl));
            if (notify) Changed?.Invoke();
        }

        /// <summary>Answers the pending request. The dialog closes right away; Forge continues with the answer.</summary>
        public bool Reply(string replyJson)
        {
            if (PendingRequest == null) return false;
            PendingRequest = null;
            bool ok = Send(replyJson);
            Changed?.Invoke();
            return ok;
        }

        bool Send(string line)
        {
            Log?.Invoke(ProtocolLogSummary.Send(line));
            if (FatalError != null) return false;
            return connection.Send(line);
        }
    }

    /// <summary>One line of the history: a play (player + card) or a notice.</summary>
    public sealed class HistoryEntry
    {
        public string Player;   // null for notices
        public bool Mine;
        public CardState Card;  // the card that was played, for the preview
        public string Text;
        /// <summary>Forge's log kind (TURN, COMBAT, DAMAGE...) for a game-log line; null for plays and notices.</summary>
        public string Kind;
        /// <summary>The card Forge's log line is about, if any.</summary>
        public int? CardId;
    }

    public enum CardHighlight { None, Playable, AutoTap, Selectable, Chosen }

    // Only observed when GameSession applies one of these messages, not when it merely reaches the queue.
    internal struct TableHighlightFreshness
    {
        bool hasState, hasSelection;
        internal bool IsReady(bool connected) => connected && hasState && hasSelection;
        internal void ObserveState() => hasState = true;
        internal void ObserveSelection() => hasSelection = true;
        internal void Reset() => this = default;
    }

    /// <summary>
    /// Lets the table slow the game down at big moments. <see cref="Before"/> sees the state about to be applied (the
    /// table can start an animation on the board as it still is) and returns how long to wait before applying it;
    /// <see cref="After"/> returns how long to wait after it before applying anything else.
    /// </summary>
    public interface IPacing
    {
        float Before(StateMessage current, StateMessage next);
        float After(StateMessage before, StateMessage now);
        /// <summary>True when <paramref name="next"/> shows the same board as <paramref name="current"/> (only the
        /// phase, priority or highlights differ): it may be applied during a hold.</summary>
        bool Quiet(StateMessage current, StateMessage next);
    }

    /// <summary>Optional presentation-only frame boundary before an already paced board is applied.
    /// Never supplies game data or intercepts non-state messages.</summary>
    public interface IStateVisualBoundary
    {
        bool YieldBeforeApplying(StateMessage next);
    }
}
