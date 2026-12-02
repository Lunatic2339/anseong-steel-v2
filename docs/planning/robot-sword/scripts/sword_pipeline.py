"""로봇의 검: 그림(concept/sword-gpt.png, OpenAI 그림 생성, 로봇 화면을 참고로 줌) -> Meshy 입체. 보스의 대검과 같은 방법.

사용: python sword_pipeline.py balance | image2
각 단계는 created.json이 있으면 새로 요청하지 않고 이어서 받는다(중복 과금 방지).
키는 환경변수 MESHY_API_KEY에서만 읽는다.
"""
from pathlib import Path
import os, json, urllib.request, urllib.error, time, argparse, hashlib

out = Path(__file__).resolve().parents[1]
key = os.environ.get('MESHY_API_KEY', '')
if not key:
    raise SystemExit('MESHY_API_KEY not available')

def api(method, path, payload=None):
    req = urllib.request.Request(
        'https://api.meshy.ai' + path,
        data=None if payload is None else json.dumps(payload).encode(),
        method=method,
        headers={'Authorization': 'Bearer ' + key, 'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(req, timeout=90) as r:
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


def run(folder_name, endpoint, payload):
    folder = out / folder_name
    folder.mkdir(parents=True, exist_ok=True)
    if not (folder / 'created.json').exists():
        if (folder / 'failure.json').exists():
            raise SystemExit('Existing failure in %s; inspect before retry' % folder_name)
        save(folder / 'balance-before.json', api('GET', '/openapi/v1/balance'))
        save(folder / 'request.json', {k: (v[:60] + '...' if isinstance(v, str) and v.startswith('data:') else v) for k, v in payload.items()})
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
    for fmt, url in (result.get('model_urls') or {}).items():
        if fmt in ('glb', 'fbx'):
            files.append(download(url, folder / ('model.' + fmt)))
    files.append(download(result.get('thumbnail_url'), folder / 'thumbnail.png'))
    for i, group in enumerate(result.get('texture_urls') or []):
        for channel, url in group.items():
            files.append(download(url, folder / ('texture_%d_%s.png' % (i, channel))))
    for k, url in (result.get('result') or {}).items():
        if isinstance(url, str) and url.startswith('https://'):
            ext = 'glb' if 'glb' in k else 'fbx' if 'fbx' in k else 'bin'
            files.append(download(url, folder / (k + '.' + ext)))
    save(folder / 'downloads.json', [f for f in files if f])
    save(folder / 'balance-after.json', api('GET', '/openapi/v1/balance'))
    print(json.dumps({'stage': folder_name, 'task': task, 'files': [f['file'] for f in files if f]}), flush=True)
    return task


p = argparse.ArgumentParser()
p.add_argument('stage', choices=['balance', 'image2'])
a = p.parse_args()

if a.stage == 'balance':
    print(json.dumps(api('GET', '/openapi/v1/balance')))
else:
    import base64
    image = 'data:image/png;base64,' + base64.b64encode((out / 'concept' / 'sword-gpt.png').read_bytes()).decode()
    run('image2', '/openapi/v1/image-to-3d', {
        'image_url': image, 'should_remesh': True, 'topology': 'triangle', 'target_polycount': 30000,
        'should_texture': True, 'enable_pbr': True, 'target_formats': ['glb', 'fbx']})
