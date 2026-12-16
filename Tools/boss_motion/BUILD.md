# Foundry 재생성

Windows PowerShell에서 저장소 루트를 기준으로 실행한다. Unity 6000.3.26f1과 Git Bash를 사용한다. **`Game/Assets/_Anseong/Art/BossMecha/Foundry.bytes`가 있으면 2절부터** 테스트와 빌드를 할 수 있다. 동작 재생성에는 Blender 5.2.2와 Python 3.10 이상, 영상에는 Python, FFmpeg(`drawtext`, `libx264`), ffprobe와 맑은 고딕 굵게가 필요하다.

## 1. 18개 클립과 Unity 데이터

`pattern01.py`에 첫 검 패턴 원형, `arrival.py`에 전체판의 등장, `travel.py`에 단축판의 등장과 공통 대기·이동·돌진 및 사선 베기 수정 키, `ranged.py`에 원거리 공격, `act_two.py`에 2막 공격, `reactions.py`에 피격·막 전환·엔딩 키가 있다. `support.py`에서 양손의 잡는 위치를 계산한다. `bake.py`의 `carry`가 손을 붙이고 떼는 구간을 정한다. `raise_grip`은 두 번째 내려찍기, `low_grip`은 낮은 돌진에서 두 손이 따라갈 지점과 방향을 정한다. 1부터 세는 30fps 설계 키를 `bake.py`가 기본 `BossMecha.fbx`의 145개 뼈에서 60fps로 다시 계산한다.

**같은 이름의 결과를 덮어쓴다.** 직접 고친 Blender 파일은 별도 이름으로 저장한다. 아래 순서는 첫 검 패턴 `cross`까지 모두 새로 굽는다.

```powershell
$blender = 'C:/Program Files/Blender Foundation/Blender 5.2/blender.exe'
function Invoke-FoundryBlender($scriptFile, $name) {
    & $blender --background --factory-startup --python-exit-code 1 --python "Tools/boss_motion/$scriptFile.py" -- --clip $name @args
    if ($LASTEXITCODE -ne 0) { throw "$name $scriptFile $args" }
}
$clips = 'arrival ready walk back left right boost cross ranged lunge shoulder jump hurt break fall wake clash collapse'.Split(' ')
foreach ($clip in $clips) {
    Invoke-FoundryBlender bake $clip
    Invoke-FoundryBlender check $clip probe quick
    Invoke-FoundryBlender bake $clip plant
    Invoke-FoundryBlender check $clip
}
python Tools/boss_motion/pack.py
if ($LASTEXITCODE -ne 0) { throw 'Foundry pack failed' }
python Tools/boss_motion/pack.py --verify
if ($LASTEXITCODE -ne 0) { throw 'Foundry verification failed' }
foreach ($clip in 'walk','ready','cross','lunge') {
    Invoke-FoundryBlender check_grip $clip
}
```

- `SourceAssets/BossMotion/Foundry/<clip>.blend`에 클립이, `Game/Logs/Foundry/<clip>/`에 검사 기록이 남는다. `probe quick`은 변형된 밑창에서 오차를 재고 `plant`는 `sole-offsets.json`으로 발 위치를 보정한다.
- `verify.json`에서 접지 높이와 수평 오차, 전체 최저점, 손잡이를 제외한 검날과 몸체·왼팔 장비의 교차를 확인한다. 시작과 끝 자세가 다른 `hurt`와 두 판의 등장·막 전환·엔딩은 반복 연결 검사에서 제외한다. 팔다리의 도달 한계 초과는 `reach.json`과 콘솔의 `MAX extension`에서 양수가 있는지 따로 본다. 외장 전체의 상호 관통과 Unity에서 섞이는 자세는 별도 확인이 필요하다.
- `pack.py`는 `take.json`과 `timing.json`에서 뼈·장비의 위치와 회전·방향을 16비트로 양자화하고 피격·반격·연출 시점과 함께 `AS02` 형식의 `Foundry.bytes`로 저장한다. 검 동작 `cross`에는 양손 자세를 포함한 `Game/Logs/Foundry/cross/take.json`을 사용한다. 한 손으로 제작한 첫 시안은 `SourceAssets/BossMotion/01/Pattern01.blend`에 따로 보존한다.
- `pack.py --verify`는 18개 클립의 검사 결과와 프레임 수를 점검하고 다시 계산한 데이터와 Unity 파일의 모든 바이트를 비교한다. 파일을 쓰지 않는다.
- `check_grip.py`는 전진·대기·두 번째 내려찍기·낮은 돌진에서 양쪽 장갑과 검, 왼팔 장비의 접촉을 따로 측정한다. `Game/Logs/Foundry/<clip>/grip.json`을 확인한다. 이 검사는 Blender에서 구운 포즈 기준이며 Unity에서 동작을 섞는 구간은 영상으로 검토한다.
- `pack.py`가 `reactions.tip`을 호출해 `fall`과 `collapse` 후반의 기울기와 무릎 접지를 보정한다. 후반 키나 모델이 바뀌면 `_SUPPORT`와 `_COLLAPSE_LIFT` 높이를 다시 측정한다. `FoundryRig`가 전장 이동, 도약 높이, 검을 놓는 동작 등을 적용한다. 연속 재생과 기존 B07 충돌, 플레이어, 카메라는 Unity에서 확인한다.

