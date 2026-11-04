# Preview the first-person geometry filters used by the plugin.
# Usage: blender -b --python mku_filter_test.py -- <model.bin> <textures_dir> <out_dir>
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
bone_names = []
for _ in range(nb):
    bone_names.append(s()); i32(); o += 12 + 16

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


def vdot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def vsub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def vnorm(a):
    l = math.sqrt(vdot(a, a))
    return (a[0] / l, a[1] / l, a[2] / l) if l > 1e-9 else (0.0, 0.0, 0.0)


ARM_BONES = {"arm_twist_R", "elbow_R", "miku_extra_01",
             "arm_twist_L", "elbow_L", "miku_extra_00"}


def primary_bone(verts, i):
    v = verts[i]
    bi = v[8:12]
    w = v[12:16]
    j = max(range(4), key=lambda k: w[k])
    return bone_names[bi[j]] if bi[j] >= 0 else ""


def sleeve_axes(verts, subs):
    """Mean + principal axis of each side's sleeve vertices (Black submesh)."""
    axes = {}
    for side in (1, -1):
        pts = []
        for mi, idx in subs:
            if materials[mi][0] != "Black":
                continue
            for i in set(idx):
                p = verts[i][:3]
                if p[0] * side > 0.05:
                    pts.append(p)
        if not pts:
            continue
        mean = tuple(sum(p[j] for p in pts) / len(pts) for j in range(3))
        cov = [[0.0] * 3 for _ in range(3)]
        for p in pts:
            d = vsub(p, mean)
            for r in range(3):
                for c in range(3):
                    cov[r][c] += d[r] * d[c]
        axis = [1.0, 0.0, 0.0]
        for _ in range(60):
            nv = [sum(cov[r][c] * axis[c] for c in range(3)) for r in range(3)]
            l = math.sqrt(sum(x * x for x in nv)) or 1.0
            axis = [x / l for x in nv]
        if axis[1] < 0:
            axis = [-x for x in axis]
        axes[side] = (mean, tuple(axis))
    return axes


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
objects = []

for name, verts, subs in meshes:
    axes = sleeve_axes(verts, subs)
    for si, (mi, idx) in enumerate(subs):
        mname = materials[mi][0]
        faces = []
        removed = 0
        for k in range(0, len(idx), 3):
            a, b, c = idx[k], idx[k + 1], idx[k + 2]
            if a == b or b == c or a == c:
                continue
            pa, pb, pc = verts[a][:3], verts[b][:3], verts[c][:3]
            cen = tuple((pa[j] + pb[j] + pc[j]) / 3 for j in range(3))
            prim = primary_bone(verts, a), primary_bone(verts, b), primary_bone(verts, c)
            from collections import Counter
            prim = Counter(prim).most_common(1)[0][0]
            drop = False
            if mname == "Top" and prim in ("spine_1", "lower_body"):
                drop = True
            elif mname == "Line" and prim == "lower_body":
                drop = True
            elif mname == "Black" and prim in ARM_BONES:
                side = 1 if cen[0] > 0 else -1
                if side in axes:
                    mean, axis = axes[side]
                    d = vsub(cen, mean)
                    t = vdot(d, axis)
                    rad = vnorm((d[0] - t * axis[0], d[1] - t * axis[1], d[2] - t * axis[2]))
                    nrm = vnorm((verts[a][3] + verts[b][3] + verts[c][3],
                                 verts[a][4] + verts[b][4] + verts[c][4],
                                 verts[a][5] + verts[b][5] + verts[c][5]))
                    if vdot(nrm, rad) < -0.35:
                        drop = True
            if drop:
                removed += 1
                continue
            faces.append((a, c, b))
        me = bpy.data.meshes.new("%s_%d" % (name, si))
        ob = bpy.data.objects.new("%s_%d" % (name, si), me)
        scene.collection.objects.link(ob)
        me.materials.append(all_mats[mi])
        me.from_pydata([(-v[0], -v[2], v[1]) for v in verts], [], faces)
        me.update()
        uvl = me.uv_layers.new(name="UVMap")
        for fi, f in enumerate(me.polygons):
            f.material_index = 0
        for fi, f in enumerate(me.polygons):
            for li, vi in zip(f.loop_indices, f.vertices):
                uvl.data[li].uv = (verts[vi][6], verts[vi][7])
        for p in me.vertices:
            for i in range(3):
                lo[i] = min(lo[i], p.co[i])
                hi[i] = max(hi[i], p.co[i])
        objects.append((ob, mname, si, removed))
        if removed:
            print("FILTER %s [%d] removed %d tris" % (mname, si, removed), flush=True)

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


HEAD = {"face01", "Hair1", "Hair2", "Hair03", "Hairshadow", "Facial01", "Facial02",
        "eyes", "eyeball", "oral cavity", "tooth", "tongue", "HL", "face02", "q201", "HP"}


def set_hidden(check):
    for ob, mn, si, rm in objects:
        ob.hide_render = check(mn)


os.makedirs(out_dir, exist_ok=True)


def render(name):
    scene.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("STAGE rendered", name, flush=True)


# full body front
set_hidden(lambda mn: False)
cam_data.lens = 55
cam.location = Vector(center) + Vector((0, -1, 0.05)).normalized() * (max(size) * 1.55)
look_at(cam, center)
render("front_filtered")

# first-person look-down, head hidden
set_hidden(lambda mn: mn in HEAD)
cam_data.lens = 70
cam.location = (0.0, 0.02, lo.z + size.z * 0.97)
look_at(cam, (0.0, -0.18, lo.z + size.z * 0.55))
render("fp_filtered")

# only the modified garment pieces, to see what remains
set_hidden(lambda mn: mn not in ("Top", "Line", "Black"))
render("fp_filtered_pieces")
cam_data.lens = 55
cam.location = Vector(center) + Vector((0, -1, 0.05)).normalized() * (max(size) * 1.55)
look_at(cam, center)
render("front_filtered_pieces")

print("STAGE done", flush=True)
