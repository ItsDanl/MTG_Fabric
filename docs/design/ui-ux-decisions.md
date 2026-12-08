# UI / UX decisions (draft 3)

Inspiration: **MTG Arena** (overall feel, hand, hover, stack, auto-tap preview, card browser, keyword effects), **Forge / MTGO** (complete data per player, full phase list with stops), **Hearthstone** (minimal board text, clear turn ownership, big contextual main button, play announcements, history rail), **EDHplay** (every Commander board on one pannable table).
Mockup canvas: https://claude.ai/artifact/HCKD7XEsthJ9CRodRiPQ8R (copy in the repo at docs/ui-mockups/)

## Principles
1. **Three levels of detail: glance → hover → click.**
   - *Glance* (always visible): numbers, icons and keyword effects only: life, P/T, counters, tapped, summoning sick, zone counts.
   - *Hover* (any card, anywhere): the **Inspector** shows the full card, rules text and a plain-English glossary of its keywords.
   - *Click*: act (play, tap, target), or open a zone / focus an opponent.
2. **Every player's state is visible without clicking.**
3. **One highlight language everywhere** (from Forge's `selection` messages): blue = you can play/use it; amber = Auto would tap it; white ring + check = chosen; rose + crosshair = valid target. Never color alone.
4. **Clear turn ownership** (Hearthstone): lit active player, phase ladder, main button says what pressing it does.
5. **Reduce, don't hide**: land stacks with counts, identical tokens collapse ("Goblin ×9"), text only on hover.
6. **Keyboard + mouse**: Space pass, Enter end turn, Z undo, Ctrl full control; 1–3 focus an opponent, 0 overview.

## Three Commander views (player picks, switch any time)
- **Focus** (`Main.dc.html`): your board large; opponents as pods on top; click a pod to focus it.
- **Table** (`TableView.dc.html`, EDHplay-style): every player's full mat on one table (2×2 for 4 players, grows for more). Drag empty space to pan, wheel / +/− to zoom, "Fit table" shows everyone.
- **Windows**: your board docked; each opponent in a window you can drag, resize, minimize, maximize; "Arrange side by side".
- In every view: hand and main button stay docked at the bottom; inspector floats on hover.

## Keyword VFX (at a glance, like Arena)
Hexproof = blue hex-field shimmer · Shroud = grey hex field · Flying = lifted card with deep shadow · Deathtouch = green glow · Lifelink = gold inner pulse · Indestructible = gold outline · Menace = red smoke at the base · Haste = speed streaks · Ward = faint blue ring (planned) · Vigilance/Trample/First strike = small icons only (too common for effects). Hover still explains each keyword in words, so the effects never carry meaning alone.

## Card browser (two-zone choices, Arena-style)
- One dialog with **named zones**; drag cards between them (or click the arrow buttons). Each zone shows its limit ("1 card"); **Done** lights up only when valid; Reset puts everything back.
- Scry / Surveil: Top (ordered, position badges, first = top) and Bottom (or Graveyard).
- Cultivate-style: Battlefield (tapped) and Hand.
- **Forge mapping:**
  - Scry already exists as one request: with Forge's preference `UI_SELECT_FROM_CARD_DISPLAYS` on, `arrangeForScry` → `manipulateCardList(title, cards, manipulable, topOK, bottomOK)`. The bridge will expose this as a new request kind `arrange` {cards, topOK, bottomOK} → reply {top:[...], bottom:[...]}.
  - Cultivate is sequential in Forge (search 2 → "Select a card to put onto the battlefield" → rest to hand). The bridge will look at the resolving spell and add destination hints so the client can show both zones at once and answer Forge's questions in order.

## Campaign fight layout (`CampaignFight.dc.html`)
- **Enemy board always visible on top**: name, act/floor, health bar, emblem chips (hover for text), Unbreakable meter ("3 / 5 life lost this turn"), hand/library/graveyard counts.
- **Party turn banner**: everyone acts at once; readiness chips per hero (acting / ready / choosing / fallen).
- **Your board** below the enemy, **hand at the bottom**, main button "Ready (pass)".
- **Right column: minimized ally boards** (HP bar, status, mini chips for their permanents). Magnifier = zoom in place; corners = open their full board as an overlay above yours.
- Overheal shows as a gold HP bar (capped after the fight); fallen heroes are dashed and faded with "revives at 1 HP if the party wins".

## Zones, casting, paying
- Zone chips show counts everywhere; click → zone drawer; hover to inspect.
- Click a playable card → payment mode: amber = Auto's plan, blue = also usable; tap manually or **Auto-pay**; Undo untaps.

## Status
- Draft 3: Focus, Table/Windows, Card browser and Campaign fight are interactive. Campaign map still draft 1 style (next to restyle).

## Table layout (2026-12-07, Arena research)
- One playmat per player, coloured by seat (custom mats later).
- Rows: creatures in front (by the middle of the table); behind them lands on the left (full cards, a bit smaller, same-name piles) and other permanents on the right; planeswalkers in a column at the right end. Opponents mirrored.
- Table elements 30% smaller than draft 3 (`TableScale` 0.7); popups and menus keep their size.
- Hand: ~45% of each card shows, hover lifts it fully. Commander right of the hand with a gap, acts like a hand card.
- Library as a stack with visible thickness and graveyard top card, for every player (yours bottom-left, theirs top-right). Opponents' hands as card backs along their top edge.
- Keyword effects that lift a card (flying) only on the battlefield.
