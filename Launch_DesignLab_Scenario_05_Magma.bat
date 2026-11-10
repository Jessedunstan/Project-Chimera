@echo off
title Project Chimera - Design Lab Scenario 05 Proving Ground
echo ===================================================================
echo   PROJECT CHIMERA -- DESIGN LAB 3D PROVING GROUND
echo   Scenario 05: Dwarf Fortress Geothermal Magma ^& Steam Explosions
echo ===================================================================
echo.
echo Launching Godot directly into Scenes/MagmaSteamProvingGround.tscn...
echo Controls:
echo   [SPACE]       Blow Sluice Gate (releases elevated water cascade)
echo   [M]           Spawn Magma at targeted cursor voxel
echo   [W]           Spawn Water at targeted cursor voxel
echo   [R]           Rebuild caldera, magma pool ^& sluice gate
echo   [P]           Pause / Resume continuous geothermal simulation
echo   [TAB]         Switch to Scenario 02: Loose Debris
echo   [Left-Click]  Mine targeted block
echo   [Right-Click] Place selected block
echo   [1 - 6]       Hotbar: 1:Granite 2:Basalt 3:Obsidian 4:Magma 5:Water 6:Sand
echo   [W/A/S/D]     First-person movement
echo   [F12]         Save proof screenshot
echo   [ESC]         Toggle mouse cursor / Main Menu
echo.

set PATH=%PATH%;C:\Users\para-\chimera_tools\godot;C:\Users\para-\chimera_tools\dotnet
cd /d "%~dp0src\Chimera.Presentation.Godot"
"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "%~dp0src\Chimera.Presentation.Godot" Scenes/MagmaSteamProvingGround.tscn
