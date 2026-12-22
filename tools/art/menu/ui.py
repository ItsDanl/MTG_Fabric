import sys; import os; ART=os.environ.get('MENU_ART','.'); sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); from lib import *
from math import *
k=sys.argv[1]; Q=float(sys.argv[2])
def lights(p=1,o=1): area((o*2.5,-6,4),(0,0,0),2.5,360*p,(1,.9,.76)); area((-5,-5,1),(0,0,0),4,110*p,(.75,.88,1))
def cut(w,h,c): return [(-w,-h+c),(-w,h-c),(-w+c,h),(w-c,h),(w,h-c),(w,-h+c),(w-c,-h),(-w+c,-h)]
if k in('btn','btnh'):
    s=reset(int(1040*Q),int(300*Q),64,ortho=5.2,env=.5); m=M(); w,h,c=2.42,.60,.2
    prism(cut(w+.09,h+.09,c+.035),-.03,.3,m['obs'],bev=.02)
    prism(cut(w+.035,h+.035,c+.015),-.09,.1,m['gold'],holes=[cut(w-.005,h-.005,c)[::-1]],bev=.012)
    j=mat('jb',(.085,.40,.235),(.20,.60,.40),.8,.2,bump=.05,bscale=2.5,coat=.7,sss=.15,emit=((.06,.5,.27),.35 if k=='btnh' else .12))
    prism(cut(w-.01,h-.01,c),-.17,.1,j,bev=.055,seg=5); lights(1.25 if k=='btnh' else 1)
elif k=='slab':
    s=reset(int(1200*Q),int(1000*Q),48,ortho=12,env=.35); m=M(); w,h=5.92,4.92
    o=mat('os',(.0045,.007,.006),(.0085,.013,.0115),.35,.42,bump=.12,bscale=2.2,vein=(.013,.02,.0175),coat=.1)
    prism([(-w,-h),(-w,h),(w,h),(w,-h)],-.2,.1,o,bev=.06,seg=3)
    for a,p,c in(((.75,.35,.3),1.1,(1,.92,.8)),((.5,-.6,-.3),.5,(.8,.9,1))):
        l=bpy.data.lights.new('s','SUN'); l.energy=p; l.color=c; l.angle=.6; o=bpy.data.objects.new('s',l); s.collection.objects.link(o); o.rotation_euler=(a[0],a[1],0)
elif k in('stoneb','ivoryb'): # the large ones, for a choice with a few words on it
    s=reset(int(700*Q),int(500*Q),64,ortho=7.0,env=.5); m=M(); w,h=3.44,2.44
    c=dict(stoneb=((.022,.033,.029),(.040,.055,.049)),ivoryb=((.52,.43,.31),(.72,.63,.50)))[k]
    prism([(-w,-h),(-w,h),(w,h),(w,-h)],-.10,.1,mat('st',*c,.8,.42,bump=.12,bscale=3,coat=.1),bev=.035,seg=4)
    for a,p,c in(((.75,.35,.3),1.5,(1,.95,.88)),((.5,-.6,-.3),.8,(.85,.93,1))):
        l=bpy.data.lights.new('s','SUN'); l.energy=p; l.color=c; l.angle=.6; o=bpy.data.objects.new('s',l); s.collection.objects.link(o); o.rotation_euler=(a[0],a[1],0)
elif k in('stone','stoneh','ivory','field','danger'):
    s=reset(int(600*Q),int(180*Q),64,ortho=3.0,env=.5); m=M(); w,h=1.44,.39
    B=[(-w,-h),(-w,h),(w,h),(w,-h)]
    if k=='field':
        I=[(-w+.03,-h+.03),(-w+.03,h-.03),(w-.03,h-.03),(w-.03,-h+.03)]
        prism(B,-.05,.15,mat('fr',(.03,.04,.037),(.06,.075,.07),2,.45,bump=.1,bscale=8),holes=[I[::-1]],bev=.01); prism(I,.03,.15,mat('fi',(.004,.006,.005),(.007,.01,.009),2,.5,bump=.08,bscale=6))
    else:
        c=dict(stone=((.022,.033,.029),(.040,.055,.049)),stoneh=((.045,.066,.058),(.075,.10,.09)),danger=((.05,.010,.010),(.09,.02,.018)),ivory=((.52,.43,.31),(.72,.63,.50)))[k]
        prism(B,-.10,.1,mat('st',*c,1.4,.42,bump=.12,bscale=5,coat=.15),bev=.028,seg=4)
    lights(1.1)
