# MTG Commander Game (working title)

A free, personal Magic: The Gathering game for playing Commander with friends.
Unity is the screen, and Forge's open-source rules engine handles the rules, cards and AI.

> Unofficial Fan Content permitted under the Wizards of the Coast Fan Content Policy.
> Not approved/endorsed by Wizards. Portions of the materials used are property of
> Wizards of the Coast. ©Wizards of the Coast LLC.
> This project will never have any monetization.

## Updating friends on Windows

Close Unity and double-click **Update friends.cmd**. Press Enter for a fresh build
or choose **R** to retry the last verified package without including later edits.
A fresh build compiles the bridge, runs EditMode
and four PlayMode checks, builds Windows and verifies three ZIPs. Type **YES** at the
final prompt to publish publicly to GitHub. Enter keeps the build local. Friends use
**Settings > Update**. Older versions may show **Check** first on the Game row.
Publishing requires GitHub CLI signed in with `gh auth login`.

From PowerShell in this folder, use `.\tools\release.ps1` for a local build or add
`-Publish` for a complete release. Use `-Resume <run-id> -Publish` to ship a previously
verified build or retry an upload without rebuilding. The command prints the run ID.
Resume uses the original files even if you have since edited the project.

If the published engine's exact retained receipt/archive is unavailable, or its runtime/data
payload changes, use a deliberately new immutable engine ID for the next fresh local build:
`.\tools\release.ps1 -EngineRevision r20261217a`. Pick an unused label beginning with `r`
followed by 1–15 lowercase ASCII letters or digits. It preserves the real Forge/Java versions and
does not replace an old tag. Omit the switch when resuming an already verified run. It is not
accepted with interactive retry or a retained-engine receipt.
This makes existing players download the engine again (about 226 MB). Verify the full and update
packages on Windows before publishing. Use a newer verified game release to repair a bad update;
reverting only the update pointer can leave newer game files paired with an older engine.

Logs and test reports live in `build/release/<run-id>`. Each build stays in
`dist/releases/<run-id>` until you remove it. Set `MTGFABRIC_UNITY` to Unity.exe
if your editor is outside the default install locations. Publishing updates GitHub
Releases only. It does not commit or push source code.

### Commander friends-build checks (opt-in)

On an authorized disposable, graphics-capable Windows profile with Unity licensed and dependencies
already available, use `.\tools\release.ps1 -CommanderLocal`. It builds locally and runs the four
stock PlayMode checks plus the named Commander lifecycle, 1280x720 and 1920x1080 inspector and local UI cases in
one graphical PlayMode run. It requires all 20 named cases to pass in
`build/release/<run-id>/PlayMode-CommanderLocal.xml`; it does not publish or resume old results.

CommanderLocal is local verification only. A timeout stops the script but does
not guarantee that Unity or its helpers exited. Before reusing the disposable
host, verify that the exact run's editor and helpers are closed using the logged
run, PID and host isolation. If you cannot establish that they are closed, retire
the disposable environment. Do not resume or publish a timed-out run. A release
still requires four-human Commander acceptance, native visual review, verified
package and updater evidence, and separate publication authorization.
Do not run this preset on your everyday profile. Monitor the test processes and network
independently; neither the switch nor a passing XML establishes isolation.

For an independently verified prepared local bridge, keep its receipt outside the checkout and
invoke the same local preset with both `-PreparedBridgeReceipt <absolute-receipt-path>` and
`-PreparedBridgeReceiptSha256 <independently-approved-64-hex-digest>`. The prepared files and
physical mirror inventory must already match the receipt. This skips only Maven; native QA,
build, and packaging checks still run. It does not authorize a run or support publication.

The lifecycle is **one human with three bots**. The avatar fixture checks a simulated stale/fresh
view, not a real reconnect. Before publishing, separately verify four human clients (lobby,
privacy, decisions, disconnect/rejoin and game finish), a separately authorized visual capture
or live review, physical keyboard input, and the real Windows install/update. NUnit Explicit
screenshot and developer-only tests are not part of this preset.

## Folder layout

| Folder | What's in it | Do we edit it? |
|---|---|---|
| `vendor/forge/` | Forge's engine, AI, GUI logic (`forge-gui`) and card data, downloaded unchanged | **Never** |
| `content/custom_cards/` | Our custom card scripts (boss emblems, later: your custom cards) | Yes |
| `bridge/` | Our Java code that drives Forge (later: talks to Unity) | Yes |
| `bridge/test-decks/` | Test decks in Moxfield "Export for MTG Arena" format | Yes |
| `tools/dev-stubs/` | Stand-ins used only in Claude's cloud workspace (see below) | Rarely |
| `build/` | Compiled output; can be deleted and rebuilt anytime | No (generated) |
| `unity/` | The Unity 6 client; our code is in `unity/Assets/MTGFabric/` | Yes |

