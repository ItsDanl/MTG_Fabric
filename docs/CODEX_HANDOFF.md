# MTG Fabric development handoff — 2026-12-15

## 2026-12-22 — Lobby, invites, Personalize and the combat look in one update

Branch claude/project-thread-48ci4a, on the live release 2026.12.22.002657 (40f5606). It merges the lobby and invites (0lhnho), the attack-hit fix (ba6u3w), the graveyard count and screenshot tour (lxjn8t) and the combat look (claude/art-critique, b8043ba).

- Personalize also opens from the main menu.
- Found while combining, fixed: joining an invite now closes a running campaign; Esc in a lobby panel closes that panel, not the game menu; an open invite owns the keyboard; one lost answer no longer brings back an invite you declined; the updater waits until no copy of the game is open and gives up on a locked file after 10 tries. The updater fix helps from the update after this one.
- Tests: EditMode 1435/1435, the Java checks, lobby_test, decision_test and rejoin_test pass. A new screen works with the old engine and the other way round.
- Two PlayMode tests were wrong, not the game: the news lane test measured a canvas size no screen produces, and the library search test did not allow a snapshot between a land arriving and being tapped.
- The new look gave the back row a fixed 34% of the mat, so opponents' lands in four-player games fell from 56 to 40 wide. The row now always gets the height of the smallest readable card. The crowded-board check (28-crowded-board) passes with its original limits, and LongStackAndCounterspell passes on its own.
- Checked on the package: updating a copy of the live game, a real invite link clicked in Edge (game open and closed), a filmed four-player fight.
- Not proven: a game between two homes.

## 2026-12-21 — The seven remaining failing tests

Branch claude/project-thread-ba6u3w, on cc4639f (the live Eclipse build). Not released.

- Game bug (FullControlStopsBetweenCombatDamageSteps): attackers lean out of their row and the row's mask cropped them. CombatCardTravel refuses cropped cards, so hits on players never showed. The mask now leaves vertical room for the lean and its badges. The travel check also honours mask padding and cards raised onto their own layer, because a lunging blocker used to cancel the hit before contact.
- FullControl still counted the old Slash effect. It now checks which attackers' cards landed, by card id.
- Outdated tests: mode picker row order and "AI players"/"AI allies" labels, the "Paste more cards" label (now defined once, in DeckPasteDraft), the "Undo keep"/"Keep queued" labels, the travel return (contact is held for one frame), and the deck popup fixture (its canvas was in world space, and the keyboard hint moved to the footer).
- EditMode 1422/1422. PlayMode 47 passed, 0 failed, 44 opt-in tests skipped. 12 of the opt-in tests, including every one touched here, pass when named. One Unity start crashed (0xC0000005) before any test ran; the rerun was fine.

## 2026-12-21 — Eclipse combined with the live release (8820630)

Branch codex/eclipse-release, based on the live game tag game-2026.12.21.054610. Codex applied the uncommitted Eclipse work from the integration checkout as a patch and resolved 12 overlapping UI files, then ran out of usage. Claude checked, fixed and finished it.

