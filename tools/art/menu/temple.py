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
MORE = 400 if os.environ.get('SHAPE') and not near and lit == 'idle' else 0; PAST = 1000 if MORE and view == 'modes' else 0; RW += MORE + PAST  # more wall: to the left behind the menu's banner, to the right for the walk up to the last door
UW = UH * RW / RH; zc = 2.30 if near else 2.72
s = reset(int(RW * Q), int(RH * Q), smp, cam=(0, -D, 1.75), look=(0, 0, 1.75), lens=36 * D / UW, env=.03, exp=.35)
s.camera.data.shift_y = (zc - 1.75) / UW
if near: s.camera.data.shift_x = .5 - 610 / 2580
if MORE: s.camera.data.shift_x = (PAST - MORE) / 2 / RW
s.render.film_transparent = False

vl = s.view_layers[0]
for g in ('base', 'lamps', 'sun', 'door'): vl.lightgroups.add(name=g)
s.world.lightgroup = 'base'
def area(*a, group='base', plain=area): o = plain(*a); o.lightgroup = group; return o
m = M()
m['wall'] = mat('wall', (.030, .037, .033), (.066, .076, .068), .9, .62, bump=.30, bscale=9, vein=(.085, .098, .085))
m['bone'] = mat('bone', (.52, .44, .34), (.70, .62, .50), 1.6, .48, bump=.14, bscale=14, vein=(.36, .28, .19))
m['door'] = mat('door', (.004, .018, .011), (.008, .034, .021), 1.6, .42, bump=.08, bscale=9, vein=(.045, .105, .075))
next(n for n in m['door'].node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Specular IOR Level'].default_value = .18  # stays green when it stands open and is seen from the side
PIECES = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'pieces')
def picture(N, name):
    t = N.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(f'{PIECES}/{name}', check_existing=True); return t
def marble(name, size, tint):
    """The painted green marble, polished; one tile covers this many metres of wall."""
    q = bpy.data.materials.new(name); q.use_nodes = True; N = q.node_tree.nodes; L = q.node_tree.links; b = next(n for n in N if n.type == 'BSDF_PRINCIPLED')
    g = N.new('ShaderNodeNewGeometry'); sp = N.new('ShaderNodeSeparateXYZ'); co = N.new('ShaderNodeCombineXYZ'); k = N.new('ShaderNodeVectorMath'); k.operation = 'SCALE'; k.inputs['Scale'].default_value = 1 / size
    L.new(g.outputs['Position'], sp.inputs[0]); L.new(sp.outputs[0], co.inputs[0]); L.new(sp.outputs[2], co.inputs[1]); L.new(co.outputs[0], k.inputs[0])
    t = picture(N, 'green-marble.jpg'); L.new(k.outputs[0], t.inputs[0]); c = N.new('ShaderNodeMix'); c.data_type = 'RGBA'; c.blend_type = 'MULTIPLY'; c.clamp_result = False; c.inputs[0].default_value = 1; c.inputs[7].default_value = (*tint, 1)
    L.new(t.outputs[0], c.inputs[6]); L.new(c.outputs[2], b.inputs['Base Color']); b.inputs['Roughness'].default_value = .42; b.inputs['Specular IOR Level'].default_value = .14; return q
