"""Turns what shape.py rendered into the game's pictures: python pack_shape.py <x.npz> <slot path without ending>
<slot>.bytes = the materials (with soft neutral shading in the corners), <slot>-form.bytes = the shape."""
import io, os, sys
import numpy as np
from PIL import Image
from scipy import ndimage as nd
def stuff_and_form(path, floor=True):
    a = np.load(path); g = {k: np.nan_to_num(a[k].astype(np.float32)) for k in a.files}
    alpha = g['alpha'][..., :1]; over = np.maximum(alpha, .02)
    gloss = g['gloss'] / over; diff = g['diff'] / over
    metal = np.clip((gloss.max(-1, keepdims=True) - .09) / .10, 0, 1) * np.clip((gloss[..., :1] - gloss[..., 2:] * 1.25) / np.maximum(gloss[..., :1], .01) * 6, 0, 1)  # the only metals are gold and bronze
    base = diff + gloss * metal + np.minimum(g['emit'] / over, .6) * np.float32([1, .55, .2]) * (gloss.max(-1, keepdims=True) < .01)
    shade = np.clip(g['ao'] / over, 0, 1) ** 1.25
    stuff = np.clip(base * shade, 0, 1) ** (1 / 2.2)
    n = g['normal']; n = n / np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-4)
    y, z = g['pos'][..., 1], g['pos'][..., 2]; ground = (z < -.17) & (y < -.3) | (y < -1.05); ground &= floor
    code = np.clip((y + 1.1) / 2, .04, 1) * .88; code[ground] = 0; code[alpha[..., 0] < .5] = 1
    form = np.stack([n[..., 0] * .5 + .5, code, n[..., 2] * .5 + .5], -1); form[alpha[..., 0] < .5, 0] = form[alpha[..., 0] < .5, 2] = .5
    hole = alpha[..., 0] < .5  # behind an opening the frame's own colour goes on, so that its edge has no dark line
    if hole.any():
        i, j = nd.distance_transform_edt(hole, return_distances=False, return_indices=True); stuff[hole] = stuff[i, j][hole]
        for k in (0, 2): form[..., k][hole] = form[..., k][i, j][hole]
    return [Image.fromarray(np.uint8(np.clip(x, 0, 1) * 255 + .5)) for x in (stuff, form)]
if __name__ == '__main__':
    for img, end, q in zip(stuff_and_form(sys.argv[1], 'nofloor' not in sys.argv), ('', '-form'), (91, 95)):
        img.save(sys.argv[2] + end + '.bytes', 'JPEG', quality=q, subsampling=0); print(sys.argv[2] + end, img.size, os.path.getsize(sys.argv[2] + end + '.bytes'))
