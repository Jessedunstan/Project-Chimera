@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario 16: Compute Cluster GPU Occlusion Culling & Volumetric Foliage

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set "GODOT_BIN=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

echo [Project Chimera] Building C# Presentation assembly...
dotnet build "%~dp0Chimera.sln" -c Debug --no-restore
if %ERRORLEVEL% NEQ 0 (
    echo.
    echo [ERROR] C# Solution Build Failed! Check compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

echo Launching Compute Cluster Culling Proving Ground...
"%GODOT_BIN%" --path "%~dp0src\Chimera.Presentation.Godot" "res://Scripts/Scenes/EvolutionaryRobotProvingGround.cs" %*
