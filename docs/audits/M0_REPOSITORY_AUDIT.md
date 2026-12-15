# M0 Repository Audit — MTG Fabric

**Status: DRAFT (source inspection done; baseline tests not yet run — awaiting owner approval).**
From Claude (lead implementation agent) to ChatGPT (design review) and Dan (owner). 2026-12-15.
Repository revision: branch `claude/project-thread-llbc7t`, HEAD `efffbac`, dirty tree (see §1).
Milestone M0, read-only. Relevant decisions: D23–D39 (accessibility, performance, visual identity), D46–D95.
No production code, git history, branches or releases were changed during this audit.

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

**Proposed M0.1 preservation procedure (not executed; needs Dan):**
1. Safety copy first: `git stash create` is not enough for untracked files, so commit everything on a new local branch `wip/stabilization-2026-12-15` (incl. untracked, excluding `build/`, `_Recovery`) and push it to GitHub as a backup.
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
| Forge boundary | 3 patches, plus one bridge class placed in Forge's package (`forge.game.card.BlockCapacity`) to read package-private view data. Works on the classpath; would break under Java modules. Not a Forge edit. | `bridge/src/forge/game/card/BlockCapacity.java` |

## 3. Feature matrix (implementation status / verification status)

Verification key: SI = source-inspected, AT = automated test passed (historical, per `CODEX_HANDOFF.md`), RO = runtime-observed, UV = unverified.

| Area (GDD / decisions) | Impl. | Verif. | Evidence | Gap → action |
|---|---|---|---|---|
| Rules authority, legal actions only | Implemented | AT | `JsonGuiGame`, actionable highlights pref | Preserve |
| Hidden info (opponent hands, D07) | Implemented | SI | `StateJson.snapshot` viewer filter | Preserve; add test for 4-seat |
| Four-player Commander table, mirrored rows (D08, D53) | Partial | AT (2p), UV (4p) | `TableScreen` seat layout | No full 4-player run → M0.2 |
| Crowded boards: grouping, overflow, minimap, browser (D72–D77) | Missing (grouping), Partial (layout shrink) | SI | `TableScreen` grid layout; no pile/group code | Extend in M2 |
| Attachments fan (D76) | Needs investigation | UV | — | Investigate |
| Living stack, overlap, compression (D80, D81, D86) | Partial | AT | `TableScreen.RefreshStack`, `StackText`, persistent rows | Extend in M3 |
| Arrows/source highlighting (D71, D82) | Partial | AT | `Arrows.cs`, `SpotlightTargets` | Fix overlap (§5) |
| Decisions: ordered triggers, optional choices, remember order (D83) | Implemented | AT | `JsonGuiGame`, `RequestDialog` | Preserve |
| Priority indicators, stops (D85) | Partial | AT | `GameSession.StopPhases`, prompt banner (remote commit) | Reconcile in M0.1 |
| Inspection: hover, rulings, pin/compare (D65–D70) | Partial (hover + Oracle text), Missing (rulings, pin, compare) | SI | `HoverPreview.cs` | Extend in M3 |
| Combat choreography, lunges, damage numbers (D87, D88) | Implemented (individual), Missing (grouped for large armies) | AT/RO (history) | `TableScreen`, `Vfx.cs`, animation passes 18–22 | Extend in M4 |
| Event-based effects, zone transitions (D84, D89–D91) | Partial | SI | `Vfx.cs`, `FxEvents.java` | Extend |
| Audio layering, repetition limits (D94) | Implemented (synthetic set, voice cap, repeat gate) | AT (offline), UV (listening) | `Feedback.cs`, `Audio/Table/` | Verify in play |
| Reactive playmats (D93) | Missing (static mats only) | SI | — | Later (M4) |
| Pacing/interruptible animations (D95) | Partial (no input lock by design; no pacing setting) | SI | — | Extend |
| Design tokens/components (D39) | Partial — **Conflicting** | SI | `Ui.Theme` colours: Playable blue `#3B82F6`, Selectable rose `#F43F5E`, AutoTap amber | Approved semantics: legal mint `#65D9AD`, selection blue `#75B9F5`. Extend `Ui.Theme` rather than replace (M1) |
| Typography (D33) | Needs investigation (TMP default fonts) | SI | — | M1 (license check Cinzel/Inter) |
| Accessibility: reduced motion, text scale, colour-blind, keyboard (D23, D24) | Missing (keyboard only a few shortcuts) | SI | no reduced-motion/text-scale settings; `Input.GetKeyDown` in ~5 files | M1 foundation |
| Display scaling (D28) | Partial — proportional only | SI | `CanvasScaler` ScaleWithScreenSize 1920×1080; `AspectScaler.cs` | M1/M2 |
| Performance: pooling, profiling, diagnostics (D26, D29, D64, D79) | Partial (widget pooling by ID; no perf overlay; no benchmarks) | SI | `CardPool.cs` | Measure before optimizing |
| Asset cache (D30) | Partial (disk cache, no size limit/unload policy found) | SI | `CardImages.cs` → `persistentDataPath/CardImages` | Investigate |
| Settings: categories, search, resets (D58–D63) | Partial (9 sections, no search/reset) | SI | `SettingsPage.cs` sections UPDATES…DEVELOPER | M5 |
| Lobby: readiness, seats, chat only (D52–D57) | Implemented (ready, join/leave, host START) | SI | `LobbyScreen.cs` | Preserve |
| Deck editor: universal, stats, bracket (D20) | Partial (curve, functions, bracket estimate; no prices/combos/salt/playtest) | SI | `DeckEditor.cs`, `DeckStats.cs`, `CommanderBracket` | M6 |
| Importer, alternate printings | Implemented | AT | `CardAliases.java`, `DeckModel.cs` | Preserve |
| Campaign: personal gold, shared stash, voting, saves (D46–D51) | Implemented (save format v3 with upgrade) | AT | `RunState.cs` (`gold` per hero, `sharedPacks`), `CampaignRules.Upgrade` | Atomic concurrent withdrawals: investigate |
| Updates (game/engine split) | Implemented | RO (release 12-14) | `Updater.cs`, `tools/release.ps1` | Preserve |

