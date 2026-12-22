import sys; import os; ART=os.environ.get('MENU_ART','.'); sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); from lib import *
from math import *
kind=sys.argv[1]; lit=sys.argv[2]=='1'; q=float(sys.argv[3]) if len(sys.argv)>3 else 1
s=reset(int(760*q),int(1560*q),int(56),cam=(0,-15.5,2.3),look=(0,0,2.3),lens=88,env=.5 if lit else .3)
m=M()
def arch(w,base,spring,rz,n=40): return [(-w,base)]+[(-w*cos(pi*i/n),spring+rz*sin(pi*i/n)) for i in range(n+1)]+[(w,base)]
S=3.45
prism(arch(1.10,S-.02,S,1.18)+arch(.97,S-.02,S,1.05)[::-1],-.24,.35,m['bone'],bev=.02)
prism(arch(1.0,S-.02,S,1.08)+arch(.92,S-.02,S,1.0)[::-1],-.14,.35,m['bone'],bev=.014)
def box(x,z0,w,h,y0,mm,bev=.014,y1=.35):
    bpy.ops.mesh.primitive_cube_add(size=1,location=(x,(y0+y1)/2,z0+h/2)); o=bpy.context.object; o.scale=(w,y1-y0,h); bpy.ops.object.transform_apply(location=False,scale=True); return add(o,mm,bev=bev)
for g in(-1,1):
    box(g*1.03,.0,.22,S,-.18,m['bone']); 
    for k in(-1,0,1): box(g*1.03+k*.058,.34,.034,S-.62,-.215,m['bone'],bev=.012)
    for z,h,w,y in((0,.16,.32,-.30),(.16,.07,.27,-.25),(S-.17,.05,.26,-.24),(S-.10,.10,.33,-.30)): box(g*1.03,z,w,h,y,m['bone'],bev=.02)
tube([(x,-.13,z) for x,z in arch(.905,.0,S,.985)],.013,m['gold'],bez=False)
half=[(.006,0)]+[(.006,S+1.03)]+[(.95*sin(pi/2*i/24),S+1.03*cos(pi/2*i/24)) for i in range(1,25)]+[(.95,0)]
for g in(-1,1): prism([(g*x,z) for x,z in half][::g],-.03,.3,m['obs'],bev=.012)
# recessed door panels outlined with a fine gold bead
for g in(-1,1):
    for z0,z1 in((.28,1.35),):
        tube([(g*.13,-.035,z0),(g*.80,-.035,z0),(g*.80,-.035,z1),(g*.13,-.035,z1)],.009,m['gold'],cyc=True,bez=False)
        prism([(g*.19,z0+.06),(g*.74,z0+.06),(g*.74,z1-.06),(g*.19,z1-.06)][::g],-.075,.0,m['obs'],bev=.03)
# the ivory name plate, held by four gold pins
box(0,1.535,1.46,.33,-.115,m['bone'],bev=.022,y1=0); box(0,1.565,1.37,.27,-.122,m['plate'],bev=.008,y1=0)
for g in(-1,1):
    for z in(1.585,1.815):
        bpy.ops.mesh.primitive_uv_sphere_add(radius=.018,location=(g*.70,-.125,z)); add(bpy.context.object,m['gold'],smooth=True)
crystal(0,-.30,S+1.13,.095,.5,m['gem'])
box(0,-.1,2.5,.1,-.42,m['bone'],bev=.02)
Z=3.12; Y=-.42
if kind=='commander':
    R=.5; z0=Z-.42
    for zz,rr in((0,.032),(.2,.022)): tube([(R*cos(i/32*2*pi),Y+R*.62*sin(i/32*2*pi),z0+zz) for i in range(32)],rr,m['gold'],cyc=True)
    n=72; v=[]; 
    for zz in(0,.2): v+=[((R-.012)*cos(i/n*2*pi),Y+(R-.012)*.62*sin(i/n*2*pi),z0+zz) for i in range(n)]
    mesh('band',v,[(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)],m['bronze'],smooth=True)
    P=10
    for i in range(P):
        a=-pi/2+i/P*2*pi; big=i%2==0; h=(.86 if i==0 else .7) if big else .4; x,y=R*cos(a),Y+R*.62*sin(a)
        ox=x*1.22; tx,ty=-sin(a),.62*cos(a); L=hypot(tx,ty); tx/=L;ty/=L; w=.13 if big else .085; nx,ny=cos(a),sin(a)
        zz=z0+.2; v=[(x-tx*w,y-ty*w,zz),(x+nx*.05,y+ny*.05,zz),(x+tx*w,y+ty*w,zz),(x-nx*.03,y-ny*.03,zz),
           (x*1.06-tx*w*.55,y-ty*w*.55,zz+h*.42),(x*1.06+nx*.075,y+ny*.07,zz+h*.42),(x*1.06+tx*w*.55,y+ty*w*.55,zz+h*.42),(x*1.06-nx*.02,y-ny*.02,zz+h*.42),(ox,y+ny*.05,zz+h)]
        f=[(j,(j+1)%4,4+(j+1)%4,4+j) for j in range(4)]+[(4+j,4+(j+1)%4,8) for j in range(4)]
        mesh('sp',v,f,m['gold'],bev=.006,seg=1)
        if sin(a)<.1:
            g=crystal(x*1.05,y-.07,z0+.1,.062 if big else .036,.2 if big else .12,m['gem'])
            if i==0: crystal(0,y-.13,z0+.46,.09,.38,m['gem'])
