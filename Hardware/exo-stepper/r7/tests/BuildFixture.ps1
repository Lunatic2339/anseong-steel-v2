# Compile only. The standard sketch is G7 unless the fixture definition is present.
param([switch]$Quarter)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dest=Join-Path $root $(if ($Quarter) {'private/quarter90_v53'} else {'private/fixture80_v53'})
$define=if ($Quarter) {'R7_UNLOADED_QUARTER'} else {'R7_GUARDED_FIXTURE_80'}
$sketch=Join-Path $dest 'guard_bench'
$bin=Join-Path $dest 'bin'
New-Item -ItemType Directory -Force -Path $sketch,$bin | Out-Null
$src=Get-Content -LiteralPath "$root/guard_bench/guard_bench.ino" -Encoding UTF8 -Raw
[IO.File]::WriteAllText("$sketch/guard_bench.ino","#define $define 1"+[Environment]::NewLine+$src)
Copy-Item -LiteralPath "$root/guard_bench/Guard.h" -Destination $sketch
& arduino-cli compile --fqbn esp32:esp32:esp32 --output-dir $bin $sketch
if ($LASTEXITCODE) { throw 'Fixture build failed' }
Get-FileHash -LiteralPath "$bin/guard_bench.ino.bin"
