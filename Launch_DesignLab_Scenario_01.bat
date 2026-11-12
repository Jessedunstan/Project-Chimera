@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario 01: Dual Dam Blowout (Grand Lacustrine Lake & Canyon Spillway)
echo =====================================================================
echo  Project Chimera: Design Lab 3D Proving Ground
echo  Scenario 01: Dual Dam Blowout (Grand Lacustrine Lake & Canyon Spillway)
echo  (Main Presentation Project - Infinite Seed 1337UL - Real World)
echo =====================================================================
echo.
echo Standard Avatar Controls (Law VIII):
echo   [Click Viewport]  Capture mouse freelook (ESC to release cursor)
echo   [W, A, S, D]      Avatar Locomotion (Walk / Run through real terrain)
echo   [Space]           Jump (authentic gravity & ground clearance)
echo   [Shift]           Sprint (2.5x speed)
echo   [Left-Click]      Mine / strike block
echo   [Right-Click]     Place selected voxel from hotbar
echo   [1 - 9]           Select Hotbar slot (Mouse wheel to cycle)
echo   [V] / [F5]        Toggle Camera: Hero First-Person / Commander Orbit
echo   [T] / [/]         Command Chat (Press [Down Arrow] for categorized menu)
echo   [P]               Pause / unpause simulation
echo   [F12]             Capture High-Resolution Proof Screenshot
echo.

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set "GODOT_BIN=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

echo [Project Chimera] Building C# Presentation assembly...
dotnet build "%~dp0src\Chimera.Presentation.Godot\Chimera.Presentation.Godot.csproj" -c Debug --no-restore
if %ERRORLEVEL% NEQ 0 (
    echo.
    echo [ERROR] C# Solution Build Failed! Check the compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

echo.
echo Launching Godot directly into Scenario 01_hydrology in Infinite Seed World (Seed 1337UL)...
"%GODOT_BIN%" --path "%~dp0src\Chimera.Presentation.Godot" "res://Scenes/InfiniteSeedLabWorld.tscn" -- --scenario 01_hydrology %*