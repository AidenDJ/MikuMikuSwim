import bpy
import sys
import json
import os
from collections import defaultdict

argv = sys.argv
args = argv[argv.index("--") + 1:] if "--" in argv else []
pmx = args[0]
outpath = args[1]
scale = float(args[2]) if len(args) > 2 else 0.08

try:
    bpy.ops.preferences.addon_enable(module="bl_ext.user_default.mmd_tools")
except Exception as e:
    print("addon enable:", e)

bpy.ops.wm.read_factory_settings(use_empty=True)
try:
    bpy.ops.preferences.addon_enable(module="bl_ext.user_default.mmd_tools")
except Exception as e:
    print("addon enable2:", e)

bpy.ops.mmd_tools.import_model(filepath=pmx, scale=scale,
                               types={"MESH", "ARMATURE", "MORPHS"},
                               clean_model=True)

out = {"pmx": pmx, "scale": scale, "objects": [], "materials": [], "bones": [], "mesh": {}}

mesh_obs = [o for o in bpy.data.objects if o.type == "MESH"]
print("mesh objects:", [o.name for o in mesh_obs])
for ob in bpy.data.objects:
    ent = {"name": ob.name, "type": ob.type, "parent": ob.parent.name if ob.parent else None,
           "matrix_world": [list(r) for r in ob.matrix_world]}
    if ob.type == "MESH":
        ent["verts"] = len(ob.data.vertices)
        ent["polys"] = len(ob.data.polygons)
        ent["materials"] = [m.name if m else None for m in ob.data.materials]
        ent["vgroups"] = [g.name for g in ob.vertex_groups]
        bb = [ob.matrix_world @ v.co for v in ob.data.vertices]
        if bb:
            ent["bounds_min"] = [min(v[i] for v in bb) for i in range(3)]
            ent["bounds_max"] = [max(v[i] for v in bb) for i in range(3)]
    out["objects"].append(ent)

# bone tree
for ob in bpy.data.objects:
    if ob.type != "ARMATURE":
        continue
    for b in ob.data.bones:
        out["bones"].append({
            "name": b.name,
            "parent": b.parent.name if b.parent else None,
            "head": list(ob.matrix_world @ b.head_local),
            "tail": list(ob.matrix_world @ b.tail_local),
            "use_deform": b.use_deform,
        })

# per-material geometry stats on the main mesh
if mesh_obs:
    ob = max(mesh_obs, key=lambda o: len(o.data.vertices))
    me = ob.data
    mats = ob.data.materials
    stats = {}
    # map material index -> set of vertex indices via polygons
    for poly in me.polygons:
        mi = poly.material_index
        s = stats.setdefault(mi, {"polys": 0, "verts": set()})
        s["polys"] += 1
        for vi in poly.vertices:
            s["verts"].add(vi)
    vgs = {g.index: g.name for g in ob.vertex_groups}
    mat_list = []
    for mi, s in sorted(stats.items()):
        name = mats[mi].name if mi < len(mats) and mats[mi] else f"idx{mi}"
        vs = [me.vertices[vi] for vi in s["verts"]]
        if not vs:
            continue
        ws = [ob.matrix_world @ v.co for v in vs]
        zs = [w.z for w in ws]
        ys = [w.y for w in ws]
        xs = [w.x for w in ws]
        # dominant vertex groups among these verts
        counts = defaultdict(float)
        for v in vs:
            for g in v.groups:
                counts[vgs.get(g.group, str(g.group))] += g.weight
        top = sorted(counts.items(), key=lambda x: -x[1])[:8]
        images = []
        if mats[mi] and mats[mi].use_nodes:
            for n in mats[mi].node_tree.nodes:
                if n.type == "TEX_IMAGE" and n.image:
                    images.append(n.image.filepath or n.image.name)
        mat_list.append({
            "index": mi, "name": name, "polys": s["polys"], "verts": len(vs),
            "z_min": min(zs), "z_max": max(zs), "z_mean": sum(zs) / len(zs),
            "y_min": min(ys), "y_max": max(ys),
            "x_min": min(xs), "x_max": max(xs),
            "images": images,
            "top_groups": [[k, round(w, 2)] for k, w in top],
        })
    out["mesh"] = {
        "object": ob.name,
        "verts": len(me.vertices),
        "polys": len(me.polygons),
        "bounds_min": [min((ob.matrix_world @ v.co)[i] for v in me.vertices) for i in range(3)],
        "bounds_max": [max((ob.matrix_world @ v.co)[i] for v in me.vertices) for i in range(3)],
        "materials": mat_list,
    }

for m in bpy.data.materials:
    e = {"name": m.name, "use_nodes": m.use_nodes, "images": []}
    if m.use_nodes:
        for n in m.node_tree.nodes:
            if n.type == "TEX_IMAGE" and n.image:
                e["images"].append({"name": n.image.name, "filepath": n.image.filepath})
    out["materials"].append(e)

with open(outpath, "w", encoding="utf-8") as f:
    json.dump(out, f, ensure_ascii=False, indent=1)
print("WROTE", outpath)
