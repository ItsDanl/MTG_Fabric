"""The hall, built as one room: an ashlar wall with every door set into it, one light, one set of materials.
python temple.py <view> <lit> <scale> <samples>   view: entrance | modes | commander | overlord | campaign | empty   lit: idle or a door's name"""
import json, os, random, sys
view, lit, Q, smp = sys.argv[1], sys.argv[2], float(sys.argv[3]), int(sys.argv[4])
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from math import *
from lib import *
from bpy_extras.object_utils import world_to_camera_view as w2c

near = view not in ('entrance', 'modes')
RW, RH, UH, D = 3440, 1440, 5.9 if near else 7.3, 15.0
UW = UH * RW / RH; zc = 2.30 if near else 2.72
s = reset(int(RW * Q), int(RH * Q), smp, cam=(0, -D, 1.75), look=(0, 0, 1.75), lens=36 * D / UW, env=.05, exp=.35)
s.camera.data.shift_y = (zc - 1.75) / UW
if near: s.camera.data.shift_x = .5 - 610 / 2580
s.render.film_transparent = False

m = M()
m['wall'] = mat('wall', (.030, .037, .033), (.066, .076, .068), .9, .62, bump=.30, bscale=9, vein=(.085, .098, .085))
m['bone'] = mat('bone', (.52, .44, .34), (.70, .62, .50), 1.6, .48, bump=.14, bscale=14, vein=(.36, .28, .19))
m['door'] = mat('door', (.010, .022, .017), (.022, .044, .034), 1.6, .30, bump=.10, bscale=9, vein=(.05, .085, .065), coat=.35)
m['back'] = mat('back', (.006, .011, .009), (.012, .021, .017), 2, .45, bump=.12, bscale=12)
m['gold'] = mat('gold', (.61, .385, .15), (.67, .43, .175), 2, .27, metal=1, bump=.03, bscale=24)
m['letter'] = mat('letter', (.86, .70, .44), (.95, .80, .54), 5, .38, metal=.35, bump=.03, emit=((1, .74, .40), .22))
m['bronze'] = mat('bronze', (.13, .08, .04), (.33, .21, .105), 4, .40, metal=1, bump=.16, bscale=18)
for k, spread in (('gold', .035), ('bronze', .06), ('letter', .03)):  # polished: no blotches
    for n in m[k].node_tree.nodes:
        if n.type == 'MAP_RANGE': q = (n.inputs['To Min'].default_value + n.inputs['To Max'].default_value) / 2; n.inputs['To Min'].default_value, n.inputs['To Max'].default_value = q - spread, q + spread
for k in ('wall', 'bone', 'door', 'back'):  # one stone runs on through every block it was cut from
    nt = m[k].node_tree; tc = next(n for n in nt.nodes if n.type == 'TEX_COORD'); geo = nt.nodes.new('ShaderNodeNewGeometry')
    for l in list(nt.links):
        if l.from_node == tc: to = l.to_socket; nt.links.remove(l); nt.links.new(geo.outputs['Position'], to)
nt = m['wall'].node_tree; b = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'); old = b.inputs['Base Color'].links[0].from_socket
info = nt.nodes.new('ShaderNodeObjectInfo'); hsv = nt.nodes.new('ShaderNodeHueSaturation'); mr = nt.nodes.new('ShaderNodeMapRange')
mr.inputs['To Min'].default_value = .78; mr.inputs['To Max'].default_value = 1.16
nt.links.new(info.outputs['Random'], mr.inputs[0]); nt.links.new(mr.outputs[0], hsv.inputs['Value']); nt.links.new(old, hsv.inputs['Color']); nt.links.new(hsv.outputs[0], b.inputs['Base Color'])

