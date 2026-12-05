# AI Cloud 글→동작 여러 개를 차례로 돌린다(밖에서 도는 도구). 요청마다 Cascadeur에 확인 창이 뜨고, 사람이 Start를 누르면 다음으로 넘어간다.
#
#   python Tools/cascadeur/aicloud_batch.py <일감.json> [이름 ...]
#
# 일감.json: {"out": "<결과 폴더>", "base": "<기본 BASE.fbx>", "jobs": [{"name": "...", "prompt": "...", "frames": 150,
#            "mode": "first_last", "keys": "0:0,149:0", "seed": 7, "base": "<이 일감만 다른 BASE>"}]}
# 결과: <out>/<name>.fbx, <name>.casc, 그리고 <out>/log.jsonl 에 값(크레딧)과 걸린 시간.
# 이미 <name>.fbx 가 있으면 건너뛴다(같은 것을 두 번 사지 않는다). Cancel을 누르면 그 일감은 건너뛴다.
import sys, os, json, time
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, here)
import server

sys.stdout.reconfigure(encoding='utf-8')
spec = json.load(open(sys.argv[1], encoding='utf-8'))
only = sys.argv[2:]
out = spec['out']
os.makedirs(out, exist_ok=True)
SETTINGS = os.path.join(os.environ['LOCALAPPDATA'], 'Cascadeur', 'ai_cloud', 'settings.json')


def script(name):
    return os.path.join(here, name)


def models():
    return server.run(script('aicloud_state.py'), timeout=20).get('result') or []


def wait_no_modal(limit):
    t0 = time.time()
    while server.health().get('modal_dialog'):
        if time.time() - t0 > limit:
            return False
        time.sleep(2)
    return True


for job in spec['jobs']:
    name = job['name']
    if only and name not in only:
        continue
    fbx = os.path.join(out, name + '.fbx').replace(chr(92), '/')
    if os.path.exists(fbx):
        print(name, '이미 있음, 건너뜀'); continue
    frames = int(job.get('frames', 120)); mode = job.get('mode', 'first_last')
    args = {'BASE': job.get('base', spec.get('base')), 'FRAMES': str(frames)}
    keys = job.get('keys', '0:0,%d:0' % (frames - 1) if mode != 'none' else '')
    if keys:
        args['KEYS'] = keys
    r = server.run(script('aicloud_prepare.py'), args, timeout=180)
    if not r.get('ok'):
        print(name, '장면 준비 실패', r.get('error') or r.get('errors')); continue
    r = server.run(script('aicloud_submit.py'), {'PROMPT': job['prompt'], 'FRAMES': str(frames), 'MODE': mode, 'SEED': str(job.get('seed', 7))}, timeout=30)
    t0 = time.time()
    # 요청이 만들어져 확인 창이 뜰 때까지(또는 만들기에 실패할 때까지) 기다린다
    for _ in range(20):
        if server.health().get('modal_dialog'):
            break
        time.sleep(1)
    else:
        print(name, '확인 창이 뜨지 않음:', [(m['phase'], m['status']) for m in models()]); continue
    price = json.load(open(SETTINGS, encoding='utf-8')).get('current_job_credits')
    print('%s: 확인 창이 떴다. 값 %s크레딧. Start를 기다린다' % (name, price), flush=True)
    if not wait_no_modal(1700):
        print(name, '30분 안에 답이 없어 그만둠'); break
    answered = time.time()
    # 끝날 때까지: 지금 탭의 모델이 idle 이 되면 끝난 것. 다른 탭의 모델은 보지 않는다
    # (예전 요청을 붙든 채 'tracking'에 머무는 모델이 있으면 영영 안 끝난 것으로 보였다).
    final = None
    while time.time() - answered < 900:
        cur = next((m for m in models() if m['current_tab']), None)
        if cur and cur['phase'] == 'idle' and (cur['status'].startswith('Motion added') or cur['kind'] == 'failure' or time.time() - answered > 15):
            final = cur; break
        time.sleep(3)
    took = time.time() - answered
    status = final['status'] if final else '끝나지 않음'
    entry = {'name': name, 'frames': frames, 'mode': mode, 'seed': job.get('seed', 7), 'credits': price, 'seconds': round(took, 1),
             'status': status, 'balance': final and final['balance'], 'prompt': job['prompt'], 'time': time.strftime('%Y-%m-%d %H:%M:%S')}
    if final and status.startswith('Motion added'):
        r = server.run(script('aicloud_export.py'), {'OUT': fbx, 'CASC': fbx[:-4] + '.casc'}, timeout=120)
        entry['exported'] = bool(r.get('ok'))
    open(os.path.join(out, 'log.jsonl'), 'a', encoding='utf-8').write(json.dumps(entry, ensure_ascii=False) + '\n')
    print('%s: %s (%.0f초, %s크레딧, 잔액 %s)' % (name, status, took, price, entry['balance']), flush=True)
