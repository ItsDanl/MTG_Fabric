# M2.1 — Battlefield composition (spec, ChatGPT 2026-12-16, approved under Dan's delegation)

Principles: local player first; stable spatial identity per opponent; upright opponent cards; grouping and overflow
instead of endless shrinking; reserved space for the Living Stack and mandatory decisions. Composition only: no change
to game state, protocol or the decision system.

## Seats
- 4 players: three opponents across the top (upper-left, centre, right), local player below. No side seating.
- 2/3 players: same structure, opponent width shared evenly between occupied seats; no empty placeholders.
- Seats stay put for the whole match; an eliminated player's territory is marked eliminated, nobody shifts.

## Reference allocation at 1920x1080 (adjustable layout parameters, not scattered constants)
Outer margin 24 · main battlefield width 1560 · stack rail 288 (stable even when empty) · gutter 24 ·
global controls 52 high · opponent region 388 · shared interaction region 116 · local battlefield 280 ·
hand and controls 132 · vertical gutters 16. Four opponents' share ≈ 509 px each. 1280x720 keeps the composition;
check text stays readable.

## Seat anatomy (same component, roomier for the local player)
Name, avatar, life; independent active-turn and priority indicators; hand count (local: interactive fan); library
count; graveyard and exile count + inspect; command zone with every commander and its tax (none reserved outside
Commander); commander damage breakdown; mana pool; player counters when present. Only what Forge already shows the
viewer: no hidden identities through zones, tooltips or grouping.

## Rows (mirrored, creatures face the shared centre)
Opponent identity/zones → opponent lands & support → opponent creatures → shared combat space → local creatures →
local lands & support → local identity, zones, hand. Other permanent types placed by existing type info; Auras and
Equipment stay visibly with their host.

## Grouping (M2.1c, highest risk)
Lands: extend LandPiles; tapped/untapped, counters, effects and available actions stay distinguishable.
Tokens and identical permanents group only when equivalent by Forge's own state: controller, identity/art, tapped,
P/T, counters/modifications, no attachments or combat assignments hidden, individually targetable/selectable, legal
action differences discoverable. If the data can't prove equivalence, don't group. A group is presentation only; each
permanent keeps its id. Never send a representative id for a group with several eligible objects: use the picker or
expand the group during the decision. Report any protocol gap instead of guessing from names.

## Overflow (M2.1d) order
Tighten spacing → group → shrink to minimum → explicit overflow affordance → expanded view via existing inspect/picker.
Never hide cards silently. Card widths: opponents 64–80 (min 56), local 88–112 (min 72). During targeting/combat,
eligible overflowed objects stay selectable (prefer a scrolling/expanded row over a hidden group).

## Stack rail
Right rail ≈ 288 wide; existing stack presentation moves into it unchanged (order, selection, resolution); prompts and
pass controls stay reachable; never overlaps opponents. Card-based Living Stack is M3.

## Work packages (separate commits)
a) responsive seat composition + stack rail · b) seat anatomy and zone access · c) state-aware grouping ·
d) overflow and crowded boards.

## Validation (focused)
2p, 3p, 4p; elimination without jumps; 20 identical lands; 30 identical tokens; mixed token states; 25 distinct
permanents; multiple commanders; cross-seat targeting arrows; mandatory decision unobstructed; empty/populated stack.
Screenshots at 1920x1080 and 1280x720 including a genuinely crowded board.

Deferred: Living Stack redesign (M3), combat choreography and remaining reduced-motion movement (M4), reactive
playmats, permanent browser/minimap, personalization, primary-button restyle (M2.2 component pass).
