import bpy
import bmesh
import json
import math
import os
import sys
import struct
import shutil
from mathutils import Vector, Matrix

argv = sys.argv
args = argv[argv.index("--") + 1:] if "--" in argv else []
pmx = args[0]
fbx_out = args[1]
report_out = args[2]
mirror_x = (args[3] == "1") if len(args) > 3 else False
bin_out = args[4] if len(args) > 4 else ""

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
PMX_MATERIALS_JSON = os.path.join(ROOT, "notes", "pmx_materials.json")

# ---------------------------------------------------------------- import
bpy.ops.wm.read_factory_settings(use_empty=True)
try:
    bpy.ops.preferences.addon_enable(module="bl_ext.user_default.mmd_tools")
except Exception as e:
    print("addon enable:", e)

bpy.ops.mmd_tools.import_model(filepath=pmx, scale=0.08,
                               types={"MESH", "ARMATURE"},
                               clean_model=True)

arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
mesh = max(meshes, key=lambda o: len(o.data.vertices))

# unparent the armature from the mmd_tools empty and delete the empty
arm.parent = None
for o in list(bpy.data.objects):
    if o.type == "EMPTY":
        bpy.data.objects.remove(o, do_unlink=True)

# make sure the mesh stays parented to the armature
for m in meshes:
    m.parent = arm
    m.matrix_parent_inverse = Matrix()

print("imported mesh", mesh.name, len(mesh.data.vertices), "bones", len(arm.data.bones))

# The PMX expression morphs become shape keys, and shape keys block applying the
# armature modifier. We don't use morphs, so drop them.
for m in meshes:
    if m.data.shape_keys:
        bpy.context.view_layer.objects.active = m
        m.shape_key_clear()
        print("cleared shape keys on", m.name)

# ---------------------------------------------------------------- A-pose
# Miku's arms rest at ~52 deg from vertical; the game's arms rest at ~25 deg.
# Rotate the upper arm so both arms hang down like the game rig.
target_dirs = {
    "L": Vector((0.1201, 0.0074, -0.2570)).normalized(),
    "R": Vector((-0.1201, 0.0074, -0.2570)).normalized(),
}
bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode="POSE")
pose_info = {}
for side, target in target_dirs.items():
    pb = arm.pose.bones.get("腕." + side)
    if pb is None:
        print("missing arm bone", side)
        continue
    cur = (pb.tail - pb.head).normalized()
    q = cur.rotation_difference(target)
    head = pb.head.copy()
    R = q.to_matrix().to_4x4()
    pb.matrix = Matrix.Translation(head) @ R @ Matrix.Translation(-head) @ pb.matrix
    bpy.context.view_layer.update()
    pose_info[side] = {"before": list(cur), "after": list((pb.tail - pb.head).normalized()),
                       "angle_deg": math.degrees(q.angle)}
    print("posed arm", side, "angle", math.degrees(q.angle))

# capture the evaluated (posed) mesh bounds before baking
def eval_bounds(obj):
    deps = bpy.context.evaluated_depsgraph_get()
    eo = obj.evaluated_get(deps)
    em = eo.to_mesh()
    if len(em.vertices) == 0:
        eo.to_mesh_clear()
        return None
    mn = [min(v.co[i] for v in em.vertices) for i in range(3)]
    mx = [max(v.co[i] for v in em.vertices) for i in range(3)]
    eo.to_mesh_clear()
    return mn, mx

bpy.ops.object.mode_set(mode="OBJECT")
posed_bounds = {m.name: eval_bounds(m) for m in meshes}
print("posed bounds", posed_bounds)

# bake the posed armature deformation into the mesh, then make the pose the rest pose
for m in meshes:
    bpy.context.view_layer.objects.active = m
    for mo in list(m.modifiers):
        if mo.type == "ARMATURE":
            try:
                bpy.ops.object.modifier_apply(modifier=mo.name)
            except Exception as e:
                print("modifier apply failed", m.name, mo.name, e)

bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode="POSE")
bpy.ops.pose.select_all(action="SELECT")
bpy.ops.pose.armature_apply(selected=False)
bpy.ops.object.mode_set(mode="OBJECT")

