# AI Cloud 글→동작을 받을 장면을 만든다(켜져 있는 Cascadeur 2026.3.1의 스크립트 서버에서 돈다. server.py run).
#
#   python Tools/cascadeur/server.py run Tools/cascadeur/aicloud_prepare.py BASE=<뼈대와 자세가 든 동작.fbx> FRAMES=120 \
#          [KEYS=0:0,30:12,90:12,119:0] --timeout 180
#
# BASE: 보스 동작 FBX 하나. 뼈대(T자 자세)와 키 자세의 출처다. 새 탭에 불러와 타임라인을 FRAMES 프레임으로 맞추고 리그 틀을 올린다.
# KEYS: "결과 프레임:BASE의 프레임" 쌍. 주면 BASE의 그 프레임 자세를 결과 프레임에 옮겨 놓고, 그 프레임들에만 키를 남긴다
#       (AI Cloud의 키 자세 방식 all 또는 first_last 용. 20개까지). 자세를 지어내지 않고 있는 동작의 자세를 그대로 옮긴다.
#       안 주면 BASE의 동작이 그대로 남는다(방식 none: 글만. first_last: BASE의 첫 프레임과 FRAMES-1 프레임 자세).
import sys, json
sys.path.insert(0, 'C:/Users/anthony/Desktop/re-capstone/anseong-steel-next/Tools/cascadeur')
import importlib, casc_rig
importlib.reload(casc_rig)
from models.ai_cloud.motion.casc43_rig import CASC43_JOINT_NAMES, collect_targets, global_position_ids, target_skeleton
from models.ai_cloud.motion.motion_insert import apply_result

A = dict(ARGS)
frames = int(A['FRAMES'])
sm = app.get_scene_manager()
view = sm.create_application_scene()
sm.set_current_scene(view)
loader = app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view)
loader.import_scene(A['BASE'])
ds = view.domain_scene()
lv = ds.layers_viewer()
base_size = ds.data_viewer().get_animation_size()
out = {'base_size': base_size}

if frames > base_size:
    def extend(model, update, updater):
        le = model.layers_editor()
        for lid in lv.all_layer_ids():
            le.set_fixed_interpolation_or_key_if_need(lid, frames - 1, True)
        model.fit_animation_size_by_layers()
        updater.generate_update()
    out['extend_ok'] = ds.modify_update('extend timeline', extend)

out['rig'] = casc_rig.rig_mixamo(app, view, ds)
p = pycsc.wrap(ds)
targets = collect_targets(p)
if not targets:
    raise RuntimeError('AutoPosing 리그(Casc43)를 찾지 못함')
ns = sorted(targets)[0]
out['namespace'] = ns
lv = ds.layers_viewer()

if A.get('KEYS'):
    pairs = [tuple(int(x) for x in kv.split(':')) for kv in A['KEYS'].split(',')]
    objects = [targets[ns][n] for n in CASC43_JOINT_NAMES]
    ids = global_position_ids(objects)
    poses = {src: np.array([[float(c) for c in pid.get(src)] for pid in ids], dtype=np.float32) for _, src in pairs}
    keep = sorted({dst for dst, _ in pairs})
    skeleton = target_skeleton(p, ns)

    def strip(model, update, updater):
        le = model.layers_editor()
        size = ds.data_viewer().get_animation_size()
        for lid in lv.all_layer_ids():
            for pos in range(1, size):
                if pos not in keep:
                    le.unset_section(pos, lid)
        updater.generate_update()
    out['strip_ok'] = ds.modify_update('keep key poses only', strip)
    for dst, src in pairs:      # Cascadeur가 AI Cloud 결과를 넣을 때 쓰는 함수로 한 프레임씩 넣는다(팔꿈치 설정을 같이 다룬다)
        apply_result(ds, ns, {'positions': poses[src][None]}, [dst, dst], skeleton)
    out['keys'] = keep

size = ds.data_viewer().get_animation_size()
b = view.animation_boundary()
b.last_frame = size - 1
b.last_visible_frame = size - 1
out['size'] = size
result = out
