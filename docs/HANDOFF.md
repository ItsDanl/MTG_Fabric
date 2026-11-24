# Handoff: cloud workspace → local Windows PC (2026-11-24)

Written by Claude in the claude.ai cloud workspace for the Claude running on the user's Windows PC.
Read `CLAUDE.md` first, then this file, then `docs/DIRECTIVE.md`.

## Part A — for the user (one-time setup, ~20 minutes)
Run these in **PowerShell**. Install anything missing first:
- **Git for Windows** (includes Git Bash, needed for our `.sh` scripts): https://git-scm.com/download/win
- **JDK 21** (Eclipse Temurin): https://adoptium.net — tick "Set JAVA_HOME" in the installer.
- **Maven**: `winget install Apache.Maven` (or let Claude install it).
- **Unity 6 LTS** via Unity Hub, with the "Windows Build Support (IL2CPP)" module.
- **Claude Code**: https://docs.anthropic.com/en/docs/claude-code/overview

Then:
```powershell
cd $HOME\Documents            # or wherever you keep projects
git clone https://github.com/ItsDanl/MTG_Fabric.git
cd MTG_Fabric
claude                        # starts Claude Code in this folder
```
First message to Claude Code:
> Read CLAUDE.md, docs/HANDOFF.md and docs/DIRECTIVE.md, then start Phase 0 from the directive.
> Create the Unity project yourself (Unity Hub is installed).

Check it worked: `java -version` shows 21, `mvn -v` shows a version, `git --version` works.

## Part B — for local Claude: first tasks, in order

### B1. Get Forge (≈1 GB download, ~5 min)
```powershell
git clone https://github.com/Card-Forge/forge.git vendor/forge
git -C vendor/forge checkout 24b9d9660371331996bd8e8b897072e05f9962cc
bash tools/apply-forge-patches.sh        # in Git Bash, or: & "C:\Program Files\Git\bin\bash.exe" tools/apply-forge-patches.sh
```
Expected: `applied: patches/forge-0001-...` and `applied: patches/forge-0002-...`.
If `git apply` fails: check that the patch files have LF endings (`.gitattributes` should ensure it).
(The cloud used a sparse checkout; a full clone is simpler here. `vendor/forge/` is git-ignored.)

### B2. Build Forge with Maven (replaces `tools/dev-build.sh`)
```powershell
cd vendor/forge
mvn -pl forge-gui -am install -DskipTests     # builds forge-core, forge-game, forge-ai, forge-gui into ~/.m2
```
Then create `bridge/pom.xml` (our module, NOT inside vendor/forge) that depends on
`forge:forge-gui` (+ `forge-ai`) at the version Forge's pom resolves (`${revision}` = versionCode+snapshotName;
read it from `vendor/forge/forge-gui/target/*.jar` name or `mvn help:evaluate -Dexpression=project.version`),
plus `com.google.code.gson:gson`. Source dir `bridge/src`, `maven.compiler.release` 17.
Build a runnable fat jar or a `target/lib` folder (maven-dependency-plugin) so Unity can launch it with one command.
Do **not** use `tools/dev-stubs/` here — Maven provides the real Sentry/tinylog/jupnp/commons-lang3.

### B3. Prove the Java side works on Windows (before touching Unity)
1. AI-only game: `java -cp <cp> mtgbridge.HeadlessMatch vendor/forge/forge-gui/res bridge/test-decks/eldrazi-kozilek.txt bridge/test-decks/green-omnath.txt`
   — expect cards loaded (~34k), a winner, and "spells cast" > 0 for every player.
2. Human server + scripted client (needs Python 3):
   `java -cp <cp> mtgbridge.human.HumanGameServer vendor/forge/forge-gui --port 7777 --humans 1 bridge/test-decks/green-omnath.txt bridge/test-decks/eldrazi-kozilek.txt`
   and in a second terminal `python tools/scripted_human.py 7777` (then again with `--manual-mana`). Expect a finished game, 0 protocol errors.