# re-add the armature modifiers
for m in meshes:
    for mo in list(m.modifiers):
        if mo.type == "ARMATURE":
            m.modifiers.remove(mo)
    mo = m.modifiers.new(name="Armature", type="ARMATURE")
    mo.object = arm
    mo.use_vertex_groups = True
    mo.use_bone_envelopes = False

baked_bounds = {m.name: eval_bounds(m) for m in meshes}
bake_delta = {}
for name in posed_bounds:
    if posed_bounds[name] and baked_bounds[name]:
        bake_delta[name] = max(abs(a - b) for a, b in zip(posed_bounds[name][0] + posed_bounds[name][1],
                                                          baked_bounds[name][0] + baked_bounds[name][1]))
print("bake delta", bake_delta, "baked bounds", baked_bounds)

# ---------------------------------------------------------------- bone map
KEEP = {
    "全ての親": "miku_root",
    "操作中心": "miku_center",
    "センター": "miku_center_ctrl",
    "グルーブ": "miku_groove",
    "腰": "hips",
    "下半身": "lower_body",
    "上半身": "spine_1",
    "上半身2": "chest",
    "首": "neck",
    "頭": "head_rig",
}
FINGER = {
    "親指０": "thumb_base", "親指１": "thumb_mid", "親指２": "thumb_tip",
    "小指０": "pinky_base", "小指１": "pinky_mid", "小指２": "pinky_tip",
    "薬指０": "ring_base", "薬指１": "ring_mid", "薬指２": "ring_tip",
    "中指１": "midl_base", "中指２": "midl_mid", "中指３": "midl_tip",
    "人指１": "point_base", "人指２": "point_mid", "人指３": "point_tip",
}
for side in ("L", "R"):
    g = side
    KEEP["肩P." + side] = "clav_P_" + g
    KEEP["肩." + side] = "clav_" + g
    KEEP["肩C." + side] = "clav_C_" + g
    KEEP["腕." + side] = "shoulder_" + g
    KEEP["腕捩." + side] = "arm_twist_" + g
    KEEP["ひじ." + side] = "elbow_" + g
    KEEP["手首." + side] = "hand_" + g
    KEEP["足." + side] = "thigh_" + g
    KEEP["ひざ." + side] = "calf_" + g
    KEEP["足首." + side] = "ankle_" + g
    KEEP["つま先." + side] = "toe_L_rig" if side == "L" else "toe_R"
    for jp, en in FINGER.items():
        name = jp + "." + side
        # right-side tip bones carry a _rig suffix in the game skeleton
        suffix = "_rig" if (side == "R" and en.endswith("_tip")) else ""
        KEEP[name] = "hand_" + g + "_" + en + suffix

# close the keep set under ancestors, so no kept bone is orphaned
parent_of = {b.name: (b.parent.name if b.parent else None) for b in arm.data.bones}
extra_n = 0
while True:
    changed = False
    for name in list(KEEP.keys()):
        p = parent_of.get(name)
        if p and p not in KEEP:
            KEEP[p] = "miku_extra_%02d" % extra_n
            extra_n += 1
            changed = True
    if not changed:
        break

# explicit remaps for helper chains that are not descendants of the main leg bone
EXPLICIT = {}
for side in ("L", "R"):
    g = side
    EXPLICIT["足D." + side] = "thigh_" + g
    EXPLICIT["ひざD." + side] = "calf_" + g
    EXPLICIT["足首D." + side] = "ankle_" + g
    EXPLICIT["足先EX." + side] = KEEP["つま先." + side]
    EXPLICIT["ひじ補助." + side] = "elbow_" + g
    EXPLICIT["ひじ補助+." + side] = "elbow_" + g
    EXPLICIT["腕捩1." + side] = "arm_twist_" + g
    EXPLICIT["腕捩2." + side] = "arm_twist_" + g
    EXPLICIT["腕捩3." + side] = "arm_twist_" + g
    EXPLICIT["腰キャンセル." + side] = "lower_body"
EXPLICIT["両目"] = "head_rig"
for side in ("L", "R"):
    EXPLICIT["目." + side] = "head_rig"

bone_names = set(parent_of.keys())

