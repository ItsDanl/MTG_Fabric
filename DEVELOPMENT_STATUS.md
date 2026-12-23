# MTG Fabric — development status

_Last updated: 2026-12-22. Newest work first in `docs/CODEX_HANDOFF.md`. The live game is `game-2026.12.22.193435` (source 00493be: lobby, invites, Personalize, combat look)._

## Current phase
**Phases 0–1 done; Phase 2 (playable Commander table) mostly done; Campaign mode playable end to end (host +
AI allies tested; friend join over the network not yet tested).**

## Menu overhaul (branch `claude/project-thread-msiknp`, 2026-12-22, not released)
- Contains the friends' update `game-2026.12.22.193435`. Hall light is live (`UI/HallLight.cs`): flickering lamps, window beams, dust, sparks.
- The hall is the menu: first two doors (Singleplayer, Multiplayer); walking through one leads to three (Commander, Overlord, Campaign), and
  setup opens beside the chosen door. `UI/MenuHall.cs` = pictures and camera moves (any key or click skips them), `UI/MenuScreen.Hall.cs` =
  left column, both door pages, rejoin and joining by invite link, `.Setup.cs` = match, Overlord, online table, `.Campaign.cs` = campaigns.
- Wording rule from Dan: clear words before pretty ones ("Host game", "Start match", "Can't reach this game").
- Shared controls: `UI/Craft.cs`. Jade with cut corners = the ONE main action, ivory = chosen, dark stone = other buttons, red stone = ends
  something. New screens use `Flat.Main` / `Flat.Quiet` / `Craft.Chosen`, never their own button colours.
- Settings: five tabs plus search, the same sheet in a match. Results: `UI/ResultScreen.cs`.
- Pictures: `Resources/Menu` and `Resources/Controls`, made by `tools/art/menu` (see its README); each is one replaceable file.
- Checked: compiles against Unity's libraries, and the real game under Wine. **Not run yet:** the Unity editor and its EditMode/PlayMode
  suites on the newest commits (menu tests were rewritten for the new menus).
- Doors swing on hinges and you travel through them (`MenuHall.Swing`); Reduced motion fades through dark instead. `UiTour` turns Reduced
  motion on, so switch it off when you film movement.
- Nothing is ever an empty box: `UI/Standin.cs` shows a turning jade ring while a picture loads, a stone champion for a seat or a player
  without a picture, and the dark hall with "No picture" when it can't be had (tried again after 30 seconds).
- Screens show `DeckModel.Title`, never `Name`: that is the file's name and tells decks apart.
- This branch also holds the deck screens below: it is the one combined branch to build. Run outside Unity, 1,268 EditMode tests pass and 152
  can't run there; the same 152 fail on cbffcc4 too, so nothing that passed before the overhaul fails now.
- Standard vs AI now shows two decks like the Commander page (`UI/StandardQuickPlayPage.cs`; the menu draws the decks and the chooser).
- Cropped card art keeps the face in view: `UI/CardFaces.cs` lists where it is for 40 commanders; other cards are cropped round their middle.
- Left: drawn mats and badges, boss emblem pictures, and one set of difficulty names for Overlord and Campaign.

- Second critic round (2026-12-23): deck library, deck list, art picker and profile stand on the same stone wall (`DeckParts.Wall`, `Pit`,
  `ChosenOnStone`); difficulty choices are pictures (`MenuScreen.BigChoice`, art from `tools/art/menu/levels.py`); one marble frame round every
  message box (`MenuScreen.Marble`); menu pictures and letters are prepared while the menu opens, so the first door does not stutter
  (**not measured on a real PC yet**). Checked in the released game under Wine; Unity's PlayMode suite was not run on it.
- Third critic round (2026-12-23): deck, profile and art pages lie on one unrepeated slab of the hall's marble inside its moulding (`DeckParts.Wall`,
  `tools/art/menu/marble.py`); the lobby's chat is a framed panel; the hall's windows show evening light; the dark pillar on wide screens, the black
  squares at the columns and the doubled door leaves are gone. Not run on this version yet: PlayMode and the screenshot tour.