def emission(name, col, power, image=None):
    e = bpy.data.materials.new(name); e.use_nodes = True; N = e.node_tree.nodes; N.clear()
    n = N.new('ShaderNodeEmission'); o = N.new('ShaderNodeOutputMaterial'); n.inputs[0].default_value = (*col, 1); n.inputs[1].default_value = power
    if image: t = N.new('ShaderNodeTexImage'); t.image = image; e.node_tree.links.new(t.outputs[0], n.inputs[0])
    e.node_tree.links.new(n.outputs[0], o.inputs[0]); return e

def box(x0, x1, z0, z1, y0, y1, mm, bev=.014, seg=2):
    v = [(x, y, z) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
    c = ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2); v = [tuple(a - b for a, b in zip(p, c)) for p in v]
    o = mesh('b', v, [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)], mm, bev=bev, seg=seg); o.location = c; return o

def ring(cx, cz, r0, r1, y0, y1, mm, a0=0, a1=pi, bev=.016, n=64):
    full = abs(a1 - a0) > 6.2
    A = [a0 + (a1 - a0) * i / n for i in range(n + (0 if full else 1))]
    if full:
        o = prism([(cx + r1 * cos(a), cz + r1 * sin(a)) for a in A], y0, y1, mm, holes=[[(cx + r0 * cos(a), cz + r0 * sin(a)) for a in A][::-1]], bev=bev); return o
    return prism([(cx + r1 * cos(a), cz + r1 * sin(a)) for a in A] + [(cx + r0 * cos(a), cz + r0 * sin(a)) for a in A[::-1]], y0, y1, mm, bev=bev)

def lathe(prof, x, y, z, mm, n=64, flat=1):
    v = [(r * cos(2 * pi * i / n), r * flat * sin(2 * pi * i / n), h) for r, h in prof for i in range(n)]
    f = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(len(prof) - 1) for i in range(n)]
    o = mesh('l', v, f, mm, smooth=True); o.location = (x, y, z); return o

# ---- emblems: gold relief on the same rayed ground, all the same size ----
def rays(cx, z, R):
    for i in range(1, 24):
        a = pi * i / 24; L = .93 if i % 2 else .80
        p = lambda r, w: (cx + r * cos(a) - w * sin(a), z + r * sin(a) + w * cos(a))
        prism([p(R * .30, -.004), p(R * L, -.011), p(R * (L + .035), 0), p(R * L, .011), p(R * .30, .004)], -.022, .03, m['bronze'], bev=.003)

def person(cx, z, y, h, mm):
    """A player: head and shoulders, the sign everyone knows, as a thick polished relief."""
    n = 40; a, b = .50 * h, .47 * h
    prism([(cx - a, z), (cx + a, z)] + [(cx + a * cos(pi * i / n) * (1 - .10 * sin(pi * i / n) ** 4), z + .05 * h + b * sin(pi * i / n) ** .72) for i in range(n + 1)], y - .11 * h, .02, mm, bev=.045 * h, seg=6)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=64, ring_count=40, radius=.225 * h, location=(cx, y - .06 * h, z + .80 * h)); o = bpy.context.object; o.scale = (1, .62, 1.08); add(o, mm, smooth=True)

