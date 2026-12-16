# Build only. No flash operations, board access or credentials.
param([string]$OutDir='D:\AnseongBuilds\R7-Left-OTA')
$ErrorActionPreference='Stop'
$src=Join-Path (Split-Path -Parent $PSScriptRoot) 'guard_bench'
$dest=Join-Path $OutDir 'left_ota'
New-Item -ItemType Directory -Force -Path $dest,"$OutDir\bin","$OutDir\build" | Out-Null
$prefix="#define R7_CHECK_STATION 1" + [Environment]::NewLine + "#define R7_LEFT_OTA 1" + [Environment]::NewLine
[IO.File]::WriteAllText("$dest\left_ota.ino",$prefix + [IO.File]::ReadAllText("$src\guard_bench.ino"))
Copy-Item -LiteralPath "$src\Guard.h","$PSScriptRoot\LeftOta.h" -Destination $dest -Force
arduino-cli compile --fqbn esp32:esp32:esp32:PartitionScheme=default --build-path "$OutDir\build" --output-dir "$OutDir\bin" $dest
if($LASTEXITCODE) {throw 'Left OTA compile failed'}
$bin=Get-Item "$OutDir\bin\left_ota.ino.bin"
if($bin.Length -gt 0x140000) {throw 'Image exceeds OTA slot'}
(Get-FileHash -LiteralPath $bin.FullName).Hash | Set-Content -Encoding ASCII "$OutDir\bin\sha256.txt"
$bin | Select-Object FullName,Length
