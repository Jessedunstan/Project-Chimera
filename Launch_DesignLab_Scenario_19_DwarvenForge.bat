@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario 14: In-World Physical Workstations & Dwarven Tool Forging
echo =====================================================================
echo  Project Chimera: Design Lab 3D Proving Ground
echo  Scenario 14: In-World Physical Workstations & Dwarven Tool Forging
echo  (Anvil, Forge Hearth, Quench Trough, Sandstone Grindstone)
echo =====================================================================
echo.
echo Standard Avatar Controls (Law VIII):
echo   [Click Viewport]  Capture mouse freelook (ESC to release cursor)
echo   [W, A, S, D]      Avatar Locomotion (Walk / Run through workshop)
echo   [Space]           Jump (authentic gravity & ground clearance)
echo   [Shift]           Sprint (2.5x speed)
echo   [Left-Click]      Hammer Strike Anvil / Heat Ingot / Quench Trough / Grindstone
echo   [Right-Click]     Place selected voxel from hotbar
echo   [1 - 9]           Select Hotbar slot (1: Smithing Hammer, 2: Steel Ingot, etc.)
echo   [V] / [F5]        Toggle Camera: Hero First-Person / Commander Orbit
echo   [T] / [/]         Command Chat
echo   [P]               Pause / unpause simulation
echo   [R]               Reset Workpiece to cold raw iron ingot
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
echo Launching Godot directly into Scenario 14: Dwarven Forge Proving Ground...
"%GODOT_BIN%" --path "%~dp0src\Chimera.Presentation.Godot" "res://Scenes/DwarvenForgeProvingGround.tscn" %*
