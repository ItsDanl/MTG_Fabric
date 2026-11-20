# UI mockups (draft 1, 2026-11-20)

Live canvas: https://claude.ai/artifact/HCKD7XEsthJ9CRodRiPQ8R
These files are a copy of its source (Design canvas `.dc.html` artboards), kept here as a reference for the Unity UI.

| Artboard | Shows | Protocol v2 messages behind it |
|---|---|---|
| `Main.dc.html` | Commander table, your main phase | `state`, `prompt`, `buttons` (OK / End Turn), `selection.actionableCardIds` |
| `Paying.dc.html` | Paying mana by hand, Auto preview | `buttons` (Auto / Cancel), `selection.actionableCardIds` (id twice = Auto would tap), `action: selectCard` on lands |
| `Choose.dc.html` | A Forge question (choose N cards) | `request` kind `choose` / `chooseEntity`, `reply.indices` |
| `AdventureMap.dc.html` | Team vote on the path | Adventure run state (not built yet) |
| `BossFight.dc.html` | 4 heroes vs boss, emblems, Unbreakable meter, fallen hero | `state` (+ coop rule, emblems; patch 0001/0002) |
| `Card.dc.html` | Card component: tints, highlight rings, tapped | — |

Highlight language: blue #66CCFF = actionable (Forge's own highlight color), amber #F2B447 = Auto would tap,
white ring + check = chosen, orange #FF8A3D = target, dimmed = not usable. Fonts: Inter (UI), Space Grotesk (numbers/titles).
