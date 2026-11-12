$launchers = @(
    @{ File = "Launch_DesignLab_Scenario_01.bat"; Id = "01_hydrology"; Num = "01"; Title = "Dual Dam Blowout (Grand Lacustrine Lake & Canyon Spillway)" },
    @{ File = "Launch_DesignLab_Scenario_01_Hydrology.bat"; Id = "01_hydrology"; Num = "01"; Title = "Pressurized Hydrology (Grand Lacustrine Lake 126k m3)" },
    @{ File = "Launch_DesignLab_Scenario_01_SiltFarm.bat"; Id = "01_hydrology"; Num = "01"; Title = "Silt Deposition & Alluvial Agriculture" },
    @{ File = "Launch_DesignLab_Scenario_01_UTube.bat"; Id = "01_hydrology"; Num = "01"; Title = "U-Tube Hydrostatic Equilibrium" },
    @{ File = "Launch_DesignLab_Scenario_02.bat"; Id = "02_debris"; Num = "02"; Title = "Unified Lattice Physics (70m Basalt Cliff Overhang)" },
    @{ File = "Launch_DesignLab_Scenario_02_Debris.bat"; Id = "02_debris"; Num = "02"; Title = "Cantilever Shear & Kinetic Debris Fall" },
    @{ File = "Launch_DesignLab_Scenario_03_Hazards.bat"; Id = "03_hazards"; Num = "03"; Title = "Natural Hazard Sensing & Upward Evacuation" },
    @{ File = "Launch_DesignLab_Scenario_04_Flora.bat"; Id = "04_flora"; Num = "04"; Title = "Cavern Spore Forest & Bioluminescent Mycelium" },
    @{ File = "Launch_DesignLab_Scenario_05_Magma.bat"; Id = "05_magma"; Num = "05"; Title = "Geothermal Magma, Caldera & Steam Expansion" },
    @{ File = "Launch_DesignLab_Scenario_05_Troglodytes.bat"; Id = "09_troglodytes"; Num = "05/09"; Title = "Subterranean Troglodyte Swarm & Magma Crossing" },
    @{ File = "Launch_DesignLab_Scenario_06_Fracture.bat"; Id = "06_fracture"; Num = "06"; Title = "Steep Gorge Stratigraphy & 10-Stage Micro-Fracture" },
    @{ File = "Launch_DesignLab_Scenario_07_FogOfWar.bat"; Id = "07_fog_of_war"; Num = "07"; Title = "Mountain Massif Z-Slice Fog of War" },
    @{ File = "Launch_DesignLab_Scenario_08_Psychology.bat"; Id = "08_psychology"; Num = "08"; Title = "Vaulted Stone Cavern vs 1x2 Crawlway Psychology" },
    @{ File = "Launch_DesignLab_Scenario_09_Anatomy.bat"; Id = "09_troglodytes"; Num = "09"; Title = "Creature Anatomy, Swimming & Wall Climbing" },
    @{ File = "Launch_DesignLab_Scenario_09_Troglodytes.bat"; Id = "09_troglodytes"; Num = "09"; Title = "Subterranean Troglodytes Lake Swimming" },
    @{ File = "Launch_DesignLab_Scenario_09_Troglodytes_HydroDam.bat"; Id = "09_troglodytes"; Num = "09"; Title = "Troglodytes Hydro Dam Navigation" },
    @{ File = "Launch_DesignLab_Scenario_09_Troglodytes_RealWorld.bat"; Id = "09_troglodytes"; Num = "09"; Title = "Real-World Troglodyte Aquatic Infiltration" },
    @{ File = "Launch_DesignLab_Scenario_10_Chimney.bat"; Id = "10_chimney"; Num = "10"; Title = "54m Thermal Stack Airway Chimney" },
    @{ File = "Launch_DesignLab_Scenario_10_VoxelTexturing.bat"; Id = "10_chimney"; Num = "10"; Title = "Voxel Texturing & Thermal Atmosphere" },
    @{ File = "Launch_DesignLab_Scenario_11_ContinuousVoxelSliders.bat"; Id = "11_sliders"; Num = "11"; Title = "Continuous Voxel Sliders (Moisture, Turf, Gravel)" },
    @{ File = "Launch_DesignLab_Scenario_12_GeothermalGeyser.bat"; Id = "12_geyser"; Num = "12"; Title = "High-Pressure Geothermal Geyser" },
    @{ File = "Launch_DesignLab_Scenario_12_ThermalThermodynamics.bat"; Id = "12_geyser"; Num = "12"; Title = "Subterranean Aquifer Thermodynamics" },
    @{ File = "Launch_DesignLab_Scenario_14_SplattingStudio.bat"; Id = "14_splats"; Num = "14"; Title = "Master 50-Item Arsenal & 3D Gaussian Splats" },
    @{ File = "Launch_DesignLab_Scenario_15_MacroGeometry.bat"; Id = "15_macro_geometry"; Num = "15"; Title = "Continental Macro-Geometry & Fluvial Incision" },
    @{ File = "Launch_DesignLab_Scenario_Hotbar.bat"; Id = "14_splats"; Num = "Hotbar"; Title = "Tactile 9-Slot Hotbar & Micro-Voxel Viewmodels" },
    @{ File = "Launch_DesignLab_Scenario_MiniMap.bat"; Id = "15_macro_geometry"; Num = "MiniMap"; Title = "Continuous MiniMap HUD & Real Elevation Sampler" },
    @{ File = "Launch_UnifiedPhysics_Scenario.bat"; Id = "02_debris"; Num = "Physics"; Title = "Unified Lattice Physics & Structural Cave-In" }
)

