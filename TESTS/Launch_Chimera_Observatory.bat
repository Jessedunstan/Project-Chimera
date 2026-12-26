@echo off
setlocal
title Chimera Observatory — Headless Sim Daemon ^& Web Control Center
echo ========================================================================
echo  CHIMERA OBSERVATORY — ALWAYS-ON HEADLESS SIM ^& BOT CONTROL CENTER
echo  Opening http://localhost:7777 in your browser...
echo ========================================================================
set "PATH=C:\Users\para-\chimera_tools\dotnet;%PATH%"
cd /d "%~dp0.."
if %ERRORLEVEL% NEQ 0 exit /b %ERRORLEVEL%
taskkill /F /IM Chimera.Observatory.exe >nul 2>&1
dotnet build "tools\Chimera.Observatory\Chimera.Observatory.csproj" -c Release --nologo
if errorlevel 1 (
    echo [ERROR] Chimera Observatory pre-build failed!
    pause
    exit /b 1
)
start "" "http://localhost:7777"
dotnet run --project "tools\Chimera.Observatory\Chimera.Observatory.csproj" -c Release --no-build -- --port 7777 --bots 10 %*
set "OBS_EXIT=%ERRORLEVEL%"
pause
exit /b %OBS_EXIT%
