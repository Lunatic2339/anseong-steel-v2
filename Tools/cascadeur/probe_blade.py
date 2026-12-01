import json, math, numpy as np, csc
A = dict(globals().get('ARGS', {}))
app = csc.app.get_application(); view = app.get_scene_manager().current_scene()
app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view).import_scene(A['IN'])
ds = view.domain_scene(); mv = ds.model_viewer(); bv = ds.behaviour_viewer(); dv = ds.data_viewer()
j = {}
for o in mv.get_objects():
    j[mv.get_object_name(o).replace('mixamorig:', '')] = bv.get_behaviour_data(bv.get_behaviour_by_name(o, 'Transform'), 'global_position')
g = lambda n, f: np.array(dv.get_data_value(j[n], f))
rows = []
for f in range(dv.get_animation_size()):
    blade = g('RightHandMiddle1', f) - g('RightHandPinky1', f); blade /= np.linalg.norm(blade)
    arm = g('RightHand', f) - g('RightArm', f); arm /= np.linalg.norm(arm)
    # 몸 정면: 골반에서 본 두 엉덩이의 수직 방향. Mixamo는 +Z가 앞이다.
    rows.append({'f': f, 'blade_xyz': [round(float(x), 2) for x in blade], 'arm_xyz': [round(float(x), 2) for x in arm],
                 'hand_rel_hips': [round(float(x), 1) for x in (g('RightHand', f) - g('Hips', f))]})
open(A['REPORT'], 'w').write(json.dumps(rows))
