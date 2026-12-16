@echo off
setlocal
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -STA -File "%~dp0StartAtlas.ps1" -UnloadedGame -CheckOnly
set "result=%errorlevel%"
pause
exit /b %result%
