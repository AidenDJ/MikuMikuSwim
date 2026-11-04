import bpy
import math
import os
import sys
from mathutils import Vector

argv = sys.argv
args = argv[argv.index("--") + 1:] if "--" in argv else []
pmx = args[0]
out_dir = args[1]

bpy.ops.wm.read_factory_settings(use_empty=True)
try:
    bpy.ops.preferences.addon_enable(module="bl_ext.user_default.mmd_tools")
except Exception as e:
    print("addon enable:", e)

bpy.ops.mmd_tools.import_model(filepath=pmx, scale=0.08,
                               types={"MESH", "ARMATURE"},
                               clean_model=True)

# scene bounds from mesh vertices
lo = Vector((1e9, 1e9, 1e9))
hi = Vector((-1e9, -1e9, -1e9))
for ob in bpy.data.objects:
    if ob.type != "MESH":
        continue
    for v in ob.data.vertices:
        p = ob.matrix_world @ v.co
        for i in range(3):
            lo[i] = min(lo[i], p[i])
            hi[i] = max(hi[i], p[i])
center = (lo + hi) / 2
size = (hi - lo)
print("BOUNDS lo", tuple(lo), "hi", tuple(hi), "center", tuple(center), "size", tuple(size))

scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = 720
scene.render.resolution_y = 960
scene.render.film_transparent = False
scene.world = bpy.data.worlds.new("W")
scene.world.use_nodes = True
bg = scene.world.node_tree.nodes["Background"]
bg.inputs[0].default_value = (0.35, 0.45, 0.55, 1.0)
bg.inputs[1].default_value = 1.5

sun_data = bpy.data.lights.new("Sun", type="SUN")
sun_data.energy = 4.0
sun = bpy.data.objects.new("Sun", sun_data)
scene.collection.objects.link(sun)
sun.rotation_euler = (math.radians(50), 0, math.radians(30))

cam_data = bpy.data.cameras.new("Cam")
cam_data.lens = 50
cam = bpy.data.objects.new("Cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam


def look_at(obj, target):
    d = obj.location - target
    obj.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()


def render(name, direction, dist, target=None, lens=50):
    tgt = Vector(target) if target else Vector(center)
    cam_data.lens = lens
    cam.location = tgt + Vector(direction).normalized() * dist
    look_at(cam, tgt)
    scene.render.filepath = os.path.join(out_dir, name)
    bpy.ops.render.render(write_still=True)
    print("rendered", scene.render.filepath)


os.makedirs(out_dir, exist_ok=True)
d = max(size) * 1.7
render("probe_front", (0, -1, 0.12), d)
render("probe_back", (0, 1, 0.12), d)
render("probe_left", (1, 0, 0.12), d)
render("probe_right", (-1, 0, 0.12), d)
# upper body close-up from the front
render("probe_upper", (0, -1, 0.05), max(size) * 0.65,
       target=(center.x, center.y, lo.z + size.z * 0.78), lens=70)
# head close-up
render("probe_head", (0, -1, 0.02), max(size) * 0.35,
       target=(center.x, center.y, hi.z - size.z * 0.10), lens=70)
