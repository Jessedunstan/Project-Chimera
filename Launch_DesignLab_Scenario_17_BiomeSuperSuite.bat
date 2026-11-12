@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario 17: Biome SuperSuite & Pandora Sky Islands
echo =====================================================================
echo  Project Chimera: Design Lab 3D Proving Ground
echo  Scenario 17: Master Biome SuperSuite, Pandora Sky Islands & Giant Redwoods
echo  (24 Biomes, 5D Climate, Pandora Sky Islands Y=170m, Giant Yggdrasil Trees)
echo =====================================================================
echo.
echo Standard Avatar Controls (Law VIII):
echo   [Click Viewport]  Capture mouse freelook (ESC to release cursor)
echo   [W, A, S, D]      Avatar Locomotion (Walk / Run through real terrain)
echo   [Space]           Jump (authentic gravity & ground clearance)
echo   [Shift]           Sprint (2.5x speed)
echo   [Left-Click]      Mine targeted block with Pickaxe
echo   [Right-Click]     Place selected voxel from hotbar
echo   [1]               Teleport to Surface Plains & Dwarven Mining Fortress
echo   [2]               Teleport to Mountain Giant Redwood Canopy Grove
echo   [3]               Teleport to Pandora Floating Sky Island Plateau (Y=170m)
echo   [4]               Teleport to Cavern Layer 1 Spore Forest & Troglodyte Burrow
echo   [5]               Teleport to Subterranean Luminescent Crystal Grotto
echo   [V] / [F5]        Toggle Camera: Hero First-Person / Commander Orbit
echo   [F12]             Capture High-Resolution Proof Screenshot
echo.

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set "GODOT_BIN=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

echo [Project Chimera] Building C# Presentation assembly...
dotnet build "%~dp0src\Chimera.Presentation.Godot\Chimera.Presentation.Godot.csproj" -c Debug --no-restore
if %ERRORLEVEL% NEQ 0 (
    echo.
    echo [ERROR] C# Solution Build Failed! Check compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

echo Launching Scenario 17 directly into Godot...
%GODOT_BIN% --path src/Chimera.Presentation.Godot res://Scenes/BiomeSuperSuiteProvingGround.tscn
