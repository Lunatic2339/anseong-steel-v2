"""보스에게 없는 동작을 Meshy의 글 -> 동작으로 만든다(2026-12-05).

순서: 사람형 모델 하나를 리깅(Mixamo 뼈대) -> 글로 동작을 만들어 그 리그에 입힘 -> FBX.
리그로 쓰는 모델은 11월에 만든 일반병(docs/planning/grunt-g01/refine/model.glb)이다. 보스에는 Unity의 사람형 옮겨 입히기로 들어간다.

사용: python boss_motion_pipeline.py balance | rig | motion <이름> | all
각 단계는 created.json이 있으면 새로 요청하지 않고 이어서 받는다(중복 과금 방지).
키는 환경변수 MESHY_API_KEY에서만 읽는다. 비용: 리깅 5, 동작 하나에 10(글 -> 동작) + 3(입히기).
"""
from pathlib import Path
import os, sys, json, base64, urllib.request, urllib.error, time, hashlib

out = Path(__file__).resolve().parents[1]
SOURCE = out.parent / 'grunt-g01' / 'refine' / 'model.glb'
key = os.environ.get('MESHY_API_KEY', '')
if not key:
    raise SystemExit('MESHY_API_KEY not available')

# 이름: (길이 초, 설명 글 400자 이하). 대검은 오른손, 포는 왼팔뚝 아래에 있다.
MOTIONS = {
    'cannon_aim': (3, 'A heavy armored giant stands with feet planted wide. It slowly raises its LEFT arm straight forward '
                      'to shoulder height, elbow nearly straight, fist pointing ahead, and holds it steady aiming forward. '
                      'The RIGHT arm stays low at its side as if holding a heavy sword pointed at the ground. Torso braced, '
                      'head facing forward. Feet do not move.'),
    'cannon_fire': (2, 'A heavy giant stands braced with feet wide, LEFT arm held straight forward at shoulder height aiming '
                       'ahead. A strong recoil kicks the left arm and left shoulder backward once, the torso rocks back '
                       'slightly, then the arm pushes back to aiming straight forward. The RIGHT arm stays low at its side. '
                       'Feet do not move.'),
    'cannon_charged': (4.5, 'A heavy giant braces in a low wide stance with LEFT arm held straight forward at shoulder height '
                            'aiming ahead, leaning forward and tensing for two seconds. Then a massive recoil throws the left '
                            'arm up and back, the torso twists back and it slides half a step backward, then slowly recovers '
                            'to standing. The RIGHT arm stays low at its side.'),
    'throw': (4.5, 'A heavy giant bends down and grabs a large heavy object from the ground on its LEFT side with its left '
                   'hand, heaves it up over its left shoulder with effort, steps forward and hurls it overhand straight ahead '
                   'with a full body follow-through, then recovers to standing. The RIGHT arm stays low at its side.'),
    'thrust': (3, 'A heavy giant holding a long two-handed sword draws it back at hip level, then lunges forward with one '
                  'long step and thrusts the sword straight ahead at chest height with both arms fully extended, holds the '
                  'extended pose briefly, then pulls back to a standing guard.'),
    'parried_up': (2.5, 'A heavy giant swings a two-handed sword downward in front of it, but the blow is violently '
                        'deflected: both arms are knocked up and back over its head, the torso bends backward and it '
                        'staggers one step back off balance, then steadies itself.'),
    'parried_side': (2.5, 'A heavy giant swings a two-handed sword horizontally from its right to its left, but the blow is '
                          'violently deflected back: the arms are thrown out wide to its right side, the torso twists away '
                          'and it staggers one step sideways off balance, then steadies itself.'),
    'upslash': (3, 'A heavy giant holding a two-handed sword lowers the blade to its right side near the ground, then with a '
                   'step forward swings it steeply upward in a rising diagonal cut from low right to high left, ending with '
                   'the sword raised above its left shoulder, then returns to a standing guard.'),
    # 둘째 판(2026-12-05): 첫 판에서 글대로 안 나온 것을 "가만히 버틴다" 없이 움직임이 이어지게 다시 썼다. 포효와 힘겨루기는 새로 더했다.
    'cannon_charged2': (4, 'A heavy giant slowly raises its LEFT arm straight forward to shoulder height pointing ahead while leaning its '
                           'body forward and bending its knees deeper and deeper. Then a huge recoil blasts the left arm upward and '
                           'backward, the whole body is shoved one step back, and it catches its balance and stands up again. The RIGHT '
                           'arm stays low at its side. It keeps facing forward.'),
    'parried_side2': (2.5, 'A heavy giant swings its right arm horizontally across its body from right to left. Mid-swing the arm is '
                           'suddenly knocked back the opposite way and flung out wide to its right, twisting the torso to the right. '
                           'It stumbles one step to the right, then recovers facing forward. It does not turn around and does not '
                           'walk away.'),
    'upslash2': (2.5, 'A heavy giant crouches slightly with its right hand low beside its right knee, then swings the right arm '
                      'steeply upward and forward in a rising arc until the hand is high above its head, body rising up with the '
                      'swing, then lowers the arm back to its side. Feet planted, facing forward.'),
    'roar': (3, 'A heavy giant spreads both arms wide and low, leans back, then thrusts its chest forward and roars up at the sky '
                'with its whole body shaking, then returns to standing. Feet planted, facing forward.'),
    'clash_press': (4, 'A heavy giant presses a two-handed sword downward against strong resistance in front of its chest, leaning '
                       'its whole weight forward over its hands, pushing down in heavy pulses, feet digging in and sliding back '
                       'slightly, facing forward the whole time.'),
    # 셋째 판(2026-12-05): 땅 울림(stomp, plunge)과 발을 떼지 않는 근접 공격 둘(slam_planted, sweep_planted).
    # 근접 공격은 팀원이 만든다(team-handoff-20261204/동작-다듬기). slam_planted, sweep_planted 는 받아만 두고 게임에 넣지 않는다.
    'slam_planted': (3, 'A heavy giant holding a two-handed sword lifts it straight up above its head with both arms, leaning back '
                        'slightly, then swings it straight down in front of its body to the ground, the whole upper body bending '
                        'forward with the blow, then straightens up to standing. Feet planted wide, feet do not move, facing '
                        'forward the whole time.'),
    'sweep_planted': (3, 'A heavy giant holding a two-handed sword winds the blade back to its right side by twisting its torso, '
                         'then sweeps it horizontally in a wide flat arc from right to left at waist height, torso twisting with '
                         'the swing, then returns to standing. Feet planted wide, feet do not move, hips keep facing forward, it '
                         'does not turn around.'),
    'stomp': (2.5, 'A heavy giant lifts its RIGHT knee high, then stomps the right foot down hard on the ground in front of it, '
                   'the whole body dropping with the impact and knees bending, arms jolting, then stands up straight again. The '
                   'left foot does not move. Facing forward.'),
    'plunge': (3.5, 'A heavy giant lifts a two-handed sword high in front of its chest with the blade pointing down, then drives '
                    'it straight down into the ground in front of its feet, dropping its weight and bending its knees, leans on '
                    'it for a moment, then pulls it out and stands up. Feet planted wide, feet do not move, facing forward.'),
    # 넷째 판(2026-12-05): 발을 떼지 않게 다시 쓴 것. 첫 던지기는 뛰며 돌아섰고, 옆 튕겨남은 몸이 옆으로 돌아간 채 끝났고, 내리꽂기는 뛰어올랐다 엎드렸다.
    'throw_planted': (4, 'A heavy giant twists its torso to the left and reaches down low with its LEFT hand to grab a heavy object '
                         'beside its left foot, lifts it up to shoulder height, leans back, then hurls it straight forward with a '
                         'big overhand swing of the left arm, torso snapping forward, and returns to standing. Feet planted wide, '
                         'feet do not move, no stepping, no jumping. The RIGHT arm stays low at its side.'),
    'parried_side3': (2.5, 'A heavy giant stands facing forward when its right arm is suddenly knocked hard to its right side: '
                           'the right arm flies out wide and back, the torso twists to the right and leans back, it sways heavily '
                           'for a moment, then pulls the arm back in and squares up. Feet planted wide, feet do not move, it '
                           'keeps facing forward.'),
    'plunge2': (3.5, 'A heavy giant grips a sword with both hands in front of its chest, blade pointing straight down, raises both '
                     'hands above its head, then stabs straight down into the ground right in front of its feet, bending forward '
                     'and sinking its knees with the impact, holds, then straightens up. Feet planted wide, feet never leave the '
                     'ground, no jumping, facing forward.'),
    'cannon_charged3': (4, 'A heavy giant raises its LEFT arm straight forward at shoulder height and keeps pushing it forward, '
                           'body leaning in and trembling. Then the left arm is blasted upward and back over its shoulder, the '
                           'torso whips back, and it slowly swings the arm back down to its side. Feet planted wide, feet do not '
                           'move, facing forward. The RIGHT arm stays low at its side.'),
}


