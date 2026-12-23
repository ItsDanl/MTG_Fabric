import sys, os; ART=os.environ.get('MENU_ART','.'); sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); from lib import *
from math import *
k=sys.argv[1]; Q=float(sys.argv[2])
def lights(p=1,o=1): area((o*2.5,-6,4),(0,0,0),2.5,360*p,(1,.9,.76)); area((-5,-5,1),(0,0,0),4,110*p,(.75,.88,1))
if k=='mark':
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
    s=reset(int(1100*Q),int(1100*Q),64,ortho=3.3,env=.5 if k=='win' else .4); m=M(); win=k=='win'; g=mat('wg',(.66,.47,.22),(.93,.74,.43),3,.34,metal=.45,bump=.12,bscale=9) if win else mat('iron',(.05,.055,.056),(.16,.17,.17),4,.5,metal=1,bump=.4,bscale=14)
    random.seed(3)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=96,ring_count=64,radius=.74); o=bpy.context.object; o.scale=(1,.28,1); add(o,mat('disc',(.003,.005,.0045),(.007,.011,.0095),2,.44,bump=.08,bscale=5),smooth=True)
    if win: tube([(.752*cos(i/64*2*pi),-.03,.752*sin(i/64*2*pi)) for i in range(64)],.013,mat('cor',(1,.7,.35),(1,.8,.5),emit=((1,.66,.30),9)),cyc=True)
    tube([(.80*cos(i/64*2*pi),-.05,.80*sin(i/64*2*pi)) for i in range(64)],.062,m['gold'] if win else g,cyc=True)
    tube([(.905*cos(i/64*2*pi),0,.905*sin(i/64*2*pi)) for i in range(64)],.026,m['bone'] if win else g,cyc=True)
    for i in range(48):
        a=i/48*2*pi; big=i%4==0; mid=i%4==2; L=(.58 if big else .38 if mid else .2)
        if not win and random.random()<.38: L*=.35
        w=.055 if big else .042 if mid else .028; r0=.92
        o=mesh('ray',[(-w,0,r0),(0,-.075,r0),(w,0,r0),(0,.03,r0),(0,0,r0+L)],[(0,1,4),(1,2,4),(2,3,4),(3,0,4)],g); o.rotation_euler=(0,a,0)
    if win:
        gm=mat('hg',(.02,.30,.17),(.05,.50,.30),2,.22,bump=.04,coat=.25); N=gm.node_tree.nodes; K=gm.node_tree.links; b=next(n for n in N if n.type=='BSDF_PRINCIPLED')
        tc=N.new('ShaderNodeTexCoord'); vm=N.new('ShaderNodeMapping'); vm.inputs['Scale'].default_value=(3.4,0,1.25); K.new(tc.outputs['Object'],vm.inputs[0]); ln=N.new('ShaderNodeVectorMath'); ln.operation='LENGTH'; K.new(vm.outputs[0],ln.inputs[0])
        nz=N.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value=9; nz.inputs['Detail'].default_value=6; nz.inputs['Distortion'].default_value=1.5; K.new(tc.outputs['Object'],nz.inputs[0])
        ad=N.new('ShaderNodeMath'); ad.operation='MULTIPLY_ADD'; K.new(nz.outputs[0],ad.inputs[0]); ad.inputs[1].default_value=.7; K.new(ln.outputs['Value'],ad.inputs[2])
        cr=N.new('ShaderNodeValToRGB'); e=cr.color_ramp.elements; e[0].position=.28; e[0].color=(.75,1,.82,1); e[1].position=.95; e[1].color=(0,.03,.015,1); k2=e.new(.5); k2.color=(.10,.78,.42,1); K.new(ad.outputs[0],cr.inputs[0]); K.new(cr.outputs[0],b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value=.62
        n=8; R=.23; V=[(0,-.36,.6),(0,-.36,-.6)]+[(R*cos(i/n*2*pi+.39),-.36+R*sin(i/n*2*pi+.39),(.07 if i%2 else -.05)) for i in range(n)]
        mesh('gem',V,[(0,2+i,2+(i+1)%n) for i in range(n)]+[(1,2+(i+1)%n,2+i) for i in range(n)],gm,bev=.008,seg=2)
        pl=bpy.data.lights.new('gl','POINT'); pl.energy=5; pl.color=(.35,1,.6); pl.shadow_soft_size=.2; po=bpy.data.objects.new('gl',pl); s.collection.objects.link(po); po.location=(0,-.9,0)
    else:
        for sx,rz in((-.13,.3),(.15,-.42)):
            c=crystal(0,0,0,.15,.62,mat('dead',(.012,.02,.018),(.03,.05,.043),3,.25,bump=.3),n=5); c.location=(sx,-.36,.18*(1 if sx<0 else -1)); c.rotation_euler=(0,rz,0)
    lights(1.15 if win else 1.35)
elif k=='logo':
    s=reset(int(1500*Q),int(240*Q),64,ortho=7.5,env=.5,cam=(0,-12,0)); m=M(); text('MTG FABRIC',.92,0,0,-.32,mat('iv',(.62,.53,.41),(.84,.77,.65),3,.42,bump=.12,vein=(.5,.4,.28)),ext=.05,bev=.022,sp=1.12); lights(1.3)
shot(f'{ART}/r/{k}.png')
