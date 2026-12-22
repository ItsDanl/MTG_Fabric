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
s = reset(int(RW * Q), int(RH * Q), smp, cam=(0, -D, 1.75), look=(0, 0, 1.75), lens=36 * D / UW, env=.03, exp=.35)
s.camera.data.shift_y = (zc - 1.75) / UW
if near: s.camera.data.shift_x = .5 - 610 / 2580
s.render.film_transparent = False

m = M()
m['wall'] = mat('wall', (.030, .037, .033), (.066, .076, .068), .9, .62, bump=.30, bscale=9, vein=(.085, .098, .085))
m['bone'] = mat('bone', (.52, .44, .34), (.70, .62, .50), 1.6, .48, bump=.14, bscale=14, vein=(.36, .28, .19))
m['door'] = mat('door', (.007, .030, .019), (.014, .056, .036), 1.6, .42, bump=.08, bscale=9, vein=(.045, .105, .075))
next(n for n in m['door'].node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Specular IOR Level'].default_value = .18  # stays green when it stands open and is seen from the side
m['back'] = mat('back', (.006, .011, .009), (.012, .021, .017), 2, .45, bump=.12, bscale=12)
m['gold'] = mat('gold', (.61, .385, .15), (.67, .43, .175), 2, .27, metal=1, bump=.03, bscale=24)
m['star'] = mat('star', (.92, .62, .26), (.96, .67, .30), 2, .34, metal=.85, bump=.03, bscale=24)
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

for k, size in (('wall', .45), ('bone', .42), ('door', .8)):  # few, large veins
    for n in m[k].node_tree.nodes:
        if n.type == 'TEX_NOISE' and abs(n.inputs['Distortion'].default_value - 1.4) < .01: n.inputs['Scale'].default_value = size; n.inputs['Detail'].default_value = 9
for k in ('gold', 'bronze', 'bone'):  # age: dark where hands and cloths never reach
    nt = m[k].node_tree; b = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'); old = b.inputs['Base Color'].links[0].from_socket
    ao = nt.nodes.new('ShaderNodeAmbientOcclusion'); ao.inputs['Distance'].default_value = .16 if k != 'bone' else .22; ao.samples = 6
    mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs['From Min'].default_value = .25; mr.inputs['From Max'].default_value = .85; mr.inputs['To Min'].default_value = .10 if k != 'bone' else .42
    hsv = nt.nodes.new('ShaderNodeHueSaturation'); nt.links.new(ao.outputs['AO'], mr.inputs[0]); nt.links.new(mr.outputs[0], hsv.inputs['Value']); nt.links.new(old, hsv.inputs['Color']); nt.links.new(hsv.outputs[0], b.inputs['Base Color'])
PAINTING = bpy.data.images.load(os.path.join(ART, 'EclipseHome.png'))  # the place beyond the walls is the approved painting itself
PX = 3440 / UW

def emission(name, col, power, image=None):
    e = bpy.data.materials.new(name); e.use_nodes = True; N = e.node_tree.nodes; N.clear()
    n = N.new('ShaderNodeEmission'); o = N.new('ShaderNodeOutputMaterial'); n.inputs[0].default_value = (*col, 1); n.inputs[1].default_value = power
    if image:  # the film curve pales pictures; give back depth and colour first
        t = N.new('ShaderNodeTexImage'); t.image = image; g = N.new('ShaderNodeGamma'); g.inputs[1].default_value = 1.35; q = N.new('ShaderNodeHueSaturation'); q.inputs['Saturation'].default_value = 1.18
        L = e.node_tree.links; L.new(t.outputs[0], g.inputs[0]); L.new(g.outputs[0], q.inputs['Color']); L.new(q.outputs[0], n.inputs[0])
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

def sculpt(f, lo, hi, step, mm, at):
    """A solid from a distance function: parts melt into each other like modelled clay."""
    from skimage.measure import marching_cubes
    g = [np.arange(a, b, step, dtype=np.float32) for a, b in zip(lo, hi)]; X, Y, Z = np.meshgrid(*g, indexing='ij')
    v, t, _, _ = marching_cubes(f(X, Y, Z), 0, spacing=(step,) * 3)
    o = mesh('clay', [tuple(p) for p in (v + np.float32(lo) + np.float32(at))], [tuple(int(i) for i in q[::-1]) for q in t], mm, smooth=True)
    return o

def person(cx, z, y, h, mm):
    """A champion: crested helmet, shoulder plates, a round clasp. Clear as an outline, rich up close."""
    ell = lambda X, Y, Z, c, q: (np.sqrt(((X - c[0]) / q[0]) ** 2 + ((Y - c[1]) / q[1]) ** 2 + ((Z - c[2]) / q[2]) ** 2) - 1) * min(q)
    def mix(a, b, k): t = np.clip(.5 + .5 * (b - a) / k, 0, 1); return b * (1 - t) + a * t - k * t * (1 - t)
    def f(X, Y, Z):
        helm = ell(X, Y, Z, (0, .0, .73), (.205, .24, .27)); jaw = ell(X, Y, Z, (0, -.05, .60), (.155, .20, .22)); d = mix(helm, jaw, .06)
        eyes = np.maximum(np.abs(Z - .735 - .10 * np.abs(X)) - .030, np.abs(X) - .135)  # the slit for the eyes and the gap below it
        gap = np.maximum(np.abs(X) - .020 - .05 * np.clip(.66 - Z, 0, 1), Z - .74)
        slit = np.maximum(np.minimum(eyes, gap), np.maximum(Y + .06, .40 - Z)); d = np.maximum(d, -slit + .004)
        nose = np.maximum(np.maximum(np.abs(X) - .016, np.abs(Z - .72) - .06), np.abs(Y + .215) - .03); d = mix(d, nose, .012)
        brow = np.maximum(np.abs(ell(X, Y, Z, (0, 0, .73), (.215, .252, .28))) - .012, np.abs(Z - .815 + .16 * np.abs(X)) - .016); d = mix(d, brow, .012)
        r = np.hypot(X, Z - .80); a = np.arctan2(X, Z - .80)  # the crest stands across the helmet, like a fan
        fan = np.maximum(np.maximum(np.maximum(r - .37 - .012 * np.cos(a * 34), .22 - r), np.abs(Y - .03) - .045 - .010 * np.cos(a * 34)), np.abs(a) - 1.50)
        d = np.minimum(d, fan)
        neck = np.maximum(np.hypot(X, Y - .02) - .12, np.abs(Z - .45) - .12)
        body = np.maximum(ell(X, Y, Z, (0, .05, .02), (.46, .25, .43)), -Z)
        for g in (-1, 1):
            for q in range(3): body = np.minimum(body, ell(X, Y, Z, (g * (.33 + .05 * q), .02, .25 - .105 * q), (.17, .19, .125)))  # shoulder plates
        d = np.minimum(mix(d, neck, .03), mix(neck, body, .04))
        collar = np.hypot(np.hypot(X / 1.25, Y - .02) - .15, Z - .405) - .026; clasp = ell(X, Y, Z, (0, -.215, .27), (.06, .035, .06))
        return np.maximum(np.maximum(np.minimum(np.minimum(d, collar), clasp), -Z), Y - .20)
    sculpt(lambda X, Y, Z: f(X / h, Y / h, Z / h) * h, (-.56 * h, -.36 * h, -.02 * h), (.56 * h, .24 * h, 1.24 * h), h / 170, mm, (cx, y + .05 * h, z))

def emblem(kind, cx, z, R):
    rays(cx, z, R)
    y = -.06
    if kind == 'single': person(cx, z + .02, y - .05, R * .74, m['gold'])
    elif kind == 'multi':
        for g in (-1, 1): person(cx + g * R * .50, z + .02, y + .03, R * .56, m['gold'])
        person(cx, z + .02, y - .14, R * .72, m['gold'])
    elif kind == 'commander':
        # a real crown seen from the front: a curved band, five leaves, set stones
        w = R * .56; z0 = z + R * .16; dip = .55; tips = 5; H0, H1 = R * .17, R * .56; nT = tips * 16
        def P3(t, zz, grow=0): a = radians(82) * t; k = 1 + .20 * (zz / H1) ** 1.5; return (cx + (w + grow) * sin(a) * k, y + .10 - (w + grow) * dip * cos(a) * k, z0 + zz + R * .05 * (1 - cos(a)))
        def rise(t):
            u = (t + 1) / 2 * tips % 1; q = 1 - abs(2 * u - 1); big = 1 if int(min((t + 1) / 2 * tips, tips - .01)) % 2 == 0 else .72
            return H0 + (H1 - H0) * big * (q ** 1.9)
        v, f = [], []; K = 14
        for i in range(nT + 1):
            t = -1 + 2 * i / nT; v += [P3(t, rise(t) * k / K) for k in range(K + 1)]
        f = [(i * (K + 1) + k, (i + 1) * (K + 1) + k, (i + 1) * (K + 1) + k + 1, i * (K + 1) + k + 1) for i in range(nT) for k in range(K)]
        o = mesh('crown', v, f, m['gold'], smooth=True); q = o.modifiers.new('s', 'SOLIDIFY'); q.thickness = .045; q.offset = 0; q = o.modifiers.new('b', 'BEVEL'); q.width = .008; q.segments = 2; q.limit_method = 'ANGLE'
        for zz in (.012, H0): tube([P3(-1 + i / 20, zz, .022) for i in range(41)], .019, m['gold'])
        for i in range(tips):
            t = -1 + (2 * i + 1) / tips; hh = H1 if i % 2 == 0 else H0 + (H1 - H0) * .72
            bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=20, radius=R * (.050 if i % 2 == 0 else .038), location=P3(t, hh + R * .03)); add(bpy.context.object, m['gold'], smooth=True)
            p = P3(t, H0 * .52, .030); bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=20, radius=R * .046, location=p); o = bpy.context.object; o.scale = (1, .6, 1.25); add(o, m['gem'], smooth=True)
            bpy.ops.mesh.primitive_torus_add(major_radius=R * .054, minor_radius=.007, location=p, rotation=(pi / 2, 0, radians(82) * t)); o = bpy.context.object; o.scale = (1, 1.22, 1); add(o, m['gold'], smooth=True)
    elif kind == 'overlord':
        # the boss: a horned mask with narrow eyes
        zz = z + R * .44; k = R * .46
        def skull(X, Y, Z):
            A = np.abs(X); wide = .16 + .40 * np.clip((Z + .95) / 1.15, 0, 1) ** .8  # narrow at the chin
            d = (np.sqrt((X / wide) ** 2 + (Y / .40) ** 2 + (np.maximum(Z - .15, 0) / .48) ** 2 + (np.minimum(Z + .72, 0) / .18) ** 2) - 1) * .2
            sm = lambda a, b, k: b * (1 - np.clip(.5 + .5 * (b - a) / k, 0, 1)) + a * np.clip(.5 + .5 * (b - a) / k, 0, 1) - k * np.clip(.5 + .5 * (b - a) / k, 0, 1) * (1 - np.clip(.5 + .5 * (b - a) / k, 0, 1))
            ridge = np.maximum(np.hypot(X, (Y + .37)) - .055, np.abs(Z + .15) - .52); d = sm(d, ridge, .07)
            brow = np.maximum(np.hypot(Y + .33 - .25 * A, (Z - .20 - .42 * A)) - .060, A - .50); d = sm(d, brow, .05)
            u, w_ = (A - .235) * .90 + (Z - .06) * .43, -(A - .235) * .43 + (Z - .06) * .90
            d = np.maximum(d, -(np.sqrt((u / .155) ** 2 + (w_ / .062) ** 2 + ((Y + .33) / .24) ** 2) - 1) * .06)
            hollow = np.sqrt(((A - .30) / .10) ** 2 + ((Z + .32) / .24) ** 2 + ((Y + .34) / .12) ** 2) - 1; d = np.maximum(d, -hollow * .10)
            for q in range(3): d = np.maximum(d, -np.maximum(np.abs(A - .035 - .05 * q) - .010, np.maximum(np.abs(Z + .78) - .11, Y + .06)))
            return np.maximum(d, Y - .1)
        sculpt(lambda X, Y, Z: skull(X / k, Y / k, Z / k) * k, (-.66 * k, -.52 * k, -1.0 * k), (.66 * k, .14 * k, .72 * k), k / 90, m['gold'], (cx, y + .02, zz))
        for g in (-1, 1):
            for i in range(3):  # horns close to the head, rising like a crown
                a0, out, up = ((.30, .34, 1.02), (.46, .52, .74), (.50, .46, .36))[i]; b0 = (.50, .30, .02)[i]
                P = [(cx + g * k * (a0 + out * sin(t * pi * .72)), y - .03 - .012 * i, zz + k * (b0 + up * t)) for t in [q / 9 for q in range(10)]]
                tube(P, [k * (.12 - .015 * i) * (1 - q / 9) ** .7 + .004 for q in range(10)], m['gold'])
    else:
        # the way ahead: a compass star
        zz = z + R * .49; k = R * .47
        ring(cx, zz, k * .80, k * .90, y - .01, .02, m['gold'], 0, 2 * pi, bev=.01)
        for j in range(9):
            a = pi / 2 + j * pi / 4; L = k * (1.12 if j % 2 == 0 else .66); w = k * .17
            tip = Vector((cx + L * cos(a), y - .02, zz + L * sin(a))); mid = Vector((cx, y - .17, zz))
            for g in (-1, 1):
                e = Vector((cx + w * cos(a + g * pi / 4) * 1.3, y - .03, zz + w * sin(a + g * pi / 4) * 1.3))
                back = Vector((cx, .02, zz)); mesh('st', [tuple(mid), tuple(e), tuple(tip), (tip.x, .02, tip.z), (e.x, .02, e.z)], [(0, 1, 2), (1, 4, 3, 2)], m['star'])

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
        if opened: hinge.rotation_euler = (0, 0, -g * radians(-58))
    if opened:
        # beyond it the painted world begins
        # stairs, arches and sky, never the crystal: that belongs to the window
        u, v, mul, flip = dict(single=(1010, 610, 1, 1), multi=(790, 500, 1, 1), commander=(1010, 610, 1, 1), overlord=(1545, 560, .8, 1), campaign=(790, 500, 1, -1))[kind]
        view_of(cx, h * .5, u, v, 2.4, 1.9 * mul, w * 1.25, flip)
        box(cx - w, cx + w, -.1, 0, .2, 2.4, m['bone'], bev=0)
        area((cx, 1.9, h * .62), (cx, -3, .1), 1.3, 520, (1, .74, .44))

