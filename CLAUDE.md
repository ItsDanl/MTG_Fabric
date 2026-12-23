# MTG Fabric — notes for Claude (read first)

Free, private, non-commercial Magic: The Gathering game for friends. **Never add monetization of any kind.**
Unity (C#) is the client; Forge (Java, GPL-3.0) is the authoritative rules engine, cards and AI.
Repo: https://github.com/ItsDanl/MTG_Fabric (**public** since 2026-12-08, open source). Branch `main`.
Never commit secrets, local paths or logs. Releases on this repo carry friends' updates (see "Updates" below).

The user is an experienced developer but **new to Unity and has never used Java**: explain Unity/Java
decisions in plain words, give exact commands (PowerShell unless noted), warn before anything destructive.
Plan larger steps briefly, then do the work.

**Start here:** `DEVELOPMENT_STATUS.md` (current phase, build steps, test results, next tasks) and
`docs/DIRECTIVE.md` (the user's full development directive). `docs/HANDOFF.md` is the history of the cloud → PC
handoff. Keep `DEVELOPMENT_STATUS.md` updated.

## Architecture (decided — don't redesign without a demonstrated need)
- **Forge = authority.** Rules, stack, mana, combat, AI, decisions all happen in Forge. Unity only renders
  the state Forge sends and sends player actions back. Never assume an action succeeded.
- **Human input = "Option B":** Forge's own `PlayerControllerHuman` (from `forge-gui`) drives human seats;
  our `JsonGuiGame` (implements Forge's `IGuiGame` via `AbstractGuiGame`) turns every screen call into JSON.
  Do not rebuild Forge's decision system in C#.
- **Protocol:** JSON Lines over TCP on localhost (default port 7777). v1 = AI-only stream (`GameServer`),
  v2 = humans (`human/HumanGameServer`). Spec: `docs/PROTOCOL.md`. Extend it, don't replace it.
- **Forge is vendored unchanged** in `vendor/forge/` (git-ignored, downloaded separately) **except our three
  patches** in `patches/` (shared turns with individual life; per-turn life-loss cap; free Commander mulligan). Apply with
  `bash tools/apply-forge-patches.sh` (Git Bash). Never edit Forge files directly — add a new numbered patch.
- **Our content** (custom cards, boss emblems) lives in `content/custom_cards/` in Forge script format,
  loaded by `CustomContent.java`. Never mixed into Forge's folders.
- Card images: Scryfall, downloaded on first use and cached. Never bundle images.
- Deck import: Moxfield "Export for MTG Arena" text (`DeckText.java` already parses it).

## Pinned versions
- Forge: https://github.com/Card-Forge/forge commit `24b9d9660371331996bd8e8b897072e05f9962cc`
  (Maven multi-module; we need `forge-core`, `forge-game`, `forge-ai`, `forge-gui` + `forge-gui/res` data).
- Java: Forge and the bridge compile with `--release 17`. The dev PC uses JDK 25 (works); keep `release 17`.
- Unity: **6000.3.2f1** (Unity 6.3 LTS), installed in `D:\Unity`. Project in `unity/`; our code in `unity/Assets/MTGFabric/`.
- Build the Java side with `.\tools\build-bridge.ps1` (Forge → ~/.m2, then `bridge/pom.xml` → `bridge/target/mtg-bridge.jar`).

## Things that will bite you
- Forge's POMs use a `${revision}` version placeholder: install Forge with the flatten plugin (`build-bridge.ps1`
  does) or the bridge build can't resolve Forge.
- Unity UI is built from code (uGUI + TextMeshPro); `FabricApp` boots itself on Play (no scene wiring).
  TMP essential resources are imported by `MTGFabric.EditorTools.ProjectSetup` (run it without `-quit`).
- Unity tests: EditMode (pure logic) and PlayMode `VerticalSliceTest` (starts real Forge, clicks the real UI).
- `tools/dev-build.sh` and `tools/dev-stubs/` exist **only** because Claude's cloud workspace couldn't
  reach Maven Central. On this PC, use Maven with the real libraries; don't use the stubs.
- Headless startup needs Forge's TypeLists.txt etc. — see `HeadlessMatch.startEngine` (AI tools) and
  `HumanGameServer` (uses Forge's `FModel.initialize`). Without TypeLists, basic lands make no mana.
- `HeadlessGuiBase` appends `/` to the assets path; check paths work with Windows backslashes.
- Patch files must keep LF line endings (`.gitattributes` enforces this). If `git apply` fails, check CRLF first.
- Actions from the client run on their own thread (`ClientConnection.actionThread`) — running them on the
  socket reader thread deadlocks Forge. Keep it that way.
- Two Forge preferences are switched on in `HumanGameServer`: `UI_SHOW_ACTIONABLE_HIGHLIGHTS` and
  `UI_SHOW_AUTOTAP_PREVIEW` (without them the `selection` message has no playable/auto-tap info).

## Checking the screens
- **Menu work** (start screen, mode and setup pages, lobby, invites, Personalize, decks, deck editor, art picker, settings,
  results, loading and error screens): run `.\tools\menu-tour.ps1`.
- **Match-screen work** (table, questions, and everything opened over a match, also its settings): run
  `.\tools\ui-tour.ps1 -Only match`.
- **Both affected, or before a release:** run the full tour, `.\tools\ui-tour.ps1`. Both are affected when you change a
  component or style that menus and matches share. A change to one label or button on a menu is menu work.
- Read `build\ui-tour\latest\summary.md`, then open only the pictures in `build\ui-tour\latest\changed` and the new ones.
  Fix every `failed`, `missing` or `unreachable` screen, or report it. "Look at these" lists hints to check by eye.
- A new or renamed screen gets its line in `tools/ui-tour-screens.csv` in the same change.
- The tours run hidden and silent. Drive the game by hand only for what they can't show: movement, timing, sound, the Esc
  key, and whether a screen looks good and is clear. How it all works: `docs/UI_TOUR.md`.

## Updates (friends' copies)
- Preferred with Unity closed: double-click `Update friends.cmd`, or run `.\tools\release.ps1`
  for a local tested package. For a requested public update use `.\tools\release.ps1 -Publish`.
  To reuse that exact package, run `.\tools\release.ps1 -Resume <run-id> -Publish`.
  This verifies package hashes, checks uploaded sizes before changing latest.json, then reads it back.
  See README.md for paths. GitHub Releases and source pushes are separate.
- Unity menu **MTG Fabric › Publish update**: build → `tools/package-windows.ps1` (full zip + `game`/`engine` update zips +
  `version.json`) → `tools/publish-update.ps1` (GitHub releases `game-<ver>`, `engine-<ver>`, and `updates/latest.json`).
  Needs the GitHub CLI (`gh auth login`).
- In the game: Settings › Updates (`Engine/Updater.cs`): checks `latest.json`, downloads, a PowerShell script swaps the
  files after the game closes and restarts it. Game version = package time (UTC, `yyyy.MM.dd.HHmmss`); engine version =
  Forge commit + Java version. Updating Forge itself happens on the dev PC, never on friends' PCs.

## Git rules
Meaningful commits; end messages with the attribution lines your harness specifies. **Ask before pushing.**
Never commit `vendor/forge/`, `build/`, Unity `Library/`/`Temp/`/`Logs/`/`UserSettings/`, secrets or local paths.
