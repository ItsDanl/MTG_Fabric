import sys; view,lit,Q,smp=sys.argv[1],sys.argv[2],float(sys.argv[3]),int(sys.argv[4]); import os; ART=os.environ.get('MENU_ART','.'); sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import lib; from lib import *
from math import *
src=open(os.path.join(os.path.dirname(os.path.abspath(__file__)),'gate.py')).read()
a=src.index("def arch"); b=src.index("area((3.2"); body=src[a:b]
KX=dict(commander=-2.95,overlord=.35,campaign=3.65); KR=dict(commander=.16,overlord=0,campaign=-.16)
if view=='wide': RW,RH,UH,zc,cx,D=3440,1440,7.0,2.6,-.95,15.2
elif view=='std': RW,RH,UH,zc,cx,D=2560,1440,7.0,2.6,-.72,15.2
else: RW,RH,UH,zc,cx,D=3440,1440,5.75,2.45,0,13.
UW=UH*RW/RH
if view not in('wide','std'):
    # step up to one gate: it stands 610/2580 of the way across
    cx=0
s=reset(int(RW*Q),int(RH*Q),smp,cam=(cx,-D,1.9),look=(cx,0,1.9),lens=36*D/UW,env=.32,exp=.1)
s.camera.data.shift_y=(zc-1.9)/UW
near=view not in('wide','std')
if near: s.camera.data.shift_x=.5-610/2580
s.render.film_transparent=False
m=M(); C=s.collection
GX=.35 if not near else 0
for kind,x,y,r in([] if view=='empty' else [(view,0,0,0)] if near else [(k,KX[k],.55 if k=='overlord' else 0,KR[k]) for k in KX]):
    old=set(C.objects); exec(body,dict(globals(),kind=kind,m=m,s=s)); e=bpy.data.objects.new('e',None); C.objects.link(e)
    for o in set(C.objects)-old-{e}:
        if o.parent is None: o.parent=e
    e.location=(x,y,0); e.rotation_euler=(0,0,r)
fl=mat('floor',(.006,.011,.009),(.022,.034,.029),.5,.16,bump=.02,bscale=5,vein=(.07,.10,.085),coat=.3)
mesh('floor',[(-40,-14,-.1),(40,-14,-.1),(40,9.5,-.1),(-40,9.5,-.1)],[(0,1,2,3)],fl)
for R,w in((2.4,.03),(5.6,.05),(5.9,.018)): 
    o=tube([(GX+R*1.0*cos(i/64*2*pi),-1.2+R*sin(i/64*2*pi),-.105) for i in range(64)],w,m['gold'],cyc=True,res=3)
# painting far behind; the eclipse stands over the middle gate
W=31 if not near else 27; H=W*941/1672; y=11; ex=GX+(GX-cx)*.72 if not near else 8.2; ez=5.75 if not near else 5.6; x0=ex-.75*W; z1=ez+.225*H
d=mesh('sky',[(x0,y,z1-H),(x0+W,y,z1-H),(x0+W,y,z1),(x0,y,z1)],[(0,1,2,3)],m['black'])
uv=d.data.uv_layers.new(); 
for i,c in enumerate([(0,0),(1,0),(1,1),(0,1)]): uv.data[i].uv=c
sm=bpy.data.materials.new('sky'); sm.use_nodes=True; N=sm.node_tree.nodes; N.clear(); t=N.new('ShaderNodeTexImage'); t.image=bpy.data.images.load(os.path.join(ART,'EclipseHome.png')); e=N.new('ShaderNodeEmission'); e.inputs[1].default_value=1.0; o=N.new('ShaderNodeOutputMaterial'); sm.node_tree.links.new(t.outputs[0],e.inputs[0]); sm.node_tree.links.new(e.outputs[0],o.inputs[0]); d.data.materials[0]=sm
px=x0+W; pw=1.5
for w,yy in((pw,10.7),(pw*.74,10.5)): 
    bpy.ops.mesh.primitive_cube_add(size=1,location=(px,yy,5)); o=bpy.context.object; o.scale=(w,.5,24); bpy.ops.object.transform_apply(location=False,scale=True); add(o,m['bone'],bev=.05)
for k in range(-3,4): 
    bpy.ops.mesh.primitive_cylinder_add(vertices=24,radius=.05,depth=24,location=(px+k*.16,10.24,5)); add(bpy.context.object,m['bone'])
