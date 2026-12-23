# Menu pictures

The hall with its doors, the result emblems, the title, the panel frame and the controls. Made with Blender as a Python module.

```
pip install bpy scikit-image
set MENU_ART=<a work folder that holds EclipseHome.png and an empty r folder>
SHAPE=1 python temple.py <view> <lit> 1 24     (one picture, two to five minutes)
python frame.py                        (the marble frame round panels)
python ui.py <name> 1                  (title, victory, defeat, switches, slider knob)
python pack_shape.py <MENU_ART>/shape/t-<view>-<lit>.npz ../../../unity/Assets/MTGFabric/Resources/Menu/<slot>
python pack.py <MENU_ART>/r ../../../unity/Assets/MTGFabric/Resources   (title, victory, defeat, switches and frame only)
python controls.py ../../../unity/Assets/MTGFabric/Resources   (buttons and fields, no Blender needed)
python levels.py pieces                (difficulty signs, their green marble, the owl and the Astral mat, no Blender needed)
```

`temple.py` is one building. Views: `entrance` (Singleplayer, Multiplayer), `modes` (Commander, Overlord, Campaign)
and `empty` (behind Settings). `lit` is `idle` or the door that stands open.
For a quick look use a scale of 0.4. The renders leave the world outside open; the game fills it in.
The door panels, gold emblems, frieze and green marble are painted: `pieces/` holds a colour picture and, where it stands out of the wall, a
height picture for each. `relief()` in temple.py turns the pair into real carving.

**Light is never in the pictures.** `SHAPE=1` makes `temple.py` render what things are made of instead of how they are lit: `shape.py` reads the plain
colours, the direction every surface faces, how far it stands out of the wall, and a soft shade in its corners. `pack_shape.py <file.npz>
<Resources/Menu/slot>` saves them as two pictures: `<slot>` (colour and soft shade) and `<slot>-form` (direction and depth). The shader
`Resources/Fx/Hall.shader` lights them while you play: lanterns, the eclipse through the windows, light out of open doors, shadows, the mirror in
the floor, the glint on gold. `UI/HallLight.cs` holds the lamps and draws beams, dust, flames and sparks. The world outside comes in
layers in neutral light (place, two layers of clouds, crystal, eclipse; painted by Astra): `python world.py <folder with window-*.png>
<Resources folder>` packs them as `Menu/world`, `world-clouds` and `world-gems`, and the shader's `outside()` moves and lights them.

`python preview.py out.jpg 1920 name=value ...` draws the same shader without Unity in about a second, to try a number.

**Slots.** `entrance-idle`, `modes-idle` (both reach further than the screen, see `MORE` and `PAST`), `modes-<door>-way` (the opening without its
leaves; behind the first two doors you see the next room itself), and `gate-empty`, the quiet wall behind Settings and Decks. A door's turning leaves are cut from the closed door's picture.

**The banner.** `banner.py <Resources folder>` weaves the cloth and stitches the name and the menu's words (Almendra Bold); `rod.py` makes its rod.
`UI/WovenBanner.cs` hangs it up and lets it sway.

`places.py` makes `Menu/seat` (the stone champion of an open seat) and `Menu/waiting` (the jade ring that turns while something loads);
`UI/Standin.cs` puts them where a picture is on its way or can't be had.

**No two faces in one plane.** Where two boxes share a plane, the renderer draws small black squares; set one a little back.

`python marble.py <Resources folder>` makes `Deck/stone`: the one large marble slab behind the deck and profile pages (no Blender needed).

**If you move a door**, copy the numbers temple.py prints (`t-<view>.json`) into `UI/MenuHall.cs`: that is where the game looks for it.
To use a hand-made picture instead, save it under the same slot name in `Resources/Menu`; the game needs no code change.
