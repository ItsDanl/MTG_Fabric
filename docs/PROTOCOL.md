# Bridge ⇄ Unity protocol

Two versions exist:
- **Version 2 (use this for playing):** `mtgbridge.human.HumanGameServer`. Human seats play through Forge's own
  human controller. Two-way. See **"Version 2"** at the bottom of this file. Built on top of everything in v1.
- **Version 1 (watching only):** `mtgbridge.GameServer`. AI-only games streamed to a viewer. The `state` message
  described below is shared by both versions.

# Version 1

How the Java bridge (`GameServer`) talks to the game client (Unity, or `tools/watch_game.py` for testing).

## Connection
- **Transport:** a plain TCP connection to `localhost:7777` (port changeable with `--port`).
- **Format:** **JSON Lines**: every message is one JSON object on its own line, ending in `\n`.
  In C#, read the stream with `StreamReader.ReadLine()` and parse each line separately.
- **Direction (v1):** server → client only. Client → server (player choices) arrives in v2 (step 2b).
- The server waits for the client to connect **before** starting the game, so no messages are missed.

## Message order
```
hello
(event, state) (event, state) (event, state) ...   ← one pair per game event
state                                              ← final board
gameOver
```

## Messages

### `hello`: first message
```json
{"type":"hello","protocolVersion":1,"gameType":"Commander"}
```
Check `protocolVersion` and refuse to continue if it's not one you understand.

### `event`: something just happened
```json
{"type":"event","event":"CardTapped","description":"..."}
```
- `event`: the Forge event name without its `GameEvent` prefix. Most common: `Zone`, `CardStatsChanged`,
  `PlayerPriority`, `TurnPhase`, `CardTapped`, `ManaPool`, `CardChangeZone`, `AddLog`,
  `SpellAbilityCast`, `SpellResolved`, `AttackersDeclared`, `BlockersDeclared`, `PlayerLivesChanged`, `TokenCreated`.
- `description`: debug text only. **Don't parse it**; it can change between Forge versions.
- Intended use: trigger animations and sounds. Always draw the board from the `state` that follows.

### `state`: the full board, sent after every event
```json
{
  "type": "state",
  "turn": 3,                       // counts every player's turn (2 players x 5 rounds = turn 10)
  "phase": "MAIN1",                // Forge PhaseType name: UNTAP, UPKEEP, DRAW, MAIN1, COMBAT_BEGIN,
                                   // COMBAT_DECLARE_ATTACKERS, ..., MAIN2, END_OF_TURN, CLEANUP ("" before the game starts)
  "activePlayerId": 0,             // whose turn it is (-1 before the game starts)
  "yield": "turn",                 // human seats only: this seat's active yield ("turn", "stack", "marker"); absent = none
  "gameOver": false,
  "players": [ /* one per player, see below */ ],
  "stack": [                        // top of the stack first
    {"id": 812, "text": "Kozilek, the Great Distortion - ...", "kind": "spell", // "spell" | "ability" (activated) | "trigger"
     "sourceCardId": 100, "controllerId": 0,
     "targetCardIds": [57], "targetPlayerIds": [], "targetStackIds": []}
  ],
  "combat": [                       // one entry per attacker; empty outside combat
    {"attackerId": 65, "defenderId": 1, "defenderIsPlayer": true,   // defender: player id, or planeswalker/battle card id
     "blockerIds": [351]}                                          // includes blocks still being declared
  ]
}
```

#### Player
```json
{
  "id": 0,
  "name": "AI 1 (eldrazi-kozilek)",
  "life": 40,
  "libraryCount": 93,
  "commanderIds": [100],
  "commanderDamageTaken": [{"commanderId": 205, "damage": 7}],   // only non-zero entries
  "hand": [Card...], "battlefield": [Card...], "graveyard": [Card...],
  "exile": [Card...], "command": [Card...]
}
```

