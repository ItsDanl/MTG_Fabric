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
def cut(name, slot, height):
    p = f'{src}/{name}.png'
    if not os.path.exists(p): return
    a = Image.open(p).convert('RGBA'); a = a.crop(a.getchannel('A').point(lambda v: 255 if v > 24 else 0).getbbox())
    if a.height > height: a = a.resize((round(a.width * height / a.height), height), Image.LANCZOS)
    if name in ('stone', 'field', 'stoneb'): r, g, b, al = a.split(); a = Image.merge('RGBA', (r.point(lambda v: v * .90), g.point(lambda v: min(255, v * 1.06)), b.point(lambda v: min(255, v * 1.14)), al)) # the warm key light, taken back out
    if name in ('btn', 'on', 'off', 'knob', 'mark', 'ivory', 'ivoryb'): a = cool(a, name)
    if name == 'logo': # the bevel left needles on the T and the F
        for box in ((106, 0, 138, 20), (229, 0, 256, 20), (350, 0, 404, 20)): a.paste((0, 0, 0, 0), box)
    save(a, slot); print(slot, a.size)
for n, s, h in (('btn', 'main', 240), ('stone', 'quiet', 128), ('ivory', 'chosen', 128), ('field', 'field', 128), ('danger', 'danger', 128), ('stoneb', 'quiet-tall', 400), ('ivoryb', 'chosen-tall', 400),
                ('on', 'switch-on', 96), ('off', 'switch-off', 96), ('knob', 'knob', 96), ('mark', 'mark', 48)): cut(n, 'Controls/' + s, h)
for n, s, h in (('logo', 'title', 160), ('win', 'victory', 900), ('lose', 'defeat', 900)): cut(n, 'Menu/' + s, h)
for v in ('wide', 'std'):
    for k in ('idle', 'commander', 'overlord', 'campaign'):
        p = f'{src}/h-{v}-{k}.png'
        if os.path.exists(p): save(Image.open(p), f'Menu/hall-{v}-{k}', 90)
for k in ('commander', 'overlord', 'campaign', 'empty'):
    p = f'{src}/h-{k}-near.png'
    if os.path.exists(p): save(Image.open(p), f'Menu/gate-{k}', 90)
