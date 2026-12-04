# 실험용: 조작점 하나만 옮기고 나머지 몸이 AutoPosing으로 따라오는지 본다.
#   bash Tools/cascadeur/run.sh Tools/cascadeur/lab_autoposing.py IN=<동작.fbx> REPORT=<보고.json> FRAME=12 POINT=RightHand_MainPoint MOVE=0,40,30 MODE=plain|unlock|api
# MODE: plain = 그냥 옮김(리그가 정한 만큼만 따라옴), unlock = 그 프레임을 AutoUnlock 한 뒤 옮기고 Update, api = AutoPosingTool.add/update를 세션으로 부름
import json, traceback
import numpy as np
import csc

A = dict(globals().get('ARGS', {}))
report = {'args': A}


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

    frame = int(A.get('FRAME', 12)); mode = A.get('MODE', 'plain')
    move = np.array([float(x) for x in A.get('MOVE', '0,40,30').split(',')])
    mv = ds.model_viewer(); bv = ds.behaviour_viewer(); lv = ds.layers_viewer()
    points, joints, ids = {}, {}, {}
    for o in mv.get_objects():
        n = mv.get_object_name(o).replace('mixamorig:', ''); t = mv.get_object_type_name(o)
        if t in ('Point', 'Joint'):
            (points if t == 'Point' else joints)[n] = bv.get_behaviour_data(bv.get_behaviour_by_name(o, 'Transform'), 'global_position')
            if t == 'Point':
                ids[n] = o

    def read():
        dv = ds.data_viewer()
        return {n: np.array(dv.get_data_value(d, frame), dtype=float) for n, d in joints.items()}

    before = read()
    name = A.get('POINT', 'RightHand_MainPoint')
    am = app.get_action_manager()
    ds.set_current_frame(frame)
    ds.selector().select({ids[name]})
    ds.get_layers_selector().set_full_selection_by_parts(list(lv.all_layer_ids()), frame, frame)
    if mode == 'unlock':
        am.call_action('AutoPosingTool.AutoUnlock')
        report['after_unlock_moved_cm'] = {n: round(float(np.linalg.norm(v - before[n])), 2) for n, v in read().items() if np.linalg.norm(v - before[n]) > 0.05}
        ds.selector().select({ids[name]})

    target = np.array(ds.data_viewer().get_data_value(points[name], frame), dtype=float) + move
    tool = app.get_tools_manager().get_tool('AutoPosingTool').editor(view)

    # modify_update의 콜백은 (모델 편집기, 갱신 편집기, 장면 갱신기[, 세션])을 받는다. generate_update와 run_update는 셋째 것에 있다.
    def change(model, update, updater, session=None):
        de = model.data_editor(); le = model.layers_editor()
        for layer in lv.all_layer_ids():
            le.set_fixed_interpolation_or_key_if_need(layer, frame, True)
        updater.generate_update()
        de.set_data_value(points[name], frame, target)
        updater.run_update({points[name]}, frame)
        if session is not None and mode == 'api':
            session.set_current_frame(frame)
            session.take_selector().select({ids[name]})
            tool.add(session)
            tool.update(session)

    if mode == 'api':
        ok = ds.modify_update_with_session('move point', change)
    else:
        ok = ds.modify_update('move point', change)
    report['modify_ok'] = ok
    if mode == 'unlock':
        am.call_action('AutoPosingTool.Update')
    after = read()
    moved = {n: round(float(np.linalg.norm(after[n] - before[n])), 1) for n in after if np.linalg.norm(after[n] - before[n]) > 0.5}
    report['moved_cm'] = dict(sorted(moved.items(), key=lambda kv: -kv[1]))
    report['count_moved'] = len(moved)
    report['ok'] = True
except Exception:
    report['error'] = traceback.format_exc(); report['ok'] = False
dump()
