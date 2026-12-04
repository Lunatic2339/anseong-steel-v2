# Cascadeur를 스크립트로 쓰는 법

2026-12-01. 이 PC의 Cascadeur 2026.2.3에서 실제로 돌려 본 것을 앞에 적고, 조사만 한 것은 뒤에 따로 적는다. 동작을 새로 만들지 않고 **이미 있는 동작(Mixamo FBX)을 불러와 일부만 고칠 때** 쓰는 길이다.

자세한 조사 기록은 같은 폴더에 있다.

- [설치본과-예전기록-조사.md](설치본과-예전기록-조사.md): 설치 폴더의 API, 11월에 실제로 동작한 코드 조각, 실패 기록
- [공식문서-조사.md](공식문서-조사.md): 공식 도움말의 API 구조, 가져오기와 내보내기, 고치는 도구들, 요금제

## 1. 가장 빠른 길: 창 없이 스크립트 하나 돌리기

```bash
bash Tools/cascadeur/run.sh <스크립트.py> KEY=VALUE ...
```

- 안에서 하는 일은 `cascadeur.exe --run-python-code "<코드>"`다. Cascadeur가 뜨지 않고 스크립트만 돌린 뒤 스스로 꺼진다. 2026-12-01에 확인했다(공식 문서에는 없는 옵션이다).
- 스크립트 안에서 `scene`(빈 새 장면)과 `csc`를 바로 쓴다. 앱은 `csc.app.get_application()`으로 얻는다. `KEY=VALUE`는 `ARGS`라는 dict로 들어온다.
- 동작 하나를 불러와 리그를 올리고 고쳐서 내보내는 데 6~10초 걸린다.
- 스크립트가 예외로 죽어도 종료 코드는 0이다. 성공 여부는 스크립트가 쓰는 보고 파일(JSON)과 "Export scene: animation exported from 0 to N" 줄로 확인한다.
- `--run-script scripts.mcp.start_server`처럼 설치 폴더의 명령 모듈을 돌리는 옵션도 있는데, 이것도 돌리고 바로 꺼진다(창을 띄워 두는 용도가 아니다).

## 2. 다른 길: 켜져 있는 Cascadeur에 보내기

화면을 보면서 해야 하거나(물리 보정, AI 보간 같은 화면 기능), 사람이 열어 둔 장면을 고쳐야 할 때.

1. Cascadeur를 켜고 메뉴 `Scripts → MCP → Start script server`를 누른다(자동으로 켜지지 않는다).
2. `curl -s -m 5 http://127.0.0.1:8765/health`로 확인한다.
3. `POST http://127.0.0.1:8765/run`에 `{"code": "..."}`를 보낸다. 코드 안에서 `scene`, `csc`, `app`을 쓴다.

30초 안에 안 끝나면 timeout 응답이 오지만 스크립트는 끝까지 돈다. 결과는 파일로 확인한다. 이 길은 11월에 두 번 쓰였고, 12월 1일에는 쓰지 않았다.

## 3. 확인된 것 (2026-12-01)

| 무엇 | 결과 |
|---|---|
| 스킨 없는 Mixamo 동작 FBX 가져오기 | 됨. 관절 65개, 30fps, 매 프레임에 키가 들어온다(145프레임에 구간 141개) |
| 가져온 동작 위에 Mixamo 리그 올리기 | 됨. 조작점(Point) 43개. 리그를 올린 뒤에도 원래 동작이 그대로다(관절 위치 차이 최대 0.5cm) |
| AutoPosing을 켠 채 리그 만들기 | 됨 |
| 조작점 한 묶음을 프레임마다 돌려 쓰기 | 됨. 뼈 길이 그대로, 묶음 밖의 관절은 0.0cm 움직임 |
| `.casc` 저장, FBX 내보내기 | 됨 |
| Unity에서 다시 불러와 보스에 입히기 | 됨. `Motions` 폴더에 넣으면 기존 설정으로 들어온다 |

실험 스크립트의 원본은 `Tools/cascadeur/`에 있다.

## 4. 기존 동작의 한 부분만 고치기

`Tools/cascadeur/rotate_chain.py`가 그 일을 한다. 조작점 한 묶음을 중심점 둘레로 같은 각도만큼 돌린다. 묶음을 통째로 돌리므로 뼈 길이와 묶음 안의 관절 각도는 원본 그대로다. 자세를 새로 짓는 것이 아니라 있는 자세를 돌려 놓는 것이라서, 손으로 지은 동작의 어색함이 들어갈 틈이 가장 작다.

