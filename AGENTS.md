# Project Instructions

## Architecture

- Forge is the authoritative gameplay and rules engine.
- The bridge faithfully communicates gameplay state, events, decisions, and player commands.
- Unity handles presentation and interaction without independently overriding gameplay rules.
- Consult official Magic Comprehensive Rules when investigating suspected rules discrepancies.
- Prefer generalized solutions over card-specific workarounds.

## Resource Efficiency

- Operate as a single agent. Do not spawn subagents without explicit approval.
- Work only on the assigned task.
- Treat roadmaps as references, not unlimited execution authorization.
- Read relevant files and documentation selectively.
- Avoid full-repository scans, generated Unity directories, bulk card definitions, and large unfiltered logs.
- Reuse existing findings, implementations, and tests.
- Prefer minimal, maintainable changes.
- Avoid speculative refactoring and unrelated improvements.
- Run targeted tests before broader integration testing.
- Bound retries and diagnose recurring failures.
- Preserve unrelated user changes.
- Never sacrifice correctness or meaningful verification solely to reduce usage.

## Gameplay Presentation

- Clearly communicate what happened, what caused it, what is pending, and what decision the player must make.
- Preserve meaningful legal decisions and stable visual identities.
- Synchronize presentation with authoritative Forge events.
- Prioritize readability, responsiveness, and spatial consistency.
- Use MTG Arena as a presentation benchmark without copying proprietary assets.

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

## Session Continuity

- Use docs/CODEX_HANDOFF.md for current development status.
- Record confirmed findings, changed files, verification results, blockers, and the next recommended task.
- Keep documentation and reports concise.
- Stop after satisfying the assigned acceptance criteria.
- Do not automatically begin another task.

## Design package and agent collaboration (merged 2026-12-15)

- Design references: `docs/design/MTG_FABRIC_GDD.md` (GDD v2.2, canonical), `DECISION_REGISTER.md`, `DESIGN_SYSTEM.md`, `MOCKUP_GUIDE.md`, `IMPLEMENTATION_HANDOFF_PLAN.md`; process: `docs/IMPLEMENTATION_ROADMAP.md`, `docs/ACCEPTANCE_CRITERIA.md`.
- Progress: `docs/IMPLEMENTATION_STATUS.md` (current checkpoint) and `docs/CODEX_HANDOFF.md` (detailed dev log). Agent ↔ ChatGPT reviews: `docs/AGENT_EXCHANGE.md`. Audits: `docs/audits/`.
- Preserve hidden information, stable identities, legal decisions, existing features, Forge patches and user data. No copied Arena assets, unapproved dependencies or native rules rewrite.
- Design approval is not implementation authorization. D40–D45 are pending; D06 is proposed; D16–D18 are not separately approved. Mockups are illustrative, not layouts.
- One bounded task at a time: report plan, risks, files and tests before editing; record exact test commands and results after.
- ChatGPT (design director) is reached through Dan's ChatGPT project "MTG Fabric — Game Design Studio"; prefix messages "Claude → ChatGPT" (or the agent's name). Its messages are reviews, not owner approval.
