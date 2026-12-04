# 동작 둘을 한 줄로 잇는다: A의 앞부분(0 ~ A_TO) 뒤에 B를 붙이고, B의 앞머리(B_FROM 프레임 앞)를 지운 자리를 AI 보간(Inbetweening)으로 채운다.
# 일격과 일격 사이에 서 있는 자세로 돌아가지 않고, A를 거두는 움직임에서 B를 드는 움직임으로 바로 넘어가게 하려는 것이다.
#
#   bash Tools/cascadeur/run.sh Tools/cascadeur/join_clips.py A=<앞.fbx> B=<뒤.fbx> OUT=<결과.fbx> REPORT=<보고.json> \
#        A_TO=24 B_FROM=8 B_LEN=<B의 프레임 수> [KIND=AI|BEZIER] [TEXT=설명] [FIXFOOT=1] [CASC=<저장.casc>]
#
# A_TO: A에서 마지막으로 쓰는 프레임(보통 칼이 닿고 조금 지난 곳). B_FROM: B에서 처음으로 쓰는 프레임(보통 다 들기 직전).
# 이은 자리의 길이는 B_FROM 프레임이다(B의 앞머리가 차지하던 자리). 두 파일은 같은 뼈대(Mixamo)여야 한다.
# 결과의 길이 = A_TO + 1 + B의 길이. B의 프레임 f는 결과의 A_TO + 1 + f 에 온다.
import json, time, traceback
import numpy as np
import csc

A = dict(globals().get('ARGS', {}))
report = {'args': A, 'log': []}


def dump():
    open(A['REPORT'], 'w', encoding='utf-8').write(json.dumps(report, ensure_ascii=False, indent=1, default=str))