```bash
M=Game/Assets/_Anseong/Art/BossMecha/Motions
bash Tools/cascadeur/run.sh Tools/cascadeur/rotate_chain.py \
  IN="$(pwd)/$M/GS_idle_5.fbx" OUT="$(pwd)/$M/GS_aim_1.fbx" REPORT="$(pwd)/Game/Logs/GS_aim_1.json" \
  PIVOT=RightArm_MainPoint \
  CHAIN=RightForeArm_MainPoint,RightForeArm_AdditionalPoint,RightHand_MainPoint,RightHand_DirectionPoint,RightHand_AdditionalPoint \
  ANGLE=20 AXIS=pitch TIP=RightHand_MainPoint FROM=12 FULL=22 UNTIL=30 OUT_BY=40
```

위 명령이 지금 게임의 "헬기를 노림"에 쓰는 `GS_aim_1`을 만든 것이다. `GS_idle_5`에서 대검을 앞으로 눕히는 순간(24프레임)의 오른팔을 20도 올렸고, 결과를 다시 재서 날이 앞을 향해 18도 위를 가리키는 것을 확인했다.

- `PIVOT`: 돌리는 중심이 되는 조작점. `CHAIN`: 같이 돌릴 조작점들.
- `AXIS=pitch`: 중심에서 `TIP`으로 가는 방향을 위로 들어 올린다(음수면 내린다). `yaw`는 세로축, `x`/`y`/`z`는 그 월드 축.
- `FROM`~`FULL` 프레임 사이에 0에서 `ANGLE`까지 부드럽게 들어간다. `UNTIL`과 `OUT_BY`를 주면 그 사이에 다시 0으로 돌아온다.
- 보고 파일의 `joints_moved_cm`에 움직인 관절과 거리가 나온다. 의도한 관절만 있는지 본다.

### 조작점 이름 (Mixamo 리그, `mixamorig:`를 뗀 것)

| 부위 | 조작점 |
|---|---|
| 골반, 허리 | `Hips_MainPoint`, `Hips_AdditionalPoint`, `Spine_MainPoint`, `Spine_AdditionalPoint`, `Spine1_MainPoint`, `Spine1_AdditionalPoint` |
| 목, 머리 | `Neck_MainPoint`, `Neck_AdditionalPoint`, `Head_MainPoint`, `Head_DirectionPoint`, `Head_AdditionalPoint` |
| 팔 (Right, Left 같음) | `RightShoulder_MainPoint`, `RightShoulder_AdditionalPoint`, `RightArm_MainPoint`(어깨 관절), `RightForeArm_MainPoint`(팔꿈치), `RightForeArm_AdditionalPoint`, `RightHand_MainPoint`(손목), `RightHand_DirectionPoint`, `RightHand_AdditionalPoint` |
| 다리 (Right, Left 같음) | `RightUpLeg_MainPoint`, `RightLeg_MainPoint`(무릎), `RightLeg_AdditionalPoint`, `RightFoot_MainPoint`, `RightFoot_Self0Point`, `RightToeBase_MainPoint`, `RightToeBase_DirectionPoint`, `RightToeBase_AdditionalPoint` |

손가락에는 조작점이 없다. 손을 돌리면 손가락은 따라온다.

- 팔 전체를 올리거나 내리기: 중심 `RightArm_MainPoint`, 묶음은 아래팔과 손의 조작점 다섯.
- 손목만 돌려 대검의 방향 바꾸기: 중심 `RightHand_MainPoint`, 묶음은 `RightHand_DirectionPoint`, `RightHand_AdditionalPoint`. 대검은 뼈대에 없고 게임에서 오른손에 붙이므로, 대검의 방향은 손의 방향이다.
- 상체 기울이기: 중심 `Hips_MainPoint`, 묶음은 허리, 목, 머리, 두 팔의 조작점 전부.

### 동작을 고르기 전에 날 방향부터 잰다

실루엣 사진으로는 대검이 앞을 보는지 뒤를 보는지 구분이 안 된다. 2026-12-01에 `GS_attack_1`을 "앞으로 내지르는 동작"으로 잘못 보고 그 위에 수정을 얹었다가, 칼끝이 반대쪽을 가리키는 결과가 나왔다. 그 뒤로는 숫자로 먼저 잰다.

