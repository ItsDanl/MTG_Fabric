# MTG Fabric — Living GDD v2.1

2026-12-15 · Current project-context edition · Pre-production / M0 pending.

## Current resume checkpoint and authority

This standalone document is the current design reference for ChatGPT, Claude and future implementation agents. The owner retains final authority. The current checkpoint and consolidated requirements supersede conflicting historical planning text below; the preserved v1.1 baseline remains valuable for detailed requirements. Repository evidence determines implementation status, not mockups or historical assumptions.

- All eleven conceptual design areas have been reviewed. D46–D95 are explicitly approved as recorded below. D40–D45 remain pending; early register gaps (including D06 proposed and D16–D18 not separately enumerated) must not be inferred as approvals from historical progress counts.
- Current implementation agent: Claude, temporarily while Astra is unavailable. ChatGPT is design and technical reviewer. Astra may resume later from the same repository documentation. No engine migration or new project is authorized.
- Owner intends Claude to operate the local machine and communicate directly in this ChatGPT conversation via browser/keyboard interaction. This is an owner-described workflow, not a verified automatic integration. Claude should prefix reports `Claude → ChatGPT`; self-identification does not authenticate the sender or confer owner approval. ChatGPT cannot independently inspect local actions unless evidence is supplied.
- Next task: safely integrate the supplied handoff documentation (merge existing instructions, never blindly overwrite), then perform M0 read-only repository audit. No production implementation, dependency installation, engine version change or destructive operation is authorized by this document. Owner approval is required before implementation and major scope/architecture changes.
- Record revision, working-tree status, observed files/symbols, existing features, gaps, tests and results, blockers and proposed next bounded task. Send audit report to ChatGPT for review; stop and await owner authorization. Do not expose credentials or unrelated private information.
- Persist decisions and reports in `docs/AGENT_EXCHANGE.md` and `docs/IMPLEMENTATION_STATUS.md`; use `AGENTS.md` for shared instructions and `CLAUDE.md` for Claude-specific entry instructions. Keep one active implementation agent; no conflicting concurrent edits. On switching agents, read current status, Git revision, outstanding changes and relevant design requirements before continuing.
- Handoff archive: `MTG_Fabric_Complete_Handoff.zip` (documentation-only alternative also exists). Replace its canonical GDD at `docs/design/MTG_FABRIC_GDD.md` with this edition after reviewing local changes. The archive itself is not revised by this standalone update.
- No local repository audit, Unity compilation, gameplay tests or production code changes have been verified by ChatGPT. Artistic references are illustrative; Living Stack has schematic studies but no dedicated completed artistic render. Exact dimensions, timings, performance targets, provider access and event coverage remain provisional.

## Implementation roadmap (proposed, audit may revise)

M0 repository audit; M1 shared visual foundation; M2 battlefield; M3 gameplay interaction and Living Stack; M4 combat and audiovisual effects; M5 application and personalization; M6 deck-building suite; M7 cooperative campaign; M8 integration and polish. First playable target: polished Commander match preserving existing Forge gameplay. Accessibility, performance and testing apply throughout. Work one owner-approved bounded task at a time.

## Approved recent decision register

| ID | Status | Choice | Requirement |
|---|---|---|---|
| D46 | Approved | C | Campaign adventure map plus physical encounter cards |
| D47 | Approved | C | Visual voting feedback and inspection |
| D48 | Approved | B | Dedicated party, equipment and inventory |
| D49 | Approved | B | Themed merchant with inspectable items |
| D50 | Approved | B | Physical reward presentation, skippable |
| D51 | Approved | B | Adventure save library with party and checkpoint information |
| D52 | Approved | B | Universal setup with format-specific options |
| D53 | Approved | B | Visual player seats with deck and profile identity |
| D54 | Approved | A | Chat only; no dedicated Rule Zero workflow |
| D55 | Approved | B | Direct connections first, expandable social features |
| D56 | Approved | B | Brief skippable match introduction |
| D57 | Approved | B | Validated readiness with reconfirmation after important changes |
| D58 | Approved | B | Categorized searchable settings |
| D59 | Approved | B | Graphics presets with individual overrides |
| D60 | Approved | B | Contextual visual and audio previews |
| D61 | Approved | B | Optional adaptive decorative effect scaling |
| D62 | Approved | B | Detailed mixer, sound packs and individual replacements |
| D63 | Approved | B | Scoped preferences with category resets |
| D64 | Approved | B | Optional in-game diagnostics and developer tools |
| D65 | Approved | B | Hover, expanded inspector and contextual live inspection |
| D66 | Approved | B | Adaptive preview based on card complexity |
| D67 | Approved | B | Engine-backed effect explanations where available |
| D68 | Approved | B | Integrated rulings, keyword explanations and offline cache |
| D69 | Approved | B | Profile printing preferences with per-deck overrides |
| D70 | Approved | B | Pinned references and card comparison |
| D71 | Approved | B | Interactive source highlighting and offscreen navigation |
| D72 | Approved | C | Adaptive density with manual overrides |
| D73 | Approved | C | State-aware grouping with manual expansion |
| D74 | Approved | B | Quantity selection and individual inspection |
| D75 | Approved | B | Scrolling, optional minimap and navigation shortcuts |
| D76 | Approved | B | Expandable attachment fans and overflow browser |
| D77 | Approved | B | Optional searchable permanent browser |
| D78 | Approved | B | Full-table overview with temporary opponent focus |
| D79 | Approved | B | Reuse existing systems; profiling-driven optimization |
| D80 | Approved | B | Contextual floating overlapping stack tabloids |
| D81 | Approved | B | Adaptive overlap with expandable browser |
| D82 | Approved | B | Contextual arrows with hover and manual reveal |
| D83 | Approved | B | Direct battlefield interaction with reusable decision controls |
| D84 | Approved | B | Engine-confirmed contextual animations |
| D85 | Approved | B | Portrait priority indicators and contextual controls |
| D86 | Approved | B | Compress consecutive equivalent stack objects with individual inspection |
| D87 | Approved | B | Physical advance, contact lunge and return |
| D88 | Approved | B | Adaptive individual and grouped combat choreography |
| D89 | Approved | B | Reusable event-based effects with optional signature treatments |
| D90 | Approved | B | Distinct transitions based on confirmed destinations |
| D91 | Approved | B | Coordinated mass effects with accurate individual outcomes |
| D92 | Approved | B | Selective skippable signature entrances |
| D93 | Approved | B | Static, ambient and safe event-reactive playmats |
| D94 | Approved | B | Layered physical and magical audio with repetition management |
| D95 | Approved | B | Adjustable interruptible accessibility-aware pacing |