- The live release's features stay: deck import and paste, personalization and public cosmetics, Play modes, popup keyboard navigation, combat travel.
- Fixes after the merge: PopupSurface, the opening-hand answers, the audience cards and the deck Save button use Theme colours instead of the old navy and gold. A spell arriving in the right rail no longer covers the open gear menu. The Commander result captions line up under the verdict.
- tools/release.ps1 silences Unity during its PlayMode tests and restores the setting before the Windows build.
- EditMode 1422/1422. Full PlayMode 72 of 90 passed, 9 skipped, 9 failed. Eight of the nine fail the same way on 8820630: DeckTransferPopupTests (2), MountedPromptDistinguishesQueuedLiveAndPutBackControls, ButtonStagesSyntheticTextAndKeepsTypedDraft, TheCampaignMenuSelectsAnExactResumeRowAndKeepsCreateSeparate, PaintOnlyProxyHitsTheSidePortrait, FullControlStopsBetweenCombatDamageSteps and EveryMenuPageOpens. The last is fixed (the art picker's close button has its own name). The ninth, OpponentsShareTheRowWithoutEmptySlots(2), was float rounding between touching mats.
- Next: bring the seven remaining outdated or failing tests up to date, starting with the combat travel return position. The in-run campaign map, boss encounter and pack opening still need a visual walkthrough. Some deck editor trays are still navy.

Released: this work, with the fallback font fix (cc4639f), is live as game-2026.12.22.001054.

## 2026-12-21 — Screenshot tour (tools/ui-tour.ps1)

Branch claude/project-thread-lxjn8t, from cc4639f. One hidden, silent command photographs 24 screens at two sizes and reports only what failed or changed. See docs/UI_TOUR.md.

- New: tools/ui-tour.ps1, tools/ui-tour-screens.csv, Tests/PlayMode/UiTourTest.cs (14 menu pages). Reuses PromptLook and TableLookScreenshots, which now wait for a still screen during a tour.
- Result: the last two complete runs of the same code took 187 s and 192 s, with no failures and nothing missing. 46 of 48 pictures matched. The two that did not are under Known false alarms in docs/UI_TOUR.md. A third run was stopped on request.
- The tour found a bug, fixed here: after a death, a graveyard count could stay one too low until the pile was next redrawn (TableScreen.RefreshPiles). EditMode and the full PlayMode suite were not run for this fix.
- Next: fix the two false alarms and get zero changes twice, then the popups, then the devtests boards, then the campaign (list in docs/UI_TOUR.md).

## 2026-12-17 UTC — Windows update 2026.12.17.025937

Dan authorized merging and publishing the latest compatible work. In .worktrees/m0-1, claude/integration-m0-1 advanced from edb7440 through 89a20cb to 4bc7d7e and merged 47e1f74 + 2b34e38 at c91c895. This is the game tag, not a blanket merge of independent prototypes. 57e708c changes tools/check-retained-engine.ps1 and tools/check-package-tests.ps1 to validate legacy minute-precision game dates on retained archives. New packages still require seconds.

- `.\tools\release.ps1` passed 996 EditMode, 4 PlayMode, Windows build and package validation. Run 20261217-025559-95512. `.\tools\check-package-tests.ps1` passed 118 checks. The original published engine had game date 2026.12.09.0047. All 22,077 engine files matched.
- `$l="$PWD/build/release/20261217-025559-95512"; $d="$PWD/dist/releases/20261217-025559-95512"; $env:MTGFABRIC_SCREENSHOTS="$l/shots"; $env:MTGFABRIC_QA_CACHE_ONLY_ART='1'; Start-Process -WindowStyle Hidden -FilePath 'D:/Unity/6000.3.2f1/Editor/Unity.exe' -ArgumentList "-projectPath $PWD/unity -runTests -testPlatform PlayMode -testResults $l/Visual.xml -logFile $l/Visual.log -testFilter TableLookScreenshots"` passed 4/4. Reviewed 720p crowded board and 1080p targeting. Next fix the fallback targeting prompt obscuring some phase controls on a crowded board.
- `python -B build/release/20261217-025559-95512/four.py "dist/releases/20261217-025559-95512/MTG Fabric/engine"` passed with four scripted loopback clients using the packaged runtime. Initial harness stalled awaiting buttons. Supporting player selection and using ordinary Commander decks enabled lobby, private-hand, rejoin, decision and game-over checks. Harness and logs are local build artifacts. No four-person session or physical keyboard test.
- `$eng='MTG-Fabric-engine-forge-24b9d96-java25.0.1.zip'; .\tools\compare-release-payload.ps1 -FullZip "$d/MTG-Fabric-2026-12-16.zip" -GameZip "$d/MTG-Fabric-game-2026.12.17.025937.zip" -EngineZip "$d/$eng" -BridgeSha256 (Get-FileHash bridge/target/mtg-bridge.jar).Hash -DependencyReceipt "$l/deps.txt" -DependencyReceiptSha256 (Get-FileHash "$l/deps.txt").Hash` matched 74 built libraries and the bridge. Prior installer from 91f9c0e upgraded an isolated copy from 2026.12.16.035548, preserving the engine and test sound. Relaunch omitted.
- `.\tools\release.ps1 -Resume 20261217-025559-95512 -PublishedEngineReceipt "$PWD/build/retained-c91c895/verified.json" -Publish` used the original GitHub engine archive and independently checked digest. Public feed, anonymous game and full downloads, sizes and hashes verified.


## 2026-12-16 UTC — Windows release 2026.12.16.035548

Dan requested public distribution. Built and tagged 91f9c0e on claude/integration-m0-1. Main unchanged. Linked ignored vendor/forge to the existing pinned checkout after missing pom.xml. No tracked build changes. Claude audited compatibility, identified a missing Forge library check and drafted player notes.

- From .worktrees/m0-1, `.\tools\release.ps1` passed 172 EditMode, 4 selected PlayMode, Windows build and three package checks. Evidence in build/release/20261216-035341-64008 and dist/releases/20261216-035341-64008/verified.json.
- Rehearsed the game ZIP on an isolated copy of 2026.12.14.203149 using tar.exe and the updater's robocopy /MIR for Unity data and /E for the rest. Four Forge JARs present, runtime DLL and bridge hashes matched, custom sound and card archive retained. No packaged restart or live match tested.
- `.\tools\release.ps1 -Resume 20261216-035341-64008 -Publish` succeeded. Public latest.json returned the new game and existing forge-24b9d96-java25.0.1. Anonymous HEAD checks returned 200 and expected lengths. Both SHA-256 digests from `gh api repos/ItsDanl/MTG_Fabric/releases/tags/game-2026.12.16.035548` matched local Get-FileHash.
- Next suggested release improvement is checking Forge dependencies automatically in tools/check-package.ps1. No release blocker.

## 2026-12-16 UTC — 2.5D presentation and interactive stack, based on bd70ffa

Integration worktree only. Dan delegated depth and effects. Use the Claude display only if desktop interaction is needed. The saved GDD §§4 and 7, mockup guide, and docs/ui-mockups table artboards guided this pass.

- `UI/CardWidget.cs` tilts the moving visual during long flights and swings, adds thickness and varies the cast shadow with height. Stationary layout and click slots remain in canvas space.
- `UI/Vfx.cs` replaces each spark and trail dot object with a shared, non-interactive mesh in its own canvas per effects layer. Up to 320 sparks and 320 short ribbon segments. Decorative overflow recycles slots. Orbs keep arrival callbacks independently. Reduced Motion suppresses new animation and clears particles. No Forge or protocol change.
- `UI/TableScreen.cs` adds depth and hover contrast to stack rows, target-aware paging and a footer outside the choices. `Tests/EditMode/ReducedMotionTests.cs` checks mesh sharing and `Tests/PlayMode/MenuTourTest.cs` accounts for suppressed pulses. Neither test was run.
- Unity's [particle system comparison](https://docs.unity3d.com/6000.0/Documentation/Manual/ChoosingYourParticleSystem.html) distinguishes CPU scripting control and GPU-scale simulation. For this overlay, a bounded canvas mesh uses the existing UI texture, layering and clock. Trail width and opacity follow age, informed by [Unity's trail controls](https://docs.unity3d.com/6000.0/Documentation/Manual/PartSysTrailsModule.html). The separate canvas follows [Unity's UI optimization guidance](https://unity.com/how-to/unity-ui-optimization-tips). Profile batches, transparent overdraw and allocations before increasing density or adding a rendering package.

From the worktree with `$Unity` set to the installed 6000.3.2f1 executable, the compile-only command ran twice, including after the paging fix. Both exited 0. No C# errors or warnings in the final compile log. Diff check passed with line-ending notices.

~~~powershell
$proc=Start-Process -WindowStyle Hidden -FilePath $Unity -ArgumentList "-batchmode -nographics -quit -projectPath $PWD/unity -logFile $PWD/build/AstralCompile.log" -PassThru -Wait
$proc.ExitCode
git diff --check
~~~

Next visual checks include a tall ability spanning both viewport edges, scrolling to a selectable trigger, a large burst during combat, hidden sources, input stability and mid-flight Reduced Motion. No visual verification, performance claim, push or release.

## 2026-12-16 UTC — Visual and stack interaction pass from 6a0b10f

- Worktree `.worktrees/m0-1`, local branch `claude/integration-m0-1`. Dan requested visual, stack and interaction improvements with no test delay.
- UI files under `unity/Assets/MTGFabric/Scripts/Runtime/UI` include `Metalwork.cs` and `Ui.cs` for Claude's gold and steel finishes, `TableArt.cs` for generated seat mats, `Stage.cs` and `RequestDialog.cs` for answers, and `TableScreen.cs` for the stack, action area, turn, priorities and named public event feed. Existing custom mats still load first.
- Per-player event feeds previously shared the same coordinates. The combined lane respects spotlight targets and trigger options. Stack entries use existing CardImages and reject stale artwork. The main spotlight remains. Scrolling, Find and Details never submit a choice. The shared click handler rechecks Forge's selectable stack IDs.
- Source review with Claude. `git -c core.whitespace=cr-at-eol diff --check` clean, preserving the tracked CRLF in TableArt.cs. No compile or Unity tests for these changes. No push or release.
- Next visual check should include long trigger text, countering a lower entry, auto-yield controls, notifications with several targets, hidden sources and the crowded combat scenario at 720p and 1080p. Earlier off-page combat validation remains pending.

## 2026-12-16 UTC — M2.1d on claude/integration-m0-1, based on a4ad55e

Use `.worktrees/m0-1` for this work. The original checkout described below is historical and remains untouched. GitHub backup checked at 2231923. No push.

- `TableScreen.cs` measures seat and pile sizes before layout. Narrow seats share the header across both rows. Crowded support types share a lane. Paging preserves pooled cards, tracks whole columns, counts individual off-page cards, and points arrows to the appropriate edge. Minimum widths are 56/72 Unity reference units, scaled with the canvas.
- `CardPool.cs` restores input and visibility when changing zones and snapshots the page edge for departing cards. No Forge, protocol or rules changes.
- `VerticalSliceTest.cs` extends TableLookScreenshots. The initial geometry checks passed but screenshots showed a neighbouring card behind the button. Explicit visibility and raycast control fixed this. Checks now cover size, containment, visibility, input flags, every crowded opponent ID across pages and returning to the first page.
- From the integration worktree with the installed Unity editor path in `$Unity`, run

~~~powershell
$env:MTGFABRIC_SCREENSHOTS="$PWD/build/M21"
Start-Process -WindowStyle Hidden -FilePath $Unity -ArgumentList "-projectPath $PWD/unity -runTests -testPlatform PlayMode -testFilter TableLookScreenshots -testResults $PWD/build/M21Retry.xml -logFile $PWD/build/M21Retry.log" -PassThru | Select-Object Id
git diff --check
~~~

Earlier runs used M21.xml and M21.log. One editor exit before tests produced no fresh result. Final retry 4/4 passed (normal and crowded four-seat boards at 1920×1080 and 1280×720). Diff check clean. No full suite. Temporary notifications still overlap the lower edge of the first opponent. Next validate a spell and combat across pages, including a departing target. Two- and three-seat layouts, multiple commanders, elimination and resize during play were not rechecked in this pass.

## Earlier stabilization notes

**Local stabilization work, unpublished.** Preserve the working tree. The older `docs/HANDOFF.md` covers machine setup and `DEVELOPMENT_STATUS.md` predates these changes.

## Working tree and release boundary

- Windows project on the dev PC, Unity 6000.3.2f1, Maven/Java Forge bridge. Branch `claude/project-thread-llbc7t`, HEAD `efffbac`, tracking the same remote branch. Many unstaged modifications and untracked source, assets, Unity metadata, fixtures and tools. No source commit or push for this work. A fresh chat must use this checkout. GitHub alone cannot restore it.
- Last verified public [release 2026.12.14.203149](https://github.com/ItsDanl/MTG_Fabric/releases/tag/game-2026.12.14.203149) includes the previous gameplay fixes, bracket estimator, campaign booster prefetch, UI trim, textures and one-click Settings update. Both ZIP hashes and the live update manifest were checked. The previous installer applied the game ZIP in an isolated directory. Restart was simulated. Release tests passed 125 EditMode and 4 PlayMode **before** the stabilization work below.
- **Unpublished** importer, decisions, stack, combat and sound changes are mixed into the same working tree. Do not reuse the previous release package to ship them. `Update friends.cmd` and `tools/release.ps1` are release tooling. Publish only on explicit request. Preserve pre-existing `unity/Assets/_Recovery*` and `unity/Sounds/`. The latter can override bundled audio.

## Implemented locally and verified to the extent indicated

Paths below use **bridge** for `bridge/src/mtgbridge`, **runtime** for `unity/Assets/MTGFabric/Scripts/Runtime`, and **tests** for `unity/Assets/MTGFabric/Tests`.

- **Importer.** Forge's lazy database could miss printing titles before loading the base card. Unity indexed rules names separately from art. Bridge `CardAliases.java`, `DeckText.java`, runtime `Cards/DeckModel.cs` and generated `content/card-aliases.tsv` map 715 alternate printings and retain collector numbers. Regenerate the table when upgrading Forge. The supplied Nissa list went from 95 to **97 recognized cards** in real Java DeckCheck. Bucklebury Ferry (LTC 371) maps to Oboro, Palace in the Clouds. Starbase Yorktown (SDS 28) maps to Talon Gates of Madara. All supplied cards now load. The pasted list itself is three cards short of 100 including Nissa. Local reproducer files `build/nissa-import.txt` and `build/nissa-check.txt` are ignored. No cards were invented.
- **Decisions agent.** Forge provided already ordered triggers in `destChoices`. The bridge ignored them and could return an empty order. Updated bridge `human/JsonGuiGame.java` and runtime `UI/RequestDialog.cs` to preserve orderable choices and avoid vacuous selections. The reported MAIN2 Walking Atlas was restricted by the opponent's Linvala, Keeper of Silence. The actionable highlight was misleading. The change filters prohibited activations, explains the prevention and supplies visible prompt source names. Agent reported a passing direct bridge regression with boards `content/devtests/21-*` and `22-*`: free mulligan skipped zero selection, second mulligan required one, both landfalls gave two triggers and both creatures reached 4 power, Atlas placed Forest after Plains with landsPlayed still 1, and Linvala blocked Atlas with an explanation. The independent rerun of `tools/decision_test.py` is recorded below.
- **Combat agent.** Bridge `StateJson.java` includes legal blocker IDs and filters lost defenders. Runtime `Protocol/ProtocolMessages.cs`, `UI/TableScreen.cs`, `BattlefieldDrag.cs`, `Arrows.cs`, `CardPool.cs` and `CardWidget.cs` contain assignment, stable ribbon, attack identity and motion changes. Four combat EditMode cases passed for repeat snapshots, casualties, additional combat, first/double strike and repeated arrows. Expanded PlayMode tests and `18-extra-block.txt` include Grizzly Bears alongside Sagittars. See the focused PlayMode results below for live coverage. Five existing four-player logs showed zero new attacks declared against already lost players. No confirmed AI selection defect or AI rules change. Check stale visuals and elimination during combat separately.
- **Audio agent.** Runtime `UI/Feedback.cs`, `tools/make-table-sounds.py`, `unity/Assets/MTGFabric/Resources/Audio/Table/` and `Audio/LICENSES.md`. Agent reports 33 original synthetic WAVs for 23 events, no external samples or charges, 10 voices with two reserved, pitch variation, overlap attenuation and repeat gating. Agent's isolated compile and offline checks covering 28 events including legacy assets passed, max peak −3.10 dBFS. No listening verification. Confirm cue wiring, duplicate hit prevention and user overrides in gameplay.
- **Primary integration.** Runtime `UI/MenuScreen.cs` starts from the selected deck. Bridge `MatchFlow.java` adds a seat-based round counter while retaining Forge turns, extra-turn flags and direction, plus stack copy/trigger/causal data. Bridge `human/FxEvents.java` and `HumanGameServer.java` relay outcomes. Runtime `Game/GameSession.cs`, `Game/StackText.cs`, `UI/TableScreen.cs`, `UI/HelpOverlay.cs` and protocol fields implement persistent stack rows, source snapshots, priority wording, contextual prompts, outcome-gated effects and deduplication. Synthetic tests passed for Ward linkage across responses, alternate titles, duplicate snapshots/outcomes and opponent turn labels. Forge event ordering and actual screen behavior remain unverified.

## 2026-12-15 follow-up — priority between damage steps

- **Reproduced.** The Damage control already grouped both steps, but `GameSession.StopPhases` filtered out `COMBAT_FIRST_STRIKE_DAMAGE` for that control and for Full Control. On `content/devtests/01-big-block.txt`, the next priority prompt after blockers arrived at `COMBAT_DAMAGE` with Full Control on. See the failing `build/FirstStrikeBaseline.xml`.
- **Changed.** Added the missing phase to the shared stop list in `runtime/Game/GameSession.cs`. Default stops are unchanged. Forge still decides whether the step exists, offers priority and applies damage. No bridge or vendored rules changes.
- **Regression.** Added `FullControlStopsBetweenCombatDamageSteps` to `tests/PlayMode/VerticalSliceTest.cs`. White Knight hit first, Forge accepted tapping a Forest for green before regular damage, and the five attackers produced five distinct portrait slashes in total. The opponent Damage marker toggled both stops on and off.
- **PlayMode.** The original three filters passed before the fix (`build/CombatBaseline.xml`). The new test plus `SagittarsCanBlockTwice`, `AttacksAndBlocksThroughTheUi` and `FloatingManaAndIntruderAlarm` passed **4/4** after it (`build/CombatPriority.xml` and `.log`, exit 0, none skipped). Covered blocker eligibility for flying and reach, stable slot and drag handler, single-pair removal, reassignment, clear-all and mana in response to Intruder Alarm. The lethal Sagittars run logged a socket close but still showed the correct winner and result panel without a fatal error. No manual visual or audio review.

## Verification boundary and blockers

- Previous full EditMode result `build/StabilityEditMode.xml` **132/132 passed**, zero skipped or failed. `build/StabilityEditMode.log` exited 0. No corresponding `StabilityPlayMode.xml`. No complete four-player playthrough, live multiplayer verification, profiling, listening session or Windows release build for the current stabilization pass.
- Rebuilt the local JAR with Unity closed using `mvn -o -q -f bridge/pom.xml package` (exit 0). `python tools/decision_test.py` passed board 21, then timed out connecting to board 22 on loopback. A complete rerun outside the sandbox passed both boards (`build/CombatDecisionsRetry.log`).
- Last `git diff --check` flagged CRLF-related whitespace in `Cards/DeckModel.cs`. Preserve unrelated edits and avoid whole-file normalization.

## 2026-12-15 follow-up — displayed rounds

- Created root `AGENTS.md` with the supplied project instructions. Unity's `TableScreen.cs` reads `state.round` directly. Forge's `PhaseHandler` numbers actual turns, marks extras and bypasses replaced turns. `Game.getNextPlayerAfter` follows the current direction and handles a departed player.
- **Confirmed defect.** With A → B → A → D → C after reversal at B, the old distance counter displayed round 2 on C's first turn (turn 5). `bridge/src/mtgbridge/MatchFlow.java` now tracks remaining seat IDs per rotation, walks skipped seats in Forge order, removes eliminated seats and ignores extra turns. C finishes round 1 and B starts round 2. No Forge or Unity changes.
- **Focused regression passed, exit 0.** `bridge/test/mtgbridge/RoundClockTest.java` uses four-seat Forge games and checks the JSON round, turn and active player twice per turn. Covered normal rotations, eliminated opener, consecutive extras, skipped seats including the opener, mid-round reversal and elimination followed by reversal. Used Forge's dev phase setter with scripted skips and extra flags, real turn-order and loss methods, and the existing JAR's dependencies. No full match, Unity run or package rebuild. Rebuild the JAR before playing with this change.
- Reproduce from the repo root in PowerShell.

```powershell
javac --release 17 -cp "bridge/target/mtg-bridge.jar" -d build/round-test bridge/src/mtgbridge/MatchFlow.java bridge/src/mtgbridge/StateJson.java bridge/test/mtgbridge/RoundClockTest.java
java -cp "build/round-test;bridge/target/mtg-bridge.jar" mtgbridge.RoundClockTest
```

## 2026-12-15 follow-up — remembering simultaneous trigger order

- Per the user's priority, addressed trigger decisions first. Forge offered to remember an order, but `bridge/src/mtgbridge/human/JsonGuiGame.java` always returned false. The bridge now forwards `canRemember` and accepts explicit `remember: true` only for an offered, valid order. Forge owns matching and reuse. No rules changes.
- Updated `docs/PROTOCOL.md`, `runtime/Protocol/ProtocolMessages.cs` and `runtime/UI/RequestDialog.cs`. **Done** keeps prompting. **Done and remember** opts in. Older clients omit the flag and retain the previous behavior.
- Offline Maven package passed, including the earlier round change. After a sandbox loopback timeout and correcting a board-21 assertion accidentally applied to board 22, `python tools/decision_test.py` passed all three runs (`build/RememberOrder.log`). Board 21 prompted twice by default and once with opt-in. Both runs verified the chosen order of all four landfall resolutions and the intervening Atlas activation by stack ID. Board 22 verified Linvala prevention.
- `tests/PlayMode/VerticalSliceTest.cs` added `RememberLandfallOrderThroughTheUi`. Unity passed 1/1 (`build/RememberOrderPlay.xml` and `.log`). The button sent the opt-in and Forge returned both triggers in order. Replacement-effect ordering was not exercised.

## 2026-12-15 follow-up — optional attacker decisions

- Reproduced with `content/devtests/23-optional-exert.txt`. Forge allowed leaving either or both attackers unselected. The bridge sent a mandatory two-card order (`build/OptionalBaseline.log`).
- `bridge/src/mtgbridge/human/JsonGuiGame.java` now uses the existing Unity choice dialog when Forge permits the entire source range to remain unselected with an empty destination, excluding sideboarding and rememberable orders. Declining returns an empty list. Mandatory orders still require a full permutation. Forge handles all costs, triggers and combat. Enlist uses the same Forge call shape but was not played separately.
- Offline Maven package passed. Extended `tools/decision_test.py` and ran all six cases successfully (`build/OptionalDecisions.log`). Exerting neither, only Glory-Bound Initiate or both attackers left the opponent at 35, 34 or 33 life and the attacker at 40, 44 or 44. Both landfall ordering modes and Linvala prevention passed.
- Added `DeclineExertForSingleAttacker` in `tests/PlayMode/VerticalSliceTest.cs`. The first run clicked before confirmation was enabled. After waiting for the button, **2/2 passed** including `RememberLandfallOrderThroughTheUi` (`build/OptionalAttackFinal.xml` and `.log`, exit 0). Choose none sent empty indices and the lone Initiate dealt 3 without lifelink.

## 2026-12-15 follow-up — selected deck at game start

- Updated `tests/PlayMode/VerticalSliceTest.cs` (`StartsAGameFromTheMenu`). The old test used obsolete controls. The replacement selects Kozilek then Omnath via **Seat You**, checks the portrait and saved deck after each selection, starts VS AI and verifies Omnath, Locus of Mana by local commander ID and command-zone name in Forge's state. The portrait and saved choice still matched after returning to the menu.
- Only this PlayMode test ran. **1/1 passed**, exit 0 (`build/MenuDeck.xml` and `.log`). No runtime defect reproduced or production changes needed. No blockers. Used developer test decks. App restart, imported decks and four-player play were not tested.

## Recommended next bounded task

**Check AI defender selection and displayed rounds in a four-player match.** Compare Forge attack declarations and player loss timing with Unity's displayed defenders and rounds. Distinguish stale attack indicators from new declarations against eliminated players.

## Remaining roadmap in order

1. Check AI defender selection and round presentation during a four-player match.
2. Exercise real stack ordering and source retention with Ward, simultaneous and nested triggers, copies, responses, retargeting, invalid targets, counters, optional payments, departed sources and reconnects. Check that cast IDs pair with exactly one outcome, that removed objects never imply resolution, that changing targets updates the spotlight without replaying entry effects, and that priority stops and cancellation preserve legal responses.
3. Review UI stability and audio in motion, measure long-chain pacing, finish cue routing and document confirmed findings. Keep Forge authoritative and separate presentation from rules. Use original or licensed assets only.

## 2026-12-15 UI review capture

- Added docs/ui_review/README.md, screenshots/ (27 Unity PlayMode PNGs at 1920 x 1080) and docs/ui_review.zip. Verified dimensions and ZIP integrity. Existing bridge JAR used. Temporary capture calls in MenuTourTest and VerticalSliceTest restored with matching hashes.
- First capture pass missed regular damage and defeat due to a timeout and blocker position assertion. Follow-up with fewer capture interruptions passed all four selected runs including both combat cases (build/UIReviewB.xml). Four seats used AI. Exile inspection unavailable.
- Next review the indexed frames externally. Confirm inspector clipping in a standalone window before treating it as a gameplay defect.
