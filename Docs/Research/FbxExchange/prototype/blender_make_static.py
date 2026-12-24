import bpy,sys
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.mesh.primitive_cube_add(size=1,location=(0,0,0.5)); a=bpy.context.object; a.name="base"
bpy.ops.mesh.primitive_cube_add(size=1,location=(3,0,2)); b=bpy.context.object; b.name="far"; b.scale=(2,1,1)
bpy.ops.mesh.primitive_cube_add(size=1,location=(0,1,0)); c=bpy.context.object; c.name="child"; c.parent=b
bpy.ops.mesh.primitive_cube_add(size=1,location=(-3,0,1)); d=bpy.context.object; d.name="mirror"; d.scale=(-1,1,1)
bpy.context.view_layer.update()
for o in bpy.data.objects:
    w=[o.matrix_world@v.co for v in o.data.vertices]; print("SRC",o.name,[round(min(p[i] for p in w),3) for i in range(3)],[round(max(p[i] for p in w),3) for i in range(3)])
bpy.ops.export_scene.fbx(filepath=sys.argv[sys.argv.index("--")+1])
