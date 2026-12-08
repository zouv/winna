@echo off
chcp 65001 >nul
setlocal
rem Winna - package: snapshot, build Release, and collect unpack/zip into dist\release\.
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
rem repository-local running instances, builds, and publishes to dist\release\.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\winna.ps1" -Action package
set "CODE=%ERRORLEVEL%"
if %CODE%==0 echo [OK] Unpack folder and zip are under dist\release\
popd
exit /b %CODE%