def view_of(cx, cz, px, py, y, power, half, flip=1):
    """Hangs the painting behind an opening so its pixel (px, py) is seen at (cx, cz), at its own sharpness."""
    k = (D + y) / D; u = k / PX * 1.12; X, Z = cx * k, 1.75 + (cz - 1.75) * k; W, H = PAINTING.size
    keep = half / u  # never so wide that it shows behind the next opening
    a, b, c, d = max(0, px - keep), min(W, px + keep), 0, H
    o = mesh('beyond', [(X + flip * (p - px) * u, y, Z - (q - py) * u) for p, q in ((a, d), (b, d), (b, c), (a, c))], [(0, 1, 2, 3)], emission('beyond', (1, 1, 1), power, PAINTING))
    uv = o.data.uv_layers.new()
    for i, (p, q) in enumerate(((a, d), (b, d), (b, c), (a, c))): uv.data[i].uv = (p / W, 1 - q / H)

def window(cx, z0, w, z1, look=(1253, 200, -.02), power=1.2, light=1):
    """A tall arched window with a deep sill: the eclipse, and the light of the room."""
    px, py, dz = look; view_of(cx, z1 + dz, px, py, 2.6, power, w * 1.45)
    for a, b, f, k in ((0, .10, -.06, .9), (.09, .34, -.15, .3)):
        for g in (-1, 1): box(min(cx + g * (w + a), cx + g * (w + b)), max(cx + g * (w + a), cx + g * (w + b)), z0, z1, f, k, m['bone'], bev=.016)
        ring(cx, z1, w + a, w + b, f, k, m['bone'])
    ring(cx, z1, w + .125, w + .150, -.165, -.1, m['bronze'], bev=.005)
    for g in (-1, 1): box(cx + g * (w + .1375) - .0125, cx + g * (w + .1375) + .0125, z0 + .02, z1, -.165, -.1, m['bronze'], bev=.005)
    box(cx - w - .46, cx + w + .46, z0 - .16, z0, -.34, .9, m['bone'], bev=.025); box(cx - w - .36, cx + w + .36, z0 - .30, z0 - .15, -.24, .3, m['bone'], bev=.025)
    prism([(cx - .13, z1 + w + .02), (cx + .13, z1 + w + .02), (cx + .18, z1 + w + .46), (cx - .18, z1 + w + .46)], -.25, .1, m['bone'], bev=.02)
    # the light of the eclipse falls through the arch and lies on the floor
    area((cx - .3, 5.2, z1 + 4.6), (cx + .2, -2.6, 0), .5, 6500 * light, (1, .72, .42)).data.spread = radians(70)
    area((cx, 1.0, z1), (cx, -5, .2), w * 1.4, 170 * light, (1, .80, .55))

