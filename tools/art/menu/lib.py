import os; ART=os.environ.get('MENU_ART','.') # where EclipseHome.png is and the r/ folder for finished pictures
import bpy,math,random,sys,time
from mathutils import Vector
def reset(w,h,samples=48,ortho=None,cam=(0,-12,0),look=(0,0,0),lens=85,env=.55,exp=0):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s=bpy.context.scene; s.render.engine='CYCLES'; s.cycles.device='CPU'; s.cycles.samples=samples
    s.cycles.use_denoising=True; s.cycles.denoiser='OPENIMAGEDENOISE'; s.cycles.use_adaptive_sampling=True
    s.cycles.max_bounces=6; s.cycles.caustics_reflective=False; s.cycles.caustics_refractive=False
    s.render.resolution_x=w; s.render.resolution_y=h; s.render.film_transparent=True
    s.view_settings.view_transform='AgX'; s.view_settings.look='AgX - Medium High Contrast'; s.view_settings.exposure=exp
    s.render.image_settings.file_format='PNG'; s.render.image_settings.color_mode='RGBA'
    c=bpy.data.cameras.new('c'); o=bpy.data.objects.new('c',c); s.collection.objects.link(o); s.camera=o
    o.location=cam; o.rotation_euler=(Vector(look)-Vector(cam)).to_track_quat('-Z','Y').to_euler()
    if ortho: c.type='ORTHO'; c.ortho_scale=ortho
    else: c.lens=lens
    wd=bpy.data.worlds.new('w'); s.world=wd; wd.use_nodes=True; n=wd.node_tree
    bg=n.nodes.get('Background') or n.nodes.new('ShaderNodeBackground')
    if not n.nodes.get('World Output'):
        out=n.nodes.new('ShaderNodeOutputWorld'); n.links.new(bg.outputs[0],out.inputs[0])
    t=n.nodes.new('ShaderNodeTexEnvironment'); t.image=bpy.data.images.load(os.path.join(ART,'EclipseHome.png')); n.links.new(t.outputs[0],bg.inputs[0]); bg.inputs[1].default_value=env
    return s
def area(loc,look,size,power,col=(1,1,1)):
    l=bpy.data.lights.new('a','AREA'); l.size=size; l.energy=power; l.color=col; o=bpy.data.objects.new('a',l); bpy.context.scene.collection.objects.link(o)
    o.location=loc; o.rotation_euler=(Vector(look)-Vector(loc)).to_track_quat('-Z','Y').to_euler(); return o
def mat(name,c1,c2,scale=3,rough=.4,metal=0,bump=.15,bscale=12,vein=None,coat=0,emit=None,trans=0,sss=0,detail=8,ior=1.5):
    m=bpy.data.materials.new(name); m.use_nodes=True; N=m.node_tree.nodes; L=m.node_tree.links
    b=next(n for n in N if n.type=='BSDF_PRINCIPLED'); g=N.new('ShaderNodeTexCoord')
    n=N.new('ShaderNodeTexNoise'); n.inputs['Scale'].default_value=scale; n.inputs['Detail'].default_value=detail; n.inputs['Distortion'].default_value=.6; L.new(g.outputs['Object'],n.inputs['Vector'])
    r=N.new('ShaderNodeValToRGB'); r.color_ramp.elements[0].position=.3; r.color_ramp.elements[1].position=.7
    r.color_ramp.elements[0].color=(*c1,1); r.color_ramp.elements[1].color=(*c2,1); L.new(n.outputs[0],r.inputs[0]); col=r.outputs[0]
    if vein:
        v=N.new('ShaderNodeTexNoise'); v.inputs['Scale'].default_value=scale*.8; v.inputs['Detail'].default_value=6; v.inputs['Distortion'].default_value=1.4; L.new(g.outputs['Object'],v.inputs['Vector'])
        q=N.new('ShaderNodeValToRGB'); e=q.color_ramp.elements; e[0].position=.485; e[0].color=(0,0,0,1); e[1].position=.515; e[1].color=(0,0,0,1); k=e.new(.5); k.color=(1,1,1,1); L.new(v.outputs[0],q.inputs[0])
        x=N.new('ShaderNodeMix'); x.data_type='RGBA'; L.new(q.outputs[0],x.inputs[0]); L.new(col,x.inputs[6]); x.inputs[7].default_value=(*vein,1); col=x.outputs[2]
    L.new(col,b.inputs['Base Color'])
    b.inputs['Metallic'].default_value=metal; b.inputs['IOR'].default_value=ior
    n2=N.new('ShaderNodeTexNoise'); n2.inputs['Scale'].default_value=bscale; n2.inputs['Detail'].default_value=10; L.new(g.outputs['Object'],n2.inputs['Vector'])
    mr=N.new('ShaderNodeMapRange'); mr.inputs['To Min'].default_value=max(.02,rough-.13); mr.inputs['To Max'].default_value=rough+.13; mr.inputs['From Min'].default_value=.3; mr.inputs['From Max'].default_value=.7; L.new(n2.outputs[0],mr.inputs[0]); L.new(mr.outputs[0],b.inputs['Roughness'])
    if bump:
        bp=N.new('ShaderNodeBump'); bp.inputs['Strength'].default_value=bump; bp.inputs['Distance'].default_value=.04; L.new(n2.outputs[0],bp.inputs['Height']); L.new(bp.outputs[0],b.inputs['Normal'])
    b.inputs['Coat Weight'].default_value=coat; b.inputs['Coat Roughness'].default_value=.08
    b.inputs['Transmission Weight'].default_value=trans
    if sss: b.inputs['Subsurface Weight'].default_value=sss; b.inputs['Subsurface Radius'].default_value=(.08,.25,.14); b.inputs['Subsurface Scale'].default_value=.4
    if emit: b.inputs['Emission Color'].default_value=(*emit[0],1); b.inputs['Emission Strength'].default_value=emit[1]
    return m
