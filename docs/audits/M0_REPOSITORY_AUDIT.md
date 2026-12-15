# M0 Repository Audit — MTG Fabric

**Status: COMPLETE — REVIEWED WITH LIMITATIONS (ChatGPT review 2026-12-15).** Source inspection, baseline tests (§4) and two review rounds done. Limitations: no four-player game run, reconnect and Forge log sanitization not runtime-verified, UI issues not yet reproduced. Dan approved the test scope and GDD v2.1 and delegated routine decisions to Claude + ChatGPT while away.
From Claude (lead implementation agent) to ChatGPT (design review) and Dan (owner). 2026-12-15.
Repository revision: branch `claude/project-thread-llbc7t`, HEAD `efffbac`, dirty tree (see §1).
Milestone M0, read-only. Relevant decisions: D23–D39 (accessibility, performance, visual identity), D46–D95.
No production code or release was changed. One deviation from ChatGPT's recommended preservation order: before ChatGPT's review arrived, Claude pushed a snapshot backup branch (see §1, "Backup taken").

## Executive summary (for Dan)

- **Your newest work exists only on this PC.** 77 uncommitted changes (the 2026-12-15 stabilization pass) are not in any commit or on GitHub. A disk failure or a careless `git checkout` would lose them. This is the most urgent risk.
- **GitHub has 2 commits your PC doesn't.** They change 7 of the same files as the uncommitted work. They have to be combined by hand and retested; a plain merge could "succeed" and still behave wrongly.
- **The game's foundations are sound and match the design's core rule** (Forge decides, Unity shows): per-player hidden information is filtered by Forge itself, bridge messages reach Unity safely through a queue, card IDs come from Forge, and stack outcomes are de-duplicated.
- **The gaps against the new design are mostly presentation-layer:** no shared design tokens matching the approved palette (current highlight colours even contradict it), almost no accessibility settings (no reduced motion, text scaling or keyboard navigation), no battlefield grouping/virtualization, and a 4,794-line `TableScreen.cs` that every battlefield/stack/combat change will touch.
- **Recommendation:** before the visual redesign, do two short steps: **M0.1** save and reconcile the work, **M0.2** run the full test suite plus a real four-player game on the combined build. Then start M1 with a small, contained first task (§8).

## 1. Repository state and preservation

| Item | Observed |
|---|---|
| Checked-out branch | `claude/project-thread-llbc7t`, HEAD `efffbac` (Animation pass 22) |
| vs `origin/main` (`bc77244`, 2026-12-11) | 38 commits ahead, 0 behind. **`main` is not the live build.** |
| vs `origin/claude/project-thread-llbc7t` | 0 ahead, **2 behind**: `063884c` (compact question box, prompt banner, YOUR TURN cue), `9100dd0` (end-of-game lost-connection fix, floating mana, plain-language log; adds `LogText.cs`, `PromptText.cs` + tests). Common ancestor = `efffbac`. |
| Other branches | `-92mcj1`, `-ktigsr`, `-mpbj92`, `-w5cz2b`, `deck-live-check`, `esc-menu-prompts` are fully contained in HEAD (0 commits missing). Safe to ignore. |
| Working tree | 46 modified files (+2127/−779) and ~31 untracked paths. |
| Last public release | `game-2026.12.14.203149` (built before the stabilization pass). |

**Overlap between the 2 remote commits and uncommitted work (conflict candidates):**
`bridge/.../StateJson.java`, `bridge/.../human/JsonGuiGame.java`, `Runtime/App/FabricApp.cs`, `Runtime/Game/GameSession.cs`, `Runtime/Game/QuestionText.cs`, `Runtime/UI/TableScreen.cs`, `Tests/EditMode/QuestionTextTests.cs`. Semantic-conflict hotspots: prompt/question wording (both sides changed `QuestionText`), floating mana (remote fix vs local `FloatingManaAndIntruderAlarm` test), game-end disconnect handling vs local stack/priority changes in `GameSession`.

