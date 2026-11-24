# Campaign Mode Design ("Slay the Spire" co-op)

Status: design draft, updated 2026-11-20. Renamed from "Adventure mode" to **Campaign** (Forge's own mode is still called Adventure below, where we talk about what we reuse from it). Based on research into Forge's Adventure mode and engine tests run in the cloud workspace. Balance numbers are TBA.
UI mockups: https://claude.ai/artifact/HCKD7XEsthJ9CRodRiPQ8R (artboards "Campaign: party vs boss" and "Campaign map").

## Core rules (decided by the user)
- **Format:** Standard-legal cards. **Starting deck size limit: 40 cards.**
- **Team:** up to 4 players, **co-op vs. 1 enemy per fight**. The enemy has its own deck and a health pool, so fights are fast.
- **Turn structure: shared team turns, individual life** (decided: option "b"). All heroes act at the same time; each hero has their own life total. ✅ Implemented by Forge patch 0001 (see Technical notes).
- **Hero health:** each player starts the run with **10 max HP**. Equipment, relics and pickups raise max HP, heal, or give other bonuses.
- **Path:** Slay the Spire 2-style branching map. **The team votes** on the next node.
- **Win or lose together:** the whole team must win the fight to move on. If the team loses, **the run ends**.
- **Death and revival:** a hero who dies during a fight the team still wins **revives at 1 HP** for the next fight. This makes healing events, healing items and max-HP gear valuable.
- **Max HP cap:** during a fight, lifegain can push a hero **above** max HP (so lifegain decks work). **After the fight, HP is capped at max HP.**
- **Shared card inventory:** cards collected during the run go into a **team inventory**; players build their decks from it.
- **Deck size gear (relics):** raise a player's deck size limit above 40.
  - **Bigger Pockets:** +1
  - **Satchel:** +5
  - **Backpack:** +10
- **Other game modes** (separate from Campaign): Commander, Brawl, Eldrazi Horde (and Eldrazi Overlord).

### HP bookkeeping (run state, outside the Forge game)
```
before fight:  startingLife = currentHP                (dead heroes from last fight: 1)
during fight:  normal Magic life; can go above maxHP
after a won fight:
    if hero life <= 0 → currentHP = 1   (revived)
    else             → currentHP = min(life, maxHP)
after a lost fight: run over
```
Implemented with `RegisteredPlayer.setStartingLife(currentHP)`, which Forge's engine already supports.

## Fight screen (see ui-ux-decisions.md)
Enemy board always visible on top, your board below it, your hand at the bottom, ally boards minimized on the right (zoom in place or open full board).

## Encounters
- **Normal battles and events:** use what Forge's Adventure mode calls bosses (and its other enemies) as regular encounters, some with stronger decks, some weaker.
- **Elites, Generals and Bosses:** stronger enemies with **emblems** that give them a gimmick, alone or combined, plus more (bigger life, starting cards, phases).

### Boss emblems (custom cards in `content/custom_cards/`, all tested in real 4-vs-1 fights)
| Emblem | Effect | Test result |
|---|---|---|
| Spirit Ward | Whenever you're dealt damage, create a 1/1 flying Spirit | ✅ Works. Dozens of Spirits per game. |
| Blood Harvest | Whenever a creature you control dies, gain 2 life | ✅ Works. |
| Swarm Strength | Creatures you control get +1/+1 for each other creature you control | ✅ Works. Three 2/2s became 4/4s. |
| Phyrexian Retaliation | Whenever you're dealt damage, create a 3/3 haste lifelink Phyrexian per 1 damage (uses Forge's existing 3/3 lifelink Phyrexian Wurm token) | ✅ Works. **Very strong:** boss won on turn 6 with eight tokens. Final-boss tier, or scale it (e.g. per 5 damage). |
| Vengeful Overlord | Whenever you're dealt damage, may deal 3 to target creature, then may cast a spell from hand for free | ✅ Works. Fired 6–14 times per game. |
| War Drums | Whenever a creature you control attacks, 1 damage to each opponent and gain 1 life | ✅ Works. **Very strong against 4 heroes** (each attacker hits all 4): boss won by turn 4 in 2 of 3 games. One game showed attacks with no trigger logged; follow up. |
| Unbreakable | **v4:** "You can't lose more than 5 life each turn": the card just sets `SVar:MaxLifeLossPerTurn:5`, enforced by Forge patch 0002 | ✅ Works. Boss lost exactly 5 per turn while heroes dealt up to 107 combat damage in a turn. (v1–v2 in card script failed: combat damage is simultaneous; v3 was a per-source cap.) Fights last longer (~20 turns). |

Observations: Forge's AI boss (Garruk deck) rarely attacks into 4 heroes, so "on attack" emblems need bosses that start with creatures or have aggressive decks. Emblems are easy to write: Forge's Adventure mode already ships 68 similar custom cards (e.g. `garruk_boss_effect_phaseone` / `phasetwo` for multi-phase bosses).

## What Forge's Adventure mode already has (research)
Forge's Adventure mode lives in `forge-gui-mobile` (map, scenes) plus data in `forge-gui/res/adventure/`. The **battle side uses only engine features** we already have.