`FoundryDuel.FlightHeight`에서 수직 궤적을 계산한다. `FoundryRig.Exhaust`는 등판 양끝을 가슴 기준점으로 변환한다. `FoundryEffects`는 이 지점에서 분사광을 그리며, `BossMotionFoundry.cs`가 시연용 씬 사본에 `Art/Shaders/FoundryExhaust.shader`를 직접 연결한다. 원본 맵에 효과용 오브젝트를 배치하지 않는다.

## 2. 테스트와 Windows 빌드

Unity는 `Game`에서 `Tools/unity-turn.sh`를 거쳐 실행한다. 같은 PowerShell 세션에서 아래 함수를 촬영에도 쓴다.

```powershell
$env:UNITY_WHO = 'motion-make'
$bash = 'C:/Program Files/Git/bin/bash.exe'
function Invoke-FoundryUnity {
    Push-Location Game
    try {
        New-Item -ItemType Directory -Force -Path Logs/Foundry | Out-Null
        & $bash ../Tools/unity-turn.sh -batchmode -projectPath . @args
        if ($LASTEXITCODE -ne 0) { throw "Unity failed ($LASTEXITCODE)" }
    } finally { Pop-Location }
}
Invoke-FoundryUnity -nographics -runTests -testPlatform EditMode -testFilter Anseong.Tests -testResults Logs/Foundry/test.xml -logFile Logs/Foundry/test.log
Invoke-FoundryUnity -quit -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.FoundryVR -logFile Logs/Foundry/build.log
```

전투 규칙만 검사하려면 필터를 `Anseong.Tests.FoundryDuelTests`로 좁힌다. `Game/Logs/Foundry/test.xml`과 `build.log`에서 결과를 확인한다. 빌드는 현재 저장된 전시 씬을 임시 복제하고 원본 타이틀과 영상 전환, 캐릭터를 유지한 채 전투 인계용 FoundryStage를 추가한다. 보스전은 SceneStage.Fight부터 인계한다. 실행 파일은 [D 드라이브의 VR-Foundry](D:/AnseongBuilds/VR-Foundry/Anseong.exe)에 생성한다.

- Quest Link에서 실행 파일을 열어 전체판을 시작한다. 단축판은 실행 인자 `-mode solo -foundryQuick`을 쓴다. [VR 조작법](README.md)을 따른다.
- 기존 VR-Solo의 `title.mp4`, `intro.mp4`, `intro.58.png`와 새 빌드의 StreamingAssets 파일 해시를 비교한다. 실행 로그에서 `[Title]`의 `stereo=True`, 컨트롤러로 시작한 기록, `[Intro]` 영상 준비, `[Foundry VR] Original opening complete`를 순서대로 확인한다.
- `-foundryProbe`는 로딩 상태만 기록하고 종료한다. 창을 숨기면 카메라의 렌더 콜백이 생략될 수 있다. 일반 실행에서 시작 화면과 실제 양안 출력을 확인한다.

