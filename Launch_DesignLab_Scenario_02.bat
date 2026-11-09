@echo off
title Project Chimera - Design Lab Scenario 02 Proving Ground
echo ===================================================================
echo   PROJECT CHIMERA -- DESIGN LAB 3D PROVING GROUND
echo   Scenario 02: Loose Debris, Cantilever Cave-In & Angle of Repose
echo ===================================================================
echo.
echo Launching Godot directly into Scenes/DebrisProvingGround.tscn...
echo Controls:
echo   [SPACE]       Trigger cantilever cave-in / add overburden
echo   [R]           Rebuild quarry cliff and reset scenario
echo   [TAB]         Switch to Scenario 01: Dual Dam Blowout
echo   [Left-Click]  Delete / Mine targeted voxel
echo   [Right-Click] Build / Place selected material
echo   [1 - 6]       Hotbar: 1:Granite 2:Limestone 3:Basalt 4:Sand/Rubble 5:Dirt 6:Water
echo   [P]           Pause / Resume continuous physics simulation
echo   [W/A/S/D]     First-person movement
echo   [F12]         Save proof screenshot
echo   [ESC]         Toggle mouse cursor / Main Menu
echo.

set PATH=%PATH%;C:\Users\para-\chimera_tools\godot;C:\Users\para-\chimera_tools\dotnet
cd /d "%~dp0src\Chimera.Presentation.Godot"
"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "%~dp0src\Chimera.Presentation.Godot" Scenes/DebrisProvingGround.tscn
