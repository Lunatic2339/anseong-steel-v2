@echo off
rem N17 winding control - double-click to run. Optional: wind_control.bat COM14
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0wind_control.ps1" %*
if errorlevel 1 pause
