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
#   roll: 그 방향 자체를 축으로 돈다(대검을 제 축으로 돌려 날이 서는 쪽을 바꿀 때, DIR을 날 방향으로).
#   right / forward / up: 보스 기준 축(첫 장에서 왼어깨 → 오른어깨가 right, 위가 up, forward = up × right)의 둘레로 돈다(오른손 법칙).
#   forward +는 위를 오른쪽으로 넘긴다(머리 위의 칼은 오른쪽으로, 아래로 뻗은 칼은 왼쪽으로: 휘두르는 면이 오른 위 → 왼 아래로 기운다).
#   right +는 위를 뒤로 넘긴다(머리 위의 칼은 뒤로 젖혀지고, 앞으로 뻗은 칼은 위로 들린다).
# MOVE=<오른쪽>,<위>,<앞>: 돌리지 않고 뼈를 보스 기준으로 그만큼(m, 키 35m 기준) 옮긴다(골반 mixamorig:Hips를 앞으로 밀어 넣을 때). 창은 ANGLE과 같다.
# 프레임은 팀원 프레임 표처럼 1부터 센 장 번호다. FROM~FULL 사이에 0에서 ANGLE까지 부드럽게 들어가고, UNTIL~OUT_BY에 다시 0으로 돌아온다.
# 여러 번 돌리려면 결과를 다시 넣어 한 번 더 돌리거나, OPS=<목록.json>(위 인자의 묶음을 차례로 담은 JSON 목록)으로 한 번에 준다.
# PROBE=<처음>-<끝>: 돌리기 전과 뒤의 대검(손 → 끝 20m, 키 35m 기준)을 장마다 재어 보고서에 적는다(보스 기준 x 오른쪽, y 위, z 앞).
#   날이 서는 쪽은 손목에서 가운뎃손가락 뿌리 쪽(게임이 대검을 놓는 기준). 결과 파일을 '-'로 주면 쓰지 않고 재기만 한다.
import bpy, sys, json, math, addon_utils
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index('--') + 1:]
src, dst = args[:2]
A = dict(a.split('=', 1) for a in args[2:])
ops = json.load(open(A['OPS'], encoding='utf-8')) if 'OPS' in A else ([A] if 'BONE' in A else [])
report = {'args': A, 'ops': ops}

def smooth(k):
    k = min(1.0, max(0.0, k)); return k * k * (3 - 2 * k)

def weight(op, n):
    f_from = int(op['FROM']); f_full = int(op.get('FULL', f_from + 1))
    w = smooth((n - f_from) / float(max(1, f_full - f_from)))
    if 'UNTIL' in op and 'OUT_BY' in op:
        f_until, f_out = int(op['UNTIL']), int(op['OUT_BY'])
        w *= 1.0 - smooth((n - f_until) / float(max(1, f_out - f_until)))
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

def W(name):
    return (arm.matrix_world @ arm.pose.bones[name].matrix).translation.copy()

# 보스 기준 축(첫 장): 왼어깨 → 오른어깨가 right, 위가 up, forward = up × right.
up = Vector((0.0, 0.0, 1.0))
sc.frame_set(start)
right = W('mixamorig:RightArm') - W('mixamorig:LeftArm'); right.z = 0.0; right.normalize()
forward = up.cross(right)
origin = arm.matrix_world.translation.copy()
per = 35.0 * 0.93 / max(1e-6, W('mixamorig:Head').z - min(W('mixamorig:LeftFoot').z, W('mixamorig:RightFoot').z))
report.update(right=list(right), forward=list(forward), metres_per_unit=per)

def boss(v, point=True):
    if point: v = v - origin
    return [round(v.dot(right) * per, 2), round(v.dot(up) * per, 2), round(v.dot(forward) * per, 2)]

def probe(lo, hi):
    rows, last = [], None
    for f in range(start, end + 1):
        n = f - start + 1
        if n < lo - 1 or n > hi: continue
        sc.frame_set(f)
        hand = W('mixamorig:RightHand')
        blade = (W('mixamorig:RightHandMiddle1') - W('mixamorig:RightHandPinky1')).normalized()
        edge = W('mixamorig:RightHandMiddle1') - hand
        edge = (edge - blade * edge.dot(blade)).normalized()
        tip = hand + blade * (20.0 / per)
        lead = -1.0
        if last is not None:
            move = tip - last
            move = move - blade * move.dot(blade)
            if move.length * per > 0.3: lead = math.degrees(move.angle(edge))
        last = tip
        if n >= lo:
            rows.append(dict(n=n, tip=boss(tip), hand=boss(hand), shoulder=boss(W('mixamorig:RightArm')), blade=[round(v.dot(ax), 3) for ax in (right, up, forward) for v in [blade]], edge=[round(v.dot(ax), 3) for ax in (right, up, forward) for v in [edge]], lead=round(lead)))
    return rows

if 'PROBE' in A:
    lo, hi = (int(v) for v in A['PROBE'].split('-'))
    report['before'] = probe(lo, hi)

moved = []
for k, op in enumerate(ops):
    bone_name = op['BONE']; tip_name = op.get('TIP', bone_name)
    dir_from, dir_to = op['DIR'].split('>') if 'DIR' in op else (None, None)
    angle = float(op.get('ANGLE', 0)); axis_mode = op.get('AXIS', 'pitch')
    move = [float(v) for v in op['MOVE'].split(',')] if 'MOVE' in op else None
    pb = arm.pose.bones[bone_name]; tip = arm.pose.bones[tip_name]
    for f in range(start, end + 1):
        n = f - start + 1  # 프레임 표의 번호
        w = weight(op, n)
        if w <= 1e-4: continue
        sc.frame_set(f)
        world = arm.matrix_world @ pb.matrix
        pivot = world.translation.copy()
        tip_before = (arm.matrix_world @ tip.matrix).translation.copy()
        if move is not None:
            shift = (right * move[0] + up * move[1] + forward * move[2]) * (w / per)
            pb.matrix = arm.matrix_world.inverted() @ (Matrix.Translation(shift) @ world)
            bpy.context.view_layer.update()
            pb.keyframe_insert('location', frame=f)
            moved.append([k, n, round(w, 2), round(shift.length * per, 3)])
            continue
        if dir_from:
            way = (arm.matrix_world @ arm.pose.bones[dir_to].matrix).translation - (arm.matrix_world @ arm.pose.bones[dir_from].matrix).translation
        else:
            way = tip_before - pivot
        if axis_mode == 'pitch': axis = way.cross(up)
        elif axis_mode == 'roll': axis = way.copy()
        elif axis_mode == 'right': axis = right.copy()
        elif axis_mode == 'forward': axis = forward.copy()
        else: axis = up.copy()
        if axis.length < 1e-6: continue
        axis.normalize()
        turn = Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(angle * w), 4, axis) @ Matrix.Translation(-pivot)
        pb.matrix = arm.matrix_world.inverted() @ (turn @ world)
        bpy.context.view_layer.update()
        mode = pb.rotation_mode
        pb.keyframe_insert('rotation_quaternion' if mode == 'QUATERNION' else 'rotation_axis_angle' if mode == 'AXIS_ANGLE' else 'rotation_euler', frame=f)
        tip_after = (arm.matrix_world @ tip.matrix).translation
        moved.append([k, n, round(w, 2), round((tip_after - tip_before).length, 4)])
report['frames_changed'] = moved

if 'PROBE' in A:
    report['after'] = probe(lo, hi)

if dst != '-':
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
