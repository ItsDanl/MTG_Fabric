# Our changes to Forge

Forge in `vendor/forge/` is kept unchanged **except** for these small, clearly labeled patches.
Every changed line in Forge has a `MTG_Fabric patch 000X` comment, so you can search for it.

| Patch | What it does | Why |
|---|---|---|
| `forge-0001-shared-turns-individual-life.patch` | New rule `GameRules.setSharedTurnsIndividualLife(true)`: a team takes turns, attacks, blocks and holds priority **together** (like Two-Headed Giant), but each player keeps **their own life total**, poison, commander damage, and **loses on their own**. Adds `Player.getLifeTeam()` and uses it where Forge previously shared life/losses. | Campaign mode: 4 heroes vs 1 boss, everyone acts at once, heroes can die individually and revive later. |
| `forge-0002-max-life-loss-per-turn.patch` | A card with `SVar:MaxLifeLossPerTurn:N` (in the command zone or on the battlefield) means its controller can't lose more than N life per turn. Checked inside `Player.loseLife()`, so simultaneous combat damage adds up correctly. | The "Unbreakable" boss emblem. Not possible in card script alone (tested). |
| `forge-0003-free-mulligan-commander.patch` | Commander games always get a free first mulligan, also with two players (Forge only does it with 3+ players or in Brawl). | House rule of the user's playgroup. Forge has no setting for it. |

Real Two-Headed Giant games are unaffected: `getLifeTeam()` returns the whole team there, exactly like before.

## Applying (after downloading Forge at the pinned commit)
```bash
bash tools/apply-forge-patches.sh
```
This runs `git apply` for each patch in order, inside `vendor/forge/`.

## When updating to a newer Forge
1. Download the new Forge version into `vendor/forge/`.
2. Run `bash tools/apply-forge-patches.sh`. If a patch no longer applies cleanly, the surrounding Forge code changed:
   re-do the small edit by hand (search for the method names above), then regenerate the patch with `git diff`.
3. Re-run the tests: `experiments/TeamBattleTest` in `coop` mode, with and without `-Demblems="Boss Emblem - Unbreakable"`.

## Tested (2026-11-20)
- Patch 0001, `coop` mode, 4 heroes vs boss: heroes end with different life totals; a hero dies and the team keeps fighting
  and can still win; the boss wins only when all heroes are dead; games stay fast (~12 turns vs ~25 with separate turns).
- Patch 0002, Unbreakable emblem: boss life loss capped at exactly 5 per turn while heroes dealt up to 107 combat damage in a turn.
