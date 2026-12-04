# 실험용: 동작의 가운데 구간(FROM+1 ~ TO-1)의 키를 지우고, 그 사이를 AI 보간(Inbetweening)으로 다시 채워 본다.
#   bash Tools/cascadeur/run.sh Tools/cascadeur/lab_inbetween.py IN=<동작.fbx> REPORT=<보고.json> FROM=9 TO=26 [KIND=AI|BEZIER|LINEAR] [ACTION=View.Inbetweening_RunMotionGeneration] [TEXT=설명] [OUT=<결과.fbx>]
# 보고: 지운 구간에서 관절이 원본과 얼마나 다른지(cm), 직선 보간과 얼마나 다른지(cm), 걸린 시간.
import json, time, traceback
import numpy as np
import csc

A = dict(globals().get('ARGS', {}))
report = {'args': A, 'log': []}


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

    f0 = int(A.get('FROM', 9)); f1 = int(A.get('TO', 26)); kind = A.get('KIND', 'AI')
    mv = ds.model_viewer(); bv = ds.behaviour_viewer(); lv = ds.layers_viewer()
    joints = {}
    for o in mv.get_objects():
        if mv.get_object_type_name(o) == 'Joint':
            n = mv.get_object_name(o).replace('mixamorig:', '')
            if 'Hand' not in n or n in ('RightHand', 'LeftHand'):
                joints[n] = bv.get_behaviour_data(bv.get_behaviour_by_name(o, 'Transform'), 'global_position')

    def read():
        dv = ds.data_viewer()
        size = dv.get_animation_size()
        return {n: np.array([dv.get_data_value(d, f) for f in range(size)], dtype=float) for n, d in joints.items()}

    original = read()
    interpolation = getattr(csc.layers.layer.Interpolation, kind)

    def cut(model, update, updater):
        le = model.layers_editor()
        for lid in lv.all_layer_ids():
            for pos in range(f0 + 1, f1):
                le.unset_section(pos, lid)

            def mod(section):
                section.interval.interpolation = interpolation
                if A.get('TEXT'):
                    section.interval.description_for_ai_interpolation = A['TEXT']
            le.change_section(f0, lid, mod)
        updater.generate_update()

    report['cut_ok'] = ds.modify_update('cut and set interpolation', cut)
    after_cut = read()
    ds.selector().select({o for o in mv.get_objects() if mv.get_object_type_name(o) == 'Point'})
    ds.get_layers_selector().set_full_selection_by_parts(list(lv.all_layer_ids()), f0, f1)
    ds.set_current_frame(f0)
    tool = app.get_tools_manager().get_tool('InbetweeningTool').editor(view)
    report['update_parameter'] = tool.get_update_parameter()
    t0 = time.time()
    for action in [a for a in A.get('ACTION', '').split(';') if a]:
        try:
            app.get_action_manager().call_action(action)
            report['log'].append(action + ' ok')
        except Exception as e:
            report['log'].append(action + ' ERR ' + str(e)[:200])
    report['seconds'] = round(time.time() - t0, 2)
    result = read()

    def gap(a, b):
        return {n: round(float(np.linalg.norm(a[n][f0 + 1:f1] - b[n][f0 + 1:f1], axis=1).max()), 1) for n in a}

    linear = {}
    for n, v in original.items():
        lin = v.copy()
        for f in range(f0 + 1, f1):
            k = (f - f0) / float(f1 - f0)
            lin[f] = v[f0] * (1 - k) + v[f1] * k
        linear[n] = lin
    pick = ['Hips', 'Spine2', 'Head', 'RightHand', 'LeftHand', 'RightForeArm', 'RightFoot', 'LeftFoot']
    report['after_cut_vs_original_cm'] = {n: gap(after_cut, original)[n] for n in pick if n in original}
    report['result_vs_original_cm'] = {n: gap(result, original)[n] for n in pick if n in original}
    report['result_vs_linear_cm'] = {n: gap(result, linear)[n] for n in pick if n in original}
    report['result_vs_after_cut_cm'] = {n: gap(result, after_cut)[n] for n in pick if n in original}
    # 구간 가운데 프레임의 오른손 자리(원본, 지운 직후, 결과)
    mid = (f0 + f1) // 2
    report['right_hand_mid'] = {'original': [round(float(x), 1) for x in original['RightHand'][mid]],
                                'after_cut': [round(float(x), 1) for x in after_cut['RightHand'][mid]],
                                'result': [round(float(x), 1) for x in result['RightHand'][mid]]}
    lid = list(lv.all_layer_ids())[0]
    report['interpolation_at_from'] = str(lv.layer(lid).section(f0).interval.interpolation)
    if A.get('CASC'):
        view.save(A['CASC'])
    if A.get('OUT'):
        app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view).export_all_objects(A['OUT'])
    report['ok'] = True
except Exception:
    report['error'] = traceback.format_exc(); report['ok'] = False
dump()
