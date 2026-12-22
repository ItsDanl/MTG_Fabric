// Typed versions of the JSON messages described in docs/PROTOCOL.md (version 2).
// Field names match the JSON exactly (camelCase), so Newtonsoft can fill them without attributes.
// These are plain data: no Unity types, so they can be parsed on a background thread and unit-tested.
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace MTGFabric.Protocol
{
    /// <summary>Base class for every server → client message. <see cref="Raw"/> keeps the original JSON for logging/debugging.</summary>
    public abstract class ServerMessage
    {
        public string type;
        [Newtonsoft.Json.JsonIgnore] public JObject Raw;
        /// <summary>When the network thread received it (Stopwatch seconds): how long the table held it back.</summary>
        [Newtonsoft.Json.JsonIgnore] public double ReceivedAt;
        /// <summary>Developer rig only: the animation-clock time the main thread first saw it (see Latency).</summary>
        [Newtonsoft.Json.JsonIgnore] public double SeenAt;
    }

    public sealed class HelloMessage : ServerMessage
    {
        public int protocolVersion;
        public bool seatCosmeticsV1; // optional capability; legacy hosts receive no display IDs
        public bool lobbyV2; // the lobby has chat, profiles, deck checks and seats the host can change
        public string gameType;
        public int seat;
        /// <summary>Secret for taking this seat back after a dropped connection ("rejoin").</summary>
        public string token;
        /// <summary>Names this game: a seat saved for rejoining belongs to exactly one game.</summary>
        public string gameId;
        /// <summary>The engine's process id (so the host's screen can stop a game it left, even after a restart).</summary>
        public int enginePid;
    }

    /// <summary>
    /// Who is at the table during the game, and who is away (their seat waits for them to rejoin).
    /// Seats are numbered like rejoin seats: 1 = the first human seat (the host's).
    /// </summary>
    public sealed class PresenceMessage : ServerMessage
    {
        /// <summary>My own seat number.</summary>
        public int you;
        /// <summary>I may concede an away player's seat (I'm the host, or the host is away too).</summary>
        public bool canConcedeAway;
        public List<PresenceSeat> seats = new List<PresenceSeat>();
    }

    public sealed class PresenceSeat
    {
        public int seat;
        public string name = "";
        public bool connected;
        /// <summary>Someone conceded this seat for its away player.</summary>
        public bool conceded;
        /// <summary>How long the player had been away when the message was sent (0 = here).</summary>
        public int awaySeconds;
    }

    public sealed class OpenViewMessage : ServerMessage
    {
        public List<int> myPlayerIds = new List<int>();
    }

    public sealed class StateMessage : ServerMessage
    {
        /// <summary>The line it was read from (to recognise the same board sent twice).</summary>
        [Newtonsoft.Json.JsonIgnore] public string Line;
        public int turn;
        public int round;
        public string phase = "";
        public int activePlayerId = -1;
        /// <summary>Who Forge is waiting on to act or pass right now (-1 = nobody / an older engine).</summary>
        public int priorityPlayerId = -1;
        /// <summary>This seat's active yield: "turn" (until end of turn), "stack" (until the stack is empty), "marker", or null.</summary>
        public string yield;
        public bool gameOver;
        /// <summary>A player is putting cards on the bottom after a mulligan (Forge's GameView.isMulligan).</summary>
        public bool mulligan;
        /// <summary>Before turn 1: the player Forge is asking Keep / Mulligan right now; -1 = nobody (or an AI).</summary>
        public int mulliganDeciderId = -1;
        /// <summary>"day" or "night" once a daybound card has made it day; null before that.</summary>
        public string dayTime;
        public List<PlayerState> players = new List<PlayerState>();
        public List<StackItemState> stack = new List<StackItemState>();
        public List<CombatEntry> combat = new List<CombatEntry>();
    }

    /// <summary>One attacker in the current combat. Blockers include blocks still being declared.</summary>
    public sealed class CombatEntry
    {
        public int attackerId;
        public int defenderId = -1;
        public bool defenderIsPlayer;
        public List<int> blockerIds = new List<int>();
        // InputBlock's legal additions and single-blocker moves. Null on older hosts.
        public List<int> legalBlockerIds;
    }

    public sealed class PlayerState
    {
        public PublicSeatCosmetics cosmetics; // public built-in style for this exact player, absent on old hosts
        public int id;
        public string name = "";
        public int life;
        public int libraryCount;
        /// <summary>The library's top card when this player may see it ("play with the top card revealed", "look at the
        /// top card any time"): it is in <see cref="library"/> and the table shows it face up. Null otherwise.</summary>
        public int? libraryTopId;
        /// <summary>This turn's limits: hand size ("7" or "unlimited"), lands played of how many, cards drawn.</summary>
        public string handLimit = "7", landLimit = "1";
        public int landsPlayed, drawnThisTurn;
        public int handCount;
        /// <summary>Out of the game (conceded or died); a team game goes on without them.</summary>
        public bool lost;
        public List<int> commanderIds = new List<int>();
        /// <summary>Commander id (as string) → times cast from the command zone. Tax = 2 per cast.</summary>
        public Dictionary<string, int> commanderCasts = new Dictionary<string, int>();
        /// <summary>Player counters, e.g. {"POISON": 3, "ENERGY": 2}.</summary>
        public Dictionary<string, int> counters = new Dictionary<string, int>();
        /// <summary>This player's opponents (Forge's team-aware rule); everyone else is an ally.</summary>
        public List<int> opponentIds = new List<int>();
        public List<CommanderDamage> commanderDamageTaken = new List<CommanderDamage>();
        public Dictionary<string, int> manaPool = new Dictionary<string, int>();
        public List<CardState> hand = new List<CardState>();
        /// <summary>Only the library cards Forge currently lets you see (e.g. while searching).</summary>
        public List<CardState> library = new List<CardState>();
        public List<CardState> battlefield = new List<CardState>();
        public List<CardState> graveyard = new List<CardState>();
        public List<CardState> exile = new List<CardState>();
        public List<CardState> command = new List<CardState>();
    }

    public sealed class CommanderDamage
    {
        public int commanderId;
        public int damage;
    }

    public sealed class CardState
    {
        public int id;
        public string name = "";
        public bool faceDown;
        public string setCode;
        /// <summary>Collector number of the printing Forge uses (its art), if known.</summary>
        public string number;
        public string manaCost;
        public string typeLine;
        public string text;
        public int? power;
        public int? toughness;
        public int? basePower, baseToughness; // printed values (not for tokens or "*" creatures)
        public int blockCapacity = 1;
        public bool tapped;
        public bool summoningSick;
        public bool token;
        public bool commander;
        public int damage;
        public int controllerId = -1;
        public int ownerId = -1;
        public int? attachedToId;
        public Dictionary<string, int> counters;
        /// <summary>Current evergreen keywords (including granted ones), e.g. "Flying", "Deathtouch".</summary>
        public List<string> keywords;
        /// <summary>Every keyword on the card with its reminder text (Forge's), for the hover panel.</summary>
        public List<KeywordReminder> reminders;

        /// <summary>The other side of a double-faced / modal / adventure / split card (null for normal cards).</summary>
        public CardState back;
        /// <summary>Face down, but I may look at it: <see cref="back"/> is its real face (only in my snapshot).</summary>
        public bool peek;

        /// <summary>The same card with its other side shown first (and this side as its back); itself if it has none.</summary>
        public CardState Flipped()
        {
            if (back == null) return this;
            var front = (CardState)MemberwiseClone();
            front.back = null;
            var b = (CardState)back.MemberwiseClone();
            b.id = id;
            b.back = front;
            b.tapped = tapped;
            b.controllerId = controllerId;
            b.ownerId = ownerId;
            b.commander = commander;
            return b;
        }

        public bool HasKeyword(string k) => keywords != null && keywords.Contains(k);

        public bool IsCreature => power.HasValue && toughness.HasValue;

        /// <summary>A shallow copy (the same lists), to change a field or two for showing.</summary>
        public CardState Copy() => (CardState)MemberwiseClone();

        /// <summary>The card itself, without its place on the table (not tapped, not summoning sick): how a card is
        /// shown off the battlefield, e.g. as the source of a stack item or what a question is about.</summary>
        public CardState Face()
        {
            var c = (CardState)MemberwiseClone();
            c.tapped = false;
            c.summoningSick = false;
            return c;
        }
        /// <summary>The printing for card images: "set#number" (exact art) or just the set.</summary>
        public string Printing => Cards.CardImages.Printing(setCode, number);
        public bool IsLand => typeLine != null && typeLine.Contains("Land");
    }

    public sealed class StackItemState
    {
        public int id;
        public string text = "";
        /// <summary>"spell", "ability" (activated) or "trigger"; null from an older bridge.</summary>
        public string kind;
        public bool copy, resolving;
        public int causeId = -1;
        public string triggerMode;
        public int sourceCardId = -1;
        public int controllerId = -1;
        public List<int> targetCardIds = new List<int>();
        public List<int> targetPlayerIds = new List<int>();
        public List<int> targetStackIds = new List<int>();
        /// <summary>The spell's card, or the permanent whose ability this is (null if hidden).</summary>
        public CardState source;
        /// <summary>Forge's auto-yield key (abilities only): "always pass for this".</summary>
        public string yieldKey;
        /// <summary>An optional trigger ("you may"): can also be answered always yes / always no.</summary>
        public bool optionalTrigger;
    }

    public sealed class PromptMessage : ServerMessage
    {
        public string sourceName;
        public int playerId = -1;
        public string message = "";
        public int? cardId;
        /// <summary>True for Forge's yes/no questions (InputConfirm): OK = yes, Cancel = no.</summary>
        public bool question;
        public bool payingMana;
    }

    public sealed class ButtonState
    {
        public string label = "";
        public bool enabled;
    }

    public sealed class ButtonsMessage : ServerMessage
    {
        public ButtonState ok = new ButtonState();
        public ButtonState cancel = new ButtonState();
        public bool focusOk;
    }

    public sealed class SelectionMessage : ServerMessage
    {
        public List<int> selectableCardIds = new List<int>();
        /// <summary>Cards you can play/activate now. While paying mana: mana sources; an id listed twice = Auto would tap it.</summary>
        public List<int> actionableCardIds = new List<int>();
        public List<int> chosenIds = new List<int>();
        public List<int> chosenPlayerIds = new List<int>();
        public List<int> chosenStackIds = new List<int>();
        public List<int> selectablePlayerIds = new List<int>();
        public List<int> selectableStackIds = new List<int>();
        public int min;
        public int max;
    }

    public sealed class RequestOption
    {
        public int index;
        public string kind;   // card | player | ability | stackItem | text (absent for confirm/option)
        public string label = "";
        public int? cardId;
        public int? playerId;
        public int? stackId;
    }

    /// <summary>A question that needs a reply. Which fields are set depends on <see cref="kind"/> (see PROTOCOL.md).</summary>
    public sealed class RequestMessage : ServerMessage
    {
        public bool canRemember;
        public int requestId;
        public string kind = "";
        public string title;
        public string message;
        public int? cardId;
        public List<RequestOption> options = new List<RequestOption>();
        public int @default;
        public int min;
        public int max;
        public string initial;
        /// <summary>number: Forge's getInteger (X costs...): min..max (max -1 = no limit), shown as a stepper.</summary>
        public bool stepper;
        /// <summary>number (X costs): the largest X you can pay for now (Forge's mana estimate), if known.</summary>
        public int? affordable;
        // assignCombatDamage
        public int attackerId;
        public List<int> blockerIds = new List<int>();
        public int damage;
        public int defenderId = -1;        // -1 = damage can't go to the defender (no trample)
        public bool defenderIsPlayer;
        public bool ordered;               // blockers must get lethal damage in order
        public List<DamageTarget> targets = new List<DamageTarget>();
        // assignAmount
        public int amount;
        public string label;
        // arrange (Scry): where the movable cards may go
        public bool topOK = true;
        public bool bottomOK = true;
    }

    public sealed class DamageTarget
    {
        public int cardId;
        public int lethal;
    }

    /// <summary>message / error / alertUser / flashIncorrectAction / afterGameEnd / finishGame.</summary>
    /// <summary>New entries of Forge's game log (oldest first); reset = undo shortened it and this is all of it.</summary>
    public sealed class LogMessage : ServerMessage
    {
        public bool reset;
        public List<LogEntry> entries = new List<LogEntry>();
    }

    public sealed class LogEntry
    {
        /// <summary>Forge's GameLogEntryType name: TURN, LAND, COMBAT, DAMAGE, LIFE, ZONE_CHANGE, STACK_RESOLVE...</summary>
        public string kind;
        public string text;
        public int? cardId;
    }

    /// <summary>A player sent an emote (one of a fixed set: hello, gg, nice, thinking, oops, wow).</summary>
    public sealed class EmoteMessage : ServerMessage
    {
        public int playerId;
        public string emote;
    }

    /// <summary>A coin flip (fx "coin": player, heads) or a dice roll (fx "dice": sides, results) to animate.</summary>
    /// <summary>Before an online game: everyone at the table (sent again whenever someone joins, picks a deck or is ready).</summary>
    public sealed class LobbyMessage : ServerMessage
    {
        public string mode;
        public List<LobbySeat> seats = new List<LobbySeat>();
        /// <summary>Your seat number (1-based, as in <see cref="LobbySeat.seat"/>).</summary>
        public int you;
        /// <summary>The host's seat number (0 from an engine without <see cref="HelloMessage.lobbyV2"/>).</summary>
        public int host;
        /// <summary>Names the host's PC, so that your game can look for their next table (null from an older engine).</summary>
        public string hostId;
        /// <summary>The host may start now: everyone present is ready (more players can still join until then).</summary>
        public bool canStart;
    }

    public sealed class LobbySeat
    {
        public PublicSeatCosmetics cosmetics;
        public int seat;
        public int bracket;
        public string name, deckName, commander;
        public bool ready, ai, connected;
        /// <summary>"player", "ai", "open" (anyone may join) or "closed" (the host doesn't want it filled).</summary>
        public string state;
        /// <summary>The Overlord's seat: always the computer, the host can't change it.</summary>
        public bool boss;
        /// <summary>"none", "checking", "ok" or "problem" (its owner alone is told what's wrong).</summary>
        public string deckState;
        public PlayerProfile profile;
    }

    /// <summary>Someone at the table said something (also sent again to a player who joins later).</summary>
    public sealed class LobbyChatMessage : ServerMessage
    {
        public int seat;
        public string name, text;
    }

    /// <summary>News about the table: "joined", "left", "removed" (with a name), or "tableChanged" (ready up again).</summary>
    public sealed class LobbyNoteMessage : ServerMessage
    {
        public string note, name;
    }

    /// <summary>For the host: the player in this seat can be invited by name from now on (see Game/Friends.cs).</summary>
    public sealed class LobbyFriendMessage : ServerMessage
    {
        public int seat;
        public string key;
    }

    /// <summary>For the host: a friend's game is open, in the menu, and just asked about this table.</summary>
    public sealed class LobbyFriendSeenMessage : ServerMessage
    {
        public string key;
    }

    /// <summary>Forge checked the deck you picked (or the one you gave the computer in <see cref="seat"/>).</summary>
    public sealed class LobbyDeckCheckMessage : ServerMessage
    {
        public int seat;
        public bool ok;
        public List<string> problems = new List<string>();
    }

    public sealed class FxMessage : ServerMessage
    {
        public string fx;
        public int stackId = -1;
        public string outcome;
        public int? player;
        public bool heads;
        public int sides;
        public List<int> results = new List<int>();
    }

    public sealed class NoticeMessage : ServerMessage
    {
        public string message;
        public string title;
    }

    public sealed class GameOverMessage : ServerMessage
    {
        public bool draw;
        public string winner = "";
        public int turns;
        /// <summary>Every seat's end, in seat order (Campaign: final life carries over as HP).</summary>
        public List<SeatResult> seats = new List<SeatResult>();
    }

    public sealed class SeatResult
    {
        public string claim;
        public string name = "";
        public int team;
        public int life;
        public bool lost;
    }

    /// <summary>Forge's plain-language reminder text per keyword (sent once after hello).</summary>
    public sealed class GlossaryMessage : ServerMessage
    {
        public Dictionary<string, string> keywords = new Dictionary<string, string>();
        /// <summary>Forge's short label and colour per counter name, e.g. "Lore" → LORE, #D1C6A1.</summary>
        public Dictionary<string, CounterInfo> counters = new Dictionary<string, CounterInfo>();
    }

    public sealed class CounterInfo
    {
        public string label;
        public string color;
    }

    /// <summary>A keyword on a card with Forge's reminder text, parameters filled in.</summary>
    public sealed class KeywordReminder
    {
        public string title;
        public string text;
    }

    /// <summary>Sent after hello: how Forge read each deck (unknown cards, unreadable lines).</summary>
    public sealed class DeckReportMessage : ServerMessage
    {
        public List<DeckReport> decks = new List<DeckReport>();
    }

    public sealed class DeckReport
    {
        public string name = "";
        public List<string> problems = new List<string>();
    }

    /// <summary>Test table: the current board as Forge game-state text (answer to the "saveBoard" developer tool).</summary>
    public sealed class DevBoardMessage : ServerMessage
    {
        public string text = "";
    }

    /// <summary>A message type this client doesn't know yet. Kept (not dropped) so it shows up in the log.</summary>
    public sealed class UnknownMessage : ServerMessage { }
}
