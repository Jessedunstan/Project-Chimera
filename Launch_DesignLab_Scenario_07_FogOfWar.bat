@echo off
setlocal
cd /d "%~dp0"
echo =====================================================================
echo  Project Chimera: Design Lab Proving Ground Scenario 07
echo  3D Subterranean Fog of War, LOS Raycasting & Anti-Cheat Occlusion
echo =====================================================================

set GODOT_BIN="C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

if not exist %GODOT_BIN% (
    echo Error: Godot binary not found at %GODOT_BIN%
    pause
    exit /b 1
)

echo Launching Scenario 07 directly into Godot...
%GODOT_BIN% --path src/Chimera.Presentation.Godot res://Scenes/FogOfWarProvingGround.tscn %*
