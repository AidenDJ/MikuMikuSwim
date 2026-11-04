import bpy
import sys
import json
import os

argv = sys.argv
args = argv[argv.index("--") + 1:] if "--" in argv else []
pmx = args[0]

try:
    bpy.ops.preferences.addon_enable(module="bl_ext.user_default.mmd_tools")
except Exception as e:
    print("addon enable:", e)

# clean scene
bpy.ops.wm.read_factory_settings(use_empty=True)
try:
    bpy.ops.preferences.addon_enable(module="bl_ext.user_default.mmd_tools")
except Exception as e:
    print("addon enable2:", e)

print("importing", pmx)
bpy.ops.mmd_tools.import_model(filepath=pmx, scale=0.08, types={"MESH", "ARMATURE", "MORPHS", "PHYSICS"}, clean_model=True)

out = {"pmx": pmx, "objects": [], "armatures": [], "materials": [], "images": []}

for ob in bpy.data.objects:
    out["objects"].append({"name": ob.name, "type": ob.type, "parent": ob.parent.name if ob.parent else None,
                           "location": list(ob.location), "scale": list(ob.scale)})
    if ob.type == "MESH":
        out["objects"][-1]["verts"] = len(ob.data.vertices)
        out["objects"][-1]["polys"] = len(ob.data.polygons)
        out["objects"][-1]["materials"] = [m.name if m else None for m in ob.data.materials]
        out["objects"][-1]["vgroups"] = len(ob.vertex_groups)
        out["objects"][-1]["shape_keys"] = len(ob.data.shape_keys.key_blocks) if ob.data.shape_keys else 0
    if ob.type == "ARMATURE":
        bones = []
        for b in ob.data.bones:
            bones.append({"name": b.name, "parent": b.parent.name if b.parent else None,
                          "head": list(ob.matrix_world @ b.head_local),
                          "tail": list(ob.matrix_world @ b.tail_local)})
        out["armatures"].append({"object": ob.name, "bones": bones})

for m in bpy.data.materials:
    entry = {"name": m.name}
    if m.use_nodes:
        tex = []
        for n in m.node_tree.nodes:
            if n.type == "TEX_IMAGE" and n.image:
                tex.append(n.image.name)
        entry["images"] = tex
    out["materials"].append(entry)

for im in bpy.data.images:
    out["images"].append({"name": im.name, "size": list(im.size), "filepath": im.filepath})

# bounds of all mesh verts in world space
import mathutils
mins = [1e9, 1e9, 1e9]
maxs = [-1e9, -1e9, -1e9]
for ob in bpy.data.objects:
    if ob.type != "MESH":
        continue
    for v in ob.data.vertices:
        w = ob.matrix_world @ v.co
        for i in range(3):
            mins[i] = min(mins[i], w[i])
            maxs[i] = max(maxs[i], w[i])
out["bounds_min"] = mins
out["bounds_max"] = maxs

with open(args[1], "w", encoding="utf-8") as f:
    json.dump(out, f, ensure_ascii=False, indent=1)
print("WROTE", args[1])
