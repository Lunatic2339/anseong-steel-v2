# Meshy로 만든 보스 동작 (MS_)

2026-12-05에 만든 것이다. `GS_`로 시작하는 것(Mixamo에서 받은 대검 묶음)에 없는 동작을 Meshy의 글 → 동작 기능으로 만들었다. 우리가 만든 것이라 팀 밖으로 나가도 된다.

## 만든 방법

1. 리그: 11월에 만든 일반병 모델(`docs/planning/grunt-g01/refine/model.glb`)을 Meshy에서 Mixamo 뼈대로 리깅했다(5크레딧).
2. 동작: 영어 설명 글로 동작을 만들고(10크레딧) 그 리그에 입혀 FBX로 받았다(3크레딧). 설명 글과 과정은 `docs/planning/boss-motions-meshy/scripts/boss_motion_pipeline.py`.
3. 받은 FBX에는 모델과 질감이 같이 들어 있어 23MB다. `Tools/meshy-motion-to-fbx.py`(Blender)로 뼈대와 동작만 남겨 이 폴더에 넣었다.
4. 이 폴더에 넣으면 `Editor/BossMotionImport.cs`가 사람형으로 들여오고, 보스에는 Unity의 사람형 옮겨 입히기로 들어간다.

## 결과 (네 번에 걸쳐 스물한 개를 만들어 열하나를 남겼다)

| 파일 | 내용 | 쓰는 곳 |
|---|---|---|
| `MS_cannon_fire.fbx` | 왼팔을 들어 앞을 겨누고, 반동을 받고, 다시 겨눈 뒤 내린다(2초) | 왼팔 포의 겨누기와 쏘기(`BossMotion.cannon`). 잰 값: 0.2에서 겨눔, 0.25~0.6 반동, 0.85에 다시 수평 |
| `MS_thrust.fbx` | 길게 내디디며 두 팔을 앞으로 뻗는다(3초). 받은 것은 대검이 위를 향해 있어서 Cascadeur로 오른손목을 95도 돌렸다(아래) | 아직 안 씀. 모아 돌진에 쓸 것 |
| `MS_parried_up.fbx` | 내려치던 대검이 위로 튕겨 올라가고 뒤로 비틀거린다(2.5초) | 아직 안 씀. 쳐내기에 쓸 것 |
| `MS_parried_side2.fbx` | 팔이 옆으로 크게 벌어지며 비틀거린다(2.5초). 끝에 몸이 옆으로 돌아가서 앞부분(0.2~1.3초)만 쓸 수 있다 | 아직 안 씀 |
| `MS_upslash2.fbx` | 몸을 낮췄다가 일어서며 오른팔을 아래에서 머리 위로 올려 벤다(2.5초). 든 채로 오래 있어서 앞부분(0~0.7초)만 쓴다 | 아직 안 씀. 방패 깨기에 쓸 것 |
| `MS_throw.fbx` | 왼쪽 땅에서 집어 올려 앞으로 나가며 던진다(4.5초) | 아직 안 씀. 구조물 던지기에 쓸 것 |
| `MS_roar.fbx` | 두 팔을 벌렸다가 몸을 앞으로 숙이며 온몸을 떤다(3초) | 아직 안 씀. 난무의 시작, 막 전환에 쓸 것 |
| `MS_clash_press.fbx` | 넓게 버티고 서서 대검을 몸 앞에서 아래로 여러 번 눌러 댄다(4초) | 아직 안 씀. 막 전환(힘겨루기)에 쓸 것 |
| `MS_stomp.fbx` | 오른 무릎을 높이 들었다가 앞의 땅을 내리밟고 깊이 주저앉은 뒤 일어선다(2.5초). 잰 값: 0.10~0.30에 오른발이 높이 27m에 떠 있고, 0.44에 디디고, 0.50에 엉덩이가 가장 낮고(25m → 16m), 0.80에 다 일어선다. 왼발은 제자리(몸통 이동 3.6m) | 아직 안 씀. 땅 울림에 쓸 것(start 0, ready 0.20, hit 0.44) |
| `MS_cannon_charged3.fbx` | 왼팔을 앞으로 곧게 들어 겨누고 있다가, 큰 반동으로 팔이 머리 위까지 튀어 오르고 몸이 뒤로 틀린 뒤 내린다(4초). 잰 값: 0.125~0.275에 왼팔뚝이 수평으로 정면(0.6초 동안), 0.275부터 반동, 0.45~0.55에 팔이 위로 65도, 0.70에 다시 앞, 0.85에 내림. 겨누는 동안 대검은 오른쪽 뒤로 벌어진다. 발과 엉덩이는 제자리(몸통 이동 0.9m) | 아직 안 씀. 모아 쏘기 전용(ready 0.15, hit 0.27. 모으는 동안은 0.25까지 `holdUntil`로 붙든다) |
| `MS_parried_side3.fbx` | 대검이 오른쪽 바깥 뒤로 쳐내지고 윗몸이 따라 기울었다가 돌아온다(2.5초). 잰 값: 0.10~0.175에 대검이 튕겨 나가고(끝 빠르기 158m/s), 0.25~0.55에 오른쪽 뒤에 벌어져 있고, 0.85에 제자리. 발은 제자리(몸통 이동 1.0m), 끝까지 앞을 본다 | 아직 안 씀. 옆으로 쳐내짐(`MS_parried_side2` 대신 이것을 쓴다) |

