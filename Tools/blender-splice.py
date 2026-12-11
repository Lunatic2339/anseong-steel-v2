# -*- coding: utf-8 -*-
"""
두 동작 잇기(2026-12-12, motion-make): 바탕 동작(윗몸과 팔, 칼)에 다른 동작의 골반과 다리를 옮겨 넣는다.
뛰어 내려찍기를 만들 때 썼다: 내려치기(AN_slam)의 윗몸 + 제자리 뛰기(GS_jump_2)의 골반과 다리. 자세를 짓지 않는다: 두 동작의 자세를 시간만 맞춰 잇는다.

쓰는 법:
  blender -b --factory-startup --python Tools/blender-splice.py -- <바탕.fbx> <다리.fbx> <결과.fbx> MAPU=새장:옛장,... MAPL=새장:옛장,... [BLENDL=처음-끝] [REPORT=<보고.json>]

- 결과의 길이와 뼈대는 바탕 동작 그대로다. 장 번호는 1부터.
- MAPU: 결과의 장마다 바탕 동작의 몇째 장 자세를 쓸지(사이는 고르게). 버티기는 같은 옛 장을 두 번 적는다(29:36,37:36).
- MAPL: 결과의 장마다 다리 동작의 몇째 장 골반·다리를 쓸지. 처음 장보다 앞은 처음 값, 끝보다 뒤는 끝 값.
- BLENDL=a-b: a장에서 b장 사이에 다리를 MAPL의 끝 값에서 다리 동작의 첫 장(서 있기)으로 천천히 되돌린다(내려앉은 뒤 일어서기).
- PREL=a-b-c-d:g: 다리 동작의 g장 자세(웅크림)를 a~b에 천천히 섞어 들이고 c까지 두었다가 d까지 빼낸다(뛰기 전에 웅크렸다가 박차고 뜨기).
  제자리 뛰기 원본은 첫 장부터 떠오르고 웅크린 자세는 내려앉은 뒤에만 있어서, 그 자세를 뛰기 전에도 빌린다.
- 두 파일은 처음 자세(T자, A자)가 달라도 된다: 뼈마다 처음 자세의 방향 차이를 빼고 방향을 맞춘다(비틀림은 대강 따라간다).
  골반의 자리는 첫 장 대비 움직인 만큼을 두 몸의 골반 높이 비로 줄여 바탕의 첫 장 자리에 더한다.
"""
import bpy, addon_utils, sys, math, json
from mathutils import Matrix, Vector, Quaternion

argv = sys.argv[sys.argv.index('--') + 1:]
base_path, legs_path, out_path = argv[0], argv[1], argv[2]
opts = dict(a.split('=', 1) for a in argv[3:] if '=' in a)

def pts(s):
    return sorted((float(a), float(b)) for a, b in (p.split(':') for p in s.split(',')))

def warp(points, n):
    if n <= points[0][0]: return points[0][1]
    if n >= points[-1][0]: return points[-1][1]
    for (n0, o0), (n1, o1) in zip(points, points[1:]):
        if n0 <= n <= n1: return o0 + (o1 - o0) * (n - n0) / max(1e-6, n1 - n0)
    return n

bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable('io_scene_fbx', default_set=False)

