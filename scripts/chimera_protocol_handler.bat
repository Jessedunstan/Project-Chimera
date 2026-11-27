@echo off
setlocal enabledelayedexpansion

set "RAW_URI=%~1"
set "REPO_ROOT=C:\Users\para-\Documents\antigravity\Project Chimera"
set "GODOT_EXE=C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
set "PROJECT_DIR=%REPO_ROOT%\src\Chimera.Presentation.Godot"
set "DOTNET_PATH=C:\Users\para-\chimera_tools\dotnet"
set "PATH=%DOTNET_PATH%;C:\Users\para-\chimera_tools\godot;%PATH%"

:: Clean up URI: strip protocol prefix and trailing slashes
set "KEY=%RAW_URI:chimera://launch/=%"
set "KEY=%KEY:chimera://=%"
set "KEY=%KEY:/=%"
set "KEY=%KEY: =%"
set "KEY=%KEY:"=%"

echo [%date% %time%] Invoked with: "%RAW_URI%" -> Parsed Key: "%KEY%" >> "%REPO_ROOT%\scripts\protocol_debug.log"
echo [Chimera Protocol] Parsed Key: "%KEY%" from Raw URI: "%RAW_URI%"

cd /d "%REPO_ROOT%"

:: Scenario key aliases for protocol routing
set "SCEN_ARG=%KEY%"
if /i "%KEY%"=="01_dam" set "SCEN_ARG=dam"
if /i "%KEY%"=="01_utube" set "SCEN_ARG=dam"
if /i "%KEY%"=="01_siltfarm" set "SCEN_ARG=alluvial"
if /i "%KEY%"=="02_debris" set "SCEN_ARG=debris"
if /i "%KEY%"=="03_hazard" set "SCEN_ARG=cracking"
if /i "%KEY%"=="03_hazards" set "SCEN_ARG=cracking"
if /i "%KEY%"=="04_flora" set "SCEN_ARG=flora"
if /i "%KEY%"=="05_magma" set "SCEN_ARG=magma"
if /i "%KEY%"=="06_fracture" set "SCEN_ARG=cracking"
if /i "%KEY%"=="07_fogofwar" set "SCEN_ARG=troglodytes"
if /i "%KEY%"=="08_psychology" set "SCEN_ARG=psychology"
if /i "%KEY%"=="09_troglodytes" set "SCEN_ARG=troglodytes"
if /i "%KEY%"=="13_waterwheel" set "SCEN_ARG=waterwheel"
if /i "%KEY%"=="14_forge" set "SCEN_ARG=forge"
if /i "%KEY%"=="16_brewery" set "SCEN_ARG=brewery"
if /i "%KEY%"=="24_depot" set "SCEN_ARG=crate"
if /i "%KEY%"=="27_sunken_sea" set "SCEN_ARG=sunken_sea"
if /i "%KEY%"=="28_trade_depot" set "SCEN_ARG=trade_depot"
if /i "%KEY%"=="30_crossbow" set "SCEN_ARG=crossbow"
if /i "%KEY%"=="32_psychology" set "SCEN_ARG=psychology"
if /i "%KEY%"=="33_cable_hoist" set "SCEN_ARG=hoist"
if /i "%KEY%"=="33_hoist" set "SCEN_ARG=hoist"
if /i "%KEY%"=="35_alluvial_silt" set "SCEN_ARG=alluvial"
if /i "%KEY%"=="35_floodplain" set "SCEN_ARG=alluvial"
if /i "%KEY%"=="36_spore_bioluminescence" set "SCEN_ARG=spore"
if /i "%KEY%"=="37_magma" set "SCEN_ARG=steam"
if /i "%KEY%"=="38_minecart" set "SCEN_ARG=minecart"
if /i "%KEY%"=="39_gears" set "SCEN_ARG=gear"
if /i "%KEY%"=="40_steam" set "SCEN_ARG=steam"
if /i "%KEY%"=="42_avalanche" set "SCEN_ARG=avalanche"
if /i "%KEY%"=="43_magic_slider_spellcrafting" set "SCEN_ARG=magic"
if /i "%KEY%"=="magic_sliders" set "SCEN_ARG=magic"
if /i "%KEY%"=="magic" set "SCEN_ARG=magic"
if /i "%KEY%"=="karst_chasm" set "SCEN_ARG=chasm"

