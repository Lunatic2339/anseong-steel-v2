# 기존 동작 FBX(Mixamo 뼈대)에서 팔이나 다리를 덜 들게(또는 더 들게) 고친다.
# 윗마디 끝(무릎, 팔꿈치)의 조작점을 중심점(엉덩이, 어깨) 둘레로 돌리고, 그 아래(발, 손)의 조작점은 윗마디 끝이 옮겨 간 만큼 그대로 따라 옮긴다.
# 아랫마디(정강이, 아래팔)의 방향은 원본 그대로라서, 통째로 돌릴 때(rotate_chain.py)처럼 정강이가 뒤로 꺾이지 않는다. 자세를 새로 짓지 않고 있는 자세를 옮겨 놓는다.
#
#   켜져 있는 Cascadeur의 스크립트 서버로(창에 열린 다른 장면은 건드리지 않고 새 장면을 만들어 쓴다):
#   python Tools/cascadeur/server.py run Tools/cascadeur/lower_limb.py IN=<원본.fbx> OUT=<결과.fbx> REPORT=<보고.json> \
#        PIVOT=RightUpLeg_MainPoint CHAIN=RightLeg_MainPoint,RightLeg_AdditionalPoint CARRY_BY=RightLeg_MainPoint \
#        CARRY=RightFoot_MainPoint,RightFoot_Self0Point,RightToeBase_MainPoint,RightToeBase_DirectionPoint,RightToeBase_AdditionalPoint \
#        ANGLE=-40 TIP=RightLeg_MainPoint WATCH=RightFoot_MainPoint FROM=2 FULL=8 UNTIL=24 OUT_BY=31 --timeout 120
#   창이 없으면 bash Tools/cascadeur/run.sh 로도 돈다(같은 인자).
#
# ANGLE: 중심점에서 TIP으로 가는 방향을 위로 들어 올리는 각도(음수면 내린다). FROM~FULL에 0에서 ANGLE까지, UNTIL~OUT_BY에 다시 0으로 부드럽게.
# WATCH: 보고 파일에 프레임마다 높이(cm, 고치기 전 → 후)를 적을 조작점.
import sys, json, math, time, traceback
import numpy as np
import csc
sys.path.insert(0, 'C:/Users/anthony/Desktop/re-capstone/anseong-steel-next/Tools/cascadeur')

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
    carry = [n for n in A.get('CARRY', '').split(',') if n]; carry_by = A.get('CARRY_BY', chain[0])
    angle = float(A['ANGLE']); tip = A.get('TIP', chain[0]); watch = A.get('WATCH', carry[0] if carry else tip)
    f_from = int(A.get('FROM', 0)); f_full = int(A.get('FULL', f_from + 1))
    f_until = int(A['UNTIL']) if A.get('UNTIL') else None
    f_out = int(A['OUT_BY']) if A.get('OUT_BY') else None

    app = csc.app.get_application()
    sm = app.get_scene_manager()
    view = sm.create_application_scene()
    sm.set_current_scene(view)
    loader = app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view)
    loader.import_scene(A['IN'])
    ds = view.domain_scene()
    import importlib, casc_rig
    importlib.reload(casc_rig)
    casc_rig.rig_mixamo(app, view, ds)
    report['steps'].append('rigged'); dump()

    mv = ds.model_viewer(); bv = ds.behaviour_viewer(); dv = ds.data_viewer(); lv = ds.layers_viewer()
    size = dv.get_animation_size(); report['animation_size'] = size
    points, joints = {}, {}
    for o in mv.get_objects():
        n = mv.get_object_name(o).replace('mixamorig:', ''); t = mv.get_object_type_name(o)
        if t in ('Point', 'Joint'):
            (points if t == 'Point' else joints)[n] = bv.get_behaviour_data(bv.get_behaviour_by_name(o, 'Transform'), 'global_position')
    report['points'] = sorted(points)
    names = set(chain + carry + [pivot_name, tip, carry_by, watch])
    for n in names:
        if n not in points: raise RuntimeError('조작점이 없다: ' + n)
    base = {n: [np.array(dv.get_data_value(points[n], f), copy=True) for f in range(size)] for n in names}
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
            axis = np.cross(base[tip][f] - pivot, np.array([0.0, 1.0, 0.0]))
            if np.linalg.norm(axis) < 1e-6: continue
            changed = set(); moved_by = None
            for n in chain:
                p = pivot + rotate(base[n][f] - pivot, axis, angle * w)
                de.set_data_value(points[n], f, p); changed.add(points[n])
                if n == carry_by: moved_by = p - base[n][f]
            if moved_by is not None:
                for n in carry:
                    de.set_data_value(points[n], f, base[n][f] + moved_by); changed.add(points[n])
            su.run_update(changed, f)
    if not ds.modify_update('Lower limb', change): raise RuntimeError('modify_update 가 False 를 돌려줬다')
    report['steps'].append('edited')

    dv = ds.data_viewer()
    moved = {}
    for n, p in joints.items():
        worst = max(float(np.linalg.norm(np.array(joints_before[n][f]) - np.array(dv.get_data_value(p, f)))) for f in range(size))
        if worst > 0.05: moved[n] = round(worst, 2)
    report['joints_moved_cm'] = moved
    report['watch_height_cm'] = [[f, round(float(base[watch][f][1]), 1), round(float(dv.get_data_value(points[watch], f)[1]), 1)] for f in range(size)]
    report['weights'] = [round(weight(f), 2) for f in range(size)]
    app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view).export_all_objects(A['OUT'])
    report['steps'].append('exported')
    report['seconds'] = round(time.time() - t0, 1); report['ok'] = True
except Exception:
    report['error'] = traceback.format_exc(); report['ok'] = False
dump()
