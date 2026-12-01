# 안성제철 작업 시작

2026-12-01 정리. 기획은 2026-11-26에 바뀌었다. 지금 맞는 문서는 아래 셋뿐이다. 이것부터 읽는다.

| 무엇 | 위치 |
|---|---|
| 기획안 본문 | `team-handoff-20261126/공통/기획안-20261126.html` (이 폴더 안, git에는 없음) |
| 팀원별 의뢰서 | `team-handoff-20261126/선우-전체/의뢰서-전체.html` (팀원별 폴더에 각자 것) |
| 만든 것, 실행법, 키 | `C:/Users/anthony/Desktop/re-capstone/anseong-steel-v2/docs/next/인수인계.md` (브랜치 `feat/next-z2-gunship`) |

## 작업 위치는 둘

- **여기(`anseong-steel-next`, `map-showcase` 브랜치, Unity 프로젝트는 `Game`)가 원본이다.** 맵도, 게임 코드(`Game/Assets/_Anseong`)도 여기서 고친다. 2026-12-01 선우 결정. 푸시는 `git push v2 map-showcase`.
- **`anseong-steel-v2`의 `feat/next-z2-gunship`은 받아 가는 사본이다.** 팀원이 맵 없이 회색 상자 장면으로 시험하는 곳이다. 게임 코드를 거기서 먼저 고치지 않는다. 여기서 커밋한 뒤 `bash Tools/copy-code-to-v2.sh`로 복사하고(Runtime, Editor, Tests, Audio. 커밋된 것만 간다), v2에서 테스트를 돌린 뒤 커밋하고 `git push origin feat/next-z2-gunship`.
- 팀원이 v2의 자기 브랜치에서 고친 것은 여기로 먼저 옮겨 넣고, 다시 복사해 맞춘다.
- 코드 규칙과 Unity 작업 규칙은 v2의 `CLAUDE.md`와 `docs/next/인수인계.md` 7절을 따른다.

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
