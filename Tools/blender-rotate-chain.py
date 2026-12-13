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
# FOOT=<발 뼈>(+MOVE, LIFT, PIN): 발을 옮겨 디디고 다리 두 마디를 굽혀 맞춘다. RETIME=새장:옛장,...: 구간을 다시 채운다. POLE=<위팔 뼈>: 팔꿈치만 이어 준다.
# BRIDGE=<처음>-<끝> BONES=<뼈>,...: 그 뼈들만 처음 장과 끝 장 사이를 부드럽게 잇는다(원본이 한 장에 건너뛰는 곳). pitch는 TIP(방향을 정하는 뼈)을 꼭 준다(없으면 돌지 않는다).
#   자세한 것은 각 함수의 설명과 docs/tools/동작-도구.md 4절.
# HOLD=<장> BONES=<뼈>,... FROM=.. [FULL UNTIL OUT_BY]: 그 뼈들을 창 안에서 그 장의 자세(제 부모 기준)로 둔다(다리면 굽힘이 그대로 유지된다). hold의 설명.
# SPIN=<처음>-<끝> STEPS=R:20-25:1.8:-50,L:27-37:2.6:-50,... [WIDE=1.12]: 몸을 한 바퀴 돌리는 구간에 걸음을 넣는다(축발은 박고 다른 발을 들어 돌려 디딘다). spin_steps의 설명.
# 팀원 B의 파일처럼 보스 모델 자체 뼈대(root_x_03, arm_stretch_r_036 …)면 mixamorig: 이름을 그 뼈대의 같은 뼈로 읽는다(BOSS_RIG).
import bpy, sys, json, math, addon_utils
from mathutils import Matrix, Vector, Quaternion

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

# 팀원 B의 파일(ST_4~6, AN_swing2, AN_spin)은 Mixamo가 아니라 보스 모델 자체 뼈대(root_x_03, arm_stretch_r_036 ...)로 나온다.
# 그 뼈대면 mixamorig: 이름을 그 뼈대의 같은 뼈로 읽는다(인자에 보스 뼈대 이름을 그대로 써도 된다).
# 등뼈는 Mixamo가 셋(Spine, Spine1, Spine2), 보스가 다섯이라 Spine → spine_01, Spine1 → spine_03, Spine2 → spine_05로 읽는다.
BOSS_RIG = {
    'Hips': 'root_x_03', 'Spine': 'spine_01_x_04', 'Spine1': 'spine_03_x_06', 'Spine2': 'spine_05_x_08', 'Neck': 'neck_x_010', 'Head': 'head_x_011',
    'RightShoulder': 'shoulder_r_035', 'RightArm': 'arm_stretch_r_036', 'RightForeArm': 'forearm_stretch_r_038', 'RightHand': 'hand_r_041',
    'RightHandMiddle1': 'middle1_r_043', 'RightHandPinky1': 'pinky1_r_047',
    'LeftShoulder': 'shoulder_l_012', 'LeftArm': 'arm_stretch_l_013', 'LeftForeArm': 'forearm_stretch_l_016', 'LeftHand': 'hand_l_019',
    'LeftHandMiddle1': 'middle1_l_021', 'LeftHandPinky1': 'pinky1_l_025',
    'LeftUpLeg': 'thigh_stretch_l_057', 'LeftLeg': 'leg_stretch_l_058', 'LeftFoot': 'foot_l_059', 'LeftToeBase': 'toes_01_l_060',
    'RightUpLeg': 'thigh_stretch_r_065', 'RightLeg': 'leg_stretch_r_066', 'RightFoot': 'foot_r_067', 'RightToeBase': 'toes_01_r_068',
}
boss_rig = 'mixamorig:Hips' not in arm.pose.bones and 'root_x_03' in arm.pose.bones
report.update(rig='boss' if boss_rig else 'mixamo')

def P(name):
    if boss_rig and name.startswith('mixamorig:'): name = BOSS_RIG.get(name[len('mixamorig:'):], name)
    return arm.pose.bones[name]

def real_parent(pb):
    """보스 뼈대는 뼈마다 사이에 크기 보정 뼈(_scaleCompensation)가 끼어 있다. 그것을 건너뛴 부모."""
    pb = pb.parent
    while pb is not None and pb.name.endswith('_scaleCompensation'): pb = pb.parent
    return pb

def W(name):
    return (arm.matrix_world @ P(name).matrix).translation.copy()