```bash
bash Tools/cascadeur/run.sh Tools/cascadeur/probe_blade.py IN="<동작.fbx>" REPORT="<결과.json>"
```

프레임마다 날의 방향(`blade_xyz`), 팔의 방향(`arm_xyz`), 골반에서 본 손의 자리(`hand_rel_hips`, cm)가 나온다. 좌표는 z가 앞, y가 위다. 묶음 51개를 전부 잰 결과는 [동작-날방향-측정표.md](동작-날방향-측정표.md)에 있다. 고친 뒤에도 같은 스크립트로 다시 재서 확인한다.

## 5. 스크립트를 직접 쓸 때의 뼈대

```python
import csc, numpy as np
app = csc.app.get_application()
view = app.get_scene_manager().current_scene()
loader = app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view)
loader.import_scene(IN_FBX)                                   # 동작이 든 FBX
ds = view.domain_scene()

import rig_mode.on as rig_on, rig_mode.off as rig_off          # Mixamo 리그 올리기
rig_on.run_raw(ds, None, with_dialogs=False)
editor = app.get_tools_manager().get_tool('RiggingToolWindowTool').editor(view)
editor.set_is_create_autoposing(True)
editor.create_from_qrt_by_fileName('C:/Program Files/Cascadeur/resources/autorig_templates/Mixamo_Namespace_Template_New.qrigcasc')
rig_off.run(ds, True)

mv, bv, dv, lv = ds.model_viewer(), ds.behaviour_viewer(), ds.data_viewer(), ds.layers_viewer()
size = dv.get_animation_size()
pid = {}                                                       # 조작점 이름 → 위치 데이터
for o in mv.get_objects():
    if mv.get_object_type_name(o) == 'Point':
        pid[mv.get_object_name(o)] = bv.get_behaviour_data(bv.get_behaviour_by_name(o, 'Transform'), 'global_position')

def change(me, ue, su):
    de, le = me.data_editor(), me.layers_editor()
    for f in range(size):                                      # 쓸 프레임마다 키를 먼저 넣는다
        for layer in lv.all_layer_ids(): le.set_fixed_interpolation_or_key_if_need(layer, f, True)
    su.generate_update()
    for f in range(size):
        changed = set()
        de.set_data_value(pid['mixamorig:RightHand_MainPoint'], f, new_position); changed.add(pid['mixamorig:RightHand_MainPoint'])
        su.run_update(changed, f)                              # 빼면 변화가 0이다
assert ds.modify_update('Edit', change)                        # False면 실패다

view.save(OUT_CASC)
app.get_tools_manager().get_tool('FbxSceneLoader').get_fbx_loader(view).export_all_objects(OUT_FBX)
```

## 6. 꼭 지킬 것

- 값은 관절이 아니라 **조작점의 `global_position`**에 쓴다. 관절에 직접 쓰면 오차가 난다.
- 순서는 **키 넣기 → `generate_update()` → `set_data_value` → `run_update`**다.
- 값을 쓰기 전에 원본 값을 전부 읽어 둔다. 쓰는 동안 뒤 프레임의 값이 바뀔 수 있다.
- 단위는 cm다. Mixamo 동작은 30fps로 들어온다.
- 타임라인 길이를 바꿀 때 `set_animation_size`는 없다. 끝 구간을 넣고 `fit_animation_size_by_layers()`를 부른다.
- 확인 창을 띄우는 기능은 창 없는 실행에서 멈춘다. 리그 모드는 `with_dialogs=False`로 켠다.
- 이용권은 Monthly Pro이고 **2026-12-10에 끝난다**. FBX 내보내기는 유료 기능이다.
- 고친 동작은 반드시 게임에서 연속 사진으로 확인한다(`CaptureBossAct1OnMap -motionStrips`, P1 눈부터).

## 7. 2026-12-05에 더 확인한 것 (전부 창 없이, 이 PC의 2026.2.3에서)

선우가 "네가 쓸 수 있게 공부하고 문서로 남겨라"고 해서 기능별로 실제로 돌려 본 것이다. 실험 스크립트는 `Tools/cascadeur/lab_*.py`, 설치본이 내놓는 기능을 통째로 뽑는 것은 `probe_api.py`.

