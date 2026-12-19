# 안성제철 | VR 메카 전투 v4

제철소를 배경으로 거대 메카를 조종하는 1인용 VR 캡스톤 게임입니다. 양손 컨트롤러로 방패를 들고 검을 휘두르거나 주먹을 뻗어 보스와 싸웁니다. 전시용 PC에서는 양팔의 ESP32 모터 장치가 동작에 맞춰 줄을 감고 풉니다.

| 찾는 항목 | 위치 |
| --- | --- |
| Unity 프로젝트 | [Game](Game) · [공용 패키지](Packages/com.anseong.foundation) |
| 게임 코드 | [보스전과 조작](Game/Assets/_Anseong/Runtime/Skirmish) · [모터 연동](Game/Assets/_Anseong/Runtime/Haptics) |
| Windows VR 빌드 | [BossMotionFoundry.cs](Game/Assets/_Anseong/Editor/BossMotionFoundry.cs)의 `FoundryVR()` |
| 실행 스크립트와 좌우 보드 펌웨어 | [r9-noenc](Hardware/exo-stepper/r9-noenc) · [공용 OTA 코드](Hardware/exo-stepper/r7/station_ota/StationOta.h) |

## 전시용 PC에서 실행

이미 v4가 설치돼 있다면 다시 빌드하거나 보드 펌웨어를 새로 올릴 필요가 없습니다.

1. VR 헤드셋과 양손 컨트롤러를 준비하고 PC와 양쪽 보드를 전시용 무선 네트워크에 연결합니다.
2. `D:\AnseongBuilds\VR-ATLAS-R90-NoEnc-Combined-v4\PlayFull.bat`을 실행합니다. 양쪽 보드 확인이 끝나면 게임과 관람용 전체 화면이 열립니다.
3. 격납고에서 한쪽 컨트롤러의 빛줄기로 **게임 시작**을 가리키고 그 손의 버튼을 누릅니다.
4. 팔 길이를 보정한 뒤 홀로그램 보스의 가로베기를 방패로 막고, 검과 주먹으로 직접 맞혀 봅니다.

게임을 열지 않고 보드 응답만 확인하려면 `Anseong.exe`가 있는 폴더에서 다음 명령을 실행합니다.

```powershell
powershell.exe -NoProfile -File .\StartPlay.ps1 -CheckOnly
```

연결에 실패하면 양쪽 보드의 전원, PC의 무선 어댑터 이름, 아래 설정 파일의 위치를 확인하세요. [ReadSensor.ps1](Hardware/exo-stepper/r9-noenc/ReadSensor.ps1)은 기본적으로 `Wi-Fi 2`를 사용합니다. [StartPlay.ps1](Hardware/exo-stepper/r9-noenc/StartPlay.ps1)은 양쪽 보드에서 `9.0P` 응답을 기다립니다.

## 모터 설정과 복구

실행 스크립트는 게임을 어느 폴더에 빌드하든 아래 경로에서 보드 주소와 인증 정보를 읽습니다.

```text
D:\AnseongBuilds\
├── R7-Left-OTA\Private\
│   ├── left.json
│   └── n17-left.dpapi
└── R7-Right-OTA\Private\
    ├── right.json
    └── n17-right.dpapi
```

[전시용 PC 설정 백업](Hardware/exo-stepper/r9-noenc/backup/playfull-v4.zip.fernet)은 위 네 파일을 ZIP으로 묶고 Fernet으로 암호화한 파일입니다. **복구 키와 원본 설정은 공개 저장소에 올리지 마세요.** 복구 키는 전시용 PC에 별도로 보관합니다.

`.dpapi` 파일은 [Windows 계정과 PC에 연결된 데이터 보호 기능](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata)을 사용합니다. 다른 PC로 옮기거나 Windows를 재설치한 경우 백업 압축을 풀어도 보드 인증을 다시 설정해야 할 수 있습니다.

## 소스에서 v4 빌드

Windows에 Git LFS와 Unity **6000.3.26f1**의 Windows 빌드 지원을 설치하세요. 저장소 루트의 `Packages`도 필요하므로 전체 저장소를 받습니다.

```powershell
git lfs install
git clone --branch main https://github.com/Lunatic2339/anseong-steel-v2.git
cd anseong-steel-v2
git lfs pull
```

Unity Hub에서 열 때는 `Game` 폴더를 선택합니다. 아래 명령은 해당 프로젝트의 에디터를 닫은 상태에서 **저장소 루트**에서 실행합니다. Unity 설치 위치가 다르면 첫 줄을 수정하세요.

```powershell
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.26f1\Editor\Unity.exe'
$project = (Resolve-Path '.\Game').Path
$out = Join-Path $project 'Builds\PlayFull-v4'
$env:ANSEONG_CINEMA = '1'
$env:ANSEONG_FOUNDRY_OUT = $out
$log = Join-Path $env:TEMP 'Anseong-PlayFull-v4-build.log'

& $unity -batchmode -quit -projectPath $project -buildTarget Win64 `
    -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.FoundryVR `
    -logFile $log | Out-Null
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath "$out\Anseong.exe")) {
    throw "Unity 빌드 실패. 로그를 확인하세요. $log"
}

$launcher = '.\Hardware\exo-stepper\r9-noenc'
foreach ($file in 'PlayFull.bat', 'StartPlay.ps1', 'ReadSensor.ps1') {
    Copy-Item -LiteralPath (Join-Path $launcher $file) -Destination $out -Force
}
```

빌드가 끝나면 `Game\Builds\PlayFull-v4\PlayFull.bat`을 실행합니다. 위의 복사 단계가 있어야 모터 연결용 스크립트 3개가 `Anseong.exe` 옆에 놓입니다. 시작 영상이 누락된 경우 [StreamingAssets](Game/Assets/StreamingAssets)의 `intro.mp4`가 Git LFS 포인터 대신 실제 영상으로 내려왔는지 확인하세요.

## 펌웨어와 검증 범위

좌우 보드는 [Play.ino](Hardware/exo-stepper/r9-noenc/Play.ino)를 공유합니다. [Build.ps1](Hardware/exo-stepper/r9-noenc/Build.ps1)은 `-Hand Left` 또는 `-Hand Right`로 대상을 구분하며 Arduino CLI와 ESP32 Arduino 코어 `3.3.12`를 사용합니다. 게임 빌드와 펌웨어 업로드는 별도 작업입니다.

[v4 소스 커밋](https://github.com/Lunatic2339/anseong-steel-v2/commit/35cc35756c97a42f63326c064704384830ae7f98)을 Unity로 다시 컴파일해 전시용 빌드의 게임 DLL 7개와 대조했습니다. 메서드 3,895개의 실행 코드가 일치했고, 보스전·굴절 효과·검 자세 관련 EditMode 테스트 64개가 통과했습니다. 이 대조에는 전체 그래픽 에셋의 재빌드나 VR 헤드셋·모터 실기 시험은 포함되지 않았습니다.

## 개발 자료

[Z1 협동 프로토타입](docs/z1-coop-prototype.md) · [35m 맵 제작 기록](docs/planning/map-unity-build.md) · [기획 문서](docs/planning/START-HERE.md) · [기존 코드 검토](docs/code-reuse-review.md) · [소스 출처](docs/source-manifest.json)
