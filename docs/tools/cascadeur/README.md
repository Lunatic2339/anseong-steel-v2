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

## 10. 크레딧을 쓰는 기능 (AI Cloud)와 2026.3.1

2026-12-05에 2026.3.1을 깔았다(선우 승인). 깔려 있는 것은 `C:/Program Files/Cascadeur`(2026.3.1), 옛 판은 `C:/Users/anthony/cascadeur-2026.2.3`에 통째로 복사해 두었다.

### 판 고르기

- `run.sh`는 기본으로 **옛 판(2026.2.3)**을 쓴다. 이 폴더의 스크립트를 확인한 판이다. `CASCADEUR_VERSION=new`를 주면 2026.3.1로 돈다.
- 2026.3.1은 Python 3.14다. 리그 틀을 올리는 함수(`create_from_qrt_by_fileName`)가 없어져서, `casc_rig.py`가 판에 따라 다른 길로 올린다(새 판은 `prototypes.rigs.qrt.biped.Biped`를 직접 돌린다. 설치본의 `test/test_cases/quick_rig.py`가 하는 방식).
- 동작 잇기(`join_clips.py`)는 두 판에서 같은 결과가 나왔다.
- **새 판에서 리그를 올리면 왼팔꿈치가 한 프레임에서 44cm 달라졌다**(`GS_slash_1`의 24프레임. 다른 관절은 2cm 안). 옛 판은 0.5cm였다. 그래서 있는 동작을 고치는 일은 아직 옛 판으로 한다.

### 새 판에서 정식 함수로 생긴 것 (옛 판에서는 명령으로만 되거나 안 되던 것)

`probe_api.py`를 두 판에서 돌려 견준 것이다. 아직 돌려 보지는 않았다.

| 무엇 | 함수 |
|---|---|
| 물리 보정 켜고 적용(창을 거치지 않음) | `AutoPhysicTool.turn_on()`, `.apply(all_frames, add_border_keys=False)` |
| 발 미끄러짐 정리, 몸끼리 파고듦 정리 | `FixFootTool.run()`, `.run_keep_key_frames()`, `FixCollisionsTool.run()` |
| AI 보간 돌리기, 스타일 이름 | `InbetweeningTool.run()`, `.get_style_names()`, `.run_motion_generation()` |
| 모캡 정리 | `MocapTool.run_cleaning()` |
| 다른 리그로 옮겨 입히기 | `RetargetingTool.copy()`, `.paste()` |
| 자동 자세의 조작점 잠금, 값 쓰기 | `AutoPosingTool.switch_lock(ids)`, `.is_locked(ids)`, `csc.domain.store_entity_data(session, id, EntityDataType.Position, ...)` |
| 구간 복사와 붙여넣기 | `AnimationDataCopier`, `AnimationWithLayersCopier` |
| 설정 바꾸기 | `view.get_setting_handler().set_bool_value(묶음, 이름, 값)` (이름을 모르면 조용히 무시된다) |
| 값 여러 프레임 한 번에 | `DataEditor.set_data_values`, `DataViewer.get_data_values` |
| 실행 취소 | `ds.get_command_manager().undo()` |

없어진 것: `RiggingWindow.create_from_qrt_by_fileName` 등 리그 틀 함수, `InbetweeningTool.get/set_update_parameter`, `csc.sf3`.

### AI Cloud

- 남은 크레딧: **5000** (2026-12-05). 읽는 법: `CASCADEUR_VERSION=new bash Tools/cascadeur/run.sh Tools/cascadeur/ai_credits.py OUT=<결과.json>` (읽기만 한다).
- 화면: Window 메뉴 → `AI Cloud`. 탭은 `Text to Motion`(Kimodo), `Video Mocap`, `Mesh`, `Rigging`.
- 글 → 동작의 조건(설치본의 `models/ai_cloud/ai_cloud_model.py`에서 읽은 것): 장면에 AutoPosing 리그가 있는 캐릭터가 있어야 하고, 타임라인에서 고른 구간(2프레임 이상, **10초 이하**)에 만들어진다. 키 자세는 셋 중 하나: 글만 / 구간의 처음과 끝 키 / 구간 안의 키 전부(20개까지).
- **값은 요청을 만들면 서버가 알려 준다.** 요청을 만들면 크레딧이 잡히고 값을 보여 주는 확인 창이 뜬다. Start를 눌러야 올라가고, Cancel을 누르면 풀린다. 30분 안에 확인하지 않으면 취소된다. 2초짜리 글→동작은 6크레딧이었다(아래).
- 크레딧은 주기마다 사라지고 구독이 끝나면 바로 사라진다(구독은 2026-12-10까지).

