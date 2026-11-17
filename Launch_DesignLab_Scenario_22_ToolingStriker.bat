@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario 22: In-World Tooling, Anvil Forging and Kinetic Striker Workshop
echo =====================================================================
echo  Project Chimera: Design Lab 3D Proving Ground
echo  Scenario 22: In-World Tooling, Anvil Forging and Kinetic Striker Workshop
echo  (Main Presentation Project - Universal Seed 237483ft5v57684 - Real World)
echo =====================================================================
echo.

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set "GODOT_BIN=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

echo [Project Chimera] Building C# Presentation assembly...
dotnet build "%~dp0src\Chimera.Presentation.Godot\Chimera.Presentation.Godot.csproj" -c Debug --no-restore
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Presentation build failed. Aborting launcher.
    pause
    exit /b %ERRORLEVEL%
)

echo [Project Chimera] Launching Scenario 22 In-World Tooling Workshop...
start "" "%GODOT_BIN%" --path "%~dp0src\Chimera.Presentation.Godot" res://Scenes/InfiniteSeedLabWorld.tscn -- --scenario 22_tooling_and_striker
