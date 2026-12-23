"""Two pictures of a view without any light in them:
  <name>-stuff   the colours of its materials, and what soft light from everywhere would show: darker in corners
  <name>-form    red and blue: which way a surface faces (right, up); green: how far it stands out of the wall (pack_shape.py; 0 = the floor,
                 full green = the world outside)."""
import os
import bpy, numpy as np
ART = os.environ.get('MENU_ART', os.path.join(os.path.dirname(os.path.abspath(__file__)), 'out'))

def render(s, vl, name, tail):
    for o in list(s.collection.all_objects):
        if o.type == 'LIGHT': o.hide_render = True
    for q in bpy.data.materials:  # the world outside is not part of the hall: a hole
        if q.name.startswith('beyond'):
            N = q.node_tree.nodes; N.clear(); h, o = N.new('ShaderNodeHoldout'), N.new('ShaderNodeOutputMaterial'); q.node_tree.links.new(h.outputs[0], o.inputs[0])
    s.render.film_transparent = True; s.cycles.max_bounces = 0; s.cycles.use_denoising = False
    s.world.light_settings.distance = 1.6; s.render.compositor_device = 'CPU'
    vl.use_pass_diffuse_color = vl.use_pass_glossy_color = vl.use_pass_normal = vl.use_pass_position = vl.use_pass_ambient_occlusion = vl.use_pass_emit = True
    vl.cycles.denoising_store_passes = True
    t = s.compositing_node_group = bpy.data.node_groups.new('shape', 'CompositorNodeTree')
    rl = t.nodes.new('CompositorNodeRLayers'); d = t.nodes.new('CompositorNodeDenoise'); d.inputs['HDR'].default_value = False
    t.links.new(rl.outputs['Ambient Occlusion'], d.inputs['Image'])
    for k, p in (('Albedo', 'Denoising Albedo'), ('Normal', 'Denoising Normal')): t.links.new(rl.outputs[p], d.inputs[k])
    wires = dict(diff=rl.outputs['Diffuse Color'], gloss=rl.outputs['Glossy Color'], normal=rl.outputs['Normal'], pos=rl.outputs['Position'], ao=d.outputs[0], emit=rl.outputs['Emission'], alpha=rl.outputs['Alpha'])
    for k, w in wires.items():
        o = t.nodes.new('CompositorNodeOutputFile'); o.directory = f'{ART}/shape/'; o.file_name = f'{name}{tail}-{k}'
        o.format.media_type = 'IMAGE'; o.format.file_format = 'OPEN_EXR'; o.format.color_depth = '32'; o.format.color_mode = 'RGBA'
        o.file_output_items.new('RGBA', ''); t.links.new(w, o.inputs[0])
    bpy.ops.render.render(); a = {}
    for k in wires:
        i = bpy.data.images.load(f'{ART}/shape/{name}{tail}-{k}.exr', check_existing=False); W, H = i.size
        px = np.empty(W * H * 4, np.float32); i.pixels.foreach_get(px); a[k] = px.reshape(H, W, 4)[::-1, :, :3]; bpy.data.images.remove(i); os.remove(f'{ART}/shape/{name}{tail}-{k}.exr')
    np.savez(f'{ART}/shape/{name}{tail}.npz', **{k: v.astype(np.float16) for k, v in a.items()}); print(name, 'shape', a['ao'].shape, flush=True)