def emblem(kind, cx, z, R):
    rays(cx, z, R)
    y = -.06
    if kind == 'single': person(cx, z + .02, y - .05, R * .86, m['gold'])
    elif kind == 'multi':
        for g in (-1, 1): person(cx + g * R * .47, z + .02, y + .02, R * .66, m['bronze'])
        person(cx, z + .02, y - .12, R * .80, m['gold'])
    elif kind == 'commander':
        w = R * .52; z0 = z + R * .20
        box(cx - w, cx + w, z0, z0 + R * .13, y - .05, .02, m['gold'], bev=.012)
        for zz in (0, .13): tube([(cx - w - .012, y - .055, z0 + R * zz), (cx + w + .012, y - .055, z0 + R * zz)], .016, m['gold'], bez=False)
        top = z0 + R * .13; pts = [(-w, 0), (-w * 1.18, R * .40), (-w * .60, R * .17), (-w * .52, R * .50), (-w * .22, R * .19), (0, R * .62), (w * .22, R * .19), (w * .52, R * .50), (w * .60, R * .17), (w * 1.18, R * .40), (w, 0)]
        prism([(cx + a, top + b) for a, b in pts], y - .035, .02, m['gold'], bev=.014)
        for a, b in pts[1::2]:
            bpy.ops.mesh.primitive_uv_sphere_add(radius=R * .048, location=(cx + a, y - .03, top + b + R * .02)); add(bpy.context.object, m['gold'], smooth=True)
        for g in (-.62, -.31, 0, .31, .62): o = crystal(0, 0, 0, R * .045, R * .10, m['gem'], n=4); o.location = (cx + g * w, y - .06, z0 + R * .065)
    elif kind == 'overlord':
        # the boss: a horned mask with narrow eyes
        zz = z + R * .40; k = R * .44
        face = [(0, -.86), (.20, -.62), (.40, -.18), (.52, .22), (.50, .46), (.30, .58), (0, .50)]
        prism([(cx + a * k, zz + b * k) for a, b in face] + [(cx - a * k, zz + b * k) for a, b in face[-2:0:-1]], y - .07, .02, m['gold'], bev=.022)
        for g in (-1, 1):
            prism([(cx + g * a * k, zz + b * k) for a, b in ((.09, .06), (.40, .24), (.37, .10), (.17, -.04))][::g], y - .085, y - .06, m['black'], bev=.002)
            for i in range(3):  # horns close to the head, rising like a crown
                a0, out, up = ((.30, .34, 1.02), (.46, .52, .74), (.50, .46, .36))[i]; b0 = (.50, .30, .02)[i]
                P = [(cx + g * k * (a0 + out * sin(t * pi * .72)), y - .03 - .012 * i, zz + k * (b0 + up * t)) for t in [q / 9 for q in range(10)]]
                tube(P, [k * (.12 - .015 * i) * (1 - q / 9) ** .7 + .004 for q in range(10)], m['gold'])
        tube([(cx, y - .075, zz - .55 * k), (cx, y - .085, zz + .40 * k)], .012, m['bronze'], bez=False)
    else:
        # the way ahead: a compass star
        zz = z + R * .47; k = R * .40
        ring(cx, zz, k * .80, k * .90, y - .01, .02, m['gold'], 0, 2 * pi, bev=.01)
        for j in range(9):
            a = pi / 2 + j * pi / 4; L = k * (1.12 if j % 2 == 0 else .66); w = k * .17
            tip = Vector((cx + L * cos(a), y - .02, zz + L * sin(a))); mid = Vector((cx, y - .13, zz))
            for g in (-1, 1):
                e = Vector((cx + w * cos(a + g * pi / 4) * 1.3, y - .03, zz + w * sin(a + g * pi / 4) * 1.3))
                back = Vector((cx, .02, zz)); mesh('st', [tuple(mid), tuple(e), tuple(tip), (tip.x, .02, tip.z), (e.x, .02, e.z)], [(0, 1, 2), (1, 4, 3, 2)], m['gold'] if (g > 0) else m['bronze'])

