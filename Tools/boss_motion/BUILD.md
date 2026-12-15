# 첫 검 패턴 시안 재생성

Windows, Blender 5.2.2, Unity 6000.3.26f1, Python, FFmpeg와 ffprobe를 사용한다. 시작 위치는 저장소 뿌리다. 렌더링하면 `SourceAssets/BossMotion/01`의 같은 이름을 덮어쓴다. 직접 편집한 Blender 파일은 별도 이름으로 저장한다.

## 키와 리깅

`pattern01.py`의 POSES와 STEP은 30fps 기준 설계 키다. `bake.py`가 중간 시점마다 다시 관절을 풀어 60fps로 굽는다. 601번은 첫 자세로 돌아왔는지 검사하는 키다. 영상은 1~600번을 사용한다.

```powershell
$blender = 'C:/Program Files/Blender Foundation/Blender 5.2/blender.exe'
& $blender --background --factory-startup --python-exit-code 1 --python Tools/boss_motion/bake.py
& $blender --background --factory-startup --python-exit-code 1 --python Tools/boss_motion/check.py -- probe quick
& $blender --background --factory-startup --python-exit-code 1 --python Tools/boss_motion/bake.py -- plant
& $blender --background --factory-startup --python-exit-code 1 --python Tools/boss_motion/check.py
```

첫 실행은 초안을 만든다. probe는 변형된 밑창에서 접지 오차를 측정하고 plant는 그 결과를 반영한다. 마지막 검사는 원본과 장비를 포함한 끝 자세 차이, 바닥 높이, 발을 딛는 동안 밑창 중심의 수평 이동, 손잡이를 제외한 검날과 보스 및 왼팔 장비의 삼각형 교차를 측정한다. 결과는 `Game/Logs/BossNew01/verify.json`에 저장한다. 팔꿈치와 몸통 등 모든 외장 사이의 충돌을 검사하는 도구는 아니다.

## 조종석과 전신 영상

`Preview.cs.txt`는 임시 촬영용 코드다. 대상 경로에 기존 파일이나 메타 파일이 없을 때만 `Game/Assets/_Anseong/Editor/BossNewPatternPreview.cs`에 복사한다. Unity는 프로젝트 안에서 차례를 받아 실행한다.

```powershell
Set-Location Game
$env:UNITY_WHO = 'motion-make'
& 'C:/Program Files/Git/bin/bash.exe' ../Tools/unity-turn.sh -batchmode -projectPath . -quit -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.NewPatternPreview -logFile Logs/BossNew01/seat.log
Set-Location ..
```

촬영 직후 로그에서 누락된 뼈가 없고 600프레임을 저장했으며 종료 코드가 0인지 확인한다. 복사본의 해시와 Unity가 생성한 메타 파일을 확인한 뒤 이번에 만든 임시 두 파일만 정리한다. 촬영 코드는 메모리에서 포즈를 적용하며 콘솔의 자동 전투 판정을 사용하지 않는다. 실제 플레이용 애니메이터와 접촉 판정은 별도로 확인해야 한다.

```powershell
python Tools/boss_motion/movies.py cockpit
& $blender --background --factory-startup --python-exit-code 1 --python Tools/boss_motion/studio.py
python Tools/boss_motion/movies.py review
```

전신 촬영은 같은 Blender 키를 고정 카메라에서 렌더링한다. 비교 영상은 프레임을 추가하지 않고 양쪽 600장을 초당 30장씩 보여준다. 조종석 원속도 영상과 0.5배속 비교 영상을 모두 확인한다.