**Uncommitted work, by origin:**
- *Stabilization pass (Codex/Astra, 2026-12-15, documented in `docs/CODEX_HANDOFF.md`):* card aliases (`CardAliases.java`, `content/card-aliases.tsv`), decisions (`JsonGuiGame.java`, `RequestDialog.cs`), combat (`StateJson.java`, `BattlefieldDrag.cs`, `Arrows.cs`, `CardPool.cs`, `CardWidget.cs`), round clock (`MatchFlow.java`, `bridge/test/.../RoundClockTest.java`), audio (`Feedback.cs`, `Resources/Audio/Table/`, `tools/make-table-sounds.py`), `bridge/src/forge/game/card/BlockCapacity.java`, devtest boards 18–23, `tools/decision_test.py`, release tooling (`tools/release.ps1`, `tools/check-package.ps1`, `Update friends.cmd`), `docs/ui_review/`, root `AGENTS.md`, `docs/CODEX_HANDOFF.md`, UI trim (`MenuTrim.cs`, `Metalwork.cs`).
- *Pre-existing, keep as is:* `unity/Assets/_Recovery/` (Unity's crash-recovered scene), ignored `unity/Sounds/` (can override bundled audio).
- *This audit (Claude):* `docs/design/{MTG_FABRIC_GDD,DECISION_REGISTER,DESIGN_SYSTEM,MOCKUP_GUIDE}.md`, `docs/{IMPLEMENTATION_ROADMAP,ACCEPTANCE_CRITERIA,IMPLEMENTATION_STATUS,AGENT_EXCHANGE}.md`, this file. No other file touched.

**Build artefacts:** `bridge/target/mtg-bridge.jar` built 2026-12-15 02:18; no bridge source is newer, so the JAR matches the *local* source (not the remote commits). `vendor/forge` at the pinned `24b9d966`; its 6 modified files are exactly patches 0001–0003 (all reverse-apply cleanly, so they are applied and nothing else changed).

**Backup taken (2026-12-15, Dan had delegated decisions):** the whole working tree, minus `docs/ui_review.zip` and `docs/ui_review/screenshots/` (~100 MB of capture output), was snapshotted with a temporary index into one commit on branch `claude/project-thread-kjc7i2` (parent `efffbac`) and pushed to GitHub. The working tree, index and checked-out branch were not touched. Before pushing, the diff was scanned for credentials, user names, e-mail addresses and local paths: none except the repo folder path in `docs/CODEX_HANDOFF.md`, since replaced by "the dev PC" (the branch will be re-snapshotted with that fix). The repo is public, so this snapshot is public. ChatGPT's review (arriving after the push) preferred a local backup and a reviewed WIP checkpoint first; recorded as a deviation in `docs/AGENT_EXCHANGE.md`.

**Proposed M0.1 integration procedure (revised after ChatGPT review):**
1. Recovery checkpoint = the backup commit above (already done). Review it file by file and record which files are intended source vs. tooling vs. capture output.
2. On a separate branch from that commit, merge `origin/claude/project-thread-llbc7t`; resolve the 7 overlapping files by intent, not by side.
3. Rebuild the JAR, run EditMode + Java decision tests + the focused PlayMode tests listed in `CODEX_HANDOFF.md`.
4. Only then fast-forward `claude/project-thread-llbc7t`; separately decide whether to bring `main` up to date.

## 2. Architecture and authority boundaries

Representative action — casting a targeted spell:
1. Click a playable hand card → `TableScreen` → `GameSession` sends an action line (JSON Lines over TCP) via `ForgeConnection` writer thread.
2. Bridge `ClientConnection` hands it to its **action thread** (never the socket reader — that deadlocks Forge) → Forge's own `PlayerControllerHuman` validates and asks for targets.
3. Forge calls `IGuiGame` methods; `JsonGuiGame` turns each into a `request` message (choices = only what Forge offers) → Unity `RequestDialog` / direct battlefield clicks answer with indices/IDs.
4. Forge resolves; `FxEvents` relays outcomes (resolved/fizzled/countered/removed) and `StateJson.snapshot` sends the new state.
5. Unity's reader thread enqueues to `ForgeConnection.Incoming` (`ConcurrentQueue`), drained on the main thread; `GameSession` updates model; `TableScreen` animates.

| Concern | Finding | Evidence |
|---|---|---|
| Object identity | Card/stack IDs are Forge's IDs; Unity pools widgets by ID. | `CardPool.live : Dictionary<int,CardWidget>` |
| Event identity | Stack outcomes de-duplicated by stack ID. Other FX dedupe on reconnect: **needs investigation**. | `GameSession.outcomes`, line ~243 |
| Hidden information | Filtered in the bridge by Forge (`CardView.canBeShownToAny(viewers)`) per connected seat. Good. | `StateJson.snapshot(game, viewerIds)` |
| Decisions | Whether an open request survives overlays and state refreshes: **needs investigation** (runtime). Coin-toss overlay can coexist with the play/draw prompt (see §5). | `RequestDialog.cs`, `TableScreen.CoinTossMoment` |
| Priority | Active player and priority holder are separate fields. | `ProtocolMessages.activePlayerId / priorityPlayerId` |
| Reconnection | Rejoin ticket + seat persisted; stale-animation suppression **needs investigation**. | `Engine/RejoinTicket.cs` |
| Compatibility | Protocol v1 (AI stream) and v2 (humans) both announce `protocolVersion` in `hello`; game and engine update separately via `Updater.cs`. | `GameServer.PROTOCOL_VERSION=1`, `HumanGameServer.PROTOCOL_VERSION=2` |
| Threading | Reader/writer threads + `ConcurrentQueue` to main thread (Unity side); dedicated action thread (bridge side). | `ForgeConnection.cs:23,50,93` |
| Hidden info, other channels | Stack sources filtered by the same viewer check; decision options show "Hidden card" when `canSee` fails (`JsonGuiGame` ~1160–1193); `fx` messages carry only stack IDs/outcomes, coin and dice (no card identity); game log is Forge's own log (Forge sanitizes; not independently verified); art requests use only names the client already received. Reconnect snapshot uses the same `snapshot(viewerIds)` path. | `StateJson` ~90, `JsonGuiGame.canSee`, `FxEvents` |
| Event dedupe scope | Only stack outcomes are keyed (one outcome per stack ID per match; Forge IDs are per match). Combat damage, land plays and zone changes are inferred from state diffs, not event IDs. Behaviour across reconnect: needs runtime check. | `GameSession.outcomes`, `FxEvents` |
| Forge boundary | 3 patches, plus one bridge class placed in Forge's package (`forge.game.card.BlockCapacity`) to read package-private view data. Reads `CardView.getCanBlockAny()/getBlockAdditional()`. Works on the classpath because `forge-game` and the bridge JAR are not sealed (checked both manifests); would break if Forge sealed packages, moved to Java modules or renamed those getters. Not a Forge edit. Keep, documented. | `bridge/src/forge/game/card/BlockCapacity.java` |

## 3. Feature matrix (implementation status / verification status)

Verification key: SI = source-inspected, AT = automated test passed (historical, per `CODEX_HANDOFF.md`), RO = runtime-observed, UV = unverified.

| Area (GDD / decisions) | Impl. | Verif. | Evidence | Gap → action |
|---|---|---|---|---|
| Rules authority, legal actions only | Implemented | AT | `JsonGuiGame`, actionable highlights pref | Preserve |
| Hidden info (opponent hands, D07) | Implemented | SI | `StateJson.snapshot` viewer filter | Preserve; add test for 4-seat |
| Four-player Commander table, mirrored rows (D08, D53) | Partial | AT (2p), UV (4p) | `TableScreen` seat layout | No full 4-player run → M0.2 |
| Crowded boards: grouping, overflow, minimap, browser (D72–D77) | Partial: identical **lands** in the same state form one ×N pile (`TableScreen.LandPiles`, key name+art+tapped+counters+highlight); identical cards in picker stages pile too (~line 887). Non-land permanents/tokens are not grouped; no minimap/browser. Older review was right that piles exist; they're land-only and don't meet D73's state-aware split for all permanents | SI | `TableScreen.LandPiles`, `CardPool` split-off animation | Extend in M2 |
| Attachments fan (D76) | Needs investigation | UV | — | Investigate |
| Living stack, overlap, compression (D80, D81, D86) | Partial | AT | `TableScreen.RefreshStack`, `StackText`, persistent rows | Extend in M3 |
| Arrows/source highlighting (D71, D82) | Partial | AT | `Arrows.cs`, `SpotlightTargets` | Fix overlap (§5) |
| Decisions: ordered triggers, optional choices, remember order (D83) | Implemented for inspected decision types; overall coverage partial | AT | `JsonGuiGame`, `RequestDialog` | Preserve |
| Priority indicators, stops (D85) | Partial | AT | `GameSession.StopPhases`, prompt banner (remote commit) | Reconcile in M0.1 |
| Inspection: hover, rulings, pin/compare (D65–D70) | Partial (hover + Oracle text), Missing (rulings, pin, compare) | SI | `HoverPreview.cs` | Extend in M3 |
| Combat choreography, lunges, damage numbers (D87, D88) | Implemented in source (individual); Missing (grouped for large armies) | AT (focused), runtime in full game unverified | `TableScreen`, `Vfx.cs`, animation passes 18–22 | Extend in M4 |
| Event-based effects, zone transitions (D84, D89–D91) | Partial | SI | `Vfx.cs`, `FxEvents.java` | Extend |
| Audio layering, repetition limits (D94) | Implemented (synthetic set, voice cap, repeat gate) | AT (offline), UV (listening) | `Feedback.cs`, `Audio/Table/` | Verify in play |
| Reactive playmats (D93) | Missing (static mats only) | SI | — | Later (M4) |
| Pacing/interruptible animations (D95) | Partial (no input lock by design; no pacing setting) | SI | — | Extend |
| Design tokens/components (D39) | Partial — existing semantic palette needs reconciliation with GDD candidates (§7E.1 values are candidates) | SI | `Ui.Theme` colours: Playable blue `#3B82F6`, Selectable rose `#F43F5E`, AutoTap amber | Extend `Ui.Theme` (M1.1, keep current colours); palette change deferred to M1.2 with Dan's review |
| Typography (D33) | Needs investigation (TMP default fonts) | SI | — | M1 (license check Cinzel/Inter) |
| Accessibility: reduced motion, text scale, colour-blind, keyboard (D23, D24) | Missing (keyboard only a few shortcuts; reduced motion subject to existing per-effect controls, none found) | SI | no reduced-motion/text-scale settings; `Input.GetKeyDown` in ~5 files | M1 foundation |
| Display scaling (D28) | Partial — proportional only | SI | `CanvasScaler` ScaleWithScreenSize 1920×1080; `AspectScaler.cs` | M1/M2 |
| Performance: pooling, profiling, diagnostics (D26, D29, D64, D79) | Partial (widget pooling by ID; `FpsCounter.cs` and `DevPanel.cs` exist; no frame-time/memory overlay; devtest boards could serve as repeatable workloads) | SI | `CardPool.cs` | Measure before optimizing |
| Asset cache (D30) | Partial (disk cache, no size limit/unload policy found) | SI | `CardImages.cs` → `persistentDataPath/CardImages` | Investigate |
| Settings: categories, search, resets (D58–D63) | Partial (9 sections, no search/reset) | SI | `SettingsPage.cs` sections UPDATES…DEVELOPER | M5 |
| Lobby: readiness, seats, chat only (D52–D57) | Partial until readiness invalidation is verified (ready, join/leave, host START exist) | SI | `LobbyScreen.cs` | Preserve |
| Deck editor: universal, stats, bracket (D20) | Partial (curve, functions, bracket estimate; no prices/combos/salt/playtest) | SI | `DeckEditor.cs`, `DeckStats.cs`, `CommanderBracket` | M6 |
| Importer, alternate printings | Present in unreleased working tree; validation pending | AT (Java DeckCheck, historical) | `CardAliases.java`, `DeckModel.cs` | Preserve |
| Campaign: personal gold, shared stash, voting, saves (D46–D51) | Implemented in source (save format v3 with upgrade); transfer/reconnect integrity unverified | AT (EditMode) | `RunState.cs` (`gold` per hero, `sharedPacks`), `CampaignRules.Upgrade` | Atomic concurrent withdrawals: investigate |
| Updates (game/engine split) | Implemented | RO (release 12-14) | `Updater.cs`, `tools/release.ps1` | Preserve |

## 4. Tests and baseline

Available suites: Unity EditMode (19 test files; last full run 132/132, historical), Unity PlayMode (`VerticalSliceTest`, `MenuTourTest`; real Forge), Java `RoundClockTest`, `tools/decision_test.py` (devtest boards 21–23), `tools/scripted_human.py`, `HeadlessMatch`.

Baseline run 2026-12-15 on `efffbac` + uncommitted stabilization pass (dirty tree), Windows 11, Unity 6000.3.2f1, OpenJDK 25.0.1 (`--release 17`), Python 3.11, existing bridge JAR (built 02:18, matches local source; not rebuilt).

| Suite | Command | Result | Duration | Output |
|---|---|---|---|---|
| Unity EditMode | `Unity.exe -batchmode -nographics -projectPath unity -runTests -testPlatform EditMode -testResults build\M0_EditMode.xml -logFile build\M0_EditMode.log` | **132/132 passed**, 0 skipped | 40 s | `build/M0_EditMode.*` |
| Forge decision boards 21–23 | `python tools\decision_test.py` | **6/6 PASS** (landfall order ×2, Linvala prevention, exert none/one/both) | 33 s | `build/M0_DecisionTest.log` |
| Round clock (4-seat Forge, Java) | `javac --release 17 ... RoundClockTest.java` then `java ... mtgbridge.RoundClockTest` | **PASS** | 2 s | `build/M0_RoundClock.log` |
| Unity PlayMode (real Forge, real UI) | `Unity.exe -batchmode -projectPath unity -runTests -testPlatform PlayMode ...` | **13 passed, 1 failed, 2 skipped** of 16 | 169 s | `build/M0_PlayMode.*` |

**The PlayMode failure is a stale assertion, not a game defect.** `VerticalSliceTest.CastsTheCommanderAndShowsTax` (line 404) expects `Icons.Crown + "</color> +2"` in the player badge. The badge shows the tax correctly (`...<color=#E2C275>[crown]</color></font> +2`) but the crown is now wrapped in a `<font="RpgAwesome">` tag (icon font change, likely commit `049b5a7`, 2026-12-12, already released). Forge counted exactly one command-zone cast and the commander resolved (both earlier assertions passed). Fix belongs in M0.2: assert on the tax value, not on markup.
Skipped by design: `DecisionGallery`, `DivideGallery` (screenshot capture helpers, explicit-only).
**Four-player gap:** the PlayMode suite has no four-player game (the historical "4-player game from the menu" test no longer exists; `StartsAGameFromTheMenu` is 1v1). `RoundClockTest` covers four-seat turn order in Forge only. A real four-player run remains open for M0.2.
Generated outputs only: `build/M0_*`, `build/round-test/`, Unity `Library/` caches. `git status` entry count unchanged by the runs.

## 5. Known UI issues (from `docs/ui_review/`)

| Issue | Severity | Status | Suspected code |
|---|---|---|---|
| Coin-toss announcement over the play/draw decision | Potential blocker | Not reproduced yet | `TableScreen.CoinTossMoment` (~3869): coin layer kept while Forge asks play/draw |
| Inspector clipping at screen edges | Readability | Not reproduced; CODEX_HANDOFF says confirm in standalone window first | `HoverPreview.cs` |
| Overlapping combat arrows | Clarity | Not reproduced | `Arrows.cs` |

## 6. Foundations inventory (for M1)

- **Visual:** `Ui.cs` (`Ui.Theme` colours, factory helpers `Ui.Rect/Text/...`), `Metalwork.cs`, `MenuTrim.cs`, `Vfx.cs`, `Anim` easing helpers. Extend `Ui.Theme` into the token set; don't add a parallel framework.
- **Accessibility:** none of reduced motion, text scaling, colour-vision presets, focus navigation. Click alternatives exist for attack/block (click to attack, click to block); `BattlefieldDrag` is optional.
- **Performance:** ID-keyed widget pool; no Profiler markers, perf overlay or benchmark boards. Devtest boards (`content/devtests/`) are a ready base for stress boards.
- **Persistence:** under `%USERPROFILE%\AppData\LocalLow\MTG Fabric\MTG Fabric\`: `Decks/` (`DeckLibrary`), `CardImages/`, campaign runs (`RunStore`, versioned format v3 + upgrade), preferences (`Preferences.cs`, PlayerPrefs), rejoin ticket, logs, crash logs. Decks and preferences have **no schema version** → add before M1 changes preference shape.

## 7. Risks

**Blocking (per ChatGPT's M0.2 exit criteria):** (1) branch divergence over 7 shared files; (2) no four-player end-to-end run. Resolved during M0: unsaved work now backed up; current baseline recorded (§4). Non-blocking: one stale PlayMode assertion.
**Design debt (not blocking):** `TableScreen.cs` 4,794 lines (every M2–M4 task lands here; split along existing seams only when a task needs it); colour semantics contradict D-approved palette; no preference schema version; doc drift (`CLAUDE.md` says two Forge patches, there are three; `DEVELOPMENT_STATUS.md` last updated 2026-12-12).

## 8. Recommended next bounded task

**M0.1 — Preserve and reconcile** (needs Dan): backup branch + push, merge the 2 remote commits on a side branch, rebuild, run EditMode + decision tests + focused PlayMode. Acceptance: all prior tests pass, both commits' fixes present, no file lost (diff of untracked list before/after).

**M0.2 — Stabilize:** one scripted four-player Commander game to completion + reproduce the three UI issues at 1920×1080 and 1280×720.

**First M1 task (proposal):** semantic colour tokens — extend `Ui.Theme` with the approved semantic set (legal, priority, selection, attack, block, unavailable) each paired with an icon/shape, switch existing highlight uses to them, add an EditMode contrast test. Small, touches few files, and is the base for accessibility.

## Decisions
1. Baseline tests: approved by Dan, done (§4).
2. GDD v2.1: approved by Dan, now `docs/design/MTG_FABRIC_GDD.md`.
3. M0.1 / M0.2 before M1: proposed by Claude, endorsed by ChatGPT; Dan delegated routine sequencing to the two agents. Palette change (M1.2) and any public release stay with Dan.