# ---- a door: opening (half width w, height h), lintel with its name, round field above with its emblem ----
def door(kind, name, cx, w, h, lintel, opened):
    R = w + .02; z1 = h + lintel; J = .20 * w / 1.2 + .05  # the jamb
    ring(cx, z1, R, R + .10, -.10, .3, m['bone'])
    ring(cx, z1, R + .09, R + J + .10, -.17, .3, m['bone'])
    ring(cx, z1, R + .115, R + .14, -.185, -.1, m['bronze'], bev=.005)
    key = R + J + .10; prism([(cx - .10, z1 + R - .03), (cx + .10, z1 + R - .03), (cx + .145, z1 + key + .06), (cx - .145, z1 + key + .06)], -.24, .1, m['bone'], bev=.02)
    prism([(cx - R, z1), (cx + R, z1)] + [(cx + R * cos(pi * i / 48), z1 + R * sin(pi * i / 48)) for i in range(1, 48)], .02, .3, m['back'])
    # the lintel carries the name
    out = R + J + .06
    box(cx - out - .06, cx + out + .06, z1 - .06, z1 + .03, -.30, .3, m['bone'], bev=.02)
    box(cx - out, cx + out, h + .02, z1 - .05, -.20, .3, m['bone'], bev=.016)
    box(cx - out - .04, cx + out + .04, h - .03, h + .03, -.25, .3, m['bone'], bev=.018)
    box(cx - out + .10, cx + out - .10, h + .075, z1 - .10, -.206, -.1, m['back'], bev=.008)
    room = 2 * (out - .25); size = (lintel - .20) * 1.15
    o = text(name, size, cx, -.208, 0, m['letter'], ext=.012, bev=.004, sp=1.06); bpy.context.view_layer.update()
    if o.dimensions.x: # every name of a view is cut at the size the longest one allows
        big = text(max((NAMES[d[0]] for d in doors), key=len), size, 0, 9, 0, m['letter'], sp=1.06); bpy.context.view_layer.update()
        size = o.data.size = size * min(1, room / big.dimensions.x); bpy.data.objects.remove(big)
    o.location.z = (h + z1) / 2 - .012 - size * .335
    for g in (-1, 1):
        x = cx + g * (R + J / 2 + .02); hw = J / 2 + .035
        lo, hi = x - hw, x + hw
        box(lo, hi, .30, h - .28, -.13, .3, m['bone'])
        for k in (-1, 0, 1): box(x + k * hw * .55 - .022, x + k * hw * .55 + .022, .42, h - .40, -.165, 0, m['bone'], bev=.018)
        box(lo - .06, hi + .06, 0, .16, -.25, .3, m['bone'], bev=.02); box(lo - .03, hi + .03, .16, .30, -.20, .3, m['bone'], bev=.03)
        box(lo - .025, hi + .025, h - .28, h - .20, -.19, .3, m['bone'], bev=.02); box(lo - .05, hi + .05, h - .20, h - .03, -.225, .3, m['bone'], bev=.02)
    box(cx - out - .25, cx + out + .25, -.10, 0, -.62, .3, m['bone'], bev=.02)
    box(cx - out - .45, cx + out + .45, -.20, -.10, -.95, .3, m['bone'], bev=.02)
    emblem(kind, cx, z1 + .03, R)
    # two leaves in bronze frames, each on its own hinge
    for g in (-1, 1):
        old = set(s.collection.objects); hinge = bpy.data.objects.new('hinge', None); s.collection.objects.link(hinge); hinge.location = (cx + g * w, .10, 0)
        X = lambda a: -g * a
        def b2(a0, a1, z0, z1_, y0, y1, mm, bev=.01): return box(min(X(a0), X(a1)), max(X(a0), X(a1)), z0, z1_, y0, y1, mm, bev=bev)
        b2(.0, w - .006, .012, h - .02, 0, .10, m['door'])
        e = .075
        for q in ((.02, w - .02, .03, .03 + e), (.02, w - .02, h - .04 - e, h - .04)): b2(*q, -.03, .02, m['bronze'])
        for q in ((.02, .02 + e), (w - .02 - e, w - .02)): b2(*q, .03, h - .04, -.03, .02, m['bronze'])
        for z0, z2 in ((.24, h * .40), (h * .40 + .13, h - .25)):
            i0, i1 = .02 + e + .09, w - .02 - e - .09
            tube([(X(i0), -.012, z0), (X(i1), -.012, z0), (X(i1), -.012, z2), (X(i0), -.012, z2)], .013, m['gold'], cyc=True, bez=False)
            b2(i0 + .05, i1 - .05, z0 + .05, z2 - .05, -.045, .02, m['door'], bev=.028)
        for z in [h * .40 + .065]:
            for j in range(5): 
                bpy.ops.mesh.primitive_uv_sphere_add(radius=.018, location=(X(.12 + j * (w - .24) / 4), -.035, z)); add(bpy.context.object, m['gold'], smooth=True)
        hx, hz = X(w - .02 - e - .07), h * .43
        lathe([(0, -.05), (.05, -.05), (.075, -.02), (.075, 0)], 0, 0, 0, m['gold']); o = s.collection.objects[-1]; o.rotation_euler = (-pi / 2, 0, 0); o.location = (hx, -.03, hz)
        o = tube([(.092 * cos(i / 32 * 2 * pi), 0, .092 * sin(i / 32 * 2 * pi)) for i in range(32)], .019, m['gold'], cyc=True); o.location = (hx, -.085, hz - .10)
        for o in set(s.collection.objects) - old - {hinge}:
            if o.parent is None: o.parent = hinge
        if opened: hinge.rotation_euler = (0, 0, -g * radians(-34))
    if opened:
        # beyond it the light is already on
        q = 128; yy, xx = np.mgrid[:q, :q].astype(np.float32) / q; t = np.clip(1.25 - np.hypot((xx - .5) * 1.5, yy * 1.0 - .28) * 1.5, 0, 1)[..., None] ** 1.6
        a = np.concatenate([np.float32([1.1, .33, .05]) * (1 - t) + np.float32([4.4, 1.9, .42]) * t, np.ones((q, q, 1))], -1).astype(np.float32)
        im = bpy.data.images.new('glow', q, q, float_buffer=True); im.pixels.foreach_set(a.ravel()); im.pack()
        o = mesh('beyond', [(cx - w * 1.1, 1.6, 0), (cx + w * 1.1, 1.6, 0), (cx + w * 1.1, 1.6, h + .1), (cx - w * 1.1, 1.6, h + .1)], [(0, 1, 2, 3)], emission('beyond', (1, 1, 1), 1, im)); uv = o.data.uv_layers.new()
        for i, c in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))): uv.data[i].uv = c
        box(cx - w, cx + w, -.1, 0, .2, 1.7, m['bone'], bev=0)
        area((cx, 1.2, h * .55), (cx, -3, .2), 1.1, 700, (1, .66, .34))
        area((cx + .9, -2.6, h + 2.2), (cx, 0, h), .9, 60, (1, .82, .58))

