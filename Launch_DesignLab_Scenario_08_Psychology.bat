@echo off
setlocal
cd /d "%~dp0"
echo =====================================================================
echo  Project Chimera: Design Lab Proving Ground Scenario 08
echo  Cavern Claustrophobia, Subterranean Acclimation ^& Spatial Psychology
echo =====================================================================

set GODOT_BIN="C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

if not exist %GODOT_BIN% (
    echo Error: Godot binary not found at %GODOT_BIN%
    pause
    exit /b 1
)

echo Launching Scenario 08 directly into Godot...
%GODOT_BIN% --path src/Chimera.Presentation.Godot res://Scenes/CavernClaustrophobiaProvingGround.tscn %*
