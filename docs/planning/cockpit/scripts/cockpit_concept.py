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

# 2026-12-09 선우: "C 괜찮다", "살짝 퍼시픽 림 조종실을 참고할 수 있나". C 그림을 기준으로 넣고, 영화 이름은 쓰지 않고 그 조종실의 특징만 풀어 쓴다:
# 서서 타는 사람의 등 장치에서 어깨를 넘어 팔뚝으로 이어지는 관절 팔과 줄(우리 포스피드백 장치와 같은 구조), 발을 물리는 발판,
# 드러난 유압과 줄 묶음, 호박색 작업등, 유리에 비치는 얇은 표시.
C_REFS = [HERE / 'cockpit-C.png', HERE.parents[1] / 'robot-sword' / 'concept' / 'robot-ref.png']
C_COMMON = (
    "Video game concept art for a VR mecha action game. The first reference image is our chosen cockpit design, seen from the pilot's "
    "eyes inside the head of our 35 meter tall robot: one large piece of thick curved glass held by two slim armored posts at the far "
    "left and right edges and a thin roof arch, a low compact console, our robot's white shield arm and white sword arm outside the "
    "glass below, and the giant green enemy robot ahead on a grey overcast steelworks road. The second reference image shows our robot.\n\n"
    "Keep that layout: the wide clear curved glass, the two slim posts only at the edges, no pillar in the middle, the low console, "
    "the open view down to our robot's arms and the enemy's feet. Turn it into the cramped, heavy pilot pod of a giant fighting robot "
    "that the pilot drives with their own body: the pilot stands, and a rig on the pilot's back connects to both forearms through "
    "jointed mechanical arms and steel cables running over the shoulders, so the robot's arms copy the pilot's arms.\n\n"
)
C_STYLE = (
    "\n\nRealistic 3D game render. Dark charcoal steel and silver-white armor matching our robot, warm amber work lamps inside the pod "
    "mixed with the cool grey daylight from outside, small cyan indicator lights. Heavy, mechanical, industrial, worn. No text, no logos."
)
DESIGNS.update({
    # 1인칭, 살짝: 기둥과 지붕 둘레에만 기계, 유리에 얇은 표시
    'C-pod1': C_COMMON + (
        "Same first-person view as the first reference image. Add a little: along the two posts and the roof arch, dense exposed "
        "machinery packed tightly around the glass edges (hydraulic pistons, bundled cables, steel brackets, small amber work lamps). "
        "A few thin amber outline graphics are projected onto the glass itself: a corner bracket around the enemy robot and a thin "
        "tick scale along the bottom of the glass, nothing floating in the air. At the very bottom edge of the view, the rim of a round "
        "steel motion platform under the pilot's feet."
    ) + C_STYLE,
    # 1인칭, 조금 더: 등 장치의 관절 팔이 시야 양끝으로 들어온다
    'C-pod2': C_COMMON + (
        "Same first-person view as the first reference image, with more of the pilot pod visible. At the far lower left and lower right "
        "edges of the view, the pilot's own forearms in dark armored gauntlets are raised in a guard stance, each gauntlet clamped to a "
        "jointed steel arm with cables that comes from behind the pilot. Dense machinery, hydraulic pistons and amber work lamps line the "
        "posts and the roof arch. Thin amber and cyan outline graphics are projected onto the glass (a bracket around the enemy, a short "
        "tick scale), and two small low status panels are fixed to the console at the sides, nothing floating in front of the face."
    ) + C_STYLE,
    # 안쪽 전경: 조종사 뒤 왼쪽에서 본 조종실 전체
    'C-inside': C_COMMON + (
        "This time show the whole pilot pod from inside, from behind and to the left of the pilot, wide angle. A single pilot in a dark "
        "armored suit, seen from behind, stands on a round steel motion platform with both boots locked into foot cradles, arms raised "
        "in a guard stance. On the pilot's back a spine-like column of steel segments, from which two jointed mechanical arms with "
        "steel cables run over the shoulders and clamp onto the pilot's forearms. In front of the pilot: the big curved glass with the "
        "two slim posts and the roof arch, the low console at knee height, and outside the glass our robot's giant white shield arm and "
        "sword arm and the green enemy robot in the steelworks. The pod is compact, about 3 m wide: heavy steel walls with hydraulics, "
        "cable bundles, amber work lamps and small cyan indicator lights."
    ) + C_STYLE,
})
REFS_BY_NAME = {name: C_REFS for name in ('C-pod1', 'C-pod2', 'C-inside')}


def make(name):
    key = os.environ['OPENAI_API_KEY']
    files = [('image[]', (p.name, p.read_bytes(), 'image/png')) for p in REFS_BY_NAME.get(name, REFS) if p.exists()]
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