## 3. 조종석 촬영과 영상

`FoundryReview`는 자동 플레이를 60Hz로 계산해 30fps로 촬영한다. 그래픽이 필요하므로 `-nographics`를 빼고 실행한다. 기본은 약 2분 13초 분량의 전체판이다.

```powershell
$env:FOUNDRY_FILM = 'yes'
$env:FOUNDRY_WIDE = 'no'
$env:FOUNDRY_QUICK = 'no'
$env:FOUNDRY_FROM = '0'
Invoke-FoundryUnity -force-d3d11 -quit -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.FoundryReview -logFile Logs/Foundry/film-full.log
python Tools/boss_motion/reel.py
```

동일한 씬과 동작의 촬영이 중간에 멈추면 `FOUNDRY_FROM`에 다시 찍을 첫 프레임 번호를 넣는다. 예를 들어 72초부터는 `'2160'`이다. 전투는 처음부터 다시 계산하고 앞에서 이미 저장된 JPEG만 건너뛴다. 이어 찍은 뒤에는 값을 `'0'`으로 되돌린다.

58초 단축판을 따로 촬영할 때는 다음을 실행한다.

```powershell
$env:FOUNDRY_FILM = 'yes'
$env:FOUNDRY_WIDE = 'no'
$env:FOUNDRY_QUICK = 'yes'
Invoke-FoundryUnity -quit -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.FoundryReview -logFile Logs/Foundry/film-short.log
python Tools/boss_motion/reel.py --short
$env:FOUNDRY_QUICK = 'no'
```

| 모드 | 조종석 프레임 폴더 | 출력 영상 |
| --- | --- | --- |
| 전체판 | `Game/Logs/Foundry/long/eye/` | [Foundry_Full.mp4](../../SourceAssets/BossMotion/Foundry/Foundry_Full.mp4) |
| 단축판 | `Game/Logs/Foundry/eye/` | [Foundry_Duel.mp4](../../SourceAssets/BossMotion/Foundry/Foundry_Duel.mp4) |

`reel.py`는 1440×900 JPEG와 상위 폴더의 `eye.tsv`로 한글 안내와 챕터를 포함한 무음 영상을 만든다. 마지막 행의 완료 표시와 인코딩 후 프레임 수를 확인한다. 새로 촬영한 기록의 두 번째 열은 전투 상태이고 마지막 열은 재생할 클립이다. 전체판에서는 `arrival`, `break`, `fall` 상태에 각각 `wake`, `clash`, `collapse`를 쓴다.

전신 촬영은 `FOUNDRY_WIDE=yes`로 `FoundryReview`를 다시 실행하면 `body/`와 `body.tsv`에 따로 저장된다. 일부 장면만 빠르게 보려면 `FOUNDRY_FILM=no`로 실행해 `probe/`를 확인한다.

### 양손 마무리 확인

마지막 동작만 검토할 때는 `FOUNDRY_FILM=yes`, `FOUNDRY_FINISH=yes`, `FOUNDRY_STRIDE=no`로 `FoundryReview`를 실행한다. 마지막 도약부터 정지까지 원래 프레임 번호로 전체판은 `long/finish`, 단축판은 `finish`에 저장한다. 전체 촬영 전에 `FOUNDRY_FINISH=no`로 돌려놓는다.

마지막 반격 입력부터 `FoundryDuel.FinishTime`이 진행된다. `DualStrike`와 같은 충전 시간과 타격 정지를 사용한다. `FoundryPilot`에서 두 손의 목표를 함께 계산하고 `FoundryEffects`가 각 손목과 손가락 관절에 발광과 궤적을 붙인다. `reel.py`에서 충전 시작부터 타격까지 약 60프레임 동안 체력이 유지되고 양손 펀치가 적중할 때 0으로 바뀌는지 확인한다.

### 막 전환과 2막 확인

전체판에서는 `clash` 8초부터 12.2초까지 두 검이 맞물린다. `FoundryPilot`은 조종자 모델의 기존 관절과 팔 솔버를 이용한다. `FoundryFracture`는 기존 검에 절단면 두 개를 적용해 자루와 떨어지는 날을 그린다. `BossMotionFoundry`에서 시연용 씬 사본에 셰이더와 팔 길이 설정을 넣는다.

