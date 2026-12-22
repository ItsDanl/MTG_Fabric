"""What stands where a picture is still missing (see UI/Standin.cs): the empty seat's stone champion, and the jade ring that turns
while something loads. Made from the painted pieces. python places.py <Resources folder>"""
import io, os, sys
import numpy as np
from PIL import Image, ImageFilter
here = os.path.dirname(os.path.abspath(__file__)); res = sys.argv[1]
src = open(os.path.join(here, 'pack.py')).read(); body = src[src.index('def save('):src.index('def cool(')]
import hashlib; exec(body)  # the same way of writing a picture slot as pack.py

# The champion over the Singleplayer door, uncoloured and cut to head and shoulders: gold is a hero, stone is a place for one.
a = np.asarray(Image.open(f'{here}/pieces/emblem-single-colour.png').convert('RGBA')).astype(np.float32) / 255
h, w = a.shape[:2]; cx = w / 2; side = h * .92; a = a[int(h * .02):int(h * .02 + side), int(cx - side / 2):int(cx + side / 2)]
g = (a[..., :3] @ np.float32([.3, .59, .11])); g = np.clip((g - .06) * 1.45, 0, 1)
rgb = g[..., None] * np.float32([.93, 1.0, .95])
out = np.concatenate([np.clip(rgb, 0, 1), a[..., 3:]], -1)
save(Image.fromarray((out * 255).astype(np.uint8), 'RGBA').resize((384, 384), Image.LANCZOS), 'Menu/seat')

# The jade ring of the default sleeve, alone.
s = Image.open(io.BytesIO(open(f'{res}/Sleeves/default.bytes', 'rb').read())).convert('RGB'); W, H = s.size
b = np.asarray(s).astype(np.float32) / 255
jade = (b[..., 1] - b[..., 0] > .10); ys, xs = np.nonzero(jade & (np.hypot(np.arange(W)[None] - W / 2, np.arange(H)[:, None] - H / 2) < W * .46))
cx, cy = (np.percentile(xs, 1) + np.percentile(xs, 99)) / 2, (np.percentile(ys, 1) + np.percentile(ys, 99)) / 2
r = np.hypot(np.arange(W)[None] - cx, np.arange(H)[:, None] - cy); R = np.percentile(r[ys, xs], 99); r0 = np.percentile(r[ys, xs], 1)
print('ring', cx, cy, r0, R, W, H)
al = np.clip((R + 6 - r) / 5, 0, 1) * np.clip((r - r0 + 6) / 5, 0, 1); m = R + 10
im = Image.fromarray((np.concatenate([b, al[..., None]], -1) * 255).astype(np.uint8), 'RGBA').crop((int(cx - m), int(cy - m), int(cx + m), int(cy + m)))
save(im.resize((256, 256), Image.LANCZOS), 'Menu/waiting')
