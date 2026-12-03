# Test table boards

Each `.txt` here is one board for the **Test table** (Settings › Developer mode, then Play › TEST).
It is Forge's own game-state format, the same as its puzzles (`vendor/forge/forge-gui/res/puzzle/*.pzl`).

```
[metadata]
Name:Short name shown in the menu
Description:One line: what to check.
[state]
turn=3
activeplayer=p0                      # p0 = you, p1 = the AI
activephase=MAIN1                    # UPKEEP, DRAW, MAIN1, COMBAT_DECLARE_ATTACKERS, ..., MAIN2, END_OF_TURN
p0life=40
p0hand=Lightning Bolt;Giant Growth
p0battlefield=Forest|Tapped;Grizzly Bears|SummonSick;Pacifism|AttachedTo:7;T:g_1_1_saproling
p1battlefield=Serra Angel|Id:7|Counters:P1P1=2
p1graveyard=...   p1exile=...   p1library=...   p0command=Atraxa, Praetors' Voice|IsCommander
```

- Cards are separated by `;`; options follow the name after `|` (`Tapped`, `SummonSick`, `Id:N`, `AttachedTo:N`,
  `Counters:P1P1=2,LOYALTY=3`, `Damage:2`, `Transformed`, `FaceDown`, `Owner:p1`, `IsCommander`).
- Tokens: `T:` + a token script name from `vendor/forge/forge-gui/res/tokenscripts/` (e.g. `T:w_1_1_soldier`).
- A player without a `library=` line gets 30 Wastes so drawing never loses the game.
- The board replaces everything once the opening hands are kept. **Reset board** in the tools puts it back.
- **Save board** in the tools writes the current game to `saved/` — rename it and move it up here to keep it.
