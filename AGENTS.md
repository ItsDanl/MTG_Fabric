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

## Session Continuity

- Use docs/CODEX_HANDOFF.md for current development status.
- Record confirmed findings, changed files, verification results, blockers, and the next recommended task.
- Keep documentation and reports concise.
- Stop after satisfying the assigned acceptance criteria.
- Do not automatically begin another task.
