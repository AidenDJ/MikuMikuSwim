# Identify which submeshes make up the coat panels and sleeve lining.
# Renders the model with one material/submesh hidden at a time.
# Usage: blender -b --python mku_hide_test.py -- <model.bin> <textures_dir> <out_dir>
import bpy
import math
import os
import struct
import sys
from mathutils import Vector

argv = sys.argv
args = argv[argv.index("--") + 1:] if "--" in argv else []
bin_path, tex_dir, out_dir = args[0], args[1], args[2]

data = open(bin_path, "rb").read()
o = 4


def i32():
    global o
    v = struct.unpack_from("<i", data, o)[0]
    o += 4
    return v


def s():
    global o
    n = i32()
    v = data[o:o + n].decode("utf-8", "replace")
    o += n
    return v


i32()
nb = i32()
for _ in range(nb):
    s(); i32(); o += 12 + 16

nm = i32()
materials = []
for _ in range(nm):
    name = s(); tex = s(); cull = i32()
    materials.append((name, tex, cull))

nmeshes = i32()
meshes = []
for _ in range(nmeshes):
    name = s()
    nv = i32()
    verts = []
    for _ in range(nv):
        verts.append(struct.unpack_from("<3f3f2f4i4f", data, o))
        o += 64
    ns = i32()
    subs = []
    for _ in range(ns):
        mi = i32(); ic = i32()
        idx = list(struct.unpack_from("<%di" % ic, data, o))
        o += 4 * ic
        subs.append((mi, idx))
    meshes.append((name, verts, subs))

