import bpy, sys, math
from mathutils import Vector
f, out, view = sys.argv[sys.argv.index('--') + 1:][:3]; bpy.ops.wm.open_mainfile(filepath=f); sc = bpy.context.scene
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.55, .62, .72, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .6
for rot, e, c in (((50, 0, 150), 3.6, (1, .93, .82)), ((65, 0, -60), 1.2, (.7, .8, 1))): l = bpy.data.lights.new('s', 'SUN'); l.energy = e; l.color = c; l.angle = .1; o = bpy.data.objects.new('s', l); o.rotation_euler = [math.radians(x) for x in rot]; sc.collection.objects.link(o)
p, t, s, rx, ry = dict(all=((-1.2, 5, 1.5), (0, 0, .85), 3.7, 1150, 700), face=((-1.35, 1.9, 1.62), (-1.0, .05, 1.50), .62, 700, 700), back=((1.2, -5, 1.5), (0, 0, .82), 3.7, 1150, 700))[view]
c = bpy.data.cameras.new('c'); c.type = 'ORTHO'; c.ortho_scale = s; o = bpy.data.objects.new('c', c); sc.collection.objects.link(o); o.location = p; o.rotation_euler = (Vector(t) - Vector(p)).to_track_quat('-Z', 'Y').to_euler(); sc.camera = o
sc.render.engine = 'CYCLES'; sc.cycles.samples = 12; sc.cycles.use_denoising = True; sc.render.resolution_x, sc.render.resolution_y = rx, ry; sc.view_settings.view_transform = 'Standard'; sc.render.filepath = out; bpy.ops.render.render(write_still=True)
