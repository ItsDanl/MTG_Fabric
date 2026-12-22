# Playing MTG Fabric with friends over Tailscale

Tailscale is a free program that puts your PCs on a small private network, as if everyone were on
the same Wi-Fi. No router settings, no port forwarding. The game already knows about it: the invite
code the host copies includes the host's Tailscale address (the one starting with `100.`).

One person is the **host** (runs the game everyone joins). Everyone else **joins**.

## 1. Everyone: install Tailscale (5 minutes, once)
1. Download from https://tailscale.com/download and install it.
2. Sign in (Google, Microsoft, GitHub or Apple account, whichever you like).
3. The Tailscale icon appears in the taskbar tray (bottom right, maybe under the `^` arrow).
   It should say **Connected**.

## 2. Host: share your PC with each friend (once per friend)
Sharing lets a friend reach **only your PC**, and nothing else on your network.
1. Open https://login.tailscale.com/admin/machines.
2. Find your PC in the list, click the `...` menu on its row, then **Share**.
3. Choose **Share by email**, type the friend's email (the one they will sign in to Tailscale
   with), and send it. Or copy the link and send it on Discord.
4. The friend opens the link and clicks **Accept**. Your PC then appears in their Tailscale list.

(Alternative: invite them as users of your network instead. The free plan allows 6 users. Sharing is
simpler and safer, so use that unless you have a reason not to.)

## 3. Host: first-time game setup
1. Unzip the latest `MTG-Fabric-<date>.zip` and start `MTG Fabric.exe`.
2. If Windows Firewall asks about **MTG Fabric** or **Java / OpenJDK**, click **Allow**, and tick
   both Private and Public. The game also shows **Allow through firewall** if it is still blocked.
   Why both? Windows often treats the Tailscale connection as a "Public" network.

## 4. Each time you play
**Host**
- Commander: **Play > Multiplayer > Commander > Host**.
- Eldrazi Overlord: **Play > Multiplayer > Eldrazi Overlord > Host**.
- Campaign: **Play > Multiplayer > Campaign > Create Run**, or choose **Resume** on a saved adventure.
- On an open seat, choose **Copy invite link** and send the link to your friends. Friends who joined you before can be
  invited by name from the same place.

**Friends**
- Make sure Tailscale says Connected.
- Commander or Eldrazi Overlord: click the link; the game opens and shows who invites you. Choose **Join**, then pick your
  deck in the lobby. (Or paste the link under **Play > Multiplayer > Join a friend**.)
- Campaign: **Play > Multiplayer > Campaign**. Paste the code under **Join a friend** and choose **Join**.

## Ports (for the curious)
The host listens on TCP **7777** (lobby) and **7778**. Over Tailscale nothing needs forwarding.

## If it doesn't connect
1. Both sides: is Tailscale **Connected**? On the friend's PC, does the host's PC show in the
   Tailscale list? If not, the share wasn't accepted yet.
2. Test the path. On the friend's PC, in PowerShell (use the host's 100.x address from Tailscale):
   ```powershell
   Test-NetConnection 100.x.y.z -Port 7777
   ```
   `TcpTestSucceeded : True` means the network is fine and the problem is in the game.
   `False` while the host is in a lobby almost always means Windows Firewall on the **host**:
   allow MTG Fabric and Java again (step 3).
3. The host's invite code changes if the host's addresses change (e.g. Tailscale restarted).
   Copy a fresh code.
4. Logs: `%USERPROFILE%\AppData\LocalLow\MTG Fabric\MTG Fabric\Logs` (paste into the Explorer
   address bar). Send the newest files to whoever maintains the game.
