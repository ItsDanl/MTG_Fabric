# Screenshot tour

One command opens the game's screens in a hidden, silent Unity, saves a picture of each at 1920x1080 and 1280x720, and
says which ones broke or changed. It is part of the PlayMode tests, so it is never in the build friends download.

```powershell
.\tools\ui-tour.ps1                # everything
.\tools\ui-tour.ps1 -Only menu     # only names starting with "menu" (or: question, table)
.\tools\ui-tour.ps1 -Approve       # accept the latest run as the new "before" set
```

Needs `bridge\target\mtg-bridge.jar` (`.\tools\build-bridge.ps1`), and this folder's `unity` project closed in Unity.
Another worktree's Unity may stay open. Each worktree has its own results and its own approved set.

## Reading the result

1. `build\ui-tour\latest\summary.md`: one PASS/FAIL line, then only the pictures that are not the same as before.
2. `build\ui-tour\latest\changed\`: approved on the left, new on the right, differences outlined in red. Open only these.
3. `build\ui-tour\latest\shots\`: every picture, if you need one. `unity.log` and `results.xml` are beside it.

The command exits with 1 when a test failed or a picture is missing. A changed picture is not a failure: look at it, then
run `-Approve` if the change is wanted. Before a visual change, run the tour and `-Approve` once, so there is a "before".

Do not commit the pictures (the repository is public; `build/` is ignored).

## How it stays reliable

- It uses its own Unity product name for the run, so it has its own settings, decks and saves. The real ones are not
  touched; card art is copied from the real cache. The script puts the project settings back afterwards.
- Reduced motion is on, each picture waits until the screen stops changing, and the table waits on your turn, because AI
  turns involve chance. Differences too small to see are ignored.
- It cannot judge taste, timing or animation, or test the finished .exe or online play. It covers a list, not every
  situation in Magic.

## Known false alarms (21 December 2026)

Two runs of the same code matched on 46 of 48 pictures. Ignore these until they are fixed:

- `menu-deck-editor-1920`: the PC's real mouse pointer sat over a card, so its preview opened. This can happen to any
  picture. Fix: switch off mouse input during a tour.
- `table-four-players-1920`: a thin strip under one card (0.07%). Cause not found yet.

## Adding a screen

Add a line to `tools/ui-tour-screens.csv` (`Name`, the test with `{0}` for the width, the file name the test saves,
what it shows). For a menu page, also add its button path to `Pages` in `Tests/PlayMode/UiTourTest.cs`. For the table,
use a prepared board from `content/devtests` or recorded messages, as `PromptLook` in `VerticalSliceTest.cs` does.

## Not covered yet

- **Popups:** library search and other card pickers, order, divide, combat damage, arrange, reveal, number and text
  questions, mulligan, gear menu, escape menu, yield options, help, card details, graveyard and exile, art picker,
  settings search, coin toss, results, online lobby.
- **Situations:** combat and blocks, long stacks, trigger piles, double-faced cards, tokens, X spells, commander tax,
  and the other boards in `content/devtests`. The two-player table.
- **Campaign:** map, shop, encounters, boss fight, pack opening.