def sky():
    """The eclipse: a black disc, a thin burning edge and long uneven streamers over a dusk sky."""
    n = 1600; y, x = np.mgrid[:n, :n].astype(np.float32); x = (x - n / 2) / (n / 2); y = (y - n / 2) / (n / 2); r = np.hypot(x, y); t = np.arctan2(y, x); R = .42
    rng = np.random.default_rng(5); st = np.zeros_like(r)
    for k in range(1, 40): st += rng.normal() / k ** .55 * np.cos(k * t + rng.uniform(0, 6.28) + 1.3 * r * rng.normal())
    st = 1 / (1 + np.exp(-st * 1.1)); d = np.clip(r - R, 0, 9)
    c = np.exp(-d / .014) * 5 + np.exp(-d / (.05 + .16 * st)) * .95 * (.15 + st) + np.exp(-d / .30) * .10
    col = np.stack([.012 + c * 1.0, .026 + c * .62, .024 + c * .30], -1); col[r < R] = (.002, .003, .003)
    im = bpy.data.images.new('eclipse', n, n, float_buffer=True); im.pixels.foreach_set(np.concatenate([col, np.ones((n, n, 1))], -1).astype(np.float32).ravel()); im.pack(); return im

def window(cx, cz, R):
    sx, sz, q = cx * (1 + .9 / D), 1.75 + (cz - 1.75) * (1 + .9 / D), R * 1.3  # centred as the camera sees it
    o = mesh('sky', [(sx - q, .9, sz - q), (sx + q, .9, sz - q), (sx + q, .9, sz + q), (sx - q, .9, sz + q)], [(0, 1, 2, 3)], emission('sky', (1, 1, 1), 1.5, sky()))
    uv = o.data.uv_layers.new()
    for i, c in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))): uv.data[i].uv = c
    ring(cx, cz, R, R + .10, -.08, .5, m['bone'], 0, 2 * pi); ring(cx, cz, R + .09, R + .30, -.16, .3, m['bone'], 0, 2 * pi); ring(cx, cz, R + .115, R + .14, -.175, -.1, m['bronze'], 0, 2 * pi, bev=.005)
    for i in range(16):
        a = 2 * pi * (i + .5) / 16; bpy.ops.mesh.primitive_uv_sphere_add(radius=.026, location=(cx + (R + .215) * cos(a), -.165, cz + (R + .215) * sin(a))); add(bpy.context.object, m['gold'], smooth=True)
    area((cx, .7, cz), (cx, -5, -1), R * 1.5, 160, (1, .80, .52))