def api(method, path, payload=None):
    req = urllib.request.Request(
        'https://api.meshy.ai' + path,
        data=None if payload is None else json.dumps(payload).encode(),
        method=method,
        headers={'Authorization': 'Bearer ' + key, 'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(req, timeout=300) as r:
            return json.load(r)
    except urllib.error.HTTPError as e:
        body = e.read().decode(errors='replace').replace(key, '[REDACTED]')[:1200]
        raise RuntimeError('HTTP %s %s' % (e.code, body)) from None


def save(path, obj):
    path.write_text(json.dumps(obj, ensure_ascii=False, indent=2).replace(key, '[REDACTED]'), encoding='utf-8')


def task_id(folder):
    return json.loads((out / folder / 'created.json').read_text())['result']


def download(url, target):
    if not isinstance(url, str) or not url.startswith('https://'):
        return None
    if not target.exists():
        with urllib.request.urlopen(url, timeout=300) as r, target.open('wb') as f:
            while True:
                chunk = r.read(1024 * 1024)
                if not chunk:
                    break
                f.write(chunk)
    return {'file': target.name, 'bytes': target.stat().st_size,
            'sha256': hashlib.sha256(target.read_bytes()).hexdigest()}


def run(folder_name, endpoint, payload, note=None):
    folder = out / folder_name
    folder.mkdir(parents=True, exist_ok=True)
    if not (folder / 'created.json').exists():
        if (folder / 'failure.json').exists():
            raise SystemExit('Existing failure in %s; inspect before retry' % folder_name)
        save(folder / 'balance-before.json', api('GET', '/openapi/v1/balance'))
        save(folder / 'request.json', note if note is not None else payload)
        try:
            save(folder / 'created.json', api('POST', endpoint, payload))
        except Exception as e:
            save(folder / 'failure.json', {'error': str(e)})
            raise
    task = task_id(folder_name)
    last = None
    for _ in range(240):
        result = api('GET', endpoint + '/' + task)
        save(folder / 'task.json', result)
        status = (result.get('status'), result.get('progress'))
        if status != last:
            print(folder_name, status, flush=True)
            last = status
        if status[0] == 'SUCCEEDED':
            break
        if status[0] in ('FAILED', 'CANCELED', 'EXPIRED'):
            raise SystemExit('Task ended: %s %s' % (status, result.get('task_error')))
        time.sleep(5)
    else:
        raise SystemExit('Polling window ended; rerun the same stage to resume.')
    files = []
    for k, url in (result.get('result') or {}).items():
        if isinstance(url, str) and url.startswith('https://'):
            ext = 'glb' if 'glb' in k else 'fbx' if 'fbx' in k or k == 'motion_url' else 'bin'
            files.append(download(url, folder / (k + '.' + ext)))
    save(folder / 'downloads.json', [f for f in files if f])
    save(folder / 'balance-after.json', api('GET', '/openapi/v1/balance'))
    print(json.dumps({'stage': folder_name, 'task': task, 'files': [f['file'] for f in files if f]}), flush=True)
    return task


def rig():
    uri = 'data:model/gltf-binary;base64,' + base64.b64encode(SOURCE.read_bytes()).decode()
    note = {'model_url': '(data URI of %s, %d bytes)' % (SOURCE.name, SOURCE.stat().st_size),
            'height_meters': 1.8, 'skeleton_template': 'mixamo', 'include_fingers': False}
    return run('rig', '/openapi/v1/rigging',
               {'model_url': uri, 'height_meters': 1.8, 'skeleton_template': 'mixamo', 'include_fingers': False}, note)


def motion(name):
    duration, prompt = MOTIONS[name]
    assert len(prompt) <= 400, (name, len(prompt))
    m = run('motion-' + name + '/motion', '/openapi/v1/text-to-motion', {'prompt': prompt, 'mode': 'prime', 'duration': duration})
    run('motion-' + name + '/applied', '/openapi/v1/animations', {'rig_task_id': task_id('rig'), 'motion_task_id': m})


if __name__ == '__main__':
    stage = sys.argv[1] if len(sys.argv) > 1 else ''
    if stage == 'balance':
        print(json.dumps(api('GET', '/openapi/v1/balance')))
    elif stage == 'rig':
        rig()
    elif stage == 'motion':
        if len(sys.argv) < 3 or sys.argv[2] not in MOTIONS:
            raise SystemExit('motion name must be one of: ' + ', '.join(MOTIONS))
        motion(sys.argv[2])
    elif stage == 'all':
        rig()
        for name in (sys.argv[2:] or list(MOTIONS)):
            try:
                motion(name)
            except SystemExit as e:
                print('SKIP', name, e, flush=True)
    else:
        raise SystemExit(__doc__)