셋째 판(같은 날)에서 넣지 않은 것: 대검 내리꽂기(`plunge`. 두 발로 뛰어올랐다가 엎드려 내려앉고 대검은 뒤로 눕는다. 발을 떼지 않는다는 규칙에 안 맞는다), 발 안 떼는 내려치기와 쓸어 베기(`slam_planted`, `sweep_planted`. 근접 공격은 팀원이 만들기로 해서 받아만 두고 재지 않았다).
넷째 판(같은 날)에서 넣지 않은 것: 대검 내리꽂기 둘째(`plunge2`. 이번에도 뛰어올랐다가 내려앉는다), 발 안 떼는 던지기(`throw_planted`. 투수처럼 한 다리를 높이 들고 몸을 돌린다. 던지기는 `AC_throw_a`를 쓴다. `출처-AICloud.md`).
글대로 나오지 않아 넣지 않은 것: 포 겨누기만 하는 것(팔을 들지 않고 서 있기만 함), 모아 쏘기 두 번(대검을 치켜든 채 돌아섬, 팔을 들지 않고 뒤로 비틀거림), 옆으로 쳐내짐 첫 판(몸을 돌려 달려 나감), 올려베기 첫 판(올려 베는 것으로 안 읽힘).
써 보니 "들어 올리고 → 반동 → 되돌아옴"처럼 움직임이 이어지는 글은 잘 나오고, "들고 버틴다"처럼 가만히 있는 글과 여러 단계를 적은 긴 글은 다른 동작이 나온다.
받은 원본은 `docs/planning/boss-motions-meshy/`에 있다(git에는 없다).

## Cascadeur로 고친 것

`MS_thrust.fbx`: 맨손 동작이라 주먹의 방향이 대검과 맞지 않았다(찌르는 동안 대검이 위를 향함). 오른손목만 돌렸다.

```bash
bash Tools/cascadeur/run.sh Tools/cascadeur/rotate_chain.py IN=<고치기 전.fbx> OUT=<MS_thrust.fbx> REPORT=<보고.json>   PIVOT=RightHand_MainPoint CHAIN=RightHand_DirectionPoint,RightHand_AdditionalPoint ANGLE=95 AXIS=x TIP=RightHand_DirectionPoint   FROM=18 FULL=28 UNTIL=70 OUT_BY=82
```

잰 값(찌른 채 멈춘 구간의 대검 끝, 키 35m 기준): 고치기 전 높이 50, 앞으로 40. 70도 돌렸을 때 높이 37, 앞으로 54. 95도는 사진으로 수평인 것을 확인했다. 고치기 전 파일은 `docs/planning/boss-motions-meshy/cascadeur/`.

## 지점을 재는 법

`Unity -batchmode -executeMethod Anseong.EditorTools.BossMotionBlade.Run`(환경 변수 `BOSS_MOTION_FILTER=MS_`)이 동작의 비율마다 대검 끝의 자리와 왼팔뚝(포)의 방향을 `Logs/boss-blade.txt`에 적는다.
