# Screenshot tours

One command opens the game's screens in a hidden, silent Unity, saves a picture of each and says which ones broke, changed
or look wrong. The tours are PlayMode tests, so they are never in the build friends download. Which one to run when is in
`CLAUDE.md`, "Checking the screens".

```powershell
.\tools\menu-tour.ps1                    # the menus: no match, no battlefield
.\tools\menu-tour.ps1 lobby -Size 1920   # only the screens starting with "menu-lobby", at one size: quick while you work
.\tools\ui-tour.ps1 -Only match          # the match part: questions, table, and panels over a match
.\tools\ui-tour.ps1 -Only wide           # the hall and the deck library at 3440x1440
.\tools\ui-tour.ps1                      # everything
.\tools\ui-tour.ps1 -Film                # film the doors and main screen changes with normal motion
.\tools\ui-tour.ps1 -Approve             # accept the latest run as the new "before" set
```

The first run after a cache was emptied takes longer, because it downloads card art. The menus take about 5 minutes at both sizes and half that at one, the match part about 3, everything about 7.
Pictures are 1920x1080 and 1280x720, unless `-Size` names one. Needs `bridge\target\mtg-bridge.jar`
(`.\tools\build-bridge.ps1`), and this folder's `unity` project closed in Unity. Another worktree's Unity may stay open.
Each worktree has its own results and its own approved set.

## Reading the result

1. `build\ui-tour\latest\summary.md`: one PASS/FAIL line, then only the pictures that are not the same as before.
2. `build\ui-tour\latest\changed\`: approved on the left, new on the right, differences outlined in red. Open these.
3. `build\ui-tour\latest\shots\`: every picture, also the `new` ones. `unity.log` and `results.xml` are beside it.

| Status | Meaning |
| --- | --- |
| `unreachable` | The tour could not get there. The note says at which step, why, and which buttons were there instead. |
| `failed`, `missing` | The screen broke, or its test did not run. |
| `changed`, `new` | Not a failure. Look at it, then run `-Approve` if it is wanted. |
| `skipped` | The test decided not to run. |

The command exits with 1 for the first two rows, or when a test failed. Before a visual change, run the tour and
`-Approve` once, so there is a "before".

**Look at these** (menus only) lists what the tour noticed by itself: text cut off or very small, text or a button off the
screen, buttons that overlap, a screen without a usable button. These are hints and never fail the run, because some are
meant to be that way, such as a long name that ends in "...".

Do not commit the pictures (the repository is public; `build/` is ignored).

## Films

The pictures use reduced motion, so they can't show how a screen change moves. `-Film` makes the clicks in
`tools/ui-tour-films.csv` with normal motion and saves 60 frames of each, at 30 game frames a second. The `Then` column acts
while something still moves: `7:Back to modes` clicks after frame 7, `~` points at a button, `!` stops pointing at it. Look at the sheets in
`build\ui-tour\films`: frame 0 is before the click. The clock is fixed, so films show the movement, not the real speed on a PC.

## Adding or renaming a menu screen

Add or change one line in `tools/ui-tour-screens.csv`. No code is needed:

```
Name,What,Steps,Expect,Test,Raw
menu-deck-import,Import deck popup,Nav Decks > Button Import Deck,Import Deck,,
```

- **Name** starts with `menu-`. **What** is a short description for the summary.
- **Steps** is the way there from the start screen, separated by ` > `. Each step is the name of a button's object.
  `~name` points at something, `name/` presses the first button inside that object, `a|b` takes either, a `*` at the end
  stands for the rest of a name. `@lobby` stages a screen that no button leads to.
- **Expect** is an object's name or a text that must show at the end. Without it the tour can't tell that it arrived.

With a wrong name, the summary lists the names of the buttons that were there. The `@` scenes are in
`Tests/PlayMode/MenuStage.cs`: the real game talks to a pretend host inside the test, so no friend, router or engine is
involved.

For the match part, leave Steps and Expect empty and name the test (`{0}` = the width) and the file name it saves. Use a
prepared board from `content/devtests` or recorded messages, as `PromptLook` in `VerticalSliceTest.cs` does.

## How it stays reliable

- It uses its own Unity product name for the run, so it has its own settings, decks and saves. The real ones are not
  touched; card art is copied from the real cache, and what is missing is downloaded from Scryfall as in the game. Each
  picture waits for its card art. Only `menu-decks-no-art` shows missing art on purpose. The script puts the project
  settings back afterwards.
- Reduced motion is on and the PC's mouse is ignored. Each picture waits until the screen stops changing, and the table
  waits on your turn, because AI turns involve chance. Differences too small to see are ignored.
- Every menu screen starts again from the start screen, so one broken page does not hide the others.

## Known false alarm

`table-four-players-1920`: a thin strip under one card (0.07%). Cause not found yet.

## What it can't tell you

- Whether a screen looks good, is clear, or shows the next step at first glance. Movement, timing and sound.
- The Esc key and keyboard-only use: the game reads those keys straight from Windows, which a hidden run can't press.
- The finished .exe, and online play between two homes.

## Not covered yet

- **Menus:** no decks at all, a full library scrolled to its end, a deck search without results, a rejected import,
  leaving the editor with unsaved changes, offline multiplayer, a friend joining or dropping out, 3440x1440.
- **Popups over a match:** library search and other card pickers, order, divide, combat damage, arrange, reveal, number and
  text questions, mulligan, graveyard and exile, coin toss.
- **Situations:** combat and blocks, long stacks, trigger piles, double-faced cards, tokens, X spells, commander tax,
  and the other boards in `content/devtests`. The two-player table.
- **Campaign:** map, shop, encounters, boss fight, pack opening.