| 무엇 | 결과 | 어떻게 |
|---|---|---|
| 메뉴 명령(`call_action`)이 창 없이 먹는가 | **먹는다.** 창 없는 실행에서도 그 자리에서 실행되고 값이 바뀐다 | `app.get_action_manager().call_action('View.FixFoot')`. 먼저 조작점과 타임라인 구간을 골라 둔다(명령은 인자가 없고 고른 것에 작용한다) |
| 매 프레임 키를 핵심 키로 줄이기 | **된다.** 39프레임 13트랙의 키 507개가 78개(트랙마다 6개)로 줄고 관절은 0.0cm 움직임 | `View.AutoInterpolation_Keys`(0.05초). 이어서 `View.AutoInterpolation_Interpolations`를 불러도 구간은 FIXED로 남았다 |
| 두 자세 사이를 AI로 채우기(Inbetweening) | **된다. 가장 쓸모 있다.** 17프레임을 지우고 8초 안에 채운다. 손의 프레임별 이동이 5~13cm로 고르게 이어진다 | 8절 |
| 동작 둘을 한 파일로 잇기 | **된다.** 가로 베기 끝에서 대검이 그대로 올라가 쓸어 베기로 넘어간다(서 있는 자세로 돌아가지 않는다) | 9절, `Tools/cascadeur/join_clips.py` |
| 발 미끄러짐 정리(Fulcrum Motion Cleaning) | 명령은 먹는다(발목이 2~3cm 움직임). **그러나 발을 땅에 붙이는 데는 쓸모가 없다**: 발바닥이 다 붙어 있는 시간이 11% 그대로였다. 디딘 발이 미끄러지는 것만 고치고, 발을 떼는 것은 그대로 둔다 | `View.FixFoot`. 발을 붙이는 것은 게임의 발 고정(`BossFootLock`)이 한다 |
| 자세 잠금 풀기(AutoUnlock) | 먹는다. 골반 0.4cm, 다리 2.8cm쯤 달라진다(AutoPosing이 만든 근사 자세로 바뀜) | `AutoPosingTool.AutoUnlock` |
| 손 하나만 옮기고 몸이 따라오게(AutoPosing) | **안 됐다.** 잠금을 풀고 오른손을 50cm 옮긴 뒤 `AutoPosingTool.Update`를 불러도 팔만 따라오고 허리와 어깨는 그대로다 | 화면에서 손으로 끌 때만 도는 것으로 보인다 |
| AutoPosingTool.add / update를 세션으로 직접 부르기 | **프로그램이 죽는다**(Segmentation fault) | 쓰지 않는다 |
| 물리 보정(AutoPhysics) | 명령은 오류 없이 돌지만 **아무것도 바뀌지 않는다** | `AutoPhysicsTool.Switch Auto Physics`, `.Snap to Auto Physics`. 계산이 화면과 같이 돌아야 하는 것으로 보인다. 창 없는 실행에서는 못 쓴다 |
| 글로 방향 주기(`description_for_ai_interpolation`) | 넣어도 결과가 한 글자도 안 달라졌다 | 화면의 AI description, Style 메뉴로만 먹는 것으로 보인다 |
| Meshy 리그(Mixamo 뼈대 28개)에 리그 틀 올리기 | 된다. 조작점 43개. `rotate_chain.py`가 그대로 돈다 | `MS_thrust`의 손목을 95도 돌려 대검을 앞으로 눕혔다 |

### 꼭 알아 둘 함정

- `modify_update`의 콜백은 `(모델 편집기, 갱신 편집기, 장면 갱신기)`를 받는다. `generate_update()`와 `run_update()`는 **셋째 것**에 있다. 둘째 것에 부르면 오류가 로그에만 찍히고 `modify_update`는 False를 돌려준다.
- `View.Inbetweening_RunMotionGeneration`은 AI 보간을 돌리는 명령이 **아니다**. 다른 기능(Motion Generation)이다. AI로 채운 구간에 부르면 거의 멈춘 동작으로 덮어써서 끝 키에서 50cm씩 튄다.
- 명령 이름은 설치본에서도, 공식 목록에서도 찾을 수 있다. 공식 목록 전문은 [명령-이름-목록.txt](명령-이름-목록.txt). 오타가 든 이름(`AutoPhysicsTool.Show all fucrum points`, `Timeline.Change.Intrepolation`)은 고치지 말고 그대로 쓴다.
- 모르는 이름을 불러도 오류가 나지 않는다. 먹었는지는 값을 읽어서 확인한다.
- 도구 목록은 `app.get_tools_manager().tools`로 얻는다. 2026.2.3에는 `MocapTool`, `FixFootTool`, `FixCollisionsTool`, `InbetweeningTool`, `Retargeting`, `AutoPhysicsTool`, `AutoPosingTool`, `AnimationUnbakingTool`, `AttractorTool` 등 35개가 있다. 대부분 함수가 없고 명령으로만 부른다.