# 보스 기준 축(첫 장): 왼어깨 → 오른어깨가 right, 위가 up, forward = up × right.
up = Vector((0.0, 0.0, 1.0))
sc.frame_set(start)
right = W('mixamorig:RightArm') - W('mixamorig:LeftArm'); right.z = 0.0; right.normalize()
forward = up.cross(right)
origin = arm.matrix_world.translation.copy()
per = 35.0 * 0.93 / max(1e-6, W('mixamorig:Head').z - min(W('mixamorig:LeftFoot').z, W('mixamorig:RightFoot').z))
report.update(right=list(right), forward=list(forward), metres_per_unit=per)
rest_tilt = {}
for name in ('mixamorig:LeftFoot', 'mixamorig:RightFoot'):
    m = (arm.matrix_world @ P(name).matrix).to_3x3().normalized()
    rest_tilt[name] = m.inverted() @ up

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
        # Meshy 뼈대(MS_*)는 손가락 뼈가 없다: 날 방향을 아래팔 → 손으로, 날이 서는 쪽은 위로 본다(팔다리 사이 거리를 잴 때 쓴다).
        try:
            blade = (W('mixamorig:RightHandMiddle1') - W('mixamorig:RightHandPinky1')).normalized()
            edge = W('mixamorig:RightHandMiddle1') - hand
        except KeyError:
            blade = (hand - W('mixamorig:RightForeArm')).normalized()
            edge = up.copy()
        edge = (edge - blade * edge.dot(blade)).normalized()
        tip = hand + blade * (20.0 / per)
        lead = -1.0
        if last is not None:
            move = tip - last
            move = move - blade * move.dot(blade)
            if move.length * per > 0.3: lead = math.degrees(move.angle(edge))
        last = tip
        if n >= lo:
            # 머리에서 대검 선(손 → 끝)까지 거리(m). 게임의 궤적 검사는 머리 굵기를 5.9m로 잰다(2026-12-12, 칼이 머리를 지나가는지 볼 때).
            head = W('mixamorig:Head')
            seg = tip - hand
            k = max(0.0, min(1.0, (head - hand).dot(seg) / max(1e-9, seg.dot(seg))))
            head_gap = round((head - (hand + seg * k)).length * per, 2)
            # 대검 선에서 몸 마디(선)까지 가장 가까운 거리(m): 오른허벅지, 오른정강이, 왼아래팔(포).
            def seg_gap(a, b, steps=24):
                pa, pb = W(a), W(b)
                return round(min((hand + seg * (i / steps) - (pa + (pb - pa) * max(0.0, min(1.0, (hand + seg * (i / steps) - pa).dot(pb - pa) / max(1e-9, (pb - pa).dot(pb - pa)))))).length for i in range(steps + 1)) * per, 2)
            gaps = dict(thigh_r=seg_gap('mixamorig:RightUpLeg', 'mixamorig:RightLeg'), shin_r=seg_gap('mixamorig:RightLeg', 'mixamorig:RightFoot'),
                        forearm_l=seg_gap('mixamorig:LeftForeArm', 'mixamorig:LeftHand'),
                        thigh_l=seg_gap('mixamorig:LeftUpLeg', 'mixamorig:LeftLeg'), shin_l=seg_gap('mixamorig:LeftLeg', 'mixamorig:LeftFoot'))
            # 팔과 몸 마디 사이 가장 가까운 거리(m, 선과 선): 아래팔이 허벅지를, 손이 머리를 지나가는지 본다(2026-12-13, 막 전환·마무리).
            def seg_seg(a, b, c, d, steps=24):
                pa, pb = W(a), W(b)
                best = 1e9
                for i in range(steps + 1):
                    q = pa + (pb - pa) * (i / steps)
                    pc, pd = W(c), W(d)
                    k2 = max(0.0, min(1.0, (q - pc).dot(pd - pc) / max(1e-9, (pd - pc).dot(pd - pc))))
                    best = min(best, (q - (pc + (pd - pc) * k2)).length)
                return round(best * per, 2)
            limbs = dict(rarm_rthigh=seg_seg('mixamorig:RightForeArm', 'mixamorig:RightHand', 'mixamorig:RightUpLeg', 'mixamorig:RightLeg'),
                         larm_rthigh=seg_seg('mixamorig:LeftForeArm', 'mixamorig:LeftHand', 'mixamorig:RightUpLeg', 'mixamorig:RightLeg'),
                         larm_lthigh=seg_seg('mixamorig:LeftForeArm', 'mixamorig:LeftHand', 'mixamorig:LeftUpLeg', 'mixamorig:LeftLeg'),
                         larm_chest=seg_seg('mixamorig:LeftForeArm', 'mixamorig:LeftHand', 'mixamorig:Spine', 'mixamorig:Neck'),
                         rhand_head=round((W('mixamorig:RightHand') - head).length * per, 2), rarm_head=seg_gap_pt(head, 'mixamorig:RightForeArm', 'mixamorig:RightHand'))
            rows.append(dict(n=n, tip=boss(tip), hand=boss(hand), shoulder=boss(W('mixamorig:RightArm')), head=boss(head), head_gap=head_gap, gaps=gaps, limbs=limbs, blade=[round(v.dot(ax), 3) for ax in (right, up, forward) for v in [blade]], edge=[round(v.dot(ax), 3) for ax in (right, up, forward) for v in [edge]], lead=round(lead),
                             hips=boss(W('mixamorig:Hips')), pelvis=round(math.degrees(math.atan2(-boss(W('mixamorig:RightUpLeg'))[2] + boss(W('mixamorig:LeftUpLeg'))[2], boss(W('mixamorig:RightUpLeg'))[0] - boss(W('mixamorig:LeftUpLeg'))[0])), 1), foot_l=boss(W('mixamorig:LeftFoot')), foot_r=boss(W('mixamorig:RightFoot')),
                             knee_l=round(bend('mixamorig:LeftUpLeg', 'mixamorig:LeftLeg', 'mixamorig:LeftFoot')), knee_r=round(bend('mixamorig:RightUpLeg', 'mixamorig:RightLeg', 'mixamorig:RightFoot')),
                             sole_l=round(tilt('mixamorig:LeftFoot')), sole_r=round(tilt('mixamorig:RightFoot'))))
    return rows

