"""The world outside, ready to move: python world.py <EclipseHome.png> <Resources folder>
Menu/world.bytes = the painting; its transparency says how far each spot is from anything solid (0 = stone, crystal or the
black disc, 1 = open sky). Fx/Hall.shader drifts the clouds by that, so that nothing solid is ever dragged along."""
import os, sys
import numpy as np
from PIL import Image
from scipy import ndimage as nd
a = np.asarray(Image.open(sys.argv[1]).convert('RGB')) / 255.
s = nd.gaussian_filter(a, (2, 2, 0)); light = s.mean(-1); y, x = np.mgrid[:a.shape[0], :a.shape[1]]
sky = (s[..., 2] - s[..., 0] > -.19) & (light > .33) & (s[..., 1] < s[..., 0] + .03) & ((y < 545) | (x > 1370) & (y < 790))
green = s[..., 1] > s[..., 0] + .03
sky = nd.binary_closing(sky, iterations=4); solid, n = nd.label(~sky)  # warm spots in the clouds aren't solid, the small crystals are
size = nd.sum_labels(np.ones_like(light), solid, range(n + 1)); gem = nd.maximum(green, solid, range(n + 1))
sky |= ((size < 3000) & (gem == 0))[solid]; sky = nd.binary_opening(sky, iterations=3)
sky &= ~nd.binary_dilation(green & (light < .62), iterations=4) & (np.hypot(x - 1254, y - 200) > 155)
far = np.clip((nd.distance_transform_edt(sky) - 2) / 26, 0, 1); far = nd.gaussian_filter(far, 2) * (far > 0)
path = os.path.join(sys.argv[2], 'Menu/world.bytes')
Image.fromarray(np.uint8(np.dstack([a, far]) * 255 + .5)).save(path, 'PNG'); print(path, os.path.getsize(path))