## 8. 두 자세 사이를 AI로 채우기 (Inbetweening)

```python
tool = app.get_tools_manager().get_tool('InbetweeningTool').editor(view)
if not tool.get_update_parameter(): tool.set_update_parameter(True)     # "Update Inbetweening"(기본으로 켜져 있다)

def cut(model, update, updater):
    le = model.layers_editor()
    for lid in lv.all_layer_ids():
        for pos in range(first, last):          # 채울 구간의 키를 지운다. first - 1 과 last 에는 키가 남는다
            le.unset_section(pos, lid)
        def mod(section):
            section.interval.interpolation = csc.layers.layer.Interpolation.AI
        le.change_section(first - 1, lid, mod)  # 구간이 시작되는 키의 보간을 AI로
    updater.generate_update()
ds.modify_update('cut', cut)                    # 이 호출이 끝나면 사이가 채워져 있다
```

- 보간 종류를 AI로 바꾸면 그 자리에서 채워진다. 따로 부를 명령이 없다.
- 채워진 뒤에도 구간의 보간 종류는 `Interpolation.AI`로 읽힌다. 내보낸 FBX에는 매 프레임 구워져 나간다.
- 키와 키 사이는 120프레임까지다. 사람형과 AutoPosing 리그(리그 틀로 만든 것)가 있어야 한다.
- **양 끝의 자세만 안다.** 가운데에 있던 휘두름은 모른다. 가로 베기의 가운데를 지우고 채우면 "들었다가 내려놓는" 움직임이 나온다. 그래서 새 공격을 만드는 데는 못 쓰고, **있는 자세와 자세를 잇는 데** 쓴다.
- 무기를 모른다(공식 문서: 소품과 무기는 지원하지 않는다). 손의 방향은 양 끝 키의 것을 따라가므로 대검이 튀지는 않았다.
- 걸린 시간: 14~17프레임에 8초(리그를 올리는 시간 포함).

## 9. 동작 둘을 한 줄로 잇기

```bash
M=Game/Assets/_Anseong/Art/BossMecha/Motions
bash Tools/cascadeur/run.sh Tools/cascadeur/join_clips.py \
  A="$(pwd)/$M/GS_slash_1.fbx" B="$(pwd)/$M/GS_slash_3.fbx" OUT="$(pwd)/$M/ST_swing_sweep.fbx" REPORT="$(pwd)/Game/Logs/join.json" \
  A_TO=24 B_FROM=14 B_LEN=56
```

- `A_TO`: A에서 마지막으로 쓰는 프레임(칼이 닿고 조금 지난 곳). `B_FROM`: B에서 처음으로 쓰는 프레임(다 들기 직전). `B_LEN`: B의 프레임 수.
- 하는 일: A를 불러오고 → 타임라인을 늘리고 → B를 `A_TO + 1`부터 넣고(`import_animation_to_selected_frames`) → 리그를 올리고 → B의 앞머리(B_FROM 프레임)를 지운 자리를 AI로 채우고 → 내보낸다.
- 결과의 길이는 `A_TO + 1 + B_LEN`. B의 프레임 f는 결과의 `A_TO + 1 + f`에 온다. 닿는 지점을 다시 셀 때 쓴다.
- 보고 파일의 `right_hand_steps_cm`이 이은 자리의 프레임별 손 이동이다. 0에 가까운 값이 이어지다 큰 값이 나오면 멈췄다 튄 것이다.
- 타임라인에서 한 프레임만 고르고 B를 넣으면 타임라인이 늘어나지 않고 B가 들어가지 않는다. 먼저 끝 프레임에 키를 넣고 `fit_animation_size_by_layers()`로 늘린다.
- 리그를 올리기 **전에** 둘을 다 넣는다(리그를 만든 장면에 동작만 넣는 것은 11월에 실패했다).
- 확인한 것(2026-12-05): 가로 베기(`GS_slash_1`) 뒤에 쓸어 베기(`GS_slash_3`). 보스에 입혀 찍은 사진은 `Game/Logs/BossMotions/cascadeur-lab/이어붙이기-결과.jpg`.
- 아직 안 한 것: 닿는 지점을 다시 재는 것, 게임에 넣어 보는 것, 셋 이상을 잇는 것.

