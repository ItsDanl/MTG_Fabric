"""The light marble of the deck and profile pages (Resources/Deck/stone): one large slab, never repeated, in the colours of the
hall's doors. The hall's own shader draws hard outlines at this size, so the veins are drawn here as you see them there: broad and soft,
in one direction, fading in and out. Calm on purpose, because small text lies on it. python marble.py <Resources folder>"""
import io, os, sys
import numpy as np
from PIL import Image
W, H = 2580, 1080  # as wide as the widest page
rng = np.random.default_rng(11)
y, x = np.mgrid[:H, :W].astype(np.float32); x /= H; y /= H

def noise(x, y, scale):
    """Smooth random hills, one every 1/scale of the slab's height, from -1 to 1."""
    n = 64; g = rng.uniform(-1, 1, (n, n)).astype(np.float32); u, v = x * scale + 100, y * scale + 100
    i, j = np.floor(u).astype(int), np.floor(v).astype(int); a, b = u - i, v - j; a, b = a * a * a * (a * (a * 6 - 15) + 10), b * b * b * (b * (b * 6 - 15) + 10)
    at = lambda p, q: g[(j + q) % n, (i + p) % n]
    return (at(0, 0) * (1 - a) + at(1, 0) * a) * (1 - b) + (at(0, 1) * (1 - a) + at(1, 1) * a) * b
def hills(x, y, scale, layers=5): return sum(noise(x, y, scale * 2 ** k) * .5 ** k for k in range(layers)) / 1.6

c, s = np.cos(np.radians(-34)), np.sin(np.radians(-34)); u, v = c * x - s * y, s * x + c * y  # along the veins, across them
bend = lambda k: (hills(u, v, 1.1 * k) * .34, hills(u, v, 1.3 * k) * .34)
def veins(across, along, width, k):
    p, q = bend(k); f = hills(u * along + p, v * across + q, 1, 4)
    line = np.exp(-(f / width) ** 2)
    return line * np.clip(hills(u, v, 1.4, 3) * 1.9 + .35, 0, 1)  # each comes and goes
soft = veins(1.9, .55, .06, 1); fine = veins(2.6, .7, .013, 1.4) * .9 + veins(4.2, 1.1, .012, 2) * .5
cloud = hills(u * .8, v * 1.6, 1.6, 5)
base = np.float32([225, 213, 196]) / 255
a = base * (1 + cloud[..., None] * .05)
for amount, tint in ((soft * .26, (.66, .59, .50)), (fine * .42, (.50, .42, .33))):
    m = np.clip(amount, 0, 1)[..., None]; a = a * (1 - m) + base * np.float32(tint) / .8 * m
a += rng.normal(0, .0022, (H, W, 1)).astype(np.float32)  # keeps the soft parts from banding
grey = a @ np.float32([.21, .72, .07]); print('mean', a.mean((0, 1)) * 255, 'spread %.4f' % grey.std(), 'darkest %.2f' % np.percentile(grey, .1))
b = io.BytesIO(); Image.fromarray(np.uint8(np.clip(a, 0, 1) * 255 + .5)).save(b, 'JPEG', quality=90, subsampling=0)
open(os.path.join(sys.argv[1], 'Deck', 'stone.bytes'), 'wb').write(b.getvalue()); print(len(b.getvalue()) // 1024, 'KB')