## Credits
- Rules engine, cards and AI: [Forge](https://github.com/Card-Forge/forge) (GPL-3.0).
- Card images: [Scryfall](https://scryfall.com), downloaded on demand and cached locally (never bundled).
- Icons: [Mana](https://github.com/andrewgioia/mana) font by Andrew Gioia (SIL OFL 1.1; symbols © Wizards of the Coast)
  [Cinzel](https://github.com/googlefonts/cinzel) and [Alegreya Sans](https://github.com/huertatipografica/Alegreya-Sans) (SIL OFL 1.1),
  and [RPG Awesome](https://github.com/nagoshiashumari/Rpg-Awesome) (SIL OFL 1.1; icons from game-icons.net, CC BY 3.0).
- Sounds: [Kenney](https://kenney.nl) Casino Audio and Impact Sounds (CC0), plus sound effects from [Pixabay](https://pixabay.com) (Pixabay Content License). Details in `unity/Assets/MTGFabric/Resources/Audio/LICENSES.md`.
  See `unity/Assets/MTGFabric/Resources/Fonts/LICENSES.md`.

## Forge patches
Two small, labeled changes to Forge live in [patches/](patches/README.md): shared turns with individual life (Campaign mode),
and a per-turn life-loss cap for boss emblems. Apply them with `bash tools/apply-forge-patches.sh` after downloading Forge.

## Forge version
- Repo: https://github.com/Card-Forge/forge (GPL-3.0)
- Commit: `24b9d9660371331996bd8e8b897072e05f9962cc` (2026-11-20)
- Only these parts are used: `forge-core`, `forge-game`, `forge-ai`, and the data folders
  `forge-gui/res/{cardsfolder, tokenscripts, editions, blockdata, setlookup, languages, ai, formats, draft, lists, defaults, deckgendecks}`.

## Step 1 result: proof of concept ✅
`bridge/src/mtgbridge/HeadlessMatch.java` starts Forge with no graphics and has AI players play a full Commander game.
- 33,941 cards load in about 4.5 seconds.
- A 2-player game finished in about 5 seconds; a 4-player game in about 30 seconds.

## Step 2a result: game state streaming ✅
`bridge/src/mtgbridge/GameServer.java` waits for a viewer on `localhost:7777`, runs a game, and streams
a JSON snapshot of the board after every game event. The message format is in **[docs/PROTOCOL.md](docs/PROTOCOL.md)**.
`tools/watch_game.py` is a stand-in viewer (connects like Unity will) that also checks every message.
- Tested with 2- and 3-player games: up to ~14,000 messages per game, 0 problems.
- Bug found and fixed: Forge's land-type list wasn't loaded, so Forests/Islands/etc. made no mana
  (the green AI never cast a spell). `HeadlessMatch` now prints spells cast per player and warns on zero.

## Step 2b result: human players (Option B) ✅
`bridge/src/mtgbridge/human/`: human seats play through **Forge's own human controller** (`PlayerControllerHuman`,
from `forge-gui`), with every screen call translated to JSON. Protocol v2 in [docs/PROTOCOL.md](docs/PROTOCOL.md).
- `HumanGameServer`: N human seats (in connection order) + AI seats, Commander rules, Forge's `HostedMatch`.
- `JsonGuiGame`: prompts, buttons, Arena-style highlights (playable cards, auto-tap preview), questions/replies.
- `tools/scripted_human.py`: a test "human" that plays full games over the protocol (`--manual-mana` = tap lands by hand).
- Tested: 1 human vs AI, **2 humans + 1 AI**, manual mana tapping, hidden hands.

## Boss emblems and custom cards
`content/custom_cards/`: our own Forge card scripts, loaded by `CustomContent.java` (same approach as Forge's Adventure mode).
7 boss emblems so far, all tested in 4-heroes-vs-boss fights (`experiments/TeamBattleTest.java`).

## Building and running on Windows
See **[DEVELOPMENT_STATUS.md](DEVELOPMENT_STATUS.md)** (Build instructions). Short version: run `.\tools\build-bridge.ps1` and `.\tools\make-forge-runtime.ps1`,
then open `unity/` in Unity 6000.3 and press Play — Unity starts the Forge server by itself.
Java tools run with `java -cp bridge/target/mtg-bridge.jar mtgbridge.<ClassName> ...`.

## Building and running (Claude's cloud workspace, historical)
```bash
bash tools/dev-build.sh                 # add --engine to rebuild Forge too
CP="$(cat build/classpath.txt):build/engine-classes:build/bridge-classes"
java -cp "$CP" mtgbridge.HeadlessMatch vendor/forge/forge-gui/res bridge/test-decks/eldrazi-kozilek.txt bridge/test-decks/green-omnath.txt
java -cp "$CP" mtgbridge.GameServer   vendor/forge/forge-gui/res --delay-ms 100 bridge/test-decks/*.txt
python3 tools/watch_game.py 7777        # second terminal

# Human players (protocol v2) - needs build/gui-classes on the classpath
CPH="$(cat build/human-classpath.txt)"
java -cp "$CPH" mtgbridge.human.HumanGameServer vendor/forge/forge-gui --port 7777 --humans 1 bridge/test-decks/green-omnath.txt bridge/test-decks/eldrazi-kozilek.txt
python3 tools/scripted_human.py 7777    # second terminal (add --manual-mana to tap lands by hand)
```
On a normal PC this will be replaced by a Maven or Gradle build of `bridge/` that depends on Forge's modules (handoff task).

## About `tools/dev-stubs/`
Claude's cloud workspace can't download from Maven Central, so a few small libraries
(Sentry crash reporting, tinylog logging, jupnp port mapping, one newer commons-lang3 helper) are replaced
there by do-nothing stand-ins, and one Forge file is compiled from a patched copy
(`getIfNull` → `defaultIfNull`, same behavior). **On a normal PC none of this is needed**:
Maven downloads the real libraries.
