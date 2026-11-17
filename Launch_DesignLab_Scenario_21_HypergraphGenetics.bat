@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario 21: Emergent Hypergraph Genetics & Speciation Manifold
echo =====================================================================
echo  Project Chimera: Design Lab 3D Proving Ground
echo  Scenario 21: Emergent Hypergraph Genetics & Multi-Species Speciation
echo =====================================================================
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
echo Launching Evolutionary Robot Proving Ground with Hypergraph Genetics Manifold...
"%GODOT_BIN%" --path "%~dp0src\Chimera.Presentation.Godot" "res://Scripts/Scenes/EvolutionaryRobotProvingGround.cs" %*