### 스크립트 서버로 AI Cloud 부르기 (2026-12-05에 실제로 한 데까지)

선우가 Cascadeur 2026.3.1을 띄우고 `Scripts → MCP → Start script server`를 누르면 `127.0.0.1:8765`에서 스크립트를 받는다. 보내는 도구는 `Tools/cascadeur/server.py`.

```bash
python Tools/cascadeur/server.py health                      # 판, 열린 장면, 떠 있는 확인 창(modal_dialog), 도는 작업
M="C:/Users/anthony/Desktop/re-capstone/anseong-steel-next/Game/Assets/_Anseong/Art/BossMecha/Motions"
# 1) 새 탭에 보스 동작 하나를 불러와 타임라인을 맞추고 리그 틀을 올린다 (5초)
python Tools/cascadeur/server.py run Tools/cascadeur/aicloud_prepare.py BASE="$M/GS_idle_1.fbx" FRAMES=120 --timeout 180
# 2) 요청을 만든다. 서버가 값을 예약하고 Cascadeur에 확인 창이 뜬다
python Tools/cascadeur/server.py run Tools/cascadeur/aicloud_submit.py PROMPT="..." FRAMES=120 MODE=none SEED=7
# 3) (선우가 창에서 Start) 상태를 본다: 단계, 잔액, 값, 진행률
python Tools/cascadeur/server.py run Tools/cascadeur/aicloud_state.py
# 4) 결과가 장면에 들어간 뒤 내보낸다
python Tools/cascadeur/server.py run Tools/cascadeur/aicloud_export.py OUT="$M/AC_<이름>.fbx" CASC="<저장.casc>" --timeout 120
```

확인한 것:

- 서버의 스크립트 안에서는 `scene`, `view`, `ps`, `app`, `csc`, `np`, `ARGS`를 바로 쓴다. 서버가 주는 문서는 설치 폴더의 `resources/scripts/python/scripts/mcp/script_server/docs/`(`guide.md`, `operations.md`, `traps.md`, `scene_types.md`).
- 보스 동작(`GS_idle_1.fbx`)을 불러와 `casc_rig.rig_mixamo`(새 판 길)로 리그를 올리면 AI Cloud가 대상으로 알아본다: `collect_targets`가 이름 공간 `mixamorig`에 조작점 43개를 찾는다. 4.7초 걸렸다.
- AI Cloud 패널의 모델 객체는 탭마다 하나씩 이미 만들어져 있다. 패널을 열 필요가 없다. 잡는 법: `[o for o in gc.get_objects() if type(o).__name__ == 'AICloudModel']`. 처음에는 `m.start()`를 한 번 부른다(패널을 연 것과 같다: 잔액과 대상을 읽는다).
- 구간은 `ds.get_layers_selector().set_full_selection_by_parts(레이어 전부, 첫 프레임, 끝 프레임)`으로 고르고, 키 자세 방식은 `m.save_preference('key_mode', 'none' | 'first_last' | 'all')`, 요청은 `m.submit_kimodo(글, 30, 시드)`.
- **값은 길이로 정해진다(30fps).** 2초(61프레임) 6크레딧, 2.5초(75프레임) 7, 4.5초(135프레임) 9, 5초(150프레임) 9. 키 자세를 주어도 값은 같다. 요청을 만든 뒤 `%LOCALAPPDATA%/Cascadeur/ai_cloud/settings.json`의 `current_job_credits`에 적힌다.
- 요청을 만들면 1초 안에 "Start the AI cloud job?" 창이 뜬다. **이 창이 떠 있는 동안에는 서버의 스크립트가 하나도 돌지 않는다**(`health`의 `modal_dialog`에 창 제목이 나온다). 사람이 Start나 Cancel을 눌러야 풀린다. 30분이 지나면 저절로 취소된다.
- 확인 창을 띄우지 않고 스크립트로 값만 읽거나 바로 시작하게 하는 것(모델의 `_show_price_dialog`를 바꿔치기)은 Claude Code의 권한 검사에서 막혔다. 돌아가지 않는다. 그래서 **요청마다 선우가 창에서 Start를 눌러야 한다.**

### 실제로 받아 본 결과 (2026-12-05)

