"""Turns the rendered pictures into the game's picture slots (Resources/<folder>/<name>.bytes): crops the empty edge,
shrinks to the size the game needs, and writes the .meta Unity expects. python pack.py <renders folder> <Resources folder>"""
import hashlib, io, os, sys
from PIL import Image
src, res = sys.argv[1:3]
def save(img, slot, jpg=0):
    path = os.path.join(res, slot + '.bytes'); os.makedirs(os.path.dirname(path), exist_ok=True)
    b = io.BytesIO(); img.convert('RGB').save(b, 'JPEG', quality=jpg, subsampling=0) if jpg else img.save(b, 'PNG', optimize=True)
    open(path, 'wb').write(b.getvalue())
    guid = lambda s: hashlib.md5(('mtgfabric ' + s).encode()).hexdigest()
    if not os.path.exists(path + '.meta'):
        open(path + '.meta', 'w', newline='\n').write(f'fileFormatVersion: 2\nguid: {guid(slot)}\nTextScriptImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    folder = os.path.dirname(path)
    if not os.path.exists(folder + '.meta'):
        open(folder + '.meta', 'w', newline='\n').write(f'fileFormatVersion: 2\nguid: {guid(os.path.dirname(slot))}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
def cool(img, name):
    """No gold in the controls: warm metal becomes pale ivory metal, and the jade gets back the depth the haze took."""
    import numpy as np
    a = np.asarray(img).astype(np.float32); rgb = a[..., :3] / 255; hi, lo = rgb.max(-1), rgb.min(-1)
    warm = np.clip((rgb[..., 0] - rgb[..., 1]) * 6, 0, 1)[..., None]
    grey = (rgb @ np.float32([.3, .59, .11]))[..., None]
    tint = np.float32([1.04, 1.0, .92])
    rgb = rgb * (1 - .85 * warm) + grey * tint * (.85 * warm)
    if name in ('btn', 'on'):
        green = np.clip((rgb[..., 1] - rgb[..., 0]) * 8, 0, 1)[..., None]
        deep = grey + (rgb - grey) * (1.75 if name == 'btn' else 1.15)
        deep = np.clip((deep - .5) * 1.12 + .43, 0, 1)
        rgb = rgb * (1 - green) + deep * green
    if name == 'off': rgb = grey * np.float32([.92, 1.0, .97])
    a[..., :3] = np.clip(rgb, 0, 1) * 255
    return Image.fromarray(a.astype(np.uint8), 'RGBA')
def glow(img, left, right):
    """Light spreads: the thin lit seams of one gate (between left and right, 0-1) get a soft warm fall-off onto the stone beside them."""
    import numpy as np
    from PIL import ImageFilter
    w, h = img.size; box = (round(left * w), 0, round(right * w), h); part = img.convert('RGB').crop(box)
    grey = part.convert('L'); size = round(h / 1224 * 17) | 1
    wide = grey.filter(ImageFilter.MinFilter(size)).filter(ImageFilter.MaxFilter(size)) # everything too broad to be a seam
    g, o = np.asarray(grey).astype(np.float32) / 255, np.asarray(wide).astype(np.float32) / 255
    seam = np.clip((g - o - .3) * 4, 0, 1) * np.clip((g - .80) * 10, 0, 1)
    seam[round(h * .93):] = 0
    seam = Image.fromarray((seam * 255).astype(np.uint8)); k = h / 1224
    blur = lambda r: np.asarray(seam.filter(ImageFilter.GaussianBlur(r * k))).astype(np.float32)[..., None] / 255
    light = blur(4) * np.float32([1, .84, .58]) * .75 + blur(13) * np.float32([1, .68, .34]) * 1.5 + blur(38) * np.float32([1, .58, .26]) * 1.8
    a = np.asarray(part).astype(np.float32) / 255
    a = 1 - (1 - a) * (1 - np.clip(light, 0, .95))
    out = img.convert('RGB'); out.paste(Image.fromarray((a * 255).astype(np.uint8)), box[:2]); return out
def rest(img, left, right):
    """The Commander door stands where the cold sky mirrors in it: at rest its seam is dark and its stone as green-black as the others'."""
    import numpy as np
    w, h = img.size; a = np.asarray(img.convert('RGB')).astype(np.float32) / 255; x0, x1 = round(left * w), round(right * w); part = a[:, x0:x1].copy()
    grey = part.mean(-1); cold = np.clip((part[..., 2] - part[..., 0]) * 14, 0, 1) * np.clip((.5 - grey) * 6, 0, 1) * (part[..., 1] - part[..., 0] < .10) # not the gems
    cold = np.asarray(Image.fromarray((cold * 255).astype(np.uint8)).resize((x1 - x0, h))).astype(np.float32)[..., None] / 255
    y0, y1 = round(h * .16), round(h * .872); cold[:y0] = 0; cold[y1:] = 0
    part = part * (1 - cold) + grey[..., None] * np.float32([.86, .92, .84]) * cold
    k = h / 1224; mid = (x1 - x0) // 2; n = round(9 * k); band = part[y0:y1, mid - n * 2:mid + n * 2]; g = band.mean(-1)
    side = np.median(g, axis=1, keepdims=True); thin = np.clip((g - side - .02) * 25, 0, 1) * (side < .3) * (g < .75)
    cx = np.abs(np.arange(band.shape[1]) - n * 2) < n; rows = np.arange(y0, y1) / h; bare = np.zeros(len(rows), bool)
    for lo, hi in ((.243, .327), (.4885, .606), (.651, .872)): bare |= (rows > lo) & (rows < hi) # above the crown, under it, under the plate
    pale = (band.max(-1) - band.min(-1)) / np.maximum(band.max(-1), .01) < .3; tip = (rows >= .327) & (rows < .362) # beside the crown's tip only what isn't gold
    thin = thin * cx * (bare[:, None] | (tip[:, None] & pale))
    band[:] = band * (1 - thin[..., None]) + (side[..., None] * .55 * np.float32([.95, 1, .95])) * thin[..., None]
    a[:, x0:x1] = part; return Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
def halo(img):
    """The victory sun shines: a warm corona behind it, strongest at the ring."""
    import numpy as np
    a = np.asarray(img).astype(np.float32) / 255; h, w = a.shape[:2]
    y, x = np.mgrid[:h, :w]; dx, dy = (x - w / 2) / (w / 2), (y - h / 2) / (h / 2); r = np.hypot(dx, dy); t = np.arctan2(dy, dx)
    rays = .75 + .25 * np.sin(t * 12) * np.sin(t * 7 + 1) # uneven, like a real corona
    c = np.clip((1 - r) / .42, 0, 1) ** 2.2 * .62 * rays * (r > .5); al = a[..., 3:]
    under = np.float32([1, .72, .38]); out_a = al + c[..., None] * (1 - al)
    rgb = (a[..., :3] * al + under * c[..., None] * (1 - al)) / np.maximum(out_a, 1e-4)
    return Image.fromarray((np.concatenate([rgb, out_a], -1) * 255).astype(np.uint8), 'RGBA')
def cut(name, slot, height):
    p = f'{src}/{name}.png'
    if not os.path.exists(p): return
    a = Image.open(p).convert('RGBA'); a = a.crop(a.getchannel('A').point(lambda v: 255 if v > 24 else 0).getbbox())
    if a.height > height: a = a.resize((round(a.width * height / a.height), height), Image.LANCZOS)
    if name in ('stone', 'field', 'stoneb'): r, g, b, al = a.split(); a = Image.merge('RGBA', (r.point(lambda v: v * .90), g.point(lambda v: min(255, v * 1.06)), b.point(lambda v: min(255, v * 1.14)), al)) # the warm key light, taken back out
    if name in ('btn', 'on', 'off', 'knob', 'mark', 'ivory', 'ivoryb'): a = cool(a, name)
    if name == 'logo': # the bevel left needles on the T and the F
        for box in ((106, 0, 138, 20), (229, 0, 256, 20), (350, 0, 404, 20)): a.paste((0, 0, 0, 0), box)
    if name == 'win': a = halo(a)
    save(a, slot); print(slot, a.size)
for n, s, h in (('btn', 'main', 240), ('stone', 'quiet', 128), ('ivory', 'chosen', 128), ('field', 'field', 128), ('danger', 'danger', 128), ('stoneb', 'quiet-tall', 400), ('ivoryb', 'chosen-tall', 400),
                ('on', 'switch-on', 96), ('off', 'switch-off', 96), ('knob', 'knob', 96), ('mark', 'mark', 48)): cut(n, 'Controls/' + s, h)
if os.path.exists(f'{src}/btn.png'): # the main button while it can't be used: the same cut stone without its colour
    from PIL import ImageEnhance
    a = cool(Image.open(f'{src}/btn.png').convert('RGBA'), 'btn'); a = a.crop(a.getchannel('A').point(lambda v: 255 if v > 24 else 0).getbbox())
    a = a.resize((round(a.width * 240 / a.height), 240), Image.LANCZOS); al = a.getchannel('A')
    a = ImageEnhance.Brightness(ImageEnhance.Color(a.convert('RGB')).enhance(.16)).enhance(.36); a.putalpha(al); save(a, 'Controls/main-off')
for n, s, h in (('logo', 'title', 160), ('win', 'victory', 900), ('lose', 'defeat', 900)): cut(n, 'Menu/' + s, h)
for v in ('wide', 'std'):
    for k in ('idle', 'commander', 'overlord', 'campaign'):
        p = f'{src}/h-{v}-{k}.png'
        if os.path.exists(p): save(rest(Image.open(p), *((.3040, .4548) if v == 'wide' else (.2179, .4210))) if k == 'idle' else glow(Image.open(p), 0, 1), f'Menu/hall-{v}-{k}', 90)
for k in ('commander', 'overlord', 'campaign', 'empty'):
    p = f'{src}/h-{k}-near.png'
    if os.path.exists(p): save(Image.open(p) if k == 'empty' else glow(Image.open(p), .135, .335), f'Menu/gate-{k}', 90)
