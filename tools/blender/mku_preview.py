# Render the converted MKU1 model exactly as the plugin builds it.
# Usage: blender -b --python mku_preview.py -- <model.bin> <textures_dir> <out_dir>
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


i32()  # version
nb = i32()
bones = []
for _ in range(nb):
    name = s()
    parent = i32()
    loc = struct.unpack_from("<3f", data, o); o += 12
    rot = struct.unpack_from("<4f", data, o); o += 16
    bones.append((name, parent, loc, rot))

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
        v = struct.unpack_from("<3f3f2f4i4f", data, o)
        o += 64
        verts.append(v)
    ns = i32()
    subs = []
    for _ in range(ns):
        mi = i32()
        ic = i32()
        idx = list(struct.unpack_from("<%di" % ic, data, o))
        o += 4 * ic
        subs.append((mi, idx))
    meshes.append((name, verts, subs))

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

img_cache = {}


def get_image(fn):
    if not fn:
        return None
    if fn in img_cache:
        return img_cache[fn]
    p = os.path.join(tex_dir, fn)
    img = None
    if os.path.isfile(p):
        try:
            img = bpy.data.images.load(p)
        except Exception as e:
            print("image load failed", p, e)
    else:
        print("missing", p)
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
        if cull == 0:
            mat.use_backface_culling = False
        else:
            mat.use_backface_culling = True
        # alpha clip for textures that carry transparency
        nt.links.new(texnode.outputs["Alpha"], bsdf.inputs["Alpha"])
        mat.blend_method = "CLIP" if hasattr(mat, "blend_method") else "BLEND"
        if hasattr(mat, "alpha_threshold"):
            mat.alpha_threshold = 0.5
        if hasattr(mat, "surface_render_method"):
            mat.surface_render_method = "DITHERED"
        if hasattr(mat, "use_transparency_overlap"):
            mat.use_transparency_overlap = False
    else:
        bsdf.inputs["Base Color"].default_value = (1.0, 0.0, 1.0, 1.0)
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


all_mats = [make_material(n, t, c) for (n, t, c) in materials]

lo = Vector((1e9, 1e9, 1e9))
hi = Vector((-1e9, -1e9, -1e9))
obj_index = {}
for name, verts, subs in meshes:
    me = bpy.data.meshes.new(name + "_mesh")
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    obj_index[name] = ob
    me.materials.clear()
    for (mn, mt, mc) in materials:
        me.materials.append(all_mats[materials.index((mn, mt, mc))])
    faces = []
    face_mat = []
    for mi, idx in subs:
        for k in range(0, len(idx), 3):
            a, b, c = idx[k], idx[k + 1], idx[k + 2]
            if a == b or b == c or a == c:
                continue
            # export mapped Blender -> Unity with p_u = M p_b (a reflection) and
            # reversed the winding, so undo both here to get the original mesh back
            faces.append((a, c, b))
            face_mat.append(mi)
    # convert Unity (x right, y up, z forward) back to Blender (z up, -y forward)
    me.from_pydata([(-v[0], -v[2], v[1]) for v in verts], [], faces)
    me.update()
    uvl = me.uv_layers.new(name="UVMap")
    for fi, f in enumerate(me.polygons):
        f.material_index = face_mat[fi]
    for fi, f in enumerate(me.polygons):
        for li, vi in zip(f.loop_indices, f.vertices):
            u = verts[vi][6]
            v = verts[vi][7]
            uvl.data[li].uv = (u, v)
    for p in me.vertices:
        for i in range(3):
            lo[i] = min(lo[i], p.co[i])
            hi[i] = max(hi[i], p.co[i])

center = (lo + hi) / 2
size = hi - lo
print("BOUNDS", tuple(lo), tuple(hi), tuple(size))

scene.render.engine = "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = 720
scene.render.resolution_y = 960
scene.render.film_transparent = False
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
cam_data.lens = 55
cam = bpy.data.objects.new("Cam", cam_data)
scene.collection.objects.link(cam)
scene.camera = cam


def look_at(obj, target):
    d = obj.location - Vector(target)
    obj.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()


def render(name, direction, dist, target=None, lens=55):
    tgt = Vector(target) if target else Vector(center)
    cam_data.lens = lens
    cam.location = tgt + Vector(direction).normalized() * dist
    look_at(cam, tgt)
    scene.render.filepath = os.path.join(out_dir, name)
    bpy.ops.render.render(write_still=True)
    print("rendered", name)


os.makedirs(out_dir, exist_ok=True)
d = max(size) * 1.55
render("mku_front", (0, -1, 0.12), d)      # model faces -Y after the axis swap
render("mku_back", (0, 1, 0.12), d)
render("mku_left", (1, 0, 0.12), d)
render("mku_right", (-1, 0, 0.12), d)

# upper-body close-up from the front
render("mku_upper", (0, -1, 0.05), max(size) * 0.7,
       target=(center.x, center.y, lo.z + size.z * 0.80), lens=70)

# first-person: camera at the head, looking down at the body (head hidden)
head_ob = obj_index.get("Miku_Head")
if head_ob is not None:
    head_ob.hide_render = True
cam_data.lens = 70
cam.location = (0.0, 0.02, lo.z + size.z * 0.97)
look_at(cam, (0.0, -0.18, lo.z + size.z * 0.55))
scene.render.filepath = os.path.join(out_dir, "mku_fp_down")
bpy.ops.render.render(write_still=True)
print("rendered fp_down")
cam.location = (0.0, 0.02, lo.z + size.z * 0.97)
look_at(cam, (0.0, -0.35, lo.z + size.z * 0.80))
scene.render.filepath = os.path.join(out_dir, "mku_fp_down2")
bpy.ops.render.render(write_still=True)
print("rendered fp_down2")
if head_ob is not None:
    head_ob.hide_render = False

# the No01 decal
for name, verts, subs in meshes:
    for mi, idx in subs:
        if materials[mi][0] == "No01":
            ids = sorted(set(idx))
            c = Vector((0, 0, 0))
            nrm = Vector((0, 0, 0))
            for i in ids:
                c += Vector((-verts[i][0], -verts[i][2], verts[i][1]))
                nrm += Vector((-verts[i][3], -verts[i][5], verts[i][4]))
            c /= len(ids)
            nrm.normalize()
            print("NO01 centroid", tuple(c), "normal", tuple(nrm))
            cam.location = c + nrm * 0.25
            look_at(cam, c)
            scene.render.filepath = os.path.join(out_dir, "mku_no01")
            bpy.ops.render.render(write_still=True)
            # opposite side to see if the decal is on the far face
            cam.location = c - nrm * 0.25
            look_at(cam, c)
            scene.render.filepath = os.path.join(out_dir, "mku_no01_back")
            bpy.ops.render.render(write_still=True)
            print("rendered no01")
