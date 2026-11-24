# MTG Fabric — development status

_Last updated: 2026-11-24 (first session on the Windows PC; library-search fix)._

## Current phase
**Phase 0 (audit) — done. Phase 1 (Unity foundation) — first vertical slice working end to end.**
Next: finish Phase 1 hardening, then Phase 2 (playable Commander table).

## Environment (verified on the dev PC)
| Tool | Version | Notes |
|---|---|---|
| Java | Temurin **25.0.1** (JAVA_HOME) | Builds Forge and the bridge with `--release 17`. JDK 17/21 also installed, not needed. |
| Maven | 3.9.16 | Installed to `%USERPROFILE%\tools\apache-maven-3.9.16` (on user PATH). winget no longer has Maven. |
| Unity | **6000.3.2f1** (Unity 6.3 LTS) | In `D:\Unity`. Windows Mono build support only (no IL2CPP module) — fine for now. 6000.4.6f1 also installed, unused. |
| Python | 3.11 | For `tools/scripted_human.py`. |
| Forge | `24b9d966…` (2.0.17-SNAPSHOT) | Shallow fetch into `vendor/forge`, both patches apply cleanly. |

## Build instructions
```powershell
# Once: get Forge at the pinned commit (shallow = ~700 MB instead of the full history)
mkdir vendor/forge; cd vendor/forge; git init; git remote add origin https://github.com/Card-Forge/forge.git
git fetch --depth 1 origin 24b9d9660371331996bd8e8b897072e05f9962cc; git checkout FETCH_HEAD; cd ../..
& "C:\Program Files\Git\bin\bash.exe" tools/apply-forge-patches.sh

# Java side (Forge into ~/.m2 the first time, then the bridge jar)
.\tools\build-bridge.ps1

# Unity: one-time setup (TextMeshPro resources, main scene, player settings)
& "D:\Unity\6000.3.2f1\Editor\Unity.exe" -batchmode -nographics -projectPath unity -executeMethod MTGFabric.EditorTools.ProjectSetup.Run
# Then open unity/ in Unity Hub and press Play — or build the .exe:
& "D:\Unity\6000.3.2f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod MTGFabric.EditorTools.BuildWindows.Run
```
Pressing Play starts the Java server automatically (1 human = green-omnath vs AI = eldrazi-kozilek for now).
Other decks until there is a deck menu: set `MTGFABRIC_DECKS` (deck files separated by `;`, relative to the repo, yours first)
before starting Unity, e.g. `$env:MTGFABRIC_DECKS="bridge/test-decks/test-library-search.txt;bridge/test-decks/eldrazi-kozilek.txt"`.
Logs: `%USERPROFILE%\AppData\LocalLow\MTG Fabric\MTG Fabric\Logs\` (`forge-server-*.log`, `protocol-*.log`).

## Test results (2026-11-24, Windows)
| Test | Result |
|---|---|
| Forge Maven build on Java 25 | ✅ |
| `HeadlessMatch` AI vs AI | ✅ winner after 17 turns, both players cast spells (8 / 6) |
| `HumanGameServer` + `scripted_human.py` (auto-pay) | ✅ full game, 0 protocol errors |
| same with `--manual-mana` | ✅ full game, 13 manual payments, 0 errors |
| `TeamBattleTest` coop + Unbreakable emblem, 2 games | ✅ heroes won both; boss lost **max 5 life per turn** (patch 0002); individual hero life (patch 0001) |
| Unity EditMode tests (protocol, session, settings) | ✅ 11 / 11 |
| Unity PlayMode `VerticalSliceTest` (real Forge) | ✅ start Forge → state → render → click OK / answer dialog → click land → land on battlefield (state + UI) → cast a spell (with a target if needed) with Auto-pay → resolves |
| Unity PlayMode combat | ✅ attack by clicking a creature, block by clicking a creature; both appear in `state.combat` and on the cards |
| Unity PlayMode library search (Sakura-Tribe Elder) | ✅ library cards reach the client, card picker popup, pick → land enters tapped, library hidden again (2 runs in a row) |
| Windows player build + launch | ✅ builds in ~30 s; receives game state 16 s after launch |
| Crash safety | ✅ hard-killing the game ends the Java server (`--parent-pid` watchdog) |

Run the Unity tests: `Unity.exe -projectPath unity -runTests -testPlatform EditMode|PlayMode -testResults <file>.xml`
(PlayMode opens a window; set `MTGFABRIC_SCREENSHOTS=<folder>` to save screenshots).

## Architecture (current)
- **Java (`bridge/`)** — unchanged design: Forge authoritative, `HumanGameServer` + `JsonGuiGame` (Option B), protocol v2.
  New: `bridge/pom.xml` (Maven), `--parent-pid` option.
- **Unity (`unity/Assets/MTGFabric/`)**
  - `Scripts/Runtime/Protocol` — typed messages + parser/builders (pure C#, unit-tested).
  - `Scripts/Runtime/Engine` — `ForgeServerSettings` (find repo/Java/jar), `ForgeServerProcess` (start/kill Java, log, READY/timeout/crash detection), `ForgeConnection` (TCP, reader + writer threads, queue to main thread).
  - `Scripts/Runtime/Game/GameSession` — client picture of the game, built only from Forge messages; actions only send.
  - `Scripts/Runtime/UI` — uGUI built from code: `TableScreen` (focus-style table), `CardWidget`, `RequestDialog` (all request kinds), `Ui`/`Theme`.
  - `Scripts/Runtime/App/FabricApp` — boots itself on Play, owns process/connection/session, status & error screens.
  - `Scripts/Editor` — `ProjectSetup`, `BuildWindows`. `Tests/EditMode`, `Tests/PlayMode`.

## Completed
- Phase 0 audit: repo, docs, Forge pin, patches, protocol, human input, emblem regression — all verified on Windows.
- Maven build for the bridge (`bridge/pom.xml`, `tools/build-bridge.ps1`); README's missing `human-classpath.txt` issue is obsolete.
- Unity project, packages (uGUI/TMP, Newtonsoft JSON, Test Framework), assemblies, scene, build settings.
- Vertical slice: Forge process management, TCP client, protocol parsing, real board rendering, highlights
  (playable / auto-tap / selectable / chosen, with text badges), prompt + Forge's buttons, request dialog,
  inspector on hover, stack, history, phase ladder, token piles, floating-mana buttons, Space / Z shortcuts.

## Incomplete / known gaps
- **Damage assignment UI**: `assignCombatDamage` shows the situation and lets the player accept Forge's standard split; custom splits not yet.
- **No card images yet** (Scryfall + cache = Phase 3). Cards are text frames.
- **Deck choice is hard-coded** (test decks); no menu, no Moxfield import UI yet.
- **No reconnect**: a lost connection shows an error screen with "Try again" (restarts the game). Forge can't resume a game in progress yet.
- Graveyard / exile counts shown but not browsable. Combat is shown as labels (ATTACKING / BLOCKED / BLOCKING); arrows come with the UI pass.
- Poison counters, commander tax, phase-stop settings UI: not in the protocol/UI yet.
- `HumanGameServer` doesn't expose coop rules / emblems (only `TeamBattleTest`) — needed for Phase 4/5.
- Protocol additions planned: `arrange` (Scry browser), destination hints (Cultivate), combat info, poison, `event` messages for animations in v2.
- Bundled Java runtime + self-contained build (Phase 7). Currently the build finds Forge in this repo.
- Emblems other than Unbreakable not re-run on Windows yet (Phase 4 will test all 7 in real games).
- JDK 25 prints a harmless "restricted method / native access" warning at server start.

## Known bugs
- Fixed 2026-11-24: choosing cards outside the battlefield/hand (library searches such as Sakura-Tribe Elder,
  graveyard/exile picks) showed nothing. Root cause: the bridge used its own "only your hand" visibility rule instead of
  Forge's, so cards Forge temporarily shows the player never reached the client, and the client had no place to show them.
  The bridge now uses Forge's `canBeShownToAny`; the client shows a card picker popup for selectable cards not on the table.
- Fixed 2026-11-24: `selection.chosenIds` mixed card and player ids (e.g. the defending player during attack
  declaration showed up as card id 1). Now split into `chosenIds` (cards), `chosenPlayerIds`, `chosenStackIds`.
- None open from this session. (Fixed: `HumanGameServer` worked; `TeamBattleTest` failed on a fresh clone because `build/` didn't exist — `build-bridge.ps1` now creates it.)

## Roadmap (next concrete tasks)
1. **Phase 1 finish:** start screen (deck selection from files, seats), protocol `event` messages in v2 for history/animations,
   protocol version handshake test against wrong server, connection-loss test.
2. **Phase 2:** combat in the protocol (attackers, blockers, attack targets) + attack/block UI; graveyard/exile/command browsers;
   full damage-assignment UI; poison/commander tax/counters on players; phase-stop settings; hand fan + hover lift;
   targeting arrows; zone-change animations; multiplayer (3–4 player) layout.
3. **Phase 3:** Scryfall image cache, Moxfield import UI with validation (DeckText already parses), Table & Windows views, settings persistence.
4. Phases 4–7 as in `docs/DIRECTIVE.md`.
