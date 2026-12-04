# Meshy가 만든 포 모델의 삼각형 수를 줄인다(펼친 그림 좌표는 그대로 두므로 질감은 같은 것을 쓴다).
#   blender -b --python docs/planning/boss-cannon/scripts/decimate.py -- <model.fbx> <out.fbx> <목표 삼각형 수>
import bpy, sys

src, dst, target = sys.argv[sys.argv.index('--') + 1:][:3]
target = int(target)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
before = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes)
for o in meshes:
    bpy.context.view_layer.objects.active = o
    m = o.modifiers.new('decimate', 'DECIMATE')
    m.ratio = min(1.0, target / max(1, before))
    m.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=m.name)
after = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes)
bpy.ops.object.select_all(action='DESELECT')
for o in meshes:
    o.select_set(True)
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'MESH'}, mesh_smooth_type='FACE',
                         add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('TRIANGLES', before, '->', after, [tuple(round(v, 3) for v in o.dimensions) for o in meshes])