NAMES = dict(single='SINGLEPLAYER', multi='MULTIPLAYER', commander='COMMANDER', overlord='OVERLORD', campaign='CAMPAIGN')
if view == 'entrance': doors = [('single', -2.95, 1.14, 2.85, .62), ('multi', 2.95, 1.14, 2.85, .62)]; win = [(0, 1.05, .98, 3.75), (6.95, 1.05, .98, 3.75, (745, 420, -.6), 1.5, .5)]
elif view == 'modes': doors = [(k, x, 1.0, 2.75, .50) for k, x in (('commander', -3.3), ('overlord', 0), ('campaign', 3.3))]; win = [(6.95, 1.05, .98, 3.75, (745, 420, -.6), 1.5, .5)]
elif view == 'empty': doors = []; win = [(9.0, 1.0, 1.15, 3.3, (745, 400, -.6), .9, .35)]
else: doors = [(view, 0, 1.0, 2.75, .50)]; win = [(9.0, 1.0, 1.15, 3.3, (745, 400, -.6), .9, .35)]

# the wall: courses of blocks, left out where a door or the window goes
random.seed(3); H = .56; z = -.28; row = 0
def free(x0, x1, z0, z1):
    for k, cx, w, h, l in doors:
        if x1 > cx - w - .1 and x0 < cx + w + .1:
            if z0 < h + l + .02: return False
            if hypot(max(0, abs((x0 + x1) / 2 - cx) - (x1 - x0) / 2), z0 - h - l) < w + .1: return False
    for W in win:
        if x1 > W[0] - W[2] - .08 and x0 < W[0] + W[2] + .08 and z1 > W[1] - .1:
            if z0 < W[3]: return False
            if hypot(max(0, abs((x0 + x1) / 2 - W[0]) - (x1 - x0) / 2), z0 - W[3]) < W[2] + .08: return False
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
def arch(cx, w, z0, z1, n=48): return [(cx - w, z0), (cx + w, z0)] + [(cx + w * cos(pi * i / n), z1 + w * sin(pi * i / n)) for i in range(n + 1)]
# no light through the joints: a solid core behind the blocks, open only where the doors and the window are
hole = [[(cx - w - .05, -.5), (cx + w + .05, -.5), (cx + w + .05, h + l + .1), (cx - w - .05, h + l + .1)][::-1] for k, cx, w, h, l in doors]
hole += [arch(W[0], W[2] + .12, W[1] - .1, W[3])[::-1] for W in win]
prism([(-16, -1), (26, -1), (26, 9), (-16, 9)], .24, .32, m['black'], holes=hole)
edge = -14  # the dado stops at every door
for a, b in [(cx - w - .16, cx + w + .16) for k, cx, w, h, l in doors] + [(24, 24)]:
    box(edge, a, -.25, .42, -.09, .1, m['bone'], bev=.02); box(edge, a, .42, .50, -.13, .1, m['bone'], bev=.025); edge = b