## 4. Tests and baseline

Available suites: Unity EditMode (19 test files; last full run 132/132, historical), Unity PlayMode (`VerticalSliceTest`, `MenuTourTest`; real Forge), Java `RoundClockTest`, `tools/decision_test.py` (devtest boards 21–23), `tools/scripted_human.py`, `HeadlessMatch`.

**Not run yet** — awaiting Dan's approval. Planned commands (Unity closed):
```powershell
& "D:\Unity\6000.3.2f1\Editor\Unity.exe" -batchmode -nographics -projectPath unity -runTests -testPlatform EditMode -testResults build\M0_EditMode.xml -logFile build\M0_EditMode.log
python tools\decision_test.py
```
Expected generated outputs (not source changes): `build/*.xml|log`, Unity `Library/` caches.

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

**Blocking:** (1) unsaved work only on one PC; (2) branch divergence over 7 shared files; (3) no current full test baseline; (4) no four-player end-to-end run.
**Design debt (not blocking):** `TableScreen.cs` 4,794 lines (every M2–M4 task lands here; split along existing seams only when a task needs it); colour semantics contradict D-approved palette; no preference schema version; doc drift (`CLAUDE.md` says two Forge patches, there are three; `DEVELOPMENT_STATUS.md` last updated 2026-12-12).

## 8. Recommended next bounded task

**M0.1 — Preserve and reconcile** (needs Dan): backup branch + push, merge the 2 remote commits on a side branch, rebuild, run EditMode + decision tests + focused PlayMode. Acceptance: all prior tests pass, both commits' fixes present, no file lost (diff of untracked list before/after).

**M0.2 — Stabilize:** one scripted four-player Commander game to completion + reproduce the three UI issues at 1920×1080 and 1280×720.

**First M1 task (proposal):** semantic colour tokens — extend `Ui.Theme` with the approved semantic set (legal, priority, selection, attack, block, unavailable) each paired with an icon/shape, switch existing highlight uses to them, add an EditMode contrast test. Small, touches few files, and is the base for accessibility.

## Requested owner decisions
1. Approve running baseline tests (EditMode + Java decision tests; PlayMode optional).
2. Provide GDD v2.1 (or let Claude download it from the ChatGPT project sources).
3. Approve M0.1 / M0.2 inserted before M1.