3. Emblem regression: `mtgbridge.experiments.TeamBattleTest` in `coop` mode with `-Demblems` (see its header comment).
Watch for Windows path issues (`HeadlessGuiBase` appends `/`; Forge user-data goes to `%APPDATA%\Forge`).

### B4. Unity project + first vertical slice
- Create with Unity 6 LTS in `unity/` (CLI works: `"<Unity.exe>" -batchmode -quit -createProject unity`). `.gitignore` already covers Library/Temp/Logs/UserSettings.
- Add `com.unity.nuget.newtonsoft-json` (official Unity package) for JSON.
- Slice: Unity starts the Java server as a child process (kill it on quit, capture its log) → connects to localhost:7777
  on a background thread → parses `hello/state/prompt/buttons/selection/request` → renders a plain board
  (text/rectangles are fine at first) → clicking a highlighted card sends `{"type":"action","action":"selectCard",...}`
  → the new `state` from Forge redraws the board. All UI updates on the main thread (queue messages from the socket thread).
- Field names and examples: `docs/PROTOCOL.md`. The real messages are the truth; log a few and compare.

## Where things stand (verified in the cloud, Linux, JDK 17/21)
- ✅ Forge loads 33,941 cards in ~4.5 s; 2–4 player AI Commander games finish.
- ✅ Protocol v1 (AI stream) and v2 (humans): 1 human vs AI, 2 humans + 1 AI, auto-pay and manual mana tapping, hidden hands.
- ✅ Patch 0001 (shared turns, individual life) and 0002 (`MaxLifeLossPerTurn`) — tested.
- ✅ 7 boss emblems in `content/custom_cards/`, each tested in 4-vs-1 fights.
- ✅ Moxfield text parser (`DeckText.java`). Test decks in `bridge/test-decks/` (+ Forge Adventure `.dck` files).
- ✅ Interactive UI mockups: `docs/ui-mockups/` (open the `.dc.html` files only through the canvas link; they need its runtime).
- ❌ Nothing in Unity yet. ❌ No Maven build yet. ❌ Never run on Windows yet.
- **Update 2026-11-24 (local PC): Part B is done** — Maven build, Windows verification, Unity project and the first
  vertical slice. Current state lives in `DEVELOPMENT_STATUS.md`.

## Known gaps / follow-ups (also in docs/design/project-vision-and-plan.md)
- `README.md` mentions `build/human-classpath.txt`, which `dev-build.sh` doesn't write; it also lists only forge-core/game/ai (forge-gui is used too). Fix when writing the Maven build.
- `HumanGameServer` doesn't expose the coop rule (patch 0001) or emblems yet — only `TeamBattleTest` does.
- Protocol to add: `arrange` request (Forge `manipulateCardList`, enable pref `UI_SELECT_FROM_CARD_DISPLAYS`) for Scry; destination hints for Cultivate-style chains.
- `assignCombatDamage` / `assignAmount` use server-side defaults if the client sends nothing.
- Sideboarding returns "no change". War Drums: one game logged attacks without its trigger — recheck.
- Full snapshots on every event (up to ~14k messages/game): fine locally; online play will want diffs or throttling.
- Forge's replay recorder threw a harmless ConcurrentModificationException once.

## Design documents
- `docs/design/project-vision-and-plan.md` — vision, modes, architecture, build order.
- `docs/design/campaign-mode-design.md` — Campaign (formerly "Adventure") rules, encounters, emblems, items.
- `docs/design/ui-ux-decisions.md` — UI principles, three Commander views, card browser, keyword VFX, Campaign layout.
- `docs/PROTOCOL.md`, `patches/README.md`, `docs/ui-mockups/README.md`.
These are copies of the docs in the user's claude.ai Project "MTG"; if they differ, the newer one wins — ask the user.
Note: the directive mentions `campaign-node-design.md`; it doesn't exist yet — node types are in `campaign-mode-design.md`.
The directive also adds two node types not yet designed: **Planar Rift** and **Archive** — propose designs, ask the user.
