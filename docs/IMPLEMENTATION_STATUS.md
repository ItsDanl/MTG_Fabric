# Implementation status

Current checkpoint for whichever implementation agent (Claude, Astra/Codex) works next. Detailed dev history: `docs/CODEX_HANDOFF.md`. Agent ↔ ChatGPT reviews: `docs/AGENT_EXCHANGE.md`. Preserve previous entries; newest first.

## 2026-12-16 ~19:50 UTC — Stack feel, Dot's waves merged

- d3c3a4f: a hand card you can't play shakes and says why above it when the rules make it plain (land already played, main phase with an empty stack, your turn only). Lands are judged even when nothing is playable.
- b8a928d: the same trigger again (same source, controller and text) swaps into the spotlight with a short beat. A 12-trigger pile drains in 3.7 s instead of 7 s. `LongStackAndCounterspell` logs its timings.
- b3439cd: in Details mode, the next object of a run of the same trigger no longer sits tilted behind the spotlight card over its text. Only an object it answers does.
- 5c5322e: while in-match Settings or the auto-pass page is open, game keys don't reach the table. Esc closes the page.
- fe9bf1e: pin a card to compare (D70, Dot's `CardComparison` model) in card details.
- P/T pops stay on the art. With a target strip under the spotlight, the event feed moves above the pile.
- Merged Dot's tested branches: dot/astra-staging f5f7b6e (d22f858) and dot/astra-wave3 b9c3691 (1a127d4). Logic tests 29/29 and 49/49. Real-game checks pass: seats, settings search, merchant, deck search.
- New explicit checks: `TriggerPileAndAnOpponentsAnswer`, `PinACardToCompare`.

## 2026-12-16 ~19:20 UTC — Layout fixes, long stack and counterspell

- d96aa12: the combat medal now stands above the card's top edge, so the creature's name shows.
- The card picker covering the spotlight text was the spotlight card still flying in, because the picker now opens at once. It is not a layout bug.
- 5f3e3b6: new board `content/devtests/29-long-stack.txt` and explicit PlayMode test `LongStackAndCounterspell`. It counters your own Lightning Bolt (the opponent stays at 40, the bolt is marked COUNTERED in the pile), then makes a pile of Warden triggers. Quick runs of life gains or losses now count up on one number (`lifeRuns`, `FloatingNumber.Retext`).
- eb30e50: a stack object targeted by the top object hides its own arrows unless hovered or Alt is held. When trigger follows trigger, the spotlight swaps in place (`chained`) instead of fading out and back in.
- Your own triggers pass by themselves (default yield options), so a pile of triggers drains quickly.

## 2026-12-16 ~19:20 UTC — PC check of the cloud rounds; stack pile art

The cloud rounds (up to 73c0036) now build in Unity 6000.3.2f1 on the PC, and the bridge jar was rebuilt.
- EditMode `PacingTests` and `PromptTextTests` pass (10/10). One test expected a skipped duplicate state to cost a frame; the code was right, so the test was fixed.
- PlayMode passed: TableLookScreenshots (4), landfall order, land/spell, attacks/blocks, library search, FeelTimings.
- FeelTimings (four seats, 8 turns): median click to screen 29 ms; messages wait 0.47 s on average (2.4 s this morning); redraw 9 ms. The remaining holds are the draw flight (`after:draw-reveal`) and the turn banner. The p90 click time (~0.65 s) is Forge's AI thinking after a pass.
- 7d57362: pile cards show their art edge-on (`Theme.FadeRight` shade, `PileShape`), rest on the spotlight's top edge, and the "Waiting for" line sits above the pile (`pileLift`).
- Seen but not fixed: while a card picker is open, the dimmed spotlight's text runs under its card. A blocker's shield badge covers the blocker's name.
- Next: a long-stack check (10+ triggers, "+N deeper", ×N piles) and a counterspell in the running game.

## 2026-12-16 ~10:45 UTC — Cloud session round 5: inspection and source highlighting

Same branch and verification limits (Unity C# compiler + cloud rig; **not yet compiled/tested in the Unity editor**).
- Source highlighting (GDD D71): hovering a stack entry also rings its source permanent in gold (abilities and
  triggers), next to the target rings.
- Card details (GDD D14/D68): **right-click any card you can see** (never a face-down one) for a window with the card
  large, its text as Forge has it now, what is live about it in this game, and its official rulings from Scryfall
  (dated, WotC or Scryfall, cached on disk for 30 days, an older copy offline, "no official rulings" when none).
  "Open on Scryfall" link; Esc or a click outside closes it. New `UI/CardDetails.cs` (+ .meta), `CardData.Rulings`.
  Right-clicks under Wine are unreliable, so the rig opened it through a rig-only hook (`MTGFABRIC_DETAILS=<name>`,
  Showcase.cs). Rig: window shows (Hill Giant, "no official rulings"), rulings cached; check the real right-click
  on the PC.

## 2026-12-16 ~10:15 UTC — Cloud session round 4: depth and Forge-event effects (running summary)

Same branch and verification limits (Unity C# compiler + cloud rig; **not yet compiled/tested in the Unity editor**).
- Entering from a public zone: a permanent that was in a graveyard or exile in Forge's previous state (reanimated,
  returned from exile, flickered) now rises from that pile instead of flying out of its controller's portrait.
  A token made by what just resolved comes out of that spell/ability in the spotlight. Rig: Zombify (Hill Giant
  rises from the graveyard), Raise the Alarm (two Soldiers from the spotlight); no exceptions.
- Counters that aren't P/T (loyalty, charge, lore, time...) pop "+1 loyalty" / "-3 loyalty" over the permanent
  when Forge changes them (`NoteCounterChange`), like the P/T pop. +1/+1 and -1/-1 counters keep popping as P/T.
  Not exercised in the rig (its autopilot never activates a planeswalker): check on the PC. The P/T pop timer now
  uses `Anim.Now` like every other animation (it used `Time.unscaledTime`).

## 2026-12-16 ~09:30 UTC — Cloud session round 3: in-match GDD items (running summary)

Same branch and verification limits (Unity C# compiler + cloud rig; **not yet compiled/tested in the Unity editor**).
- Stack target arrows in context (GDD D82, c58e03d): only the object that resolves next shows its arrows; a lower one
  shows them while you hover it, and the cards it targets get a ring (`CardWidget.TargetRing`). **Hold Alt** to see
  every stack object's arrows (manual reveal). All arrows still show while you choose a stack object, or when the
  stack has 1-2 objects. Rig: counterspell arrow from the spotlight to the pile row, no exceptions.
- Combat keywords shown by what they did (GDD 4.3, c58e03d): when a life total actually changes in the damage step,
  lifelink sends a gold mote from the creature to its controller, a blocked trampler's blow carries on to the player
  who lost life, and commander damage flares gold on the portrait. Nothing plays without a real change from Forge;
  off under Reduced Motion. Rig: lifelink mote seen (Vampire Nighthawk); trample not seen yet (the AI did not block).
- Combat fixes found in the rig (protocol logged through a small proxy):
  - Blows waited for the step, not the damage: Forge enters the damage step, then asks a trample damage assignment,
    then deals damage. The table swung first, then asked, then showed results. `CombatBefore` now swings at the state
    that actually carries damage (`DamageDealt`: life, player counters, marked damage, counters, a permanent leaving).
  - A pressed OK/Attack popped back up, live-looking, on any update (a highlight change) for ~300 ms until Forge
    cleared its buttons. It now stays pressed until Forge says something about its question (`GameSession.
    QuestionVersion`: prompt, buttons or request), and a second click while pressed is ignored (it could have
    answered the next question unseen).
  - A life change in the same hit as a death (delayed 0.5 s so the death reads first) was silently lost: the badge
    had been rebuilt, the closure held the old portrait. Looked up by id now. Rig: "-2" shows, 7 -> 5.
  - The "damage coming" badge stayed through the whole damage hold after the blows landed; hidden once they land.
- Decision prompts: paying for a spell says what you pay for when Forge has named its targets ("**Pay {W}** · Exile
  Serra Angel" instead of "Pay Mana Cost: {W}"). Two new `PromptTextTests` cases (not yet run; regexes checked).
- Zone moves tied to Forge's result: a permanent that leaves for a hidden zone used to just vanish. It now flies to
  its owner's library (tucked: Griptide) or hand (bounced: Unsummon; their portrait, or their hand backs in Focus
  view) when that zone just grew in Forge's state (`TrackBattlefield`, `ExitTarget`). Rig: the tucked Hill Giant
  flies to the library; the bounce flight is short and should get a look on the PC.

## 2026-12-16 ~08:30 UTC — Cloud session round 2: stack spotlight finished, hand play feel

Same branch and verification limits as below (Unity C# compiler + cloud rig; **not yet compiled/tested in the Unity editor**).
- Stack pile: hover lift; consecutive equivalent objects share one pile card "×N" (GDD D86), each still listed in
  Details; "+N deeper" counts what the pile doesn't show (18db3d1).
- Reduced Motion: card flights don't travel (shown at the destination for the same time, arrival timing kept;
  a drawn card holds at its reading spot then snaps in), plain leaving cards fade in place, no death jitter, panels
  fade without growing. Reduced Motion itself not exercised in the rig (needs the setting on).
- Hand play: a card dropped on the table (or clicked) stays where you saw it until Forge answers, then leaves from
  there (`HandCard.PlayHeld`, `CardWidget.HeldOffset`); it used to slide back into the hand and fly out again.
  Refused plays (not playable, view just closed, dialog open) go straight back. The drag path is not exercised by the
  rig autopilot (it clicks): check by hand on the PC.
- Quiet states: a state that moves nothing (only phase, priority or highlights differ, `TableScreen.Quiet`/`BoardKey`)
  is applied during a hold, so e.g. your main phase and its prompt come during the draw reveal instead of after it.
  Real board changes still wait; a quiet state never shortens a running hold (`holdUntil = Max`). New EditMode case
  `AStateThatMovesNothingIsNotHeldAndDoesNotEndTheHold` (not yet run). Rig: 15 casts, no exceptions.

## 2026-12-16 ~08:00 UTC — Cloud session (Dan's PC off): feel fixes and the living stack

Branch `claude/integration-m0-1`, pushed after each step. No release, nothing on main. **Not yet compiled/tested in the
Unity editor.** Checked with Unity's own C# compiler (docker `unityci/editor:ubuntu-6000.3.2f1-base-3`) and played in
the cloud rig: the released Windows build with our compiled DLL and bridge, under Wine + Xvfb, Forge on Linux Java
(`tools/capture`). The rig renders at ~6 fps (no GPU), so its timings are only good for comparisons and counts.

**Feel (responsiveness)**
- Root cause 1: about **47% of all states were exact duplicates** (rig: 92 of 192). Every prompt/selection/request
  sent the state first and Forge's 40 ms coalescer sent it again; each duplicate cost a frame and a full redraw before
  the question behind it. Fixed at the source: `JsonGuiGame.sendState` skips a snapshot identical to the last one
  sent (rejoin forces it). The client also drops an identical state without a frame (older engines). Rig: 0 duplicates.
  **The bridge changed: the next release must ship the new bridge jar.**
- Root cause 2: pacing holds blocked the whole queue, so a question for the player (prompt, buttons, playable
  cards, a choice) waited behind every banner/damage/draw hold. `GameSession.Pump` now holds only board changes
  (states, game over, fx); questions apply as soon as they arrive (they belong to the board already shown).
  One state per frame stays. New EditMode `PacingTests` (not yet run).
- Your own spell/ability gets no reading pause (+0.12 s instead of +0.42 s after landing in the spotlight).
- `RefreshMe`: your badge and mana pool rebuild only on change (like the opponents' badges, 4a102b2).
- Instant click feedback: a clicked card flashes gold and kicks that frame; OK/Cancel stay pressed in and dimmed
  until Forge answers (max 1.2 s, `ButtonJuice.Sent/Answered`). Neither claims the action worked.
- Rig instrumentation: `Latency` records hold reasons and duplicate states; `MTGFABRIC_LATENCY=<file>` dumps a summary
  every 5 s, `MTGFABRIC_WALLCLOCK=1` (real-time clock under Wine), `MTGFABRIC_CAPTURE_FRAMES=0`.
- Remaining holds in the rig, by total time: turn banner, combat damage, draw reveal, combat swing, spotlight reading.
  These are deliberate reading moments; not shortened. Re-measure on the PC with `FeelTimings`.

**Living stack (GDD §5, D04/D80)**
- Compact stack = one physical pile: the top object is the spotlight's big card; the objects under it peek out
  above it as overlapping cards (next to resolve in front, deepest behind, max 5 then "+N deeper"), no glass box,
  no list repeating the top object. A single object is the spotlight alone. Details, or a stack object to pick
  (counterspell target), opens the full ordered list at the top right as before. The spotlight no longer draws the
  object under it a second time while the pile shows it.
- Spotlight outcome: a countered / no-valid-target / removed top object gets a verdict stamp across its card, read
  for 0.6 s before it leaves (no success effect plays). A counterspell's bolt now flies to its target's card in the
  pile and the target shows COUNTERED as it hits. A targeted spell shows its card in the TARGET strip (tagged STACK);
  face-down ones stay a named chip.
- Rig screenshots: pile with a waiting spell under a counterspell. Verdict stamp and pile with 3+ objects: see below.

## 2026-12-16 06:05 UTC — Claude takeover: table overhaul rounds 1–4, feel work in progress (Dan's PC turned off)

Branch `claude/integration-m0-1` in the `.worktrees/m0-1` worktree. Pushed. No release, nothing on main.

**Done and pushed**
- d68c2ba round 1: larger opponent boards, lit mats (`TableArt.MatLight`), name plates on battlefield cards (`CardWidget.NamePlate`), decision plate on the seam with the source's art (`RefreshPrompt`), crisp legal-target rings, bigger life totals and hand, art in trigger-order rows.
- a1b8e25 round 2: a creature's power/toughness change floats over it, e.g. "+2/+2" (`NotePtChange`/`ShowPtPops`; `FloatingNumber.Spawn` takes a label).
- 4bb8656 + 2f1191a rounds 3–4: painted playmats `Resources/Mats/Seat0-4.jpg` and tabletop `Default.jpg`. Original art from Dan's ChatGPT studio (see `Resources/Mats/LICENSES.md`). Mats are 9-sliced with rounded bevelled edges (`TableArt.Rounded`, needs isReadable). Dan calls them **placeholders**. Sounds are also bad but for later.
- Screenshots hide the mouse's card preview (`Screenshot` in VerticalSliceTest).

**Feel work in progress (this WIP commit).** Dan's top priority is feel and responsiveness. Then the stack per the GDD, finishing the stack spotlight.
- New explicit PlayMode test `FeelTimings`: 8 four-seat turns by pressing the real buttons. It logs `[feel]` lines: click-to-change times, how long Forge's messages wait in the client (`Game/Latency.cs`, stamped in `ForgeConnection` and applied in `GameSession.Pump`), hold/lead totals, and redraw cost per part. `TableScreen.Refresh` is temporarily wrapped in `Latency.Section(...)` timers; remove them when done.
- Baseline (feel1): messages waited **2.4 s** on average (max 6.9 s) because every message redraws the whole table at about 42 ms. The opponents' piles and badges were most of that.
- Fix in this commit: opponents' badges (`InfoKey`/`Reanchor`) and all piles (`PilesKey`) are rebuilt only when their inputs change (`Unchanged`). Result (feel4): mean wait **0.70 s** (max 3.1 s) and redraw **13 ms**. The FeelTimings run passed. No other tests were run.
- Next:
  1. Remaining redraw cost: `pool.End` (its `Canvas.ForceUpdateCanvases`), `RefreshMe` (rebuilds my badge every time) and `RefreshHandBacks`.
  2. The remaining wait is mostly pacing holds (about 8.6 s over 8 turns: banner, damage, attack holds; see `TableScreen.After`/`Before`). Consider shortening them when the queue is backed up.
  3. Instant click feedback: punch the hand card on click; punch or press the OK button.
  4. Then the stack per the GDD (§4/§5): readable top object, overlapping lower objects, expand, contextual arrows, hover lift. Also finish the stack spotlight.

## 2026-12-16 UTC — Windows update live

[2026.12.16.035548](https://github.com/ItsDanl/MTG_Fabric/releases/tag/game-2026.12.16.035548) from 91f9c0e. Verified public feed and downloads. Existing December 14 clients on the same engine need the game ZIP only. Release checks passed (172 editor, 4 gameplay). See CODEX_HANDOFF.md.

## 2026-12-16 UTC — Card depth, shared particles and stack navigation

- Dan prioritized effects, depth and wireframe fidelity. Codex kept the screen-space table, added banking, responsive shadows, projected sparks and tapered trails. Claude polished stack rows and navigation. Codex moved paging into a separate footer so it cannot cover answers.
- Unity 6000.3.2f1 headless compile passed. No gameplay tests, visual capture or frame-time measurement. Next check an expanded long stack and a busy combat with Reduced Motion on and off. Earlier off-page targeting checks remain pending.

## 2026-12-16 UTC — Astral gameplay controls and first interactive stack pass

- Dan prioritized the visual overhaul, stack and interaction, allowing testing to be skipped. Claude implemented the two button finishes. Codex integrated gameplay choices, updated mats, seat and turn indicators, event feed and the stack rail.
- Compact and detailed stack entries use Forge IDs, order, controller, effect, targets and visible sources. Find scrolls through selectable entries without answering. Hover isolates arrows outside targeting. No rules or protocol changes.
- Source review only. No Unity compile, captures or gameplay verification for this pass. Earlier results cover the preceding layout commit only.

## 2026-12-16 UTC — M2.1d crowded rows (Codex with Claude review)

- Integration worktree only. Narrow seats use the full space below the header. Rows page horizontally at minimum card size. Edge controls show hidden counts and mark Forge choices.
- Four focused PlayMode cases passed at 1920×1080 and 1280×720. See CODEX_HANDOFF for scope. Next check off-page targeting and combat in play before closing M2.1. No release.

## 2026-12-16 — Dan delegates design choices; M1.3a reduced motion

- Dan: "didn't I say to keep going until we're done?" Design choices are now made by Claude and ChatGPT together without
  stopping for him; only stop for things impossible without him (sign-ins). Quick focused checks only between steps.
- M1.2 direction proposed to ChatGPT: hybrid on the Astral base (obsidian/blue-black, card readability first), right-side
  card-based Living Stack, player identity panels, gold only for the active player and main action; leather/wood later
  as cosmetic themes. Awaiting ChatGPT's exact token values.
- M1.3a reduced motion (ChatGPT spec): Settings › Display switch, saved, off by default, applies at once. Skips screen
  shake, sparks, impact rings, punches; motes hidden, menu backdrop still, pulses steady, hover instant, coin shows its
  result at once (its Landed callback still runs). Mid-effect switching settles shake/punch home.
  Not yet: card travel and stack/combat movement still animate (needs the TableScreen motion paths, M4 scope).
  Test: ReducedMotionTests (EditMode).

## 2026-12-15 — M0.2 accepted by ChatGPT; M1.1 semantic tokens; M1.2 concepts

- ChatGPT accepted M0.1 and M0.2 with the limitations above recorded as **deferred, not passed**: overlapping arrows (M4),
  four-human-client validation (before multiplayer release), Forge log visibility audit (log work), two intermittent
  PlayMode failures (track, do not hide), byte-for-byte Forge provenance (documented), lost prompt hover details (M3).
- Design invariant added to `docs/design/DESIGN_SYSTEM.md` (never drop what tells mechanically different choices apart).
- M1.1: `UI/Tokens.cs` + `TokensTests` (see DESIGN_SYSTEM). No colour, layout or animation changed.
- M1.2: ChatGPT generated three concept images (A Arcane Table, B Astral Table, C Collector's Table) in the ChatGPT
  project chat "Review M0 Scope". They are art direction, not specs. **Dan picks the direction**; ChatGPT's own preference
  is a mix (right-side Living Stack from A, player identity panels from B, blue-black playmat from C).

## 2026-12-15 — M0.2 stabilization done (Claude); Dracogenesis fixed; M1 next

Branch `claude/integration-m0-1` (worktree `.worktrees/m0-1`, local only; pushing it waits for Dan's explicit OK).
Dan (2026-12-15): fix the Dracogenesis commander bug, skip further testing, start the overhaul.

- **Tests (all green):** EditMode 159/159; PlayMode 22 run, 0 failed, 2 explicit-only skipped (last full run 21/21
  before the Dracogenesis test was added; it passes on its own); decision_test 6/6; rejoin_test PASS; RoundClockTest PASS.
  Known flaky (passed on rerun, not investigated): `ReordersTheHandAndUsesFullControl` (end-of-turn yield),
  `PlaysALandAndCastsASpellThroughTheUi` (once).
- **Fixed:** floating mana auto-spend limited to unambiguous spends (`FloatingMana.Pick`); coin covering the
  play/draw question after the merge (`TableScreen.ForgeQuestion`); Dracogenesis free cast hidden behind two
  identical "Cast X" choices (`StackText.CastLabel`); test table answers the 4-seat "who starts" question.
- **New tests:** four-player lifecycle, floating-mana choice, coin toss (2/4 seats), inspector bounds at 1920x1080,
  1280x720, 1440x900, Dracogenesis commander, `tools/rejoin_test.py`.
- **Test infrastructure:** batch mode runs at 640x480 (4:3) unless a test sets the Game view
  (`SetGameViewSize`); screenshots are skipped in batch mode (WaitForEndOfFrame never fires there).
  `ScaleWithScreenSize` at 1920x1080 makes 1920x1080 and 1280x720 the same layout.
- **Provenance:** bridge JAR SHA-256 c271f35cc617958290319c14bf02cb0be79a6132de4bf46b18b1e4418c0c4b9b.
  Forge jars in ~/.m2 (2.0.17-SNAPSHOT): ai 5B1B0FD1…C65B, core E3A45D86…EDCA, game D302EB51…0394, gui 87E6BD63…7056.
  `vendor/forge` is at 24b9d966 and its changes are exactly patches 0001–0003 (each reverse-applies cleanly); the jars
  were built after the last patch was applied and contain the patched symbols (`hasSharedTurnsIndividualLife`,
  `getMaxLifeLossPerTurn`; 0003 by the mulligan test). Not rebuilt byte-for-byte.
- **Not done (skipped per Dan):** overlapping combat arrows (no deterministic multi-defender combat test yet),
  four-human-client game (only 1 human + 3 AI tested), Forge log text audited only by reading Forge's formatter.

## 2026-12-15 — M0.1 integration (Claude) — conditionally accepted; M0.2 in progress (local)

- Worktree `.worktrees/m0-1`, branch `claude/integration-m0-1` (local, not pushed): merge `ed57811` of the preservation
  snapshot 4a6c068 with the remote branch tip 9100dd0, plus `7bcbc4f` (floating-mana test expects auto-spend).
- Tests: EditMode 146/146, decision_test 6/6, RoundClockTest pass, PlayMode 13 passed / 1 failed / 2 skipped
  (the failure is the known stale `CastsTheCommanderAndShowsTax` markup assertion, fixed first in M0.2).
- Dan's original checkout is untouched (HEAD efffbac, same working tree).
- Next: M0.2 a–f per AGENT_EXCHANGE (tax assertion, PromptText, floating-mana agency check, four-player tests, coin toss /
  clipping / arrows repro, reconnect and log sanitization checks).

## 2026-12-15 — M0 repository audit (Claude, lead implementation agent)

- **Owner:** Dan approved the M0 test scope and GDD v2.1 integration, then delegated routine decisions to Claude + ChatGPT while away. Standing limits kept: root-cause fixes only, commits on `claude/` branches, no public release, never overwrite unsaved local work without a verified backup.
- **Revision:** checkout `claude/project-thread-llbc7t` @ `efffbac` + uncommitted stabilization pass. Backup snapshot of the whole working tree (minus ui_review captures) on `claude/project-thread-kjc7i2` (pushed). Remote `claude/project-thread-llbc7t` is 2 commits ahead (`063884c`, `9100dd0`), not yet integrated.
- **Docs integrated:** GDD v2.1 → `docs/design/MTG_FABRIC_GDD.md`; decision register, design system, mockup guide, handoff plan (`docs/design/IMPLEMENTATION_HANDOFF_PLAN.md`), roadmap, acceptance criteria, this file, agent exchange. AGENTS.md extended (not replaced). CLAUDE.md corrected to three Forge patches.
- **Tests (this revision, dirty tree):** EditMode 132/132 (40 s); `tools/decision_test.py` 6/6 (33 s); `RoundClockTest` pass; PlayMode 13 passed, 1 failed (stale markup assertion in `CastsTheCommanderAndShowsTax`, feature works), 2 skipped by design; no four-player test exists in the suite.
- **Audit:** `docs/audits/M0_REPOSITORY_AUDIT.md` — COMPLETE, reviewed with limitations (ChatGPT).
- **Next task:** M0.1 integrate the 2 remote commits on an integration branch from the backup commit, rebuild, retest; then M0.2 four-player validation and UI issue reproduction; then M1.1 semantic gameplay tokens (keep current colours).
- **Blockers:** M0.1 must run in a separate git worktree (ChatGPT requirement); Claude may only create one when Dan explicitly asks, so M0.1 waits for Dan. Open item for Dan: the backup snapshot branch `claude/project-thread-kjc7i2` is public; decide keep or delete.

## 2026-12-16 — M2.1 progress (pause: usage limit)
- Done: M2.1a stack rail (db1565a), M2.1c safe grouping (6e854b2). M2.1b checked: existing seats already match the spec
  (opponents on top, mirrored rows, eliminated seats stay put, commanders and piles shown).
- Crowded board scenario `content/devtests/28-crowded-board.txt` + `TableLookScreenshots` now covers it.
- M2.1d next: opponent boards reserve a full-height column for the piles, so crowded boards shrink cards below the
  56 px minimum while space under the piles stays empty. A first attempt (inset only the top row) squeezed the
  "other permanents" band into a column that spilled to the seam; reverted. Next try: lay the back row out with the
  piles corner excluded by width share, not by offset, then add a min card size + explicit overflow.
