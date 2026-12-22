@echo off
chcp 65001 >nul
setlocal
rem Winna - package: snapshot, build Release and Debug packages into dist\release\ and dist\dev\.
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
rem The PowerShell script snapshots existing artifacts, prompts before closing
rem repository-local running instances, builds, and publishes to dist\release\ and dist\dev\.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\winna.ps1" -Action package
set "CODE=%ERRORLEVEL%"
popd
if "%CODE%"=="0" (
    echo [OK] Unpack folder and zip are under dist\release\; debug zip is under dist\dev\
    exit /b 0
)
if "%CODE%"=="2" (
    echo [INFO] Package cancelled; the running app was left alone.
) else (
    echo [ERROR] Package failed with code %CODE%.
)
if not "%WINNA_NO_PAUSE%"=="1" pause >nul
exit /b %CODE%
