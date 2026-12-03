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
| Tap all mana sources (Arena double-Q) | 🟡 click mana in pool | ✅ | ✅ Space / the main button = Forge's Auto pay (taps exactly what the cost needs; Forge's payment stops tapping once paid, so "tap everything" has no further effect) | – |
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
Emotes/mute (✅ 2026-11-26: click your portrait, six fixed emotes, bubbles for everyone, mute in the gear menu), turn timer/rope (not wanted for friends), phase labels on L, pet/sleeve
cosmetics (skip: no monetisation, cosmetics optional). Tips on the loading screen: worth adding once the
controls above exist — they teach the shortcuts.

## Suggested order
1. Every step as its own stop on the phase ladder (both turns).
2. Ctrl hold = temporary full control, Ctrl+Shift = locked, with an indicator.
3. Yield controls: cancel yield, resolve-all, interrupt options (Forge prefs) in a settings popup.
4. Auto-yield / always-accept on stack items and optional triggers.
5. Attack-all button, Concede in the gear menu, shortcut help overlay, loading-screen tips.
6. Full game log; tap-all-mana; storm/mana-lost prompts.

## Arena vs MTG Fabric during play (2026-11-26)
Checked against Arena's in-game features one by one; ✅ = we have it, ➕ = we go further.

| Arena | MTG Fabric |
|---|---|
| Click / drag a card to play it; playable cards glow | ✅ same, also from the command zone (commander pedestal) |
| Auto-pay, click lands to pay manually | ✅ Auto + manual; Esc cancels and untaps |
| Targeting arrows, attack/block by click or drag | ✅ arrows; drag a creature onto a player or planeswalker to choose whom it attacks |
| Keys (Arena: Space = pass, Enter = pass turn unless an opponent acts, Shift+Enter = pass turn even if they do, Ctrl / Ctrl+Shift = full control, Z = undo, Esc = menu) | ✅ same bindings (2026-11-26); Esc first cancels what is in progress, else opens the gear menu |
| Pass / resolve / resolve all / pass turn | ✅ Space, Resolve all, Enter, Shift+Enter; ➕ a pill shows an active pass and stops it |
| Phase stops, full control (Ctrl / Ctrl+Shift) | ✅ ➕ one stop per step (10 steps) for your turn and opponents' turns |
| Auto-yield for a repeated ability | ✅ ➕ also Always yes / Always no for your optional triggers, and six interrupt options |
| Card zoom on hover | ✅ ➕ Oracle text and every keyword explained beside it |
| Scry / surveil, searches, reveals, modes, X, ordering, damage split | ✅ one centre-stage look for all of them; X capped at what you can pay |
| Emotes, mute | ✅ |
| Game log | ➕ Arena has none; we show Forge's full log (lands, combat, damage, life, cards moving) |
| Undo | ➕ Z undoes where the rules allow (Forge) |
| Commander: tax, commander damage, 4 players, free first mulligan | ✅ |
| Rules engine | Forge (every card it supports; cards without a script are reported when the deck is checked) |

Arena's keys are from fan guides (no official list was found): [Beginner's guide to MTGA: hotkeys](https://sites.google.com/view/beginners-guide-to-mtga/hotkeys-and-using-the-interface),
[Draftsim: MTG Arena keyboard shortcuts](https://draftsim.com/mtg-arena-keyboard-shortcuts/). Arena's L (show phases) is not needed: the phase
ladder is always shown.

Not like Arena on purpose: no turn timer (friends), no cosmetics or store (never any monetisation).
Open: sideboarding between games (not used in Commander). Every decision view has been seen in a real test game
(`DecisionGallery`, `DivideGallery`: Rolling Thunder X=6 split between a player and a creature).

## Board readability: Arena vs MTG Fabric (2026-12-03)
How the board *reads*, checked with the Test table boards in `content/devtests/` (number in the last column).
Arena's behaviour comes from MTG Arena Zone's "Playing a Match" guide, Hipsters of the Coast's in-match screen guide,
Popular Science's interview with Arena's developers, and complaints on Wizards' feedback forum (links at the end).
✅ = as good · ➕ = better · ❌ = worse or missing · ❓ = to check on the board.

| What | Arena | MTG Fabric | Board |
|---|---|---|---|
| Damage on a creature | Drawn as if its toughness were lower (it isn't, which misleads) | "−N" badge, red P/T outline; toughness stays true (2026-12-03: it used to be lowered, like Arena) | ➕ 06 |
| Changed power / toughness | Coloured | Green above the printed value, red below (printed values from Forge's card rules) | ✅ 02 |
| Changed cost (tax, reductions) | New cost with a sparkle | ❓ commander tax shown on the command zone; changed costs in hand unknown | ❓ 09 |
| "Can't be countered" / prevention | Red aura on the card | ❌ nothing | ❓ 08 |
| Abilities on battlefield cards | Icons along the frame; "…" for more | Keyword icons + full text on hover | ✅ 10 |
| The stack | Right side; hover for targets; a huge stack opens in the middle | Spotlight with kind (cast / activated / triggered), source line highlighted, target arrows | ❓ 04 |
| Which lands Auto will tap | Highlighted while hovering a spell | Amber highlight (Forge's auto-tap preview) | ✅ |
| Who is still unblocked | Hover the defending player | ⚔ N incoming on the player, all the time | ➕ 01 |
| Piles of identical creatures | Click the number to attack / block with the whole pile; a pile can block a pile | Piles (×N); a click uses one card at a time | ❓ 11 |
| Who blocks whom on a busy board | A frequent complaint: hard to tell, sometimes no lines at all | Creatures in combat line up across from each other (a blocker takes its attacker's slot), so the arrows are short and never cross | ➕ 01 |
| How you block | Click your creature, then the attacker | Same (2026-12-03; Forge's own order, attacker first, silently assigned blockers to the pre-selected first attacker) | ✅ 01 |
| Auras / equipment on a creature | Tucked under it, partly covering text (an accessibility complaint) | Tucked behind it, and a name tag per attachment across the top of the host; hover a tag for the card | ➕ 02 |
| Why a card moved (died, exiled, bounced) | Animations and guide lines | Game log + event banners; card movement animation unclear | ❓ 03, 13 |
| An action that isn't allowed | The card *causing* the restriction flashes red | Blocks: the attacker shakes and a note says why ("Flying: only creatures with flying or reach can block it"). Other refusals: the clicked card shakes | ✅ blocks, ❌ others |
| Playable cards | Blue outline | Blue glow, also in the command zone | ✅ |
| Phase stops | Click a step on the ladder | Same, 10 steps, both turns | ✅ |

Sources: [MTG Arena Zone: Playing a Match](https://mtgazone.com/playing-a-match/) ·
[Hipsters of the Coast: the in-match screen](https://www.hipstersofthecoast.com/2018/03/how-to-play-mtg-arena-the-in-match-screen/) ·
[Popular Science: how Arena digitized Magic](https://www.popsci.com/section/hobbies-projects/magic/) ·
[Feedback: "make it more clear what is blocked"](https://feedback.wizards.com/forums/918667-mtg-arena-bugs-product-suggestions/suggestions/45967579-suggestion-make-it-more-clear-what-is-blocked) ·
[Feedback: "Barriers to Play" (overlapping cards, text size)](https://feedback.wizards.com/forums/918667-mtg-arena-bugs-product-suggestions/suggestions/47762843-barriers-to-play)
