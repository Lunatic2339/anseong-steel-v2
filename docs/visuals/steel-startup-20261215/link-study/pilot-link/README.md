# v066 파일럿 연결 시안

[3D 체험](index.html) · [Unity 화면 비교](compare.html) · [11초 동작 영상](movement.mp4)

시작 영상과 등장 영상 사이의 팔 보정을 검토하는 독립 시안이다. 본편의 장면이나 입력 코드를 교체하지 않는다. index.html은 외부 네트워크 요청 없이 PC에서 열 수 있다. 직접 조작을 누르고 양손을 각각 드래그한다. 휠로 거리를 바꾸고 Enter로 양손 트리거를 대신한다. H로 같은 자세에서 일반 장갑과 홀로그램을 전환한다. WebXR은 지원 브라우저와 보안 컨텍스트가 필요하다.

## 화면과 입력의 범위

- Unity 보스전 장면의 Robot_v066_Shield_35m에서 왼손과 오른손을 각각 추출했다. 한쪽에 아래팔 1개, 손 1개, 손가락 15마디가 있다. 기존 기체의 색상 텍스처를 사용하며 비교용 조명과 재질은 별도로 설정했다.
- 컨트롤러의 위치와 회전은 주먹을 쥐는 중심에 적용한다. 손가락은 고정 포즈다. 팔꿈치는 머리와 손 위치에서 추정하고, 가까운 아래팔은 끝으로 갈수록 흐려진다. 보정 통과 범위는 시안용이다.
- unity-로 시작하는 PNG는 독립 Unity 카메라에서 양팔 메시와 셰이더를 렌더링했다. 배경과 안내 UI는 체험판에서 해당 시점의 레이어를 따로 저장해 Unity에 놓았다. 그 외 PNG와 MP4는 체험판을 캡처했다.
- PC 모의 입력 22개 통과. 양손 독립 조작, 추적 소실과 복귀, 트리거를 놓고 다시 누르는 조건을 포함한다. 실제 HMD, 장치, 시네마틱 전환은 이 시안에서 시험하지 않았다.

## 재현 자료

unity-study에는 이번 실험에 사용한 임시 Editor 소스와 셰이더, 장면 레이어, 손목 변환과 부품 목록을 보관했다. 게임 Assets에는 실험 파일을 남기지 않았다.

1. 프로젝트의 Game/Logs/PilotLink1215 폴더에 world.png, ui*.png, pose*.txt를 복사한다. 필요한 경우 실험용 cs 두 개와 shader를 Game/Assets/_Anseong/Editor 아래에 임시로 둔다.
2. Game 폴더에서 Tools/unity-turn.sh를 통해 배치 모드로 Anseong.EditorTools.PilotLinkExport1215.Run을 실행하면 arms.bin과 albedo.png가 생성된다. 같은 방식으로 Anseong.EditorTools.PilotLinkReview1215.Run을 실행하면 Unity 비교 화면 7개가 Logs/PilotLink1215에 생성된다. 테스트 후 실험용으로 복사한 소스와 해당 메타만 제거한다.
3. 체험판을 다시 묶을 때는 저장소 루트에서 이 폴더의 build.cjs를 Node로 실행한다. three 0.162.0, esbuild 0.25.5, ffmpeg를 사용했다. 이 빌드에서 index.html이 같은 해시로 재생성되는 것을 확인했다.
