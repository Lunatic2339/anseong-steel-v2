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

## 7. 아직 해 보지 않은 것

쓸모 있어 보이는 순서다. 해 보면 3절로 옮긴다.

| 무엇 | 왜 쓸모 있나 | 지금 아는 것 |
|---|---|---|
| 조작점 하나만 옮기고 온몸이 따라오게(AutoPosing) | 손 하나만 옮겨도 어깨와 허리가 자연스럽게 따라온다 | 리그는 AutoPosing을 켠 채 만들어진다. 스크립트로 값을 쓸 때 AutoPosing이 도는지는 모른다. 도구 편집기에 `activate, add, deactivate, update`가 있다 |
| 매 프레임 키를 핵심 키로 줄이기(Animation Unbaking) | 키 몇 개만 고치고 나머지는 보간에 맡길 수 있다 | `ml/editable_animation.py`의 `run(scene)`. 구간과 캐릭터를 골라야 하고 확인 창이 뜰 수 있다 |
| 원본 위에 덧입히는 레이어(Additive Layers) | 원본을 안 건드리고 고친 것만 얹는다 | `csc.additive_layers`가 있다. 2026.2의 알파 기능이다 |
| 사이를 AI로 채우기(Inbetweening) | 키 자세 몇 개 사이를 만들어 준다 | 보간 종류를 `Interpolation.AI`로 바꾼다. 11월에 설정 뒤 앱이 멈췄다(메모리 부족 경고) |
| 물리 보정(AutoPhysics) | 무게중심과 접지를 물리에 맞게 고친다 | 화면 조작으로만 적용해 봤고 뚜렷한 이득이 없었다. 2026.2부터 확인 창이 뜬다 |
| 키 사이로 끌어당기기(Tween Machine) | 자세를 앞뒤 키 쪽으로 섞는다 | `csc.tools.attractor`가 있다 |
| 조작점의 회전 쓰기 | 방향을 직접 정한다 | 지금까지는 위치만 썼다. 방향은 `*_DirectionPoint`의 위치로 냈다 |
| 화면이나 영상 뽑기(RenderToFile) | Unity 없이 Cascadeur에서 바로 확인 | 스텁에 있다. 창 없는 실행에서 되는지 모른다 |
| 두 동작을 이어 붙이기 | 치켜들기 뒤에 꿇어앉기 같은 조합을 한 파일로 | `import_animation_to_selected_frames`가 있다. 리그를 만든 장면에 동작만 넣는 것은 11월에 실패했다 |
