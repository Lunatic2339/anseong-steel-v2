@echo off
if not exist "%~dp0Anseong.exe" (
    echo Place R7-Left.bat next to the R7 Anseong.exe.
    pause
    exit /b 1
)
start "" "%~dp0Anseong.exe" -mode solo -exoLeft tcp://192.168.7.1:3333 -exoLog "%~dp0R7-Left-%RANDOM%.csv"
