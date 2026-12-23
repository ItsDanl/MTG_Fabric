"""The world outside, in layers that Unity moves and lights: python world.py <folder with Astra's window-*.png> <Resources folder>
All of them are in neutral light (positions: WINDOW-NOTES.md, measured on a 1672 x 941 picture).
Menu/world = the place; its transparency says how much open sky a spot holds (1 = sky). window-mask.png is used if it is there.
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
if os.path.exists(os.path.join(src, 'window-mask.png')): sky = 1 - np.asarray(load('mask', 'L').resize((w, h), Image.LANCZOS)) / 255.
else:
    # The sky is painted perfectly even, stone never is: follow that evenness from the middle of each opening to its edges.
    s = nd.gaussian_filter(a, (1, 1, 0)); y, x = np.mgrid[:h, :w]
    rough = nd.uniform_filter(nd.generic_gradient_magnitude(s.mean(-1), nd.sobel), 7); warm = s[..., 0] - s[..., 2]
    even = (rough < 4) & (s.mean(-1) > 150) & (warm < 14) & (y < 540) & (x > 560)
    def big(m, least): n, k = nd.label(m); return (nd.sum_labels(m, n, range(k + 1)) > least)[n] & (n > 0)
    sure = big(nd.binary_opening(even, iterations=3), 1500)
    A = np.stack([np.ones_like(x), x / w, y / h, (x / w) ** 2, (y / h) ** 2, x * y / w / h], -1)
    d = np.sqrt(sum((s[..., c] - A @ np.linalg.lstsq(A[sure], a[..., c][sure], rcond=None)[0]) ** 2 for c in range(3)))
    calm = np.pad((d < 3.2) & (y < 546) & (x > 560), 12, mode='edge')          # the little arches too; padded, or the picture's own edge counts as stone
    seeds = big(nd.binary_opening(calm, iterations=2), 50)
    sky = nd.binary_dilation(seeds, iterations=6, mask=calm | np.pad(d < 5, 12, mode='edge') & np.pad(y < 546, 12, mode='edge'))
    sky = nd.binary_opening(nd.binary_closing(sky, iterations=2), np.ones((3, 3)))
    sky = big(sky, 60)[12:-12, 12:-12]
    sky = nd.gaussian_filter(sky.astype(np.float32), .8)
stone = a.copy(); i, j = nd.distance_transform_edt(sky > .02, return_distances=False, return_indices=True); stone[sky > .02] = a[i, j][sky > .02] # no grey rim round the stone
save(np.dstack([stone, sky * 255]), 'world')
far, near = (np.asarray(load('clouds-' + n, 'RGBA')).astype(np.float32)[290:560] for n in ('far', 'near'))
save(np.dstack([far[..., :3].mean(-1), far[..., 3], near[..., :3].mean(-1), near[..., 3]]), 'world-clouds')
gems = np.zeros((734, 344 + 734, 4), np.float32)
gems[:, :344] = np.asarray(load('crystal', 'RGBA').resize((344, 734), Image.LANCZOS)); gems[:, 344:] = np.asarray(load('eclipse', 'RGBA').resize((734, 734), Image.LANCZOS))
save(gems, 'world-gems')