`FoundryStage.Travel`은 1막 도로에서 서쪽 야드로 전투 기준점을 옮긴다. 2막 기준점은 월드 좌표 (−34, −0.2, 730), 회전 Y 100°다. `eye.tsv`의 좌표는 전투 기준점에 상대적이다. 밀려날 때의 월드 이동과 다음 추진 비행의 추격 거리는 영상에서 확인한다. 장면을 다시 시작할 때는 1막의 기준점을 복원한다.

### 이동과 내려찍기 비교

전체판 촬영 전에 이전 판의 MP4와 같은 촬영에서 나온 `eye.tsv`를 별도 폴더에 복사한다. 전체판 촬영 뒤에 실행할 때는 출력 파일에 새 이름을 지정한다. 이전 영상에는 원래 조종석 영상에 붙인 자막 띠만 잘라낸다. 도착 직전까지 양쪽 모두 30fps 원속도를 유지한다.

```powershell
$films='SourceAssets/BossMotion/Foundry'
python -B Tools/boss_motion/compare_walk.py "$films/Archive/BeforeGait/Foundry_Full.mp4" "$films/Foundry_Full.mp4" -o "$films/Walk_Comparison_New.mp4"
$env:FOUNDRY_FILM='yes'
$env:FOUNDRY_QUICK='no'
$env:FOUNDRY_STRIDE='yes'
try {
    Invoke-FoundryUnity -force-d3d11 -quit -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.FoundryReview -logFile Logs/Foundry/strideDetail.log
} finally { $env:FOUNDRY_STRIDE='no' }
python -B Tools/boss_motion/reel.py --guard
ffmpeg -n -framerate 30 -start_number 123 -i 'Game/Logs/Foundry/long/stride/f%04d.jpg' -frames:v 512 -vf 'scale=in_range=full:out_range=tv,format=yuv420p,setsar=1' -c:v libx264 -crf 18 -movflags +faststart "$films/Foundry_Footwork_New.mp4"
```

`--guard`는 전체판 조종석과 전신의 첫 연계 구간을 한 화면에 나란히 놓는다. 양쪽 촬영 기록이 일치해야 하고 두 폴더에 원본 JPEG가 있어야 한다. [Foundry_GuardReview.mp4](../../SourceAssets/BossMotion/Foundry/Foundry_GuardReview.mp4)에서 0.5배속으로 재생한다.

## 이전 단일 시안 재현

`--clip`을 생략하면 `Game/Logs/BossNew01`과 `SourceAssets/BossMotion/01`을 쓴다. 1절의 `$blender`와 2절의 `Invoke-FoundryUnity`를 정의한 상태에서 진행한다.

```powershell
& $blender --background --factory-startup --python-exit-code 1 --python Tools/boss_motion/bake.py
& $blender --background --factory-startup --python-exit-code 1 --python Tools/boss_motion/check.py -- probe quick
& $blender --background --factory-startup --python-exit-code 1 --python Tools/boss_motion/bake.py -- plant
& $blender --background --factory-startup --python-exit-code 1 --python Tools/boss_motion/check.py
```

`Game/Assets/_Anseong/Editor/BossNewPatternPreview.cs`와 그 `.meta`가 모두 없을 때만 `Tools/boss_motion/Preview.cs.txt`를 해당 `.cs`로 복사한다. 이 촬영 코드는 메모리에서 포즈를 적용한다.

```powershell
Invoke-FoundryUnity -quit -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.NewPatternPreview -logFile Logs/BossNew01/seat.log
python Tools/boss_motion/movies.py cockpit
& $blender --background --factory-startup --python-exit-code 1 --python Tools/boss_motion/studio.py
python Tools/boss_motion/movies.py review
```

`seat.log`에서 누락된 뼈가 없고 600프레임을 저장했는지 확인한다. 601번 키는 처음과 끝의 자세 비교용이다. 같은 600장을 조종석에서 60fps, 전신 비교에서 30fps로 본다. 복사본 해시와 Unity가 만든 메타 파일을 확인하고 이번에 만든 두 파일만 정리한다.