D40–D45 remain pending; the latest form defaults are not consent. Original proposals (from session context): D40 live battlefield gallery; D41 individual deck overrides; D42 validated import editor; D43 full/simplified/uniform opponent cosmetics; D44 local assets by default with optional sharing; D45 free starter and permanent achievement rewards. Later reconstructed proposals reused these IDs for collection separation, modular equipment, imports, live preview, loadouts and acquisition respectively. Do not conflate the two sets. Owner must reconcile before implementing new personalization scope. Existing approved D15 and D93 remain binding.

## Consolidated requirements
- Campaign: each character owns loot, cards, equipment and gold; all party members can deposit and withdraw eligible items/cards from shared inventory. No host approval for ordinary transfers. Atomic transfers and save/reconnect consistency required; transaction history proposed. Preserve existing campaign rules; multi-act and horizontal progression, no permanent power grind.
- Lobby: invitation/direct connection first, no public matchmaking or dedicated Rule Zero required. Chat only. Seats match supported format capacity, AI only where supported. Important changes invalidate readiness; validate deck and compatibility; skippable intro never blocks decisions.
- Settings: searchable categories, scoped persistence and reset, previews, optional adaptive decorative scaling, mixer and individual sound overrides, diagnostics opt-in. Accessibility overrides cosmetic effects.
- Inspection: adaptive hover, full Oracle/rulings reference, live state, source links, pin and compare, exact printing preferences; provenance only where engine supplies it. Cache with source/freshness and offline fallback.
- Crowded boards: stable seats/IDs, minimum readable cards, horizontal overflow, state-aware piles, quantity and individual selection, attachment fans, searchable browser, optional minimap and temporary focus. Offscreen arrows locate actual objects.
- Stack: top object readable, lower objects overlap, empty stack frees space, expanded ordered browser. Art, controller, type, relevant text, targets and order; source may have left play. Compress only consecutive equivalent entries without merging logical objects or priority windows. Contextual arrows, hover and manual reveal. Engine-backed choices including ordered targets, allocation and optional selections. Distinguish active player from priority holder.
- Combat: declaration advances, blocking relationships, confirmed damage contact, return survivors with actual tap state. Preserve simultaneous and separate damage steps, multi-defender combat and replacement effects. Group large armies without losing individual outcomes. Event category before color/theme; confirmed destination transitions; mass effects preserve survivors. Selective skippable commander/legendary effects; safe reactive mats, layered audio and repetition limits. No animation blocks decisions or leaks hidden info. Reconnect reconstructs state without stale effects.
- Home/decks: retain existing features; modern persistent navigation, cinematic home, universal format-aware deck workspace, card intelligence with source/printing/freshness; no invented power scores or mandatory accounts.
- All timings, exact layout dimensions, provider access, compression thresholds and performance targets remain candidates. No implementation or testing performed in this consolidation.

## Preserved historical baseline (v1.1)
Read with the above precedence; historical next steps and planning status are not current.

# MTG Fabric --- Living Game Design Document

Version 1.1 · 2026-12-15 · Design discovery · Not approved for implementation

## 1. Purpose and workflow

This is the canonical design record once the owner adopts it. Continue designing collaboratively before assigning implementation to Codex. Record decisions as Approved, Proposed, Open, or Deferred. Never silently promote a proposal to an approved requirement. Update this document and the change log after each substantive design session. In a new chat, read the latest version and resume from the next design task. Keep visual references alongside the document when available; do not assume old chat images remain accessible.

## 2. Product vision and constraints

-   Approved direction: Premium Tabletop, a customizable digital Magic experience with tactile cards and readable gameplay. Commander is the flagship multiplayer experience, not an architectural restriction.
-   Existing architecture: Forge is authoritative for rules and outcomes; the bridge communicates state and decisions; Unity presents and collects input. Verify actual repository interfaces before implementation.
-   Arena is a reference for clarity, interaction and animation, not a mandate to copy its assets or exact layout.
-   Prioritize four-player readability, stable object identities, accessibility, and responsive interaction. Cosmetics must not obscure gameplay.
-   No implementation during design discovery. Later use bounded single-agent Codex tasks, targeted tests and persistent handoffs to manage usage.

## 3. Decision register

  ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------
  ID                      Status                  Decision
  ----------------------- ----------------------- ------------------------------------------------------------------------------------------------------------------------------------------
  D01                     Approved                Premium Tabletop visual direction (user chose B).

  D02                     Approved direction      Customizable playmats and account decorations inspired by profile icons, borders and banners. Exact catalog and equip rules remain open.

  D03                     Approved direction      B+C: wide battlefield, contextual floating stack, compact opponent boards and optional board focus.

  D04                     Approved direction      B+ adaptive physical stack: overlapping cards, bounded footprint, expandable inspection; exact sizing remains open.

  D05                     Approved direction      Profile cosmetic defaults with per-deck overrides and optional opponent cosmetic visibility controls.

  D06                     Proposed                Reusable effect categories and intensity levels; confirmed Forge events drive outcomes.
  ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

## 4. Battlefield and Commander layout

Explore panoramic, roundtable and hybrid alternatives. B+C is the approved direction; exact geometry remains open. Preserve stable seats and card positions; emphasize active player without relocating their board. Explore compact lands, token grouping only when genuinely interchangeable, individual targeting, board inspection and expansion. Test crowded boards, cross-opponent combat, attachments, counters, eliminated seats, and multiple screen sizes. Decide how the stack occupies space without hiding the rightmost opponent. Preserve visibility of life, commander damage, zones, priority and turn/round information. Exact dimensions and visual hierarchy are open.

### 4.1 Opponent hands and focus (D07)

Approved: Always display opponent hands as visible card backs, with legally revealed cards face-up and hover inspection available. Opponent boards and assets may be smaller than the local board; provide optional board focus.

Proposed safeguards: show only identities authorized for the local viewer by Forge/bridge; distinguish ongoing visibility from past reveals, and do not track hidden identities through randomization. Keep hand counts accurate, support large hands with overlap and expansion, and preserve access to priority and stack during board focus. Exact interaction, sizing, and handling of remembered reveals remain open. Verify bridge visibility support before implementation.

### 4.2 Mirrored battlefield orientation (D08 — Approved)

Opponent hands sit at the top, with lands and supporting permanents behind creatures; local hands sit at the bottom, with lands and supporting permanents below creatures. Creatures face the shared central combat area. Cards remain readable from the local viewer's perspective. Exact support-zone geometry remains open. Proposed: classify artifact creatures with creatures, visually associate attachments with their hosts, and handle animated lands according to their current state.

### 4.3 Combat presentation (D09 — Approved direction)

Use forward movement (option B): declared attackers advance slightly from their home positions, then perform a full-contact lunge toward the actual defender or blocking creature during confirmed combat damage. Fight effects likewise show creature-to-creature contact. Return surviving cards to their home positions with authoritative tapped/untapped state. Forge remains authoritative; do not infer damage, destruction or legal assignments from animation.

