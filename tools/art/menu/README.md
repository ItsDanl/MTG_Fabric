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
python levels.py pieces                (difficulty signs, their green marble, the owl and the Astral mat, no Blender needed)
```

`temple.py` is one building. Views: `entrance` (Singleplayer, Multiplayer), `modes` (Commander, Overlord, Campaign), a close-up of
one door (`commander`, `overlord`, `campaign`), and `empty` (behind Settings). `lit` is `idle` or the door that stands open.
The game needs eleven pictures: `entrance` idle, single, multi; `modes` idle, commander, overlord, campaign; the three close-ups
with their own door lit; `empty` idle. For a quick look use a scale of 0.4. The world behind the windows and doors is EclipseHome.png.
The door panels, gold emblems, frieze and green marble are painted: `pieces/` holds a colour picture and, where it stands out of the wall, a
height picture for each. `relief()` in temple.py turns the pair into real carving. `bash render-all.sh 1 16` makes all eleven (about an hour).

**Light is live.** One run writes two pictures, `-low` and `-high`: the same view with every lamp and window low, and high. `pack.py` saves
them as `<slot>` and `<slot>-lit`, and `UI/HallLight.cs` blends between them lamp by lamp, so a flicker changes the stone itself. Beams, dust,
flames and sparks are drawn by the game, never put into the pictures.

**Doors swing.** A picture with an open door also writes `-way-low` and `-way-high`: the same opening without its leaves. `pack.py` saves it as
`<slot>-way`; the game turns the closed leaves in front of it, then blends into the open picture.

`places.py` makes `Menu/seat` (the stone champion of an open seat) and `Menu/waiting` (the jade ring that turns while something loads);
`UI/Standin.cs` puts them where a picture is on its way or can't be had.

**Evening in the windows.** `dusk()` in pack.py darkens what the windows show, so that the doors stay the brightest thing. Its arches are measured
in the picture: if you move a window or the camera, measure them again.

**No two faces in one plane.** Where two boxes share a plane, the renderer draws small black squares; set one a little back.

`python marble.py <Resources folder>` makes `Deck/stone`: the one large marble slab behind the deck and profile pages (no Blender needed).

**If you move a door**, copy the numbers temple.py prints (`t-<view>.json`) into `UI/MenuHall.cs`: that is where the game looks for it.
To use a hand-made picture instead, save it under the same slot name in `Resources/Menu`; the game needs no code change.