def resolve(name):
    if name in KEEP:
        return KEEP[name]
    if name in EXPLICIT:
        return EXPLICIT[name]
    p = parent_of.get(name)
    seen = 0
    while p and seen < 100:
        if p in KEEP:
            return KEEP[p]
        p = parent_of.get(p)
        seen += 1
    return None

# ---------------------------------------------------------------- rebuild weights
vg_index_to_name = {vg.index: vg.name for vg in mesh.vertex_groups}
group_target = {}
for vg in mesh.vertex_groups:
    if vg.name in bone_names:
        t = resolve(vg.name)
        if t:
            group_target[vg.name] = t
    # non-bone groups (mmd_edge_scale, mmd_vertex_order, ...) are dropped

new_weights = {}
for v in mesh.data.vertices:
    acc = {}
    for g in v.groups:
        name = vg_index_to_name.get(g.group)
        if not name:
            continue
        t = group_target.get(name)
        if t and g.weight > 0.0001:
            acc[t] = acc.get(t, 0.0) + g.weight
    top = sorted(acc.items(), key=lambda kv: -kv[1])[:4]
    total = sum(w for _, w in top)
    if total <= 0.0:
        top = [("hips", 1.0)]
        total = 1.0
    new_weights[v.index] = [(t, w / total) for t, w in top]

used_targets = sorted({t for ws in new_weights.values() for t, _ in ws})
mesh.vertex_groups.clear()
groups = {t: mesh.vertex_groups.new(name=t) for t in used_targets}
for vi, ws in new_weights.items():
    for t, w in ws:
        groups[t].add([vi], w, "REPLACE")
print("vertex groups rebuilt:", len(mesh.vertex_groups), "targets", len(used_targets))

# ---------------------------------------------------------------- rename / prune bones
bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
remove = []
for eb in list(arm.data.edit_bones):
    if eb.name in KEEP:
        eb.name = KEEP[eb.name]
    else:
        remove.append(eb)
print("removing bones", len(remove), "keeping", len(arm.data.edit_bones) - len(remove))
for eb in remove:
    arm.data.edit_bones.remove(eb)
bpy.ops.object.mode_set(mode="OBJECT")
print("bones left", len(arm.data.bones))

# ---------------------------------------------------------------- split head / body
HEAD_MATS = {
    "q201", "Hair1", "Hair2", "Hair03", "Hairshadow", "HP",
    "Facial01", "Facial02", "face01", "face02", "HL",
    "eyeball", "eyes", "oral cavity", "tooth", "tongue",
}

def mat_name(mi):
    if mi < len(mesh.data.materials) and mesh.data.materials[mi]:
        return mesh.data.materials[mi].name
    return ""

# per-material z range, used to spot materials that span neck and body (skin / highlights)
mat_z = {}
for p in mesh.data.polygons:
    mi = p.material_index
    zs = [mesh.data.vertices[vi].co.z for vi in p.vertices]
    lo, hi = min(zs), max(zs)
    if mi not in mat_z:
        mat_z[mi] = [lo, hi]
    else:
        mat_z[mi][0] = min(mat_z[mi][0], lo)
        mat_z[mi][1] = max(mat_z[mi][1], hi)

spanning = set()
for mi, (lo, hi) in mat_z.items():
    if lo < 1.30 and hi > 1.42:
        spanning.add(mat_name(mi))
print("spanning materials split at neck:", sorted(spanning))

HEAD_Z = 1.42
head_faces = set()
for p in mesh.data.polygons:
    name = mat_name(p.material_index)
    if name in HEAD_MATS:
        head_faces.add(p.index)
    elif name in spanning:
        z = sum(mesh.data.vertices[vi].co.z for vi in p.vertices) / len(p.vertices)
        if z > HEAD_Z:
            head_faces.add(p.index)

print("head faces", len(head_faces), "of", len(mesh.data.polygons))

for p in mesh.data.polygons:
    p.select = p.index in head_faces
before = set(bpy.data.objects)
bpy.context.view_layer.objects.active = mesh
mesh.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.separate(type="SELECTED")
bpy.ops.object.mode_set(mode="OBJECT")

head_obj = next((o for o in bpy.data.objects if o.type == "MESH" and o not in before), None)
if head_obj is None:
    raise RuntimeError("head separation failed")
