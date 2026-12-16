# Windows receiver only. The board is not opened by this build.
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../../../..").Path
$dest=Join-Path $root 'Game/Builds/R7-Encoder-Check'
New-Item -Path $dest -ItemType Directory -Force | Out-Null
$exe=Join-Path $dest 'R7-Encoder.exe'
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$compiler=& $vswhere -latest -products * -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (!$compiler) { throw 'Install the Visual Studio Roslyn compiler.' }
$link=(Resolve-Path "$root/Game/Assets/_Anseong/Runtime/Haptics/GuardBenchLink.cs").Path
$monitor=(Resolve-Path "$PSScriptRoot/EncoderMonitor.cs").Path
& $compiler /nologo /target:winexe /optimize+ /codepage:65001 /define:R7_GUARD_BENCH /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$exe" $link $monitor
if ($LASTEXITCODE) { throw 'Receiver compile failed' }
$check=Start-Process -FilePath $exe -ArgumentList '--test' -WindowStyle Hidden -PassThru -Wait
if ($check.ExitCode) { throw 'Sensor packet tests failed' }
Write-Host "PASS $exe"