def seg_gap_pt(p, a, b):
    """점 p에서 마디(a → b)까지 거리(m)."""
    pa, pb = W(a), W(b)
    k = max(0.0, min(1.0, (p - pa).dot(pb - pa) / max(1e-9, (pb - pa).dot(pb - pa))))
    return round((p - (pa + (pb - pa) * k)).length * per, 2)

def bend(a, b, c):
    """무릎이 굽은 각(도). 0이면 다리가 쭉 펴졌다."""
    return math.degrees((W(b) - W(a)).angle(W(c) - W(b), 0.0))

def tilt(name):
    """발바닥이 첫 장보다 기운 각(도). 첫 장의 발바닥은 땅과 수평이라고 본다."""
    m = (arm.matrix_world @ P(name).matrix).to_3x3().normalized()
    return math.degrees((m @ rest_tilt[name]).angle(up, 0.0))

# 발을 옮길 때 기준: 아무것도 고치기 전(RETIME은 한 뒤), 장마다 발의 자리와 방향(세계).
original_feet = {}
def record_feet():
    for f in range(start, end + 1):
        sc.frame_set(f)
        for name in ('mixamorig:LeftFoot', 'mixamorig:RightFoot'):
            original_feet.setdefault(P(name).name, {})[f] = (arm.matrix_world @ P(name).matrix).copy()
record_feet()

def retime(k, op):
    """RETIME=새장:옛장,새장:옛장,...: 처음과 끝 사이의 장을 옛 장의 자세로 다시 채운다(사이마다 고르게 늘이거나 줄인다).
    처음과 끝 장은 그대로이고 그 바깥은 건드리지 않으니 동작의 길이와 다른 박자는 그대로다.
    차는 다리가 펴지는 구간을 늘여 툭 차는 대신 밀어 넣게 할 때 쓴다. 다른 고침보다 먼저 준다(창은 새 장 번호로)."""
    pts = sorted((float(a), float(b)) for a, b in (p.split(':') for p in op['RETIME'].split(',')))
    def old(n):
        for (n0, o0), (n1, o1) in zip(pts, pts[1:]):
            if n0 <= n <= n1: return o0 + (o1 - o0) * (n - n0) / max(1e-6, n1 - n0)
        return n
    bones = list(arm.pose.bones)
    # 장 사이 자세는 앞뒤 온 장의 자세를 뼈마다 가장 짧은 회전으로 잇는다. 곡선을 장 사이에서 읽으면 회전값의 부호가 뒤집힌 곳(팀원 B 회전 베기의 팔꿈치 잇기 자리)에서
    # 아래팔이 한 틱에 155도 돌았다(2026-12-11, 회전 베기를 빨라지게 다시 채울 때).
    whole = {}
    def pose_at(f):
        if f not in whole:
            sc.frame_set(f)
            whole[f] = {pb.name: pb.matrix_basis.copy() for pb in bones}
        return whole[f]
    poses = {}
    for f in range(start, end + 1):
        n = f - start + 1
        if not (pts[0][0] < n < pts[-1][0]): continue
        g = old(n) + start - 1
        f0 = int(math.floor(g)); t = g - f0
        A, B = pose_at(f0), pose_at(min(end, f0 + 1))
        # 한 장에 120도 넘게 도는 뼈가 있는 장 사이(팔꿈치 잇기로 위팔이 제 축으로 168도 돌아간 곳)는 섞지 않고 가까운 온 장의 자세를 통째로 쓴다.
        # 섞으면 반쯤 돌아간 위팔을 사람형으로 옮기며 아래팔이 한 틱에 155도 돌았고, 그 뼈만 끊고 아래뼈를 섞으면 손이 한 틱에 4m 튀었다(2026-12-11). 원본에서도 한 장에 넘어가던 곳이다.
        if any(A[pb.name].to_quaternion().rotation_difference(B[pb.name].to_quaternion()).angle > math.radians(120) for pb in bones):
            poses[f] = {k: v.copy() for k, v in (A if t < 0.5 else B).items()}
            continue
        pose = {}
        for pb in bones:
            ma, mb = A[pb.name], B[pb.name]
            la, ra, sa = ma.decompose(); lb, rb, sb = mb.decompose()
            if ra.dot(rb) < 0.0: rb.negate()
            pose[pb.name] = Matrix.LocRotScale(la.lerp(lb, t), ra.slerp(rb, t), sa.lerp(sb, t))
        poses[f] = pose
    for f, pose in poses.items():
        for pb in bones:
            pb.matrix_basis = pose[pb.name]
            pb.keyframe_insert('location', frame=f); keyframe(pb, f)
        moved.append([k, f - start + 1, 1.0, round(old(f - start + 1), 2)])
    bpy.context.view_layer.update()
    original_feet.clear(); record_feet()

def bridge(k, op):
    """BRIDGE=<처음>-<끝>, BONES=<뼈>,<뼈>,...: 처음 장과 끝 장 사이를 그 뼈들만 두 장의 자세로 부드럽게 잇는다(뼈마다 제 부모 기준 회전을 가장 짧게).
    원본이 한 장에 건너뛰는 곳(Meshy 모아 쏘기 79→80장에 왼허벅지가 31도, 게임에서는 한 틱 119도)에 쓴다. 다른 뼈와 박자는 그대로다(2026-12-12)."""
    a, b = (int(v) for v in op['BRIDGE'].split('-'))
    names = [P(n.strip()).name for n in op['BONES'].split(',')]
    def basis(f):
        sc.frame_set(f + start - 1)
        return {n: arm.pose.bones[n].matrix_basis.copy() for n in names}
    A, B = basis(a), basis(b)
    for n in range(a + 1, b):
        t = smooth((n - a) / float(b - a)); f = n + start - 1
        sc.frame_set(f)
        for name in names:
            la, ra, sa = A[name].decompose(); lb, rb, sb = B[name].decompose()
            if ra.dot(rb) < 0.0: rb.negate()
            pb = arm.pose.bones[name]
            pb.matrix_basis = Matrix.LocRotScale(pb.matrix_basis.to_translation(), ra.slerp(rb, t), sa.lerp(sb, t))
            keyframe(pb, f)
        moved.append([k, n, round(t, 2), 0.0])
    bpy.context.view_layer.update()