def M():
    return dict(obs=mat('obs',(.004,.007,.006),(.012,.018,.016),2,.34,bump=.25,bscale=7,vein=(.03,.045,.04),coat=.25),
     bone=mat('bone',(.50,.40,.29),(.72,.63,.50),2.2,.55,bump=.22,bscale=16,vein=(.36,.27,.18)),
     gold=mat('gold',(.42,.24,.08),(.72,.47,.19),4,.32,metal=1,bump=.12,bscale=20),
     bronze=mat('bronze',(.12,.075,.035),(.34,.21,.10),4,.42,metal=1,bump=.2,bscale=18),
     jade=mat('jade',(.03,.25,.13),(.10,.50,.29),3,.16,bump=.03,vein=(.35,.75,.52),coat=.6,sss=.25),
     gem=mat('gem',(.004,.12,.05),(.02,.34,.16),2,.07,bump=0,trans=.25,emit=((.01,.30,.12),.25),coat=.6,ior=1.6),
     plate=mat('plate',(.58,.48,.36),(.70,.60,.47),1.0,.5,bump=.05,bscale=10),
     black=mat('black',(.002,.002,.002),(.008,.008,.008),2,.18,bump=.05,coat=.5))
def add(o,m,bev=0,seg=3,smooth=False):
    if o.data.materials: o.data.materials[0]=m
    else: o.data.materials.append(m)
    if bev:
        b=o.modifiers.new('b','BEVEL'); b.width=bev; b.segments=seg; b.limit_method='ANGLE'; b.angle_limit=.6
    if smooth: 
        for p in o.data.polygons: p.use_smooth=True
    return o
def mesh(name,v,f,m,**k):
    d=bpy.data.meshes.new(name); d.from_pydata(v,[],f); d.update(); o=bpy.data.objects.new(name,d); bpy.context.scene.collection.objects.link(o); return add(o,m,**k)
def prism(pts,y0,y1,m,holes=None,**k):
    """extrude an outline in the XZ plane from y0 (front) to y1"""
    c=bpy.data.curves.new('p','CURVE'); c.dimensions='2D'; c.fill_mode='BOTH'
    for ps in [pts]+(holes or []):
        s=c.splines.new('POLY'); s.points.add(len(ps)-1); s.use_cyclic_u=True
        for i,(x,z) in enumerate(ps): s.points[i].co=(x,z,0,1)
    b=k.pop('bev',0); c.extrude=max((y1-y0)/2-b,.0001); c.bevel_depth=b; c.bevel_resolution=k.pop('seg',2); c.offset=-b
    o=bpy.data.objects.new('p',c); bpy.context.scene.collection.objects.link(o); o.rotation_euler=(math.pi/2,0,0); o.location=(0,(y0+y1)/2,0); c.materials.append(m); return o
def tube(pts,rad,m,cyc=False,res=6,bez=True):
    c=bpy.data.curves.new('t','CURVE'); c.dimensions='3D'; c.bevel_depth=1; c.bevel_resolution=res; c.use_fill_caps=True
    s=c.splines.new('NURBS' if bez else 'POLY'); s.points.add(len(pts)-1); s.use_cyclic_u=cyc
    if bez: s.order_u=4; s.use_endpoint_u=not cyc; s.resolution_u=8
    for i,p in enumerate(pts): s.points[i].co=(*p,1); s.points[i].radius=rad[i] if hasattr(rad,'__len__') else rad
    o=bpy.data.objects.new('t',c); bpy.context.scene.collection.objects.link(o); c.materials.append(m); return o
def crystal(x,y,z,r,h,m,top=.62,n=6,tw=.3):
    v=[(x,y,z+h*.5)]; 
    for zz,rr in((h*.12,r),(-h*.10,r*.92)):
        v+=[(x+rr*math.cos(tw+i*2*math.pi/n),y+rr*math.sin(tw+i*2*math.pi/n),z+zz) for i in range(n)]
    v.append((x,y,z-h*.5)); f=[(0,1+i,1+(i+1)%n) for i in range(n)]+[(1+i,1+n+i,1+n+(i+1)%n,1+(i+1)%n) for i in range(n)]+[(1+2*n,1+n+(i+1)%n,1+n+i) for i in range(n)]
    return mesh('c',v,f,m,bev=r*.05,seg=1)
def text(t,size,x,y,z,m,ext=.02,bev=.006,font=os.path.join(os.path.dirname(os.path.abspath(__file__)),'../../../unity/Assets/MTGFabric/Resources/Fonts/Cinzel.ttf'),sp=1.08,align='CENTER'):
    c=bpy.data.curves.new('x','FONT'); c.body=t; c.font=bpy.data.fonts.load(font); c.size=size; c.extrude=ext; c.bevel_depth=bev; c.bevel_resolution=2; c.align_x=align; c.space_character=sp
    o=bpy.data.objects.new('x',c); bpy.context.scene.collection.objects.link(o); o.rotation_euler=(math.pi/2,0,0); o.location=(x,y,z); c.materials.append(m); return o
def shot(path):
    t=time.time(); bpy.context.scene.render.filepath=path; bpy.ops.render.render(write_still=True); print(path,'%.0fs'%(time.time()-t),flush=True)
