"""The flat controls: crisp edges, one calm colour each (Resources/Controls), drawn at eight times their size and scaled down.
python controls.py <Resources folder>. Ranks: main = emerald in an ivory rim with cut corners; chosen = solid ivory; quiet = dark, thin pale edge."""
import io, os, sys
import numpy as np
from PIL import Image, ImageDraw
res = sys.argv[1]; K = 8
def save(img, name): img.save(os.path.join(res, 'Controls', name + '.bytes'), 'PNG', optimize=True); print(name, img.size)
def shape(w, h, inset, cut):
    a, b, c, d, k = inset, inset, w - 1 - inset, h - 1 - inset, max(0, cut - inset * .586)
    return [(a + k, b), (c - k, b), (c, b + k), (c, d - k), (c - k, d), (a + k, d), (a, d - k), (a, b + k)] if k else [(a, b), (c, b), (c, d), (a, d)]
def draw(w, h, layers, cut=0):
    """layers: (inset, colour) from the outside in"""
    im = Image.new('RGBA', (w * K, h * K), (*layers[0][1][:3], 0)); d = ImageDraw.Draw(im)
    for inset, col in layers: d.polygon(shape(w * K, h * K, inset * K, cut * K), fill=(*col, 255))
    return im.resize((w, h), Image.BOX)
def lip(im, y, x0, x1, col):  # one lit line under the top edge, as a cut stone catches light
    ImageDraw.Draw(im).line([(x0, y), (x1, y)], fill=(*col, 255), width=2); return im
W, H = 512, 128
save(lip(draw(W, H, [(0, (112, 118, 107)), (3, (31, 40, 36))]), 4, 4, W - 5, (49, 60, 55)), 'quiet')
save(lip(draw(W, H, [(0, (250, 243, 228)), (3, (226, 216, 196))]), 4, 4, W - 5, (240, 232, 214)), 'chosen')
save(lip(draw(W, H, [(0, (176, 92, 82)), (3, (78, 26, 24))]), 4, 4, W - 5, (104, 40, 36)), 'danger')
save(draw(W, H, [(0, (92, 99, 91)), (3, (11, 15, 13))]), 'field')
def main(rim, seam, body, light):
    w, h, cut = 800, 240, 44
    im = draw(w, h, [(0, rim), (7, seam), (11, light), (15, body)], cut)
    return im
save(main((236, 226, 204), (10, 30, 21), (74, 190, 129), (122, 222, 168)), 'main')
save(main((108, 112, 102), (16, 21, 19), (46, 56, 51), (62, 73, 67)), 'main-off')