NAMES = dict(single='SINGLEPLAYER', multi='MULTIPLAYER', commander='COMMANDER', overlord='OVERLORD', campaign='CAMPAIGN')
if view == 'entrance': doors = [('single', -2.95, 1.14, 2.85, .62), ('multi', 2.95, 1.14, 2.85, .62)]; win = (0, 3.75, .92)
elif view == 'modes': doors = [(k, x, 1.0, 2.75, .50) for k, x in (('commander', -3.3), ('overlord', 0), ('campaign', 3.3))]; win = None
elif view == 'empty': doors = []; win = (8.2, 3.6, 1.3)
else: doors = [(view, 0, 1.0, 2.75, .50)]; win = (8.2, 3.6, 1.3)

# the wall: courses of blocks, left out where a door or the window goes
random.seed(3); H = .56; z = -.28; row = 0
def free(x0, x1, z0, z1):
    for k, cx, w, h, l in doors:
        if x1 > cx - w - .1 and x0 < cx + w + .1:
            if z0 < h + l + .02: return False
            if hypot(max(0, abs((x0 + x1) / 2 - cx) - (x1 - x0) / 2), z0 - h - l) < w + .1: return False
    if win and hypot(max(0, abs((x0 + x1) / 2 - win[0]) - (x1 - x0) / 2), max(0, abs((z0 + z1) / 2 - win[1]) - (z1 - z0) / 2)) < win[2] + .08: return False
    return True
while z < 7.6:
    x = -14 - (row % 2) * .6
    while x < 24:
        L = random.uniform(1.05, 1.45)
        if free(x, x + L, z, z + H): box(x + .006, x + L - .006, z + .006, z + H - .006, random.uniform(-.012, .012), .3, m['wall'], bev=.018)
        else:
            v, f = [], []  # cut around the opening, still one block
            for i in range(20):
                for j in range(8):
                    a, c = x + .006 + (L - .012) * i / 20, z + .006 + (H - .012) * j / 8; a2, c2 = a + (L - .012) / 20, c + (H - .012) / 8
                    if not free(a, a2, c, c2): continue
                    n = len(v); v += [(p, q, r) for p in (a, a2) for q in (0, .3) for r in (c, c2)]
                    f += [tuple(n + t for t in q) for q in ((0, 4, 5, 1), (0, 1, 3, 2), (4, 6, 7, 5), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3))]
            if v: mesh('cut', v, f, m['wall'])
        x += L
    z += H; row += 1
edge = -14  # the dado stops at every door
for a, b in [(cx - w - .16, cx + w + .16) for k, cx, w, h, l in doors] + [(24, 24)]:
    box(edge, a, -.25, .42, -.09, .1, m['bone'], bev=.02); box(edge, a, .42, .50, -.13, .1, m['bone'], bev=.025); edge = b
