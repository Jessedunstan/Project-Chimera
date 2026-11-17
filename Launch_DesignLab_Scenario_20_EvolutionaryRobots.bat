@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario 20: Autonomous Robot Level-Testers & Somatic Evolution
echo =====================================================================
echo  Project Chimera: Design Lab 3D Proving Ground
echo  Scenario 20: The Autonomous Level-Testing Golem Guild (AI Testing Bot Swarm)
echo  (Evolutionary Level-Testers, Somatic Polar Sliders & Decaying Carrot Engine)
echo =====================================================================
echo.
echo Standard Controls (Law VIII):
echo   [WASD] / Freelook   Orbit camera inspection around testing swarm
echo   [Space]             Force-advance generation (crossover meiosis & flooding)
echo   [ESC]               Toggle mouse capture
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

echo.
echo Launching Evolutionary Robot Proving Ground in Infinite Seed World (Seed 1337UL)...
"%GODOT_BIN%" --path "%~dp0src\Chimera.Presentation.Godot" "res://Scripts/Scenes/EvolutionaryRobotProvingGround.cs" %*