echo [Chimera Protocol] Launching Single-Seed Test Game (Seed 3249654f4f44954) at scenario: %SCEN_ARG%
start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat" --scenario %SCEN_ARG%
exit /b 0
if /i "%KEY%"=="01_utube" (
    echo [Chimera] Booting Scenario 01: U-Tube Siphon Fountain
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="01_siltfarm" (
    echo [Chimera] Booting Scenario 01: Silt Scour and Cave Farm
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="02_debris" (
    echo [Chimera] Booting Scenario 02: Loose Debris and Cave-Ins
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="03_hazard" (
    echo [Chimera] Booting Scenario 03: Natural Hazard Evacuation
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="03_hazards" (
    echo [Chimera] Booting Scenario 03: Natural Hazard Evacuation
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="04_flora" (
    echo [Chimera] Booting Scenario 04: Cavern Flora and Spore Farming
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="05_magma" (
    echo [Chimera] Booting Scenario 05: Geothermal Magma and Steam Caldera
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="06_fracture" (
    echo [Chimera] Booting Scenario 06: Voxel Fracture and Damage Decals
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="07_fogofwar" (
    echo [Chimera] Booting Scenario 07: Subterranean Fog of War
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="08_psychology" (
    echo [Chimera] Booting Scenario 08: Cavern Claustrophobia Psychology
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="09_troglodytes" (
    echo [Chimera] Booting Scenario 09: Subterranean Troglodytes
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="troglodytes" (
    echo [Chimera] Booting Scenario 09: Subterranean Troglodytes
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="05_troglodytes" (
    echo [Chimera] Booting Scenario 09: Subterranean Troglodytes
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="09_anatomy" (
    echo [Chimera] Booting Scenario 09: Humanoid Anatomical Suite
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="specimen_hub" (
    echo [Chimera] Booting Master Specimen Hub and Living Menagerie
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="10_texturing" (
    echo [Chimera] Booting Scenario 10: Voxel Texturing and Stratigraphy
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="09_texturing" (
    echo [Chimera] Booting Scenario 10: Voxel Texturing and Stratigraphy
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="10_chimney" (
    echo [Chimera] Booting Scenario 10: Thermal Stack Chimney
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="10_thermal_stack_chimney" (
    echo [Chimera] Booting Scenario 10: Thermal Stack Chimney
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="11_sliders" (
    echo [Chimera] Booting Scenario 11: Continuous Voxel Sliders
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="12_geothermal" (
    echo [Chimera] Booting Scenario 12: Geothermal Geysers
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="12_thermodynamics" (
    echo [Chimera] Booting Scenario 12: Thermodynamics & Ice Expansion
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="12_thermal_thermodynamics" (
    echo [Chimera] Booting Scenario 12: Thermodynamics & Ice Expansion
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="13_fluvial" (
    echo [Chimera] Booting Scenario 13: Fluvial Hydrology
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="13_fluvial_hydrology" (
    echo [Chimera] Booting Scenario 13: Fluvial Hydrology
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="14_splatting_studio" (
    echo [Chimera] Booting Scenario 14: 3D Gaussian Splatting and Micro-Voxel Asset Studio
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="14_gaussian_splat_asset_studio" (
    echo [Chimera] Booting Scenario 14: 3D Gaussian Splatting and Micro-Voxel Asset Studio
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="15_macro_geometry" (
    echo [Chimera] Booting Scenario 15: Procedural Macro-Geometry and Fluvial Sim
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="16_foundry" (
    echo [Chimera] Booting Scenario 16: Dwarven Smelting Foundry and Metallurgy
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="16_dwarven_foundry" (
    echo [Chimera] Booting Scenario 16: Dwarven Smelting Foundry and Metallurgy
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="17_biome_supersuite" (
    echo [Chimera] Booting Scenario 17: Biome SuperSuite and Pandora Sky Islands
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="17_biomes" (
    echo [Chimera] Booting Scenario 17: Biome SuperSuite and Pandora Sky Islands
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="18_acoustics" (
    echo [Chimera] Booting Scenario 18: Micro-Seismic Acoustics and Canary Warnings
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="18_micro_seismic_acoustics" (
    echo [Chimera] Booting Scenario 18: Micro-Seismic Acoustics and Canary Warnings
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="19_atmospheric_weather" (
    echo [Chimera] Booting Scenario 19: Atmospheric Barometric Pressure and Orographic Rain Cycles
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="19_dwarven_forge" (
    echo [Chimera] Booting Scenario 19: In-World Physical Workstations and Dwarven Tool Forging
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="dwarven_forge" (
    echo [Chimera] Booting Scenario 19: In-World Physical Workstations and Dwarven Tool Forging
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="14_dwarven_forge" (
    echo [Chimera] Booting Scenario 19: In-World Physical Workstations and Dwarven Tool Forging
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="foundry" (
    echo [Chimera] Booting Scenario 16: Dwarven Smelting Foundry and Metallurgy
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="15_procedural_macro_geometry" (
    echo [Chimera] Booting Scenario 15: Procedural Macro-Geometry and Fluvial Sim
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="macro_geometry" (
    echo [Chimera] Booting Scenario 15: Procedural Macro-Geometry and Fluvial Sim
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="tree_arboretum" (
    echo [Chimera] Booting Universal Tree Arboretum Proving Ground
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="standalone_asset_viewer" (
    echo [Chimera] Booting Standalone 3D Item Viewer and Pixel Art Gallery
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="horizon_impostors" (
    echo [Chimera] Booting Far-LOD Horizon Mountain Impostors
    start "" powershell -ExecutionPolicy Bypass -File "%REPO_ROOT%\scripts\run_horizon_impostors_proof.ps1"
    exit /b 0
)
if /i "%KEY%"=="minimap_hud" (
    echo [Chimera] Booting Tactile Radar Mini-Map HUD
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="hotbar_items" (
    echo [Chimera] Booting 53 Micro-Voxel Hotbar Viewmodels
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="20_evolutionary_robots" (
    echo [Chimera] Booting Scenario 20: The Autonomous Level-Testing Golem Guild
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="play_testers" (
    echo [Chimera] Booting Scenario 20: The Autonomous Level-Testing Golem Guild
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="tooling_workshop" (
    echo [Chimera] Booting Scenario 22: In-World Tooling, Anvil Forging and Kinetic Striker Workshop
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="robot_testers" (
    echo [Chimera] Booting Scenario 20: The Autonomous Level-Testing Golem Guild
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="21_hypergraph_genetics" (
    echo [Chimera] Booting Scenario 21: Hypergraph Genetics & Speciation Manifold
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="hypergraph_genetics" (
    echo [Chimera] Booting Scenario 21: Hypergraph Genetics & Speciation Manifold
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="16_compute_cluster_culling" (
    echo [Chimera] Booting Scenario 16: Compute Cluster GPU Occlusion Culling
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="compute_cluster_culling" (
    echo [Chimera] Booting Scenario 16: Compute Cluster GPU Occlusion Culling
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="21_hypergraph_genetics_and_speciation" (
    echo [Chimera] Booting Scenario 21: Hypergraph Genetics & Speciation Manifold
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="synoptic_histomap" (
    echo [Chimera] Booting Scenario 22: Synoptic Histomap and 3D Chronology Engine
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="histomap" (
    echo [Chimera] Booting Scenario 22: Synoptic Histomap and 3D Chronology Engine
    start "" /d "%REPO_ROOT%" "%REPO_ROOT%\TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
    exit /b 0
)
if /i "%KEY%"=="world" (
    echo [Chimera] Booting Full Infinite Voxel World
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" res://Scenes/World.tscn
    exit /b 0
)
if /i "%KEY%"=="main" (
    echo [Chimera] Booting Main Menu
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" res://Scenes/MainMenu.tscn
    exit /b 0
)
if /i "%KEY%"=="spore_bioluminescence" (
    echo [Chimera] Booting Scenario 36: Subterranean Spore Bioluminescence
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" res://Scenes/World.tscn -- --capture-spore-light-proof
    exit /b 0
)
if /i "%KEY%"=="runic_anvil_smithing" (
    echo [Chimera] Booting Scenario 37: Dwarven Runic Anvil Inscription
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" res://Scenes/World.tscn -- --capture-runesmithing-proof
    exit /b 0
)
if /i "%KEY%"=="minecart_track_switching" (
    echo [Chimera] Booting Scenario 38: Subterranean Minecart Track Switching
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" res://Scenes/World.tscn -- --capture-minecart-switch-proof
    exit /b 0
)
if /i "%KEY%"=="gear_assemblies" (
    echo [Chimera] Booting Scenario 39: Dwarven Mechanical Gear Assemblies
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" res://Scenes/World.tscn -- --capture-gear-assembly-proof
    exit /b 0
)
if /i "%KEY%"=="steam_vents" (
    echo [Chimera] Booting Scenario 40: Geothermal Steam Vent Kinetics
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" res://Scenes/World.tscn -- --capture-steam-vent-proof
    exit /b 0
)
if /i "%KEY%"=="cavern_acoustics" (
    echo [Chimera] Booting Scenario 41: Subterranean Cavern Acoustics
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" res://Scenes/World.tscn -- --capture-acoustic-echo-proof
    exit /b 0
)
if /i "%KEY%"=="talus_avalanche" (
    echo [Chimera] Booting Scenario 42: 3D Granular Debris Flow & Dynamic Angle of Repose Talus Avalanche
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" res://Scenes/World.tscn -- --capture-talus-avalanche-proof
    exit /b 0
)
if /i "%KEY%"=="magic_sliders" (
    echo [Chimera] Booting Scenario 43: DF-Style Continuous Magic Slider Spellcrafting
    start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" res://Scenes/World.tscn -- --capture-magic-sliders-proof
    exit /b 0
)

:: Loud Failure: Never silently boot Scenario 01!
echo [Chimera Error] Unknown scenario key: "%KEY%" (from "%RAW_URI%")
exit /b 1