| Forge Adventure feature | What's there | Reuse for Campaign? |
|---|---|---|
| **Items** (`common/world/items.json`) | 200 items, RPG slots: Neck, Left, Right, Boots, Body, Ability1/2, plus 69 consumables | ✅ Import as relics/equipment (Standard-filtered where they put cards in play). |
| **Item effects** (`EffectData`) | `lifeModifier` (43 items), `startBattleWithCard` (75), `startBattleWithCardInCommandZone` (26), `changeStartCards` (7), `startBattleScript`, `opponent` (debuff the enemy), `cardRewardBonus`, `goldModifier`, `extraManaShards` | ✅ Same engine calls: `setStartingLife`, `addExtraCardsOnBattlefield`, `addExtraCardsInCommandZone`, `setStartingHand`, `addStartGameScript`, `setManaShards`. |
| **Custom cards** (`common/custom_cards/`) | 68 scripts: boss effects, item cards | ✅ Same loader (`CustomContent.java`). |
| **Enemies** (`common/world/enemies.json`) | 464 enemies (deck, life 8–100, AI profile, difficulty, rewards); 40 bosses | ✅ Encounter roster. |
| **Rewards** (`RewardData`) | `deckCard` (cards matching your deck's colors), `card` (filters: rarity/type/subtype/color/edition/keyword/mana cost), `gold`, `shards`, `item`, `life`, `Union` (pick from a set) | ✅ Reward tables. |
| **Difficulty** | Easy/Normal/Hard/Insane: starting life 16/12/8/7, enemy life ×0.8/1/1.5/2.5 | ✅ Ascension basis. |
| **Shops** | 278 themed shops | ✅ Shop themes. |
| **Events** | Booster Draft and Sealed using Forge's draft code | ✅ Team draft node. |
| **Starter decks** | Per color/guild "Adventure - Low …" decks (~40 cards) | ✅ Starter decks. |
| Overworld map, sprites, towns, dungeons, movement | `forge-gui-mobile` (libGDX) | ❌ Replaced by our Unity path map. |

## Reinventing map-only items (no walking on a voted path)
Forge's Adventure has items that only matter while walking: 10 speed boots (`moveSpeed`), Manasight Amulet (`colorView`), 6 teleport runes, 5 map staffs. Proposed versions:

| Forge item | Original | Campaign version |
|---|---|---|
| Speed boots (Sandals 1.1 → Mithril 1.3) | Walk faster | **Scouting range:** see node details further ahead (e.g. Sandals +1 row, Mithril +3). Boots that also had life keep it. |
| Manasight Amulet | See enemy colors on the map | **Foresight:** see each enemy's colors and emblems before voting. |
| Teleport runes | Teleport to a town | **Shortcut:** once per act, move to any node in the next row, ignoring paths. |
| White Staff | Heal 50% on the map | **Field medic:** once per act, heal a hero 50% of max HP between fights. |
| Black Staff | Hide from enemies | **Sneak:** skip a battle node (no fight, no reward). |
| Blue Staff | Fly | **Fly over:** jump two rows ahead. |
| Red Staff | Remove the nearest enemy | **Clear the way:** turn the next battle node into a treasure node. |
| Green Staff | Sprint | **Extra vote / reroll:** your vote counts double once, or reroll the next row's node types. |
| Fortune Coin etc. | Shop discount, bonus card rewards | ✅ Keep as is. |

## Run structure (draft)
- **3 acts**, each a different plane/biome. Act boss at the end; final boss could be the Eldrazi Overlord.
- **Branching map**, Slay the Spire 2-style; the team votes on each node. Ties go to a rotating "Pathfinder".

| Node | Purpose |
|---|---|
| ⚔️ Battle | Normal enemy. Card rewards into the team inventory (`deckCard`-style: matches colors) + gold. |
| 💀 Elite / General | Emblem enemy; guaranteed relic/equipment. |
| 👑 Boss | End of act. Emblems, phases. Big rewards; heal or max-HP up. |
| 💰 Treasure | Equipment/relic (incl. deck-size bags). |
| 🛒 Booster shop | Buy Standard packs (Forge generates them), single cards, healing, card removal. |
| 🔄 Draft table | Team opens packs and passes them (Forge draft code). |
| 🔥 Campfire | Heal, upgrade a card, or remove a card. |
| ❓ Event | Story choice with risk/reward: healing shrines, cursed items, gambles. |

## Healing and max-HP sources (because death matters)
- Equipment with `lifeModifier` (43 Forge items) = **max HP up**.
- Consumables: healing potions; "Phoenix Feather" (revive at full HP instead of 1).
- Campfire heal; shop healing; event shrines; boss-kill heal.
- Team relics: e.g. "Blood Pact: when a teammate dies in a fight, every other hero gains 2 life."

## Technical notes
- **4-vs-1 works** (team numbers). **Relics work** (+life, cards in play), using the same engine calls as Forge's Adventure mode.
- **Forge patch 0001 (done, tested):** `GameRules.setSharedTurnsIndividualLife(true)`. Heroes take turns, attack, block and hold priority together, but keep their own life, poison and commander damage and lose individually (`Player.getLifeTeam()`). Tested in `coop` mode: heroes end fights with different life totals; a hero can die while the team fights on and still wins; the boss wins only when all heroes are dead; ~12 turns per fight (vs ~25 with separate turns).
- **Forge patch 0002 (done, tested):** `SVar:MaxLifeLossPerTurn:N` on any card in the command zone or battlefield caps its controller's life loss per turn (Unbreakable).
- Patches live in the repo's `patches/` folder; apply with `bash tools/apply-forge-patches.sh`.
- Balance is TBA; we can run hundreds of AI fights automatically (`bridge/src/mtgbridge/experiments/TeamBattleTest.java`, modes `separate` / `shared` / `coop`, with `-Demblems` and `-DbossStart` options).

## Next steps for this mode
1. Run-state bookkeeping (HP, max HP, gold, team inventory, deck-size limits, items) in the bridge, with automated AI runs for balance.
2. Expose the coop rule and emblems in `HumanGameServer` (currently only the AI test harness uses them).
3. Import Forge's Adventure items/enemies/rewards from its JSON into our own data folder, filtered to Standard.
4. Unity map, voting and inventory UI (after the core Unity board exists), following the mockups.
