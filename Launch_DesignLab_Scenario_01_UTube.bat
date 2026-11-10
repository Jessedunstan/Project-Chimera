@echo off
title Project Chimera - Design Lab Scenario 02: Pressurized U-Tube Siphon Fountain
echo ===================================================================
echo   PROJECT CHIMERA -- DESIGN LAB 3D PROVING GROUND
echo   Scenario 02: The Pressurized U-Tube Siphon Fountain
echo   (Subterranean Conduit Head Pressure forces Upward Jet Spout)
echo ===================================================================
echo.
echo Launching Godot directly into Scenes/DesignLabWorld.tscn --scenario=2...
echo Controls:
echo   [F1 - F3]     Direct Scenario Jump (1:Dam, 2:U-Tube, 3:Silt Farm)
echo   [+] / [-]     Cycle Scenarios forward / backward
echo   [Left-Click]  Delete / Mine targeted voxel
echo   [Right-Click] Build / Place selected material
echo   [1 - 6]       Hotbar: 1:Granite 2:Dirt 3:Wood 4:Basalt 5:Limestone 6:Water
echo   [P]           Pause / Resume continuous 10Hz fluid simulation
echo   [R]           Reset scenario
echo   [W/A/S/D]     First-person hero movement
echo   [SPACE]       Jump
echo   [Shift]       Sprint
echo   [F12]         Save proof screenshot
echo   [F5]          Toggle Hero / Commander camera
echo   [ESC]         Toggle mouse cursor
echo.

set PATH=%PATH%;C:\Users\para-\chimera_tools\godot;C:\Users\para-\chimera_tools\dotnet
cd /d "%~dp0src\Chimera.Presentation.Godot"
"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "%~dp0src\Chimera.Presentation.Godot" Scenes/DesignLabWorld.tscn --scenario=2