#### Card
```json
{
  "id": 11,                 // stable while the card stays in the game: use it to animate a card moving between zones
  "name": "Conduit of Ruin",
  "faceDown": false,        // if true, only id/faceDown/tapped/etc. are present (name = "Face-down card")
  "setCode": "BFZ",         // with name, enough to fetch the image from Scryfall
  "manaCost": "{6}",
  "typeLine": "Creature - Eldrazi",
  "text": "When you cast this spell, ...",   // rules text; may contain \r\n
  "power": 5, "toughness": 5,                // only for creatures
  "tapped": false,
  "blockCapacity": 2,      // visible creatures only, defaults to 1. 2147483647 means any number.
  "summoningSick": false,
  "token": false,
  "commander": false,       // see "Known quirks"
  "damage": 0,              // damage marked this turn
  "controllerId": 0,
  "ownerId": 0,
  "attachedToId": 57,       // only if attached (Auras, Equipment)
  "counters": {"P1P1": 2},  // only if it has counters; key = Forge counter name
  "keywords": ["Flying"]    // only if any: current evergreen keywords, granted ones included
}
```

### `gameOver`: last message
```json
{"type":"gameOver","draw":false,"winner":"AI 1 (eldrazi-kozilek)","turns":20}
```

## Card images (for Unity, step 4)
Scryfall image URL from name + set:
`https://api.scryfall.com/cards/named?exact=<url-encoded name>&set=<setCode>&format=image&version=normal`
Cache images on disk after the first download. Scryfall asks for about 10 requests per second at most, and for a `User-Agent` header.

## Known quirks
- **`commander` flag:** may be `false` in the first few snapshots of a game. Use the player's `commanderIds` instead.
- **Cards between zones:** while Forge moves a card, the server may leave it out of one snapshot. It appears in the
  next one with the same `id`.
- **Volume:** about 3,000–7,000 messages per game (2–3 players). Fine on localhost; online play will need smaller
  "diff" messages instead of full snapshots (planned for step 7).
- **Hidden information:** v1 shows every player's hand (it's for AI vs AI testing). From v2, each client sees what
  Forge's visibility rules allow (see v2 `state`), and `libraryCount` stays public.

## Testing without Unity
```bash
java -cp "<classpath>" mtgbridge.GameServer vendor/forge/forge-gui/res --delay-ms 100 deckA.txt deckB.txt
python tools/watch_game.py 7777      # in a second terminal
```

---

# Version 2: human players (Option B)

