# 기존 동작 FBX(표준 Mixamo 뼈대)의 한 부분만 고친다: 조작점 한 묶음을 중심점 둘레로 같은 각도만큼 돌린다.
# 묶음을 통째로 돌리므로 뼈 길이와 묶음 안의 관절 각도는 원본 그대로다. 자세를 새로 짓는 것이 아니라 있는 자세를 돌려 놓는 것이다.
#
#   bash Tools/cascadeur/run.sh Tools/cascadeur/rotate_chain.py IN=<원본.fbx> OUT=<결과.fbx> REPORT=<보고.json> \
#        PIVOT=RightArm_MainPoint CHAIN=RightForeArm_MainPoint,RightForeArm_AdditionalPoint,RightHand_MainPoint,RightHand_DirectionPoint,RightHand_AdditionalPoint \
#        ANGLE=22 AXIS=pitch TIP=RightHand_MainPoint FROM=3 FULL=10 [UNTIL=20 OUT_BY=28]
#
# AXIS: pitch = 중심점에서 TIP으로 가는 방향을 위로 들어 올린다(음수면 내린다), yaw = 세로축 둘레로 돌린다, x/y/z = 그 월드 축 둘레.
# FROM~FULL 프레임 사이에 0에서 ANGLE까지 부드럽게 들어가고, UNTIL~OUT_BY 를 주면 그 사이에 다시 0으로 돌아온다(안 주면 끝까지 유지).
# 조작점 이름은 mixamorig: 를 뗀 것이다(예: RightHand_MainPoint). 전체 목록은 보고 파일의 points 에 나온다.
import json, math, time, traceback
import numpy as np
import csc

A = dict(globals().get('ARGS', {}))
report = {'args': A, 'steps': []}

def dump():
    if A.get('REPORT'):
        open(A['REPORT'], 'w', encoding='utf-8').write(json.dumps(report, ensure_ascii=False, indent=1, default=str))

def rotate(v, axis, degrees):
    a = math.radians(degrees); axis = axis / np.linalg.norm(axis)
    return v * math.cos(a) + np.cross(axis, v) * math.sin(a) + axis * np.dot(axis, v) * (1 - math.cos(a))

def smooth(k):
    k = min(1.0, max(0.0, k)); return k * k * (3 - 2 * k)

try:
    t0 = time.time()
    pivot_name = A['PIVOT']; chain = [n for n in A['CHAIN'].split(',') if n]
    angle = float(A['ANGLE']); axis_mode = A.get('AXIS', 'pitch'); tip = A.get('TIP', chain[-1])
    f_from = int(A.get('FROM', 0)); f_full = int(A.get('FULL', f_from + 1))
    f_until = int(A['UNTIL']) if A.get('UNTIL') else None
    f_out = int(A['OUT_BY']) if A.get('OUT_BY') else None

    app = csc.app.get_application()
    view = app.get_scene_manager().current_scene()
    loader = app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view)
    loader.import_scene(A['IN'])
    ds = view.domain_scene()
    import rig_mode.on as rig_on
    import rig_mode.off as rig_off
    rig_on.run_raw(ds, None, with_dialogs=False)
    editor = app.get_tools_manager().get_tool('RiggingToolWindowTool').editor(view)
    editor.set_is_create_autoposing(True)
    editor.create_from_qrt_by_fileName('C:/Program Files/Cascadeur/resources/autorig_templates/Mixamo_Namespace_Template_New.qrigcasc')
    rig_off.run(ds, True)
    report['steps'].append('rigged'); dump()

    mv = ds.model_viewer(); bv = ds.behaviour_viewer(); dv = ds.data_viewer(); lv = ds.layers_viewer()
    size = dv.get_animation_size(); report['animation_size'] = size
    points, joints = {}, {}
    for o in mv.get_objects():
        n = mv.get_object_name(o).replace('mixamorig:', ''); t = mv.get_object_type_name(o)
        if t in ('Point', 'Joint'):
            (points if t == 'Point' else joints)[n] = bv.get_behaviour_data(bv.get_behaviour_by_name(o, 'Transform'), 'global_position')
    report['points'] = sorted(points)
    for n in chain + [pivot_name, tip]:
        if n not in points: raise RuntimeError('조작점이 없다: ' + n)
    base = {n: [np.array(dv.get_data_value(points[n], f), copy=True) for f in range(size)] for n in set(chain + [pivot_name, tip])}
    joints_before = {n: [list(map(float, dv.get_data_value(p, f))) for f in range(size)] for n, p in joints.items()}

    def weight(f):
        w = smooth((f - f_from) / float(max(1, f_full - f_from)))
        if f_until is not None and f_out is not None: w *= 1.0 - smooth((f - f_until) / float(max(1, f_out - f_until)))
        return w

    def change(me, ue, su):
        de = me.data_editor(); le = me.layers_editor()
        for f in range(size):
            for layer in lv.all_layer_ids(): le.set_fixed_interpolation_or_key_if_need(layer, f, True)
        su.generate_update()
        for f in range(size):
            w = weight(f)
            if w <= 1e-4: continue
            pivot = base[pivot_name][f]
            if axis_mode == 'pitch': axis = np.cross(base[tip][f] - pivot, np.array([0.0, 1.0, 0.0]))
            elif axis_mode == 'yaw': axis = np.array([0.0, 1.0, 0.0])
            else: axis = {'x': np.array([1.0, 0, 0]), 'y': np.array([0, 1.0, 0]), 'z': np.array([0, 0, 1.0])}[axis_mode]
            if np.linalg.norm(axis) < 1e-6: continue
            changed = set()
            for n in chain:
                de.set_data_value(points[n], f, pivot + rotate(base[n][f] - pivot, axis, angle * w)); changed.add(points[n])
            su.run_update(changed, f)
    if not ds.modify_update('Rotate control chain', change): raise RuntimeError('modify_update 가 False 를 돌려줬다')
    report['steps'].append('edited')

    dv = ds.data_viewer()
    # 무엇이 얼마나 움직였는지: 관절마다 가장 크게 옮겨 간 거리(cm). 묶음 밖의 관절은 0이어야 한다.
    moved = {}
    for n, p in joints.items():
        worst = max(float(np.linalg.norm(np.array(joints_before[n][f]) - np.array(dv.get_data_value(p, f)))) for f in range(size))
        if worst > 0.05: moved[n] = round(worst, 2)
    report['joints_moved_cm'] = moved
    report['weights'] = [round(weight(f), 2) for f in range(size)]
    if A.get('CASC'): view.save(A['CASC'])
    app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view).export_all_objects(A['OUT'])
    report['steps'].append('exported')
    report['seconds'] = round(time.time() - t0, 1); report['ok'] = True
except Exception:
    report['error'] = traceback.format_exc(); report['ok'] = False
dump()