Proposed: click, drag and group assignment; thin attack/block connections; distinct impact feedback for first strike, double strike, trample, lifelink, deathtouch and commander damage. Preserve simultaneous damage semantics and avoid depicting a blocked attacker as hitting a player unless confirmed damage warrants it. Exact timing, multi-blocker presentation, mass combat and reduced-motion behavior remain open. Verify bridge event granularity before implementation.

### 4.4 Adaptive combat and crowded boards (D10–D11 — Approved direction)

Adaptive combat presentation: individual lunges for small attacks, coordinated groups for large attacks, preserving Forge-confirmed damage steps and simultaneous outcomes. Thresholds and emphasis for commanders remain open.

Hybrid automatic/manual compression (C): group interchangeable permanents, allow individual and quantity selection, split piles when state or combat assignments differ. Keep stable positions, readable minimum card sizes and optional focus. User explicitly proposed horizontally expandable playmats: when unique permanents overflow, allow horizontal scrolling rather than indefinite shrinking. Off-screen attackers retain arrows originating at the scroll boundary; reconnect to the actual permanent when visible. Clicking an indicator to locate the relevant permanent is part of the approved direction. Extend the concept to targeting, blockers, triggers and available actions; exact indicator styling remains open.

Proposed refinements: independent creature/support row scrolling, optional overflow minimap, stationary portraits/life/hand/command zone shortcuts, attachment fans with overflow, tabletop counter markers, temporary combat representations for off-screen attackers, manual density controls. Preserve manual scroll position while reading; avoid unsolicited camera movement. Attachments follow hosts. Use logical card IDs even when graphics are not visible; investigate virtualization on top of existing pooling. A permanent can be off-screen, but its gameplay relevance must never be hidden.

## 5. Living stack and decisions

Approved B+ direction: physical overlapping cards on the right, compressed within a bounded footprint for large stacks, expandable to full ordered inspection, no permanent empty sidebar. Hover lifts cards and highlights relevant targets; avoid obscuring legal targets. Proposed ability styling uses source art and distinct frame. Stack panels show source artwork, controller, spell/ability type, relevant text, targets and resolution order. Support inspection of sources that left the battlefield, stack-to-stack targets, compact and expanded views, and large trigger sequences. Show target connections on relevant interaction rather than permanently cluttering the board. Contextual instructions should explain the action, source and available choices. Preserve meaningful priority and optional choices; never invent legal actions in Unity.

Proposed animation sequence: cast from source to stack; indicate targets; wait for responses; on confirmed resolution animate effect toward target; present confirmed outcome and destination. Countered or otherwise unsuccessful spells must not play a successful outcome. Avoid duplicate playback on repeated state updates. Exact Arena animation timings have not been verified.

### 5.1 Priority and passing (D12 — Approved direction)

Forge-first controls: smart passing when no actions, manual/full control, yield until end of turn or stack empty, cancel yield, ability-specific yields and optional trigger preferences. Preserve existing configurable interruptions and phase stops where supported. Distinguish priority holder from active turn player; proposed gold priority emphasis and mint legal-action highlighting, subject to reconciliation with existing palette. Keep advanced controls accessible without clutter. Preserve casual no-timer behavior documented in Fabric; optional timers not approved. Never bypass required choices or invent legal actions.

### 5.2 Adaptive decision prompts (D13 — Approved direction)

Use the least intrusive interface: direct battlefield selection first, contextual prompts near source when space permits, fixed confirmation dock, larger overlays for complex decisions. Keep confirmation controls stable and avoid covering targets. Reuse existing request handling rather than per-card menus. Proposed reusable components: target, option, quantity, card browser, card organizer, payment, confirmation and searchable text selectors. Support modes, alternate costs, mana preview/manual payment, commander tax, optional triggers, scry/surveil, ordered triggers, library/graveyard/exile, discard, pile selection and distributed amounts. Show legal choices and counts from Forge, allow cancellation only where permitted, support inspection and off-screen navigation during selection. Preserve hidden information. Exact shortcuts, panel placement and callbacks remain open.

### 5.3 Card interaction and inspection (D14 — Approved direction)

B+ detailed hover inspired by Hearthstone: show card artwork, Oracle text, common keyword reminders and relevant live information by default; naturally small panel for simple lands, larger for complex cards, bounded and scrollable when necessary. Preserve existing hand fan, hover lift, drag-to-cast/reorder, attack/block drag, counter tooltips, marked damage separate from toughness, upright badges on tapped cards and screen-boundary clamping. Physical card movement should be responsive and readable; invalid actions return smoothly, with reasons where available.

Right-click opens contextual actions including **View details**, which opens a dedicated comprehensive reference window inspired by EDHplay. Include current Oracle text, Scryfall card-specific rulings with dates/source, card image and external reference link. Keep Comprehensive Rules distinct from card-specific rulings; relevant rule references, legality, printings and live-state tabs are proposed additions. Reuse across authorized visible zones and deck builder. Never expose hidden identities. Forge is authoritative for live gameplay; reference data cannot override it. Proposed local cache/bulk data approach for fast/offline reference, subject to audit of existing Scryfall integration and service requirements. Optional movable pinned inspectors and side-by-side comparison remain proposals, as do effect-source tracing and exact mouse/key bindings. Verify Forge can expose effect provenance before promising it.

## 6. Cosmetic system (D15 — Approved direction)

Approved on 2026-12-15: hybrid collection (C), profile defaults with per-deck overrides, custom imports for playmats, sleeves, icons, borders and banners, and opponent cosmetics visible with optional visibility controls. Fabric remains permanently non-commercial: no purchases, premium currencies or monetized progression. Hybrid collection means built-in free cosmetics alongside achievement rewards; personal imports are supported. Exact unlock conditions and catalog remain open.

### 6.1 Proposed experience and scope

Separate player identity (display name, avatar/icon, border, banner, title) from tabletop identity (playmat, sleeves, life-counter styling, optional companions, accessories and victory effects). Dedicated Personalization menu with collection browsing, equip controls and live miniature battlefield preview. Profile identity can appear in lobbies, loading screens, inspection and results. First-version recommendation: playmats, sleeves, icons, borders and banners; defer animated accessories and companions until the core works. Fictional profile statistics in mockups are not approved requirements.

Decks inherit profile defaults unless overridden. Proposed equip matrix: playmats and sleeves support deck overrides; avatar, border and banner may optionally override; titles remain profile-wide. Other future tabletop cosmetics may support deck overrides. Exact matrix, persistence format and UI remain open. Achievement rewards may include campaign boss borders, titles and playmats; keep earned achievement records separate from imported artwork. Avoid daily obligations, battle passes and artificial scarcity (recommended, not separately approved).

### 6.2 Import and multiplayer safeguards (proposed)

Image import, crop/position, brightness adjustment, preview on normal and crowded boards, save to collection. Keep cards and gameplay indicators readable; optional automatic dimming under cards. Use original or appropriately licensed assets. Opponent cosmetic controls should allow neutral fallback visuals without changing game state. Investigate controlled asset sharing, safe decoding, file/dimension limits, caching, missing-asset fallback and compatibility with older clients. Never encode hidden card identities in sleeve appearance or cosmetic metadata. Exact formats, network protocol, storage and moderation controls remain open.

