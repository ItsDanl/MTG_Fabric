"""The woven banner on the menu's left side: what it is made of and its shape, without any light (the game lights it and lets
it sway, UI/WovenBanner.cs).   python banner.py <Resources folder> [text]   writes Menu/banner*, "text" only the words
Lengths are units of 100 points of the game's 1080 high screen; the cloth is 2.74 wide and 9.4 long with its fringe."""
import math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
HERE = os.path.dirname(os.path.abspath(__file__)); RES = sys.argv[1]; FONT = os.path.join(RES, 'Fonts/Almendra-Bold.ttf')
PU, OVER = 280, 2                      # points per unit of the finished picture; drawn this many times larger
K = PU * OVER; WIDE, LONG, POINT, FRINGE = 2.74, 9.4, .72, .30
rng = np.random.default_rng(2)
def write(slot, stuff, form):
    for a, end, q in ((stuff, '', 91), (form, '-form', 94)):
        img = Image.fromarray(np.uint8(np.clip(a, 0, 1) * 255 + .5)); img = img.resize((img.width // OVER, img.height // OVER), Image.BOX)
        path = f'{RES}/Menu/{slot}{end}.bytes'; img.save(path, 'JPEG', quality=q, subsampling=0); print(slot + end, img.size, os.path.getsize(path))
def soft(a, r): return np.asarray(Image.fromarray(np.uint8(np.clip(a, 0, 1) * 255)).filter(ImageFilter.GaussianBlur(r)), np.float32) / 255
def cloth(H, W):
    """The ground: green silk with a woven pattern so faint that you only see it when the light moves over it."""
    y, x = np.mgrid[:H, :W].astype(np.float32); t = K / 100
    warp = np.asarray(Image.fromarray(np.uint8(rng.random((H // 40 + 2, W // 6 + 2)) * 255)).resize((W, H), Image.BICUBIC), np.float32) / 255
    weave = .5 + .25 * np.sin(x * 2 * np.pi / (1.5 * t)) * np.sign(np.sin(y * np.pi / (1.5 * t))) + .25 * np.sin(y * 2 * np.pi / (1.5 * t))
    satin = .5 + .5 * np.sin((x + y * .9) * 2 * np.pi / (1.9 * t))
    leaf = Image.open(f'{HERE}/pieces/door-upper-height.png').convert('L'); leaf = leaf.crop([round(v) for v in (leaf.width * .10, leaf.height * .05, leaf.width * .90, leaf.height * .95)]); w = round(.94 * K); leaf = leaf.resize((w, round(leaf.height * w / leaf.width)), Image.LANCZOS)
    a = np.asarray(leaf, np.float32) / 255; a = np.concatenate([a, a[:, ::-1]], 1); a = np.concatenate([a, np.roll(a, w, 1)], 0)   # the doors' own vines, woven in
    ox = (W - 2 * w) // 2; fig = np.clip((a[np.mod(np.arange(H), a.shape[0])][:, np.mod(np.arange(W) - ox, a.shape[1])] - .42) * 5, 0, 1)
    return weave, satin, warp, fig
def threads(H, W, gold, ivory, high=.80):
    """Colours and heights: silk ground, gold thread that lies on it, ivory thread."""
    weave, satin, warp, fig = cloth(H, W); g, v = gold[..., None], ivory[..., None]
    base = np.float32([.008, .056, .032]) * (.78 + .30 * warp + .16 * weave)[..., None] * (1 + .38 * fig)[..., None]
    col = base * (1 - g) + np.float32([.90, .56, .20]) * (.74 + .26 * satin)[..., None] * g; col = col * (1 - v) + np.float32([.93, .87, .74]) * (.76 + .24 * satin)[..., None] * v
    th = np.maximum(gold, ivory); near = soft(th, K * .016)
    col *= (1 - .55 * np.clip(near - th, 0, 1))[..., None]                    # where the raised thread meets the cloth, little light gets in
    height = .016 * weave * (1 - th) + .05 * fig * (1 - th) + near * high + th * .045 * satin
    return col, height
def shape(height, mask, strength, flat=False):
    """Which way every spot faces, from the heights; full green where there is no cloth.
    flat: no thread is so high that it throws a shadow on its neighbour (small words stay whole)."""
    dy, dx = np.gradient(height); k = strength * K / 100
    n = np.stack([-dx * k, dy * k, np.ones_like(dx)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return np.stack([n[..., 0] * .5 + .5, np.where(mask > .5, .40 - (0 if flat else height * .012), 1), n[..., 1] * .5 + .5], -1)
srgb = lambda a: np.clip(a, 0, 1) ** (1 / 2.2)
def sheet(w, h): i = Image.new('L', (round(w * K), round(h * K))); return i, ImageDraw.Draw(i)
def array(i): return np.asarray(i, np.float32) / 255
def cap(f): return -f.getbbox('F', anchor='ls')[1]
F1000 = ImageFont.truetype(FONT, 1000)
def sized(height): return ImageFont.truetype(FONT, int(height * K / cap(F1000) * 1000))

def words():
    for t in ('Play', 'Decks', 'Settings'):
        f = sized(.290); x0, y0, x1, y1 = f.getbbox(t, anchor='ls'); w, h = 2.1, .72
        i, d = sheet(w, h); d.text((i.width / 2 - (x0 + x1) / 2, .50 * K), t, font=f, fill=255, anchor='ls'); a = array(i)
        col, height = threads(i.height, i.width, np.zeros_like(a), a, .45); out = np.maximum(soft(a, K * .010) * 3, 0) > .35
        write('banner-' + t.lower(), srgb(col), shape(height, out, 9, True)) # low threads: a small word has no room for dark flanks
    i, d = sheet(.36, .72); c = (.18 * K, .36 * K); d.polygon([(c[0], c[1] - .15 * K), (c[0] + .09 * K, c[1]), (c[0], c[1] + .15 * K), (c[0] - .09 * K, c[1])], fill=255); a = array(i)
    col, height = threads(i.height, i.width, a, np.zeros_like(a)); write('banner-mark', srgb(col), shape(height, soft(a, K * .010) > .12, 9))

def banner():
    G, d = sheet(WIDE, LONG); I, e = sheet(WIDE, LONG); W, H = G.size; u = lambda v: v * K; C = WIDE / 2; end = LONG - FRINGE
    hem = lambda x: end - POINT * abs(2 * x / WIDE - 1)                       # the cloth ends in a point
    for a, w in ((.105, .034), (.170, .012)):
        for s in (-1, 1): d.line([(u(C + s * (C - a)), 0), (u(C + s * (C - a)), u(hem(a) - .10))], fill=255, width=round(u(w)))
    for lift, w in ((.06, .034), (.125, .012)): d.line([(u(0), u(hem(0) - lift)), (u(C), u(end - lift)), (u(WIDE), u(hem(WIDE) - lift))], fill=255, width=round(u(w)), joint='curve')
    for k in range(43):                                                       # diamonds down both borders
        y = .12 + k * .216
        for s in (-1, 1):
            x = C + s * (C - .245)
            if y < hem(x) - .22: d.polygon([(u(x), u(y - .068)), (u(x + .040), u(y)), (u(x), u(y + .068)), (u(x - .040), u(y))], fill=255)
    cy, R = .98, .35                                                          # the eclipse and its crystal
    d.ellipse([u(C - R), u(cy - R), u(C + R), u(cy + R)], outline=255, width=round(u(.052))); r = R - .085; d.ellipse([u(C - r), u(cy - r), u(C + r), u(cy + r)], outline=255, width=round(u(.012)))
    for i in range(32):
        a = i / 32 * 2 * math.pi; L = .23 if i % 4 == 0 else .115; p = lambda q, t: (u(C + q * math.cos(a + t)), u(cy + q * math.sin(a + t))); d.polygon([p(R + .03, -.05), p(R + .03 + L, 0), p(R + .03, .05)], fill=255)
    e.polygon([(u(C), u(cy - .38)), (u(C + .085), u(cy - .03)), (u(C), u(cy + .38)), (u(C - .085), u(cy - .03))], fill=255)
    def name(t, y, h, big=None, room=1.94, gap=.012):
        s = 1
        while True:
            a, b = sized(h * s), sized((big or h) * s); x, put = 0, []
            for n, ch in enumerate(t):
                f = b if big and n in (0, len(t) - 1) else a; q = f.getbbox(ch, anchor='ls'); put.append((ch, f, x - q[0], f is b and big)); x += q[2] - q[0] + u(gap)
            if x - u(gap) <= u(room): break
            s *= .985
        for ch, f, q, tall in put: d.text((u(C) - (x - u(gap)) / 2 + q, u(y) + (u((big - h) * s * .42) if tall else 0)), ch, font=f, fill=255, anchor='ls')
    name('MTG', 2.12, .40, gap=.055); name('FABRIC', 2.72, .43, .60)
    def rule(y):
        d.line([(u(.42), u(y)), (u(WIDE - .42), u(y))], fill=255, width=round(u(.016))); d.polygon([(u(C - .14), u(y)), (u(C), u(y - .055)), (u(C + .14), u(y)), (u(C), u(y + .055))], fill=255)
    rule(3.16); rule(5.66)
    gold, ivory = array(G), array(I); y, x = np.mgrid[:H, :W].astype(np.float32); y /= K; x /= K
    edge = end - POINT * np.abs(2 * x / WIDE - 1); inside = y < edge
    gold = gold * inside; ivory = ivory * inside
    strand = np.floor(x / WIDE * 58); mid = np.abs(x / WIDE * 58 % 1 - .5) * 2      # the fringe: twisted gold cords
    length = FRINGE * (.80 + .20 * np.sin(strand * 12.9898) ** 2); below = (y - edge) / length; cord = (below >= 0) & (below < 1) & (mid < .88 - .35 * np.clip(below - .7, 0, 1))
    col, height = threads(H, W, np.maximum(gold, cord * 1.), ivory); round_ = np.sqrt(np.clip(1 - mid ** 2, 0, 1)); twist = .5 + .5 * np.sin((y * 26 + mid * .6) * 2 * np.pi)
    col = np.where(cord[..., None], np.float32([.80, .49, .17]) * (.35 + .65 * round_ * (.7 + .3 * twist))[..., None], col); height = np.where(cord, round_ * .45 + twist * .06, height)
    write('banner', srgb(col), shape(height, inside | cord, 9))
words()
if 'text' not in sys.argv: banner()
