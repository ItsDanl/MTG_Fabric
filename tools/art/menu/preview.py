"""Draws the hall with the game's own light, without Unity: python preview.py <out.jpg> <width> [name=value ...]
It takes the part between BEGIN and END out of Fx/Hall.shader and runs it as GLSL. Needs: pip install moderngl pillow numpy.
Values: view=entrance|modes|near  time=3  eye=.2,0  open=1,0,0  stuff=<picture> form=<picture> part=x,y,w,h"""
import os, re, sys
import moderngl, numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); RES = os.path.join(HERE, '../../../unity/Assets/MTGFabric/Resources')
UW, UH = 7.3 * 3440 / 1440, 7.3
NEAR = 5.9 * 3440 / 1440
VIEWS = dict(
    entrance=dict(view=(0, UW, UH, 2.72), lamps=[(x, -.63, 2.57) for x in (-8.6, -5.25, 5.25, 8.65)], doors=[(-2.95, 1.14, 2.85), (2.95, 1.14, 2.85)], key=4.61, rest=(0, 5.6, .42, 0),
                  windows=[(0, 1.05, .98, 3.75), (6.95, 1.05, .98, 3.75)], out=[(1253, 200 - .02 * 176, 1, 1), (745, 420 - .6 * 176, 1, .9), (905, 600, 1, 1), (790, 500, 1, 1)]),
    modes=dict(view=(0, UW, UH, 2.72), lamps=[(x, -.63, 2.57) for x in (-8.6, -5.25, -1.65, 1.65, 5.25, 8.65)], doors=[(-3.3, 1, 2.75), (0, 1, 2.75), (3.3, 1, 2.75)], key=4.25,
               windows=[(0, 0, 0, 0), (6.95, 1.05, .98, 3.75)], out=[(0, 0, 1, 1), (745, 420, 1, .9), (905, 600, 1, 1), (1545, 560, 1, .8), (790, 500, -1, 1)]))

def shader():
    code = open(os.path.join(RES, 'Fx/Hall.shader')).read(); code = code[code.index('//BEGIN'):code.index('//END')]
    code = code.replace('static const float ', 'const float ').replace('shine(', 'shine_(')
    code = re.sub(r'tex2Dlod\((\w+), float4\(', r'lod4(\1, vec4(', code); code = re.sub(r'\bfloat([234])\b', r'vec\1', code)
    return '''#version 430
#define lerp mix
#define frac fract
#define atan2 atan
#define saturate(x) clamp(x, 0.0, 1.0)
#define tex2D texture
vec4 lod4(sampler2D s, vec4 p) { return textureLod(s, p.xy, p.w); }
uniform sampler2D _MainTex, _Form, _World, _Clouds, _Gems; uniform vec4 _View, _Eye, _Part, _Power, _Lamp[6], _Door[3], _Key[3], _Rest, _Window[2], _Outside[5];
in vec2 at; out vec4 result;
''' + code + 'void main() { result = vec4(shine_(hall(at, at, vec4(0, 0, 0, 1), gl_FragCoord.xy).rgb), 1); }'

def pad(a, n, k=4): a = [tuple(x) + (0,) * (k - len(x)) for x in a]; return a + [(0,) * k] * (n - len(a))
def open_picture(path): i = Image.open(path); i = i if i.mode == 'RGBA' else i.convert('RGB'); return np.asarray(i.transpose(Image.FLIP_TOP_BOTTOM))

class Hall:
    def __init__(self):
        self.c = moderngl.create_context(standalone=True, backend='egl')
        self.p = self.c.program(vertex_shader='#version 430\nin vec2 q; out vec2 at; uniform vec4 crop; void main() { at = crop.xy + q * crop.zw; gl_Position = vec4(q * 2 - 1, 0, 1); }', fragment_shader=shader())
        self.v = self.c.vertex_array(self.p, [(self.c.buffer(np.float32([0, 0, 1, 0, 0, 1, 1, 1]).tobytes()), '2f', 'q')])
        self.t = {}; [self.texture(2 + i, open_picture(os.path.join(RES, f'Menu/{n}.bytes'))) for i, n in enumerate(('world', 'world-clouds', 'world-gems'))]
    def texture(self, slot, a):
        t = self.c.texture((a.shape[1], a.shape[0]), a.shape[2], a.tobytes(), alignment=1); t.build_mipmaps(); t.filter = (moderngl.LINEAR_MIPMAP_LINEAR, moderngl.LINEAR); t.repeat_x = t.repeat_y = False; t.use(slot); self.t[slot] = t
    def set(self, k, v):
        if k in self.p: self.p[k].value = v
    def draw(self, w, h, view, time=3., eye=(0, 0), opened=(0, 0, 0), part=(0, 0, 1, 1), crop=(0, 0, 1, 1), power=(1, 1, 1, 1), flick=1., hover=(0, 0, 0)):
        s = VIEWS[view]; S = self.set
        for i, k in enumerate(('_MainTex', '_Form', '_World', '_Clouds', '_Gems')): S(k, i)
        S('crop', crop); S('_View', s['view']); S('_Eye', (*eye, time, 10)); S('_Part', part); S('_Power', power)
        S('_Lamp', pad([(*l, flick) for l in s['lamps']], 6)); S('_Window', pad(s['windows'], 2)); S('_Outside', pad(s['out'], 5))
        S('_Door', pad([(*d, o) for d, o in zip(s['doors'], opened)], 3)); S('_Key', pad([(d[0], s['key'], 1 + .5 * o + .35 * g, s['key']) for d, o, g in zip(s['doors'], opened, hover)], 3))
        S('_Rest', s.get('rest', (0, 0, 0, 0)))
        f = self.c.simple_framebuffer((w, h), 3); f.use(); self.v.render(moderngl.TRIANGLE_STRIP)
        a = np.frombuffer(f.read(components=3, alignment=1), np.uint8).reshape(h, w, 3)[::-1]; f.release(); return Image.fromarray(a)

if __name__ == '__main__':
    o = dict(a.split('=', 1) for a in sys.argv[3:]); nums = lambda k, d: tuple(map(float, o[k].split(','))) if k in o else d
    H = Hall(); H.texture(0, open_picture(o['stuff'])); H.texture(1, open_picture(o['form']))
    crop = nums('crop', (0, 0, 1, 1)); w = int(sys.argv[2])
    H.draw(w, round(w * crop[3] / crop[2] * 1440 / 3440), o.get('view', 'entrance'), float(o.get('time', 3)), nums('eye', (0, 0)), nums('open', (0, 0, 0)), nums('part', (0, 0, 1, 1)), crop, nums('power', (1, 1, 1, 1))).save(sys.argv[1], quality=92)
