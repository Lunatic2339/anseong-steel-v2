# P1 조종석 시안 그림을 OpenAI 그림 생성으로 만든다(포·대검 시안 때와 같은 방법).
# 키는 환경 변수 OPENAI_API_KEY 에서 읽는다. 파일에 적지 않는다.
#   python docs/planning/cockpit/scripts/cockpit_concept.py            (전부, 동시에)
#   python docs/planning/cockpit/scripts/cockpit_concept.py A C        (고른 것만)
# 결과: docs/planning/cockpit/concept/cockpit-<이름>.png, 쓴 글은 prompt-<이름>.txt
#
# 기준 그림 둘: 지금 게임의 조종석 시야(12-05 맵 위, 임시 상자 틀)와 우리 로봇의 모습.
# 시안마다 지켜야 하는 것(게임 코드와 기획에서 온 조건)은 COMMON에 적는다:
#   서서 타는 조종석(눈 1.6m, 앉는 자리 없음), 앞 아래가 트여서 자기 팔과 보스의 발이 보인다,
#   가운데 기둥 없음, 계기판은 낮게, 손잡이 없음(두 팔은 사람 팔을 따라 움직인다), 얼굴 앞에 뜨는 화면 없음,
#   SF식 장식보다 쇠와 무게(선우: 육중함이 중심, SF 연출은 싫다).
import base64, concurrent.futures, os, pathlib, sys, time
import requests

HERE = pathlib.Path(__file__).resolve().parents[1] / 'concept'
MODEL = 'gpt-image-2.6-sunburst'
REFS = [HERE / 'cockpit-ref-now.png', HERE.parents[1] / 'robot-sword' / 'concept' / 'robot-ref.png']

COMMON = (
    "Video game concept art for a VR mecha action game. The first reference image is a screenshot from our game: the view from the "
    "pilot's eyes inside the head of our 35 meter tall robot, with a temporary grey box frame as the cockpit. Ahead stands the enemy, "
    "a giant olive green robot holding a huge slab sword, on a grey overcast steelworks road. Below the view you can see the top of "
    "our own robot's giant arms: a big white shield on the left arm and a white sword held in the right hand. The second reference "
    "image shows our robot: dark charcoal and silver-white armor with thin cyan light strips.\n\n"
    "Replace the temporary box frame with a finished cockpit design, seen from exactly the same first-person view: the pilot's eyes "
    "at 1.6 m, looking forward and slightly up at the enemy, wide field of view. Keep the enemy robot, our robot's shield and sword, "
    "and the steelworks scene in the same places.\n\n"
    "Rules for the cockpit: the pilot STANDS on a floor plate, there is no seat. The pilot's own arms drive the robot's arms, so "
    "there are no joysticks, yokes or levers in front of the pilot, and the space in front of the chest is empty. The window reaches "
    "low in front and below, so the enemy's feet and our robot's arms below stay clearly visible. No pillar or bar in the middle of "
    "the view; the frame stays at the edges. The instrument console is low and compact, well below the line of sight. No floating "
    "holographic screens in front of the face.\n\n"
)
STYLE = (
    "\n\nRealistic 3D game render, consistent with the screenshot's lighting. The cockpit matches our robot: dark charcoal steel and "
    "silver-white armor parts, only small cyan indicator lights. Heavy, solid, mechanical and industrial: thick steel, bolts, worn "
    "edges, real machinery. Not flashy sci-fi, no glowing ornaments, no text."
)
DESIGNS = {
    # 제철소 크레인 운전실: 아래를 내려다보는 넓은 창, 굵은 쇠 갈비
    'A': COMMON + (
        "Design A, steel mill crane cab: the cockpit is built like the operator cab of a heavy overhead crane in a steelworks. "
        "Thick riveted steel ribs frame a few large flat armored glass panes; the front panes slope outward at the bottom so the pilot "
        "looks down through them. A steel grating floor plate, a low slanted steel console with chunky physical switches, analog gauges "
        "and a few cyan status lamps. Heavy steel corner posts at the far left and right edges, a thick roof beam at the top edge of the "
        "view. Slight soot and wear on the steel."
    ) + STYLE,
    # 장갑 투구: 둘러싼 장갑 속에 가로로 넓은 창 띠
    'B': COMMON + (
        "Design B, armored helmet: the cockpit is the inside of the robot's thick armored head. Heavy curved armor plates wrap around "
        "the pilot, with one wide panoramic window band that curves around from left to right and dips low in the front center so the "
        "arms below stay visible. Massive hinged blast shutters are folded open above and to the sides of the window band, showing "
        "their thickness. Thick armor edges with bolts and hydraulic shutter actuators frame the window band. A narrow low console "
        "follows the curve of the lower window edge. Dim interior, the daylight comes through the window band."
    ) + STYLE,
    # 열린 틀: 얇은 기둥과 큰 유리, 가장 넓은 시야
    'C': COMMON + (
        "Design C, open canopy: the cockpit is a light but strong armored canopy with the widest possible view. One large single piece "
        "of thick curved glass wraps the front, the sides and down below the pilot's knees, held only by two slim silver-white armored "
        "posts at the far left and right edges and a thin roof arch at the top edge of the view. Under the pilot a steel floor plate "
        "with a low compact console at knee height, angled up. Thin cyan light lines along the posts. Our robot's own head armor and "
        "shoulder plates are visible just outside the glass at the lower left and right."
    ) + STYLE,
}


def make(name):
    key = os.environ['OPENAI_API_KEY']
    files = [('image[]', (p.name, p.read_bytes(), 'image/png')) for p in REFS if p.exists()]
    data = {'model': MODEL, 'prompt': DESIGNS[name], 'size': '1536x1024', 'quality': 'high'}
    started = time.time()
    r = requests.post('https://api.openai.com/v1/images/edits', headers={'Authorization': 'Bearer ' + key}, files=files, data=data, timeout=600)
    if r.status_code != 200:
        return f'{name} HTTP {r.status_code} {r.text[:400]}'
    out = HERE / f'cockpit-{name}.png'
    out.write_bytes(base64.b64decode(r.json()['data'][0]['b64_json']))
    (HERE / f'prompt-{name}.txt').write_text(DESIGNS[name], encoding='utf-8')
    return f'{name} {out.name} {out.stat().st_size // 1024} KB {time.time() - started:.0f}s'


if __name__ == '__main__':
    names = sys.argv[1:] or list(DESIGNS)
    with concurrent.futures.ThreadPoolExecutor(len(names)) as pool:
        for line in pool.map(make, names):
            print(line, flush=True)