### 6.3 Repository evidence and implementation planning

Reviewed public main source: UI/TableArt.cs generates six seat-based playmat colors, caches mats by seat, loads optional Resources/Mats/Seat<n> textures and generates a shared original card back. Game/Preferences.cs uses Unity PlayerPrefs for persistent settings. UI/SettingsPage.cs provides custom sound folder/reload/preview controls. These are foundations to extend, not evidence of an existing full profile or multiplayer cosmetic system. Newer local code, deck persistence and network cosmetic support remain unverified. Source root: https://github.com/ItsDanl/MTG_Fabric/tree/main/unity/Assets/MTGFabric/Scripts/Runtime .

Proposed bounded milestones: (1) local personalization and previews; (2) custom imports and deck overrides; (3) multiplayer cosmetic synchronization and fallbacks; (4) achievement/campaign rewards. Test persistence across restart, inheritance and override reset, readability with crowded boards, missing/invalid assets, opponent visibility toggles and hidden-information safety. No implementation authorized.

## 7. Animation and sound

Proposed reusable categories: damage, life gain, destruction, exile, sacrifice, counterspell, casting, drawing, tapping, combat, zone movement. Proposed intensity levels: subtle, standard, spectacular. Repeated effects may be visually accelerated without changing rules order. Provide reduced-motion and sound controls. Use original or appropriately licensed assets. Exact timing, audio palette, effect priorities and interruption behavior remain open.


### 7.1 Audiovisual direction (D19 — Approved direction)

Hybrid physical tabletop and rich magical effects; reserve cinematic sequences for major events; dynamic playmats react to gameplay; retain individual custom sounds and add interchangeable sound packs. Exact triggers, durations, asset formats and default settings remain open.

Proposed three layers: physical feedback (card weight, draw, tap, shuffle, landing), gameplay feedback (targets, damage, counters, mana and zone changes), spectacle (commander arrivals, board wipes, major combat, victory). Use event semantics first and spell colors second: white ivory/gold radiance and bells; blue arcane geometry/water and airy tones; black violet shadows and low resonance; red fire/lightning and percussion; green organic growth and wood/foliage sounds; colorless metal/geometric distortion. Multicolor palettes may combine accents. Do not infer mechanics from color.

Proposed reusable templates: damage, destruction, exile, sacrifice, counterspell, reanimation, life gain, buffs, casting, mana flow and zone movement. Follow Forge casting and resolution order; never depict a successful outcome before confirmation. Distinguish prevention, replacement effects and survival from destruction. Preserve keyword badges and explanations; limit concurrent persistent effects. First/double strike, trample, lifelink and vigilance feedback must reflect confirmed outcomes. Hand-authored iconic-card effects deferred until reusable templates work.

Proposed intensity presets subtle/standard/spectacular and normal/adaptive/fast pacing; reduced motion, no mandatory cinematic delays, grouping repetitive effects while retaining actual resolution order, simultaneity and priority decisions. Independent audio channels for cards, magic, combat, ambience, music and UI; sound variation and burst limits; preserve existing per-event custom audio and previews. Exact mixer defaults not approved.

### 7.2 Dynamic playmats

Approved direction: gameplay-reactive environments. Proposed asset tiers: static imported image, animated ambient layers, reactive event presets. Examples: forest blooms on life gain, crypt wisps on deaths, volcanic embers on damage, arcane ripples on casts. These are examples, not required assets. Keep effects behind cards, within appropriate seat bounds, compatible with scrolling, focus, reduced motion and opponent cosmetic controls. Never reveal hidden information or signal unconfirmed outcomes. Imported static art remains supported; optional reusable rain, mist, snow, fire and magical presets proposed. No gameplay advantage. Multiplayer sharing should use validated assets and declarative presets, not executable user scripts.

### 7.3 Repository evidence and integration

Read-only inspection of Vfx.cs confirms ImpactRing, SourceBeacon, Motes, SleepZ, CoinFlip, Shine, KenBurns and loading effects; TableFx.cs contains coin/dice and MillFlight; Juice.cs contains punch, flash, hover, entrance and button animations. CardWidget.cs previously confirmed strike and keyword effects. SettingsPage.cs previously confirmed custom sound imports and previews. Direct fetch of Sfx.cs failed (404); locate actual implementation in current local revision before changing it. FxEvents.java previously confirmed coin/dice events; broader bridge event coverage remains unverified. Proposed presentation coordinator selects templates, groups bursts, deduplicates events and coordinates card motion, particles and audio without changing rules. Verify event identity, source/target visibility and outcome granularity; use neutral feedback when cause is unavailable. Test mass tokens/triggers, board wipes with survivors, off-screen combat, countered spells, reduced motion, muted channels, custom sound fallback and reconnect without replaying old effects. No tests executed.

## 7A. Deck builder, collection and card intelligence (D20 — Approved direction)

Owner endorsed the recommended deck-building direction and explicitly requested current card prices, salt scores and richer card information so Fabric doubles as a Magic deck-building tool. Adopt modular hybrid list/visual/statistics views, unrestricted supported card access for regular play with optional personal ownership tracking, automatic categories with editable tags/overrides, and advanced playtesting as direction-level requirements. Campaign inventory remains separate. Exact implementation details below are proposals, not authorization to code.

### 7A.0 Format-independent deck building — Approved clarification

The owner explicitly requires support for multiple game modes, not only Commander. Share the editor, search, pricing, card reference, tags, printing preferences, ownership and general analytics across formats. Select format-specific deck sizes, copy limits, card pools, sideboards, commander/companion rules and validation through Forge-supported rules. Commander-specific synergy, salt and Rule Zero analysis is contextual, not mandatory for every deck. Draft/Sealed and campaign editing must respect acquired card quantities; campaign is Standard-based Limited-like, not Commander or necessarily conventional sanctioned Draft. Exact supported formats and variants require local audit. Preserve interoperable exports and existing metadata.

### 7A.1 Existing repository evidence

Read-only public main branch inspection: Runtime/Cards/DeckModel.cs supports Moxfield text parsing, commander/main/sideboard entries, set and collector number; DeckLibrary.cs stores local deck files; DeckLegality.cs caches Forge validation by deck content hash; DeckStats.cs computes mana curve, mana symbols, estimated land sources, types, keywords and text-derived functional categories; Runtime/UI/DeckEditor.cs supports search, commander color filtering, artwork selection, interactive stats filters and editing; ScryfallGate.cs coordinates API requests. Preserve these systems and existing tests. Local newer version and runtime behavior not verified.

### 7A.2 Proposed workspace and collection

