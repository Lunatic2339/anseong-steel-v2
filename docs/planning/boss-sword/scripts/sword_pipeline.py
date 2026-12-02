"""보스의 대검: Meshy 모델 -> 텍스처. 보스 모델(짙은 군용 녹색 장갑, 위장 무늬, 흰 표식, 녹색 빛)과 어울리게.

사용: python sword_pipeline.py balance | preview | refine
각 단계는 created.json이 있으면 새로 요청하지 않고 이어서 받는다(중복 과금 방지).
키는 환경변수 MESHY_API_KEY에서만 읽는다.
"""
from pathlib import Path
import os, json, urllib.request, urllib.error, time, argparse, hashlib

out = Path(__file__).resolve().parents[1]
key = os.environ.get('MESHY_API_KEY', '')
if not key:
    raise SystemExit('MESHY_API_KEY not available')

MODEL_PROMPT = (
    'A single colossal greatsword weapon for a giant military combat robot, isolated object, perfectly straight, '
    'lying flat, viewed from the side. Very long, very wide, thick slab-like single-edged blade like an industrial '
    'cleaver, squared-off angled tip, heavy reinforced spine made of bolted armor plates with rivets and '
    'mechanical hinges, a narrow recessed channel running along the full cutting edge. Short blocky rectangular '
    'crossguard built like armored machinery, long thick two-handed cylindrical grip with ribbed segments, heavy '
    'square pommel. Hard-surface mecha design, military hardware, realistic, no ornament, no fantasy runes, '
    'no hand, no character, no base, no environment.'
)
# 첫 설명은 가늘고 평범한 짧은 칼이 나왔다(preview). 폭이 넓은 쇳덩이 판을 강조한 둘째 설명(preview2).
MODEL_PROMPT2 = (
    'Oversized buster sword for a giant mecha, isolated single object, perfectly straight, side view. '
    'The blade is an enormous flat rectangular slab of thick steel, extremely wide, blade width about one '
    'quarter of the blade length, uniform width from guard to tip, blunt diagonal chisel tip, one straight '
    'cutting edge and one thick flat back. Along the back runs a bulky armored housing of bolted military '
    'armor plates, vents, pistons and cables, like tank armor. A thin straight groove runs along the whole '
    'cutting edge. Small boxy mechanical crossguard, short thick two-handed grip, block pommel. '
    'Massive, heavy, brutal industrial military hard-surface design, realistic, not fantasy, not thin, '
    'no hand, no character, no base.'
)
TEXTURE_PROMPT = (
    'Photoreal military mecha weapon. Spine armor plates and crossguard in olive drab military green paint with '
    'chipped edges, one panel in green digital camouflage, small white stencil markings and warning hazard '
    'stripes. Blade flat in dark gunmetal steel with scratches and soot. Bright neon green emissive glowing line '
    'in the channel along the cutting edge. Grip in black rubber. No painted shadows or background.'
)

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
p.add_argument('stage', choices=['balance', 'preview', 'preview2', 'refine', 'refine2', 'image', 'retexture', 'image2'])
a = p.parse_args()

if a.stage == 'balance':
    print(json.dumps(api('GET', '/openapi/v1/balance')))
elif a.stage == 'preview':
    run('preview', '/openapi/v2/text-to-3d', {
        'mode': 'preview', 'prompt': MODEL_PROMPT, 'ai_model': 'meshy-7.1', 'should_remesh': True,
        'topology': 'triangle', 'target_polycount': 20000, 'target_formats': ['glb', 'fbx']})
elif a.stage == 'image':
    # 글로 설명한 것(preview, preview2)은 모양이 안 나왔다: 가는 짧은 칼, 둘로 갈라진 날.
    # 옆에서 본 윤곽 그림(concept/sword-side.png)을 주고 그 모양대로 입체를 만들게 한다. 질감은 글로 이끈다.
    import base64
    image = 'data:image/png;base64,' + base64.b64encode((out / 'concept' / 'sword-side.png').read_bytes()).decode()
    run('image', '/openapi/v1/image-to-3d', {
        'image_url': image, 'should_remesh': True, 'topology': 'triangle', 'target_polycount': 20000,
        'should_texture': True, 'enable_pbr': True, 'texture_prompt': TEXTURE_PROMPT[:590],
        'target_formats': ['glb', 'fbx']})
elif a.stage == 'retexture':
    # 그림에서 온 질감은 평평한 색칠이다. 모양은 두고 질감만 실사에 가깝게 다시 입힌다.
    run('retexture', '/openapi/v1/retexture', {
        'input_task_id': task_id('image'), 'enable_original_uv': True, 'enable_pbr': True,
        'text_style_prompt': (
            'Photoreal heavy military mecha greatsword. Olive drab green painted armor plates on the spine and '
            'guard, chipped paint, bare metal edges, rust streaks, grime, bolts, white stencil markings, yellow '
            'black hazard stripes. Dark gunmetal steel blade with deep scratches, scorch marks and worn edge. '
            'Bright neon green glowing energy line along the cutting edge. Black rubber grip.'),
        'target_formats': ['glb', 'fbx']})
elif a.stage == 'image2':
    # 내가 그린 윤곽 그림 대신 ChatGPT(gpt-image)로 만든 그림을 쓴다(선우 2026-12-02). 보스 사진을 참고로 주고 만든 것: concept/sword-gpt.png, 설명은 concept/prompt.txt.
    import base64
    image = 'data:image/png;base64,' + base64.b64encode((out / 'concept' / 'sword-gpt.png').read_bytes()).decode()
    run('image2', '/openapi/v1/image-to-3d', {
        'image_url': image, 'should_remesh': True, 'topology': 'triangle', 'target_polycount': 30000,
        'should_texture': True, 'enable_pbr': True, 'target_formats': ['glb', 'fbx']})
elif a.stage == 'preview2':
    run('preview2', '/openapi/v2/text-to-3d', {
        'mode': 'preview', 'prompt': MODEL_PROMPT2, 'ai_model': 'meshy-7.1', 'should_remesh': True,
        'topology': 'triangle', 'target_polycount': 20000, 'target_formats': ['glb', 'fbx']})
else:
    run(a.stage, '/openapi/v2/text-to-3d', {
        'mode': 'refine', 'preview_task_id': task_id('preview2' if a.stage == 'refine2' else 'preview'), 'enable_pbr': True,
        'texture_resolution': '2k', 'texture_prompt': TEXTURE_PROMPT, 'target_formats': ['glb', 'fbx']})
