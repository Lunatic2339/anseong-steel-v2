# Kimodo(또는 다른 곳)에서 받은 BVH 동작을 Unity가 읽는 FBX로 바꾼다. 창 없이 돈다.
# blender -b --python Tools/bvh-to-fbx.py -- <받은.bvh> <낼.fbx>
# 낸 FBX를 Game/Assets/_Anseong/Art/BossMecha/Motions/ 에 넣으면 BossMotionImport가 사람형 동작으로 들여온다.
# 받은 파일은 저장소 밖의 따로 만든 폴더에 두고, 경로만 넘긴다.
import bpy, sys, addon_utils

src, dst = sys.argv[sys.argv.index('--') + 1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
for mod in ('io_anim_bvh', 'io_scene_fbx'):
    try:
        addon_utils.enable(mod, default_set=False)
    except Exception as e:
        print('addon', mod, e)

bpy.ops.import_anim.bvh(filepath=src, global_scale=0.01, frame_start=1, use_fps_scale=False,
                        update_scene_fps=True, update_scene_duration=True, rotate_mode='NATIVE',
                        axis_forward='-Z', axis_up='Y')
arm = bpy.context.object
r = arm.animation_data.action.frame_range
bpy.context.scene.frame_start, bpy.context.scene.frame_end = int(r[0]), int(r[1])
print('armature', arm.name, 'bones', len(arm.data.bones), 'fps', bpy.context.scene.render.fps,
      'frames', bpy.context.scene.frame_start, bpy.context.scene.frame_end)

# 잰 것: 엉덩이가 6초 동안 어디로 얼마나 갔는지, 발 높이
sc = bpy.context.scene
def world(bone, f):
    sc.frame_set(f)
    return (arm.matrix_world @ arm.pose.bones[bone].matrix).translation.copy()
a, b = world('Hips', sc.frame_start), world('Hips', sc.frame_end)
print('hips start', tuple(round(v, 3) for v in a), 'end', tuple(round(v, 3) for v in b))
for foot in ('LeftFoot', 'RightFoot'):
    zs = [world(foot, f).z for f in range(sc.frame_start, sc.frame_end + 1)]
    print(foot, 'height min', round(min(zs), 3), 'max', round(max(zs), 3))

bpy.ops.object.select_all(action='DESELECT')
arm.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'ARMATURE'},
                         add_leaf_bones=False, bake_anim=True, bake_anim_use_all_bones=True,
                         bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                         bake_anim_simplify_factor=0.0, axis_forward='-Z', axis_up='Y')
print('wrote', dst)
