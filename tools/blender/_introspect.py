import bpy
p=r"G:\美丽水世界模型替换\assets\model\YYB Hatsune Miku_Default\YYB Miku.pmx"
try: bpy.ops.preferences.addon_enable(module="bl_ext.user_default.mmd_tools")
except Exception as e: print(e)
bpy.ops.wm.read_factory_settings(use_empty=True)
try: bpy.ops.preferences.addon_enable(module="bl_ext.user_default.mmd_tools")
except Exception as e: print(e)
bpy.ops.mmd_tools.import_model(filepath=p, scale=0.08, types={"MESH","ARMATURE"}, clean_model=True)
for o in bpy.data.objects:
    print(o.name, o.type, "parent=", o.parent.name if o.parent else None, "parent_type=", o.parent_type, "mods=", [(m.name,m.type,getattr(m,'object',None).name if getattr(m,'object',None) else None) for m in o.modifiers])
arm=[o for o in bpy.data.objects if o.type=='ARMATURE'][0]
print("arm matrix", [list(r) for r in arm.matrix_world])
print("arm scale", list(arm.scale))
mesh=[o for o in bpy.data.objects if o.type=='MESH'][0]
print("mesh matrix", [list(r) for r in mesh.matrix_world])
print("parents of arm bones sample")
for n in ["腕.L","ひじ.L","手首.L","足.L","ひざ.L"]:
    b=arm.data.bones.get(n)
    if b: print(n,"head",list(b.head_local),"tail",list(b.tail_local),"roll",b.roll)
