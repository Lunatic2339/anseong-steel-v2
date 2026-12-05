# 안성제철 작업 시작

2026-12-05 정리. 지금 맞는 문서는 아래 넷뿐이다. 이것부터 읽는다.

| 무엇 | 위치 |
|---|---|
| **보스전 기획 (먼저 읽는다)** | `docs/기획-보스전.md`. 1인 게임, 막은 둘, 패턴 열 개, 플레이어의 답 넷. 아래 문서들과 다르면 이것이 맞다 |
| 기획안 본문 (2인 기획 때 것. 맵 좌표와 일정만 참고) | `team-handoff-20261126/공통/기획안-20261126.html` (이 폴더 안, git에는 없음) |
| 팀원별 의뢰서 | `team-handoff-20261126/선우-전체/의뢰서-전체.html` (팀원별 폴더에 각자 것) |
| 만든 것, 실행법, 키 | `C:/Users/anthony/Desktop/re-capstone/anseong-steel-v2/docs/next/인수인계.md` (브랜치 `feat/next-z2-gunship`) |

## 작업 위치는 둘

- **여기(`anseong-steel-next`, `map-showcase` 브랜치, Unity 프로젝트는 `Game`)가 원본이다.** 맵도, 게임 코드(`Game/Assets/_Anseong`)도 여기서 고친다. 2026-12-01 선우 결정. 푸시는 `git push v2 map-showcase`.
- **`anseong-steel-v2`의 `feat/next-z2-gunship`은 받아 가는 사본이다.** 팀원이 맵 없이 회색 상자 장면으로 시험하는 곳이다. 게임 코드를 거기서 먼저 고치지 않는다. 여기서 커밋한 뒤 `bash Tools/copy-code-to-v2.sh`로 복사하고(Runtime, Editor, Tests, Audio. 커밋된 것만 간다), v2에서 테스트를 돌린 뒤 커밋하고 `git push origin feat/next-z2-gunship`.
- 팀원이 v2의 자기 브랜치에서 고친 것은 여기로 먼저 옮겨 넣고, 다시 복사해 맞춘다.
- 코드 규칙과 Unity 작업 규칙은 v2의 `CLAUDE.md`와 `docs/next/인수인계.md` 7절을 따른다.

## 세션 나누기 (2026-12-05)

업무별로 세션이 따로 있고, 전부 이 폴더(같은 체크아웃, `map-showcase`)를 함께 쓴다. 자기 줄의 일만 한다. 표의 파일은 `Game/Assets/_Anseong` 아래다.

| 세션 | 맡는 것 | 주로 고치는 곳 |
|---|---|---|
| 오케스트레이터 | 기획(모자란 것을 채우고 정하는 일), 조율, 팀원 의뢰서와 전달, 이 문서. 기획이 바뀌면 걸리는 세션에 바로 알린다 | 기획안, `team-handoff-*`, `CLAUDE.md`, `Tools/unity-turn.sh` |
| `boss-patterns` | 보스 공격의 규칙: 원거리 패턴, 묶음 고르기, 동작을 공격에 배정 | `GruntDuel.cs`, `SkirmishSession.cs`의 보스·포탄 부분, `Editor/SkirmishSandboxMenu.Boss.cs`, `Tests`의 `Boss*` |
| `motion-make` | 동작 파일: 원거리·반응 동작 만들기(Cascadeur, Meshy), 팀원이 낸 근접 동작을 받아 재기, 동작 재생(멈칫거림, 발 고정) | `Art/BossMecha/Motions/`, `Tools/cascadeur/`, `docs/tools/`, `BossMotion.cs`, `BossFootLock.cs`, `Editor/BossMotion*.cs` |
| `fx-sound` | 맞는 맛: 입자 효과, 타격 멈춤, 카메라 반응, 소리와 음악, 컨트롤러 진동 | `SkirmishEffects.cs`, `SkirmishSound.cs`, `MechCameraFeel.cs`, `Audio/`, 효과 자산 |
| `player-cockpit` | 플레이어 로봇: 막기·검·주먹 판정, 걷기와 빠지기, 조종석 화면, 로봇 팔, 헤드셋 입력, 포스피드백 장치 | `SkirmishLocalInput.cs`, `SkirmishMechArms.cs`, `MechHoloHud.cs`, `PunchContact.cs`, `SkirmishExoRules.cs`, `Runtime/Haptics/`, `SkirmishSession.cs`의 플레이어 부분 |
| `game-flow` | 한 판의 흐름: 시작과 준비 장면, 등장 영상, 막 전환, 마무리, 결과, 다시 시작, 운영자 키, 자막, 보스 체력 줄 | `SkirmishSession.cs`의 `Intro`·`Finale`·`Tally`, `BossFightHud.cs`, `SkirmishHud.cs`, `SkirmishServer.cs`, `Editor/SkirmishSandboxMenu.Cinematic.cs` |
| `build-sync` | 통합: 전체 시험, 전시용 실행 파일, 자동 플레이로 숫자 재기, v2 복사와 푸시, 인수인계 문서 | `Tools/copy-code-to-v2.sh`, v2 저장소, `SkirmishSettings.cs`의 균형 숫자 |
| 맵 세션 | 맵 | 장면과 맵 자산 |