- Round 4 (2026-12-23): no light in the hall's pictures any more. `Fx/Hall.shader` (drawn by `UI/HallSurface.cs`) lights colour + shape pictures live:
  lanterns, eclipse, open doors, shadows, floor mirror; clouds, crystal and corona move; the view shifts slightly with the mouse. The left side is
  a woven banner (`UI/WovenBanner.cs`, font Almendra Bold). Doors are damped springs. Pages never fade through each other (`Juice.Page`,
  `Juice.Uncover`, `MenuHall.LetGo`). `UI/PageAir.cs` = dust and depth on the plainer pages. The lobby's side column is as tall as its chat.
  Behind the first two doors you see the next room itself, so walking through never swaps a picture. `MenuHall` moves one way at a time
  (`walk`, `step`, `aside`), and every move can be turned round halfway. The victory emblem's glow is live too (`ResultScreen.Corona`).
  The view outside is Astra's separate pieces (`tools/art/menu/world.py`), moved and lit in the shader: no painted light is left in the hall.
  To check on a real graphics card: the shader itself (made with Windows' own compiler, seen only through Wine) and its speed on an ultrawide screen.

## Deck screens (branch `claude/project-thread-fyyln9`, 2026-12-22, contains the menu overhaul, not released)
- Library `UI/DeckLibraryPage.cs` (wall of commander art, the chosen deck beside it; double click edits), import box `UI/DeckImportBox.cs`.
- Editor `UI/DeckEditor.*`: `.Table` (stone table, a lane per mana value, card finder in the tray), `.List` (whole deck as rows, big finder),
  `.Layout` (the controls both views share), `.Finder` (search and filters), `.Personalization` (sleeve, mat, badge on a live preview).
  Role counts (Ramp, Card draw...) can be clicked: the finder shows more of that role.
- Choosing art `UI/PrintingPicker.cs`: one tile per picture (`Cards/CardPictures.cs`), for this deck or every deck (`Cards/PreferredPrintings.cs`).
- Stone, lanes and signs are drawn by `tools/art/deck-table.py` into `Resources/Deck`.
- Checked: compiles against Unity's libraries, the real game under Wine at 1280, 1920 and 2580 wide, three critic rounds, and the pure
  tests that run without Unity. **Not run yet:** the Unity editor and its EditMode/PlayMode suites (deck tests were updated).
- Card sleeves are paintings in `Resources/Sleeves` (`tools/art/sleeves.py`). `CommanderSleeveRow`, `CommanderBackdropRow` and `CommanderHeroIconRow` are now used by tests only.

## Lobby and player profiles (branch `claude/project-thread-0lhnho`, 2026-12-22, not released)
- Done: the online lobby. Engine side `Lobby.java` / `PlayerProfile.java` (chat, profiles, deck check before Ready, the host
  gives a seat to the computer, closes or reopens it, removes a player); screen `UI/LobbyScreen.cs`, words in
  `CommanderLobbyStyle.cs`, look in `Flat.cs` (on the shared `Surface.cs`), borders and titles in `ProfileLook.cs`.
  Banner art (carved borders, metal edges, separators) is made by `tools/art/profile-art.py` into `Resources/Profile`.
  Protocol: `lobbyV2` in `docs/PROTOCOL.md`. The next release must ship the new bridge jar.
- Checked in the cloud: `python tools/lobby_test.py` (real engine, 30 checks), the lobby and profile EditMode tests outside Unity, and
  the real game under Wine at 1920x1080 and 3440x1440 (Commander and Overlord, host and friend). **Not run yet:** Unity's
  own EditMode/PlayMode suites, and a game between two houses.
- Done: Personalize (`UI/PersonalizeScreen.cs`, saved by `Game/MyProfile.cs` on this PC, drawn by `UI/PlayerBanner.cs`): name, and
  any card's art as picture and banner, a border, a title. Opened from the lobby and the main menu.
- Done: inviting. An open seat copies an invite link, or opens the friends list once there are friends
  (`UI/InvitePanel.cs`). A clicked link opens the game (`Engine/InviteLink.cs`, registered for this Windows user at every start) on
  `UI/InviteCard.cs`, which first asks the host's engine who is there (`Engine/TableLook.cs`, `look` in `docs/PROTOCOL.md`).
  Friends (`Game/Friends.cs`, kept in `friends.json` on this PC; `App/FriendTables.cs`): there is no server, a friend's game in the
  menu asks the last address it knew of each host every 8 seconds.
- The web page behind the link is live at https://itsdanl.github.io/MTG_Fabric/join (GitHub Pages, branch `gh-pages`). Change it
  in `site/`, then copy `join.html` and `invite.jpg` to that branch.
- Next: playmats and sleeves, your own pictures, and staying together after a game.

## Match screen overhaul (branch `claude/art-critique`, 2026-12-22, not in a release yet)
Based on the live source (`game-2026.12.22.193435`). One stone, one light: everything on the table looks set into it.
- `UI/Inlay.cs` + `Resources/Fx/Inlay.shader`: places cut into the board (name and life plates, piles, commander, the stack's
  plates, the turn bar, the turn banner, the lip round each mat).
- `UI/EdgeLight.cs` + `Resources/Fx/EdgeLight.shader`: the one glow, following the real edge of a card, button or portrait. Its
  settings live in shared materials, not in vertex channels (a card that moves to another canvas loses those).
- Combat: attackers step forward, a line of light runs along the lane into the target's portrait; blockers are braided to what they
  block. Spells and abilities point at their targets with the same line (`UI/Arrows.cs`, `FxShape.Stream`).
- Stack: a spell stands big at the right (the card being cast already waits there), an ability is read from its plate, what
  waits shows as slices of card art; Details opens the full list.
- Choosing cards (`Stage.Column(open: true)`): no panel, big cards on the darkened table, numbered picks, "View table". The opening hand
  and scry use the same look.
- Second critic round: opponents' cards fill their mats (`BoardBand.Fit` with `close`, page buttons together at the right), only the
  current turn step is named, How to play is a page of pictures (`UI/HelpOverlay.cs`), card details, auto-pass and the gear menu stand
  in the marble frame (`MenuScreen.Marble`), blue is the one sign for "you can choose this", questions show the asking card's picture.
- Next: secondary buttons take the material from the menu work (`UI/Craft.cs`), victory crest, coin toss, X / divide / kicker with
  their source card, creature death and spell effects (show the user first).

## Environment (verified on the dev PC)
| Tool | Version | Notes |
|---|---|---|
| Java | Temurin **25.0.1** (JAVA_HOME) | Builds Forge and the bridge with `--release 17`. JDK 17/21 also installed, not needed. |
| Maven | 3.9.16 | Installed to `%USERPROFILE%\tools\apache-maven-3.9.16` (on user PATH). winget no longer has Maven. |
| Unity | **6000.3.2f1** (Unity 6.3 LTS) | In `D:\Unity`. Windows Mono build support only (no IL2CPP module) — fine for now. 6000.4.6f1 also installed, unused. |
| Python | 3.11 | For `tools/scripted_human.py`. |
| Forge | `24b9d966…` (2.0.17-SNAPSHOT) | Shallow fetch into `vendor/forge`, all three patches apply cleanly. |

## Build instructions
```powershell
# Once: get Forge at the pinned commit (shallow = ~700 MB instead of the full history)
mkdir vendor/forge; cd vendor/forge; git init; git remote add origin https://github.com/Card-Forge/forge.git
git fetch --depth 1 origin 24b9d9660371331996bd8e8b897072e05f9962cc; git checkout FETCH_HEAD; cd ../..
& "C:\Program Files\Git\bin\bash.exe" tools/apply-forge-patches.sh

# Java side (Forge into ~/.m2 the first time, then the bridge jar)
.\tools\build-bridge.ps1

# Forge's data with the ~34,000 card scripts packed into one zip (build\forge-gui). Unity uses it automatically;
# without it Forge opens every card file at each start (2.5 s on a good day, 55 s to 2+ min with antivirus scanning).
# Re-run after updating vendor/forge (it skips itself when nothing changed).
.\tools\make-forge-runtime.ps1

# Unity: one-time setup (TextMeshPro resources, main scene, player settings)
& "D:\Unity\6000.3.2f1\Editor\Unity.exe" -batchmode -nographics -projectPath unity -executeMethod MTGFabric.EditorTools.ProjectSetup.Run
# Zip for friends: in Unity, MTG Fabric > Make zip for friends (game build + bridge + package, opens dist\).
# By hand (after build-bridge and MTG Fabric > Build Windows): dist\MTG-Fabric-<date>.zip
.\tools\package-windows.ps1
# Then open unity/ in Unity Hub and press Play — or build the .exe:
& "D:\Unity\6000.3.2f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod MTGFabric.EditorTools.BuildWindows.Run
```
Press Play: the start menu lists your decks (imported from Moxfield, saved in `%USERPROFILE%\AppData\LocalLow\MTG Fabric\MTG Fabric\Decks`)
and the repo's test decks; pick 1–3 AI opponents and Start. Unity starts the Forge server itself.
Logs: `%USERPROFILE%\AppData\LocalLow\MTG Fabric\MTG Fabric\Logs\` (`forge-server-*.log`, `protocol-*.log`).

## Test results (2026-11-24, Windows)
| Test | Result |
|---|---|
| Forge Maven build on Java 25 | ✅ |
| `HeadlessMatch` AI vs AI | ✅ winner after 17 turns, both players cast spells (8 / 6) |
| `HumanGameServer` + `scripted_human.py` (auto-pay) | ✅ full game, 0 protocol errors |
| same with `--manual-mana` | ✅ full game, 13 manual payments, 0 errors |
| `TeamBattleTest` coop + Unbreakable emblem, 2 games | ✅ heroes won both; boss lost **max 5 life per turn** (patch 0002); individual hero life (patch 0001) |
| Unity EditMode tests (protocol, session, settings, combat, deck model) | ✅ 14 / 14 (2026-11-25) |
| Unity PlayMode suite (real Forge, clicks the real UI) | ✅ 6 / 6 (2026-11-25, twice; hand reorder failed once before that — possibly flaky): land + spell with target, library search + graveyard popup, attack + block, commander cast + tax, hand reorder by drag + full control, 4-player game from the menu |
| Unity PlayMode `VerticalSliceTest` (real Forge) | ✅ start Forge → state → render → click OK / answer dialog → click land → land on battlefield (state + UI) → cast a spell (with a target if needed) with Auto-pay → resolves |
| Unity PlayMode combat | ✅ attack by clicking a creature, block by clicking a creature; both appear in `state.combat` and on the cards |
| Unity PlayMode library search (Sakura-Tribe Elder) | ✅ library cards reach the client, card picker popup, pick → land enters tapped, library hidden again (2 runs in a row) |
| Windows player build + launch | ✅ builds in ~30 s; receives game state 16 s after launch |
| Crash safety | ✅ hard-killing the game ends the Java server (`--parent-pid` watchdog) |

Run the Unity tests: `Unity.exe -projectPath unity -runTests -testPlatform EditMode|PlayMode -testResults <file>.xml`
(PlayMode opens a window; set `MTGFABRIC_SCREENSHOTS=<folder>` to save screenshots).
For pictures of the menus, questions and table, run `.\tools\ui-tour.ps1` (hidden and silent, see `docs/UI_TOUR.md`).

## Architecture (current)
- **Java (`bridge/`)**: Forge authoritative, `HumanGameServer` + `JsonGuiGame` (Option B), protocol v2 (`docs/PROTOCOL.md`).
  Maven build (`bridge/pom.xml`), `--parent-pid`, visibility via Forge's `canBeShownToAny`, combat, player counters,
  `deckReport`, turn-flow actions mapped onto Forge's `YieldController`.
- **Unity (`unity/Assets/MTGFabric/`)**
  - `Scripts/Runtime/Protocol`: typed messages + parser/builders (pure C#, unit-tested).
  - `Scripts/Runtime/Engine`: `ForgeServerSettings`, `ForgeServerProcess` (start/kill Java, logs, READY/timeout/crash), `ForgeConnection` (TCP, reader/writer threads).
  - `Scripts/Runtime/Game/GameSession`: the client picture of the game, built only from Forge messages; actions only send. Stops / full control / auto-pass settings.
  - `Scripts/Runtime/Cards`: `CardImages` (Scryfall, disk cache, rate limit), `DeckLibrary` (deck files, Moxfield import).
  - `Scripts/Runtime/UI`: uGUI built from code: `MenuScreen`, `TableScreen`, `CardWidget`, `HandCard`, `RequestDialog`, `Icons`, `Ui`/`Theme`.
  - `Scripts/Runtime/App/FabricApp`: lifecycle, menu → game → menu, status/error screens, keyboard.
  - `Resources/Fonts`: icon fonts (Mana, RPG Awesome; licences in `LICENSES.md`).

## Completed
- Phase 0 audit: everything verified on Windows (Forge build, patches, protocol, human input, emblem regression).
- Phase 1: Unity project, Forge process management, TCP client, protocol parsing, error handling.
- Phase 2 (playable table): real board, highlights, prompts and Forge's buttons, all request kinds, targeting,
  casting with Auto-pay and manual tapping, stack, combat (attack/block by clicking; labels on cards), library
  searches and any off-table picks (popup), graveyard/exile popups, inspector, poison / commander tax / commander damage.
- Phase 3 (part): Scryfall card images, start menu with Moxfield import and Forge deck validation, 2–4 player games.
- Phase 4 (part): Eldrazi Overlord (you + AI allies / friends vs one AI boss, coop turns, 30 life per hero, emblem difficulty).
- Phase 6 (part): online play: host (network bind, join code, friends' decks sent with `join`) and join from the menu.
  Tested with two scripted clients + AI over the network path: wrong code refused, full game, hands private.
- Arena pass (part): stops on the phase bar, Ctrl full control, auto-pass when nothing to do, Space/Enter/Shift+Enter/Z,
  fanned hand with hover lift, drag to play, drag to reorder, icons instead of words, history = what was played.

- Arena pass: target/attack arrows, drag-to-block, context main button, token images, damage assignment and
  Scry/Surveil (`arrange`) browsers, piles in pickers, play/death animations (FLIP slides, flying cards).
- Focus / Table / Windows board views; reconnect after a dropped connection (seat token, 3-minute grace).
- Overlord: three Eldrazi commanders (Ulamog + two custom: Vhoruun, Sereth), emblem difficulties.
- UI overhaul: hover preview beside the card (no inspector column), hero-corner life badges, table surface,
  history as "Player › Card" with previews, turn banner, centre-stage mulligan, Victory/Defeat screen with Rematch,
  prompt banner over the board, Forge-paced opponent actions (read time, faster in bursts).
- Keywords: icon column + visual effects per keyword, plain-language explanations on hover (Forge's reminder text).
- Main menu: Play / Decks (editor, Moxfield import) / Join.
- Redesign round 2 (2026-11-25): menu with commander-art backdrop, deck tiles, AI seats as portraits, one big PLAY;
  table with your hero badge + commander pedestal beside the hand, history behind a toggle, turn as five pips on the
  seam, boards scale to fit, opponent plates with portrait rings; spinners while Forge works.
- Round 3 (2026-11-25, the user's play-test list):
  - House rule: Commander always gets a free first mulligan, also 1-vs-1 (Forge patch 0003).
  - Cards: no more black bars over the art. Counters as circles off the top-right corner in Forge's colours (×N when
    more than one, name on hover), keyword icons and summoning sickness off the left edge (Forge's reminder text on
    hover), P/T on a plate over the printed box (damage shown in red).
  - Hover preview (no right-click zoom): half the screen high, over everything; a hand card rises in place over the
    hand. Beside it Forge's Oracle text and every keyword with its reminder text (parameters filled in, per card).
  - One place for Forge's instructions: a large banner under the phase ladder. Every popup decision is centre stage
    in the same style (big title, gold primary, dark secondary); card choices show as cards (overlapping row with
    hover lift, grid for big searches); the card a question is about is shown on the left.
  - Mulligan: hand big and overlapping with hover lift; putting cards on the bottom is the same centre-stage view
    (click cards; Forge's `GameView.isMulligan` flag).
  - A spell being cast stays visible (hovers right of centre, gold glow) until Forge puts it on the stack or back.
  - Phase ladder: one pip per step (10), so you can stop at Upkeep, Declare Blockers, End step… on either turn.
    Ctrl held = full control while held, Ctrl+Shift = locked, shown over the ladder.
  - Decks: only decks Forge accepts as legal Commander decks can be played (checked automatically in the background,
    one Forge run for all, remembered per deck text in `legality.json`); `bridge/test-decks` are development decks,
    always playable and labelled. The Decks page shows every deck with "Not legal" + Forge's reasons on hover.
- Round 4 (2026-11-25):
  - Deck editor restyled (table look, glass panels, dark inputs); "Validate" is yellow with unvalidated changes, green
    once Forge accepted this exact deck, red with Forge's reasons; reopening the same deck no longer rebuilds anything,
    and Scryfall searches are cached per query.
  - Hover: one `Hover` component (enter/exit only) replaced Unity's EventTrigger, which swallowed mouse-wheel scrolling
    in lists; popups from text lines now close when the pointer leaves. Card preview is instant (no delay).
  - Casting from the command zone hovers like casting from hand; the cast card slides onto the stack.
  - Declaring attackers / blockers: no text banner; creatures that can attack / block carry a sword / shield
    medallion; Forge's Alpha Strike button reads "All attack".
  - VFX: summoning-sick creatures get a cool haze and drifting z's; flyers lifted with a deep shadow (the bob was removed 2026-12-12: it read as jitter); keyword glows are larger and visible.
  - "?" (or F1): How to play page. Gear menu: Concede (two clicks).
  - Stack spotlight: Always pass (auto-yield) and, for your optional triggers, Always yes / Always no (Forge's own
    auto-yield / trigger decisions, bridge action `autoYield`).
- Round 5 (2026-11-25):
  - Exact art: the bridge sends each card's collector number (`number`); images use the exact printing (checked
    against Scryfall's name, since collector numbers don't always match). Deck editor: "Change art" picks any printing.
  - Deck editor rows update in place (one shared row toolbar: art, commander, −, +); new rows slot into their section.
  - Juice: button hover/press/click, panels fade and settle in, count punches, row flashes, menu Ken Burns + motes,
    a gold shine on the main button, a landing ring + punch when a permanent arrives.
  - Reveals ("reveal until…", tutors that reveal) are their own request kind `reveal`: the resolving card on the
    left, the revealed cards in a row, OK. Before, Forge's default turned them into a pick-nothing "choose" that
    looked like a library browser.
  - Real sounds only (CC0 Kenney card/UI/RPG packs in `Resources/Audio/<event>/`, random take per play); the generated
    tones are gone (the user found them artificial). Casting = a card shoved onto the stack. No hover sound.

- Round 6 (2026-11-26, goal: better than Arena):
  - One look for every centre-stage view (`UI/Stage.cs`): Forge's questions, library searches / any off-table pick,
    graveyard and exile viewers all share the title, the "about" card, the card row and the gold/dark answers.
  - Forge's notes ("X picked {W}", errors) are small toasts under the top-right buttons, not a box over the board;
    Forge's "(123)" card ids are gone from every text.
  - Yields: "Resolve all" (Forge's stack yield), a pill showing an active yield (click = cancel), Yield options
    (Forge's six interrupts, ignore / forget all Always…). Bridge actions `passUntilStackEmpty`, `cancelYield`,
    `setYieldOptions`; state field `yield`.
  - Full game log: Forge's own log (lands, combat, damage, life, cards moving, turns) forwarded (`log` message) and
    shown in the history column, appended incrementally.
  - Menu: Settings page (sound, opponent speed = the bridge's pacing, auto-pass, yield interrupts, window), saved
    with PlayerPrefs (`Game/Preferences.cs`). Import / Join popups in the menu's look. Leaving a page or returning
    to the menu closes the editor and popups (they used to stack).
  - "Shuffling up" overlay before the opening hand; Forge's "AI can't play these cards well" popups at every game
    start are off (`GameRules.setWarnAboutAICards(false)`).
  - Tests: `MenuTourTest` opens every menu page and popup (screenshots); the reorder test no longer races a draw;
    yields are tested (state reports it, cancel clears it).

- Round 7 (2026-11-26, from the decision gallery `VerticalSliceTest.DecisionGallery` + the user's report):
  - Choosing an ability showed the same card once per ability (Mulldrifter / Evoke, Bestow, lands with two mana
    abilities): option rows were drawn as cards whenever every option had a card id, and abilities carry their
    card's id. Only `card` options are cards now; abilities are rows with their text, the card once on the left.
  - A hand card's preview stayed over the question it opened: previews now only show cards of the topmost view.
  - X costs: Forge's `getInteger` was a "0…9, Other…" list; the bridge sends `number` + `stepper`/min/max and the
    client shows a stepper (− / +, Min / Max, Cancel).
  - Ordering cards (bottom of library…) is a card row: click in order, numbered badges, Reset.
  - Prompt banner: Forge's "Card - description" line dropped when an instruction follows; "(pick 1–1)" gone.

- Round 8 (2026-11-26):
  - Pick-one questions (an ability, a mode, one card) answer on click, like Arena. Before, "Done" was enabled with
    nothing picked and silently cancelled (e.g. casting Mulldrifter looped back to the hand). Cancel is an explicit
    button where Forge allows it; multi-picks say "Choose none" when nothing is picked.
  - X is capped at what you can pay (bridge: Forge's `ComputerUtilMana.getAvailableManaEstimate` minus the fixed
    cost; request field `affordable`), with a Max chip.
  - Emotes: click your portrait; six fixed emotes broadcast to every screen (`emote` action / message); bubbles by
    the portrait; Mute emotes in the gear menu.
  - Every centre-stage view draws on its own layer (nothing from the hand over a question); divide-damage and
    combat-damage views show the targets as cards with − / amount / +; game-over and mulligan buttons in the shared
    order (dark left, gold right).
  - Deck editor: empty-deck hint; art picker shows a spinner per printing while Scryfall loads it.
  - Arena comparison written down in `docs/FEATURE_PARITY.md` ("Arena vs MTG Fabric during play").
  - Tests: menu tour covers every page, the art picker and a new deck; emote round trip; opening hand and game-over
    screenshots; `DecisionGallery` / `DivideGallery` (explicit) photograph every kind of question.

- 2026-12-02: one-code invites and a streamlined Play menu.
  - Hosting opens the port with UPnP when the router allows it (`Engine/PortMapper.cs`; closed again when the game
    ends) and shows one **invite code** (`Engine/InviteCode.cs`: home, VPN and internet addresses + port + join code,
    base32 with a check byte, tests in `InviteCodeTests`). Joining tries each address in the code, home network first.
  - Play page: VS AI / ONLINE tabs over one deck row (with **Edit** straight into the deck editor). Online = a Host
    card (mode, friends 1–3, AI to fill seats, at most four seats) and a Join card (invite code, remembered name).
    The old Join popup is gone.
  - Tooltips follow the pointer (below-right, flipped at screen edges) and sit only where context isn't enough:
    the Friends / AI labels, game modes, difficulties (lists the boss emblems), AI seat portraits.
  - Not yet tested between two PCs; CGNAT routers still need a VPN (e.g. Tailscale) — the code then carries that address.

- 2026-12-03/05: **Test table** (Settings › Developer mode, Play › TEST): saved boards in `content/devtests/`
  (Forge game-state format, placed by Forge's start-of-game hook), dev tools on F2 (any card to any zone, life,
  mana, untap, reset, save). MTG Fabric › Build Java bridge rebuilds the Java side from Unity. Readability fixes
  found with it: combat lines up blockers across from their attacker; Arena-style blocking (your creature, then
  the attacker); illegal blocks say why; aura/equipment name tags; P/T coloured against printed values; damage no
  longer lowers the toughness shown. Comparison table: `docs/FEATURE_PARITY.md`.
- 2026-12-03/05: **Campaign mode** (menu › Campaign), multiplayer first.
  - `Campaign/`: `RunState` (map, heroes, HP, gold, team inventory, votes, rewards), `CampaignRules` (revive at 1,
    cap at max HP, votes with ties to the Pathfinder, deck-size items, rewards), `RunStore` (save),
    `MapGenerator` (12 rows + boss, seeded), `Enemies` (Forge Adventure's 411 enemies in
    `content/campaign/`, from `tools/import-campaign-content.py`), `CampaignFight` (a fight node → game setup).
  - Lobby: the host's game is the authority between fights (`CampaignHost`, port 7777); friends join with the
    invite code (`CampaignClient`) and rejoin their hero after a drop. Names, starter decks (Forge's 15 starters,
    `content/campaign/starters`), AI allies (default 0), Start.
  - Fights: the host starts Forge on port 7778 with mode "Campaign" (Constructed rules, shared turns + individual
    life); every hero's game claims its own seat by hero id; `gameOver` reports each seat's final life; HP carries
    over; elites get one boss emblem, the boss two. Rewards: gold + pick 1 of 3 Standard cards (Scryfall) into the
    team inventory.
  - 2026-12-05, tested in the editor (host + 1 AI ally, fights won with F2 dev tools):
    - **Shop after every won fight** (user's design): gold from the fight, one team shelf of 24 Standard cards in any
      colour (12 gold each, hover = big preview), 3 pieces of **equipment** (`content/campaign/items.json`: 65 of
      Forge Adventure's items + our deck-size bags; one item per slot, bags stack; max HP changes at once; cards
      and tokens they bring are in play at the start of every fight via `Seat.battlefield` →
      `RegisteredPlayer.addExtraCardsOnBattlefield`), **Reroll** (10, 15, 20... gold: new cards and equipment),
      Healer, Leave (the team moves on when everyone left). No shop nodes on the map any more.
    - **Deck building** (DECK, top right, any time between fights): your deck ↔ the team's cards; 40 cards,
      more with bags; you can't vote with a deck that's too big or too small.
    - Nodes: treasure (gold + a rare card each), campfire (Rest +4 HP / Train +1 max HP), events (Quiet Glade,
      Blood Altar, The Hermit, The Gambler). Victory/Defeat end screen with a summary and Main menu.
    - Fight table: enemies across the top; you and your allies along the bottom (1–2 allies flank you, 3 are
      docked in a column on the right).
    - Rules in `Campaign/Rooms.cs` and `CampaignRules`, EditMode tests `CampaignRoomTests` (41 EditMode tests pass).
    - Left out on purpose: Forge items that cost mana shards ({M}); our heroes have no shards.
  - Next: a friend joining over the network (exe + editor), the boss fight end to end, acts 2-3, balance runs.
- Icons: game icons are tagged with their own font (`Icons.Game`); some codes exist in the mana font too.

- **Table: Arena-style overhaul, part 1 (2026-12-07; research notes in the claude.ai Project, `claude/arena-ui-research.md`).**
  Played in the editor (1 vs AI, Focus / Table / Windows views); no console errors.
  - Flyers float only on the battlefield (`CardWidget.Bind(..., battlefield: true)`), never in the hand or popups.
  - `TableScreen.TableScale` = 0.7: cards, badges and the main button are 30% smaller; popups and menus unchanged.
    Hand strip 14% of the screen (was 20%).
  - One playmat per player (`TableArt.Mat(seat)`, 9-sliced, coloured per seat; `Resources/Mats/Seat<n>` replaces
    one later). The full-screen playmat is now only the table under them.
  - Arena rows (`FillRows`): creatures in front; behind them lands on the left and other permanents on the right;
    planeswalkers in a column at the right end; opponents mirrored. Lands are full cards, a bit smaller.
  - Hand cards show ~45% above the screen edge and rise on hover; your commander sits right of the hand with a
    gap and behaves like a hand card (hover lifts it, drag up casts it); tax badge above it.
  - Library and graveyard piles (`RefreshPiles`): library as a stack of card backs whose thickness follows the
    count (`TableArt.CardBack`, an original design); graveyard top card, click to open. Yours between your badge
    and the hand, opponents' top-right. Draws slide out of your library pile; dying cards fly to the graveyard pile.
  - Opponents' hands as fanned card backs peeking from the top edge (Focus view).
  - Not yet: Arena-style decision menus (title + card fan + source card + "View Battlefield"), turn banner
    sweep, cast-to-stack animation polish, mill / fetch animations, planeswalker column not yet seen in a live game.

- **Deck builder, part 1: Forge card index + local search (2026-12-08; spec in the claude.ai Project,
  `claude/deckbuilder-boosters-counters.md`).**
  - `mtgbridge.CardIndex` writes every playable card (33,950) to one JSON file: name, cost, MV, types, colours,
    identity, rules text, P/T/loyalty, keywords, rarity, printings, legality in 9 formats, commander flag, back face.
    Built in ~10 s on the dev PC; rebuilt only when the bridge jar, Forge's cards or `content/custom_cards` change.
  - `Cards/CardIndexFile.cs` builds/loads it in the background at startup (`%AppData%/../LocalLow/MTG Fabric/MTG
    Fabric/CardIndex/`), ~1 s to load. `CardData.Cached` falls back to it, so decks open without Scryfall.
  - `Cards/CardSearch.cs`: Scryfall-style syntax on the index (t: o: c: id: mv pow tou loy r: s: f: k: is:commander,
    quotes, `!"exact"`, `-` negation). 7 tests in `CardSearchTests` (66 EditMode tests pass).
  - Deck editor: typed searches use the index (Commander-legal, best name matches first, inside the commander's
    identity first, outside dimmed); an empty box still asks Scryfall for popular suggestions.
  - Search chips (colours, card types, MV 0–7+, rarity; any selected in a group matches), sort (A–Z, MV, colour,
    type, rarity), search while typing (0.25 s pause; `MainThread.After`). Type glyphs: `Icons.TypeGlyphs` (Mana font).
  - Deck views: List (rows, as before) / Grid (pictures stacked by type) / Stacks (by mana value, lands last);
    hover = large card + the shared tools (art, commander, −, +) on the card.
  - Counters will be display-only (user, 2026-12-08). Mana font counter glyphs are all present in our Mana.ttf.
  - Live validation (2026-12-08, written in the cloud, **not yet compiled in Unity**): `Cards/DeckRules.cs` checks
    size, commander / legal pairs (Partner, Friends forever, Background, Doctor), colour identity, singleton
    (basics, "any number", "up to seven/nine") and Commander legality from the card index, after every change.
    Forge can't do this live (DeckCheck starts Forge, several seconds), so Forge stays the final word on Validate.
    Top bar: red "N problems" chip (hover = list); problem cards get a red "!" (List rows, Grid/Stacks corner),
    pointing at one puts the reason in the status line. Tests: `DeckRulesTests` (6).
  - Stats panel (2026-12-08, also **not yet compiled in Unity**): the editor's middle column shows the deck's stats
    when no card is hovered (average MV, lands/spells, curve, colour symbols vs lands that make each colour
    (`DeckStats.ColoursProduced`), functions, card types). Clicking a curve bar, function or type filters the deck
    pane; a gold "× filter" chip above the deck clears it. Test: `DeckStatsTests.ColoursLandsMake`.
  - DeckRules and the stats panel compile and pass in Unity (79 EditMode tests pass, 2026-12-08). Grid is the
    default deck view.
- **Campaign inventories, booster packs, counters (2026-12-08).**
  - Personal and shared inventories (user's design): each hero has their own `cards`, `packs` and items; the run
    has a shared pool (`inventory` cards, `sharedPacks`, `teamItems`). Anything can be dragged into SHARED for
    anyone to grab. Grabbing equipment equips it; the item it replaces goes to SHARED. Shop buys and treasure
    picks go to the buyer's own cards. Host messages: `share`, `grab`, `open` (`CampaignRules.Share/Grab/OpenPack`).
    Tests: `CampaignInventoryTests` (4).
  - Booster packs replace the card pick after a won fight (humans only). `bridge/src/mtgbridge/BoosterPacks.java`
    (`BoosterPacks <res> <count> [seed]`) uses Forge's own `BoosterGenerator` over every set Forge knows
    (any set ever printed), always 15 cards, JSON out. First pack ~11 s (Forge start), so packs are made while the
    reward screen shows.
  - Pack opening (`UI/Inventory.cs` `PackOpening`): sealed pack -> click to tear -> 15 face-down cards; click to
    flip one, or "Open all"; rarity glow (silver uncommon, gold rare, orange mythic). Opens by itself for new
    packs when the campaign screen is showing. Test it any time: Play, then MTG Fabric > Test booster pack.
    Verified in Unity with a real Bloomburrow pack.
  - Campaign deck builder: right column split into MINE (packs, items, cards) and SHARED; drag between them or
    onto the deck. Uses the card index search syntax.
  - Counters on table cards (display only): Mana-font counter glyph in the counter's colour plus the number
    (`Icons.CounterGlyph`, Forge counter names). Tests: `CounterGlyphTests` (2).
  - Idea (not done): pack wrapper with the set's Scryfall symbol and one card's art crop as key art.
- **Esc menu, "your move" prompts, choice search, online help (2026-12-08 evening, written without Unity open:
  not compiled or tried yet; Roslyn syntax check passes).**
  - `UI/EscapeMenu.cs`: centred menu over everything. In a game (Esc when there's nothing to cancel): Resume,
    Auto-pass, How to play, Playing online, Concede, Leave game, Quit. Elsewhere: Resume, Main menu (loading
    screen), Leave run (campaign), Playing online, Quit. Leave / concede / quit mid-game ask once.
    `EscapeMenu.HasKeyboard` stops the same Esc from also cancelling or closing something underneath.
  - Prompts: when the game waits on you (an instruction, not a priority stop), the banner is bigger, bounces in,
    has a breathing gold edge and halo, and the screen's edges pulse gold (`AnimateYourMove`). A dark vignette
    (`Theme.Vignette`) sits on the playmat for depth.
  - Choice lists longer than 10 (creature types, card names, big library searches) get a search box that has the
    keyboard at once; all words must match (cards: name, types, rules text, keywords); Enter picks the last one left.
  - `UI/OnlineHelp.cs`: Same Wi-Fi / Tailscale / Port forwarding side by side, with this PC's LAN and Tailscale
    addresses, its router, buttons to Tailscale's download and Machines pages and the router page, and the
    firewall status with "Allow through firewall". From the Esc menu and "How to connect" on Online and Campaign.
  - Game over isn't rushed: the board stays 2.5 s after the game ends, then Victory / Defeat; its buttons a second later.
  - Campaign difficulty (New run, saved in PlayerPrefs "CampaignDifficulty"): heroes start at Easy 30, Medium 20,
    Hard 10 health (`CampaignRules.StartingHp`, `RunState.difficulty`). Old saves keep their heroes' health.
    Heals, shop prices and enemy life were balanced around 10: worth a look once runs are played at 20/30.
- **Polish + fixes (2026-12-08 night, tested in Unity, 81 EditMode tests pass).**
  - Tapped cards: the card body turns as one layer (`CardWidget.turn`), so attack/keyword glows lie sideways
    with a tapped card; medallions stay upright on the shown edges; the shadow keeps falling downward.
  - Hover jitter: `HoverPreview.HideSoon` (0.12 s grace: a redrawn card re-enters without flicker), the preview
    glides after a moving card and keeps its side; no repeated hover sound; `HoverLift` keeps a lifted popup card
    up while the pointer is on its spot.
  - UI art from Kenney (CC0): knotted gold frame + title flourishes (`Resources/UI`, raw PNG bytes 9-sliced in
    `Theme.OrnateFrame` / `Theme.Flourish`, `Ui.Ornament`, `Ui.Flourishes`, `TitleFlourish`). Victory / Defeat
    sounds: Kenney Music Jingles, pizzicato (rising for win, falling for lose; picked by pitch analysis).
  - Old saves (no difficulty) keep 10 health for heroes who join later. Test board 14: tapped glows + Cavern of Souls.
- **Smart combat stops (2026-12-08, tested in Unity).** Root cause of "can't cast Qasali Ambusher when attacked":
  Forge skips every step that isn't a set stop, whatever you hold, and our default stops are few (opponents' turns:
  end step only). `JsonGuiGame.isUiSetToSkipPhase` now also stops in COMBAT_DECLARE_ATTACKERS and
  COMBAT_DECLARE_BLOCKERS when one of your players is in the combat (attacking or attacked) and Forge's own
  available-actions scan says you can act. No card special-cased. Verified: board 15 (Qasali cast free before
  blocks), board 10 (Giant Growth window after the AI blocks).
- **Campaign shop stalls, gear, ready packs (2026-12-08 night, tested in Unity, 83 EditMode tests pass).**
  - Shop: a tab per card type (`Rooms.Stalls`: Creatures, Instants, Sorceries, Artifacts, Enchantments, Lands,
    Planeswalkers; 30 Standard cards each from one Scryfall search per stall, `RunState.shelves`) + Equipment
    (up to 30 pieces of gear the team doesn't own).
  - Gear: `Hero.gear` = owned, not worn. Buying, the Armory event and grabbing from SHARED put gear there. Deck builder
    DECK | EQUIPMENT: five slots + bags (click to take off), my gear (click/drag to put on; the old piece returns).
    `Items.EquipFromGear` / `UnequipToGear` change max HP and HP symmetrically (swapping never heals). Messages
    `equip` / `unequip`.
  - Packs: the host keeps one pack per human ready (`CampaignHost.PrepPacks`, every frame), so a won fight hands
    them out at once (verified: the pack was there the moment Continue was clicked).

- **Coin flips and dice (2026-12-08, tested in Unity with board 16).** `FxEvents.java` listens to Forge's
  `GameEventFlipCoin`/`GameEventRollDice` and sends `{"type":"fx",...}` to every screen, then holds the game thread
  1.5 s (0.35 s once flips come in a burst) so the result is seen. `TableFx.cs` animates it over the table (layer 80,
  above choice dialogs): a coin that spins up ("coinflip" sound) and lands ("coinland") on a crown/shield, and dice
  that tumble in ("dice") and settle on the results (total for several). A new flip replaces the one showing.
  Forge's own who-goes-first toss is skipped (we already show that). Sounds: Kenney CC0 (see Audio/LICENSES.md).

- **Shop rules and card prices (2026-12-09).** `ShopRules` (on the run, saved and synced) sizes and prices the shop:
  10 cards per stall, 3 equipment items, cards priced by Scryfall rarity (common 10 · uncommon 20 · rare 40 ·
  mythic 70, ±10% set at stocking, in `RunState.prices`), and a `discountPercent` for sales. Roguelike effects
  should change `run.Shop` rather than the shop code. Scale taken from Forge Adventure mode (50/150/300/500).
  Each shop card shows a gold price tag (red when unaffordable). Tokens show a TOKEN sash (`CardWidget.TokenSash`).
- **Campaign lives (2026-12-09).** Easy 3, Medium 2, Hard 1 (old saves 1). A lost fight costs a life and pays
  nothing (no gold, packs or shop); fallen heroes get up at 1 HP and the team goes back to the map (a lost boss is
  dealt again). No lives left: the run is lost. Shown as shields beside the purse. EditMode: 87 tests pass.
- **Campaign gold per hero (2026-12-12, written in the cloud, NOT yet compiled in Unity).** Every hero has their own
  `Hero.gold`; a fight or treasure pays EVERY hero the whole amount (`CampaignRules.PayEveryone`), and each hero
  spends only their own (`CampaignRules.Spend`: shop cards, gear, healer, reroll, events). One human (AI allies
  don't count) gets x3 (`Balance.SoloGoldMultiplier`). The old team purse `RunState.gold` is only read from saves
  before version 3: `CampaignRules.Upgrade` (called by `RunStore.FromJson`) gives every hero a copy. The purse pill
  shows MY gold; hero tooltips show each hero's. Campaign EditMode tests pass under .NET 8 outside Unity.
- **Starter packs (2026-12-12, cloud, not yet compiled in Unity).** Every human hero starts a run owed
  `CampaignRules.StarterPacks` (3) packs (`Hero.packsOwed`, saved). `CampaignHost.PrepPacks` makes them with the
  usual Forge generator and hands them out as they arrive (`DeliverOwedPacks`), after any packs a won fight waits for.
- **Right-click menu + EDIT DECK button (2026-12-12, cloud, not yet compiled in Unity).** In the campaign deck
  builder, right-click any card, pack or piece of gear for its options (`UI/Inventory.cs` `RightClick` +
  `RightClickMenu`; options from `CampaignScreen.MenuFor`): Put in shared, Take, Add to deck, Open, Equip, Take off.
  Uses the existing share/grab/card/equip messages (no protocol change). The DECK button is now a big gold
  "EDIT DECK" with a red badge counting my unopened packs and a pulsing halo while I have any.
- **Shop look-ahead (2026-12-12, cloud, not yet compiled in Unity).** The host deals the next floor's cards when
  the shop opens (`CampaignHost.FightOver`). In the shop, LOOK AHEAD shows them (read-only, `DrawLookAhead`; a
  screen-only toggle) and BACK TO SHOP returns. A hero who pressed Leave can come back in while anyone is still
  shopping (option "back", `Rooms.BackToShop`; no new message). The vote starts once everyone has left.
- **First fight = a rival with a starter deck (2026-12-12, cloud, not yet compiled in Unity).** Until the team has
  fought once, battle cards get a "Rival <colours> Adventurer" playing a random starter deck that no hero is using
  (`EncounterDeck.ArmRival`, base life `RivalLife` 12, scaled as usual). Difficulty still changes only starting
  health and lives (Dan's rule).

- **Rejoin a game you left (2026-12-12, cloud; Unity side NOT YET COMPILED in Unity).** Your seat is saved to
  `rejoin.json` (persistentDataPath) when a game begins (not Campaign fights) and deleted at game over. The menu's
  nav rail shows GAME IN PROGRESS · REJOIN · Forget it, after leaving, a crash or a restart. The engine holds a seat
  until the game ends: no 3-minute limit, no auto-pass; the game waits for an away player, and the others see
  "Waiting for Ana to rejoin" (`UI/AwayBanner.cs`) with "Concede for them" for the host (or anyone while the host
  is away). Leaving or quitting a game this PC runs keeps its engine running (`FabricApp.keptEngine`); once the game
  has begun, `--parent-pid` no longer stops the engine, so a host crash doesn't end the game. The engine stops at
  game over or after 10 minutes with nobody connected. Starting or joining another game, or "Forget it", ends the
  left one (a local engine is stopped by its pid, checked to be Java). Protocol: `hello.gameId/enginePid`,
  `presence`, `concedeFor` (docs/PROTOCOL.md). Java tested in the cloud with `tools/away_test.py` (two scripted
  seats: away → game waits → rejoin after 200 s → host concedes for the away seat → game over; parent process killed
  mid-game → engine keeps going): all pass. New EditMode tests: `RejoinTests` (8).
- **"Simultaneous" mulligans (2026-12-12, written in the cloud, not yet compiled in Unity or Java).** Forge still
  asks Keep / Mulligan one player at a time (rules unchanged, no Forge patch), but all hands are dealt first. The
  server tells every screen who is being asked (state `mulliganDeciderId`, `JsonGuiGame.trackMulliganDecider`); the
  other screens drop the "Shuffling up" cover and show their own hand with "Waiting for X to mulligan..." and
  Mulligan / Keep buttons that lock in an answer early (`TableScreen.ShowWaitingHand` / `SendEarlyChoice`): it is
  sent the moment Forge asks that player. (Applied from the mulligan thread's patch.)
- **Stack popup no longer blocks planeswalkers; hand higher (2026-12-12, cloud, not yet compiled in Unity).** The
  stack spotlight is drawn at 70% size, centred at half the screen height, inside a holder with `SeeThrough`
  (TableScreen.cs): clicks pass through to the cards under it and, solid and opaque (the user: no see-through),
  it slides off the right edge while the pointer is where it sits (`SeeThrough.Slide`). Targets show in a red strip
  under it as card images (graveyard / exile too, with the zone named) and player chips (`SpotlightTargets`). It is
  clickable again only when the spotlighted item can be targeted (`selectableStackIds`). "Always pass / yes / no"
  stay full size and clickable (`CanvasGroup.ignoreParentGroups`). The top-right toasts are smaller (300 wide,
  14 pt), sit under the gear, let clicks through (no more click-to-dismiss) and fade under the pointer. Hand cards
  show fully, a little above the screen edge, just under your playmat (`HandHidden` 0.55 → -0.1, `HandCard.HoverLift`
  120 → 40); a big hand's fan dips at most 12 px at its ends (`HandCard.MaxFanDrop`), so no card sinks off screen.
- **Yes/no questions centre-stage, in plain words (2026-12-12, cloud, Unity + bridge not yet compiled).** Every Forge
  InputConfirm (dredge and other optional replacement effects, "may" triggers incl. madness / miracle, free casts
  such as cascade / discover, optional payments such as shock lands / echo, top or bottom, binary choices) used to
  show in the prompt banner with Yes / No on the corner buttons. The bridge now marks them (`prompt.question`,
  `JsonGuiGame.showPromptMessage`); `TableScreen.ShowQuestion` asks them like a request dialog (card left, peek eye,
  question, answers right under it). `Game/QuestionText.cs` words them ("Draw or dredge?" / "Draw a card" /
  "Dredge Golgari Thug"), also for request `confirm`s; unknown questions get Forge's text cleaned. EditMode
  `QuestionTextTests` (11, pass under .NET 8 in the cloud). Lists (kicker / buyback / entwine optional costs, modes,
  delve) already used the centred request dialog. Needs an **engine** update too (bridge jar).
- **Priority indicator, pass after casting, Settings in game (2026-12-12, cloud, Unity + bridge not yet compiled).**
  State has `priorityPlayerId` (StateJson); the table puts a pulsing blue halo and an hourglass on that player's
  portrait (`UpdatePriorityMark`) and a line over the stack spotlight ("Waiting for Bob to respond" / "You can
  respond"). Forge gives the caster priority first after every spell, so friends pressed Resolve after their own
  plays: new action `setPassAfterCast` (`JsonGuiGame.passAfterOwnPlay`, once per own stack item, only on a
  priority input, off under full control / Ctrl), Settings › Passing switch, default on (`Preferences.PassAfterCast`).
  Settings opens over a game (gear › Settings, Esc › Settings: `GameSettingsPanel`); passing, yields and opponent
  pause apply live (`SettingsPage.Live`).

## Incomplete / known gaps
- Horde mode (decklist: hordemagic.com Eldrazi list) not started. No balancing yet (user's instruction).
- **AI ally upgrades (branch `claude/project-thread-ktigsr`, on top of the campaign rework `claude/project-thread-mpbj92`;
  written in the cloud, not yet compiled in Unity or Maven):** AI allies now get packs like humans (3 starter + 1 per
  won fight). After packs arrive the host runs `Campaign/AllyBrain.cs`: open packs, wear best gear, then
  `bridge/src/mtgbridge/AllyUpgrade.java` (`AllyUpgrade <res> <request.json>`) scores cards with Forge's draft rankings
  (`res/draft/rankings`, rarity guess when unrated) and makes up to 3 swaps of the ally's weakest non-land deck cards
  for better on-colour cards from its own cards (lands never swapped, deck stays 40). When the shop opens each ally
  heals below half HP and buys the best affordable gear from its own gold, from items NOT on the humans' shelf.
  Campfire: allies train at full HP, else rest. EditMode: `AllyBrainTests` + updated inventory/room tests.
  Dev check: menu MTG Fabric > Test AI ally upgrade. Solo x3 gold still counts humans only (Dan, 2026-12-12).
- Packaging (Phase 7): `tools/package-windows.ps1` written (2026-11-29) — game + jlink Java + `engine/` folder laid out like the repo (found via `engine/package.txt`) + licences/source + `README.txt` (`docs/FRIENDS-README.txt`) → `dist/MTG-Fabric-<date>.zip`. Not yet run end to end on a clean PC.
- Polish ideas from the user's research doc not done yet: MTGO-style number shortcuts, colour-blind option,
  a richer action log.
- JDK 25 prints a harmless "restricted method / native access" warning at server start.

## Bugs fixed this session (root causes)
- Off-table picks (library search) showed nothing: the bridge used its own visibility rule instead of Forge's.
- `selection.chosenIds` mixed card and player ids: split by kind like `targets`.
- Auto-pass "off" was ignored: `PlayerControllerHuman.setYieldPref` only refreshes; the per-player value belongs in
  `YieldController.setPref`.
- Inspector text kept stale state; image overlapped text (AspectRatioFitter overrides anchors).
- (2026-11-25) Slow starts: every game and every deck check parsed all ~34,000 card scripts (game start 11.7 s,
  deck check 26 s). Now Forge's own lazy loading (`LOAD_CARD_SCRIPTS_LAZILY`, a Forge desktop option): 3.6 s / 3.8 s;
  a full AI game still plays. Cards without a Forge script (e.g. Starbase Yorktown) are now reported as missing
  instead of becoming silent, unplayable placeholders.
- (2026-11-25) Moxfield's plain-text export failed to import: `*F*` foil marks (dropped the commander), `SIDEBOARD:`,
  "A / B" two-faced names, no "Commander" header (the first card is now the commander). Both parsers (`DeckText.java`,
  `DeckModel.cs`) accept it; the import saves our own format. Editor: loading overlay while Scryfall is asked,
  Forge's check runs automatically with a spinner. Game-start screen has a spinner.
- (2026-11-25) Frame hitches: cached card images were decoded on the main thread; now decoded in the background
  (`DownloadHandlerTexture`, GPU-only with mipmaps).
- (2026-11-25) The hover preview never appeared: its `Update` lived on the object that starts hidden, so it never
  ran (only the right-click zoom worked). It is now active-but-invisible while waiting for its delay.
- (2026-11-25) "Keep this hand?" stayed on screen during the opponents' turns: our `JsonGuiGame.awaitNextInput`
  (opponent pacing) never called Forge's own, which greys the buttons and shows "Waiting for…" 250 ms after an input
  ends. It now calls `super` first; the next input cancels it (Forge's `InputBase.showMessageInitial`).

- (2026-11-25) Stack spotlight changed size now and then: its grow-in advanced only when a state message arrived
  (per message, not per frame), and every card cell also grew on hover. Now a per-frame entrance; table cards
  don't grow on hover (the preview does that job, the hand has its own lift).
- (2026-11-25) Stack spotlight / "card this question is about" showed the source tapped (an ability whose cost
  tapped it): they drew the permanent's table state. They now show the card itself (`CardState.Face()`).
- (2026-11-25) Stale buttons after "Play"/"Keep": Forge clears finished buttons only for some inputs; the bridge
  clears them 300 ms after an answer if Forge is no longer waiting on that player.

## Roadmap (next concrete tasks)
1. Keep polishing play feel — the current priority. Next from the user's list: card play animations, a visual
   overhaul (free Unity/asset-store assets that fit the look), the rest of `docs/FEATURE_PARITY.md` (yield options,
   auto-yield / always-accept triggers, attack-all, concede, shortcut help).
2. Horde mode.
3. Packaging for friends (Phase 7).
4. Campaign: friend-join test, acts 2–3, balance (gold, prices, enemy life), more events.
