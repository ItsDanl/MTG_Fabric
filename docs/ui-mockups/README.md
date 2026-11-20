# UI mockups (draft 3, 2026-11-20)

Live canvas: https://claude.ai/artifact/HCKD7XEsthJ9CRodRiPQ8R
These files are a copy of its source (Design canvas `.dc.html` artboards), kept here as a reference for the Unity UI.

| Artboard | Shows | Protocol v2 messages behind it |
|---|---|---|
| `Main.dc.html` | **Focus view** (interactive): opponent pods with focus, your board, inspector, stack, history rail, phase ladder with stops, hand, zone drawers, casting + paying flow | `state`, `prompt`, `buttons`, `selection` (actionable / auto-tap), `action: selectCard` / `ok`, `setPhaseStops` |
| `TableView.dc.html` | **Table view** (EDHplay-style: every board on one table, drag to pan, wheel to zoom) and **Windows view** (each opponent in a movable, resizable window). Keyword VFX. | same `state` stream, laid out differently |
| `Choose.dc.html` | **Card browser**: drag cards into zones (Cultivate: battlefield tapped / hand; Scry: top in order / bottom) | `request` kind `arrange` (planned, from Forge `manipulateCardList`) and destination hints on `choose` |
| `CampaignFight.dc.html` | **Campaign fight**: boss always on top, your board below, hand at the bottom, ally boards minimized on the right (zoom / open full board), shared-turn readiness, fallen hero, emblems | `state` (+ coop rule, emblems; patch 0001/0002) |
| `AdventureMap.dc.html` | Campaign map, team vote on the path (draft 1 style, to restyle) | Campaign run state (not built yet) |
| `Card.dc.html` | Old card component (draft 1) | — |

Highlight language: blue #66CCFF = actionable (Forge's own highlight color), amber #F2B447 = Auto would tap,
white ring + check = chosen, orange #FF8A3D = target, dimmed = not usable. Fonts: Inter (UI), Space Grotesk (numbers/titles).

Keyword VFX ("at a glance"): Hexproof = blue hex shimmer · Flying = lifted, deep shadow · Deathtouch = green glow ·
Lifelink = gold pulse · Indestructible = gold outline · Menace = red smoke · Haste = speed streaks.

Design decisions: see the project doc `ui-ux-decisions.md`.