def load(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    arm = next(o for o in new if o.type == 'ARMATURE')
    return arm, new

T, t_objs = load(base_path)
S, s_objs = load(legs_path)
sc = bpy.context.scene
t_act, s_act = T.animation_data.action, S.animation_data.action
t0, t1 = (int(round(v)) for v in t_act.frame_range)
s0, s1 = (int(round(v)) for v in s_act.frame_range)
sc.frame_start, sc.frame_end = t0, t1
report = dict(base=base_path, legs=legs_path, base_frames=[t0, t1], legs_frames=[s0, s1])

LEGS = ['mixamorig:Hips', 'mixamorig:LeftUpLeg', 'mixamorig:LeftLeg', 'mixamorig:LeftFoot', 'mixamorig:LeftToeBase',
        'mixamorig:RightUpLeg', 'mixamorig:RightLeg', 'mixamorig:RightFoot', 'mixamorig:RightToeBase']
mapu, mapl = pts(opts['MAPU']), pts(opts['MAPL'])
blend = [int(v) for v in opts['BLENDL'].split('-')] if 'BLENDL' in opts else None
pre = None
if 'PREL' in opts:
    span, g = opts['PREL'].split(':')
    pre = [int(v) for v in span.split('-')] + [float(g)]

def smooth(k):
    k = min(1.0, max(0.0, k)); return k * k * (3.0 - 2.0 * k)

# 처음 자세의 뼈 방향(세계). 뼈마다 다리 동작의 처음 자세 방향을 바탕의 처음 자세 방향으로 돌리는 몫(Q)을 구한다.
def rest_world(arm, name):
    return (arm.matrix_world.to_3x3().normalized() @ arm.data.bones[name].matrix_local.to_3x3().normalized()).to_quaternion()
def rest_dir(arm, name):
    b = arm.data.bones[name]
    return (arm.matrix_world.to_3x3() @ (b.tail_local - b.head_local)).normalized()
fix = {}
for name in LEGS:
    q = rest_dir(T, name).rotation_difference(rest_dir(S, name))
    # 바탕 뼈의 처음 자세를 다리 동작 뼈의 처음 방향으로 돌린 것: 이것과 다리 동작 뼈의 처음 자세 사이 차이만 옮긴다.
    fix[name] = rest_world(S, name).inverted() @ (q @ rest_world(T, name))
report['rest_turn'] = {n: round(math.degrees(rest_dir(T, n).angle(rest_dir(S, n))), 1) for n in LEGS}

# 골반 높이 비(두 몸의 크기 차이).
sc.frame_set(t0)
t_hips0 = (T.matrix_world @ T.pose.bones['mixamorig:Hips'].matrix).translation.copy()
t_feet0 = min((T.matrix_world @ T.pose.bones[n].matrix).translation.z for n in ('mixamorig:LeftFoot', 'mixamorig:RightFoot'))
sc.frame_set(s0)
s_hips0 = (S.matrix_world @ S.pose.bones['mixamorig:Hips'].matrix).translation.copy()
s_feet0 = min((S.matrix_world @ S.pose.bones[n].matrix).translation.z for n in ('mixamorig:LeftFoot', 'mixamorig:RightFoot'))
ratio = (t_hips0.z - t_feet0) / max(1e-6, s_hips0.z - s_feet0)
report['scale'] = ratio

# 다리 동작: 장마다 다리 뼈의 세계 회전과 골반 자리.
s_cache = {}
def s_pose(f):
    if f not in s_cache:
        sc.frame_set(f)
        s_cache[f] = {n: (S.matrix_world @ S.pose.bones[n].matrix).copy() for n in LEGS}
    return s_cache[f]
def s_sample(g):
    g = min(float(s1), max(float(s0), g))
    f = int(math.floor(g)); t = g - f
    A, B = s_pose(f), s_pose(min(s1, f + 1))
    out = {}
    for n in LEGS:
        la, ra, _ = A[n].decompose(); lb, rb, _ = B[n].decompose()
        if ra.dot(rb) < 0: rb.negate()
        out[n] = (la.lerp(lb, t), ra.slerp(rb, t))
    return out

# 바탕 동작: 장마다 모든 뼈의 matrix_basis(시간을 다시 채우려고).
t_bones = list(T.pose.bones)
t_cache = {}
def t_pose(f):
    if f not in t_cache:
        sc.frame_set(f)
        t_cache[f] = {pb.name: pb.matrix_basis.copy() for pb in t_bones}
    return t_cache[f]
def t_sample(g):
    g = min(float(t1), max(float(t0), g))
    f = int(math.floor(g)); t = g - f
    A, B = t_pose(f), t_pose(min(t1, f + 1))
    if any(A[pb.name].to_quaternion().rotation_difference(B[pb.name].to_quaternion()).angle > math.radians(120) for pb in t_bones):
        return {k: v.copy() for k, v in (A if t < 0.5 else B).items()}
    pose = {}
    for pb in t_bones:
        la, ra, sa = A[pb.name].decompose(); lb, rb, sb = B[pb.name].decompose()
        if ra.dot(rb) < 0: rb.negate()
        pose[pb.name] = Matrix.LocRotScale(la.lerp(lb, t), ra.slerp(rb, t), sa.lerp(sb, t))
    return pose

# 먼저 다 읽어 둔다(쓰기 시작하면 바탕의 곡선이 바뀐다).
frames = list(range(t0, t1 + 1))
upper = {f: t_sample(warp(mapu, f - t0 + 1) + t0 - 1) for f in frames}
s_first = s_sample(s0)
lower = {}
for f in frames:
    n = f - t0 + 1
    L = s_sample(warp(mapl, n) + s0 - 1)
    if blend and n > blend[0]:
        k = smooth((n - blend[0]) / float(max(1, blend[1] - blend[0])))
        L = {m: (L[m][0].lerp(s_first[m][0], k), L[m][1].slerp(s_first[m][1] if L[m][1].dot(s_first[m][1]) >= 0 else -s_first[m][1], k)) for m in LEGS}
    if pre:
        a, b, c, d, g = pre
        k = smooth((n - a) / float(max(1, b - a))) if n < b else 1.0 if n <= c else 1.0 - smooth((n - c) / float(max(1, d - c)))
        if k > 0:
            P = s_sample(g + s0 - 1)
            L = {m: (L[m][0].lerp(P[m][0], k), L[m][1].slerp(P[m][1] if L[m][1].dot(P[m][1]) >= 0 else -P[m][1], k)) for m in LEGS}
    lower[f] = L

def keyframe(pb, f):
    mode = pb.rotation_mode
    pb.keyframe_insert('rotation_quaternion' if mode == 'QUATERNION' else 'rotation_axis_angle' if mode == 'AXIS_ANGLE' else 'rotation_euler', frame=f)

inv = T.matrix_world.inverted()
hip_trace = []
for f in frames:
    for pb in t_bones:
        pb.matrix_basis = upper[f][pb.name]
    bpy.context.view_layer.update()
    for name in LEGS:
        pb = T.pose.bones[name]
        loc, rot = lower[f][name]
        world_rot = rot @ fix[name]
        cur = T.matrix_world @ pb.matrix
        if name == 'mixamorig:Hips':
            head = t_hips0 + (loc - s_hips0) * ratio
            hip_trace.append([f - t0 + 1, round((head.z - t_feet0) / max(1e-6, t_hips0.z - t_feet0), 3)])
        else:
            head = cur.translation
        scale = cur.to_scale()
        pb.matrix = inv @ Matrix.LocRotScale(head, world_rot, scale)
        bpy.context.view_layer.update()
    for pb in t_bones:
        pb.keyframe_insert('location', frame=f); keyframe(pb, f)
report['hips_height_vs_first'] = hip_trace

for o in s_objs: bpy.data.objects.remove(o, do_unlink=True)
bpy.ops.object.select_all(action='DESELECT')
for o in t_objs: o.select_set(True)
bpy.context.view_layer.objects.active = T
bpy.ops.export_scene.fbx(filepath=out_path, use_selection=True, object_types={'ARMATURE'},
                         add_leaf_bones=False, bake_anim=True, bake_anim_use_all_bones=True,
                         bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                         bake_anim_simplify_factor=0.0, axis_forward='-Z', axis_up='Y')
if 'REPORT' in opts:
    with open(opts['REPORT'], 'w', encoding='utf-8') as fh: json.dump(report, fh, ensure_ascii=False, indent=1)
print('SPLICE', json.dumps({k: report[k] for k in ('base_frames', 'legs_frames', 'scale', 'rest_turn')}, ensure_ascii=False))