mesh.name = "Miku_Body"
mesh.data.name = "Miku_BodyMesh"
head_obj.name = "Miku_Head"
head_obj.data.name = "Miku_HeadMesh"

for ob in (mesh, head_obj):
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    bpy.ops.object.material_slot_remove_unused()
    ob.select_set(False)

head_mats = [m.name if m else "" for m in head_obj.data.materials]
body_mats = [m.name if m else "" for m in mesh.data.materials]
print("head mats", head_mats)
print("body mats", body_mats)
print("body verts", len(mesh.data.vertices), "head verts", len(head_obj.data.vertices))

# ---------------------------------------------------------------- optional X mirror
if mirror_x:
    for ob in (mesh, head_obj):
        for v in ob.data.vertices:
            v.co.x = -v.co.x
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
        bm.to_mesh(ob.data)
        bm.free()
        ob.data.update()
    bpy.context.view_layer.objects.active = arm
    arm.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for eb in arm.data.edit_bones:
        eb.head.x = -eb.head.x
        eb.tail.x = -eb.tail.x
        eb.roll = -eb.roll
    bpy.ops.object.mode_set(mode="OBJECT")
    print("mirrored model in X")

# ---------------------------------------------------------------- runtime binary
# Blender coords (front -Y, up +Z, anatomical left +X) are mapped to the game's
# player_view coords (front +Z, up +Y, anatomical left -X) by
#     M(x, y, z) = (-x, z, -y)
# This is a reflection, so triangle winding is reversed and normals use M.
M3 = Matrix(((-1.0, 0.0, 0.0),
             (0.0, 0.0, 1.0),
             (0.0, -1.0, 0.0)))
M4 = M3.to_4x4()
M4_INV = M4.inverted()