elif k=='mark':
    s=reset(int(220*Q),int(120*Q),64,ortho=2.2,env=.6); m=M(); c=crystal(0,0,0,.2,1.5,m['gem'],n=5); c.rotation_euler=(0,pi/2,0); lights(.8)
elif k in('on','off'):
    s=reset(int(240*Q),int(130*Q),64,ortho=2.4,env=.55); m=M(); on=k=='on'; m['bone']=mat('pb',(.55,.46,.34),(.74,.65,.52),1.2,.4,bump=.05,coat=.3)
    def pill(w,r,n=16): return [(-w+r*cos(pi/2+pi*i/n),r*sin(pi/2+pi*i/n)) for i in range(n+1)]+[(w+r*cos(-pi/2+pi*i/n),r*sin(-pi/2+pi*i/n)) for i in range(n+1)]
    P=pill(.55,.46); I=pill(.55,.39)
    prism(P,-.05,.2,m['bone' if on else 'bronze'],holes=[I[::-1]],bev=.02)
    prism(I,.08,.2,mat('t',(.03,.27,.15),(.07,.42,.25),1.5,.2,bump=.02,coat=.6) if on else m['black'])
    bpy.ops.mesh.primitive_cylinder_add(vertices=64,radius=.33,depth=.24,location=(.55*(1 if on else -1),-.06,0),rotation=(pi/2,0,0)); add(bpy.context.object,m['bone'],bev=.05,seg=5)
    lights(1)
elif k=='knob':
    s=reset(int(120*Q),int(120*Q),64,ortho=1.2,env=.6); m=M(); m['bone']=mat('pb',(.55,.46,.34),(.74,.65,.52),1.2,.4,bump=.05,coat=.3)
    bpy.ops.mesh.primitive_cylinder_add(vertices=64,radius=.5,depth=.25,rotation=(pi/2,0,0)); add(bpy.context.object,m['bone'],bev=.07,seg=5)
    crystal(0,-.12,0,.12,.5,m['gem'],n=4); lights(1)
elif k in('win','lose'):
    s=reset(int(1100*Q),int(1100*Q),64,ortho=3.3,env=.5 if k=='win' else .4); m=M(); win=k=='win'; g=m['gold'] if win else mat('iron',(.05,.055,.056),(.16,.17,.17),4,.5,metal=1,bump=.4,bscale=14)
    random.seed(3)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=96,ring_count=64,radius=.74); o=bpy.context.object; o.scale=(1,.28,1); add(o,m['black'],smooth=True)
    tube([(.80*cos(i/64*2*pi),-.05,.80*sin(i/64*2*pi)) for i in range(64)],.062,g,cyc=True)
    tube([(.905*cos(i/64*2*pi),0,.905*sin(i/64*2*pi)) for i in range(64)],.026,m['bone'] if win else g,cyc=True)
    for i in range(48):
        a=i/48*2*pi; big=i%4==0; mid=i%4==2; L=(.58 if big else .38 if mid else .2)
        if not win and random.random()<.38: L*=.35
        w=.055 if big else .042 if mid else .028; r0=.92
        o=mesh('ray',[(-w,0,r0),(0,-.075,r0),(w,0,r0),(0,.03,r0),(0,0,r0+L)],[(0,1,4),(1,2,4),(2,3,4),(3,0,4)],g); o.rotation_euler=(0,a,0)
    if win:
        crystal(0,-.36,0,.2,1.12,m['gem']) 
    else:
        for sx,rz in((-.13,.3),(.15,-.42)):
            c=crystal(0,0,0,.15,.62,mat('dead',(.012,.02,.018),(.03,.05,.043),3,.25,bump=.3),n=5); c.location=(sx,-.36,.18*(1 if sx<0 else -1)); c.rotation_euler=(0,rz,0)
    lights(1.0 if win else .9)
elif k=='logo':
    s=reset(int(1500*Q),int(240*Q),64,ortho=7.5,env=.5,cam=(0,-12,0)); m=M(); text('MTG FABRIC',.92,0,0,-.32,mat('iv',(.62,.53,.41),(.84,.77,.65),3,.42,bump=.12,vein=(.5,.4,.28)),ext=.05,bev=.022,sp=1.12); lights(1.3)
shot(f'{ART}/r/{k}.png')