## 10. 크레딧을 쓰는 기능 (AI Cloud): 지금 판에는 없다

공식 문서를 조사한 것이다(2026-12-05). 돌려 보지는 못했다.

- **2026.3부터 있다.** 이 PC는 2026.2.3이다. 최신은 2026.3.1(2026-12-03). 쓰려면 새 판을 깔아야 한다.
- 여는 곳: Window 메뉴 → `AI Cloud`. 탭 넷:
  - `Text to Motion`: 글로 동작을 만든다(모델은 Kimodo). **키 자세를 같이 줄 수 있다**: 글만 / 고른 구간의 처음과 끝 키 / 구간 안의 키 전부(20개까지). 고른 타임라인 구간에 들어간다.
  - `Video Mocap`: 온몸이 나오는 영상(MP4, MOV, MKV, WEBM, AVI)을 올리면 장면의 캐릭터에 동작이 입혀진다.
  - `Mesh`, `Rigging`: 그림에서 모델 만들기, 뼈대와 가중치 만들기.
- **크레딧**(화면에는 `Coins available: N`으로 나온다): 구독에 딸려 오고 따로 살 수 없다. 주기마다(예: 달마다) 주어지고 **그 주기가 끝나면 사라진다. 구독이 끝나면 남은 것도 바로 사라진다.** 한 번에 몇이 드는지, 요금제마다 몇을 주는지는 공식 문서에 없다.
- 생성이 시작되면 크레딧이 잡히고, 성공해야 빠진다. 결과가 마음에 안 든다고 돌려주지는 않는다.
- **스크립트로 부르는 길이 문서에 없다**(함수, 명령 이름, 실행 인자 모두). 화면을 눌러야 한다.
- 2026.3으로 올리면 달라지는 것: Python 3.14, 리그의 Relaxation이 새 방식(옛 리그는 다시 만들거나 Settings → Equilibrate → `Legacy Relaxation`), 리그 틀 도구가 Python 구현으로 바뀜. **이 문서의 스크립트를 새 판에서 다시 확인해야 한다.**
- 2026.2.3에도 영상에서 동작을 뽑는 도구(`View.MocapTool`)가 있다. 이 PC에서 돌고 크레딧이 들지 않는다. 처음 쓸 때 700MB쯤 내려받는다. 창을 띄워야 하고(영상을 장면에 넣고 구간을 고른 뒤 버튼), 돌려 보지는 않았다.

## 11. 아직 해 보지 않은 것

| 무엇 | 왜 쓸모 있나 | 지금 아는 것 |
|---|---|---|
| 영상에서 동작 뽑기(지금 판의 Mocap) | 크레딧 없이 사람이 찍은 영상에서 동작을 얻는다 | 10절. 창이 있어야 한다 |
| AI Cloud의 글 → 동작, 영상 모캡 | 크레딧이 사라지기 전에 쓸 수 있다. 키 자세를 주고 글로 만들 수 있다 | 10절. 2026.3을 깔아야 한다 |
| 다른 캐릭터로 옮겨 입히기(Retargeting) | Meshy 리그의 동작을 다른 뼈대로 | `View.Retargeting_Copy`, `View.Retargeting_Paste`. 두 캐릭터 모두 AutoPosing 리그가 있어야 한다. Pro 기능 |
| 원본 위에 덧입히는 레이어 | 원본을 안 건드리고 고친 것만 얹는다 | `csc.additive_layers`가 있다 |
| 키 사이로 끌어당기기(Tween Machine) | 자세를 앞뒤 키 쪽으로 섞는다 | `csc.tools.attractor.attract(args)` |
| 화면이나 영상 뽑기(RenderToFile) | Unity 없이 바로 확인 | 창 없는 실행에서 되는지 모른다 |
| 창을 띄운 채 물리 보정, 자동 자세 | 창 없이는 안 됐다 | 2절의 길(스크립트 서버)로 다시 해 볼 것 |
