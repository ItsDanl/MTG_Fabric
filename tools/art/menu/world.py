"""The world outside, in layers that Unity moves and lights: python world.py <folder with Astra's window-*.png> <Resources folder>
All of them are in neutral light (positions: WINDOW-NOTES.md, measured on a 1672 x 941 picture).
Menu/world = the place; its transparency says how much open sky a spot holds (1 = sky), from window-mask.png.
Menu/world-clouds = far clouds (red = brightness, green = how solid) and near ones (blue, transparency), rows 290 to 560.
Menu/world-gems = the crystal (left, 344 x 734) and the disc of the eclipse (right, 734 x 734)."""
import os, sys
import numpy as np
from PIL import Image
from scipy import ndimage as nd
src, out = sys.argv[1], os.path.join(sys.argv[2], 'Menu')
load = lambda n, m: Image.open(os.path.join(src, f'window-{n}.png')).convert(m)
def save(a, name):
    p = f'{out}/{name}.bytes'; Image.fromarray(np.uint8(np.clip(a, 0, 255) + .5)).save(p, 'PNG'); print(p, os.path.getsize(p))

a = np.asarray(load('place', 'RGB')).astype(np.float32); h, w = a.shape[:2]
# Her mask is white on stone; the sea of clouds stays with the place, so the sky ends at the horizon, which rises a little to the right.
y, x = np.mgrid[:h, :w]; sky = (np.asarray(load('mask', 'L')) < 128) & (y < np.interp(x, (0, 1160, 1370, w), (544, 544, 539, 520)))
sky = np.pad(sky, 12, mode='edge'); n, k = nd.label(~sky); sky |= (nd.sum_labels(~sky, n, range(k + 1)) < 40)[n] & (n > 0) # stray dots
n, k = nd.label(sky); sky &= (nd.sum_labels(sky, n, range(k + 1)) > 60)[n]
sky = nd.gaussian_filter(sky.astype(np.float32), .9)[12:-12, 12:-12]                                             # hard steps become an edge
stone = a.copy(); i, j = nd.distance_transform_edt(sky > .02, return_distances=False, return_indices=True); stone[sky > .02] = a[i, j][sky > .02] # no grey rim round the stone
save(np.dstack([stone, sky * 255]), 'world')
far, near = (np.asarray(load('clouds-' + n, 'RGBA')).astype(np.float32)[290:560] for n in ('far', 'near'))
save(np.dstack([far[..., :3].mean(-1), far[..., 3], near[..., :3].mean(-1), near[..., 3]]), 'world-clouds')
gems = np.zeros((734, 344 + 734, 4), np.float32)
gems[:, :344] = np.asarray(load('crystal', 'RGBA').resize((344, 734), Image.LANCZOS)); gems[:, 344:] = np.asarray(load('eclipse', 'RGBA').resize((734, 734), Image.LANCZOS))
save(gems, 'world-gems')