def hold(k, op):
    """HOLD=<장>, BONES=<뼈>,..., FROM~FULL[~UNTIL~OUT_BY]: 창 안의 장에서 그 뼈들의 회전을 그 장의 것(제 부모 기준)으로 바꾼다(들고 나는 곳은 섞는다).
    있는 자세를 빌려 오는 것이다. 다리에 쓰면 동작 속 발이 골반을 따라 조금 움직인다. 게임에서 디딘 발은 땅에 묶이므로 보통은 그대로 둔다.
    FOOT으로 발목을 원래 자리에 맞추면 원본에서 발이 내려가는 곳에 다리가 다시 곧게 펴져, 게임에서 무릎이 잠깐 1m 안으로 들어갔다 돌아왔다(모아 쏘기 77~81장).
    Meshy 모아 쏘기의 왼다리: 모으는 동안 무릎이 안으로 모였다가(발끝보다 50~110도 안쪽) 쏜 뒤 다리가 곧게 펴지는 80장에서 무릎이 바깥 뒤로 넘어가
    게임에서 디딘 왼다리의 무릎이 안팎으로 출렁였다. 무릎이 앞을 향하는 60장의 다리를 빌렸다(2026-12-12)."""
    at = int(op['HOLD'])
    names = [P(n.strip()).name for n in op['BONES'].split(',')]
    sc.frame_set(at + start - 1)
    held = {n: arm.pose.bones[n].matrix_basis.to_quaternion() for n in names}
    # 원래 자세를 먼저 모든 장에서 재 둔다(키가 몇 장 걸러 하나인 파일은 키를 넣은 뒤 다음 장 값이 끌려간다. 돌리기와 같은 까닭, 2026-12-13).
    base = {}
    for f in range(start, end + 1):
        if (weight(op, f - start + 1) if 'FROM' in op else 1.0) <= 1e-4: continue
        sc.frame_set(f)
        base[f] = {name: arm.pose.bones[name].matrix_basis.copy() for name in names}
    for f in range(start, end + 1):
        n = f - start + 1
        w = weight(op, n) if 'FROM' in op else 1.0
        if w <= 1e-4: continue
        sc.frame_set(f)
        for name in names:
            pb = arm.pose.bones[name]
            loc, rot, scale = base[f][name].decompose()
            to = held[name].copy()
            if rot.dot(to) < 0.0: to.negate()
            pb.matrix_basis = Matrix.LocRotScale(loc, rot.slerp(to, w), scale)
            keyframe(pb, f)
        moved.append([k, n, round(w, 2), 0.0])
    bpy.context.view_layer.update()

def keyframe(pb, f):
    mode = pb.rotation_mode
    pb.keyframe_insert('rotation_quaternion' if mode == 'QUATERNION' else 'rotation_axis_angle' if mode == 'AXIS_ANGLE' else 'rotation_euler', frame=f)

def set_world(pb, world):
    pb.matrix = arm.matrix_world.inverted() @ world
    bpy.context.view_layer.update()

def turn_about(pb, pivot, quat):
    world = arm.matrix_world @ pb.matrix
    set_world(pb, Matrix.Translation(pivot) @ quat.to_matrix().to_4x4() @ Matrix.Translation(-pivot) @ world)

def pin_weight(op, n):
    """PIN=a,b,c,d: a~b에 발 맞추기를 켜고 c~d에 끈다. 없으면 옮기는 창(FROM~OUT_BY) 안에서만, 창도 없으면 처음부터 끝까지 켠다.
    한 파일에 박자가 여럿이면 창 밖을 건드리지 않게 PIN이나 창을 꼭 준다(원본 자리로 되돌려 다른 고침을 지운다)."""
    if 'PIN' not in op:
        if 'FROM' not in op: return 1.0
        last = int(op.get('OUT_BY', op.get('FULL', int(op['FROM']) + 1)))
        return 1.0 if int(op['FROM']) <= n <= last else 0.0
    a, b, c, d = (int(v) for v in op['PIN'].split(','))
    return smooth((n - a) / float(max(1, b - a))) * (1.0 - smooth((n - c) / float(max(1, d - c))))

def lift(op, n):
    """옮기는 동안(FROM~FULL, UNTIL~OUT_BY) 발을 드는 높이(m): 가운데에서 LIFT, 시작과 끝은 0."""
    h = float(op.get('LIFT', 0))
    f_from, f_full = int(op['FROM']), int(op.get('FULL', int(op['FROM']) + 1))
    k = (n - f_from) / float(max(1, f_full - f_from))
    if 'UNTIL' in op and 'OUT_BY' in op and n > f_full:
        f_until, f_out = int(op['UNTIL']), int(op['OUT_BY'])
        k = (n - f_until) / float(max(1, f_out - f_until))
    return h * math.sin(math.pi * k) if 0.0 < k < 1.0 else 0.0

