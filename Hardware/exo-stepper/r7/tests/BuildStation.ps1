# Compile the combined station on D:. Does not open any serial port or upload.
param([string]$BuildRoot='D:/AnseongBuilds')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dest=Join-Path $BuildRoot 'R7-Check-v6p2/ESP32'
$sketch=Join-Path $dest 'guard_bench'
$work=Join-Path $BuildRoot '_R7-Work-v6p2/Arduino'
$bin=Join-Path $work 'bin'
New-Item -ItemType Directory -Force -Path $sketch,$bin,"$dest/bin" | Out-Null
$src=Get-Content -LiteralPath "$root/guard_bench/guard_bench.ino" -Encoding UTF8 -Raw
[IO.File]::WriteAllText("$sketch/guard_bench.ino","#define R7_CHECK_STATION 1"+[Environment]::NewLine+$src)
Copy-Item -LiteralPath "$root/guard_bench/Guard.h" -Destination $sketch
& arduino-cli compile --fqbn esp32:esp32:esp32 --build-path "$work/build" --output-dir $bin $sketch
if ($LASTEXITCODE) { throw 'Station compile failed' }
foreach ($ext in 'bin','partitions.bin','bootloader.bin') {
    Copy-Item -LiteralPath "$bin/guard_bench.ino.$ext" -Destination "$dest/bin"
}
$digest=(Get-FileHash -LiteralPath "$dest/bin/guard_bench.ino.bin").Hash
[IO.File]::WriteAllText("$dest/SHA256.txt","$digest  bin/guard_bench.ino.bin")
Get-Item "$dest/bin/guard_bench.ino.bin" | Select-Object Name,Length
Write-Host $digest
