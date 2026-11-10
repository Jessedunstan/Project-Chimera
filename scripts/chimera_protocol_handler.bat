@echo off
set "URI=%~1"
set "GODOT_EXE=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
set "PROJECT_DIR=C:\Users\para-\Documents\antigravity\Project Chimera\src\Chimera.Presentation.Godot"
set "DOTNET_PATH=C:\Users\para-\chimera_tools\dotnet"
set "PATH=%DOTNET_PATH%;C:\Users\para-\chimera_tools\godot;%PATH%"

cd /d "%PROJECT_DIR%"

echo [Chimera] Launching: %URI%

:: 1. Full infinite world launch
echo %URI% | findstr /i "world infinite game main" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Full Infinite Voxel World
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/World.tscn
    exit /b 0
)

:: 2. Scenario 05: Geothermal Magma and Steam Explosions
echo %URI% | findstr /i "magma steam thermal 05_magma 05_thermal scenario_05_magma caldera" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab: Geothermal Magma and Steam Caldera
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/MagmaSteamProvingGround.tscn
    exit /b 0
)

:: 3. Scenario 05 (Troglodytes): Subterranean Wildlife
echo %URI% | findstr /i "troglodyte troglodytes 05_troglodytes fauna" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab: Subterranean Troglodytes Proving Ground
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/TroglodyteProvingGround.tscn
    exit /b 0
)

:: 4. Scenario 06: Voxel Fracture and Progressive Damage
echo %URI% | findstr /i "06 06_fracture fracture crack acoustic" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab: Voxel Fracture and Damage Decals
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/VoxelFractureProvingGround.tscn
    exit /b 0
)

:: 5. Scenario 04: Cavern Flora and Spore Agriculture
echo %URI% | findstr /i "04 04_flora flora plump spore farming" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab: Cavern Flora and Spore Farming
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/CavernFloraProvingGround.tscn
    exit /b 0
)

:: 6. Scenario 07: Subterranean Fog of War
echo %URI% | findstr /i "07 07_fow fow fogofwar darkness" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab: Subterranean Fog of War
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/FogOfWarProvingGround.tscn
    exit /b 0
)

:: 7. Scenario 03: Natural Hazard Sensing and Evacuation
echo %URI% | findstr /i "03 03_hazard hazard flood tremor evacuation" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab: Natural Hazard Evacuation
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/NaturalHazardProvingGround.tscn
    exit /b 0
)

:: 8. Scenario 02: Loose Debris, Cave-Ins and Unified Lattice Physics
echo %URI% | findstr /i "02 02_debris debris cavein physics unified" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab: Loose Debris and Cave-Ins
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/DebrisProvingGround.tscn
    exit /b 0
)

:: 9. Scenario 01 U-Tube Siphon Fountain
echo %URI% | findstr /i "utube siphon 01_utube" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab: U-Tube Siphon Fountain
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/DesignLabWorld.tscn --scenario=2
    exit /b 0
)

:: 10. Scenario 01 Silt Scour and Cave Farm
echo %URI% | findstr /i "silt siltfarm 01_siltfarm" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab: Silt Scour and Cave Farm
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/DesignLabWorld.tscn --scenario=3
    exit /b 0
)

:: 11. Scenario 01: Dual Dam Blowout
echo %URI% | findstr /i "01 01_dam dual_dam hydrology dam" >nul
if %errorlevel% equ 0 (
    echo [Chimera] Booting Design Lab: Dual Dam Blowout
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/DesignLabWorld.tscn
    exit /b 0
)

:: Default fallback: launch DesignLabWorld
echo [Chimera] Booting Proving Ground Default
start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" Scenes/DesignLabWorld.tscn
exit /b 0
