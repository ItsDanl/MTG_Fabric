# MTG Fabric UI review · 15 December 2026

Unedited 1920 x 1080 PNGs rendered by Unity PlayMode using the local development project, existing Forge bridge JAR and batch capture camera. The set combines separate games and test boards. Four-player Commander uses three AI opponents. The combat and trigger examples use two-seat fixtures. Some show the DEV button. No editor panels are included.

## What stood out

- The coin toss portrait obscures the play-or-draw question and later covers the middle of the opening hand. These are transitional frames.
- In the ordering dialog, the two source names sit inside long lines of rules text. The Up and Down buttons sit at the opposite edge.
- Five orange attack lines converge over the defending life total and cross the cards below the phase strip.
- The enlarged Sagittars and Initiate extend below the frame. The Initiate also covers phase controls. The batch renderer may affect hover placement, so confirm clipping in a standalone window.
- The optional exert prompt presents its only card sideways, including its rules text.

## Coverage limits

Exile inspection was not reached. Defeat represents the end screen. The densest combat is a two-player board. Still frames cannot establish input latency or animation duration.

## Screenshot index

| PNG | Gameplay context |
| --- | --- |
| [01-play.png](screenshots/01-play.png) | Main menu and versus-AI setup with commander portraits and opponent count. |
| [02-deck-choice.png](screenshots/02-deck-choice.png) | Same setup with Omnath selected in the human seat. |
| [03-decks.png](screenshots/03-decks.png) | Deck browser with commander art and deck names. |
| [04-editor.png](screenshots/04-editor.png) | Omnath deck editor. |
| [05-settings.png](screenshots/05-settings.png) | Display, sound, online and automatic passing controls. |
| [06-first-player.png](screenshots/06-first-player.png) | Choosing who starts a four-seat game in the damage distribution test. |
| [07-play-draw.png](screenshots/07-play-draw.png) | Play or draw decision under the coin toss announcement. |
| [08-mulligan.png](screenshots/08-mulligan.png) | Opening seven with Keep and Mulligan behind the coin toss announcement. |
| [09-duel.png](screenshots/09-duel.png) | Sylvan Library in play during a two-player Commander game. |
| [10-four-player.png](screenshots/10-four-player.png) | Omnath against three AI seats in round two. The center strip shows the active phase. |
| [11-target.png](screenshots/11-target.png) | Giant Growth awaiting a creature target at the four-player table. |
| [12-round-three.png](screenshots/12-round-three.png) | Same Commander table one round later, with creatures across all three opposing boards. |
| [13-discard.png](screenshots/13-discard.png) | Selecting one of eight hand cards for cleanup in the four-seat test. |
| [14-payment.png](screenshots/14-payment.png) | Casting Grizzly Bears using floating mana. |
| [15-mana-ability.png](screenshots/15-mana-ability.png) | Llanowar Elves tapped for mana in response to Intruder Alarm. |
| [16-trigger-order.png](screenshots/16-trigger-order.png) | Two simultaneous landfall abilities with reorder and remember controls. |
| [17-stack.png](screenshots/17-stack.png) | Both triggers on the stack with the next source and Pass Priority visible. |
| [18-attack.png](screenshots/18-attack.png) | Glory-Bound Initiate selected before attack confirmation. |
| [19-optional-exert.png](screenshots/19-optional-exert.png) | Optional exert decision after declaring the attacker. |
| [20-five-attackers.png](screenshots/20-five-attackers.png) | Five attackers facing a populated board before blocks. |
| [21-inspection.png](screenshots/21-inspection.png) | Hover inspection of Selesnya Sagittars and its abilities. |
| [22-block.png](screenshots/22-block.png) | One assigned blocker and two unblocked attackers. |
| [23-first-strike.png](screenshots/23-first-strike.png) | White Knight deals four damage. Full Control offers priority before regular damage. |
| [24-regular-damage.png](screenshots/24-regular-damage.png) | Remaining attackers deal 18 damage after a Forest activation. |
| [25-library.png](screenshots/25-library.png) | Sakura-Tribe Elder search with 47 Forests grouped into one choice. |
| [26-graveyard.png](screenshots/26-graveyard.png) | Graveyard inspection after sacrificing Sakura-Tribe Elder. |
| [27-defeat.png](screenshots/27-defeat.png) | Defeat following lethal combat in the Sagittars scenario. |
