@echo off
setlocal
pwsh.exe -NoProfile -NoLogo -File "%~dp0StartAtlas.ps1" -CheckOnly
pause
