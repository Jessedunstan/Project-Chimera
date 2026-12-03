@echo off
title Chimera Observatory — Headless Sim Daemon & Web Control Center
echo ========================================================================
echo  CHIMERA OBSERVATORY — ALWAYS-ON HEADLESS SIM & BOT CONTROL CENTER
echo  Opening http://localhost:7777 in your browser...
echo ========================================================================
cd /d "C:\Users\para-\Documents\antigravity\Project Chimera"
dotnet build "tools\Chimera.Observatory\Chimera.Observatory.csproj" -c Release --nologo
if errorlevel 1 (
    echo [ERROR] Chimera Observatory pre-build failed!
    pause
    exit /b 1
)
start "" "http://localhost:7777"
dotnet run --project "tools\Chimera.Observatory\Chimera.Observatory.csproj" -c Release --no-build -- --port 7777 --bots 10
pause
