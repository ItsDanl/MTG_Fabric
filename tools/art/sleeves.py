"""The painted sleeves (Codex, December 2026) as the game reads them: 630 x 880 with a card's round corners.
python sleeves.py <folder with sleeve-*-final.png> <Resources folder>"""
import hashlib, os, sys
from PIL import Image, ImageDraw
src, res = sys.argv[1:3]; W, H, R = 630, 880, 35
os.makedirs(res + '/Sleeves', exist_ok=True); guid = lambda s: hashlib.md5(('mtgfabric ' + s).encode()).hexdigest()
mask = Image.new('L', (W * 4, H * 4)); ImageDraw.Draw(mask).rounded_rectangle((0, 0, W * 4 - 1, H * 4 - 1), R * 4, fill=255); mask = mask.resize((W, H), Image.BOX)
for n in ('default', 'tideweave', 'emberglass', 'moonveil'):
    im = Image.open(f'{src}/sleeve-{n}-final.png').convert('RGB').resize((W, H), Image.LANCZOS); im.putalpha(mask)
    p = f'{res}/Sleeves/{n}.bytes'; im.save(p, 'PNG', optimize=True); print(n, os.path.getsize(p) // 1024, 'KB')
    open(p + '.meta', 'w', newline='\n').write(f'fileFormatVersion: 2\nguid: {guid("Sleeves/" + n)}\nTextScriptImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
open(res + '/Sleeves.meta', 'w', newline='\n').write(f'fileFormatVersion: 2\nguid: {guid("Sleeves")}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
