@echo off
setlocal EnableExtensions
title LiveRomaji - rebuild
cd /d "%~dp0"

call :check_sdk
if defined HAS_SDK goto :stop_old
echo [ERROR] No .NET SDK (8+). Install: winget install Microsoft.DotNet.SDK.8 -e
pause & exit /b 1

:stop_old
echo [1/4] Stopping any running LiveRomaji...
taskkill /f /im LiveRomaji.exe >nul 2>nul

echo [2/4] Deleting old build...
if exist "publish" rmdir /s /q "publish"

echo [3/4] Generating logo + building (Release, win-x64)...
powershell -NoProfile -ExecutionPolicy Bypass -File "make_icon.ps1"
dotnet publish "src\LiveRomaji.csproj" -c Release -r win-x64 --self-contained false -o "publish" --nologo -v minimal
if errorlevel 1 goto :build_fail
if not exist "publish\LiveRomaji.exe" goto :build_fail

echo [4/4] Starting...
start "" "publish\LiveRomaji.exe"
exit /b 0

:build_fail
echo [ERROR] Build failed - see messages above.
pause & exit /b 1

:check_sdk
set "HAS_SDK="
for /f "tokens=1" %%v in ('dotnet --list-sdks 2^>nul ^| findstr /r /c:"^[89]\." /c:"^[1-9][0-9]\."') do set "HAS_SDK=1"
exit /b 0