# pilasters between the bays carry the cornice
P = dict(entrance=(-8.6, -5.25, 5.25, 8.65), modes=(-8.6, -5.25, -1.65, 1.65, 5.25, 8.65)).get(view, (-2.1, 2.1, 5.2, 11.2))
top = 5.75 if not near else 5.0
for x in P:
    box(x - .20, x + .20, .5, top, -.20, .1, m['bone'], bev=.02)
    for k in (-1, 0, 1): box(x + k * .11 - .035, x + k * .11 + .035, .75, top - .3, -.235, 0, m['bone'], bev=.028)
    box(x - .27, x + .27, -.25, .5, -.28, .1, m['bone'], bev=.025); box(x - .27, x + .27, top - .2, top, -.28, .1, m['bone'], bev=.03)
for z0, z2, y in ((0, .22, -.24), (.22, .34, -.31), (.34, .44, -.40), (.44, .60, -.34)): box(-14, 24, top + z0, top + z2, y, .1, m['bone'], bev=.022)
tube([(-14, -.25, top + .11), (24, -.25, top + .11)], .014, m['bronze'], bez=False)
for z in door and doors: door(z[0], NAMES[z[0]], *z[1:], lit == z[0])
for W in win: window(*W)
# close to the eye, in shadow: a great column on the left, so the hall goes on behind you
fy = -5.0; kf = (D + fy) / D; cx, cr = (-7.0, .62) if not near else (-2.75, .42); cx, cr = cx * kf, cr * kf
lathe([(cr * (1 + .02 * sin(3 * k)), k * .5 - 1) for k in range(24)], cx, fy, 0, m['back'], n=96)
for i in range(20): a = 2 * pi * i / 20; tube([(cx + cr * cos(a), fy + cr * sin(a), -1), (cx + cr * cos(a), fy + cr * sin(a), 11)], cr * .10, m['back'], bez=False)
area((cx - 3.2, fy + 1.5, 5), (cx, fy, 2.4), 1.5, 45, (.75, .88, 1))  # a cool edge on it
fl = mat('floor', (.050, .055, .046), (.10, .10, .082), .45, .20, bump=.015, bscale=5, vein=(.17, .16, .13), coat=.3)
for i in range(-9, 16):  # big polished flags
    for j in range(9): box(i * 1.6 + .004, i * 1.6 + 1.596, -.3, -.2 + 0, -14 + j * 1.6 + 1.0, -14 + j * 1.6 + 2.592, fl, bev=.006)

