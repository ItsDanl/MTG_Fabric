# Menu pictures

The hall, its three gates, the result emblems, the title and the shared controls are made here with Blender as a Python module.

```
pip install bpy
set MENU_ART=<a work folder that holds EclipseHome.png and an empty r folder>
python hall.py wide idle 1 40        (far view: wide or std; idle, commander, overlord or campaign)
python hall.py commander near 0.85 36  (close-up: commander, overlord, campaign or empty)
python ui.py <name>                  (controls, title, emblems)
python pack.py <MENU_ART>/r ../../../unity/Assets/MTGFabric/Resources
```

`pack.py` crops, grades and writes the `.bytes` slots in `Resources/Menu` and `Resources/Controls`. To use a hand-made picture
instead, save it under the same slot name. The game needs no code change.
