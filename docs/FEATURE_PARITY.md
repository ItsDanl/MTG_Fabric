# Feature parity: Forge and MTG Arena vs. MTG Fabric

_Reviewed 2026-11-25._ ✅ have it · 🟡 partly · ❌ missing. "Bridge" = needs a protocol/`JsonGuiGame` change;
"Client" = Unity only. Forge is the authority, so most rows only need Forge's existing mechanism exposed.

## 1. Priority, stops and passing (the user's main concern)
| Feature | Forge | Arena | Us | Work |
|---|---|---|---|---|
| Stop per **step**, separately for your turn / opponents' turns | ✅ all steps incl. Upkeep, Draw, each combat step, End | ✅ phase ladder, click a step to toggle | 🟡 5 grouped pips (Begin/Main/Combat/Main 2/End): can't stop at just Upkeep, Declare Blockers or End step | Client: show every step in `GameSession.StopPhases` (10) as its own stop; bridge already takes per-step stops (`setPhaseStops`) |
| Cleanup / untap | – (no priority) | – | – | none |
| Full control **while Ctrl is held** | – | ✅ hold Ctrl | ❌ Ctrl *toggles* | Client: hold = temporary |
| Full control **locked on** | ✅ (no auto-pass) | ✅ Ctrl+Shift | 🟡 Ctrl toggle | Client: Ctrl+Shift = lock, with an on-screen indicator |
| Pass to next stop (Space) | ✅ OK | ✅ | ✅ Space/Enter | – |
| Pass turn, but stop if opponent acts (Enter) | ✅ end-turn yield + interrupts | ✅ | 🟡 Shift+Enter = Forge end-turn yield; interrupt settings not exposed | Bridge: set Forge's `YIELD_INTERRUPT_ON_*` prefs |
| Pass unconditionally (Shift+Enter) | ✅ yield, interrupts off | ✅ | 🟡 same as above | see interrupts |
| Yield until the stack is empty / resolve all | ✅ `autoPassUntilStackEmpty` | ✅ "Resolve all" | ❌ | Bridge + button on the stack |
| Interrupt yield when an opponent casts / attacks / targets you / triggers / reveals / board wipe | ✅ six `YIELD_INTERRUPT_ON_*` options | 🟡 implicit | ❌ (Forge defaults only: spells + attackers) | Bridge action + settings page |
| Auto-pass when you have nothing to do | ✅ `YIELD_AUTO_PASS_NO_ACTIONS` | ✅ | ✅ | – |
| Cancel an active yield | ✅ Cancel on the lock input | ✅ | 🟡 since the mulligan fix Forge's "Waiting…" prompt enables Cancel while a yield is active; untested | Test it; `updateAutoPassPrompt` is still a no-op in the bridge |

## 2. Triggers and repeated abilities
| Feature | Forge | Arena | Us | Work |
|---|---|---|---|---|
| Auto-yield a specific ability ("always pass for this") | ✅ `setShouldAutoYield`, shortcut Y/N | ✅ right-click stack item | ❌ | Bridge action + stack item menu |
| Optional trigger: always accept / always decline | ✅ `setTriggerDecision` | ✅ | ❌ (asked every time) | Bridge action + option in the request popup |
| Order simultaneous triggers | ✅ request | ✅ (auto option) | ✅ via request popup | – |
| Disable all auto-yields / auto-triggers | ✅ | – | ❌ | Bridge, settings |

## 3. Actions and shortcuts
| Feature | Forge | Arena | Us | Work |
|---|---|---|---|---|
| Undo (Z) | ✅ | ✅ | ✅ Z | – |
| Attack with everything | ✅ alpha strike (shortcut) | ✅ "All attack" | 🟡 protocol only, no button/key | Client: button during declare attackers |
| Concede | ✅ | ✅ | 🟡 protocol only; leaving the game doesn't concede | Client: Concede in the gear menu |
| Tap all mana sources (Arena double-Q) | 🟡 click mana in pool | ✅ | ❌ | Client: tap untapped mana sources one by one via `selectCard` |
| Right-click / hold to zoom a card | ✅ | ✅ | ✅ | – |
| Shortcut help overlay | ✅ show hotkeys | ✅ settings page | ❌ | Client |
| Macros (record / repeat actions) | ✅ | – | ❌ | low priority |
| Choose which ability to activate | ✅ | ✅ | ✅ via request popup | – |

## 4. Information
| Feature | Forge | Arena | Us | Work |
|---|---|---|---|---|
| Game log (every event, not just plays) | ✅ console | 🟡 | 🟡 history = what was played | Bridge: forward Forge's game log |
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
