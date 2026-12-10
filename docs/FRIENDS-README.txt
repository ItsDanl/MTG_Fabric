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
- Host: Play > ONLINE > set "Friends online" > PLAY > "Copy invite code". Send the code to your friends.
  Campaign: Campaign > NEW RUN (or RESUME); the lobby shows the invite code.
- Friends: Play > ONLINE > paste the code under Join > pick your deck > JOIN.
  Campaign: Campaign > paste the code under "Join a friend" > JOIN.

Same house / same Wi-Fi: nothing else needed, the code already has the right address.

Different houses (the internet): use Tailscale (free, https://tailscale.com):
  1. Everyone installs Tailscale and signs in.
  2. The host shares their PC with each friend: login.tailscale.com/admin/machines > ... next to
     the PC > Share. The friend accepts the link.
  3. The host copies the invite code as usual. It already includes the Tailscale address.
  Full guide with troubleshooting: TAILSCALE.md, next to MTG Fabric.exe.
  (Alternative for the host: forward TCP ports 7777-7778 on the router to their PC.)

IF SOMETHING GOES WRONG
- "Forge server did not become ready": wait a bit and try again; the first start after a reboot
  can be slow while antivirus checks the files.
- Friends can't connect: check the address and code, that the host allowed Java in the firewall, and
  (over the internet) that everyone is connected in Tailscale.
- The game crashes or won't start: double-click "Collect logs.cmd" in the game folder. It puts every
  log in one zip on your Desktop ("MTG Fabric logs ...zip"): send that file. If the game does start,
  Settings > Help > Collect logs does the same.

Licences and source code: see the LICENSES and source folders.
