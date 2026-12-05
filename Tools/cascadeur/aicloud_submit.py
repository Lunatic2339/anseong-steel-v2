# AI Cloud 글→동작 요청을 만든다. 지금 탭(aicloud_prepare.py가 만든 장면)의 0 ~ FRAMES-1 구간에 만들어진다.
#
#   python Tools/cascadeur/server.py run Tools/cascadeur/aicloud_submit.py PROMPT="..." FRAMES=120 [MODE=none|first_last|all] [SEED=7]
#
# 요청을 만들면 서버가 값을 예약하고 Cascadeur가 "Start the AI cloud job?" 창(값, 잔액)을 띄운다. Start를 눌러야 올라가고 크레딧이 나간다.
# 창이 떠 있는 동안에는 스크립트가 돌지 않는다. 30분 안에 답하지 않으면 취소된다. 이 스크립트는 확인하지 않는다.
import gc
ms = [o for o in gc.get_objects() if type(o).__name__ == 'AICloudModel']
m = next((o for o in ms if o.view_scene() is view), ms[0])
if not m._started:
    m.start()
ds = view.domain_scene()
lv = ds.layers_viewer()
ds.get_layers_selector().set_full_selection_by_parts(list(lv.all_layer_ids()), 0, int(ARGS['FRAMES']) - 1)
m.save_preference('key_mode', ARGS.get('MODE', 'none'))
m.submit_kimodo(ARGS['PROMPT'], 30, int(ARGS.get('SEED', 7)))
result = {'models': len(ms), 'phase': m._phase.value, 'status': m._status, 'kind': m._status_kind}
