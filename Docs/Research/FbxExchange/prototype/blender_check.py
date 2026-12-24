import bpy, sys
path = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.scene.render.fps = 30
bpy.ops.import_scene.fbx(filepath=path)
obs = list(bpy.data.objects)
print("OBJECTS", [(o.name, o.type, tuple(round(v,3) for v in o.scale), tuple(round(v,3) for v in o.rotation_euler)) for o in obs if o.type != 'MESH'], "meshes", sum(o.type=='MESH' for o in obs))
for m in bpy.data.materials: 
    b = m.node_tree.nodes.get("Principled BSDF") if m.node_tree else None
    print("MAT", m.name, [round(x,3) for x in m.diffuse_color], [ (n.image.filepath) for n in (m.node_tree.nodes if m.node_tree else []) if n.type=='TEX_IMAGE'])
print("ACTIONS", [(a.name, tuple(a.frame_range)) for a in bpy.data.actions])
arm = [o for o in obs if o.type=='ARMATURE']
for a in arm: print("BONES", len(a.data.bones), [b.name for b in a.data.bones][:4])
def bounds(tag):
    dg = bpy.context.evaluated_depsgraph_get(); lo=[1e9]*3; hi=[-1e9]*3
    for o in obs:
        if o.type!='MESH': continue
        e=o.evaluated_get(dg); me=e.to_mesh()
        for v in me.vertices:
            p=e.matrix_world@v.co
            for i in range(3): lo[i]=min(lo[i],p[i]); hi[i]=max(hi[i],p[i])
        e.to_mesh_clear()
    print(tag, [round(x,4) for x in lo], [round(x,4) for x in hi])
for a in arm: a.data.pose_position='REST'
bpy.context.view_layer.update(); bounds("REST")
for a in arm: a.data.pose_position='POSE'
wave=[a for a in bpy.data.actions if 'Wave' in a.name]
if wave and arm:
    arm[0].animation_data_create(); arm[0].animation_data.action=wave[0]
    if hasattr(arm[0].animation_data,'action_slot') and wave[0].slots: arm[0].animation_data.action_slot=wave[0].slots[0]
    st=wave[0].frame_range[0]
    for t in (0,0.4,1.0):
        bpy.context.scene.frame_set(int(round(st+t*30))); bounds("WAVE %.1f"%t)
