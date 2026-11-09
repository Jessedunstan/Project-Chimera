@echo off
title Chimera Design Lab - Scenario 01 Proving Ground
echo ===================================================================
echo   PROJECT CHIMERA -- DESIGN LAB 3D PROVING GROUND
echo   Scenario 01: Dual Dam Blowout (4m Water Head vs Dirt & Granite)
echo ===================================================================
echo.
echo Launching Godot directly into Scenes/DesignLabWorld.tscn...
echo Controls in testbed:
echo   [Left-Click]  Delete / Mine targeted voxel (water flows into hole naturally!)
echo   [Right-Click] Build / Place selected material (holds back or channels water)
echo   [1 - 6]       Hotbar: 1:Granite 2:Dirt 3:Wood 4:Basalt 5:Limestone 6:Water
echo   [P]           Pause / Resume continuous 10Hz fluid simulation
echo   [R]           Reset dam & refill reservoir
echo   [W/A/S/D]     First-person movement
echo   [SPACE]       Jump
echo   [Shift]       Sprint
echo   [F12]         Save proof screenshot
echo   [F5]          Toggle Hero / Commander camera
echo   [ESC]         Toggle mouse cursor
echo.

set PATH=%PATH%;C:\Users\para-\chimera_tools\godot;C:\Users\para-\chimera_tools\dotnet
cd /d "%~dp0..\..\src\Chimera.Presentation.Godot"
"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "%~dp0..\..\src\Chimera.Presentation.Godot" Scenes/DesignLabWorld.tscn
