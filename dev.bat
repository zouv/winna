@echo off
chcp 65001 >nul
setlocal
rem Winna - dev: build and run the desktop app from this repository.
rem A running app instance from this repository is force-closed before the build.
pushd "%~dp0"
if errorlevel 1 exit /b 1
where dotnet >nul 2>&1
if errorlevel 1 (
    echo [ERROR] .NET SDK 10 is required. Install it from https://dotnet.microsoft.com/download
    popd & exit /b 1
)
where powershell >nul 2>&1
if errorlevel 1 (
    echo [ERROR] Windows PowerShell is required.
    popd & exit /b 1
)
echo [INFO] Closing any running instance from this repository...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\winna.ps1" -Action dev
set "CODE=%ERRORLEVEL%"
popd
if "%CODE%"=="0" exit /b 0
echo.
echo [ERROR] Dev exited with code %CODE%.
echo Check the messages above, then press any key to close this window.
if not "%WINNA_NO_PAUSE%"=="1" pause >nul
exit /b %CODE%
