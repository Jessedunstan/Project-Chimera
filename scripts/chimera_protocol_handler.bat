@echo off
set "URI=%~1"
set "GODOT_EXE=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
set "PROJECT_DIR=C:\Users\para-\Documents\antigravity\Project Chimera\src\Chimera.Presentation.Godot"
set "DOTNET_PATH=C:\Users\para-\chimera_tools\dotnet"
set "PATH=%DOTNET_PATH%;C:\Users\para-\chimera_tools\godot;%PATH%"

cd /d "%PROJECT_DIR%"

echo [Chimera] Launching: %URI%

:: Check for full infinite world launch
echo %URI% | findstr /i "world infinite game main" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Full Infinite Voxel World
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/World.tscn
    exit /b 0
)

:: Scenario 02: Loose Debris, Cave-In & Unified Physics Proving Ground
echo %URI% | findstr /i "02 scenario_02 debris cavein physics unified" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab Scenario 02: Loose Debris Proving Ground
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/DebrisProvingGround.tscn
    exit /b 0
)

:: Scenario 01: Dual Dam Blowout Proving Ground
echo %URI% | findstr /i "01 scenario_01 dual_dam hydrology dam" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab Scenario 01: Dual Dam Blowout Proving Ground
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/DesignLabWorld.tscn
    exit /b 0
)

:: Scenario 03: Natural Hazard Sensing & Creature High-Ground Evacuation Proving Ground
echo %URI% | findstr /i "03 scenario_03 hazard flood tremor evacuation" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab Scenario 03: Natural Hazard Proving Ground
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/NaturalHazardProvingGround.tscn
    exit /b 0
)

:: Default fallback: launch DesignLabWorld
echo [Chimera] Booting Proving Ground Default
start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/DesignLabWorld.tscn
exit /b 0
