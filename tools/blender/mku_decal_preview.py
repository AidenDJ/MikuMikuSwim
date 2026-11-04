# Fast close-up render of the No01 decal area.
# Usage: blender -b --python mku_decal_preview.py -- <model.bin> <textures_dir> <out_dir>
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


import functools
print("STAGE start", flush=True)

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
    s()
    i32()
    o += 12 + 16

nm = i32()
materials = []
for _ in range(nm):
    name = s()
    tex = s()
    cull = i32()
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
        mi = i32()
        ic = i32()
        idx = list(struct.unpack_from("<%di" % ic, data, o))
        o += 4 * ic
        subs.append((mi, idx))
    meshes.append((name, verts, subs))

print("STAGE data parsed", flush=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def get_image(fn):
    p = os.path.join(tex_dir, fn)
    return bpy.data.images.load(p) if os.path.isfile(p) else None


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


print("STAGE materials start", flush=True)
all_mats = [make_material(n, t, c) for (n, t, c) in materials]

for name, verts, subs in meshes:
    me = bpy.data.meshes.new(name + "_mesh")
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    for m in all_mats:
        me.materials.append(m)
    faces = []
    face_mat = []
    for mi, idx in subs:
        for k in range(0, len(idx), 3):
            a, b, c = idx[k], idx[k + 1], idx[k + 2]
            if a == b or b == c or a == c:
                continue
            faces.append((a, c, b))
            face_mat.append(mi)
    me.from_pydata([(-v[0], -v[2], v[1]) for v in verts], [], faces)
    me.update()
    me.uv_layers.new(name="UVMap")
    for fi, f in enumerate(me.polygons):
        f.material_index = face_mat[fi]
    for fi, f in enumerate(me.polygons):
        for li, vi in zip(f.loop_indices, f.vertices):
            me.uv_layers[0].data[li].uv = (verts[vi][6], verts[vi][7])

print("STAGE meshes built", flush=True)
scene.render.engine = "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = 640
scene.render.resolution_y = 640
try:
    scene.eevee.taa_render_samples = 16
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
cam_data.lens = 85
cam = bpy.data.objects.new("Cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam


def look_at(obj, target):
    d = obj.location - Vector(target)
    obj.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()


for name, verts, subs in meshes:
    for mi, idx in subs:
        if materials[mi][0] != "No01":
            continue
        ids = sorted(set(idx))
        c = Vector((0, 0, 0))
        nrm = Vector((0, 0, 0))
        for i in ids:
            c += Vector((-verts[i][0], -verts[i][2], verts[i][1]))
            nrm += Vector((-verts[i][3], -verts[i][5], verts[i][4]))
        c /= len(ids)
        nrm.normalize()
        cam.location = c + nrm * 0.22
        look_at(cam, c)
        os.makedirs(out_dir, exist_ok=True)
        scene.render.filepath = os.path.join(out_dir, "decal_print.png")
        print("STAGE render start", flush=True)
        bpy.ops.render.render(write_still=True)
        print("rendered decal", tuple(c), tuple(nrm))
