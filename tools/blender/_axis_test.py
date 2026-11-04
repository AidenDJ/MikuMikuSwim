import bpy
bpy.ops.wm.read_factory_settings(use_empty=True)
me=bpy.data.meshes.new("tri")
me.from_pydata([(1,0,0),(0,-1,0),(0,0,1)],[],[(0,1,2)])
me.update()
ob=bpy.data.objects.new("tri",me); bpy.context.collection.objects.link(ob)
bpy.context.view_layer.objects.active=ob; ob.select_set(True)
bpy.ops.export_scene.fbx(filepath=r"G:\美丽水世界模型替换\notes\axis_test.fbx", use_selection=True,
    apply_unit_scale=True, apply_scale_options='FBX_SCALE_NONE', axis_forward='-Z', axis_up='Y',
    object_types={'MESH'}, use_mesh_modifiers=True, add_leaf_bones=False, use_ascii=True,
    bake_anim=False, path_mode='AUTO')
print("done")
