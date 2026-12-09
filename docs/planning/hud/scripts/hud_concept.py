# 보스전 HUD 시안 그림을 OpenAI 그림 생성으로 만든다(조종석 시안 docs/planning/cockpit/scripts/cockpit_concept.py와 같은 방법).
# 키는 환경 변수 OPENAI_API_KEY 에서 읽는다. 파일에 적지 않는다.
#   python docs/planning/hud/scripts/hud_concept.py            (전부, 동시에)
#   python docs/planning/hud/scripts/hud_concept.py A C        (고른 것만)
# 결과: docs/planning/hud/concept/hud-<이름>.png, 쓴 글은 prompt-<이름>.txt
#
# 2026-12-09 선우: "시안 만들어". 기준 그림은 지금 게임의 조종석 시야(시안 C 조종석, 헤드셋처럼 놓은 임시 HUD).
# 세 시안 모두 같은 순간을 그린다: 보스가 왼쪽에서 칼을 든다(왼쪽으로 막아야 한다).
# 지켜야 하는 것(게임 코드와 기획에서 온 것)은 COMMON에 적는다: 1인 게임, 숫자 없음, 색 넷의 뜻,
# 가운데(보스)를 가리지 않음, 얼굴에 붙어 따라오는 것 없음(헤드셋), 조종석과 같은 결(은백색, 청록, 얇은 선).
import base64, concurrent.futures, os, pathlib, sys, time
import requests

HERE = pathlib.Path(__file__).resolve().parents[1] / 'concept'
MODEL = 'gpt-image-2.6-sunburst'
REFS = [HERE / 'hud-ref-now.png']

COMMON = (
    "Video game HUD concept for a VR mecha action game. The reference image is a screenshot from our game: the pilot's view from "
    "inside the cockpit of our 35 m robot, a silver-white window frame with thin cyan light strips, a low front wall and a floor plate, "
    "the giant green enemy robot ahead holding a huge slab sword, our robot's white sword arm in the lower view, a grey overcast "
    "steelworks. It still shows a placeholder HUD (a small white robot outline in a box and a thin orange bar): remove it and draw the "
    "new HUD design described below instead. Keep the cockpit, the enemy robot, the scene and the camera exactly the same.\n\n"
    "Show this one moment of the fight: the enemy is raising its sword on the LEFT side, about to strike, so the pilot must block "
    "on the left. The HUD shows:\n"
    "- Enemy health: about 70 percent left, with one small notch at 40 percent where the second act begins, and right under it a "
    "thin gauge of the enemy's balance, about half full.\n"
    "- Our robot's state: a small simple line outline of our robot seen from behind (head, body, two arms, two legs, a shield on the "
    "left arm, a sword in the right hand). The line color shows damage; now everything is fine, so the lines are white.\n"
    "- A clear red warning that the attack comes from the left.\n"
    "- A small indicator that the quick backward dash is ready to use.\n"
    "- One subtitle line from the commander near the bottom, drawn only as a short dark strip with soft blurred placeholder marks, "
    "no readable letters.\n\n"
    "Rules: colors have fixed meanings: red = block now or danger, yellow = step aside, green = opening to attack, white = status. "
    "No numbers and no readable text or letters anywhere. Keep the middle of the view clear so nothing covers the enemy robot. "
    "Nothing is stuck to the pilot's face: every element sits at a fixed place in the cockpit or in the world. "
    "The style matches the cockpit: few elements, thin clean lines, white and cyan with red only for the warning, calm and "
    "restrained, not flashy sci-fi, no clutter, no glow haze.\n\n"
)
STYLE = "\n\nRealistic 3D game screenshot, same lighting as the reference."
DESIGNS = {
    # 유리에 투영: 모든 것이 앞 유리 가장자리에 붙은 얇은 빛 선
    'A': COMMON + (
        "Design A, projected on the glass: every element is drawn as thin light lines on the front glass itself and hugs the edges "
        "of the glass. The enemy health is a long thin line along the top edge of the glass just under the roof arch, the balance "
        "gauge a thinner line under it. Our robot's outline is small in the lower left corner of the glass. The left-side warning is "
        "the left edge of the glass lighting up red along the left window post. The dash indicator is three small ticks in the lower "
        "right corner of the glass. The subtitle strip sits just above the bottom edge of the glass."
    ) + STYLE,
    # 조종석에 붙임: 표시가 조종석 부품 자체에 들어 있다
    'B': COMMON + (
        "Design B, built into the cockpit itself: the HUD lives on the cockpit's own parts instead of floating in the air. The enemy "
        "health is a light strip running along the top beam (roof arch) of the window, with the balance gauge as a thinner strip "
        "under it. The left-side warning turns the cyan light strip of the LEFT window post red and bright. Our robot's outline is a "
        "small hologram standing on a slim projector on top of the low front wall, at the lower left. The dash indicator is a short "
        "row of small lights along the top of the low front wall, at the lower right. The subtitle strip is a slim display set into "
        "the low front wall in the middle."
    ) + STYLE,
    # 보스에 붙임: 보스 쪽 표시는 세상에, 내 쪽 표시는 조종석에
    'C': COMMON + (
        "Design C, anchored on the enemy: the enemy health is a short bar floating just above the enemy robot's head in the world, "
        "with the balance gauge as a thin arc under it. The left-side warning is a red arc hugging the left side of the enemy robot's "
        "body, where the sword will come from. Our robot's outline is small and fixed in the lower left of the window, the dash "
        "indicator small in the lower right of the window, and the subtitle strip near the bottom of the window."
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
    out = HERE / f'hud-{name}.png'
    out.write_bytes(base64.b64decode(r.json()['data'][0]['b64_json']))
    (HERE / f'prompt-{name}.txt').write_text(DESIGNS[name], encoding='utf-8')
    return f'{name} {out.name} {out.stat().st_size // 1024} KB {time.time() - started:.0f}s'


if __name__ == '__main__':
    names = sys.argv[1:] or list(DESIGNS)
    with concurrent.futures.ThreadPoolExecutor(len(names)) as pool:
        for line in pool.map(make, names):
            print(line, flush=True)
