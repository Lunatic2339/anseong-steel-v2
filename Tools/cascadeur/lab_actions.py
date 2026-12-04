# 실험용: 동작 FBX를 불러와 리그를 올리고, 메뉴 명령(call_action)을 차례로 불러 보면서 무엇이 바뀌는지 적는다.
#   bash Tools/cascadeur/run.sh Tools/cascadeur/lab_actions.py IN=<동작.fbx> REPORT=<보고.json> ACTIONS="View.AutoInterpolation_Keys;View.FixFoot" [OUT=<결과.fbx>] [CASC=<저장.casc>] [SELECT=all|feet|none] [FROM=0 TO=30]
# 명령마다: 트랙의 키 수, 구간의 보간 종류와 접지점(Fulcrum) 수, 두 발목 관절이 원본에서 움직인 거리(cm)를 적는다.
import json, time, traceback
import numpy as np
import csc

A = dict(globals().get('ARGS', {}))
report = {'args': A, 'steps': []}


def dump():
    open(A['REPORT'], 'w', encoding='utf-8').write(json.dumps(report, ensure_ascii=False, indent=1, default=str))


try:
    app = csc.app.get_application()
    view = app.get_scene_manager().current_scene()
    app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view).import_scene(A['IN'])
    ds = view.domain_scene()
    import rig_mode.on as rig_on
    import rig_mode.off as rig_off
    rig_on.run_raw(ds, None, with_dialogs=False)
    editor = app.get_tools_manager().get_tool('RiggingToolWindowTool').editor(view)
    editor.set_is_create_autoposing(True)
    editor.create_from_qrt_by_fileName('C:/Program Files/Cascadeur/resources/autorig_templates/Mixamo_Namespace_Template_New.qrigcasc')
    rig_off.run(ds, True)

    def snapshot(label):
        mv = ds.model_viewer(); bv = ds.behaviour_viewer(); dv = ds.data_viewer(); lv = ds.layers_viewer()
        size = dv.get_animation_size()
        joints = {}
        for o in mv.get_objects():
            if mv.get_object_type_name(o) == 'Joint':
                n = mv.get_object_name(o).replace('mixamorig:', '')
                if n in ('LeftFoot', 'RightFoot', 'LeftToeBase', 'RightToeBase', 'Hips', 'RightHand'):
                    d = bv.get_behaviour_data(bv.get_behaviour_by_name(o, 'Transform'), 'global_position')
                    joints[n] = np.array([dv.get_data_value(d, f) for f in range(size)], dtype=float)
        keys, interp, fulcrum, names = 0, {}, 0, {}
        for lid in lv.all_layer_ids():
            layer = lv.layer(lid)
            name = lv.header(lid).name
            k = 0
            for pos, section in layer.sections.items():
                k += 1
                t = str(section.interval.interpolation).split('.')[-1]
                interp[t] = interp.get(t, 0) + 1
                if str(section.interval.common.fixation).endswith('Fulcrum') or str(section.key.common.fixation).endswith('Fulcrum'):
                    fulcrum += 1
            keys += k
            names[name] = k
        return {'label': label, 'size': size, 'keys': keys, 'interpolation': interp, 'fulcrum_sections': fulcrum,
                'layers': len(names), 'keys_by_layer': {n: names[n] for n in sorted(names) if 'Foot' in n or 'Hips' in n or 'Toe' in n or 'Leg' in n}}, joints

    first, base = snapshot('불러와 리그를 올린 뒤')
    report['steps'].append(first); dump()

    # 고르기: 모든 조작점(또는 발)과 타임라인 구간
    mv = ds.model_viewer(); lv = ds.layers_viewer()
    size = first['size']
    f0 = int(A.get('FROM', 0)); f1 = int(A.get('TO', size - 1))
    select = A.get('SELECT', 'all')
    if select != 'none':
        ids = set()
        for o in mv.get_objects():
            if mv.get_object_type_name(o) != 'Point':
                continue
            n = mv.get_object_name(o)
            if select == 'all' or 'Foot' in n or 'Toe' in n:
                ids.add(o)
        ds.selector().select(ids)
        ds.get_layers_selector().set_full_selection_by_parts(list(lv.all_layer_ids()), f0, f1)
        report['selected_points'] = len(ids)

    am = app.get_action_manager()
    for action in [a for a in A.get('ACTIONS', '').split(';') if a]:
        t0 = time.time()
        try:
            am.call_action(action)
            err = None
        except Exception as e:
            err = str(e)[:300]
        snap, joints = snapshot(action)
        snap['seconds'] = round(time.time() - t0, 2); snap['error'] = err
        snap['moved_cm'] = {n: round(float(np.linalg.norm(joints[n] - base[n], axis=1).max()), 2) for n in joints if n in base and joints[n].shape == base[n].shape}
        report['steps'].append(snap); dump()

    if A.get('CASC'):
        view.save(A['CASC'])
    if A.get('OUT'):
        app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view).export_all_objects(A['OUT'])
        report['exported'] = True
    report['ok'] = True
except Exception:
    report['error'] = traceback.format_exc(); report['ok'] = False
dump()
