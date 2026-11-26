# Feature parity: Forge and MTG Arena vs. MTG Fabric

_Reviewed 2026-11-25; updated 2026-11-26 (yields, game log, settings)._ ✅ have it · 🟡 partly · ❌ missing. "Bridge" = needs a protocol/`JsonGuiGame` change;
"Client" = Unity only. Forge is the authority, so most rows only need Forge's existing mechanism exposed.

## 1. Priority, stops and passing (the user's main concern)
| Feature | Forge | Arena | Us | Work |
|---|---|---|---|---|
| Stop per **step**, separately for your turn / opponents' turns | ✅ all steps incl. Upkeep, Draw, each combat step, End | ✅ phase ladder, click a step to toggle | ✅ (2026-11-25) 10-step ladder: Upkeep, Draw, Main, Combat, Attack, Block, Damage, End combat, Main 2, End | – |
| Cleanup / untap | – (no priority) | – | – | none |
| Full control **while Ctrl is held** | – | ✅ hold Ctrl | ✅ (2026-11-25) | – |
| Full control **locked on** | ✅ (no auto-pass) | ✅ Ctrl+Shift | ✅ (2026-11-25) Ctrl+Shift, "FULL CONTROL · LOCKED" over the ladder | – |
| Pass to next stop (Space) | ✅ OK | ✅ | ✅ Space/Enter | – |
| Pass turn, but stop if opponent acts (Enter) | ✅ end-turn yield + interrupts | ✅ | ✅ (2026-11-26) Shift+Enter = Forge end-turn yield; its interrupts set in Yield options / Settings | – |
| Pass unconditionally (Shift+Enter) | ✅ yield, interrupts off | ✅ | ✅ turn every interrupt off in Yield options | – |
| Yield until the stack is empty / resolve all | ✅ `autoPassUntilStackEmpty` | ✅ "Resolve all" | ✅ (2026-11-26) "Resolve all" above the main button (priority, 2+ items) | – |
| Interrupt yield when an opponent casts / attacks / targets you / triggers / reveals / board wipe | ✅ six `YIELD_INTERRUPT_ON_*` options | 🟡 implicit | ✅ (2026-11-26) all six, gear › Yield options and menu › Settings (default: spells, attacks, targeting, board wipes) | – |
| Auto-pass when you have nothing to do | ✅ `YIELD_AUTO_PASS_NO_ACTIONS` | ✅ | ✅ | – |
| Cancel an active yield | ✅ Cancel on the lock input | ✅ | ✅ (2026-11-26) the state reports the yield; a pill over the main button shows it, click to stop (tested) | – |

## 2. Triggers and repeated abilities
| Feature | Forge | Arena | Us | Work |
|---|---|---|---|---|
| Auto-yield a specific ability ("always pass for this") | ✅ `setShouldAutoYield`, shortcut Y/N | ✅ right-click stack item | ✅ (2026-11-25) "Always pass" under the stack spotlight | – |
| Optional trigger: always accept / always decline | ✅ `setTriggerDecision` | ✅ | ✅ (2026-11-25) "Always yes / no" under the stack spotlight (your optional triggers) | – |
| Order simultaneous triggers | ✅ request | ✅ (auto option) | ✅ via request popup | – |
| Disable all auto-yields / auto-triggers | ✅ | – | ✅ (2026-11-26) Yield options: ignore / forget all | – |

## 3. Actions and shortcuts
| Feature | Forge | Arena | Us | Work |
|---|---|---|---|---|
| Undo (Z) | ✅ | ✅ | ✅ Z | – |
| Attack with everything | ✅ alpha strike (shortcut) | ✅ "All attack" | ✅ Forge's Alpha Strike button, shown as "All attack" | – |
| Concede | ✅ | ✅ | ✅ (2026-11-25) gear menu, click twice | – |
| Tap all mana sources (Arena double-Q) | 🟡 click mana in pool | ✅ | ❌ | Client: tap untapped mana sources one by one via `selectCard` |
| Right-click / hold to zoom a card | ✅ | ✅ | ✅ | – |
| Shortcut help overlay | ✅ show hotkeys | ✅ settings page | ✅ (2026-11-25) "?" button / F1: How to play | – |
| Macros (record / repeat actions) | ✅ | – | ❌ | low priority |
| Choose which ability to activate | ✅ | ✅ | ✅ via request popup | – |

## 4. Information
| Feature | Forge | Arena | Us | Work |
|---|---|---|---|---|
| Game log (every event, not just plays) | ✅ console | 🟡 | ✅ (2026-11-26) Forge's log (lands, combat, damage, life, zone changes, turns) in the history column | – |
| Targeting arrows | ✅ | ✅ | ✅ | – |
| Combat view (who attacks whom) | ✅ | ✅ | ✅ labels + arrows | – |
| Graveyard / exile / revealed cards of anyone | ✅ | ✅ | ✅ popups | – |
| Storm count, mana lost warning, "remind on priority" | ✅ prefs | 🟡 | ❌ | Bridge prefs |
| Sideboarding between games | ✅ `sideboard()` | ✅ (Bo3) | ❌ keeps the deck | later |

## 5. Arena-only touches (not in Forge)
Emotes/mute (online with friends), turn timer/rope (not wanted for friends), phase labels on L, pet/sleeve
cosmetics (skip: no monetisation, cosmetics optional). Tips on the loading screen: worth adding once the
controls above exist — they teach the shortcuts.

## Suggested order
1. Every step as its own stop on the phase ladder (both turns).
2. Ctrl hold = temporary full control, Ctrl+Shift = locked, with an indicator.
3. Yield controls: cancel yield, resolve-all, interrupt options (Forge prefs) in a settings popup.
4. Auto-yield / always-accept on stack items and optional triggers.
5. Attack-all button, Concede in the gear menu, shortcut help overlay, loading-screen tips.
6. Full game log; tap-all-mana; storm/mana-lost prompts.
