"""The marble moulding round every panel (Resources/Menu/frame), cut from the doors' own stone and lit like them. Env MENU_ART; python frame.py"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from lib import *
N = 1024; s = reset(N, N, 64, ortho=10.24, env=.10, exp=.30)
bone = mat('bone', (.52, .44, .34), (.70, .62, .50), .55, .48, bump=.10, bscale=9); bronze = mat('bronze', (.30, .18, .075), (.42, .265, .12), 1, .36, metal=1, bump=.04)
def frame(a, b, y, mm, bev): prism([(-a, -a), (-a, a), (a, a), (a, -a)], y, .3, mm, holes=[[(-b, -b), (b, -b), (b, b), (-b, b)]], bev=bev)
frame(5.10, 4.86, -.10, bone, .03); frame(4.96, 4.90, -.15, bone, .025); frame(4.885, 4.80, -.03, bone, .02); frame(4.83, 4.80, -.05, bronze, .008)
for a, p, c in (((.85, -.62, 0), 2.6, (1, .90, .76)), ((.4, .7, 0), .5, (.66, .84, 1))):
    l = bpy.data.lights.new('s', 'SUN'); l.energy = p; l.color = c; l.angle = .3; o = bpy.data.objects.new('s', l); s.collection.objects.link(o); o.rotation_euler = a
shot(f'{ART}/r/frame.png')