def foot_ik(k, op):
    """FOOT=<발 뼈>: 발을 원본 자리 + MOVE(m, 보스 기준. FROM~FULL에 들어가고 UNTIL~OUT_BY에 돌아온다)에 놓고, 옮기는 동안 LIFT(m)만큼 든다.
    다리 두 마디(허벅지, 정강이)를 굽혀 맞추고(무릎이 굽는 쪽은 동작 그대로), 발의 방향은 원본 그대로 둔다(땅에 평평하던 발은 평평하게).
    골반을 옮긴 뒤에 쓰면 디딘 발이 따라 미끄러지지 않고 제자리에 남는다. PIN=a,b,c,d면 그 창에서만 맞춘다(차는 발을 차기 전까지만 붙일 때)."""
    foot = P(op['FOOT']); lower = real_parent(foot); upper = real_parent(lower)
    move = [float(v) for v in op.get('MOVE', '0,0,0').split(',')]
    for f in range(start, end + 1):
        n = f - start + 1
        pin = pin_weight(op, n)
        if pin <= 1e-4: continue
        sc.frame_set(f)
        orig = original_feet[foot.name][f]
        w = weight(op, n) if 'FROM' in op else 0.0
        shift = (right * move[0] + up * move[1] + forward * move[2]) * (w / per) + up * (lift(op, n) / per if 'FROM' in op else 0.0)
        a = (arm.matrix_world @ upper.matrix).translation.copy()
        b = (arm.matrix_world @ lower.matrix).translation.copy()
        c = (arm.matrix_world @ foot.matrix).translation.copy()
        target = c.lerp(orig.translation + shift, pin)
        ab, bc = (b - a).length, (c - b).length
        to = target - a
        d = min(max(to.length, abs(ab - bc) + 1e-4), ab + bc - 1e-4)
        way = to.normalized()
        leg = (c - a).normalized()
        pole = (b - a) - leg * (b - a).dot(leg)
        if pole.length < 1e-6: pole = forward.copy()
        pole = leg.rotation_difference(way) @ pole.normalized()
        pole = (pole - way * pole.dot(way)).normalized()
        along = (ab * ab - bc * bc + d * d) / (2 * d)
        knee = a + way * along + pole * math.sqrt(max(0.0, ab * ab - along * along))
        before = c.copy()
        turn_about(upper, a, (b - a).rotation_difference(knee - a))
        b2 = (arm.matrix_world @ lower.matrix).translation.copy()
        c2 = (arm.matrix_world @ foot.matrix).translation.copy()
        turn_about(lower, b2, (c2 - b2).rotation_difference(a + way * d - b2))
        # 발의 방향은 원본 그대로(맞추는 정도만큼).
        now = arm.matrix_world @ foot.matrix
        rot = now.to_quaternion().slerp(orig.to_quaternion(), pin)
        scale = now.to_scale()
        set_world(foot, Matrix.LocRotScale(now.translation, rot, scale))
        for pb in (upper, lower, foot): keyframe(pb, f)
        moved.append([k, n, round(pin, 2), round(((arm.matrix_world @ foot.matrix).translation - before).length * per, 3)])

def pole(k, op):
    """POLE=<위팔 뼈>, FROM~UNTIL: 손과 대검은 그대로 두고 팔꿈치만 어깨-손목 축 둘레로 돌려, 그 구간의 팔꿈치 자리를 앞뒤의 멀쩡한 장
    (FROM-1, UNTIL+1) 사이로 고르게 잇는다. 팀원 B의 회전 베기처럼 칼끝은 매끄러운데 팔꿈치가 한 장에 반대쪽으로 뒤집히는 곳(리그의 팔꿈치 방향이 튐)에 쓴다.
    위팔과 아래팔을 한 덩어리로 축 둘레로 돌리므로 어깨와 손목 자리, 팔꿈치 각은 그대로이고, 손의 방향은 원래대로 되돌린다."""
    upper = P(op['POLE']); lower = real_parent(P(op.get('HAND', 'mixamorig:RightHand')))
    hand = P(op.get('HAND', 'mixamorig:RightHand'))
    f0, f1 = int(op['FROM']), int(op['UNTIL'])
    def angle_at(n):
        sc.frame_set(n + start - 1)
        s = (arm.matrix_world @ upper.matrix).translation; e = (arm.matrix_world @ lower.matrix).translation; w = (arm.matrix_world @ hand.matrix).translation
        a = (w - s).normalized(); r = forward - a * forward.dot(a)
        if r.length < 1e-4: r = up - a * up.dot(a)
        r.normalize(); el = (e - s) - a * (e - s).dot(a)
        return math.atan2(a.dot(r.cross(el)), r.dot(el))
    a0, a1 = angle_at(f0 - 1), angle_at(f1 + 1)
    d = (a1 - a0 + math.pi) % (2 * math.pi) - math.pi
    for n in range(f0, f1 + 1):
        want = a0 + d * (n - f0 + 1) / float(f1 - f0 + 2)
        now = angle_at(n)
        turn = (want - now + math.pi) % (2 * math.pi) - math.pi
        s = (arm.matrix_world @ upper.matrix).translation; w = (arm.matrix_world @ hand.matrix).translation
        keep = arm.matrix_world @ hand.matrix
        turn_about(upper, s, Quaternion((w - s).normalized(), turn))
        now_hand = arm.matrix_world @ hand.matrix
        set_world(hand, Matrix.LocRotScale(now_hand.translation, keep.to_quaternion(), now_hand.to_scale()))
        for pb in (upper, hand): keyframe(pb, n + start - 1)
        moved.append([k, n, round(math.degrees(turn)), round(math.degrees(want), 1)])