elif kind=='overlord':
    random.seed(4)
    # eyeless bone mask
    bpy.ops.mesh.primitive_uv_sphere_add(segments=96,ring_count=64,location=(0,0,0)); o=bpy.context.object
    for v in o.data.vertices:
        x,y,z=v.co; w=.36*(1-.62*max(0,-z)**1.2)*(1-.25*max(0,z)**3); r=1
        ridge=.10*exp(-(x/.07)**2)+.045*exp(-((abs(x)-.34-.12*z)/.05)**2)+.04*exp(-((abs(x)-.62-.12*z)/.05)**2)
        socket=-.10*exp(-((abs(x)-.18-.1*z)/.06)**2)-.07*exp(-((abs(x)-.48-.12*z)/.05)**2)
        crack=-.10*exp(-(x/.03)**2)*(z<-.45)
        v.co=(x*w*1.05,(y*.23-(ridge+socket+crack)*(y<0)),z*.68)
    o.location=(0,Y,Z+.16); add(o,m['bone'],smooth=True)
    for sgn in(-1,1):
        for i in range(8):
            a=.12+i*.30; L=.62+.25*random.random()
            pts=[]
            for t in range(12):
                u=t/11; ang=-pi/2+sgn*(a+ (2.3-.2*i)*u**1.6*(1 if i%2 else -.55)); 
                if not pts: p=[sgn*(.05+.04*i),Y+.03+.02*i,Z-.22+.05*i]
                else: p=[pts[-1][0]+cos(ang)*L/9,pts[-1][1]-.012*sin(u*6+i),pts[-1][2]+sin(ang)*L/9]
                pts.append(p)
            tube(pts,[.078*(1-t/11)**.8+.006 for t in range(12)],m['flesh'] if 'flesh' in m else m.setdefault('flesh',mat('flesh',(.035,.018,.03),(.17,.055,.07),5,.35,bump=.5,bscale=22,coat=.4)))
    # floating black shards for a crown
    for i in range(7):
        a=pi/2+(i-3)*.36; r=.80+.05*(i%2); c=crystal(0,0,0,.075-.012*abs(i-3)*.5,.62-.07*abs(i-3),m['black'],n=4); c.location=(r*cos(a)*.86,Y+.02,Z+.2+r*sin(a)*.86); c.rotation_euler=(0,pi/2-a,0)
else:
    def ring(R,r,rx,rz,mm,tick=0):
        o=tube([(R*cos(i/48*2*pi),0,R*sin(i/48*2*pi)) for i in range(48)],r,mm,cyc=True); o.location=(0,Y,Z); o.rotation_euler=(rx,0,rz); 
        for i in range(tick):
            a=i/tick*2*pi; bpy.ops.mesh.primitive_cube_add(size=1,location=(0,0,0)); k=bpy.context.object; k.scale=(.012,.05,.075 if i%3 else .12); k.parent=o; k.location=(R*cos(a),0,R*sin(a)); k.rotation_euler=(0,pi/2-a,0); add(k,mm)
    ring(.70,.036,0,0,m['bronze'],36); ring(.62,.017,0,0,m['gold']); ring(.585,.024,.95,.35,m['gold']); ring(.52,.02,1.25,-.75,m['bronze']); ring(.44,.017,.5,1.05,m['gold'])
    bpy.ops.mesh.primitive_uv_sphere_add(segments=64,ring_count=32,radius=.2,location=(0,Y,Z)); add(bpy.context.object,m['black'],smooth=True)
    tube([(.21*cos(i/32*2*pi),Y-.02,Z+.21*sin(i/32*2*pi)) for i in range(32)],.016,m['gold'],cyc=True)
    for a,L,mm in((.5,1.0,m['gem']),):
        c=crystal(0,0,0,.055,1.75,mm,n=4); c.location=(0,Y-.26,Z); c.rotation_euler=(0,a,0)
area((3.2,-3.5,6.5),(0,0,2.6),1.6,520 if lit else 170,(1,.86,.68)); area((-4,-6,3),(0,0,2),4,150 if lit else 60,(.72,.86,1))
area((-2.6,-1.2,5.2),(0,-.3,2.8),1,150 if lit else 40,(1,.9,.75))
shot(f'{ART}/r/gate-{kind}-{int(lit)}.png')