mesh('dark', [(-14, 2.2, -1), (24, 2.2, -1), (24, 2.2, 9), (-14, 2.2, 9)], [(0, 1, 2, 3)], m['black'])
# pilasters between the bays carry the cornice
P = dict(entrance=(-7.6, -5.25, 5.25, 7.6), modes=(-7.5, -5.1, -1.65, 1.65, 5.1, 7.5)).get(view, (-2.1, 2.1, 5.2, 11.2))
top = 5.25 if not near else 5.0
for x in P:
    box(x - .20, x + .20, .5, top, -.20, .1, m['bone'], bev=.02)
    for k in (-1, 0, 1): box(x + k * .11 - .035, x + k * .11 + .035, .75, top - .3, -.235, 0, m['bone'], bev=.028)
    box(x - .27, x + .27, -.25, .5, -.28, .1, m['bone'], bev=.025); box(x - .27, x + .27, top - .2, top, -.28, .1, m['bone'], bev=.03)
for z0, z2, y in ((0, .22, -.24), (.22, .34, -.31), (.34, .44, -.40), (.44, .60, -.34)): box(-14, 24, top + z0, top + z2, y, .1, m['bone'], bev=.022)
tube([(-14, -.25, top + .11), (24, -.25, top + .11)], .014, m['bronze'], bez=False)
for z in door and doors: door(z[0], NAMES[z[0]], *z[1:], lit == z[0])
if view == 'modes': box(-5.05, 5.05, -.20, -.10, -.95, .3, m['bone'], bev=.02)  # one step in front of all three
if win: window(*win)
fl = mat('floor', (.006, .011, .009), (.016, .026, .022), .45, .15, bump=.015, bscale=5, vein=(.09, .115, .10), coat=.3)
for i in range(-9, 16):  # big polished flags
    for j in range(9): box(i * 1.6 + .004, i * 1.6 + 1.596, -.3, -.2 + 0, -14 + j * 1.6 + 1.0, -14 + j * 1.6 + 2.592, fl, bev=.006)

area((-7, -9, 9.5), (0, 0, 2.2), 1.6, 260, (1, .90, .76)); area((9, -11, 4), (0, 0, 2), 6, 110, (.66, .84, 1))
for k, cx, w, h, l in doors:  # a pool of light on every door, from above and a little to the left
    area((cx - 1.5, -4.2, h + 3.6), (cx, 0, h * .62), .7, 185 if view != 'modes' else 135, (1, .85, .65)).data.spread = radians(62)
bpy.context.view_layer.update()
def at(x, z): v = w2c(s, s.camera, Vector((x, -.05, z))); return round(v.x, 4), round(v.y, 4)
place = {}
for k, cx, w, h, l in doors:
    a = w2c(s, s.camera, Vector((cx - w, .1, 0))); b = w2c(s, s.camera, Vector((cx + w, .1, h)))
    place[k] = dict(open=(round(a.x, 4), round(a.y, 4), round(b.x, 4), round(b.y, 4)), left=at(cx - w - .5, 0)[0], right=at(cx + w + .5, 0)[0], bottom=at(cx, -.2)[1], top=at(cx, h + l + w + .45)[1])
json.dump(place, open(f'{ART}/r/t-{view}.json', 'w')); print(place)
if not near and lit != "idle" and not os.environ.get("CROP"):
    p = place[lit]; r = s.render; r.use_border = r.use_crop_to_border = True; r.border_min_x = max(0, p['left'] - .06); r.border_max_x = min(1, p['right'] + .06); r.border_min_y = 0; r.border_max_y = 1
    json.dump([r.border_min_x, r.border_max_x], open(f'{ART}/r/t-{view}-{lit}.json', 'w'))
c = os.environ.get("CROP")  # a test of one part: x0,y0,x1,y1
if c: r = s.render; r.use_border = r.use_crop_to_border = True; r.border_min_x, r.border_min_y, r.border_max_x, r.border_max_y = map(float, c.split(","))
shot(f'{ART}/r/t-{view}-{lit}' + ('' if Q > .5 else '-s') + '.png')
