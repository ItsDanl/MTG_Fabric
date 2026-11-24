# MTG Fabric — development status

_Last updated: 2026-11-24._

## Current phase
**Phases 0–1 done; Phase 2 (playable Commander table) mostly done; Arena-style UI pass in progress.**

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
Press Play: the start menu lists your decks (imported from Moxfield, saved in `%USERPROFILE%\AppData\LocalLow\MTG Fabric\MTG Fabric\Decks`)
and the repo's test decks; pick 1–3 AI opponents and Start. Unity starts the Forge server itself.
Logs: `%USERPROFILE%\AppData\LocalLow\MTG Fabric\MTG Fabric\Logs\` (`forge-server-*.log`, `protocol-*.log`).

## Test results (2026-11-24, Windows)
| Test | Result |
|---|---|
| Forge Maven build on Java 25 | ✅ |
| `HeadlessMatch` AI vs AI | ✅ winner after 17 turns, both players cast spells (8 / 6) |
| `HumanGameServer` + `scripted_human.py` (auto-pay) | ✅ full game, 0 protocol errors |
| same with `--manual-mana` | ✅ full game, 13 manual payments, 0 errors |
| `TeamBattleTest` coop + Unbreakable emblem, 2 games | ✅ heroes won both; boss lost **max 5 life per turn** (patch 0002); individual hero life (patch 0001) |
| Unity EditMode tests (protocol, session, settings, combat) | ✅ 12 / 12 |
| Unity PlayMode suite (real Forge, clicks the real UI) | ✅ 6 / 6: land + spell with target, library search + graveyard popup, attack + block, commander cast + tax, hand reorder by drag + full control, 4-player game from the menu |
| Unity PlayMode `VerticalSliceTest` (real Forge) | ✅ start Forge → state → render → click OK / answer dialog → click land → land on battlefield (state + UI) → cast a spell (with a target if needed) with Auto-pay → resolves |
| Unity PlayMode combat | ✅ attack by clicking a creature, block by clicking a creature; both appear in `state.combat` and on the cards |
| Unity PlayMode library search (Sakura-Tribe Elder) | ✅ library cards reach the client, card picker popup, pick → land enters tapped, library hidden again (2 runs in a row) |
| Windows player build + launch | ✅ builds in ~30 s; receives game state 16 s after launch |
| Crash safety | ✅ hard-killing the game ends the Java server (`--parent-pid` watchdog) |

Run the Unity tests: `Unity.exe -projectPath unity -runTests -testPlatform EditMode|PlayMode -testResults <file>.xml`
(PlayMode opens a window; set `MTGFABRIC_SCREENSHOTS=<folder>` to save screenshots).

## Architecture (current)
- **Java (`bridge/`)**: Forge authoritative, `HumanGameServer` + `JsonGuiGame` (Option B), protocol v2 (`docs/PROTOCOL.md`).
  Maven build (`bridge/pom.xml`), `--parent-pid`, visibility via Forge's `canBeShownToAny`, combat, player counters,
  `deckReport`, turn-flow actions mapped onto Forge's `YieldController`.
- **Unity (`unity/Assets/MTGFabric/`)**
  - `Scripts/Runtime/Protocol`: typed messages + parser/builders (pure C#, unit-tested).
  - `Scripts/Runtime/Engine`: `ForgeServerSettings`, `ForgeServerProcess` (start/kill Java, logs, READY/timeout/crash), `ForgeConnection` (TCP, reader/writer threads).
  - `Scripts/Runtime/Game/GameSession`: the client picture of the game, built only from Forge messages; actions only send. Stops / full control / auto-pass settings.
  - `Scripts/Runtime/Cards`: `CardImages` (Scryfall, disk cache, rate limit), `DeckLibrary` (deck files, Moxfield import).
  - `Scripts/Runtime/UI`: uGUI built from code: `MenuScreen`, `TableScreen`, `CardWidget`, `HandCard`, `RequestDialog`, `Icons`, `Ui`/`Theme`.
  - `Scripts/Runtime/App/FabricApp`: lifecycle, menu → game → menu, status/error screens, keyboard.
  - `Resources/Fonts`: icon fonts (Mana, RPG Awesome; licences in `LICENSES.md`).

## Completed
- Phase 0 audit: everything verified on Windows (Forge build, patches, protocol, human input, emblem regression).
- Phase 1: Unity project, Forge process management, TCP client, protocol parsing, error handling.
- Phase 2 (playable table): real board, highlights, prompts and Forge's buttons, all request kinds, targeting,
  casting with Auto-pay and manual tapping, stack, combat (attack/block by clicking; labels on cards), library
  searches and any off-table picks (popup), graveyard/exile popups, inspector, poison / commander tax / commander damage.
- Phase 3 (part): Scryfall card images, start menu with Moxfield import and Forge deck validation, 2–4 player games.
- Phase 4 (part): Eldrazi Overlord (you + AI allies / friends vs one AI boss, coop turns, 30 life per hero, emblem difficulty).
- Phase 6 (part): online play: host (network bind, join code, friends' decks sent with `join`) and join from the menu.
  Tested with two scripted clients + AI over the network path: wrong code refused, full game, hands private.
- Arena pass (part): stops on the phase bar, Ctrl full control, auto-pass when nothing to do, Space/Enter/Shift+Enter/Z,
  fanned hand with hover lift, drag to play, drag to reorder, icons instead of words, history = what was played.

## Incomplete / known gaps
- Arena pass, still to do: arrows for targets/attacks, drag a blocker onto an attacker, one big context button with short
  labels, library/graveyard/exile as piles, play animations, token images (Scryfall token lookup), multiplayer layout polish.
- Damage assignment: only Forge's standard split can be accepted; custom splits not yet.
- `arrange` request for Scry/Surveil (two-zone browser) and Cultivate-style destination hints.
- No reconnect: a lost connection shows an error screen with "Try again" / "Menu". Online: if a friend drops,
  the game continues with their seat idle (Forge waits on their decisions). Reconnect needs server support (planned).
- Horde mode: needs the hordemagic decklist and rules decisions (see questions for the user).
- Overlord: the boss uses a normal Eldrazi Commander deck; the "3 Eldrazi commanders" design and final emblem sets per
  difficulty are open decisions.
- `HumanGameServer` doesn't expose coop rules / emblems yet (Phase 4/5). Emblems other than Unbreakable not re-run on Windows.
- Bundled Java runtime + self-contained build (Phase 7).
- JDK 25 prints a harmless "restricted method / native access" warning at server start.

## Bugs fixed this session (root causes)
- Off-table picks (library search) showed nothing: the bridge used its own visibility rule instead of Forge's.
- `selection.chosenIds` mixed card and player ids: split by kind like `targets`.
- Auto-pass "off" was ignored: `PlayerControllerHuman.setYieldPref` only refreshes; the per-player value belongs in
  `YieldController.setPref`.
- Inspector text kept stale state; image overlapped text (AspectRatioFitter overrides anchors).

## Roadmap (next concrete tasks)
1. Arena pass: arrows, drag-to-block, context button, zone piles, animations, token images.
2. Damage assignment UI; `arrange` (Scry/Surveil) browser.
3. Table and Windows views (Phase 3), settings persistence.
4. Phases 4–7 as in `docs/DIRECTIVE.md`.
