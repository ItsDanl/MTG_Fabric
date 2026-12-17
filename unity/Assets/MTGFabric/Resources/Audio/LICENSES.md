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

## Pixabay listing references

Chosen by the project owner on 2026-12-08. The filenames originally suggested the
source. On 2026-12-17 (UTC), the official listings below corroborated their asset IDs,
titles and accounts, and each displayed the [Pixabay Content License](https://pixabay.com/service/license-summary/).
This verifies listing identity only. It does not compare the tracked audio against
Pixabay downloads, verify the terms at acquisition, or establish redistribution rights.

Paths are relative to this Audio folder. The two Woosh 6 paths are byte-identical
Git blobs, grouped under their one listing. In the Card Sounds listing, Pixabay
credits henrygillard (Freesound) as the artist and lists freesound_community as the account.

| Tracked MP3 path(s) | Credited artist or listing account | Official listing ID |
|---|---|---|
| `damage/dragon-studio-hard-punch-sfx-515251.mp3` | DRAGON-STUDIO | [515251](https://pixabay.com/sound-effects/film-special-effects-hard-punch-sfx-515251/) |
| `damage/universfield-punch-05-634843.mp3` | Universfield | [634843](https://pixabay.com/sound-effects/film-special-effects-punch-05-634843/) |
| `damage/universfield-punch-06-635893.mp3` | Universfield | [635893](https://pixabay.com/sound-effects/film-special-effects-punch-06-635893/) |
| `damage/universfield-punch-140236.mp3` | Universfield | [140236](https://pixabay.com/sound-effects/film-special-effects-punch-140236/) |
| `draw/freesound_community-card-sounds-35956.mp3` | henrygillard (Freesound), via freesound_community | [35956](https://pixabay.com/sound-effects/film-special-effects-card-sounds-35956/) |
| `draw/oxidvideos-taking-playing-card-2-522516.mp3` | OxidVideos | [522516](https://pixabay.com/sound-effects/film-special-effects-taking-playing-card-2-522516/) |
| `draw/oxidvideos-taking-playing-card-522520.mp3` | OxidVideos | [522520](https://pixabay.com/sound-effects/film-special-effects-taking-playing-card-522520/) |
| `error/universfield-error-notification-129258.mp3` | Universfield | [129258](https://pixabay.com/sound-effects/film-special-effects-error-notification-129258/) |
| `hit/universfield-combat-impact-352458.mp3` | Universfield | [352458](https://pixabay.com/sound-effects/film-special-effects-combat-impact-352458/) |
| `hover/47313572-ui-sounds-pack-3-15-359713.mp3` | 47313572 | [359713](https://pixabay.com/sound-effects/film-special-effects-ui-sounds-pack-3-15-359713/) |
| `hover/47313572-ui-sounds-pack-4-2-359741.mp3` | 47313572 | [359741](https://pixabay.com/sound-effects/film-special-effects-ui-sounds-pack-4-2-359741/) |
| `hover/47313572-ui-sounds-pack-4-7-359742.mp3` | 47313572 | [359742](https://pixabay.com/sound-effects/film-special-effects-ui-sounds-pack-4-7-359742/) |
| `hover/47313572-ui-sounds-pack-5-19-359747.mp3` | 47313572 | [359747](https://pixabay.com/sound-effects/film-special-effects-ui-sounds-pack-5-19-359747/) |
| `lose/u_c8pezqdsjg-violin-defeat-634223.mp3` | u_c8pezqdsjg | [634223](https://pixabay.com/sound-effects/musical-violin-defeat-634223/) |
| `open/litupsubway-ui-open-sfx-513358.mp3` | LitUpSubway | [513358](https://pixabay.com/sound-effects/technology-ui-open-sfx-513358/) |
| `play/alexzavesa-swoosh-2-463608.mp3` | AleXZavesa | [463608](https://pixabay.com/sound-effects/swoosh-2-463608/) |
| `play/alexzavesa-swoosh-4-463609.mp3` | AleXZavesa | [463609](https://pixabay.com/sound-effects/swoosh-4-463609/) |
| `play/alexzavesa-woosh-2-463572.mp3` | AleXZavesa | [463572](https://pixabay.com/sound-effects/film-special-effects-woosh-2-463572/) |
| `play/alexzavesa-woosh-5-463571.mp3` | AleXZavesa | [463571](https://pixabay.com/sound-effects/woosh-5-463571/) |
| `play/alexzavesa-woosh-6-463574.mp3`, `play/alexzavesa-woosh-6-463574 (1).mp3` | AleXZavesa | [463574](https://pixabay.com/sound-effects/woosh-6-463574/) |
| `select/floraphonic-minimal-pop-click-ui-1-198301.mp3` | floraphonic | [198301](https://pixabay.com/sound-effects/film-special-effects-minimal-pop-click-ui-1-198301/) |
| `select/floraphonic-minimal-pop-click-ui-3-198303.mp3` | floraphonic | [198303](https://pixabay.com/sound-effects/film-special-effects-minimal-pop-click-ui-3-198303/) |
| `select/floraphonic-minimal-pop-click-ui-8-198308.mp3` | floraphonic | [198308](https://pixabay.com/sound-effects/film-special-effects-minimal-pop-click-ui-8-198308/) |
| `swing/universfield-swoosh-014-383768.mp3` | Universfield | [383768](https://pixabay.com/sound-effects/film-special-effects-swoosh-014-383768/) |
| `swing/universfield-swoosh-015-383769.mp3` | Universfield | [383769](https://pixabay.com/sound-effects/film-special-effects-swoosh-015-383769/) |
| `swing/universfield-swoosh-026-454861.mp3` | Universfield | [454861](https://pixabay.com/sound-effects/swoosh-026-454861/) |
| `win/universfield-brass-fanfare-144755.mp3` | Universfield | [144755](https://pixabay.com/sound-effects/film-special-effects-brass-fanfare-144755/) |

## Legacy clips excluded from release inputs (source not recorded)

The legacy `click/click_001.mp3` and `confirm/confirm-1.mp3` were part of the December
2026 sound set, first tracked in `cb85dbd`. Their sources and redistribution terms
were not recorded. They remain only in prior repository history, not in the current
Unity import tree. The project-original `Table/click-0.wav` and `Table/confirm-0.wav`
remain the built-in sounds. This exclusion makes no new provenance claim for the
other assets listed above.
