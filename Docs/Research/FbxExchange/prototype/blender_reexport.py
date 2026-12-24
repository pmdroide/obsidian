import bpy,sys
a=sys.argv[sys.argv.index("--")+1:]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.context.scene.render.fps=30; bpy.ops.import_scene.fbx(filepath=a[0]); bpy.ops.export_scene.fbx(filepath=a[1], add_leaf_bones=False)
