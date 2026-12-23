"""Turns the rendered pictures into the game's picture slots (Resources/<folder>/<name>.bytes): crops the empty edge,
shrinks to the size the game needs, and writes the .meta Unity expects. python pack.py <renders folder> <Resources folder>"""
import hashlib, io, json, os, sys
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
def finish(img):
    """Bright light bleeds a little into what is beside it, as in a lens; nothing else is painted over the rendering."""
    import numpy as np
    from PIL import ImageFilter
    a = np.asarray(img.convert('RGB')).astype(np.float32) / 255; h, w = a.shape[:2]; hot = np.clip((a.min(-1, keepdims=True) - .72) * 3, 0, 1) * a
    small = Image.fromarray((hot * 255).astype(np.uint8)).resize((w // 4, h // 4), Image.BOX)
    for r, k in ((h / 700, .22), (h / 140, .20)):
        b = np.asarray(small.filter(ImageFilter.GaussianBlur(r)).resize((w, h), Image.BICUBIC)).astype(np.float32) / 255; a = 1 - (1 - a) * (1 - b * k)
    return Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
def dusk(img, left, view):
    """What the hall's windows show, some way darker and deeper: the doors beside them are what you came for.
    left: where this picture starts in the full 3440 x 1440 view."""
    import numpy as np
    a = np.asarray(img.convert('RGB')).astype(np.float32) / 255; h, w = a.shape[:2]; y, x = np.mgrid[:h, :w].astype(np.float32); x += left - 1720
    arch = lambda cx, half, spring, sill=1043: np.maximum(np.abs(x - cx) - half, np.where(y < spring, np.hypot(x - cx, y - spring) - half, y - sill))
    # the one far right is seen at an angle, through its front and its back edge
    shown = np.maximum(arch(1167, 265, 497, 1028), arch(1297, 282, 473, 1028)) if view == 'gate' else np.maximum(arch(1294, 183, 540), arch(1376, 195, 513))
    if view == 'entrance': shown = np.minimum(shown, arch(0, 183, 540))
    inside = np.clip(.5 - shown / 14, 0, 1)[..., None]
    power, most = ((1.15, 1.25, 1.4), (1, .94, .86)) if view == 'gate' else ((1.5, 1.75, 2.0), (.90, .85, .80))  # a golden evening instead of noon
    deep = a ** np.float32(power) * np.float32(most)
    return Image.fromarray(np.uint8((a * (1 - inside) + deep * inside) * 255 + .5))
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
for n, s, h in (('on', 'switch-on', 96), ('off', 'switch-off', 96), ('knob', 'knob', 96), ('mark', 'mark', 48)): cut(n, 'Controls/' + s, h)
for n, s, h in (('logo', 'title', 160), ('win', 'victory', 900), ('lose', 'defeat', 900)): cut(n, 'Menu/' + s, h)
pictures = [(f't-{v}-{k}', f'{v}-{k}') for v, doors in (('entrance', ('single', 'multi')), ('modes', ('commander', 'overlord', 'campaign'))) for k in ('idle',) + doors]
pictures += [(f't-{k}-{"idle" if k == "empty" else k}', f'gate-{k}') for k in ('commander', 'overlord', 'campaign', 'empty')]
for name, slot in pictures:  # each twice: its lamps low, and high (-lit)
    for kind, end in (('low', ''), ('high', '-lit')):
        p = f'{src}/{name}-{kind}{os.environ.get("TAIL", "")}.png'
        if not os.path.exists(p): continue
        img = Image.open(p); view, door = slot.split('-'); left = 0
        if view != 'gate' and door != 'idle' and img.width > img.height * 2:  # only the open door and the wall beside it
            d = json.load(open(f'{src}/t-{view}.json'))[door]; left = round(max(0, d['left'] - .06) * img.width); img = img.crop((round(max(0, d['left'] - .06) * img.width), 0, round(min(1, d['right'] + .06) * img.width), img.height))
        elif door != 'idle' and view != 'gate': left = round(json.load(open(f'{src}/t-{view}-{door}.json'))[0] * 3440)  # rendered as that part
        img = dusk(img, left, view)
        save(finish(img), 'Menu/' + slot + end, 90); print(slot + end, img.size)
for v, door in (('entrance', 'single'), ('entrance', 'multi'), ('modes', 'commander'), ('modes', 'overlord'), ('modes', 'campaign')):  # behind the turning leaves
    half = [f'{src}/t-{v}-{door}-way-{k}{os.environ.get("TAIL", "")}.png' for k in ('low', 'high')]
    if all(map(os.path.exists, half)): a, b = (Image.open(p).convert('RGB') for p in half); save(finish(Image.blend(a, b, .62)), f'Menu/{v}-{door}-way', 90); print(v, door, 'way', a.size)
if os.path.exists(f'{src}/frame.png'): save(Image.open(f'{src}/frame.png').crop((1, 1, 1023, 1023)), 'Menu/frame')
