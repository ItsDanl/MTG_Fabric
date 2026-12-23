"""The bronze rod the menu's banner hangs from, with its rings and two crystals: its materials and shape, no light.
MENU_ART=<folder> python rod.py    then: python pack_shape.py <folder>/shape/rod.npz <Resources>/Menu/banner-rod nofloor
100 points of the 1080 high screen are one unit; the picture is 3.6 x .7."""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *; from math import *
import shape
WIDE = 2.74
s = reset(1260, 245, 48, ortho=3.6, cam=(0, -12, 0), look=(0, 0, 0))
gold = mat('gold', (.70, .44, .17), (.80, .52, .21), .6, .27, metal=1, bump=.02, bscale=9); bronze = mat('bronze', (.22, .135, .062), (.30, .19, .09), .8, .36, metal=1, bump=.05, bscale=6)
tube([(-WIDE / 2 - .20, 0, .06), (WIDE / 2 + .20, 0, .06)], .062, bronze, bez=False)
for g in (-1, 1):
    x = g * (WIDE / 2 + .20)
    for r, w in ((.092, .030), (.075, .075)): tube([(x + g * (w - .06), 0, .06), (x + g * w, 0, .06)], r, gold, bez=False)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=48, ring_count=24, radius=.088, location=(x + g * .115, 0, .06)); add(bpy.context.object, gold, smooth=True)
for i in range(7):
    x = -WIDE / 2 + .16 + i * (WIDE - .32) / 6
    tube([(x + .115 * cos(k / 40 * 2 * pi), -.035 * sin(k / 40 * 2 * pi) - .02, .012 + .135 * sin(k / 40 * 2 * pi)) for k in range(40)], .023, gold, cyc=True)
shape.render(s, s.view_layers[0], 'rod', '')
