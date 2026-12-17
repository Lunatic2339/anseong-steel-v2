# Motion.h의 논리를 PC에서 컴파일해 돌린다(Visual Studio 2022의 C++ 컴파일러). 보드에는 손대지 않는다.
$ErrorActionPreference='Stop'
$vc='C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat'
if(!(Test-Path -LiteralPath $vc)){throw 'Visual Studio 2022 C++ 도구가 없다'}
$out=Join-Path $env:TEMP 'r9-noenc-hosttest'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$src=Join-Path $PSScriptRoot 'MotionTest.cpp'
cmd /c "`"$vc`" >nul 2>nul && cl /nologo /std:c++17 /utf-8 /EHsc /O1 /W3 `"$src`" /Fo:`"$out\\`" /Fe:`"$out\MotionTest.exe`"" | Where-Object { $_ -notmatch 'MotionTest\.cpp$' }
if($LASTEXITCODE){throw '컴파일 실패'}
$prev=[Console]::OutputEncoding
try { [Console]::OutputEncoding=[Text.Encoding]::UTF8; & "$out\MotionTest.exe"; $code=$LASTEXITCODE } finally { [Console]::OutputEncoding=$prev }
exit $code
