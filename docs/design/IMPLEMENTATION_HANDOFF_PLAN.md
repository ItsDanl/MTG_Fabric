# MTG Fabric — implementation handoff plan (design package, 2026-12-15)

Status: planning only; no implementation authorization. Read docs/design/MTG_FABRIC_GDD.md first. Owner-approved directions are binding; proposed details require review. Mockups are artistic references, not rules or exact layouts.

## First authorized task (pending owner approval): read-only audit

Read repository instructions (AGENTS.md, CLAUDE.md where present), current local revision, design/protocol documentation, existing tests and GDD. Record revision and working-tree status without modifying user changes. Compare current local features to GDD; do not infer gaps from older public main. Inspect Forge integration and custom patches. Inventory existing UI, assets, input, caching, campaign, deck editing and multiplayer. Identify screenshot-reported issues and reproduction steps. Report each requirement as implemented, partial, missing, engine-supported or investigation needed, with file/symbol evidence. Record tests available, baseline measurements if authorized, and blockers. Do not edit production code, install dependencies or change engine pins. Stop for owner review.

## Proposed implementation order

0. Audit and baseline; 1. shared visual tokens/components; 2. responsive battlefield; 3. stack, priority, prompts and inspection; 4. audiovisual presentation; 5. navigation and personalization; 6. deck-building suite; 7. campaign; 8. final validation. Reorder only with owner approval based on audit. Accessibility and regression tests apply at every milestone.

## Non-negotiable safeguards

Forge is authoritative; never invent legality or outcomes in Unity. Preserve stable card IDs, hidden information, required decisions, simultaneous outcomes, supported formats, campaign personal gold, existing patches and update compatibility. No mandatory dragging or spectacle; no color-only essential states. Modern icons (D36-A), not engraved fantasy icons. Non-commercial only. Future native C# rules engine is not authorized. Do not copy Arena assets. Verify third-party licenses and provider access before integration.

## Proposed acceptance gates

- Foundation: shared semantic tokens; keyboard focus, contrast and scaling validated; no unrelated screen-local style proliferation.
- Battlefield: stable seats and selection; 200 unique permanents and 500 interchangeable tokens as proposed stress workloads; split non-equivalent piles; off-screen indicators locate actual objects; no hidden identity leakage.
- Interaction: stack order, targeting, legal choices, mandatory prompt recovery and keyboard/click alternatives; preserve Forge callbacks and existing supported actions.
- Effects: confirmed outcomes only; no duplicate playback on reconnect; reduced motion overrides; no decorative input lock.
- Navigation: draft/settings persistence, lobby readiness and offline operation; no mandatory accounts for local play.
- Decks: format-aware Forge validation, exact printing/finish prices with source/freshness, missing data unknown; provider failures graceful.
- Campaign: personal wallets, inventory quantities, voting, saves/reconnect and reward deduplication; verify actual mechanics before extending.
- Final: run applicable existing and new focused tests; report frame-time distribution, memory and Forge latency separately. 60 FPS normal and 30 FPS fallback are proposed goals pending reference hardware and baseline, not guaranteed acceptance thresholds.

## Per-task handoff contract

Before edits: report goal, approved decision IDs, current evidence, files expected to change, tests and risks. Wait for approval of scope. Implement one bounded milestone at a time. Preserve unrelated work. After edits: report changed files, rationale, exact test commands/results, untested paths, regressions, remaining blockers and next recommended task. Stop at milestone boundary. Maintain a persistent repository handoff log with revision, status and next task; do not silently change GDD decisions.

Applies equally to Claude and future agents. Latest decision register and GDD addendum override historical proposals. Use docs/AGENT_EXCHANGE.md for questions and docs/IMPLEMENTATION_STATUS.md for progress. D40–45 pending; no dedicated Rule Zero. Owner must approve each implementation scope.
