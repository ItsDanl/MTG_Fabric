MTG FABRIC - quick start
========================

A free Magic: The Gathering Commander game for our group. Rules are handled by Forge, so cards work the
way they should. Nothing to buy, ever.

WHAT YOU NEED
- Windows 10 or 11 (64-bit), about 4 GB of free memory, about 1 GB of disk space.
- Internet the first time you see each card (card pictures are downloaded from Scryfall and kept).
- Nothing else: Java is included.

INSTALL
1. Unzip the whole zip somewhere normal, e.g. Documents\MTG Fabric.
   (Don't run it from inside the zip, and keep all the folders together.)
2. Double-click "MTG Fabric.exe".
3. Windows may say "Windows protected your PC": click "More info", then "Run anyway".
   (It says that because the game isn't signed by a company, not because something is wrong.)
4. If Windows Firewall asks about "Java(TM) Platform" or "OpenJDK": click Allow.
   The host of an online game needs this; everyone else can allow it too.

YOUR DECK
- Moxfield: open your deck > Export > copy the text list (any of Moxfield's text exports works).
- In the game: Decks > Import from Moxfield > paste > Import. The game checks the deck with Forge and
  tells you about any card it can't play.
- A few starter decks are already included.

PLAYING
- Play > pick your deck > pick opponents > PLAY.
- Space = pass / OK. Enter = pass the turn (stops if someone does something). Shift+Enter = pass the
  turn no matter what. Ctrl (hold) = full control. Z = undo. Esc = cancel or menu.
- The ? button in a game explains the screen.

PLAYING TOGETHER ONLINE
One person HOSTS, everyone else JOINS.
- Host: Play > set "Friends online" to how many people are joining > PLAY. The screen shows an
  address, a port (7777) and a join code. Send those to your friends.
- Friends: Join game > type the address and the join code > pick your deck > Join.

Same house / same Wi-Fi: use the address the host's screen shows. That's it.

Different houses (the internet): the easiest way is Tailscale (free, https://tailscale.com):
  1. Everyone installs Tailscale and signs in.
  2. The host invites the others to their Tailscale network (Tailscale > Share / Invite).
  3. The host's address is the one Tailscale shows (it starts with 100.). Friends use that address.
  (Alternative for the host: forward TCP port 7777 on the router to their PC.)

IF SOMETHING GOES WRONG
- "Forge server did not become ready": wait a bit and try again; the first start after a reboot
  can be slow while antivirus checks the files.
- Friends can't connect: check the address and code, that the host allowed Java in the firewall, and
  (over the internet) that everyone is connected in Tailscale.
- Logs for whoever made the game: %USERPROFILE%\AppData\LocalLow\MTG Fabric\MTG Fabric\Logs
  (paste that into the Explorer address bar). Send the newest forge-server and protocol files.

Licences and source code: see the LICENSES and source folders.
