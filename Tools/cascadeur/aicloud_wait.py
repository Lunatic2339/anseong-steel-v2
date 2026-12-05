# AI Cloud 작업이 끝날 때까지 상태를 5초마다 읽어 적는다(밖에서 도는 도구. 확인 창이 떠 있으면 Start를 기다린다).
#   python Tools/cascadeur/aicloud_wait.py [한도 초=600]
import sys, time, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import server

sys.stdout.reconfigure(encoding='utf-8')
limit = int(sys.argv[1]) if len(sys.argv) > 1 else 600
state = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'aicloud_state.py')
t0 = time.time(); last = None
while time.time() - t0 < limit:
    if server.health().get('modal_dialog'):
        now = '확인 창이 떠 있음(Start를 기다림)'
    else:
        r = server.run(state, timeout=20).get('result') or []
        m = next((x for x in r if x['phase'] != 'idle' or x['current_tab']), None)
        busy = [x for x in r if x['phase'] != 'idle']
        m = busy[0] if busy else m
        now = '%s | %s | %s%% | 값 %s | 잔액 %s' % (m['phase'], m['status'], m['progress'], m['credits'], m['balance']) if m else '모델 없음'
        if m and not busy and last is not None:
            print('%5.0fs  %s' % (time.time() - t0, now)); break
    if now != last:
        print('%5.0fs  %s' % (time.time() - t0, now), flush=True); last = now
    time.sleep(5)
