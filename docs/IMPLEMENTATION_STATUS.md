# Implementation status

Current checkpoint for whichever implementation agent (Claude, Astra/Codex) works next. Detailed dev history: `docs/CODEX_HANDOFF.md`. Agent ↔ ChatGPT reviews: `docs/AGENT_EXCHANGE.md`. Preserve previous entries; newest first.

## 2026-12-15 — M0 repository audit (Claude, lead implementation agent)

- **Owner:** Dan approved the M0 test scope and GDD v2.1 integration, then delegated routine decisions to Claude + ChatGPT while away. Standing limits kept: root-cause fixes only, commits on `claude/` branches, no public release, never overwrite unsaved local work without a verified backup.
- **Revision:** checkout `claude/project-thread-llbc7t` @ `efffbac` + uncommitted stabilization pass. Backup snapshot of the whole working tree (minus ui_review captures) on `claude/project-thread-kjc7i2` (pushed). Remote `claude/project-thread-llbc7t` is 2 commits ahead (`063884c`, `9100dd0`), not yet integrated.
- **Docs integrated:** GDD v2.1 → `docs/design/MTG_FABRIC_GDD.md`; decision register, design system, mockup guide, handoff plan (`docs/design/IMPLEMENTATION_HANDOFF_PLAN.md`), roadmap, acceptance criteria, this file, agent exchange. AGENTS.md extended (not replaced). CLAUDE.md corrected to three Forge patches.
- **Tests (this revision, dirty tree):** EditMode 132/132 (40 s); `tools/decision_test.py` 6/6 (33 s); `RoundClockTest` pass; PlayMode 13 passed, 1 failed (stale markup assertion in `CastsTheCommanderAndShowsTax`, feature works), 2 skipped by design; no four-player test exists in the suite.
- **Audit:** `docs/audits/M0_REPOSITORY_AUDIT.md`.
- **Next task:** M0.1 integrate the 2 remote commits on an integration branch from the backup commit, rebuild, retest; then M0.2 four-player validation and UI issue reproduction; then M1.1 semantic gameplay tokens (keep current colours).
- **Blockers:** none for M0.1.
