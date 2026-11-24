# MTG Commander Game: Vision & Plan

Personal, free project for playing Magic with friends. **No monetization of any kind, ever.**
Private while in development; to be made public on GitHub (GPL-3.0, required by Forge) once finished. Friends who receive builds get access to the source.
Developer machine: Windows (experienced developer, new to Unity). Early work is done in Claude's cloud workspace, then handed off to Claude on the local PC.
**GitHub repo: https://github.com/ItsDanl/MTG_Fabric (private).** All work is pushed there (branch `main`).
**UI mockups (Design canvas): https://claude.ai/artifact/HCKD7XEsthJ9CRodRiPQ8R**

## Architecture
- **Unity (C#)**: everything players see: board, animations, menus, deck import, map, the custom UI.
- **Forge engine (Java)**: rules, 34,482 card scripts, AI. Runs in the background as a server. Kept unchanged in its own folder (vendored), **except two small labeled patches** in `patches/` (see below).
  - Uses: `forge-core`, `forge-game`, `forge-ai`, **`forge-gui`** (Forge's UI-independent GUI logic, incl. the human controller), plus data folders from `forge-gui/res` (cardsfolder, tokenscripts, editions, blockdata, setlookup, languages, ai, formats, draft, lists, defaults, deckgendecks).
  - Leave out: Forge's desktop/mobile UIs, Forge's adventure/quest/conquest screens (we reuse Forge Adventure **data** for our Campaign), music, skins, installer.
  - Startup for AI-only tools (`HeadlessMatch.startEngine`): image-cache dirs, language, card + token readers, StaticData, **TypeLists.txt** (basic lands make no mana without it), non-stacking keywords, AI profiles, AI card lists and combos. Human games use Forge's own `FModel.initialize` instead.
  - Pinned Forge commit: `24b9d9660371331996bd8e8b897072e05f9962cc` (2026-11-20). Apply our patches with `bash tools/apply-forge-patches.sh`.
- **Forge patches** (`patches/README.md` in the repo):
  - `0001` shared turns with individual life: `GameRules.setSharedTurnsIndividualLife(true)` + `Player.getLifeTeam()`. Team takes turns/attacks/blocks together; life, poison, commander damage and losses stay per player.
  - `0002` per-turn life-loss cap: a card with `SVar:MaxLifeLossPerTurn:N` caps its controller's life loss per turn (enforced in `Player.loseLife`, works with simultaneous combat damage).
- **Bridge** (our Java code, `bridge/src/mtgbridge/`):
  - `GameServer`: AI-only state stream (protocol v1).
  - `human/HumanGameServer`: **human players** (protocol v2): N human seats + AI seats over JSON Lines/TCP (localhost:7777).
  - Protocol documented in `docs/PROTOCOL.md` in the repo.
- **Our own content folder** `content/custom_cards/`: custom cards (Forge script format), boss emblems, loaded by `CustomContent.java`. Never mixed into Forge's files.
- **Card images**: downloaded from Scryfall (name + set code) on first use and cached; not bundled.
- **Deck import format**: Moxfield "Export for MTG Arena" text (`Commander` / `Deck` headers, `1 Card Name (SET) 123` lines).

## Game modes
1. **Commander**: 2–6 players, humans and/or AI. Decks imported from Moxfield text exports. Three views: Focus, Table (EDHplay-style), Windows.
2. **Brawl.**
3. **Eldrazi Horde**: players cooperate against an automated Eldrazi Horde deck.
   - Decklist source: hordemagic.com "Eldrazi Titans" list (~301 cards: 150 Eldrazi Scion tokens, commons like Ulamog's Crusher, creatures, spells, artifacts, 8 legendary Titan bosses).
   - Base rules from hordemagic.com Basic Horde Rules: shared survivor life (100, minus 15 per extra player), survivors get 3 setup turns, horde casts from the top of its library each wave until an uncommon/rare/mythic is cast, horde creatures have haste and are goaded, damage to the horde mills its library, survivors win when the horde's library and board are empty.
   - Site-specific twists to consider: Titans milled by damage enter and phase out; boss adjustments for some Kozileks.
4. **Eldrazi Overlord**: up to 6 players vs. one AI Overlord.
   - Overlord life: about **30 HP per player**.
   - Overlord has **3 Eldrazi commanders**: **Annihilation**, **Tokens**, **Healing** (lifelink etc.).
   - **Difficulty levels** give the Overlord **emblems** (permanent buffs). Exact emblems TBD; the user is researching what would be fun.
   - Player life setting: shared or individual, amount configurable (patch 0001 makes "individual life + shared turns" possible).
   - Engine basis: Forge's Archenemy (1 vs. many) and Two-Headed Giant (shared team life) support.
5. **Campaign (co-op roguelike, Slay the Spire-style; formerly called "Adventure")**: Standard, 40-card decks (+ deck-size bags), shared team card inventory, 4 heroes vs. 1 enemy, shared turns with individual life, 10 starting max HP, team votes on a branching path, team wins or the run ends, fallen heroes revive at 1 HP, HP capped at max after each fight. Elites/Generals/Bosses get emblems. **Full design: `claude/campaign-mode-design.md`.**
6. **Draft / other modes**: later, using Forge's set data.

## Other goals
- Custom cards designed for fun (written in Forge's card-script format), including custom Eldrazi.
- A much better UI than Forge, designed together (mockups first, then built).

## UI mockups (2026-11-20, draft 3)
Design canvas "MTG Fabric UI Mockups" (link above), all interactive: **Focus view** (your board + opponent pods), **Table view** (EDHplay-style, every board on one pannable/zoomable table) and **Windows view** (resizable opponent windows), **Card browser** (drag cards into zones: Cultivate, Scry), **Campaign fight** (boss on top, your board below, hand at bottom, ally boards minimized on the right). Keyword VFX (hexproof shimmer, flying lift, etc.). Campaign map still draft 1. Details: `claude/ui-ux-decisions.md`.
Look: dark game table; Inter + Space Grotesk; highlight language from Forge's `selection` messages: blue = actionable (#66CCFF, Forge's own highlight color), amber = Auto would tap (#F2B447), white ring + check = chosen, orange = target, dimmed = not usable.

## Build order
1. ✅ **Done.** Proof of concept: Forge engine with no graphics. 33,941 cards load in ~4.5 s; AI games run start to finish (2, 3 and 4 players).
2. ✅ **Done.** Bridge.
   - 2a: JSON game-state stream (`GameServer`, `StateJson`, protocol v1) + stand-in viewer `tools/watch_game.py`.
   - 2b: **human players via Option B** (`human/` package, protocol v2). Forge's `PlayerControllerHuman` drives prompts, buttons, Arena-style highlights (playable cards, auto-tap preview) and questions; our `JsonGuiGame` turns them into JSON. Tested with `tools/scripted_human.py`: 1 human vs AI, **2 humans + 1 AI**, auto-pay and **manual mana tapping**, hidden hands. Bugs fixed on the way: reader-thread deadlock; actionable highlights needed a Forge preference.
   - ✅ Forge patches 0001 and 0002, tested (see Architecture).
   - ✅ UI mockups draft 3.
3. **Next:** handoff to the local PC (Maven/Gradle build replacing `tools/dev-build.sh`), then a Unity scene that connects and shows basic state as text.
4. Real board: Scryfall images, zones, clicking to play (follow the mockups).
5. Moxfield deck import (text parser already exists).
6. **MVP:** one human vs. Forge AI in our Unity UI.
7. Online multiplayer with friends (needs smaller "diff" messages instead of full snapshots, and non-localhost connections).
8. Eldrazi modes (Horde, then Overlord) + first custom cards.
9. UI redesign pass.
10. Campaign mode (engine side ready: patch 0001 + emblems).

Also done: 4-heroes-vs-1-boss engine experiments (`experiments/TeamBattleTest.java`, modes `separate`/`shared`/`coop`) and 7 tested boss emblems; results in the Campaign design doc.

## Decision: human input = Option B (2026-11-20) — built and tested
Reuse Forge's own human controller (`PlayerControllerHuman` in `forge-gui`) and implement its GUI interface, translating each call into JSON for Unity. Reasons: every one of Forge's 113 decision types works from day one, and **manual mana tapping** is wanted (Forge also offers auto-pay). The user accepts the extra `forge-gui` "clutter" for a better experience.

## Known follow-ups
- Sideboarding between games (returns "no change" for now).
- `assignCombatDamage` / `assignAmount` have server-side defaults if the screen sends nothing.
- Forge's replay recorder logged a harmless ConcurrentModificationException once.
- War Drums emblem: one test game showed attacks without a logged trigger; recheck.
- `HumanGameServer` doesn't yet expose the coop rule / emblems (only the AI test harness does).
- Card browser protocol: new `arrange` request (Forge `manipulateCardList`, enable `UI_SELECT_FROM_CARD_DISPLAYS`) for Scry; destination hints for Cultivate-style chains.

## Handoff to local PC (to do)
- Clone `ItsDanl/MTG_Fabric`, download the pinned Forge commit into `vendor/forge/`, run `bash tools/apply-forge-patches.sh`.
- Replace `tools/dev-build.sh` (cloud-only, uses system packages and stand-ins in `tools/dev-stubs/`) with a proper Maven or Gradle build of `bridge/` that depends on Forge's `forge-core`, `forge-game`, `forge-ai`, `forge-gui` modules.
- Then begin the Unity work (step 3).