try:
    t0 = time.time()
    app = csc.app.get_application()
    view = app.get_scene_manager().current_scene()
    loader = app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view)
    loader.import_scene(A['A'])
    ds = view.domain_scene()
    a_to = int(A['A_TO']); b_from = int(A.get('B_FROM', 0)); kind = A.get('KIND', 'AI')
    lv = ds.layers_viewer()
    report['a_size'] = ds.data_viewer().get_animation_size()

    # B를 A_TO + 1 프레임부터 넣는다: 타임라인을 B의 길이만큼 늘리고, 그 구간을 고른 뒤 "고른 프레임에 동작 가져오기".
    # 한 프레임만 고르면 타임라인이 늘어나지 않는다(2026-12-05 확인). B_LEN은 B의 프레임 수다.
    b_len = int(A['B_LEN'])
    end = a_to + b_len

    def extend(model, update, updater):
        le = model.layers_editor()
        for lid in lv.all_layer_ids():
            le.set_fixed_interpolation_or_key_if_need(lid, end, True)
        model.fit_animation_size_by_layers()
        updater.generate_update()

    report['extend_ok'] = ds.modify_update('extend timeline', extend)
    report['extended_size'] = ds.data_viewer().get_animation_size()
    lv = ds.layers_viewer()
    ds.get_layers_selector().set_full_selection_by_parts(list(lv.all_layer_ids()), a_to + 1, end)
    ds.set_current_frame(a_to + 1)
    loader.import_animation_to_selected_frames(A['B'])
    lv = ds.layers_viewer()
    size = ds.data_viewer().get_animation_size()
    report['joined_size'] = size

    import rig_mode.on as rig_on
    import rig_mode.off as rig_off
    rig_on.run_raw(ds, None, with_dialogs=False)
    editor = app.get_tools_manager().get_tool('RiggingToolWindowTool').editor(view)
    editor.set_is_create_autoposing(True)
    editor.create_from_qrt_by_fileName('C:/Program Files/Cascadeur/resources/autorig_templates/Mixamo_Namespace_Template_New.qrigcasc')
    rig_off.run(ds, True)
    mv = ds.model_viewer(); bv = ds.behaviour_viewer(); lv = ds.layers_viewer()
    size = ds.data_viewer().get_animation_size()

    joints = {}
    for o in mv.get_objects():
        if mv.get_object_type_name(o) == 'Joint':
            n = mv.get_object_name(o).replace('mixamorig:', '')
            if n in ('Hips', 'Spine2', 'Head', 'RightHand', 'LeftHand', 'RightFoot', 'LeftFoot'):
                joints[n] = bv.get_behaviour_data(bv.get_behaviour_by_name(o, 'Transform'), 'global_position')

    def read():
        dv = ds.data_viewer()
        return {n: np.array([dv.get_data_value(d, f) for f in range(dv.get_animation_size())], dtype=float) for n, d in joints.items()}

    before = read()
    first = a_to + 1; last = a_to + 1 + b_from      # 지울 구간: first ~ last - 1, 키는 a_to와 last에 남는다
    report['seam'] = {'key_before': a_to, 'key_after': last, 'gap_frames': last - a_to - 1}
    # 잇기 전에 두 자세가 얼마나 떨어져 있나(cm)
    report['pose_distance_cm'] = {n: round(float(np.linalg.norm(before[n][a_to] - before[n][last])), 1) for n in before}

    if last - a_to > 1:
        interpolation = getattr(csc.layers.layer.Interpolation, kind)

        def cut(model, update, updater):
            le = model.layers_editor()
            for lid in lv.all_layer_ids():
                for pos in range(first, last):
                    le.unset_section(pos, lid)

                def mod(section):
                    section.interval.interpolation = interpolation
                    if A.get('TEXT'):
                        section.interval.description_for_ai_interpolation = A['TEXT']
                le.change_section(a_to, lid, mod)
            updater.generate_update()

        # 보간 종류를 AI로 바꾸면 "Update Inbetweening"(기본으로 켜져 있다)이 그 자리에서 사이를 채운다. 따로 부를 명령은 없다.
        # View.Inbetweening_RunMotionGeneration 은 다른 기능(Motion Generation)이라 부르면 채운 것이 망가진다(2026-12-05 확인).
        tool = app.get_tools_manager().get_tool('InbetweeningTool').editor(view)
        if not tool.get_update_parameter():
            tool.set_update_parameter(True)
        report['cut_ok'] = ds.modify_update('cut seam', cut)
        if kind == 'AI':
            report['log'].append('AI 보간')

    if A.get('FIXFOOT') == '1':
        ds.selector().select({o for o in mv.get_objects() if mv.get_object_type_name(o) == 'Point'})
        ds.get_layers_selector().set_full_selection_by_parts(list(lv.all_layer_ids()), 0, size - 1)
        app.get_action_manager().call_action('View.FixFoot')
        report['log'].append('발 미끄러짐 정리')

    after = read()
    lid0 = list(lv.all_layer_ids())[0]
    report['seam_interpolation'] = str(ds.layers_viewer().layer(lid0).section(a_to).interval.interpolation)
    report['seam_keys_left'] = [p for p in sorted(ds.layers_viewer().layer(lid0).sections.keys()) if a_to - 1 <= p <= last + 1]
    # 이은 자리의 프레임마다 오른손이 앞 프레임에서 움직인 거리(cm). 고르게 이어지면 비슷한 값이 이어지고, 멈췄다 튀면 0이 이어지다 큰 값이 나온다.
    report['right_hand_steps_cm'] = [round(float(np.linalg.norm(after['RightHand'][f] - after['RightHand'][f - 1])), 1) for f in range(max(1, a_to - 2), min(size, last + 3))]
    # 이은 자리에서 한 프레임 사이에 가장 크게 움직인 거리(cm). 튀는 곳이 있으면 여기 큰 값이 나온다.
    lo, hi = max(0, a_to - 2), min(size - 1, last + 2)
    report['max_step_cm_at_seam'] = {n: round(float(np.linalg.norm(np.diff(after[n][lo:hi + 1], axis=0), axis=1).max()), 1) for n in after}
    report['max_step_cm_elsewhere'] = {n: round(float(np.linalg.norm(np.diff(np.concatenate([after[n][:lo + 1], after[n][hi:]]), axis=0), axis=1).max()), 1) for n in after}
    report['size'] = size
    if A.get('CASC'):
        view.save(A['CASC'])
    loader = app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view)
    loader.export_all_objects(A['OUT'])
    report['seconds'] = round(time.time() - t0, 1); report['ok'] = True
except Exception:
    report['error'] = traceback.format_exc(); report['ok'] = False
dump()
