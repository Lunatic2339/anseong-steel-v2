# 보스의 왼팔 포 시안 그림을 OpenAI 그림 생성으로 만든다(대검 때와 같은 방법).
# 키는 환경 변수 OPENAI_API_KEY 에서 읽는다. 파일에 적지 않는다.
#   python docs/planning/boss-cannon/scripts/cannon_concept.py            (전부)
#   python docs/planning/boss-cannon/scripts/cannon_concept.py A C        (고른 것만)
# 결과: docs/planning/boss-cannon/concept/cannon-<이름>.png
#
# 2026-12-04: 처음 쓴 설명 글("cannon", "railgun", "ammunition" 같은 말이 들어감)은 OpenAI의 안전 검사에서 거절됐다.
# 선우의 허락을 받아, 게임 속 거대 로봇의 소품이라는 맥락을 앞에 적고 모양을 부품 이름으로 풀어 쓴 글로 바꿨다.
import base64, os, pathlib, sys, time
import requests

HERE = pathlib.Path(__file__).resolve().parents[1] / 'concept'
MODEL = 'gpt-image-2.6-sunburst'
REFS = [HERE / 'boss-ref-arm.png', HERE.parents[1] / 'boss-sword' / 'concept' / 'boss-ref.png']

COMMON = (
    "Video game concept art: a prop for a giant robot boss character in a mecha action game. Design a huge fictional arm attachment "
    "for the giant green robot shown in the reference images: a heavy industrial accelerator unit that bolts under the robot's left "
    "forearm. Match the robot's design language exactly: olive and dark green armor plating with chipped paint, dark gunmetal "
    "mechanical parts, a small panel of green digital camouflage, white stencil markings, and the same neon green glowing lights.\n\n"
    "Show ONLY the unit: no robot, no arm, no hand. Strict flat orthographic side view, the long axis perfectly horizontal and straight, "
    "front end pointing left, rear end on the right, the whole unit inside the frame with margin, centered on a plain pure white "
    "background, no shadow, no text. Along the top side there is a flat mounting rail with two heavy clamp brackets where it bolts "
    "to the forearm.\n\n"
)
STYLE = (
    "\n\nHard-surface 3D game asset concept render, studio lighting, weathered metal with scratches, soot and worn edges. "
    "Heavy, brutal, industrial, like steelworks machinery. Not a toy, not sleek, no ornament."
)
DESIGNS = {
    # 레일형: 두 가닥 레일
    'A': COMMON + (
        "Shape: two long parallel flat rails, one above the other, form an open slot that takes up about three fifths of the total "
        "length. The rails are braced by evenly spaced thick C-shaped steel yokes. Thin neon green glow lines run inside the slot along "
        "both rails. Behind the rails sits a bulky boxy capacitor housing with cooling fins, armored cable conduits and a heavy end "
        "block. Total length about five times its height."
    ) + STYLE,
    # 굵은 관 하나
    'B': COMMON + (
        "Shape: one very thick, short round steel tube with a massive slotted collar at the front end, a thick sleeve with two hydraulic "
        "cylinders running alongside it, and a big boxy housing at the rear with an armored drum-shaped tank hanging under it. "
        "A few small neon green status lights on the rear housing. Total length about four times its height."
    ) + STYLE,
    # 섞은 것: 굵은 관을 레일이 위아래로 감쌈
    'C': COMMON + (
        "Shape: a thick round steel tube core visible between an upper and a lower armored rail beam. Five ring-shaped coil segments "
        "are spaced along the tube and glow neon green. A heavy square slotted collar at the front end. At the rear a bulky capacitor "
        "housing with cooling fins and armored cable conduits. Total length about four and a half times its height."
    ) + STYLE,
    # 붙인 모습: 크기와 자리를 보기 위한 것
    'mounted': (
        "Video game concept art for a mecha action game. The giant green robot boss from the reference images, same design, colors and "
        "markings, standing in a three-quarter front view on a grey overcast steelworks yard. It holds its huge slab-like greatsword in "
        "its right hand. Under its LEFT forearm a huge industrial accelerator unit is bolted: a thick round steel tube between an upper "
        "and a lower armored rail beam, ring-shaped coil segments glowing neon green along the tube, a heavy square slotted collar at "
        "the front, and a bulky capacitor housing near the elbow. The unit is about as long as the robot's arm, its front end reaches "
        "past the left hand, and it matches the robot's olive green armor, gunmetal parts and white stencil markings. The left arm is "
        "raised and pointed forward. 3D game render, heavy, industrial. No text."
    ),
    # 붙인 모습(작게): 2026-12-04 선우 "너무 거대하다". 팔뚝 길이, 팔뚝보다 가늘게.
    'mounted-small': (
        "Video game concept art for a mecha action game. The giant green robot boss from the reference images, same design, colors and "
        "markings, standing in a three-quarter front view on a grey overcast steelworks yard. It holds its huge slab-like greatsword in "
        "its right hand. Tucked tightly under its LEFT forearm is a compact industrial accelerator unit: a round steel tube between a "
        "thin upper and a thin lower armored rail, five small ring-shaped coil segments glowing neon green along the tube, a square "
        "slotted collar at the front. The unit is slim and compact: only as long as the forearm from elbow to knuckles, clearly thinner "
        "than the forearm itself, its front end reaching just past the fist. It sits flush against the underside of the forearm armor "
        "and matches the robot's olive green armor, gunmetal parts and white stencil markings. The robot's silhouette stays the same; "
        "the unit does not dominate it. The left arm is raised and pointed forward. 3D game render, heavy, industrial. No text."
    ),
}


def make(name):
    key = os.environ['OPENAI_API_KEY']
    files = [('image[]', (p.name, p.read_bytes(), 'image/png')) for p in REFS if p.exists()]
    data = {'model': MODEL, 'prompt': DESIGNS[name], 'size': '1536x1024', 'quality': 'medium' if name.startswith('mounted') else 'high'}
    started = time.time()
    r = requests.post('https://api.openai.com/v1/images/edits', headers={'Authorization': 'Bearer ' + key}, files=files, data=data, timeout=600)
    if r.status_code != 200:
        print(name, 'HTTP', r.status_code, r.text[:400])
        return False
    out = HERE / f'cannon-{name}.png'
    out.write_bytes(base64.b64decode(r.json()['data'][0]['b64_json']))
    (HERE / f'prompt-{name}.txt').write_text(DESIGNS[name], encoding='utf-8')
    print(name, out.name, out.stat().st_size // 1024, 'KB', f'{time.time() - started:.0f}s')
    return True


if __name__ == '__main__':
    for n in (sys.argv[1:] or list(DESIGNS)):
        make(n)
