# Menu pictures

The hall with its doors, the result emblems, the title, the panel frame and the controls. Made with Blender as a Python module.

```
pip install bpy scikit-image
set MENU_ART=<a work folder that holds EclipseHome.png and an empty r folder>
python temple.py <view> <lit> 1 20     (one picture, about 10 minutes at full size)
python frame.py                        (the marble frame round panels)
python ui.py <name> 1                  (title, victory, defeat, switches, slider knob)
python pack.py <MENU_ART>/r ../../../unity/Assets/MTGFabric/Resources
python controls.py ../../../unity/Assets/MTGFabric/Resources   (buttons and fields, no Blender needed)
```

`temple.py` is one building. Views: `entrance` (Singleplayer, Multiplayer), `modes` (Commander, Overlord, Campaign), a close-up of
one door (`commander`, `overlord`, `campaign`), and `empty` (behind Settings). `lit` is `idle` or the door that stands open.
The game needs eleven pictures: `entrance` idle, single, multi; `modes` idle, commander, overlord, campaign; the three close-ups
with their own door lit; `empty` idle. For a quick look use a scale of 0.4. The world behind the windows and doors is EclipseHome.png.
The carved door panels are painted: `pieces/` holds a colour and a height picture for each.

**Light is live.** One run writes two pictures, `-low` and `-high`: the same view with every lamp and window low, and high. `pack.py` saves
them as `<slot>` and `<slot>-lit`, and `UI/HallLight.cs` blends between them lamp by lamp, so a flicker changes the stone itself. Beams, dust,
flames and sparks are drawn by the game, never put into the pictures.

**If you move a door**, copy the numbers temple.py prints (`t-<view>.json`) into `UI/MenuHall.cs`: that is where the game looks for it.
To use a hand-made picture instead, save it under the same slot name in `Resources/Menu`; the game needs no code change.