m['green'] = marble('green', 4.6, (2.6, 2.3, 2.5))
m['enamel'] = marble('enamel', 2.6, (3.2, 3.0, 3.2))
m['back'] = mat('back', (.006, .011, .009), (.012, .021, .017), 2, .45, bump=.12, bscale=12)
next(n for n in m['back'].node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Specular IOR Level'].default_value = .15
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
        prism([p(R * .30, -.004), p(R * L, -.011), p(R * (L + .035), 0), p(R * L, .011), p(R * .30, .004)], -.022, .03, m['gold'], bev=.003)

def emblem(kind, cx, z, R):
    """Codex's painted gold pieces, standing in front of the rays."""
    rays(cx, z, R); k = R * .93
    relief('emblem-' + kind, cx - k, cx + k, z + .005, z + .005 + k, .0, .20, nx=640, ext='png', metal=True, rough=.33)

def relief(piece, x0, x1, z0, z1, y, depth, flip=False, nx=340, ext='jpg', tint=(1, 1, 1), metal=False, rough=.36):
    """Carving after a painted picture: its height map raises the stone, its colours paint it, its gold is metal, and
    where the picture is see-through there is nothing."""
    key = 'relief ' + piece
    if key not in m:
        q = bpy.data.materials.new(key); q.use_nodes = True; N = q.node_tree.nodes; L = q.node_tree.links; b = next(n for n in N if n.type == 'BSDF_PRINCIPLED')
        t = picture(N, f'{piece}-colour.{ext}'); sep = N.new('ShaderNodeSeparateColor'); L.new(t.outputs[0], sep.inputs[0])
        hue = N.new('ShaderNodeMix'); hue.data_type = 'RGBA'; hue.blend_type = 'MULTIPLY'; hue.clamp_result = False; hue.inputs[0].default_value = 1; hue.inputs[7].default_value = (*tint, 1); L.new(t.outputs[0], hue.inputs[6]); out = hue.outputs[2]
        if metal:
            less = N.new('ShaderNodeMath'); less.operation = 'SUBTRACT'; L.new(sep.outputs[0], less.inputs[0]); L.new(sep.outputs[1], less.inputs[1])  # gold: the only red-leaning colour
            gold = N.new('ShaderNodeMapRange'); gold.inputs['From Min'].default_value = .01; gold.inputs['From Max'].default_value = .06 if ext == 'jpg' else .025; L.new(less.outputs[0], gold.inputs[0])
            both = N.new('ShaderNodeMix'); both.data_type = 'RGBA'; both.clamp_result = False; L.new(gold.outputs[0], both.inputs[0]); L.new(out, both.inputs[6]); L.new(gold.outputs[0], b.inputs['Metallic'])
            if ext == 'jpg': both.inputs[7].default_value = (.64, .41, .165, 1)
            else:  # a gold piece keeps its painted wear, polished up
                shine = N.new('ShaderNodeMix'); shine.data_type = 'RGBA'; shine.blend_type = 'MULTIPLY'; shine.clamp_result = False; shine.inputs[0].default_value = 1; shine.inputs[7].default_value = (1.40, 1.85, 3.1, 1); L.new(t.outputs[0], shine.inputs[6]); L.new(shine.outputs[2], both.inputs[7])
            out = both.outputs[2]
        L.new(out, b.inputs['Base Color'])
        if ext == 'png': L.new(t.outputs[1], b.inputs['Alpha'])
        b.inputs['Roughness'].default_value = rough; b.inputs['Specular IOR Level'].default_value = .3; m[key] = q
    img = bpy.data.images.load(f'{PIECES}/{piece}-height.png', check_existing=True); W, H = img.size
    px = np.empty(W * H * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(H, W, 4)[..., 0]
    nz = round(nx * H / W); u, v = np.meshgrid(np.linspace(0, 1, nx), np.linspace(0, 1, nz)); at = (v * (H - 1)).astype(int), (u * (W - 1)).astype(int); up = px[at]
    i = np.arange(nx * nz).reshape(nz, nx); f = np.stack([i[:-1, :-1], i[:-1, 1:], i[1:, 1:], i[1:, :-1]], -1).reshape(-1, 4)
    if ext == 'png':
        c = bpy.data.images.load(f'{PIECES}/{piece}-colour.png', check_existing=True); al = np.empty(W * H * 4, np.float32); c.pixels.foreach_get(al); al = al.reshape(H, W, 4)[..., 3][at]
        up = np.where(al > .3, np.maximum(up, .12), 0); f = f[al.reshape(-1)[f].max(1) > .02]
    soft = np.pad(up, 1, 'edge'); up = (soft[1:-1, 1:-1] * 2 + soft[:-2, 1:-1] + soft[2:, 1:-1] + soft[1:-1, :-2] + soft[1:-1, 2:]) / 6
    X = x0 + (1 - u if flip else u) * (x1 - x0); co = np.stack([X, y - up * depth, z0 + v * (z1 - z0)], -1).reshape(-1, 3)
    if flip: f = f[:, ::-1]
    me = bpy.data.meshes.new(key); me.from_pydata(co.tolist(), [], f.tolist()); uv = me.uv_layers.new(); uv.data.foreach_set('uv', np.stack([u, v], -1).reshape(-1, 2)[f.reshape(-1)].astype(np.float32).reshape(-1))
    me.polygons.foreach_set('use_smooth', np.ones(len(f), bool)); o = bpy.data.objects.new(key, me); s.collection.objects.link(o); me.materials.append(m[key]); return o

def lantern(x, z, y):
    """A bronze lantern on the pillar; its flame is drawn live by the game."""
    glow = emission('lamp glass', (1, .50, .16), .55)
    lathe([(0, .30), (.012, .30), (.016, .25), (.03, .235), (.05, .20), (.105, .165), (.118, .15), (.118, .135), (.09, .135)], x, y, z, m['bronze'], n=6)
    lathe([(.088, .135), (.074, -.135)], x, y, z, glow, n=6).lightgroup = 'lamps'
    lathe([(.076, -.13), (.092, -.14), (.092, -.155), (.06, -.18), (.025, -.20), (.018, -.24), (.03, -.26), (0, -.285)], x, y, z, m['bronze'], n=6)
    for i in range(6): a = 2 * pi * i / 6; tube([(x + .092 * cos(a), y + .092 * sin(a), z + .14), (x + .078 * cos(a), y + .078 * sin(a), z - .14)], .0085, m['gold'], bez=False)
    tube([(x, y, z - .19), (x, y - .01, z - .36), (x, y + .08, z - .43), (x, y + .17, z - .34)], .014, m['bronze']); o = lathe([(0, -.03), (.05, -.025), (.075, 0)], 0, 0, 0, m['bronze'], n=24); o.rotation_euler = (pi / 2, 0, 0); o.location = (x, y + .15, z - .34)
    l = bpy.data.lights.new('flame', 'POINT'); l.energy = 95; l.color = (1, .58, .24); l.shadow_soft_size = .07; o = bpy.data.objects.new('flame', l); s.collection.objects.link(o); o.location = (x, y - .16, z + .02); o.lightgroup = 'lamps'
    LAMPS.append((x, y, z))
LAMPS, HINGES = [], []

# ---- a door: opening (half width w, height h), lintel with its name, round field above with its emblem ----
def door(kind, name, cx, w, h, lintel, opened):
    R = w + .02; z1 = h + lintel; J = .20 * w / 1.2 + .05  # the jamb
    ring(cx, z1, R, R + .10, -.10, .3, m['bone'])
    ring(cx, z1, R + .09, R + J + .10, -.17, .3, m['bone'])
    ring(cx, z1, R + .115, R + .14, -.185, -.1, m['bronze'], bev=.005)
    key = R + J + .10; prism([(cx - .10, z1 + R - .03), (cx + .10, z1 + R - .03), (cx + .145, z1 + key + .06), (cx - .145, z1 + key + .06)], -.24, .1, m['bone'], bev=.02)
    prism([(cx - R, z1), (cx + R, z1)] + [(cx + R * cos(pi * i / 48), z1 + R * sin(pi * i / 48)) for i in range(1, 48)], .02, .3, m['enamel'])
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
    if view != 'modes': box(cx - out - .45, cx + out + .45, -.20, -.10, -.95, .3, m['bone'], bev=.02)
    emblem(kind, cx, z1 + .03, R)
    # two leaves in bronze frames, each on its own hinge
    for g in (-1, 1):
        old = set(s.collection.objects); hinge = bpy.data.objects.new('hinge', None); HINGES.append(hinge); s.collection.objects.link(hinge); hinge.location = (cx + g * w, .10, 0)
        X = lambda a: -g * a
        def b2(a0, a1, z0, z1_, y0, y1, mm, bev=.01): return box(min(X(a0), X(a1)), max(X(a0), X(a1)), z0, z1_, y0, y1, mm, bev=bev)
        b2(.0, w - .006, .012, h - .02, 0, .10, m['door'])
        e = .075
        for q in ((.02, w - .02, .03, .03 + e), (.02, w - .02, h - .04 - e, h - .04)): b2(*q, -.026, .02, m['bronze'])  # a little behind the uprights
        for q in ((.02, .02 + e), (w - .02 - e, w - .02)): b2(*q, .03, h - .04, -.03, .02, m['bronze'])
        for z0, z2 in ((.215, h * .36), (h * .36 + .13, h - .20)):
            i0, i1 = .02 + e + .012, w - .02 - e - .012
            x_ = sorted((X(i0), X(i1))); relief('door-upper' if z2 - z0 > (i1 - i0) * 1.5 else 'door-lower', x_[0], x_[1], z0 - .055, z2 + .055, -.004, .050, g < 0, tint=(.40, .74, .80), metal=True)
        for z in [h * .36 + .065]:
            for j in range(5): 
                bpy.ops.mesh.primitive_uv_sphere_add(radius=.018, location=(X(.12 + j * (w - .24) / 4), -.035, z)); add(bpy.context.object, m['gold'], smooth=True)
        hx, hz = X(w - .02 - e / 2 - .035), h * .46
        lathe([(0, -.05), (.05, -.05), (.075, -.02), (.075, 0)], 0, 0, 0, m['gold']); o = s.collection.objects[-1]; o.rotation_euler = (-pi / 2, 0, 0); o.location = (hx, -.03, hz)
        o = tube([(.092 * cos(i / 32 * 2 * pi), 0, .092 * sin(i / 32 * 2 * pi)) for i in range(32)], .019, m['gold'], cyc=True); o.location = (hx, -.085, hz - .10)
        for o in set(s.collection.objects) - old - {hinge}:
            if o.parent is None: o.parent = hinge
        if opened: hinge.rotation_euler = (0, 0, -g * radians(-58))
    if opened:
        # beyond it the painted world begins
        # stairs, arches and sky, never the crystal: that belongs to the window
        u, v, mul, flip = dict(single=(905, 600, 1, 1), multi=(790, 500, 1, 1), commander=(905, 600, 1, 1), overlord=(1545, 560, .8, 1), campaign=(790, 500, 1, -1))[kind]
        view_of(cx, h * .5, u, v, 2.4, 1.9 * mul, w * 1.25, flip)
        box(cx - w, cx + w, -.1, 0, .2, 2.4, m['bone'], bev=0)
        area((cx, 1.9, h * .62), (cx, -3, .1), 1.3, 620, (1, .70, .38), group='door')

def view_of(cx, cz, px, py, y, power, half, flip=1):
    """Hangs the painting behind an opening so its pixel (px, py) is seen at (cx, cz), at its own sharpness."""
    k = (D + y) / D; u = k / PX * 1.12; X, Z = cx * k, 1.75 + (cz - 1.75) * k; W, H = PAINTING.size
    keep = half / u  # never so wide that it shows behind the next opening
    a, b, c, d = max(0, px - keep), min(W, px + keep), 0, H
    o = mesh('beyond', [(X + flip * (p - px) * u, y, Z - (q - py) * u) for p, q in ((a, d), (b, d), (b, c), (a, c))], [(0, 1, 2, 3)], emission('beyond', (1, 1, 1), power, PAINTING)); o.lightgroup = 'base'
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
    area((cx - .3, 5.2, z1 + 4.6), (cx + .2, -2.6, 0), .5, 5200 * light, (1, .62, .28), group='sun').data.spread = radians(70)
    area((cx, 1.0, z1), (cx, -5, .2), w * 1.4, 170 * light, (1, .80, .55), group='sun')

NAMES = dict(single='SINGLEPLAYER', multi='MULTIPLAYER', commander='COMMANDER', overlord='OVERLORD', campaign='CAMPAIGN')
if view == 'entrance': doors = [('single', -2.95, 1.14, 2.85, .62), ('multi', 2.95, 1.14, 2.85, .62)]; win = [(0, 1.05, .98, 3.75), (6.95, 1.05, .98, 3.75, (745, 420, -.6), 1.5, .5)]
elif view == 'modes': doors = [(k, x, 1.0, 2.75, .50) for k, x in (('commander', -3.3), ('overlord', 0), ('campaign', 3.3))]; win = [(6.95, 1.05, .98, 3.75, (745, 420, -.6), 1.5, .5)]
elif view == 'empty': doors = []; win = [(9.0, 1.0, 1.15, 3.3, (745, 400, -.6), .9, .35)]
else: doors = [(view, 0, 1.0, 2.75, .50)]; win = [(9.0, 1.0, 1.15, 3.3, (745, 400, -.6), .9, .35)]

# the wall: courses of blocks, left out where a door or the window goes
random.seed(3)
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
def arch(cx, w, z0, z1, n=48): return [(cx - w, z0), (cx + w, z0)] + [(cx + w * cos(pi * i / n), z1 + w * sin(pi * i / n)) for i in range(n + 1)]
# no light through the joints: a solid core behind the blocks, open only where the doors and the window are
hole = [[(cx - w - .05, -.5), (cx + w + .05, -.5), (cx + w + .05, h + l + .1), (cx - w - .05, h + l + .1)][::-1] for k, cx, w, h, l in doors]
hole += [arch(W[0], W[2] + .12, W[1] - .1, W[3])[::-1] for W in win]
prism([(-16, -1), (26, -1), (26, 9), (-16, 9)], -.004, .32, m['green'], holes=hole)
edge = -14  # the dado stops at every door
for a, b in [(cx - w - .16, cx + w + .16) for k, cx, w, h, l in doors] + [(24, 24)]:
    box(edge, a, -.25, .42, -.09, .1, m['bone'], bev=.02); box(edge, a, .42, .50, -.122, .1, m['bone'], bev=.025); edge = b  # never in one plane with a door's post: that renders black
# pilasters between the bays carry the cornice
P = dict(entrance=(-8.6, -5.25, 5.25, 8.65), modes=(-8.6, -5.25, -1.65, 1.65, 5.25, 8.65)).get(view, (-2.25, 2.25, 5.2, 11.2))
top = 5.42 if not near else 4.86
def line(pts, rad=.007):
    """Gold inlay, left out wherever a door, a window or a pillar stands."""
    run = []
    for p in list(pts) + [None]:
        ok = p is not None and .62 < p[1] < top - .1 and all(abs(p[0] - x) > .33 for x in P) and free(p[0] - .02, p[0] + .02, p[1] - .02, p[1] + .02) and not any(abs(p[0] - q[1]) < q[2] + .42 and p[1] < q[3] + .7 for q in doors) and not any(hypot(p[0] - q[0], p[1] - q[3]) < q[2] + .42 if p[1] > q[3] else abs(p[0] - q[0]) < q[2] + .50 and p[1] > q[1] - .36 for q in win)
        if ok and any(hypot(p[0] - q[1], p[1] - q[3] - q[4]) < q[2] + .42 for q in doors): ok = False
        if ok: run.append((p[0], -.006, p[1])); continue
        if len(run) > 3 and hypot(run[-1][0] - run[0][0], run[-1][2] - run[0][2]) > .9: tube(run, rad, m['gold'], res=2, bez=False)
        run = []
for a, b in zip((-14,) + tuple(P), tuple(P) + (24,)):  # a border in every bay, orbits and planets in the middle of it
    e0, e1, h0, h1 = a + .42, b - .42, .72, top - .20
    if e1 - e0 < .5: continue
    N_ = 160; line([(e0, h0 + (h1 - h0) * i / N_) for i in range(N_)]); line([(e1, h0 + (h1 - h0) * i / N_) for i in range(N_)])
    for h_ in (h0, h1): line([(e0 + (e1 - e0) * i / 300, h_) for i in range(301)])
    cx_, cz_ = (a + b) / 2, 2.9
    for k, (dx, dz, R_, planets) in enumerate(((.9, .3, 1.15, (2.1, 4.0)), (-.7, -.2, 1.9, (.75, 2.75, 5.3)), (.4, 1.1, 2.7, (3.5, 4.45, 5.9)), (0, -1.8, 3.6, (.95, 1.9)))):
        Q_ = [(cx_ + dx + R_ * cos(2 * pi * i / 420), cz_ + dz + R_ * sin(2 * pi * i / 420)) for i in range(421)]; Q_ = [q if e0 + .05 < q[0] < e1 - .05 and h0 + .05 < q[1] < h1 - .05 else (0, -9) for q in Q_]; line(Q_, .005)
        for t in planets:
            p = (cx_ + dx + R_ * cos(t), cz_ + dz + R_ * sin(t)); n0 = len(s.collection.objects); rr = .035 + .035 * ((k * 7 + int(t * 10)) % 3) / 2
            if e0 + .15 < p[0] < e1 - .15 and h0 + .15 < p[1] < h1 - .15 and free(p[0] - .5, p[0] + .5, p[1] - .4, p[1] + .1) and not any(hypot(p[0] - q[0], p[1] - q[3]) < q[2] + .6 or abs(p[0] - q[0]) < q[2] + .6 and p[1] < q[3] for q in win) and not any(hypot(p[0] - q[1], p[1] - q[3] - q[4]) < q[2] + .6 for q in doors):
                bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=20, radius=rr, location=(p[0], -.01, p[1])); add(bpy.context.object, m['gold'], smooth=True)
    star = (cx_ + (.55 if b - a < 5 else 0), 4.35 if b - a < 5 else 1.0)
    if b - a < 5 and free(star[0] - .5, star[0] + .5, star[1] - .4, star[1] + .1) and not any(abs(star[0] - q[0]) < q[2] + .5 for q in win):
        prism([(star[0] + (.20 if i % 4 == 0 else .15 if i % 2 == 0 else .022) * cos(pi * i / 4 + pi / 2), star[1] + (.26 if i % 4 == 0 else .15 if i % 2 == 0 else .022) * sin(pi * i / 4 + pi / 2)) for i in range(8)], -.012, .02, m['gold'], bev=.002)
for x in P:
    box(x - .20, x + .20, .5, top, -.20, .1, m['bone'], bev=.02)
    for k in (-1, 0, 1): box(x + k * .11 - .035, x + k * .11 + .035, .75, top - .3, -.235, 0, m['bone'], bev=.028)
    box(x - .27, x + .27, -.25, .5, -.28, .1, m['bone'], bev=.025); box(x - .27, x + .27, top - .2, top, -.28, .1, m['bone'], bev=.03)
for z0, z2, y in ((0, .10, -.24), (.10, .16, -.29), (.16, .52, -.22), (.52, .58, -.29), (.58, .68, -.36), (.68, .90, -.31)): box(-14, 24, top + z0, top + z2, y, .1, m['bone'], bev=.018)
W_ = .36 * 3072 / 404
for i in range(-4, 6):  # the frieze: one carved piece after another, a seam under the middle of the room
    x = i * W_
    if i == -4: first = relief('frieze', 0, W_, top + .16, top + .52, -.222, .05, nx=1500, tint=(1.05, 1.02, 1.0), rough=.5)
    else: first = first.copy(); s.collection.objects.link(first)
    first.location.x = x
tube([(-14, -.25, top + .05), (24, -.25, top + .05)], .012, m['gold'], bez=False)
if view == 'modes': box(-5.05, 5.05, -.20, -.10, -.95, .3, m['bone'], bev=.02)  # one long step under all three
for z in doors: door(z[0], NAMES[z[0]], *z[1:], lit == z[0])
for W in win: window(*W)
for x in P if not near else (-1.68, 1.68): lantern(x, 2.55 if not near else 2.35, -.47 if not near else -.26)
# a cool light from the left, felt on the edges of the stone
lx = (-7.0 if not near else -2.95) * 2 / 3; area((lx - 3.2, -3.5, 5), (lx, -5, 2.4), 1.5, 45, (.75, .88, 1))
fl = mat('floor', (.007, .015, .011), (.016, .030, .022), .45, .27, bump=.02, bscale=5, vein=(.05, .065, .05), coat=.15)
for i in range(-9, 16):  # big polished flags
    for j in range(9): box(i * 1.6 + .004, i * 1.6 + 1.596, -.3, -.2 + 0, -14 + j * 1.6 + 1.0, -14 + j * 1.6 + 2.592, fl, bev=.006)

area((-7, -9, 9.5), (0, 0, 2.2), 1.6, 45, (.80, .90, 1)); area((9, -11, 4), (0, 0, 2), 6, 30, (.60, .80, 1))
for k, cx, w, h, lintel_ in doors:  # a pool of light on every door, from above and a little to the left
    area((cx - 1.5, -4.2, h + 3.6), (cx, 0, h * .62), .6, 165 if view != 'modes' else 125, (1, .72, .42), group='lamps').data.spread = radians(46)
    area((cx, -5.5, h + 3.2), (cx, 0, h + lintel_ * .5), 1.6, 46, (1, .80, .56)).data.spread = radians(50)
bpy.context.view_layer.update()
def at(x, z): v = w2c(s, s.camera, Vector((x, -.05, z))); return round(v.x, 4), round(v.y, 4)
place = {}
for k, cx, w, h, l in doors:
    a = w2c(s, s.camera, Vector((cx - w, .1, 0))); b = w2c(s, s.camera, Vector((cx + w, .1, h)))
    place[k] = dict(open=(round(a.x, 4), round(a.y, 4), round(b.x, 4), round(b.y, 4)), left=at(cx - w - .5, 0)[0], right=at(cx + w + .5, 0)[0], bottom=at(cx, -.2)[1], top=at(cx, h + l + w + .45)[1])
def seen(x, y, z): v = w2c(s, s.camera, Vector((x, y, z))); return round(v.x, 4), round(v.y, 4)
place['lamps'] = [seen(*l) for l in LAMPS]
place['windows'] = [seen(W[0] - W[2], .3, W[1]) + seen(W[0] + W[2], .3, W[3] + W[2]) for W in win]
json.dump(place, open(f'{ART}/r/t-{view}.json', 'w')); print(place)
if Q > .5 and not near and lit != "idle" and not os.environ.get("CROP"):
    p = place[lit]; r = s.render; r.use_border = r.use_crop_to_border = True; r.border_min_x = max(0, p['left'] - .06); r.border_max_x = min(1, p['right'] + .06); r.border_min_y = 0; r.border_max_y = 1
    json.dump([r.border_min_x, r.border_max_x], open(f'{ART}/r/t-{view}-{lit}.json', 'w'))
c = os.environ.get("CROP")  # a test of one part: x0,y0,x1,y1
if c: r = s.render; r.use_border = r.use_crop_to_border = True; r.border_min_x, r.border_min_y, r.border_max_x, r.border_max_y = map(float, c.split(","))
if os.environ.get('SHAPE'):  # no light at all: what the hall is made of, and its shape. The game lights it (shape.py, Fx/Hall.shader)
    import shape
    if near or lit == 'idle': shape.render(s, vl, f't-{view}-{lit}', '' if Q > .5 else '-s')  # a turning door is drawn from the closed one's picture
    if not near and lit != 'idle' and not c:
        for h in HINGES:
            for o in h.children_recursive: o.hide_render = True
        r = s.render; r.use_border = r.use_crop_to_border = True; r.border_min_x, r.border_min_y, r.border_max_x, r.border_max_y = place[lit]['open']
        shape.render(s, vl, f't-{view}-{lit}-way', '' if Q > .5 else '-s')
    sys.exit()
# one rendering, two pictures: every flame low and every flame high. The game blends between them, lamp by lamp.
t = bpy.data.node_groups.new('lights', 'CompositorNodeTree'); s.compositing_node_group = t; vl.cycles.denoising_store_passes = True
rl = t.nodes.new('CompositorNodeRLayers'); clean = {}; outs = []
for g in ('base', 'lamps', 'sun', 'door'):
    d = t.nodes.new('CompositorNodeDenoise'); t.links.new(rl.outputs['Combined_' + g], d.inputs['Image']); clean[g] = d.outputs[0]
    for k, p in (('Albedo', 'Denoising Albedo'), ('Normal', 'Denoising Normal')): t.links.new(rl.outputs[p], d.inputs[k])
name = f't-{view}-{lit}'; tail = '' if Q > .5 else '-s'
for kind, level in (('low', dict(lamps=.42, sun=.50, door=.65)), ('high', dict(lamps=1.25, sun=1.25, door=1.25))):
    total = clean['base']
    for g, k in level.items():
        n = t.nodes.new('ShaderNodeMix'); n.data_type = 'RGBA'; n.blend_type = 'ADD'; n.clamp_result = False; n.inputs[0].default_value = k; t.links.new(total, n.inputs[6]); t.links.new(clean[g], n.inputs[7]); total = n.outputs[2]
    o = t.nodes.new('CompositorNodeOutputFile'); o.directory = f'{ART}/r/'; o.file_name = f'{name}-{kind}{tail}'; o.format.media_type = 'IMAGE'; o.format.file_format = 'PNG'; o.format.color_mode = 'RGB'; o.save_as_render = True
    o.file_output_items.new('RGBA', ''); t.links.new(total, o.inputs[0])
    outs.append((o, kind))
s.render.compositor_device = 'CPU'
T0 = time.time(); s.cycles.use_denoising = False; bpy.ops.render.render(); print(name, '%.0fs' % (time.time() - T0), flush=True)
if not near and lit != 'idle' and not c:  # the same once more, only the opening and without the leaves: the game turns those itself
    for h in HINGES:
        for o in h.children_recursive: o.hide_render = True
    r = s.render; r.use_border = r.use_crop_to_border = True; r.border_min_x, r.border_min_y, r.border_max_x, r.border_max_y = place[lit]['open']
    for o, kind in outs: o.file_name = f'{name}-way-{kind}{tail}'
    bpy.ops.render.render(); print(name, 'way', flush=True)
