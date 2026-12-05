# 동작을 불러온 장면에 Mixamo 리그 틀을 올린다. Cascadeur의 판에 따라 길이 다르다.
#   - 2026.2.3까지: RiggingToolWindowTool 편집기의 create_from_qrt_by_fileName
#   - 2026.3부터: 그 함수가 없어졌다(리그 틀 도구가 Python 구현으로 바뀜). prototypes.rigs.qrt.biped.Biped를 직접 돌린다
#     (설치본의 test/test_cases/quick_rig.py가 하는 방식. 확인 창을 거치지 않는다).
# run.sh가 이 폴더를 sys.path에 넣어 주므로 스크립트에서 `import casc_rig`로 쓴다.
import json

TEMPLATE = 'C:/Program Files/Cascadeur/resources/autorig_templates/Mixamo_Namespace_Template_New.qrigcasc'
RIG_MODE_COLOR = [0.0, 0.5, 0.0]


def rig_mixamo(app, view, ds, template=TEMPLATE):
    """리그를 올리고 어느 길로 했는지('old' 또는 'new')를 돌려준다."""
    import rig_mode.on as rig_on
    import rig_mode.off as rig_off
    editor = app.get_tools_manager().get_tool('RiggingToolWindowTool').editor(view)
    if hasattr(editor, 'create_from_qrt_by_fileName'):
        rig_on.run_raw(ds, None, with_dialogs=False)
        editor.set_is_create_autoposing(True)
        editor.create_from_qrt_by_fileName(template)
        rig_off.run(ds, True)
        return 'old'

    import pycsc
    from prototypes.rigs.qrt.biped import Biped, BipedData, BipedSettings
    from prototypes.rigs.qrt.biped.constants import NodeName
    py_scene = pycsc.wrap(ds)
    rig_on.run_raw(ds, RIG_MODE_COLOR)
    joints = {joint.object.name: joint.object for joint in py_scene.get_behaviours('Joint')}
    with open(template, encoding='utf-8') as f:
        document = json.load(f)['Document']
    node_joints = {}
    for tab in document:
        if tab['Title'] not in ('Body', 'Left hand', 'Right hand'):
            continue
        for section in tab['Sections']:
            for bone in section['Names']:
                # 손가락이 없는 뼈대(Meshy 리그)는 틀에 적힌 관절 가운데 없는 것이 있다. 있는 것만 잇는다.
                if bone['Joint name'] in joints:
                    node_joints[NodeName(bone['Bone name'])] = joints[bone['Joint name']]
    size = float(editor.offset_point_controller()) if hasattr(editor, 'offset_point_controller') else 10.0
    thickness = float(editor.joint_size_without_child()) if hasattr(editor, 'joint_size_without_child') else 3.0
    color = [float(x) for x in editor.point_color()] if hasattr(editor, 'point_color') else [0.0, 0.0, 0.5]
    settings = BipedSettings(create_layers=True, replace_existing=True, align_pelvis=False, spline_ik=False)
    quick_rig = Biped('', py_scene, BipedData(settings, node_joints), size, thickness, color)
    quick_rig.pre_process()
    errors = quick_rig.get_preprocess_errors()
    if errors:
        raise RuntimeError('리그 틀 올리기 전 검사에서 걸림: %s' % errors)

    def create(_):
        quick_rig.process()
        quick_rig.post_process()

    if not py_scene.edit('Create quick rig', create):
        raise RuntimeError('리그 틀 올리기가 실패함')
    rig_off.run(ds, True)
    return 'new'
