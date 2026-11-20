# Bridge ⇄ Unity protocol (version 1)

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
  "gameOver": false,
  "players": [ /* one per player, see below */ ],
  "stack": [                        // top of the stack first
    {"id": 812, "text": "Kozilek, the Great Distortion - ...", "sourceCardId": 100, "controllerId": 0}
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
  "summoningSick": false,
  "token": false,
  "commander": false,       // see "Known quirks"
  "damage": 0,              // damage marked this turn
  "controllerId": 0,
  "ownerId": 0,
  "attachedToId": 57,       // only if attached (Auras, Equipment)
  "counters": {"P1P1": 2}   // only if it has counters; key = Forge counter name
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
- **Hidden information:** v1 shows every player's hand (it's for AI vs AI testing). From v2, each client only sees its
  own hand, and `libraryCount` stays public.

## Testing without Unity
```bash
java -cp "<classpath>" mtgbridge.GameServer vendor/forge/forge-gui/res --delay-ms 100 deckA.txt deckB.txt
python tools/watch_game.py 7777      # in a second terminal
```
