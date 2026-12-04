# Meshy의 글 -> 동작이 낸 FBX(모델과 질감이 같이 들어 있어 23MB)에서 뼈대와 동작만 남겨 다시 낸다. 창 없이 돈다.
#   blender -b --python Tools/meshy-motion-to-fbx.py -- <받은.fbx> <낼.fbx>
# 낸 FBX를 Game/Assets/_Anseong/Art/BossMecha/Motions/ 에 넣으면 BossMotionImport가 사람형 동작으로 들여온다.
import bpy, sys

src, dst = sys.argv[sys.argv.index('--') + 1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
for o in list(bpy.data.objects):
    if o.type != 'ARMATURE':
        bpy.data.objects.remove(o, do_unlink=True)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
sc = bpy.context.scene
r = arm.animation_data.action.frame_range
sc.frame_start, sc.frame_end = int(round(r[0])), int(round(r[1]))


def world(bone, f):
    sc.frame_set(f)
    return (arm.matrix_world @ arm.pose.bones[bone].matrix).translation.copy()


names = [b.name for b in arm.data.bones]
hips = next((n for n in names if n.lower().endswith('hips')), names[0])
a, b = world(hips, sc.frame_start), world(hips, sc.frame_end)
print('MOTION', dst.replace('\\', '/').split('/')[-1], 'bones', len(names), 'fps', sc.render.fps, 'frames', sc.frame_start, sc.frame_end,
      'hips', tuple(round(v, 2) for v in a), '->', tuple(round(v, 2) for v in b))

bpy.ops.object.select_all(action='DESELECT')
arm.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'ARMATURE'},
                         add_leaf_bones=False, bake_anim=True, bake_anim_use_all_bones=True,
                         bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                         bake_anim_simplify_factor=0.0)
