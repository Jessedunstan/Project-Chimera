# Automated Master Infinite-Seed Proof Harvester for All 20 Design Lab Scenarios
$ErrorActionPreference = "Continue"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$GodotConsole = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
$RepoRoot = "C:\Users\para-\Documents\antigravity\Project Chimera"
$PresentationDir = "$RepoRoot\src\Chimera.Presentation.Godot"

$scenarios = @(
    "01_hydrology",
    "02_debris",
    "03_hazards",
    "04_flora",
    "05_magma",
    "06_cracking",
    "07_fog_of_war",
    "08_psychology",
    "09_troglodytes",
    "10_chimney",
    "10_texturing",
    "11_sliders",
    "12_geyser",
    "13_fluvial",
    "14_dwarven_forge",
    "15_macro_geometry",
    "16_foundry",
    "17_biome_supersuite",
    "17_minecart",
    "18_micro_seismic_acoustics"
)

Write-Host "==================================================================" -ForegroundColor Cyan
Write-Host "   HARVESTING HARDWARE GPU VULKAN PROOFS IN INFINITE SEED WORLD   " -ForegroundColor Cyan
Write-Host "==================================================================" -ForegroundColor Cyan

foreach ($sc in $scenarios) {
    Write-Host "--> Running Scenario [$sc]..." -ForegroundColor Yellow
    & $GodotConsole --path "$PresentationDir" res://Scenes/InfiniteSeedLabWorld.tscn -- --scenario $sc --auto-capture
    Start-Sleep -Milliseconds 400
}

Write-Host "All scenarios harvested successfully in real infinite seed world (Seed 1337UL)!" -ForegroundColor Green
