# Sound licences

Your files in the Sounds folder (Settings > Sounds > Open folder) take precedence.
The game then checks the Table bank before falling back to the legacy event folders listed below.

## MTG Fabric originals

The 33 mono WAV files in `Table/` are original synthetic effects for 23 events.
Rebuild them from the repository root with `python tools/make-table-sounds.py`.
The generator uses the Python standard library to shape noise, simulate ringing
materials, layer impacts and add short reflections. No external samples, music
or licensed game assets were used to produce those WAVs.

The original coin, dice, victory and defeat clips below remain active by default.

## Kenney (CC0, https://creativecommons.org/publicdomain/zero/1.0/)

| Folder | Files | Source |
|---|---|---|
| `draw`, `tap`, `spell` | `card-slide-*`, `card-shove-*` | Casino Audio 1.1 by Kenney: https://kenney.nl/assets/casino-audio |
| `coinflip` | `coinflip-*` (`impactMetal_light_000/002/003`) | Impact Sounds by Kenney: https://kenney.nl/assets/impact-sounds |
| `coinland`, `dice` | `chips-collide-*`, `die-throw-*`, `dice-throw-*` | Casino Audio 1.1 by Kenney: https://kenney.nl/assets/casino-audio |

## Pixabay (Pixabay Content License, https://pixabay.com/service/license-summary/)

Chosen by the project owner on 2026-12-08. The source is inferred from the file names (Pixabay's
`<uploader>-<title>-<id>.mp3` download naming); the uploader is the first part of each name.

| Folder | Files |
|---|---|
| `damage` | `dragon-studio-hard-punch-sfx-*`, `universfield-punch-*` |
| `draw` | `freesound_community-card-sounds-*`, `oxidvideos-taking-playing-card-*` |
| `error` | `universfield-error-notification-*` |
| `hit` | `universfield-combat-impact-*` |
| `hover` | `47313572-ui-sounds-pack-*` |
| `lose` | `u_c8pezqdsjg-violin-defeat-*` |
| `open` | `litupsubway-ui-open-sfx-*` |
| `play` | `alexzavesa-swoosh-*`, `alexzavesa-woosh-*` |
| `select` | `floraphonic-minimal-pop-click-ui-*` |
| `swing` | `universfield-swoosh-*` |
| `win` | `universfield-brass-fanfare-*` |

## Source not recorded

`click/click_001.mp3`, `confirm/confirm-1.mp3` (added 2026-12-08 with the files above).