def leg_to(foot, target, rot, pin):
    """다리 두 마디를 굽혀 발목을 target(세계)에 놓고 발을 rot(세계 회전)으로 돌린다. 무릎이 굽는 쪽은 동작 그대로. pin만큼만 맞춘다. 닿지 못한 거리(m)를 돌려준다."""
    lower = real_parent(foot); upper = real_parent(lower)
    a = (arm.matrix_world @ upper.matrix).translation.copy()
    b = (arm.matrix_world @ lower.matrix).translation.copy()
    c = (arm.matrix_world @ foot.matrix).translation.copy()
    target = c.lerp(target, pin)
    ab, bc = (b - a).length, (c - b).length
    to = target - a
    d = min(max(to.length, abs(ab - bc) + 1e-4), ab + bc - 1e-4)
    way = to.normalized()
    leg = (c - a).normalized()
    pole = (b - a) - leg * (b - a).dot(leg)
    if pole.length < 1e-6: pole = forward.copy()
    pole = leg.rotation_difference(way) @ pole.normalized()
    pole = (pole - way * pole.dot(way)).normalized()
    along = (ab * ab - bc * bc + d * d) / (2 * d)
    knee = a + way * along + pole * math.sqrt(max(0.0, ab * ab - along * along))
    turn_about(upper, a, (b - a).rotation_difference(knee - a))
    b2 = (arm.matrix_world @ lower.matrix).translation.copy()
    c2 = (arm.matrix_world @ foot.matrix).translation.copy()
    turn_about(lower, b2, (c2 - b2).rotation_difference(a + way * d - b2))
    now = arm.matrix_world @ foot.matrix
    set_world(foot, Matrix.LocRotScale(now.translation, now.to_quaternion().slerp(rot, pin), now.to_scale()))
    return max(0.0, to.length - d) * per

