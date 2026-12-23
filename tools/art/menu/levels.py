"""The gold signs on the difficulty choices, the green marble behind them, the owl badge and the Astral mat, from the painted pieces.

    python tools/art/menu/levels.py <folder with the painted pieces>        (needs pillow; writes into the game's Resources)

A sign carries its own shadow, so the game can lay one, two or three of them on the marble."""
import pathlib
import sys
from PIL import Image, ImageEnhance, ImageFilter

PIECES = pathlib.Path(sys.argv[1])
RES = pathlib.Path(__file__).resolve().parents[3] / 'unity/Assets/MTGFabric/Resources'


def sign(name, height=300, room=30):
    gold = Image.open(PIECES / f'emblem-{name}-colour.png').convert('RGBA')
    gold = gold.crop(gold.getchannel('A').point(lambda a: 255 if a > 40 else 0).getbbox())
    gold = gold.resize((round(gold.width * height / gold.height), height), Image.LANCZOS)
    out = Image.new('RGBA', (gold.width + 2 * room, height + 2 * room))
    for blur, drop, dark in ((11, 14, .75), (3, 5, .8)):  # a wide soft shadow and a tight one: it stands off the wall
        shade = Image.new('L', out.size)
        shade.paste(gold.getchannel('A'), (room + drop // 2, room + drop))
        shade = shade.filter(ImageFilter.GaussianBlur(blur)).point(lambda a: int(a * dark))
        out.alpha_composite(Image.merge('RGBA', [Image.new('L', out.size)] * 3 + [shade]))
    out.alpha_composite(ImageEnhance.Brightness(gold).enhance(1.08), (room, room))
    out.save(RES / f'Menu/sign-{name}.bytes', 'PNG', optimize=True)


for name in ('campaign', 'overlord'):
    sign(name)
marble = Image.open(PIECES / 'green-marble-colour.png').convert('RGB').resize((768, 768), Image.LANCZOS)
ImageEnhance.Brightness(marble).enhance(1.9).save(RES / 'Menu/green-marble.bytes', 'JPEG', quality=90)
owl = Image.open(PIECES / 'badge-owl.png').convert('RGBA')
owl.crop(owl.getchannel('A').getbbox()).resize((256, 256), Image.LANCZOS).save(RES / 'Profile/owl.bytes', 'PNG', optimize=True)
Image.open(PIECES / 'mat-astral.png').convert('RGB').save(RES / 'Mats/Astral.bytes', 'JPEG', quality=93)
