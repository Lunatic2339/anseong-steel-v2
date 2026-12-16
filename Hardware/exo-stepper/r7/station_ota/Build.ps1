# Build only. No flash operations, board access or credentials.
param([Parameter(Mandatory=$true)][ValidateSet('Left','Right')][string]$Hand,[switch]$SensorStatus,[switch]$R8Locked,[switch]$R8Game,
      [string]$OutDir="D:\AnseongBuilds\R7-$Hand-OTA")
$sketch=$Hand.ToLowerInvariant()+'_ota'
$ErrorActionPreference='Stop'
if($R8Game -and ($R8Locked -or $SensorStatus)){throw 'Select one image'}
if($R8Game){
    $OutDir=Join-Path $OutDir 'R8-Game81'
} elseif($R8Locked){
    $OutDir=Join-Path $OutDir 'R8-Locked'
    $SensorStatus=$true
} elseif($SensorStatus){$OutDir=Join-Path $OutDir 'Status-v74'}
$src=Join-Path (Split-Path -Parent $PSScriptRoot) 'guard_bench'
$dest=Join-Path $OutDir $sketch
New-Item -ItemType Directory -Force -Path $dest,"$OutDir\bin","$OutDir\build" | Out-Null
$prefix="#define R7_CHECK_STATION 1" + [Environment]::NewLine + "#define R7_STATION_OTA 1" + [Environment]::NewLine
if($Hand -eq 'Right'){$prefix+="#define R7_CHECK_RIGHT 1"+[Environment]::NewLine}
if($R8Locked){
    $prefix+="#define R8_LOCKED 1"+[Environment]::NewLine
    Copy-Item -LiteralPath "$PSScriptRoot/../../atlas/Contact.h","$PSScriptRoot/../../r8-draft/Preview.h" -Destination $dest -Force
}
if($SensorStatus){
    $prefix+="#define R7_SENSOR_STATUS 1"+[Environment]::NewLine
    Copy-Item -LiteralPath "$PSScriptRoot\SensorStatus.h" -Destination $dest -Force
}
if($R8Game){
    $prefix+="#define R8_GAME 1"+[Environment]::NewLine+"#define R7_SENSOR_STATUS 1"+[Environment]::NewLine
    $game=Join-Path $PSScriptRoot '../../r8-game'
    Copy-Item -LiteralPath "$game/Motion.h","$game/Drive.h","$game/GameStatus.h" -Destination $dest -Force
    [IO.File]::WriteAllText("$dest\$sketch.ino",$prefix+[IO.File]::ReadAllText("$game/Game.ino"))
} else {
    [IO.File]::WriteAllText("$dest\$sketch.ino",$prefix+[IO.File]::ReadAllText("$src\guard_bench.ino"))
}
Copy-Item -LiteralPath "$src\Guard.h","$PSScriptRoot\StationOta.h" -Destination $dest -Force
arduino-cli compile --fqbn esp32:esp32:esp32:PartitionScheme=default --build-path "$OutDir\build" --output-dir "$OutDir\bin" $dest
if($LASTEXITCODE) {throw "$Hand OTA compile failed"}
$bin=Get-Item "$OutDir\bin\$sketch.ino.bin"
if($bin.Length -gt 0x140000) {throw 'Image exceeds OTA slot'}
(Get-FileHash -LiteralPath $bin.FullName).Hash | Set-Content -Encoding ASCII "$OutDir\bin\sha256.txt"
$bin | Select-Object FullName,Length
