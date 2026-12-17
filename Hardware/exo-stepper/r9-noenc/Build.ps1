# 착용판 9.0P의 따로 둔 판(r9-noenc: 엔코더 없이 감기 + 다른 팔 값 빌리기) 빌드. 보드에는 손대지 않는다.
# 빌드 폴더는 원래 판(r9-play)과 같이 쓴다(따로 두면 ESP32 코어부터 다시 컴파일해 30분 넘게 걸린다). 결과 폴더(R9-NoEnc\bin)만 따로다.
# -Flip: 켤 때의 감는 방향을 반대로 한 것을 만든다(결과 이름 끝에 _flip). 엔코더 없는 팔이 푸는 쪽으로 돌 때 쓴다.
param([Parameter(Mandatory=$true)][ValidateSet('Left','Right')][string]$Hand,
      [string]$OutRoot="D:\AnseongBuilds\R7-$Hand-OTA",[switch]$Flip)
$ErrorActionPreference='Stop'
$side=$Hand.ToLowerInvariant()
# 두 손이 빌드 폴더 하나를 같이 쓴다: 손을 바꿔도 다시 컴파일하는 것은 스케치뿐이다.
$out='D:\AnseongBuilds\R7-Left-OTA\R9-Play'
$sketch='left_ota'
$dest=Join-Path $out $sketch
$bin=Join-Path $OutRoot "R9-NoEnc\bin\${side}_ota$(if($Flip){'_flip'}).ino.bin"
New-Item -ItemType Directory -Force -Path $dest,"$out\out","$out\build",(Split-Path $bin) | Out-Null
$nl=[Environment]::NewLine
$prefix="#define R7_CHECK_STATION 1$nl#define R7_STATION_OTA 1$nl#define R8_GAME 1$nl#define R7_SENSOR_STATUS 1$nl"
if($Hand -eq 'Right'){$prefix+="#define R7_CHECK_RIGHT 1$nl"}
if($Flip){$prefix+="#define R9_FLIP 1$nl"}
[IO.File]::WriteAllText("$dest\$sketch.ino",$prefix+[IO.File]::ReadAllText("$PSScriptRoot\Play.ino"))
Copy-Item -LiteralPath "$PSScriptRoot\Motion.h","$PSScriptRoot\Drive.h","$PSScriptRoot\GameStatus.h" -Destination $dest -Force
# 와이파이와 무선 업데이트는 기존 것을 그대로 쓰고 판 이름만 바꾼다.
$ota=[IO.File]::ReadAllText("$PSScriptRoot\..\r7\station_ota\StationOta.h")
$old='constexpr char version[]="8.2G";'
if(!$ota.Contains($old)){throw 'StationOta.h가 바뀌었다'}
[IO.File]::WriteAllText("$dest\StationOta.h",$ota.Replace($old,'constexpr char version[]="9.0P";'))
# 보드에 올라가 있는 것과 같은 ESP32 Arduino 3.3.12로만 빌드한다(4.0.0이 같이 깔려 있으면 그쪽이 잡힌다).
$real=Join-Path $env:LOCALAPPDATA 'Arduino15'
$pin='D:\AnseongBuilds\_arduino-3312'
if(!(Test-Path "$pin\packages\esp32\hardware\esp32\3.3.12\platform.txt")){
    New-Item -ItemType Directory -Force -Path "$pin\packages\esp32\hardware\esp32" | Out-Null
    foreach($pair in @(@("$pin\packages\builtin","$real\packages\builtin"),
                       @("$pin\packages\esp32\tools","$real\packages\esp32\tools"),
                       @("$pin\packages\esp32\hardware\esp32\3.3.12","$real\packages\esp32\hardware\esp32\3.3.12"))){
        if(!(Test-Path $pair[0])){ New-Item -ItemType Junction -Path $pair[0] -Target $pair[1] | Out-Null }
    }
    Copy-Item "$real\package_index.json","$real\package_esp32_index.json" -Destination $pin -Force -ErrorAction SilentlyContinue
}
$env:ARDUINO_DIRECTORIES_DATA=$pin
$log="$out\compile.log"
cmd /c "arduino-cli compile --fqbn esp32:esp32:esp32:PartitionScheme=default --build-path `"$out\build`" --output-dir `"$out\out`" `"$dest`" > `"$log`" 2>&1"
$code=$LASTEXITCODE
$env:ARDUINO_DIRECTORIES_DATA=$null
Get-Content $log | Where-Object { $_ -match 'error|Sketch uses|Global variables' } | Select-Object -First 30
if($code){throw "$Hand 컴파일 실패: $log"}
$used=(Get-Content "$out\build\build.options.json" -Raw)
if($used -notmatch 'esp32\\\\3\.3\.12'){throw '3.3.12로 빌드되지 않았다'}
Copy-Item -LiteralPath "$out\out\$sketch.ino.bin" -Destination $bin -Force
$made=Get-Item -LiteralPath $bin
if($made.Length -gt 0x140000){throw '무선 업데이트 칸보다 크다'}
"$Hand  $($made.FullName)  $($made.Length)바이트"