area((-7, -9, 9.5), (0, 0, 2.2), 1.6, 95, (.86, .92, 1)); area((9, -11, 4), (0, 0, 2), 6, 55, (.60, .80, 1))
for k, cx, w, h, l in doors:  # a pool of light on every door, from above and a little to the left
    area((cx - 1.5, -4.2, h + 3.6), (cx, 0, h * .62), .6, 300 if view != 'modes' else 230, (1, .80, .56)).data.spread = radians(46)
bpy.context.view_layer.update()
def at(x, z): v = w2c(s, s.camera, Vector((x, -.05, z))); return round(v.x, 4), round(v.y, 4)
place = {}
for k, cx, w, h, l in doors:
    a = w2c(s, s.camera, Vector((cx - w, .1, 0))); b = w2c(s, s.camera, Vector((cx + w, .1, h)))
    place[k] = dict(open=(round(a.x, 4), round(a.y, 4), round(b.x, 4), round(b.y, 4)), left=at(cx - w - .5, 0)[0], right=at(cx + w + .5, 0)[0], bottom=at(cx, -.2)[1], top=at(cx, h + l + w + .45)[1])
json.dump(place, open(f'{ART}/r/t-{view}.json', 'w')); print(place)
if Q > .5 and not near and lit != "idle" and not os.environ.get("CROP"):
    p = place[lit]; r = s.render; r.use_border = r.use_crop_to_border = True; r.border_min_x = max(0, p['left'] - .06); r.border_max_x = min(1, p['right'] + .06); r.border_min_y = 0; r.border_max_y = 1
    json.dump([r.border_min_x, r.border_max_x], open(f'{ART}/r/t-{view}-{lit}.json', 'w'))
c = os.environ.get("CROP")  # a test of one part: x0,y0,x1,y1
if c: r = s.render; r.use_border = r.use_crop_to_border = True; r.border_min_x, r.border_min_y, r.border_max_x, r.border_max_y = map(float, c.split(","))
shot(f'{ART}/r/t-{view}-{lit}' + ('' if Q > .5 else '-s') + '.png')
