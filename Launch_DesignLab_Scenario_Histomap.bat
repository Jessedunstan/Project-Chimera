@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario: Synoptic Histomap & 3D Chronology Engine
echo =====================================================================
echo  Project Chimera: Design Lab 3D Proving Ground
echo  Scenario: Synoptic Histomap & 3D Chronology Engine
echo  (Sparks 1931 Streamgraph, 4-Tier Semantic Zoom & 3D Spatial Spotlight)
echo =====================================================================
echo.
echo Histomap & Avatar Controls (Law VIII):
echo   [Left-Click Drag] Pan Timeline Horizontally across World History
echo   [Mouse Wheel]     Semantic Zoom (Millennium - Century - Year - MicroTick)
echo   [Ctrl + Wheel]    Modulate NPC Lifelines Opacity Fader
echo   [Alt + Wheel]     Modulate Civilizational Streamgraph Opacity Fader
echo   [Click Pin / 1-7] 3D Spatial Spotlight on Event (e.g. Battle Ear Sever)
echo   [Space]           60Hz Battle MicroTick Playback
echo   [V]               Toggle Camera / Free Avatar Locomotion
echo   [F12]             Capture High-Resolution Proof Screenshot
echo.

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set "GODOT_BIN=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

echo [Project Chimera] Building C# Presentation assembly...
dotnet build "%~dp0src\Chimera.Presentation.Godot\Chimera.Presentation.Godot.csproj" -c Debug --no-restore
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Presentation build failed!
    pause
    exit /b %ERRORLEVEL%
)

echo Launching Godot directly into Histomap Proving Ground...
cd /d "%~dp0src\Chimera.Presentation.Godot"
"%GODOT_BIN%" --path . Scenes/HistomapProvingGround.tscn
