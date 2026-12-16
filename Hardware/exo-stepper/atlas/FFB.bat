@echo off
setlocal
pwsh.exe -NoLogo -NoProfile -File "%~dp0StartAtlas.ps1"
if errorlevel 1 pause
