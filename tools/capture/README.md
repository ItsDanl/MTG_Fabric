# Capture rig (cloud only, developer tool)

For pictures of the screens on the dev PC, use `tools/ui-tour.ps1` (see `docs/UI_TOUR.md`). This rig films animations.

Records real games of MTG Fabric, frame-perfect, on a Linux machine with no GPU and no Unity licence.
Used by Claude in the cloud to film the table's animations for the art-director critique loop.
Players never see any of this: it only runs when the environment variables below are set.

How it works
1. `compile.sh` compiles `unity/Assets/MTGFabric/Scripts/Runtime` into `MTGFabric.Runtime.dll` with Unity's own C#
   compiler (copied out of the `unityci/editor:ubuntu-6000.3.2f1-base-3` Docker image), against a released build's
   `Managed` folder. `swap-dll.sh` drops it into the released Windows build (keeps the original as `.orig`).
2. `showcase.sh <name> <wall-seconds> [board|game]` starts Forge on Linux Java, then the Windows game under Wine on
   a virtual screen (Xvfb). The game reads:
   - `MTGFABRIC_SHOWCASE` (board file or `game`) + `MTGFABRIC_SERVER_PORT`: skip the menu, connect, and let the
     autopilot (`App/Showcase.cs`) play your seat.
   - `MTGFABRIC_CAPTURE=<folder>`: Unity renders a fixed 30 frames per game second however slow the machine is
     (`Time.captureFramerate`) and saves every frame; ffmpeg turns them into a smooth 30 fps video.
3. Wine quirks: Unity's unscaled clock is broken under Wine on this VM, so all animations read time from
   `UI/Anim.cs` (`Anim.Now`, `Anim.Dt`). Windows Java crashes under Wine 9, so Forge runs on Linux Java
   (`java-wrap` exists for starting it from the game; `showcase.sh` starts it directly). Wine must start with a
   clean environment (`env -i`), and needs `wine64-preloader`.