def spin_steps(k, op):
    """SPIN=<처음>-<끝>, STEPS=<발>:<드는 장>-<디디는 장>:<드는 높이 m>[:<디디는 각>],..., WIDE=<디디는 너비 배>: 몸을 한 바퀴 돌리는 구간에 걸음을 넣는다(2026-12-11 선우: 돌 때 발이 안 움직이고 빙글빙글 돈다).
    팀원 B의 회전 베기는 발을 1m 안쪽으로만 들고 미끄러지며 몸이 60m 나간다. 게임은 몸의 앞뒤·좌우 이동을 버리므로(제자리) 두 발이 몸에 붙은 채 팽이처럼 돌았다.
    여기서는 몸의 자리(무게 중심)를 기준으로 발의 자리를 다시 놓는다. 게임이 버리는 이동은 그대로 두고, 무게 중심에 대한 발의 자리만 바꾼다.
      디딘 발: 무게 중심에 대해 같은 자리에 박혀 있다(게임은 무게 중심을 제자리에 두므로 땅에 박힌다). 발바닥은 땅과 수평이고, 발 방향만 몸을 따라 돈다(축발로 돌기).
      옮기는 발: 드는 장에서 디디는 장까지 몸 둘레로 돌아가 디딘다. 몸 기준으로는 제 옆을 지나 뒤에서 앞으로 크게 내딛는 걸음이고, 가운데에서 높이만큼 든다.
      디디는 자리: 디디는 각을 주면 처음 자세의 발 자리에서 몸 둘레로 그 각(도)만큼 돌린 자리. -는 몸이 도는 쪽이다(디딘 발은 몸이 돌면 반대쪽으로 쓸려 가므로 그만큼 쓸릴 틈이 생긴다).
        안 주면 그 발이 다음에 들릴 때까지(없으면 끝까지) 몸이 도는 각의 가운데에서 처음 자세의 발 자리에 오게(몸 기준으로 제자리 앞뒤 같은 각만큼 쓸린다).
        가운데에 두면 한 발이 내려올 때 다른 발이 많이 쓸려 와 있어 두 발이 4m까지 붙었다. 두 발이 몸 둘레로 70도 넘게 떨어지게 각을 주고(세션 임시 폴더 step_plan.py로 찾음),
        WIDE배만큼 넓게 디딘다(게임에서는 사람형으로 옮기며 발이 몸 쪽으로 25%쯤 들어온다).
    처음 자세(처음 장)의 발 자리와 높이가 기준이다. 처음 장부터 RAMP장 동안 원본 다리에서 넘어간다. 끝 장은 파일의 끝까지 둔다(끝에서 원본으로 돌아가지 않는다)."""
    f0, f1 = (int(v) for v in op['SPIN'].split('-'))
    ramp = int(op.get('RAMP', 3))
    names = {'L': 'mixamorig:LeftFoot', 'R': 'mixamorig:RightFoot'}
    steps = []
    for s in op['STEPS'].split(','):
        # <발>:<드는 장>-<디디는 장>:<드는 높이 m>[:<디디는 각 또는 ->[:<디디는 너비 배>[:<가운데에서 바깥으로 더 벌리는 m>]]]
        parts = s.split(':') + [''] * 3; side, span, h = parts[:3]; a, b = (int(v) for v in span.split('-'))
        steps.append((side, a, b, float(h), float(parts[3]) if parts[3] not in ('', '-') else None,
                      float(parts[4]) if parts[4] not in ('', '-') else None, float(parts[5]) if parts[5] not in ('', '-') else 0.0))
    wide = float(op.get('WIDE', 1.0))
    def rot2(v, t):
        c, s = math.cos(t), math.sin(t); return Vector((c * v.x - s * v.y, s * v.x + c * v.y))
    def ang(v): return math.atan2(v.y, v.x)
    # 장마다 골반의 자리(땅에 눕힌 것)와 몸이 보는 쪽(두 허벅지 뿌리를 잇는 선의 각, 이어 붙인 값).
    # 발의 자리는 무게 중심(땅에 눕힌 것)을 기준으로 놓는다. 게임(사람형, 앞뒤·좌우 이동을 자세에 넣지 않음)은 무게 중심을 제자리에 두므로,
    # 골반을 기준으로 놓았더니 도는 동안 골반이 무게 중심 둘레로 ±2.5m 맴돌아 박힌 발과 몸의 자리가 어긋나 두 발이 5.4m까지 붙었다(2026-12-11).
    # 무게 중심은 몸 마디의 무게 몫(de Leva)으로 어림한다. 다리는 발을 옮기면 바뀌므로 마디 중심을 엉덩이 관절과 발목 사이로 어림해 발의 자리와 함께 푼다:
    # 넓적다리 14.16%(엉덩이에서 발목 쪽으로 1/4), 정강이 4.33%(3/4), 발 1.37%(발목) → 다리 하나 = 19.86·엉덩이 + 8.16·(발목 - 엉덩이).
    SEG = [(6.94, 'Head', 'Head'), (11.17, 'Hips', 'Spine'), (16.33, 'Spine', 'Spine2'), (15.96, 'Spine2', 'Neck')]
    for s_ in ('Left', 'Right'): SEG += [(2.71, s_ + 'Arm', s_ + 'ForeArm'), (1.62, s_ + 'ForeArm', s_ + 'Hand'), (0.61, s_ + 'Hand', s_ + 'Hand')]
    def flat(v): return Vector((v.x, v.y))
    theta, upper_mass, thigh, last, acc = {}, {}, {}, None, 0.0
    for n in range(f0, f1 + 1):
        sc.frame_set(n + start - 1)
        l, r = W('mixamorig:LeftUpLeg'), W('mixamorig:RightUpLeg')
        t = math.atan2(r.y - l.y, r.x - l.x)
        acc = t if last is None else acc + ((t - last + math.pi) % (2 * math.pi) - math.pi)
        last = t; theta[n] = acc
        upper_mass[n] = sum((flat(W('mixamorig:' + a_) + W('mixamorig:' + b_)) * (w_ / 2.0) for w_, a_, b_ in SEG), Vector((0.0, 0.0)))
        thigh[n] = {'L': flat(l), 'R': flat(r)}
    def centre(n, q):
        # q: 무게 중심에 대한 두 발목 자리. 무게 중심 = (윗몸 + Σ(11.70·엉덩이 + 8.16·q)) / 83.68
        return (upper_mass[n] + sum((thigh[n][s_] * 11.70 + q[s_] * 8.16 for s_ in ('L', 'R')), Vector((0.0, 0.0)))) / 83.68
    sc.frame_set(f0 + start - 1)
    ground = min(W(names['L']).z, W(names['R']).z)
    feet0 = {s: flat(W(nm)) for s, nm in names.items()}
    c0 = (upper_mass[f0] + sum((thigh[f0][s_] * 19.86 + (feet0[s_] - thigh[f0][s_]) * 8.16 for s_ in ('L', 'R')), Vector((0.0, 0.0)))) / 100.0
    q0 = {s: feet0[s] - c0 for s in names}
    # 제자리(몸 기준 발 자리)는 두 발의 가운데를 무게 중심에 맞춘 처음 장의 발 너비다. 무게 중심은 처음 장에 두 발 가운데에서 3~4m 비켜 있어서(대검을 든 쪽),
    # 그대로 무게 중심 둘레로 돌리면 한 발은 가깝고 한 발은 멀어 두 발이 6m까지 붙었다. 첫 걸음 전에 디뎌 있는 발은 게임에서 박혀 있으니 처음 자리는 상관없다.
    mid0 = (feet0['L'] + feet0['R']) * 0.5
    home = {s: rot2(feet0[s] - mid0, -theta[f0]) for s in names}
    # 평평한 발: 모델의 처음 자세(발바닥이 땅과 수평)를 몸이 돈 만큼 세로축으로 돌린 것.
    bl = arm.matrix_world @ arm.data.bones[P('mixamorig:LeftUpLeg').name].head_local
    br = arm.matrix_world @ arm.data.bones[P('mixamorig:RightUpLeg').name].head_local
    rest_theta = math.atan2(br.y - bl.y, br.x - bl.x)
    rest = {s: (arm.matrix_world.to_3x3() @ arm.data.bones[P(nm).name].matrix_local.to_3x3()).normalized().to_quaternion() for s, nm in names.items()}
    turn_sign = 1.0 if theta[f1] >= theta[f0] else -1.0
    plan = {s: {} for s in names}
    for side in names:
        mine = sorted([st for st in steps if st[0] == side], key=lambda x: x[1])
        q, n_from = q0[side], f0
        for i, (_, a, b, h, off, rad, arc) in enumerate(mine):
            for n in range(n_from, a + 1): plan[side][n] = (q, 0.0)
            nxt = mine[i + 1][1] if i + 1 < len(mine) else f1
            delta = theta[nxt] - theta[b]
            # 디디는 각: 주면 그 각(도, 몸 기준 제자리에서. -면 디딘 발이 쓸려 갈 쪽의 반대, 곧 몸이 도는 쪽), 없으면 다음에 들릴 때까지 도는 각의 가운데.
            land = rot2(home[side], delta / 2.0) if off is None else rot2(home[side], -math.radians(off) * turn_sign)
            land = land * (wide if rad is None else rad)
            lift = rot2(q, -theta[a])
            b0, r0, r1 = ang(lift), lift.length, land.length
            db = (ang(land) - b0 + math.pi) % (2 * math.pi) - math.pi
            for n in range(a + 1, b):
                t = (n - a) / float(b - a); e = smooth(t)
                body = Vector((math.cos(b0 + db * e), math.sin(b0 + db * e))) * (r0 + (r1 - r0) * e + arc / per * math.sin(math.pi * t))
                plan[side][n] = (rot2(body, theta[n]), h * math.sin(math.pi * t))
            q, n_from = rot2(land, theta[b]), b
            report.setdefault('spin_steps', []).append(dict(foot=side, lift=a, land=b, height=h, swing_deg=round(math.degrees(db)), turn_after=round(math.degrees(delta)),
                                                            land_radius_m=round(r1 * per, 1)))
        for n in range(n_from, f1 + 1): plan[side][n] = (q, 0.0)
    worst = 0.0
    for n in range(f0, f1 + 1):
        f = n + start - 1
        sc.frame_set(f)
        pin = smooth((n - f0) / float(max(1, ramp)))
        com = centre(n, {s_: plan[s_][n][0] for s_ in names})
        for side, nm in names.items():
            q, h = plan[side][n]
            body_turn = Quaternion(Vector((0.0, 0.0, 1.0)), theta[n] - rest_theta)
            target = Vector((com.x + q.x, com.y + q.y, ground + h / per))
            short = leg_to(P(nm), target, body_turn @ rest[side], pin)
            worst = max(worst, short)
            foot = P(nm); lower = real_parent(foot); upper = real_parent(lower)
            for pb in (upper, lower, foot): keyframe(pb, f)
            moved.append([k, n, round(pin, 2), round(h, 2)])
    report['spin_short_m'] = round(worst, 2)