bin_report = {"bone_count": len(arm.data.bones), "materials": [], "meshes": {}}
if bin_out:
    if mirror_x:
        raise RuntimeError("binary export already applies the left/right mirror; run with mirror=0")

    A = arm.matrix_world.copy()
    A_inv = A.inverted()
    A_nrm = A.to_3x3().inverted().transposed()

    bones = list(arm.data.bones)
    bone_index = {b.name: i for i, b in enumerate(bones)}
    local_u = {}
    for b in bones:
        local = b.matrix_local.copy()
        if b.parent is not None:
            local = b.parent.matrix_local.inverted() @ b.matrix_local
        local_u[b.name] = M4 @ local @ M4_INV

    world_u = {}
    def bone_world(b):
        if b.name in world_u:
            return world_u[b.name]
        if b.parent is not None:
            w = bone_world(b.parent) @ local_u[b.name]
        else:
            w = local_u[b.name]
        world_u[b.name] = w
        return w
    for b in bones:
        bone_world(b)

    # material metadata from the PMX (names, texture file, no-cull flag)
    pmx_mats = json.load(open(PMX_MATERIALS_JSON, encoding="utf-8"))
    def norm_name(n):
        parts = n.rsplit(".", 1)
        if len(parts) == 2 and parts[1].isdigit():
            return parts[0]
        return n
    tex_map = {}
    cull_map = {}
    for m in pmx_mats["materials"]:
        nm = norm_name(m["name"])
        tex = os.path.basename(m["texture"].replace("\\", "/"))
        tex_map[nm] = tex
        cull_map[nm] = 0 if m["no_cull"] else 2

    # global material table: body slots first, then head-only slots
    mat_names = []
    for ob in (mesh, head_obj):
        for mm in ob.data.materials:
            if mm is None:
                continue
            if mm.name not in mat_names:
                mat_names.append(mm.name)
    mat_index = {n: i for i, n in enumerate(mat_names)}
    bin_report["materials"] = [
        {"name": n, "texture": tex_map.get(norm_name(n), ""),
         "cull": cull_map.get(norm_name(n), 2)} for n in mat_names
    ]

    all_positions = []
    mesh_payloads = []
    for ob in (mesh, head_obj):
        me = ob.data
        me.calc_loop_triangles()
        vg_name = {vg.index: vg.name for vg in ob.vertex_groups}
        vweights = {}
        for v in me.vertices:
            acc = {}
            for g in v.groups:
                nm = vg_name.get(g.group)
                bi = bone_index.get(nm)
                if bi is not None and g.weight > 1e-5:
                    acc[bi] = acc.get(bi, 0.0) + g.weight
            top = sorted(acc.items(), key=lambda kv: -kv[1])[:4]
            tot = sum(w for _, w in top)
            if tot <= 0.0:
                top = [(bone_index["hips"], 1.0)]
                tot = 1.0
            top = [(bi, w / tot) for bi, w in top]
            while len(top) < 4:
                top.append((0, 0.0))
            vweights[v.index] = top

        uv_layer = me.uv_layers.active
        key_to_idx = {}
        verts = []          # (pos, normal, uv, [(bi,w) x4])
        slot_indices = {}   # material slot -> [indices]
        for tri in me.loop_triangles:
            slot = tri.material_index
            corners = []
            for k in range(3):
                vi = tri.vertices[k]
                li = tri.loops[k]
                uv = uv_layer.data[li].uv
                key = (vi, round(uv.x, 6), round(uv.y, 6))
                idx = key_to_idx.get(key)
                if idx is None:
                    p_world = ob.matrix_world @ me.vertices[vi].co
                    p_arm = A_inv @ p_world
                    p_u = M3 @ p_arm
                    n_world = ob.matrix_world.to_3x3() @ me.vertices[vi].normal
                    n_arm = A_nrm @ n_world
                    n_u = (M3 @ n_arm).normalized()
                    idx = len(verts)
                    key_to_idx[key] = idx
                    verts.append((p_u, n_u, (uv.x, uv.y), vweights[vi]))
                    all_positions.append(p_u)
                corners.append(idx)
            # reflection flips winding
            slot_indices.setdefault(slot, []).extend([corners[0], corners[2], corners[1]])

        submeshes = []
        for slot in sorted(slot_indices.keys()):
            mm = me.materials[slot] if slot < len(me.materials) else None
            if mm is None:
                continue
            ci = list(slot_indices[slot])
            if not ci:
                continue
            submeshes.append((mat_index[mm.name], ci))
            bin_report["meshes"].setdefault(ob.name, {})[mm.name] = {
                "indices": len(ci), "verts": len(set(ci))}
        mesh_payloads.append((ob.name, verts, submeshes))
        print("bin mesh", ob.name, "verts", len(verts), "submeshes", len(submeshes))

    with open(bin_out, "wb") as f:
        f.write(b"MKU1")
        f.write(struct.pack("<i", 1))
        f.write(struct.pack("<i", len(bones)))
        for b in bones:
            name_b = b.name.encode("utf-8")
            f.write(struct.pack("<i", len(name_b)))
            f.write(name_b)
            f.write(struct.pack("<i", bone_index[b.parent.name] if b.parent else -1))
            loc, rot, sc = local_u[b.name].decompose()
            f.write(struct.pack("<3f", loc.x, loc.y, loc.z))
            f.write(struct.pack("<4f", rot.x, rot.y, rot.z, rot.w))
        f.write(struct.pack("<i", len(mat_names)))
        for n in mat_names:
            for s in (n, tex_map.get(norm_name(n), "")):
                sb = s.encode("utf-8")
                f.write(struct.pack("<i", len(sb)))
                f.write(sb)
            f.write(struct.pack("<i", cull_map.get(norm_name(n), 2)))

        f.write(struct.pack("<i", len(mesh_payloads)))
        for name, verts, submeshes in mesh_payloads:
            nb = name.encode("utf-8")
            f.write(struct.pack("<i", len(nb)))
            f.write(nb)
            f.write(struct.pack("<i", len(verts)))
            for p, n, uv, ws in verts:
                bi = [x[0] for x in ws]
                wt = [x[1] for x in ws]
                f.write(struct.pack("<3f3f2f4i4f",
                                    p.x, p.y, p.z, n.x, n.y, n.z, uv[0], uv[1],
                                    bi[0], bi[1], bi[2], bi[3],
                                    wt[0], wt[1], wt[2], wt[3]))
            f.write(struct.pack("<i", len(submeshes)))
            for mi, ci in submeshes:
                f.write(struct.pack("<i", mi))
                f.write(struct.pack("<i", len(ci)))
                for x in ci:
                    f.write(struct.pack("<i", x))

    # copy textures next to the binary
    out_tex_dir = os.path.join(os.path.dirname(bin_out), "textures")
    os.makedirs(out_tex_dir, exist_ok=True)
    src_tex_dir = os.path.join(os.path.dirname(pmx), "tex")
    for tex in sorted(set(tex_map.values())):
        src = os.path.join(src_tex_dir, tex)
        if os.path.isfile(src):
            shutil.copy2(src, os.path.join(out_tex_dir, tex))
        else:
            print("missing texture", src)

    # validation data
    if all_positions:
        bin_report["bounds_min"] = [min(p[i] for p in all_positions) for i in range(3)]
        bin_report["bounds_max"] = [max(p[i] for p in all_positions) for i in range(3)]
    key_bones = ["shoulder_L", "shoulder_R", "elbow_L", "elbow_R", "hand_L", "hand_R",
                 "head_rig", "neck", "chest", "spine_1", "hips",
                 "thigh_L", "calf_L", "ankle_L", "toe_L_rig",
                 "thigh_R", "calf_R", "ankle_R", "toe_R"]
    bin_report["bone_world"] = {n: list(world_u[n].translation) for n in key_bones if n in world_u}
    # face front check: average position of the face submeshes vs the head bone
    if head_obj.name in bin_report["meshes"]:
        face_zs = []
        for name, verts, submeshes in mesh_payloads:
            if name != head_obj.name:
                continue
            for mi, ci in submeshes:
                mn = mat_names[mi]
                if norm_name(mn) in ("face01", "face02", "eyes", "eyeball"):
                    face_zs.extend([verts[i][0].z for i in set(ci)])
        if face_zs:
            bin_report["face_avg_z"] = sum(face_zs) / len(face_zs)
            bin_report["head_bone_z"] = world_u["head_rig"].translation.z
            bin_report["faces_plus_z"] = bin_report["face_avg_z"] > bin_report["head_bone_z"]
    with open(os.path.splitext(bin_out)[0] + ".json", "w", encoding="utf-8") as f:
        json.dump(bin_report, f, ensure_ascii=False, indent=1)
    print("WROTE", bin_out)
    print(json.dumps(bin_report, ensure_ascii=False)[:2000])