사람이 하는 일(세션이 만들거나 바꾸지 않는다): **근접 공격 동작 다듬기와 잇기는 팀원이 한다**(`team-handoff-20261204/동작-다듬기`의 `AN_*`, `ST_*`). 대검과 검 모델은 유진, 목소리와 소리 재료는 윤주, 헤드셋 시험은 성재, 장치 실물은 고건.

같이 쓰는 규칙:

- **Unity는 `Tools/unity-turn.sh`로만 돌린다**(차례를 기다렸다가 돌린다). `cd Game && UNITY_WHO=<세션 이름> bash ../Tools/unity-turn.sh -batchmode ...`. `Unity.exe`를 직접 부르지 않는다.
- 컴파일 오류가 남의 파일에서 나면 고치지 않는다. 몇 분 뒤 다시 돌려 보고, 그래도 나면 오케스트레이터에게 알린다. 자기 파일은 컴파일이 깨진 채로 오래 두지 않는다: 고치기 시작하면 컴파일되는 데까지 가서 바로 커밋한다.
- 여럿이 고치는 파일(`SkirmishSession.cs`, `SkirmishTypes.cs`, `SkirmishSettings.cs`, `SkirmishNet.cs`, `SkirmishView.cs`)은 자기 부분만 작게 고치고 바로 커밋한다. 남의 파일에 한두 줄이 꼭 필요하면(새 공격의 칸 하나 같은 것) 넣고 바로 커밋한 뒤 주인에게 알린다.
- 커밋은 자기 파일만 경로로 지정한다(`git add -A`, 폴더째 add 금지). 푸시는 `git push v2 map-showcase`.
- **v2로 복사하는 것은 `build-sync`만 한다.** 다른 세션은 여기서 커밋과 푸시까지만.
- 다른 줄에 부탁할 일, 줄 사이에서 정해야 할 것은 오케스트레이터에게 보낸다(`SendMessage`의 `to`를 `parent`로). 선우에게 물을 것은 자기 세션에서 바로 묻는다.

## 예전 문서 (지금 지시가 아니다)

필요한 사실을 찾을 때만 열고, 여기 적힌 방향이나 "다음 할 일"은 따르지 않는다.

- `C:/Users/anthony/Documents/Codex/2026-11-13/new-chat/outputs/` 전체 (`archive/CLAUDE-HANDOFF.md`, `CLAUDE-WORKFLOW.md` 포함). 11-18까지의 기획이다: 3구역, VR+PC 드론, VR+PC 관제.
- 이 저장소의 `AGENTS.md`, `README.md`, `docs/planning/` 전체.
- v2의 `CLAUDE.md` 게임 설명, `docs/design/00~12`, `docs/폴더_지도.md`. 65m 로봇, 팔 하나씩 맡는 기획이다.
- `C:/Users/anthony/Desktop/re-capstone/_예전/` 안의 것 전부 (`Claude-Handoff`, `anseong-compile`, `anseong-compile2`, `team-handoff-20261119`). 2026-12-01에 이 폴더로 옮겼다.

맵을 만든 방법과 좌표(생산 씬, 빌드 메서드, 에셋 출처)는 예전 문서에만 있으니 맵 작업 때는 그 부분만 참고한다.

## 지킬 것

- 옛 전체 맵 재생성 금지. 생산 씬을 바꾸면 이유를 적는다.
- 눈으로 보는 수정은 레퍼런스와 실제 Unity 화면을 함께 보여 준다. 실제 결과와 안 된 것을 채팅에 적는다.
- API 키는 문서에 저장하지 않는다. 새 유료 생성을 대량으로 하지 않는다. 헤드셋으로 안 본 것을 됐다고 적지 않는다.
- 예전 문서와 새 사용자 지시가 다르면 새 지시가 먼저다.
