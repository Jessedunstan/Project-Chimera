@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario 16: Dwarven Smelting Foundry
echo =====================================================================
echo  Project Chimera: Design Lab 3D Proving Ground
echo  Scenario 16: Dwarven Smelting Foundry & Crucible Metallurgy
echo  (DF Smelting Parity, Flux Slag Scavenging, Forced Bellows Blast & Steel)
echo =====================================================================
echo.
echo Standard Avatar Controls (Law VIII):
echo   [Click Viewport]  Capture mouse freelook (ESC to release cursor)
echo   [W, A, S, D]      Avatar Locomotion (Walk / Run through real terrain)
echo   [Space]           Jump (authentic gravity & ground clearance)
echo   [Shift]           Sprint (2.5x speed)
echo   [Left-Click]      Mine targeted block with Pickaxe
echo   [Right-Click]     Place selected voxel from hotbar
echo   [1 - 5]           Select Hotbar item (Pickaxe, Coal, Hematite, Limestone, Sand)
echo   [E]               Pump Air Blast Bellows (pushes furnace temperature to 1,850K)
echo   [F]               Charge Furnace Hopper (Coal + Hematite + Limestone Flux)
echo   [T]               Tap Upper Slag Notch (drains liquid calcium silicate slag)
echo   [Y]               Tap Bottom Tap-Hole (pours molten Pig Iron / Steel into molds)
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

echo Launching Scenario 16 directly into Godot...
%GODOT_BIN% --path src/Chimera.Presentation.Godot res://Scenes/DwarvenFoundryProvingGround.tscn
