# 기존 동작 FBX의 한 부분만 고친다(Blender, 창 없이): 뼈 하나를 그 뿌리(관절) 둘레로 돌려, 그 아래 뼈가 통째로 따라 돌게 한다.
# Tools/cascadeur/rotate_chain.py와 같은 일을 한다. 묶음을 통째로 돌리므로 뼈 길이와 묶음 안의 관절 각도는 원본 그대로다.
# 자세를 새로 짓는 것이 아니라 있는 자세를 돌려 놓는 것이다. 팀원이 Blender로 낸 파일(AN_*, ST_*)은 Cascadeur가 동작을 1장으로만 읽어서 이것을 쓴다.
#
#   blender -b --python Tools/blender-rotate-chain.py -- <원본.fbx> <결과.fbx> BONE=mixamorig:RightArm TIP=mixamorig:RightHand \
#           ANGLE=-35 FROM=75 FULL=85 [UNTIL=95 OUT_BY=107] [AXIS=pitch] [REPORT=<보고.json>]
#
# BONE: 돌릴 뼈(그 뼈의 머리, 즉 관절이 중심). TIP: pitch의 방향을 정하는 뼈(BONE 머리에서 TIP 머리로 가는 방향).
# DIR=뼈A>뼈B: pitch의 방향을 뼈A 머리에서 뼈B 머리로 가는 방향으로 정한다(TIP 대신). 대검의 날 방향은 손에 붙인 대검과 같게
#   DIR=mixamorig:RightHandPinky1>mixamorig:RightHandMiddle1 (새끼손가락 뿌리에서 가운뎃손가락 뿌리 쪽)로 준다.
# AXIS=pitch: 그 방향을 위로 들어 올린다(ANGLE이 음수면 내린다). yaw: 세로축 둘레로 돈다(+는 위에서 볼 때 반시계).
# 프레임은 팀원 프레임 표처럼 1부터 센 장 번호다. FROM~FULL 사이에 0에서 ANGLE까지 부드럽게 들어가고, UNTIL~OUT_BY에 다시 0으로 돌아온다.
# 여러 번 돌리려면 결과를 다시 넣어 한 번 더 돌린다.
import bpy, sys, json, math, addon_utils
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index('--') + 1:]
src, dst = args[:2]
A = dict(a.split('=', 1) for a in args[2:])
bone_name = A['BONE']; tip_name = A.get('TIP', bone_name)
dir_from, dir_to = A['DIR'].split('>') if 'DIR' in A else (None, None)
angle = float(A['ANGLE']); axis_mode = A.get('AXIS', 'pitch')
f_from = int(A['FROM']); f_full = int(A.get('FULL', f_from + 1))
f_until = int(A['UNTIL']) if 'UNTIL' in A else None
f_out = int(A['OUT_BY']) if 'OUT_BY' in A else None
report = {'args': A}

def smooth(k):
    k = min(1.0, max(0.0, k)); return k * k * (3 - 2 * k)

def weight(n):
    w = smooth((n - f_from) / float(max(1, f_full - f_from)))
    if f_until is not None and f_out is not None: w *= 1.0 - smooth((n - f_until) / float(max(1, f_out - f_until)))
    return w

bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable('io_scene_fbx', default_set=False)
bpy.ops.import_scene.fbx(filepath=src)
arm = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
action = arm.animation_data.action
start, end = (int(round(v)) for v in action.frame_range)
sc = bpy.context.scene
sc.frame_start, sc.frame_end = start, end
report.update(armature=arm.name, action=action.name, frame_range=[start, end], fps=sc.render.fps)

pb = arm.pose.bones[bone_name]; tip = arm.pose.bones[tip_name]
up = Vector((0.0, 0.0, 1.0))
moved = []
for f in range(start, end + 1):
    n = f - start + 1  # 프레임 표의 번호
    w = weight(n)
    if w <= 1e-4: continue
    sc.frame_set(f)
    world = arm.matrix_world @ pb.matrix
    pivot = world.translation.copy()
    tip_before = (arm.matrix_world @ tip.matrix).translation.copy()
    if dir_from:
        way = (arm.matrix_world @ arm.pose.bones[dir_to].matrix).translation - (arm.matrix_world @ arm.pose.bones[dir_from].matrix).translation
    else:
        way = tip_before - pivot
    if axis_mode == 'pitch':
        axis = way.cross(up)
    else:
        axis = up.copy()
    if axis.length < 1e-6: continue
    axis.normalize()
    turn = Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(angle * w), 4, axis) @ Matrix.Translation(-pivot)
    pb.matrix = arm.matrix_world.inverted() @ (turn @ world)
    bpy.context.view_layer.update()
    mode = pb.rotation_mode
    pb.keyframe_insert('rotation_quaternion' if mode == 'QUATERNION' else 'rotation_axis_angle' if mode == 'AXIS_ANGLE' else 'rotation_euler', frame=f)
    tip_after = (arm.matrix_world @ tip.matrix).translation
    moved.append([n, round(w, 2), round((tip_after - tip_before).length, 4)])
report['frames_changed'] = moved

bpy.ops.object.select_all(action='DESELECT')
arm.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'ARMATURE'},
                         add_leaf_bones=False, bake_anim=True, bake_anim_use_all_bones=True,
                         bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                         bake_anim_simplify_factor=0.0, axis_forward='-Z', axis_up='Y')
report['wrote'] = dst
if 'REPORT' in A:
    open(A['REPORT'], 'w', encoding='utf-8').write(json.dumps(report, ensure_ascii=False, indent=1))
print('rotate-chain done', len(moved), 'frames', dst)
