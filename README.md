# MTG Commander Game (working title)

A free, personal Magic: The Gathering game for playing Commander with friends.
Unity is the screen, and Forge's open-source rules engine handles the rules, cards and AI.

> Unofficial Fan Content permitted under the Wizards of the Coast Fan Content Policy.
> Not approved/endorsed by Wizards. Portions of the materials used are property of
> Wizards of the Coast. ©Wizards of the Coast LLC.
> This project will never have any monetization.

## Folder layout

| Folder | What's in it | Do we edit it? |
|---|---|---|
| `vendor/forge/` | Forge's engine, AI and card data, downloaded unchanged | **Never** |
| `bridge/` | Our Java code that drives Forge (later: talks to Unity) | Yes |
| `bridge/test-decks/` | Test decks in Moxfield "Export for MTG Arena" format | Yes |
| `tools/dev-stubs/` | Stand-ins used only in Claude's cloud workspace (see below) | Rarely |
| `build/` | Compiled output; can be deleted and rebuilt anytime | No (generated) |
| `unity/` | *(coming in step 3)* The Unity project | Yes |

## Forge version
- Repo: https://github.com/Card-Forge/forge (GPL-3.0)
- Commit: `24b9d9660371331996bd8e8b897072e05f9962cc` (2026-11-20)
- Only these parts are used: `forge-core`, `forge-game`, `forge-ai`, and the data folders
  `forge-gui/res/{cardsfolder, tokenscripts, editions, blockdata, setlookup, languages, ai, formats, draft, lists, defaults, deckgendecks}`.

## Step 1 result: proof of concept ✅
`bridge/src/mtgbridge/HeadlessMatch.java` starts Forge with no graphics and has AI players play a full Commander game.
- 33,941 cards load in about 4.5 seconds.
- A 2-player game finished in about 5 seconds; a 4-player game in about 30 seconds.

## About `tools/dev-stubs/`
Claude's cloud workspace can't download from Maven Central, so a few small libraries
(Sentry crash reporting, tinylog logging, one newer commons-lang3 helper) are replaced
there by do-nothing stand-ins, and one Forge file is compiled from a patched copy
(`getIfNull` → `defaultIfNull`, same behavior). **On a normal PC none of this is needed**:
Maven downloads the real libraries.