foreach ($l in $launchers) {
    $template = @"
@echo off
setlocal
cd /d "%~dp0"
title Project Chimera - Design Lab Scenario $($l.Num): $($l.Title)
echo =====================================================================
echo  Project Chimera: Design Lab 3D Proving Ground
echo  Scenario $($l.Num): $($l.Title)
echo  (Main Presentation Project - Infinite Seed 1337UL - Real World)
echo =====================================================================
echo.
echo Standard Avatar Controls (Law VIII):
echo   [Click Viewport]  Capture mouse freelook (ESC to release cursor)
echo   [W, A, S, D]      Avatar Locomotion (Walk / Run through real terrain)
echo   [Space]           Jump (authentic gravity & ground clearance)
echo   [Shift]           Sprint (2.5x speed)
echo   [Left-Click]      Mine / strike block
echo   [Right-Click]     Place selected voxel from hotbar
echo   [1 - 9]           Select Hotbar slot (Mouse wheel to cycle)
echo   [V] / [F5]        Toggle Camera: Hero First-Person / Commander Orbit
echo   [T] / [/]         Command Chat (Press [Down Arrow] for categorized menu)
echo   [P]               Pause / unpause simulation
echo   [F12]             Capture High-Resolution Proof Screenshot
echo.

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
set "GODOT_BIN=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

echo [Project Chimera] Building C# Presentation assembly...
dotnet build "%~dp0src\Chimera.Presentation.Godot\Chimera.Presentation.Godot.csproj" -c Debug --no-restore
if %ERRORLEVEL% NEQ 0 (
    echo.
    echo [ERROR] C# Solution Build Failed! Check the compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

echo.
echo Launching Godot directly into Scenario $($l.Id) in Infinite Seed World (Seed 1337UL)...
"%GODOT_BIN%" --path "%~dp0src\Chimera.Presentation.Godot" "res://Scenes/InfiniteSeedLabWorld.tscn" -- --scenario $($l.Id) %*
"@
    [System.IO.File]::WriteAllText($l.File, $template, [System.Text.Encoding]::ASCII)
    Write-Host "Updated $($l.File) -> Scenario $($l.Id) in Main Presentation" -ForegroundColor Green
}
