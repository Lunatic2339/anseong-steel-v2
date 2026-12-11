# Meshy로 만든 보스 동작 (MS_)

2026-12-05에 만든 것이다. `GS_`로 시작하는 것(Mixamo에서 받은 대검 묶음)에 없는 동작을 Meshy의 글 → 동작 기능으로 만들었다. 우리가 만든 것이라 팀 밖으로 나가도 된다.

## 만든 방법

1. 리그: 11월에 만든 일반병 모델(`docs/planning/grunt-g01/refine/model.glb`)을 Meshy에서 Mixamo 뼈대로 리깅했다(5크레딧).
2. 동작: 영어 설명 글로 동작을 만들고(10크레딧) 그 리그에 입혀 FBX로 받았다(3크레딧). 설명 글과 과정은 `docs/planning/boss-motions-meshy/scripts/boss_motion_pipeline.py`.
3. 받은 FBX에는 모델과 질감이 같이 들어 있어 23MB다. `Tools/meshy-motion-to-fbx.py`(Blender)로 뼈대와 동작만 남겨 이 폴더에 넣었다.
4. 이 폴더에 넣으면 `Editor/BossMotionImport.cs`가 사람형으로 들여오고, 보스에는 Unity의 사람형 옮겨 입히기로 들어간다.

## 결과 (다섯 번에 걸쳐 서른두 개를 만들어 열일곱을 남겼다)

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
| `MS_ground_strike.fbx` | 두 손으로 대검을 머리 위에 들고 있다가 몸 앞의 땅에 내리꽂고, 깊이 주저앉았다가 뽑으며 일어선다(3초). 잰 값: 0~0.10에 대검이 머리 위(끝 높이 45m), 0.25~0.30에 내려오고(끝 빠르기 108m/s), 0.35에 끝이 발 앞 땅에 닿고(높이 4m), 0.55~0.60에 엉덩이가 가장 낮고(24m → 15m), 0.65부터 뽑아 0.95에 다 선다. 두 발은 제자리(몸통 이동 0.1m) | 아직 안 씀. 땅 울림(start 0, ready 0.10, hit 0.35). 0.35 이후는 "헛쳐서 대검이 땅에 박히고 뽑음"의 임시로도 쓸 수 있다 |
| `MS_parried_left.fbx` | 대검이 위로 튕겨 올라 보스의 왼쪽 어깨 뒤로 넘어가고 윗몸이 왼쪽으로 따라 틀렸다가 돌아온다(2.5초). 잰 값: 0.15~0.225에 튕기고(끝 빠르기 364m/s), 0.30~0.68에 왼쪽 위 뒤에 있고, 0.90에 제자리. 몸통 이동 1.9m | 아직 안 씀. 쳐내짐(대검이 왼쪽으로) |
| `MS_parried_down.fbx` | 대검을 위로 올려 치다가(0.075) 아래로 쳐내져, 대검이 왼쪽 아래로 떨어지고 윗몸이 앞으로 접혔다가 일어선다(2.5초). 잰 값: 0.30~0.375에 떨어지고(끝 높이 41m → 15m), 0.45~0.60에 숙인 채 있고(엉덩이 24m → 21m), 0.90에 제자리. 몸통 이동 0.4m | 아직 안 씀. 쳐내짐(대검이 아래로). 반응만 쓰려면 0.25에서 시작한다 |
| `MS_run_slam.fbx` | 대검을 머리 뒤로 넘겨 들고 한 걸음 크게 내디디며 앞으로 내리찍은 뒤, 깊이 디딘 자세로 대검을 가슴 높이에서 누르고 버틴다(3.5초). 잰 값: 0.225에 머리 뒤로 넘어가고, 0.45~0.525에 내리치고(끝 빠르기 382m/s), 0.60~0.75에 끝이 앞 50m, 높이 16~19m에서 멈춰 누르고, 0.825부터 땅으로 내려간다. 몸이 앞으로 28m 나간다(한 걸음). 달리는 부분은 없다 | 아직 안 씀. 막 전환의 내리찍기와 힘겨루기(ready 0.40, hit 0.55, 0.60~0.75에서 붙든다). 달려오는 것은 앞에 `GS_run_2`를 붙인다 |
| `MS_stance_low.fbx` | 대검을 한 번 넘겨 오른쪽 뒤 땅에 끝을 내려놓고, 다리를 넓게 벌려 낮게 앉은 자세로 버티다가 일어선다(3초). 잰 값: 0.225에 자세가 잡히고(끝이 오른쪽 30m, 뒤 23m, 높이 6m. 엉덩이 23m → 16m), 0.60까지 그대로, 0.675부터 일어선다 | 패턴 4의 시작 자세(하단, 0~0.225로 들어가고 0.25~0.60을 붙든다). 2026-12-11: 원본은 1~21장에 골반이 167도 돌아 로봇에게 등을 보이는 자세였다(발 좌우도 바뀜). Blender로 골반을 위축 둘레 +167도(5장에서 19장까지 부드럽게) 되돌려 정면을 보게 했다(원본 대비 골반 방향 ±9도 안). 팔과 대검은 몸에 대해 그대로 |
| `MS_pommel.fbx` | 대검을 어깨 위로 짧게 들었다가 몸 앞 가슴 높이로 짧게 내리친다(2초). 잰 값: 0.15~0.225에 들고, 0.30에 닿는다(끝 빠르기 387m/s, 끝이 앞 16m, 높이 30m). 발 제자리(0.4m). 자루로 치는 모양은 아니고 짧은 정면 치기다 | 아직 안 씀. 자루 치기의 임시(ready 0.20, hit 0.30) |