Six connected workspaces: Build, Analyze, Discover, Combos, Budget, Playtest. Deck library with commander artwork, custom covers, tags, folders, favorites, descriptions, duplicate, draft save, undo/redo, maybeboard, version history, bulk edits, import preview and export. Keep Fabric-specific metadata separate from interoperable deck text. Save incomplete decks; Forge determines match legality. Primary visual category per card with overlapping analytical tags; distinguish estimates from verified rules. Global, deck and entry printing preferences proposed. Personal collection tracks owned quantities, printings, favorites, wishlists and deck usage without gating ordinary play. Custom cards clearly distinguished. Opening-hand sampling, AI matches, solo goldfishing and future scenario sandbox; investigate Forge support before promising controlled setup.

### 7A.3 Card intelligence and pricing

Extend right-click View Details across editor, collection and authorized in-match inspection. Include Oracle text, rulings, format legality, exact printings, finishes, prices, popularity, salt, related cards, combos, synergy and alternatives where supported. Scryfall (https://scryfall.com/docs/api) is primary card metadata and price source; Commander Spellbook (https://commanderspellbook.com/) candidate combo source; EDHREC (https://edhrec.com/) candidate salt and synergy source; MTGJSON (https://mtgjson.com/) candidate historical prices. Verify provider terms, attribution, data access, rate limits and redistribution permissions. Do not assume EDHREC has an authorized public API for salt or detailed synergy. Scryfall EDHREC rank is not salt. Price estimates are not real-time quotes. Show source, currency, printing, finish and freshness; missing values unknown, not zero. Proposed deck totals, cheapest printing comparison, ownership-adjusted remaining costs, budget filters, shopping lists, historical charts where available, USD/EUR and CAD conversion with dated FX source. Do not silently substitute a different printing or finish. All prototype prices and scores are illustrative.

### 7A.4 Commander analysis and integration

Proposed average and total salt with coverage and explicit denominator, highest-salt cards, community sentiment separate from power. Rule Zero report: known combos, extra turns, mass land destruction, resource denial, tutors, Game Changers; bracket guidance only against verified current criteria, no invented numerical power score. Combo discovery with prerequisites, results, missing pieces and source links; future Test This Combo subject to Forge scenario support. Visual search filters plus existing Scryfall syntax; local role filters clearly estimated. Card intelligence service with independent providers, stable Oracle and printing identities, cached data and timestamps, batch requests through existing coordinator, offline fallback and graceful missing data. Never override Forge legality or expose hidden game information.

### 7A.5 Proposed milestones and acceptance checks

1. Modular workspace, tags, drafts and undo. 2. Card intelligence, pricing and search. 3. Collection and budget. 4. Salt, synergy, combos and Rule Zero. 5. Advanced playtesting. Test import/export round trips, exact printing and finish, missing/stale prices, currency conversion dates, partial salt coverage, owned quantities, offline editing, provider failure, category overrides and Forge validation. No code changes or runtime tests performed. External salt access, historical price licensing and controlled scenario support are unresolved dependencies.

## 7B. Cooperative campaign (D21 — Approved direction)

Owner confirmed physical encounter cards, horizontal permanent progression, extended multi-act campaigns, hybrid card acquisition (existing packs/shops/inventory plus special draft encounters), and unrestricted deck strategies and equipment rather than mandatory classes. Gold is individually owned, never a shared party wallet. Campaign is a Standard-based Limited-like cooperative adventure with evolving acquired card pools, not Commander. Regular play card access remains separate from campaign progression.

### 7B.1 Existing baseline and preservation

Prior read-only public repository review reported shared team turns with individual life, initial 40-card deck limit, difficulty settings Easy 30 HP/3 team lives, Medium 20/2, Hard 10/1, encounter dealing and voting with rotating Pathfinder, elite pursuit, equipment slots and modifiers, personal/shared card and pack inventories, shops, events, host JSON persistence and run statistics. Existing single adventure reportedly has twelve floors before the boss. Preserve existing mechanics pending local verification; do not treat old branching-map design as current implementation. Relevant files include CampaignRules.cs, RunState.cs, Rooms.cs, Encounters.cs, Items.cs and CampaignScreen.cs. No new source audit or runtime testing performed for this update.

### 7B.2 Proposed presentation and progression

Physical encounter cards show known risk, rewards, enemy mechanics and votes; preserve hidden outcomes and Pathfinder tie-breaking. Party panel shows individual health, readiness and gold, shared lives and authorized shared inventory. Personal gold purchases do not require party approval; gold transfers, reward allocation and concurrent purchase handling remain open. Do not convert existing shared card/pack pools into personal-only pools without approval. Reuse universal deck editor with campaign inventory and equipment-adjusted limits. Booster reveal animation presents authorized results; special draft encounters need explicit rules for picks, passing, ownership and disconnects. Equipment UI shows actual slots, modifiers and starting effects. Shops preserve card-type stalls, with search, inspection and optional purchase suggestions; campaign gold is distinct from real-world pricing. No mandatory tank/healer/DPS classes.

Multi-act adventures extend the existing encounter loop rather than replace it. Three acts with distinct environments, encounter pools and act bosses are illustrative proposals; number of acts/floors, recovery, scaling and transitions remain open. Preserve host save/resume; propose act-boundary checkpoints, safe reconnect and deterministic reward handling. Permanent progression emphasizes cosmetics, alternate starters and challenges rather than permanent power advantages. Exact unlock conditions remain open.

### 7B.3 Combat and balance proposals

Reuse normal combat/stack/inspection with enemy above, local board below and expandable ally boards; keep priority, hands and targets readable. Boss mechanics panel shows actual emblems and confirmed counters (e.g. remaining Unbreakable life-loss allowance only if exposed). Future boss phases require Forge-supported mechanics or tested patches, never Unity-invented rules. Balance using encounter win rate, fight duration, deaths, equipment usage, individual gold economy, deck composition and boss success; investigate automated Forge testing and validate with human parties.

### 7B.4 Proposed milestones and acceptance checks

First preserve current single-adventure functionality and verify individual gold ownership in local code, then improve encounter/party/shop/inventory presentation, then multi-act persistence, then special drafts and horizontal unlocks. Test separate wallets, simultaneous purchases, inventory quantities, save/reload and reconnect, voting/ties, fallen hero recovery, act transitions, reward duplication prevention, boss mechanics and party sizes. Local implementation, multiplayer joining, exact draft rules and balance remain unverified. No implementation authorized.

## 7C. Application navigation, menus and settings (D22 — Approved direction)

Approved: hybrid cinematic client with persistent top navigation (C); direct connections first with expandable social infrastructure; personalized home dashboard with recent decks and adventures; categorized searchable settings; both quick match presets and advanced configuration. Maintain independent local play and deck editing without mandatory accounts. Online research requires connectivity for fresh data; cached data should remain usable offline.

### 7C.1 Proposed application experience

Top-level Home, Play, Campaign, Decks, Collection and Personalize workspaces; settings, profile and social access in the upper-right. Home provides resume adventure, recent decks and update information; friend presence only when supported. Preserve workspace context, filters, scroll position and selected decks; optional restoration of last activity, not the default replacement for the approved dashboard. Use premium tabletop materials and cinematic artwork without sacrificing readability. Personalization manages cosmetic selection and sound packs; Settings manages behavior and audio levels. Exact navigation labels, geometry and artwork remain proposed.

Match setup separates format, game mode and participants/network connection. Quick presets and saved configurations complement advanced setup. Offer only verified Forge/bridge-supported combinations; format-aware deck selection and validation, configurable human/AI seats, clear unavailable reasons. Proposed modes include duel, free-for-all, Two-Headed Giant and Overlord; actual compatibility and seat limits require verification. Do not equate deck-builder format support with implemented match support.

### 7C.2 Lobby, social and campaign saves

Preserve host/join and copyable invitations. Proposed lobby shows player profiles, equipped cosmetics, readiness, connection state, deck validation, configurable AI seats and optional chat. Voluntary Commander Rule Zero/bracket sharing; do not automatically reveal full deck lists or hidden information. Reset readiness when relevant configuration changes. Keep direct connections first; platform integration, relay services, accounts and live friends/presence are future investigations, not required for local features. No central server commitment. Provide clear connection errors and recovery.

Proposed campaign save library: multiple named adventures, host/party identity, act/floor, difficulty, last played, backups, completed run history and resume/join distinction. Preserve host authority and individual gold ownership. Verify current persistence and reconnect behavior before extending.

### 7C.3 Settings, in-match menus and results

Proposed categories: Gameplay, Controls, Display, Effects, Audio, Accessibility, Network, Updates and Developer. Searchable descriptions; preserve existing preferences and migrate safely. Gameplay includes priority, phase stops and yields; controls include remapping; display includes resolution, fullscreen, interface scale, frame cap and image quality; effects include intensity, pacing, playmat reactions and opponent cosmetics; audio includes mixer, packs, custom sounds and previews; accessibility includes text scaling, contrast, reduced motion and flash reduction. Preserve separate game/Forge updates, firewall diagnostics, developer test boards and log collection. Exact defaults and accessibility/performance targets deferred to next session.

Escape closes the appropriate topmost overlay; contextual match menu offers resume, settings, help, log, issue reporting, concede and leave as appropriate. Multiplayer does not pause when local menus open. Mandatory decisions remain recoverable; prevent input leakage to gameplay while typing or navigating overlays. Confirm destructive actions and preserve drafts. Proposed loading screens showcase authorized player banners, titles and progress; results show reliable engine/bridge statistics, achievements, rematch and edit-deck shortcuts. Do not invent statistics or disclose private deck data.

### 7C.4 Repository evidence and proposed milestones

Read-only public source inspection: MenuScreen.cs contains Play/Campaign/Decks/Settings navigation, AI and Overlord setup, host/join, developer test boards, deck chooser/import, campaign new/resume/join. LobbyScreen.cs contains invite copying, leave, ready/start, seat/deck presentation and session-driven visibility. EscapeMenu.cs contains contextual items, confirmation and keyboard handling. SettingsPage.cs contains update, sound, display, online, opponent, passing, help and developer sections, custom sound previews, firewall and log collection. Preserve these systems; local revision and runtime behavior unverified.

Proposed milestones: shared navigation; home and format-aware setup; lobby and save library; categorized settings and contextual menus; loading/results and optional social extensions. Test draft preservation across navigation, settings persistence/migration, valid and invalid format/mode combinations, lobby readiness and reconnect, hidden deck privacy, multiple saves and backups, Escape overlay ordering, mandatory decision recovery, offline operation and failed external requests. Social presence, multiple-save support and expanded match formats require investigation. No tests executed or implementation authorized.

## 7D. Accessibility and performance (D23–D30 — Approved direction)

| ID | Approved direction | Choice |
|---|---|---|
| D23 | Comprehensive visual accessibility with phased delivery | C |
| D24 | Mouse, click-only alternatives, full keyboard navigation and remapping; controller deferred | B |
| D25 | Animation presets, individual overrides and adaptive effects | C |
| D26 | Scalable architecture with profiling-driven optimization | C |
| D27 | Graphics presets, advanced settings and optional adaptive performance | C |
| D28 | Responsive desktop layouts with adjustable scaling; dedicated mobile/tablet layouts deferred | B |
| D29 | Repeatable benchmark boards, automated regression tests, profiling and developer diagnostics | C |
| D30 | Background asset loading, persistent caching, memory management, configurable storage and optional offline packs subject to provider terms | C |

### 7D.1 Approved project-wide principles

Gameplay information takes precedence over visual quality. Important states must not rely on color alone. Every essential drag action has an alternative. Elaborate effects and cinematics can be disabled. Local accessibility and graphics preferences never alter multiplayer rules. Optimization must preserve selection stability. Missing assets or slow hardware should not prevent legal gameplay. Measure before introducing complex optimizations. Forge remains authoritative for legal actions and outcomes.

### 7D.2 Proposed accessibility specifications

Use semantic colors plus shapes, icons and labels; preserve original card art and mana identity. Proposed presets for protanopia, deuteranopia and tritanopia, custom indicator colors, high contrast, text scaling, enhanced targeting arrows, persistent labels, playmat dimming, enhanced counters and readable card mode. Provide click alternatives to drag, keyboard focus and remapping. Proposed bindings: Space pass when permitted, Enter confirm, Escape cancel where permitted or close overlay, Tab/Shift+Tab and arrows navigate, F focus, I inspect, L log, Ctrl+wheel zoom. Disable gameplay shortcuts while typing; prevent accidental passes and confirmation of unintended actions. Investigate screen-reader support for menus, card information and prompts; full screen-reader gameplay remains unverified. Exact bindings, contrast targets and accessibility implementation remain open.

### 7D.3 Proposed motion and graphics specifications

Minimal/standard/spectacular effects with independent card movement, spell effects, combat movement, cinematics, shake, flash reduction, playmat reactions, ambient particles and repetitive animation pacing. Reduced motion overrides conflicting motion preferences. Preserve marked damage separately from toughness, confirmed outcomes, priority and simultaneous damage semantics. Proposed Low/Balanced/High/Ultra graphics presets, adjustable artwork quality, lighting, shadows, cosmetics and frame caps/VSync. Optional adaptive mode reduces ambient effects and other expensive decoration first, never readability, targeting, prompts or controls; restore quality gradually. Exact thresholds, timings and defaults remain open.

### 7D.4 Proposed scalable presentation and asset handling

Extend existing identity-based pooling, interchangeable permanent grouping, off-screen virtualization (only render detailed widgets when needed), adaptive artwork detail, effect budgets and incremental UI updates. Preserve logical IDs, individual selection, scroll positions, off-screen indicators and legal information. Split piles when state or assignments differ. Profile Unity UI rebuilds, allocations, rendering and bridge/Forge latency separately. Audit existing CardPool, BoardViews, TableScreen, Vfx and ScryfallGate before changing them. Proposed memory/disk cache layers, background loading, match preparation, texture eviction, storage limits, placeholders and optional offline packs; verify licensing, rate limits, storage and existing cache implementation. Never load hidden identities for unauthorized viewers. No new repository audit or tests performed in this session.

### 7D.5 Proposed display and benchmark targets

Responsive 1280x720 minimum functional layout, 1920x1080 primary reference, 2560x1440, 3440x1440 ultrawide, 3840x2160 and resizable windows. Separate menu, battlefield and inspection scaling proposed; exact geometry and minimum sizes open. Proposed 60 FPS normal target (16.7 ms/frame), 30 FPS low-spec fallback and optional uncapped/high-refresh mode. Reference hardware and acceptance thresholds remain open; these are not measured results.

Benchmark workloads: duel 30 permanents; Commander 80; crowded Commander 200 unique permanents; 500 interchangeable tokens; 100 stack entries; 50 attackers; 100 zone changes; 30 attachments on one host; 1,000 saved decks; 30,000 card records; four-hour session; reconnect on crowded board. Extend existing regression scenarios, do not replace them. Measure frame-time distribution, memory, input responsiveness and engine/bridge latency independently. Proposed developer overlay shows FPS, frame time, memory, logical/visible/pooled card counts, active effects, stack size and Forge response time. All example metrics in design mockups were illustrative. Test accessibility with keyboard-only interactions, scaling, contrast, reduced motion, missing assets and stable selection during quality changes. No implementation authorized.

### 7D.6 Proposed delivery sequence

Audit local code and baseline performance; establish shared accessible UI/input foundations; implement responsive layout and measured rendering/cache improvements; add advanced settings and adaptive effects; run regression and accessibility checks. Controller, dedicated mobile layouts and full screen-reader gameplay are deferred or require investigation. Offline packs depend on provider permissions. Final acceptance criteria require local verification.

## 7E. Final visual identity (D31–D39 — Approved direction)

| ID | Choice | Approved direction |
|---|---|---|
| D31 | C | Enchanted Tabletop: premium physical materials and selective fantasy atmosphere |
| D32 | C | Stable brand and semantic gameplay identity; customizable environments |
| D33 | C | Hybrid fantasy display typography and modern readable interface text |
| D34 | C | Modern components with premium materials and selective fantasy decoration |
| D35 | C | Shared layered tabletop framework with customizable environments |
| D36 | A | Modern functional iconography, not engraved or illustrated fantasy icons |
| D37 | C | Responsive physical movement and selective cinematic emphasis |
| D38 | C | Shared visual system with workspace-specific atmosphere and density |
| D39 | C | Reusable design tokens, components and theme system |

Owner preference: modern-ish with fantasy elements; aspire to surpass Arena's presentation and usability, not copy its assets. This is an ambition, not a measured comparative claim. D36 explicitly supersedes the proposed hybrid engraved icon style. Use clean modern icons with accessible labels and strong state silhouettes; retain recognizable Magic symbols where permitted.

### 7E.1 Proposed visual tokens

Brand candidates: Obsidian #10171D, Midnight #19252D, Slate #293841, Antique Gold #C4A46B, Ivory #F1E7D5, Muted Silver #A3ADB5, Deep Emerald #17473E, Burnished Bronze #986443, Walnut #392A24. Semantic candidates: legal #65D9AD, priority #EAC46E, selected #75B9F5, attack/damage #EC7970, blocking #B39BEF, unavailable #9A9FA8. Distinguish brand decoration from gameplay semantics; use shapes and labels, validate contrast and reconcile existing palette. Cosmetic themes must not override semantic visibility. Magic color effects follow section 7.1; mechanics take precedence over color associations.

Candidate typography: existing logo or Cinzel for display headings, Inter for interface/rules and tabular numerals, JetBrains Mono for diagnostics. Verify licensing, glyph coverage and TextMeshPro integration. Proposed spacing 4/8/12/16/24/32/48, radii 4/8/12, type sizes 12/14/16/20/24/32/48 at reference scale. Use shared semantic tokens and scalable components rather than screen-local styles. Primary gold, secondary slate, destructive red and disabled neutral controls are candidates, not final specifications. Provide hover, focus, pressed, selected, disabled and loading states.

### 7E.2 Proposed environment and motion specifications

Layer table material, playmat artwork, ambient animation, reactive effects, cards and essential gameplay indicators. Keep decorative layers independently suppressible. Emerald felt, arcane stone, collector leather and living grove are example free mats, not committed assets. Home/Play cinematic; Decks/Collection information-dense; Campaign illustrated adventure; Personalization collector showroom; gameplay minimal chrome. Preserve existing logo and useful UI patterns pending audit. Candidate timings in milliseconds: button 80–120, hover 100–150, panel 150–220, draw/cast 200–350, combat lunge 250–450, standard resolution 300–600, major cinematic 1000–2500. These are untested; reduced motion and legal input take precedence.

### 7E.3 Consolidation and validation (proposed)

Prepare original full-screen concepts for Commander (normal and crowded), duel, targeting/stack, card details, home, deck editor, campaign, personalization and settings. Review at 1080p and compact desktop sizes. Validate visual hierarchy, keyboard focus, contrast, safe overlay boundaries, off-screen targeting and priority access. Screenshot archive ui_review.zip is a baseline, not proof of current runtime behavior; prior representative review identified inspection clipping, combat-arrow overlap and announcements covering decisions. Complete local audit before assigning fixes. No code changes or tests authorized.

## 8. Design roadmap

Completed direction reviews: battlefield B+C, opponent hands, mirrored orientation, combat and adaptive grouping, physical stack, priority, crowded boards/scrolling, adaptive decisions, card interaction and inspection. Initial read-only architecture audit complete. Player profiles and cosmetic collection direction approved. Audiovisual direction approved. Deck builder and card intelligence direction approved, including format independence. Campaign direction approved. Application navigation and settings direction approved. Accessibility and performance D23–D30 and project-wide principles approved.

Final visual identity D31–D39 approved.

Remaining: final GDD review, mockups, unresolved layout decisions, local repository audit, acceptance criteria and bounded Codex handoff.

### 8.1 Repository audit baseline

Public repository: https://github.com/ItsDanl/MTG_Fabric (main, reviewed revision bc772442). Owner says local version is newer; do not treat public omissions as local gaps. Upstream: https://github.com/Card-Forge/forge. Reviewed README, CLAUDE.md, docs/FEATURE_PARITY.md, docs/design/ui-ux-decisions.md, docs/PROTOCOL.md, DEVELOPMENT_STATUS.md and selected source files. Public documentation reported Forge pin 24b9d966 (2026-11-20), separate engine/game updates and custom Forge patches. Preserve update compatibility and existing patches. No compilation or playtesting performed.

Architecture: Unity 6.3 LTS, C#, uGUI/TextMeshPro; JSON over TCP (default 7777); Java bridge uses Forge PlayerControllerHuman. JsonGuiGame, StateJson, HumanGameServer and ClientConnection are relevant. Existing decision callbacks include showConfirmDialog, showOptionDialog, getInteger, getChoices, reveal, order, chooseEntitiesForEffect, manipulateCardList, getAbilityToPlay, assignCombatDamage and assignGenericAmount. Existing yield commands include cancelYield, setYieldOptions and autoYield. Verify current signatures and coverage locally.

| Existing Unity file | Design integration |
|---|---|
| TableScreen.cs | Battlefield rows, piles, opponent hand backs, stack, main interaction |
| BoardViews.cs | Pan/zoom, floating windows, focus/scroll extensions |
| CardPool.cs | Identity-based visual reuse; investigate virtualization |
| Arrows.cs | Existing curved arrows; add off-screen endpoints |
| CardWidget.cs, HandCard.cs, HoverLift.cs | Card appearance, fan, hover, counters, physical movement |
| HoverPreview.cs | Existing Oracle/keyword/live info and clamping; refine, add reference window |
| BattlefieldDrag.cs | Existing attack/block drag |
| RequestDialog.cs | Existing choices, ordering, scrolling and Fact or Fiction piles |
| YieldOptionsPanel.cs | Priority settings |
| TableArt.cs, TableFx.cs, Vfx.cs, Juice.cs | Table and animation polish |
| GameSession.cs | State and commands |

Repository documentation reports phase ladder, full control, yields, drag interactions, mana payment, commander tax/damage, card previews, piles, scry/surveil, zone browsers, history, emotes/muting and reconnection. These are reported features, not independently play-tested. Preserve Focus/Table/Windows modes, exact printings/art preferences, illegal-block explanations, incoming unblocked attackers, game log and engine-permitted undo. Reconcile existing highlight palette with proposed semantic colors. Existing campaign friend joining was still to be tested at reviewed revision.

For every remaining design session classify features as implemented, engine-supported, new presentation or needs investigation. Inspect Fabric and upstream Forge before proposing replacement systems. Reuse existing code and test infrastructure; verify local revision before handoff.

### 8.2 Proposed regression scenarios

Use existing scripted players, test decks, predefined boards and EditMode/PlayMode tests where practical. Test 30 unique creatures, 100 identical tokens, 15 attachments, 20 stack entries, revealed opponent hand, off-screen attackers and four crowded boards. Verify no hidden identity leakage, no invalid actions, stable selection during scroll, no duplicated VFX, correct first/double strike and simultaneous damage, readable hover near screen edges, reference window unavailable/offline fallback, and preservation of existing supported decisions. These are proposed acceptance scenarios, not executed tests.

## 9. Implementation handoff (not yet authorized)

Suggested repository destination: docs/design/MTG_FABRIC_GDD.md. Keep approved requirements distinct from proposals. Codex should read the latest GDD, relevant mockups, AGENTS.md if present, and docs/CODEX_HANDOFF.md if present. Verify existing implementation and tests. Work on one approved milestone at a time, preserve Forge authority, avoid unrelated refactors and delegation unless explicitly authorized, run focused tests, document results and stop at milestone boundaries. Do not interpret this draft as permission to implement all features.

## 10. Resume checkpoint

Current stage: final design consolidation after visual identity approval (D31–D39). Next: review full-screen mockups, resolve open details and prepare bounded implementation handoff. All approved directions above supersede earlier proposals where explicitly noted. Exact battlefield perspective, geometry, animation timings, cosmetic equip rules, reference cache and effect provenance remain open. No implementation authorized. Future native C# rules engine replacement remains an unapproved architectural investigation; retain Forge authority and verify interface boundaries before proposing migration. Prior visual mockups and interactive prototypes are not embedded; retain them separately if needed.

## 11. Change log

-   0.1 --- Initial consolidation of current design discussion. No code changes. No final layout, cosmetic catalog, animation timings or implementation scope approved.

-   0.2 --- Approved B+C battlefield direction and visible opponent hands with hoverable revealed cards and optional board focus. Detailed behavior remains under design; no code changes.

-   0.3 --- Approved mirrored battlefield orientation and forward movement with full-contact combat. Special-effect details remain proposals. No code changes.

-   0.4 --- Consolidated adaptive combat, B+ stack, priority, adaptive playmats, decision prompts, detailed hover and right-click card reference; added public repository audit baseline, regression scenarios and revised roadmap. No code changes.

-   0.5 --- Recorded approved hybrid cosmetic collection, profile/deck loadouts, custom image imports and opponent visibility controls; added proposed personalization UX, asset safeguards, repository evidence and milestones. Next: visual effects and sound. No code changes.

-   0.6 --- Approved hybrid audiovisual style, major-event cinematics, dynamic reactive playmats and custom sounds plus sound packs. Added proposed effect library, pacing, audio mixer, reactive asset tiers, repository evidence and test scenarios. Next: deck builder and collection. No code changes.

-   0.7 --- Recorded expanded standalone deck-building direction, card intelligence, current price estimates, salt scores, collection, budget, combos and playtesting; documented repository evidence and external provider uncertainties. Next: campaign mode presentation. No code changes.

-   0.8 --- Approved campaign direction, individual gold, multi-act adventures, hybrid acquisition, free roles and horizontal progression; clarified Standard-based Limited-like campaign and universal format-aware deck builder. Next: menus and settings. No code changes.

-   0.9 --- Approved hybrid cinematic navigation, personalized home, direct-first expandable multiplayer, categorized searchable settings and quick/advanced match setup. Added proposed lobby, save library, contextual menus, results, repository evidence and acceptance checks. Next: accessibility and performance. No code changes.

-   1.0 --- Approved D23-C, D24-B, D25-C, D26-C, D27-C, D28-B, D29-C, D30-C and project-wide principles. Recorded proposed specifications, benchmarks and unresolved dependencies. Next: final visual identity. No code changes or tests.

-   1.1 --- Approved D31-C, D32-C, D33-C, D34-C, D35-C, D36-A, D37-C, D38-C, D39-C. Recorded modern iconography override, owner artistic preference, candidate visual tokens and consolidation plan. Next: mockups and bounded handoff planning. No code changes or tests.


## Consolidation change log (current)

- 2.0 — Working consolidation in the complete handoff archive; preserved v1.1 and added approved D46–D95, pending personalization reconciliation and consolidated requirements.
- 2.1 — Standalone project-context edition; recorded Claude/ChatGPT collaboration, future Astra resumption, current M0 checkpoint, authority boundaries and proposed roadmap. No new feature approvals or implementation claims. Historical baseline retained.