moved = []
# PROBE=<처음>-<끝>: 고치기 전과 뒤를 잰다(2026-12-12: 범위를 읽는 줄이 빠져 PROBE를 주면 끝에서 오류가 났다).
if 'PROBE' in A:
    lo, hi = (int(v) for v in A['PROBE'].split('-'))
    report['before'] = probe(lo, hi)
for k, op in enumerate(ops):
    if 'FOOT' in op:
        foot_ik(k, op); continue
    if 'SPIN' in op:
        spin_steps(k, op); continue
    if 'POLE' in op:
        pole(k, op); continue
    if 'RETIME' in op:
        retime(k, op); continue
    if 'BRIDGE' in op:
        bridge(k, op); continue
    if 'HOLD' in op:
        hold(k, op); continue
    bone_name = op['BONE']; tip_name = op.get('TIP', bone_name)
    dir_from, dir_to = op['DIR'].split('>') if 'DIR' in op else (None, None)
    angle = float(op.get('ANGLE', 0)); axis_mode = op.get('AXIS', 'pitch')
    move = [float(v) for v in op['MOVE'].split(',')] if 'MOVE' in op else None
    pb = P(bone_name); tip = P(tip_name)
    # 먼저 모든 장의 원래 자세(이 뼈의 세계 행렬, 방향을 정하는 뼈)를 재 둔다. 원본 키가 몇 장 걸러 하나뿐인 파일(GS_casting_1)은
    # 한 장에 키를 넣으면 다음 장들의 값이 그 키 쪽으로 끌려가, 그 자세를 다시 돌리면 장마다 돌린 양이 들쭉날쭉해졌다(손이 장마다 2~4m 튐, 2026-12-13).
    before_pose = {}
    for f in range(start, end + 1):
        if weight(op, f - start + 1) <= 1e-4: continue
        sc.frame_set(f)
        way0 = None
        if dir_from:
            way0 = (arm.matrix_world @ P(dir_to).matrix).translation - (arm.matrix_world @ P(dir_from).matrix).translation
        before_pose[f] = ((arm.matrix_world @ pb.matrix).copy(), (arm.matrix_world @ tip.matrix).translation.copy(), way0)
    for f in range(start, end + 1):
        n = f - start + 1  # 프레임 표의 번호
        w = weight(op, n)
        if w <= 1e-4: continue
        sc.frame_set(f)
        world, tip_before, way0 = before_pose[f]
        pivot = world.translation.copy()
        if move is not None:
            shift = (right * move[0] + up * move[1] + forward * move[2]) * (w / per)
            pb.matrix = arm.matrix_world.inverted() @ (Matrix.Translation(shift) @ world)
            bpy.context.view_layer.update()
            pb.keyframe_insert('location', frame=f)
            moved.append([k, n, round(w, 2), round(shift.length * per, 3)])
            continue
        way = way0 if dir_from else tip_before - pivot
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