셋째 판(같은 날)에서 넣지 않은 것: 대검 내리꽂기(`plunge`. 두 발로 뛰어올랐다가 엎드려 내려앉고 대검은 뒤로 눕는다. 발을 떼지 않는다는 규칙에 안 맞는다), 발 안 떼는 내려치기와 쓸어 베기(`slam_planted`, `sweep_planted`. 근접 공격은 팀원이 만들기로 해서 받아만 두고 재지 않았다).
넷째 판(같은 날)에서 넣지 않은 것: 대검 내리꽂기 둘째(`plunge2`. 이번에도 뛰어올랐다가 내려앉는다), 발 안 떼는 던지기(`throw_planted`. 투수처럼 한 다리를 높이 들고 몸을 돌린다. 던지기는 `AC_throw_a`를 쓴다. `출처-AICloud.md`).
다섯째 판(같은 날, `docs/기획-보스전.md` 기준)에서 넣지 않은 것: 헛쳐서 땅에 박힘(`whiff_stuck`. 뛰어올랐다가 네 발로 엎드린다), 상단 자세(`stance_high`. 옆으로 돌아서서 왼팔만 든다), 막혀서 누름(`block_press`. 대검이 아니라 왼팔로 민다), 돌아서며 베기(`turn_slash`. 뛰며 돈다), 뜯어내기(`rip_out`. 거의 안 움직인다). 넷째 판의 `plunge2`는 `MS_ground_strike`가 발을 떼지 않고 나와서 다시 뺐다.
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

`MS_stomp_low.fbx` (2026-12-05): `MS_stomp`(땅 울림의 발 구르기)가 무릎을 엉덩이보다 36cm 위로 치켜드는 스모식 들기라(선우: "다리가 너무 많이 올라갔다, 육중하니까 적당히만") Cascadeur로 고쳤다.
허벅지를 수평에서 조금 아래까지 내리고 발은 무릎을 따라 옮긴 뒤(71도), 정강이를 무릎 둘레로 세웠다(34도). 2~8프레임에 들어가고 24~31프레임에 원래로 돌아온다(33프레임에 디딘다).
발 드는 높이(사람 크기): 92cm → 41cm. 켜져 있는 Cascadeur의 스크립트 서버로 새 장면에서 했다.

```bash
M=Game/Assets/_Anseong/Art/BossMecha/Motions; W="FROM=2 FULL=8 UNTIL=24 OUT_BY=31"
python Tools/cascadeur/server.py run Tools/cascadeur/lower_limb.py IN=$M/MS_stomp.fbx OUT=<중간.fbx> REPORT=<보고1.json> PIVOT=RightUpLeg_MainPoint   CHAIN=RightLeg_MainPoint,RightLeg_AdditionalPoint CARRY_BY=RightLeg_MainPoint   CARRY=RightFoot_MainPoint,RightFoot_Self0Point,RightToeBase_MainPoint,RightToeBase_DirectionPoint,RightToeBase_AdditionalPoint ANGLE=-71 TIP=RightLeg_MainPoint $W
python Tools/cascadeur/server.py run Tools/cascadeur/lower_limb.py IN=<중간.fbx> OUT=$M/MS_stomp_low.fbx REPORT=<보고2.json> PIVOT=RightLeg_MainPoint   CHAIN=RightFoot_MainPoint,RightFoot_Self0Point,RightToeBase_MainPoint,RightToeBase_DirectionPoint,RightToeBase_AdditionalPoint ANGLE=-34 TIP=RightFoot_MainPoint $W
```

`MS_stomp`의 0.75~0.775(56~57프레임)에는 오른발이 6m를 건너뛰는 깨진 구간이 있다(`MS_stomp_low`도 같다). 게임은 0.72에서 끝낸다.

