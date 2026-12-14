@echo off
cd /d "%~dp0"
if not exist "publish\LiveRomaji.exe" (
    echo Not built yet. Run start.bat first.
    pause & exit /b 1
)
start "" "publish\LiveRomaji.exe"