print("STAGE parsed", flush=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

img_cache = {}


def get_image(fn):
    if not fn:
        return None
    if fn in img_cache:
        return img_cache[fn]
    p = os.path.join(tex_dir, fn)
    img = bpy.data.images.load(p) if os.path.isfile(p) else None
    img_cache[fn] = img
    return img


def make_material(name, tex, cull):
    mat = bpy.data.materials.new(name or "mat")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.85
    img = get_image(tex)
    if img is not None:
        texnode = nt.nodes.new("ShaderNodeTexImage")
        texnode.image = img
        texnode.interpolation = "Cubic"
        nt.links.new(texnode.outputs["Color"], bsdf.inputs["Base Color"])
        nt.links.new(texnode.outputs["Alpha"], bsdf.inputs["Alpha"])
        mat.use_backface_culling = (cull != 0)
        mat.blend_method = "CLIP"
        if hasattr(mat, "alpha_threshold"):
            mat.alpha_threshold = 0.5
        if hasattr(mat, "surface_render_method"):
            mat.surface_render_method = "DITHERED"
    else:
        bsdf.inputs["Base Color"].default_value = (1.0, 0.0, 1.0, 1.0)
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


all_mats = [make_material(n, t, c) for (n, t, c) in materials]

lo = Vector((1e9, 1e9, 1e9))
hi = Vector((-1e9, -1e9, -1e9))
bone_names = []
o2 = 4
# reparse bone names
import struct as _st
_p = open(bin_path,'rb').read(); _o=[4]
def _i32():
    v=_st.unpack_from('<i',_p,_o[0])[0]; _o[0]+=4; return v
def _s():
    n=_i32(); v=_p[_o[0]:_o[0]+n].decode('utf-8','replace'); _o[0]+=n; return v
_i32(); _nb=_i32()
for _ in range(_nb):
    bone_names.append(_s()); _i32(); _o[0]+=28

objects = []
for name, verts, subs in meshes:
    if name != "Miku_Body":
        continue
    for si, (mi, idx) in enumerate(subs):
        if materials[mi][0] != "Light1":
            continue
        def prim(i):
            bi = verts[i][8:12]; w = verts[i][12:16]
            j = max(range(4), key=lambda k: w[k])
            return bone_names[bi[j]] if bi[j] >= 0 else ""
        faces = []
        for k in range(0, len(idx), 3):
            a, b, c = idx[k], idx[k+1], idx[k+2]
            if "head_rig" not in (prim(a), prim(b), prim(c)):
                continue
            faces.append((a, c, b))
        me = bpy.data.meshes.new("mic_%d" % si)
        ob = bpy.data.objects.new("mic_%d" % si, me)
        scene.collection.objects.link(ob)
        me.materials.append(all_mats[mi])
        # make it bright red so it stands out
        me.from_pydata([(-v[0], -v[2], v[1]) for v in verts], [], faces)
        me.update()
        me.uv_layers.new(name="UVMap")
        for p in me.vertices:
            for i in range(3):
                lo[i] = min(lo[i], p.co[i]); hi[i] = max(hi[i], p.co[i])
        objects.append((ob, "Light1", si))
        print("MIC tris", len(faces), "verts", len(me.vertices))
for m in bpy.data.materials:
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs[0].default_value = (1, 0, 0, 1)
    nt.links.new(em.outputs[0], out.inputs["Surface"])
print("STAGE built", tuple(lo), tuple(hi), flush=True)

scene.render.engine = "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = 512
scene.render.resolution_y = 640
try:
    scene.eevee.taa_render_samples = 8
except Exception:
    pass
scene.world = bpy.data.worlds.new("W")
scene.world.use_nodes = True
bg = scene.world.node_tree.nodes["Background"]
bg.inputs[0].default_value = (0.32, 0.42, 0.52, 1.0)
bg.inputs[1].default_value = 1.6

sun_data = bpy.data.lights.new("Sun", type="SUN")
sun_data.energy = 3.5
sun = bpy.data.objects.new("Sun", sun_data)
scene.collection.objects.link(sun)
sun.rotation_euler = (math.radians(55), 0, math.radians(-35))

cam_data = bpy.data.cameras.new("Cam")
cam = bpy.data.objects.new("Cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam
center = (lo + hi) / 2
size = hi - lo


def look_at(obj, target):
    d = obj.location - Vector(target)
    obj.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()


def set_hidden(names):
    for ob, mn, si in objects:
        ob.hide_render = mn in names


def render(name, direction, dist, target=None, lens=55):
    tgt = Vector(target) if target else Vector(center)
    cam_data.lens = lens
    cam.location = tgt + Vector(direction).normalized() * dist
    look_at(cam, tgt)
    scene.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("STAGE rendered", name, flush=True)


os.makedirs(out_dir, exist_ok=True)
d = max(size) * 1.55
front_target = Center = (center.x, center.y, lo.z + size.z * 0.72)

variants = [
    ("all", set()),
    ("noTop", {"Top"}),
    ("noBlack", {"Black"}),
    ("noLight4", {"Light4"}),
    ("noTag", {"Tag"}),
    ("noLine", {"Line"}),
]

# first-person look-down camera, head mesh hidden
for ob, mn, si in objects:
    if mn in ("face01", "Hair1", "Hair2", "Hair03", "Hairshadow", "Facial01", "Facial02",
              "eyes", "eyeball", "oral cavity", "tooth", "tongue", "HL", "face02", "q201", "HP"):
        ob.hide_render = True
for label, hidden in variants:
    set_hidden(hidden)
    cam_data.lens = 70
    cam.location = (0.0, 0.02, lo.z + size.z * 0.97)
    look_at(cam, (0.0, -0.18, lo.z + size.z * 0.55))
    scene.render.filepath = os.path.join(out_dir, "fp_" + label + ".png")
    bpy.ops.render.render(write_still=True)
    print("STAGE rendered fp_" + label, flush=True)

# front upper view
for ob, mn, si in objects:
    ob.hide_render = False
for label, hidden in variants:
    set_hidden(hidden)
    render("front_" + label, (0, -1, 0.05), max(size) * 0.7,
           target=(center.x, center.y, lo.z + size.z * 0.72), lens=70)

set_hidden(set())
print("STAGE done", flush=True)