for z in(.3,): 
    bpy.ops.mesh.primitive_cube_add(size=1,location=(px,10.3,z)); o=bpy.context.object; o.scale=(pw*1.35,.9,.9); bpy.ops.object.transform_apply(location=False,scale=True); add(o,m['bone'],bev=.08)
area((px-5,5,7),(px,10.5,4),2,160,(1,.8,.55))
mesh('wall',[(-40,11.2,-12),(40,11.2,-12),(40,11.2,20),(-40,11.2,20)],[(0,1,2,3)],m['black'])
L=(near or lit!='idle') and view!='empty'; k0=view if near else lit
area((5.5,-6,8),(GX,0,2.4),2,1500 if not near else 900,(1,.86,.68)); area((-5,-9,4),(GX,0,2),5,420 if not near else 230,(.75,.88,1))
for x in((-1.3,2.0) if not near else (-1.7,1.7)): area((x,3.2,4.6),(x,-.5,1),1.2,260,(1,.75,.45))
if L:
    gx=0 if near else KX[k0]; gy=.55 if k0=='overlord' and not near else 0; gr=0 if near else KR[k0]
    em=bpy.data.materials.new('e'); em.use_nodes=True; N=em.node_tree.nodes; N.clear(); e=N.new('ShaderNodeEmission'); e.inputs[0].default_value=(1,.55,.18,1); e.inputs[1].default_value=4.5; o=N.new('ShaderNodeOutputMaterial'); em.node_tree.links.new(e.outputs[0],o.inputs[0])
    old=set(C.objects); E=bpy.data.objects.new('E',None); C.objects.link(E)
    mesh('seam',[(-.012,-.034,.02),(.012,-.034,.02),(.012,-.034,4.45),(-.012,-.034,4.45)],[(0,1,2,3)],em)
    mesh('sill',[(-.92,-.05,.0),(.92,-.05,.0),(.92,-.05,.03),(-.92,-.05,.03)],[(0,1,2,3)],em)
    for g in(-1,1): tube([(g*.895,-.13,.05),(g*.895,-.13,3.45)],.016,em,bez=False)
    tube([(.895*cos(pi*i/24),-.13,3.45+.975*sin(pi*i/24)) for i in range(25)],.016,em,bez=False)
    for z,p in((1.2,26),(3.3,42)):
        l=bpy.data.lights.new('p','AREA'); l.size=1.5; l.energy=p*1.0; l.color=(1,.74,.42); o=bpy.data.objects.new('p',l); C.objects.link(o); o.location=(.7,-2.6,z+.6); o.rotation_euler=(Vector((0,0,z))-Vector(o.location)).to_track_quat('-Z','Y').to_euler()
    for o in set(C.objects)-old-{E}: o.parent=E
    E.location=(gx,gy,0); E.rotation_euler=(0,0,gr)
from bpy_extras.object_utils import world_to_camera_view as w2c
import json
if near==False:
    bpy.context.view_layer.update(); out={}
    for k in KX:
        P=[]
        for lx,z in((-1.25,-.1),(1.25,-.1),(-1.25,5.1),(1.25,5.1),(-.9,1.4),(.9,1.4),(0,1.70)):
            yy=.55 if k=='overlord' else 0; v=w2c(s,s.camera,Vector((KX[k]+lx*cos(KR[k]),yy+lx*sin(KR[k]),z))); P.append((round(v.x,4),round(v.y,4)))
        out[k]=P
    json.dump(out,open(f'{ART}/r/{view}.json','w'))
if not near and lit!='idle' and Q>.5:
    xs=[p[0] for p in out[lit][:4]]; r=s.render; r.use_border=True; r.use_crop_to_border=True; r.border_min_x=max(0,min(xs)-.045); r.border_max_x=min(1,max(xs)+.045); r.border_min_y=0; r.border_max_y=1
    json.dump([r.border_min_x,r.border_max_x],open(f'{ART}/r/{view}-{lit}.json','w'))
s.camera.data.dof.use_dof=True; s.camera.data.dof.focus_distance=D-.3; s.camera.data.dof.aperture_fstop=1.6
shot(f'{ART}/r/h-{view}-{lit}'+('' if Q>.5 else '-s')+'.png')
