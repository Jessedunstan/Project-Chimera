<#
.SYNOPSIS
    Automated In-Game Natural Hazard Sensing Proof Harvester for Project Chimera Design Lab.
.DESCRIPTION
    Launches Godot directly into Scenes/NaturalHazardProvingGround.tscn with --capture-proof-and-exit.
    Executes automated emergent disaster cycles:
    1. Baseline ambient monitoring (River wash and cantilever cliff).
    2. Flash Flood trigger: rising water in wash, animals sensing positive elevation gradient (+Y ascent) fleeing to high plateaus.
    3. Seismic Tremor trigger: rock dust rumbles, animals evacuating unsupported cantilever overhang to open sky.
    Captures proof screenshots to docs/dashboard/design_lab/testing/03_natural_hazard_sensing/ and cleanly exits with exit code 0.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$ProjectDir = "$PSScriptRoot\..\src\Chimera.Presentation.Godot"
$TargetDir = "$PSScriptRoot\..\docs\dashboard\design_lab\testing\03_natural_hazard_sensing"

if (-not (Test-Path $TargetDir)) {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- NATURAL HAZARD SENSING PROOF HARVESTER" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Launching Godot to execute Anti-Den natural hazard evacuation proofs..." -ForegroundColor Yellow

$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" Scenes/NaturalHazardProvingGround.tscn -- --capture-proof-and-exit" `
    -PassThru -Wait

Write-Host "Godot simulation finished with exit code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })

$capturedFiles = Get-ChildItem -Path $TargetDir -Filter "screenshot_hazard_*.png"
Write-Host "Captured Proof Screenshots: $($capturedFiles.Count)" -ForegroundColor Cyan
foreach ($f in $capturedFiles) {
    Write-Host " - $($f.Name) ($($f.Length) bytes, LastWrite: $($f.LastWriteTime))" -ForegroundColor White
}

if ($capturedFiles.Count -ge 3 -and $proc.ExitCode -eq 0) {
    Write-Host "[SUCCESS] Natural hazard sensing proof screenshots harvested successfully!" -ForegroundColor Green
    exit 0
} else {
    Write-Host "[WARNING] Expected at least 3 screenshots, found $($capturedFiles.Count)." -ForegroundColor Yellow
    exit 1
}
