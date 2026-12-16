@echo off
setlocal
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%i"
if not defined VSROOT exit /b 1
call "%VSROOT%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
set "TESTDIR=D:\AnseongBuilds\_R7-Work-v7p2\Tests"
if not exist "%TESTDIR%" mkdir "%TESTDIR%"
pushd "%TESTDIR%" || exit /b 1
cl.exe /nologo /EHsc /O2 /utf-8 /DNOMINMAX /std:c++17 "%~dp0GuardRig.cpp" /Fe:GuardRig.exe || exit /b 1
GuardRig.exe
exit /b %ERRORLEVEL%