Server: `mtgbridge.human.HumanGameServer` (Forge's own `PlayerControllerHuman` + our `JsonGuiGame`).
Test client: `tools/scripted_human.py` (plays a whole game through this protocol; `--manual-mana` taps lands by hand).

```bash
java -cp "<classpath incl. build/gui-classes>" mtgbridge.human.HumanGameServer vendor/forge/forge-gui --port 7777 --humans 2 deckA.txt deckB.txt deckC.txt
python tools/scripted_human.py 7777            # one per human seat
```
The first `--humans N` decks are human seats, assigned in the order screens connect; the rest are AI.
`--config game.json`: instead of decks + `--humans`, the game is described by a setup file: `mode` (shown in `hello.gameType`),
`turns` (`normal` | `shared` = Two-Headed Giant | `coop` = shared turns, individual life) and `seats`
(`deck`, `human`, `team`, `life`, `name`, `emblems`). See `bridge/src/mtgbridge/human/GameSetup.java`.
**Online (hosting):** `--bind 0.0.0.0` listens on the network; `--code XXXXXX` requires a join code. A seat waits for a
`join` message when a code is set or its `deck` is null (the remote player's deck): after `hello`, the screen sends
`{"type":"join","name":"Ana","code":"ABC123","deckText":"Commander
1 Omnath..."}` (`deckText` only when the seat has no deck).
A wrong code gets an `error` and the connection is closed; the seat stays free. Decks are read (and reported) once all seats joined.
**Reconnecting / rejoining:** `hello` carries a secret `token`, the game's `gameId` and the engine's `enginePid`.
If a screen's connection drops during the game, its seat waits for it **until the game ends** (no time limit, no
auto-pass: open questions stay open and the game waits on that seat's decisions). The screen reconnects and sends
`{"type":"rejoin","seat":1,"token":"..."}` as its first line; the server answers with `hello`, `openView`, `state`, the
current `prompt`/`buttons`/`selection`, any open `request`s and `presence`. Other connections during the game get an
`error` ("Game in progress"). Unity saves the seat (`rejoin.json`) so this also works after a crash or restart.
The server stops when the game ends, when nobody has been connected for 10 minutes, or when every human seat was
conceded while away.

**Presence (who is away):** server → every connected screen whenever a screen leaves or comes back:
`{"type":"presence","you":1,"canConcedeAway":true,"seats":[{"seat":1,"name":"..","connected":true,"conceded":false,"awaySeconds":0}, ...]}`.
Seats are numbered like rejoin seats (1 = the first human seat, the host's). `canConcedeAway`: this screen may concede
an away player's seat: the host, or anyone while the host is away too. Screen → server `{"type":"concedeFor","seat":2}`:
the seat must be away; the server checks who may and ignores anything else. Forge's own concede then runs for that
seat (open questions get defaults first); the game goes on without them, or ends.

**The host's game crashing:** `--parent-pid` stops the server only while it is still starting or in the lobby. Once
the game has begun it outlives the screen that started it, so the host can restart and rejoin.
Each player in `state` has `opponentIds` (Forge's team-aware opponents); everyone else is an ally.
`--parent-pid <pid>`: the server exits when that process ends (Unity passes its own pid, so a crashed client never
leaves Java running). The server prints `READY - waiting for ...` on stdout once Forge has loaded; connect after that line.

## Big picture
Forge drives the game. For each human seat it calls our screen class exactly as it would call its desktop window.
- **Server → screen:** `hello`, `openView`, `state`, `prompt`, `buttons`, `selection`, `request`, `message`, `error`,
  `alertUser`, `flashIncorrectAction`, `afterGameEnd`, `finishGame`, `gameOver`, `presence`.
- **Screen → server:** `action` (clicks) and `reply` (answers to a `request`).

Most of the game is **click-based**, like Forge desktop and Arena: Forge shows a **prompt** and **buttons**, tells you
what is **selectable**, and you respond by clicking a card/player or pressing OK/Cancel. Only some decisions are
**requests** (dialog-style questions that need a `reply`).

## Server → screen

### `hello` (first)
`{"type":"hello","protocolVersion":2,"gameType":"Commander","seat":1,"token":"..","gameId":"..","enginePid":1234}`
(`token`, `gameId`, `enginePid`: for rejoining, see "Reconnecting / rejoining" above.)

### `glossary` (right after hello)
`{"type":"glossary","keywords":{"Flying":"This creature can't be blocked except by…", …}}`: Forge's reminder
text per keyword, used to explain keywords on hover. Also `"counters":{"Lore":{"label":"LORE","color":"#D1C6A1"},…}`:
Forge's short label and colour per counter name (the keys of every `counters` map).

### `openView`
`{"type":"openView","myPlayerIds":[0]}`. The player id(s) this screen controls. Use it to find "me" in `state`.

### `state`
Same as v1, plus:
- **Hidden information:** a card is included only if Forge lets one of your players see it (`CardView.canBeShownToAny`,
  the rule Forge's own UIs use). So `hand` normally holds only your hand, but also cards Forge reveals
  (e.g. Titan's Presence, "Looking at cards in ...'s hand"). Everyone has `handCount` and `libraryCount`.
- `library`: normally empty; holds the library cards Forge currently lets you see, e.g. during a search
  ("Select a card from your library") or "look at the top N". Forge then lists them in `selection.selectableCardIds`,
  so the client must be able to show and click cards from any zone, not only the battlefield and hand.
- `priorityPlayerId` (top level): who Forge is waiting on to act or pass right now (`PhaseHandler.getPriorityPlayer`), -1 if none.
- `manaPool`: floating mana, e.g. `{"G":2,"C":1}` (keys W U B R G C).
- `mulligan`: true while a player puts cards on the bottom after a mulligan (Forge's `GameView.isMulligan`).
- `mulliganDeciderId` (only before turn 1, only while a human is being asked): the player Forge is asking Keep / Mulligan
  right now. Forge asks one player at a time, but every opening hand is dealt first, so the other screens show their own
  hand with "Waiting for X to mulligan" and may lock in an answer early (the client sends it when Forge asks them).
- Card `reminders`: `[{"title":"Ward {2}","text":"Whenever this permanent becomes the target…"}]`, every keyword on
  the card with Forge's reminder text, parameters filled in. Card `text` is Forge's Oracle text.
- Stack item `yieldKey` (abilities only: Forge's auto-yield key) and `optionalTrigger` (a "you may" trigger).
A snapshot is sent before every prompt/request and after board changes (at most one per 40 ms).

### `prompt`: what Forge is asking you right now
`{"type":"prompt","playerId":0,"message":"Priority: Player 1 ...\nPhase: Main phase, precombat\nStack: Empty","cardId":57}`
The optional flag `"payingMana":true` enables pool spending during Forge's mana input.
Use the same W/U/B/R/G/C keys as `manaPool`. Forge validates spending restrictions.

`cardId` is present when the prompt is about a specific card. `"question":true` marks Forge's yes/no questions
(InputConfirm: optional replacement effects like dredge, "may" triggers, free casts, optional payments, top or bottom):
OK = yes / the first answer, Cancel = no / the second, with the labels in `buttons`. The client shows these in a compact panel with access to the match log
(`QuestionText` words them). The message is human-readable English text: show it, don't parse it
(the scripted test client does some text matching, but Unity should drive its UI from `buttons`, `selection` and `state`).

### `buttons`
`{"type":"buttons","ok":{"label":"OK","enabled":true},"cancel":{"label":"End Turn","enabled":true},"focusOk":true}`
Labels change with context. Seen in tests: OK / End Turn (priority), Keep / Mulligan, OK / Alpha Strike (declare attackers),
**Auto** / Cancel (paying mana), OK / Undo, OK / Call Back.

### `selection`: what can be clicked (Arena-style highlights)
```json
{"type":"selection",
 "selectableCardIds":[12,40],      // valid picks for the current prompt (targets, cards to choose)
 "actionableCardIds":[52,31,31],   // cards you can play/activate now. While paying mana: mana sources;
                                   // an id listed TWICE = "Auto" would tap it (stronger highlight)
 "chosenIds":[2],                  // CARDS already picked / declared (e.g. attackers chosen so far,
                                   // the attacker you are declaring blockers for)
 "chosenPlayerIds":[1],            // players already picked (e.g. the player your attackers will attack)
 "chosenStackIds":[],              // stack items already picked
 "selectablePlayerIds":[1],        // players that can be picked (e.g. as a target)
 "selectableStackIds":[],          // stack items that can be picked (e.g. counterspell targets)
 "min":0,"max":0}                  // how many must/can be picked (0/0 = not a "pick N" prompt)
```
Card, player and stack ids are separate number spaces (a card and a player can both have id 1), so they are
always in separate lists.

Combat declarations are click-based, like the desktop:
- **Attack:** prompt "Select creatures to attack ...". Possible attackers are in `actionableCardIds`; click one to
  declare/undeclare it (`chosenIds`). The defender being attacked is in `chosenPlayerIds` (or `chosenIds` for a
  planeswalker/battle); click another player/card to switch. OK confirms; Cancel = "Alpha Strike" / "Call Back".
- **Block:** prompt "Select creatures to block X ...". The attacker you are blocking is in `chosenIds`; your possible
  blockers are in `actionableCardIds`. Click a blocker to block it, click another attacker to switch. OK confirms.
The resulting `state.combat` shows what was declared.

### `request`: a question that needs a `reply`
Common fields: `type:"request"`, `requestId`, `kind`, plus kind-specific fields. **Always reply with the same `requestId`.**
The game waits until you answer.

| `kind` | Fields | Reply |
|---|---|---|
| `confirm` | `title`, `message`, `cardId?`, `options:[{index,label}]` (yes/no), `default` | `{"index":0}` (0 = yes) |
| `option` | `title`, `message`, `options:[{index,label}]`, `default` | `{"index":N}` |
| `choose` | `title`, `min`, `max`, `options:[{index,kind,label,cardId?/playerId?}]` | `{"indices":[0,2]}` |
| `chooseEntity` | same as `choose` (cards/players for an effect) | `{"indices":[1]}` |
| `chooseAbility` | same; only sent when a card has 2+ abilities | `{"indices":[0]}` or `[]` to cancel |
| `reveal` | `title` (the resolving card's name, else Forge's text), `message` (Forge's text), `cardId?` (the resolving card), `options` (the revealed / looked-at cards, in order) | anything, e.g. `{"indices":[]}`: Forge waits until the player has seen them |
| `order` | `title`, `options` (current order), `canRemember?` | `{"indices":[2,0,1]}` (all indices). When offered, add `"remember":true` to let Forge reuse this order for matching decisions. Defaults to false. |
| `number` / `text` | `title`, `message`, `initial`; Forge's number questions (X costs) add `stepper:true`, `min`, `max` (-1 = no limit), `affordable?` (largest X you can pay now, from Forge's mana estimate) | `{"value":"3"}`, `{"value":null}` = cancel |
| `assignCombatDamage` | `attackerId`, `damage`, `targets:[{cardId,lethal}]` (blockers in order), `ordered`, `defenderId` (-1 = no trample: can't assign to the defender), `defenderIsPlayer` | `{"assignments":{"40":3,"-1":2}}` (-1 = defender). Total must equal `damage`; if `ordered`, a blocker gets damage only after earlier ones have `lethal`; the defender only after all blockers have lethal. Invalid or `{}` = Forge's default. |
| `arrange` | `title`, `options` (the movable cards only, e.g. the scried cards), `topOK`, `bottomOK` | `{"top":[i,...],"bottom":[i,...]}` every option exactly once; first in `top` = top card. Invalid = no change. |
| `assignAmount` | `amount`, `label`, `options` | `{"amounts":[2,3]}` (same order as options). `{}` = spread evenly. |

Option `kind`s: `card` (has `cardId`), `player` (`playerId`), `ability` (`cardId` of its card), `stackItem` (`stackId`), `text`.
Card options are labelled by name only if Forge lets your player see the card (otherwise "Hidden card").
An invalid or missing answer falls back to the default / minimum.

### Popups and signals
`{"type":"message","message":"...","title":"..."}`, `{"type":"error",...}` (also used when an action was invalid),
`{"type":"alertUser"}` (it's your priority: flash/beep), `{"type":"flashIncorrectAction"}` (that click wasn't allowed).

### End
`afterGameEnd` / `finishGame` from Forge, then our `gameOver`: `{"type":"gameOver","draw":false,"winner":"...","turns":29}`.

## Screen → server: `action`
`{"type":"action","action":"<name>", ...}`

| action | Extra fields | What it does |
|---|---|---|
| `ok` | | Press OK / pass priority / Keep / confirm attackers or blockers / **Auto**-pay mana |
| `cancel` | | Press Cancel / End Turn / Mulligan / Undo (depends on the `buttons` label) |
| `selectCard` | `cardId` | Click a card: play/cast it, pick it as a target, declare it as attacker/blocker, **tap it for mana while paying** |
| `selectPlayer` | `playerId` | Click a player (target, attack target) |
| `selectStackItem` | `stackId` | Click a spell/ability on the stack |
| `useMana` | `color` (`"G"`, ...) | Spend floating mana of that color from your pool |
| `alphaStrike` | | Declare all possible attackers |
| `undo` | | Undo the last undoable action (e.g. tapping a land) |
| `concede` | | Concede |
| `setPhaseStops` | `myTurn:[...]`, `othersTurns:[...]` | Which phases stop for you (PhaseType names). Default: `MAIN1`, `MAIN2` on your turn; `END_OF_TURN` on others'. Other phases are auto-passed. Attacks, blocks, targets and questions always stop. |
| `reorderHand` | `cardId`, `index` | Move a card in your hand (Forge keeps the order) |
| `setAutoPass` | `enabled` | Pass priority automatically whenever you have nothing you could do (default on, like Arena) |
| `setPassAfterCast` | `enabled` | Arena-style: pass priority once right after your own spell or ability goes on the stack (Forge gives the caster priority first). Client default on, off under full control |
| `passUntilEndOfTurn` | | Pass now and keep passing until the end of the turn (Forge's End Turn without its undo step) |
| `passUntilStackEmpty` | | Pass now and keep passing until the stack is empty (Forge's stack yield; interrupts still stop it) |
| `emote` | `emote`: one of `hello`, `gg`, `nice`, `thinking`, `oops`, `wow` | Sent to every screen as `{"type":"emote","playerId":0,"emote":"gg"}` |
| `cancelYield` | | End the active yield (Forge's Cancel on its waiting prompt) |
| `setYieldOptions` | `interrupts:{attackers,opponentSpell,targeting,triggers,reveal,massRemoval}` (booleans, any subset), `disableAutoYields?`, `clearAutoYields?` | Forge's yield interrupt preferences for this seat, and its auto-yield lists |
| `autoYield` | `stackId`, `mode` | Forge desktop's stack menu for that ability: `yield` = always pass for it; `yes` / `no` = your optional trigger is always accepted / declined (and passed); `off` = ask again |
| `dev` | `op` + its fields (below) | **Test table only** (game config `"dev": true`, local games): Forge's developer tools. Refused in any other game. |

`dev` ops: `addCard` (`name`, `playerId`, `zone`: Hand / Battlefield / Graveyard / Exile / Library (top), `count` 1-30,
`tapped`, `sick`; straight onto the battlefield, no "enters" triggers) · `setLife` (`playerId`, `life`) · `mana`
(`playerId`: seven of each colour and seven colourless) · `untapAll` · `saveBoard` (answered with
`{"type":"devBoard","text":"..."}`, Forge's game-state text) · `loadBoard` (`text` or `file`; Forge only applies a board
safely at the start of a turn, so the Test table restarts the game instead).
A game config may also name a `board` file: it is put in place by Forge's start-of-game hook, after the opening hands
(format: `content/devtests/README.md`).

## Threading note (server side)
Actions are executed on their own thread. Forge may ask a question (request) *during* an action, and the reader thread
must stay free to receive the reply. (Running actions on the reader thread caused a deadlock in testing.)

## Tested (2026-11-20, scripted clients)
- 1 human vs 1 AI: lands, spells (auto-pay and **manual tapping**: 31 lands clicked), targets, attacks, choose/order requests, full game.
- **2 humans + 1 AI** (Commander): full 29-turn game, both seats acting, 0 server errors.
- Hidden information: no screen ever received another player's hand.
- 2026-11-24 (Windows): visibility follows Forge's rules; opponents' hand cards are only sent while Forge reveals them
  (checked by `scripted_human.py`), library cards only during searches (Unity `SearchesTheLibraryThroughTheCardPicker`).

## Lobby (online games, v2)

An online game (one with a join code, not a Campaign fight) waits in a lobby once screens connect.
`join` may come without `deckText`.

- Server → client `{"type":"lobby","mode":"Commander","you":2,"seats":[{"seat":1,"name":"Host","deckName":"..","commander":"..","bracket":3,"ready":true,"connected":true,"ai":false}, ...]}`,
  sent to every screen whenever someone joins, picks a deck or changes ready. Empty seats have `"name":"Waiting for a player"`.
- Client → server `{"type":"lobbyDeck","deckText":"..","deckName":"..","commander":"..","bracket":3}`: the deck to play (clears ready).
- Client → server `{"type":"ready","ready":true}`.
- A seat's optional bracket is a client estimate relayed by the host. Missing or zero means unrated.
  The current estimator checks Forge's card and combo lists for brackets 2 through 4. It does not decide intent or deck legality.
- `lobby` also carries `"canStart":true` once everyone present has a deck and is ready, the host is there and there
  are at least two players (people or AI).
- Client → server `{"type":"lobbyStart"}` (host only, i.e. the screen on the host's PC): start now with the players here.
- Server → client `{"type":"lobbyStart"}` when the game starts: every seat taken and everyone ready, or the host pressed
  start. Seats nobody took are dropped (an Overlord's life is recounted: 30 per hero). The game follows as usual.
- Players can join until the game starts (first free seat; the host's seat is for the host's own screen). A player who
  disconnects frees their seat. If the host disconnects, everyone gets `{"type":"error","title":"The host left",..}`
  and the engine stops. A join after the start, with the wrong code or to a full table gets an `error` and is closed.

### Chat, profiles, deck checks and seats (lobbyV2)

An engine with `"lobbyV2": true` in `hello` also understands and sends the following. Everything is additive:
an older client ignores what it doesn't know and still picks a deck, says ready and starts.

- Each `lobby` seat also has `"state"` (`player|ai|open|closed`), `"deckState"` (`none|checking|ok|problem`, for taken
  seats), `"boss":true` for the Overlord and an optional `"profile"`; `lobby` has `"host"`, the host's seat number.
- `join` may carry `"profile"`, and `{"type":"lobbyProfile","profile":{..},"name":"Ana"}` replaces it (`name` optional):
  `{"picture":{"card":"Omnath, Locus of Mana","set":"WWK","number":"109"},"banner":{"card":".."},"border":"laurel","title":"keeper"}`.
  All fields are optional. Names and ids only, never image data or paths; the engine copies known fields and drops
  malformed ones. Screens show their default for an id they don't know. Player names are cut to 24 letters.
- Every picked deck is checked with Forge's Commander rules. The owner alone gets
  `{"type":"lobbyDeckCheck","seat":2,"ok":false,"problems":[".."]}`. `ready` only counts with an accepted deck; sent during
  the check, it counts once the deck passes. A deck picked for the computer reports to the host.
- `{"type":"lobbyChat","text":".."}` is sent on to everyone as `{"type":"lobbyChat","seat":2,"name":"Ana","text":".."}`:
  one line, 300 letters, at most 8 per player in 10 seconds. A player who joins gets the last 50 lines.
- `{"type":"lobbyNote","note":"joined|left|removed","name":"Ana"}`, and `"note":"tableChanged"` when a seat change
  took back everyone's ready.
- Host only: `{"type":"lobbySeat","seat":3,"to":"open"}`, `"closed"`, or `"ai"` with `deckText`, `deckName`, `commander` and
  `bracket`. A player in that seat gets an `error` and is disconnected. Any seat change clears everyone's ready. The
  host's own seat and the Overlord's can't change.

Friends and invites (an older engine doesn't answer `look`; the screen then joins without showing who invites):

- First line `{"type":"look","code":".."}` instead of `join` asks who is here without taking a seat. The answer is
  `{"type":"table","mode":"Commander","name":"Dan","profile":{..},"open":2,"invited":true,"code":".."}`, or an `error`; then the
  connection closes. `open` counts free seats.
- Finding a friend's table without a code: the host's `join` carries `"hostId"` (20 to 64 letters and digits, made once per
  PC), which `lobby` passes on. A friend's game answers `{"type":"lobbyFriend","key":".."}`: a secret it made for that host
  alone. Only the host's screen gets it, as `{"type":"lobbyFriend","seat":2,"key":".."}`, and remembers it.
- The host's screen says whom it knows and invites: `{"type":"lobbyFriends","known":[keys],"invited":[keys]}` (replaces the
  earlier lists). A friend's game in the menu sends `{"type":"look","friend":key}` to the last address it knew: the host's
  screen gets `{"type":"lobbyFriendSeen","key":key}`; `invited` and `code` are given only to someone invited. Unknown keys get an
  `error`.

`tools/lobby_test.py` checks all of this against the real engine.

### Optional public seat appearance (seatCosmeticsV1)

A compatible host advertises `"seatCosmeticsV1": true` in `hello`. The client may attach the following
optional `cosmetics` object to its existing `join` or `lobbyDeck` message:
`{"mat":"astral","icon":"owl","sleeve":"moonveil"}`. All IDs refer to built-in art:
mat `stone|astral`, icon `plain|owl`, sleeve `compass|tideweave|emberglass|moonveil`. Values are case-sensitive.
Unknown values use stone/plain/compass; a non-object or absent field means no shared style. No field
identifies a player, account, deck, file, path, custom image, hidden card, or other preference.

The host sanitizes, then attaches the choice to the submitting connection's authenticated seat only.
A Commander host with a verified saved launch deck can submit its appearance in the initial join;
if the deck cannot be verified, or a Campaign fight uses a staged hero deck, profile defaults apply.
A changed lobby deck replaces its appearance (including clearing a prior choice when absent).
Occupied human lobby rows may carry `cosmetics`. In a network match with at least two human seats,
the same optional object is included only on already-public registered player rows in full state
snapshots. Match player IDs are supplied by Forge; they are not lobby numbers, names, or client claims.
A rejoining screen obtains a full current snapshot, not another opportunity to change the seat's style.

Receivers can ignore the extension or hide opponent cosmetics. A playmat accent belongs to its owner's
seat, not the whole table; the sleeve may be shown on the existing anonymous library pile and must
not replace a revealed face or imply knowledge of hidden cards. No gameplay actions, legal choices,
zone contents, deck transmission, or Forge rules change.