- Start를 누르면 20초 안팎에 결과가 장면에 들어온다(모델의 상태가 `Motion added to the scene: N frames`). 그대로 `aicloud_export.py`로 FBX를 내보내 Unity에서 쟀다. 뼈대가 `GS_` 동작과 같아서(Mixamo, 발가락 뼈 있음) 들여오는 데 손댈 것이 없다.
- 키 자세 방식 `first_last`: `aicloud_prepare.py`의 `KEYS="0:0,134:0"`처럼 첫 장과 끝 장에 서 있는 자세를 두면, 결과가 서 있는 자세에서 시작해 서 있는 자세로 끝난다. 대검을 든 자세에서 시작하므로 Meshy와 달리 손목을 따로 돌릴 필요가 없다.
- 품질(열세 개를 뽑아 둘을 남겼다): 발은 전부 땅에 붙어 나오고 대검 방향도 맞지만 움직임이 작다. 양 끝을 서 있는 자세로 묶으면(`first_last`) 그 사이를 조심스럽게 오가는 동작이 나온다. 쓸 만했던 것은 "숙여서 집고 → 일어서며 던지고 → 선다"(`AC_throw_a`)와 "대검을 머리 위로 돌리고 세운다"(`AC_stance_high`, 첫 장만 묶음)뿐이다. 세게 맞는 반응, 내리꽂기, 누르기, 짧은 치기는 거의 서 있기만 했다. "팔을 들고 버틴다" 같은 글도 마찬가지다. 같은 글을 Meshy로 뽑으면 크게 움직인다(대신 뛰거나 발을 뗀다). 키 자세 없이(`none`) 뽑으면 크게 움직이지만 서 있는 자세와 이어지지 않는다.
- 첫 장만 묶기: 일감에 `"mode": "all", "keys": "0:0"`을 주면 서 있는 자세에서 시작하고 끝은 자유롭다(자세로 끝나는 동작, 달려 나가는 동작에 썼다).
- Cascadeur를 껐다 켠 직후의 첫 요청은 확인 창이 안 뜰 수 있다(모델이 꺼지기 전의 요청을 붙들고 `tracking`에 머문다). 묶음 도구는 그 일감을 건너뛰고, 다시 돌리면 된다.
- 결과 파일은 `%LOCALAPPDATA%/Cascadeur/ai_cloud/results/motion/<작업>/result.json`에 가장 최근 것 하나만 남는다(관절 43개의 자리, `[프레임, 43, 3]`).

### 여러 개를 차례로 돌리기

```bash
python Tools/cascadeur/aicloud_batch.py docs/planning/boss-motions-aicloud/jobs-1.json [이름 ...]
```

일감 파일에 이름, 글, 프레임 수, 시드, 키 자세 방식을 적는다(형식은 스크립트 머리말). 일감마다 장면 준비 → 요청 → 확인 창(선우가 Start) → 결과 기다림 → `<out>/<이름>.fbx`와 `.casc`로 내보냄을 차례로 하고, `<out>/log.jsonl`에 글, 값, 걸린 시간을 적는다. 이미 FBX가 있는 일감은 건너뛴다(같은 것을 두 번 사지 않는다). 확인 창에 30분 안에 답이 없으면 멈춘다. 결과가 쓸 만하면 `Motions/AC_<이름>.fbx`로 복사하고 `출처-AICloud.md`에 적는다.

### 아직 못 한 것

- 가운데에 키 자세를 주는 것(겨눈 자세, 치켜든 자세를 가운데 키로 주면 움직임이 커지는지). 지금까지는 첫 장과 끝 장에만 주었다.
- 새 판의 물리 보정(`AutoPhysicTool.apply`), 옮겨 입히기(`RetargetingTool`).

## 11. 아직 해 보지 않은 것

| 무엇 | 왜 쓸모 있나 | 지금 아는 것 |
|---|---|---|
| 영상에서 동작 뽑기(지금 판의 Mocap) | 크레딧 없이 사람이 찍은 영상에서 동작을 얻는다 | 10절. 창이 있어야 한다 |
| AI Cloud의 영상 모캡 | 크레딧 5000이 12월 10일에 사라진다 | 글 → 동작은 10절에서 끝까지 했다. 영상 모캡은 안 해 봤다 |
| 다른 캐릭터로 옮겨 입히기(Retargeting) | Meshy 리그의 동작을 다른 뼈대로 | `View.Retargeting_Copy`, `View.Retargeting_Paste`. 두 캐릭터 모두 AutoPosing 리그가 있어야 한다. Pro 기능 |
| 원본 위에 덧입히는 레이어 | 원본을 안 건드리고 고친 것만 얹는다 | `csc.additive_layers`가 있다 |
| 키 사이로 끌어당기기(Tween Machine) | 자세를 앞뒤 키 쪽으로 섞는다 | `csc.tools.attractor.attract(args)` |
| 화면이나 영상 뽑기(RenderToFile) | Unity 없이 바로 확인 | 창 없는 실행에서 되는지 모른다 |
| 창을 띄운 채 물리 보정, 자동 자세 | 창 없이는 안 됐다 | 2절의 길(스크립트 서버)로 다시 해 볼 것 |
