"""P1 조종석(시안 C, 계기판 없음)의 부품을 입체 모델로 만든다. 포(boss-cannon/scripts/cannon_pipeline.py)와 같은 방법.

2026-12-09 선우: "그냥 계기판 없이 깔끔하게 첫 C안처럼만". 조종석은 안에서 보는 둘러싼 틀이라 통째로 넣으면
창 구멍이 메워지기 쉬워서 부품 둘로 나눈다. 자리와 크기는 Unity 메뉴가 지금 임시 틀의 숫자에 맞춰 놓는다.
  post: 창 옆 기둥 하나(왼쪽). 오른쪽은 거울로 쓴다.
  beam: 가로 보 하나. 위 아치와 아래 창턱에 같이 쓴다.

사용:
  python cockpit_parts.py concept [post beam]   C 그림을 기준으로 흰 배경 부품 그림(OpenAI) -> concept/part-<이름>.png
  python cockpit_parts.py model [post beam]     부품 그림 -> Meshy 입체 모델 -> model-<이름>/
  python cockpit_parts.py balance
Meshy 단계는 created.json이 있으면 새로 요청하지 않고 이어서 받는다(중복 과금 방지).
키는 환경 변수 OPENAI_API_KEY, MESHY_API_KEY에서만 읽는다.
"""
from pathlib import Path
import argparse, base64, concurrent.futures, hashlib, json, os, time, urllib.error, urllib.request
import requests

ROOT = Path(__file__).resolve().parents[1]
CONCEPT = ROOT / 'concept'
IMAGE_MODEL = 'gpt-image-2.6-sunburst'

COMMON = (
    "The reference image shows our chosen mech cockpit, seen from the pilot's eyes: one big curved glass window framed by two slim "
    "armored posts at the far left and right edges and a thin roof arch at the top. Match that frame's design language exactly: "
    "silver-white armor plates over a dark charcoal steel core, clean panel lines, a few bolts, lightly worn edges, and one thin cyan "
    "light strip. Heavy and solid but clean, not busy.\n\n"
)
ASSET = (
    "\n\nShow ONLY this one part as a standalone 3D game asset: no glass, no cockpit, no robot, no scenery, no other parts. "
    "Three-quarter view, the whole part inside the frame with margin, centered on a plain pure white background, no shadow, no text. "
    "Hard-surface 3D game asset concept render, soft studio lighting."
)
PARTS = {
    'post': (COMMON + (
        "Design one window post, like the one at the left edge of the reference image: a tall slim post, about twelve times taller "
        "than it is wide and about as deep as it is wide, almost straight with a very gentle curve. Silver-white armor plates on the "
        "front and outer side, the dark charcoal core visible in the gaps, the thin cyan light strip running along its inner side. "
        "Both ends are cut flat."
    ) + ASSET, '1024x1536'),
    'beam': (COMMON + (
        "Design one frame beam, like the thin roof arch at the top edge of the reference image: a long slim horizontal beam, about "
        "fourteen times longer than it is tall, straight, with a gently rounded front face. Silver-white armor plates on the front, "
        "the dark charcoal core visible in the gaps, the thin cyan light strip running along its lower edge. Both ends are cut flat."
    ) + ASSET, '1536x1024'),
    # 2026-12-09 선우 "바꿔 줘": 뒷벽·지붕·옆판·바닥도 같은 결로. 벽판 하나를 뒷벽과 지붕에 같이 쓴다.
    'wall': (COMMON + (
        "Design one interior wall panel for the inside of this cockpit: a flat upright rectangular armored panel, width 7 to height 8, "
        "about one twentieth as thick as it is wide. Dark charcoal steel base with a few large clean silver-white armor plates, crisp "
        "panel lines, a few bolts, one or two small vent grilles, and three or four small cyan indicator lights, all on the front face. "
        "Calm and clean, not busy. The front face is the detailed one."
    ) + ASSET, '1024x1024'),
    'side': (COMMON + (
        "Design one low interior side panel for this cockpit, the kind that runs along the floor at the left and right of a standing "
        "pilot: a flat upright rectangular armored panel, about two and a third times longer than it is tall, about one fifteenth as "
        "thick as it is tall. Dark charcoal steel with a silver-white armored trim along its top edge, a thin cyan light line under that "
        "trim, crisp panel lines, a few bolts and one long low vent grille, all on the front face. Calm and clean, not busy."
    ) + ASSET, '1536x1024'),
    'floor': (COMMON + (
        "Design the floor plate that the standing pilot of this cockpit stands on: a flat rectangular plate, about as long as it is "
        "wide and about one thirtieth as thick, lying flat. Dark charcoal steel diamond-plate tread in the middle, a silver-white "
        "armored border frame with a few bolts, and two short cyan guide light strips set into the top of the border along one edge. "
        "Seen at an angle from above. Calm and clean, not busy."
    ) + ASSET, '1536x1024'),
}