# ---------------------------------------------------------------- export
for o in bpy.data.objects:
    o.select_set(False)
for o in (arm, mesh, head_obj):
    o.select_set(True)
bpy.context.view_layer.objects.active = arm

os.makedirs(os.path.dirname(fbx_out), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=fbx_out,
    use_selection=True,
    object_types={"ARMATURE", "MESH"},
    apply_unit_scale=True,
    apply_scale_options="FBX_SCALE_NONE",
    axis_forward="-Z",
    axis_up="Y",
    use_space_transform=True,
    use_mesh_modifiers=True,
    mesh_smooth_type="FACE",
    add_leaf_bones=False,
    primary_bone_axis="Y",
    secondary_bone_axis="X",
    use_armature_deform_only=False,
    bake_anim=False,
    path_mode="AUTO",
    embed_textures=False,
    use_custom_props=False,
    use_triangles=False,
)

# ---------------------------------------------------------------- report
def obj_bounds(ob):
    vs = [ob.matrix_world @ v.co for v in ob.data.vertices]
    if not vs:
        return None
    return {
        "min": [min(v[i] for v in vs) for i in range(3)],
        "max": [max(v[i] for v in vs) for i in range(3)],
        "verts": len(vs),
        "polys": len(ob.data.polygons),
    }

report = {
    "pmx": pmx,
    "fbx": fbx_out,
    "mirror_x": mirror_x,
    "pose": pose_info,
    "bake_delta": bake_delta,
    "posed_bounds": posed_bounds,
    "baked_bounds": baked_bounds,
    "bones": [b.name for b in arm.data.bones],
    "bone_count": len(arm.data.bones),
    "head_materials": head_mats,
    "body_materials": body_mats,
    "head": obj_bounds(head_obj),
    "body": obj_bounds(mesh),
    "head_vertex_groups": len(head_obj.vertex_groups),
    "body_vertex_groups": len(mesh.vertex_groups),
}
with open(report_out, "w", encoding="utf-8") as f:
    json.dump(report, f, ensure_ascii=False, indent=1)
print("WROTE", report_out, "FBX", fbx_out)