def concept(name):
    prompt, size = PARTS[name]
    ref = CONCEPT / 'cockpit-C.png'
    files = [('image[]', (ref.name, ref.read_bytes(), 'image/png'))]
    started = time.time()
    r = requests.post('https://api.openai.com/v1/images/edits', headers={'Authorization': 'Bearer ' + os.environ['OPENAI_API_KEY']},
                      files=files, data={'model': IMAGE_MODEL, 'prompt': prompt, 'size': size, 'quality': 'high'}, timeout=600)
    if r.status_code != 200:
        return f'{name} HTTP {r.status_code} {r.text[:400]}'
    out = CONCEPT / f'part-{name}.png'
    out.write_bytes(base64.b64decode(r.json()['data'][0]['b64_json']))
    (CONCEPT / f'prompt-part-{name}.txt').write_text(prompt, encoding='utf-8')
    return f'{name} {out.name} {out.stat().st_size // 1024} KB {time.time() - started:.0f}s'


# ── Meshy (포 스크립트와 같은 방식) ──

def meshy_key():
    key = os.environ.get('MESHY_API_KEY', '')
    if not key:
        raise SystemExit('MESHY_API_KEY not available')
    return key


def api(method, path, payload=None):
    key = meshy_key()
    req = urllib.request.Request('https://api.meshy.ai' + path, data=None if payload is None else json.dumps(payload).encode(),
                                 method=method, headers={'Authorization': 'Bearer ' + key, 'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(req, timeout=90) as r:
            return json.load(r)
    except urllib.error.HTTPError as e:
        body = e.read().decode(errors='replace').replace(key, '[REDACTED]')[:1200]
        raise RuntimeError('HTTP %s %s' % (e.code, body)) from None


def save(path, obj):
    path.write_text(json.dumps(obj, ensure_ascii=False, indent=2).replace(meshy_key(), '[REDACTED]'), encoding='utf-8')


def download(url, target):
    if not isinstance(url, str) or not url.startswith('https://'):
        return None
    if not target.exists():
        with urllib.request.urlopen(url, timeout=300) as r, target.open('wb') as f:
            while chunk := r.read(1024 * 1024):
                f.write(chunk)
    return {'file': target.name, 'bytes': target.stat().st_size, 'sha256': hashlib.sha256(target.read_bytes()).hexdigest()}


def model(name):
    folder = ROOT / f'model-{name}'
    folder.mkdir(parents=True, exist_ok=True)
    endpoint = '/openapi/v1/image-to-3d'
    if not (folder / 'created.json').exists():
        if (folder / 'failure.json').exists():
            raise SystemExit('Existing failure in %s; inspect before retry' % folder.name)
        image = 'data:image/png;base64,' + base64.b64encode((CONCEPT / f'part-{name}.png').read_bytes()).decode()
        payload = {'image_url': image, 'should_remesh': True, 'topology': 'triangle', 'target_polycount': 30000,
                   'should_texture': True, 'enable_pbr': True, 'target_formats': ['glb', 'fbx']}
        save(folder / 'balance-before.json', api('GET', '/openapi/v1/balance'))
        save(folder / 'request.json', {k: (v[:60] + '...' if isinstance(v, str) and v.startswith('data:') else v) for k, v in payload.items()})
        try:
            save(folder / 'created.json', api('POST', endpoint, payload))
        except Exception as e:
            save(folder / 'failure.json', {'error': str(e)})
            raise
    task = json.loads((folder / 'created.json').read_text())['result']
    last = None
    for _ in range(240):
        result = api('GET', endpoint + '/' + task)
        save(folder / 'task.json', result)
        status = (result.get('status'), result.get('progress'))
        if status != last:
            print(name, status, flush=True)
            last = status
        if status[0] == 'SUCCEEDED':
            break
        if status[0] in ('FAILED', 'CANCELED', 'EXPIRED'):
            raise SystemExit('Task ended: %s %s' % (status, result.get('task_error')))
        time.sleep(5)
    else:
        raise SystemExit('Polling window ended; rerun the same stage to resume.')
    files = [download(url, folder / ('model.' + fmt)) for fmt, url in (result.get('model_urls') or {}).items() if fmt in ('glb', 'fbx')]
    files.append(download(result.get('thumbnail_url'), folder / 'thumbnail.png'))
    for i, group in enumerate(result.get('texture_urls') or []):
        for channel, url in group.items():
            files.append(download(url, folder / ('texture_%d_%s.png' % (i, channel))))
    save(folder / 'downloads.json', [f for f in files if f])
    save(folder / 'balance-after.json', api('GET', '/openapi/v1/balance'))
    return f'{name} {task} ' + ' '.join(f['file'] for f in files if f)


if __name__ == '__main__':
    p = argparse.ArgumentParser()
    p.add_argument('stage', choices=['concept', 'model', 'balance'])
    p.add_argument('names', nargs='*')
    a = p.parse_args()
    if a.stage == 'balance':
        print(json.dumps(api('GET', '/openapi/v1/balance')))
    else:
        names = a.names or list(PARTS)
        job = concept if a.stage == 'concept' else model
        with concurrent.futures.ThreadPoolExecutor(len(names)) as pool:
            for line in pool.map(job, names):
                print(line, flush=True)
